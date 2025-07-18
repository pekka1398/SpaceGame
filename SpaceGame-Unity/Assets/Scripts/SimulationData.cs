using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SimulationData", menuName = "NBodySimulation/Simulation Data", order = 1)]
public class SimulationData : ScriptableObject
{
    public List<BodyData> bodies;
    public List<ShipData> ships;
    public GameObject bodyPrefab;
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

