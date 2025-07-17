use glam::DVec3;
use super::physics::{Body, Ship, SimulationCore};
use std::slice;
use std::panic::AssertUnwindSafe;

/// C-compatible vector struct for FFI.
/// Now derives Copy and Clone to allow easy copying across the FFI boundary.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct FfiVec3 {
    pub x: f64,
    pub y: f64,
    pub z: f64,
}

impl From<DVec3> for FfiVec3 {
    fn from(v: DVec3) -> Self {
        Self { x: v.x, y: v.y, z: v.z }
    }
}

impl From<FfiVec3> for DVec3 {
    fn from(v: FfiVec3) -> Self {
        Self { x: v.x, y: v.y, z: v.z }
    }
}

/// Initial state for a body, passed from C# to Rust.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct FfiBody {
    pub position: FfiVec3,
    pub velocity: FfiVec3,
    pub mass: f64,
    pub id: u64,
}

impl From<FfiBody> for Body {
    fn from(b: FfiBody) -> Self {
        Body {
            position_by_au: b.position.into(),
            velocity_by_au_per_sim_time: b.velocity.into(),
            mass_by_solar_mass: b.mass,
            id: b.id,
        }
    }
}

impl From<Body> for FfiBody {
    fn from(b: Body) -> Self {
        FfiBody {
            position: b.position_by_au.into(),
            velocity: b.velocity_by_au_per_sim_time.into(),
            mass: b.mass_by_solar_mass,
            id: b.id,
        }
    }
}

impl From<FfiBody> for Ship {
    fn from(b: FfiBody) -> Self {
        Ship {
            position_by_au: b.position.into(),
            velocity_by_au_per_sim_time: b.velocity.into(),
            mass_by_solar_mass: b.mass,
            id: b.id,
            current_time: 0.0, // Will be set by the simulation
        }
    }
}

impl From<Ship> for FfiBody {
    fn from(s: Ship) -> Self {
        FfiBody {
            position: s.position_by_au.into(),
            velocity: s.velocity_by_au_per_sim_time.into(),
            mass: s.mass_by_solar_mass,
            id: s.id,
        }
    }
}

/// Creates a new simulation instance.
///
/// # Safety
/// - `bodies_ptr` must be a valid pointer to an array of `FfiBody` structs
/// - The array must contain exactly `bodies_count` valid elements
/// - The caller is responsible for ensuring the array remains valid during this call
///
/// # Arguments
/// * `bodies_ptr`: A pointer to an array of initial body states.
/// * `bodies_count`: The number of bodies in the array.
/// * `dt`: The time step for each simulation tick.
/// * `min_dist_sq`: The minimum distance squared for gravity calculations.
///
/// # Returns
/// A pointer to the created `SimulationCore` instance, or a null pointer if:
/// - The input parameters are invalid
/// - Memory allocation fails
/// - The simulation creation fails
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_create(
    bodies_ptr: *const FfiBody,
    bodies_count: usize,
    dt: f64,
    min_dist_sq: f64
) -> *mut SimulationCore {
    if bodies_ptr.is_null() || bodies_count == 0 {
        return std::ptr::null_mut();
    }
    
    let result = std::panic::catch_unwind(|| {
        // Safely read FFI data
        let ffi_bodies_slice = unsafe { 
            slice::from_raw_parts(bodies_ptr, bodies_count) 
        };
        
        // Convert to Rust Body types
        let bodies: Vec<Body> = ffi_bodies_slice.iter()
            .map(|&ffi_body| ffi_body.into())
            .collect();
        
        // Create simulation instance, properly handle Option return value
        SimulationCore::new(&bodies, dt, min_dist_sq)
    });
    
    match result {
        Ok(Some(sim)) => Box::into_raw(Box::new(sim)),
        Ok(None) => {
            eprintln!("simulation_create: Failed to create simulation - invalid parameters");
            std::ptr::null_mut()
        },
        Err(_) => {
            eprintln!("simulation_create: Panic occurred during simulation creation");
            std::ptr::null_mut()
        }
    }
}

/// Destroys the simulation instance and frees its memory.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`, or null
/// - The pointer must not be used after calling this function
/// - This function must be called exactly once for each simulation instance
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_destroy(sim_ptr: *mut SimulationCore) {
    if !sim_ptr.is_null() {
        unsafe {
            let _ = Box::from_raw(sim_ptr);
        }
    }
}

/// Commands the simulation to calculate the trajectory up to a target time `t_target`.
/// This affects both celestial bodies and ships.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - The simulation instance must not be destroyed before this call completes
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_prolong_all_trajectory(sim_ptr: *mut SimulationCore, t_target: f64) {
    if sim_ptr.is_null() {
        return;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
            match std::panic::catch_unwind(AssertUnwindSafe(|| {
                sim.prolong_future_trajectory(t_target)
            })) {
                Ok(_) => (),
                Err(_) => {
                    eprintln!("simulation_prolong_trajectory: Panic occurred during trajectory calculation");
                }
            }
        },
        None => {
            eprintln!("simulation_prolong_trajectory: Invalid simulation pointer");
        }
    }
}

/// Queries positions of all celestial bodies at a specific time.
/// 
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_positions` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - The output buffer must remain valid during this call
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_all_celestials_positions_at_time(
    sim_ptr: *const SimulationCore,
    t: f64,
    out_positions: *mut FfiVec3,
    buffer_capacity: usize,
) -> u64 {
    if sim_ptr.is_null() || out_positions.is_null() || buffer_capacity == 0 {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_get_all_celestials_positions_at_time: Invalid simulation pointer");
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        sim.get_bodies_position_state(t)
    });
    
    let positions = match result {
        Ok(Some(pos)) => pos,
        Ok(None) => {
            // Query time is outside simulated range - this is normal, not an error
            return 0;
        },
        Err(_) => {
            eprintln!("simulation_get_all_celestials_positions_at_time: Panic occurred during position query");
            return 0;
        }
    };
    
    let write_count = positions.len().min(buffer_capacity);
    let out_slice = unsafe { 
        slice::from_raw_parts_mut(out_positions, write_count) 
    };
    
    // Safely copy data
    for (i, &position) in positions.iter().enumerate().take(write_count) {
        out_slice[i] = position.into();
    }
    
    write_count as u64
}

/// Queries both positions and velocities of all celestial bodies at a specific time.
/// 
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_positions` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - `out_velocities` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - Both output buffers must remain valid during this call
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_all_celestials_positions_and_velocities_at_time(
    sim_ptr: *const SimulationCore,
    t: f64,
    out_positions: *mut FfiVec3,
    out_velocities: *mut FfiVec3,
    buffer_capacity: usize,
) -> u64 {
    if sim_ptr.is_null() || out_positions.is_null() || out_velocities.is_null() || buffer_capacity == 0 {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_get_all_celestials_positions_and_velocities_at_time: Invalid simulation pointer");
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        sim.get_bodies_position_and_velocity_state(t)
    });
    
    let (positions, velocities) = match result {
        Ok(Some((pos, vel))) => (pos, vel),
        Ok(None) => {
            // Query time is outside simulated range - this is normal, not an error
            return 0;
        },
        Err(_) => {
            eprintln!("simulation_get_all_celestials_positions_and_velocities_at_time: Panic occurred during query");
            return 0;
        }
    };
    
    let write_count = positions.len().min(buffer_capacity);
    let positions_slice = unsafe { 
        slice::from_raw_parts_mut(out_positions, write_count) 
    };
    let velocities_slice = unsafe { 
        slice::from_raw_parts_mut(out_velocities, write_count) 
    };
    
    // Safely copy data
    for i in 0..write_count {
        positions_slice[i] = positions[i].into();
        velocities_slice[i] = velocities[i].into();
    }
    
    write_count as u64
}

/// Adds a new ship to the simulation.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// 
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `ship`: Initial ship state
///
/// # Returns
/// The unique ID assigned to the ship, or 0 if the operation failed
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_add_ship(
    sim_ptr: *mut SimulationCore, 
    ship: FfiBody
) -> u64 {
    if sim_ptr.is_null() {
        return 0;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
            match std::panic::catch_unwind(AssertUnwindSafe(|| {
                let rust_ship: Ship = ship.into();
                sim.add_ship(rust_ship)
            })) {
                Ok(ship_id) => ship_id,
                Err(_) => {
                    eprintln!("simulation_add_ship: Panic occurred during ship addition");
                    0
                }
            }
        },
        None => {
            eprintln!("simulation_add_ship: Invalid simulation pointer");
            0
        }
    }
}

/// Removes a ship from the simulation.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// 
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `ship_id`: ID of the ship to remove
///
/// # Returns
/// 1 if the ship was successfully removed, 0 if the ship was not found or an error occurred
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_remove_ship(
    sim_ptr: *mut SimulationCore, 
    ship_id: u64
) -> u32 {
    if sim_ptr.is_null() {
        return 0;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
            match std::panic::catch_unwind(AssertUnwindSafe(|| {
                sim.remove_ship(ship_id)
            })) {
                Ok(success) => if success { 1 } else { 0 },
                Err(_) => {
                    eprintln!("simulation_remove_ship: Panic occurred during ship removal");
                    0
                }
            }
        },
        None => {
            eprintln!("simulation_remove_ship: Invalid simulation pointer");
            0
        }
    }
}

/// Gets the current number of ships in the simulation.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
///
/// # Returns
/// The number of ships currently in the simulation, or 0 if an error occurred
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_ship_count(sim_ptr: *const SimulationCore) -> u32 {
    if sim_ptr.is_null() {
        return 0;
    }
    
    match unsafe { sim_ptr.as_ref() } {
        Some(sim) => sim.get_ship_count() as u32,
        None => {
            eprintln!("simulation_get_ship_count: Invalid simulation pointer");
            0
        }
    }
}

/// Queries the position and velocity of a specific ship at a given time.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_position` must be a valid pointer to an `FfiVec3` struct
/// - `out_velocity` must be a valid pointer to an `FfiVec3` struct
/// 
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `ship_id`: ID of the ship to query
/// * `t`: Query time
/// * `out_position`: Pointer to output position
/// * `out_velocity`: Pointer to output velocity
///
/// # Returns
/// 1 if the query was successful, 0 if the ship was not found, time is out of range, or an error occurred
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_single_ship_position_and_velocity_at_time(
    sim_ptr: *const SimulationCore,
    ship_id: u64,
    t: f64,
    out_position: *mut FfiVec3,
    out_velocity: *mut FfiVec3,
) -> u32 {
    if sim_ptr.is_null() || out_position.is_null() || out_velocity.is_null() {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_get_single_ship_position_and_velocity_at_time: Invalid simulation pointer");
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        sim.get_single_ship_position_and_velocity_state(t, ship_id)
    });
    
    let (position, velocity) = match result {
        Ok(Some((pos, vel))) => (pos, vel),
        Ok(None) => {
            // Ship not found or query time is outside simulated range
            return 0;
        },
        Err(_) => {
            eprintln!("simulation_get_single_ship_position_and_velocity_at_time: Panic occurred during query");
            return 0;
        }
    };
    
    unsafe {
        *out_position = position.into();
        *out_velocity = velocity.into();
    }
    
    1
}

/// Queries positions and velocities of all ships at a specific time.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_positions` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - `out_velocities` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - `out_ship_ids` must be a valid pointer to an array with at least `buffer_capacity` elements (optional, can be null)
/// - All output buffers must remain valid during this call
///
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `t`: Query time
/// * `out_positions`: Pre-allocated buffer for position results
/// * `out_velocities`: Pre-allocated buffer for velocity results
/// * `out_ship_ids`: Pre-allocated buffer for ship IDs (can be null if not needed)
/// * `buffer_capacity`: Size of all output buffers
///
/// # Returns
/// The number of ships with successful queries written to the output buffers.
/// Returns 0 if:
/// - Invalid parameters
/// - Query time is outside the simulated range for all ships
/// - An error occurs during calculation
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_all_ships_positions_and_velocities_at_time(
    sim_ptr: *const SimulationCore,
    t: f64,
    out_positions: *mut FfiVec3,
    out_velocities: *mut FfiVec3,
    out_ship_ids: *mut u64, // Can be null if IDs are not needed
    buffer_capacity: usize,
) -> u64 {
    if sim_ptr.is_null() || out_positions.is_null() || out_velocities.is_null() || buffer_capacity == 0 {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_get_all_ships_positions_and_velocities_at_time: Invalid simulation pointer");
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        // Query all ships at once using the new method
        let ship_results = sim.get_all_ships_positions_and_velocities_at_time(t);
        
        let mut positions: Vec<DVec3> = Vec::new();
        let mut velocities: Vec<DVec3> = Vec::new();
        let mut ship_ids: Vec<u64> = Vec::new();
        
        // Collect successful queries
        for (ship_id, result) in ship_results {
            if let Some((position, velocity)) = result {
                positions.push(position);
                velocities.push(velocity);
                ship_ids.push(ship_id);
            }
        }
        
        (positions, velocities, ship_ids)
    });
    
    let (positions, velocities, ship_ids) = match result {
        Ok(data) => data,
        Err(_) => {
            eprintln!("simulation_get_all_ships_positions_and_velocities_at_time: Panic occurred during query");
            return 0;
        }
    };
    
    let write_count = positions.len().min(buffer_capacity);
    let positions_slice = unsafe { 
        slice::from_raw_parts_mut(out_positions, write_count) 
    };
    let velocities_slice = unsafe { 
        slice::from_raw_parts_mut(out_velocities, write_count) 
    };
    
    // Copy position and velocity data
    for i in 0..write_count {
        positions_slice[i] = positions[i].into();
        velocities_slice[i] = velocities[i].into();
    }
    
    // Copy ship IDs if requested
    if !out_ship_ids.is_null() {
        let ship_ids_slice = unsafe { 
            slice::from_raw_parts_mut(out_ship_ids, write_count) 
        };
        for i in 0..write_count {
            ship_ids_slice[i] = ship_ids[i];
        }
    }
    
    write_count as u64
}