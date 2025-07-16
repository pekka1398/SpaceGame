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

    public Color past_color = Color.red;
    public Color future_color = Color.blue;
    #endregion

    #region Constants
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SAMPLING_INTERVAL_SIM_TIME = 0.001; // Sample every 0.1 sim time units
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

    #region Trail Data Structure - MODIFIED
    private struct TrajectoryPoint
    {
        public Vector3 position;
        public double simTime;
        
        public TrajectoryPoint(Vector3 pos, double time)
        {
            position = pos;
            simTime = time;
        }
    }
    
    private class TrailData
    {
        public GameObject pastTrailObj;
        public GameObject futureTrailObj;
        public CustomLineRenderer pastCustomRenderer;    // CHANGED: Was pastLineRenderer
        public CustomLineRenderer futureCustomRenderer;  // CHANGED: Was futureLineRenderer
        public List<TrajectoryPoint> pastPoints;
        public List<TrajectoryPoint> futurePoints;
        public string bodyName;
        public long bodyId;
        public bool isInitialBuildComplete;

        public TrailData(string name, long id)
        {
            bodyName = name;
            bodyId = id;
            pastPoints = new List<TrajectoryPoint>();
            futurePoints = new List<TrajectoryPoint>();
            isInitialBuildComplete = false;
        }
        
        // Helper methods to get Vector3 arrays for rendering
        public List<Vector3> GetPastPositions()
        {
            var positions = new List<Vector3>(pastPoints.Count);
            for (int i = 0; i < pastPoints.Count; i++)
            {
                positions.Add(pastPoints[i].position);
            }
            return positions;
        }
        
        public List<Vector3> GetFuturePositions()
        {
            var positions = new List<Vector3>(futurePoints.Count);
            for (int i = 0; i < futurePoints.Count; i++)
            {
                positions.Add(futurePoints[i].position);
            }
            return positions;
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

        double currentSimTime = simulationManager.current_gametime_by_sim_time;
        
        // Update trails every frame now (since we made it efficient)
        UpdateAllTrails(currentSimTime);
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

        // Create past trail object - MODIFIED
        trailData.pastTrailObj = new GameObject($"{bodyData.name}_PastTrail");
        trailData.pastTrailObj.transform.SetParent(this.transform);
        trailData.pastCustomRenderer = trailData.pastTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.pastCustomRenderer, past_color, pastTrailMaterial);

        // Create future trail object - MODIFIED
        trailData.futureTrailObj = new GameObject($"{bodyData.name}_FutureTrail");
        trailData.futureTrailObj.transform.SetParent(this.transform);
        trailData.futureCustomRenderer = trailData.futureTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.futureCustomRenderer, future_color, futureTrailMaterial);

        bodyTrails[bodyData.id] = trailData;
    }

    private void SetupCustomLineRenderer(CustomLineRenderer clr, Color color, Material material)
    {
        clr.lineWidth = lineWidth;
        clr.lineColor = color;
        clr.showLine = true;
        
        if (material != null)
        {
            clr.lineMaterial = material;
        }
        // If material is null, CustomLineRenderer will create a default material with the specified color
    }

    private void UpdateAllTrails(double currentSimTime)
    {
        foreach (var trailData in bodyTrails.Values)
        {
            if (!trailData.isInitialBuildComplete)
            {
                // Initial complete build
                BuildCompleteTrail(trailData, currentSimTime);
                trailData.isInitialBuildComplete = true;
            }
            else
            {
                // Incremental updates
                UpdateTrailIncremental(trailData, currentSimTime);
            }
            
            RefreshCustomRenderers(trailData);
        }
    }

    private void BuildCompleteTrail(TrailData trailData, double currentSimTime)
    {
        Debug.Log($"Building complete trail for {trailData.bodyName}");
        
        // Build past trail
        BuildPastTrail(trailData, currentSimTime);
        
        // Build future trail  
        BuildFutureTrail(trailData, currentSimTime);
    }

    private void BuildPastTrail(TrailData trailData, double currentSimTime)
    {
        trailData.pastPoints.Clear();
        
        double pastLengthSimTime = SecondsToSimTime(past_trajectory_length);
        double startTime = Math.Max(0, currentSimTime - pastLengthSimTime);

        // Sample from oldest to newest (for proper ordering)
        for (double t = startTime; t <= currentSimTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, trailData.bodyId, out Vector3 position))
            {
                trailData.pastPoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }
    }

    private void BuildFutureTrail(TrailData trailData, double currentSimTime)
    {
        trailData.futurePoints.Clear();
        
        double futureLengthSimTime = SecondsToSimTime(future_trajectory_length);
        double endTime = currentSimTime + futureLengthSimTime;

        // Sample from current to furthest future
        for (double t = currentSimTime + SAMPLING_INTERVAL_SIM_TIME; t <= endTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, trailData.bodyId, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }
    }

    private void UpdateTrailIncremental(TrailData trailData, double currentSimTime)
    {
        // Zone 1: Extend past trail backwards from oldest point
        ExtendPastTrailBackwards(trailData, currentSimTime);
        
        // Zone 2: Update current position and manage past/future boundary
        UpdateCurrentPosition(trailData, currentSimTime);
        
        // Zone 3: Extend future trail forwards from furthest point
        ExtendFutureTrailForwards(trailData, currentSimTime);
        
        // Clean up old points that exceed trail length limits
        CleanupOldPoints(trailData, currentSimTime);
    }

    private void ExtendPastTrailBackwards(TrailData trailData, double currentSimTime)
    {
        if (trailData.pastPoints.Count == 0) return;
        
        // Find oldest time we currently have
        double oldestTime = trailData.pastPoints[0].simTime;
        double pastLimit = currentSimTime - SecondsToSimTime(past_trajectory_length);
        
        // Query backwards until no more data or reach limit
        List<TrajectoryPoint> newOldPoints = new List<TrajectoryPoint>();
        
        for (double queryTime = oldestTime - SAMPLING_INTERVAL_SIM_TIME; 
             queryTime >= pastLimit; 
             queryTime -= SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(queryTime, trailData.bodyId, out Vector3 position))
            {
                newOldPoints.Insert(0, new TrajectoryPoint(position, queryTime));
            }
            else
            {
                break; // No more data available
            }
        }
        
        // Add new old points to beginning of past trail
        trailData.pastPoints.InsertRange(0, newOldPoints);
    }

    private void UpdateCurrentPosition(TrailData trailData, double currentSimTime)
    {
        // Add current position to end of past trail if we don't have it yet
        bool hasCurrentPosition = trailData.pastPoints.Count > 0 && 
                                 Math.Abs(trailData.pastPoints[trailData.pastPoints.Count - 1].simTime - currentSimTime) < SAMPLING_INTERVAL_SIM_TIME * 0.5;
        
        if (!hasCurrentPosition)
        {
            if (SamplePositionAtTime(currentSimTime, trailData.bodyId, out Vector3 currentPos))
            {
                trailData.pastPoints.Add(new TrajectoryPoint(currentPos, currentSimTime));
            }
        }
        
        // Move points from future to past that are now in the past
        while (trailData.futurePoints.Count > 0 && trailData.futurePoints[0].simTime <= currentSimTime)
        {
            var point = trailData.futurePoints[0];
            trailData.futurePoints.RemoveAt(0);
            trailData.pastPoints.Add(point);
        }
    }

    private void ExtendFutureTrailForwards(TrailData trailData, double currentSimTime)
    {
        // Find furthest time we currently have
        double furthestTime = currentSimTime;
        if (trailData.futurePoints.Count > 0)
        {
            furthestTime = trailData.futurePoints[trailData.futurePoints.Count - 1].simTime;
        }
        
        double futureLimit = currentSimTime + SecondsToSimTime(future_trajectory_length);
        
        // Query forwards until no more data or reach limit
        for (double queryTime = furthestTime + SAMPLING_INTERVAL_SIM_TIME; 
             queryTime <= futureLimit; 
             queryTime += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(queryTime, trailData.bodyId, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, queryTime));
            }
            else
            {
                break; // No more data available
            }
        }
    }

    private void CleanupOldPoints(TrailData trailData, double currentSimTime)
    {
        // Remove past points that are too old
        double pastLimit = currentSimTime - SecondsToSimTime(past_trajectory_length);
        while (trailData.pastPoints.Count > 0 && trailData.pastPoints[0].simTime < pastLimit)
        {
            trailData.pastPoints.RemoveAt(0);
        }
        
        // Remove future points that are too far
        double futureLimit = currentSimTime + SecondsToSimTime(future_trajectory_length);
        while (trailData.futurePoints.Count > 0 && 
               trailData.futurePoints[trailData.futurePoints.Count - 1].simTime > futureLimit)
        {
            trailData.futurePoints.RemoveAt(trailData.futurePoints.Count - 1);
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

    private void RefreshCustomRenderers(TrailData trailData)  // CHANGED: Was RefreshLineRenderers
    {
        // Update past trail custom renderer
        var pastPositions = trailData.GetPastPositions();
        if (pastPositions.Count > 1)
        {
            trailData.pastCustomRenderer.SetPoints(pastPositions);
            trailData.pastCustomRenderer.showLine = true;
        }
        else
        {
            trailData.pastCustomRenderer.showLine = false;
        }

        // Update future trail custom renderer
        var futurePositions = trailData.GetFuturePositions();
        if (futurePositions.Count > 1)
        {
            trailData.futureCustomRenderer.SetPoints(futurePositions);
            trailData.futureCustomRenderer.showLine = true;
        }
        else
        {
            trailData.futureCustomRenderer.showLine = false;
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