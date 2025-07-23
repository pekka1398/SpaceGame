using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

public class SimulationManager : MonoBehaviour
{
    [Tooltip("將您的 Simulation Data 設定檔拖曳到此處")]
    public SimulationData data;
    [Header("Planet Generation")]
    [Tooltip("Planet generator component for creating textured planets.")]
    public PlanetGenerator planetGenerator;

    #region Unit Conversion Constants
    // 1 年對應的模擬時間單位 (2 * PI)
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    // 1 天對應的模擬時間單位 (2 * PI / 365.25)
    private const double SIM_TIME_UNITS_PER_DAY = SIM_TIME_UNITS_PER_YEAR / 365.25;
    // 1 年的秒數 (365.25 天)
    private const double SECONDS_PER_YEAR = 31557600.0;
    // 1 天的秒數
    private const double SECONDS_PER_DAY = 86400.0;
    // 1 天文單位對應的公里數
    private const double KM_PER_AU = 149597870.7;
    #endregion

    #region Visualization Constants
    [Header("Visualization")]
    [Tooltip("世界單位與天文單位 (AU) 的比例。1 表示 1 Unity 單位 = 1 AU。")]
    public float worldScale = 10f;

    [Tooltip("將天體半徑 (公里) 縮放到可視大小的比例因子。")]
    public float visualRadiusScale = 1f;
    #endregion

    #region Time Control
    [Header("Time Control")]
    [Tooltip("時間流逝的倍率。1.0 表示真實時間，100.0 表示 100 倍速。")]
    [Range(0f, 100000f)]
    public float timeScale = 1.0f;
    public double dt_by_sim_time = 0.01721420632; // 1 day approximately 
    public double minDistanceAuSquared = 1e-10; // Minimum distance squared for gravitational calculations, in AU²
    #endregion

    #region Trail Settings
    [Header("Trail Settings")]
    [Tooltip("Configuration for orbital trail rendering")]
    public TrailServiceConfig trailConfig = new TrailServiceConfig();
    #endregion

    #region Icon Settings
    [Header("Icon Settings")]
    [Tooltip("Configuration for celestial body and ship icons")]
    public IconServiceConfig iconConfig = new IconServiceConfig();
    #endregion

    #region FFI Constants and Structs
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

    #endregion

    #region Runtime Variables
    private IntPtr simulationPtr;
    // We can use a List here because the order from SimulationData is preserved.
    public static List<GameObject> bodyGameObjects;
    public static List<GameObject> shipGameObjects;
    private FfiVec3[] positions_from_ffi;
    private FfiVec3[] ship_positions_from_ffi;
    private FfiVec3[] ship_velocities_from_ffi;
    private ulong[] ship_ids_from_ffi;

    public double current_gametime_by_sim_time = 0.0;
    public double current_gametime_by_second = 0.0;
    public double furthest_predict_time_by_sim_time = 0.0;
    public double prolong_day_count = 30.0;

    // 實際的未來長度->prolong_day_count 決定
    // 實際的過去長度->根據未來長度 dt長度 還有多項式的最大段數限制間接決定
    // 渲染的未來 過去長度->在orbitmanager手動調整

    #endregion


    void Start()
    {
        if (data == null)
        {
            Debug.LogError("SimulationData is not assigned! Please create a data asset and assign it in the Inspector.");
            return;
        }
        InitializeSimulation();
        
        // NEW: Initialize wrapper system
        this.InitializeWrapperSystem();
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

        // 3. Update GameObject positions
        UpdateCelestialBodyGameObjects();
        UpdateShipGameObjects(ships_count);

        // 4. Prolong trajectory for future simulation
        furthest_predict_time_by_sim_time = current_gametime_by_sim_time + prolong_day_count * dt_by_sim_time;
        simulation_prolong_all_trajectory(simulationPtr, furthest_predict_time_by_sim_time);
    }

    void LateUpdate()
    {
        // Update wrapper services after all GameObjects have moved
        // This ensures icons and orbits use the most up-to-date positions
        this.UpdateWrapperServices();
    }

    void OnDestroy()
    {
        // NEW: Cleanup wrapper system
        this.CleanupWrapperSystem();
        
        CleanupSimulation();
    }

    void OnApplicationQuit()
    {
        CleanupSimulation();
    }

    private void InitializeSimulation()
    {
        var initialBodies = data.bodies.Select(b =>
        {
            double vel_x = b.initialVelocity_au_per_day.x / SIM_TIME_UNITS_PER_DAY;
            double vel_y = b.initialVelocity_au_per_day.y / SIM_TIME_UNITS_PER_DAY;
            double vel_z = b.initialVelocity_au_per_day.z / SIM_TIME_UNITS_PER_DAY;

            return new FfiBody
            {
                position = new FfiVec3 { x = b.initialPosition_au.x, y = b.initialPosition_au.y, z = b.initialPosition_au.z },
                velocity = new FfiVec3 { x = vel_x, y = vel_y, z = vel_z },
                mass = b.mass_solar_masses,
                id = (ulong)b.id,
            };
        }).ToArray();

        // --- 1. Create Rust Simulation Instance ---
        ulong bodyCount = (ulong)initialBodies.Length;
        simulationPtr = simulation_create(
            initialBodies,
            bodyCount,
            dt_by_sim_time,
            minDistanceAuSquared
        );

        if (simulationPtr == IntPtr.Zero)
        {
            Debug.LogError("Failed to create Rust simulation. Check console for errors from the DLL.");
            return;
        }

        Debug.Log($"Rust simulation created. Pointer: {simulationPtr}, Bodies: {bodyCount}, dt (sim units): {dt_by_sim_time:G4}");

        // --- 2. Add ships to the simulation ---
        var initialShips = data.ships.Select(s =>
        {
            double vel_x = s.initialVelocity_au_per_day.x / SIM_TIME_UNITS_PER_DAY;
            double vel_y = s.initialVelocity_au_per_day.y / SIM_TIME_UNITS_PER_DAY;
            double vel_z = s.initialVelocity_au_per_day.z / SIM_TIME_UNITS_PER_DAY;

            return new FfiBody
            {
                position = new FfiVec3 { x = s.initialPosition_au.x, y = s.initialPosition_au.y, z = s.initialPosition_au.z },
                velocity = new FfiVec3 { x = vel_x, y = vel_y, z = vel_z },
                mass = s.mass_solar_masses,
                id = (ulong)s.id,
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
        simulation_prolong_all_trajectory(simulationPtr, prolong_day_count * dt_by_sim_time);
        // --- 4. Enhanced Unity Visualization for Celestial Bodies ---
        bodyGameObjects = new List<GameObject>((int)bodyCount);
        positions_from_ffi = new FfiVec3[bodyCount];

        // Get planet generator component if not assigned
        if (planetGenerator == null)
        {
            planetGenerator = GetComponent<PlanetGenerator>();
        }

        for (int i = 0; i < data.bodies.Count; i++)
        {
            var bodyData = data.bodies[i];
            GameObject bodyObject;

            Vector3 initialPos_world = new Vector3(
                (float)(bodyData.initialPosition_au.x * worldScale),
                (float)(bodyData.initialPosition_au.y * worldScale),
                (float)(bodyData.initialPosition_au.z * worldScale)
            );

            // Use planet generator if available, otherwise create basic sphere
            if (planetGenerator != null)
            {
                // Create planet with textures and effects
                bodyObject = planetGenerator.CreatePlanet(bodyData, i, worldScale, visualRadiusScale);

                // Set position (generator only handles scale)
                bodyObject.transform.position = initialPos_world;
                bodyObject.transform.SetParent(this.transform);
            }
            else
            {
                // Fallback to original method
                if (data.bodyPrefab != null)
                {
                    bodyObject = Instantiate(data.bodyPrefab, initialPos_world, Quaternion.identity, this.transform);
                }
                else
                {
                    bodyObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    bodyObject.transform.position = initialPos_world;
                    bodyObject.transform.SetParent(this.transform);
                }

                bodyObject.name = $"{bodyData.name} (ID: {bodyData.id})";

                float radiusInWorldUnits = (float)(bodyData.radius_km / KM_PER_AU) * worldScale;
                float visualRadius = radiusInWorldUnits * visualRadiusScale;
                float visualDiameter = visualRadius * 2.0f;
                bodyObject.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);

                var renderer = bodyObject.GetComponent<Renderer>();
                if (renderer != null)
                {
                    renderer.material.color = bodyData.color;
                }
            }

            bodyGameObjects.Add(bodyObject);
        }

        // --- 5. Ship visualization (simple spheres, no planet generator) ---
        shipGameObjects = new List<GameObject>(data.ships.Count);
        ship_positions_from_ffi = new FfiVec3[data.ships.Count];
        ship_velocities_from_ffi = new FfiVec3[data.ships.Count];
        ship_ids_from_ffi = new ulong[data.ships.Count];

        foreach (var shipData in data.ships)
        {
            GameObject shipObject;
            Vector3 initialPos_world = new Vector3(
                (float)(shipData.initialPosition_au.x * worldScale),
                (float)(shipData.initialPosition_au.y * worldScale),
                (float)(shipData.initialPosition_au.z * worldScale)
            );

            // Ships always use simple spheres (no textures/effects needed)
            if (data.bodyPrefab != null)
            {
                shipObject = Instantiate(data.bodyPrefab, initialPos_world, Quaternion.identity, this.transform);
            }
            else
            {
                shipObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                shipObject.transform.position = initialPos_world;
                shipObject.transform.SetParent(this.transform);
            }

            shipObject.name = $"{shipData.name} (Ship ID: {shipData.id})";

            float radiusInWorldUnits = (float)(shipData.radius_km / KM_PER_AU) * worldScale;
            float visualRadius = radiusInWorldUnits * visualRadiusScale;
            float visualDiameter = visualRadius * 2.0f;
            shipObject.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);

            // Simple color material for ships
            var renderer = shipObject.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = shipData.color;
            }

            shipGameObjects.Add(shipObject);
        }
    }


    private void UpdateCelestialBodyGameObjects()
    {
        for (int i = 0; i < positions_from_ffi.Length; i++)
        {
            if (i < bodyGameObjects.Count)
            {
                var pos = positions_from_ffi[i];
                var go = bodyGameObjects[i];
                go.transform.position = new Vector3(
                    (float)(pos.x * worldScale),
                    (float)(pos.y * worldScale),
                    (float)(pos.z * worldScale)
                );
            }
        }
    }

    private void UpdateShipGameObjects(ulong shipsCount)
    {
        // Update ship positions based on the returned data from FFI
        for (int i = 0; i < (int)shipsCount && i < shipGameObjects.Count; i++)
        {
            var pos = ship_positions_from_ffi[i];
            var go = shipGameObjects[i];
            go.transform.position = new Vector3(
                (float)(pos.x * worldScale),
                (float)(pos.y * worldScale),
                (float)(pos.z * worldScale)
            );
        }
    }

    private void CleanupSimulation()
    {
        if (simulationPtr != IntPtr.Zero)
        {
            simulation_destroy(simulationPtr);
            simulationPtr = IntPtr.Zero;
            Debug.Log("Rust simulation destroyed.");
        }
    }
}