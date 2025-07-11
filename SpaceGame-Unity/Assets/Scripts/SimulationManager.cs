using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

public class SimulationManager : MonoBehaviour
{
    [Tooltip("將您的 Simulation Data 設定檔拖曳到此處")]
    public SimulationData data;

    #region Unit Conversion Constants
    // 1 年對應的模擬時間單位 (2 * PI)
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    // 1 年的秒數 (365.25 天)
    private const double SECONDS_PER_YEAR = 31557600.0;
    // 1 天文單位對應的公里數
    private const double KM_PER_AU = 149597870.7;
    #endregion

    #region Visualization Constants
    [Header("Visualization")]
    [Tooltip("世界單位與天文單位 (AU) 的比例。1 表示 1 Unity 單位 = 1 AU。")]
    public float worldScale = 1f;

    [Tooltip("將天體半徑 (公里) 縮放到可視大小的比例因子。")]
    public float visualRadiusScale = 1f;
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
    private struct FfiBodyInit
    {
        public FfiVec3 position; // Unit: AU
        public FfiVec3 velocity; // Unit: AU / sim_time_unit
        public double mass;      // Unit: Solar Masses
        public int id;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiBodyState
    {
        public FfiVec3 position; // Unit: AU
        public int id;
    }

    [DllImport(DllName)]
    private static extern IntPtr simulation_create(double dt_sim_time, double min_distance_au_sq, FfiBodyInit[] bodies, uint len);

    [DllImport(DllName)]
    private static extern void simulation_destroy(IntPtr simPtr);

    [DllImport(DllName)]
    private static extern void simulation_advance_step(IntPtr simPtr);

    [DllImport(DllName)]
    private static extern void simulation_get_body_states(IntPtr simPtr, [Out] FfiBodyState[] outStates, uint len);
    #endregion

    #region Runtime Variables
    private IntPtr simulationPtr;
    private Dictionary<int, GameObject> bodyGameObjects;
    private FfiBodyState[] bodyStateBuffer;
    #endregion



    void Start()
    {
        if (data == null)
        {
            Debug.LogError("SimulationData is not assigned! Please create a data asset and assign it in the Inspector.");
            return;
        }
        InitializeSimulation();
    }

    void FixedUpdate()
    {
        if (simulationPtr == IntPtr.Zero) return;
        
        // 我們不在 FixedUpdate 中驅動，而是在 Start 中一次性傳遞 dt
        // 如果需要動態 dt，則需要不同的 FFI 設計
    }

    void Update()
    {
        if (simulationPtr == IntPtr.Zero) return;

        // 1. 在 Rust 中推進模擬
        simulation_advance_step(simulationPtr);

        // 2. 從 Rust 獲取更新後的所有物體狀態
        simulation_get_body_states(simulationPtr, bodyStateBuffer, (uint)bodyStateBuffer.Length);

        // 3. 更新 Unity 場景中的 GameObjects
        UpdateGameObjects();
    }

    void OnDestroy()
    {
        CleanupSimulation();
    }
    
    void OnApplicationQuit()
    {
        CleanupSimulation();
    }

    private void InitializeSimulation()
    {
        // --- 1. 執行單位轉換並準備 FFI 資料 ---
        
        // 將用戶輸入的 timeStep (秒) 轉換為模擬時間單位
        double dt_sim_time = data.timeStep_seconds / (SECONDS_PER_YEAR / SIM_TIME_UNITS_PER_YEAR);

        var initialBodies = data.bodies.Select(b =>
        {
            // 將用戶輸入的速度 (AU/年) 轉換為 (AU/模擬時間單位)
            double vel_x = b.initialVelocity_au_per_year.x / SIM_TIME_UNITS_PER_YEAR;
            double vel_y = b.initialVelocity_au_per_year.y / SIM_TIME_UNITS_PER_YEAR;
            double vel_z = b.initialVelocity_au_per_year.z / SIM_TIME_UNITS_PER_YEAR;

            return new FfiBodyInit
            {
                position = new FfiVec3 { x = b.initialPosition_au.x, y = b.initialPosition_au.y, z = b.initialPosition_au.z },
                velocity = new FfiVec3 { x = vel_x, y = vel_y, z = vel_z },
                mass = b.mass_solar_masses,
                id = b.id
            };
        }).ToArray();

        // --- 2. 創建 Rust 模擬實例 ---
        uint bodyCount = (uint)initialBodies.Length;
        simulationPtr = simulation_create(
            dt_sim_time,
            data.minDistanceAuSquared,
            initialBodies,
            bodyCount
        );

        Debug.Log($"Rust simulation created. Pointer: {simulationPtr}, Bodies: {bodyCount}, dt (sim units): {dt_sim_time:G4}");

        // --- 3. 準備 Unity 視覺化物件 ---
        bodyGameObjects = new Dictionary<int, GameObject>();
        bodyStateBuffer = new FfiBodyState[bodyCount];
        
        foreach (var bodyData in data.bodies)
        {
            GameObject bodyObject;

            Vector3 initialPos_world = new Vector3(
                (float)(bodyData.initialPosition_au.x * worldScale),
                (float)(bodyData.initialPosition_au.y * worldScale),
                (float)(bodyData.initialPosition_au.z * worldScale)
            );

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

            // --- Set scale based on radius ---
            // 1. Convert physical radius from km to world units, maintaining the world scale.
            float radiusInWorldUnits = (float)(bodyData.radius_km / KM_PER_AU) * worldScale;

            // 2. Apply the visual scale factor. 
            //    visualRadiusScale = 1 means no visual adjustment.
            //    visualRadiusScale > 1 makes it appear larger than its scaled size.
            float visualRadius = radiusInWorldUnits * visualRadiusScale;

            // A primitive sphere has a diameter of 1 unit. Its scale must match the desired visual diameter.
            float visualDiameter = visualRadius * 2.0f;
            
            bodyObject.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);
            
            var renderer = bodyObject.GetComponent<Renderer>();
            if (renderer != null)
            {
                renderer.material.color = bodyData.color;
            }
            
            bodyGameObjects.Add(bodyData.id, bodyObject);
        }
    }

    private void UpdateGameObjects()
    {
        foreach (var state in bodyStateBuffer)
        {
            if (bodyGameObjects.TryGetValue(state.id, out GameObject go))
            {
                go.transform.position = new Vector3(
                    (float)(state.position.x * worldScale),
                    (float)(state.position.y * worldScale),
                    (float)(state.position.z * worldScale)
                );
            }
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