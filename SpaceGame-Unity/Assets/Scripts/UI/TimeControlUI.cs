using UnityEngine;
using UnityEngine.UI;

public class TimeControlUI : MonoBehaviour
{
    [Header("UI References")]
    [Tooltip("Text component to display current time scale")]
    public Text timeScaleText;
    
    [Tooltip("Text component to display current global time")]
    public Text globalTimeText;
    
    [Tooltip("Slider to control time scale")]
    public Slider timeScaleSlider;

    [Header("Time Scale Settings")]
    [Tooltip("Minimum time scale value")]
    public float minTimeScale = 1f;
    
    [Tooltip("Maximum time scale value")]
    public float maxTimeScale = 100000f;
    
    [Tooltip("Use logarithmic scale for time scale slider")]
    public bool useLogScale = true;

    private SimulationManager SimulationManager;

    void Start()
    {
        InitializeReferences();
        SetupTimeScaleSlider();
        UpdateUI();
    }

    void Update()
    {
        UpdateUI();
    }

    void InitializeReferences()
    {
        // Find SimulationManager in scene
        SimulationManager = FindFirstObjectByType<SimulationManager>();
        if (SimulationManager == null)
        {
            Debug.LogError("TimeControlUI: SimulationManager not found in scene!");
            return;
        }

        // Setup slider callback
        if (timeScaleSlider != null)
        {
            timeScaleSlider.onValueChanged.AddListener(OnTimeScaleSliderChanged);
        }
    }

    void SetupTimeScaleSlider()
    {
        if (timeScaleSlider == null || SimulationManager == null) return;

        // Configure slider range
        if (useLogScale)
        {
            // Use logarithmic scale for better control over wide range
            timeScaleSlider.minValue = Mathf.Log10(minTimeScale);
            timeScaleSlider.maxValue = Mathf.Log10(maxTimeScale);
            
            // Set initial value based on current timeScale
            float currentLogValue = Mathf.Log10(SimulationManager.TimeScale);
            timeScaleSlider.value = currentLogValue;
        }
        else
        {
            // Linear scale
            timeScaleSlider.minValue = minTimeScale;
            timeScaleSlider.maxValue = maxTimeScale;
            timeScaleSlider.value = SimulationManager.TimeScale;
        }
    }

    void OnTimeScaleSliderChanged(float sliderValue)
    {
        if (SimulationManager == null) return;

        float newTimeScale;
        
        if (useLogScale)
        {
            // Convert from log scale back to linear
            newTimeScale = Mathf.Pow(10f, sliderValue);
        }
        else
        {
            newTimeScale = sliderValue;
        }

        // Apply the new time scale
        SimulationManager.TimeScale = newTimeScale;
    }

    void UpdateUI()
    {
        if (SimulationManager == null) return;

        // Update time scale display
        if (timeScaleText != null)
        {
            if (SimulationManager.TimeScale >= 1f)
            {
                timeScaleText.text = $"Time Scale: {SimulationManager.TimeScale:F1}x";
            }
            else
            {
                timeScaleText.text = $"Time Scale: {SimulationManager.TimeScale:F2}x";
            }
        }

        // Update global time display
        if (globalTimeText != null)
        {
            float timeInSeconds = (float)SimulationManager.current_gametime_by_second;
            
            // Format time display based on magnitude
            if (timeInSeconds < 60f)
            {
                globalTimeText.text = $"Time: {timeInSeconds:F1}s";
            }
            else if (timeInSeconds < 3600f)
            {
                float minutes = timeInSeconds / 60f;
                globalTimeText.text = $"Time: {minutes:F1}m";
            }
            else if (timeInSeconds < 86400f)
            {
                float hours = timeInSeconds / 3600f;
                globalTimeText.text = $"Time: {hours:F1}h";
            }
            else
            {
                float days = timeInSeconds / 86400f;
                globalTimeText.text = $"Time: {days:F1}d";
            }
        }

        // Update slider position if timeScale was changed externally
        if (timeScaleSlider != null)
        {
            float targetSliderValue;
            
            if (useLogScale)
            {
                targetSliderValue = Mathf.Log10(SimulationManager.TimeScale);
            }
            else
            {
                targetSliderValue = SimulationManager.TimeScale;
            }

            // Only update if there's a significant difference to avoid feedback loops
            if (Mathf.Abs(timeScaleSlider.value - targetSliderValue) > 0.01f)
            {
                timeScaleSlider.value = targetSliderValue;
            }
        }
    }

    public void SetTimeScale(float newTimeScale)
    {
        if (SimulationManager != null)
        {
            SimulationManager.TimeScale = Mathf.Clamp(newTimeScale, minTimeScale, maxTimeScale);
        }
    }

    public void PauseTime()
    {
        if (SimulationManager != null)
        {
            SimulationManager.TimeScale = 0f;
        }
    }

    public void ResumeTime()
    {
        if (SimulationManager != null && SimulationManager.TimeScale == 0f)
        {
            SimulationManager.TimeScale = 1f;
        }
    }

    public void ResetTimeScale()
    {
        SetTimeScale(1f);
    }
}