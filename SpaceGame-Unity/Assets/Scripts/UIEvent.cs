using UnityEngine;
using System;

/// <summary>
/// Global UI event system for communication between UI components and game systems.
/// This allows modular UI components to communicate without direct references.
/// </summary>
public static class UIEvents
{
    #region Celestial Body Events
    /// <summary>
    /// Fired when a celestial body is selected (via icon click or 3D object click).
    /// int parameter = body ID
    /// </summary>
    public static event Action<int> OnCelestialBodySelected;
    
    /// <summary>
    /// Fired when a celestial body is hovered (for future UI features).
    /// GameObject parameter = the celestial body GameObject
    /// </summary>
    public static event Action<GameObject> OnCelestialBodyHovered;
    
    /// <summary>
    /// Fired when hover ends on a celestial body.
    /// </summary>
    public static event Action OnCelestialBodyHoverEnd;
    #endregion

    #region UI Component Toggle Events
    /// <summary>
    /// Fired when the icon overlay is toggled on/off.
    /// bool parameter = new visibility state (true = visible, false = hidden)
    /// </summary>
    public static event Action<bool> OnIconOverlayToggled;
    
    /// <summary>
    /// Fired when any UI panel visibility changes (for future panels).
    /// </summary>
    public static event Action<string, bool> OnUIPanelToggled; // panelName, isVisible
    #endregion

    #region Camera Events
    /// <summary>
    /// Fired when camera target changes.
    /// int parameter = new target body ID
    /// </summary>
    public static event Action<int> OnCameraTargetChanged;
    
    /// <summary>
    /// Fired when camera zoom changes significantly (for UI scaling).
    /// float parameter = new camera distance from target
    /// </summary>
    public static event Action<float> OnCameraDistanceChanged;
    #endregion

    #region Event Trigger Methods
    /// <summary>
    /// Call this method to trigger celestial body selection.
    /// </summary>
    public static void TriggerCelestialBodySelected(int bodyId)
    {
        OnCelestialBodySelected?.Invoke(bodyId);
    }
    
    /// <summary>
    /// Call this method to trigger celestial body hover.
    /// </summary>
    public static void TriggerCelestialBodyHovered(GameObject celestialBody)
    {
        OnCelestialBodyHovered?.Invoke(celestialBody);
    }
    
    /// <summary>
    /// Call this method to trigger hover end.
    /// </summary>
    public static void TriggerCelestialBodyHoverEnd()
    {
        OnCelestialBodyHoverEnd?.Invoke();
    }
    
    /// <summary>
    /// Call this method to trigger icon overlay toggle.
    /// </summary>
    public static void TriggerIconOverlayToggled(bool isVisible)
    {
        OnIconOverlayToggled?.Invoke(isVisible);
    }
    
    /// <summary>
    /// Call this method to trigger UI panel toggle.
    /// </summary>
    public static void TriggerUIPanelToggled(string panelName, bool isVisible)
    {
        OnUIPanelToggled?.Invoke(panelName, isVisible);
    }
    
    /// <summary>
    /// Call this method to trigger camera target change.
    /// </summary>
    public static void TriggerCameraTargetChanged(int bodyId)
    {
        OnCameraTargetChanged?.Invoke(bodyId);
    }
    
    /// <summary>
    /// Call this method to trigger camera distance change.
    /// </summary>
    public static void TriggerCameraDistanceChanged(float distance)
    {
        OnCameraDistanceChanged?.Invoke(distance);
    }
    #endregion
}