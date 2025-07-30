using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

public class SimulationManager : MonoBehaviour
{
    public static SimulationManager Instance { get; private set; }
    [SerializeField] private SimulationData simulationData;
    [SerializeField] private SimulationSettings simulationSettings;

    public static SimulationData data { get; private set; }
    public static SimulationSettings settings { get; private set; }
    #region Unit 
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SIM_TIME_UNITS_PER_DAY = SIM_TIME_UNITS_PER_YEAR / 365.25;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SECONDS_PER_DAY = 86400.0;
    private const double KM_PER_AU = 149597870.7;

    public static double SecondsToSimTime(double seconds)
    {
        return seconds / SECONDS_PER_YEAR * SIM_TIME_UNITS_PER_YEAR;
    }
    #endregion


    #region FFI
    private const string DllName = "spacegame_nbody";

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiVec3
    {
        public double x;
        public double y;
        public double z;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiBody
    {
        public FfiVec3 position; // Unit: AU
        public FfiVec3 velocity; // Unit: AU / sim_time_unit
        public double mass;      // Unit: Solar Masses
        public ulong id;
    }


    [DllImport(DllName)]
    private static extern IntPtr simulation_create(FfiBody[] bodies, ulong len, double dt, double min_dist_sq);

    [DllImport(DllName)]
    private static extern void simulation_destroy(IntPtr simPtr);

    [DllImport(DllName)]
    private static extern double simulation_prolong_all_trajectory(IntPtr simPtr, double t_target);

    [DllImport(DllName)]
    private static extern ulong simulation_get_all_celestials_positions_at_time(IntPtr simPtr, double t, [Out] FfiVec3[] out_positions, ulong len);

    [DllImport(DllName)]
    private static extern ulong simulation_add_ship(
        IntPtr simPtr,
        FfiBody ship
    );

    [DllImport(DllName)]
    private static extern uint simulation_remove_ship(
        IntPtr simPtr,
        ulong shipId
    );

    [DllImport(DllName)]
    private static extern uint simulation_get_single_ship_position_and_velocity_at_time(
        IntPtr simPtr,
        ulong shipId,
        double t,
        out FfiVec3 outPosition,
        out FfiVec3 outVelocity
    );

    [DllImport(DllName)]
    private static extern ulong simulation_get_all_ships_positions_and_velocities_at_time(
        IntPtr simPtr,
        double t,
        [Out] FfiVec3[] outPositions,
        [Out] FfiVec3[] outVelocities,
        [Out] ulong[] outShipIds,
        ulong bufferCapacity
    );

    [DllImport(DllName)]
    private static extern uint simulation_execute_ship_maneuver(
        IntPtr simPtr,
        ulong shipId,
        double maneuverTime,
        FfiVec3 deltaV,
        double targetTime
    );

    [DllImport(DllName)]
    private static extern ulong simulation_preview_ship_maneuver(
        IntPtr simPtr,
        ulong shipId,
        double maneuverTime,
        FfiVec3 deltaV,
        double targetTime,
        [Out] FfiVec3[] outPositions,
        ulong bufferCapacity
    );

    [DllImport(DllName)]
    private static extern ulong simulation_get_central_body(
        IntPtr simPtr,
        ulong shipId,
        double t
    );

    #endregion

    #region Runtime Variables
    private IntPtr simulationPtr;
    
    /// <summary>
    /// Public access to simulation pointer for external classes
    /// </summary>
    public IntPtr SimulationPtr => simulationPtr;

    // objMap moved to visual managers - SimulationManager only handles data

    private FfiVec3[] positions_from_ffi;
    private FfiVec3[] ship_positions_from_ffi;
    private FfiVec3[] ship_velocities_from_ffi;
    private ulong[] ship_ids_from_ffi;

    public double current_gametime_by_sim_time = 0.0;
    public double current_gametime_by_second = 0.0;
    public double furthest_predict_time_by_sim_time = 0.0;
    public double prolong_day_count = 30.0;

    [Tooltip("Time scale")]
    [Range(0f, 100000f)]
    private float timeScale = 1.0f;
    private float pastTrailLength = 10000000f;
    private float futureTrailLength = 10000000f;

    // GameObject lookup methods moved to visual managers
    public static float TimeScale
    {
        get => Instance?.timeScale ?? 1.0f;
        set
        {
            if (Instance != null)
            {
                Instance.timeScale = value;
            }
        }
    }
    public static float PastTrailLength => Instance?.pastTrailLength ?? 10000000f;
    public static float FutureTrailLength => Instance?.futureTrailLength ?? 10000000f;

    #endregion

    #region unity
    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            data = simulationData;
            settings = simulationSettings;
            Debug.Log("SimulationManager initialized and set to persist across scenes");
        }
        else
        {
            Debug.Log("SimulationManager already exists, destroying duplicate");
            Destroy(gameObject);
            return;
        }
        init_manager();
        create_sim();
        
    }

    void Start()
    {
        // Visual initialization moved to scene-specific managers
    }

    void FixedUpdate()
    {
        current_gametime_by_second += Time.fixedDeltaTime * timeScale;
        // if timescale =1 , than the time flow in the unity scene should be one second by one second
        current_gametime_by_sim_time = current_gametime_by_second / SECONDS_PER_YEAR * SIM_TIME_UNITS_PER_YEAR;
        // this should be stable clock for the game
    }

    void Update()
    {
        if (simulationPtr == IntPtr.Zero) return;

        // 1. Get the interpolated positions for celestial bodies at the current game time
        ulong positions_count = simulation_get_all_celestials_positions_at_time(simulationPtr, current_gametime_by_sim_time, positions_from_ffi, (ulong)positions_from_ffi.Length);

        // 2. Get the interpolated positions and velocities for ships at the current game time
        ulong ships_count = simulation_get_all_ships_positions_and_velocities_at_time(
            simulationPtr,
            current_gametime_by_sim_time,
            ship_positions_from_ffi,
            ship_velocities_from_ffi,
            ship_ids_from_ffi,
            (ulong)ship_positions_from_ffi.Length
        );



        // 4. Prolong trajectory for future simulation
        furthest_predict_time_by_sim_time = current_gametime_by_sim_time + prolong_day_count * settings.dt_by_sim_time;
        simulation_prolong_all_trajectory(simulationPtr, furthest_predict_time_by_sim_time);

        // 5. Broadcast position data to visual managers
        BroadcastPositionUpdate();

        // Test key - press 'T' to test delta-V system
        if (Input.GetKeyDown(KeyCode.T))
        {
            TestDeltaVSystem();
        }
    }

    void LateUpdate()
    {
        // Visual updates handled by scene-specific managers
        BroadcastLateUpdate();
    }


    void OnDestroy()
    {
        // Placeholder for wrapper system cleanup
        // CleanupWrapperSystem();

        CleanupSimulation();
    }

    void OnApplicationQuit()
    {
        CleanupSimulation();
    }
    #endregion

    // Visual object creation methods removed - handled by scene-specific managers
    
    private void BroadcastPositionUpdate()
    {
        if (OnPositionUpdate != null)
        {
            // Convert FFI data to usable format
            Vector3d[] bodyPositions = new Vector3d[positions_from_ffi.Length];
            for (int i = 0; i < positions_from_ffi.Length; i++)
            {
                bodyPositions[i] = new Vector3d(
                    positions_from_ffi[i].x,
                    positions_from_ffi[i].y,
                    positions_from_ffi[i].z
                );
            }

            Vector3d[] shipPositions = new Vector3d[ship_positions_from_ffi.Length];
            for (int i = 0; i < ship_positions_from_ffi.Length; i++)
            {
                shipPositions[i] = new Vector3d(
                    ship_positions_from_ffi[i].x,
                    ship_positions_from_ffi[i].y,
                    ship_positions_from_ffi[i].z
                );
            }

            OnPositionUpdate.Invoke(bodyPositions, shipPositions);
        }
    }

    private void BroadcastLateUpdate()
    {
        OnLateUpdate?.Invoke(current_gametime_by_sim_time, simulationPtr);
    }

    // Events for visual managers to subscribe to
    public static event System.Action<Vector3d[], Vector3d[]> OnPositionUpdate;
    public static event System.Action<double, System.IntPtr> OnLateUpdate;

    void init_manager()
    {
        // Initialize FFI arrays only - no visual objects
        positions_from_ffi = new FfiVec3[data.bodies.Count + data.ships.Count];
        ship_positions_from_ffi = new FfiVec3[data.ships.Count];
        ship_velocities_from_ffi = new FfiVec3[data.ships.Count];
        ship_ids_from_ffi = new ulong[data.ships.Count];
        
        Debug.Log($"SimulationManager initialized with {data.bodies.Count} bodies and {data.ships.Count} ships");
    }

    void create_sim()
    {
        var initialBodies = data.bodies.Select(kvp =>
        {
            long bodyId = kvp.id;
            double vel_x = kvp.initialVelocity_au_per_day.x / SIM_TIME_UNITS_PER_DAY;
            double vel_y = kvp.initialVelocity_au_per_day.y / SIM_TIME_UNITS_PER_DAY;
            double vel_z = kvp.initialVelocity_au_per_day.z / SIM_TIME_UNITS_PER_DAY;

            return new FfiBody
            {
                position = new FfiVec3 { x = kvp.initialPosition_au.x, y = kvp.initialPosition_au.y, z = kvp.initialPosition_au.z },
                velocity = new FfiVec3 { x = vel_x, y = vel_y, z = vel_z },
                mass = kvp.mass_solar_masses,
                id = (ulong)bodyId,
            };
        }).ToArray();

        // --- 1. Create Rust Simulation Instance ---
        ulong bodyCount = (ulong)initialBodies.Length;
        simulationPtr = simulation_create(
            initialBodies,
            bodyCount,
            settings.dt_by_sim_time,
            settings.minDistanceAuSquared
        );

        if (simulationPtr == IntPtr.Zero)
        {
            Debug.LogError("Failed to create Rust simulation. Check console for errors from the DLL.");
            return;
        }

        Debug.Log($"Rust simulation created. Pointer: {simulationPtr}, Bodies: {bodyCount}, dt (sim units): {settings.dt_by_sim_time:G4}");

        // --- 2. Add ships to the simulation ---
        var initialShips = data.ships.Select(kvp =>
        {

            long shipId = kvp.id;
            double vel_x = kvp.initialVelocity_au_per_day.x / SIM_TIME_UNITS_PER_DAY;
            double vel_y = kvp.initialVelocity_au_per_day.y / SIM_TIME_UNITS_PER_DAY;
            double vel_z = kvp.initialVelocity_au_per_day.z / SIM_TIME_UNITS_PER_DAY;

            return new FfiBody
            {
                position = new FfiVec3 { x = kvp.initialPosition_au.x, y = kvp.initialPosition_au.y, z = kvp.initialPosition_au.z },
                velocity = new FfiVec3 { x = vel_x, y = vel_y, z = vel_z },
                mass = kvp.mass_solar_masses,
                id = (ulong)shipId,
            };
        }).ToArray();

        for (int i = 0; i < initialShips.Length; i++)
        {
            var ship = initialShips[i];
            ulong shipId = simulation_add_ship(simulationPtr, ship);
            if (shipId == 0)
            {
                Debug.LogError($"Failed to add ship {i} with ID {ship.id}. Check console for errors from the DLL.");
            }
            else
            {
                Debug.Log($"Ship {i} added with ID: {shipId}");
            }
        }

        // --- 3. Initial Trajectory Calculation ---
        simulation_prolong_all_trajectory(simulationPtr, prolong_day_count * settings.dt_by_sim_time);
    }


    // Component initialization moved to visual managers

    private void CleanupSimulation()
    {
        if (simulationPtr != IntPtr.Zero)
        {
            simulation_destroy(simulationPtr);
            simulationPtr = IntPtr.Zero;
            Debug.Log("Rust simulation destroyed.");
        }
    }


    // Visual component updates handled by scene managers

    #region Maneuver System
    /// <summary>
    /// Executes a maneuver on a ship at the current game time (real-time engine burn)
    /// This permanently modifies the ship's trajectory.
    /// </summary>
    /// <param name="shipId">ID of the ship to modify</param>
    /// <param name="deltaV">Velocity change in AU/day units</param>
    /// <returns>True if maneuver was successfully executed, false otherwise</returns>
    public static bool ExecuteShipManeuverNow(long shipId, Vector3d deltaV)
    {
        if (Instance?.simulationPtr == IntPtr.Zero) return false;

        // Convert deltaV from AU/day to AU/sim_time
        FfiVec3 deltaVSimTime = new FfiVec3
        {
            x = deltaV.x / SIM_TIME_UNITS_PER_DAY,
            y = deltaV.y / SIM_TIME_UNITS_PER_DAY,
            z = deltaV.z / SIM_TIME_UNITS_PER_DAY
        };

        double targetTime = Instance.current_gametime_by_sim_time + Instance.prolong_day_count * settings.dt_by_sim_time;

        uint result = simulation_execute_ship_maneuver(
            Instance.simulationPtr,
            (ulong)shipId,
            Instance.current_gametime_by_sim_time,
            deltaVSimTime,
            targetTime
        );

        return result == 1;
    }

    /// <summary>
    /// Executes a planned maneuver on a ship at a specific future time.
    /// This permanently modifies the ship's trajectory.
    /// </summary>
    /// <param name="shipId">ID of the ship to modify</param>
    /// <param name="maneuverTimeSimTime">Time to execute the maneuver (in sim_time units)</param>
    /// <param name="deltaV">Velocity change in AU/day units</param>
    /// <returns>True if maneuver was successfully executed, false otherwise</returns>
    public static bool ExecuteShipManeuverAtTime(long shipId, double maneuverTimeSimTime, Vector3d deltaV)
    {
        if (Instance?.simulationPtr == IntPtr.Zero) return false;

        // Convert deltaV from AU/day to AU/sim_time
        FfiVec3 deltaVSimTime = new FfiVec3
        {
            x = deltaV.x / SIM_TIME_UNITS_PER_DAY,
            y = deltaV.y / SIM_TIME_UNITS_PER_DAY,
            z = deltaV.z / SIM_TIME_UNITS_PER_DAY
        };

        double targetTime = maneuverTimeSimTime + Instance.prolong_day_count * settings.dt_by_sim_time;

        uint result = simulation_execute_ship_maneuver(
            Instance.simulationPtr,
            (ulong)shipId,
            maneuverTimeSimTime,
            deltaVSimTime,
            targetTime
        );

        return result == 1;
    }

    /// <summary>
    /// Previews what a ship's trajectory would look like after a planned maneuver.
    /// This is read-only and does not modify the ship's actual trajectory.
    /// </summary>
    /// <param name="shipId">ID of the ship to preview maneuver for</param>
    /// <param name="maneuverTimeSimTime">Time when maneuver would be executed (in sim_time units)</param>
    /// <param name="deltaV">Velocity change in AU/day units</param>
    /// <param name="maxPoints">Maximum number of trajectory points to return</param>
    /// <returns>Array of world positions for the predicted trajectory, or null if failed</returns>
    public static Vector3[] PreviewShipManeuver(long shipId, double maneuverTimeSimTime, Vector3d deltaV, int maxPoints = 1000)
    {
        if (Instance?.simulationPtr == IntPtr.Zero) return null;

        // Convert deltaV from AU/day to AU/sim_time
        FfiVec3 deltaVSimTime = new FfiVec3
        {
            x = deltaV.x / SIM_TIME_UNITS_PER_DAY,
            y = deltaV.y / SIM_TIME_UNITS_PER_DAY,
            z = deltaV.z / SIM_TIME_UNITS_PER_DAY
        };

        FfiVec3[] positions = new FfiVec3[maxPoints];
        double targetTime = maneuverTimeSimTime + Instance.prolong_day_count * settings.dt_by_sim_time;

        ulong pointCount = simulation_preview_ship_maneuver(
            Instance.simulationPtr,
            (ulong)shipId,
            maneuverTimeSimTime,
            deltaVSimTime,
            targetTime,
            positions,
            (ulong)maxPoints
        );

        if (pointCount == 0) return null;

        // Convert to Unity world coordinates
        Vector3[] worldPositions = new Vector3[pointCount];
        for (ulong i = 0; i < pointCount; i++)
        {
            worldPositions[i] = new Vector3(
                (float)(positions[i].x * settings.worldScale),
                (float)(positions[i].y * settings.worldScale),
                (float)(positions[i].z * settings.worldScale)
            );
        }

        return worldPositions;
    }

    /// <summary>
    /// Test function to verify delta-V system works
    /// Call this from Update() with a key press to test
    /// </summary>
    public static void TestDeltaVSystem()
    {
        if (Instance?.simulationPtr == IntPtr.Zero)
        {
            Debug.LogError("No simulation running");
            return;
        }

        // Find first ship in the data
        if (data.ships.Count == 0)
        {
            Debug.LogError("No ships available for testing");
            return;
        }

        long testShipId = data.ships[0].id;
        // Debug.Log($"Testing delta-V system with ship ID: {testShipId}");

        // Test 1: Preview a small prograde burn in the near future
        double currentTime = Instance.current_gametime_by_sim_time;
        double futureTime = currentTime + 1.0; // Try just 1 sim_time unit in the future
        Vector3d testDeltaV = new Vector3d(0.01, 0.0, 0.0); // Small prograde burn in AU/day
        
        // Debug.Log($"Current sim time: {currentTime:F3}");
        // Debug.Log($"Trying preview at time: {futureTime:F3}");
        // Debug.Log($"Furthest predicted time: {Instance.furthest_predict_time_by_sim_time:F3}");
        
        Vector3[] predictedTrajectory = PreviewShipManeuver(testShipId, futureTime, testDeltaV);
        
        if (predictedTrajectory != null)
        {
            // Debug.Log($"Preview successful: Got {predictedTrajectory.Length} trajectory points");
            // Debug.Log($"First predicted position: {predictedTrajectory[0]}");
            // Debug.Log($"Last predicted position: {predictedTrajectory[predictedTrajectory.Length - 1]}");
        }
        else
        {
            Debug.LogError($"Preview failed - no trajectory returned. Future time {futureTime:F3} might be beyond available trajectory data ({Instance.furthest_predict_time_by_sim_time:F3})");
        }

        // Test 2: Execute a real-time burn (very small to not disrupt simulation too much)
        Vector3d smallBurn = new Vector3d(0.001, 0.0, 0.0); // Tiny burn
        bool executeSuccess = ExecuteShipManeuverNow(testShipId, smallBurn);

        if (executeSuccess)
        {
            // Debug.Log("Real-time maneuver executed successfully");
        }
        else
        {
            Debug.LogError("Real-time maneuver execution failed");
        }
    }

    /// <summary>
    /// Determines the central body (primary gravitational influence) for a ship at a given time.
    /// Uses osculating elements approach to find which celestial body has the strongest influence.
    /// </summary>
    /// <param name="shipId">ID of the ship to analyze</param>
    /// <param name="timeSimTime">Time at which to determine central body (in sim_time units)</param>
    /// <returns>ID of the central body, or 0 if no central body found or error occurred</returns>
    public static long GetCentralBodyForShip(long shipId, double timeSimTime)
    {
        // Debug.Log($"DEBUG: GetCentralBodyForShip called for ship {shipId} at time {timeSimTime:F6}");
        
        if (Instance?.simulationPtr == IntPtr.Zero) 
        {
            Debug.LogError($"DEBUG: GetCentralBodyForShip - simulationPtr is null or zero");
            return -1;  // Use -1 for C# errors
        }

        // Debug.Log($"DEBUG: Calling FFI simulation_get_central_body with ptr={Instance.simulationPtr}, ship={shipId}, time={timeSimTime:F6}");

        ulong result = simulation_get_central_body(
            Instance.simulationPtr,
            (ulong)shipId,
            timeSimTime
        );

        // Debug.Log($"DEBUG: FFI simulation_get_central_body returned: {result}");

        // Convert u64::MAX (Rust error) to -1 (C# error)
        if (result == ulong.MaxValue)
        {
            Debug.Log($"DEBUG: No central body found for ship {shipId}");
            return -1;
        }

        return (long)result;
    }

    /// <summary>
    /// Determines the central body for a ship at the current game time.
    /// Convenience method that uses the current simulation time.
    /// </summary>
    /// <param name="shipId">ID of the ship to analyze</param>
    /// <returns>ID of the central body, or 0 if no central body found or error occurred</returns>
    public static long GetCentralBodyForShipNow(long shipId)
    {
        if (Instance == null) return 0;
        return GetCentralBodyForShip(shipId, Instance.current_gametime_by_sim_time);
    }
    #endregion

    #region API for Visual Managers
    
    /// <summary>
    /// Get current positions for all celestial bodies
    /// Visual managers can use this to update their GameObjects
    /// </summary>
    public static Vector3d[] GetCurrentBodyPositions()
    {
        if (Instance?.positions_from_ffi == null) return new Vector3d[0];
        
        Vector3d[] bodyPositions = new Vector3d[Instance.positions_from_ffi.Length];
        for (int i = 0; i < Instance.positions_from_ffi.Length; i++)
        {
            bodyPositions[i] = new Vector3d(
                Instance.positions_from_ffi[i].x,
                Instance.positions_from_ffi[i].y,
                Instance.positions_from_ffi[i].z
            );
        }
        return bodyPositions;
    }

    /// <summary>
    /// Get current positions for all ships
    /// </summary>
    public static Vector3d[] GetCurrentShipPositions()
    {
        if (Instance?.ship_positions_from_ffi == null) return new Vector3d[0];
        
        Vector3d[] shipPositions = new Vector3d[Instance.ship_positions_from_ffi.Length];
        for (int i = 0; i < Instance.ship_positions_from_ffi.Length; i++)
        {
            shipPositions[i] = new Vector3d(
                Instance.ship_positions_from_ffi[i].x,
                Instance.ship_positions_from_ffi[i].y,
                Instance.ship_positions_from_ffi[i].z
            );
        }
        return shipPositions;
    }

    /// <summary>
    /// Get current simulation time for visual managers
    /// </summary>
    public static double GetCurrentSimTime()
    {
        return Instance?.current_gametime_by_sim_time ?? 0.0;
    }

    /// <summary>
    /// Get simulation pointer for orbit calculations
    /// </summary>
    public static System.IntPtr GetSimulationPtr()
    {
        return Instance?.simulationPtr ?? System.IntPtr.Zero;
    }

    /// <summary>
    /// Get visual GameObject by ID - delegates to current visual manager
    /// </summary>
    public static GameObject GetObjectById(long id)
    {
        // Try to find current visual manager and delegate to it
        if (StarmapVisualManager.Instance != null)
        {
            return StarmapVisualManager.Instance.GetObjectById(id);
        }
        
        // TODO: Add PlanetaryVisualManager support when created
        
        return null;
    }

    /// <summary>
    /// Get ID by visual GameObject - delegates to current visual manager
    /// </summary>
    public static long GetIdByObject(GameObject obj)
    {
        // Try to find current visual manager and delegate to it
        if (StarmapVisualManager.Instance != null)
        {
            return StarmapVisualManager.Instance.GetIdByObject(obj);
        }
        
        // TODO: Add PlanetaryVisualManager support when created
        
        return -1;
    }

    /// <summary>
    /// Get current object map - delegates to current visual manager
    /// For backward compatibility with existing UI code
    /// </summary>
    public Dictionary<long, GameObject> objMap
    {
        get
        {
            if (StarmapVisualManager.Instance != null)
            {
                return StarmapVisualManager.Instance.GetObjectMap();
            }
            
            // TODO: Add PlanetaryVisualManager support when created
            
            return new Dictionary<long, GameObject>();
        }
    }
    
    #endregion
}