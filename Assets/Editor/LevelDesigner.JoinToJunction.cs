using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Join onto a junction — a river's loose end and a node another river runs through, picked in
/// Select mode (Shift+click), joined by the Join box without drawing a new river.
///
/// The river is carried on with one straight stretch from its end to the node, keeping its old
/// end node, and turned round first if it has to be — a branch starts at its junction. A node
/// that is not a junction yet is made one in the same step. The second river to leave a junction
/// this way makes it a crossroads, and its lead-ins move onto the hub's axes.
/// </summary>
public partial class LevelDesigner
{
    // A node a river runs through, or a junction — what a loose end can be joined onto.
    private bool IsJunctionTarget(string nodeId)
        => _data.junctions.Exists(j => j != null && j.nodeId == nodeId) ||
           _data.paths.Exists(p => p != null && HowRiverMeets(p, nodeId) == RiverAtNode.Through);

    /// <summary>
    /// How a loose end joins onto the junction (or would-be junction) at <paramref name="targetId"/>,
    /// or why it can't.
    /// </summary>
    private string PlanJoinToJunction(string endId, string targetId, ref JoinPlan plan)
    {
        string why = LooseRiverEnd(endId, out var river);
        if (why != null) return why;
        if (river.nodeIds.Contains(targetId)) return "the river already reaches that node";

        var at      = RiversMeetingAt(targetId);
        var through = at.Where(p => HowRiverMeets(p, targetId) == RiverAtNode.Through).ToList();
        if (through.Count == 0) return "no river runs through it";
        if (through.Count > 1)  return "two rivers cross there";
        if (at.Exists(p => p != through[0] && HowRiverMeets(p, targetId) != RiverAtNode.Starts))
            return "a river ends there";
        if (at.Count(p => p != through[0]) >= 2) return "two rivers already leave it";

        var junc = _data.junctions.Find(j => j != null && j.nodeId == targetId);
        if (junc == null)
        {
            if (IsLockedNode(targetId))                                    return "lead-in";
            if (_data.arenas.Exists(a => a.nodeId == targetId) ||
                FindArenaForSecondaryNode(targetId) != null)               return "arena";
            var node = _data.nodes.Find(n => n.id == targetId);
            if (node != null && node.type == LevelSelectDesignerData.NodeType.ShopEnd) return "shop";
        }

        if (river.segmentType == LevelSelectDesignerData.SegmentType.MainRiver)
            return "the main river can't leave a junction";

        // A branch starts at its junction, so a river whose LAST node was picked turns round.
        bool flip = river.nodeIds[0] != endId;
        if (flip)
        {
            if (DirectionFixed(river)) return "it can't turn round (a junction branch)";
            if (_data.RiverJoinAt(river.nodeIds[0]) != null ||
                _data.RiverJoinAt(river.nodeIds[river.nodeIds.Count - 1]) != null)
                return "it meets a river split, so it can't turn round";
        }

        plan.junctionRiver  = river;
        plan.endNodeId      = endId;
        plan.junctionNodeId = targetId;
        plan.turnRound      = flip;
        plan.makeJunction   = junc == null;
        plan.makesCrossroads = at.Count == 2;   // the river through + one already leaving
        return null;
    }

    /// <summary>
    /// Carries the river on from its end to the junction node with one straight stretch, turning
    /// it round first when its last node was picked, then names the junction (making it one if
    /// it wasn't) and refreshes its lead-ins.
    /// </summary>
    private void JoinRiverToJunction(JoinPlan plan)
    {
        var    river  = plan.junctionRiver;
        string target = plan.junctionNodeId;

        if (plan.turnRound) TurnRiverRound(river);

        // The new stretch goes before the first: every fraction along the river moves on by one.
        int segs = river.nodeIds.Count - 1;
        void Remap(ref string pid, ref float t)
        {
            if (pid != river.pathId) return;
            t = (Mathf.Clamp01(t) * segs + 1f) / (segs + 1);
        }
        foreach (var o in _data.obstacles) Remap(ref o.pathId, ref o.pathT);
        foreach (var o in _data.outposts)  Remap(ref o.pathId, ref o.pathT);
        foreach (var s in _data.shops)     Remap(ref s.pathId, ref s.pathT);

        river.nodeIds.Insert(0, target);

        // Which side it leaves on is read off the junction on Generate; ranked below the river it
        // leaves, as a river drawn out of the junction would be.
        river.isLeftPath = river.isRightPath = false;
        river.segmentType = InferBranchType(river.pathId, target);

        var junc = _data.junctions.Find(j => j != null && j.nodeId == target);
        if (junc == null)
        {
            string why = WhyCannotMakeJunctionAt(target);
            if (why == null) MakeJunctionAt(target);
            else Debug.LogWarning($"[LevelSelectDesigner] Joined '{river.segmentId}' to node {target}, " +
                                  $"but it couldn't be made a junction: {why}.");
        }
        else RecordBranchDrawnFrom(junc, river);

        bool crossroads = CrossroadsRivers(target, out _, out _, out _);
        _consoleStatusMsg = $"Joined '{river.segmentId}' to the junction" +
                            (plan.turnRound ? " (turned round)" : "") +
                            (crossroads ? " — it's a crossroads now." : ".");
        Debug.Log($"[LevelSelectDesigner] {_consoleStatusMsg} Generate to rebuild the runs.");
    }

    /// <summary>
    /// Turns a river round: its nodes the other way, and everything placed along it or on one
    /// bank of it read from the other end.
    /// </summary>
    private void TurnRiverRound(LevelSelectDesignerData.DesignerPath river)
    {
        river.nodeIds.Reverse();

        foreach (var o in _data.obstacles) if (o.pathId == river.pathId) o.pathT = 1f - Mathf.Clamp01(o.pathT);
        foreach (var s in _data.shops)     if (s.pathId == river.pathId) s.pathT = 1f - Mathf.Clamp01(s.pathT);
        foreach (var o in _data.outposts)
        {
            if (o.pathId != river.pathId) continue;
            o.pathT = 1f - Mathf.Clamp01(o.pathT);
            if      (o.side == LevelSelectDesignerData.OutpostSide.Left)  o.side = LevelSelectDesignerData.OutpostSide.Right;
            else if (o.side == LevelSelectDesignerData.OutpostSide.Right) o.side = LevelSelectDesignerData.OutpostSide.Left;
        }

        // A walkway's bank is read looking down the river too.
        foreach (var w in new[] { river.pathWalkway, river.pathWalkway2 })
        {
            if (w == null) continue;
            if      (w.side == LevelSelectDesignerData.WalkwaySide.Left)  w.side = LevelSelectDesignerData.WalkwaySide.Right;
            else if (w.side == LevelSelectDesignerData.WalkwaySide.Right) w.side = LevelSelectDesignerData.WalkwaySide.Left;
        }

        if (river.leadsToArena) river.arenaIsAtEnd = !river.arenaIsAtEnd;
    }
}

#endif
