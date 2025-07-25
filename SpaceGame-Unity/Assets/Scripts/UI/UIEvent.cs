using UnityEngine;
using System;


public static class UIEvents
{

    public static event Action<long> OnBodySelected;
    public static event Action<bool> OnIconOverlayToggled;
    public static event Action<string, bool> OnUIPanelToggled; // panelName, isVisible
    public static event Action<long> OnCameraTargetChanged;

    public static void TriggerBodySelected(long bodyId)
    {
        OnBodySelected?.Invoke(bodyId);
    }

    public static void TriggerIconOverlayToggled(bool isVisible)
    {
        OnIconOverlayToggled?.Invoke(isVisible);
    }

    public static void TriggerUIPanelToggled(string panelName, bool isVisible)
    {
        OnUIPanelToggled?.Invoke(panelName, isVisible);
    }

    /// <summary>
    /// Call this method to trigger camera target change to a celestial body.
    /// </summary>
    public static void TriggerCameraTargetChanged(long bodyId)
    {
        OnCameraTargetChanged?.Invoke(bodyId);
    }

}