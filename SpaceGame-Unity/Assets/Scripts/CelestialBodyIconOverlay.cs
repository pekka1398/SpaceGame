using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using System.Collections.Generic;
using System.Collections;

/// <summary>
/// Manages the celestial body icon overlay system.
/// Creates and updates screen-space icons that follow celestial bodies.
/// </summary>
public class CelestialBodyIconOverlay : MonoBehaviour
{
    [Header("Icon Settings")]
    [Tooltip("Default size of icons in pixels")]
    public float iconSize = 24f;
    
    [Tooltip("Default transparency of icons (0 = invisible, 1 = opaque)")]
    [Range(0f, 1f)]
    public float iconAlpha = 0.7f;
    
    [Tooltip("Custom sprite for icons (leave null for default circle)")]
    public Sprite customIconSprite;

    [Header("Behavior Settings")]
    [Tooltip("Minimum distance from screen edge before hiding icon (pixels)")]
    public float screenEdgeBuffer = 50f;
    
    [Tooltip("Smooth transition speed when toggling visibility")]
    public float fadeSpeed = 3f;

    [Header("Debug")]
    [Tooltip("Show debug information")]
    public bool showDebugInfo = false;

    #region Private Variables
    private List<CelestialBodyIcon> icons = new List<CelestialBodyIcon>();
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
        public int bodyId;
        public GameObject bodyGameObject;
        public GameObject iconGameObject;
        public Image iconImage;
        public Button iconButton;
        public RectTransform iconRect;
        public Color originalColor;
        public float currentAlpha;
        public bool isVisible;

        public CelestialBodyIcon(int id, GameObject body)
        {
            bodyId = id;
            bodyGameObject = body;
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
        
        Debug.Log($"CelestialBodyIconOverlay initialized with {icons.Count} icons");
    }

    IEnumerator WaitForSimulationInitialization()
    {
        while (SimulationManager.bodyGameObjects == null || SimulationManager.bodyGameObjects.Count == 0)
        {
            yield return new WaitForSeconds(0.1f);
        }
        
        CreateIcons();
        isInitialized = true;
        
        Debug.Log($"CelestialBodyIconOverlay initialized with {icons.Count} icons (delayed)");
    }

    void CreateIcons()
    {
        if (SimulationManager.bodyGameObjects == null) return;

        // Clear existing icons
        foreach (var icon in icons)
        {
            if (icon.iconGameObject != null)
                DestroyImmediate(icon.iconGameObject);
        }
        icons.Clear();

        // Create icon for each celestial body
        for (int i = 0; i < SimulationManager.bodyGameObjects.Count; i++)
        {
            GameObject bodyGO = SimulationManager.bodyGameObjects[i];
            if (bodyGO != null)
            {
                CreateIconForBody(i, bodyGO);
            }
        }
    }

    void CreateIconForBody(int bodyId, GameObject bodyGameObject)
    {
        // Create icon data
        CelestialBodyIcon iconData = new CelestialBodyIcon(bodyId, bodyGameObject);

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
        Color bodyColor = GetBodyColor(bodyGameObject);
        iconImage.color = new Color(bodyColor.r, bodyColor.g, bodyColor.b, iconAlpha);
        iconData.originalColor = bodyColor;
        iconData.iconImage = iconImage;

        // Setup Button for click interaction
        Button iconButton = iconGO.AddComponent<Button>();
        iconButton.targetGraphic = iconImage;
        iconButton.transition = Selectable.Transition.ColorTint; // Visual feedback on hover/click
        
        // Add click event
        int capturedBodyId = bodyId; // Capture for closure
        iconButton.onClick.AddListener(() => OnIconClicked(capturedBodyId));
        iconData.iconButton = iconButton;

        // Store reference
        iconData.iconGameObject = iconGO;
        icons.Add(iconData);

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

    Color GetBodyColor(GameObject bodyGameObject)
    {
        Renderer renderer = bodyGameObject.GetComponent<Renderer>();
        if (renderer != null && renderer.material != null)
        {
            return renderer.material.color;
        }
        return Color.white; // Default fallback
    }
    #endregion

    #region Update Methods
    void UpdateIconPositions()
    {
        foreach (var icon in icons)
        {
            if (icon.bodyGameObject == null || icon.iconRect == null) continue;

            // Convert world position to screen position
            Vector3 worldPos = icon.bodyGameObject.transform.position;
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

        foreach (var icon in icons)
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
        // Sort icons by distance from camera (farther = lower sorting order)
        icons.Sort((a, b) => {
            if (a.bodyGameObject == null || b.bodyGameObject == null) return 0;
            
            float distA = Vector3.Distance(mainCamera.transform.position, a.bodyGameObject.transform.position);
            float distB = Vector3.Distance(mainCamera.transform.position, b.bodyGameObject.transform.position);
            
            return distB.CompareTo(distA); // Reverse order: farther objects first
        });

        // Update sibling index for proper layering
        for (int i = 0; i < icons.Count; i++)
        {
            if (icons[i].iconGameObject != null)
            {
                icons[i].iconGameObject.transform.SetSiblingIndex(i);
            }
        }
    }
    #endregion

    #region Event Handlers
    void OnIconClicked(int bodyId)
    {
        Debug.Log($"Icon clicked: Body ID {bodyId}");
        
        // Trigger global event for celestial body selection
        UIEvents.TriggerCelestialBodySelected(bodyId);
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
    /// Get the number of currently active icons.
    /// </summary>
    public int GetActiveIconCount()
    {
        int activeCount = 0;
        foreach (var icon in icons)
        {
            if (icon.isVisible) activeCount++;
        }
        return activeCount;
    }

    /// <summary>
    /// Refresh icons (useful if celestial bodies are added/removed).
    /// </summary>
    public void RefreshIcons()
    {
        CreateIcons();
    }
    #endregion

    #region Transitions
    IEnumerator FadeTransition()
    {
        float startAlpha = icons.Count > 0 ? icons[0].currentAlpha : 0f;
        float elapsedTime = 0f;
        float duration = 1f / fadeSpeed;

        while (elapsedTime < duration)
        {
            elapsedTime += Time.deltaTime;
            float progress = elapsedTime / duration;
            float currentGlobalAlpha = Mathf.Lerp(startAlpha, targetAlpha, progress);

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

            yield return null;
        }

        // Ensure final alpha is set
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

        fadeCoroutine = null;
    }
    #endregion

    #region Debug
    void OnGUI()
    {
        if (!showDebugInfo) return;

        GUILayout.BeginArea(new Rect(Screen.width - 320, 10, 300, 400));
        GUILayout.Label("Celestial Body Icons Debug");
        
        GUILayout.Label($"Total Icons: {icons.Count}");
        GUILayout.Label($"Active Icons: {GetActiveIconCount()}");
        GUILayout.Label($"Overlay Visible: {isVisible}");
        GUILayout.Label($"Target Alpha: {targetAlpha:F2}");

        GUILayout.Space(10);
        GUILayout.Label("Icon States:");
        
        foreach (var icon in icons)
        {
            if (icon.bodyGameObject != null)
            {
                string status = icon.isVisible ? "VISIBLE" : "HIDDEN";
                GUILayout.Label($"Body {icon.bodyId}: {status} (α:{icon.currentAlpha:F2})");
            }
        }
        
        GUILayout.EndArea();
    }
    #endregion
}