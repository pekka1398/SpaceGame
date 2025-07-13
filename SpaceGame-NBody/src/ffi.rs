use glam::DVec3;
use super::physics::{ Body, Simulation};
use std::{slice, panic};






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
pub struct FfiBodyInit {
    pub position: FfiVec3,
    pub velocity: FfiVec3,
    pub mass: f64,
    pub id: u64,
}

impl From<FfiBodyInit> for Body {
    fn from(b: FfiBodyInit) -> Self {
        Self { position_by_au: b.position.into(), velocity_by_au_per_sim_time: b.velocity.into(), acceleration_by_au_per_sim_time_sq: DVec3::ZERO, mass_by_solar_mass: b.mass, id: b.id }
    }
}



/// # Arguments
/// * `dt_sim_time`: The time step for each simulation tick.
/// * `min_distance_au_sq`: The minimum distance squared for gravity calculations.
/// * `bodies`: A pointer to an array of initial body states.
/// * `len`: The number of bodies in the array.
///
/// # Returns
/// A pointer to the created `Simulation` instance, or a null pointer if the
/// number of bodies exceeds the maximum supported capacity.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_create(
    dt_sim_time: f64,
    min_distance_au_sq: f64,
    bodies: *const FfiBodyInit,
    len: u64,
) -> *mut Simulation {

    if bodies.is_null() {
        return std::ptr::null_mut();
    }
    let ffi_bodies_slice = unsafe { slice::from_raw_parts(bodies, len as usize) };
    let bodies_boxed: Box<[Body]> = ffi_bodies_slice
    .iter()
    .map(|ffi_body| Body::from(*ffi_body))
    .collect();

    if let Some(sim) = Simulation::new(&bodies_boxed, dt_sim_time, min_distance_au_sq,len as usize) {
        Box::into_raw(Box::new(sim))  // 創建 *mut Simulation
    } else {
        std::ptr::null_mut()
    }
 
}

/// Destroys the simulation instance and frees its memory.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_destroy(sim_ptr: *mut Simulation) {
    eprintln!("Rust FFI: Entering simulation_destroy...");
    let result = panic::catch_unwind(|| {
        if sim_ptr.is_null() {
            eprintln!("Rust FFI Warning: simulation_destroy received null sim_ptr.");
            return;
        }
        unsafe { drop(Box::from_raw(sim_ptr)) };
        eprintln!("Rust FFI Debug: Simulation destroyed successfully.");
    });
    if let Err(e) = result {
        let err_msg = if let Some(s) = e.downcast_ref::<&str>() {
            *s
        } else if let Some(s) = e.downcast_ref::<String>() {
            s
        } else {
            "Unknown panic occurred in simulation_destroy"
        };
        eprintln!("Rust FFI Panic: Caught a panic in simulation_destroy: {}", err_msg);
    }
}

/// Commands the simulation to calculate the trajectory up to a target time `t_target`.
/// This is a non-blocking call from the perspective of the game engine, but the
/// work is done synchronously on the thread that calls this function.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_prolong_trajectory(sim_ptr: *mut Simulation, t_target: f64) {
    // eprintln!("Rust FFI: Entering simulation_prolong_trajectory (target: {})..."); // This might be too noisy
    let result = panic::catch_unwind(|| {
        if sim_ptr.is_null() {
            eprintln!("Rust FFI Error: simulation_prolong_trajectory received null sim_ptr.");
            return;
        }
        if let Some(sim) = unsafe { sim_ptr.as_mut() } {
            sim.prolong_future_trajectory(t_target);
            // eprintln!("Rust FFI Debug: Trajectory prolonged successfully to {}.", t_target); // This might be too noisy
        } else {
            eprintln!("Rust FFI Error: simulation_prolong_trajectory failed to dereference sim_ptr.");
        }
    });
    if let Err(e) = result {
        let err_msg = if let Some(s) = e.downcast_ref::<&str>() {
            *s
        } else if let Some(s) = e.downcast_ref::<String>() {
            s
        } else {
            "Unknown panic occurred in simulation_prolong_trajectory"
        };
        eprintln!("Rust FFI Panic: Caught a panic in simulation_prolong_trajectory: {}", err_msg);
    }
}

/// Queries the state of all bodies at a specific time `t`.
/// This function interpolates the pre-calculated trajectory to find the positions.
///
/// # Arguments
/// * `sim_ptr`: Pointer to the simulation instance.
/// * `t`: The absolute simulation time to query.
/// * `out_states`: A pre-allocated C# buffer to write the results into.
/// * `len`: The capacity of the `out_states` buffer.
///
/// # Returns
/// The number of body states written to the buffer. Returns 0 if the query time
/// is outside the calculated trajectory bounds.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_positions_at_time(
    sim_ptr: *mut Simulation,
    t: f64,
    out_states: *mut FfiVec3,
    len: u64,
) -> u64 {
    // eprintln!("Rust FFI: Entering simulation_get_positions_at_time (time: {})..."); // This might be too noisy
    let result = panic::catch_unwind(|| {
        if sim_ptr.is_null() {
            eprintln!("Rust FFI Error: simulation_get_positions_at_time received null sim_ptr.");
            return 0;
        }
        if out_states.is_null() || len == 0 {
            eprintln!("Rust FFI Error: simulation_get_positions_at_time received null out_states pointer or zero length.");
            return 0;
        }

        if let Some(sim) = unsafe { sim_ptr.as_ref() } {
            if let Some(positions) = sim.get_bodies_position_state(t) {
                let count = positions.len().min(len as usize);
                let out_slice = unsafe { slice::from_raw_parts_mut(out_states, count) };
                for i in 0..count {
                    out_slice[i] = positions[i].into();
                }
                // eprintln!("Rust FFI Debug: get_positions_at_time returned {} positions.", count); // This might be too noisy
                return count as u64;
            } else {
                // eprintln!("Rust FFI Debug: get_bodies_position_state returned None for time {}. This is expected if time is out of range.", t); // This might be too noisy
                return 0; // Time is outside calculated trajectory bounds
            }
        } else {
            eprintln!("Rust FFI Error: simulation_get_positions_at_time failed to dereference sim_ptr.");
            return 0;
        }
    });

    match result {
        Ok(count) => count,
        Err(e) => {
            let err_msg = if let Some(s) = e.downcast_ref::<&str>() {
                *s
            } else if let Some(s) = e.downcast_ref::<String>() {
                s
            } else {
                "Unknown panic occurred in simulation_get_positions_at_time"
            };
            eprintln!("Rust FFI Panic: Caught a panic in simulation_get_positions_at_time: {}", err_msg);
            0
        }
    }
}

