use glam::DVec3;
use std::fs::OpenOptions;
use std::io::Write;
use nalgebra::DMatrix;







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
    pub mass_by_solar_mass: f64,
    pub id: u64,
}

impl Body {
    pub fn new(position_by_au: DVec3, velocity_by_au_per_sim_time: DVec3, mass_by_solar_mass: f64, id: u64) -> Self {
        Self {
            position_by_au,
            velocity_by_au_per_sim_time,
            mass_by_solar_mass,
            id,
        }
    }
}

// this is an interpolation polynomial created from the buffer of snapshot
// a single part of a piecewise polynomial, t_start and t_end are the two tips of the polynomial
// stroe all n bodies's position trajectory , so it is a 3n set of coefficients
#[derive(Debug)]
struct PiecewiseTrajectory {
    pub coefficients:DMatrix<DVec3>,
    pub t_start: f64,
    pub t_end: f64,
}

impl<> PiecewiseTrajectory{
    // this is a piecewise polynominal, contains the position trajectory of all n bodies 
    // for n body times 3 dimensions, total 3n set of coefficients

    fn new(buffer: &SnapshotBuffer, bodies_count: usize) -> Self {
        let mut coefficients = DMatrix::from_element(bodies_count, MAX_TRAJECTORY_POLYNOMINAL_DEGREE, DVec3::ZERO);
        
        for body_idx in 0..bodies_count {
            let mut body_coeffs = [DVec3::ZERO;MAX_TRAJECTORY_POLYNOMINAL_DEGREE];

        // Hermite interpolation algorithm here ....
            // Use cubic Hermite interpolation (3rd degree polynomial)
            if buffer.len() > 1 {
                let t0 = buffer.get(0).unwrap().time;
                let t1 = buffer.get(buffer.len()-1).unwrap().time;
                let p0 = buffer.get(0).unwrap().bodies[body_idx].position_by_au;
                let p1 = buffer.get(buffer.len()-1).unwrap().bodies[body_idx].position_by_au;
                let v0 = buffer.get(0).unwrap().bodies[body_idx].velocity_by_au_per_sim_time;
                let v1 = buffer.get(buffer.len()-1).unwrap().bodies[body_idx].velocity_by_au_per_sim_time;
                
                let dt = t1 - t0;
                if dt.abs() > 1e-9 { // Avoid division by zero
                    // Hermite interpolation using normalized time s = (t - t0) / dt
                    // p(s) = (2s³ - 3s² + 1)p0 + (s³ - 2s² + s)(dt*v0) + (-2s³ + 3s²)p1 + (s³ - s²)(dt*v1)
                    
                    // Convert to polynomial coefficients: p(t) = a0 + a1*t + a2*t² + a3*t³
                    // where t is the actual time (not normalized)
                    
                    // a0 = p0 (constant term)
                    body_coeffs[0] = p0;
                    
                    // a1 = v0 (linear term coefficient)
                    body_coeffs[1] = v0;
                    
                    // a2 = 3(p1-p0)/dt² - 2v0/dt - v1/dt (quadratic term)
                    body_coeffs[2] = (3.0 * (p1 - p0) / (dt * dt)) - (2.0 * v0 / dt) - (v1 / dt);
                    
                    // a3 = 2(p0-p1)/dt³ + (v0+v1)/dt² (cubic term)
                    body_coeffs[3] = (2.0 * (p0 - p1) / (dt * dt * dt)) + ((v0 + v1) / (dt * dt));
                }
            }
        // Hermite interpolation algorithm end

            for coeff_idx in 0..MAX_TRAJECTORY_POLYNOMINAL_DEGREE {
                coefficients[(body_idx, coeff_idx)] = body_coeffs[coeff_idx];
            }
        }
        
        Self {
            coefficients,
            t_start: buffer.get(0).unwrap().time,
            t_end: buffer.get(buffer.len()-1).unwrap().time,
        }
    }

    // 使用預計算優化（最高效）
    fn get_positions(&self, t: f64, bodies_count: usize) -> Vec<DVec3> {
        let (positions, _) = self.get_position_and_velocity(t, bodies_count);
        positions
    }

    // New method that returns both position and velocity
    fn get_position_and_velocity(&self, t: f64, bodies_count: usize) -> (Vec<DVec3>, Vec<DVec3>) {
        let mut positions = Vec::with_capacity(bodies_count);
        let mut velocities = Vec::with_capacity(bodies_count);
        
        // Normalize time to local segment time
        let local_t = t - self.t_start;
        
        // 預計算 t 的各次方
        let mut t_powers = vec![1.0; MAX_TRAJECTORY_POLYNOMINAL_DEGREE];
        for i in 1..MAX_TRAJECTORY_POLYNOMINAL_DEGREE {
            t_powers[i] = t_powers[i-1] * local_t;
        }
        
        // 預計算 t 的各次方的導數係數 (for velocity)
        let mut t_derivative_coeffs = vec![0.0; MAX_TRAJECTORY_POLYNOMINAL_DEGREE];
        for i in 1..MAX_TRAJECTORY_POLYNOMINAL_DEGREE {
            t_derivative_coeffs[i] = (i as f64) * t_powers[i-1];
        }
        
        for i in 0..bodies_count {
            let mut position_i = DVec3::ZERO;
            let mut velocity_i = DVec3::ZERO;
            
            for j in 0..MAX_TRAJECTORY_POLYNOMINAL_DEGREE {
                position_i += self.coefficients[(i, j)] * t_powers[j];
                velocity_i += self.coefficients[(i, j)] * t_derivative_coeffs[j];
            }
            
            positions.push(position_i);
            velocities.push(velocity_i);
        }
        
        (positions, velocities)
    }
}





// this is the joint trajectory, it is used to store the trajectory of all bodies
// t_earliest and t_latest are the earliest and latest time of the joint trajectory, any query time should be within this range
// call get_positions_at_time to query the position of all bodies at a given time
struct JointTrajectory{
    pub trajectories:Vec<PiecewiseTrajectory>,
    pub t_earliest: f64,
    pub t_latest: f64,
}

impl JointTrajectory{
    pub fn new() -> Self {
        Self {
            trajectories: Vec::with_capacity(MAX_PIECEWISE_TRAJECTORY_COUNT),
            t_earliest: 0.0,
            t_latest: 0.0,
        }
    }

    pub fn create_and_push_trajectory(&mut self, buffer: &SnapshotBuffer, bodies_count: usize) {
        // 先在 Vec 中預留空間
        let index = self.trajectories.len();
        
        // 直接在 Vec 中構造，避免棧上臨時變數
        self.trajectories.push(PiecewiseTrajectory::new(buffer, bodies_count));
        
        // 更新時間
        self.t_latest = self.trajectories[index].t_end;
    }

    pub fn forget_oldest_trajectory(&mut self) {
        self.t_earliest = self.trajectories[0].t_end;
        self.trajectories.remove(0);
    }

   pub fn get_positions_at_time(&self, t: f64, bodies_count: usize) -> Option<Vec<DVec3>> {
        for trajectory in &self.trajectories {
            if trajectory.t_start <= t && t <= trajectory.t_end {
                return Some(trajectory.get_positions(t, bodies_count));
            }
        }
        None
    }

    pub fn is_empty(&self) -> bool {
        self.trajectories.is_empty()
    }


}



// this is the snapshot of the celestial bodies, it is used to store the position, velocity, acceleration, mass and id of all bodies
// the integrator will first produce a snapshot, then push into the buffer, then be used to interpolate the trajectory
#[derive(Debug, Clone)]
pub struct CelestialBodiesSnapshot{
    pub bodies: Vec<Body>,
    pub time: f64,
}

impl CelestialBodiesSnapshot{
    pub fn new(bodies: Vec<Body>, time: f64) -> Self {
        Self { bodies, time }
    }
}




// this is the buffer of snapshot, it is used to store the snapshot of the celestial bodies
pub struct SnapshotBuffer {
    // 預分配的大型陣列，直接在堆上
    data:  Vec<CelestialBodiesSnapshot>,
    max_capacity: usize,    
    // 控制資訊
    head: usize,        // 寫入位置
    count: usize,       // 當前元素數量
}

impl SnapshotBuffer {
    /// 創建新的 snapshot buffer，預設為循環模式
    pub fn new() -> Self {
        // 創建預分配的陣列，填充 None
        let data = Vec::with_capacity(TRAJECTORY_BUFFER_POINTS);
        
        Self {
            data,
            max_capacity: TRAJECTORY_BUFFER_POINTS,
            head: 0,
            count: 0,
        }
    }
    
    /// 安全地添加 snapshot，不會導致棧溢出
    pub fn push(&mut self, snapshot: &CelestialBodiesSnapshot) -> Result<(), ()> {
        if self.data.len() >= self.max_capacity {
            return Err(());
        }
        self.data.push(snapshot.clone());
        Ok(())
    }

    /// 清空緩衝區但保留分配的記憶體
    pub fn clear(&mut self) {
        self.data.clear();
        self.head = 0;
    }

    
    /// 檢查是否已滿
    pub fn is_full(&self) -> bool {
        self.data.len() >= self.max_capacity
    }

    
    // /// 獲取所有有效元素的迭代器
    // pub fn iter(&self) -> SnapshotBufferIter<N, CAPACITY> {
    //     SnapshotBufferIter {
    //         buffer: self,
    //         current: 0,
    //     }
    // }

    pub fn len(&self) -> usize {
        self.data.len()
    }

    pub fn latest(&self) -> Option<&CelestialBodiesSnapshot> {
        self.data.last()
    }

    pub fn get(&self, index: usize) -> Option<&CelestialBodiesSnapshot> {
        self.data.get(index)
    }
    

}

// /// 專門的迭代器
// pub struct SnapshotBufferIter<'a> {
//     buffer: &'a SnapshotBuffer,
//     current: usize,
// }

// impl<'a> SnapshotBufferIter<'a> {
//     fn new(buffer: &'a SnapshotBuffer) -> Self {
//         Self { buffer, current: 0 }
//     }
// }

// impl<'a> Iterator for SnapshotBufferIter<'a> {
//     type Item = &'a CelestialBodiesSnapshot;
    
//     fn next(&mut self) -> Option<Self::Item> {
//         if self.current >= self.buffer.len() {
//             None
//         } else {
//             let item = self.buffer.get(self.current);
//             self.current += 1;
//             item
//         }
//     }
    
//     fn size_hint(&self) -> (usize, Option<usize>) {
//         let remaining = self.buffer.len() - self.current;
//         (remaining, Some(remaining))
//     }
// }

// impl<'a> ExactSizeIterator for SnapshotBufferIter<'a> {}

// impl Default for SnapshotBuffer {
//     fn default() -> Self {
//         Self::new()
//     }
// }



/// The internal, generic core of the simulation.
/// This struct is parameterized by the maximum number of bodies `N` it can hold.
/// It is not public and is managed by the `Simulation` enum.
pub struct SimulationCore {
    
    current_snapshot: CelestialBodiesSnapshot,
    joint_trajectories: JointTrajectory,
    snapshot_buffer: SnapshotBuffer,
    
    bodies_count: usize,
    dt_by_sim_time: f64,
    farthest_time_period_by_sim_time: f64,
    farthest_past_time_period_by_sim_time: f64,
    min_distance_au_sq: f64,


        // 效能優化：預分配的工作向量
    temp_positions: Vec<DVec3>,
    temp_velocities: Vec<DVec3>,
    temp_accelerations: Vec<DVec3>,
}

impl SimulationCore {

     pub fn new(initial_bodies:&Vec<Body>, dt: f64, min_dist_sq: f64) -> Option<Self> {
        let bodies_count = initial_bodies.len();
        if bodies_count == 0 {
            return None;
        }
        // 從切片創建 Vec

        
        let current_snapshot = CelestialBodiesSnapshot::new(initial_bodies.clone(), 0.0);
        
        let mut s = Self {
            current_snapshot,
            snapshot_buffer: SnapshotBuffer::new(),
            joint_trajectories: JointTrajectory::new(),
            
            bodies_count,
            dt_by_sim_time: dt,
            farthest_time_period_by_sim_time: 100.0,
            farthest_past_time_period_by_sim_time: 10.0,
            min_distance_au_sq: min_dist_sq,
            
            // 預分配工作向量，避免重複分配
            temp_positions: Vec::with_capacity(bodies_count),
            temp_velocities: Vec::with_capacity(bodies_count),
            temp_accelerations: vec![DVec3::ZERO; bodies_count],
        };
        
        // 初始化緩衝區
        let _ = s.snapshot_buffer.push(&s.current_snapshot);
        Some(s)
    }

    // calling the function will let intergrator advance repeatedly until
    // there are enough trajectory to cover the target time for query
    pub fn prolong_future_trajectory(&mut self, t_target: f64) {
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

        // n body algorithm here
        self.temp_accelerations.fill(DVec3::ZERO); 
        
       // 計算每對天體間的重力相互作用
        for i in 0..self.bodies_count {
            for j in (i + 1)..self.bodies_count {
                let (accel_i, accel_j) = self.calculate_pairwise_acceleration(i, j);
                
                // 累加到臨時加速度向量
                self.temp_accelerations[i] += accel_i;
                self.temp_accelerations[j] += accel_j;
            }
        }
        for (i, body) in self.current_snapshot.bodies.iter_mut().enumerate() {
            // 使用臨時加速度向量中的值
            let acceleration = self.temp_accelerations[i];
            
            // 更新速度：v = v + a * dt
            body.velocity_by_au_per_sim_time += acceleration * self.dt_by_sim_time;
            
            // 更新位置：x = x + v * dt
            body.position_by_au += body.velocity_by_au_per_sim_time * self.dt_by_sim_time;
        }

        self.current_snapshot.time += self.dt_by_sim_time;

        // n body algorithm end

        let _ = self.snapshot_buffer.push(&self.current_snapshot);
        
        if self.snapshot_buffer.is_full() {
            self.joint_trajectories.create_and_push_trajectory(&self.snapshot_buffer, self.bodies_count);
            
            self.snapshot_buffer.clear();
            let _ = self.snapshot_buffer.push(&self.current_snapshot);
        }

        
    }


    #[inline]
    fn calculate_pairwise_acceleration(&self, i: usize, j: usize) -> (DVec3, DVec3) {
        let body_i = &self.current_snapshot.bodies[i];
        let body_j = &self.current_snapshot.bodies[j];
        
        // 計算位置向量
        let vector_au = body_j.position_by_au - body_i.position_by_au;
        let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);
        
        // 計算重力大小
        let force_magnitude = G / dist_au_sq;
        let force_direction = vector_au.normalize();
        
        // 計算各自的加速度 (F = ma, 所以 a = F/m)
        let accel_i = force_direction * (force_magnitude * body_j.mass_by_solar_mass);
        let accel_j = -force_direction * (force_magnitude * body_i.mass_by_solar_mass);
        
        (accel_i, accel_j)
    }

    // simplely get the value of prepared polynomial for position
    pub fn get_bodies_position_state(&self, t: f64) -> Option<Vec<DVec3>> {
        if self.joint_trajectories.t_earliest <= t && t <= self.joint_trajectories.t_latest {
            let positions = self.joint_trajectories.get_positions_at_time(t, self.bodies_count)?;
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


