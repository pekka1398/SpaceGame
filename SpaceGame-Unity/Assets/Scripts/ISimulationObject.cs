// ISimulationObject.cs


using UnityEngine;
using System;
using System.Collections.Generic;

/// <summary>
/// This file contains the core interfaces for the service-integrated simulation object system.
/// Each simulation object (body or ship) implements these interfaces to provide its own services
/// like trails, icons, and camera targeting, eliminating the need for separate manager scripts.
/// </summary>

#region Core Service Interfaces

/// <summary>
/// Base interface for all simulation objects with integrated service lifecycle
/// </summary>
public interface ISimulationObject
{
    // Basic properties
    long Id { get; }
    string Name { get; }
    Vector3d Position_AU { get; }
    Vector3d Velocity_AU_Per_Day { get; }
    Color Color { get; }
    bool IsShip { get; }
    bool IsActive { get; }
    GameObject GameObject { get; set; }

    // Service lifecycle - called by SimulationManager
    void InitializeServices(SimulationManager simManager);
    void UpdateServices(double currentSimTime, float deltaTime);
    void LateUpdateServices();
    void CleanupServices();

    // Type-specific operations
    T Accept<T>(ISimulationObjectVisitor<T> visitor);
}

/// <summary>
/// Interface for objects that render orbital trails
/// Replaces OrbitManager.cs functionality
/// </summary>
public interface ITrailProvider : ISimulationObject
{
    // Trail configuration
    bool ShowTrails { get; }
    Color PastTrailColor { get; }
    Color FutureTrailColor { get; }
    float TrailWidth { get; }
    float PastTrailLength_Seconds { get; }
    float FutureTrailLength_Seconds { get; }

    // Trail service methods - called during service lifecycle
    void InitializeTrails(Transform parent, Material pastMaterial, Material futureMaterial);
    void UpdateTrails(double currentSimTime, IntPtr simulationPtr, float worldScale);
    void SetTrailVisibility(bool visible);
    void CleanupTrails();

    // Trail data access for external systems
    ITrailData GetTrailData();
}

/// <summary>
/// Interface for objects that display UI icons
/// Replaces CelestialBodyIconOverlay.cs functionality
/// </summary>
public interface IIconProvider : ISimulationObject
{
    // Icon configuration
    bool ShowIcon { get; }
    float IconScale { get; }
    Sprite CustomIcon { get; }
    float IconAlpha { get; }

    // Icon service methods - called during service lifecycle
    void InitializeIcon(Transform parent, Sprite defaultSprite, float baseSize, float baseAlpha);
    void UpdateIcon(Camera camera, Canvas parentCanvas, float screenEdgeBuffer);
    void SetIconVisibility(bool visible);
    void CleanupIcon();

    // Icon interaction
    void OnIconClicked();
    GameObject GetIconGameObject();
    bool IsIconVisible();
}

/// <summary>
/// Interface for objects that can be camera targets
/// Integrates with CameraController.cs
/// </summary>
public interface ICameraTarget : ISimulationObject
{
    // Camera configuration
    bool IsSelectable { get; }
    float DefaultCameraDistance { get; }
    float MinCameraDistance { get; }
    bool IsCurrentlySelected { get; set; }

    // Camera service methods
    void OnCameraTargetSelected();
    void OnCameraTargetDeselected();
    Vector3 GetCameraTargetPosition();

    // Camera events for coordination
    event Action<ICameraTarget> OnTargetSelected;
    event Action<ICameraTarget> OnTargetDeselected;
}

/// <summary>
/// Visitor pattern interface for type-specific operations
/// </summary>
public interface ISimulationObjectVisitor<T>
{
    T VisitBody(BodyData body, ISimulationObject wrapper);
    T VisitShip(ShipData ship, ISimulationObject wrapper);
}

#endregion

#region Service Data Interfaces

/// <summary>
/// Interface for accessing trail rendering data
/// </summary>
public interface ITrailData
{
    List<Vector3> GetPastPositions();
    List<Vector3> GetFuturePositions();
    bool IsInitialized { get; }
    int PastPointCount { get; }
    int FuturePointCount { get; }
    void ClearTrails();

    // Trail bounds for optimization
    Bounds GetTrailBounds();
}

/// <summary>
/// Interface for accessing icon rendering data
/// </summary>
public interface IIconData
{
    Vector2 ScreenPosition { get; }
    bool IsOnScreen { get; }
    float CurrentAlpha { get; }
    float DistanceFromCamera { get; }
}

#endregion

#region Service Configuration

/// <summary>
/// Configuration for trail rendering service
/// </summary>
[System.Serializable]
public class TrailServiceConfig
{
    [Header("Trail Lengths")]
    [Tooltip("Default past trail length in seconds")]
    public float defaultPastLength = 10000000f;

    [Tooltip("Default future trail length in seconds")]
    public float defaultFutureLength = 10000000f;

    [Header("Trail Appearance")]
    [Tooltip("Default trail line width")]
    public float defaultWidth = 0.01f;

    [Tooltip("Material for past trails")]
    public Material pastTrailMaterial;

    [Tooltip("Material for future trails")]
    public Material futureTrailMaterial;

    [Header("Trail Colors")]
    public Color bodyPastColor = Color.red;
    public Color bodyFutureColor = Color.blue;
    public Color shipPastColor = Color.yellow;
    public Color shipFutureColor = Color.cyan;

    [Header("Performance")]
    [Tooltip("Sampling interval for trail points")]
    public double samplingInterval = 0.001;

    [Tooltip("Maximum points per trail segment")]
    public int maxPointsPerSegment = 1000;
}

/// <summary>
/// Configuration for icon rendering service
/// </summary>
[System.Serializable]
public class IconServiceConfig
{
    [Header("Icon Appearance")]
    [Tooltip("Default icon size in pixels")]
    public float defaultSize = 24f;

    [Tooltip("Default icon transparency")]
    [Range(0f, 1f)]
    public float defaultAlpha = 0.7f;

    [Header("Icon Sprites")]
    [Tooltip("Default sprite for celestial bodies")]
    public Sprite defaultBodySprite;

    [Tooltip("Default sprite for ships")]
    public Sprite defaultShipSprite;

    [Header("Behavior")]
    [Tooltip("Minimum distance from screen edge before hiding")]
    public float screenEdgeBuffer = 50f;

    [Tooltip("Fade transition speed")]
    public float fadeSpeed = 3f;

    [Header("Interaction")]
    [Tooltip("Enable icon click selection")]
    public bool enableIconSelection = true;
}

/// <summary>
/// Configuration for camera targeting service
/// </summary>
[System.Serializable]
public class CameraServiceConfig
{
    [Header("Camera Distances")]
    [Tooltip("Default camera distance for bodies")]
    public float defaultBodyDistance = 10f;

    [Tooltip("Default camera distance for ships")]
    public float defaultShipDistance = 5f;

    [Tooltip("Minimum camera distance")]
    public float minDistance = 1f;

    [Header("Camera Behavior")]
    [Tooltip("Transition duration when switching targets")]
    public float transitionDuration = 1.5f;

    [Tooltip("Mouse sensitivity for camera rotation")]
    public float mouseSensitivity = 2f;

    [Tooltip("Zoom sensitivity")]
    public float zoomSensitivity = 1f;

    [Header("Angle Limits")]
    [Tooltip("Minimum vertical angle (degrees)")]
    public float minPhiAngle = -80f;

    [Tooltip("Maximum vertical angle (degrees)")]
    public float maxPhiAngle = 80f;
}

#endregion

#region Service Events

/// <summary>
/// Events for service coordination
/// </summary>
public static class SimulationServiceEvents
{
    // Trail events
    public static event Action<ITrailProvider> OnTrailVisibilityChanged;
    public static event Action<ITrailProvider, bool> OnTrailInitialized;

    // Icon events
    public static event Action<IIconProvider> OnIconClicked;
    public static event Action<IIconProvider, bool> OnIconVisibilityChanged;

    // Camera events
    public static event Action<ICameraTarget> OnCameraTargetChanged;
    public static event Action<ICameraTarget, float> OnCameraDistanceChanged;

    // Service lifecycle events
    public static event Action<ISimulationObject> OnObjectServicesInitialized;
    public static event Action<ISimulationObject> OnObjectServicesDestroyed;

    // Event triggers
    public static void TriggerTrailVisibilityChanged(ITrailProvider provider)
    {
        OnTrailVisibilityChanged?.Invoke(provider);
    }

    public static void TriggerIconClicked(IIconProvider provider)
    {
        OnIconClicked?.Invoke(provider);
    }

    public static void TriggerCameraTargetChanged(ICameraTarget target)
    {
        OnCameraTargetChanged?.Invoke(target);
    }

    public static void TriggerObjectServicesInitialized(ISimulationObject obj)
    {
        OnObjectServicesInitialized?.Invoke(obj);
    }
}

#endregion

#region Service States

/// <summary>
/// Enumeration for service states
/// </summary>
public enum ServiceState
{
    Uninitialized,
    Initializing,
    Active,
    Paused,
    Cleanup,
    Destroyed
}

/// <summary>
/// Service health information
/// </summary>
public struct ServiceHealth
{
    public ServiceState state;
    public string lastError;
    public float lastUpdateTime;
    public int updateCount;

    public bool IsHealthy => state == ServiceState.Active && string.IsNullOrEmpty(lastError);
}

#endregion

#region Helper Interfaces

/// <summary>
/// Interface for objects that need periodic service updates
/// </summary>
public interface IPeriodicUpdate
{
    float UpdateInterval { get; }
    float LastUpdateTime { get; set; }
    bool NeedsUpdate(float currentTime);
}

/// <summary>
/// Interface for objects that can be temporarily disabled
/// </summary>
public interface IToggleable
{
    bool IsEnabled { get; set; }
    void Enable();
    void Disable();
    void Toggle();
}

/// <summary>
/// Interface for objects that provide debug information
/// </summary>
public interface IDebuggable
{
    string GetDebugInfo();
    void DrawDebugGizmos();
    bool IsDebugEnabled { get; set; }
}

#endregion