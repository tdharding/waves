using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Soul routes through lakes. A lake has no river through it, so inside one a route's points are
/// free — dropped anywhere on the water, each with its own Curve, as the Grid Designer's soul
/// zones were on open water. A route comes into a lake by one river mouth and leaves by another,
/// found for it: from the river it is on, the mouth nearest along the rivers.
///
/// A freestanding structure with a lollipop tower on top can be a point too: the route goes round
/// a ring about the tower (its Ring Radius), and as a stop off point the soul juice and fish hold
/// on that ring until its Needs Event, as at a pool.
///
/// Both kinds carry an id of their own in <see cref="SoulRoutePoint.nodeId"/>, so a route's walk
/// (<see cref="BuildSoulRouteNodeIds(SoulRoute)"/>) names them like nodes and
/// <see cref="NodeWorldPosition"/> answers for them.
/// </summary>
public partial class LevelSelectDesignerData
{
    /// <summary>What a lake point's id starts with; the rest is its own short id.</summary>
    public const string LakeRoutePointPrefix = "@lakept:";

    /// <summary>What a tower point's id starts with; the rest is the structure's id.</summary>
    public const string TowerRoutePointPrefix = "@tower:";

    public static bool IsLakeRoutePointId(string id)  => id != null && id.StartsWith(LakeRoutePointPrefix);
    public static bool IsTowerRoutePointId(string id) => id != null && id.StartsWith(TowerRoutePointPrefix);

    /// <summary>A lake point or a tower point — one standing free of the rivers.</summary>
    public static bool IsFreeRoutePointId(string id) => IsLakeRoutePointId(id) || IsTowerRoutePointId(id);

    public static string TowerRoutePointId(string structureId) => TowerRoutePointPrefix + structureId;

    public static string NewLakeRoutePointId()
        => LakeRoutePointPrefix + System.Guid.NewGuid().ToString("N").Substring(0, 8);

    /// <summary>The freestanding structure by id, or null.</summary>
    public DesignerStructure StructureById(string structureId)
    {
        if (string.IsNullOrEmpty(structureId) || structures == null) return null;
        return structures.Find(s => s != null && s.structureId == structureId);
    }

    /// <summary>True when the structure has a lollipop tower on top — one a route can go round.</summary>
    public static bool IsLollipopTower(DesignerStructure s) => s != null && s.top == StructureTop.Lollipop;

    /// <summary>The route point carrying a lake point's id, from whichever route holds it, or null.</summary>
    public SoulRoutePoint LakeRoutePoint(string id)
    {
        if (!IsLakeRoutePointId(id) || soulRoutes == null) return null;
        foreach (var route in soulRoutes)
        {
            if (route?.points == null) continue;
            foreach (var point in route.points)
                if (point != null && point.nodeId == id) return point;
        }
        return null;
    }

    /// <summary>The structure a tower point goes round, or null.</summary>
    public DesignerStructure TowerOfRoutePoint(string id)
        => IsTowerRoutePointId(id) ? StructureById(id.Substring(TowerRoutePointPrefix.Length)) : null;

    /// <summary>
    /// Where a lake point or tower point stands: on the map where it was put, at its lake's rim
    /// height (the height the lake's outline nodes stand at). False for any other id.
    /// </summary>
    public bool FreeRoutePointPosition(string id, out Vector3 position)
    {
        position = Vector3.zero;
        Vector2 xz;

        if (IsLakeRoutePointId(id))
        {
            var point = LakeRoutePoint(id);
            if (point == null) return false;
            xz = point.lakePositionXZ;
        }
        else if (IsTowerRoutePointId(id))
        {
            var tower = TowerOfRoutePoint(id);
            if (tower == null) return false;
            xz = tower.positionXZ;
        }
        else return false;

        var lake = LakeOfRouteId(id);
        position = new Vector3(xz.x, lake != null ? lake.height : canvasWorldY, xz.y);
        return true;
    }

    /// <summary>
    /// The lake a route id stands in: a lake point's own lake, the lake a tower stands in, or the
    /// lake whose outline a node is on. Null for anything else.
    /// </summary>
    public DesignerLake LakeOfRouteId(string id)
    {
        if (IsLakeRoutePointId(id))
        {
            var point = LakeRoutePoint(id);
            if (point == null) return null;
            var p = point.lakePositionXZ;
            return LakeById(point.lakeId) ?? LakeAt(new Vector3(p.x, 0f, p.y));
        }
        if (IsTowerRoutePointId(id))
        {
            var tower = TowerOfRoutePoint(id);
            return tower != null ? LakeAt(new Vector3(tower.positionXZ.x, 0f, tower.positionXZ.y)) : null;
        }
        return LakeOfNode(id);
    }

    /// <summary>
    /// True when the step between two neighbouring ids of a route's walk crosses a lake's open
    /// water rather than running along a river: either is a lake or tower point, or both are
    /// nodes on the same lake's outline.
    /// </summary>
    public bool IsLakeRouteStep(string a, string b)
    {
        if (IsFreeRoutePointId(a) || IsFreeRoutePointId(b)) return true;
        var lake = LakeOfNode(a);
        return lake != null && lake == LakeOfNode(b);
    }

    /// <summary>A lake's outline nodes that a river starts or ends on — its mouths.</summary>
    private List<string> LakeMouths(RiverGraph graph, DesignerLake lake)
    {
        var mouths = new List<string>();
        if (lake?.outline == null) return mouths;
        foreach (var n in lake.outline)
            if (n != null && graph.HasRiver(n.nodeId)) mouths.Add(n.nodeId);
        return mouths;
    }

    /// <summary>
    /// The ids strictly between two route points, into <paramref name="ids"/> (null: only asks).
    /// Along the rivers between two river points; nothing between two points of one lake (the
    /// route crosses the water); and into or out of a lake, the river to the mouth nearest along
    /// the rivers, then that mouth. False when no way joins them.
    /// </summary>
    private bool FillRouteStep(RiverGraph graph, List<string> ids, string from, string to)
    {
        bool fromFree = IsFreeRoutePointId(from), toFree = IsFreeRoutePointId(to);
        var  fromLake = fromFree ? LakeOfRouteId(from) : null;
        var  toLake   = toFree   ? LakeOfRouteId(to)   : null;

        if (!fromFree && !toFree)
        {
            var lake = LakeOfNode(from);
            if (lake != null && lake == LakeOfNode(to)) return true;   // mouth to mouth, across the water

            var between = graph.NodesBetween(from, to);
            if (between == null) return false;
            ids?.AddRange(between);
            return true;
        }

        // A free point on no lake (its lake gone, or dragged off it) joins nothing.
        if ((fromFree && fromLake == null) || (toFree && toLake == null)) return false;

        if (fromFree && toFree && fromLake == toLake) return true;

        // Into a lake straight from one of its own outline nodes, or out of it onto one.
        if (!fromFree && toLake != null && LakeOfNode(from) == toLake) return true;
        if (!toFree && fromLake != null && LakeOfNode(to) == fromLake) return true;

        var exits   = fromFree ? LakeMouths(graph, fromLake) : new List<string> { from };
        var entries = toFree   ? LakeMouths(graph, toLake)   : new List<string> { to };

        string bestExit = null, bestEntry = null;
        List<string> bestBetween = null;
        float best = float.MaxValue;
        foreach (string exit in exits)
        {
            foreach (string entry in entries)
            {
                List<string> between;
                float distance;
                if (exit == entry) { between = new List<string>(); distance = 0f; }
                else
                {
                    between = graph.NodesBetween(exit, entry, out distance);
                    if (between == null) continue;
                }
                if (distance >= best) continue;
                best = distance; bestExit = exit; bestEntry = entry; bestBetween = between;
            }
        }
        if (bestBetween == null) return false;

        if (ids != null)
        {
            if (fromFree) ids.Add(bestExit);
            ids.AddRange(bestBetween);
            if (toFree && bestEntry != bestExit) ids.Add(bestEntry);
        }
        return true;
    }
}
