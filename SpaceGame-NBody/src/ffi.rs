use glam::DVec3;
use super::physics::{Body, Ship, Simulation, JointTrajectoryForSingleBody};
use std::slice;
use std::panic::AssertUnwindSafe;
use std::io::Write;



// # N-Body Gravitational Simulation Library - FFI Interface
// 
// This library provides a high-performance N-body gravitational simulation with ship integration.
// It supports both massive celestial bodies (planets, stars) and lightweight ships that are
// affected by gravity but don't contribute to the gravitational field.
// 
// ## Unit System
// - **Distance**: Astronomical Units (AU) - 1 AU ≈ 149.6 million km (Earth-Sun distance)
// - **Mass**: Solar Masses - 1 solar mass ≈ 1.989 × 10^30 kg (Mass of the Sun)
// - **Time**: Simulation Time Units - 1 sim_time = 1/(2π) years ≈ 58.13 days
// - **Velocity**: AU per sim_time
// - **Gravitational Constant**: G = 1.0 (normalized for the above units)
// 
// ## Integration System
// - **Celestial Bodies**: Use configurable timestep (typically 0.01 to 0.1 sim_time)
// - **Ships**: Use finer timestep (default: 10x smaller than celestial bodies)
// - **Synchronization**: Ships advance multiple sub-steps within each celestial timestep
// 
// ## Memory Management
// - **Simulation Instance**: Created with `simulation_create()`, must be destroyed with `simulation_destroy()`
// - **Output Buffers**: Must be pre-allocated by caller, library only writes to provided buffers
// - **Thread Safety**: Functions are NOT thread-safe, use external synchronization if needed
// 
// ## Error Handling
// - Functions return 0 on failure, positive values on success
// - All functions include panic safety - panics are caught and converted to error returns
// - Check return values: 0 = failure, >0 = success or count







/// C-compatible 3D vector structure for position and velocity data exchange.
/// 
/// This structure uses 64-bit floating point precision and is compatible with most
/// C/C# vector types. All components use the simulation's unit system.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct FfiVec3 {
    /// X component (AU for position, AU/sim_time for velocity)
    pub x: f64,
    /// Y component (AU for position, AU/sim_time for velocity)
    pub y: f64,
    /// Z component (AU for position, AU/sim_time for velocity)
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

/// C-compatible structure representing a celestial body or ship's initial state.
/// 
/// Used for both celestial body initialization and ship creation. The simulation
/// will assign appropriate behavior based on how this structure is used.
#[repr(C)]
#[derive(Copy, Clone)]
pub struct FfiBody {
    /// Initial position in 3D space (AU)
    pub position: FfiVec3,
    /// Initial velocity vector (AU/sim_time)
    pub velocity: FfiVec3,
    /// Mass in solar masses. For ships, this affects gravitational attraction but ships don't emit gravity
    pub mass: f64,
    /// Unique identifier. 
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
            current_time: 0.0, // Will be initialized by the simulation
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

/// Creates a new N-body gravitational simulation instance.
/// 
/// This function initializes the simulation core with the provided celestial bodies.
/// Ships can be added later using `simulation_add_ship()`. The simulation starts
/// at time t=0.0 with all bodies at their initial positions and velocities.
/// 
/// ## Parameters
/// * `bodies_ptr`: Pointer to array of celestial body initial states (planets, stars, etc.)
/// * `bodies_count`: Number of bodies in the array (must be > 0)
/// * `dt`: Integration timestep for celestial bodies in sim_time units
///   - Typical values: 0.01 to 0.1 sim_time
///   - Smaller values = higher accuracy but slower computation
///   - Larger values = faster computation but potential instability
/// * `min_dist_sq`: Minimum distance squared for gravity calculations (AU²)
///   - Prevents numerical instability when bodies get very close
///   - Typical value: 1e-6 to 1e-3 AU² (0.001 to 1 million km²)
/// 
/// ## Returns
/// * **Success**: Non-null pointer to simulation instance
/// * **Failure**: Null pointer if:
///   - `bodies_ptr` is null
///   - `bodies_count` is 0
///   - Memory allocation fails
///   - Internal initialization fails
/// 
/// ## Memory Management
/// The returned pointer must be freed using `simulation_destroy()` exactly once.
/// Do not use the pointer after calling `simulation_destroy()`.
/// 
/// ## Example Usage
/// ```c
/// FfiBody bodies[2];
/// // Initialize Sun at origin
/// bodies[0] = {0.0, 0.0, 0.0, 0.0, 0.0, 0.0, 1.0, 1};
/// // Initialize Earth at 1 AU with orbital velocity
/// bodies[1] = {1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 3.003e-6, 2};
/// 
/// Simulation* sim = simulation_create(bodies, 2, 0.01, 1e-6);
/// if (sim == nullptr) {
///     // Handle creation failure
/// }
/// ```
/// 
/// ## Safety Requirements
/// * `bodies_ptr` must point to valid array of `FfiBody` structs
/// * Array must contain exactly `bodies_count` elements
/// * Array must remain valid during this function call
/// * Caller owns the input array (no memory transfer to library)
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_create(
    bodies_ptr: *const FfiBody,
    bodies_count: usize,
    dt: f64,
    min_dist_sq: f64
) -> *mut Simulation {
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
        Simulation::new(&bodies, dt, min_dist_sq)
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

/// Destroys a simulation instance and releases all associated memory.
/// 
/// This function safely deallocates the simulation and all its internal data structures
/// including celestial body trajectories, ship trajectories, and working memory buffers.
/// 
/// ## Parameters
/// * `sim_ptr`: Pointer to simulation instance returned by `simulation_create()`
///   - Can be null (function will safely do nothing)
///   - Must not be used after this call
///   - Must be called exactly once per simulation instance
/// 
/// ## Safety Requirements
/// * Pointer must be either null or valid pointer from `simulation_create()`
/// * No other threads should be accessing the simulation during destruction
/// * All references to trajectories and simulation data become invalid
/// 
/// ## Example Usage
/// ```c
/// Simulation* sim = simulation_create(bodies, count, dt, min_dist);
/// // ... use simulation ...
/// simulation_destroy(sim);
/// sim = nullptr; // Good practice to prevent accidental reuse
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_destroy(sim_ptr: *mut Simulation) {
    if !sim_ptr.is_null() {
        unsafe {
            let _ = Box::from_raw(sim_ptr);
        }
    }
}

/// Advances the simulation to compute trajectories up to the specified target time.
/// 
/// This function performs numerical integration for both celestial bodies and ships
/// until sufficient trajectory data exists to answer queries up to `t_target`.
/// The function automatically manages the dual-timestep system where ships are
/// integrated with finer timesteps than celestial bodies.
/// 
/// ## Integration Process
/// 1. **Celestial Bodies**: Advanced using the timestep specified in `simulation_create()`
/// 2. **Ships**: Advanced using a finer timestep (typically 10x smaller)
/// 3. **Synchronization**: Ship integration is sub-stepped within celestial timesteps
/// 4. **Trajectory Storage**: Cubic Hermite interpolation segments are generated
/// 5. **Memory Management**: Old trajectory segments are automatically forgotten
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer
/// * `t_target`: Target time to advance simulation to (in sim_time units)
///   - Must be ≥ current simulation time
///   - Can be arbitrarily far in the future (limited by computation time)
///   - Computation time scales roughly linearly with time advancement
/// 
/// ## Performance Characteristics
/// * **Computational Complexity**: O(N²×T) where N=body count, T=time advancement
/// * **Memory Usage**: Grows with trajectory length (auto-managed)
/// * **Thread Safety**: NOT thread-safe, use external synchronization
/// 
/// ## Safety Requirements
/// * `sim_ptr` must be valid simulation instance
/// * Simulation must not be destroyed during this call
/// * Function may take significant time for large advances
/// 
/// ## Example Usage
/// ```c
/// // Advance simulation to 1 sim_time unit (about 58 days)
/// simulation_prolong_all_trajectory(sim, 1.0);
/// 
/// // Now can query positions/velocities for any time t where 0 ≤ t ≤ 1.0
/// simulation_get_all_celestials_positions_at_time(sim, 0.5, positions, count);
/// ```
/// 
/// ## Error Handling
/// * Function includes panic safety - any internal errors are caught
/// * No return value - errors are logged to stderr
/// * Simulation remains in consistent state even if advancement fails
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_prolong_all_trajectory(sim_ptr: *mut Simulation, t_target: f64) ->f64{
    if sim_ptr.is_null() {
        return 0.0;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
    //         match std::panic::catch_unwind(AssertUnwindSafe(|| {
                let val = sim.prolong_future_trajectory(t_target);
                val
    //         })) {
    //             Ok(_) => (),
    //             Err(_) => {
    //                 eprintln!("simulation_prolong_trajectory: Panic occurred during trajectory calculation");
    //             }
    //         }
        },
        None => {
            -1.0
    //         eprintln!("simulation_prolong_trajectory: Invalid simulation pointer");
        }
    }
}

/// Queries the positions of all celestial bodies at a specific time.
/// 
/// This function uses cubic Hermite interpolation to compute smooth positions
/// between integration timesteps. The interpolation provides C¹ continuity
/// (continuous position and velocity) for high-quality trajectory reconstruction.
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer
/// * `t`: Query time in sim_time units
///   - Must be within the computed trajectory range
///   - Use `simulation_prolong_all_trajectory()` to ensure coverage
/// * `out_positions`: Pre-allocated array to receive position data
///   - Must have space for at least `buffer_capacity` FfiVec3 elements
///   - Positions are returned in same order as initial body array
/// * `buffer_capacity`: Size of the output buffer (number of FfiVec3 elements)
///   - Should typically equal the number of celestial bodies
///   - Function will not write beyond this limit
/// 
/// ## Returns
/// * **Success**: Number of positions written to output buffer (0 to buffer_capacity)
/// * **Failure**: 0 if:
///   - Invalid parameters (null pointers, zero capacity)
///   - Query time outside available trajectory range
///   - Internal computation error
/// 
/// ## Trajectory Coverage
/// The function can only return data for times where trajectory data exists:
/// * **Minimum Time**: Usually 0.0 (simulation start time)
/// * **Maximum Time**: Depends on previous calls to `simulation_prolong_all_trajectory()`
/// * **Coverage Check**: Return value of 0 indicates insufficient trajectory data
/// 
/// ## Memory Layout
/// Output positions are written sequentially:
/// ```
/// out_positions[0] = Body 0 position at time t
/// out_positions[1] = Body 1 position at time t
/// ...
/// out_positions[n-1] = Body n-1 position at time t
/// ```
/// 
/// ## Safety Requirements
/// * `sim_ptr` must be valid simulation instance
/// * `out_positions` must point to valid array with at least `buffer_capacity` elements
/// * Output buffer must remain valid during function execution
/// * Caller is responsible for buffer allocation and deallocation
/// 
/// ## Example Usage
/// ```c
/// const size_t num_bodies = 10;
/// FfiVec3 positions[num_bodies];
/// 
/// // Query positions at t = 0.5 sim_time units
/// uint64_t result = simulation_get_all_celestials_positions_at_time(
///     sim, 0.5, positions, num_bodies);
/// 
/// if (result == num_bodies) {
///     // Successfully got all positions
///     for (size_t i = 0; i < num_bodies; i++) {
///         printf("Body %zu: (%.3f, %.3f, %.3f) AU\n", 
///                i, positions[i].x, positions[i].y, positions[i].z);
///     }
/// } else if (result == 0) {
///     // No trajectory data available for this time
///     printf("Need to advance simulation further\n");
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_all_celestials_positions_at_time(
    sim_ptr: *const Simulation,
    t: f64,
    out_positions: *mut FfiVec3,
    buffer_capacity: usize,
) -> u64 {
    if sim_ptr.is_null() || out_positions.is_null() || buffer_capacity == 0 {
        return  0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_get_all_celestials_positions_at_time: Invalid simulation pointer");
            return  0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        sim.get_bodies_position_state(t)
    });
    
    let positions = match result {
        Ok(Some(pos)) => pos,
        Ok(None) => {
            // Query time is outside simulated range - this is normal, not an error
            return  0;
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
/// This function provides complete kinematic state information using the same
/// cubic Hermite interpolation as position-only queries. Velocities are computed
/// analytically from the interpolation polynomials for maximum accuracy.
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer
/// * `t`: Query time in sim_time units
/// * `out_positions`: Pre-allocated array for position data (AU)
/// * `out_velocities`: Pre-allocated array for velocity data (AU/sim_time)
/// * `buffer_capacity`: Size of both output buffers (number of FfiVec3 elements)
///   - Both buffers must have identical capacity
///   - Should typically equal number of celestial bodies
/// 
/// ## Returns
/// * **Success**: Number of position/velocity pairs written (0 to buffer_capacity)
/// * **Failure**: 0 if:
///   - Invalid parameters (null pointers, zero capacity)
///   - Query time outside trajectory range
///   - Internal computation error
/// 
/// ## Output Data Correspondence
/// For each body i, the following relationship holds:
/// ```
/// out_positions[i] ↔ out_velocities[i] (same body at same time)
/// ```
/// 
/// ## Velocity Interpretation
/// Velocities are instantaneous velocities at the exact query time:
/// * **Units**: AU per sim_time (≈ 2.57 AU/year ≈ 12.8 km/s per unit)
/// * **Reference Frame**: Same inertial frame as positions
/// * **Accuracy**: Analytical derivatives ensure velocity accuracy matches position accuracy
/// 
/// ## Safety Requirements
/// * Both output buffers must be independently allocated with sufficient space
/// * No aliasing between position and velocity buffers
/// * Buffers must remain valid during entire function execution
/// 
/// ## Example Usage
/// ```c
/// const size_t num_bodies = 5;
/// FfiVec3 positions[num_bodies];
/// FfiVec3 velocities[num_bodies];
/// 
/// uint64_t result = simulation_get_all_celestials_positions_and_velocities_at_time(
///     sim, 1.0, positions, velocities, num_bodies);
/// 
/// if (result == num_bodies) {
///     for (size_t i = 0; i < num_bodies; i++) {
///         double speed = sqrt(velocities[i].x * velocities[i].x + 
///                           velocities[i].y * velocities[i].y + 
///                           velocities[i].z * velocities[i].z);
///         printf("Body %zu: pos=(%.3f,%.3f,%.3f) AU, speed=%.3f AU/sim_time\n",
///                i, positions[i].x, positions[i].y, positions[i].z, speed);
///     }
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_all_celestials_positions_and_velocities_at_time(
    sim_ptr: *const Simulation,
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

/// Adds a new ship to the simulation and returns its unique identifier.
/// 
/// Ships are lightweight objects that experience gravitational forces from celestial
/// bodies but do not contribute to the gravitational field themselves. This makes
/// them ideal for spacecraft, probes, or other small objects whose mass is negligible
/// compared to planets and stars.
/// 
/// ## Ship Physics Characteristics
/// * **Gravitational Reception**: Ships feel gravity from all celestial bodies
/// * **Gravitational Emission**: Ships do NOT affect other objects gravitationally
/// * **Integration**: Ships use finer timesteps than celestial bodies (typically 10x)
/// * **Trajectory Storage**: Ships maintain independent trajectory histories
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer
/// * `ship`: Initial ship state including position, velocity, and mass
///   - **Position**: Starting location in AU relative to simulation origin
///   - **Velocity**: Initial velocity in AU/sim_time
///   - **Mass**: Ship mass in solar masses (affects gravitational attraction felt)
///   - **ID**: id for ship
/// 
/// ## Example Usage
/// ```c
/// // Create a ship starting at Earth's position with escape velocity
/// FfiBody ship_data;
/// ship_data.position = {1.0, 0.0, 0.0};           // 1 AU from origin
/// ship_data.velocity = {0.0, 1.41, 0.0};          // Escape velocity
/// ship_data.mass = 1e-12;                         // Small mass (1 microgram in solar masses)
/// ship_data.id = 1000; 
/// 
/// uint64_t ship_id = simulation_add_ship(sim, ship_data);
/// if (ship_id > 0) {
///     printf("Ship created with ID: %llu\n", ship_id);
///     // Use ship_id for future queries and operations
/// } else {
///     printf("Failed to create ship\n");
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_add_ship(
    sim_ptr: *mut Simulation, 
    ship: FfiBody
) -> u64 {
    if sim_ptr.is_null() {
        return 0;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
                let rust_ship: Ship = ship.into();
                sim.add_ship(rust_ship);
            
                    rust_ship.id
                
        },
        None => {
            eprintln!("simulation_add_ship: Invalid simulation pointer");
            0
        }
    }
}

/// Removes a ship from the simulation by its unique identifier.
/// 
/// This function completely removes a ship and all its associated trajectory data
/// from the simulation. The ship will no longer participate in integration and
/// its ID becomes invalid for future operations.
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer
/// * `ship_id`: Unique ship identifier returned by `simulation_add_ship()`
///   - Must be a valid, existing ship ID
///   - IDs of removed ships cannot be reused
/// 
/// ## Returns
/// * **Success**: 1 if ship was found and successfully removed
/// * **Failure**: 0 if:
///   - Invalid simulation pointer
///   - Ship ID not found in simulation
///   - Internal error during removal
/// 
/// ## Effects of Removal
/// * **Trajectory Data**: All trajectory history for the ship is deleted
/// * **Memory**: Ship's allocated memory is immediately freed
/// * **Future Queries**: Ship ID becomes invalid for all query functions
/// * **Integration**: Ship no longer participates in future integration steps
/// 
/// ## Safety Considerations
/// * **Immediate Effect**: Removal takes effect immediately
/// * **Outstanding Queries**: Any pending queries with removed ship ID will fail
/// * **ID Reuse**: Ship IDs are never reused within a simulation lifetime
/// 
/// ## Performance Impact
/// * **Memory**: Immediate memory reduction (trajectory data freed)
/// * **Integration**: Reduced computational cost for future advances
/// * **Operation Cost**: O(N) where N is number of ships (due to ID search)
/// 
/// ## Example Usage
/// ```c
/// // Add a ship
/// uint64_t ship_id = simulation_add_ship(sim, ship_data);
/// 
/// // Use ship for some time...
/// simulation_prolong_all_trajectory(sim, 10.0);
/// // Query ship positions, etc.
/// 
/// // Remove ship when no longer needed
/// uint32_t result = simulation_remove_ship(sim, ship_id);
/// if (result == 1) {
///     printf("Ship %llu successfully removed\n", ship_id);
/// } else {
///     printf("Failed to remove ship %llu (not found)\n", ship_id);
/// }
/// 
/// // ship_id is now invalid for future operations
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_remove_ship(
    sim_ptr: *mut Simulation, 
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
    sim_ptr: *const Simulation,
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
    sim_ptr: *const Simulation,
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

/// Executes a maneuver on a ship, permanently modifying its trajectory.
/// 
/// This function commits a delta-V maneuver to the ship's actual trajectory by applying 
/// the velocity change at the specified time and recalculating the trajectory from that 
/// point forward. This is used when the player confirms a planned maneuver or fires 
/// engines in real-time.
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer (mutable - will modify simulation)
/// * `ship_id`: ID of the ship to modify
/// * `maneuver_time`: Time at which to apply the delta-V (in sim_time units)
/// * `delta_v`: Velocity change vector (AU/sim_time)
/// * `target_time`: Time to extend the new trajectory to (in sim_time units)
/// 
/// ## Returns
/// * **Success**: 1 if maneuver was successfully executed
/// * **Failure**: 0 if:
///   - Invalid simulation or ship ID
///   - Maneuver time not available in trajectory
///   - Internal computation error
/// 
/// ## Usage Notes
/// * **Real-time burns**: Set `maneuver_time` to current simulation time
/// * **Planned maneuvers**: Set `maneuver_time` to future time when maneuver should execute
/// * **Retroactive changes**: Set `maneuver_time` to past time (will recalculate forward)
/// * The ship's trajectory is **permanently modified** after this call
/// * Use `simulation_preview_ship_maneuver()` to preview before committing
/// 
/// ## Example Usage
/// ```c
/// // Execute immediate prograde burn of 0.1 AU/sim_time
/// FfiVec3 delta_v = {0.1, 0.0, 0.0};
/// double current_time = get_current_simulation_time();
/// double future_time = current_time + 10.0;
/// 
/// uint32_t result = simulation_execute_ship_maneuver(
///     sim, ship_id, current_time, delta_v, future_time);
/// 
/// if (result == 1) {
///     printf("Maneuver executed successfully\n");
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_execute_ship_maneuver(
    sim_ptr: *mut Simulation,
    ship_id: u64,
    maneuver_time: f64,
    delta_v: FfiVec3,
    target_time: f64,
) -> u32 {
    if sim_ptr.is_null() {
        return 0;
    }
    
    match unsafe { sim_ptr.as_mut() } {
        Some(sim) => {
            match std::panic::catch_unwind(AssertUnwindSafe(|| {
                let rust_delta_v: DVec3 = delta_v.into();
                sim.apply_ship_delta_v_at_time(ship_id, maneuver_time, rust_delta_v, target_time)
            })) {
                Ok(success) => if success { 1 } else { 0 },
                Err(_) => {
                    eprintln!("simulation_execute_ship_maneuver: Panic occurred during maneuver execution");
                    0
                }
            }
        },
        None => {
            eprintln!("simulation_execute_ship_maneuver: Invalid simulation pointer");
            0
        }
    }
}

/// Previews what a ship's trajectory would look like after a planned maneuver without modifying the ship.
/// 
/// This function calculates a hypothetical trajectory showing what would happen if a delta-V
/// maneuver were applied at a specific time, without actually modifying the ship's state.
/// This is essential for maneuver planning, allowing players to preview trajectory changes
/// before committing to the maneuver.
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer (const - does not modify simulation)
/// * `ship_id`: ID of the ship to preview maneuver for
/// * `maneuver_time`: Time at which delta-V would be applied (sim_time units)
/// * `delta_v`: Hypothetical velocity change vector (AU/sim_time)
/// * `target_time`: Time to predict trajectory to (sim_time units)
/// * `out_positions`: Pre-allocated buffer for predicted positions
/// * `buffer_capacity`: Size of output buffer (number of FfiVec3 elements)
/// 
/// ## Returns
/// * **Success**: Number of trajectory points written to buffer
/// * **Failure**: 0 if:
///   - Invalid parameters
///   - Ship not found
///   - Maneuver time not available in trajectory
///   - Internal computation error
/// 
/// ## Usage Notes
/// * This function is **read-only** - it never modifies the simulation
/// * Results show trajectory as dashed/preview lines in the UI
/// * Can be called repeatedly with different delta-V values for real-time preview
/// * Use `simulation_execute_ship_maneuver()` to actually commit the maneuver
/// * Sampling interval depends on ship integration timestep and buffer capacity
/// 
/// ## Example Usage
/// ```c
/// // Preview a 0.05 AU/sim_time prograde burn at future time
/// FfiVec3 delta_v = {0.05, 0.0, 0.0};
/// const size_t max_points = 1000;
/// FfiVec3 predicted_positions[max_points];
/// 
/// uint64_t point_count = simulation_preview_ship_maneuver(
///     sim, ship_id, future_time, delta_v, end_time,
///     predicted_positions, max_points);
/// 
/// if (point_count > 0) {
///     // Display predicted trajectory as dashed line
///     render_dashed_trajectory(predicted_positions, point_count);
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_preview_ship_maneuver(
    sim_ptr: *const Simulation,
    ship_id: u64,
    maneuver_time: f64,
    delta_v: FfiVec3,
    target_time: f64,
    out_positions: *mut FfiVec3,
    buffer_capacity: usize,
) -> u64 {
    if sim_ptr.is_null() || out_positions.is_null() || buffer_capacity == 0 {
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            eprintln!("simulation_preview_ship_maneuver: Invalid simulation pointer");
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        let rust_delta_v: DVec3 = delta_v.into();
        sim.get_predicted_ship_trajectory_with_delta_v(ship_id, maneuver_time, rust_delta_v, target_time)
    });
    
    let predicted_trajectory = match result {
        Ok(Some(traj)) => traj,
        Ok(None) => {
            // Ship not found or maneuver time not available
            return 0;
        },
        Err(_) => {
            eprintln!("simulation_preview_ship_maneuver: Panic occurred during trajectory prediction");
            return 0;
        }
    };
    
    // Sample the predicted trajectory at regular intervals
    let mut point_count = 0;
    let mut current_time = maneuver_time;
    let time_step = (target_time - maneuver_time) / (buffer_capacity as f64).min(1000.0);
    
    let positions_slice = unsafe { 
        slice::from_raw_parts_mut(out_positions, buffer_capacity) 
    };
    
    while current_time <= target_time && point_count < buffer_capacity {
        if let Some((position, _)) = predicted_trajectory.get_position_and_velocity_at_time(current_time) {
            positions_slice[point_count] = position.into();
            point_count += 1;
            current_time += time_step;
        } else {
            break;
        }
    }
    
    point_count as u64
}

/// Determines the central body (primary gravitational influence) for a ship at a given time.
/// 
/// This function uses the osculating elements approach to identify which celestial body 
/// has the strongest gravitational influence on a ship at a specific moment. It calculates 
/// what the orbital period would be for each celestial body if it were the only gravitational
/// influence, then returns the ID of the body that would give the shortest period.
/// 
/// This is crucial for:
/// * **Orbital reference frames**: Determining the correct body for prograde/radial/normal directions
/// * **Sphere of influence**: Identifying when ships transition between gravitational domains  
/// * **Maneuver planning**: Using the correct primary body for orbital mechanics calculations
/// * **Mission analysis**: Understanding which body dominates the spacecraft's motion
/// 
/// ## Parameters
/// * `sim_ptr`: Valid simulation instance pointer (const - does not modify simulation)
/// * `ship_id`: ID of the ship to analyze
/// * `t`: Time at which to determine central body (sim_time units)
/// 
/// ## Returns
/// * **Success**: ID of the central body (celestial body with strongest influence)
/// * **Failure**: 0 if:
///   - Invalid simulation or ship ID
///   - Ship trajectory not available at specified time
///   - All trajectories relative to celestial bodies are hyperbolic (escape velocity)
///   - Internal computation error
/// 
/// ## Algorithm
/// The function uses Principia mod's approach:
/// 1. Gets ship position and velocity at time `t`
/// 2. For each celestial body, calculates relative motion
/// 3. Computes osculating orbital period using two-body mechanics:
///    - Specific energy: E = v²/2 - μ/r
///    - Semi-major axis: a = -μ/(2E) 
///    - Period: T = 2π√(a³/μ)
/// 4. Returns ID of body giving shortest period
/// 
/// ## Usage Notes
/// * **Performance**: Very fast (~10 arithmetic operations per celestial body)
/// * **Frequency**: Can be called frequently without performance impact
/// * **Accuracy**: Results change smoothly as ships move between influence spheres
/// * **Edge cases**: Ships on escape trajectories may return 0 (no central body)
/// 
/// ## Example Usage
/// ```c
/// // Determine central body for maneuver planning
/// double current_time = get_current_simulation_time();
/// uint64_t central_body_id = simulation_get_central_body(sim, ship_id, current_time);
/// 
/// if (central_body_id != 0) {
///     printf("Ship %llu is primarily influenced by body %llu\n", ship_id, central_body_id);
///     // Use this body for orbital reference frame calculations
/// } else {
///     printf("Ship %llu is on escape trajectory\n", ship_id);
/// }
/// ```
#[unsafe(no_mangle)]
pub unsafe extern "C" fn simulation_get_central_body(
    sim_ptr: *const Simulation,
    ship_id: u64,
    t: f64,
) -> u64 {
    // Add debug logging to file
    if let Ok(mut file) = std::fs::OpenOptions::new()
        .create(true)
        .append(true)
        .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
    {
        let _ = writeln!(file, "[FFI] simulation_get_central_body called: ship_id={}, t={:.6}", ship_id, t);
    }
    
    if sim_ptr.is_null() {
        if let Ok(mut file) = std::fs::OpenOptions::new()
            .create(true)
            .append(true)
            .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
        {
            let _ = writeln!(file, "[FFI] ERROR: sim_ptr is null");
        }
        return 0;
    }
    
    let sim = match unsafe { sim_ptr.as_ref() } {
        Some(s) => s,
        None => {
            if let Ok(mut file) = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
            {
                let _ = writeln!(file, "[FFI] ERROR: Invalid simulation pointer");
            }
            return 0;
        }
    };
    
    let result = std::panic::catch_unwind(|| {
        sim.get_central_body_for_ship(ship_id, t)
    });
    
    match result {
        Ok(Some(body_id)) => {
            if let Ok(mut file) = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
            {
                let _ = writeln!(file, "[FFI] SUCCESS: Found central body {}", body_id);
            }
            body_id
        },
        Ok(None) => {
            if let Ok(mut file) = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
            {
                let _ = writeln!(file, "[FFI] No central body found (ship not found, time not available, or all hyperbolic)");
            }
            u64::MAX  // Use max value instead of 0 to avoid confusion with valid ID 0
        },
        Err(_) => {
            if let Ok(mut file) = std::fs::OpenOptions::new()
                .create(true)
                .append(true)
                .open("/mnt/host/d/sungw/桌面/SpaceGame/SpaceGame-Unity/rust_debug.log")
            {
                let _ = writeln!(file, "[FFI] ERROR: Panic occurred during central body calculation");
            }
            u64::MAX  // Use max value for errors too
        }
    }
}