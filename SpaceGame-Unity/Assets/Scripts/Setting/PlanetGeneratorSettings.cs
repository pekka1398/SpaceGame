using UnityEngine;

[CreateAssetMenu(fileName = "PlanetGeneratorSettings", menuName = "Space Game/Planet Generator Settings")]
public class PlanetGeneratorSettings : ScriptableObject
{
    [Header("Manual Textures")]
    [Tooltip("Array of main textures for planets. Index should match body order in SimulationData.")]
    public Texture2D[] planetTextures;

    [Tooltip("Array of normal maps for planets. Optional, adds surface detail.")]
    public Texture2D[] planetNormalMaps;

    [Tooltip("Array of emission maps for planets. Optional, for glowing effects.")]
    public Texture2D[] planetEmissionMaps;

    [Header("Material Properties")]
    [Tooltip("Default metallic value for planets (0 = non-metallic, 1 = fully metallic).")]
    [Range(0f, 1f)]
    public float defaultMetallic = 0.0f;

    [Tooltip("Default smoothness for planets (0 = rough, 1 = mirror-like).")]
    [Range(0f, 1f)]
    public float defaultSmoothness = 0.1f;

    [Tooltip("Emission intensity for glowing planets (like stars).")]
    [Range(0f, 2f)]
    public float emissionIntensity = 1.0f;

    [Header("Procedural Generation")]
    [Tooltip("Enable procedural texture generation when no manual texture is provided.")]
    public bool enableProceduralGeneration = true;

    [Tooltip("Resolution for generated textures.")]
    public int proceduralTextureResolution = 512;

    [Tooltip("Base colors for different planet types when generating procedurally.")]
    public Color terrestrialColor = new Color(0.4f, 0.3f, 0.2f); // Brown/rocky
    public Color gasGiantColor = new Color(0.8f, 0.6f, 0.3f);    // Orange/yellow
    public Color iceWorldColor = new Color(0.8f, 0.9f, 1.0f);   // Light blue/white
    public Color starColor = Color.yellow;

    [Header("Atmospheric Effects")]
    [Tooltip("Enable atmospheric glow for gas giants and stars.")]
    public bool enableAtmosphericGlow = true;

    [Tooltip("Atmosphere scale multiplier (how much larger than the planet).")]
    [Range(1.01f, 2.0f)]
    public float atmosphereScale = 1.2f;

    [Tooltip("Atmosphere opacity.")]
    [Range(0.1f, 0.8f)]
    public float atmosphereOpacity = 0.3f;

    [Tooltip("Planet names that should have atmospheric effects.")]
    public string[] atmosphericPlanets = { "jupiter", "saturn", "uranus", "neptune", "sun" };

    [Header("Rotation Settings")]
    [Tooltip("Enable automatic planet rotation.")]
    public bool enableRotation = true;

    [Tooltip("Default rotation speed in degrees per second.")]
    public float defaultRotationSpeed = 1.0f;

    [Tooltip("Custom rotation speeds for specific planets (name:speed pairs).")]
    public PlanetRotationData[] customRotationSpeeds;

    [System.Serializable]
    public struct PlanetRotationData
    {
        public string planetName;
        public float rotationSpeed; // degrees per second
    }
}