using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Central UI coordinator that manages all UI components and global UI input.
/// This is the main entry point for the UI system.
/// </summary>
public class UIManager : MonoBehaviour
{
    [Header("UI Components")]
    [Tooltip("Reference to the celestial body icon overlay component")]
    public CelestialBodyIconOverlay iconOverlay;
    
    [Header("UI Containers")]
    [Tooltip("Parent transform for HUD elements")]
    public Transform hudParent;
    
    [Tooltip("Main UI Canvas - will be created automatically if not assigned")]
    public Canvas mainUICanvas;

    [Header("Input Settings")]
    [Tooltip("Key to toggle celestial body icons on/off")]
    public KeyCode iconToggleKey = KeyCode.M;
    
    [Tooltip("Key to toggle future minimap (reserved for future use)")]
    public KeyCode minimapToggleKey = KeyCode.N;

    [Header("UI State")]
    [Tooltip("Current visibility state of icon overlay")]
    [SerializeField] private bool iconOverlayVisible = true;

    #region Singleton Pattern (Optional)
    public static UIManager Instance { get; private set; }
    #endregion

    void Awake()
    {
        // Singleton setup (optional, for easy access from other scripts)
        if (Instance == null)
        {
            Instance = this;
        }
        else
        {
            Debug.LogWarning("Multiple UIManager instances found! Destroying duplicate.");
            Destroy(gameObject);
            return;
        }

        InitializeUI();
    }

    void Start()
    {
        SetupEventSubscriptions();
        
        // Initialize UI components
        if (iconOverlay != null)
        {
            iconOverlay.SetVisible(iconOverlayVisible);
        }
    }

    void Update()
    {
        HandleGlobalUIInput();
    }

    void OnDestroy()
    {
        CleanupEventSubscriptions();
    }

    #region Initialization
    void InitializeUI()
    {
        // Create main UI Canvas if not assigned
        if (mainUICanvas == null)
        {
            CreateMainUICanvas();
        }

        // Setup HUD parent if not assigned
        if (hudParent == null && mainUICanvas != null)
        {
            GameObject hudParentGO = new GameObject("HUD Container");
            hudParentGO.transform.SetParent(mainUICanvas.transform, false);
            
            // Setup as full-screen container
            RectTransform hudRect = hudParentGO.AddComponent<RectTransform>();
            hudRect.anchorMin = Vector2.zero;
            hudRect.anchorMax = Vector2.one;
            hudRect.offsetMin = Vector2.zero;
            hudRect.offsetMax = Vector2.zero;
            
            hudParent = hudParentGO.transform;
        }

        // Find or create icon overlay component
        if (iconOverlay == null && hudParent != null)
        {
            iconOverlay = GetComponentInChildren<CelestialBodyIconOverlay>();
            if (iconOverlay == null)
            {
                GameObject iconOverlayGO = new GameObject("Celestial Body Icon Overlay");
                iconOverlayGO.transform.SetParent(hudParent, false);
                iconOverlay = iconOverlayGO.AddComponent<CelestialBodyIconOverlay>();
            }
        }
    }

    void CreateMainUICanvas()
    {
        GameObject canvasGO = new GameObject("Main UI Canvas");
        canvasGO.transform.SetParent(this.transform, false);
        
        mainUICanvas = canvasGO.AddComponent<Canvas>();
        mainUICanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        mainUICanvas.sortingOrder = 100; // Render on top of everything
        
        // Add CanvasScaler for responsive UI
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;
        
        // Add GraphicRaycaster for UI interactions
        canvasGO.AddComponent<GraphicRaycaster>();
        
        Debug.Log("Main UI Canvas created automatically");
    }
    #endregion

    #region Input Handling
    void HandleGlobalUIInput()
    {
        // Toggle icon overlay
        if (Input.GetKeyDown(iconToggleKey))
        {
            ToggleIconOverlay();
        }

        // Future: Add more global UI input handling here
        // Example:
        // if (Input.GetKeyDown(minimapToggleKey))
        // {
        //     ToggleMinimap();
        // }
    }
    #endregion

    #region UI Component Management
    /// <summary>
    /// Toggle the celestial body icon overlay on/off.
    /// </summary>
    public void ToggleIconOverlay()
    {
        iconOverlayVisible = !iconOverlayVisible;
        
        if (iconOverlay != null)
        {
            iconOverlay.SetVisible(iconOverlayVisible);
        }
        
        // Trigger global event for other systems that might care
        UIEvents.TriggerIconOverlayToggled(iconOverlayVisible);
        
        Debug.Log($"Icon overlay toggled: {(iconOverlayVisible ? "ON" : "OFF")}");
    }

    /// <summary>
    /// Set icon overlay visibility directly.
    /// </summary>
    public void SetIconOverlayVisible(bool visible)
    {
        if (iconOverlayVisible != visible)
        {
            iconOverlayVisible = visible;
            
            if (iconOverlay != null)
            {
                iconOverlay.SetVisible(iconOverlayVisible);
            }
            
            UIEvents.TriggerIconOverlayToggled(iconOverlayVisible);
        }
    }

    /// <summary>
    /// Get current icon overlay visibility state.
    /// </summary>
    public bool IsIconOverlayVisible()
    {
        return iconOverlayVisible;
    }
    #endregion

    #region Event System
    void SetupEventSubscriptions()
    {
        // Subscribe to UI events for coordination
        UIEvents.OnCelestialBodySelected += OnCelestialBodySelected;
        UIEvents.OnCameraTargetChanged += OnCameraTargetChanged;
        
        // Future: Subscribe to more events as needed
    }

    void CleanupEventSubscriptions()
    {
        // Unsubscribe from events to prevent memory leaks
        UIEvents.OnCelestialBodySelected -= OnCelestialBodySelected;
        UIEvents.OnCameraTargetChanged -= OnCameraTargetChanged;
    }

    void OnCelestialBodySelected(int bodyId)
    {
        // UIManager can coordinate responses to celestial body selection
        // For example, update multiple UI panels, play sounds, etc.
        Debug.Log($"UIManager: Celestial body {bodyId} selected");
        
        // Future: Update information panels, minimap focus, etc.
    }

    void OnCameraTargetChanged(int bodyId)
    {
        // Respond to camera target changes
        // Future: Update UI to reflect new camera target
        Debug.Log($"UIManager: Camera target changed to body {bodyId}");
    }
    #endregion

    #region Public API for Future Features
    /// <summary>
    /// Register a new UI component with the manager (for future use).
    /// </summary>
    public void RegisterUIComponent(string componentName, MonoBehaviour component)
    {
        // Future: Maintain a registry of UI components
        Debug.Log($"UI Component registered: {componentName}");
    }

    /// <summary>
    /// Show a specific UI panel (for future use).
    /// </summary>
    public void ShowPanel(string panelName)
    {
        // Future: Show specific UI panels
        UIEvents.TriggerUIPanelToggled(panelName, true);
    }

    /// <summary>
    /// Hide a specific UI panel (for future use).
    /// </summary>
    public void HidePanel(string panelName)
    {
        // Future: Hide specific UI panels
        UIEvents.TriggerUIPanelToggled(panelName, false);
    }
    #endregion

    #region Debug and Utilities
    [Header("Debug")]
    [SerializeField] private bool showDebugInfo = false;
    
    void OnGUI()
    {
        if (!showDebugInfo) return;
        
        // Debug UI information
        GUILayout.BeginArea(new Rect(10, 10, 300, 200));
        GUILayout.Label("UI Manager Debug Info");
        GUILayout.Label($"Icon Overlay: {(iconOverlayVisible ? "VISIBLE" : "HIDDEN")}");
        GUILayout.Label($"Toggle Key: {iconToggleKey}");
        
        if (iconOverlay != null)
        {
            GUILayout.Label($"Icon Count: {iconOverlay.GetActiveIconCount()}");
        }
        
        GUILayout.EndArea();
    }
    #endregion
}