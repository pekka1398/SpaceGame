use glam::DVec3;
use super::physics::{ Body, SimulationCore};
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
        // 安全地讀取 FFI 資料
        let ffi_bodies_slice = unsafe { 
            slice::from_raw_parts(bodies_ptr, bodies_count) 
        };
        
        // 轉換為 Rust Body 類型
        let bodies: Vec<Body> = ffi_bodies_slice.iter()
            .map(|&ffi_body| ffi_body.into())
            .collect();
        
        // 創建模擬實例，正確處理 Option 返回值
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
/// This is a non-blocking call from the perspective of the game engine, but the
/// work is done synchronously on the thread that calls this function.
///
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - The simulation instance must not be destroyed before this call completes
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_prolong_trajectory(sim_ptr: *mut SimulationCore, t_target: f64) {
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

/// Queries positions of all bodies at a specific time.
/// 
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_positions` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - The output buffer must remain valid during this call
///
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `t`: Query time
/// * `out_positions`: Pre-allocated buffer for results
/// * `buffer_capacity`: Size of the output buffer
///
/// # Returns
/// The number of positions successfully written to the output buffer.
/// Returns 0 if:
/// - Invalid parameters
/// - Query time is outside the simulated range
/// - An error occurs during position calculation
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_positions_at_time(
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
            eprintln!("simulation_get_positions_at_time: Invalid simulation pointer");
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
            eprintln!("simulation_get_positions_at_time: Panic occurred during position query");
            return 0;
        }
    };
    
    let write_count = positions.len().min(buffer_capacity);
    let out_slice = unsafe { 
        slice::from_raw_parts_mut(out_positions, write_count) 
    };
    
    // 安全地複製資料
    for (i, &position) in positions.iter().enumerate().take(write_count) {
        out_slice[i] = position.into();
    }
    
    write_count as u64
}

/// Queries both positions and velocities of all bodies at a specific time.
/// 
/// # Safety
/// - `sim_ptr` must be a valid pointer returned by `simulation_create`
/// - `out_positions` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - `out_velocities` must be a valid pointer to an array with at least `buffer_capacity` elements
/// - Both output buffers must remain valid during this call
///
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `t`: Query time
/// * `out_positions`: Pre-allocated buffer for position results
/// * `out_velocities`: Pre-allocated buffer for velocity results
/// * `buffer_capacity`: Size of both output buffers
///
/// # Returns
/// The number of position/velocity pairs successfully written to the output buffers.
/// Returns 0 if:
/// - Invalid parameters
/// - Query time is outside the simulated range
/// - An error occurs during calculation
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_positions_and_velocities_at_time(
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
            eprintln!("simulation_get_positions_and_velocities_at_time: Invalid simulation pointer");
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
            eprintln!("simulation_get_positions_and_velocities_at_time: Panic occurred during query");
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
    
    // 安全地複製資料
    for i in 0..write_count {
        positions_slice[i] = positions[i].into();
        velocities_slice[i] = velocities[i].into();
    }
    
    write_count as u64
}