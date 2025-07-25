using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SimulationData", menuName = "NBodySimulation/Simulation Data", order = 1)]
public class SimulationData : ScriptableObject
{
    [Header("配置數據")]

    [Header("天體數據")]
    public List<BodyData> bodies = new List<BodyData>();

    [Header("飛船數據")]
    public List<ShipData> ships = new List<ShipData>();
    public GameObject bodyPrefab;

    // 快取Dictionary（運行時生成）
    [System.NonSerialized] private Dictionary<long, BodyData> _bodyCache;
    [System.NonSerialized] private Dictionary<long, ShipData> _shipCache;
    [System.NonSerialized] private bool _cacheInitialized = false;
    /// <summary>
    /// 根據ID獲取天體數據
    /// </summary>
    public BodyData GetBodyData(long id)
    {
        EnsureCacheInitialized();
        return _bodyCache.TryGetValue(id, out BodyData data) ? data : null;
    }

    /// <summary>
    /// 根據ID獲取飛船數據
    /// </summary>
    public ShipData GetShipData(long id)
    {
        EnsureCacheInitialized();
        return _shipCache.TryGetValue(id, out ShipData data) ? data : null;
    }

    public bool HasBody(long id)
    {
        EnsureCacheInitialized();
        return _bodyCache.ContainsKey(id);
    }
    public bool HasShip(long id)
    {
        EnsureCacheInitialized();
        return _shipCache.ContainsKey(id);
    }

    private void EnsureCacheInitialized()
    {
        if (!_cacheInitialized)
        {
            InitializeCache();
            _cacheInitialized = true;
        }
    }

    private void InitializeCache()
    {
        _bodyCache = new Dictionary<long, BodyData>();
        _shipCache = new Dictionary<long, ShipData>();

        // 將List轉換為Dictionary快取
        if (bodies != null)
        {
            foreach (var body in bodies)
            {
                if (_bodyCache.ContainsKey(body.id))
                {
                    Debug.LogWarning($"重複的天體ID: {body.id} ({body.name})");
                }
                else
                {
                    _bodyCache[body.id] = body;
                }
            }
        }

        if (ships != null)
        {
            foreach (var ship in ships)
            {
                if (_shipCache.ContainsKey(ship.id))
                {
                    Debug.LogWarning($"重複的飛船ID: {ship.id} ({ship.name})");
                }
                else
                {
                    _shipCache[ship.id] = ship;
                }
            }
        }

        Debug.Log($"數據快取初始化完成 - 天體: {_bodyCache.Count}, 飛船: {_shipCache.Count}");
    }
}
[System.Serializable]
public class BodyData
{
    public string name = "New Body";
    public long id;
    public double mass_solar_masses = 1.0;
    public double radius_km = 696340;
    public Color color = Color.white;
    public Vector3d initialPosition_au;
    public Vector3d initialVelocity_au_per_day;
}
[System.Serializable]
public class ShipData
{
    public string name = "New Ship";
    public long id;
    public double mass_solar_masses = 1.0;
    public double radius_km = 696340;
    public Color color = Color.white;
    public Vector3d initialPosition_au;
    public Vector3d initialVelocity_au_per_day;
}

[System.Serializable]
public struct Vector3d
{
    public double x;
    public double y;
    public double z;

    public static Vector3d zero = new Vector3d(0, 0, 0);

    public Vector3d(double x, double y, double z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    // Properties
    public double magnitude
    {
        get { return System.Math.Sqrt(x * x + y * y + z * z); }
    }

    public Vector3d normalized
    {
        get
        {
            double mag = magnitude;
            if (mag > 0)
                return new Vector3d(x / mag, y / mag, z / mag);
            else
                return zero;
        }
    }

    // Operators
    public static Vector3d operator +(Vector3d a, Vector3d b)
    {
        return new Vector3d(a.x + b.x, a.y + b.y, a.z + b.z);
    }

    public static Vector3d operator -(Vector3d a, Vector3d b)
    {
        return new Vector3d(a.x - b.x, a.y - b.y, a.z - b.z);
    }

    public static Vector3d operator *(Vector3d a, double scalar)
    {
        return new Vector3d(a.x * scalar, a.y * scalar, a.z * scalar);
    }

    public static Vector3d operator *(double scalar, Vector3d a)
    {
        return new Vector3d(a.x * scalar, a.y * scalar, a.z * scalar);
    }

    public static Vector3d operator /(Vector3d a, double scalar)
    {
        return new Vector3d(a.x / scalar, a.y / scalar, a.z / scalar);
    }

    public static bool operator ==(Vector3d a, Vector3d b)
    {
        const double epsilon = 1e-15;
        return System.Math.Abs(a.x - b.x) < epsilon && 
               System.Math.Abs(a.y - b.y) < epsilon && 
               System.Math.Abs(a.z - b.z) < epsilon;
    }

    public static bool operator !=(Vector3d a, Vector3d b)
    {
        return !(a == b);
    }

    // Static methods
    public static Vector3d Cross(Vector3d a, Vector3d b)
    {
        return new Vector3d(
            a.y * b.z - a.z * b.y,
            a.z * b.x - a.x * b.z,
            a.x * b.y - a.y * b.x
        );
    }

    public static double Dot(Vector3d a, Vector3d b)
    {
        return a.x * b.x + a.y * b.y + a.z * b.z;
    }

    public override bool Equals(object obj)
    {
        if (obj is Vector3d)
            return this == (Vector3d)obj;
        return false;
    }

    public override int GetHashCode()
    {
        return x.GetHashCode() ^ y.GetHashCode() ^ z.GetHashCode();
    }

    public override string ToString()
    {
        return $"({x}, {y}, {z})";
    }
}

