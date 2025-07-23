using UnityEngine;
using UnityEngine.UI;
using System.Linq;

/// <summary>
/// Central UI coordinator that manages all UI components and global UI input.
/// This is the main entry point for the UI system.
/// Supports both celestial bodies and ships.
/// </summary>
public class UIManager : MonoBehaviour
{
    [Header("UI Components")]

    [Tooltip("Reference to the time control UI component")]
    public TimeControlUI timeControlUI;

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

    [Header("Selection State")]
    [Tooltip("Currently selected celestial body ID (-1 if none)")]
    [SerializeField] private int selectedBodyId = -1;

    [Tooltip("Currently selected ship ID (-1 if none)")]
    [SerializeField] private int selectedShipId = -1;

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
        // Defer initial icon visibility setting to avoid race condition with SimulationManager
        StartCoroutine(SetInitialIconVisibilityWhenReady());
    }

    private System.Collections.IEnumerator SetInitialIconVisibilityWhenReady()
    {
        // Wait until SimulationObjectRegistry is initialized
        while (!SimulationObjectRegistry.IsInitialized)
        {
            yield return null; // Wait one frame
        }
        
        // Now safely set initial icon visibility
        SetWrapperIconVisibility(iconOverlayVisible);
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

        // Icon functionality now handled by SimulationObjectWrappers system
        // No need to create separate icon overlay component

        // Find or create time control UI component
        if (timeControlUI == null && hudParent != null)
        {
            timeControlUI = GetComponentInChildren<TimeControlUI>();
            if (timeControlUI == null)
            {
                CreateTimeControlUI();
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

        // Ensure EventSystem exists for UI interactions
        if (UnityEngine.EventSystems.EventSystem.current == null)
        {
            GameObject eventSystemGO = new GameObject("EventSystem");
            eventSystemGO.AddComponent<UnityEngine.EventSystems.EventSystem>();
            eventSystemGO.AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
            Debug.Log("EventSystem created for UI interactions");
        }

        Debug.Log("Main UI Canvas created automatically");
    }

    void CreateTimeControlUI()
    {
        // Create time control panel container
        GameObject timeControlGO = new GameObject("Time Control Panel");
        timeControlGO.transform.SetParent(hudParent, false);

        // Setup as a panel positioned at top-left
        RectTransform panelRect = timeControlGO.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0, 1);
        panelRect.anchorMax = new Vector2(0, 1);
        panelRect.pivot = new Vector2(0, 1);
        panelRect.anchoredPosition = new Vector2(20, -20);
        panelRect.sizeDelta = new Vector2(400, 150);

        // Add background panel
        Image panelBg = timeControlGO.AddComponent<Image>();
        panelBg.color = new Color(0, 0, 0, 0.6f);

        // Create time scale text
        GameObject timeScaleTextGO = new GameObject("TimeScale Text");
        timeScaleTextGO.transform.SetParent(timeControlGO.transform, false);
        RectTransform timeScaleTextRect = timeScaleTextGO.AddComponent<RectTransform>();
        timeScaleTextRect.anchorMin = new Vector2(0, 0.6f);
        timeScaleTextRect.anchorMax = new Vector2(1, 1);
        timeScaleTextRect.offsetMin = new Vector2(10, 5);
        timeScaleTextRect.offsetMax = new Vector2(-10, -5);

        Text timeScaleText = timeScaleTextGO.AddComponent<Text>();
        timeScaleText.text = "Time Scale: 1.0x";
        timeScaleText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        timeScaleText.fontSize = 30;
        timeScaleText.color = Color.white;

        // Create global time text
        GameObject globalTimeTextGO = new GameObject("GlobalTime Text");
        globalTimeTextGO.transform.SetParent(timeControlGO.transform, false);
        RectTransform globalTimeTextRect = globalTimeTextGO.AddComponent<RectTransform>();
        globalTimeTextRect.anchorMin = new Vector2(0, 0.2f);
        globalTimeTextRect.anchorMax = new Vector2(1, 0.6f);
        globalTimeTextRect.offsetMin = new Vector2(10, 5);
        globalTimeTextRect.offsetMax = new Vector2(-10, -5);

        Text globalTimeText = globalTimeTextGO.AddComponent<Text>();
        globalTimeText.text = "Time: 0.0s";
        globalTimeText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        globalTimeText.fontSize = 30;
        globalTimeText.color = Color.white;

        // Create time scale slider
        GameObject sliderGO = new GameObject("TimeScale Slider");
        sliderGO.transform.SetParent(timeControlGO.transform, false);
        RectTransform sliderRect = sliderGO.AddComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0, 0);
        sliderRect.anchorMax = new Vector2(1, 0.2f);
        sliderRect.offsetMin = new Vector2(10, 5);
        sliderRect.offsetMax = new Vector2(-10, -5);

        Slider timeScaleSlider = sliderGO.AddComponent<Slider>();
        timeScaleSlider.minValue = 0f;  // log10(1)
        timeScaleSlider.maxValue = 5f;  // log10(100000)
        timeScaleSlider.value = 0f;

        // Create slider background
        GameObject sliderBg = new GameObject("Background");
        sliderBg.transform.SetParent(sliderGO.transform, false);
        RectTransform sliderBgRect = sliderBg.AddComponent<RectTransform>();
        sliderBgRect.anchorMin = Vector2.zero;
        sliderBgRect.anchorMax = Vector2.one;
        sliderBgRect.offsetMin = Vector2.zero;
        sliderBgRect.offsetMax = Vector2.zero;
        Image sliderBgImage = sliderBg.AddComponent<Image>();
        sliderBgImage.color = new Color(0.2f, 0.2f, 0.2f, 1f);
        timeScaleSlider.targetGraphic = sliderBgImage;

        // Create slider fill area
        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(sliderGO.transform, false);
        RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
        fillAreaRect.anchorMin = Vector2.zero;
        fillAreaRect.anchorMax = Vector2.one;
        fillAreaRect.offsetMin = Vector2.zero;
        fillAreaRect.offsetMax = Vector2.zero;

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fill.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero;
        fillRect.offsetMax = Vector2.zero;
        Image fillImage = fill.AddComponent<Image>();
        fillImage.color = new Color(0.3f, 0.6f, 1f, 1f);
        timeScaleSlider.fillRect = fillRect;

        // Create slider handle area
        GameObject handleArea = new GameObject("Handle Slide Area");
        handleArea.transform.SetParent(sliderGO.transform, false);
        RectTransform handleAreaRect = handleArea.AddComponent<RectTransform>();
        handleAreaRect.anchorMin = Vector2.zero;
        handleAreaRect.anchorMax = Vector2.one;
        handleAreaRect.offsetMin = new Vector2(10, 0);
        handleAreaRect.offsetMax = new Vector2(-10, 0);

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(handleArea.transform, false);
        RectTransform handleRect = handle.AddComponent<RectTransform>();
        handleRect.anchorMin = new Vector2(0.5f, 0.5f);
        handleRect.anchorMax = new Vector2(0.5f, 0.5f);
        handleRect.sizeDelta = new Vector2(20, 20);
        Image handleImage = handle.AddComponent<Image>();
        handleImage.color = Color.white;
        timeScaleSlider.handleRect = handleRect;

        // Assign references to TimeControlUI component
        timeControlUI = timeControlGO.AddComponent<TimeControlUI>();
        timeControlUI.timeScaleText = timeScaleText.GetComponent<Text>() as UnityEngine.UI.Text;
        timeControlUI.globalTimeText = globalTimeText.GetComponent<Text>() as UnityEngine.UI.Text;
        timeControlUI.timeScaleSlider = timeScaleSlider;

        Debug.Log("Time Control UI created automatically");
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

        // Toggle icon visibility through wrapper system
        SetWrapperIconVisibility(iconOverlayVisible);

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

            // Set icon visibility through wrapper system
            SetWrapperIconVisibility(iconOverlayVisible);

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
        UIEvents.OnShipSelected += OnShipSelected;
        UIEvents.OnCameraTargetChanged += OnCameraTargetChanged;
        UIEvents.OnCameraTargetChangedToShip += OnCameraTargetChangedToShip;

        // Future: Subscribe to more events as needed
    }

    void CleanupEventSubscriptions()
    {
        // Unsubscribe from events to prevent memory leaks
        UIEvents.OnCelestialBodySelected -= OnCelestialBodySelected;
        UIEvents.OnShipSelected -= OnShipSelected;
        UIEvents.OnCameraTargetChanged -= OnCameraTargetChanged;
        UIEvents.OnCameraTargetChangedToShip -= OnCameraTargetChangedToShip;
    }

    /// <summary>
    /// Set icon visibility through the wrapper system instead of CelestialBodyIconOverlay
    /// </summary>
    private void SetWrapperIconVisibility(bool visible)
    {
        if (SimulationObjectRegistry.IsInitialized)
        {
            var iconProviders = SimulationObjectRegistry.GetIconProviders();
            foreach (var iconProvider in iconProviders)
            {
                iconProvider.SetIconVisibility(visible);
            }
            
            Debug.Log($"Set wrapper icon visibility: {(visible ? "ON" : "OFF")} for {iconProviders.Count()} icons");
        }
        // Note: No warning needed here since SetInitialIconVisibilityWhenReady() handles the timing properly
    }

    void OnCelestialBodySelected(int bodyId)
    {
        // UIManager coordinates responses to celestial body selection
        selectedBodyId = bodyId;
        selectedShipId = -1; // Clear ship selection when body is selected

        Debug.Log($"UIManager: Celestial body {bodyId} selected");

        // Trigger camera target change for celestial body
        UIEvents.TriggerCameraTargetChanged(bodyId);

        // Future: Update information panels, minimap focus, etc.
    }

    void OnShipSelected(int shipId)
    {
        // UIManager coordinates responses to ship selection
        selectedShipId = shipId;
        selectedBodyId = -1; // Clear body selection when ship is selected

        Debug.Log($"UIManager: Ship {shipId} selected");

        // Trigger camera target change for ship
        UIEvents.TriggerCameraTargetChangedToShip(shipId);

        // Future: Update ship information panels, trajectory display, etc.
    }

    void OnCameraTargetChanged(int bodyId)
    {
        // Respond to camera target changes to celestial bodies
        Debug.Log($"UIManager: Camera target changed to body {bodyId}");

        // Future: Update UI to reflect new camera target
        // - Update target name display
        // - Highlight selected body in UI
        // - Update minimap focus
    }

    void OnCameraTargetChangedToShip(int shipId)
    {
        // Respond to camera target changes to ships
        Debug.Log($"UIManager: Camera target changed to ship {shipId}");

        // Future: Update UI to reflect new ship camera target
        // - Update target name display
        // - Show ship information panel
        // - Update trajectory visualization
    }
    #endregion

    #region Selection Management
    /// <summary>
    /// Get the currently selected celestial body ID.
    /// </summary>
    public int GetSelectedBodyId()
    {
        return selectedBodyId;
    }

    /// <summary>
    /// Get the currently selected ship ID.
    /// </summary>
    public int GetSelectedShipId()
    {
        return selectedShipId;
    }

    /// <summary>
    /// Check if a celestial body is currently selected.
    /// </summary>
    public bool HasSelectedBody()
    {
        return selectedBodyId >= 0;
    }

    /// <summary>
    /// Check if a ship is currently selected.
    /// </summary>
    public bool HasSelectedShip()
    {
        return selectedShipId >= 0;
    }

    /// <summary>
    /// Clear all selections.
    /// </summary>
    public void ClearSelection()
    {
        selectedBodyId = -1;
        selectedShipId = -1;
        Debug.Log("UIManager: All selections cleared");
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

    /// <summary>
    /// Focus camera on selected body (for future camera system integration).
    /// </summary>
    public void FocusCameraOnSelectedBody()
    {
        if (HasSelectedBody())
        {
            UIEvents.TriggerCameraTargetChanged(selectedBodyId);
        }
    }

    /// <summary>
    /// Focus camera on selected ship (for future camera system integration).
    /// </summary>
    public void FocusCameraOnSelectedShip()
    {
        if (HasSelectedShip())
        {
            UIEvents.TriggerCameraTargetChangedToShip(selectedShipId);
        }
    }
    #endregion

    #region Debug and Utilities
    [Header("Debug")]
    [SerializeField] private bool showDebugInfo = false;

    void OnGUI()
    {
        if (!showDebugInfo) return;

        // Debug UI information
        GUILayout.BeginArea(new Rect(10, 10, 350, 300));
        GUILayout.Label("UI Manager Debug Info");
        GUILayout.Label($"Icon Overlay: {(iconOverlayVisible ? "VISIBLE" : "HIDDEN")}");
        GUILayout.Label($"Toggle Key: {iconToggleKey}");

        // Display wrapper system icon statistics
        if (SimulationObjectRegistry.IsInitialized)
        {
            var iconProviders = SimulationObjectRegistry.GetIconProviders().ToList();
            var bodyIcons = iconProviders.Where(p => !p.IsShip).Count();
            var shipIcons = iconProviders.Where(p => p.IsShip).Count();
            GUILayout.Label($"Total Icon Count: {iconProviders.Count}");
            GUILayout.Label($"Body Icons: {bodyIcons}");
            GUILayout.Label($"Ship Icons: {shipIcons}");
        }

        GUILayout.Space(10);
        GUILayout.Label("Selection State:");
        GUILayout.Label($"Selected Body: {(HasSelectedBody() ? selectedBodyId.ToString() : "None")}");
        GUILayout.Label($"Selected Ship: {(HasSelectedShip() ? selectedShipId.ToString() : "None")}");

        GUILayout.Space(10);
        if (GUILayout.Button("Clear Selections"))
        {
            ClearSelection();
        }

        GUILayout.EndArea();
    }
    #endregion
}