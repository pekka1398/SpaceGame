using UnityEngine;
using System;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;

struct TrailPoint
{
    public Vector3 position;
    public double time;
    public TrailPoint(Vector3 position, double time)
    {
        this.position = position;
        this.time = time;
    }
}

public class Orbit : MonoBehaviour
{
    GameObject pastTrail;
    GameObject futureTrail;
    GameObject predictedTrail;
    Color pastColor;
    Color futureColor;
    Color predictedColor; // Color for predicted maneuver trajectories
    Material pastMaterial;
    Material futureMaterial;
    Material predictedMaterial;
    CustomLineRenderer pastRenderer;
    CustomLineRenderer futureRenderer;
    CustomLineRenderer predictedRenderer;
    List<TrailPoint> pastPoints = new List<TrailPoint>();
    List<TrailPoint> futurePoints = new List<TrailPoint>();
    long Id;

    #region FFI 
    private const string DllName = "spacegame_nbody";

    [StructLayout(LayoutKind.Sequential)]
    private struct FfiVec3
    {
        public double x;
        public double y;
        public double z;
    }

    [DllImport(DllName)]
    private static extern ulong simulation_get_all_celestials_positions_at_time(IntPtr simPtr, double t, [Out] FfiVec3[] out_positions, ulong len);

    [DllImport(DllName)]
    private static extern uint simulation_get_single_ship_position_and_velocity_at_time(
        IntPtr simPtr,
        ulong shipId,
        double t,
        out FfiVec3 outPosition,
        out FfiVec3 outVelocity
    );
    #endregion

    public void init_orbit(long id, double currentSimTime, IntPtr simulationPtr, Color pastColor, Color futureColor, Material pastMaterial, Material futureMaterial)
    {
        this.Id = id;
        this.pastColor = pastColor;
        this.futureColor = futureColor;
        this.pastMaterial = pastMaterial;
        this.futureMaterial = futureMaterial;
        this.predictedColor = SimulationManager.settings.predictedTrajectoryColor;

        // Create past trail GameObject
        pastTrail = new GameObject($"PastTrail");
        pastTrail.transform.SetParent(this.transform);
        pastRenderer = pastTrail.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(pastRenderer, pastColor, pastMaterial);

        // Create future trail GameObject
        futureTrail = new GameObject($"FutureTrail");
        futureTrail.transform.SetParent(this.transform);
        futureRenderer = futureTrail.AddComponent<CustomLineRenderer>();
        SetupCustomLineRenderer(futureRenderer, futureColor, futureMaterial);

        // Create predicted maneuver trail GameObject
        predictedTrail = new GameObject($"PredictedTrail");
        predictedTrail.transform.SetParent(this.transform);
        predictedRenderer = predictedTrail.AddComponent<CustomLineRenderer>();
        predictedMaterial = futureMaterial; // Use same material as future trail for now
        SetupCustomLineRenderer(predictedRenderer, predictedColor, predictedMaterial);

        // Configure dotted line for predicted trajectory based on settings
        predictedRenderer.useDottedLine = SimulationManager.settings.useDottedPredictedTrajectories;
        predictedRenderer.dashLength = SimulationManager.settings.predictedTrajectoryDashLength;
        predictedRenderer.gapLength = SimulationManager.settings.predictedTrajectoryGapLength;

        BuildCompleteTrail(currentSimTime, simulationPtr);
    }

    private void SetupCustomLineRenderer(CustomLineRenderer clr, Color color, Material material)
    {
        clr.lineWidth = SimulationManager.settings.defaultWidth;
        clr.lineColor = color;
        clr.showLine = true;

        if (material != null)
        {
            clr.lineMaterial = material;
        }
    }


    private void BuildCompleteTrail(double currentSimTime, IntPtr simulationPtr)
    {
        pastPoints.Clear();

        double pastLengthSimTime = SimulationManager.SecondsToSimTime(SimulationManager.PastTrailLength);
        double startTime = Math.Max(0, currentSimTime - pastLengthSimTime);

        // Sample from oldest to newest
        for (double t = startTime; t <= currentSimTime; t += SimulationManager.settings.samplingInterval)
        {
            if (SamplePositionAtTime(t, simulationPtr, out Vector3 position))
            {
                pastPoints.Add(new TrailPoint(position, t));
            }
            else
            {
                break;
            }
        }

        futurePoints.Clear();

        double futureLengthSimTime = SimulationManager.SecondsToSimTime(SimulationManager.FutureTrailLength);
        double endTime = currentSimTime + futureLengthSimTime;

        // Sample from current to furthest future
        for (double t = currentSimTime + SimulationManager.settings.samplingInterval; t <= endTime; t += SimulationManager.settings.samplingInterval)
        {
            if (SamplePositionAtTime(t, simulationPtr, out Vector3 position))
            {
                futurePoints.Add(new TrailPoint(position, t));
            }
            else
            {
                break;
            }
        }

    }

    private bool SamplePositionAtTime(double simTime, IntPtr simPtr, out Vector3 worldPosition)
    {
        worldPosition = Vector3.zero;
        if (simPtr == IntPtr.Zero) return false;

        // Check if this is a ship or body and use appropriate FFI call
        if (SimulationManager.data.HasShip(Id))
        {
            // Use ship FFI call for ships
            FfiVec3 outPosition, outVelocity;
            uint result = simulation_get_single_ship_position_and_velocity_at_time(
                simPtr,
                (ulong)Id,
                simTime,
                out outPosition,
                out outVelocity
            );

            if (result == 0) return false; // Failed to get position

            // Convert from AU to Unity world coordinates
            worldPosition = new Vector3(
                (float)(outPosition.x * SimulationManager.settings.worldScale),
                (float)(outPosition.y * SimulationManager.settings.worldScale),
                (float)(outPosition.z * SimulationManager.settings.worldScale)
            );

            return true;
        }
        else if (SimulationManager.data.HasBody(Id))
        {
            // For bodies, we need to use the celestial bodies FFI call
            // This is more complex as it returns all bodies at once
            // For now, we'll get all positions and find our body
            FfiVec3[] allPositions = new FfiVec3[SimulationManager.data.bodies.Count];
            ulong positionsCount = simulation_get_all_celestials_positions_at_time(
                simPtr,
                simTime,
                allPositions,
                (ulong)allPositions.Length
            );

            if (positionsCount == 0) return false;

            // Find our body in the data by index
            var bodyList = SimulationManager.data.bodies.ToList();
            for (int i = 0; i < bodyList.Count && i < allPositions.Length; i++)
            {
                if (bodyList[i].id == Id)
                {
                    worldPosition = new Vector3(
                        (float)(allPositions[i].x * SimulationManager.settings.worldScale),
                        (float)(allPositions[i].y * SimulationManager.settings.worldScale),
                        (float)(allPositions[i].z * SimulationManager.settings.worldScale)
                    );
                    return true;
                }
            }

            return false; // Body not found
        }

        return false; // Neither ship nor body
    }

    public void update_orbit(double currentSimTime, IntPtr simulationPtr)
    {
        // Zone 1: Extend past trail backwards from oldest point
        ExtendPastTrailBackwards(currentSimTime, simulationPtr);

        // Zone 2: Update current position and manage past/future boundary
        UpdateCurrentPosition(currentSimTime, simulationPtr);

        // Zone 3: Extend future trail forwards from furthest point
        ExtendFutureTrailForwards(currentSimTime, simulationPtr);

        // Clean up old points that exceed trail length limits
        CleanupOldPoints(currentSimTime);

        // Update predicted trajectory if ManeuverPlannerUI has one for this ship
        UpdatePredictedTrajectory();

        RefreshCustomRenderers();
    }

    /// <summary>
    /// Extend past trail backwards from oldest point - moved from OrbitManager.ExtendPastTrailBackwards()
    /// </summary>
    private void ExtendPastTrailBackwards(double currentSimTime, IntPtr simulationPtr)
    {
        if (pastPoints.Count == 0) return;

        // Find oldest time we currently have
        double oldestTime = pastPoints[0].time;
        double pastLimit = currentSimTime - SimulationManager.SecondsToSimTime(SimulationManager.PastTrailLength);

        // Query backwards until no more data or reach limit
        List<TrailPoint> newOldPoints = new List<TrailPoint>();

        for (double queryTime = oldestTime - SimulationManager.settings.samplingInterval;
             queryTime >= pastLimit;
             queryTime -= SimulationManager.settings.samplingInterval)
        {
            if (SamplePositionAtTime(queryTime, simulationPtr, out Vector3 position))
            {
                newOldPoints.Insert(0, new TrailPoint(position, queryTime));
            }
            else
            {
                break; // No more data available
            }
        }

        // Add new old points to beginning of past trail
        pastPoints.InsertRange(0, newOldPoints);
    }

    /// <summary>
    /// Update current position and manage past/future boundary - moved from OrbitManager.UpdateCurrentPosition()
    /// </summary>
    private void UpdateCurrentPosition(double currentSimTime, IntPtr simulationPtr)
    {
        // Add current position to end of past trail if we don't have it yet
        bool hasCurrentPosition = pastPoints.Count > 0 &&
                                 Math.Abs(pastPoints[pastPoints.Count - 1].time - currentSimTime) < SimulationManager.settings.samplingInterval * 0.5;

        if (!hasCurrentPosition)
        {
            if (SamplePositionAtTime(currentSimTime, simulationPtr, out Vector3 currentPos))
            {
                pastPoints.Add(new TrailPoint(currentPos, currentSimTime));
            }
        }

        // Move points from future to past that are now in the past
        while (futurePoints.Count > 0 && futurePoints[0].time <= currentSimTime)
        {
            var point = futurePoints[0];
            futurePoints.RemoveAt(0);
            pastPoints.Add(point);
        }
    }

    /// <summary>
    /// Extend future trail forwards from furthest point - moved from OrbitManager.ExtendFutureTrailForwards()
    /// </summary>
    private void ExtendFutureTrailForwards(double currentSimTime, IntPtr simulationPtr)
    {
        // Find furthest time we currently have
        double furthestTime = currentSimTime;
        if (futurePoints.Count > 0)
        {
            furthestTime = futurePoints[futurePoints.Count - 1].time;
        }

        double futureLimit = currentSimTime + SimulationManager.SecondsToSimTime(SimulationManager.FutureTrailLength);

        // Query forwards until no more data or reach limit
        for (double queryTime = furthestTime + SimulationManager.settings.samplingInterval;
             queryTime <= futureLimit;
             queryTime += SimulationManager.settings.samplingInterval)
        {
            if (SamplePositionAtTime(queryTime, simulationPtr, out Vector3 position))
            {
                futurePoints.Add(new TrailPoint(position, queryTime));
            }
            else
            {
                break; // No more data available
            }
        }
    }

    /// <summary>
    /// Cleanup old trail points - moved from OrbitManager.CleanupOldPoints()
    /// </summary>
    private void CleanupOldPoints(double currentSimTime)
    {
        // Remove past points that are too old
        double pastLimit = currentSimTime - SimulationManager.SecondsToSimTime(SimulationManager.PastTrailLength);
        while (pastPoints.Count > 0 && pastPoints[0].time < pastLimit)
        {
            pastPoints.RemoveAt(0);
        }

        // Remove future points that are too far
        double futureLimit = currentSimTime + SimulationManager.SecondsToSimTime(SimulationManager.FutureTrailLength);
        while (futurePoints.Count > 0 && futurePoints[futurePoints.Count - 1].time > futureLimit)
        {
            futurePoints.RemoveAt(futurePoints.Count - 1);
        }
    }

    /// <summary>
    /// Updates predicted trajectory visualization from ManeuverPlannerUI
    /// </summary>
    private void UpdatePredictedTrajectory()
    {
        // Find ManeuverPlannerUI in the scene
        var maneuverPlanner = FindFirstObjectByType<ManeuverPlannerUI>();

        if (maneuverPlanner != null && maneuverPlanner.GetSelectedShipId() == Id)
        {
            // This ship is selected in the maneuver planner
            Vector3[] predictedPoints = maneuverPlanner.GetCurrentPreviewTrajectory();

            if (predictedPoints != null && predictedPoints.Length > 1)
            {
                predictedRenderer.SetPoints(predictedPoints);
                predictedRenderer.showLine = true;
            }
            else
            {
                predictedRenderer.showLine = false;
            }
        }
        else
        {
            // Hide predicted trail if this ship is not selected or no planner found
            predictedRenderer.showLine = false;
        }
    }

    private void RefreshCustomRenderers()
    {

        if (pastPoints.Count > 1)
        {
            pastRenderer.SetPoints(pastPoints.Select(p => p.position).ToList());
            pastRenderer.showLine = true;
        }
        else
        {
            pastRenderer.showLine = false;
        }


        if (futurePoints.Count > 1)
        {
            futureRenderer.SetPoints(futurePoints.Select(p => p.position).ToList());
            futureRenderer.showLine = true;
        }
        else
        {
            futureRenderer.showLine = false;
        }
    }


}