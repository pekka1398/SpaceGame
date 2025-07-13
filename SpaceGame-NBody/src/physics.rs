use glam::DVec3;
use std::fs::OpenOptions;
use std::io::Write;







// With G=1, Mass=Solar Masses, and Distance=AU, and Time=Sim_Time=1/2pi years, the force calculation is simplified.
const G: f64 = 1.0;

// max interpolation degree
pub const MAX_TRAJECTORY_POLYNOMINAL_DEGREE: usize = 5; 
// joint trajectory is made of many piecewise trajectory, this is the max number of piecewise trajectory
pub const MAX_PIECEWISE_TRAJECTORY_COUNT: usize = 128;
// this is the max number of snapshot buffer points, it is used to interpolate the trajectory
pub const TRAJECTORY_BUFFER_POINTS: usize= 5; 



// this is the body struct, it is used to store the body's position, velocity, acceleration, mass and id
// used within the simulation core, should be convert when ffi call
#[derive(Debug, Clone, Copy)]
pub struct Body {
    pub position_by_au: DVec3,
    pub velocity_by_au_per_sim_time: DVec3,
    pub acceleration_by_au_per_sim_time_sq: DVec3,
    pub mass_by_solar_mass: f64,
    pub id: u64,
}

impl Body {
    pub fn new(position_by_au: DVec3, velocity_by_au_per_sim_time: DVec3, mass_by_solar_mass: f64, id: u64) -> Self {
        Self {
            position_by_au,
            velocity_by_au_per_sim_time,
            acceleration_by_au_per_sim_time_sq: DVec3::ZERO,
            mass_by_solar_mass,
            id,
        }
    }
}

// this is an interpolation polynomial created from the buffer of snapshot
// a single part of a piecewise polynomial, t_start and t_end are the two tips of the polynomial
// stroe all n bodies's position trajectory , so it is a 3n set of coefficients
#[derive(Debug, Clone, Copy)]
struct PiecewiseTrajectory<const N: usize> {
    pub coefficients:[[DVec3;MAX_TRAJECTORY_POLYNOMINAL_DEGREE];N],
    pub t_start: f64,
    pub t_end: f64,
}

impl<const N: usize> PiecewiseTrajectory<N> {
    // this is a piecewise polynominal, contains the position trajectory of all n bodies 
    // for n body times 3 dimensions, total 3n set of coefficients

    fn new(buffer: &SnapshotBuffer<N, TRAJECTORY_BUFFER_POINTS>, bodies_count: usize) -> Self {
        let mut coefficients = [[DVec3::ZERO;MAX_TRAJECTORY_POLYNOMINAL_DEGREE];N];
        
        for body_idx in 0..bodies_count {
            let mut body_coeffs = [DVec3::ZERO;MAX_TRAJECTORY_POLYNOMINAL_DEGREE];

        // interpolate algorithm here ....
            // linear interpolation (1st degree polynomial)
             if buffer.len() > 1 {
                let t0 = buffer.get(0).unwrap().time;
                let t1 = buffer.get(buffer.len()-1).unwrap().time;
                let p0 = buffer.get(0).unwrap().bodies[body_idx].position_by_au;
                let p1 = buffer.get(buffer.len()-1).unwrap().bodies[body_idx].position_by_au;
                
                // p(t) = a0 + a1*t
                if (t1 - t0).abs() > 1e-9 { // Avoid division by zero
                    let a1 = (p1 - p0) / (t1 - t0);
                    let a0 = p0 - a1 * t0;
                    
                    body_coeffs[0] = a0; // constant term
                    body_coeffs[1] = a1; // 1st degree term
                }
            }
        // interpolate algorithm end

            coefficients[body_idx] = body_coeffs;
        }
        
        Self {
            coefficients,
            t_start: buffer.get(0).unwrap().time,
            t_end: buffer.get(buffer.len()-1).unwrap().time,
        }
    }

    fn get_value(&self, t: f64, bodies_count: usize) -> [DVec3; N] {
        let mut value = [DVec3::ZERO;N];
        for i in 0..bodies_count {
            let mut value_i = DVec3::ZERO;
            for j in 0..MAX_TRAJECTORY_POLYNOMINAL_DEGREE {
                value_i += self.coefficients[i][j] * t.powi(j as i32);
            }
            value[i] = value_i;
        }
        value
    }


}


// this is the joint trajectory, it is used to store the trajectory of all bodies
// t_earliest and t_latest are the earliest and latest time of the joint trajectory, any query time should be within this range
// call get_positions_at_time to query the position of all bodies at a given time
struct JointTrajectory<const N: usize>{
    pub trajectories:Vec<PiecewiseTrajectory<N>>,
    pub t_earliest: f64,
    pub t_latest: f64,
}

impl<const N: usize> JointTrajectory<N>{
    pub fn new() -> Self {
        Self {
            trajectories: Vec::with_capacity(MAX_PIECEWISE_TRAJECTORY_COUNT),
            t_earliest: 0.0,
            t_latest: 0.0,
        }
    }

    pub fn push_new_trajectory(&mut self, trajectory: PiecewiseTrajectory<N>) {
        self.trajectories.push(trajectory);
        self.t_latest = trajectory.t_end;
    }

    pub fn forget_oldest_trajectory(&mut self) {
        self.t_earliest = self.trajectories[0].t_end;
        self.trajectories.remove(0);
    }

    pub fn get_positions_at_time(&self, t: f64, bodies_count: usize) -> [DVec3; N] {
        let mut positions = [DVec3::ZERO; N];
        for trajectory in self.trajectories.iter() {
            if trajectory.t_start <= t && t <= trajectory.t_end {
                positions = trajectory.get_value(t, bodies_count);
            }
        }
        positions
    }

    pub fn is_empty(&self) -> bool {
        self.trajectories.is_empty()
    }


}



// this is the snapshot of the celestial bodies, it is used to store the position, velocity, acceleration, mass and id of all bodies
// the integrator will first produce a snapshot, then push into the buffer, then be used to interpolate the trajectory
#[derive(Debug, Clone, Copy)]
pub struct CelestialBodiesSnapshot<const N: usize>{
    pub bodies: [Body; N],
    pub time: f64,
}




// this is the buffer of snapshot, it is used to store the snapshot of the celestial bodies
pub struct SnapshotBuffer<const N: usize, const CAPACITY: usize> {
    // 預分配的大型陣列，直接在堆上
    data: Box<[Option<CelestialBodiesSnapshot<N>>; CAPACITY]>,
    
    // 控制資訊
    head: usize,        // 寫入位置
    count: usize,       // 當前元素數量
}

impl<const N: usize, const CAPACITY: usize> SnapshotBuffer<N, CAPACITY> {
    /// 創建新的 snapshot buffer，預設為循環模式
    pub fn new() -> Self {
        // 創建預分配的陣列，填充 None
        let data = Box::new([(); CAPACITY].map(|_| None));
        
        Self {
            data,
            head: 0,
            count: 0,
        }
    }
    
    /// 安全地添加 snapshot，不會導致棧溢出
    pub fn push(&mut self, snapshot: &CelestialBodiesSnapshot<N>) {
        // 直接在預分配的空間中賦值，不經過棧
        self.data[self.head] = Some(*snapshot);
        
        // 更新索引
        self.head = (self.head + 1) % CAPACITY;
        
        if self.count < CAPACITY {
            self.count += 1;
        }
    }
    
    // /// 添加從當前狀態創建的 snapshot
    // pub fn add_current_state(&mut self, bodies: &[Body; N], time: f64) {
    //     let snapshot = CelestialBodiesSnapshot {
    //         bodies: *bodies,
    //         time,
    //     };
    //     self.push(&snapshot);
    // }
    
    /// 獲取指定索引的元素引用（不複製大數據）
    pub fn get(&self, index: usize) -> Option<&CelestialBodiesSnapshot<N>> {
        if index >= self.count {
            return None;
        }
        
        let actual_index = if self.count < CAPACITY {
            // 還沒填滿，從 0 開始
            index
        } else {
            // 已填滿，從 head 開始的循環索引
            (self.head + index) % CAPACITY
        };
        
        self.data[actual_index].as_ref()
    }
    
    /// 獲取最新的 snapshot
    pub fn latest(&self) -> Option<&CelestialBodiesSnapshot<N>> {
        if self.count == 0 {
            return None;
        }
        
        let latest_index = if self.head == 0 {
            CAPACITY - 1
        } else {
            self.head - 1
        };
        
        self.data[latest_index].as_ref()
    }
    
    // /// 獲取最舊的 snapshot
    // pub fn oldest(&self) -> Option<&CelestialBodiesSnapshot<N>> {
    //     if self.count == 0 {
    //         return None;
    //     }
        
    //     if self.count < CAPACITY {
    //         self.data[0].as_ref()
    //     } else {
    //         self.data[self.head].as_ref()
    //     }
    // }
    
    /// 清空緩衝區但保留分配的記憶體
    pub fn clear(&mut self) {
        // 邏輯清空，不釋放記憶體
        for item in self.data.iter_mut() {
            *item = None;
        }
        self.head = 0;
        self.count = 0;
    }
    
    /// 獲取當前元素數量
    pub fn len(&self) -> usize {
        self.count
    }
    
    // /// 檢查是否為空
    // pub fn is_empty(&self) -> bool {
    //     self.count == 0
    // }
    
    /// 檢查是否已滿
    pub fn is_full(&self) -> bool {
        self.count >= CAPACITY
    }
    
    // /// 獲取容量
    // pub fn capacity(&self) -> usize {
    //     CAPACITY
    // }
    
    /// 獲取所有有效元素的迭代器
    pub fn iter(&self) -> SnapshotBufferIter<N, CAPACITY> {
        SnapshotBufferIter {
            buffer: self,
            current: 0,
        }
    }
    
    // /// 獲取指定範圍的切片（用於插值算法）
    // pub fn get_range(&self, start: usize, end: usize) -> Vec<&CelestialBodiesSnapshot<N>> {
    //     let mut result = Vec::new();
    //     for i in start..=end.min(self.count.saturating_sub(1)) {
    //         if let Some(item) = self.get(i) {
    //             result.push(item);
    //         }
    //     }
    //     result
    // }
    
    // /// 獲取指定時間範圍的 snapshots（用於插值）
    // pub fn get_time_range(&self, start_time: f64, end_time: f64) -> Vec<&CelestialBodiesSnapshot<N>> {
    //     self.iter()
    //         .filter(|snapshot| snapshot.time >= start_time && snapshot.time <= end_time)
    //         .collect()
    // }
    
    // /// 找到最接近指定時間的 snapshot
    // pub fn find_closest_time(&self, target_time: f64) -> Option<&CelestialBodiesSnapshot<N>> {
    //     self.iter()
    //         .min_by(|a, b| {
    //             let diff_a = (a.time - target_time).abs();
    //             let diff_b = (b.time - target_time).abs();
    //             diff_a.partial_cmp(&diff_b).unwrap_or(std::cmp::Ordering::Equal)
    //         })
    // }
}

/// 專門的迭代器
pub struct SnapshotBufferIter<'a, const N: usize, const CAPACITY: usize> {
    buffer: &'a SnapshotBuffer<N, CAPACITY>,
    current: usize,
}

impl<'a, const N: usize, const CAPACITY: usize> Iterator for SnapshotBufferIter<'a, N, CAPACITY> {
    type Item = &'a CelestialBodiesSnapshot<N>;
    
    fn next(&mut self) -> Option<Self::Item> {
        if self.current >= self.buffer.len() {
            None
        } else {
            let item = self.buffer.get(self.current);
            self.current += 1;
            item
        }
    }
}

impl<const N: usize, const CAPACITY: usize> Default for SnapshotBuffer<N, CAPACITY> {
    fn default() -> Self {
        Self::new()
    }
}




/// The internal, generic core of the simulation.
/// This struct is parameterized by the maximum number of bodies `N` it can hold.
/// It is not public and is managed by the `Simulation` enum.
pub struct SimulationCore<const N: usize> {
    
    snapshot: Box<CelestialBodiesSnapshot<N>>,
    joint_trajectories: JointTrajectory<N>,
    snapshot_buffer: SnapshotBuffer<N, TRAJECTORY_BUFFER_POINTS>,
    
    bodies_count: usize,
    dt_by_sim_time: f64,
    farthest_time_period_by_sim_time: f64,
    farthest_past_time_period_by_sim_time: f64,
    min_distance_au_sq: f64,
}

impl<const N: usize> SimulationCore<N> {
    pub fn new(initial_bodies: &[Body], dt: f64, min_dist_sq: f64,len: usize) -> Self {
         let initial_snapshot = Box::new(CelestialBodiesSnapshot {
            bodies: {
                let mut bodies = [Body::new(DVec3::ZERO, DVec3::ZERO, 0.0, 0); N];
                let bodies_count = len;
                assert!(bodies_count <= N);
                bodies[..bodies_count].copy_from_slice(initial_bodies);
                bodies
            },
            time: 0.0,
        });

        let mut s = Self {
            snapshot: initial_snapshot.clone(),
            snapshot_buffer: SnapshotBuffer::new(), // 安全初始化
            joint_trajectories: JointTrajectory::new(),


            bodies_count: len,
            dt_by_sim_time: dt,
            
      
            farthest_time_period_by_sim_time: 100.0,    
            farthest_past_time_period_by_sim_time: 10.0,
            min_distance_au_sq: min_dist_sq,
        };
        
        s.snapshot_buffer.push(&initial_snapshot);
        s
    }

    // calling the function will let intergrator advance repeatedly until
    // there are enough trajectory to cover the target time for query
    fn prolong_future_trajectory(&mut self, t_target: f64) {
        let mut iteration_count = 0;
        const MAX_ITERATIONS: u32 = 100000; // Safety limit to prevent infinite loops
        
        while self.joint_trajectories.t_latest < t_target && 
            //   t_target - self.joint_trajectories.t_latest < self.farthest_time_period_by_sim_time &&
              iteration_count < MAX_ITERATIONS {
            
            // let old_t_latest = self.joint_trajectories.t_latest;
            self.advance();
            
            // // Safety check: ensure time is actually progressing
            // if self.joint_trajectories.t_latest <= old_t_latest {
            //     break;
            // }
            
            iteration_count += 1;
        }
        
        if iteration_count >= MAX_ITERATIONS {
            eprintln!("Warning: Maximum iterations reached in prolong_future_trajectory");
        }
        
        self.forget_past_trajectory();
    }

    // advance a single step of integration
    fn advance(&mut self) {
        for body in self.snapshot.bodies[..self.bodies_count].iter_mut() {
            body.acceleration_by_au_per_sim_time_sq = DVec3::ZERO;
        }

        for i in 0..self.bodies_count {
            for j in (i + 1)..self.bodies_count {
                let body_i = self.snapshot.bodies[i];
                let body_j = self.snapshot.bodies[j];
                let vector_au = body_j.position_by_au - body_i.position_by_au;
                let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);
                let force_magnitude = (G * body_i.mass_by_solar_mass * body_j.mass_by_solar_mass) / dist_au_sq;
                let force_vector = vector_au.normalize() * force_magnitude;
                let accel_i = force_vector / body_i.mass_by_solar_mass;
                let accel_j = -force_vector / body_j.mass_by_solar_mass;
                self.snapshot.bodies[i].acceleration_by_au_per_sim_time_sq += accel_i;
                self.snapshot.bodies[j].acceleration_by_au_per_sim_time_sq += accel_j;
            }
        }

        for body in self.snapshot.bodies[..self.bodies_count].iter_mut() {
            body.velocity_by_au_per_sim_time += body.acceleration_by_au_per_sim_time_sq * self.dt_by_sim_time;
            body.position_by_au += body.velocity_by_au_per_sim_time * self.dt_by_sim_time;
        }

        self.snapshot.time += self.dt_by_sim_time;


        
        log_to_file(&format!("the step advance time to: {}", self.snapshot.time));
        log_to_file(&format!("the queryable t_latest: {}", self.joint_trajectories.t_latest));
        
        
        
        self.snapshot_buffer.push(&self.snapshot);
        if self.snapshot_buffer.is_full() {
            let trajectory = PiecewiseTrajectory::new(&self.snapshot_buffer, self.bodies_count);
            self.joint_trajectories.t_latest = trajectory.t_end;
            self.joint_trajectories.push_new_trajectory(trajectory);

            let last_snapshot = *self.snapshot_buffer.latest().unwrap();
            self.snapshot_buffer.clear();
            self.snapshot_buffer.push(&last_snapshot);
        }
    }
    // simplely get the value of prepared polynomial for position
    fn get_bodies_position_state(&self, t: f64) -> Option<Vec<DVec3>> {
        if self.joint_trajectories.t_earliest <= t && t <= self.joint_trajectories.t_latest {
            let positions = self.joint_trajectories.get_positions_at_time(t, self.bodies_count);
            return Some(positions[..self.bodies_count].to_vec());
        }
        None
    }

    // forget the oldest trajectory if it is too old, prevent the trajectory from growing too long
    fn forget_past_trajectory(&mut self) {
        if self.joint_trajectories.is_empty() {
            return;
        }
        if self.joint_trajectories.t_latest - self.joint_trajectories.t_earliest > self.farthest_past_time_period_by_sim_time {
            self.joint_trajectories.forget_oldest_trajectory();
        }
    }
}



// different simulation core for different number of bodies
pub const PLANETARY_SYSTEM_BODIES: usize = 20;
pub const SOLAR_SYSTEM_BODIES: usize = 100;
pub const CLUSTER_BODIES: usize = 1000;

/// This is the main, public-facing simulation struct that will be exposed via FFI.
/// It acts as a wrapper that dynamically dispatches calls to the appropriate,
/// size-optimized `SimulationCore` instance.
#[repr(C)]
pub enum Simulation {
    PlanetarySystem(Box<SimulationCore<PLANETARY_SYSTEM_BODIES>>),
    SolarSystem(Box<SimulationCore<SOLAR_SYSTEM_BODIES>>),
    Cluster(Box<SimulationCore<CLUSTER_BODIES>>),
}

impl Simulation {
    /// Creates the appropriate simulation "bucket" based on the number of bodies.
    pub fn new(initial_bodies: &[Body], dt: f64, min_dist_sq: f64,len: usize) -> Option<Self> {



        if len <= PLANETARY_SYSTEM_BODIES {
            let core = Box::new(SimulationCore::<PLANETARY_SYSTEM_BODIES>::new(initial_bodies, dt, min_dist_sq,len));
            Some(Simulation::PlanetarySystem(core))
        } else if len <= SOLAR_SYSTEM_BODIES {
            let core = Box::new(SimulationCore::<SOLAR_SYSTEM_BODIES>::new(initial_bodies, dt, min_dist_sq,len));
            Some(Simulation::SolarSystem(core))
        } else if len <= CLUSTER_BODIES {
            let core = Box::new(SimulationCore::<CLUSTER_BODIES>::new(initial_bodies, dt, min_dist_sq,len));
            Some(Simulation::Cluster(core))
        } else {
            None // Too many bodies for any tier
        }
    }

    /// Delegates the call to the appropriate internal `SimulationCore`.
    pub fn prolong_future_trajectory(&mut self, t_target: f64) {
        match self {
            Simulation::PlanetarySystem(core) => core.prolong_future_trajectory(t_target),
            Simulation::SolarSystem(core) => core.prolong_future_trajectory(t_target),
            Simulation::Cluster(core) => core.prolong_future_trajectory(t_target),
        }
    }

    /// Delegates the call and returns the result in a heap-allocated Vec,
    /// since the array sizes of the underlying cores are different.
    pub fn get_bodies_position_state(&self, t: f64) -> Option<Vec<DVec3>> {
        match self {
            Simulation::PlanetarySystem(core) => core.get_bodies_position_state(t),
            Simulation::SolarSystem(core) => core.get_bodies_position_state(t),
            Simulation::Cluster(core) => core.get_bodies_position_state(t),
        }
    }
}


// utility function for debug
fn log_to_file(msg: &str) {
    if let Ok(mut file) = OpenOptions::new()
        .create(true)
        .append(true)
        .open("rust_debug.log") 
    {
        let _ = writeln!(file, "[{}] {}", 
            std::time::SystemTime::now()
                .duration_since(std::time::UNIX_EPOCH)
                .unwrap()
                .as_secs(), 
            msg
        );
    }
}
