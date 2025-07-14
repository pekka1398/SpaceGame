using UnityEngine;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

public class OrbitManager : MonoBehaviour
{
    #region Inspector Settings
    [Header("Orbit Trail Settings")]
    [Tooltip("Length of past trajectory to show (in seconds)")]
    public float past_trajectory_length = 10000000f;
    
    [Tooltip("Length of future trajectory to show (in seconds)")]
    public float future_trajectory_length = 10000000f;
    
    [Header("Trail Appearance")]
    [Tooltip("Width of the trail lines")]
    public float lineWidth = 0.01f;
    
    [Tooltip("Material for past trails (will be set to red if null)")]
    public Material pastTrailMaterial;
    
    [Tooltip("Material for future trails (will be set to blue if null)")]
    public Material futureTrailMaterial;

    public Color past_color=Color.red;
    public Color future_color=Color.blue;
    #endregion

    #region Constants
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SAMPLING_INTERVAL_SIM_TIME = 0.05; // Sample every 0.1 sim time units
    #endregion

    #region FFI Imports
    private const string DllName = "spacegame_nbody";

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiVec3
    {
        public double x;
        public double y;
        public double z;
    }

    [DllImport(DllName)]
    private static extern ulong simulation_get_positions_at_time(IntPtr simPtr, double t, [Out] FfiVec3[] out_positions, ulong len);
    #endregion

    #region Private Variables
    private SimulationManager simulationManager;
    private Dictionary<long, TrailData> bodyTrails;
    private FfiVec3[] queryPositions;
    private bool isInitialized = false;
    private double lastUpdateTime = double.MinValue;
    #endregion

    #region Trail Data Structure
    private class TrailData
    {
        public GameObject pastTrailObj;
        public GameObject futureTrailObj;
        public LineRenderer pastLineRenderer;
        public LineRenderer futureLineRenderer;
        public List<Vector3> pastPoints;
        public List<Vector3> futurePoints;
        public string bodyName;
        public long bodyId;

        public TrailData(string name, long id)
        {
            bodyName = name;
            bodyId = id;
            pastPoints = new List<Vector3>();
            futurePoints = new List<Vector3>();
        }
    }
    #endregion

    void Start()
    {
        // Find SimulationManager on the same GameObject
        simulationManager = GetComponent<SimulationManager>();
        if (simulationManager == null)
        {
            Debug.LogError("OrbitManager: SimulationManager not found on the same GameObject!");
            enabled = false;
            return;
        }

        // Wait for SimulationManager to initialize
        InitializeTrails();
    }

    void Update()
    {
        if (!isInitialized || simulationManager == null || simulationManager.data == null)
            return;

        // Only update trails when simulation time has advanced significantly
        double currentSimTime = simulationManager.current_gametime_by_sim_time;
        if (Math.Abs(currentSimTime - lastUpdateTime) < SAMPLING_INTERVAL_SIM_TIME * 0.5)
            return;

        UpdateAllTrails();
        lastUpdateTime = currentSimTime;
    }

    private void InitializeTrails()
    {
        if (simulationManager.data == null || SimulationManager.bodyGameObjects == null)
        {
            // Try again next frame
            Invoke(nameof(InitializeTrails), 0.1f);
            return;
        }

        bodyTrails = new Dictionary<long, TrailData>();
        queryPositions = new FfiVec3[simulationManager.data.bodies.Count];

        // Create trail objects for each body
        for (int i = 0; i < simulationManager.data.bodies.Count; i++)
        {
            var bodyData = simulationManager.data.bodies[i];
            CreateTrailForBody(bodyData);
        }

        isInitialized = true;
        Debug.Log($"OrbitManager: Initialized trails for {bodyTrails.Count} bodies");
    }

    private void CreateTrailForBody(BodyData bodyData)
    {
        var trailData = new TrailData(bodyData.name, bodyData.id);

        // Create past trail object
        trailData.pastTrailObj = new GameObject($"{bodyData.name}_PastTrail");
        trailData.pastTrailObj.transform.SetParent(this.transform);
        trailData.pastLineRenderer = trailData.pastTrailObj.AddComponent<LineRenderer>();
        SetupLineRenderer(trailData.pastLineRenderer, past_color, pastTrailMaterial);

        // Create future trail object
        trailData.futureTrailObj = new GameObject($"{bodyData.name}_FutureTrail");
        trailData.futureTrailObj.transform.SetParent(this.transform);
        trailData.futureLineRenderer = trailData.futureTrailObj.AddComponent<LineRenderer>();
        SetupLineRenderer(trailData.futureLineRenderer, future_color, futureTrailMaterial);

        bodyTrails[bodyData.id] = trailData;
    }

    private void SetupLineRenderer(LineRenderer lr, Color color, Material material)
    {
        lr.useWorldSpace = true;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
        lr.numCapVertices = 0;
        lr.numCornerVertices = 0;
        lr.positionCount = 0;

        if (material != null)
        {
            lr.material = material;
        }
        else
        {
            // Create simple unlit material with the specified color
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.material.color = color;
        }
    }

    private void UpdateAllTrails()
    {
        double currentSimTime = simulationManager.current_gametime_by_sim_time;

        foreach (var trailData in bodyTrails.Values)
        {
            UpdatePastTrail(trailData, currentSimTime);
            UpdateFutureTrail(trailData, currentSimTime);
            RefreshLineRenderers(trailData);
        }
    }

    private void UpdatePastTrail(TrailData trailData, double currentSimTime)
    {
        trailData.pastPoints.Clear();

        // Convert past trajectory length from seconds to sim time units
        double pastLengthSimTime = SecondsToSimTime(past_trajectory_length);
        double startTime = Math.Max(0, currentSimTime - pastLengthSimTime);

        // Sample positions from currentSimTime backwards to startTime
        for (double t = currentSimTime; t >= startTime; t -= SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, trailData.bodyId, out Vector3 position))
            {
                trailData.pastPoints.Add(position);
            }
            else
            {
                // No more data available, stop sampling
                break;
            }
        }

        // Reverse the list so points are ordered from oldest to newest for proper line rendering
        trailData.pastPoints.Reverse();
    }

    private void UpdateFutureTrail(TrailData trailData, double currentSimTime)
    {
        trailData.futurePoints.Clear();

        // Convert future trajectory length from seconds to sim time units
        double futureLengthSimTime = SecondsToSimTime(future_trajectory_length);
        double endTime = currentSimTime + futureLengthSimTime;

        // Sample positions from currentSimTime to endTime
        for (double t = currentSimTime; t <= endTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, trailData.bodyId, out Vector3 position))
            {
                trailData.futurePoints.Add(position);
            }
            else
            {
                // No more data available, stop sampling
                break;
            }
        }
    }

    private bool SamplePositionAtTime(double simTime, long bodyId, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;

        // Get simulation pointer from SimulationManager
        var simPtr = GetSimulationPointer();
        if (simPtr == IntPtr.Zero)
            return false;

        // Query positions from simulation
        ulong positionCount = simulation_get_positions_at_time(simPtr, simTime, queryPositions, (ulong)queryPositions.Length);
        
        if (positionCount == 0)
            return false;

        // Find the position for our specific body
        // Assuming bodies are in the same order as in SimulationData
        int bodyIndex = FindBodyIndex(bodyId);
        if (bodyIndex < 0 || bodyIndex >= (int)positionCount)
            return false;

        // Convert from AU to Unity world coordinates
        var pos = queryPositions[bodyIndex];
        worldPosition = new Vector3(
            (float)(pos.x * simulationManager.worldScale),
            (float)(pos.y * simulationManager.worldScale),
            (float)(pos.z * simulationManager.worldScale)
        );

        return true;
    }

    private int FindBodyIndex(long bodyId)
    {
        for (int i = 0; i < simulationManager.data.bodies.Count; i++)
        {
            if (simulationManager.data.bodies[i].id == bodyId)
                return i;
        }
        return -1;
    }

    private void RefreshLineRenderers(TrailData trailData)
    {
        // Update past trail line renderer
        if (trailData.pastPoints.Count > 1)
        {
            trailData.pastLineRenderer.positionCount = trailData.pastPoints.Count;
            trailData.pastLineRenderer.SetPositions(trailData.pastPoints.ToArray());
            trailData.pastLineRenderer.enabled = true;
        }
        else
        {
            trailData.pastLineRenderer.enabled = false;
        }

        // Update future trail line renderer
        if (trailData.futurePoints.Count > 1)
        {
            trailData.futureLineRenderer.positionCount = trailData.futurePoints.Count;
            trailData.futureLineRenderer.SetPositions(trailData.futurePoints.ToArray());
            trailData.futureLineRenderer.enabled = true;
        }
        else
        {
            trailData.futureLineRenderer.enabled = false;
        }
    }

    private double SecondsToSimTime(float seconds)
    {
        return (seconds / SECONDS_PER_YEAR) * SIM_TIME_UNITS_PER_YEAR;
    }

    private IntPtr GetSimulationPointer()
    {
        // Access private field using reflection
        var field = typeof(SimulationManager).GetField("simulationPtr", 
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        
        if (field != null)
        {
            return (IntPtr)field.GetValue(simulationManager);
        }
        
        return IntPtr.Zero;
    }

    void OnDestroy()
    {
        // Clean up trail objects
        if (bodyTrails != null)
        {
            foreach (var trailData in bodyTrails.Values)
            {
                if (trailData.pastTrailObj != null)
                    DestroyImmediate(trailData.pastTrailObj);
                if (trailData.futureTrailObj != null)
                    DestroyImmediate(trailData.futureTrailObj);
            }
            bodyTrails.Clear();
        }
    }
}