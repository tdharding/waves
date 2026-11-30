using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Soul path stop off points. A pool destination on a soul juice path ticked Stop Off Point holds
/// the soul juice and its fish until its Release Criteria is met — for now, a locked arena door
/// being unlocked (Door Unlock).
///
/// Until then the soul juice comes in to the pool, goes right round its ring and holds there, and
/// every fish on the path — the rescued fish from Soul Fish Area pools that joined it before the
/// stop — circles the ring. Once the juice has gone right round, E at the locked door unlocks it
/// (<see cref="LevelSelectDoorUnlockInteract"/>): the juice draws on out of the pool, each fish
/// leaves the ring as it passes the way out, and the door lets the boat in. Saved, as the door
/// being unlocked, so the map loads that way.
/// </summary>
public partial class TravellingSoulFishController
{
    private class RouteStop
    {
        public string routeId;
        public int    pointIndex;     // into the route's points (as swum)
        public string poolNodeId;

        // The door that releases it. No door chosen: it holds for good. A door that isn't ticked
        // Locked counts as already unlocked.
        public string levelID;
        public int    entrance = -1;
        public bool   doorLocked;
        public string doorLabel = "(no door)";

        public Vector3 centre;
        public float   poolRadius;
        public float   islandRadius;
        public float   ringRadius;    // the ring the juice goes round and the fish circle on
        public float   bandWidth;

        public float holdArc;         // along the route: where it joins the ring — the juice and fish wait here
        public float leaveArc;        // along the route: where it leaves the ring, on its way out
        public float joinAngle;       // radians round the pool
        public float leaveAngle;
        public float dir = 1f;        // the way round the route goes: +1 anticlockwise from above

        // Whether this route's soul juice is drawn here (a soul juice path) and so draws the ring.
        // A Soul Fish Area pool's path past its join is the soul juice path's to draw.
        public bool drawsRing;

        // The ring, from where the route joins it right round and back there, with the distance
        // round to each point. How far round the juice has gone; -1 = not looked at yet.
        public readonly List<Vector3> ring    = new List<Vector3>();
        public readonly List<float>   ringArc = new List<float>();
        public float ringHead = -1f;

        public bool wasHeld;

        // The Event (EventLibrary id) this stop triggers once the soul juice has gone right round
        // its ring — the stop off point's Triggers Event. Empty = none.
        public string triggersEvent = "";
        public bool   eventTriggered;

        public float RingLength => ringArc.Count > 0 ? ringArc[ringArc.Count - 1] : 0f;
        public bool  RingDone   => RingLength > 0f && ringHead >= RingLength - 0.001f;

        public bool Held
        {
            get
            {
                if (string.IsNullOrEmpty(levelID)) return true;
                return doorLocked && !SoulJourneyData.IsDoorUnlocked(levelID, entrance);
            }
        }

        public Vector3 RingPoint(float round)
        {
            float a = joinAngle + dir * round / Mathf.Max(ringRadius, 0.0001f);
            return new Vector3(centre.x + Mathf.Cos(a) * ringRadius, centre.y,
                               centre.z + Mathf.Sin(a) * ringRadius);
        }
    }

    private readonly List<RouteStop> _stops = new List<RouteStop>();

    // A soul circling a stop off point, by identity, with where round the ring it has got to.
    private class CirclingSoul
    {
        public RouteStop stop;
        public float     angle;
    }

    private readonly Dictionary<int, CirclingSoul> _circling = new Dictionary<int, CirclingSoul>();

    // Most sides a stop off point's ring is drawn with; fewer on a small ring.
    private const int MaxStopRingSides = 24;

    // ─────────────────────────────────────────────
    // FINDING THEM
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every stop off point on every route as swum — a soul juice path's own, and the same points
    /// carried on in each Soul Fish Area pool's path past its join, so its fish stop there too.
    /// Called once the route shapes are built and before they are packed.
    /// </summary>
    private void FindRouteStops(RiverPoolMesh[] pools)
    {
        _stops.Clear();
        _circling.Clear();

        foreach (var route in _routes)
        {
            if (route == null || !_shapes.TryGetValue(route.routeId, out var shape)) continue;

            for (int i = 0; i < route.points.Count; i++)
            {
                var point = route.points[i];
                if (point == null || !point.stop) continue;

                var node = designerData.nodes.Find(n => n != null && n.id == point.nodeId);
                if (designerData.PoolAt(point.nodeId) == null || node == null)
                {
                    Debug.LogWarning($"[TravelFish] Route '{route.displayName}': point {i + 1} is a stop off point " +
                                     "but isn't a pool — ignored.", this);
                    continue;
                }
                if (!NearestPool(pools, node.worldPosition, out var record))
                {
                    Debug.LogWarning($"[TravelFish] Route '{route.displayName}': stop off point on pool " +
                                     $"'{point.nodeId}' has no generated pool there — Generate in the Level Select " +
                                     "Designer. Ignored.", this);
                    continue;
                }
                if (i >= shape.pointIndex.Count || shape.polyline.Count == 0) continue;

                float scale = Mathf.Abs(record.transform.lossyScale.x);
                var   stop  = new RouteStop
                {
                    routeId      = route.routeId,
                    pointIndex   = i,
                    poolNodeId   = point.nodeId,
                    triggersEvent = point.triggersEvent ?? "",
                    centre       = record.transform.position,
                    poolRadius   = record.poolRadius * scale,
                    islandRadius = Mathf.Min(record.poolRadius, record.islandRadius) * scale,
                    bandWidth    = shape.bandWidth,
                };
                stop.ringRadius = stop.islandRadius > 0f
                    ? record.ChannelRadius * scale
                    : 0.5f * stop.poolRadius;   // an open bowl: round its middle

                ResolveStopDoor(route, point, stop);
                PlaceStop(route, shape, stop);

                stop.drawsRing = shape.DrawnLength >= stop.holdArc - 0.001f;
                if (stop.drawsRing) BuildStopRing(stop);

                _stops.Add(stop);
                Debug.Log($"[TravelFish] Route '{route.displayName}': stop off point on pool '{stop.poolNodeId}', " +
                          $"released by {stop.doorLabel} — holds {stop.holdArc:F1}m along, leaves the ring at " +
                          $"{stop.leaveArc:F1}m, ring r {stop.ringRadius:F2}" +
                          (stop.drawsRing ? $" ({stop.ring.Count} points)." : " (its fish only)."));
            }
        }
    }

    /// <summary>Which door releases the stop, from its Release Criteria.</summary>
    private void ResolveStopDoor(LevelSelectDesignerData.SoulRoute route,
                                 LevelSelectDesignerData.SoulRoutePoint point, RouteStop stop)
    {
        if (point.releaseCriteria != LevelSelectDesignerData.SoulRoutePoint.ReleaseCriteria.DoorUnlock) return;

        var arena = designerData.arenas.Find(a => a != null && a.nodeId == point.releaseDoorArena);
        if (arena?.gridData == null || string.IsNullOrEmpty(arena.gridData.levelID) || point.releaseDoorEntrance < 0)
        {
            Debug.LogWarning($"[TravelFish] Route '{route.displayName}': stop off point on pool '{point.nodeId}' has " +
                             "no door to wait for — its soul juice and fish hold there for good. Choose a Door in " +
                             "the Souls tool.", this);
            return;
        }

        stop.levelID    = arena.gridData.levelID;
        stop.entrance   = point.releaseDoorEntrance;
        stop.doorLocked = arena.IsDoorLocked(point.releaseDoorEntrance);
        stop.doorLabel  = $"door {stop.entrance} of '{stop.levelID}'";

        if (!stop.doorLocked)
            Debug.LogWarning($"[TravelFish] Route '{route.displayName}': stop off point on pool '{point.nodeId}' waits " +
                             $"for {stop.doorLabel}, which isn't ticked Locked — so it doesn't hold.", this);
    }

    /// <summary>
    /// Where along the route it joins the pool's ring and where it leaves it, round from the stop
    /// point's own place on the line (the middle of its way round the pool), and which way round
    /// it goes.
    /// </summary>
    private static void PlaceStop(LevelSelectDesignerData.SoulRoute route, RouteShape shape, RouteStop stop)
    {
        var   line   = shape.polyline;
        int   v      = Mathf.Clamp(shape.pointIndex[stop.pointIndex], 0, line.Count - 1);
        float tol    = Mathf.Max(0.03f, stop.ringRadius * 0.03f);
        bool  island = stop.islandRadius > 0f;

        bool OnRing(int k)
        {
            float d = Flat(line[k] - stop.centre).magnitude;
            return island ? Mathf.Abs(d - stop.ringRadius) <= tol : d <= stop.ringRadius + tol;
        }

        int join = v, leave = v;
        if (OnRing(v))
        {
            while (join > 0 && OnRing(join - 1)) join--;
            while (leave < line.Count - 1 && OnRing(leave + 1)) leave++;
        }
        else
        {
            Debug.LogWarning($"[TravelFish] Route '{route.displayName}': the stop off point on pool '{stop.poolNodeId}' " +
                             "isn't on the pool's ring as the route swims it — holding at the point itself.");
        }

        stop.holdArc    = shape.cumArc[join];
        stop.leaveArc   = shape.cumArc[leave];
        stop.joinAngle  = AngleRound(stop.centre, line[join]);
        stop.leaveAngle = AngleRound(stop.centre, line[leave]);

        if (leave > join)
        {
            float step = Mathf.DeltaAngle(stop.joinAngle * Mathf.Rad2Deg, AngleRound(stop.centre, line[join + 1]) * Mathf.Rad2Deg);
            stop.dir = step >= 0f ? 1f : -1f;
        }

        stop.centre.y = line[join].y;
    }

    // The ring right round from where the route joins it, closed back there — sides enough to keep
    // within the zone's packing tolerance of the circle.
    private static void BuildStopRing(RouteStop stop)
    {
        stop.ring.Clear();
        stop.ringArc.Clear();
        float r = stop.ringRadius;
        if (r <= 0f) return;

        float step  = 2f * Mathf.Acos(Mathf.Clamp(1f - MinZoneTolerance / r, -1f, 1f));
        int   sides = Mathf.Clamp(Mathf.CeilToInt(2f * Mathf.PI / Mathf.Max(step, 0.0001f)), 12, MaxStopRingSides);

        float full = 2f * Mathf.PI * r;
        for (int i = 0; i <= sides; i++)
        {
            float round = full * i / sides;
            stop.ring.Add(stop.RingPoint(round));
            stop.ringArc.Add(round);
        }
    }

    /// <summary>The zone points every stop's ring can take, kept out of the routes' budget.</summary>
    private int StopRingPoints()
    {
        int points = 0;
        foreach (var stop in _stops)
            if (stop.drawsRing && stop.ring.Count > 0) points += stop.ring.Count + 1;
        return points;
    }

    // ─────────────────────────────────────────────
    // HOLDING
    // ─────────────────────────────────────────────

    /// <summary>
    /// How far along a route its zone may draw while a stop off point on it holds: where it joins
    /// that pool's ring. No stop holding: as far as it is open.
    /// </summary>
    private float HeldStopArc(string routeId)
    {
        float arc = float.MaxValue;
        foreach (var stop in _stops)
            if (stop.routeId == routeId && stop.holdArc < arc && stop.Held) arc = stop.holdArc;
        return arc;
    }

    /// <summary>
    /// Each frame, after the zones' fronts move: the juice goes round each stop's ring once it has
    /// reached it, and a stop just released sends its route's front on to where it leaves the ring
    /// — the ring already covers the way round — to draw on out of the pool from there.
    /// </summary>
    private void AdvanceRouteStops()
    {
        float step = Mathf.Max(zoneDrawSpeed, 0.01f) * Time.deltaTime;

        foreach (var stop in _stops)
        {
            bool  held    = stop.Held;
            bool  open    = _zoneHeads.TryGetValue(stop.routeId, out float head);
            bool  reached = open && head >= stop.holdArc - 0.001f;

            if (stop.drawsRing)
            {
                // Already there as the map loads: drawn round at once, like the routes.
                if (stop.ringHead < 0f)
                    stop.ringHead = reached ? stop.RingLength : 0f;
                else if (reached)
                    stop.ringHead = Mathf.MoveTowards(stop.ringHead, stop.RingLength, step);

                if (stop.RingDone && !stop.eventTriggered && !string.IsNullOrEmpty(stop.triggersEvent))
                {
                    stop.eventTriggered = true;
                    EventProgress.Trigger(stop.triggersEvent, $"the stop off point on pool '{stop.poolNodeId}'");
                }
            }

            if (stop.wasHeld && !held && reached && head < stop.leaveArc)
            {
                _zoneHeads[stop.routeId] = stop.leaveArc;
                Debug.Log($"[TravelFish] Stop off point on pool '{stop.poolNodeId}' released ({stop.doorLabel} " +
                          "unlocked) — soul juice and fish going on.", this);
            }

            stop.wasHeld = held;
        }
    }

    /// <summary>
    /// For a Soul Fish Area pool's path: once the soul juice path it joins has come up to a stop
    /// off point that holds, its own line's hold at that same pool — or -1. The two lines are
    /// measured apart, so the distance carried over from the soul juice path can land a hair short
    /// of the hold, and the fish would wait there forever instead of circling.
    /// </summary>
    private float JuiceAtStopArc(string routeId, SoulFishPath path)
    {
        float juice = JuiceHead(path);
        float best  = -1f, bestGap = float.MaxValue;

        foreach (var juiceStop in _stops)
        {
            if (juiceStop.routeId != path.joinsRouteId || !juiceStop.Held) continue;
            if (juice < juiceStop.holdArc - 0.001f) continue;

            // Its own stop at that pool — the one nearest where the soul juice path says it is.
            float carried = path.joinArc + juiceStop.holdArc - path.joinedArcAtJoin;
            foreach (var own in _stops)
            {
                if (own.routeId != routeId || own.poolNodeId != juiceStop.poolNodeId || !own.Held) continue;
                float gap = Mathf.Abs(own.holdArc - carried);
                if (gap < bestGap) { bestGap = gap; best = own.holdArc; }
            }
        }
        return best;
    }

    /// <summary>
    /// Whether the soul juice has gone right round a stop off point waiting for this door — the
    /// door can only be unlocked from then on.
    /// </summary>
    public bool DoorReady(string levelID, int entranceIndex)
    {
        foreach (var stop in _stops)
            if (stop.drawsRing && stop.RingDone && stop.levelID == levelID && stop.entrance == entranceIndex)
                return true;
        return false;
    }

    // ─────────────────────────────────────────────
    // FISH ROUND THE RING
    // ─────────────────────────────────────────────

    /// <summary>
    /// A soul at a stop off point that holds circles its ring instead of swimming on, and once the
    /// stop is released goes on circling until it passes the way out, then swims on from there.
    /// True while it circles — the caller moves it no further this frame.
    /// </summary>
    private bool CirclingAtStop(SoulJourneyEntry entry)
    {
        if (_circling.TryGetValue(entry.identity, out var circling))
        {
            var stop = circling.stop;
            if (stop.routeId != entry.routeId)
            {
                _circling.Remove(entry.identity);
                return false;
            }

            StopLane(stop, entry.identity, out float lane, out _, out _, out _, out _);
            float turn = swimSpeed / Mathf.Max(0.05f * stop.poolRadius, lane);
            circling.angle += stop.dir * turn * Time.deltaTime;

            if (stop.Held) return true;

            // Released: off the ring just after passing the way out, going round its way.
            float past = Mathf.DeltaAngle(stop.leaveAngle * Mathf.Rad2Deg, circling.angle * Mathf.Rad2Deg) * stop.dir;
            if (past < 0f || past > MouthWindowDegrees) return true;

            _circling.Remove(entry.identity);
            PlaceOnRoute(entry, stop.leaveArc);
            return true;
        }

        var holding = StopHolding(entry);
        if (holding == null) return false;

        Vector3 at = TryWorldPose(entry, out Vector3 position, out _) ? position : holding.RingPoint(0f);
        _circling[entry.identity] = new CirclingSoul { stop = holding, angle = AngleRound(holding.centre, at) };
        Debug.Log($"[TravelFish] Soul #{entry.identity} reached the stop off point on pool '{holding.poolNodeId}' " +
                  $"({RouteArc(entry):F2}m along, holds at {holding.holdArc:F2}m) — circling.", this);
        return true;
    }

    // A stop that holds and that this soul has reached — swum up to where its route joins the ring
    // (or already between there and where it leaves it).
    private RouteStop StopHolding(SoulJourneyEntry entry)
    {
        if (_stops.Count == 0 || string.IsNullOrEmpty(entry.routeId)) return null;

        float arc = -1f;
        foreach (var stop in _stops)
        {
            if (stop.routeId != entry.routeId) continue;
            if (arc < 0f) arc = RouteArc(entry);
            if (arc >= stop.holdArc - 0.01f && arc <= stop.leaveArc + 0.01f && stop.Held) return stop;
        }
        return null;
    }

    // Puts a soul back on its route <paramref name="arc"/> along it, on whichever leg that is in.
    private void PlaceOnRoute(SoulJourneyEntry entry, float arc)
    {
        if (!_shapes.TryGetValue(entry.routeId, out var shape)) return;

        for (int leg = Mathf.Max(entry.legIndex, 0); leg < shape.pointIndex.Count; leg++)
        {
            if (!TryLegBounds(shape, leg, out int from, out int to)) continue;
            if (arc > shape.cumArc[to] + 0.0001f) continue;

            float length = shape.cumArc[to] - shape.cumArc[from];
            if (leg != entry.legIndex) SoulJourneyData.EnterLeg(entry.identity, leg);
            SoulJourneyData.Advance(entry.identity, length > 0.0001f ? (arc - shape.cumArc[from]) / length : 1f);
            return;
        }
    }

    /// <summary>Where a soul circling a stop off point is drawn, if it is circling one.</summary>
    private bool TryStopPose(SoulJourneyEntry entry, out Vector3 position, out float heading)
    {
        position = Vector3.zero;
        heading  = 0f;
        if (!_circling.TryGetValue(entry.identity, out var circling)) return false;

        var stop = circling.stop;
        StopLane(stop, entry.identity, out float lane, out float sway, out float lo, out float outer, out float drift);
        float radius = Mathf.Clamp(lane + Mathf.Sin(Time.time * 0.7f + drift) * sway, lo, outer);
        float a      = circling.angle;

        position = new Vector3(stop.centre.x + Mathf.Cos(a) * radius, stop.centre.y,
                               stop.centre.z + Mathf.Sin(a) * radius);
        heading  = stop.dir > 0f ? Mathf.Atan2(-Mathf.Sin(a), Mathf.Cos(a))
                                 : Mathf.Atan2(Mathf.Sin(a), -Mathf.Cos(a));
        return true;
    }

    /// <summary>
    /// Each soul's own lane round a stop's ring, seeded off its identity, as a Soul Fish Area's
    /// fish keep theirs: inside the band round the ring and inside the water, drifting gently in
    /// and out of it.
    /// </summary>
    private void StopLane(RouteStop stop, int identity, out float lane, out float sway, out float lo,
                          out float outer, out float drift)
    {
        float half  = Mathf.Max(fishSize, 0.0001f) * 0.5f;
        float width = Mathf.Max(ZoneLook().width, 0.0001f);

        outer = Mathf.Max(0.0001f, stop.poolRadius - half);
        float inner    = stop.islandRadius > 0f ? Mathf.Min(stop.islandRadius + half, outer) : 0f;
        float bandHalf = Mathf.Max(0f, stop.bandWidth * width - half);
        outer = Mathf.Max(inner, Mathf.Min(outer, stop.ringRadius + bandHalf));
        inner = Mathf.Min(outer, Mathf.Max(inner, stop.ringRadius - bandHalf));

        var   rng  = new System.Random(identity * 7919 + 17);
        float pick = (float)rng.NextDouble();
        rng.NextDouble();
        drift = (float)rng.NextDouble() * Mathf.PI * 2f;

        lane = Mathf.Lerp(inner, outer, Mathf.Lerp(0.15f, 0.85f, pick));
        sway = 0.12f * (outer - inner);
        lo   = inner;
    }

    // ─────────────────────────────────────────────
    // DRAWING THE RING
    // ─────────────────────────────────────────────

    /// <summary>Each stop's ring, as far round as the juice has gone, into the zone's points.</summary>
    private void PackStopRings(ref int count, ref bool overflow)
    {
        foreach (var stop in _stops)
        {
            if (!stop.drawsRing || stop.ringHead <= 0f || stop.ring.Count < 2) continue;

            float head  = Mathf.Min(stop.ringHead, stop.RingLength);
            int   start = count;
            for (int i = 0; i < stop.ring.Count && stop.ringArc[i] < head; i++)
            {
                if (count >= MaxZonePoints) { overflow = true; break; }
                ZoneBuffer[count++] = ZonePoint(stop.ring[i], stop.bandWidth, stop.holdArc + stop.ringArc[i]);
            }

            // The front, exactly where it has gone round to.
            if (count < MaxZonePoints)
                ZoneBuffer[count++] = ZonePoint(stop.RingPoint(head), stop.bandWidth, stop.holdArc + head);
            else
                overflow = true;

            if (count > start) ZoneBuffer[count - 1].w = -ZoneBuffer[count - 1].w;
        }
    }

    // ─────────────────────────────────────────────
    // LOCKED DOORS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every arena door ticked Locked in the designer: registered so its entry trigger lets nothing
    /// in, with an E point stood at the trigger to unlock it. Needs the entry triggers and the
    /// stops found first.
    /// </summary>
    private void SetUpDoorLocks()
    {
        LevelSelectDoorLocks.Clear();
        if (designerData.arenas == null) return;

        int count = 0;
        foreach (var arena in designerData.arenas)
        {
            if (arena?.gridData == null || arena.doorLocks == null) continue;
            string levelID = arena.gridData.levelID;
            if (string.IsNullOrEmpty(levelID)) continue;

            foreach (var doorLock in arena.doorLocks)
            {
                if (doorLock == null || !doorLock.locked) continue;

                LevelSelectDoorLocks.Register(levelID, doorLock.entranceIndex);
                count++;

                bool unlocked   = SoulJourneyData.IsDoorUnlocked(levelID, doorLock.entranceIndex);
                bool needsEvent = !string.IsNullOrEmpty(doorLock.needsEvent);
                if (!needsEvent && !_stops.Exists(s => s.drawsRing && s.levelID == levelID && s.entrance == doorLock.entranceIndex) &&
                    !unlocked)
                    Debug.LogWarning($"[DoorLock] Door {doorLock.entranceIndex} of '{levelID}' is locked, but no soul " +
                                     "path stop off point waits for it — it can never be unlocked. Choose it as a " +
                                     "stop's Door in the Souls tool.", this);

                EntryTrigger trigger = null;
                if (_entryTriggers.TryGetValue(levelID, out var triggers))
                    trigger = triggers.Find(t => t.enter != null && t.enter.entranceIndex == doorLock.entranceIndex);
                if (trigger == null)
                {
                    Debug.LogWarning($"[DoorLock] Door {doorLock.entranceIndex} of '{levelID}' is locked, but no entry " +
                                     "trigger for that door is in the scene — nowhere to unlock it from.", this);
                    continue;
                }

                // Built switched off so the point never wakes without its action beside it.
                var go = new GameObject($"DoorLock {doorLock.entranceIndex}");
                go.SetActive(false);
                go.transform.SetParent(trigger.enter.transform, false);
                if (trigger.colliders.Length > 0) go.transform.position = trigger.colliders[0].bounds.center;

                var point = go.AddComponent<LevelSelectInteractPoint>();
                point.prompt = doorLock.prompt;
                point.radius = doorLock.radius;
                point.triggersEvent = doorLock.triggersEvent ?? "";

                var action = go.AddComponent<LevelSelectDoorUnlockInteract>();
                action.levelID       = levelID;
                action.entranceIndex = doorLock.entranceIndex;
                action.needsEvent    = doorLock.needsEvent ?? "";
                action.cinematic     = doorLock.unlockCinematic ? doorLock.unlockCinematicPreset : null;

                go.SetActive(true);
            }
        }

        if (count > 0)
            Debug.Log($"[DoorLock] {count} locked door(s) set up.");
    }

    // ─────────────────────────────────────────────
    // HELPERS
    // ─────────────────────────────────────────────

    private static float AngleRound(Vector3 centre, Vector3 p) => Mathf.Atan2(p.z - centre.z, p.x - centre.x);

    private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
}
