using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 使用 ScriptableObject 來建立可以在專案中獨立存在的資料資產。
/// 您可以在 Project 視窗中右鍵 -> Create -> NBodySimulation -> Simulation Data
/// </summary>
[CreateAssetMenu(fileName = "SimulationData", menuName = "NBodySimulation/Simulation Data", order = 1)]
public class SimulationData : ScriptableObject
{
    [Header("Simulation Parameters")]
    [Tooltip("每個物理步驟的時間增量（單位：秒）")]
    public double timeStep_seconds = 86400; // 預設為一天

    [Tooltip("計算引力時的最小距離平方（單位：AU²）")]
    public double minDistanceAuSquared = 1e-8;

    [Header("Celestial Bodies")]
    public List<BodyData> bodies;

    [Header("Visualization")]
    [Tooltip("用於在場景中表示天體的預製體")]
    public GameObject bodyPrefab;
}

/// <summary>
/// 定義單一天體的初始狀態。
/// [System.Serializable] 讓這個類別的實例可以被 Unity 序列化並在 Inspector 中顯示。
/// </summary>
[System.Serializable]
public class BodyData
{
    public string name = "New Body";
    public long id; // 確保每個天體的 ID 是唯一的
    
    [Tooltip("天體質量（單位：太陽質量, M☉）")]
    public double mass_solar_masses = 1.0; // 預設為 1 個太陽質量
    
    [Tooltip("天體的物理半徑（單位：公里, km）")]
    public double radius_km = 696340; // 預設為太陽半徑

    public Color color = Color.white;
    
    [Tooltip("初始位置（單位：天文單位, AU）")]
    public Vector3d initialPosition_au;
    
    [Tooltip("初始速度（單位：天文單位/年, AU/year）")]
    public Vector3d initialVelocity_au_per_year;
}

/// <summary>
/// 自訂的 64 位元浮點數（double）向量結構，因為 Unity 的 Vector3 使用 32 位元浮點數。
/// </summary>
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

