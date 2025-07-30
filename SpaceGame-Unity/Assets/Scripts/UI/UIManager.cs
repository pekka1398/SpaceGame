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

    [Tooltip("Reference to the maneuver planner UI component")]
    public ManeuverPlannerUI maneuverPlannerUI;

    [Tooltip("Reference to the ship status UI component")]
    public ShipStatusUI shipStatusUI;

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

    [Tooltip("Key to toggle maneuver planner UI")]
    public KeyCode maneuverPlannerToggleKey = KeyCode.V;

    [Tooltip("Key to toggle ship status UI")]
    public KeyCode shipStatusToggleKey = KeyCode.I;

    [Header("UI State")]
    [Tooltip("Current visibility state of icon overlay")]
    [SerializeField] private bool iconOverlayVisible = true;

    [Tooltip("Current visibility state of maneuver planner")]
    [SerializeField] private bool maneuverPlannerVisible = false;

    [Tooltip("Current visibility state of ship status UI")]
    [SerializeField] private bool shipStatusVisible = true;

    [Header("Selection State")]
    [Tooltip("Currently selected celestial body ID (-1 if none)")]
    [SerializeField] private int selectedBodyId = -1;

    [Tooltip("Currently selected ship ID (-1 if none)")]
    [SerializeField] private int selectedShipId = -1;

    [Header("Scene Context")]
    [Tooltip("Current scene mode for context-aware UI")]
    [SerializeField] private SceneTransitionManager.ViewMode currentSceneMode = SceneTransitionManager.ViewMode.Starmap;

    #region Singleton Pattern (Optional)
    public static UIManager Instance { get; private set; }
    #endregion

    void Awake()
    {
        // Singleton setup with persistence across scene changes
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Debug.Log("UIManager initialized and set to persist across scenes");
        }
        else
        {
            Debug.Log("UIManager already exists, destroying duplicate");
            Destroy(gameObject);
            return;
        }

        InitializeUI();
    }

    void Start()
    {
        SetupEventSubscriptions();

        // Initialize UI components
        // Set initial icon visibility
        SetIconVisibility(iconOverlayVisible);
        
        // Set initial ship status visibility
        if (shipStatusUI != null && shipStatusUI.gameObject != null)
        {
            shipStatusUI.gameObject.SetActive(shipStatusVisible);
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

        // Icon functionality now handled by Icon components on each GameObject

        // Find or create time control UI component
        if (timeControlUI == null && hudParent != null)
        {
            timeControlUI = GetComponentInChildren<TimeControlUI>();
            if (timeControlUI == null)
            {
                CreateTimeControlUI();
            }
        }

        // Find or create maneuver planner UI component
        if (maneuverPlannerUI == null && hudParent != null)
        {
            maneuverPlannerUI = GetComponentInChildren<ManeuverPlannerUI>();
            if (maneuverPlannerUI == null)
            {
                CreateManeuverPlannerUI();
            }
        }

        // Find or create ship status UI component
        if (shipStatusUI == null && hudParent != null)
        {
            shipStatusUI = GetComponentInChildren<ShipStatusUI>();
            if (shipStatusUI == null)
            {
                CreateShipStatusUI();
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

    void CreateManeuverPlannerUI()
    {
        // Create maneuver planner panel container
        GameObject maneuverPlannerGO = new GameObject("Maneuver Planner Panel");
        maneuverPlannerGO.transform.SetParent(hudParent, false);

        // Setup as a panel positioned at top-right
        RectTransform panelRect = maneuverPlannerGO.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1, 1);
        panelRect.anchorMax = new Vector2(1, 1);
        panelRect.pivot = new Vector2(1, 1);
        panelRect.anchoredPosition = new Vector2(-20, -20);
        panelRect.sizeDelta = new Vector2(400, 500);

        // Add background panel
        Image panelBg = maneuverPlannerGO.AddComponent<Image>();
        panelBg.color = new Color(0, 0, 0, 0.7f);

        // Create ship selection dropdown
        CreateDropdown(maneuverPlannerGO, "Ship Selection", new Vector2(0, 0.85f), new Vector2(1, 1f), out Dropdown shipDropdown);

        // Create maneuver time controls (absolute time)
        CreateSliderWithText(maneuverPlannerGO, "Maneuver Time", new Vector2(0, 0.7f), new Vector2(1, 0.8f), 0f, 100f, 1f, out Slider timeSlider, out Text timeText);

        // Create Delta-V Prograde controls
        CreateSliderWithText(maneuverPlannerGO, "Prograde", new Vector2(0, 0.55f), new Vector2(1, 0.65f), -0.1f, 0.1f, 0f, out Slider deltaVXSlider, out Text deltaVXText);

        // Create Delta-V Normal controls  
        CreateSliderWithText(maneuverPlannerGO, "Normal", new Vector2(0, 0.4f), new Vector2(1, 0.5f), -0.1f, 0.1f, 0f, out Slider deltaVYSlider, out Text deltaVYText);

        // Create Delta-V Radial controls
        CreateSliderWithText(maneuverPlannerGO, "Radial", new Vector2(0, 0.25f), new Vector2(1, 0.35f), -0.1f, 0.1f, 0f, out Slider deltaVZSlider, out Text deltaVZText);

        // Create total Delta-V text
        Text totalDeltaVText = CreateTextElement(maneuverPlannerGO, "Total ΔV: 0.0000 AU/day", new Vector2(0, 0.15f), new Vector2(1, 0.2f), 20);

        // Create preview status text
        Text previewStatusText = CreateTextElement(maneuverPlannerGO, "Preview: Ready", new Vector2(0, 0.08f), new Vector2(1, 0.13f), 20);

        // Create buttons
        CreateButton(maneuverPlannerGO, "Execute Maneuver", new Vector2(0, 0.01f), new Vector2(0.45f, 0.06f), out Button executeButton);
        CreateButton(maneuverPlannerGO, "Clear", new Vector2(0.55f, 0.01f), new Vector2(1f, 0.06f), out Button clearButton);

        // Setup ManeuverPlannerUI component and assign references
        maneuverPlannerUI = maneuverPlannerGO.AddComponent<ManeuverPlannerUI>();
        maneuverPlannerUI.shipSelectionDropdown = shipDropdown;
        maneuverPlannerUI.maneuverTimeSlider = timeSlider;
        maneuverPlannerUI.maneuverTimeText = timeText;
        maneuverPlannerUI.deltaVXSlider = deltaVXSlider;
        maneuverPlannerUI.deltaVXText = deltaVXText;
        maneuverPlannerUI.deltaVYSlider = deltaVYSlider;
        maneuverPlannerUI.deltaVYText = deltaVYText;
        maneuverPlannerUI.deltaVZSlider = deltaVZSlider;
        maneuverPlannerUI.deltaVZText = deltaVZText;
        maneuverPlannerUI.executeManeuverButton = executeButton;
        maneuverPlannerUI.clearManeuverButton = clearButton;
        maneuverPlannerUI.totalDeltaVText = totalDeltaVText;
        maneuverPlannerUI.previewStatusText = previewStatusText;

        // Start hidden
        maneuverPlannerGO.SetActive(maneuverPlannerVisible);

        Debug.Log("Maneuver Planner UI created automatically");
    }

    void CreateShipStatusUI()
    {
        // Create ship status panel container
        GameObject shipStatusGO = new GameObject("Ship Status Panel");
        shipStatusGO.transform.SetParent(hudParent, false);

        // Add RectTransform component first (required for UI elements)
        RectTransform panelRect = shipStatusGO.AddComponent<RectTransform>();

        // Add the ShipStatusUI component
        shipStatusUI = shipStatusGO.AddComponent<ShipStatusUI>();

        // Set up the panel layout
        panelRect.anchorMin = new Vector2(0.02f, 0.02f); // Left-bottom corner
        panelRect.anchorMax = new Vector2(0.35f, 0.5f); // Takes up left third of screen, bottom half
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        // Add background panel
        Image backgroundImage = shipStatusGO.AddComponent<Image>();
        backgroundImage.color = new Color(0.1f, 0.1f, 0.1f, 0.8f); // Semi-transparent dark background

        // Create content area with padding
        GameObject contentArea = new GameObject("Content Area");
        contentArea.transform.SetParent(shipStatusGO.transform, false);
        
        RectTransform contentRect = contentArea.AddComponent<RectTransform>();
        contentRect.anchorMin = Vector2.zero;
        contentRect.anchorMax = Vector2.one;
        contentRect.offsetMin = new Vector2(10, 10); // Padding
        contentRect.offsetMax = new Vector2(-10, -10);

        // Add vertical layout group for automatic positioning
        VerticalLayoutGroup layout = contentArea.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 5;
        layout.padding = new RectOffset(5, 5, 5, 5);
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;

        // Create UI elements
        CreateShipStatusDropdown(contentArea);
        CreateShipStatusInfoTexts(contentArea);

        // Start with visibility based on current state
        shipStatusGO.SetActive(shipStatusVisible);

        Debug.Log("Ship Status UI created automatically");
    }

    void CreateShipStatusDropdown(GameObject parent)
    {
        // Create ship selection dropdown
        Dropdown dropdown;
        CreateDropdown(parent, "Ship Selection", Vector2.zero, Vector2.zero, out dropdown);
        shipStatusUI.shipSelectionDropdown = dropdown;
    }

    void CreateShipStatusInfoTexts(GameObject parent)
    {
        // Create all the text displays for ship information
        shipStatusUI.shipNameText = CreateStatusText(parent, "Ship: Loading...");
        
        // Add separator
        CreateStatusText(parent, "─── ORBIT ───");
        
        shipStatusUI.centralBodyText = CreateStatusText(parent, "Primary: None");
        shipStatusUI.distanceToCentralBodyText = CreateStatusText(parent, "Distance: N/A");
        shipStatusUI.relativeVelocityText = CreateStatusText(parent, "Relative Speed: N/A");
    }

    Text CreateStatusText(GameObject parent, string initialText)
    {
        GameObject textGO = new GameObject($"Status Text - {initialText.Split(':')[0]}");
        textGO.transform.SetParent(parent.transform, false);

        // Add ContentSizeFitter for automatic height
        ContentSizeFitter sizeFitter = textGO.AddComponent<ContentSizeFitter>();
        sizeFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Text textComp = textGO.AddComponent<Text>();
        textComp.text = initialText;
        textComp.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textComp.fontSize = 16;
        textComp.color = Color.white;
        textComp.alignment = TextAnchor.MiddleLeft;

        return textComp;
    }

    // Helper methods for creating UI elements
    void CreateDropdown(GameObject parent, string labelText, Vector2 anchorMin, Vector2 anchorMax, out Dropdown dropdown)
    {
        // Create container
        GameObject container = new GameObject($"{labelText} Container");
        container.transform.SetParent(parent.transform, false);
        RectTransform containerRect = container.AddComponent<RectTransform>();
        containerRect.anchorMin = anchorMin;
        containerRect.anchorMax = anchorMax;
        containerRect.offsetMin = new Vector2(10, 5);
        containerRect.offsetMax = new Vector2(-10, -5);

        // Create label
        CreateTextElement(container, labelText, new Vector2(0, 0.5f), new Vector2(0.3f, 1f), 16);

        // Create dropdown
        GameObject dropdownGO = new GameObject("Dropdown");
        dropdownGO.transform.SetParent(container.transform, false);
        RectTransform dropdownRect = dropdownGO.AddComponent<RectTransform>();
        dropdownRect.anchorMin = new Vector2(0.35f, 0);
        dropdownRect.anchorMax = new Vector2(1, 1);
        dropdownRect.offsetMin = Vector2.zero;
        dropdownRect.offsetMax = Vector2.zero;

        dropdown = dropdownGO.AddComponent<Dropdown>();

        // Basic dropdown styling
        Image dropdownBg = dropdownGO.AddComponent<Image>();
        dropdownBg.color = new Color(0.2f, 0.2f, 0.2f, 1f);
        dropdown.targetGraphic = dropdownBg;

        // Create dropdown label
        GameObject labelGO = new GameObject("Label");
        labelGO.transform.SetParent(dropdownGO.transform, false);
        RectTransform labelRect = labelGO.AddComponent<RectTransform>();
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = new Vector2(10, 2);
        labelRect.offsetMax = new Vector2(-25, -2);

        Text labelComp = labelGO.AddComponent<Text>();
        labelComp.text = "Select Ship";
        labelComp.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        labelComp.fontSize = 16;
        labelComp.color = Color.white;
        dropdown.captionText = labelComp;

        // Create template (simplified)
        GameObject template = new GameObject("Template");
        template.transform.SetParent(dropdownGO.transform, false);
        template.SetActive(false);
        RectTransform templateRect = template.AddComponent<RectTransform>();
        templateRect.anchorMin = new Vector2(0, 0);
        templateRect.anchorMax = new Vector2(1, 0);
        templateRect.pivot = new Vector2(0.5f, 1);
        templateRect.anchoredPosition = new Vector2(0, 2);
        templateRect.sizeDelta = new Vector2(0, 150);

        Image templateBg = template.AddComponent<Image>();
        templateBg.color = new Color(0.1f, 0.1f, 0.1f, 0.9f);
        dropdown.template = templateRect;
    }

    void CreateSliderWithText(GameObject parent, string labelText, Vector2 anchorMin, Vector2 anchorMax,
                             float minValue, float maxValue, float defaultValue, out Slider slider, out Text valueText)
    {
        // Create container
        GameObject container = new GameObject($"{labelText} Container");
        container.transform.SetParent(parent.transform, false);
        RectTransform containerRect = container.AddComponent<RectTransform>();
        containerRect.anchorMin = anchorMin;
        containerRect.anchorMax = anchorMax;
        containerRect.offsetMin = new Vector2(10, 5);
        containerRect.offsetMax = new Vector2(-10, -5);

        // Create label
        CreateTextElement(container, labelText, new Vector2(0, 0), new Vector2(0.3f, 1f), 20);

        // Create slider
        GameObject sliderGO = new GameObject("Slider");
        sliderGO.transform.SetParent(container.transform, false);
        RectTransform sliderRect = sliderGO.AddComponent<RectTransform>();
        sliderRect.anchorMin = new Vector2(0.35f, 0.2f);
        sliderRect.anchorMax = new Vector2(0.75f, 0.8f);
        sliderRect.offsetMin = Vector2.zero;
        sliderRect.offsetMax = Vector2.zero;

        slider = sliderGO.AddComponent<Slider>();
        slider.minValue = minValue;
        slider.maxValue = maxValue;
        slider.value = defaultValue;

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

        // Create fill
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
        slider.fillRect = fillRect;

        // Create handle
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
        slider.handleRect = handleRect;

        // Create value text
        valueText = CreateTextElement(container, $"{defaultValue:F4}", new Vector2(0.8f, 0), new Vector2(1f, 1f), 20);
        valueText.alignment = TextAnchor.MiddleCenter;
    }

    Text CreateTextElement(GameObject parent, string text, Vector2 anchorMin, Vector2 anchorMax, int fontSize)
    {
        GameObject textGO = new GameObject("Text");
        textGO.transform.SetParent(parent.transform, false);
        RectTransform textRect = textGO.AddComponent<RectTransform>();
        textRect.anchorMin = anchorMin;
        textRect.anchorMax = anchorMax;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        Text textComp = textGO.AddComponent<Text>();
        textComp.text = text;
        textComp.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        textComp.fontSize = fontSize;
        textComp.color = Color.white;
        textComp.alignment = TextAnchor.MiddleLeft;

        return textComp;
    }

    void CreateButton(GameObject parent, string buttonText, Vector2 anchorMin, Vector2 anchorMax, out Button button)
    {
        GameObject buttonGO = new GameObject($"{buttonText} Button");
        buttonGO.transform.SetParent(parent.transform, false);
        RectTransform buttonRect = buttonGO.AddComponent<RectTransform>();
        buttonRect.anchorMin = anchorMin;
        buttonRect.anchorMax = anchorMax;
        buttonRect.offsetMin = new Vector2(5, 2);
        buttonRect.offsetMax = new Vector2(-5, -2);

        button = buttonGO.AddComponent<Button>();

        Image buttonImage = buttonGO.AddComponent<Image>();
        buttonImage.color = new Color(0.3f, 0.3f, 0.3f, 1f);
        button.targetGraphic = buttonImage;

        // Create button text
        GameObject buttonTextGO = new GameObject("Text");
        buttonTextGO.transform.SetParent(buttonGO.transform, false);
        RectTransform buttonTextRect = buttonTextGO.AddComponent<RectTransform>();
        buttonTextRect.anchorMin = Vector2.zero;
        buttonTextRect.anchorMax = Vector2.one;
        buttonTextRect.offsetMin = Vector2.zero;
        buttonTextRect.offsetMax = Vector2.zero;

        Text buttonTextComp = buttonTextGO.AddComponent<Text>();
        buttonTextComp.text = buttonText;
        buttonTextComp.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        buttonTextComp.fontSize = 20;
        buttonTextComp.color = Color.white;
        buttonTextComp.alignment = TextAnchor.MiddleCenter;
    }
    #endregion

    #region Input Handling
    void HandleGlobalUIInput()
    {
        // Always available inputs (work in all scenes)
        if (Input.GetKeyDown(shipStatusToggleKey))
        {
            ToggleShipStatus();
        }

        // Scene-specific inputs
        switch (currentSceneMode)
        {
            case SceneTransitionManager.ViewMode.Starmap:
                HandleStarmapInput();
                break;
            case SceneTransitionManager.ViewMode.Planetary:
                HandlePlanetaryInput();
                break;
        }
    }

    void HandleStarmapInput()
    {
        // Starmap-specific inputs
        if (Input.GetKeyDown(iconToggleKey))
        {
            ToggleIconOverlay();
        }

        if (Input.GetKeyDown(maneuverPlannerToggleKey))
        {
            ToggleManeuverPlanner();
        }
    }

    void HandlePlanetaryInput()
    {
        // Planetary-specific inputs
        // Icon overlay toggle still available but with different behavior
        if (Input.GetKeyDown(iconToggleKey))
        {
            // In planetary mode, maybe toggle surface markers instead of orbital icons
            ToggleIconOverlay();
        }

        // Maneuver planner not available in planetary mode
        // Future: Add planetary-specific inputs here
        // Example: Landing UI toggle, Surface navigation, etc.
    }
    #endregion

    #region UI Component Management
    /// <summary>
    /// Toggle the celestial body icon overlay on/off.
    /// </summary>
    public void ToggleIconOverlay()
    {
        iconOverlayVisible = !iconOverlayVisible;

        // Toggle icon visibility through component system
        SetIconVisibility(iconOverlayVisible);

        // Trigger global event for other systems that might care
        UIEvents.TriggerIconOverlayToggled(iconOverlayVisible);

        Debug.Log($"Icon overlay toggled: {(iconOverlayVisible ? "ON" : "OFF")}");
    }

    /// <summary>
    /// Toggle the maneuver planner UI on/off.
    /// Only works in Starmap mode.
    /// </summary>
    public void ToggleManeuverPlanner()
    {
        // Only allow maneuver planner in starmap mode
        if (currentSceneMode != SceneTransitionManager.ViewMode.Starmap)
        {
            Debug.Log("Maneuver planner only available in Starmap mode");
            return;
        }

        maneuverPlannerVisible = !maneuverPlannerVisible;

        // Show/hide the maneuver planner UI panel
        if (maneuverPlannerUI != null && maneuverPlannerUI.gameObject != null)
        {
            maneuverPlannerUI.gameObject.SetActive(maneuverPlannerVisible);
        }

        Debug.Log($"Maneuver planner toggled: {(maneuverPlannerVisible ? "ON" : "OFF")}");
    }

    /// <summary>
    /// Toggle the ship status UI on/off.
    /// </summary>
    public void ToggleShipStatus()
    {
        shipStatusVisible = !shipStatusVisible;

        // Show/hide the ship status UI panel
        if (shipStatusUI != null && shipStatusUI.gameObject != null)
        {
            shipStatusUI.gameObject.SetActive(shipStatusVisible);
        }

        Debug.Log($"Ship status UI toggled: {(shipStatusVisible ? "ON" : "OFF")}");
    }

    /// <summary>
    /// Set icon overlay visibility directly.
    /// </summary>
    public void SetIconOverlayVisible(bool visible)
    {
        if (iconOverlayVisible != visible)
        {
            iconOverlayVisible = visible;

            // Set icon visibility through component system
            SetIconVisibility(iconOverlayVisible);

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
        UIEvents.OnBodySelected += OnBodySelected;
        UIEvents.OnCameraTargetChanged += OnCameraTargetChanged;

        // Subscribe to scene transition events for context-aware UI
        SceneTransitionManager.OnSceneTransition += OnSceneTransition;
    }

    void CleanupEventSubscriptions()
    {
        // Unsubscribe from events to prevent memory leaks
        UIEvents.OnBodySelected -= OnBodySelected;
        UIEvents.OnCameraTargetChanged -= OnCameraTargetChanged;
        SceneTransitionManager.OnSceneTransition -= OnSceneTransition;
    }

    void OnSceneTransition(SceneTransitionManager.ViewMode newMode, int planetId)
    {
        Debug.Log($"UIManager: Scene transition to {newMode}, planet {planetId}");
        currentSceneMode = newMode;
        UpdateUIForSceneMode(newMode);
    }

    void UpdateUIForSceneMode(SceneTransitionManager.ViewMode mode)
    {
        switch (mode)
        {
            case SceneTransitionManager.ViewMode.Starmap:
                ConfigureStarmapUI();
                break;
            case SceneTransitionManager.ViewMode.Planetary:
                ConfigurePlanetaryUI();
                break;
        }
    }

    void ConfigureStarmapUI()
    {
        Debug.Log("UIManager: Configuring UI for Starmap mode");
        
        // Always visible in starmap
        if (timeControlUI != null) timeControlUI.gameObject.SetActive(true);
        if (shipStatusUI != null) shipStatusUI.gameObject.SetActive(true);
        
        // Starmap-specific UI
        if (maneuverPlannerUI != null) 
        {
            maneuverPlannerUI.gameObject.SetActive(true);
            // Restore previous visibility state if it was manually toggled
            if (!maneuverPlannerVisible)
            {
                maneuverPlannerUI.gameObject.SetActive(false);
            }
        }
        
        // Show orbital icons in starmap
        iconOverlayVisible = true;
        SetIconVisibility(iconOverlayVisible);
    }

    void ConfigurePlanetaryUI()
    {
        Debug.Log("UIManager: Configuring UI for Planetary mode");
        
        // Always visible in planetary
        if (timeControlUI != null) timeControlUI.gameObject.SetActive(true);
        if (shipStatusUI != null) shipStatusUI.gameObject.SetActive(true);
        
        // Hide starmap-specific UI
        if (maneuverPlannerUI != null) 
        {
            maneuverPlannerUI.gameObject.SetActive(false);
        }
        
        // Hide orbital icons in planetary view (focus on surface)
        iconOverlayVisible = false;
        SetIconVisibility(iconOverlayVisible);
        
        // TODO: Show planetary-specific UI elements here
        // Examples: Landing UI, Surface Navigation, Atmospheric Info
    }

    /// <summary>
    /// Set icon visibility through the component system
    /// </summary>
    private void SetIconVisibility(bool visible)
    {
        if (SimulationManager.Instance != null)
        {
            int iconCount = 0;
            foreach (var obj in SimulationManager.Instance.objMap.Values)
            {
                var iconComponent = obj.GetComponent<Icon>();
                if (iconComponent != null)
                {
                    iconComponent.SetIconVisibility(visible);
                    iconCount++;
                }
            }

            Debug.Log($"Set icon visibility: {(visible ? "ON" : "OFF")} for {iconCount} icons");
        }
    }

    void OnBodySelected(long bodyId)
    {
        // UIManager coordinates responses to body/ship selection
        // Handle both bodies and ships through the unified OnBodySelected event
        if (SimulationManager.data.HasBody(bodyId))
        {
            selectedBodyId = (int)bodyId;
            selectedShipId = -1;
            Debug.Log($"UIManager: Celestial body {bodyId} selected");
        }
        else if (SimulationManager.data.HasShip(bodyId))
        {
            selectedShipId = (int)bodyId;
            selectedBodyId = -1;
            Debug.Log($"UIManager: Ship {bodyId} selected");
        }

        // Trigger camera target change
        UIEvents.TriggerCameraTargetChanged(bodyId);

        // Future: Update information panels, minimap focus, etc.
    }

    void OnCameraTargetChanged(long targetId)
    {
        // Respond to camera target changes (both bodies and ships)
        if (SimulationManager.data.HasBody(targetId))
        {
            Debug.Log($"UIManager: Camera target changed to body {targetId}");
        }
        else if (SimulationManager.data.HasShip(targetId))
        {
            Debug.Log($"UIManager: Camera target changed to ship {targetId}");
        }

        // Future: Update UI to reflect new camera target
        // - Update target name display
        // - Highlight selected object in UI
        // - Update minimap focus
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
            UIEvents.TriggerCameraTargetChanged(selectedShipId);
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

        // Display component system icon statistics
        if (SimulationManager.Instance != null)
        {
            int totalIcons = 0;
            int bodyIcons = 0;
            int shipIcons = 0;

            foreach (var kvp in SimulationManager.Instance.objMap)
            {
                var iconComponent = kvp.Value.GetComponent<Icon>();
                if (iconComponent != null)
                {
                    totalIcons++;
                    if (SimulationManager.data.HasBody(kvp.Key))
                        bodyIcons++;
                    else if (SimulationManager.data.HasShip(kvp.Key))
                        shipIcons++;
                }
            }

            GUILayout.Label($"Total Icon Count: {totalIcons}");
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