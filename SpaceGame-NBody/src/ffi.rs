use glam::DVec3;
use super::physics::Simulation;
use std::slice;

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
    pub id: i32,
}

/// Current state of a body, passed from Rust to C#.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct FfiBodyState {
    pub position: FfiVec3,
    pub id: i32,
}

/// Creates a new simulation instance.
/// This function is unsafe because it dereferences raw pointers from the C# side.
///
/// # Arguments
/// * `dt_sim_time`: The time step for each simulation tick, in simulation time units.
///   (1 year = 2*PI simulation time units).
/// * `min_distance_au_sq`: The minimum distance squared in AU, for gravity calculations.
/// * `bodies`: A pointer to an array of initial body states.
///   Velocities are expected in AU per simulation time unit.
///   Masses are expected in Solar Masses.
/// * `len`: The number of bodies in the array.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_create(
    dt_sim_time: f64,
    min_distance_au_sq: f64,
    bodies: *const FfiBodyInit,
    len: u32,
) -> *mut Simulation {
    let mut sim = Simulation::new(dt_sim_time, min_distance_au_sq);
    
    // Unsafe block is required to dereference the raw pointer from C#.
    let bodies_slice = unsafe { slice::from_raw_parts(bodies, len as usize) };
    
    // .into() now works because FfiVec3 is Copy.
    for body_data in bodies_slice {
        sim.add_body(
            body_data.position.into(),
            body_data.velocity.into(),
            body_data.mass,
            body_data.id,
        );
    }
    
    Box::into_raw(Box::new(sim))
}

/// Destroys the simulation instance and frees its memory.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_destroy(sim_ptr: *mut Simulation) {
    if !sim_ptr.is_null() {
        // Unsafe block required to convert raw pointer back to a Box for dropping.
        unsafe { drop(Box::from_raw(sim_ptr)) };
    }
}

/// Advances the simulation by one time step.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_advance_step(sim_ptr: *mut Simulation) {
    // Unsafe block required to dereference the raw pointer.
    if let Some(sim) = unsafe { sim_ptr.as_mut() } {
        sim.advance();
    }
}

/// Gets the current state (ID and position) of all bodies.
/// Positions are returned in AU.
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_body_states(sim_ptr: *mut Simulation, out_states: *mut FfiBodyState, len: u32) {
    // Unsafe block required to dereference the raw pointer.
    if let Some(sim) = unsafe { sim_ptr.as_ref() } {
        let bodies_len = sim.bodies.len();
        let out_len = len as usize;

        if out_len < bodies_len {
            return;
        }

        // Unsafe block required to create a mutable slice from a raw pointer.
        let out_slice = unsafe { slice::from_raw_parts_mut(out_states, bodies_len) };

        for (i, body) in sim.bodies.iter().enumerate() {
            out_slice[i] = FfiBodyState {
                position: body.position_au.into(),
                id: body.id,
            };
        }
    }
}

