use glam::DVec3;
use super::physics::{ Body, SimulationCore};
use std::slice;

use std::panic::{catch_unwind, AssertUnwindSafe};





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
    bodies_ptr: *const FfiBody,
    bodies_count: usize,
    dt: f64,
    min_dist_sq: f64
) -> *mut SimulationCore {

    if bodies_ptr.is_null() {
        return std::ptr::null_mut();
    }
    
    // 安全地讀取 FFI 資料
    let ffi_bodies_slice = unsafe { 
        slice::from_raw_parts(bodies_ptr, bodies_count) 
    };
    
    // 轉換為 Rust Body 類型
    let bodies: Vec<Body> = ffi_bodies_slice.iter()
        .map(|&ffi_body| ffi_body.into())
        .collect();
    
    match std::panic::catch_unwind(|| {
        let sim=SimulationCore::new(&bodies, dt, min_dist_sq);
        sim.unwrap()
    }) {
        Ok(sim) => Box::into_raw(Box::new(sim)),
        Err(_) => {
            eprintln!("simulation_create: Failed to create simulation");
            std::ptr::null_mut()
        }
    }

}

/// Destroys the simulation instance and frees its memory.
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
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_prolong_trajectory(sim_ptr: *mut SimulationCore, t_target: f64) {
    if sim_ptr.is_null() {
        return ;
    }
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
            match std::panic::catch_unwind(AssertUnwindSafe(|| {
                sim.prolong_future_trajectory(t_target)
            })) {
                Ok(_) => (),
                Err(_) => ()
            }
        },
        None => ()
    }

}

/// Queries positions of all bodies at a specific time.
/// 
/// # Arguments
/// * `sim_ptr`: Pointer to simulation instance
/// * `t`: Query time
/// * `out_positions`: Pre-allocated buffer for results
/// * `buffer_capacity`: Size of the output buffer
///
/// # Returns
/// Result containing error code and number of positions written
#[unsafe(no_mangle)]
pub extern "C" fn simulation_get_positions_at_time(
    sim_ptr: *const SimulationCore,
    t: f64,
    out_positions: *mut FfiVec3,
    buffer_capacity: usize,
) -> u64{
    if sim_ptr.is_null() || out_positions.is_null() {
        return 0;
    }
    
    if buffer_capacity == 0 {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => return 0,
    };
    
    let positions = match sim.get_bodies_position_state(t) {
        Some(pos) => pos,
        None => return 0  ,  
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