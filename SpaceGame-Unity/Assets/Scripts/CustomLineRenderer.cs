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