use glam::DVec3;

// With G=1, Mass=Solar Masses, and Distance=AU, and Time=Sim_Time=1/2pi years, the force calculation is simplified.
const G: f64 = 1.0;

#[derive(Debug, Clone, Copy)]
pub struct Body {
    pub position_by_au: DVec3,
    pub velocity_by_au_per_sim_time: DVec3,
    pub acceleration_by_au_per_sim_time_sq: DVec3,
    pub mass_by_solar_mass: f64,
    pub id: u32,
}

impl Body {
    pub fn new(position_by_au: DVec3, velocity_by_au_per_sim_time: DVec3, mass_by_solar_mass: f64, id: u32) -> Self {
        Self {
            position_by_au,
            velocity_by_au_per_sim_time,
            acceleration_by_au_per_sim_time_sq: DVec3::ZERO,
            mass_by_solar_mass,
            id,
        }
    }
}

// this is an interpolation polynomial created from the body's position and velocity data
// a single part of a piecewise polynomial, t_start and t_end are the two tips of the polynomial
struct PiecewiseTrajectory<const MAX_BODIES: usize, const MAX_DEGREE: usize> {
    pub coefficients:[[DVec3;MAX_DEGREE];MAX_BODIES],
    pub t_start: f64,
    pub t_end: f64,
}

impl PiecewiseTrajectory<const MAX_BODIES: usize, const MAX_DEGREE: usize> {
    // this is a piecewise polynominal, contains the position trajectory of all n bodies 
    // for n body times 3 dimensions, total 3n set of coefficients

    fn new(buffer: &Vec<CelestialBodiesSnapshot<MAX_BODIES>>) -> Self {
        let mut coefficients = [[DVec3::ZERO;MAX_DEGREE];MAX_BODIES];
        
        for body_idx in 0..buffer[0].bodies.len() {
            let mut body_coeffs = [DVec3::ZERO;MAX_DEGREE];
            
            // interpolate algorithm here ....
            // linear interpolation (1st degree polynomial)
            let t0 = buffer[0].time;
            let t1 = buffer[buffer.len()-1].time;
            let p0 = buffer[0].bodies[body_idx].position_by_au;
            let p1 = buffer[buffer.len()-1].bodies[body_idx].position_by_au;
            
            // p(t) = a0 + a1*t
            let a1 = (p1 - p0) / (t1 - t0);
            let a0 = p0 - a1 * t0;
            
            body_coeffs[0] = a0; // constant term
            body_coeffs[1] = a1; // 1st degree term

            // interpolate algorithm end
            
            coefficients[body_idx] = body_coeffs;
        }
        
        Self {
            coefficients,
            t_start: buffer[0].time,
            t_end: buffer[buffer.len() - 1].time,
        }
    }

    fn get_value(&self, t: f64) ->[DVec3;MAX_BODIES] {
        let mut value = [DVec3::ZERO;MAX_BODIES];
        for i in 0..MAX_BODIES {
            let mut value_i = DVec3::ZERO;
            for j in 0..MAX_DEGREE {
                value_i += self.coefficients[i][j] * t.pow(j as u32);
            }
            value[i] = value_i;
        }
        value
    }


}

#[derive(Debug, Clone)]
struct CelestialBodiesSnapshot<const MAX_BODIES: usize>{
    pub bodies: [Body; MAX_BODIES],
    pub time: f64,
}


struct Ephemeris<const MAX_BODIES: usize, const MAX_DEGREE: usize> {
  
    pub dt_by_sim_time: f64,

    pub joint_trajectories: Vec<PiecewiseTrajectory<MAX_BODIES, MAX_DEGREE>>,

    pub buffer: Vec<CelestialBodiesSnapshot<MAX_BODIES>>,
    pub buffer_interpolation_point_count: u32,

    pub t_latest: f64,
    pub t_earliest: f64,

    pub farthest_time_period_by_sim_time: f64,
    pub farthest_past_time_period_by_sim_time: f64,
    pub min_distance_au_sq: f64,
}

impl Ephemeris<const MAX_BODIES: usize, const MAX_DEGREE: usize> {
    pub fn new(snapshot: CelestialBodiesSnapshot<MAX_BODIES>) -> Self {
        let mut ephemeris = Self {
            // for sigle ephemeris instance, the bodies_count is fixed when created and never changed
            //  i guess its possible to switch from vec<> to array[] later
            joint_trajectories: Vec::new(),
            buffer: Vec::new(),
            // all zero at the beginning
            t_latest: 0.0,
            t_earliest: 0.0,
            farthest_time_period_by_sim_time: 100.0,
            farthest_past_time_period_by_sim_time: 10.0,
            dt_by_sim_time: 1.0,
            buffer_interpolation_point_count: 10,
            snapshot,
            min_distance_au_sq: 1.0,

        };
        // push the first snapshot to the buffer
        ephemeris.buffer.push(snapshot);
        ephemeris
    }

    pub fn prolong_future_trajectory(&mut self, t_target: f64) {
        // t_latest is the latest time that can be queried from the trajectory, so we
        // need to repeatly advence until we get enough data for trajectory

        // t_latest must greater than t_target 
        // t_target-t_latest must less than t_farthest
        while self.t_latest <= t_target && t_target - self.t_latest < self.farthest_time_period_by_sim_time {
            self.advance();
        }
        // forget the past trajectory, so the memory usage is not too high
        self.forget_past_trajectory();
    }

    pub fn advance(&mut self) {
       
        for body in self.snapshot.bodies.iter_mut() {
            body.acceleration_by_au_per_sim_time_sq = DVec3::ZERO;
        }


        // n body algorithm here.
        for i in 0..self.snapshot.bodies.len() {
            for j in (i + 1)..self.snapshot.bodies.len() {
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

        for body in self.snapshot.bodies.iter_mut() {
            body.velocity_by_au_per_sim_time += body.acceleration_by_au_per_sim_time_sq * self.dt_by_sim_time;
            body.position_by_au += body.velocity_by_au_per_sim_time * self.dt_by_sim_time;
        }

        self.snapshot.time += self.dt_by_sim_time;
        
        // n body algorithm end
        
        self.buffer.push(self.snapshot.clone());
        if self.buffer.len() as u32 >= self.buffer_interpolation_point_count { // if buffer is full, create a new trajectory
            let trajectory = PiecewiseTrajectory::new(&self.buffer);
            self.joint_trajectories.push(trajectory);

            let last_snapshot = self.buffer.pop().unwrap();
            self.buffer.clear();
            // push the last snapshot back to the buffer, so the interpolation polynomial can be continuous
            self.buffer.push(last_snapshot);
            // "t_latest" is the latest time that can be queried from the trajectory
            self.t_latest = last_snapshot.time;
            // might be better data structure for buffer later
        }
    }

    pub fn get_bodies_position_state(&self, t: f64) -> Option<[DVec3;MAX_BODIES]> {
        // simply give the value of the polynomial at t
        if self.t_earliest <= t && t <= self.t_latest {
            for piecewise_trajectory in self.joint_trajectories.iter() {
                if  piecewise_trajectory.t_start <= t && t <= piecewise_trajectory.t_end {
                    return Some(piecewise_trajectory.get_value(t));
                }
            }   
        }
        return None;
    }

    pub fn forget_past_trajectory(&mut self) {
        // this is a fifo queue, so we can just remove the first element
        // implement better data structure later
        if self.joint_trajectories.len() == 0 {
            return;
        }
        if self.t_latest - self.joint_trajectories[0].t_start > self.farthest_past_time_period_by_sim_time {
            self.t_earliest = self.joint_trajectories[0].t_end;
            self.joint_trajectories.remove(0);
        }
    }
}



