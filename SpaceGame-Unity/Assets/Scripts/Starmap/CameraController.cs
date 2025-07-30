using UnityEngine;

public class CameraController : MonoBehaviour
{
    public long target_id = 0;

    #region Private Variables
    // Spherical coordinates relative to target
    private float radius;
    private float theta; // Horizontal angle (unlimited rotation)
    private float phi;   // Vertical angle (clamped to prevent flipping)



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
        StartCoroutine(DelayedInitialization());
    }

    System.Collections.IEnumerator DelayedInitialization()
    {
        // Wait for visual manager to initialize
        while (StarmapVisualManager.Instance == null || !StarmapVisualManager.Instance.IsInitialized())
        {
            yield return null;
        }
        
        Debug.Log("CameraController: Visual manager ready, initializing camera");
        InitializeCamera();
    }

    void InitializeCamera()
    {
        // Initialize default values from settings (with null check)
        if (SimulationManager.settings != null)
        {
            radius = SimulationManager.settings.defaultBodyDistance;
        }
        else
        {
            radius = 50f; // Fallback default distance
        }
        
        currentTarget = SimulationManager.GetObjectById(target_id);
        if (currentTarget == null)
        {
            Debug.LogWarning($"CameraController: Target body with ID {target_id} not found after waiting for visual manager");
            return;
        }

        Debug.Log($"CameraController: Successfully found target body with ID {target_id}: {currentTarget.name}");

        // Subscribe to UI events
        UIEvents.OnBodySelected += OnBodySelectedFromUI;
    }

    void OnDestroy()
    {
        UIEvents.OnBodySelected -= OnBodySelectedFromUI;
    }

    void LateUpdate()
    {
        // Handle target selection via inspector changes
        HandleInspectorTargetChanges();
        HandleInput();
        UpdateCamera();

    }

    #region Event Handlers
    void OnBodySelectedFromUI(long bodyId)
    {
        // Handle body selection from UI (icon clicks)
        Debug.Log($"CameraController: Received UI event to target body {bodyId}");
        SetTargetBody(bodyId);
    }

    #endregion



    void HandleInspectorTargetChanges()
    {
        if (target_id >= 0) { SetTargetBody(target_id); }

    }
    void HandleInput()
    {
        // Block input during transition
        if (isTransitioning) return;
        HandleTargetSelection();
        HandleMouseRotation();

        HandleMouseZoom();
    }

    void HandleTargetSelection()
    {
        if (Input.GetMouseButtonDown(0)) // Left click
        {
            UnityEngine.Camera cam = FindFirstObjectByType<UnityEngine.Camera>();
            if (cam == null) return;
            Ray ray = cam.ScreenPointToRay(Input.mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                // Try to get body ID first
                int bodyId = (int)SimulationManager.GetIdByObject(hit.collider.gameObject);
                if (bodyId >= 0)
                {
                    // Also trigger UI event so UI components know about the selection
                    UIEvents.TriggerBodySelected(bodyId);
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
            theta += mouseDelta.x * SimulationManager.settings.mouseSensitivity;
            phi -= mouseDelta.y * SimulationManager.settings.mouseSensitivity; // Invert Y for intuitive control

            // Clamp phi to prevent camera flipping
            phi = Mathf.Clamp(phi, SimulationManager.settings.minPhiAngle, SimulationManager.settings.maxPhiAngle);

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
                radius -= scroll * SimulationManager.settings.zoomSensitivity * radius * 0.1f;
                radius = Mathf.Max(radius, SimulationManager.settings.minDistance);
            }
        }
    }


    void SetTargetBody(long bodyId)
    {
        if(bodyId == target_id) return;
        if (bodyId < 0) return;

        // Find body by actual ID, not array index
        currentTarget = SimulationManager.GetObjectById(bodyId);
        if (currentTarget == null)
        {
            Debug.LogWarning($"Body with ID {bodyId} not found");
            return;
        }
        target_id = bodyId;


        // Trigger camera target changed event for UI coordination
        // UIEvents.TriggerCameraTargetChanged(bodyId);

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
        radius = SimulationManager.settings.defaultBodyDistance;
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
        transitionProgress += Time.deltaTime / SimulationManager.settings.transitionDuration;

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




}