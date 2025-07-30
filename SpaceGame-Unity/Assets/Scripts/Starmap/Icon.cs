using UnityEngine;

public class Icon : MonoBehaviour
{
    #region Component Data
    private long id;
    private BodyData bodyData;
    private ShipData shipData;
    private bool isShip;
    #endregion

    #region IIconProvider Implementation (Real Logic from IconOverlay)
    private GameObject iconGameObject;
    private UnityEngine.UI.Image iconImage;
    private UnityEngine.UI.Button iconButton;
    private RectTransform iconRect;
    private Color originalIconColor;
    private float currentIconAlpha;
    private bool iconInitialized = false;

    public bool ShowIcon => true;
    public float IconScale => 1.0f;
    public Sprite CustomIcon => null;
    public float IconAlpha => 0.7f;
    
    private string Name => isShip ? shipData.name : bodyData.name;
    private long Id => id;

    public void init_icon(long id)
    {
        this.id = id;
        
        // Try to get body data first, then ship data
        if (SimulationManager.data.HasBody(id))
        {
            bodyData = SimulationManager.data.GetBodyData(id);
            isShip = false;
        }
        else if (SimulationManager.data.HasShip(id))
        {
            shipData = SimulationManager.data.GetShipData(id);
            isShip = true;
        }
        else
        {
            Debug.LogError($"Icon: No data found for ID {id}");
            return;
        }
        
        // Initialize with default settings
        InitializeIcon();
    }
    
    /// <summary>
    /// Initialize icon - moved from IconOverlay.CreateIconForBody()
    /// </summary>
    private void InitializeIcon()
    {
        if (iconInitialized)
        {
            return;
        }

        try
        {
            // Create UI GameObject (same logic as IconOverlay)
            iconGameObject = new GameObject($"Icon_{Name}_{Id}");
            
            // Set parent to UI canvas immediately
            if (UIManager.Instance?.hudParent != null)
            {
                iconGameObject.transform.SetParent(UIManager.Instance.hudParent, false);
            }
            else
            {
                Debug.LogWarning($"Icon {Name}: UIManager.Instance.hudParent is null, icon won't be visible");
            }

            // Setup RectTransform
            iconRect = iconGameObject.AddComponent<RectTransform>();
            float baseSize = SimulationManager.settings.defaultSize;
            iconRect.sizeDelta = new Vector2(baseSize, baseSize);
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.zero;
            iconRect.pivot = new Vector2(0.5f, 0.5f);

            // Setup Image component
            iconImage = iconGameObject.AddComponent<UnityEngine.UI.Image>();

            // Use appropriate sprite from settings
            Sprite spriteToUse;
            if (isShip && SimulationManager.settings.defaultShipSprite != null)
            {
                spriteToUse = SimulationManager.settings.defaultShipSprite;
            }
            else if (!isShip && SimulationManager.settings.defaultBodySprite != null)
            {
                spriteToUse = SimulationManager.settings.defaultBodySprite;
            }
            else
            {
                // Create default circle sprite
                spriteToUse = CreateCircleSprite();
            }

            iconImage.sprite = spriteToUse;
            iconImage.raycastTarget = true; // Essential for UI clicks

            // Get color from SimulationData
            Color objectColor = isShip ? shipData.color : bodyData.color;
            float baseAlpha = SimulationManager.settings.defaultAlpha;
            iconImage.color = new Color(objectColor.r, objectColor.g, objectColor.b, baseAlpha);
            originalIconColor = objectColor;
            currentIconAlpha = baseAlpha;

            // Setup Button for click interaction (EXACT COPY from original)
            iconButton = iconGameObject.AddComponent<UnityEngine.UI.Button>();
            iconButton.targetGraphic = iconImage; // MISSING: This was the key!
            iconButton.transition = UnityEngine.UI.Selectable.Transition.ColorTint; // MISSING: Visual feedback
            iconButton.interactable = true; // Ensure button is clickable
            iconButton.onClick.AddListener(() => OnIconClicked());

            // Start visible (UIManager will control visibility via SetIconVisibility)
            iconGameObject.SetActive(true);

            // Note: Parent Canvas will be set by UI manager

            iconInitialized = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError($"❌ Error initializing icon for {Name}: {e.Message}");
            Debug.LogError($"❌ Stack trace: {e.StackTrace}");
        }
    }

    /// <summary>
    /// Update icon position and visibility - moved from IconOverlay.UpdateIconPositions()
    /// </summary>
    public void UpdateIcon(UnityEngine.Camera camera, Canvas parentCanvas)
    {
        if (!iconInitialized || iconGameObject == null || camera == null) return;
        
        // Get the game object for this ID
        GameObject targetObj = SimulationManager.GetObjectById(id);
        if (targetObj == null) return;

        // Convert world position to screen position (EXACT COPY from original)
        Vector3 worldPos = targetObj.transform.position;
        float screenEdgeBuffer = SimulationManager.settings.screenEdgeBuffer;
        Vector3 screenPos = camera.WorldToScreenPoint(worldPos);

        // Check if object is in front of camera (EXACT COPY from original)
        if (screenPos.z <= 0)
        {
            SetIconVisibility(false);
            return;
        }

        // Convert screen position to canvas position (EXACT COPY from original)
        Vector2 canvasPos;
        bool success = RectTransformUtility.ScreenPointToLocalPointInRectangle(
            parentCanvas.transform as RectTransform,
            screenPos,
            parentCanvas.worldCamera, // Use canvas camera, not main camera
            out canvasPos);

        if (success)
        {
            // Update icon position (use localPosition like original)
            iconRect.localPosition = canvasPos;
        }

        // Show the icon (icons should be visible when positioned correctly)
        SetIconVisibility(true);

    }

    public void SetIconVisibility(bool visible)
    {
        if (iconGameObject == null) return;
        iconGameObject.SetActive(visible);
    }

    public void CleanupIcon()
    {
        if (iconGameObject != null)
        {
            UnityEngine.Object.DestroyImmediate(iconGameObject);
            iconGameObject = null;
            iconImage = null;
            iconButton = null;
            iconRect = null;
        }
        iconInitialized = false;
        Debug.Log($"🧹 Icon cleaned up for body: {Name}");
    }

    public void OnIconClicked()
    {
        Debug.Log($"🎯 {(isShip ? "Ship" : "Body")} icon clicked: {Name} (ID: {Id}) - CLICK DETECTED!");
        Debug.Log($"🔍 Icon state - Active: {iconGameObject?.activeInHierarchy}, Button: {iconButton != null}, Image: {iconImage != null}");

        // Trigger UI event for camera switching
        UIEvents.TriggerBodySelected((int)Id);

        Debug.Log($"📷 Camera switch requested for {(isShip ? "ship" : "body")}: {Name} (ID: {Id})");
    }

    public GameObject GetIconGameObject() => iconGameObject;
    public bool IsIconVisible() => iconGameObject != null && iconGameObject.activeInHierarchy;

    /// <summary>
    /// Helper methods for icon system - moved from IconOverlay
    /// </summary>
    private bool IsWithinScreenBounds(Vector3 screenPos, UnityEngine.Camera camera, float buffer)
    {
        return screenPos.x >= -buffer &&
               screenPos.x <= Screen.width + buffer &&
               screenPos.y >= -buffer &&
               screenPos.y <= Screen.height + buffer;
    }

    private Color GetObjectColor(GameObject obj)
    {
        if (obj == null) return Color.white;

        var renderer = obj.GetComponent<Renderer>();
        if (renderer != null && renderer.material != null)
        {
            if (renderer.material.HasProperty("_Color"))
                return renderer.material.color;
            if (renderer.material.HasProperty("_BaseColor"))
                return renderer.material.GetColor("_BaseColor");
        }

        return isShip ? shipData.color : bodyData.color; // Fallback to data color
    }

    private Sprite CreateCircleSprite()
    {
        // EXACT COPY from original CelestialBodyIconOverlay.CreateCircleSprite()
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

    /// <summary>
    /// Debug method to check icon status after a delay
    /// </summary>
    #endregion
}
