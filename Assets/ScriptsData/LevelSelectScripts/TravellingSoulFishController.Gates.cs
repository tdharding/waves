using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gates that block souls. A gate across a river (an archway ticked Gate, Blocks Souls on) holds
/// every soul path through it: the soul juice draws up to just short of the gate and waits there,
/// and its fish gather behind it, until a gate puzzle opens the gate — then the juice draws on and
/// the fish follow. A Soul Fish Area pool's gate with Blocks Souls on keeps the pool's fish in
/// until it is opened (<see cref="PoolGateHolds"/>); off, they go once the soul juice reaches them.
/// </summary>
public partial class TravellingSoulFishController
{
    private class RouteGate
    {
        public string                  routeId;
        public LevelSelectSoulFishGate gate;
        public float                   holdArc;   // along the route: where the juice and fish wait
    }

    private readonly List<RouteGate> _routeGates = new List<RouteGate>();

    /// <summary>
    /// Where each route as swum first passes through each gate across a river that blocks souls.
    /// Called once the route shapes are built.
    /// </summary>
    private void FindRouteGates()
    {
        _routeGates.Clear();

        foreach (var gate in LevelSelectSoulFishGate.All)
        {
            if (gate == null || !gate.acrossRiver || !gate.blocksSouls) continue;

            Vector3 centre = gate.CrossCentreWorld;
            Vector3 along  = gate.CrossAlongWorld;
            float   reach  = gate.CrossHalfWidthWorld * 1.25f + 0.01f;
            int     found  = 0;

            foreach (var pair in _shapes)
            {
                var shape = pair.Value;
                var line  = shape.polyline;
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    float da = Vector3.Dot(Flat(line[i]     - centre), along);
                    float db = Vector3.Dot(Flat(line[i + 1] - centre), along);
                    if (da > 0f == db > 0f && da != 0f) continue;   // doesn't cross the gate's plane here

                    float   t     = Mathf.Abs(da - db) > 1e-8f ? da / (da - db) : 0f;
                    Vector3 cross = Vector3.Lerp(line[i], line[i + 1], t);
                    if (Flat(cross - centre).magnitude > reach) continue;   // crosses the plane elsewhere

                    float arc = Mathf.Lerp(shape.cumArc[i], shape.cumArc[i + 1], t);
                    _routeGates.Add(new RouteGate
                    {
                        routeId = pair.Key,
                        gate    = gate,
                        holdArc = Mathf.Max(0f, arc - 0.5f * shape.bandWidth),   // the front stays this side
                    });
                    found++;
                    break;
                }
            }

            Debug.Log($"[TravelFish] Gate '{gate.poolNodeId}' blocks souls — on {found} soul path(s), " +
                      (gate.HoldsSouls ? "shut." : "already open."), this);
        }
    }

    /// <summary>
    /// How far along a route its zone may draw while a gate across it is shut: just short of the
    /// nearest. None shut: as far as it is open.
    /// </summary>
    private float HeldGateArc(string routeId)
    {
        float arc = float.MaxValue;
        foreach (var held in _routeGates)
            if (held.routeId == routeId && held.holdArc < arc && held.gate != null && held.gate.HoldsSouls)
                arc = held.holdArc;
        return arc;
    }

    /// <summary>
    /// Whether a Soul Fish Area pool's gate still keeps its fish in: it blocks souls and hasn't
    /// been opened.
    /// </summary>
    private bool PoolGateHolds(string poolNodeId)
    {
        var pool = designerData.PoolAt(poolNodeId);
        bool blocks = pool == null || pool.gateBlocksSouls;
        return blocks && !SoulJourneyData.IsGateOpen(poolNodeId);
    }
}
