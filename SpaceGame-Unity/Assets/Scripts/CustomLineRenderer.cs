using UnityEngine;
using System.Collections.Generic;

public class CustomLineRenderer : MonoBehaviour
{
    #region Public Controls
    [Header("Line Appearance")]
    [Tooltip("Width of the line")]
    public float lineWidth = 0.01f;
    
    [Tooltip("Show or hide the line")]
    public bool showLine = true;
    
    [Tooltip("Color of the line")]
    public Color lineColor = Color.white;
    
    [Tooltip("Material for the line (optional - will create default if null)")]
    public Material lineMaterial;
    
    [Header("Dotted Line Settings")]
    [Tooltip("Render line as dotted/dashed")]
    public bool useDottedLine = false;
    
    [Tooltip("Length of each dash segment (in world units) - uses SimulationSettings default if 0")]
    public float dashLength = 0f;
    
    [Tooltip("Length of gaps between dashes (in world units) - uses SimulationSettings default if 0")]
    public float gapLength = 0f;
    #endregion

    #region Private Components
    private Mesh lineMesh;
    private MeshRenderer meshRenderer;
    private MeshFilter meshFilter;
    private List<Vector3> currentPoints;
    #endregion

    #region Unity Lifecycle
    void Awake()
    {
        InitializeComponents();
    }

    void Update()
    {
        // Update visibility
        if (meshRenderer != null)
        {
            meshRenderer.enabled = showLine && currentPoints != null && currentPoints.Count > 1;
        }
    }
    #endregion

    #region Public Interface
    /// <summary>
    /// Set the points for the line - main function that replaces LineRenderer.SetPositions()
    /// </summary>
    /// <param name="points">List of points to draw the line through</param>
    public void SetPoints(List<Vector3> points)
    {
        if (points == null || points.Count < 2)
        {
            // Hide line if not enough points
            currentPoints = null;
            return;
        }

        currentPoints = new List<Vector3>(points);
        UpdateMesh();
    }

    /// <summary>
    /// Alternative method using array instead of List
    /// </summary>
    /// <param name="points">Array of points to draw the line through</param>
    public void SetPoints(Vector3[] points)
    {
        if (points == null || points.Length < 2)
        {
            currentPoints = null;
            return;
        }

        currentPoints = new List<Vector3>(points);
        UpdateMesh();
    }

    /// <summary>
    /// Get current number of points
    /// </summary>
    public int GetPointCount()
    {
        return currentPoints?.Count ?? 0;
    }

    /// <summary>
    /// Clear all points
    /// </summary>
    public void ClearPoints()
    {
        currentPoints = null;
        if (lineMesh != null)
        {
            lineMesh.Clear();
        }
    }
    #endregion

    #region Private Methods
    private void InitializeComponents()
    {
        // Get or create MeshFilter
        meshFilter = GetComponent<MeshFilter>();
        if (meshFilter == null)
        {
            meshFilter = gameObject.AddComponent<MeshFilter>();
        }

        // Get or create MeshRenderer
        meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null)
        {
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
        }

        // Create mesh
        lineMesh = new Mesh();
        lineMesh.name = "CustomLineMesh";
        lineMesh.MarkDynamic(); // Optimize for frequent updates
        meshFilter.mesh = lineMesh;

        // Setup material
        SetupMaterial();
    }

    private void SetupMaterial()
    {
        if (lineMaterial != null)
        {
            meshRenderer.material = lineMaterial;
        }
        else
        {
            // Create default unlit material
            Material defaultMaterial = new Material(Shader.Find("Sprites/Default"));
            defaultMaterial.color = lineColor;
            meshRenderer.material = defaultMaterial;
        }
    }

    private void UpdateMesh()
    {
        if (lineMesh == null || currentPoints == null || currentPoints.Count < 2)
        {
            return;
        }

        // Clear previous mesh data
        lineMesh.Clear();

        // Convert points to mesh
        GenerateLineMesh();

        // Update material color if using default material
        if (lineMaterial == null && meshRenderer.material != null)
        {
            meshRenderer.material.color = lineColor;
        }
    }

    private void GenerateLineMesh()
    {
        if (useDottedLine)
        {
            GenerateDottedLineMesh();
        }
        else
        {
            GenerateSolidLineMesh();
        }
    }

    private void GenerateSolidLineMesh()
    {
        int pointCount = currentPoints.Count;
        
        // For line strips, we need the same number of vertices as points
        Vector3[] vertices = new Vector3[pointCount];
        Color[] colors = new Color[pointCount];
        int[] indices = new int[pointCount];

        // Copy points to vertices
        for (int i = 0; i < pointCount; i++)
        {
            vertices[i] = transform.InverseTransformPoint(currentPoints[i]); // Convert to local space
            colors[i] = lineColor;
            indices[i] = i;
        }

        // Assign to mesh
        lineMesh.vertices = vertices;
        lineMesh.colors = colors;
        lineMesh.SetIndices(indices, MeshTopology.LineStrip, 0);

        // Recalculate bounds for proper culling
        lineMesh.RecalculateBounds();
    }

    private void GenerateDottedLineMesh()
    {
        // Use settings defaults if values are 0
        float effectiveDashLength = dashLength > 0 ? dashLength : 
            (SimulationManager.settings != null ? SimulationManager.settings.defaultDashLength : 20f);
        float effectiveGapLength = gapLength > 0 ? gapLength : 
            (SimulationManager.settings != null ? SimulationManager.settings.defaultGapLength : 20f);

        List<Vector3> dashVertices = new List<Vector3>();
        List<Color> dashColors = new List<Color>();
        List<int> dashIndices = new List<int>();

        float totalDistance = 0f;
        float currentDashDistance = 0f;
        bool inDash = true;
        int vertexIndex = 0;

        // Process each line segment
        for (int i = 0; i < currentPoints.Count - 1; i++)
        {
            Vector3 start = currentPoints[i];
            Vector3 end = currentPoints[i + 1];
            float segmentLength = Vector3.Distance(start, end);
            Vector3 direction = (end - start).normalized;

            float segmentProgress = 0f;

            while (segmentProgress < segmentLength)
            {
                Vector3 currentPos = start + direction * segmentProgress;
                
                if (inDash)
                {
                    // Add vertex for dash
                    dashVertices.Add(transform.InverseTransformPoint(currentPos));
                    dashColors.Add(lineColor);
                    dashIndices.Add(vertexIndex);
                    vertexIndex++;
                    
                    // Check if we need to end this dash
                    if (currentDashDistance >= effectiveDashLength)
                    {
                        inDash = false;
                        currentDashDistance = 0f;
                    }
                }
                else
                {
                    // In gap, don't add vertices
                    // Check if we need to start next dash
                    if (currentDashDistance >= effectiveGapLength)
                    {
                        inDash = true;
                        currentDashDistance = 0f;
                        // Start new dash at current position
                        continue;
                    }
                }

                // Move along segment
                float step = Mathf.Min(0.1f, segmentLength - segmentProgress); // Small step size
                segmentProgress += step;
                currentDashDistance += step;
            }
        }

        // Handle case where we have an odd number of vertices (lines need pairs)
        if (dashVertices.Count % 2 == 1 && dashVertices.Count > 0)
        {
            // Remove the last vertex to make pairs
            dashVertices.RemoveAt(dashVertices.Count - 1);
            dashColors.RemoveAt(dashColors.Count - 1);
            dashIndices.RemoveAt(dashIndices.Count - 1);
        }

        // Assign to mesh using Lines topology for individual line segments
        lineMesh.vertices = dashVertices.ToArray();
        lineMesh.colors = dashColors.ToArray();
        lineMesh.SetIndices(dashIndices.ToArray(), MeshTopology.Lines, 0);

        // Recalculate bounds for proper culling
        lineMesh.RecalculateBounds();
    }
    #endregion

    #region Cleanup
    void OnDestroy()
    {
        if (lineMesh != null)
        {
            if (Application.isPlaying)
            {
                Destroy(lineMesh);
            }
            else
            {
                DestroyImmediate(lineMesh);
            }
        }
    }
    #endregion
}