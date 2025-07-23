using UnityEngine;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

/// <summary>
/// Complete implementation of the wrapper system for SimulationManager.
/// This replaces the old OrbitManager.cs with a distributed, service-oriented architecture.
/// 
/// IMPLEMENTATION COMPLETE:
/// 1. ✅ Wrappers integrate with SimulationManager via SimulationObjectRegistry
/// 2. ✅ TrailServiceConfig provides centralized trail settings
/// 3. ✅ All trail logic moved from OrbitManager to BodyWrapper/ShipWrapper
/// 4. ✅ OrbitManager.cs removed - system now uses SimulationManager.trailConfig
/// </summary>

#region Minimal Data Implementations

/// <summary>
/// TrajectoryPoint structure - moved from OrbitManager
/// </summary>
public struct TrajectoryPoint
{
    public Vector3 position;
    public double simTime;

    public TrajectoryPoint(Vector3 pos, double time)
    {
        position = pos;
        simTime = time;
    }
}

/// <summary>
/// Enhanced trail data with actual GameObject and CustomLineRenderer support
/// This replaces the minimal version from the previous implementation
/// </summary>
public class TrailDataImpl : ITrailData
{
    #region GameObjects and Renderers (moved from OrbitManager)
    // Trail GameObjects - same as your OrbitManager.TrailData
    public GameObject pastTrailObject;
    public GameObject futureTrailObject;
    public CustomLineRenderer pastRenderer;
    public CustomLineRenderer futureRenderer;
    #endregion

    #region Trail Points (moved from OrbitManager)
    // Trail point data - same structure as your OrbitManager
    public List<TrajectoryPoint> pastPoints = new List<TrajectoryPoint>();
    public List<TrajectoryPoint> futurePoints = new List<TrajectoryPoint>();
    public bool isInitialBuildComplete = false;
    #endregion

    #region State
    private bool isInitialized = false;
    #endregion

    #region ITrailData Implementation
    public bool IsInitialized => isInitialized;
    public int PastPointCount => pastPoints.Count;
    public int FuturePointCount => futurePoints.Count;

    public List<Vector3> GetPastPositions()
    {
        var positions = new List<Vector3>(pastPoints.Count);
        foreach (var point in pastPoints)
        {
            positions.Add(point.position);
        }
        return positions;
    }

    public List<Vector3> GetFuturePositions()
    {
        var positions = new List<Vector3>(futurePoints.Count);
        foreach (var point in futurePoints)
        {
            positions.Add(point.position);
        }
        return positions;
    }

    public void ClearTrails()
    {
        pastPoints.Clear();
        futurePoints.Clear();
        isInitialBuildComplete = false;
    }

    public Bounds GetTrailBounds()
    {
        if (pastPoints.Count == 0 && futurePoints.Count == 0)
            return new Bounds();

        Vector3 min = Vector3.positiveInfinity;
        Vector3 max = Vector3.negativeInfinity;

        foreach (var point in pastPoints)
        {
            min = Vector3.Min(min, point.position);
            max = Vector3.Max(max, point.position);
        }

        foreach (var point in futurePoints)
        {
            min = Vector3.Min(min, point.position);
            max = Vector3.Max(max, point.position);
        }

        Vector3 center = (min + max) * 0.5f;
        Vector3 size = max - min;
        return new Bounds(center, size);
    }
    #endregion

    #region Helper Methods for ShipWrapper
    /// <summary>
    /// Add a position to the past trail (for simple ship trail updates)
    /// </summary>
    public void AddPastPosition(Vector3 worldPosition)
    {
        double currentTime = Time.time; // Simplified - ships can use Unity time
        pastPoints.Add(new TrajectoryPoint(worldPosition, currentTime));

        // Keep reasonable trail length
        if (pastPoints.Count > 1000)
        {
            pastPoints.RemoveAt(0);
        }
    }
    #endregion

    #region Internal Trail Management (moved from OrbitManager)
    internal void MarkInitialized()
    {
        isInitialized = true;
    }

    internal void DestroyGameObjects()
    {
        if (pastTrailObject != null)
        {
            UnityEngine.Object.DestroyImmediate(pastTrailObject);
            pastTrailObject = null;
            pastRenderer = null;
        }

        if (futureTrailObject != null)
        {
            UnityEngine.Object.DestroyImmediate(futureTrailObject);
            futureTrailObject = null;
            futureRenderer = null;
        }

        isInitialized = false;
    }
    #endregion
}
#endregion

#region Minimal Wrapper Implementations


/// <summary>
/// Enhanced BodyWrapper with actual trail logic moved from OrbitManager
/// This replaces the minimal version from the previous implementation
/// </summary>
public class BodyWrapper : ITrailProvider, IIconProvider, ICameraTarget
{
    #region Core Data
    private BodyData bodyData;
    private int bodyIndex;
    private SimulationManager simManager;
    private TrailDataImpl trailData;
    private TrailServiceConfig trailConfig;
    private IconServiceConfig iconConfig;
    private bool servicesInitialized = false;
    private static float lastWarningTime = 0f;
    #endregion

    #region Trail Constants (moved from OrbitManager)
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SAMPLING_INTERVAL_SIM_TIME = 0.001; // Same as your OrbitManager
    #endregion

    #region FFI Structures (moved from OrbitManager)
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
    #endregion

    #region Constructor
    public BodyWrapper(BodyData data, int index)
    {
        bodyData = data;
        bodyIndex = index;
        trailData = new TrailDataImpl();
    }
    #endregion

    #region ISimulationObject Implementation
    public long Id => bodyData.id;
    public string Name => bodyData.name;
    public Vector3d Position_AU => bodyData.initialPosition_au;
    public Vector3d Velocity_AU_Per_Day => bodyData.initialVelocity_au_per_day;
    public Color Color => bodyData.color;
    public bool IsShip => false;
    public bool IsActive => GameObject != null && GameObject.activeInHierarchy;

    public GameObject GameObject
    {
        get => (SimulationManager.bodyGameObjects != null && bodyIndex < SimulationManager.bodyGameObjects.Count)
               ? SimulationManager.bodyGameObjects[bodyIndex] : null;
        set => throw new InvalidOperationException("Cannot directly set GameObject for body");
    }

    public void InitializeServices(SimulationManager manager)
    {
        simManager = manager;
        iconConfig = manager.iconConfig;
        servicesInitialized = true;
    }

    public void UpdateServices(double currentSimTime, float deltaTime)
    {
        if (!servicesInitialized) return;

        // Update trails with real logic (moved from OrbitManager)
        if (ShowTrails && trailData.IsInitialized)
        {
            UpdateTrails(currentSimTime, GetSimulationPointer(), simManager.worldScale);
        }

        // Update icons with real logic (moved from IconOverlay)
        if (ShowIcon && iconInitialized)
        {
            var camera = Camera.main;
            // Find any Canvas in the scene for UI rendering
            Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();

            if (camera != null && canvas != null)
            {
                UpdateIcon(camera, canvas, iconConfig?.screenEdgeBuffer ?? 50f);
            }
            else
            {
                // Throttled warnings to prevent spam
                if (Time.time - lastWarningTime > 5f) // Warn every 5 seconds max
                {
                    if (camera == null) Debug.LogWarning("Camera.main not found for icon updates");
                    if (canvas == null) Debug.LogWarning("Canvas not found for icon updates");
                    lastWarningTime = Time.time;
                }
            }
        }
    }

    public void LateUpdateServices()
    {
        // Any late update operations
    }

    public void CleanupServices()
    {
        CleanupTrails();
        Debug.Log($"🧹 Services cleaned up for body: {Name}");
    }

    public T Accept<T>(ISimulationObjectVisitor<T> visitor)
    {
        return visitor.VisitBody(bodyData, this);
    }
    #endregion

    #region ITrailProvider Implementation (Using TrailServiceConfig)
    public bool ShowTrails => true;
    public Color PastTrailColor => trailConfig?.bodyPastColor ?? Color.red;
    public Color FutureTrailColor => trailConfig?.bodyFutureColor ?? Color.blue;
    public float TrailWidth => trailConfig?.defaultWidth ?? 0.01f;
    public float PastTrailLength_Seconds => trailConfig?.defaultPastLength ?? 10000000f;
    public float FutureTrailLength_Seconds => trailConfig?.defaultFutureLength ?? 10000000f;

    /// <summary>
    /// Initialize trail GameObjects using TrailServiceConfig from SimulationManager
    /// </summary>
    public void InitializeTrails(Transform parent, TrailServiceConfig config)
    {
        if (trailData.IsInitialized) return;

        // Store config for later use
        trailConfig = config;


        // Create past trail GameObject
        trailData.pastTrailObject = new GameObject($"{Name}_PastTrail");
        trailData.pastTrailObject.transform.SetParent(parent);
        trailData.pastRenderer = trailData.pastTrailObject.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.pastRenderer, config.bodyPastColor, config.pastTrailMaterial);

        // Create future trail GameObject
        trailData.futureTrailObject = new GameObject($"{Name}_FutureTrail");
        trailData.futureTrailObject.transform.SetParent(parent);
        trailData.futureRenderer = trailData.futureTrailObject.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.futureRenderer, config.bodyFutureColor, config.futureTrailMaterial);

        trailData.MarkInitialized();
    }

    /// <summary>
    /// Update trail data - moved logic from OrbitManager.UpdateAllTrails()
    /// This is the MAIN trail update logic from your OrbitManager
    /// </summary>
    public void UpdateTrails(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        if (!trailData.IsInitialized) return;

        // Use the same logic structure as your OrbitManager.UpdateAllTrails()
        if (!trailData.isInitialBuildComplete)
        {
            BuildCompleteTrail(currentSimTime, simulationPtr, worldScale);
            trailData.isInitialBuildComplete = true;
            Debug.Log($"🛤️ Initial trail build complete for {Name}");
        }
        else
        {
            UpdateTrailIncremental(currentSimTime, simulationPtr, worldScale);
        }

        // Refresh renderers (same as OrbitManager.RefreshCustomRenderers)
        RefreshCustomRenderers();
    }

    public void SetTrailVisibility(bool visible)
    {
        if (trailData.pastTrailObject != null) trailData.pastTrailObject.SetActive(visible);
        if (trailData.futureTrailObject != null) trailData.futureTrailObject.SetActive(visible);
    }

    public void CleanupTrails()
    {
        trailData.DestroyGameObjects();
        Debug.Log($"🧹 Trails cleaned up for body: {Name}");
    }

    public ITrailData GetTrailData() => trailData;
    #endregion

    #region Trail Logic Methods (moved from OrbitManager)

    /// <summary>
    /// Setup CustomLineRenderer - moved from OrbitManager.SetupCustomLineRenderer()
    /// </summary>
    private void SetupCustomLineRenderer(CustomLineRenderer clr, Color color, Material material)
    {
        clr.lineWidth = TrailWidth;
        clr.lineColor = color;
        clr.showLine = true;

        if (material != null)
        {
            clr.lineMaterial = material;
        }
    }

    /// <summary>
    /// Build complete trail - moved from OrbitManager.BuildCompleteTrail()
    /// </summary>
    private void BuildCompleteTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        Debug.Log($"🛤️ Building complete trail for {Name}");

        // Build past trail
        BuildPastTrail(currentSimTime, simulationPtr, worldScale);

        // Build future trail  
        BuildFutureTrail(currentSimTime, simulationPtr, worldScale);
    }

    /// <summary>
    /// Build past trail - moved from OrbitManager.BuildPastTrail()
    /// </summary>
    private void BuildPastTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        trailData.pastPoints.Clear();

        double pastLengthSimTime = SecondsToSimTime(PastTrailLength_Seconds);
        double startTime = Math.Max(0, currentSimTime - pastLengthSimTime);

        // Sample from oldest to newest (same logic as OrbitManager)
        for (double t = startTime; t <= currentSimTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.pastPoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }

        Debug.Log($"🛤️ Built past trail for {Name}: {trailData.pastPoints.Count} points");
    }

    /// <summary>
    /// Build future trail - moved from OrbitManager.BuildFutureTrail()
    /// </summary>
    private void BuildFutureTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        trailData.futurePoints.Clear();

        double futureLengthSimTime = SecondsToSimTime(FutureTrailLength_Seconds);
        double endTime = currentSimTime + futureLengthSimTime;

        // Sample from current to furthest future (same logic as OrbitManager)
        for (double t = currentSimTime + SAMPLING_INTERVAL_SIM_TIME; t <= endTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(t, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }

        Debug.Log($"🛤️ Built future trail for {Name}: {trailData.futurePoints.Count} points");
    }

    /// <summary>
    /// Update trail incrementally - moved from OrbitManager.UpdateTrailIncremental()
    /// </summary>
    private void UpdateTrailIncremental(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        // Zone 1: Extend past trail backwards from oldest point
        ExtendPastTrailBackwards(currentSimTime, simulationPtr, worldScale);

        // Zone 2: Update current position and manage past/future boundary
        UpdateCurrentPosition(currentSimTime, simulationPtr, worldScale);

        // Zone 3: Extend future trail forwards from furthest point
        ExtendFutureTrailForwards(currentSimTime, simulationPtr, worldScale);

        // Clean up old points that exceed trail length limits
        CleanupOldPoints(currentSimTime);
    }

    /// <summary>
    /// Extend past trail backwards from oldest point - moved from OrbitManager.ExtendPastTrailBackwards()
    /// </summary>
    private void ExtendPastTrailBackwards(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        if (trailData.pastPoints.Count == 0) return;

        // Find oldest time we currently have
        double oldestTime = trailData.pastPoints[0].simTime;
        double pastLimit = currentSimTime - SecondsToSimTime(PastTrailLength_Seconds);

        // Query backwards until no more data or reach limit
        List<TrajectoryPoint> newOldPoints = new List<TrajectoryPoint>();

        for (double queryTime = oldestTime - SAMPLING_INTERVAL_SIM_TIME;
             queryTime >= pastLimit;
             queryTime -= SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(queryTime, simulationPtr, worldScale, out Vector3 position))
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

    /// <summary>
    /// Update current position and manage past/future boundary - moved from OrbitManager.UpdateCurrentPosition()
    /// </summary>
    private void UpdateCurrentPosition(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        // Add current position to end of past trail if we don't have it yet
        bool hasCurrentPosition = trailData.pastPoints.Count > 0 &&
                                 Math.Abs(trailData.pastPoints[trailData.pastPoints.Count - 1].simTime - currentSimTime) < SAMPLING_INTERVAL_SIM_TIME * 0.5;

        if (!hasCurrentPosition)
        {
            if (SamplePositionAtTime(currentSimTime, simulationPtr, worldScale, out Vector3 currentPos))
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

    /// <summary>
    /// Extend future trail forwards from furthest point - moved from OrbitManager.ExtendFutureTrailForwards()
    /// </summary>
    private void ExtendFutureTrailForwards(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        // Find furthest time we currently have
        double furthestTime = currentSimTime;
        if (trailData.futurePoints.Count > 0)
        {
            furthestTime = trailData.futurePoints[trailData.futurePoints.Count - 1].simTime;
        }

        double futureLimit = currentSimTime + SecondsToSimTime(FutureTrailLength_Seconds);

        // Query forwards until no more data or reach limit
        for (double queryTime = furthestTime + SAMPLING_INTERVAL_SIM_TIME;
             queryTime <= futureLimit;
             queryTime += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SamplePositionAtTime(queryTime, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, queryTime));
            }
            else
            {
                break; // No more data available
            }
        }
    }





    /// <summary>
    /// Cleanup old trail points - moved from OrbitManager.CleanupOldPoints()
    /// </summary>
    private void CleanupOldPoints(double currentSimTime)
    {
        // Remove past points that are too old
        double pastLimit = currentSimTime - SecondsToSimTime(PastTrailLength_Seconds);
        while (trailData.pastPoints.Count > 0 && trailData.pastPoints[0].simTime < pastLimit)
        {
            trailData.pastPoints.RemoveAt(0);
        }

        // Remove future points that are too far
        double futureLimit = currentSimTime + SecondsToSimTime(FutureTrailLength_Seconds);
        while (trailData.futurePoints.Count > 0 &&
               trailData.futurePoints[trailData.futurePoints.Count - 1].simTime > futureLimit)
        {
            trailData.futurePoints.RemoveAt(trailData.futurePoints.Count - 1);
        }
    }

    /// <summary>
    /// Refresh trail renderers - moved from OrbitManager.RefreshCustomRenderers()
    /// </summary>
    private void RefreshCustomRenderers()
    {
        // Update past trail custom renderer
        var pastPositions = trailData.GetPastPositions();
        if (pastPositions.Count > 1)
        {
            trailData.pastRenderer.SetPoints(pastPositions);
            trailData.pastRenderer.showLine = true;
        }
        else
        {
            trailData.pastRenderer.showLine = false;
        }

        // Update future trail custom renderer
        var futurePositions = trailData.GetFuturePositions();
        if (futurePositions.Count > 1)
        {
            trailData.futureRenderer.SetPoints(futurePositions);
            trailData.futureRenderer.showLine = true;
        }
        else
        {
            trailData.futureRenderer.showLine = false;
        }
    }

    /// <summary>
    /// Sample position at specific time - moved from OrbitManager.SampleBodyPositionAtTime()
    /// </summary>
    private bool SamplePositionAtTime(double simTime, IntPtr simPtr, float worldScale, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;

        if (simPtr == IntPtr.Zero) return false;

        // Query all body positions (same as OrbitManager)
        var bodyQueryPositions = new FfiVec3[simManager.data.bodies.Count];
        ulong positionCount = simulation_get_all_celestials_positions_at_time(simPtr, simTime, bodyQueryPositions, (ulong)bodyQueryPositions.Length);

        if (positionCount == 0) return false;

        // Find our body index (same as OrbitManager.FindBodyIndex)
        int bodyIndex = FindBodyIndex(Id);
        if (bodyIndex < 0 || bodyIndex >= (int)positionCount) return false;

        // Convert from AU to Unity world coordinates (same as OrbitManager)
        var pos = bodyQueryPositions[bodyIndex];
        worldPosition = new Vector3(
            (float)(pos.x * worldScale),
            (float)(pos.y * worldScale),
            (float)(pos.z * worldScale)
        );

        return true;
    }

    /// <summary>
    /// Helper methods - moved from OrbitManager
    /// </summary>
    private int FindBodyIndex(long bodyId)
    {
        for (int i = 0; i < simManager.data.bodies.Count; i++)
        {
            if (simManager.data.bodies[i].id == bodyId)
                return i;
        }
        return -1;
    }

    private double SecondsToSimTime(float seconds)
    {
        return (seconds / SECONDS_PER_YEAR) * SIM_TIME_UNITS_PER_YEAR;
    }

    private IntPtr GetSimulationPointer()
    {
        // Access private field using reflection (same as OrbitManager)
        var field = typeof(SimulationManager).GetField("simulationPtr",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        if (field != null)
        {
            return (IntPtr)field.GetValue(simManager);
        }

        return IntPtr.Zero;
    }
    #endregion

    #region IIconProvider Implementation (Real Logic from IconOverlay)
    private GameObject iconGameObject;
    private UnityEngine.UI.Image iconImage;
    private UnityEngine.UI.Button iconButton;
    private RectTransform iconRect;
    private Color originalIconColor;
    private float currentIconAlpha;
    private bool iconInitialized = false;

    public bool ShowIcon => true;
    public float IconScale => 1.0f;
    public Sprite CustomIcon => null;
    public float IconAlpha => 0.7f;

    /// <summary>
    /// Initialize icon - moved from IconOverlay.CreateIconForBody()
    /// </summary>
    public void InitializeIcon(Transform parent, Sprite defaultSprite, float baseSize, float baseAlpha)
    {
        if (iconInitialized)
        {
            return;
        }

        try
        {
            // Create UI GameObject (same logic as IconOverlay)
            iconGameObject = new GameObject($"Icon_Body_{Id}");
            iconGameObject.transform.SetParent(parent, false);

            // Setup RectTransform
            iconRect = iconGameObject.AddComponent<RectTransform>();
            iconRect.sizeDelta = new Vector2(baseSize, baseSize);
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.zero;
            iconRect.pivot = new Vector2(0.5f, 0.5f);

            // Setup Image component
            iconImage = iconGameObject.AddComponent<UnityEngine.UI.Image>();

            // Use custom sprite or default
            Sprite spriteToUse = null;
            if (CustomIcon != null)
            {
                spriteToUse = CustomIcon;
            }
            else if (defaultSprite != null)
            {
                spriteToUse = defaultSprite;
            }
            else
            {
                // Create default circle sprite
                spriteToUse = CreateCircleSprite();
            }

            iconImage.sprite = spriteToUse;
            iconImage.raycastTarget = true; // Essential for UI clicks

            // Get color from SimulationData (use body's defined color, not GameObject material)
            Color bodyColor = bodyData.color; // Use the color from SimulationData asset
            iconImage.color = new Color(bodyColor.r, bodyColor.g, bodyColor.b, baseAlpha);
            originalIconColor = bodyColor;
            currentIconAlpha = baseAlpha;

            // Setup Button for click interaction (EXACT COPY from original)
            iconButton = iconGameObject.AddComponent<UnityEngine.UI.Button>();
            iconButton.targetGraphic = iconImage; // MISSING: This was the key!
            iconButton.transition = UnityEngine.UI.Selectable.Transition.ColorTint; // MISSING: Visual feedback
            iconButton.interactable = true; // Ensure button is clickable
            iconButton.onClick.AddListener(() => OnIconClicked());

            // IMPORTANT: Start hidden like original (icons are shown by Update logic)
            iconGameObject.SetActive(false);

            // Verify parent Canvas exists
            var parentCanvas = iconGameObject.GetComponentInParent<Canvas>();
            if (parentCanvas == null)
            {
                Debug.LogError($"No parent Canvas found for icon: {Name}");
            }

            iconInitialized = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"❌ Error initializing icon for {Name}: {e.Message}");
            Debug.LogError($"❌ Stack trace: {e.StackTrace}");
        }
    }

    /// <summary>
    /// Update icon position and visibility - moved from IconOverlay.UpdateIconPositions()
    /// </summary>
    public void UpdateIcon(Camera camera, Canvas parentCanvas, float screenEdgeBuffer)
    {
        if (!iconInitialized || iconGameObject == null || GameObject == null) return;

        // Convert world position to screen position (EXACT COPY from original)
        Vector3 worldPos = GameObject.transform.position;
        Vector3 screenPos = camera.WorldToScreenPoint(worldPos);

        // Check if object is in front of camera (EXACT COPY from original)
        if (screenPos.z <= 0)
        {
            SetIconVisibility(false);
            return;
        }

        // Convert screen position to canvas position (EXACT COPY from original)
        Vector2 canvasPos;
        bool success = RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentCanvas.transform as RectTransform,
            screenPos,
            parentCanvas.worldCamera, // Use canvas camera, not main camera
            out canvasPos);

        if (success)
        {
            // Update icon position (use localPosition like original)
            iconRect.localPosition = canvasPos;
        }

        // Show the icon (icons should be visible when positioned correctly)
        SetIconVisibility(true);

    }

    public void SetIconVisibility(bool visible)
    {
        if (iconGameObject == null) return;
        iconGameObject.SetActive(visible);
    }

    public void CleanupIcon()
    {
        if (iconGameObject != null)
        {
            UnityEngine.Object.DestroyImmediate(iconGameObject);
            iconGameObject = null;
            iconImage = null;
            iconButton = null;
            iconRect = null;
        }
        iconInitialized = false;
        Debug.Log($"🧹 Icon cleaned up for body: {Name}");
    }

    public void OnIconClicked()
    {
        Debug.Log($"🎯 Body icon clicked: {Name} (ID: {Id}) - CLICK DETECTED!");
        Debug.Log($"🔍 Icon state - Active: {iconGameObject?.activeInHierarchy}, Button: {iconButton != null}, Image: {iconImage != null}");

        // Use the same system as original IconOverlay - trigger UIEvent for camera switching
        // This will notify CameraController and other UI components about the selection
        UIEvents.TriggerCelestialBodySelected((int)Id);

        // Also trigger our wrapper's camera target selection for consistency
        OnCameraTargetSelected();

        Debug.Log($"📷 Camera switch requested for body: {Name} (ID: {Id})");
    }

    public GameObject GetIconGameObject() => iconGameObject;
    public bool IsIconVisible() => iconGameObject != null && iconGameObject.activeInHierarchy;

    /// <summary>
    /// Helper methods for icon system - moved from IconOverlay
    /// </summary>
    private bool IsWithinScreenBounds(Vector3 screenPos, Camera camera, float buffer)
    {
        return screenPos.x >= -buffer &&
               screenPos.x <= camera.pixelWidth + buffer &&
               screenPos.y >= -buffer &&
               screenPos.y <= camera.pixelHeight + buffer;
    }

    private Color GetObjectColor(GameObject obj)
    {
        if (obj == null) return Color.white;

        var renderer = obj.GetComponent<Renderer>();
        if (renderer != null && renderer.material != null)
        {
            if (renderer.material.HasProperty("_Color"))
                return renderer.material.color;
            if (renderer.material.HasProperty("_BaseColor"))
                return renderer.material.GetColor("_BaseColor");
        }

        return bodyData.color; // Fallback to data color
    }

    private Sprite CreateCircleSprite()
    {
        // EXACT COPY from original CelestialBodyIconOverlay.CreateCircleSprite()
        int textureSize = 64;
        Texture2D texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);

        Vector2 center = new Vector2(textureSize * 0.5f, textureSize * 0.5f);
        float radius = textureSize * 0.4f;

        for (int x = 0; x < textureSize; x++)
        {
            for (int y = 0; y < textureSize; y++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), center);
                float alpha = distance <= radius ? 1f : 0f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, textureSize, textureSize), new Vector2(0.5f, 0.5f));
    }

    /// <summary>
    /// Debug method to check icon status after a delay
    /// </summary>
    #endregion

    #region ICameraTarget Implementation (Real Logic)
    public bool IsSelectable => true;
    public float DefaultCameraDistance => 10f;
    public float MinCameraDistance => 1f;
    public bool IsCurrentlySelected { get; set; }
    public event Action<ICameraTarget> OnTargetSelected;
    public event Action<ICameraTarget> OnTargetDeselected;

    public void OnCameraTargetSelected()
    {
        IsCurrentlySelected = true;
        Debug.Log($"📷 Body selected as camera target: {Name}");
        OnTargetSelected?.Invoke(this);
    }

    public void OnCameraTargetDeselected()
    {
        IsCurrentlySelected = false;
        Debug.Log($"📷 Body deselected as camera target: {Name}");
        OnTargetDeselected?.Invoke(this);
    }

    public Vector3 GetCameraTargetPosition() => GameObject != null ? GameObject.transform.position : Vector3.zero;
    #endregion

    #region Debug Helpers
    public BodyData GetBodyData() => bodyData;
    public int GetBodyIndex() => bodyIndex;

    public override string ToString()
    {
        return $"BodyWrapper[{Id}]: {Name} (Trails: {trailData.IsInitialized}, Past: {trailData.PastPointCount}, Future: {trailData.FuturePointCount})";
    }
    #endregion
}
/// <summary>
/// Minimal ShipWrapper - similar structure to BodyWrapper
/// </summary>
public class ShipWrapper : ITrailProvider, IIconProvider, ICameraTarget
{
    private ShipData shipData;
    private int shipIndex;
    private SimulationManager simManager;
    private TrailDataImpl trailData;
    private TrailServiceConfig trailConfig;
    private IconServiceConfig iconConfig;
    private bool servicesInitialized = false;

    public ShipWrapper(ShipData data, int index)
    {
        shipData = data;
        shipIndex = index;
        trailData = new TrailDataImpl();
    }

    #region ISimulationObject Implementation (Similar to BodyWrapper)
    public long Id => shipData.id;
    public string Name => shipData.name;
    public Vector3d Position_AU => shipData.initialPosition_au;
    public Vector3d Velocity_AU_Per_Day => shipData.initialVelocity_au_per_day;
    public Color Color => shipData.color;
    public bool IsShip => true;
    public bool IsActive => GameObject != null && GameObject.activeInHierarchy;

    public GameObject GameObject
    {
        get => (SimulationManager.shipGameObjects != null && shipIndex < SimulationManager.shipGameObjects.Count)
               ? SimulationManager.shipGameObjects[shipIndex] : null;
        set => throw new InvalidOperationException("Cannot directly set GameObject for ship");
    }

    public void InitializeServices(SimulationManager manager)
    {
        simManager = manager;
        iconConfig = manager.iconConfig;
        servicesInitialized = true;
    }

    public void UpdateServices(double currentSimTime, float deltaTime)
    {
        if (!servicesInitialized) return;

        // Update ship trails with real logic (using ship FFI)
        if (ShowTrails && trailData.IsInitialized)
        {
            UpdateTrails(currentSimTime, GetSimulationPointer(), simManager.worldScale);
        }

        // Update ship icons with real logic (SAME AS BODY)
        if (ShowIcon && shipIconInitialized)
        {
            var camera = Camera.main;
            Canvas canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();

            if (camera != null && canvas != null)
            {
                UpdateIcon(camera, canvas, iconConfig?.screenEdgeBuffer ?? 50f);
            }
            else
            {
                // Throttled warnings to prevent spam
                if (Time.time - lastShipWarningTime > 5f)
                {
                    if (camera == null) Debug.LogWarning("Camera.main not found for ship icon updates");
                    if (canvas == null) Debug.LogWarning("Canvas not found for ship icon updates");
                    lastShipWarningTime = Time.time;
                }
            }
        }
    }

    public void LateUpdateServices() { }
    public void CleanupServices()
    {
        CleanupTrails();
        CleanupIcon();
        Debug.Log($"🧹 Services cleaned up for ship: {Name}");
    }

    public T Accept<T>(ISimulationObjectVisitor<T> visitor)
    {
        return visitor.VisitShip(shipData, this);
    }
    #endregion

    #region ITrailProvider Implementation (Full Implementation like BodyWrapper)
    public bool ShowTrails => true;
    public Color PastTrailColor => trailConfig?.shipPastColor ?? Color.yellow;
    public Color FutureTrailColor => trailConfig?.shipFutureColor ?? Color.cyan;
    public float TrailWidth => trailConfig?.defaultWidth ?? 0.01f;
    public float PastTrailLength_Seconds => trailConfig?.defaultPastLength ?? 10000000f;
    public float FutureTrailLength_Seconds => trailConfig?.defaultFutureLength ?? 10000000f;

    /// <summary>
    /// Initialize trail GameObjects using TrailServiceConfig from SimulationManager (SAME AS BODY)
    /// </summary>
    public void InitializeTrails(Transform parent, TrailServiceConfig config)
    {
        if (trailData.IsInitialized) return;

        // Store config for later use
        trailConfig = config;

        // Create past trail GameObject
        trailData.pastTrailObject = new GameObject($"{Name}_PastTrail");
        trailData.pastTrailObject.transform.SetParent(parent);
        trailData.pastRenderer = trailData.pastTrailObject.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.pastRenderer, config.shipPastColor, config.pastTrailMaterial);

        // Create future trail GameObject
        trailData.futureTrailObject = new GameObject($"{Name}_FutureTrail");
        trailData.futureTrailObject.transform.SetParent(parent);
        trailData.futureRenderer = trailData.futureTrailObject.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(trailData.futureRenderer, config.shipFutureColor, config.futureTrailMaterial);

        trailData.MarkInitialized();
        Debug.Log($"🚀 Ship trails initialized for: {Name}");
    }

    /// <summary>
    /// Update trail data - SAME FULL LOGIC AS BODY (using ship FFI calls)
    /// </summary>
    public void UpdateTrails(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        if (!trailData.IsInitialized) return;

        // Use the same logic structure as BodyWrapper
        if (!trailData.isInitialBuildComplete)
        {
            BuildCompleteShipTrail(currentSimTime, simulationPtr, worldScale);
            trailData.isInitialBuildComplete = true;
            Debug.Log($"🛤️ Initial ship trail build complete for {Name}");
        }
        else
        {
            UpdateShipTrailIncremental(currentSimTime, simulationPtr, worldScale);
        }

        // Refresh renderers (same as BodyWrapper)
        RefreshCustomRenderers();
    }

    public void SetTrailVisibility(bool visible)
    {
        if (trailData.pastTrailObject != null) trailData.pastTrailObject.SetActive(visible);
        if (trailData.futureTrailObject != null) trailData.futureTrailObject.SetActive(visible);
    }

    public void CleanupTrails()
    {
        trailData.DestroyGameObjects();
        Debug.Log($"🧹 Ship trails cleaned up for: {Name}");
    }

    public ITrailData GetTrailData() => trailData;
    #endregion

    #region Ship Trail Logic Methods (Same as BodyWrapper)
    
    /// <summary>
    /// Setup CustomLineRenderer for ships - same as bodies
    /// </summary>
    private void SetupCustomLineRenderer(CustomLineRenderer clr, Color color, Material material)
    {
        clr.lineWidth = TrailWidth;
        clr.lineColor = color;
        clr.showLine = true;

        if (material != null)
        {
            clr.lineMaterial = material;
        }
    }

    /// <summary>
    /// Build complete ship trail - adapted from BodyWrapper for ships
    /// </summary>
    private void BuildCompleteShipTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        Debug.Log($"🛤️ Building complete ship trail for {Name}");

        // Build past trail
        BuildPastShipTrail(currentSimTime, simulationPtr, worldScale);

        // Build future trail  
        BuildFutureShipTrail(currentSimTime, simulationPtr, worldScale);
    }

    /// <summary>
    /// Build past ship trail - uses ship FFI calls
    /// </summary>
    private void BuildPastShipTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        trailData.pastPoints.Clear();

        double pastLengthSimTime = SecondsToSimTime(PastTrailLength_Seconds);
        double startTime = Math.Max(0, currentSimTime - pastLengthSimTime);

        // Sample from oldest to newest
        for (double t = startTime; t <= currentSimTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SampleShipPositionAtTime(t, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.pastPoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }

        Debug.Log($"🛤️ Built past ship trail for {Name}: {trailData.pastPoints.Count} points");
    }

    /// <summary>
    /// Build future ship trail - uses ship FFI calls
    /// </summary>
    private void BuildFutureShipTrail(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        trailData.futurePoints.Clear();

        double futureLengthSimTime = SecondsToSimTime(FutureTrailLength_Seconds);
        double endTime = currentSimTime + futureLengthSimTime;

        // Sample from current to furthest future
        for (double t = currentSimTime + SAMPLING_INTERVAL_SIM_TIME; t <= endTime; t += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SampleShipPositionAtTime(t, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, t));
            }
            else
            {
                break;
            }
        }

        Debug.Log($"🛤️ Built future ship trail for {Name}: {trailData.futurePoints.Count} points");
    }

    /// <summary>
    /// Update ship trail incrementally
    /// </summary>
    private void UpdateShipTrailIncremental(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        // Zone 1: Extend past trail backwards
        ExtendShipPastTrailBackwards(currentSimTime, simulationPtr, worldScale);

        // Zone 2: Update current position
        UpdateShipCurrentPosition(currentSimTime, simulationPtr, worldScale);

        // Zone 3: Extend future trail forwards
        ExtendShipFutureTrailForwards(currentSimTime, simulationPtr, worldScale);

        // Clean up old points
        CleanupOldShipPoints(currentSimTime);
    }

    /// <summary>
    /// Extend ship past trail backwards
    /// </summary>
    private void ExtendShipPastTrailBackwards(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        if (trailData.pastPoints.Count == 0) return;

        double oldestTime = trailData.pastPoints[0].simTime;
        double pastLimit = currentSimTime - SecondsToSimTime(PastTrailLength_Seconds);

        List<TrajectoryPoint> newOldPoints = new List<TrajectoryPoint>();

        for (double queryTime = oldestTime - SAMPLING_INTERVAL_SIM_TIME;
             queryTime >= pastLimit;
             queryTime -= SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SampleShipPositionAtTime(queryTime, simulationPtr, worldScale, out Vector3 position))
            {
                newOldPoints.Insert(0, new TrajectoryPoint(position, queryTime));
            }
            else
            {
                break;
            }
        }

        trailData.pastPoints.InsertRange(0, newOldPoints);
    }

    /// <summary>
    /// Update ship current position
    /// </summary>
    private void UpdateShipCurrentPosition(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        bool hasCurrentPosition = trailData.pastPoints.Count > 0 &&
                                 Math.Abs(trailData.pastPoints[trailData.pastPoints.Count - 1].simTime - currentSimTime) < SAMPLING_INTERVAL_SIM_TIME * 0.5;

        if (!hasCurrentPosition)
        {
            if (SampleShipPositionAtTime(currentSimTime, simulationPtr, worldScale, out Vector3 currentPos))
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

    /// <summary>
    /// Extend ship future trail forwards
    /// </summary>
    private void ExtendShipFutureTrailForwards(double currentSimTime, IntPtr simulationPtr, float worldScale)
    {
        double furthestTime = currentSimTime;
        if (trailData.futurePoints.Count > 0)
        {
            furthestTime = trailData.futurePoints[trailData.futurePoints.Count - 1].simTime;
        }

        double futureLimit = currentSimTime + SecondsToSimTime(FutureTrailLength_Seconds);

        for (double queryTime = furthestTime + SAMPLING_INTERVAL_SIM_TIME;
             queryTime <= futureLimit;
             queryTime += SAMPLING_INTERVAL_SIM_TIME)
        {
            if (SampleShipPositionAtTime(queryTime, simulationPtr, worldScale, out Vector3 position))
            {
                trailData.futurePoints.Add(new TrajectoryPoint(position, queryTime));
            }
            else
            {
                break;
            }
        }
    }

    /// <summary>
    /// Cleanup old ship points
    /// </summary>
    private void CleanupOldShipPoints(double currentSimTime)
    {
        // Remove past points that are too old
        double pastLimit = currentSimTime - SecondsToSimTime(PastTrailLength_Seconds);
        while (trailData.pastPoints.Count > 0 && trailData.pastPoints[0].simTime < pastLimit)
        {
            trailData.pastPoints.RemoveAt(0);
        }

        // Remove future points that are too far
        double futureLimit = currentSimTime + SecondsToSimTime(FutureTrailLength_Seconds);
        while (trailData.futurePoints.Count > 0 &&
               trailData.futurePoints[trailData.futurePoints.Count - 1].simTime > futureLimit)
        {
            trailData.futurePoints.RemoveAt(trailData.futurePoints.Count - 1);
        }
    }

    /// <summary>
    /// Refresh ship trail renderers
    /// </summary>
    private void RefreshCustomRenderers()
    {
        // Update past trail custom renderer
        var pastPositions = trailData.GetPastPositions();
        if (pastPositions.Count > 1)
        {
            trailData.pastRenderer.SetPoints(pastPositions);
            trailData.pastRenderer.showLine = true;
        }
        else
        {
            trailData.pastRenderer.showLine = false;
        }

        // Update future trail custom renderer
        var futurePositions = trailData.GetFuturePositions();
        if (futurePositions.Count > 1)
        {
            trailData.futureRenderer.SetPoints(futurePositions);
            trailData.futureRenderer.showLine = true;
        }
        else
        {
            trailData.futureRenderer.showLine = false;
        }
    }

    /// <summary>
    /// Sample ship position at specific time using ship FFI
    /// </summary>
    private bool SampleShipPositionAtTime(double simTime, IntPtr simPtr, float worldScale, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;
        if (simPtr == IntPtr.Zero) return false;

        // Use ship FFI call to get position at time
        FfiVec3 outPosition, outVelocity;
        uint result = simulation_get_single_ship_position_and_velocity_at_time(
            simPtr, 
            (ulong)Id, 
            simTime, 
            out outPosition, 
            out outVelocity
        );

        if (result == 0) return false; // Failed to get position

        // Convert from AU to Unity world coordinates
        worldPosition = new Vector3(
            (float)(outPosition.x * worldScale),
            (float)(outPosition.y * worldScale),
            (float)(outPosition.z * worldScale)
        );

        return true;
    }

    /// <summary>
    /// Helper methods for ships
    /// </summary>
    private double SecondsToSimTime(float seconds)
    {
        return (seconds / SECONDS_PER_YEAR) * SIM_TIME_UNITS_PER_YEAR;
    }

    private IntPtr GetSimulationPointer()
    {
        // Access private field using reflection (same as BodyWrapper)
        var field = typeof(SimulationManager).GetField("simulationPtr",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

        if (field != null)
        {
            return (IntPtr)field.GetValue(simManager);
        }

        return IntPtr.Zero;
    }
    
    #endregion

    #region Ship Trail Constants and FFI (Same as BodyWrapper)
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SECONDS_PER_YEAR = 31557600.0;
    private const double SAMPLING_INTERVAL_SIM_TIME = 0.001;
    
    [DllImport(DllName)]
    private static extern uint simulation_get_single_ship_position_and_velocity_at_time(
        IntPtr simPtr,
        ulong shipId,
        double t,
        out FfiVec3 outPosition,
        out FfiVec3 outVelocity
    );
    
    private const string DllName = "spacegame_nbody";
    
    [StructLayout(LayoutKind.Sequential)]
    private struct FfiVec3
    {
        public double x;
        public double y;
        public double z;
    }
    #endregion

    #region IIconProvider Implementation (Full Implementation like BodyWrapper)
    private GameObject shipIconGameObject;
    private UnityEngine.UI.Image shipIconImage;
    private UnityEngine.UI.Button shipIconButton;
    private RectTransform shipIconRect;
    private Color originalShipIconColor;
    private float currentShipIconAlpha;
    private bool shipIconInitialized = false;
    private static float lastShipWarningTime = 0f;

    public bool ShowIcon => true;
    public float IconScale => 1.5f;
    public Sprite CustomIcon => null;
    public float IconAlpha => 0.7f;

    /// <summary>
    /// Initialize ship icon - SAME FULL LOGIC AS BODY
    /// </summary>
    public void InitializeIcon(Transform parent, Sprite defaultSprite, float baseSize, float baseAlpha)
    {
        if (shipIconInitialized)
        {
            return;
        }

        try
        {
            // Create UI GameObject (same logic as BodyWrapper)
            shipIconGameObject = new GameObject($"Icon_Ship_{Id}");
            shipIconGameObject.transform.SetParent(parent, false);

            // Setup RectTransform
            shipIconRect = shipIconGameObject.AddComponent<RectTransform>();
            shipIconRect.sizeDelta = new Vector2(baseSize * IconScale, baseSize * IconScale);
            shipIconRect.anchorMin = Vector2.zero;
            shipIconRect.anchorMax = Vector2.zero;
            shipIconRect.pivot = new Vector2(0.5f, 0.5f);

            // Setup Image component
            shipIconImage = shipIconGameObject.AddComponent<UnityEngine.UI.Image>();

            // Use custom sprite or default
            Sprite spriteToUse = null;
            if (CustomIcon != null)
            {
                spriteToUse = CustomIcon;
            }
            else if (defaultSprite != null)
            {
                spriteToUse = defaultSprite;
            }
            else
            {
                // Create default triangle sprite for ships
                spriteToUse = CreateShipTriangleSprite();
            }

            shipIconImage.sprite = spriteToUse;
            shipIconImage.raycastTarget = true; // Essential for UI clicks

            // Get color from SimulationData (use ship's defined color)
            Color shipColor = shipData.color;
            shipIconImage.color = new Color(shipColor.r, shipColor.g, shipColor.b, baseAlpha);
            originalShipIconColor = shipColor;
            currentShipIconAlpha = baseAlpha;

            // Setup Button for click interaction (SAME AS BODY)
            shipIconButton = shipIconGameObject.AddComponent<UnityEngine.UI.Button>();
            shipIconButton.targetGraphic = shipIconImage;
            shipIconButton.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
            shipIconButton.interactable = true;
            shipIconButton.onClick.AddListener(() => OnIconClicked());

            // Start hidden like original
            shipIconGameObject.SetActive(false);

            // Verify parent Canvas exists
            var parentCanvas = shipIconGameObject.GetComponentInParent<Canvas>();
            if (parentCanvas == null)
            {
                Debug.LogError($"No parent Canvas found for ship icon: {Name}");
            }

            shipIconInitialized = true;
            Debug.Log($"🚀 Ship icon initialized for: {Name} (ID: {Id}) - GameObject: {shipIconGameObject != null}, Image: {shipIconImage != null}, Button: {shipIconButton != null}");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"❌ Error initializing ship icon for {Name}: {e.Message}");
            Debug.LogError($"❌ Stack trace: {e.StackTrace}");
        }
    }

    /// <summary>
    /// Update ship icon position and visibility - SAME FULL LOGIC AS BODY
    /// </summary>
    public void UpdateIcon(Camera camera, Canvas parentCanvas, float screenEdgeBuffer)
    {
        if (!shipIconInitialized || shipIconGameObject == null || GameObject == null) 
        {
            if (!shipIconInitialized && Time.frameCount % 300 == 0) // Log every 300 frames (~5 seconds at 60fps)
                Debug.LogWarning($"🚀 Ship icon not initialized for {Name}: initialized={shipIconInitialized}, gameObject={shipIconGameObject != null}, parent={GameObject != null}");
            return;
        }

        // Convert world position to screen position (SAME AS BODY)
        Vector3 worldPos = GameObject.transform.position;
        Vector3 screenPos = camera.WorldToScreenPoint(worldPos);

        // Check if object is in front of camera (SAME AS BODY)
        if (screenPos.z <= 0)
        {
            SetIconVisibility(false);
            return;
        }

        // Convert screen position to canvas position (SAME AS BODY)
        Vector2 canvasPos;
        bool success = RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentCanvas.transform as RectTransform,
            screenPos,
            parentCanvas.worldCamera,
            out canvasPos);

        if (success)
        {
            // Update icon position
            shipIconRect.localPosition = canvasPos;
        }

        // Show the icon
        SetIconVisibility(true);
    }

    public void SetIconVisibility(bool visible)
    {
        if (shipIconGameObject == null) return;
        shipIconGameObject.SetActive(visible);
    }

    public void CleanupIcon()
    {
        if (shipIconGameObject != null)
        {
            UnityEngine.Object.DestroyImmediate(shipIconGameObject);
            shipIconGameObject = null;
            shipIconImage = null;
            shipIconButton = null;
            shipIconRect = null;
        }
        shipIconInitialized = false;
        Debug.Log($"🧹 Ship icon cleaned up for: {Name}");
    }

    public void OnIconClicked()
    {
        Debug.Log($"🎯 Ship icon clicked: {Name} (ID: {Id}) - CLICK DETECTED!");
        Debug.Log($"🔍 Ship icon state - Active: {shipIconGameObject?.activeInHierarchy}, Button: {shipIconButton != null}, Image: {shipIconImage != null}");

        // Use the same system as original IconOverlay - trigger UIEvent for camera switching
        UIEvents.TriggerShipSelected((int)Id);

        // Also trigger our wrapper's camera target selection for consistency
        OnCameraTargetSelected();

        Debug.Log($"📷 Camera switch requested for ship: {Name} (ID: {Id})");
    }

    public GameObject GetIconGameObject() => shipIconGameObject;
    public bool IsIconVisible() => shipIconGameObject != null && shipIconGameObject.activeInHierarchy;

    /// <summary>
    /// Create triangle sprite for ships (different from circle for bodies)
    /// </summary>
    private Sprite CreateShipTriangleSprite()
    {
        int textureSize = 64;
        Texture2D texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);

        Vector2 center = new Vector2(textureSize * 0.5f, textureSize * 0.5f);
        float radius = textureSize * 0.45f; // Increased from 0.4f to make triangle larger

        // Create triangle points - made larger and more equilateral
        Vector2[] trianglePoints = new Vector2[]
        {
            new Vector2(center.x, center.y + radius * 0.9f),           // Top point (higher)
            new Vector2(center.x - radius * 0.8f, center.y - radius * 0.5f), // Bottom left (wider)
            new Vector2(center.x + radius * 0.8f, center.y - radius * 0.5f)  // Bottom right (wider)
        };

        for (int x = 0; x < textureSize; x++)
        {
            for (int y = 0; y < textureSize; y++)
            {
                Vector2 point = new Vector2(x, y);
                bool insideTriangle = IsPointInTriangle(point, trianglePoints[0], trianglePoints[1], trianglePoints[2]);
                float alpha = insideTriangle ? 1f : 0f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, textureSize, textureSize), new Vector2(0.5f, 0.5f));
    }

    /// <summary>
    /// Helper method to check if point is inside triangle
    /// </summary>
    private bool IsPointInTriangle(Vector2 pt, Vector2 v1, Vector2 v2, Vector2 v3)
    {
        float d1 = Sign(pt, v1, v2);
        float d2 = Sign(pt, v2, v3);
        float d3 = Sign(pt, v3, v1);

        bool hasNeg = (d1 < 0) || (d2 < 0) || (d3 < 0);
        bool hasPos = (d1 > 0) || (d2 > 0) || (d3 > 0);

        return !(hasNeg && hasPos);
    }

    private float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }
    #endregion

    #region ICameraTarget Implementation (Real Logic)
    public bool IsSelectable => true;
    public float DefaultCameraDistance => 5f;
    public float MinCameraDistance => 0.5f;
    public bool IsCurrentlySelected { get; set; }
    public event Action<ICameraTarget> OnTargetSelected;
    public event Action<ICameraTarget> OnTargetDeselected;

    public void OnCameraTargetSelected()
    {
        IsCurrentlySelected = true;
        Debug.Log($"📷 Ship selected as camera target: {Name}");
        OnTargetSelected?.Invoke(this);
    }

    public void OnCameraTargetDeselected()
    {
        IsCurrentlySelected = false;
        Debug.Log($"📷 Ship deselected as camera target: {Name}");
        OnTargetDeselected?.Invoke(this);
    }

    public Vector3 GetCameraTargetPosition() => GameObject != null ? GameObject.transform.position : Vector3.zero;
    #endregion

    public ShipData GetShipData() => shipData;
    public int GetShipIndex() => shipIndex;
}

#endregion

#region Registry Implementation

/// <summary>
/// Registry for managing all simulation objects with wrappers
/// </summary>
public static class SimulationObjectRegistry
{
    private static List<ISimulationObject> allObjects = new List<ISimulationObject>();
    private static Dictionary<long, ISimulationObject> objectLookup = new Dictionary<long, ISimulationObject>();
    private static bool isInitialized = false;

    public static bool IsInitialized => isInitialized;

    public static void Initialize(SimulationData data, SimulationManager manager)
    {
        Clear();


        // Create body wrappers
        if (data.bodies != null)
        {
            for (int i = 0; i < data.bodies.Count; i++)
            {
                var wrapper = new BodyWrapper(data.bodies[i], i);
                wrapper.InitializeServices(manager);
                allObjects.Add(wrapper);
                objectLookup[wrapper.Id] = wrapper;
            }
            Debug.Log($"✅ Created {data.bodies.Count} body wrappers");
        }

        // Create ship wrappers
        if (data.ships != null)
        {
            for (int i = 0; i < data.ships.Count; i++)
            {
                var shipData = data.ships[i];
                Debug.Log($"🚀 Creating ship wrapper for: {shipData.name} (ID: {shipData.id}, Index: {i})");
                var wrapper = new ShipWrapper(shipData, i);
                wrapper.InitializeServices(manager);
                allObjects.Add(wrapper);
                objectLookup[wrapper.Id] = wrapper;
                Debug.Log($"🚀 Ship wrapper registered: {wrapper.Name} (IsShip: {wrapper.IsShip})");
            }
            Debug.Log($"✅ Created {data.ships.Count} ship wrappers");
        }
        else
        {
            Debug.LogWarning("⚠️ No ships found in SimulationData");
        }

        isInitialized = true;
    }

    public static void Clear()
    {
        if (isInitialized)
        {
            foreach (var obj in allObjects)
            {
                obj.CleanupServices();
            }
        }

        allObjects.Clear();
        objectLookup.Clear();
        isInitialized = false;
    }

    public static ISimulationObject GetObjectById(long id)
    {
        return objectLookup.TryGetValue(id, out var obj) ? obj : null;
    }

    public static IEnumerable<ISimulationObject> GetAllObjects()
    {
        return allObjects.AsReadOnly();
    }

    public static IEnumerable<ISimulationObject> GetBodies()
    {
        return allObjects.Where(obj => !obj.IsShip);
    }

    public static IEnumerable<ISimulationObject> GetShips()
    {
        return allObjects.Where(obj => obj.IsShip);
    }

    public static IEnumerable<ITrailProvider> GetTrailProviders()
    {
        return allObjects.OfType<ITrailProvider>();
    }

    public static IEnumerable<IIconProvider> GetIconProviders()
    {
        return allObjects.OfType<IIconProvider>();
    }

    public static IEnumerable<ICameraTarget> GetCameraTargets()
    {
        return allObjects.OfType<ICameraTarget>();
    }

    public static void RefreshShips(SimulationData data, SimulationManager manager)
    {
        if (!isInitialized) return;

        // Remove existing ships
        var shipsToRemove = allObjects.Where(obj => obj.IsShip).ToList();
        foreach (var ship in shipsToRemove)
        {
            ship.CleanupServices();
            allObjects.Remove(ship);
            objectLookup.Remove(ship.Id);
        }

        // Re-add current ships
        if (data.ships != null)
        {
            for (int i = 0; i < data.ships.Count; i++)
            {
                var wrapper = new ShipWrapper(data.ships[i], i);
                wrapper.InitializeServices(manager);
                allObjects.Add(wrapper);
                objectLookup[wrapper.Id] = wrapper;
            }
        }

        Debug.Log($"🔄 Ships refreshed. Total objects: {allObjects.Count}");
    }
}

#endregion

#region SimulationManager Integration Points

/// <summary>
/// Extension methods to help integrate with existing SimulationManager
/// Add these methods to your SimulationManager.cs
/// </summary>
public static class SimulationManagerExtensions
{
    /// <summary>
    /// Add this to SimulationManager.Start() after InitializeSimulation()
    /// </summary>
    public static void InitializeWrapperSystem(this SimulationManager manager)
    {
        SimulationObjectRegistry.Initialize(manager.data, manager);

        // Initialize trails for all objects
        InitializeWrapperTrails(manager);

        // Initialize icons for all objects
        InitializeWrapperIcons(manager);

    }

    /// <summary>
    /// Initialize trail systems for all wrapper objects using SimulationManager's TrailServiceConfig
    /// </summary>
    private static void InitializeWrapperTrails(SimulationManager manager)
    {
        // Use SimulationManager's trail configuration
        var trailConfig = manager.trailConfig;
        Transform trailParent = manager.transform;


        // Initialize trails for all trail providers
        foreach (var trailProvider in SimulationObjectRegistry.GetTrailProviders())
        {
            trailProvider.InitializeTrails(trailParent, trailConfig);
        }

    }

    /// <summary>
    /// Initialize icon systems for all wrapper objects using SimulationManager's IconServiceConfig
    /// </summary>
    private static void InitializeWrapperIcons(SimulationManager manager)
    {

        // Use SimulationManager's icon configuration
        var iconConfig = manager.iconConfig;
        Transform iconParent = manager.transform;


        // Find a Canvas in the scene for UI rendering
        var canvas = UnityEngine.Object.FindFirstObjectByType<Canvas>();
        if (canvas != null)
        {
            Debug.Log($"✅ Found Canvas: {canvas.name} (RenderMode: {canvas.renderMode})");
            iconParent = canvas.transform;
        }
        else
        {
            Debug.LogError("❌ No Canvas found in scene! Icons need a Canvas to display.");
            Debug.LogError("❌ Please ensure there's a Canvas in your scene for UI rendering.");
            return;
        }

        // Initialize icons for all icon providers
        var iconProviders = SimulationObjectRegistry.GetIconProviders().ToList();
        Debug.Log($"✅ Found {iconProviders.Count} icon providers to initialize");
        
        int shipCount = 0;
        int bodyCount = 0;

        foreach (var iconProvider in iconProviders)
        {
            if (iconProvider.IsShip)
            {
                shipCount++;
                Debug.Log($"🚀 Initializing ship icon: {iconProvider.Name} (ID: {iconProvider.Id}, Color: {iconProvider.Color})");
            }
            else
            {
                bodyCount++;
                Debug.Log($"🌍 Initializing body icon: {iconProvider.Name} (ID: {iconProvider.Id}, Color: {iconProvider.Color})");
            }
            
            Sprite spriteToUse = iconProvider.IsShip ? iconConfig.defaultShipSprite : iconConfig.defaultBodySprite;
            Debug.Log($"🎨 Using sprite for {iconProvider.Name}: {(spriteToUse != null ? spriteToUse.name : "AUTO-GENERATED")}, Size: {iconConfig.defaultSize}, Alpha: {iconConfig.defaultAlpha}");
            
            iconProvider.InitializeIcon(iconParent, spriteToUse, iconConfig.defaultSize, iconConfig.defaultAlpha);
            
            // Verify initialization
            if (iconProvider.IsIconVisible())
            {
                Debug.Log($"✅ Icon successfully initialized and visible for: {iconProvider.Name}");
            }
            else
            {
                Debug.Log($"⚠️ Icon initialized but not visible for: {iconProvider.Name}");
            }
        }
        
        Debug.Log($"✅ Icon initialization complete - Bodies: {bodyCount}, Ships: {shipCount}");

    }

    /// <summary>
    /// Add this to SimulationManager.Update() after your existing updates
    /// </summary>
    public static void UpdateWrapperServices(this SimulationManager manager)
    {
        if (!SimulationObjectRegistry.IsInitialized) return;

        double currentSimTime = manager.current_gametime_by_sim_time;
        float deltaTime = Time.deltaTime;

        foreach (var obj in SimulationObjectRegistry.GetAllObjects())
        {
            obj.UpdateServices(currentSimTime, deltaTime);
        }
    }

    /// <summary>
    /// Add this to SimulationManager.OnDestroy()
    /// </summary>
    public static void CleanupWrapperSystem(this SimulationManager manager)
    {
        SimulationObjectRegistry.Clear();
        Debug.Log("🧹 Wrapper system cleaned up");
    }
}

#endregion

/*
INTEGRATION INSTRUCTIONS:

1. Add this file as SimulationObjectWrappers.cs

2. In your SimulationManager.cs, add these three lines:

   void Start()
   {
       // Your existing code...
       InitializeSimulation();
       
       // NEW: Initialize wrapper system
       this.InitializeWrapperSystem();
   }
   
   void Update()
   {
       // Your existing code...
       UpdateCelestialBodyGameObjects();
       UpdateShipGameObjects(ships_count);
       
       // NEW: Update wrapper services
       this.UpdateWrapperServices();
   }
   
   void OnDestroy()
   {
       // Your existing code...
       CleanupSimulation();
       
       // NEW: Cleanup wrapper system
       this.CleanupWrapperSystem();
   }

3. Configure settings in SimulationManager Inspector:
   - Adjust Trail Settings → Trail Config for orbital trails
   - Adjust Icon Settings → Icon Config for celestial body/ship icons
   - Set materials, colors, sizes, and other parameters as needed

4. Run and check console for wrapper debug messages

EXPECTED RESULT:
- ✅ Console shows wrapper initialization with config values
- ✅ Trail and icon settings from SimulationManager Inspector are applied
- ✅ No dependency on OrbitManager or CelestialBodyIconOverlay - fully replaced by wrapper system
- ✅ Centralized configuration through TrailServiceConfig and IconServiceConfig
*/