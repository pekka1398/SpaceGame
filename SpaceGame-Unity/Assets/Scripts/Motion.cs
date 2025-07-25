using UnityEngine;

public class Motion : MonoBehaviour
{
    private const double KM_PER_AU = 149597870.7;
    
    public void init_motion(long id)
    {
        // Try to get body data first, then ship data
        if (SimulationManager.data.HasBody(id))
        {
            var bodyData = SimulationManager.data.GetBodyData(id);
            InitializeObject(bodyData.initialPosition_au, bodyData.radius_km);
        }
        else if (SimulationManager.data.HasShip(id))
        {
            var shipData = SimulationManager.data.GetShipData(id);
            InitializeObject(shipData.initialPosition_au, shipData.radius_km);
        }
    }
    
    private void InitializeObject(Vector3d initialPosition, double radiusKm)
    {

        Vector3 initialPos_world = new Vector3(
            (float)(initialPosition.x * SimulationManager.settings.worldScale),
            (float)(initialPosition.y * SimulationManager.settings.worldScale),
            (float)(initialPosition.z * SimulationManager.settings.worldScale)
        );
        this.transform.position = initialPos_world;

        float radiusInWorldUnits = (float)(radiusKm / KM_PER_AU) * SimulationManager.settings.worldScale;
        float visualRadius = radiusInWorldUnits * SimulationManager.settings.visualRadiusScale;
        float visualDiameter = visualRadius * 2.0f;
        this.transform.localScale = new Vector3(visualDiameter, visualDiameter, visualDiameter);

    }

    public void update_motion(Vector3d position)
    {
        this.transform.position = new Vector3(
           (float)(position.x * SimulationManager.settings.worldScale),
           (float)(position.y * SimulationManager.settings.worldScale),
           (float)(position.z * SimulationManager.settings.worldScale)
       );
    }

}