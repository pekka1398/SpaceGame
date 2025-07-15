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

    [Header("Target Settings")]
    [Tooltip("ID of the body to target when the game starts")]
    public int first_surrounding_body_id = 0;

    [Header("Debug")]
    [Tooltip("Currently targeted body ID (can be modified in inspector)")]
    public int camera_current_surrounding_body_id = -1;

    #region Private Variables
    // Spherical coordinates relative to target
    private float radius;
    private float theta; // Horizontal angle (unlimited rotation)
    private float phi;   // Vertical angle (clamped to prevent flipping)
    
    // Current target
    private GameObject currentTarget;
    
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
        // Subscribe to UI events - THIS WAS MISSING!
        UIEvents.OnCelestialBodySelected += OnCelestialBodySelectedFromUI;
        
        // Set initial target
        SetTarget(first_surrounding_body_id);
    }

    void OnDestroy()
    {
        // Unsubscribe from UI events to prevent memory leaks
        UIEvents.OnCelestialBodySelected -= OnCelestialBodySelectedFromUI;
    }

    void LateUpdate()
    {
        // Update debug field to match internal state
        if (currentTarget != null)
        {
            camera_current_surrounding_body_id = GetTargetBodyId();
        }

        // Handle target selection via inspector change
        if (camera_current_surrounding_body_id != GetTargetBodyId())
        {
            SetTarget(camera_current_surrounding_body_id);
        }

        HandleInput();
        UpdateCamera();
        ReportDistanceChanges();
    }

    #region Event Handlers
    void OnCelestialBodySelectedFromUI(int bodyId)
    {
        // Handle celestial body selection from UI (icon clicks)
        Debug.Log($"CameraController: Received UI event to target body {bodyId}");
        SetTarget(bodyId);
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
                // Try to get body ID from the hit object
                int bodyId = GetBodyIdFromGameObject(hit.collider.gameObject);
                if (bodyId >= 0)
                {
                    SetTarget(bodyId);
                    // Also trigger UI event so UI components know about the selection
                    UIEvents.TriggerCelestialBodySelected(bodyId);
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

    void SetTarget(int bodyId)
    {
        // Validate body ID
        if (SimulationManager.bodyGameObjects == null || 
            bodyId < 0 || 
            bodyId >= SimulationManager.bodyGameObjects.Count)
        {
            Debug.LogWarning($"Invalid body ID: {bodyId}");
            return;
        }

        GameObject newTarget = SimulationManager.bodyGameObjects[bodyId];
        if (newTarget == null)
        {
            Debug.LogWarning($"Body GameObject at index {bodyId} is null");
            return;
        }

        // If this is the same target, don't do anything
        if (currentTarget == newTarget) return;

        Debug.Log($"Camera targeting body ID: {bodyId} ({newTarget.name})");

        currentTarget = newTarget;
        camera_current_surrounding_body_id = bodyId;

        // Trigger camera target changed event for UI coordination
        UIEvents.TriggerCameraTargetChanged(bodyId);

        // Start smooth transition
        StartTransition();
    }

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

    int GetBodyIdFromGameObject(GameObject obj)
    {
        // Find the index of this GameObject in the bodyGameObjects list
        if (SimulationManager.bodyGameObjects != null)
        {
            for (int i = 0; i < SimulationManager.bodyGameObjects.Count; i++)
            {
                if (SimulationManager.bodyGameObjects[i] == obj)
                {
                    return i;
                }
            }
        }
        return -1; // Not found
    }

    int GetTargetBodyId()
    {
        if (currentTarget == null) return -1;
        return GetBodyIdFromGameObject(currentTarget);
    }

    void OnDrawGizmosSelected()
    {
        // Draw debug information in Scene view
        if (currentTarget != null)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(currentTarget.transform.position, minDistance);
            
            Gizmos.color = Color.red;
            Gizmos.DrawLine(transform.position, currentTarget.transform.position);
        }
    }
}