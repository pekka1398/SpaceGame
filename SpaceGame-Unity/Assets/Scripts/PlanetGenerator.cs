using UnityEngine;
using System.Linq;

public class PlanetGenerator : MonoBehaviour
{
    [Header("Settings")]
    [Tooltip("Planet generator settings asset.")]
    public PlanetGeneratorSettings settings;

    #region Constants
    private const double KM_PER_AU = 149597870.7;
    #endregion

    /// <summary>
    /// Creates a complete planet GameObject with materials, textures, and effects.
    /// Only sets the scale - position and rotation are handled by SimulationManager.
    /// </summary>
    /// <param name="bodyData">Body data from SimulationData</param>
    /// <param name="bodyIndex">Index in the bodies array (for texture mapping)</param>
    /// <param name="worldScale">World scale from SimulationManager</param>
    /// <param name="visualRadiusScale">Visual radius scale from SimulationManager</param>
    /// <returns>Complete planet GameObject at origin with proper scale</returns>
    public GameObject CreatePlanet(BodyData bodyData, int bodyIndex, float worldScale, float visualRadiusScale)
    {
        if (settings == null)
        {
            Debug.LogError("PlanetGeneratorSettings not assigned! Creating basic sphere.");
            return CreateBasicSphere(bodyData, worldScale, visualRadiusScale);
        }

        // Create main planet object
        GameObject planetObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        planetObject.name = $"{bodyData.name} (ID: {bodyData.id})";

        // Set scale
        float radiusInWorldUnits = (float)(bodyData.radius_km / KM_PER_AU) * worldScale;
        float visualRadius = radiusInWorldUnits * visualRadiusScale;
        float visualDiameter = visualRadius * 2.0f;
        planetObject.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);

        // Apply material
        var renderer = planetObject.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = CreatePlanetMaterial(bodyData, bodyIndex);
        }

        // Add rotation component if enabled
        if (settings.enableRotation)
        {
            AddRotationComponent(planetObject, bodyData.name);
        }

        return planetObject;
    }

    /// <summary>
    /// Creates a basic sphere as fallback when settings are not available.
    /// </summary>
    private GameObject CreateBasicSphere(BodyData bodyData, float worldScale, float visualRadiusScale)
    {
        GameObject planetObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        planetObject.name = $"{bodyData.name} (ID: {bodyData.id})";

        // Set scale
        float radiusInWorldUnits = (float)(bodyData.radius_km / KM_PER_AU) * worldScale;
        float visualRadius = radiusInWorldUnits * visualRadiusScale;
        float visualDiameter = visualRadius * 2.0f;
        planetObject.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);

        // Set basic color
        var renderer = planetObject.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material.color = bodyData.color;
        }

        return planetObject;
    }

    /// <summary>
    /// Creates material for planet with manual textures or procedural generation.
    /// </summary>
    private Material CreatePlanetMaterial(BodyData bodyData, int bodyIndex)
    {
        Material material;

        // Create material with appropriate shader
        if (Shader.Find("Universal Render Pipeline/Lit") != null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        }
        else
        {
            material = new Material(Shader.Find("Standard"));
        }

        // Try to assign manual texture first
        bool hasManualTexture = TryAssignManualTexture(material, bodyIndex);

        // If no manual texture and procedural generation is enabled
        if (!hasManualTexture && settings.enableProceduralGeneration)
        {
            GenerateProceduralTexture(material, bodyData);
        }

        // If still no texture, use solid color
        if (!hasManualTexture && !settings.enableProceduralGeneration)
        {
            material.color = bodyData.color;
        }

        // Set material properties
        SetMaterialProperties(material, bodyData);

        return material;
    }

    /// <summary>
    /// Tries to assign manual textures from settings arrays.
    /// </summary>
    private bool TryAssignManualTexture(Material material, int bodyIndex)
    {
        bool hasTexture = false;

        // Main texture
        if (settings.planetTextures != null && bodyIndex < settings.planetTextures.Length && settings.planetTextures[bodyIndex] != null)
        {
            material.mainTexture = settings.planetTextures[bodyIndex];
            hasTexture = true;
        }

        // Normal map
        if (settings.planetNormalMaps != null && bodyIndex < settings.planetNormalMaps.Length && settings.planetNormalMaps[bodyIndex] != null)
        {
            if (material.HasProperty("_BumpMap"))
                material.SetTexture("_BumpMap", settings.planetNormalMaps[bodyIndex]);
            else if (material.HasProperty("_NormalMap"))
                material.SetTexture("_NormalMap", settings.planetNormalMaps[bodyIndex]);
        }

        // Emission map
        if (settings.planetEmissionMaps != null && bodyIndex < settings.planetEmissionMaps.Length && settings.planetEmissionMaps[bodyIndex] != null)
        {
            if (material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", settings.planetEmissionMaps[bodyIndex]);
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.white * settings.emissionIntensity);
            }
        }

        return hasTexture;
    }

    /// <summary>
    /// Generates procedural texture based on planet type.
    /// </summary>
    private void GenerateProceduralTexture(Material material, BodyData bodyData)
    {
        // Simple procedural generation - can be enhanced later
        Color baseColor = GetProceduralColor(bodyData);

        // For now, just use solid color. Can be expanded to actual texture generation
        material.color = baseColor;

        // TODO: Implement actual procedural texture generation with noise, etc.
    }

    /// <summary>
    /// Gets base color for procedural generation based on planet type.
    /// </summary>
    private Color GetProceduralColor(BodyData bodyData)
    {
        string planetName = bodyData.name.ToLower();

        if (planetName.Contains("sun") || planetName.Contains("star"))
            return settings.starColor;

        if (planetName.Contains("jupiter") || planetName.Contains("saturn") ||
            planetName.Contains("uranus") || planetName.Contains("neptune"))
            return settings.gasGiantColor;

        if (planetName.Contains("ice") || planetName.Contains("pluto"))
            return settings.iceWorldColor;

        // Default to terrestrial
        return settings.terrestrialColor;
    }

    /// <summary>
    /// Sets material properties like metallic, smoothness, etc.
    /// </summary>
    private void SetMaterialProperties(Material material, BodyData bodyData)
    {
        // Set metallic
        if (material.HasProperty("_Metallic"))
            material.SetFloat("_Metallic", settings.defaultMetallic);

        // Set smoothness
        if (material.HasProperty("_Smoothness"))
            material.SetFloat("_Smoothness", settings.defaultSmoothness);

        // Enable emission for stars
        string planetName = bodyData.name.ToLower();
        if (planetName.Contains("sun") || planetName.Contains("star"))
        {
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", bodyData.color * settings.emissionIntensity);
            }
        }
    }

    /// <summary>
    /// Adds rotation component to planet.
    /// </summary>
    private void AddRotationComponent(GameObject planetObject, string planetName)
    {
        var rotationComponent = planetObject.AddComponent<PlanetRotation>();
        rotationComponent.rotationSpeed = GetRotationSpeed(planetName);
    }

    /// <summary>
    /// Gets rotation speed for planet from settings.
    /// </summary>
    private float GetRotationSpeed(string planetName)
    {
        if (settings.customRotationSpeeds != null)
        {
            var customSpeed = settings.customRotationSpeeds.FirstOrDefault(r =>
                planetName.ToLower().Contains(r.planetName.ToLower()));

            if (!string.IsNullOrEmpty(customSpeed.planetName))
                return customSpeed.rotationSpeed;
        }

        return settings.defaultRotationSpeed;
    }
}

/// <summary>
/// Simple rotation component for planets.
/// </summary>
public class PlanetRotation : MonoBehaviour
{
    [Header("Rotation")]
    public float rotationSpeed = 1f; // degrees per second
    public Vector3 rotationAxis = Vector3.up;

    void Update()
    {
        transform.Rotate(rotationAxis * rotationSpeed * Time.deltaTime);
    }
}