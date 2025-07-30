using UnityEngine;
using System.Collections.Generic;

public class StarmapVisualManager : MonoBehaviour
{
    public static StarmapVisualManager Instance { get; private set; }

    [Header("Visual Components")]
    public PlanetGenerator planetGenerator;
    
    [Header("Debug Info")]
    public int totalBodies = 0;
    public int totalShips = 0;

    private Dictionary<long, GameObject> objMap = new Dictionary<long, GameObject>();
    private bool isInitialized = false;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        InitializeVisualObjects();
        SubscribeToSimulationEvents();
    }

    void OnDestroy()
    {
        UnsubscribeFromSimulationEvents();
        if (Instance == this)
        {
            Instance = null;
        }
        Debug.Log("StarmapVisualManager destroyed - all visual objects cleaned up");
    }

    private void InitializeVisualObjects()
    {
        if (SimulationManager.Instance == null)
        {
            Debug.LogError("SimulationManager not found! Make sure it exists in the Bootstrap scene.");
            return;
        }

        var data = SimulationManager.data;
        var settings = SimulationManager.settings;

        if (data == null || settings == null)
        {
            Debug.LogError("SimulationData or SimulationSettings not available");
            return;
        }

        Debug.Log($"Creating visual objects for {data.bodies.Count} bodies and {data.ships.Count} ships");

        CreateCelestialBodies(data, settings);
        CreateShips(data, settings);
        InitializeComponents();

        totalBodies = data.bodies.Count;
        totalShips = data.ships.Count;
        isInitialized = true;

        Debug.Log($"StarmapVisualManager initialized with {objMap.Count} visual objects");
    }

    private void CreateCelestialBodies(SimulationData data, SimulationSettings settings)
    {
        if (planetGenerator == null)
        {
            planetGenerator = FindObjectOfType<PlanetGenerator>();
        }

        int bodyIndex = 0;
        foreach (var bodyData in data.bodies)
        {
            long bodyId = bodyData.id;
            if (!objMap.ContainsKey(bodyId))
            {
                GameObject bodyObject;
                if (planetGenerator != null)
                {
                    bodyObject = planetGenerator.CreatePlanet(bodyData, bodyIndex, settings.worldScale, settings.visualRadiusScale);
                }
                else
                {
                    Debug.LogWarning("No PlanetGenerator found, using primitive sphere for body.");
                    bodyObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    var renderer = bodyObject.GetComponent<Renderer>();
                    if (renderer != null)
                    {
                        renderer.material.color = bodyData.color;
                    }
                }

                bodyObject.AddComponent<Motion>();
                bodyObject.AddComponent<Icon>();
                bodyObject.AddComponent<Orbit>();
                
                // Parent to this StarmapVisualManager, NOT SimulationManager
                bodyObject.transform.SetParent(this.transform);
                bodyObject.name = $"{bodyData.name} (ID: {bodyId})";

                objMap[bodyId] = bodyObject;
                Debug.Log($"Created visual object for body: {bodyData.name}");
            }
            bodyIndex++;
        }
    }

    private void CreateShips(SimulationData data, SimulationSettings settings)
    {
        foreach (var shipData in data.ships)
        {
            long shipId = shipData.id;
            if (!objMap.ContainsKey(shipId))
            {
                GameObject shipObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                shipObject.AddComponent<Motion>();
                shipObject.AddComponent<Icon>();
                shipObject.AddComponent<Orbit>();
                
                // Parent to this StarmapVisualManager
                shipObject.transform.SetParent(this.transform);
                shipObject.name = $"{shipData.name} (ID: {shipId})";

                objMap[shipId] = shipObject;
                Debug.Log($"Created visual object for ship: {shipData.name}");
            }
        }
    }

    private void InitializeComponents()
    {
        var settings = SimulationManager.settings;
        double currentTime = SimulationManager.GetCurrentSimTime();
        System.IntPtr simPtr = SimulationManager.GetSimulationPtr();

        foreach (var kvp in objMap)
        {
            long objectId = kvp.Key;
            GameObject obj = kvp.Value;

            var motion = obj.GetComponent<Motion>();
            if (motion != null)
            {
                motion.init_motion(objectId);
            }

            var icon = obj.GetComponent<Icon>();
            if (icon != null)
            {
                icon.init_icon(objectId);
            }

            var orbit = obj.GetComponent<Orbit>();
            if (orbit != null)
            {
                orbit.init_orbit(objectId, currentTime, simPtr,
                    objectId < 1000 ? settings.bodyPastColor : settings.shipPastColor,
                    objectId < 1000 ? settings.bodyFutureColor : settings.shipFutureColor,
                    settings.pastTrailMaterial,
                    settings.futureTrailMaterial);
            }
        }
    }

    private void SubscribeToSimulationEvents()
    {
        SimulationManager.OnPositionUpdate += HandlePositionUpdate;
        SimulationManager.OnLateUpdate += HandleLateUpdate;
    }

    private void UnsubscribeFromSimulationEvents()
    {
        SimulationManager.OnPositionUpdate -= HandlePositionUpdate;
        SimulationManager.OnLateUpdate -= HandleLateUpdate;
    }

    private void HandlePositionUpdate(Vector3d[] bodyPositions, Vector3d[] shipPositions)
    {
        if (!isInitialized || SimulationManager.data == null) return;

        var data = SimulationManager.data;
        
        // Update celestial body positions
        int bodyIndex = 0;
        foreach (var bodyData in data.bodies)
        {
            long bodyId = bodyData.id;
            if (objMap.ContainsKey(bodyId) && bodyIndex < bodyPositions.Length)
            {
                var motion = objMap[bodyId].GetComponent<Motion>();
                if (motion != null)
                {
                    motion.update_motion(bodyPositions[bodyIndex]);
                }
                bodyIndex++;
            }
        }

        // Update ship positions
        int shipIndex = 0;
        foreach (var shipData in data.ships)
        {
            long shipId = shipData.id;
            if (objMap.ContainsKey(shipId) && shipIndex < shipPositions.Length)
            {
                var motion = objMap[shipId].GetComponent<Motion>();
                if (motion != null)
                {
                    motion.update_motion(shipPositions[shipIndex]);
                }
                shipIndex++;
            }
        }
    }

    private void HandleLateUpdate(double currentGameTime, System.IntPtr simulationPtr)
    {
        if (!isInitialized) return;

        foreach (var kvp in objMap)
        {
            GameObject obj = kvp.Value;

            var icon = obj.GetComponent<Icon>();
            if (icon != null)
            {
                UnityEngine.Camera mainCamera = FindFirstObjectByType<UnityEngine.Camera>();
                Canvas mainCanvas = UIManager.Instance?.mainUICanvas;
                if (mainCamera != null && mainCanvas != null)
                {
                    icon.UpdateIcon(mainCamera, mainCanvas);
                }
            }

            var orbit = obj.GetComponent<Orbit>();
            if (orbit != null)
            {
                orbit.update_orbit(currentGameTime, simulationPtr);
            }
        }
    }

    public GameObject GetObjectById(long id)
    {
        return objMap.ContainsKey(id) ? objMap[id] : null;
    }

    public long GetIdByObject(GameObject obj)
    {
        foreach (var kvp in objMap)
        {
            if (kvp.Value == obj)
            {
                return kvp.Key;
            }
        }
        return -1;
    }

    public Dictionary<long, GameObject> GetObjectMap()
    {
        return new Dictionary<long, GameObject>(objMap);
    }

    public bool IsInitialized()
    {
        return isInitialized;
    }

    void OnValidate()
    {
        if (Application.isPlaying && isInitialized)
        {
            totalBodies = SimulationManager.data?.bodies.Count ?? 0;
            totalShips = SimulationManager.data?.ships.Count ?? 0;
        }
    }
}