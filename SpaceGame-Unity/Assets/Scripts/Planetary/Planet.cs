// using UnityEngine;

// public struct MeshData
// {
//     public Vector3[] vertices;
//     public int[] triangles;

//     public MeshData(Vector3[] vertices, int[] triangles)
//     {
//         this.vertices = vertices;
//         this.triangles = triangles;
//     }
// }

// public struct Coordinate
// {
//     public float x;
//     public float y;
//     public Coordinate(float x, float y)
//     {
//         this.x = x;
//         this.y = y;
//     }
// }

// public class Planet : MonoBehaviour
// {
//     [SerializeField] public int resolution = 10;
//     [SerializeField] private Material planetMaterial;

//     #region unity
//     void Start()
//     {
//         GeneratePlanet();
//     }
//     #endregion

//     public static Coordinate PointToCoordinate(Vector3 pointonUnitSphere)
//     {
//         float latitude = Mathf.Asin(pointOnUnitSphere.y);
//         float longitude = Mathf.Atan2(pointOnUnitSphere.x, -pointOnUnitSphere.z);
//         return new Coordinate(latitude, longitude);
//     }

//     public static Vector3 CoordinateToPoint(Coordinate coordinate)
//     {
//         float y = Mathf.Sin(coordinate.latitude);
//         float r = Mathf.Cos(coordinate.latitude);
//         float x = Mathf.Sin(coordinate.longitude) * r;
//         float z = -Mathf.Cos(coordinate.longitude) * r;
//         return new Vector3(x, y, z);
//     }

//     void GeneratePlanet()
//     {
//         MeshData[] faces = GenerateFaces(resolution);

//         for (int i = 0; i < faces.Length; i++)
//         {
//             GameObject face = new GameObject($"Face_{i}");
//             face.transform.SetParent(transform);

//             MeshFilter meshFilter = face.AddComponent<MeshFilter>();
//             MeshRenderer meshRenderer = face.AddComponent<MeshRenderer>();

//             Mesh mesh = new Mesh();
//             mesh.vertices = faces[i].vertices;
//             mesh.triangles = faces[i].triangles;
//             mesh.RecalculateNormals();

//             meshFilter.mesh = mesh;
//             if (planetMaterial != null)
//                 meshRenderer.material = planetMaterial;
//         }
//     }

//     MeshData CreateFace(Vector3 normal, int resolution)
//     {
//         Vector3 axisA = new Vector3(normal.y, normal.z, normal.x);
//         Vector3 axisB = Vector3.Cross(normal, axisA);
//         Vector3[] vertices = new Vector3[resolution * resolution];
//         int[] triangles = new int[(resolution - 1) * (resolution - 1) * 6];
//         int triIndex = 0;

//         for (int y = 0; y < resolution; y++)
//         {
//             for (int x = 0; x < resolution; x++)
//             {
//                 int vertexIndex = x + y * resolution;
//                 Vector2 t = new Vector2(x, y) / (resolution - 1f);
//                 Vector3 point = normal + (2 * t.x - 1) * axisA + (2 * t.y - 1) * axisB;
//                 vertices[vertexIndex] = PointOnCubeToPointOnSphere(point);

//                 if (x != resolution - 1 && y != resolution - 1)
//                 {
//                     triangles[triIndex + 0] = vertexIndex;
//                     triangles[triIndex + 1] = vertexIndex + resolution + 1;
//                     triangles[triIndex + 2] = vertexIndex + resolution;
//                     triangles[triIndex + 3] = vertexIndex;
//                     triangles[triIndex + 4] = vertexIndex + 1;
//                     triangles[triIndex + 5] = vertexIndex + resolution + 1;
//                     triIndex += 6;
//                 }
//             }
//         }

//         return new MeshData(vertices, triangles);
//     }

//     MeshData[] GenerateFaces(int resolution)
//     {
//         MeshData[] allMeshData = new MeshData[6];
//         Vector3[] faceNormals =
//         {
//             Vector3.up,
//             Vector3.down,
//             Vector3.left,
//             Vector3.right,
//             Vector3.forward,
//             Vector3.back
//         };

//         for (int i = 0; i < faceNormals.Length; i++)
//         {
//             allMeshData[i] = CreateFace(faceNormals[i], resolution);
//         }

//         return allMeshData;
//     }

//     public static Vector3 PointOnCubeToPointOnSphere(Vector3 p)
//     {
//         float x2 = p.x * p.x;
//         float y2 = p.y * p.y;
//         float z2 = p.z * p.z;

//         return new Vector3(
//             p.x * Mathf.Sqrt(1f - y2 / 2f - z2 / 2f + y2 * z2 / 3f),
//             p.y * Mathf.Sqrt(1f - x2 / 2f - z2 / 2f + x2 * z2 / 3f),
//             p.z * Mathf.Sqrt(1f - x2 / 2f - y2 / 2f + x2 * y2 / 3f)
//         );
//     }



// }
