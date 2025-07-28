use glam::DVec3;
use std::fs::OpenOptions;
use std::io::Write;

// Gravitational constant (same as in physics.rs)
const G: f64 = 1.0;

// Helper function to log debug messages to file
fn debug_log(message: &str) {
    if let Ok(mut file) = OpenOptions::new()
        .create(true)
        .append(true)
        .open("rust_debug.log")
    {
        let _ = writeln!(file, "[ORBIT_ANALYSIS] {}", message);
    }
}

/// Orbital analysis module for calculating orbital elements and determining central bodies
/// This module implements the osculating elements approach used by Principia mod

/// Find the central body (primary gravitational influence) for a given position and velocity
/// Uses osculating elements approach: finds the celestial body that would give the shortest orbital period
/// if it were the only gravitational influence
/// 
/// # Arguments
/// * `ship_position` - Position of the ship in AU
/// * `ship_velocity` - Velocity of the ship in AU/sim_time
/// * `body_positions` - Positions of all celestial bodies in AU
/// * `body_velocities` - Velocities of all celestial bodies in AU/sim_time  
/// * `body_masses` - Masses of all celestial bodies in solar masses
/// * `body_ids` - IDs of all celestial bodies
/// 
/// # Returns
/// * `Some(body_id)` - ID of the central body with shortest osculating period
/// * `None` - If no valid central body found (all hyperbolic trajectories)
pub fn find_central_body(
    ship_position: DVec3,
    ship_velocity: DVec3,
    body_positions: &[DVec3],
    body_velocities: &[DVec3],
    body_masses: &[f64],
    body_ids: &[u64],
) -> Option<u64> {
    let mut shortest_period = f64::INFINITY;
    let mut central_body_id = None;
    
    // debug_log(&format!("find_central_body called with {} bodies", body_positions.len()));
    // debug_log(&format!("ship_position = ({:.6}, {:.6}, {:.6})", ship_position.x, ship_position.y, ship_position.z));
    // debug_log(&format!("ship_velocity = ({:.6}, {:.6}, {:.6})", ship_velocity.x, ship_velocity.y, ship_velocity.z));
    
    // Check each celestial body to find which gives the shortest osculating orbital period
    for i in 0..body_positions.len() {
        // Calculate relative position and velocity vectors (ship relative to body)
        let relative_position = ship_position - body_positions[i];
        let relative_velocity = ship_velocity - body_velocities[i];
        
        // debug_log(&format!("Body {} (ID={}): mass={:.6}, pos=({:.6}, {:.6}, {:.6})", 
        //          i, body_ids[i], body_masses[i], body_positions[i].x, body_positions[i].y, body_positions[i].z));
        // debug_log(&format!("Relative pos=({:.6}, {:.6}, {:.6}), vel=({:.6}, {:.6}, {:.6})", 
        //          relative_position.x, relative_position.y, relative_position.z,
        //          relative_velocity.x, relative_velocity.y, relative_velocity.z));
        
        // Calculate osculating orbital period using two-body mechanics
        if let Some(period) = calculate_osculating_period(
            relative_position,
            relative_velocity,
            body_masses[i]
        ) {
            // debug_log(&format!("Body {} has orbital period: {:.6}", body_ids[i], period));
            if period < shortest_period {
                shortest_period = period;
                central_body_id = Some(body_ids[i]);
                // debug_log(&format!("New shortest period: {:.6} for body {}", period, body_ids[i]));
            }
        } else {
            // debug_log(&format!("Body {} has hyperbolic trajectory (no period)", body_ids[i]));
        }
    }
    
    if let Some(id) = central_body_id {
        // debug_log(&format!("Selected central body: {} with period: {:.6}", id, shortest_period));
    } else {
        // debug_log("No elliptical orbits found - using distance-based fallback");
        // Fallback: find closest celestial body when all trajectories are hyperbolic
        central_body_id = find_closest_body(ship_position, body_positions, body_ids);
        if let Some(id) = central_body_id {
            // debug_log(&format!("Fallback selected closest body: {}", id));
        } else {
            // debug_log("No bodies available for fallback");
        }
    }
    
    central_body_id
}

/// Calculate osculating orbital period for a two-body system
/// Returns None for hyperbolic/escape trajectories
/// 
/// # Arguments
/// * `position` - Relative position vector (ship relative to primary body)
/// * `velocity` - Relative velocity vector (ship relative to primary body)
/// * `primary_mass` - Mass of the primary body in solar masses
/// 
/// # Returns
/// * `Some(period)` - Orbital period in sim_time units for elliptical orbits
/// * `None` - For hyperbolic or parabolic trajectories
pub fn calculate_osculating_period(position: DVec3, velocity: DVec3, primary_mass: f64) -> Option<f64> {
    let r = position.length();
    let v_squared = velocity.length_squared();
    
    // debug_log(&format!("calculate_osculating_period: r={:.6}, v²={:.6}, mass={:.6}", r, v_squared, primary_mass));
    
    // Avoid division by zero or very small distances
    if r < 1e-10 {
        // debug_log(&format!("Rejected: distance too small (r={:.6})", r));
        return None;
    }
    

    let mu = G * primary_mass;
    let specific_energy = v_squared / 2.0 - mu / r;
    
    // debug_log(&format!("mu={:.6}, specific_energy={:.6}", mu, specific_energy));
    
    // For elliptical orbits, specific energy must be negative
    if specific_energy >= 0.0 {
        // debug_log(&format!("Rejected: hyperbolic trajectory (specific_energy={:.6} >= 0)", specific_energy));
        // Hyperbolic or parabolic trajectory - no meaningful period
        return None;
    }

    let semi_major_axis = -mu / (2.0 * specific_energy);
    
    // debug_log(&format!("semi_major_axis={:.6}", semi_major_axis));
    
    // Semi-major axis must be positive for elliptical orbits
    if semi_major_axis <= 0.0 {
        // debug_log(&format!("Rejected: negative semi-major axis (a={:.6})", semi_major_axis));
        return None;
    }

    let period = 2.0 * std::f64::consts::PI * (semi_major_axis.powi(3) / mu).sqrt();
    
    // debug_log(&format!("Calculated period={:.6}", period));
    
    Some(period)
}

/// Fallback function: find closest celestial body when all trajectories are hyperbolic
/// This ensures we always have a reference frame for highly accelerating ships
fn find_closest_body(
    ship_position: DVec3,
    body_positions: &[DVec3],
    body_ids: &[u64],
) -> Option<u64> {
    if body_positions.is_empty() {
        return None;
    }
    
    let mut shortest_distance = f64::INFINITY;
    let mut closest_body_id = None;
    
    for i in 0..body_positions.len() {
        let distance = (ship_position - body_positions[i]).length();
        if distance < shortest_distance {
            shortest_distance = distance;
            closest_body_id = Some(body_ids[i]);
        }
    }
    
    // debug_log(&format!("Closest body distance: {:.6} AU", shortest_distance));
    closest_body_id
}

/// Calculate full osculating orbital elements for detailed analysis
/// This is more expensive than just finding the central body
#[derive(Debug, Clone)]
pub struct OsculatingElements {
    pub semi_major_axis: f64,           // a (AU)
    pub eccentricity: f64,              // e (dimensionless)
    pub inclination: f64,               // i (radians)
    pub longitude_of_ascending_node: f64, // (radians)
    pub argument_of_periapsis: f64,     // (radians)
    pub mean_anomaly: f64,              // M (radians)
    pub period: f64,                    // T (sim_time units)
    pub primary_body_id: u64,           // ID of the central body
}

/// Calculate complete osculating orbital elements (expensive operation)
/// This should only be called when detailed orbital analysis is needed
pub fn calculate_osculating_elements(
    ship_position: DVec3,
    ship_velocity: DVec3,
    primary_position: DVec3,
    primary_velocity: DVec3,
    primary_mass: f64,
    primary_id: u64,
) -> Option<OsculatingElements> {
    // Calculate relative vectors
    let r_vec = ship_position - primary_position;
    let v_vec = ship_velocity - primary_velocity;
    
    let r = r_vec.length();
    let v = v_vec.length();
    
    if r < 1e-10 {
        return None;
    }
    
    let mu = G * primary_mass;
    
    // Specific energy
    let specific_energy = v * v / 2.0 - mu / r;
    if specific_energy >= 0.0 {
        return None; // Hyperbolic orbit
    }
    
    // Semi-major axis
    let a = -mu / (2.0 * specific_energy);
    
    // Angular momentum vector
    let h_vec = r_vec.cross(v_vec);
    let h = h_vec.length();
    
    // Eccentricity vector
    let e_vec = ((v * v - mu / r) * r_vec - r_vec.dot(v_vec) * v_vec) / mu;
    let e = e_vec.length();
    
    // Inclination
    let i = (h_vec.z / h).acos();
    
    // Node vector (intersection of orbital plane with reference plane)
    let n_vec = DVec3::new(-h_vec.y, h_vec.x, 0.0);
    let n = n_vec.length();
    
    // Longitude of ascending node
    let omega = if n > 1e-10 {
        let omega_raw = (n_vec.x / n).acos();
        if n_vec.y < 0.0 { 2.0 * std::f64::consts::PI - omega_raw } else { omega_raw }
    } else {
        0.0 // Undefined for equatorial orbits
    };
    
    // Argument of periapsis
    let w = if n > 1e-10 && e > 1e-10 {
        let w_raw = (n_vec.dot(e_vec) / (n * e)).acos();
        if e_vec.z < 0.0 { 2.0 * std::f64::consts::PI - w_raw } else { w_raw }
    } else {
        0.0 // Undefined for circular or equatorial orbits
    };
    
    // True anomaly
    let nu = if e > 1e-10 {
        let nu_raw = (e_vec.dot(r_vec) / (e * r)).acos();
        if r_vec.dot(v_vec) < 0.0 { 2.0 * std::f64::consts::PI - nu_raw } else { nu_raw }
    } else {
        // For circular orbits, measure from ascending node
        if n > 1e-10 {
            let nu_raw = (n_vec.dot(r_vec) / (n * r)).acos();
            if r_vec.z < 0.0 { 2.0 * std::f64::consts::PI - nu_raw } else { nu_raw }
        } else {
            r_vec.y.atan2(r_vec.x) // Measure from x-axis for equatorial circular orbits
        }
    };
    
    // Eccentric anomaly
    let eccentric_anomaly = 2.0 * ((((1.0 - e) / (1.0 + e)).sqrt() * (nu / 2.0).tan()).atan());
    
    // Mean anomaly
    let mean_anomaly = eccentric_anomaly - e * eccentric_anomaly.sin();
    
    // Period
    let period = 2.0 * std::f64::consts::PI * (a.powi(3) / mu).sqrt();
    
    Some(OsculatingElements {
        semi_major_axis: a,
        eccentricity: e,
        inclination: i,
        longitude_of_ascending_node: omega,
        argument_of_periapsis: w,
        mean_anomaly,
        period,
        primary_body_id: primary_id,
    })
}