using UnityEngine;

public class CameraController : MonoBehaviour
{
    [Header("Camera Settings")]
    [Tooltip("Default distance when switching to a new target")]
    public float defaultDistance = 1f;
    
    [Tooltip("Minimum allowed distance from target")]
    public float minDistance = 1f;
    
    [Tooltip("Mouse sensitivity for camera rotation")]
    public float mouseSensitivity = 2f;
    
    [Tooltip("Mouse wheel sensitivity for zooming")]
    public float zoomSensitivity = 1f;

    [Header("Debug")]
    [Tooltip("Currently targeted body ID (can be modified in inspector)")]
    public int camera_current_surrounding_body_id = 1;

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
    #endregion

    void Start()
    {
    }

    void Update()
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
    }

    void HandleInput()
    {
        // Block input during transition
        if (isTransitioning) return;

        // Handle target selection (left mouse click)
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






/*

### **Core Functionality:**
- **Target Selection:** Left-click on any celestial body to switch camera target
- **Camera Rotation:** Right-click and drag to orbit around the target
- **Zoom Control:** Mouse wheel to zoom in/out (respects minimum distance)
- **Smooth Transitions:** 1.5-second smooth animation when switching targets

### **Spherical Coordinate System:**
- `theta`: Horizontal rotation (unlimited, 360° wrap-around)
- `phi`: Vertical angle (-80° to +80° to prevent flipping)
- `radius`: Distance from target (minimum limit, no maximum)

### **Inspector Controls:**
- `defaultDistance`: Initial distance when switching to new target
- `minDistance`: Closest the camera can get
- `mouseSensitivity` & `zoomSensitivity`: Input responsiveness
- `camera_current_surrounding_body_id`: **Editable debug field** - you can change this in inspector to switch targets

### **Debug Features:**
- Scene view gizmos show current target and minimum distance sphere
- Console logging when switching targets
- Real-time debug field updates

### **Usage Instructions:**
1. Attach this script to your **Main Camera**
2. Set `camera_current_surrounding_body_id` to your desired starting target (e.g., 0 for Sun)
3. Adjust sensitivity and distance values as needed
4. Play the game and use:
   - **Left click** on objects to switch targets
   - **Right click + drag** to rotate camera
   - **Mouse wheel** to zoom in/out
   - **Inspector field** `camera_current_surrounding_body_id` to manually switch targets

The script automatically finds celestial bodies by their position in the `SimulationManager.bodyGameObjects` list, so body ID directly corresponds to list index. The camera smoothly follows moving objects and provides intuitive orbital controls!

*/