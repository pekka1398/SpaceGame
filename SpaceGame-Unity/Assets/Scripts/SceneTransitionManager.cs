 using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;

public class SceneTransitionManager : MonoBehaviour
{
    public static SceneTransitionManager Instance { get; private set; }

    [Header("Scene Configuration")]
    public string starmapSceneName = "Starmap";
    public string planetarySceneName = "Planetary";

    [Header("Current State")]
    public ViewMode currentViewMode = ViewMode.Starmap;
    public int currentPlanetFocus = -1;

    [Header("Transition Settings")]
    public bool enableFadeTransitions = true;
    public float fadeTransitionDuration = 0.3f;

    private Scene currentVisualScene;
    private bool isTransitioning = false;
    private Dictionary<string, Scene> sceneCache = new Dictionary<string, Scene>();

    public enum ViewMode 
    { 
        Starmap, 
        Planetary 
    }

    public delegate void SceneTransitionEvent(ViewMode newMode, int planetId);
    public static event SceneTransitionEvent OnSceneTransition;

    void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            Debug.Log("SceneTransitionManager initialized and set to persist across scenes");
        }
        else
        {
            Debug.Log("SceneTransitionManager already exists, destroying duplicate");
            Destroy(gameObject);
        }
    }

    void Start()
    {
        StartCoroutine(InitializeStartingScene());
    }

    private IEnumerator InitializeStartingScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        Debug.Log($"Bootstrap scene: {activeScene.name}");

        // If we're starting from Bootstrap, load Starmap by default
        if (activeScene.name == "Bootstrap" || activeScene.name == "SampleScene")
        {
            Debug.Log("Starting from Bootstrap scene, loading Starmap additively");
            yield return StartCoroutine(LoadStarmapSceneCoroutine());
            ConfigureStarmapView();
            currentViewMode = ViewMode.Starmap;
        }
        // If starting directly from a visual scene, use it
        else if (activeScene.name == starmapSceneName)
        {
            currentViewMode = ViewMode.Starmap;
            currentVisualScene = activeScene;
            ConfigureStarmapView();
        }
        else if (activeScene.name == planetarySceneName)
        {
            currentViewMode = ViewMode.Planetary;
            currentVisualScene = activeScene;
            ConfigurePlanetaryView(currentPlanetFocus);
        }
        else
        {
            Debug.LogWarning($"Unknown starting scene: {activeScene.name}. Loading Starmap by default.");
            yield return StartCoroutine(LoadStarmapSceneCoroutine());
            ConfigureStarmapView();
            currentViewMode = ViewMode.Starmap;
        }
    }

    private IEnumerator LoadStarmapSceneCoroutine()
    {
        Debug.Log($"Loading starmap scene: {starmapSceneName}");
        
        var loadOperation = SceneManager.LoadSceneAsync(starmapSceneName, LoadSceneMode.Additive);
        yield return loadOperation;

        currentVisualScene = SceneManager.GetSceneByName(starmapSceneName);
        Debug.Log($"Starmap scene loaded: {currentVisualScene.name}");
    }

    public async Task SwitchToStarmap()
    {
        if (currentViewMode == ViewMode.Starmap || isTransitioning)
        {
            Debug.Log("Already in starmap mode or transitioning");
            return;
        }

        Debug.Log("Switching to Starmap scene");
        isTransitioning = true;

        try
        {
            if (enableFadeTransitions && UIManager.Instance != null)
            {
                await FadeOut();
            }

            await UnloadCurrentVisualScene();
            await LoadStarmapScene();
            ConfigureStarmapView();

            currentViewMode = ViewMode.Starmap;
            OnSceneTransition?.Invoke(ViewMode.Starmap, -1);

            if (enableFadeTransitions && UIManager.Instance != null)
            {
                await FadeIn();
            }

            Debug.Log("Successfully switched to Starmap scene");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Error switching to starmap: {e.Message}");
        }
        finally
        {
            isTransitioning = false;
        }
    }

    public async Task SwitchToPlanetary(int planetId)
    {
        if (currentViewMode == ViewMode.Planetary && currentPlanetFocus == planetId && !isTransitioning)
        {
            Debug.Log($"Already in planetary mode focused on planet {planetId}");
            return;
        }

        Debug.Log($"Switching to Planetary scene with focus on planet {planetId}");
        isTransitioning = true;
        currentPlanetFocus = planetId;

        try
        {
            if (enableFadeTransitions && UIManager.Instance != null)
            {
                await FadeOut();
            }

            await UnloadCurrentVisualScene();
            await LoadPlanetaryScene();
            ConfigurePlanetaryView(planetId);

            currentViewMode = ViewMode.Planetary;
            OnSceneTransition?.Invoke(ViewMode.Planetary, planetId);

            if (enableFadeTransitions && UIManager.Instance != null)
            {
                await FadeIn();
            }

            Debug.Log($"Successfully switched to Planetary scene focused on planet {planetId}");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"Error switching to planetary: {e.Message}");
        }
        finally
        {
            isTransitioning = false;
        }
    }

    private async Task UnloadCurrentVisualScene()
    {
        if (currentVisualScene.IsValid() && currentVisualScene.isLoaded)
        {
            // Don't unload the main scene (build index 0)
            if (currentVisualScene.buildIndex == 0)
            {
                Debug.Log($"Skipping unload of main scene: {currentVisualScene.name}");
                return;
            }

            Debug.Log($"Unloading scene: {currentVisualScene.name}");
            var unloadOperation = SceneManager.UnloadSceneAsync(currentVisualScene);
            
            while (!unloadOperation.isDone)
            {
                await Task.Yield();
            }
            
            Debug.Log($"Scene {currentVisualScene.name} unloaded successfully");
        }
        else
        {
            Debug.Log("No valid scene to unload or scene already unloaded");
        }
    }

    private async Task LoadStarmapScene()
    {
        Debug.Log($"Loading starmap scene: {starmapSceneName}");
        
        var loadOperation = SceneManager.LoadSceneAsync(starmapSceneName, LoadSceneMode.Additive);
        
        while (!loadOperation.isDone)
        {
            await Task.Yield();
        }

        currentVisualScene = SceneManager.GetSceneByName(starmapSceneName);
        Debug.Log($"Starmap scene loaded: {currentVisualScene.name}");
    }

    private async Task LoadPlanetaryScene()
    {
        Debug.Log($"Loading planetary scene: {planetarySceneName}");
        
        var loadOperation = SceneManager.LoadSceneAsync(planetarySceneName, LoadSceneMode.Additive);
        
        while (!loadOperation.isDone)
        {
            await Task.Yield();
        }

        currentVisualScene = SceneManager.GetSceneByName(planetarySceneName);
        Debug.Log($"Planetary scene loaded: {currentVisualScene.name}");
    }

    private void ConfigureStarmapView()
    {
        Debug.Log("Configuring starmap view");

        var cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null)
        {
            Debug.Log("Configuring camera for starmap mode");
        }

        SetTrailRenderingMode(true);

        if (UIManager.Instance != null)
        {
            Debug.Log("Showing starmap UI");
        }

        ConfigureInputForMode(ViewMode.Starmap);
    }

    private void ConfigurePlanetaryView(int planetId)
    {
        Debug.Log($"Configuring planetary view for planet {planetId}");

        var cameraController = FindObjectOfType<CameraController>();
        if (cameraController != null)
        {
            Debug.Log($"Configuring camera for planetary mode, focusing on planet {planetId}");
        }

        SetTrailRenderingMode(false);

        if (UIManager.Instance != null)
        {
            Debug.Log($"Showing planetary UI for planet {planetId}");
        }

        ConfigureInputForMode(ViewMode.Planetary);
    }

    private void SetTrailRenderingMode(bool showTrails)
    {
        // Find the current visual manager and control trail visibility
        var starmapVisualManager = FindObjectOfType<StarmapVisualManager>();
        if (starmapVisualManager != null)
        {
            var objMap = starmapVisualManager.GetObjectMap();
            foreach (var kvp in objMap)
            {
                var orbit = kvp.Value.GetComponent<Orbit>();
                if (orbit != null)
                {
                    orbit.gameObject.SetActive(showTrails);
                }
            }
        }
        
        // TODO: Add similar logic for PlanetaryVisualManager when created
    }

    private void ConfigureInputForMode(ViewMode mode)
    {
        Debug.Log($"Configuring input for {mode} mode");
        
        switch (mode)
        {
            case ViewMode.Starmap:
                break;
            case ViewMode.Planetary:
                break;
        }
    }

    private async Task FadeOut()
    {
        if (UIManager.Instance == null) return;
        
        Debug.Log("Starting fade out transition");
        float elapsed = 0f;
        
        while (elapsed < fadeTransitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            await Task.Yield();
        }
        
        Debug.Log("Fade out complete");
    }

    private async Task FadeIn()
    {
        if (UIManager.Instance == null) return;
        
        Debug.Log("Starting fade in transition");
        float elapsed = 0f;
        
        while (elapsed < fadeTransitionDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            await Task.Yield();
        }
        
        Debug.Log("Fade in complete");
    }

    [System.Serializable]
    public class ViewContext
    {
        public ViewMode mode;
        public int focusPlanetId;
        public Vector3 cameraPosition;
        public Vector3 cameraRotation;
        public float timeScale;
        public double currentGameTime;
    }

    public ViewContext SaveCurrentContext()
    {
        var context = new ViewContext
        {
            mode = currentViewMode,
            focusPlanetId = currentPlanetFocus,
            timeScale = SimulationManager.TimeScale
        };

        Camera cam = FindFirstObjectByType<Camera>();
        if (cam != null)
        {
            context.cameraPosition = cam.transform.position;
            context.cameraRotation = cam.transform.eulerAngles;
        }

        if (SimulationManager.Instance != null)
        {
            context.currentGameTime = SimulationManager.Instance.current_gametime_by_sim_time;
        }

        return context;
    }

    public void RestoreContext(ViewContext context)
    {
        if (context == null) return;

        UnityEngine.Camera cam = FindFirstObjectByType<UnityEngine.Camera>();
        if (cam != null)
        {
            cam.transform.position = context.cameraPosition;
            cam.transform.eulerAngles = context.cameraRotation;
        }

        SimulationManager.TimeScale = context.timeScale;
        
        Debug.Log($"Context restored: Mode={context.mode}, Planet={context.focusPlanetId}, TimeScale={context.timeScale}");
    }

    public void QuickSwitchToStarmap()
    {
        StartCoroutine(QuickSwitchCoroutine(() => SwitchToStarmap()));
    }

    public void QuickSwitchToPlanetary(int planetId)
    {
        StartCoroutine(QuickSwitchCoroutine(() => SwitchToPlanetary(planetId)));
    }

    private IEnumerator QuickSwitchCoroutine(System.Func<Task> switchTask)
    {
        var task = switchTask();
        while (!task.IsCompleted)
        {
            yield return null;
        }
        
        if (task.Exception != null)
        {
            Debug.LogError($"Scene switch failed: {task.Exception}");
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F1))
        {
            QuickSwitchToStarmap();
        }
        else if (Input.GetKeyDown(KeyCode.F2))
        {
            QuickSwitchToPlanetary(3);
        }
    }

    public bool IsTransitioning()
    {
        return isTransitioning;
    }

    public ViewMode GetCurrentViewMode()
    {
        return currentViewMode;
    }

    public int GetCurrentPlanetFocus()
    {
        return currentPlanetFocus;
    }
}