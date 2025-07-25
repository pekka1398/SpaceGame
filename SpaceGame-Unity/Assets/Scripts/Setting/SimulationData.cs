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

    public Vector3d(double x, double y, double z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public override string ToString()
    {
        return $"({x}, {y}, {z})";
    }
}

