using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Needs Event / Triggers Event on soul path destinations that aren't stop off points (those are
/// in TravellingSoulFishController.Stops.cs). A destination with a Needs Event holds its path's soul
/// juice there — the juice draws up to it and waits, and the fish gather behind the front — until
/// the Event is triggered. One with a Triggers Event fires it when the soul juice reaches it.
/// Events are saved, so the map loads that way.
/// </summary>
public partial class TravellingSoulFishController
{
    private class RouteDestinationEvent
    {
        public string routeId;
        public int    pointIndex;      // into the route's points (as swum)
        public string nodeId;
        public string needsEvent    = "";
        public string triggersEvent = "";
        public float  arc;             // along the route: the destination — the juice waits / fires here
        public bool   fires;           // this route's own destination, so it is this route's to trigger
        public bool   eventTriggered;
        public bool   wasHeld;

        public bool Held => !string.IsNullOrEmpty(needsEvent) && !EventProgress.IsTriggered(needsEvent);
    }

    private readonly List<RouteDestinationEvent> _destinationEvents = new List<RouteDestinationEvent>();

    /// <summary>
    /// Every destination with a Needs or Triggers Event on every route as swum, stop off points
    /// left to their own code. A Soul Fish Area pool's path carries on the soul juice path's own
    /// destinations past its join: it waits at them too, but only the soul juice path fires them.
    /// Called once the stops are found.
    /// </summary>
    private void FindDestinationEvents()
    {
        _destinationEvents.Clear();

        foreach (var route in _routes)
        {
            if (route == null || !_shapes.TryGetValue(route.routeId, out var shape)) continue;
            if (shape.cumArc.Count == 0) continue;

            int ownPoints = _fishPaths.TryGetValue(route.routeId, out var fishPath) ? fishPath.ownPoints : int.MaxValue;

            for (int i = 0; i < route.points.Count && i < shape.pointIndex.Count; i++)
            {
                var point = route.points[i];
                if (point == null) continue;
                if (string.IsNullOrEmpty(point.needsEvent) && string.IsNullOrEmpty(point.triggersEvent)) continue;
                if (IsRouteStop(route.routeId, i)) continue;

                float arc = shape.cumArc[Mathf.Clamp(shape.pointIndex[i], 0, shape.cumArc.Count - 1)];

                // A level: wait just short of it, so the fish don't swim on in while it holds.
                if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Arena)
                    arc = Mathf.Max(0f, arc - 0.5f * shape.bandWidth);

                var destination = new RouteDestinationEvent
                {
                    routeId       = route.routeId,
                    pointIndex    = i,
                    nodeId        = point.nodeId,
                    needsEvent    = point.needsEvent ?? "",
                    triggersEvent = point.triggersEvent ?? "",
                    arc           = arc,
                    fires         = i < ownPoints,
                };
                _destinationEvents.Add(destination);

                Debug.Log($"[TravelFish] Route '{route.displayName}': destination {i + 1} ('{point.nodeId}') at " +
                          $"{arc:F1}m along — " +
                          (string.IsNullOrEmpty(destination.needsEvent)
                              ? "doesn't wait"
                              : $"waits for Event '{destination.needsEvent}' " +
                                $"({(destination.Held ? "not yet" : "already triggered")})") +
                          (destination.fires && !string.IsNullOrEmpty(destination.triggersEvent)
                              ? $", triggers Event '{destination.triggersEvent}' when the soul juice reaches it."
                              : "."), this);
            }
        }
    }

    private bool IsRouteStop(string routeId, int pointIndex)
    {
        foreach (var stop in _stops)
            if (stop.routeId == routeId && stop.pointIndex == pointIndex) return true;
        return false;
    }

    /// <summary>
    /// How far along a route its zone may draw while a destination on it waits for its Needs Event:
    /// up to the nearest. None waiting: as far as it is open.
    /// </summary>
    private float HeldDestinationArc(string routeId)
    {
        float arc = float.MaxValue;
        foreach (var destination in _destinationEvents)
            if (destination.routeId == routeId && destination.arc < arc && destination.Held) arc = destination.arc;
        return arc;
    }

    /// <summary>Each frame, after the zones' fronts move: fires each destination the soul juice has reached.</summary>
    private void AdvanceDestinationEvents()
    {
        foreach (var destination in _destinationEvents)
        {
            bool open    = _zoneHeads.TryGetValue(destination.routeId, out float head);
            bool reached = open && head >= destination.arc - 0.001f;
            bool held    = destination.Held;

            if (destination.wasHeld && !held)
                Debug.Log($"[TravelFish] Destination '{destination.nodeId}' released (Event " +
                          $"'{destination.needsEvent}' triggered) — soul juice and fish going on.", this);
            destination.wasHeld = held;

            if (!reached || destination.eventTriggered || !destination.fires ||
                string.IsNullOrEmpty(destination.triggersEvent)) continue;

            destination.eventTriggered = true;
            EventProgress.Trigger(destination.triggersEvent, $"the soul juice reaching destination '{destination.nodeId}'");
        }
    }
}
