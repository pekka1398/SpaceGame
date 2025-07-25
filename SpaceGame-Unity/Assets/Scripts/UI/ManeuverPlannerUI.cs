using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System;

public class ManeuverPlannerUI : MonoBehaviour
{
    #region FFI Declarations
    private const string DllName = "spacegame_nbody";

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiVec3
    {
        public double x;
        public double y;
        public double z;
    }

    [DllImport(DllName)]
    private static extern uint simulation_get_single_ship_position_and_velocity_at_time(
        IntPtr simPtr,
        ulong shipId,
        double t,
        out FfiVec3 outPosition,
        out FfiVec3 outVelocity
    );
    #endregion
    [Header("UI References")]
    [Tooltip("Dropdown to select which ship to plan maneuvers for")]
    public Dropdown shipSelectionDropdown;
    
    [Tooltip("Slider to control maneuver time (relative to current time)")]
    public Slider maneuverTimeSlider;
    
    [Tooltip("Text to display current maneuver time")]
    public Text maneuverTimeText;
    
    [Tooltip("Slider for Delta-V X component (prograde/retrograde)")]
    public Slider deltaVXSlider;
    
    [Tooltip("Text to display Delta-V X value")]
    public Text deltaVXText;
    
    [Tooltip("Slider for Delta-V Y component (normal/anti-normal)")]
    public Slider deltaVYSlider;
    
    [Tooltip("Text to display Delta-V Y value")]
    public Text deltaVYText;
    
    [Tooltip("Slider for Delta-V Z component (radial/anti-radial)")]
    public Slider deltaVZSlider;
    
    [Tooltip("Text to display Delta-V Z value")]
    public Text deltaVZText;
    
    [Tooltip("Button to execute the planned maneuver")]
    public Button executeManeuverButton;
    
    [Tooltip("Button to clear/reset the maneuver")]
    public Button clearManeuverButton;
    
    [Tooltip("Text to display total Delta-V magnitude")]
    public Text totalDeltaVText;
    
    [Tooltip("Text to display preview status")]
    public Text previewStatusText;

    [Header("Maneuver Settings")]
    [Tooltip("Minimum maneuver time (absolute sim_time units)")]
    public float minManeuverTime = 0.0f;
    
    [Tooltip("Maximum maneuver time (absolute sim_time units)")]
    public float maxManeuverTime = 10.0f;
    
    [Tooltip("Maximum Delta-V component value (AU/day)")]
    public float maxDeltaV = 0.1f;
    
    [Tooltip("Auto-update preview when sliders change")]
    public bool autoPreview = true;
    
    [Tooltip("Minimum time between auto-preview updates (seconds)")]
    public float previewUpdateInterval = 0.1f;

    // Private fields
    private SimulationManager simulationManager;
    private long selectedShipId = -1;
    private float lastPreviewUpdate = 0f;
    private Vector3[] currentPreviewTrajectory = null;
    
    // Current maneuver parameters
    private float absoluteManeuverTime = 1.0f; // Absolute sim_time for maneuver
    private Vector3d currentDeltaV = Vector3d.zero; // Prograde, Normal, Radial components

    void Start()
    {
        InitializeReferences();
        SetupUI();
        PopulateShipDropdown();
        UpdateUI();
    }

    void Update()
    {
        UpdateUI();
        
        // Auto-update preview if enabled and enough time has passed
        if (autoPreview && Time.time - lastPreviewUpdate > previewUpdateInterval)
        {
            UpdatePreview();
            lastPreviewUpdate = Time.time;
        }
    }

    void InitializeReferences()
    {
        // Find SimulationManager in scene
        simulationManager = FindFirstObjectByType<SimulationManager>();
        if (simulationManager == null)
        {
            Debug.LogError("ManeuverPlannerUI: SimulationManager not found in scene!");
            return;
        }

        // Setup slider callbacks
        if (maneuverTimeSlider != null)
            maneuverTimeSlider.onValueChanged.AddListener(OnManeuverTimeChanged);
        
        if (deltaVXSlider != null)
            deltaVXSlider.onValueChanged.AddListener(OnDeltaVXChanged);
        
        if (deltaVYSlider != null)
            deltaVYSlider.onValueChanged.AddListener(OnDeltaVYChanged);
        
        if (deltaVZSlider != null)
            deltaVZSlider.onValueChanged.AddListener(OnDeltaVZChanged);

        // Setup button callbacks
        if (executeManeuverButton != null)
            executeManeuverButton.onClick.AddListener(ExecuteManeuver);
        
        if (clearManeuverButton != null)
            clearManeuverButton.onClick.AddListener(ClearManeuver);
        
        if (shipSelectionDropdown != null)
            shipSelectionDropdown.onValueChanged.AddListener(OnShipSelectionChanged);
    }

    void SetupUI()
    {
        // Configure maneuver time slider for absolute time
        if (maneuverTimeSlider != null)
        {
            // Set initial absolute time to current time + 1.0
            if (simulationManager != null)
            {
                absoluteManeuverTime = (float)simulationManager.current_gametime_by_sim_time + 1.0f;
            }
            
            maneuverTimeSlider.minValue = minManeuverTime;
            maneuverTimeSlider.maxValue = maxManeuverTime;
            maneuverTimeSlider.value = absoluteManeuverTime;
        }

        // Configure Delta-V sliders (now Prograde, Normal, Radial)
        SetupDeltaVSlider(deltaVXSlider, 0f); // Prograde
        SetupDeltaVSlider(deltaVYSlider, 0f); // Normal
        SetupDeltaVSlider(deltaVZSlider, 0f); // Radial
    }

    void SetupDeltaVSlider(Slider slider, float initialValue)
    {
        if (slider != null)
        {
            slider.minValue = -maxDeltaV;
            slider.maxValue = maxDeltaV;
            slider.value = initialValue;
        }
    }

    void PopulateShipDropdown()
    {
        if (shipSelectionDropdown == null || SimulationManager.data == null) return;

        shipSelectionDropdown.ClearOptions();
        
        List<string> shipOptions = new List<string>();
        
        // Add ships from simulation data
        foreach (var ship in SimulationManager.data.ships)
        {
            shipOptions.Add($"{ship.name} (ID: {ship.id})");
        }

        if (shipOptions.Count == 0)
        {
            shipOptions.Add("No ships available");
            if (executeManeuverButton != null)
                executeManeuverButton.interactable = false;
        }
        else
        {
            // Select first ship by default
            selectedShipId = SimulationManager.data.ships[0].id;
            if (executeManeuverButton != null)
                executeManeuverButton.interactable = true;
        }

        shipSelectionDropdown.AddOptions(shipOptions);
    }

    void OnShipSelectionChanged(int dropdownIndex)
    {
        if (SimulationManager.data?.ships != null && dropdownIndex < SimulationManager.data.ships.Count)
        {
            selectedShipId = SimulationManager.data.ships[dropdownIndex].id;
            UpdatePreview();
        }
    }

    void OnManeuverTimeChanged(float value)
    {
        absoluteManeuverTime = value;
        if (autoPreview)
        {
            // Reset timer to trigger immediate update
            lastPreviewUpdate = 0f;
        }
    }

    void OnDeltaVXChanged(float value)
    {
        currentDeltaV.x = value; // Prograde component
        if (autoPreview)
        {
            lastPreviewUpdate = 0f;
        }
    }

    void OnDeltaVYChanged(float value)
    {
        currentDeltaV.y = value; // Normal component
        if (autoPreview)
        {
            lastPreviewUpdate = 0f;
        }
    }

    void OnDeltaVZChanged(float value)
    {
        currentDeltaV.z = value; // Radial component
        if (autoPreview)
        {
            lastPreviewUpdate = 0f;
        }
    }

    void UpdateUI()
    {
        if (simulationManager == null) return;

        // Update maneuver time display
        if (maneuverTimeText != null)
        {
            double currentSimTime = simulationManager.current_gametime_by_sim_time;
            double timeOffset = absoluteManeuverTime - currentSimTime;
            maneuverTimeText.text = $"{absoluteManeuverTime:F2} (+{timeOffset:F2})";
        }

        // Update Delta-V component displays with proper orbital mechanics labels
        if (deltaVXText != null)
            deltaVXText.text = $"{currentDeltaV.x:F4} AU/day";
        
        if (deltaVYText != null)
            deltaVYText.text = $"{currentDeltaV.y:F4} AU/day";
        
        if (deltaVZText != null)
            deltaVZText.text = $"{currentDeltaV.z:F4} AU/day";

        // Update total Delta-V magnitude
        if (totalDeltaVText != null)
        {
            double totalMagnitude = System.Math.Sqrt(
                currentDeltaV.x * currentDeltaV.x + 
                currentDeltaV.y * currentDeltaV.y + 
                currentDeltaV.z * currentDeltaV.z
            );
            totalDeltaVText.text = $"Total ΔV: {totalMagnitude:F4} AU/day";
        }

        // Update execute button state
        if (executeManeuverButton != null)
        {
            bool canExecute = selectedShipId != -1 && 
                             SimulationManager.data?.HasShip(selectedShipId) == true &&
                             currentDeltaV.x != 0 || currentDeltaV.y != 0 || currentDeltaV.z != 0;
            executeManeuverButton.interactable = canExecute;
        }
    }

    void UpdatePreview()
    {
        if (simulationManager == null || selectedShipId == -1) 
        {
            currentPreviewTrajectory = null;
            if (previewStatusText != null)
                previewStatusText.text = "Preview: No ship selected";
            return;
        }

        // Skip preview if no meaningful Delta-V
        if (currentDeltaV.x == 0 && currentDeltaV.y == 0 && currentDeltaV.z == 0)
        {
            currentPreviewTrajectory = null;
            if (previewStatusText != null)
                previewStatusText.text = "Preview: No Delta-V specified";
            return;
        }

        // Convert orbital frame delta-V to simulation coordinates
        Vector3d simulationDeltaV = ConvertOrbitalToSimulationFrame(
            selectedShipId, 
            absoluteManeuverTime, 
            currentDeltaV
        );

        if (simulationDeltaV == Vector3d.zero)
        {
            currentPreviewTrajectory = null;
            if (previewStatusText != null)
                previewStatusText.text = "Preview: Failed to calculate orbital frame";
            return;
        }

        // Get predicted trajectory using converted delta-V
        currentPreviewTrajectory = SimulationManager.PreviewShipManeuver(
            selectedShipId, 
            absoluteManeuverTime, 
            simulationDeltaV
        );

        // Update preview status
        if (previewStatusText != null)
        {
            if (currentPreviewTrajectory != null)
            {
                previewStatusText.text = $"Preview: {currentPreviewTrajectory.Length} points calculated";
            }
            else
            {
                previewStatusText.text = "Preview: Failed (insufficient trajectory data)";
            }
        }
    }

    public void ExecuteManeuver()
    {
        if (simulationManager == null || selectedShipId == -1) return;

        // Convert orbital frame delta-V to simulation coordinates
        Vector3d simulationDeltaV = ConvertOrbitalToSimulationFrame(
            selectedShipId, 
            absoluteManeuverTime, 
            currentDeltaV
        );

        if (simulationDeltaV == Vector3d.zero)
        {
            Debug.LogError("ExecuteManeuver: Failed to calculate orbital reference frame");
            if (previewStatusText != null)
                previewStatusText.text = "Execution failed: Invalid orbital frame";
            return;
        }

        bool success = SimulationManager.ExecuteShipManeuverAtTime(
            selectedShipId, 
            absoluteManeuverTime, 
            simulationDeltaV
        );

        if (success)
        {
            Debug.Log($"Maneuver executed successfully for ship {selectedShipId} at time {absoluteManeuverTime:F3}");
            if (previewStatusText != null)
                previewStatusText.text = "Maneuver executed successfully!";
            
            // Clear the maneuver after execution
            ClearManeuver();
        }
        else
        {
            Debug.LogError($"Failed to execute maneuver for ship {selectedShipId}");
            if (previewStatusText != null)
                previewStatusText.text = "Maneuver execution failed!";
        }
    }

    public void ClearManeuver()
    {
        // Reset all Delta-V components
        currentDeltaV = Vector3d.zero;
        
        // Reset sliders
        if (deltaVXSlider != null) deltaVXSlider.value = 0f;
        if (deltaVYSlider != null) deltaVYSlider.value = 0f;
        if (deltaVZSlider != null) deltaVZSlider.value = 0f;
        
        // Clear preview
        currentPreviewTrajectory = null;
        
        if (previewStatusText != null)
            previewStatusText.text = "Maneuver cleared";
    }

    public void ManualUpdatePreview()
    {
        UpdatePreview();
    }

    // Public getters for external systems (like trajectory renderers)
    public Vector3[] GetCurrentPreviewTrajectory()
    {
        return currentPreviewTrajectory;
    }

    public long GetSelectedShipId()
    {
        return selectedShipId;
    }

    public bool HasActivePreview()
    {
        return currentPreviewTrajectory != null && currentPreviewTrajectory.Length > 0;
    }

    /// <summary>
    /// Convert Prograde/Normal/Radial delta-V to simulation X/Y/Z coordinates
    /// based on ship's orbital state at the specified time
    /// </summary>
    /// <param name="shipId">Ship ID</param>
    /// <param name="maneuverTime">Time at which to calculate reference frame</param>
    /// <param name="progradeNormalRadial">Input delta-V in orbital frame (prograde, normal, radial)</param>
    /// <returns>Delta-V in simulation X/Y/Z coordinates, or Vector3d.zero if failed</returns>
    private Vector3d ConvertOrbitalToSimulationFrame(long shipId, double maneuverTime, Vector3d progradeNormalRadial)
    {
        if (simulationManager?.SimulationPtr == null || simulationManager.SimulationPtr == System.IntPtr.Zero)
        {
            Debug.LogError("ConvertOrbitalToSimulationFrame: No valid simulation");
            return Vector3d.zero;
        }

        // Get ship position and velocity at maneuver time
        FfiVec3 position, velocity;
        uint result = simulation_get_single_ship_position_and_velocity_at_time(
            simulationManager.SimulationPtr,
            (ulong)shipId,
            maneuverTime,
            out position,
            out velocity
        );

        if (result == 0)
        {
            Debug.LogError($"ConvertOrbitalToSimulationFrame: Failed to get ship state at time {maneuverTime}");
            return Vector3d.zero;
        }

        // Convert to Vector3d for calculations
        Vector3d pos = new Vector3d(position.x, position.y, position.z);
        Vector3d vel = new Vector3d(velocity.x, velocity.y, velocity.z);

        // Calculate orbital reference frame vectors
        // Prograde: Direction of velocity (normalized)
        Vector3d prograde = vel.normalized;

        // Radial: Direction from central body (origin) to ship (normalized)
        Vector3d radial = pos.normalized;

        // Normal: Prograde × Radial (perpendicular to orbital plane)
        Vector3d normal = Vector3d.Cross(prograde, radial).normalized;

        // Re-orthogonalize radial to ensure proper frame
        // Radial should be perpendicular to both prograde and normal
        radial = Vector3d.Cross(normal, prograde).normalized;

        // Transform from orbital frame to simulation frame
        Vector3d simulationDeltaV = 
            progradeNormalRadial.x * prograde +  // Prograde component
            progradeNormalRadial.y * normal +    // Normal component  
            progradeNormalRadial.z * radial;     // Radial component

        return simulationDeltaV;
    }
}