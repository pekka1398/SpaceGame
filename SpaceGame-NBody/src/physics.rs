use glam::DVec3;

// With G=1, Mass=Solar Masses, and Distance=AU, the force calculation is simplified.
const G: f64 = 1.0;

#[derive(Debug, Clone, Copy)]
pub struct Body {
    pub position_au: DVec3,
    pub velocity_au_per_sim_time: DVec3,
    pub acceleration_au_per_sim_time_sq: DVec3,
    pub mass_solar: f64,
    pub id: i32,
}

impl Body {
    pub fn new(position_au: DVec3, velocity_au_per_sim_time: DVec3, mass_solar: f64, id: i32) -> Self {
        Self {
            position_au,
            velocity_au_per_sim_time,
            acceleration_au_per_sim_time_sq: DVec3::ZERO,
            mass_solar,
            id,
        }
    }
}

pub struct Simulation {
    pub bodies: Vec<Body>,
    pub dt_sim_time: f64,
    pub min_distance_au_sq: f64,
}

impl Simulation {
    pub fn new(dt_sim_time: f64, min_distance_au_sq: f64) -> Self {
        Self {
            bodies: Vec::new(),
            dt_sim_time,
            min_distance_au_sq,
        }
    }

    pub fn add_body(&mut self, position_au: DVec3, velocity_au_per_sim_time: DVec3, mass_solar: f64, id: i32) {
        let body = Body::new(position_au, velocity_au_per_sim_time, mass_solar, id);
        self.bodies.push(body);
    }

    pub fn advance(&mut self) {
        for body in self.bodies.iter_mut() {
            body.acceleration_au_per_sim_time_sq = DVec3::ZERO;
        }

        for i in 0..self.bodies.len() {
            for j in (i + 1)..self.bodies.len() {
                let body_i = self.bodies[i];
                let body_j = self.bodies[j];

                let vector_au = body_j.position_au - body_i.position_au;
                let dist_au_sq = vector_au.length_squared().max(self.min_distance_au_sq);

                let force_magnitude = (G * body_i.mass_solar * body_j.mass_solar) / dist_au_sq;
                let force_vector = vector_au.normalize() * force_magnitude;
                
                let accel_i = force_vector / body_i.mass_solar;
                let accel_j = -force_vector / body_j.mass_solar;

                self.bodies[i].acceleration_au_per_sim_time_sq += accel_i;
                self.bodies[j].acceleration_au_per_sim_time_sq += accel_j;
            }
        }

        for body in self.bodies.iter_mut() {
            body.velocity_au_per_sim_time += body.acceleration_au_per_sim_time_sq * self.dt_sim_time;
            body.position_au += body.velocity_au_per_sim_time * self.dt_sim_time;
        }
    }
}
