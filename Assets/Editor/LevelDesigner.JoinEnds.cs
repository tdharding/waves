using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Join — two loose ends picked in Select mode (Shift+click), linked by one straight stretch.
///
/// Two river ends: the rivers become one, the same way Merge Rivers makes them one — the river
/// picked first is kept, and the other turns round when it has to (never the main river or a
/// junction branch). A river end and a pool: the river is carried straight on into the pool and
/// finishes there, and the pool's Refresh Lead-ins is run so it arrives on a compass point.
///
/// A loose end is a river's first or last node that no other river meets. Joining onto the
/// middle of a river is a junction — Make Junction Here does that.
/// </summary>
public partial class LevelDesigner
{
    /// Two nodes picked, each a river's end or a pool — or a river's end and a node a river runs
    /// through (a junction, or one to be) — the Join box shows (greyed if it can't).
    private bool JoinPicked
        => NodeGroupActive && _multiNodeIds.Count == 2 &&
           (_multiNodeIds.All(IsEndOrPool) ||
            _multiNodeIds.Count(IsEndOrPool) == 1 && _multiNodeIds.Count(IsJunctionTarget) == 1);

    private bool IsEndOrPool(string nodeId)
        => _data.PoolAt(nodeId) != null || _data.IsLakeNode(nodeId) ||
           _data.paths.Exists(p => p != null && p.nodeIds.Count >= 2 &&
                                   (p.nodeIds[0] == nodeId || p.nodeIds[p.nodeIds.Count - 1] == nodeId));

    /// <summary>The one river a loose end belongs to, or why the node isn't a loose end.</summary>
    private string LooseRiverEnd(string nodeId, out LevelSelectDesignerData.DesignerPath river)
    {
        river = null;
        var on = RiversMeetingAt(nodeId);
        if (on.Count == 0) return "not on a river";
        if (on.Count > 1)  return "another river already meets it — try Merge";

        var p = on[0];
        if (p.nodeIds[0] != nodeId && p.nodeIds[p.nodeIds.Count - 1] != nodeId) return "not a river end";
        if (_data.junctions.Exists(j => j != null && j.nodeId == nodeId))     return "junction";
        if (_data.arenas.Exists(a => a.nodeId == nodeId) ||
            FindArenaForSecondaryNode(nodeId) != null)                        return "arena";
        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node != null && node.type == LevelSelectDesignerData.NodeType.ShopEnd) return "shop";
        if (IsLockedNode(nodeId))                                             return "lead-in";

        river = p;
        return null;
    }

    private struct JoinPlan
    {
        public RiverMergePlan rivers;      // two river ends
        public LevelSelectDesignerData.DesignerPath poolRiver;   // a river end and a pool
        public string endNodeId, poolNodeId;
        public LevelSelectDesignerData.DesignerPath lakeRiver;   // a river end and a lake node
        public string lakeNodeId;

        // A river end and a junction, or a node a river runs through that becomes one.
        public LevelSelectDesignerData.DesignerPath junctionRiver;
        public string junctionNodeId;
        public bool   turnRound, makeJunction, makesCrossroads;
    }

    /// <summary>How the two picked nodes join, or why they can't. The first is the one kept.</summary>
    private string PlanJoin(string firstId, string secondId, out JoinPlan plan)
    {
        plan = default;

        bool firstLake  = _data.IsLakeNode(firstId);
        bool secondLake = _data.IsLakeNode(secondId);
        if (firstLake && secondLake) return "both are lake nodes";
        if (firstLake || secondLake)
        {
            string endId  = firstLake ? secondId : firstId;
            string lakeId = firstLake ? firstId  : secondId;
            if (_data.PoolAt(endId) != null) return "a pool can't join a lake";
            if (_data.paths.Exists(p => p != null && p.nodeIds.Contains(lakeId)))
                return "a river already meets that lake node";
            string why = LooseRiverEnd(endId, out var river);
            if (why != null) return why;

            plan.lakeRiver  = river;
            plan.endNodeId  = endId;
            plan.lakeNodeId = lakeId;
            return null;
        }

        bool firstPool  = _data.PoolAt(firstId)  != null;
        bool secondPool = _data.PoolAt(secondId) != null;
        if (firstPool && secondPool) return "both are pools";

        if (firstPool || secondPool)
        {
            string endId  = firstPool ? secondId : firstId;
            string poolId = firstPool ? firstId  : secondId;
            string why    = LooseRiverEnd(endId, out var river);
            if (why != null) return why;
            if (river.nodeIds.Contains(poolId)) return "the river already reaches that pool";

            plan.poolRiver  = river;
            plan.endNodeId  = endId;
            plan.poolNodeId = poolId;
            return null;
        }

        // A river end and a node another river runs through: carried on into it as a branch.
        bool firstTarget  = IsJunctionTarget(firstId);
        bool secondTarget = IsJunctionTarget(secondId);
        if (firstTarget && secondTarget) return "both are in the middle of a river";
        if (firstTarget || secondTarget)
            return PlanJoinToJunction(firstTarget ? secondId : firstId,
                                      firstTarget ? firstId  : secondId, ref plan);

        string whyA = LooseRiverEnd(firstId,  out var a);
        if (whyA != null) return whyA;
        string whyB = LooseRiverEnd(secondId, out var b);
        if (whyB != null) return whyB;
        if (a == b)                                    return "same river — would loop";
        if (a.nodeIds.Intersect(b.nodeIds).Any())      return "they already meet elsewhere";
        if (a.leadsToArena && b.leadsToArena)          return "both reach arenas";
        if (a.segmentType == LevelSelectDesignerData.SegmentType.MainRiver &&
            b.segmentType == LevelSelectDesignerData.SegmentType.MainRiver)
                                                       return "both are main rivers";

        plan.rivers.kept  = a;
        plan.rivers.other = b;
        plan.rivers.meetNodeId = null;   // no shared node — a new stretch links the two ends
        return OrientRivers(ref plan.rivers,
                            firstId  == a.nodeIds[a.nodeIds.Count - 1],
                            secondId == b.nodeIds[0]);
    }

    /// <summary>Carries the river straight on into the pool, then puts it on a compass point.</summary>
    private void JoinRiverToPool(JoinPlan plan)
    {
        var  river   = plan.poolRiver;
        int  segs    = river.nodeIds.Count - 1;
        bool atStart = river.nodeIds[0] == plan.endNodeId;

        // Fractions along the river are per stretch; the new stretch goes on the end it joins at.
        void Remap(ref string pid, ref float t)
        {
            if (pid != river.pathId) return;
            float s = Mathf.Clamp01(t) * segs + (atStart ? 1 : 0);
            t = s / (segs + 1);
        }
        foreach (var o in _data.obstacles) Remap(ref o.pathId, ref o.pathT);
        foreach (var o in _data.outposts)  Remap(ref o.pathId, ref o.pathT);
        foreach (var s in _data.shops)     Remap(ref s.pathId, ref s.pathT);

        if (atStart) river.nodeIds.Insert(0, plan.poolNodeId);
        else         river.nodeIds.Add(plan.poolNodeId);

        var pool   = _data.PoolAt(plan.poolNodeId);
        int missed = RefreshPoolLeadIns(pool);
        _consoleStatusMsg = missed > 0
            ? $"Joined '{river.segmentId}' to the pool — {missed} river(s) left without a lead-in (four compass points)."
            : $"Joined '{river.segmentId}' to the pool.";

        Debug.Log($"[LevelSelectDesigner] Joined '{river.segmentId}' to pool {plan.poolNodeId} " +
                  $"({(atStart ? "starts" : "ends")} there). Generate to rebuild the runs.");
    }

    /// <summary>
    /// The box at the top of the left panel when two loose ends (or an end and a pool) are
    /// picked: what the join will do, and the Join button — greyed with the reason when it can't.
    /// </summary>
    private void DrawJoinPanel()
    {
        if (!JoinPicked) return;

        string firstId  = _multiNodeIds[0];
        string secondId = _multiNodeIds[1];
        string why      = PlanJoin(firstId, secondId, out var plan);

        EditorGUILayout.Space(6);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        bool ontoRiver = IsJunctionTarget(firstId) || IsJunctionTarget(secondId);
        EditorGUILayout.LabelField(ontoRiver ? "River end + junction selected" : "2 ends selected",
                                   EditorStyles.boldLabel);

        if (why == null)
        {
            string what;
            if (plan.junctionRiver != null)
                what = $"Carries '{PathDisplayName(plan.junctionRiver)}' on into " +
                       (plan.makeJunction ? "that node, makes it a junction" : "the junction") +
                       (plan.turnRound ? ", turned round so it leaves from there" : "") +
                       (plan.makesCrossroads ? " — a crossroads, built as a square hub." : ".");
            else if (plan.lakeRiver != null)
                what = $"Adds a river from the end of '{PathDisplayName(plan.lakeRiver)}' to the lake node, " +
                       "joined end to end.";
            else if (plan.poolRiver != null)
                what = $"Carries '{PathDisplayName(plan.poolRiver)}' on into the pool, and refreshes its lead-ins.";
            else
                what = $"Links the ends with a straight stretch: keeps '{PathDisplayName(plan.rivers.kept)}', " +
                       $"folds in '{PathDisplayName(plan.rivers.other)}'" +
                       (plan.rivers.flipOther ? " (turned round)" :
                        plan.rivers.flipKept  ? $" ('{plan.rivers.kept.segmentId}' turned round)" : "") + ".";
            EditorGUILayout.LabelField(what, EditorStyles.wordWrappedMiniLabel);
        }

        using (new EditorGUI.DisabledScope(why != null))
        {
            var label = new GUIContent(why == null ? "Join" : $"Join ({why})",
                "Link the two picked ends with one straight stretch — two river ends become one " +
                "river (the first picked is kept), a river end and a pool carries the river into " +
                "the pool, a river end and a junction (or any node a river runs through) carries " +
                "the river on into it as a branch. Generate to see it.");
            if (GUILayout.Button(label))
            {
                Undo.RecordObject(_data, "Join");
                if (plan.junctionRiver != null)
                {
                    JoinRiverToJunction(plan);
                    _selectedPathId = plan.junctionRiver.pathId;
                }
                else if (plan.lakeRiver != null)
                {
                    var link = JoinRiverToLake(plan.lakeRiver, plan.endNodeId, plan.lakeNodeId);
                    _selectedPathId = link.pathId;
                }
                else if (plan.poolRiver != null)
                {
                    JoinRiverToPool(plan);
                    _selectedPathId = plan.poolRiver.pathId;
                }
                else
                {
                    MergeRivers(plan.rivers);
                    _selectedPathId = plan.rivers.kept.pathId;
                }
                MarkDirty();
                Repaint();
                GUIUtility.ExitGUI();
            }
        }
        EditorGUILayout.EndVertical();
    }
}

#endif
