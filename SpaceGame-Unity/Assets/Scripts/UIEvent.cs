using UnityEngine;
using System;

/// <summary>
/// Global UI event system for communication between UI components and game systems.
/// This allows modular UI components to communicate without direct references.
/// Supports both celestial bodies and ships.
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

    #region Ship Events
    /// <summary>
    /// Fired when a ship is selected (via icon click or 3D object click).
    /// int parameter = ship ID
    /// </summary>
    public static event Action<int> OnShipSelected;

    /// <summary>
    /// Fired when a ship is hovered (for future UI features).
    /// GameObject parameter = the ship GameObject
    /// </summary>
    public static event Action<GameObject> OnShipHovered;

    /// <summary>
    /// Fired when hover ends on a ship.
    /// </summary>
    public static event Action OnShipHoverEnd;

    /// <summary>
    /// Fired when a ship is added to the simulation.
    /// int parameter = ship ID
    /// </summary>
    public static event Action<int> OnShipAdded;

    /// <summary>
    /// Fired when a ship is removed from the simulation.
    /// int parameter = ship ID
    /// </summary>
    public static event Action<int> OnShipRemoved;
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
    /// Fired when camera target changes to a celestial body.
    /// int parameter = new target body ID
    /// </summary>
    public static event Action<int> OnCameraTargetChanged;

    /// <summary>
    /// Fired when camera target changes to a ship.
    /// int parameter = new target ship ID
    /// </summary>
    public static event Action<int> OnCameraTargetChangedToShip;

    /// <summary>
    /// Fired when camera zoom changes significantly (for UI scaling).
    /// float parameter = new camera distance from target
    /// </summary>
    public static event Action<float> OnCameraDistanceChanged;
    #endregion

    #region Event Trigger Methods - Celestial Bodies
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
    /// Call this method to trigger celestial body hover end.
    /// </summary>
    public static void TriggerCelestialBodyHoverEnd()
    {
        OnCelestialBodyHoverEnd?.Invoke();
    }
    #endregion

    #region Event Trigger Methods - Ships
    /// <summary>
    /// Call this method to trigger ship selection.
    /// </summary>
    public static void TriggerShipSelected(int shipId)
    {
        OnShipSelected?.Invoke(shipId);
    }

    /// <summary>
    /// Call this method to trigger ship hover.
    /// </summary>
    public static void TriggerShipHovered(GameObject ship)
    {
        OnShipHovered?.Invoke(ship);
    }

    /// <summary>
    /// Call this method to trigger ship hover end.
    /// </summary>
    public static void TriggerShipHoverEnd()
    {
        OnShipHoverEnd?.Invoke();
    }

    /// <summary>
    /// Call this method to trigger ship addition notification.
    /// </summary>
    public static void TriggerShipAdded(int shipId)
    {
        OnShipAdded?.Invoke(shipId);
    }

    /// <summary>
    /// Call this method to trigger ship removal notification.
    /// </summary>
    public static void TriggerShipRemoved(int shipId)
    {
        OnShipRemoved?.Invoke(shipId);
    }
    #endregion

    #region Event Trigger Methods - UI & Camera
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
    /// Call this method to trigger camera target change to a celestial body.
    /// </summary>
    public static void TriggerCameraTargetChanged(int bodyId)
    {
        OnCameraTargetChanged?.Invoke(bodyId);
    }

    /// <summary>
    /// Call this method to trigger camera target change to a ship.
    /// </summary>
    public static void TriggerCameraTargetChangedToShip(int shipId)
    {
        OnCameraTargetChangedToShip?.Invoke(shipId);
    }

    /// <summary>
    /// Call this method to trigger camera distance change.
    /// </summary>
    public static void TriggerCameraDistanceChanged(float distance)
    {
        OnCameraDistanceChanged?.Invoke(distance);
    }
    #endregion

    #region Utility Methods
    /// <summary>
    /// Clear all event subscriptions (useful for cleanup during scene transitions).
    /// </summary>
    public static void ClearAllEvents()
    {
        // Celestial Body Events
        OnCelestialBodySelected = null;
        OnCelestialBodyHovered = null;
        OnCelestialBodyHoverEnd = null;

        // Ship Events
        OnShipSelected = null;
        OnShipHovered = null;
        OnShipHoverEnd = null;
        OnShipAdded = null;
        OnShipRemoved = null;

        // UI Events
        OnIconOverlayToggled = null;
        OnUIPanelToggled = null;

        // Camera Events
        OnCameraTargetChanged = null;
        OnCameraTargetChangedToShip = null;
        OnCameraDistanceChanged = null;
    }

    /// <summary>
    /// Get the total number of active event subscriptions (for debugging).
    /// </summary>
    public static int GetTotalEventSubscriberCount()
    {
        int count = 0;

        // Count celestial body event subscribers
        count += OnCelestialBodySelected?.GetInvocationList().Length ?? 0;
        count += OnCelestialBodyHovered?.GetInvocationList().Length ?? 0;
        count += OnCelestialBodyHoverEnd?.GetInvocationList().Length ?? 0;

        // Count ship event subscribers
        count += OnShipSelected?.GetInvocationList().Length ?? 0;
        count += OnShipHovered?.GetInvocationList().Length ?? 0;
        count += OnShipHoverEnd?.GetInvocationList().Length ?? 0;
        count += OnShipAdded?.GetInvocationList().Length ?? 0;
        count += OnShipRemoved?.GetInvocationList().Length ?? 0;

        // Count UI event subscribers
        count += OnIconOverlayToggled?.GetInvocationList().Length ?? 0;
        count += OnUIPanelToggled?.GetInvocationList().Length ?? 0;

        // Count camera event subscribers
        count += OnCameraTargetChanged?.GetInvocationList().Length ?? 0;
        count += OnCameraTargetChangedToShip?.GetInvocationList().Length ?? 0;
        count += OnCameraDistanceChanged?.GetInvocationList().Length ?? 0;

        return count;
    }
    #endregion
}