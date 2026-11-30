using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

#if UNITY_EDITOR

/// <summary>
/// River walkways — an extra rim along the outside of a river run, between the run and any
/// outpost on that bank (see <see cref="LevelSelectDesignerData.DesignerWalkway"/>). Ticked on a
/// node in its panel; a walkway runs from a ticked node to the next ticked node of the river on
/// the same side, built from the settings of the node it starts at. Run to End of River on the
/// last ticked node carries it on from there to wherever the run stops at the river's end.
///
/// Built as a piece of its own under each run, by <see cref="RiverMeshBuilder.BuildWalkways"/>,
/// in the river material. An outpost standing beside a walkway is moved out past it, and the
/// walkway runs straight along the outpost's face rather than following the rim's curve there.
/// </summary>
public partial class LevelDesigner
{
    // ─────────────────────────────────────────────
    // WHERE ONE CAN GO
    // ─────────────────────────────────────────────

    /// <summary>The same nodes a rim node can stand on — plain nodes partway along one river.</summary>
    private bool CanHoldWalkway(string nodeId, out string why)
    {
        bool ok = CanHoldRimNode(nodeId, out why);
        if (!ok && why != null) why = why.Replace("Rim nodes", "Walkways");
        return ok;
    }

    /// <summary>
    /// Whether node <paramref name="i"/> of a river's nodes can carry a walkway, and on which
    /// sides (looking down the path the way it was drawn). Any rim-node spot takes both sides.
    /// So do the two lead-ins either side of a junction on the river running through it. The
    /// junction node itself takes only the side its branches don't leave from — the run goes
    /// on unbroken there, with the branch's mouth cut into the other side.
    /// </summary>
    private bool WalkwaySidesAt(IList<string> nodeIds, int i, out bool right, out bool left)
    {
        right = left = false;
        if (nodeIds == null || i < 0 || i >= nodeIds.Count) return false;

        string id = nodeIds[i];
        if (CanHoldRimNode(id, out _)) { right = left = true; return true; }
        if (i == 0 || i == nodeIds.Count - 1) return false;
        if (_data.PoolAt(id) != null) return false;

        // A lead-in on the river running through its junction.
        var leadOf = _data.JunctionOfLeadIn(id);
        if (leadOf != null)
        {
            int j = nodeIds.IndexOf(leadOf.nodeId);
            if (j <= 0 || j >= nodeIds.Count - 1) return false;
            right = left = true;
            return true;
        }

        if (!_data.junctions.Exists(jn => jn.nodeId == id)) return false;

        // The junction: every other river's neighbour here is a branch leaving to one side.
        Vector3 here = _data.NodeWorldPosition(id);
        Vector3 dir  = _data.NodeWorldPosition(nodeIds[i + 1]) - _data.NodeWorldPosition(nodeIds[i - 1]);
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-8f) return false;
        Vector3 drawnRight = Vector3.Cross(Vector3.up, dir.normalized);

        right = left = true;
        foreach (var p in _data.paths)
        {
            if (p == null) continue;
            int at = p.nodeIds.IndexOf(id);
            if (at < 0) continue;
            foreach (int k in new[] { at - 1, at + 1 })
            {
                if (k < 0 || k >= p.nodeIds.Count) continue;
                string nb = p.nodeIds[k];
                if (nb == nodeIds[i - 1] || nb == nodeIds[i + 1]) continue;

                Vector3 away = _data.NodeWorldPosition(nb) - here;
                away.y = 0f;
                if (Vector3.Dot(away, drawnRight) >= 0f) right = false;
                else                                      left  = false;
            }
        }
        return right || left;
    }

    /// <summary>
    /// One stretch of walkway on a path: where along the path's nodes it runs between (a node's
    /// index, plus how far on toward the next node — a path walkway's Offset and Length fall
    /// between nodes), its side, its settings.
    /// </summary>
    private struct WalkwayStretch
    {
        public float from;
        public float to;
        public int side;   // +1 right, -1 left, looking down the path the way it was drawn
        public LevelSelectDesignerData.DesignerWalkway settings;
        public float inset; // walkway 2 only: the first walkway's width it stands out past
    }

    /// <summary>The walkway set on a whole path — the first walkway, or River Walkway 2 when <paramref name="layer"/> is 2 — when it is on, else null.</summary>
    private static LevelSelectDesignerData.DesignerPathWalkway PathWalkwayOn(LevelSelectDesignerData.DesignerPath path,
                                                                             int layer)
    {
        var w = path == null ? null : layer == 2 ? path.pathWalkway2 : path.pathWalkway;
        return w != null && w.enabled ? w : null;
    }

    /// <summary>
    /// The path these nodes run along, in order, and the index there of the first of them — a
    /// run cut into legs at its pools takes only some of its path's nodes. Null when none is.
    /// </summary>
    private LevelSelectDesignerData.DesignerPath PathOfNodes(IList<string> nodeIds, out int first)
    {
        first = -1;
        if (nodeIds == null || nodeIds.Count < 2) return null;
        foreach (var p in _data.paths)
        {
            if (p == null) continue;
            for (int k = p.nodeIds.IndexOf(nodeIds[0]); k >= 0 && k + nodeIds.Count <= p.nodeIds.Count;
                 k = p.nodeIds.IndexOf(nodeIds[0], k + 1))
            {
                bool all = true;
                for (int i = 1; i < nodeIds.Count && all; i++) all = p.nodeIds[k + i] == nodeIds[i];
                if (all) { first = k; return p; }
            }
        }
        return null;
    }

    /// <summary>How far along a path each of its nodes is, from its first node — seen from above.</summary>
    private float[] DistancesAlongPath(LevelSelectDesignerData.DesignerPath path)
    {
        var d = new float[path.nodeIds.Count];
        for (int i = 1; i < d.Length; i++)
        {
            Vector3 step = _data.NodeWorldPosition(path.nodeIds[i]) - _data.NodeWorldPosition(path.nodeIds[i - 1]);
            step.y = 0f;
            d[i] = d[i - 1] + step.magnitude;
        }
        return d;
    }

    /// <summary>Where a distance along a path falls among its nodes: a node's index, plus how far on toward the next.</summary>
    private static float NodeSpotAt(float[] distances, float distance)
    {
        int last = distances.Length - 1;
        if (distance <= 0f) return 0f;
        for (int i = 0; i < last; i++)
        {
            if (distance > distances[i + 1]) continue;
            float span = distances[i + 1] - distances[i];
            return span < 1e-6f ? i : i + (distance - distances[i]) / span;
        }
        return last;
    }

    /// <summary>
    /// Every stretch of walkway along a path's nodes — the first walkway, or River Walkway 2
    /// when <paramref name="layer"/> is 2. With the walkway set on the path, see
    /// <see cref="PathWalkwayStretches"/>; otherwise from node to next ticked node, see
    /// <see cref="NodeWalkwayStretches"/>. Walkway 2 also breaks where the first walkway beside
    /// it starts, stops or changes width, since it stands out past it.
    /// </summary>
    private List<WalkwayStretch> WalkwayStretches(IList<string> nodeIds, int layer = 1)
    {
        if (nodeIds == null || nodeIds.Count < 2) return new List<WalkwayStretch>();

        var path = PathOfNodes(nodeIds, out int first);
        var stretches = PathWalkwayOn(path, layer) != null
            ? PathWalkwayStretches(path, layer, first, nodeIds.Count)
            : NodeWalkwayStretches(nodeIds, layer);

        return layer == 2 && stretches.Count > 0 ? WithInsets(nodeIds, stretches) : stretches;
    }

    /// <summary>
    /// Walkway 2's stretches cut where the first walkway beside them starts, stops or changes
    /// width, each taking that width as its inset.
    /// </summary>
    private List<WalkwayStretch> WithInsets(IList<string> nodeIds, List<WalkwayStretch> stretches)
    {
        var firsts = WalkwayStretches(nodeIds, 1);
        float InsetAt(int side, float f)
        {
            foreach (var s in firsts)
                if (s.side == side && f > s.from && f < s.to)
                    return Mathf.Max(s.settings.width, RiverMeshBuilder.WalkwayMinWidth);
            return 0f;
        }

        var cut = new List<WalkwayStretch>();
        foreach (var s in stretches)
        {
            var marks = new List<float> { s.from, s.to };
            foreach (var f in firsts)
            {
                if (f.side != s.side) continue;
                if (f.from > s.from && f.from < s.to) marks.Add(f.from);
                if (f.to   > s.from && f.to   < s.to) marks.Add(f.to);
            }
            marks.Sort();

            for (int i = 0; i + 1 < marks.Count; i++)
            {
                if (marks[i + 1] - marks[i] < 1e-5f) continue;
                float inset = InsetAt(s.side, (marks[i] + marks[i + 1]) * 0.5f);
                if (cut.Count > 0 && cut[^1].side == s.side && Mathf.Abs(cut[^1].to - marks[i]) < 1e-5f &&
                    ReferenceEquals(cut[^1].settings, s.settings) && Mathf.Approximately(cut[^1].inset, inset))
                {
                    var last = cut[^1];
                    last.to = marks[i + 1];
                    cut[^1] = last;
                    continue;
                }
                cut.Add(new WalkwayStretch
                {
                    from = marks[i], to = marks[i + 1], side = s.side, settings = s.settings, inset = inset,
                });
            }
        }
        return cut;
    }

    /// <summary>
    /// The stretches of a walkway set on the whole path, on the run of its nodes from
    /// <paramref name="first"/> for <paramref name="count"/> nodes. It runs from its Offset
    /// along the path for its Length, with the path's side, width and height — except from each
    /// node with the walkway ticked to the next node, which takes that node's own. A junction
    /// the path runs on through holds it only on the side its branches don't leave from. Its
    /// ends are the path's ends, wherever the run stops there.
    /// </summary>
    private List<WalkwayStretch> PathWalkwayStretches(LevelSelectDesignerData.DesignerPath path, int layer,
                                                      int first, int count)
    {
        var whole = new List<WalkwayStretch>();
        var on    = PathWalkwayOn(path, layer);
        var ids   = path.nodeIds;
        int n     = ids.Count;

        var   distances = DistancesAlongPath(path);
        float start     = NodeSpotAt(distances, on.offset);
        float end       = NodeSpotAt(distances, on.offset + on.length);
        var   settings  = on.AsWalkway();

        // Which nodes override it, and which sides each node lets it pass on.
        var overrides = new LevelSelectDesignerData.DesignerWalkway[n];
        var freeRight = new bool[n];
        var freeLeft  = new bool[n];
        for (int i = 0; i < n; i++)
        {
            freeRight[i] = freeLeft[i] = true;
            bool junction = i > 0 && i < n - 1 && _data.junctions.Exists(j => j.nodeId == ids[i]);
            if (junction) WalkwaySidesAt(ids, i, out freeRight[i], out freeLeft[i]);

            var w = layer == 2 ? _data.Walkway2At(ids[i]) : _data.WalkwayAt(ids[i]);
            if (w != null && w.enabled && WalkwaySidesAt(ids, i, out _, out _)) overrides[i] = w;
        }

        foreach (int side in new[] { 1, -1 })
        {
            var free = side > 0 ? freeRight : freeLeft;
            for (int i = 0; i < n - 1; i++)
            {
                if (!free[i] || !free[i + 1]) continue;

                float a, z;
                LevelSelectDesignerData.DesignerWalkway these;
                if (overrides[i] != null)
                {
                    if (!overrides[i].Covers(side)) continue;
                    a = i; z = i + 1; these = overrides[i];
                }
                else
                {
                    if (!settings.Covers(side)) continue;
                    a = Mathf.Max(i, start); z = Mathf.Min(i + 1, end); these = settings;
                    if (z - a < 1e-5f) continue;
                }

                // Carries on the stretch before it where that ends here built the same.
                if (whole.Count > 0 && whole[^1].side == side && Mathf.Abs(whole[^1].to - a) < 1e-5f &&
                    whole[^1].settings.SameBuild(these))
                {
                    var last = whole[^1];
                    last.to = z;
                    whole[^1] = last;
                    continue;
                }
                whole.Add(new WalkwayStretch { from = a, to = z, side = side, settings = these });
            }
        }

        // Only the part on these nodes, counted from the first of them.
        var stretches = new List<WalkwayStretch>();
        float lo = first, hi = first + count - 1;
        foreach (var s in whole)
        {
            float a = Mathf.Max(s.from, lo), z = Mathf.Min(s.to, hi);
            if (z - a < 1e-5f) continue;
            stretches.Add(new WalkwayStretch { from = a - first, to = z - first, side = s.side, settings = s.settings });
        }
        return stretches;
    }

    /// <summary>
    /// The stretches of a walkway set on nodes only. A stretch runs while each next node is
    /// ticked on the same side, and breaks where a node's settings differ from the node the
    /// stretch started at — the next stretch starts there. The last node ticked on a side, when
    /// it has Run to End of River on, carries its walkway on to the path's last node.
    /// </summary>
    private List<WalkwayStretch> NodeWalkwayStretches(IList<string> nodeIds, int layer)
    {
        var stretches = new List<WalkwayStretch>();
        var list      = layer == 2 ? _data.walkways2 : _data.walkways;
        if (list == null || list.Count == 0) return stretches;

        int n = nodeIds.Count;
        var held      = new LevelSelectDesignerData.DesignerWalkway[n];
        var freeRight = new bool[n];
        var freeLeft  = new bool[n];
        for (int i = 0; i < n; i++)
        {
            var w = layer == 2 ? _data.Walkway2At(nodeIds[i]) : _data.WalkwayAt(nodeIds[i]);
            held[i] = w != null && w.enabled && WalkwaySidesAt(nodeIds, i, out freeRight[i], out freeLeft[i])
                    ? w : null;
        }

        foreach (int side in new[] { 1, -1 })
        {
            // Run to End of River: every node past the last one ticked on this side stands in
            // as that one, so the stretch carries on to the end of the path.
            // A junction node holds it only on the side its branches don't leave from.
            var free = side > 0 ? freeRight : freeLeft;
            bool HeldOn(int i) => held[i] != null && held[i].Covers(side) && free[i];

            var on = held;
            int lastOn = n - 1;
            while (lastOn >= 0 && !HeldOn(lastOn)) lastOn--;
            bool carried = lastOn >= 0 && lastOn < n - 1 && held[lastOn].toEnd;
            if (carried)
            {
                on = (LevelSelectDesignerData.DesignerWalkway[])held.Clone();
                for (int i = lastOn + 1; i < n; i++) on[i] = held[lastOn];
            }

            bool On(int i) => on[i] != null && on[i].Covers(side) &&
                              (free[i] || (carried && i > lastOn));

            int at = 0;
            while (at < n - 1)
            {
                if (!On(at) || !On(at + 1)) { at++; continue; }

                var settings = on[at];
                int end = at + 1;
                while (end < n - 1 && On(end + 1) && on[end].SameBuild(settings))
                    end++;

                stretches.Add(new WalkwayStretch { from = at, to = end, side = side, settings = settings });
                at = end;
            }
        }
        return stretches;
    }

    /// <summary>
    /// How far an outpost on this bank is moved out by the walkways it stands beside — the
    /// widths of the walkway and walkway 2 its spot along the path falls on, 0 where there are none.
    /// </summary>
    private float WalkwayPushAt(LevelSelectDesignerData.DesignerPath path, float pathT,
                                LevelSelectDesignerData.OutpostSide bank)
    {
        float push = 0f;
        foreach (int layer in new[] { 1, 2 })
        {
            var walkway = WalkwayBeside(path, pathT, bank, layer);
            if (walkway != null) push += Mathf.Max(walkway.width, RiverMeshBuilder.WalkwayMinWidth);
        }
        return push;
    }

    /// <summary>
    /// The settings of the walkway stretch a spot along the path falls on, on this bank — or
    /// null where there is none. Layer 2 is River Walkway 2.
    /// </summary>
    private LevelSelectDesignerData.DesignerWalkway WalkwayBeside(LevelSelectDesignerData.DesignerPath path,
                                                                  float pathT,
                                                                  LevelSelectDesignerData.OutpostSide bank,
                                                                  int layer = 1)
    {
        if (path == null || path.nodeIds.Count < 2) return null;

        int   side = bank == LevelSelectDesignerData.OutpostSide.Right ? 1 : -1;
        float f    = Mathf.Clamp01(pathT) * (path.nodeIds.Count - 1);

        foreach (var s in WalkwayStretches(path.nodeIds, layer))
            if (s.side == side && f >= s.from - 1e-4f && f <= s.to + 1e-4f)
                return s.settings;
        return null;
    }

    /// <summary>
    /// The walkway right in front of an outpost's face on this bank — walkway 2 where it runs
    /// there, otherwise the first walkway, or null. An outpost's slope comes down onto this one.
    /// </summary>
    private LevelSelectDesignerData.DesignerWalkway OuterWalkwayBeside(LevelSelectDesignerData.DesignerPath path,
                                                                       float pathT,
                                                                       LevelSelectDesignerData.OutpostSide bank)
    {
        return WalkwayBeside(path, pathT, bank, 2) ?? WalkwayBeside(path, pathT, bank, 1);
    }

    /// <summary>How far out from the river's centre an outpost's front face stands on this bank.</summary>
    private float OutpostStandOff(LevelSelectDesignerData.DesignerOutpost outpost,
                                  LevelSelectDesignerData.DesignerPath path,
                                  LevelSelectDesignerData.OutpostSide bank)
    {
        var profile = _data.ProfileFor(path.riverName);
        return InnerWidthAlongPath(path, profile, outpost.pathT) * 0.5f + profile.rimWidth
             + WalkwayPushAt(path, outpost.pathT, bank);
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The River Walkway tick for the selected node, and its side, width and height.</summary>
    private void DrawSelectedWalkwayProps()
    {
        if (string.IsNullOrEmpty(_selectedNodeId)) return;

        var path = _data.paths.Find(p => p.nodeIds.Contains(_selectedNodeId));
        if (path == null) return;

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("River Walkway", EditorStyles.boldLabel);

        // The end of a river: a tick per river ending here, for that river alone.
        var ending = _data.paths.Where(p => p != null && p.nodeIds.Count >= 2 &&
                                            p.nodeIds[p.nodeIds.Count - 1] == _selectedNodeId).ToList();
        foreach (var end in ending)
        foreach (int layer in new[] { 1, 2 })
            DrawWalkwayEndTick(end, layer, ending.Count > 1);

        // The river running on through this node — at a junction, the one the branch meets.
        var through = _data.paths.FirstOrDefault(p =>
        {
            int i = p?.nodeIds.IndexOf(_selectedNodeId) ?? -1;
            return i > 0 && i < p.nodeIds.Count - 1 && WalkwaySidesAt(p.nodeIds, i, out _, out _);
        });
        if (through == null)
        {
            if (ending.Count == 0 && !CanHoldWalkway(_selectedNodeId, out string why))
                EditorGUILayout.LabelField(why, EditorStyles.miniLabel);
            return;
        }
        path = through;

        if (ending.Count > 0)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(path.riverName, EditorStyles.miniBoldLabel);
        }

        WalkwaySidesAt(path.nodeIds, path.nodeIds.IndexOf(_selectedNodeId), out bool r, out bool l);
        if (r != l)
            EditorGUILayout.LabelField($"Junction: {(r ? "Right" : "Left")} side only — the branch " +
                                       "takes the other.", EditorStyles.wordWrappedMiniLabel);

        DrawWalkwayLayerProps(path, 1);
        EditorGUILayout.Space(2);
        DrawWalkwayLayerProps(path, 2);
    }

    /// <summary>
    /// The tick, side, width and height of one walkway on the selected node — the first
    /// walkway, or River Walkway 2 when <paramref name="layer"/> is 2.
    /// </summary>
    private void DrawWalkwayLayerProps(LevelSelectDesignerData.DesignerPath path, int layer)
    {
        bool second  = layer == 2;
        var  walkway = second ? _data.Walkway2At(_selectedNodeId) : _data.WalkwayAt(_selectedNodeId);

        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.Toggle(
            second
                ? new GUIContent("River Walkway 2", "A second walkway, out past the first walkway " +
                                                    "where one runs beside it (against the run " +
                                                    "where none does), from this node to the next " +
                                                    "node of the river with River Walkway 2 ticked " +
                                                    "on the same side.")
                : new GUIContent("River Walkway", "An extra rim along the outside of the run, from this " +
                                                  "node to the next node of the river with River " +
                                                  "Walkway ticked on the same side."),
            walkway != null && walkway.enabled);

        // Ticked on just now: start from the path's own walkway when it has one on — this node
        // then overrides it — else from the nearest node before it on the river with this
        // walkway ticked, so a run of nodes carries the same settings on.
        var  onPath = PathWalkwayOn(path, layer);
        bool wasOn  = walkway != null && walkway.enabled;
        var  source = on && !wasOn
            ? onPath?.AsWalkway() ?? PreviousWalkwayOnPath(path, _selectedNodeId, layer) ?? walkway
            : walkway;

        var   side   = source?.side ?? LevelSelectDesignerData.WalkwaySide.Both;
        float width  = source?.width ?? 0.2f;
        float height = source?.height ?? 0f;
        bool  occlusion = source?.occlusion ?? false;
        var   occlusionStyle = source?.occlusionStyle ?? OcclusionStyle.WholeObject;
        bool  toEnd  = source?.toEnd ?? false;

        if (on && walkway != null)
        {
            side = (LevelSelectDesignerData.WalkwaySide)EditorGUILayout.EnumPopup(
                new GUIContent("Side", "Which bank it runs along, looking down the path the way " +
                                       "it was drawn — or both."), side);
            width = Mathf.Max(RiverMeshBuilder.WalkwayMinWidth, EditorGUILayout.FloatField(
                new GUIContent("Width", "How far it reaches out from the run's outer edge. An " +
                                        "outpost beside it moves out by this much."), width));
            height = EditorGUILayout.FloatField(
                new GUIContent("Height", "How far its top stands above the rim — below it when " +
                                         "negative, 0 for flush."), height);
            OcclusionField(ref occlusion, ref occlusionStyle);

            // Only the last node ticked on the river can carry it on to the end.
            if (onPath == null && !LaterWalkwayOnPath(path, _selectedNodeId, layer))
                toEnd = EditorGUILayout.Toggle(
                    new GUIContent("Run to End of River",
                        "Carries this walkway on past this node to wherever the run stops at the " +
                        "end of the river — a pool's edge, an arena's wall or a junction."),
                    toEnd);

            EditorGUILayout.LabelField(
                onPath != null
                    ? "Overrides the path's " + (second ? "River Walkway 2" : "River Walkway") +
                      " from this node to the next node."
                    : (second ? "Runs on to the next node with River Walkway 2 ticked. "
                              : "Runs on to the next node with River Walkway ticked. ") +
                      "A stretch takes the settings of the node it starts at.",
                EditorStyles.wordWrappedMiniLabel);
        }

        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, second ? "Edit River Walkway 2" : "Edit River Walkway");
        _data.walkways  ??= new List<LevelSelectDesignerData.DesignerWalkway>();
        _data.walkways2 ??= new List<LevelSelectDesignerData.DesignerWalkway>();

        if (walkway == null)
        {
            walkway = new LevelSelectDesignerData.DesignerWalkway { nodeId = _selectedNodeId };
            (second ? _data.walkways2 : _data.walkways).Add(walkway);
        }
        walkway.enabled = on;
        walkway.side    = side;
        walkway.width   = width;
        walkway.height  = height;
        walkway.occlusion = occlusion;
        walkway.occlusionStyle = occlusionStyle;
        walkway.toEnd   = toEnd;

        MarkDirty();
        string pathId = path.pathId;
        RebuildAfterTowerEdit("Walkway:" + pathId, () => RebuildWalkwaysOnPath(pathId, true));
        Repaint();
    }

    /// <summary>
    /// River Walkway and River Walkway 2 set on the whole path, in its Path Properties: tick,
    /// side, width, height, occlusion, and the Offset along the path it starts at and Length it
    /// runs for. Nodes with the walkway ticked override it from that node to the next node.
    /// </summary>
    private void DrawPathWalkways(LevelSelectDesignerData.DesignerPath path)
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("River Walkways", EditorStyles.boldLabel);

        float total = path.nodeIds.Count >= 2 ? DistancesAlongPath(path)[path.nodeIds.Count - 1] : 0f;
        EditorGUILayout.LabelField($"Path length: {total:0.###}", EditorStyles.miniLabel);

        foreach (int layer in new[] { 1, 2 })
        {
            bool second = layer == 2;
            var  w      = (second ? path.pathWalkway2 : path.pathWalkway) ?? new LevelSelectDesignerData.DesignerPathWalkway();

            EditorGUI.BeginChangeCheck();
            bool on = EditorGUILayout.Toggle(
                new GUIContent(second ? "River Walkway 2" : "River Walkway",
                    "Set on the whole path: from Offset along the path for Length. A node with " +
                    (second ? "River Walkway 2" : "River Walkway") + " ticked overrides it from that " +
                    "node to the next node. Off, the walkway is set on nodes only."),
                w.enabled);

            var   side      = w.side;
            float width     = w.width;
            float height    = w.height;
            bool  occlusion = w.occlusion;
            var   occlusionStyle = w.occlusionStyle;
            float offset    = w.offset;
            // Ticked on just now with no Length yet: the whole path.
            float length    = on && !w.enabled && w.length <= 0f ? total : w.length;

            if (on)
            {
                EditorGUI.indentLevel++;
                side = (LevelSelectDesignerData.WalkwaySide)EditorGUILayout.EnumPopup(
                    new GUIContent("Side", "Which bank it runs along, looking down the path the way " +
                                           "it was drawn — or both."), side);
                width = Mathf.Max(RiverMeshBuilder.WalkwayMinWidth, EditorGUILayout.FloatField(
                    new GUIContent("Width", "How far it reaches out from the run's outer edge. An " +
                                            "outpost beside it moves out by this much."), width));
                height = EditorGUILayout.FloatField(
                    new GUIContent("Height", "How far its top stands above the rim — below it when " +
                                             "negative, 0 for flush."), height);
                offset = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Offset", "How far along the path, from its first node, the " +
                                             "walkway starts."), offset));
                length = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Length", "How far along the path the walkway runs from its " +
                                             "start."), length));
                OcclusionField(ref occlusion, ref occlusionStyle);
                EditorGUI.indentLevel--;
            }

            if (!EditorGUI.EndChangeCheck()) continue;

            Undo.RecordObject(_data, second ? "Edit Path River Walkway 2" : "Edit Path River Walkway");
            if (second) path.pathWalkway2 = w; else path.pathWalkway = w;
            w.enabled   = on;
            w.side      = side;
            w.width     = width;
            w.height    = height;
            w.occlusion = occlusion;
            w.occlusionStyle = occlusionStyle;
            w.offset    = offset;
            w.length    = length;

            MarkDirty();
            string pathId = path.pathId;
            RebuildAfterTowerEdit("Walkway:" + pathId, () => RebuildWalkwaysOnPath(pathId, true));
            Repaint();
        }
    }

    /// <summary>
    /// The walkway on the nearest node before this one on the path with it ticked — the first
    /// walkway, or River Walkway 2 when <paramref name="layer"/> is 2 — or null where none is.
    /// </summary>
    private LevelSelectDesignerData.DesignerWalkway PreviousWalkwayOnPath(LevelSelectDesignerData.DesignerPath path,
                                                                         string nodeId, int layer)
    {
        for (int i = path.nodeIds.IndexOf(nodeId) - 1; i >= 0; i--)
        {
            var w = layer == 2 ? _data.Walkway2At(path.nodeIds[i]) : _data.WalkwayAt(path.nodeIds[i]);
            if (w != null && w.enabled) return w;
        }
        return null;
    }

    /// <summary>
    /// The River Walkway tick on the end of one river — the walkway, or River Walkway 2 when
    /// <paramref name="layer"/> is 2. It belongs to that river only, never to another river
    /// through the same node: it is the Run to End of River tick of the last node before the end
    /// with that walkway ticked, which the walkway runs on from with that node's side, width and
    /// height.
    /// </summary>
    private void DrawWalkwayEndTick(LevelSelectDesignerData.DesignerPath path, int layer, bool nameRiver)
    {
        bool   second = layer == 2;
        string label  = (second ? "River Walkway 2" : "River Walkway") +
                        (nameRiver ? $" ({path.riverName})" : "");

        // Set on the path, its Length says where it stops — nothing to tick here.
        if (PathWalkwayOn(path, layer) != null)
        {
            EditorGUILayout.LabelField($"{label}: set on the path — its Length says how far it runs.",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }

        // The last node before the end with this walkway ticked — where the walkway runs on from.
        LevelSelectDesignerData.DesignerWalkway from = null;
        for (int i = path.nodeIds.Count - 2; i >= 0 && from == null; i--)
        {
            var w = second ? _data.Walkway2At(path.nodeIds[i]) : _data.WalkwayAt(path.nodeIds[i]);
            if (w != null && w.enabled && WalkwaySidesAt(path.nodeIds, i, out _, out _)) from = w;
        }

        if (from == null)
        {
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.Toggle(new GUIContent(label), false);
            EditorGUILayout.LabelField(
                $"Tick {(second ? "River Walkway 2" : "River Walkway")} on a node before this one " +
                "first — it runs on to here from there.", EditorStyles.wordWrappedMiniLabel);
            return;
        }

        bool on = EditorGUILayout.Toggle(
            new GUIContent(label,
                "Carries the walkway on to the end of this river, to wherever the run stops — a " +
                "pool's edge, an arena's wall or a junction — with the side, width and height of the " +
                "last node before it with this walkway ticked. Only this river: any other river " +
                "through this node is left alone. The same as Run to End of River on that node."),
            from.toEnd);
        if (on == from.toEnd) return;

        Undo.RecordObject(_data, second ? "Edit River Walkway 2" : "Edit River Walkway");
        from.toEnd = on;
        MarkDirty();
        string pathId = path.pathId;
        RebuildAfterTowerEdit("Walkway:" + pathId, () => RebuildWalkwaysOnPath(pathId, true));
        Repaint();
    }

    /// <summary>Whether any node after this one on the path has this walkway ticked.</summary>
    private bool LaterWalkwayOnPath(LevelSelectDesignerData.DesignerPath path, string nodeId, int layer)
    {
        for (int i = path.nodeIds.IndexOf(nodeId) + 1; i < path.nodeIds.Count; i++)
        {
            var w = layer == 2 ? _data.Walkway2At(path.nodeIds[i]) : _data.WalkwayAt(path.nodeIds[i]);
            if (w != null && w.enabled && WalkwaySidesAt(path.nodeIds, i, out _, out _)) return true;
        }
        return false;
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Each stretch of walkway beside the drawn path, out from the run's outer edge by its width.
    /// Drawn against the drawn path, which is close to the run but not on it.
    /// </summary>
    private void DrawWalkways()
    {
        if (Event.current.type != EventType.Repaint) return;
        if ((_data.walkways == null || _data.walkways.Count == 0) &&
            (_data.walkways2 == null || _data.walkways2.Count == 0) &&
            !_data.paths.Exists(p => PathWalkwayOn(p, 1) != null || PathWalkwayOn(p, 2) != null))
            return;

        foreach (var path in _data.paths)
        foreach (int layer in new[] { 1, 2 })
        {
            var stretches = WalkwayStretches(path.nodeIds, layer);
            if (stretches.Count == 0) continue;

            var profile = _data.ProfileFor(path.riverName);

            // A path end on a pool pulled back to the pool's outer rim, as the river's own rims
            // are — a walkway run on to the end of the river stops there.
            var points = path.nodeIds.Select(id => _data.NodeWorldPosition(id)).ToList();
            TrimRimEndAtPool(points, path.nodeIds[0], 0, 1);
            TrimRimEndAtPool(points, path.nodeIds[points.Count - 1], points.Count - 1, points.Count - 2);

            foreach (var s in stretches)
            {
                float width = Mathf.Max(s.settings.width, RiverMeshBuilder.WalkwayMinWidth);
                bool  selected = false;
                for (int i = Mathf.FloorToInt(s.from); i <= Mathf.CeilToInt(s.to); i++)
                    selected |= path.nodeIds[i] == _selectedNodeId;

                // Walkway 2 a shade darker, so the two read apart side by side.
                Handles.color = Faded(selected ? new Color(0.95f, 0.95f, 0.9f, 0.8f)
                              : layer == 2 ? new Color(0.55f, 0.55f, 0.52f, 0.6f)
                                           : new Color(0.7f, 0.7f, 0.66f, 0.6f));

                for (int i = Mathf.FloorToInt(s.from); i < s.to && i < points.Count - 1; i++)
                {
                    // A path walkway's ends fall between nodes: just the part of this span it covers.
                    float t0 = Mathf.Clamp01(s.from - i), t1 = Mathf.Clamp01(s.to - i);
                    if (t1 - t0 < 1e-5f) continue;

                    Vector3 r0 = DrawnRightAt(path, i), r1 = DrawnRightAt(path, i + 1);
                    Vector3 a  = Vector3.Lerp(points[i], points[i + 1], t0);
                    Vector3 b  = Vector3.Lerp(points[i], points[i + 1], t1);
                    Vector3 ra = Vector3.Lerp(r0, r1, t0).normalized * s.side;
                    Vector3 rb = Vector3.Lerp(r0, r1, t1).normalized * s.side;

                    // Out from the run's outer edge, which a width override moves.
                    float h0 = HalfOuterAtNode(profile, path.nodeIds[i]);
                    float h1 = HalfOuterAtNode(profile, path.nodeIds[i + 1]);
                    float ha = Mathf.Lerp(h0, h1, t0) + s.inset;
                    float hb = Mathf.Lerp(h0, h1, t1) + s.inset;

                    Handles.DrawAAConvexPolygon(
                        (Vector3)WorldToCanvas(a + ra * ha),
                        (Vector3)WorldToCanvas(b + rb * hb),
                        (Vector3)WorldToCanvas(b + rb * (hb + width)),
                        (Vector3)WorldToCanvas(a + ra * (ha + width)));
                }
            }
        }
    }

    // The drawn path's flat right at one of its nodes — the two segments either side averaged.
    private Vector3 DrawnRightAt(LevelSelectDesignerData.DesignerPath path, int index)
    {
        int     last = path.nodeIds.Count - 1;
        Vector3 prev = _data.NodeWorldPosition(path.nodeIds[Mathf.Max(0, index - 1)]);
        Vector3 next = _data.NodeWorldPosition(path.nodeIds[Mathf.Min(last, index + 1)]);
        Vector3 dir  = next - prev;
        dir.y = 0f;
        if (dir.sqrMagnitude < 1e-8f) return Vector3.right;
        return Vector3.Cross(Vector3.up, dir.normalized);
    }

    // ─────────────────────────────────────────────
    // BUILDING
    // ─────────────────────────────────────────────

    /// <summary>
    /// The walkways along a run, as the builder takes them — in the run's own space. With
    /// <paramref name="occluded"/>, one entry per walkway: a name for each ticked for Occlusion
    /// (the node its stretch starts at), null for the rest.
    /// </summary>
    private List<RiverMeshBuilder.Walkway> WalkwaysFor(RiverRunMesh record, List<string> occluded = null,
        List<OcclusionStyle> occludedStyles = null)
    {
        var walkways = new List<RiverMeshBuilder.Walkway>();
        if (record?.pathNodes == null || record.pathNodes.Count < 2) return walkways;

        var ids = record.pathNodes.Select(n => n.nodeId).ToList();
        foreach (int layer in new[] { 1, 2 })
        foreach (var s in WalkwayStretches(ids, layer))
        {
            Vector3 At(float f)
            {
                int i = Mathf.Clamp(Mathf.FloorToInt(f), 0, ids.Count - 2);
                return Vector3.Lerp(record.pathNodes[i].position, record.pathNodes[i + 1].position, f - i);
            }

            // A stretch starting between nodes (a path walkway's) is named by how far on it starts.
            int    at    = Mathf.FloorToInt(s.from);
            string where = SanitiseAssetName(ids[at]) +
                           (s.from - at > 1e-4f ? $"_{Mathf.RoundToInt((s.from - at) * 1000f)}" : "");

            walkways.Add(new RiverMeshBuilder.Walkway
            {
                from   = At(s.from),
                to     = At(s.to),
                side   = s.side,
                width  = s.settings.width,
                height = s.settings.height,
                layer  = layer,
                inset  = s.inset,
            });
            occluded?.Add(s.settings.occlusion
                ? $"Walkway{layer}_{where}_{(s.side > 0 ? "R" : "L")}"
                : null);
            occludedStyles?.Add(s.settings.occlusionStyle);
        }
        return walkways;
    }

    /// <summary>
    /// The front face of every outpost a walkway on this run moves out — placed on this run's
    /// own curve, as the outpost itself is, in the run's own space.
    /// </summary>
    private List<RiverMeshBuilder.WalkwayFlat> WalkwayFlatsFor(RiverRunMesh record)
    {
        var flats = new List<RiverMeshBuilder.WalkwayFlat>();
        if (record == null || record.knots.Count < 2 || _data.outposts == null) return flats;

        var path = _data.paths.Find(p => p.pathId == record.pathId);
        if (path == null || path.nodeIds.Count < 2) return flats;

        Spline spline = null;
        foreach (var outpost in _data.outposts)
        {
            if (outpost == null || outpost.pathId != path.pathId) continue;

            foreach (var bank in OutpostBanks(outpost.side))
            {
                float push = WalkwayPushAt(path, outpost.pathT, bank);
                if (push <= 0f) continue;

                spline ??= record.ToSpline();
                PathFrameAt(path, outpost.pathT, out Vector3 rough, out _);

                float3 local = record.transform.InverseTransformPoint(rough);
                SplineUtility.GetNearestPoint(spline, local, out float3 nearest, out float t);

                Vector3 tangent = record.transform.TransformDirection((Vector3)spline.EvaluateTangent(t));
                tangent.y = 0f;
                if (tangent.sqrMagnitude < 1e-8f) continue;
                tangent.Normalize();

                Vector3 site = record.transform.TransformPoint(nearest);
                Vector3 away = OutpostAway(tangent, bank);
                Vector3 face = site + away * OutpostStandOff(outpost, path, bank);

                flats.Add(new RiverMeshBuilder.WalkwayFlat
                {
                    face      = record.transform.InverseTransformPoint(face),
                    along     = record.transform.InverseTransformDirection(tangent),
                    halfWidth = Mathf.Max(0.005f, outpost.OnBank(bank).width) * 0.5f,
                    side      = bank == LevelSelectDesignerData.OutpostSide.Right ? 1 : -1,
                    beyond    = WalkwayBeside(path, outpost.pathT, bank, 2) is { } second
                              ? Mathf.Max(second.width, RiverMeshBuilder.WalkwayMinWidth) : 0f,
                });
            }
        }
        return flats;
    }

    /// <summary>
    /// Builds the walkway piece beside a run, or takes it away when the run carries none. In the
    /// river material, like the run it stands beside.
    /// </summary>
    private void RefreshWalkways(RiverRunMesh record, RiverProfile profile,
                                 List<Vector3> centres, List<Vector3> forwards)
    {
        if (record == null || string.IsNullOrEmpty(record.meshAssetName)) return;

        RefreshArchwayGates(record, profile, centres, forwards);

        string name     = $"RiverWalkways_{record.meshAssetName.Replace("RiverRun_", string.Empty)}";
        var    existing = record.transform.Find(name);
        var    walkwayOcc = new List<string>();
        var    bridgeOcc  = new List<string>();
        var    archwayOcc = new List<string>();
        var    rimWallOcc = new List<string>();
        var    walkwayStyles = new List<OcclusionStyle>();
        var    bridgeStyles  = new List<OcclusionStyle>();
        var    archwayStyles = new List<OcclusionStyle>();
        var    rimWallStyles = new List<OcclusionStyle>();
        var    walkways = WalkwaysFor(record, walkwayOcc, walkwayStyles);
        var    bridgePresets  = new List<UnityEngine.Object>();   // for the Designer Overlay's Preset line
        var    archwayPresets = new List<UnityEngine.Object>();
        var    piecePresets   = new Dictionary<string, UnityEngine.Object[]>();
        var    bridges  = BridgesFor(record, bridgeOcc, bridgeStyles, bridgePresets);
        var    archways = ArchwaysFor(record, archwayOcc, archwayStyles, archwayPresets);
        var    rimWalls = RimWallsFor(record, rimWallOcc, rimWallStyles);
        var    flats    = WalkwayFlatsFor(record);
        var    poolAtStart = RimWallPoolAt(record, false);
        var    poolAtEnd   = RimWallPoolAt(record, true);

        // Each one ticked for Occlusion is built as a mesh of its own, so it fades on its own;
        // the rest share the one piece.
        var pieces = new List<(string name, Mesh built, OcclusionStyle style)>();
        for (int i = walkways.Count - 1; i >= 0; i--)
        {
            if (walkwayOcc[i] == null) continue;
            pieces.Add((OcclusionPieceName(name, walkwayOcc[i]), RiverMeshBuilder.BuildWalkways(
                profile, centres, forwards, new[] { walkways[i] }, flats, MeshEdge, StoneShadingForBuild),
                walkwayStyles[i]));
            walkways.RemoveAt(i);
        }
        for (int i = bridges.Count - 1; i >= 0; i--)
        {
            if (bridgeOcc[i] == null) continue;
            string piece = OcclusionPieceName(name, bridgeOcc[i]);
            pieces.Add((piece, RiverMeshBuilder.BuildWalkways(
                profile, centres, forwards, null, flats, MeshEdge, StoneShadingForBuild,
                new[] { bridges[i] }), bridgeStyles[i]));
            piecePresets[piece] = new[] { bridgePresets[i] };
            bridges.RemoveAt(i);
            bridgePresets.RemoveAt(i);
        }
        for (int i = archways.Count - 1; i >= 0; i--)
        {
            if (archwayOcc[i] == null) continue;
            string piece = OcclusionPieceName(name, archwayOcc[i]);
            pieces.Add((piece, RiverMeshBuilder.BuildWalkways(
                profile, centres, forwards, null, flats, MeshEdge, StoneShadingForBuild,
                null, new[] { archways[i] }), archwayStyles[i]));
            piecePresets[piece] = new[] { archwayPresets[i] };
            archways.RemoveAt(i);
            archwayPresets.RemoveAt(i);
        }
        for (int i = rimWalls.Count - 1; i >= 0; i--)
        {
            if (rimWallOcc[i] == null) continue;
            pieces.Add((OcclusionPieceName(name, rimWallOcc[i]), RiverMeshBuilder.BuildWalkways(
                profile, centres, forwards, null, flats, MeshEdge, StoneShadingForBuild,
                null, null, new[] { rimWalls[i] }, poolAtStart, poolAtEnd), rimWallStyles[i]));
            rimWalls.RemoveAt(i);
        }
        RefreshOcclusionPieces(record, name + OcclusionPiecePrefix, pieces, piecePresets);

        if (walkways.Count == 0 && bridges.Count == 0 && archways.Count == 0 && rimWalls.Count == 0)
        {
            if (existing != null) Undo.DestroyObjectImmediate(existing.gameObject);
            record.walkwaysMeshAssetName = null;
            EditorUtility.SetDirty(record);
            return;
        }

        var mesh = SaveGeneratedMesh(name, RiverMeshBuilder.BuildWalkways(
            profile, centres, forwards, walkways, flats, MeshEdge,
            StoneShadingForBuild, bridges, archways, rimWalls, poolAtStart, poolAtEnd),
            bridgePresets.Concat(archwayPresets).ToArray());
        if (mesh == null) return;

        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
            var filter = go.GetComponent<MeshFilter>();
            if (filter == null) filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            EditorUtility.SetDirty(filter);

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _data.riverMaterial;
            EditorUtility.SetDirty(renderer);
        }
        else
        {
            go = NewMeshChild(record.gameObject, name, mesh);
        }

        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale    = Vector3.one;

        record.walkwaysMeshAssetName = name;
        EditorUtility.SetDirty(record);
    }

    /// <summary>
    /// Rebuilds the walkways of every run of a path — and, when asked, the outposts standing on
    /// it, which a walkway moves out. Runs generated before path nodes were recorded need one
    /// Generate first.
    /// </summary>
    private void RebuildWalkwaysOnPath(string pathId, bool outposts)
    {
        if (HeldByGenerateLock("RebuildWalkwaysOnPath", pathId, outposts.ToString())) return;
        int found = 0;
        foreach (var record in FindObjectsOfType<RiverRunMesh>())
        {
            // A path cut into legs at its pools gives each leg its own '#pool' id.
            if (record.pathNodes == null || record.knots.Count < 2) continue;
            if (record.pathId != pathId && !(record.pathId?.StartsWith(pathId + "#pool") ?? false)) continue;

            var profile = RunProfileFor(record);
            var notches = ToNotches(record.mouths);
            if (!SampleRun(record.ToSpline(), MeshEdge, profile, notches,
                           out var centres, out var forwards)) continue;

            FitRunToArena(centres, forwards,
                          ArenaReachAt(record.arenaAtStart), ArenaReachAt(record.arenaAtEnd),
                          MeshEdge);

            RefreshWalkways(record, profile, centres, forwards);
            found++;
        }

        if (outposts) RebuildOutpostsOnPath(pathId);
        AssetDatabase.SaveAssets();

        if (found == 0)
            _consoleStatusMsg = "Walkway saved — Generate once to build it (this river's runs " +
                                "were generated before path nodes were recorded).";
    }
}

#endif
