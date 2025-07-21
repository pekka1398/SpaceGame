using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using System.Collections;

/// <summary>
/// Manages the celestial body and ship icon overlay system.
/// Creates and updates screen-space icons that follow celestial bodies and ships.
/// </summary>
public class CelestialBodyIconOverlay : MonoBehaviour
{
    public SimulationData data;
    [Header("Icon Settings")]
    [Tooltip("Default size of icons in pixels")]
    public float iconSize = 24f;

    [Tooltip("Default transparency of icons (0 = invisible, 1 = opaque)")]
    [Range(0f, 1f)]
    public float iconAlpha = 0.7f;

    [Tooltip("Custom sprite for icons (leave null for default circle)")]
    public Sprite customIconSprite;

    [Header("Ship Icon Settings")]
    [Tooltip("Custom sprite for ship icons (leave null to use same as bodies)")]
    public Sprite customShipIconSprite;

    [Header("Behavior Settings")]
    [Tooltip("Minimum distance from screen edge before hiding icon (pixels)")]
    public float screenEdgeBuffer = 50f;

    [Tooltip("Smooth transition speed when toggling visibility")]
    public float fadeSpeed = 3f;

    [Header("Debug")]
    [Tooltip("Show debug information")]
    public bool showDebugInfo = false;

    #region Private Variables
    private List<CelestialBodyIcon> icons = new List<CelestialBodyIcon>(); // Body icons
    private List<CelestialBodyIcon> shipIcons = new List<CelestialBodyIcon>(); // Ship icons
    private Camera mainCamera;
    private Canvas parentCanvas;
    private bool isVisible = true;
    private bool isInitialized = false;

    // Fade transition
    private Coroutine fadeCoroutine;
    private float targetAlpha = 1f;
    #endregion

    #region Icon Data Structure
    [System.Serializable]
    private class CelestialBodyIcon
    {
        public int objectId;
        public GameObject targetGameObject;
        public GameObject iconGameObject;
        public Image iconImage;
        public Button iconButton;
        public RectTransform iconRect;
        public Color originalColor;
        public float currentAlpha;
        public bool isVisible;
        public bool isShip; // NEW: Track if this is a ship icon

        public CelestialBodyIcon(int id, GameObject targetObject, bool isShip = false)
        {
            objectId = id;
            targetGameObject = targetObject;
            this.isShip = isShip;
            currentAlpha = 0f;
            isVisible = false;
        }
    }
    #endregion

    void Start()
    {
        EnsureEventSystem();
        Initialize();
    }

    void Update()
    {
        if (!isInitialized || !gameObject.activeInHierarchy) return;

        UpdateIconPositions();
        UpdateIconVisibility();
        UpdateIconLayering();
    }

    #region Initialization
    void EnsureEventSystem()
    {
        EventSystem eventSystem = FindObjectOfType<EventSystem>();
        if (eventSystem == null)
        {
            GameObject eventSystemGO = new GameObject("EventSystem");
            eventSystemGO.AddComponent<EventSystem>();
            eventSystemGO.AddComponent<StandaloneInputModule>();
        }
    }

    void Initialize()
    {
        // Get main camera
        mainCamera = Camera.main;
        if (mainCamera == null)
        {
            Debug.LogError("CelestialBodyIconOverlay: Main camera not found!");
            return;
        }

        // Get or create parent canvas
        parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas == null)
        {
            Debug.LogError("CelestialBodyIconOverlay: Parent Canvas not found!");
            return;
        }

        // Ensure canvas has GraphicRaycaster for UI interactions
        if (parentCanvas.GetComponent<GraphicRaycaster>() == null)
        {
            parentCanvas.gameObject.AddComponent<GraphicRaycaster>();
        }

        // Wait for SimulationManager to initialize
        if (SimulationManager.bodyGameObjects == null)
        {
            StartCoroutine(WaitForSimulationInitialization());
            return;
        }

        CreateIcons();
        isInitialized = true;

        Debug.Log($"CelestialBodyIconOverlay initialized with {icons.Count} body icons and {shipIcons.Count} ship icons");
    }

    IEnumerator WaitForSimulationInitialization()
    {
        while (SimulationManager.bodyGameObjects == null || SimulationManager.bodyGameObjects.Count == 0)
        {
            yield return new WaitForSeconds(0.1f);
        }

        CreateIcons();
        isInitialized = true;

        Debug.Log($"CelestialBodyIconOverlay initialized with {icons.Count} body icons and {shipIcons.Count} ship icons (delayed)");
    }

    void CreateIcons()
    {
        // Clear existing body icons
        foreach (var icon in icons)
        {
            if (icon.iconGameObject != null)
                DestroyImmediate(icon.iconGameObject);
        }
        icons.Clear();

        // Clear existing ship icons
        foreach (var icon in shipIcons)
        {
            if (icon.iconGameObject != null)
                DestroyImmediate(icon.iconGameObject);
        }
        shipIcons.Clear();

        // Create icons for celestial bodies
        if (SimulationManager.bodyGameObjects != null)
        {
            for (int i = 0; i < SimulationManager.bodyGameObjects.Count; i++)
            {
                GameObject bodyGO = SimulationManager.bodyGameObjects[i];
                if (bodyGO != null)
                {
                    CreateIconForBody(i, bodyGO);
                }
            }
        }

        // Create icons for ships
        if (SimulationManager.shipGameObjects != null)
        {
            for (int i = 0; i < SimulationManager.shipGameObjects.Count; i++)
            {
                GameObject shipGO = SimulationManager.shipGameObjects[i];
                if (shipGO != null)
                {
                    CreateIconForShip(i, shipGO);
                }
            }
        }
    }

    void CreateIconForBody(int bodyId, GameObject bodyGameObject)
    {
        // Create icon data
        CelestialBodyIcon iconData = new CelestialBodyIcon(bodyId, bodyGameObject, false);

        // Create UI GameObject
        GameObject iconGO = new GameObject($"Icon_Body_{bodyId}");
        iconGO.transform.SetParent(this.transform, false);

        // Setup RectTransform
        RectTransform iconRect = iconGO.AddComponent<RectTransform>();
        iconRect.sizeDelta = new Vector2(iconSize, iconSize);
        iconData.iconRect = iconRect;

        // Setup Image component
        Image iconImage = iconGO.AddComponent<Image>();

        // Use custom sprite or create default circle
        if (customIconSprite != null)
        {
            iconImage.sprite = customIconSprite;
        }
        else
        {
            // Create default circle sprite
            iconImage.sprite = CreateCircleSprite();
        }

        // Get color from body's renderer
        Color bodyColor = GetObjectColor(bodyGameObject);
        iconImage.color = new Color(bodyColor.r, bodyColor.g, bodyColor.b, iconAlpha);
        iconData.originalColor = bodyColor;
        iconData.iconImage = iconImage;

        // Setup Button for click interaction
        Button iconButton = iconGO.AddComponent<Button>();
        iconButton.targetGraphic = iconImage;
        iconButton.transition = Selectable.Transition.ColorTint; // Visual feedback on hover/click

        // Add click event
        int capturedBodyId = bodyId; // Capture for closure
        iconButton.onClick.AddListener(() => OnBodyIconClicked(capturedBodyId));
        iconData.iconButton = iconButton;

        // Store reference
        iconData.iconGameObject = iconGO;
        icons.Add(iconData);

        // Initially hidden
        iconGO.SetActive(false);
    }

    void CreateIconForShip(int shipId, GameObject shipGameObject)
    {
        // Create icon data
        CelestialBodyIcon iconData = new CelestialBodyIcon(shipId, shipGameObject, true);

        // Create UI GameObject
        GameObject iconGO = new GameObject($"Icon_Ship_{shipId}");
        iconGO.transform.SetParent(this.transform, false);

        // Setup RectTransform
        RectTransform iconRect = iconGO.AddComponent<RectTransform>();
        iconRect.sizeDelta = new Vector2(iconSize, iconSize);
        iconData.iconRect = iconRect;

        // Setup Image component
        Image iconImage = iconGO.AddComponent<Image>();

        // Use custom ship sprite, fallback to body sprite, or create default circle
        if (customShipIconSprite != null)
        {
            iconImage.sprite = customShipIconSprite;
        }
        else if (customIconSprite != null)
        {
            iconImage.sprite = customIconSprite;
        }
        else
        {
            // Create default circle sprite
            iconImage.sprite = CreateCircleSprite();
        }

        // Get color from ship's renderer
        Color shipColor = GetObjectColor(shipGameObject);
        iconImage.color = new Color(shipColor.r, shipColor.g, shipColor.b, iconAlpha);
        iconData.originalColor = shipColor;
        iconData.iconImage = iconImage;

        // Setup Button for click interaction
        Button iconButton = iconGO.AddComponent<Button>();
        iconButton.targetGraphic = iconImage;
        iconButton.transition = Selectable.Transition.ColorTint; // Visual feedback on hover/click

        // Add click event
        int capturedShipId = shipId; // Capture for closure
        iconButton.onClick.AddListener(() => OnShipIconClicked(capturedShipId));
        iconData.iconButton = iconButton;

        // Store reference
        iconData.iconGameObject = iconGO;
        shipIcons.Add(iconData);

        // Initially hidden
        iconGO.SetActive(false);
    }

    Sprite CreateCircleSprite()
    {
        // Create a simple circle texture
        int textureSize = 64;
        Texture2D texture = new Texture2D(textureSize, textureSize, TextureFormat.RGBA32, false);

        Vector2 center = new Vector2(textureSize * 0.5f, textureSize * 0.5f);
        float radius = textureSize * 0.4f;

        for (int x = 0; x < textureSize; x++)
        {
            for (int y = 0; y < textureSize; y++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), center);
                float alpha = distance <= radius ? 1f : 0f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, textureSize, textureSize), new Vector2(0.5f, 0.5f));
    }

        Color GetObjectColor(GameObject targetGameObject)
    {
        Renderer renderer = targetGameObject.GetComponent<Renderer>();
        if (renderer != null && renderer.material != null)
        {
            // ???
            return renderer.material.color;
        }
        return Color.white; // Default fallback
    }
    #endregion

    #region Update Methods
    void UpdateIconPositions()
    {
        // Update body icon positions
        UpdateIconPositionsForList(icons);

        // Update ship icon positions
        UpdateIconPositionsForList(shipIcons);
    }

    void UpdateIconPositionsForList(List<CelestialBodyIcon> iconList)
    {
        foreach (var icon in iconList)
        {
            if (icon.targetGameObject == null || icon.iconRect == null) continue;

            // Convert world position to screen position
            Vector3 worldPos = icon.targetGameObject.transform.position;
            Vector3 screenPos = mainCamera.WorldToScreenPoint(worldPos);

            // Check if object is in front of camera
            bool isInFrontOfCamera = screenPos.z > 0;

            // Check if position is within screen bounds (with buffer)
            bool isWithinScreen = screenPos.x >= -screenEdgeBuffer &&
                                 screenPos.x <= Screen.width + screenEdgeBuffer &&
                                 screenPos.y >= -screenEdgeBuffer &&
                                 screenPos.y <= Screen.height + screenEdgeBuffer;

            bool shouldBeVisible = isInFrontOfCamera && isWithinScreen && isVisible;

            // Update icon visibility
            if (shouldBeVisible != icon.isVisible)
            {
                icon.isVisible = shouldBeVisible;
                icon.iconGameObject.SetActive(shouldBeVisible);
            }

            // Update position if visible
            if (shouldBeVisible)
            {
                // Convert screen coordinates to canvas coordinates
                Vector2 canvasPos;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    parentCanvas.transform as RectTransform,
                    screenPos,
                    parentCanvas.worldCamera,
                    out canvasPos
                );

                icon.iconRect.localPosition = canvasPos;
            }
        }
    }

    void UpdateIconVisibility()
    {
        // Handle global visibility changes
        if (fadeCoroutine != null) return; // Don't interfere with fade transition

        // Update body icon visibility
        UpdateIconVisibilityForList(icons);

        // Update ship icon visibility
        UpdateIconVisibilityForList(shipIcons);
    }

    void UpdateIconVisibilityForList(List<CelestialBodyIcon> iconList)
    {
        foreach (var icon in iconList)
        {
            if (icon.iconImage == null) continue;

            float desiredAlpha = isVisible ? iconAlpha : 0f;
            if (Mathf.Abs(icon.currentAlpha - desiredAlpha) > 0.01f)
            {
                icon.currentAlpha = Mathf.Lerp(icon.currentAlpha, desiredAlpha, Time.deltaTime * fadeSpeed);

                Color currentColor = icon.iconImage.color;
                currentColor.a = icon.currentAlpha;
                icon.iconImage.color = currentColor;
            }
        }
    }

    void UpdateIconLayering()
    {
        // Combine both lists for unified layering
        List<CelestialBodyIcon> allIcons = new List<CelestialBodyIcon>();
        allIcons.AddRange(icons);
        allIcons.AddRange(shipIcons);

        // Sort icons by distance from camera (farther = lower sorting order)
        allIcons.Sort((a, b) =>
        {
            if (a.targetGameObject == null || b.targetGameObject == null) return 0;

            float distA = Vector3.Distance(mainCamera.transform.position, a.targetGameObject.transform.position);
            float distB = Vector3.Distance(mainCamera.transform.position, b.targetGameObject.transform.position);

            return distB.CompareTo(distA); // Reverse order: farther objects first
        });

        // Update sibling index for proper layering
        for (int i = 0; i < allIcons.Count; i++)
        {
            if (allIcons[i].iconGameObject != null)
            {
                allIcons[i].iconGameObject.transform.SetSiblingIndex(i);
            }
        }
    }
    #endregion

    #region Event Handlers
    void OnBodyIconClicked(int bodyId)
    {
        Debug.Log($"Body icon clicked: Body ID {bodyId}");

        // Trigger global event for celestial body selection
        UIEvents.TriggerCelestialBodySelected(bodyId);
    }

    void OnShipIconClicked(int shipId)
    {
        Debug.Log($"Ship icon clicked: Ship ID {shipId}");

        // Trigger global event for ship selection
        UIEvents.TriggerShipSelected(shipId);
    }
    #endregion

    #region Public API
    /// <summary>
    /// Set the visibility of the entire icon overlay.
    /// </summary>
    public void SetVisible(bool visible)
    {
        if (isVisible == visible) return;

        isVisible = visible;
        targetAlpha = visible ? iconAlpha : 0f;

        // Start smooth fade transition
        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
        }
        fadeCoroutine = StartCoroutine(FadeTransition());
    }

    /// <summary>
    /// Get the number of currently active body icons.
    /// </summary>
    public int GetActiveBodyIconCount()
    {
        int activeCount = 0;
        foreach (var icon in icons)
        {
            if (icon.isVisible) activeCount++;
        }
        return activeCount;
    }

    /// <summary>
    /// Get the number of currently active ship icons.
    /// </summary>
    public int GetActiveShipIconCount()
    {
        int activeCount = 0;
        foreach (var icon in shipIcons)
        {
            if (icon.isVisible) activeCount++;
        }
        return activeCount;
    }

    /// <summary>
    /// Get the total number of currently active icons (bodies + ships).
    /// </summary>
    public int GetActiveIconCount()
    {
        return GetActiveBodyIconCount() + GetActiveShipIconCount();
    }

    /// <summary>
    /// Refresh icons (useful if celestial bodies or ships are added/removed).
    /// </summary>
    public void RefreshIcons()
    {
        CreateIcons();
    }
    #endregion

    #region Transitions
    IEnumerator FadeTransition()
    {
        // Get initial alpha from first available icon
        float startAlpha = 0f;
        if (icons.Count > 0)
            startAlpha = icons[0].currentAlpha;
        else if (shipIcons.Count > 0)
            startAlpha = shipIcons[0].currentAlpha;

        float elapsedTime = 0f;
        float duration = 1f / fadeSpeed;

        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;
            float progress = elapsedTime / duration;
            float currentGlobalAlpha = Mathf.Lerp(startAlpha, targetAlpha, progress);

            // Update body icons
            foreach (var icon in icons)
            {
                if (icon.iconImage != null)
                {
                    icon.currentAlpha = currentGlobalAlpha;
                    Color color = icon.iconImage.color;
                    color.a = currentGlobalAlpha;
                    icon.iconImage.color = color;
                }
            }

            // Update ship icons
            foreach (var icon in shipIcons)
            {
                if (icon.iconImage != null)
                {
                    icon.currentAlpha = currentGlobalAlpha;
                    Color color = icon.iconImage.color;
                    color.a = currentGlobalAlpha;
                    icon.iconImage.color = color;
                }
            }

            yield return null;
        }

        // Ensure final alpha is set for body icons
        foreach (var icon in icons)
        {
            if (icon.iconImage != null)
            {
                icon.currentAlpha = targetAlpha;
                Color color = icon.iconImage.color;
                color.a = targetAlpha;
                icon.iconImage.color = color;
            }
        }

        // Ensure final alpha is set for ship icons
        foreach (var icon in shipIcons)
        {
            if (icon.iconImage != null)
            {
                icon.currentAlpha = targetAlpha;
                Color color = icon.iconImage.color;
                color.a = targetAlpha;
                icon.iconImage.color = color;
            }
        }

        fadeCoroutine = null;
    }
    #endregion

    #region Debug
    void OnGUI()
    {
        if (!showDebugInfo) return;

        GUILayout.BeginArea(new Rect(Screen.width - 320, 10, 300, 500));
        GUILayout.Label("Celestial Body & Ship Icons Debug");

        GUILayout.Label($"Total Body Icons: {icons.Count}");
        GUILayout.Label($"Total Ship Icons: {shipIcons.Count}");
        GUILayout.Label($"Active Body Icons: {GetActiveBodyIconCount()}");
        GUILayout.Label($"Active Ship Icons: {GetActiveShipIconCount()}");
        GUILayout.Label($"Overlay Visible: {isVisible}");
        GUILayout.Label($"Target Alpha: {targetAlpha:F2}");

        GUILayout.Space(10);
        GUILayout.Label("Body Icon States:");

        foreach (var icon in icons)
        {
            if (icon.targetGameObject != null)
            {
                string status = icon.isVisible ? "VISIBLE" : "HIDDEN";
                GUILayout.Label($"Body {icon.objectId}: {status} (α:{icon.currentAlpha:F2})");
            }
        }

        GUILayout.Space(5);
        GUILayout.Label("Ship Icon States:");

        foreach (var icon in shipIcons)
        {
            if (icon.targetGameObject != null)
            {
                string status = icon.isVisible ? "VISIBLE" : "HIDDEN";
                GUILayout.Label($"Ship {icon.objectId}: {status} (α:{icon.currentAlpha:F2})");
            }
        }

        GUILayout.EndArea();
    }
    #endregion
}