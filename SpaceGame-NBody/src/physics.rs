use glam::DVec3;

// With G=1, Mass=Solar Masses, and Distance=AU, and Time=Sim_Time=1/2pi years, the force calculation is simplified.
const G: f64 = 1.0;
pub const MAX_PIECEWISE_TRAJECTORY_COUNT: usize = 128;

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

#[derive(Debug, Clone, Copy)]
pub struct Ship {
    pub position_by_au: DVec3,
    pub velocity_by_au_per_sim_time: DVec3,
    pub mass_by_solar_mass: f64,
    pub id: u64,
    pub current_time: f64,
}

impl Ship {
    pub fn new(position_by_au: DVec3, velocity_by_au_per_sim_time: DVec3, mass_by_solar_mass: f64, id: u64, time: f64) -> Self {
        Self {
            position_by_au,
            velocity_by_au_per_sim_time,
            mass_by_solar_mass,
            id,
            current_time: time,
        }
    }
}

// this is an interpolation polynomial created from the buffer of snapshot
// a single part of a piecewise polynomial, t_start and t_end are the two tips of the polynomial
// stroe all n bodies's position trajectory , so it is a 3n set of coefficients
#[derive(Debug)]
struct PiecewiseTrajectoryForSingleBody {
    pub coefficients:  [DVec3; 4], // 4 coefficients for cubic polynomial
    pub t_start: f64,
    pub t_end: f64,
}

impl PiecewiseTrajectoryForSingleBody {
    fn new(p0: DVec3, v0: DVec3, t0: f64, p1: DVec3, v1: DVec3, t1: f64) -> Self {
        let mut coefficients = [DVec3::ZERO; 4];

        // Hermite interpolation algorithm
        let dt = t1 - t0;
        if dt.abs() > 1e-9 {
            // Cubic Hermite interpolation coefficients
            // p(t) = a0 + a1*t + a2*t² + a3*t³ where t is local time from t0
            
            // a0 = p0 (constant term)
            coefficients[0] = p0;
            
            // a1 = v0 (linear term coefficient)
            coefficients[1] = v0;
            
            // a2 = 3(p1-p0)/dt² - 2v0/dt - v1/dt (quadratic term)
            coefficients[2] = (3.0 * (p1 - p0) / (dt * dt)) - (2.0 * v0 / dt) - (v1 / dt);
            
            // a3 = 2(p0-p1)/dt³ + (v0+v1)/dt² (cubic term)
            coefficients[3] = (2.0 * (p0 - p1) / (dt * dt * dt)) + ((v0 + v1) / (dt * dt));
        }

        Self {
            coefficients,
            t_start: t0,
            t_end: t1,
        }
    }

    // New method that returns both position and velocity
    fn get_position_and_velocity(&self, t: f64) -> (DVec3, DVec3) {
        let mut position = DVec3::ZERO;
        let mut velocity = DVec3::ZERO;

        // Normalize time to local segment time
        let local_t = t - self.t_start;
        
        for i in 0..4 {
            position += self.coefficients[i] * local_t.powi(i as i32);
        }
        for i in 1..4 {
            velocity += self.coefficients[i] * (i as f64) * local_t.powi(i as i32 - 1);
        }
        (position, velocity)
    }
}

// this is the joint trajectory, it is used to store the trajectory of all bodies
// t_earliest and t_latest are the earliest and latest time of the joint trajectory, any query time should be within this range
// call get_positions_at_time to query the position of all bodies at a given time
pub struct JointTrajectoryForSingleBody {
    pub trajectory: Vec<PiecewiseTrajectoryForSingleBody>,
    pub t_earliest: f64,
    pub t_latest: f64,
}

impl JointTrajectoryForSingleBody {
    pub fn new() -> Self {
        Self {
            trajectory: Vec::with_capacity(MAX_PIECEWISE_TRAJECTORY_COUNT),
            t_earliest: 0.0,
            t_latest: 0.0,
        }
    }

    pub fn create_and_push_trajectory(&mut self, p0: DVec3, v0: DVec3, t0: f64, p1: DVec3, v1: DVec3, t1: f64) {
        self.trajectory.push(PiecewiseTrajectoryForSingleBody::new(p0, v0, t0, p1, v1, t1));
        self.t_latest = t1;
    }

    pub fn forget_oldest_trajectory(&mut self) {
        if !self.trajectory.is_empty() {
            self.t_earliest = self.trajectory[0].t_end;
            self.trajectory.remove(0);
        }
    }

    pub fn get_position_and_velocity_at_time(&self, t: f64) -> Option<(DVec3, DVec3)> {
        for trajectory in &self.trajectory {
            if trajectory.t_start <= t && t <= trajectory.t_end {
                return Some(trajectory.get_position_and_velocity(t));
            }
        }
        None
    }

    pub fn is_empty(&self) -> bool {
        self.trajectory.is_empty()
    }

    pub fn truncate_after_time(&mut self, time: f64) {
        // Remove all trajectory segments that start after the specified time
        self.trajectory.retain(|segment| segment.t_start <= time);
        
        // If we have segments, update t_latest to the last segment's end time
        if let Some(last_segment) = self.trajectory.last() {
            self.t_latest = last_segment.t_end.min(time);
        } else {
            self.t_latest = time;
        }
    }
}

struct JointTrajectory {
    pub trajectories: Vec<JointTrajectoryForSingleBody>,
    pub t_earliest: f64,
    pub t_latest: f64,
}

impl JointTrajectory {
    fn new(bodies_count: usize) -> Self {
        let mut trajectories = Vec::with_capacity(bodies_count);
        for _ in 0..bodies_count {
            trajectories.push(JointTrajectoryForSingleBody::new());
        }
        
        Self {
            trajectories,
            t_earliest: 0.0,
            t_latest: 0.0,
        }
    }

    fn is_empty(&self) -> bool {
        self.trajectories.is_empty() || self.trajectories[0].is_empty()
    }

    fn forget_oldest_trajectory(&mut self) {
        if !self.is_empty() {
            self.t_earliest = self.trajectories[0].trajectory[0].t_end;
            for trajectory in &mut self.trajectories {
                trajectory.forget_oldest_trajectory();
            }
        }
    }

    fn get_positions_at_time(&self, t: f64, bodies_count: usize) -> Option<Vec<DVec3>> {
        let mut positions = Vec::with_capacity(bodies_count);
        
        for i in 0..bodies_count {
            if let Some((position, _)) = self.trajectories[i].get_position_and_velocity_at_time(t) {
                positions.push(position);
            } else {
                return None;
            }
        }
        
        Some(positions)
    }

    fn add_trajectory_segment(&mut self, snapshot0: &CelestialBodiesSnapshot, snapshot1: &CelestialBodiesSnapshot) {
        for i in 0..snapshot0.bodies.len() {
            let p0 = snapshot0.bodies[i].position_by_au;
            let v0 = snapshot0.bodies[i].velocity_by_au_per_sim_time;
            let t0 = snapshot0.time;
            
            let p1 = snapshot1.bodies[i].position_by_au;
            let v1 = snapshot1.bodies[i].velocity_by_au_per_sim_time;
            let t1 = snapshot1.time;
            
            self.trajectories[i].create_and_push_trajectory(p0, v0, t0, p1, v1, t1);
        }
        
        self.t_latest = snapshot1.time;
        if self.trajectories[0].trajectory.len() == 1 {
            self.t_earliest = snapshot0.time;
        }
    }
}

// this is the snapshot of the celestial bodies, it is used to store the position, velocity, acceleration, mass and id of all bodies
// the integrator will first produce a snapshot, then push into the buffer, then be used to interpolate the trajectory
#[derive(Debug, Clone)]
pub struct CelestialBodiesSnapshot {
    pub bodies: Vec<Body>,
    pub time: f64,
}

impl CelestialBodiesSnapshot {
    pub fn new(bodies: Vec<Body>, time: f64) -> Self {
        Self { bodies, time }
    }
}

/// The internal, generic core of the simulation.
/// This struct is parameterized by the maximum number of bodies `N` it can hold.
/// It is not public and is managed by the `Simulation` enum.
pub struct Simulation {
    // Celestial bodies system
    current_snapshot: CelestialBodiesSnapshot,
    last_snapshot: CelestialBodiesSnapshot,
    joint_trajectories: JointTrajectory,

    // Ships system
    ships: Vec<Ship>,
    ships_trajectories: Vec<JointTrajectoryForSingleBody>,
    ships_count: usize,
    ship_dt_by_sim_time: f64,

    // Simulation parameters
    bodies_count: usize,
    dt_by_sim_time: f64,
    farthest_time_period_by_sim_time: f64,
    farthest_past_time_period_by_sim_time: f64,
    min_distance_au_sq: f64,

    // Performance optimization: pre-allocated working vectors
    // temp_positions: Vec<DVec3>,
    // temp_velocities: Vec<DVec3>,
    temp_accelerations_t: Vec<DVec3>,
    temp_accelerations_t_plus_1: Vec<DVec3>,
}

impl Simulation {
    pub fn new(initial_bodies: &Vec<Body>, dt: f64, min_dist_sq: f64) -> Option<Self> {
        let bodies_count = initial_bodies.len();
        if bodies_count == 0 {
            return None;
        }
        
        let current_snapshot = CelestialBodiesSnapshot::new(initial_bodies.clone(), 0.0);
        let last_snapshot = CelestialBodiesSnapshot::new(initial_bodies.clone(), 0.0);
        
        let mut s = Self {
            current_snapshot,
            last_snapshot,
            joint_trajectories: JointTrajectory::new(bodies_count),
            
            // Initialize ships system
            ships: Vec::new(),
            ships_trajectories: Vec::new(),
            ships_count: 0,
            ship_dt_by_sim_time: dt , // Ships use 10x finer timestep by default
        
            bodies_count,
            dt_by_sim_time: dt,
            farthest_time_period_by_sim_time: 100.0,
            farthest_past_time_period_by_sim_time: 10.0,
            min_distance_au_sq: min_dist_sq,
            
            // Pre-allocate working vectors to avoid repeated allocations
            temp_accelerations_t: vec![DVec3::ZERO; bodies_count],
            temp_accelerations_t_plus_1: vec![DVec3::ZERO; bodies_count],
        };

        for i in 0..s.bodies_count {
            for j in (i + 1)..s.bodies_count {
                let (accel_i, accel_j) = s.calculate_pairwise_acceleration(i, j);
                
                // Accumulate to temporary acceleration vectors
                s.temp_accelerations_t_plus_1[i]+= accel_i;
                s.temp_accelerations_t_plus_1[j]+= accel_j;
            }
        }
        
        
        Some(s)
    }

    // calling the function will let integrator advance repeatedly until
    // there are enough trajectory to cover the target time for query
    pub fn prolong_future_trajectory(&mut self, t_target: f64) -> f64 {
        const MAX_ITERATIONS: u32 = 100000; // Safety limit to prevent infinite loops
        let mut iteration_count = 0;
        
        // Advance celestial bodies trajectory
        while self.joint_trajectories.t_latest < t_target && iteration_count < MAX_ITERATIONS {
            self.advance();
            iteration_count += 1;
        }

        // Advance each ship's trajectory individually
        for i in 0..self.ships_count {
            let mut ship_iteration_count = 0;
            while self.ships_trajectories[i].t_latest < t_target && ship_iteration_count < MAX_ITERATIONS {
                self.advance_ship(i);
                ship_iteration_count += 1;
            }
        }
        
        if iteration_count >= MAX_ITERATIONS {
            eprintln!("Warning: Maximum iterations reached in prolong_future_trajectory");
        }
        
        self.forget_past_trajectory();
        self.joint_trajectories.t_latest
    }

    // advance a single step of integration for celestial bodies
    fn advance(&mut self) {
        // n body algorithm here
        for (i, body) in self.current_snapshot.bodies.iter_mut().enumerate() {
            body.position_by_au += body.velocity_by_au_per_sim_time * self.dt_by_sim_time;
            body.position_by_au += 0.5 * self.temp_accelerations_t[i] * self.dt_by_sim_time * self.dt_by_sim_time;
        }
        for i in 0..self.bodies_count {
            // Reset temporary accelerations for this step
            self.temp_accelerations_t_plus_1[i] = DVec3::ZERO;
        }

        // Calculate gravitational interactions between each pair of celestial bodies
        for i in 0..self.bodies_count {
            for j in (i + 1)..self.bodies_count {
                let (accel_i, accel_j) = self.calculate_pairwise_acceleration(i, j);
                
                // Accumulate to temporary acceleration vectors
                self.temp_accelerations_t_plus_1[i]+= accel_i;
                self.temp_accelerations_t_plus_1[j]+=accel_j;
            }
        }
        
        for (i, body) in self.current_snapshot.bodies.iter_mut().enumerate() {
 
            body.velocity_by_au_per_sim_time += 0.5 * self.dt_by_sim_time*( self.temp_accelerations_t[i] + self.temp_accelerations_t_plus_1[i]);
        }

        self.current_snapshot.time += self.dt_by_sim_time;
        self.temp_accelerations_t.clone_from(&self.temp_accelerations_t_plus_1);

        // n body algorithm end
        
        // Create interpolation segment using last_snapshot and current_snapshot
        self.joint_trajectories.add_trajectory_segment(&self.last_snapshot, &self.current_snapshot);
        
        // Update last_snapshot for next iteration
        self.last_snapshot = self.current_snapshot.clone();
    }

    // advance a single step of integration for a specific ship
    fn advance_ship(&mut self, ship_index: usize) {
        if ship_index >= self.ships_count {
            return;
        }

        let ship = &mut self.ships[ship_index];
        let ship_prev_state = *ship; // Save previous state for interpolation
        
        // Calculate gravitational acceleration on ship from all celestial bodies
        let mut ship_acceleration = DVec3::ZERO;
        
        // Get celestial bodies positions at ship's current time
        // For simplicity, we'll use the current snapshot positions
        // In a more sophisticated implementation, we'd interpolate celestial positions at ship's exact time
        for body in &self.current_snapshot.bodies {
            let vector_au = body.position_by_au - ship.position_by_au;
            let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);
            
            let force_magnitude = G * body.mass_by_solar_mass / dist_au_sq;
            let force_direction = vector_au.normalize();
            
            // Ship feels acceleration toward the celestial body
            ship_acceleration += force_direction * force_magnitude;
        }
        
        // Update ship velocity: v = v + a * dt
        ship.velocity_by_au_per_sim_time += ship_acceleration * self.ship_dt_by_sim_time;
        
        // Update ship position: x = x + v * dt
        ship.position_by_au += ship.velocity_by_au_per_sim_time * self.ship_dt_by_sim_time;
        
        // Update ship time
        ship.current_time += self.ship_dt_by_sim_time;
        
        // Create interpolation segment for this ship
        self.ships_trajectories[ship_index].create_and_push_trajectory(
            ship_prev_state.position_by_au,
            ship_prev_state.velocity_by_au_per_sim_time,
            ship_prev_state.current_time,
            ship.position_by_au,
            ship.velocity_by_au_per_sim_time,
            ship.current_time,
        );
    }

    #[inline]
    fn calculate_pairwise_acceleration(&self, i: usize, j: usize) -> (DVec3, DVec3) {
        let body_i = &self.current_snapshot.bodies[i];
        let body_j = &self.current_snapshot.bodies[j];
        
        // Calculate position vector
        let vector_au = body_j.position_by_au - body_i.position_by_au;
        let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);
        
        // Calculate gravitational magnitude
        let force_magnitude = G / dist_au_sq;
        let force_direction = vector_au.normalize();
        
        // Calculate individual accelerations (F = ma, so a = F/m)
        let accel_i = force_direction * (force_magnitude * body_j.mass_by_solar_mass);
        let accel_j = -force_direction * (force_magnitude * body_i.mass_by_solar_mass);
        
        (accel_i, accel_j)
    }

    // simply get the value of prepared polynomial for position
    pub fn get_bodies_position_state(&self, t: f64) -> Option<Vec<DVec3>> {
        if self.joint_trajectories.t_earliest <= t && t <= self.joint_trajectories.t_latest {
            let positions = self.joint_trajectories.get_positions_at_time(t, self.bodies_count)?;
            return Some(positions[..self.bodies_count].to_vec());
        }
        None
    }

    // get both position and velocity at a specific time
    pub fn get_bodies_position_and_velocity_state(&self, t: f64) -> Option<(Vec<DVec3>, Vec<DVec3>)> {
        if self.joint_trajectories.t_earliest <= t && t <= self.joint_trajectories.t_latest {
            let mut positions = Vec::with_capacity(self.bodies_count);
            let mut velocities = Vec::with_capacity(self.bodies_count);
            
            for i in 0..self.bodies_count {
                if let Some((position, velocity)) = self.joint_trajectories.trajectories[i].get_position_and_velocity_at_time(t) {
                    positions.push(position);
                    velocities.push(velocity);
                } else {
                    return None;
                }
            }
            
            Some((positions, velocities))
        } else {
            None
        }
    }

    pub fn get_single_ship_position_and_velocity_state(&self, t: f64, id: u64) -> Option<(DVec3, DVec3)> {
        for i in 0..self.ships_count {
            if self.ships[i].id == id {
                return self.ships_trajectories[i].get_position_and_velocity_at_time(t);
            }
        }
        None
    }

    pub fn add_ship(&mut self, ship: Ship)  {
        self.ships.push(ship);
        self.ships_trajectories.push(JointTrajectoryForSingleBody::new());
        self.ships_count += 1;
    }

    pub fn remove_ship(&mut self, id: u64) -> bool {
        if let Some(pos) = self.ships.iter().position(|s| s.id == id) {
            self.ships.remove(pos);
            self.ships_trajectories.remove(pos);
            self.ships_count -= 1;
            true
        } else {
            false
        }
    }

    pub fn get_ship_count(&self) -> usize {
        self.ships_count
    }

    pub fn get_all_ships_positions_and_velocities_at_time(&self, t: f64) -> Vec<(u64, Option<(DVec3, DVec3)>)> {
        let mut results = Vec::with_capacity(self.ships_count);
        
        for i in 0..self.ships_count {
            let ship_id = self.ships[i].id;
            let state = self.ships_trajectories[i].get_position_and_velocity_at_time(t);
            results.push((ship_id, state));
        }
        
        results
    }

    // Apply delta-V to a specific ship at a given time and regenerate trajectory
    pub fn apply_ship_delta_v_at_time(&mut self, ship_id: u64, application_time: f64, delta_v: DVec3, target_time: f64) -> bool {
        // Find ship index
        let ship_index = match self.ships.iter().position(|s| s.id == ship_id) {
            Some(index) => index,
            None => return false,
        };

        // Get position and velocity at application time
        let (position, mut velocity) = match self.ships_trajectories[ship_index].get_position_and_velocity_at_time(application_time) {
            Some((pos, vel)) => (pos, vel),
            None => return false, // Time not available in trajectory
        };

        // Apply delta-V
        velocity += delta_v;

        // Truncate trajectory after application time
        self.ships_trajectories[ship_index].truncate_after_time(application_time);

        // Reset ship state to application point with new velocity
        self.ships[ship_index].position_by_au = position;
        self.ships[ship_index].velocity_by_au_per_sim_time = velocity;
        self.ships[ship_index].current_time = application_time;

        // Regenerate trajectory from application time to target time
        let mut iteration_count = 0;
        const MAX_ITERATIONS: u32 = 100000;
        
        while self.ships[ship_index].current_time < target_time && iteration_count < MAX_ITERATIONS {
            self.advance_ship(ship_index);
            iteration_count += 1;
        }

        if iteration_count >= MAX_ITERATIONS {
            eprintln!("Warning: Maximum iterations reached in apply_ship_delta_v_at_time");
        }

        true
    }

    // Get predicted trajectory after applying delta-V without modifying the actual ship
    pub fn get_predicted_ship_trajectory_with_delta_v(&self, ship_id: u64, application_time: f64, delta_v: DVec3, target_time: f64) -> Option<JointTrajectoryForSingleBody> {
        // Find ship index
        let ship_index = self.ships.iter().position(|s| s.id == ship_id)?;

        // Get position and velocity at application time
        let (position, mut velocity) = self.ships_trajectories[ship_index].get_position_and_velocity_at_time(application_time)?;

        // Apply delta-V to velocity
        velocity += delta_v;

        // Create temporary ship state for prediction
        let mut temp_ship = Ship {
            position_by_au: position,
            velocity_by_au_per_sim_time: velocity,
            mass_by_solar_mass: self.ships[ship_index].mass_by_solar_mass,
            id: ship_id,
            current_time: application_time,
        };

        // Create temporary trajectory for prediction
        let mut predicted_trajectory = JointTrajectoryForSingleBody::new();

        // Simulate forward to generate predicted trajectory
        let mut iteration_count = 0;
        const MAX_ITERATIONS: u32 = 100000;
        
        while temp_ship.current_time < target_time && iteration_count < MAX_ITERATIONS {
            let ship_prev_state = temp_ship;
            
            // Calculate gravitational acceleration on ship from all celestial bodies
            let mut ship_acceleration = DVec3::ZERO;
            
            // Use current celestial body positions (approximation for prediction)
            for body in &self.current_snapshot.bodies {
                let vector_au = body.position_by_au - temp_ship.position_by_au;
                let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);
                
                let force_magnitude = G * body.mass_by_solar_mass / dist_au_sq;
                let force_direction = vector_au.normalize();
                
                ship_acceleration += force_direction * force_magnitude;
            }
            
            // Update ship velocity and position
            temp_ship.velocity_by_au_per_sim_time += ship_acceleration * self.ship_dt_by_sim_time;
            temp_ship.position_by_au += temp_ship.velocity_by_au_per_sim_time * self.ship_dt_by_sim_time;
            temp_ship.current_time += self.ship_dt_by_sim_time;
            
            // Create trajectory segment
            predicted_trajectory.create_and_push_trajectory(
                ship_prev_state.position_by_au,
                ship_prev_state.velocity_by_au_per_sim_time,
                ship_prev_state.current_time,
                temp_ship.position_by_au,
                temp_ship.velocity_by_au_per_sim_time,
                temp_ship.current_time,
            );
            
            iteration_count += 1;
        }

        if iteration_count >= MAX_ITERATIONS {
            eprintln!("Warning: Maximum iterations reached in get_predicted_ship_trajectory_with_delta_v");
        }

        Some(predicted_trajectory)
    }

    // forget the oldest trajectory if it is too old, prevent the trajectory from growing too long
    fn forget_past_trajectory(&mut self) {
        if self.joint_trajectories.is_empty() {
            return;
        }
        if self.joint_trajectories.t_latest - self.joint_trajectories.t_earliest > self.farthest_past_time_period_by_sim_time {
            self.joint_trajectories.forget_oldest_trajectory();
        }

        // Also forget old ship trajectories
        for trajectory in &mut self.ships_trajectories {
            if !trajectory.is_empty() && trajectory.t_latest - trajectory.t_earliest > self.farthest_past_time_period_by_sim_time {
                trajectory.forget_oldest_trajectory();
            }
        }
    }

    /// Calculate the central body (primary gravitational influence) for a ship at a given time
    /// Uses osculating elements approach from the orbit_analysis module
    pub fn get_central_body_for_ship(&self, ship_id: u64, t: f64) -> Option<u64> {
        // Get ship's position and velocity at the specified time
        let (ship_position, ship_velocity) = self.get_single_ship_position_and_velocity_state(t, ship_id)?;
        
        // Get celestial body positions and velocities at the specified time
        let (body_positions, body_velocities) = self.get_bodies_position_and_velocity_state(t)?;
        
        // Prepare data for orbit analysis
        let mut body_masses = Vec::with_capacity(self.bodies_count);
        let mut body_ids = Vec::with_capacity(self.bodies_count);
        
        for body in &self.current_snapshot.bodies {
            body_masses.push(body.mass_by_solar_mass);
            body_ids.push(body.id);
        }
        
        // Use orbit analysis module to find central body
        crate::orbit_analysis::find_central_body(
            ship_position,
            ship_velocity,
            &body_positions,
            &body_velocities,
            &body_masses,
            &body_ids,
        )
    }
}

