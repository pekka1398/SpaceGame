using UnityEngine;
using UnityEngine.UI;
using System.Runtime.InteropServices;
using System;
using System.Linq;

public class ShipStatusUI : MonoBehaviour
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

    [DllImport(DllName)]
    private static extern ulong simulation_get_all_celestials_positions_at_time(
        IntPtr simPtr, 
        double t, 
        [Out] FfiVec3[] out_positions, 
        ulong len
    );
    #endregion

    [Header("UI References")]
    [Tooltip("Dropdown to select which ship to display status for")]
    public Dropdown shipSelectionDropdown;

    [Tooltip("Text to display ship name")]
    public Text shipNameText;

    [Tooltip("Text to display current velocity magnitude")]
    public Text velocityMagnitudeText;

    [Tooltip("Text to display velocity components")]
    public Text velocityComponentsText;

    [Tooltip("Text to display central body name")]
    public Text centralBodyText;

    [Tooltip("Text to display distance to central body")]
    public Text distanceToCentralBodyText;

    [Tooltip("Text to display relative velocity to central body")]
    public Text relativeVelocityText;

    [Tooltip("Text to display orbital speed")]
    public Text orbitalSpeedText;

    [Tooltip("Text to display altitude above central body")]
    public Text altitudeText;

    [Tooltip("Text to display estimated orbital period")]
    public Text orbitalPeriodText;

    [Tooltip("Text to display ship coordinates")]
    public Text coordinatesText;

    [Tooltip("Text to display current simulation time")]
    public Text simulationTimeText;

    [Header("Update Settings")]
    [Tooltip("How often to update the display (seconds)")]
    public float updateInterval = 0.1f;

    [Tooltip("Auto-select first ship on start")]
    public bool autoSelectFirstShip = true;

    [Header("UI Scaling")]
    [Tooltip("Font size for all text elements")]
    [Range(10, 50)]
    public int fontSize = 16;

    [Tooltip("Scale factor for the entire UI panel")]
    [Range(0.5f, 3.0f)]
    public float uiScale = 1.0f;

    [Tooltip("Apply scaling and font size on start")]
    public bool applyUIScaling = true;

    // Private fields
    private SimulationManager simulationManager;
    private long selectedShipId = -1;
    private float lastUpdateTime = 0f;

    // Unit conversion constants
    private const double SIM_TIME_UNITS_PER_YEAR = 2.0 * Math.PI;
    private const double SIM_TIME_UNITS_PER_DAY = SIM_TIME_UNITS_PER_YEAR / 365.25;
    private const double KM_PER_AU = 149597870.7;

    void Start()
    {
        InitializeReferences();
        PopulateShipDropdown();
        if (autoSelectFirstShip)
        {
            SelectFirstShip();
        }
        
        if (applyUIScaling)
        {
            ApplyUIScaling();
        }
    }

    void Update()
    {
        if (Time.time - lastUpdateTime > updateInterval)
        {
            UpdateDisplay();
            lastUpdateTime = Time.time;
        }
    }

    void InitializeReferences()
    {
        // Find SimulationManager in scene
        simulationManager = FindFirstObjectByType<SimulationManager>();
        if (simulationManager == null)
        {
            Debug.LogError("ShipStatusUI: SimulationManager not found in scene!");
            return;
        }

        // Setup dropdown callback
        if (shipSelectionDropdown != null)
            shipSelectionDropdown.onValueChanged.AddListener(OnShipSelectionChanged);
    }

    void PopulateShipDropdown()
    {
        if (shipSelectionDropdown == null || SimulationManager.data == null) return;

        shipSelectionDropdown.ClearOptions();
        
        var shipOptions = new System.Collections.Generic.List<string>();
        
        // Add ships from simulation data
        foreach (var ship in SimulationManager.data.ships)
        {
            shipOptions.Add($"{ship.name} (ID: {ship.id})");
        }

        if (shipOptions.Count == 0)
        {
            shipOptions.Add("No ships available");
        }

        shipSelectionDropdown.AddOptions(shipOptions);
    }

    void SelectFirstShip()
    {
        if (SimulationManager.data?.ships != null && SimulationManager.data.ships.Count > 0)
        {
            selectedShipId = SimulationManager.data.ships[0].id;
            if (shipSelectionDropdown != null)
            {
                shipSelectionDropdown.value = 0;
            }
        }
    }

    void OnShipSelectionChanged(int dropdownIndex)
    {
        if (SimulationManager.data?.ships != null && dropdownIndex < SimulationManager.data.ships.Count)
        {
            selectedShipId = SimulationManager.data.ships[dropdownIndex].id;
        }
    }

    void UpdateDisplay()
    {
        if (simulationManager == null) 
        {
            Debug.LogError("DEBUG: UpdateDisplay - simulationManager is null");
            return;
        }
        
        if (selectedShipId == -1) 
        {
            Debug.Log("DEBUG: UpdateDisplay - no ship selected");
            return;
        }

        Debug.Log($"DEBUG: UpdateDisplay for ship {selectedShipId}");

        // Check if the selected ship exists
        if (SimulationManager.data?.ships != null)
        {
            var ship = SimulationManager.data.ships.Find(s => s.id == selectedShipId);
            if (ship == null)
            {
                Debug.LogError($"DEBUG: Ship {selectedShipId} not found in SimulationManager.data.ships");
                Debug.Log($"DEBUG: Available ships: {string.Join(", ", SimulationManager.data.ships.Select(s => s.id.ToString()))}");
                return;
            }
            else
            {
                Debug.Log($"DEBUG: Ship {selectedShipId} found: {ship.name}");
            }
        }
        else
        {
            Debug.LogError("DEBUG: SimulationManager.data.ships is null");
            return;
        }

        double currentTime = simulationManager.current_gametime_by_sim_time;
        Debug.Log($"DEBUG: Current simulation time: {currentTime:F6}");
        
        // Update simulation time display
        UpdateSimulationTimeDisplay(currentTime);

        // Get ship data
        if (!GetShipStateAtTime(selectedShipId, currentTime, out ShipState shipState))
        {
            Debug.LogError("DEBUG: GetShipStateAtTime failed");
            DisplayErrorState();
            return;
        }

        // Update all UI elements
        UpdateShipNameDisplay();
        UpdateVelocityDisplay(shipState);
        UpdateCentralBodyDisplay(shipState, currentTime);
        UpdateCoordinatesDisplay(shipState);
        UpdateOrbitalDisplay(shipState);
    }

    struct ShipState
    {
        public Vector3d position;
        public Vector3d velocity;
        public long centralBodyId;
        public Vector3d centralBodyPosition;
        public Vector3d centralBodyVelocity;
        public string centralBodyName;
        public double centralBodyMass;
    }

    bool GetShipStateAtTime(long shipId, double time, out ShipState state)
    {
        state = new ShipState();

        Debug.Log($"DEBUG: GetShipStateAtTime called for ship {shipId} at time {time:F6}");

        if (simulationManager?.SimulationPtr == IntPtr.Zero) 
        {
            Debug.LogError("DEBUG: SimulationPtr is null or zero");
            return false;
        }

        Debug.Log($"DEBUG: SimulationPtr is valid: {simulationManager.SimulationPtr}");

        // Get ship position and velocity
        FfiVec3 position, velocity;
        uint result = simulation_get_single_ship_position_and_velocity_at_time(
            simulationManager.SimulationPtr,
            (ulong)shipId,
            time,
            out position,
            out velocity
        );

        Debug.Log($"DEBUG: ship position/velocity result: {result}");

        if (result == 0) 
        {
            Debug.LogError($"DEBUG: Failed to get ship {shipId} position/velocity at time {time}");
            return false;
        }

        state.position = new Vector3d(position.x, position.y, position.z);
        state.velocity = new Vector3d(velocity.x, velocity.y, velocity.z);
        
        Debug.Log($"DEBUG: Ship position: ({state.position.x:F6}, {state.position.y:F6}, {state.position.z:F6})");
        Debug.Log($"DEBUG: Ship velocity: ({state.velocity.x:F6}, {state.velocity.y:F6}, {state.velocity.z:F6})");

        // Get central body information
        Debug.Log($"DEBUG: Calling GetCentralBodyForShip for ship {shipId} at time {time:F6}");
        state.centralBodyId = SimulationManager.GetCentralBodyForShip(shipId, time);
        Debug.Log($"DEBUG: GetCentralBodyForShip returned: {state.centralBodyId}");
        
        if (state.centralBodyId >= 0)  // Valid body ID (including Sun with ID=0)
        {
            // Find central body data
            long centralBodyId = state.centralBodyId;
            var bodyData = SimulationManager.data?.bodies?.Find(b => b.id == centralBodyId);
            if (bodyData != null)
            {
                state.centralBodyName = bodyData.name;
                state.centralBodyMass = bodyData.mass_solar_masses;

                // Get central body position
                Vector3d centralBodyPos, centralBodyVel;
                if (GetCentralBodyPosition(centralBodyId, time, out centralBodyPos, out centralBodyVel))
                {
                    state.centralBodyPosition = centralBodyPos;
                    state.centralBodyVelocity = centralBodyVel;
                    return true;
                }
            }
        }

        // Fallback for no central body
        state.centralBodyName = "None (Escape trajectory)";
        state.centralBodyPosition = Vector3d.zero;
        state.centralBodyVelocity = Vector3d.zero;
        state.centralBodyMass = 0;

        return true;
    }

    bool GetCentralBodyPosition(long bodyId, double time, out Vector3d position, out Vector3d velocity)
    {
        position = Vector3d.zero;
        velocity = Vector3d.zero;

        if (SimulationManager.data?.bodies == null) return false;

        // Find body index
        int bodyIndex = -1;
        for (int i = 0; i < SimulationManager.data.bodies.Count; i++)
        {
            if (SimulationManager.data.bodies[i].id == bodyId)
            {
                bodyIndex = i;
                break;
            }
        }

        if (bodyIndex == -1) return false;

        // Get all celestial body positions
        FfiVec3[] bodyPositions = new FfiVec3[SimulationManager.data.bodies.Count];
        ulong positionCount = simulation_get_all_celestials_positions_at_time(
            simulationManager.SimulationPtr,
            time,
            bodyPositions,
            (ulong)bodyPositions.Length
        );

        if (positionCount == 0 || (ulong)bodyIndex >= positionCount) return false;

        position = new Vector3d(bodyPositions[bodyIndex].x, bodyPositions[bodyIndex].y, bodyPositions[bodyIndex].z);

        // Estimate velocity using finite difference
        double dt = 0.001;
        FfiVec3[] futurePositions = new FfiVec3[SimulationManager.data.bodies.Count];
        ulong futureCount = simulation_get_all_celestials_positions_at_time(
            simulationManager.SimulationPtr,
            time + dt,
            futurePositions,
            (ulong)futurePositions.Length
        );

        if (futureCount > (ulong)bodyIndex)
        {
            Vector3d futurePosition = new Vector3d(futurePositions[bodyIndex].x, futurePositions[bodyIndex].y, futurePositions[bodyIndex].z);
            velocity = (futurePosition - position) / dt;
        }

        return true;
    }

    void UpdateSimulationTimeDisplay(double currentTime)
    {
        if (simulationTimeText != null)
        {
            double timeInDays = currentTime / SIM_TIME_UNITS_PER_DAY;
            double timeInYears = currentTime / SIM_TIME_UNITS_PER_YEAR;
            
            if (timeInYears > 1.0)
            {
                simulationTimeText.text = $"Time: {timeInYears:F2} years";
            }
            else
            {
                simulationTimeText.text = $"Time: {timeInDays:F1} days";
            }
        }
    }

    void UpdateShipNameDisplay()
    {
        if (shipNameText != null && SimulationManager.data?.ships != null)
        {
            var ship = SimulationManager.data.ships.Find(s => s.id == selectedShipId);
            if (ship != null)
            {
                shipNameText.text = $"Ship: {ship.name}";
            }
            else
            {
                shipNameText.text = "Ship: Unknown";
            }
        }
    }

    void UpdateVelocityDisplay(ShipState shipState)
    {
        double velocityMagnitude = shipState.velocity.magnitude;
        
        if (velocityMagnitudeText != null)
        {
            // Convert from AU/sim_time to km/s for display
            double velocityKmPerS = velocityMagnitude * KM_PER_AU / (SIM_TIME_UNITS_PER_DAY * 86400.0);
            velocityMagnitudeText.text = $"Speed: {velocityKmPerS:F2} km/s";
        }

        if (velocityComponentsText != null)
        {
            velocityComponentsText.text = $"Velocity: ({shipState.velocity.x:F6}, {shipState.velocity.y:F6}, {shipState.velocity.z:F6}) AU/day";
        }
    }

    void UpdateCentralBodyDisplay(ShipState shipState, double currentTime)
    {
        if (centralBodyText != null)
        {
            centralBodyText.text = $"Primary: {shipState.centralBodyName}";
        }

        if (shipState.centralBodyId >= 0)  // Valid body ID (including Sun with ID=0)
        {
            Vector3d relativePosition = shipState.position - shipState.centralBodyPosition;
            Vector3d relativeVelocity = shipState.velocity - shipState.centralBodyVelocity;
            
            double distance = relativePosition.magnitude;
            double relativeSpeed = relativeVelocity.magnitude;
            double relativeSpeedKmPerS = relativeSpeed * KM_PER_AU / (SIM_TIME_UNITS_PER_DAY * 86400.0);

            if (distanceToCentralBodyText != null)
            {
                distanceToCentralBodyText.text = $"Distance: {distance:F4} AU ({distance * KM_PER_AU / 1000000:F1} million km)";
            }

            if (relativeVelocityText != null)
            {
                relativeVelocityText.text = $"Relative Speed: {relativeSpeedKmPerS:F2} km/s";
            }

            if (orbitalSpeedText != null)
            {
                // Calculate orbital velocity magnitude relative to central body
                orbitalSpeedText.text = $"Orbital Speed: {relativeSpeedKmPerS:F2} km/s";
            }

            if (altitudeText != null)
            {
                // For now, altitude = distance (we don't have body radius data easily accessible)
                altitudeText.text = $"Altitude: {distance:F4} AU";
            }

            // Calculate orbital period estimate
            if (orbitalPeriodText != null)
            {
                double period = CalculateOrbitalPeriod(relativePosition, relativeVelocity, shipState.centralBodyMass);
                if (period > 0)
                {
                    double periodInDays = period / SIM_TIME_UNITS_PER_DAY;
                    double periodInYears = period / SIM_TIME_UNITS_PER_YEAR;
                    
                    if (periodInYears > 1.0)
                    {
                        orbitalPeriodText.text = $"Period: {periodInYears:F2} years";
                    }
                    else
                    {
                        orbitalPeriodText.text = $"Period: {periodInDays:F1} days";
                    }
                }
                else
                {
                    orbitalPeriodText.text = "Period: Hyperbolic";
                }
            }
        }
        else
        {
            // No central body
            if (distanceToCentralBodyText != null)
                distanceToCentralBodyText.text = "Distance: N/A";
            if (relativeVelocityText != null)
                relativeVelocityText.text = "Relative Speed: N/A";
            if (orbitalSpeedText != null)
                orbitalSpeedText.text = "Orbital Speed: N/A";
            if (altitudeText != null)
                altitudeText.text = "Altitude: N/A";
            if (orbitalPeriodText != null)
                orbitalPeriodText.text = "Period: N/A";
        }
    }

    void UpdateCoordinatesDisplay(ShipState shipState)
    {
        if (coordinatesText != null)
        {
            coordinatesText.text = $"Position: ({shipState.position.x:F4}, {shipState.position.y:F4}, {shipState.position.z:F4}) AU";
        }
    }

    void UpdateOrbitalDisplay(ShipState shipState)
    {
        // Additional orbital information could go here
        // Such as apoapsis, periapsis, inclination, etc.
    }

    double CalculateOrbitalPeriod(Vector3d position, Vector3d velocity, double primaryMass)
    {
        const double G = 1.0; // Same as in physics.rs

        double r = position.magnitude;
        double v_squared = velocity.x * velocity.x + velocity.y * velocity.y + velocity.z * velocity.z;

        if (r < 1e-10) return -1;

        double mu = G * primaryMass;
        double specific_energy = v_squared / 2.0 - mu / r;

        if (specific_energy >= 0.0) return -1; // Hyperbolic

        double semi_major_axis = -mu / (2.0 * specific_energy);
        if (semi_major_axis <= 0.0) return -1;

        return 2.0 * Math.PI * Math.Sqrt(Math.Pow(semi_major_axis, 3) / mu);
    }

    void DisplayErrorState()
    {
        if (shipNameText != null) shipNameText.text = "Ship: Error";
        if (velocityMagnitudeText != null) velocityMagnitudeText.text = "Speed: N/A";
        if (velocityComponentsText != null) velocityComponentsText.text = "Velocity: N/A";
        if (centralBodyText != null) centralBodyText.text = "Primary: N/A";
        if (distanceToCentralBodyText != null) distanceToCentralBodyText.text = "Distance: N/A";
        if (coordinatesText != null) coordinatesText.text = "Position: N/A";
    }

    /// <summary>
    /// Applies font size and UI scaling to all text elements and the panel
    /// </summary>
    void ApplyUIScaling()
    {
        // Apply font size to all text elements
        Text[] allTextElements = {
            shipNameText, velocityMagnitudeText, velocityComponentsText,
            centralBodyText, distanceToCentralBodyText, relativeVelocityText,
            orbitalSpeedText, altitudeText, orbitalPeriodText,
            coordinatesText, simulationTimeText
        };

        foreach (var textElement in allTextElements)
        {
            if (textElement != null)
            {
                textElement.fontSize = fontSize;
            }
        }

        // Apply scaling to the entire panel
        Transform panelTransform = transform;
        if (panelTransform != null)
        {
            panelTransform.localScale = Vector3.one * uiScale;
        }

        Debug.Log($"Applied UI scaling: Font size = {fontSize}, UI scale = {uiScale}");
    }

    /// <summary>
    /// Call this method to apply scaling changes at runtime (useful for testing in editor)
    /// </summary>
    [ContextMenu("Apply UI Scaling")]
    public void ApplyUIScalingEditor()
    {
        ApplyUIScaling();
    }
}