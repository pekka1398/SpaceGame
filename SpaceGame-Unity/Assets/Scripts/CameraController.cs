using UnityEngine;

public class CameraController : MonoBehaviour
{
    [Header("Camera Settings")]
    [Tooltip("Default distance when switching to a new target")]
    public float defaultDistance = 10f;

    [Tooltip("Minimum allowed distance from target")]
    public float minDistance = 1f;

    [Tooltip("Mouse sensitivity for camera rotation")]
    public float mouseSensitivity = 2f;

    [Tooltip("Mouse wheel sensitivity for zooming")]
    public float zoomSensitivity = 1f;

    [Header("Debug")]
    [Tooltip("Currently targeted body ID (can be modified in inspector)")]
    public int camera_current_surrounding_body_id = 0;

    [Tooltip("Currently targeted ship ID (can be modified in inspector)")]
    public int camera_current_surrounding_ship_id = 0;

    [Tooltip("Current target type (0=None, 1=Body, 2=Ship)")]
    public int current_target_type = 0; // 0=None, 1=Body, 2=Ship

    #region Private Variables
    // Spherical coordinates relative to target
    private float radius;
    private float theta; // Horizontal angle (unlimited rotation)
    private float phi;   // Vertical angle (clamped to prevent flipping)

    // Current target
    private GameObject currentTarget;
    private bool isTargetingShip = false; // Track if current target is a ship

    // Transition state
    private bool isTransitioning = false;
    private Vector3 transitionStartPos;
    private Quaternion transitionStartRot;
    private Vector3 transitionTargetPos;
    private Quaternion transitionTargetRot;
    private float transitionProgress;
    private const float TRANSITION_DURATION = 1.5f;

    // Input state
    private bool isRightMouseDown = false;
    private Vector3 lastMousePosition;

    // Angle limits
    private const float PHI_MIN = -80f;
    private const float PHI_MAX = 80f;

    // Distance tracking for UI events
    private float lastReportedDistance = -1f;
    private const float DISTANCE_REPORT_THRESHOLD = 5f; // Report distance changes > 5 units
    #endregion

    void Start()
    {
        // Subscribe to UI events
        UIEvents.OnCelestialBodySelected += OnCelestialBodySelectedFromUI;
        UIEvents.OnShipSelected += OnShipSelectedFromUI;

        // Initialize target state
        camera_current_surrounding_body_id = 0;
        camera_current_surrounding_ship_id = -1;
        current_target_type = 0;
    }

    void OnDestroy()
    {
        // Unsubscribe from UI events to prevent memory leaks
        UIEvents.OnCelestialBodySelected -= OnCelestialBodySelectedFromUI;
        UIEvents.OnShipSelected -= OnShipSelectedFromUI;
    }

    void LateUpdate()
    {
        // Update debug fields to match internal state
        UpdateDebugFields();

        // Handle target selection via inspector changes
        HandleInspectorTargetChanges();

        HandleInput();
        UpdateCamera();
        ReportDistanceChanges();
    }

    #region Event Handlers
    void OnCelestialBodySelectedFromUI(int bodyId)
    {
        // Handle celestial body selection from UI (icon clicks)
        Debug.Log($"CameraController: Received UI event to target body {bodyId}");
        SetTargetBody(bodyId);
    }

    void OnShipSelectedFromUI(int shipId)
    {
        // Handle ship selection from UI (icon clicks)
        Debug.Log($"CameraController: Received UI event to target ship {shipId}");
        SetTargetShip(shipId);
    }
    #endregion

    #region Debug Field Management
    void UpdateDebugFields()
    {
        if (isTargetingShip)
        {
            camera_current_surrounding_ship_id = GetTargetShipId();
            camera_current_surrounding_body_id = -1;
            current_target_type = 2;
        }
        else if (currentTarget != null)
        {
            camera_current_surrounding_body_id = GetTargetBodyId();
            camera_current_surrounding_ship_id = -1;
            current_target_type = 1;
        }
        else
        {
            camera_current_surrounding_body_id = 0;
            camera_current_surrounding_ship_id = -1;
            current_target_type = 0;
        }
    }

    void HandleInspectorTargetChanges()
    {
        // Handle body target changes via inspector
        if (!isTargetingShip && camera_current_surrounding_body_id != GetTargetBodyId())
        {
            if (camera_current_surrounding_body_id >= 0)
            {
                SetTargetBody(camera_current_surrounding_body_id);
            }
            else
            {
                ClearTarget();
            }
        }

        // Handle ship target changes via inspector
        if (isTargetingShip && camera_current_surrounding_ship_id != GetTargetShipId())
        {
            if (camera_current_surrounding_ship_id >= 0)
            {
                SetTargetShip(camera_current_surrounding_ship_id);
            }
            else
            {
                ClearTarget();
            }
        }

        // Handle switching between body and ship via inspector
        if (camera_current_surrounding_body_id >= 0 && camera_current_surrounding_ship_id >= 0)
        {
            // Both are set, prioritize the one that was changed more recently
            // For simplicity, prioritize body (clear ship)
            camera_current_surrounding_ship_id = -1;
        }
    }
    #endregion

    void HandleInput()
    {
        // Block input during transition
        if (isTransitioning) return;

        // Handle target selection (left mouse click on 3D objects)
        HandleTargetSelection();

        // Handle camera rotation (right mouse drag)
        HandleMouseRotation();

        // Handle zoom (mouse wheel)
        HandleMouseZoom();
    }

    void HandleTargetSelection()
    {
        if (Input.GetMouseButtonDown(0)) // Left click
        {
            Ray ray = Camera.main.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                // Try to get body ID first
                int bodyId = GetBodyIdFromGameObject(hit.collider.gameObject);
                if (bodyId >= 0)
                {
                    SetTargetBody(bodyId);
                    // Also trigger UI event so UI components know about the selection
                    UIEvents.TriggerCelestialBodySelected(bodyId);
                    return;
                }

                // If not a body, try to get ship ID
                int shipId = GetShipIdFromGameObject(hit.collider.gameObject);
                if (shipId >= 0)
                {
                    SetTargetShip(shipId);
                    // Also trigger UI event so UI components know about the selection
                    UIEvents.TriggerShipSelected(shipId);
                    return;
                }
            }
        }
    }

    void HandleMouseRotation()
    {
        if (Input.GetMouseButtonDown(1)) // Right mouse button pressed
        {
            isRightMouseDown = true;
            lastMousePosition = Input.mousePosition;
        }
        else if (Input.GetMouseButtonUp(1)) // Right mouse button released
        {
            isRightMouseDown = false;
        }

        if (isRightMouseDown && currentTarget != null)
        {
            Vector3 mouseDelta = Input.mousePosition - lastMousePosition;

            // Update spherical coordinates
            theta += mouseDelta.x * mouseSensitivity;
            phi -= mouseDelta.y * mouseSensitivity; // Invert Y for intuitive control

            // Clamp phi to prevent camera flipping
            phi = Mathf.Clamp(phi, PHI_MIN, PHI_MAX);

            lastMousePosition = Input.mousePosition;
        }
    }

    void HandleMouseZoom()
    {
        if (currentTarget != null)
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (Mathf.Abs(scroll) > 0.01f)
            {
                radius -= scroll * zoomSensitivity * radius * 0.1f;
                radius = Mathf.Max(radius, minDistance);
            }
        }
    }

    #region Target Management
    void SetTargetBody(int bodyId)
    {
        // Find body by actual ID, not array index
        GameObject newTarget = FindBodyGameObjectById(bodyId);
        if (newTarget == null)
        {
            Debug.LogWarning($"Body with ID {bodyId} not found");
            return;
        }

        // If this is the same target, don't do anything
        if (currentTarget == newTarget && !isTargetingShip) return;

        Debug.Log($"Camera targeting body ID: {bodyId} ({newTarget.name})");

        currentTarget = newTarget;
        isTargetingShip = false;

        // Trigger camera target changed event for UI coordination
        UIEvents.TriggerCameraTargetChanged(bodyId);

        // Start smooth transition
        StartTransition();
    }

    void SetTargetShip(int shipId)
    {
        // Find ship by actual ID, not array index
        GameObject newTarget = FindShipGameObjectById(shipId);
        if (newTarget == null)
        {
            Debug.LogWarning($"Ship with ID {shipId} not found");
            return;
        }

        // If this is the same target, don't do anything
        if (currentTarget == newTarget && isTargetingShip) return;

        Debug.Log($"Camera targeting ship ID: {shipId} ({newTarget.name})");

        currentTarget = newTarget;
        isTargetingShip = true;

        // Trigger camera target changed event for UI coordination
        UIEvents.TriggerCameraTargetChangedToShip(shipId);

        // Start smooth transition
        StartTransition();
    }

    void ClearTarget()
    {
        Debug.Log("Camera target cleared");
        currentTarget = null;
        isTargetingShip = false;
    }
    #endregion

    void StartTransition()
    {
        if (currentTarget == null) return;

        isTransitioning = true;
        transitionProgress = 0f;

        // Store current camera state
        transitionStartPos = transform.position;
        transitionStartRot = transform.rotation;

        // Calculate target spherical coordinates
        radius = defaultDistance;
        theta = 0f; // Face the target from default angle
        phi = 0f;   // Horizontal view

        // Calculate target world position and rotation
        Vector3 sphericalOffset = SphericalToCartesian(radius, theta, phi);
        transitionTargetPos = currentTarget.transform.position + sphericalOffset;
        transitionTargetRot = Quaternion.LookRotation(
            (currentTarget.transform.position - transitionTargetPos).normalized,
            Vector3.up
        );
    }

    void UpdateCamera()
    {
        if (currentTarget == null) return;

        if (isTransitioning)
        {
            UpdateTransition();
        }
        else
        {
            UpdateCameraPosition();
        }
    }

    void UpdateTransition()
    {
        transitionProgress += Time.deltaTime / TRANSITION_DURATION;

        if (transitionProgress >= 1f)
        {
            // Transition complete
            transitionProgress = 1f;
            isTransitioning = false;
        }

        // Smooth interpolation
        float smoothProgress = Mathf.SmoothStep(0f, 1f, transitionProgress);

        // Update target position for moving objects
        Vector3 sphericalOffset = SphericalToCartesian(radius, theta, phi);
        Vector3 updatedTargetPos = currentTarget.transform.position + sphericalOffset;
        Quaternion updatedTargetRot = Quaternion.LookRotation(
            (currentTarget.transform.position - updatedTargetPos).normalized,
            Vector3.up
        );

        // Interpolate position and rotation
        transform.position = Vector3.Slerp(transitionStartPos, updatedTargetPos, smoothProgress);
        transform.rotation = Quaternion.Slerp(transitionStartRot, updatedTargetRot, smoothProgress);
    }

    void UpdateCameraPosition()
    {
        // Convert spherical coordinates to world position
        Vector3 sphericalOffset = SphericalToCartesian(radius, theta, phi);
        Vector3 targetWorldPos = currentTarget.transform.position + sphericalOffset;

        // Update camera position and rotation
        transform.position = targetWorldPos;
        transform.LookAt(currentTarget.transform.position, Vector3.up);
    }

    void ReportDistanceChanges()
    {
        if (currentTarget != null)
        {
            float currentDistance = Vector3.Distance(transform.position, currentTarget.transform.position);

            if (lastReportedDistance < 0 || Mathf.Abs(currentDistance - lastReportedDistance) > DISTANCE_REPORT_THRESHOLD)
            {
                lastReportedDistance = currentDistance;
                UIEvents.TriggerCameraDistanceChanged(currentDistance);
            }
        }
    }

    Vector3 SphericalToCartesian(float r, float thetaDeg, float phiDeg)
    {
        // Convert degrees to radians
        float thetaRad = thetaDeg * Mathf.Deg2Rad;
        float phiRad = phiDeg * Mathf.Deg2Rad;

        // Spherical to Cartesian conversion
        // Using standard game convention: phi=0 is horizon, positive phi looks down
        float x = r * Mathf.Cos(phiRad) * Mathf.Sin(thetaRad);
        float y = r * Mathf.Sin(phiRad);
        float z = r * Mathf.Cos(phiRad) * Mathf.Cos(thetaRad);

        return new Vector3(x, y, z);
    }

    #region GameObject ID Utilities
    /// <summary>
    /// Find GameObject by actual body ID from SimulationData
    /// </summary>
    GameObject FindBodyGameObjectById(int bodyId)
    {
        SimulationManager simManager = FindFirstObjectByType<SimulationManager>();
        if (simManager == null || simManager.data == null || simManager.data.bodies == null)
        {
            Debug.LogError("SimulationManager or body data not found");
            return null;
        }

        // Find the array index of the body with this ID
        for (int i = 0; i < simManager.data.bodies.Count; i++)
        {
            if (simManager.data.bodies[i].id == (long)bodyId)
            {
                // Found the body, return its GameObject from the array
                if (SimulationManager.bodyGameObjects != null && i < SimulationManager.bodyGameObjects.Count)
                {
                    return SimulationManager.bodyGameObjects[i];
                }
                break;
            }
        }

        Debug.LogWarning($"Body with ID {bodyId} not found or GameObject is null");
        return null;
    }

    /// <summary>
    /// Find GameObject by actual ship ID from SimulationData
    /// </summary>
    GameObject FindShipGameObjectById(int shipId)
    {
        SimulationManager simManager = FindFirstObjectByType<SimulationManager>();
        if (simManager == null || simManager.data == null || simManager.data.ships == null)
        {
            Debug.LogError("SimulationManager or ship data not found");
            return null;
        }

        // Find the array index of the ship with this ID
        for (int i = 0; i < simManager.data.ships.Count; i++)
        {
            if (simManager.data.ships[i].id == (long)shipId)
            {
                // Found the ship, return its GameObject from the array
                if (SimulationManager.shipGameObjects != null && i < SimulationManager.shipGameObjects.Count)
                {
                    return SimulationManager.shipGameObjects[i];
                }
                break;
            }
        }

        Debug.LogWarning($"Ship with ID {shipId} not found or GameObject is null");
        return null;
    }

    int GetBodyIdFromGameObject(GameObject obj)
    {
        // Find the actual body ID (not array index) for this GameObject
        SimulationManager simManager = FindFirstObjectByType<SimulationManager>();
        if (simManager == null || simManager.data == null || simManager.data.bodies == null)
        {
            return -1;
        }

        if (SimulationManager.bodyGameObjects != null)
        {
            for (int i = 0; i < SimulationManager.bodyGameObjects.Count; i++)
            {
                if (SimulationManager.bodyGameObjects[i] == obj)
                {
                    // Found GameObject at index i, return the actual ID from SimulationData
                    if (i < simManager.data.bodies.Count)
                    {
                        return (int)simManager.data.bodies[i].id;
                    }
                }
            }
        }
        return -1; // Not found
    }

    int GetShipIdFromGameObject(GameObject obj)
    {
        // Find the actual ship ID (not array index) for this GameObject
        SimulationManager simManager = FindFirstObjectByType<SimulationManager>();
        if (simManager == null || simManager.data == null || simManager.data.ships == null)
        {
            return -1;
        }

        if (SimulationManager.shipGameObjects != null)
        {
            for (int i = 0; i < SimulationManager.shipGameObjects.Count; i++)
            {
                if (SimulationManager.shipGameObjects[i] == obj)
                {
                    // Found GameObject at index i, return the actual ID from SimulationData
                    if (i < simManager.data.ships.Count)
                    {
                        return (int)simManager.data.ships[i].id;
                    }
                }
            }
        }
        return -1; // Not found
    }

    int GetTargetBodyId()
    {
        if (currentTarget == null || isTargetingShip) return -1;
        return GetBodyIdFromGameObject(currentTarget);
    }

    int GetTargetShipId()
    {
        if (currentTarget == null || !isTargetingShip) return -1;
        return GetShipIdFromGameObject(currentTarget);
    }
    #endregion

    #region Public API
    /// <summary>
    /// Get the currently targeted body ID (-1 if not targeting a body).
    /// </summary>
    public int GetCurrentBodyTarget()
    {
        return isTargetingShip ? -1 : GetTargetBodyId();
    }

    /// <summary>
    /// Get the currently targeted ship ID (-1 if not targeting a ship).
    /// </summary>
    public int GetCurrentShipTarget()
    {
        return isTargetingShip ? GetTargetShipId() : -1;
    }

    /// <summary>
    /// Check if camera is currently targeting a ship.
    /// </summary>
    public bool IsTargetingShip()
    {
        return isTargetingShip && currentTarget != null;
    }

    /// <summary>
    /// Check if camera is currently targeting a celestial body.
    /// </summary>
    public bool IsTargetingBody()
    {
        return !isTargetingShip && currentTarget != null;
    }

    /// <summary>
    /// Get the current target GameObject (can be body or ship).
    /// </summary>
    public GameObject GetCurrentTarget()
    {
        return currentTarget;
    }
    #endregion

    void OnDrawGizmosSelected()
    {
        // Draw debug information in Scene view
        if (currentTarget != null)
        {
            // Use different colors for ships and bodies
            Gizmos.color = isTargetingShip ? Color.cyan : Color.yellow;
            Gizmos.DrawWireSphere(currentTarget.transform.position, minDistance);

            Gizmos.color = isTargetingShip ? Color.magenta : Color.red;
            Gizmos.DrawLine(transform.position, currentTarget.transform.position);

            // Draw target type indicator
            Vector3 targetPos = currentTarget.transform.position;
            Gizmos.color = isTargetingShip ? Color.cyan : Color.yellow;
            Gizmos.DrawCube(targetPos + Vector3.up * 2f, Vector3.one * 0.5f);
        }
    }
}