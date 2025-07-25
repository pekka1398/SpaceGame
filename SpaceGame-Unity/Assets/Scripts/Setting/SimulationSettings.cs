using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SimulationSettings", menuName = "NBodySimulation/Simulation Settings", order = 2)]
public class SimulationSettings : ScriptableObject
{
    [Header("Visualization")]
    [Tooltip("世界單位與天文單位 (AU) 的比例。1 表示 1 Unity 單位 = 1 AU。")]
    public float worldScale = 10f;

    [Tooltip("將天體半徑 (公里) 縮放到可視大小的比例因子。")]
    public float visualRadiusScale = 1f;
    public double dt_by_sim_time = 0.01721420632; // 1 day approximately 
    public double minDistanceAuSquared = 1e-10; // Minimum distance squared for gravitational calculations, in AU²

    [Header("Trail Appearance")]
    [Tooltip("Default trail line width")]
    public float defaultWidth = 0.01f;

    [Tooltip("Material for past trails")]
    public Material pastTrailMaterial;

    [Tooltip("Material for future trails")]
    public Material futureTrailMaterial;

    [Header("Trail Colors")]
    public Color bodyPastColor = Color.red;
    public Color bodyFutureColor = Color.blue;
    public Color shipPastColor = Color.yellow;
    public Color shipFutureColor = Color.cyan;
    public Color predictedTrajectoryColor = Color.cyan;

    [Header("Dotted Line Settings")]
    [Tooltip("Default length of each dash segment (in world units)")]
    public float defaultDashLength = 20f;
    
    [Tooltip("Default length of gaps between dashes (in world units)")]
    public float defaultGapLength = 20f;

    [Header("Predicted Trajectory Settings")]
    [Tooltip("Enable dotted lines for predicted maneuver trajectories")]
    public bool useDottedPredictedTrajectories = true;
    
    [Tooltip("Length of each dash segment for predicted trajectories (in world units)")]
    public float predictedTrajectoryDashLength = 20f;
    
    [Tooltip("Length of gaps between dashes for predicted trajectories (in world units)")]
    public float predictedTrajectoryGapLength = 20f;

    [Header("Performance")]
    [Tooltip("Sampling interval for trail points")]
    public double samplingInterval = 0.001;

    [Tooltip("Maximum points per trail segment")]
    public int maxPointsPerSegment = 1000;

    [Header("Icon Appearance")]
    [Tooltip("Default icon size in pixels")]
    public float defaultSize = 24f;

    [Tooltip("Default icon transparency")]
    [Range(0f, 1f)]
    public float defaultAlpha = 0.7f;

    [Header("Icon Sprites")]
    [Tooltip("Default sprite for celestial bodies")]
    public Sprite defaultBodySprite;

    [Tooltip("Default sprite for ships")]
    public Sprite defaultShipSprite;

    [Header("Behavior")]
    [Tooltip("Minimum distance from screen edge before hiding")]
    public float screenEdgeBuffer = 50f;

    [Tooltip("Fade transition speed")]
    public float fadeSpeed = 3f;

    [Header("Interaction")]
    [Tooltip("Enable icon click selection")]
    public bool enableIconSelection = true;

    [Header("Camera Distances")]
    [Tooltip("Default camera distance for bodies")]
    public float defaultBodyDistance = 10f;

    [Tooltip("Default camera distance for ships")]
    public float defaultShipDistance = 5f;

    [Tooltip("Minimum camera distance")]
    public float minDistance = 1f;

    [Header("Camera Behavior")]
    [Tooltip("Transition duration when switching targets")]
    public float transitionDuration = 1.5f;

    [Tooltip("Mouse sensitivity for camera rotation")]
    public float mouseSensitivity = 2f;

    [Tooltip("Zoom sensitivity")]
    public float zoomSensitivity = 1f;

    [Header("Angle Limits")]
    [Tooltip("Minimum vertical angle (degrees)")]
    public float minPhiAngle = -80f;

    [Tooltip("Maximum vertical angle (degrees)")]
    public float maxPhiAngle = 80f;

}