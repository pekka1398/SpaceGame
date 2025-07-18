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

    [Header("Ship Trail Settings")]
    [Tooltip("Color for ship past trails")]
    public Color ship_past_color = Color.yellow;

    [Tooltip("Color for ship future trails")]
    public Color ship_future_color = Color.cyan;
    #endregion

    #region Constants
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SAMPLING_INTERVAL_SIM_TIME = 0.001; // very dense sampling interval for trails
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
    private static extern ulong simulation_get_all_celestials_positions_at_time(IntPtr simPtr, double t, [Out] FfiVec3[] out_positions, ulong len);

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

    #region Private Variables
    private SimulationManager simulationManager;
    private Dictionary<long, TrailData> bodyTrails;
    private Dictionary<long, TrailData> shipTrails;

    private FfiVec3[] bodyQueryPositions; // for celestial bodies
    private FfiVec3[] shipQueryPositions; // for ships
    private FfiVec3[] shipQueryVelocities; // for ships
    private ulong[] shipQueryIds; // for ships

    private bool isInitialized = false;
    private double lastUpdateTime = double.MinValue;
    private int lastKnownShipCount = 0; // Track ship count changes
    #endregion

    #region Trail Data Structure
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
        public CustomLineRenderer pastCustomRenderer;
        public CustomLineRenderer futureCustomRenderer;
        public List<TrajectoryPoint> pastPoints;
        public List<TrajectoryPoint> futurePoints;
        public string bodyName;
        public long bodyId;
        public bool isInitialBuildComplete;
        public bool isShip; // NEW: Track if this is a ship trail

        public TrailData(string name, long id, bool isShip = false)
        {
            bodyName = name;
            bodyId = id;
            this.isShip = isShip;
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

        // Check if ship count has changed and reinitialize ship trails if needed
        CheckAndUpdateShipTrails();

        // Update all trails every frame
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

        // Initialize body trails
        bodyTrails = new Dictionary<long, TrailData>();
        bodyQueryPositions = new FfiVec3[simulationManager.data.bodies.Count];

        // Create trail objects for each celestial body
        for (int i = 0; i < simulationManager.data.bodies.Count; i++)
        {
            var bodyData = simulationManager.data.bodies[i];
            CreateTrailForBody(bodyData);
        }

        // Initialize ship trails
        InitializeShipTrails();

        isInitialized = true;
        Debug.Log($"OrbitManager: Initialized trails for {bodyTrails.Count} bodies and {shipTrails.Count} ships");
    }

    private void InitializeShipTrails()
    {
        shipTrails = new Dictionary<long, TrailData>();

        if (simulationManager.data.ships != null && simulationManager.data.ships.Count > 0)
        {
            // Initialize arrays for ship queries
            int shipCount = simulationManager.data.ships.Count;
            shipQueryPositions = new FfiVec3[shipCount];
            shipQueryVelocities = new FfiVec3[shipCount];
            shipQueryIds = new ulong[shipCount];
            lastKnownShipCount = shipCount;

            // Create trail objects for each ship
            for (int i = 0; i < simulationManager.data.ships.Count; i++)
            {
                var shipData = simulationManager.data.ships[i];
                CreateTrailForShip(shipData);
            }
        }
        else
        {
            lastKnownShipCount = 0;
        }
    }

    private void CheckAndUpdateShipTrails()
    {
        int currentShipCount = simulationManager.data.ships?.Count ?? 0;

        if (currentShipCount != lastKnownShipCount)
        {
            Debug.Log($"Ship count changed from {lastKnownShipCount} to {currentShipCount}, reinitializing ship trails");

            // Clean up existing ship trails
            CleanupShipTrails();

            // Reinitialize with new count
            InitializeShipTrails();
        }
    }

    private void CleanupShipTrails()
    {
        if (shipTrails != null)
        {
            foreach (var trailData in shipTrails.Values)
            {
                if (trailData.pastTrailObj != null)
                    DestroyImmediate(trailData.pastTrailObj);
                if (trailData.futureTrailObj != null)
                    DestroyImmediate(trailData.futureTrailObj);
            }
            shipTrails.Clear();
        }
    }

    private void CreateTrailForBody(BodyData bodyData)
    {
        var trailData = new TrailData(bodyData.name, bodyData.id, false);

        // Create past trail object
        trailData.pastTrailObj = new GameObject($"{bodyData.name}_PastTrail");
        trailData.pastTrailObj.transform.SetParent(this.transform);
        trailData.pastCustomRenderer = trailData.pastTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.pastCustomRenderer, past_color, pastTrailMaterial);

        // Create future trail object
        trailData.futureTrailObj = new GameObject($"{bodyData.name}_FutureTrail");
        trailData.futureTrailObj.transform.SetParent(this.transform);
        trailData.futureCustomRenderer = trailData.futureTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.futureCustomRenderer, future_color, futureTrailMaterial);

        bodyTrails[bodyData.id] = trailData;
    }

    private void CreateTrailForShip(ShipData shipData)
    {
        var trailData = new TrailData(shipData.name, shipData.id, true);

        // Create past trail object for ship
        trailData.pastTrailObj = new GameObject($"{shipData.name}_Ship_PastTrail");
        trailData.pastTrailObj.transform.SetParent(this.transform);
        trailData.pastCustomRenderer = trailData.pastTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.pastCustomRenderer, ship_past_color, pastTrailMaterial);

        // Create future trail object for ship
        trailData.futureTrailObj = new GameObject($"{shipData.name}_Ship_FutureTrail");
        trailData.futureTrailObj.transform.SetParent(this.transform);
        trailData.futureCustomRenderer = trailData.futureTrailObj.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.futureCustomRenderer, ship_future_color, futureTrailMaterial);

        shipTrails[shipData.id] = trailData;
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
        // Update celestial body trails
        foreach (var trailData in bodyTrails.Values)
        {
            if (!trailData.isInitialBuildComplete)
            {
                BuildCompleteTrail(trailData, currentSimTime);
                trailData.isInitialBuildComplete = true;
            }
            else
            {
                UpdateTrailIncremental(trailData, currentSimTime);
            }

            RefreshCustomRenderers(trailData);
        }

        // Update ship trails
        foreach (var trailData in shipTrails.Values)
        {
            if (!trailData.isInitialBuildComplete)
            {
                BuildCompleteTrail(trailData, currentSimTime);
                trailData.isInitialBuildComplete = true;
            }
            else
            {
                UpdateTrailIncremental(trailData, currentSimTime);
            }

            RefreshCustomRenderers(trailData);
        }
    }

    private void BuildCompleteTrail(TrailData trailData, double currentSimTime)
    {
        Debug.Log($"Building complete trail for {trailData.bodyName} ({(trailData.isShip ? "Ship" : "Body")})");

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
            if (SamplePositionAtTime(t, trailData.bodyId, trailData.isShip, out Vector3 position))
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
            if (SamplePositionAtTime(t, trailData.bodyId, trailData.isShip, out Vector3 position))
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
            if (SamplePositionAtTime(queryTime, trailData.bodyId, trailData.isShip, out Vector3 position))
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
            if (SamplePositionAtTime(currentSimTime, trailData.bodyId, trailData.isShip, out Vector3 currentPos))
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
            if (SamplePositionAtTime(queryTime, trailData.bodyId, trailData.isShip, out Vector3 position))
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

    private bool SamplePositionAtTime(double simTime, long objectId, bool isShip, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;

        // Get simulation pointer from SimulationManager
        var simPtr = GetSimulationPointer();
        if (simPtr == IntPtr.Zero)
            return false;

        if (isShip)
        {
            return SampleShipPositionAtTime(simPtr, simTime, objectId, out worldPosition);
        }
        else
        {
            return SampleBodyPositionAtTime(simPtr, simTime, objectId, out worldPosition);
        }
    }

    private bool SampleBodyPositionAtTime(IntPtr simPtr, double simTime, long bodyId, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;

        // Query positions from simulation
        ulong positionCount = simulation_get_all_celestials_positions_at_time(simPtr, simTime, bodyQueryPositions, (ulong)bodyQueryPositions.Length);

        if (positionCount == 0)
            return false;

        // Find the position for our specific body
        int bodyIndex = FindBodyIndex(bodyId);
        if (bodyIndex < 0 || bodyIndex >= (int)positionCount)
            return false;

        // Convert from AU to Unity world coordinates
        var pos = bodyQueryPositions[bodyIndex];
        worldPosition = new Vector3(
            (float)(pos.x * simulationManager.worldScale),
            (float)(pos.y * simulationManager.worldScale),
            (float)(pos.z * simulationManager.worldScale)
        );

        return true;
    }

    private bool SampleShipPositionAtTime(IntPtr simPtr, double simTime, long shipId, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;

        // Use single ship query for precision
        FfiVec3 position, velocity;
        uint result = simulation_get_single_ship_position_and_velocity_at_time(simPtr, (ulong)shipId, simTime, out position, out velocity);

        if (result == 0)
            return false;

        // Convert from AU to Unity world coordinates
        worldPosition = new Vector3(
            (float)(position.x * simulationManager.worldScale),
            (float)(position.y * simulationManager.worldScale),
            (float)(position.z * simulationManager.worldScale)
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

    private void RefreshCustomRenderers(TrailData trailData)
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
        // Clean up body trail objects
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

        // Clean up ship trail objects
        CleanupShipTrails();
    }
}