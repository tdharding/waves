using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

#if UNITY_EDITOR

/// <summary>
/// Crossroads hub — four rivers meeting: one running through a junction and two drawn out of it.
/// Generate builds a square piece of its own on the junction node, and each river meets one of
/// its four sides square-on.
///
///                    |  side
///               ┌────┴────┐
///          ─────┤   hub   ├─────   the river running through, cut either side of it
///               └────┬────┘
///                    |  side
///
/// The hub is a short straight stretch of the river running through, opened on both sides by the
/// branch mouth patch — two openings exactly opposite each other on the same rings. The river
/// running through is cut into legs either side of it, as at a pool, and each leg butts onto one
/// of its open ends. The two side rivers stop a collar out from its centre, the way a branch does.
///
/// Which way the square faces is the average of the four drawn headings (each read off the first
/// node past the junction's lead-ins), and the junction's lead-ins stand on its axes — so the
/// curve drawn up to the hub and the run built up to it agree.
///
/// Plain for now: no rim nodes, walkways or carvings on the hub itself. Replaces the Mirror
/// Branch (Archive/CrossroadsMirror); the junction's mirror field is no longer read or written.
/// </summary>
public partial class LevelDesigner
{
    // ══════════════════════════════════════════════════════════════
    // WHICH RIVERS
    // ══════════════════════════════════════════════════════════════

    // A junction's branch, while that river still exists and starts on the junction.
    private LevelSelectDesignerData.DesignerPath BranchStartingAt(string nodeId, string pathId)
    {
        if (string.IsNullOrEmpty(pathId)) return null;
        var p = _data.paths.Find(x => x != null && x.pathId == pathId);
        return p != null && p.nodeIds.Count >= 2 && p.nodeIds[0] == nodeId ? p : null;
    }

    private LevelSelectDesignerData.DesignerPath FirstBranchOf(LevelSelectDesignerData.DesignerJunction junc)
        => junc == null ? null : BranchStartingAt(junc.nodeId, junc.branchPathId);

    /// <summary>
    /// Whether four rivers meet at this node: exactly one running through it and two starting on
    /// it. <paramref name="first"/> is the junction's own branch when it names one of the two.
    /// Never at a pool, a lake or a river split — those meet their rivers their own way.
    /// </summary>
    private bool CrossroadsRivers(string nodeId,
                                  out LevelSelectDesignerData.DesignerPath through,
                                  out LevelSelectDesignerData.DesignerPath first,
                                  out LevelSelectDesignerData.DesignerPath second)
    {
        through = first = second = null;
        if (_data == null || string.IsNullOrEmpty(nodeId))      return false;
        if (_data.PoolAt(nodeId) != null || _data.IsLakeNode(nodeId)) return false;
        if (_data.RiverJoinPaths(nodeId, out _, out _))       return false;

        var rivers = RiversMeetingAt(nodeId);
        if (rivers.Count != 3) return false;

        var runsThrough = rivers.Where(p => HowRiverMeets(p, nodeId) == RiverAtNode.Through).ToList();
        var starting    = rivers.Where(p => HowRiverMeets(p, nodeId) == RiverAtNode.Starts).ToList();
        if (runsThrough.Count != 1 || starting.Count != 2) return false;

        var junc  = _data.junctions.Find(j => j != null && j.nodeId == nodeId);
        var named = junc != null ? starting.Find(p => p.pathId == junc.branchPathId) : null;

        through = runsThrough[0];
        first   = named ?? starting[0];
        second  = starting[0] == first ? starting[1] : starting[0];
        return true;
    }

    /// <summary>True when a river drawn out of this junction node would be one too many.</summary>
    private bool JunctionIsFull(string nodeId)
    {
        var junc = _data.junctions.Find(j => j != null && j.nodeId == nodeId);
        if (junc == null) return false;

        return RiversMeetingAt(nodeId).Count(p => p.pathId != junc.riverPathId &&
                                                  HowRiverMeets(p, nodeId) == RiverAtNode.Starts) >= 2;
    }

    /// <summary>
    /// The river a junction's branch mouth is cut for. The branch is the junction's own when it
    /// names one; otherwise the first other river with the node in it, as Generate has always
    /// read it.
    /// </summary>
    private LevelSelectDesignerData.DesignerPath JunctionBranchFor(
        LevelSelectDesignerData.DesignerJunction junc, string throughSourcePathId)
    {
        var branch = FirstBranchOf(junc);
        if (branch != null && branch.pathId == throughSourcePathId) branch = null;

        return branch ?? _data.paths.FirstOrDefault(p => p.pathId != throughSourcePathId &&
                                                         p.nodeIds.Contains(junc.nodeId));
    }

    // The keys Generate files a branch's start under — one per branch, so a crossroads hub's two
    // side rivers each keep their own heading, collar and water.
    private static string BranchKey(string nodeId, string branchSourcePathId)
        => nodeId + "|" + (branchSourcePathId ?? "");

    private string BranchKeyOf(LevelSelectDesignerData.DesignerPath path)
        => path == null || path.nodeIds.Count == 0 ? "" : BranchKey(path.nodeIds[0], SourcePathId(path));

    /// <summary>
    /// A river just drawn out of a junction node: its branch if it has none. A second one makes
    /// the junction a crossroads — nothing is recorded for it, Generate finds the four rivers
    /// itself. Its lead-ins move onto the hub's axes.
    /// </summary>
    private void RecordBranchDrawnFrom(LevelSelectDesignerData.DesignerJunction junc,
                                       LevelSelectDesignerData.DesignerPath path)
    {
        if (junc == null || path == null) return;

        if (FirstBranchOf(junc) == null || junc.branchPathId == path.pathId)
            junc.branchPathId = path.pathId;
        else if (CrossroadsRivers(junc.nodeId, out _, out var first, out _))
        {
            _consoleStatusMsg = $"Crossroads: '{PathDisplayName(path)}' and '{PathDisplayName(first)}' " +
                                "leave either side of a square hub.";
            Debug.Log($"[LevelSelectDesigner] {_consoleStatusMsg} Generate to build it.");
        }

        if (!junc.pathIds.Contains(path.pathId)) junc.pathIds.Add(path.pathId);
        RefreshJunctionLeadIns(junc);
    }

    // ══════════════════════════════════════════════════════════════
    // THE SQUARE
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Where a crossroads hub stands, which way it faces, and how big it is. Worked out the same
    /// way for the lead-ins as the designer lays out and for Generate, so they always agree.
    /// </summary>
    private struct CrossroadsFrame
    {
        public string nodeId;
        public LevelSelectDesignerData.DesignerPath through;
        public LevelSelectDesignerData.DesignerPath plusSide;    // leaves along +across
        public LevelSelectDesignerData.DesignerPath minusSide;   // leaves along -across

        public Vector3 centre;   // the junction node
        public Vector3 along;    // the way the river running through travels across the hub
        public Vector3 across;   // flat, square to along, toward plusSide

        // How far the hub's open ends stand out along the river running through, and how far
        // out the two side rivers stop — where the mouth patch picks their sections up.
        public float halfAlong;
        public float collar;

        // The side river both openings are cut at the width of, and the other one when it is a
        // different width — left without an opening, its end capped against the hub.
        public LevelSelectDesignerData.DesignerPath openingShape;
        public LevelSelectDesignerData.DesignerPath tooNarrow;

        // The four drawn headings and how far each is off its side of the square, for the log.
        public string headings;
        public float  worstOff;
    }

    // How far a river may be drawn off square to its side of the hub before Generate says so.
    private const float CrossroadsSquareTolerance = 45f;

    private bool TryCrossroadsFrame(string nodeId, out CrossroadsFrame f)
    {
        f = default;
        if (!CrossroadsRivers(nodeId, out var through, out var first, out var second)) return false;

        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node == null) return false;
        Vector3 centre = node.worldPosition;

        // Out from the junction toward the first node past the lead-ins — never a lead-in, which
        // is placed off this very frame and would chase its own tail.
        Vector3 Out(LevelSelectDesignerData.DesignerPath p, string neighbourId)
        {
            Vector3 d = _data.NodeWorldPosition(JunctionFarNode(p, nodeId, neighbourId)) - centre;
            d.y = 0f;
            return d.sqrMagnitude < 1e-8f ? Vector3.zero : d.normalized;
        }

        int     ti      = through.nodeIds.IndexOf(nodeId);
        Vector3 ahead   = Out(through, through.nodeIds[ti + 1]);
        Vector3 behind  = Out(through, through.nodeIds[ti - 1]);
        Vector3 headA   = Out(first,   first.nodeIds[1]);
        Vector3 headB   = Out(second,  second.nodeIds[1]);

        // The square that suits all four best: four sides a quarter turn apart, so each heading's
        // angle is taken four times over and averaged round the circle.
        float c = 0f, s = 0f;
        foreach (var h in new[] { ahead, behind, headA, headB })
        {
            if (h == Vector3.zero) continue;
            float a = Mathf.Atan2(h.x, h.z) * 4f;
            c += Mathf.Cos(a);
            s += Mathf.Sin(a);
        }

        Vector3 travel = ahead - behind;
        if (travel.sqrMagnitude < 1e-8f) travel = ahead != Vector3.zero ? ahead : Vector3.forward;
        travel.Normalize();

        float baseAngle = c * c + s * s > 1e-10f ? Mathf.Atan2(s, c) * 0.25f
                                                 : Mathf.Atan2(travel.x, travel.z);

        // Along is whichever of the square's four sides lies nearest the way the river runs.
        Vector3 along = Vector3.forward;
        float   best  = float.MinValue;
        for (int k = 0; k < 4; k++)
        {
            float   a = baseAngle + k * Mathf.PI * 0.5f;
            Vector3 d = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
            float   dot = Vector3.Dot(d, travel);
            if (dot > best) { best = dot; along = d; }
        }

        // The side each river goes to: the one it leans toward more.
        Vector3 across = Vector3.Cross(Vector3.up, along).normalized;
        bool    firstPlus = Vector3.Dot(headA, across) >= Vector3.Dot(headB, across);

        f.nodeId    = nodeId;
        f.through   = through;
        f.plusSide  = firstPlus ? first  : second;
        f.minusSide = firstPlus ? second : first;
        f.centre    = centre;
        f.along     = along;
        f.across    = across;

        // Both openings sit on the same rings, so they have to be one width. The wider side river
        // sets it; one that differs is left without an opening.
        var main  = RunProfileFor(through, through.riverName);
        var profA = RunProfileForRiver(first.riverName);
        var profB = RunProfileForRiver(second.riverName);

        var  colsA = RiverMeshBuilder.TopColumns(profA, MeshEdge);
        var  colsB = RiverMeshBuilder.TopColumns(profB, MeshEdge);
        bool same  = colsA.Count == colsB.Count;
        for (int i = 0; same && i < colsA.Count; i++) same = Mathf.Abs(colsA[i] - colsB[i]) < 0.0001f;

        bool aWider = profA.OuterWidth >= profB.OuterWidth;
        f.openingShape = same || aWider ? first : second;
        f.tooNarrow    = same ? null : aWider ? second : first;
        var side       = f.openingShape == first ? profA : profB;

        // Long enough along to hold both openings with a ring to spare, and the side rivers
        // stopped just as far out — so the hub is square. A collar further out than a branch
        // needs only carries the opening's section on further (mesh harness, 2026-11-10).
        const float Square = Mathf.PI * 0.5f;
        float collar = RiverMeshBuilder.RunCollar(main, side, Square, MeshEdge);
        f.halfAlong  = Mathf.Max(collar, RiverMeshBuilder.JunctionSpan(main, side, Square) + MeshEdge);
        f.collar     = f.halfAlong;

        // How far each drawn heading is off the side of the square it meets.
        float Off(Vector3 h, Vector3 face) => h == Vector3.zero ? 0f : Vector3.Angle(h, face);
        Vector3 hPlus  = firstPlus ? headA : headB;
        Vector3 hMinus = firstPlus ? headB : headA;
        float oAhead = Off(ahead, along), oBehind = Off(behind, -along);
        float oPlus  = Off(hPlus, across), oMinus = Off(hMinus, -across);
        f.worstOff = Mathf.Max(Mathf.Max(oAhead, oBehind), Mathf.Max(oPlus, oMinus));
        f.headings = $"'{through.segmentId}' on {oAhead:F1}° / back {oBehind:F1}°, " +
                     $"'{f.plusSide.segmentId}' {oPlus:F1}°, '{f.minusSide.segmentId}' {oMinus:F1}° off square";
        return true;
    }

    /// <summary>
    /// The lead-in spots of a crossroads: on the hub's four axes, at the junction's height, the
    /// Lead-in Distance out past where each river meets the hub. False when the junction is not
    /// a crossroads.
    /// </summary>
    private bool CrossroadsLeadInSpots(
        LevelSelectDesignerData.DesignerJunction junc,
        List<(LevelSelectDesignerData.DesignerPath, string, Vector3)> spots)
    {
        if (!TryCrossroadsFrame(junc.nodeId, out var f)) return false;

        float extra = Mathf.Max(0f, _data.junctionLeadInDistance);

        int ti = f.through.nodeIds.IndexOf(junc.nodeId);
        spots.Add((f.through, f.through.nodeIds[ti - 1], f.centre - f.along * (f.halfAlong + extra)));
        spots.Add((f.through, f.through.nodeIds[ti + 1], f.centre + f.along * (f.halfAlong + extra)));
        spots.Add((f.plusSide,  f.plusSide.nodeIds[1],  f.centre + f.across * (f.collar + extra)));
        spots.Add((f.minusSide, f.minusSide.nodeIds[1], f.centre - f.across * (f.collar + extra)));
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // GENERATE
    // ══════════════════════════════════════════════════════════════

    // Every crossroads hub this Generate builds, by junction node.
    private readonly Dictionary<string, CrossroadsFrame> _crossroadsHubs = new();

    // Legs of a river running through a hub that end, or start, on it — left open there, as the
    // hub carries the section on.
    private readonly HashSet<string> _hubOpenStart = new();
    private readonly HashSet<string> _hubOpenEnd   = new();

    // A side river too narrow for the hub's openings: its end is capped against the hub instead.
    private readonly HashSet<string> _hubCappedSides = new();

    /// <summary>
    /// The pre-pass for crossroads: finds every hub, and files each side river's start the way a
    /// branch's is filed — heading, collar, water and the river it leaves — so the ordinary
    /// branch trim stops it a collar out, square to its side of the hub.
    /// </summary>
    private void PrepareCrossroadsHubs(List<LevelSelectDesignerData.DesignerJunction> junctions)
    {
        _crossroadsHubs.Clear();
        _hubOpenStart.Clear();
        _hubOpenEnd.Clear();
        _hubCappedSides.Clear();

        foreach (var junc in junctions)
        {
            if (junc == null || _crossroadsHubs.ContainsKey(junc.nodeId)) continue;
            if (!TryCrossroadsFrame(junc.nodeId, out var f)) continue;

            _crossroadsHubs[junc.nodeId]         = f;
            _correctedNodePositions[junc.nodeId] = f.centre;

            FileHubSide(f, f.plusSide,   f.across);
            FileHubSide(f, f.minusSide, -f.across);

            Debug.Log($"[CrossroadsDbg] Hub at {junc.nodeId} ({f.centre.x:F2}, {f.centre.y:F2}, {f.centre.z:F2}): " +
                      $"along {Mathf.Atan2(f.along.x, f.along.z) * Mathf.Rad2Deg:F1}°, " +
                      $"{f.halfAlong * 2f:F3} along × collar {f.collar:F3}; {f.headings}.");

            if (f.worstOff > CrossroadsSquareTolerance)
                Debug.LogWarning($"[LevelSelectDesigner] Crossroads at {junc.nodeId}: a river is drawn more " +
                                 $"than {CrossroadsSquareTolerance:F0}° off square to its side of the hub " +
                                 $"({f.headings}) — it is turned square at the hub regardless.");

            if (f.tooNarrow != null)
                Debug.LogWarning($"[LevelSelectDesigner] Crossroads at {junc.nodeId}: '{PathDisplayName(f.tooNarrow)}' " +
                                 $"isn't the same width as '{PathDisplayName(f.openingShape)}' — its side " +
                                 "of the hub is left closed and its end capped. Give it the same Run Shape.");
        }
    }

    private void FileHubSide(CrossroadsFrame f, LevelSelectDesignerData.DesignerPath side, Vector3 dir)
    {
        string key = BranchKey(f.nodeId, side.pathId);
        _junctionPerpDirections[key] = dir;
        _junctionBranchStart[key]    = f.collar;

        if (side == f.tooNarrow)
            _hubCappedSides.Add(side.pathId);
        else
        {
            // Its water reaches back over the opening to the hub's centreline, cut where it
            // crosses the edge of the hub's water.
            _junctionWaterLeadIn[key] = f.collar;
            _junctionJoin[key]        = (f.centre, dir, f.through.riverName);
        }

        // Top = LEFT of travel, Bottom = RIGHT — the T / B the canvas labels a branch with.
        float cross = SplineSplitUtility.CrossXZ(f.along, dir);
        bool  right = cross > 0f, left = cross < 0f;
        if (side.isRightPath != right || side.isLeftPath != left)
        {
            Undo.RecordObject(_data, "Crossroads branch side");
            side.isRightPath = right;
            side.isLeftPath  = left;
            EditorUtility.SetDirty(_data);
        }
    }

    // Whether the river running through is cut into legs at this node.
    private bool CutsAtCrossroads(LevelSelectDesignerData.DesignerPath path, string nodeId)
        => _crossroadsHubs.TryGetValue(nodeId, out var f) && f.through.pathId == path.pathId;

    // A side river of a hub, capped against it because it is not the openings' width.
    private bool CappedAtHub(LevelSelectDesignerData.DesignerPath path)
        => path != null && _hubCappedSides.Contains(SourcePathId(path));

    /// <summary>
    /// Cuts a leg of a river running through a hub where its curve reaches the hub's open end,
    /// and stands that end exactly on the hub's axis, heading straight along it — the hub's own
    /// end ring is there, so the two meet ring on ring. False when this end isn't on a hub.
    /// </summary>
    private bool TrimAgainstHub(ref Spline spline, Transform space,
                                LevelSelectDesignerData.DesignerPath path, string nodeId, bool fromEnd)
    {
        if (!_crossroadsHubs.TryGetValue(nodeId, out var hub)) return false;
        if (hub.through == null || SourcePathId(path) != hub.through.pathId) return false;
        if (spline == null || spline.Count < 2) return false;

        // Out from the hub toward this leg: back the way the river came for the leg arriving, on
        // along it for the leg leaving.
        Vector3 outward = fromEnd ? -hub.along : hub.along;

        var curve = spline;
        float Ahead(float t)
        {
            Vector3 d = space.TransformPoint((Vector3)curve.EvaluatePosition(t)) - hub.centre;
            d.y = 0f;
            return Vector3.Dot(d, outward) - hub.halfAlong;
        }

        // Walk out from the hub end until the curve is past the hub's end, then close in on it.
        const int Samples = 256;
        float inside = fromEnd ? 1f : 0f, tCut = -1f;
        for (int k = 1; k <= Samples; k++)
        {
            float t = fromEnd ? 1f - (float)k / Samples : (float)k / Samples;
            if (Ahead(t) < 0f) { inside = t; continue; }

            float a = inside, b = t;
            for (int it = 0; it < 32; it++)
            {
                float m = (a + b) * 0.5f;
                if (Ahead(m) >= 0f) b = m; else a = m;
            }
            tCut = b;
            break;
        }
        if (tCut < 0f)
        {
            Debug.LogWarning($"[LevelSelectDesigner] '{path.segmentId}' never gets clear of the crossroads " +
                             $"hub at {nodeId} — move its next node further out.");
            return false;
        }

        // How far the drawn curve was from meeting the hub square and centred — what the cut
        // below straightens out.
        Vector3 crossWorld = space.TransformPoint((Vector3)spline.EvaluatePosition(tCut));
        Vector3 faceWorld  = hub.centre + outward * hub.halfAlong;
        Vector3 tanWorld   = space.TransformDirection((Vector3)spline.EvaluateTangent(tCut));
        tanWorld.y = 0f;
        Vector3 sideways = crossWorld - faceWorld;
        sideways.y = 0f;
        Debug.Log($"[CrossroadsDbg] '{path.segmentId}' {(fromEnd ? "arrives at" : "leaves")} hub {nodeId}: " +
                  $"drawn curve crosses the hub's end {sideways.magnitude:F4} off centre, " +
                  $"{Vector3.Angle(tanWorld, hub.along):F2}° off its axis.");

        int subs  = path.curveSubdivisions > 0 ? path.curveSubdivisions : 5;
        int steps = subs * Mathf.Max(1, spline.Count - 1);

        const float MinKnotGap = 0.02f;
        var positions = new List<float3>();
        void Place(float3 p)
        {
            if (positions.Count > 0 &&
                math.distance(positions[positions.Count - 1], p) < MinKnotGap) return;
            positions.Add(p);
        }

        // The end on the hub stands on the hub's axis, at the hub's height.
        Vector3 cutLocal = space.InverseTransformPoint(faceWorld);
        float3  cut      = new float3(cutLocal.x, cutLocal.y, cutLocal.z);

        Place(fromEnd ? spline.EvaluatePosition(0f) : cut);
        foreach (float t in ResampleTs(spline, steps, path.angularHeights))
            if (fromEnd ? (t > 0f && t < tCut) : (t > tCut && t < 1f))
                Place(spline.EvaluatePosition(t));

        float3 last = fromEnd ? cut : spline.EvaluatePosition(1f);
        if (positions.Count > 0 &&
            math.distance(positions[positions.Count - 1], last) < MinKnotGap)
            positions[positions.Count - 1] = last;
        else
            positions.Add(last);

        if (positions.Count < 2) return false;

        spline = SplineSplitUtility.BuildSplineFromPositions(positions, TangentMode.AutoSmooth);
        StraightenHeights(spline, path.angularHeights);

        // Heading straight along the hub's axis at that end. Broken first, then the heading into
        // the knot's rotation — see SetKnotHeading.
        int   at     = fromEnd ? spline.Count - 1 : 0;
        spline.SetTangentMode(at, TangentMode.Broken);
        var   knot   = spline[at];
        float tanLen = math.length(fromEnd ? knot.TangentIn : knot.TangentOut);
        if (tanLen < 0.0001f) tanLen = 0.333f;
        SetKnotHeading(spline, at, space.InverseTransformDirection(hub.along), tanLen, leading: !fromEnd);

        (fromEnd ? _hubOpenEnd : _hubOpenStart).Add(path.pathId);
        return true;
    }

    /// <summary>
    /// Builds the hub piece for every crossroads on this river running through — straight along
    /// the hub's axis, open at both ends for the legs either side, with an opening each side for
    /// the two side rivers. It is filed under the river running through, so it is cleared and
    /// rebuilt with it.
    /// </summary>
    private void BuildCrossroadsHubsOn(LevelSelectDesignerData.DesignerPath drawn, GameObject parent)
    {
        foreach (var hub in _crossroadsHubs.Values)
            if (hub.through != null && hub.through.pathId == drawn.pathId)
                BuildCrossroadsHub(hub, parent);
    }

    private void BuildCrossroadsHub(CrossroadsFrame hub, GameObject parent)
    {
        string name    = $"{SanitiseAssetName(hub.through.segmentId ?? "Segment")}_Crossroads_" +
                         hub.nodeId.Substring(0, Mathf.Min(8, hub.nodeId.Length));
        string runName = RiverRunMeshName(name);

        var go = NewSegmentObject(name, parent, true);

        Vector3 from = go.transform.InverseTransformPoint(hub.centre - hub.along * hub.halfAlong);
        Vector3 to   = go.transform.InverseTransformPoint(hub.centre + hub.along * hub.halfAlong);
        // Broken keeps the straight tangents laid along the line. Linear zeroes them, which
        // leaves the two end rings with no heading at all — they were built facing world +z,
        // a quarter turn off on a hub running east–west, and swung its walls across the water.
        var spline = SplineSplitUtility.BuildSplineFromPositions(
            new List<float3> { new float3(from.x, from.y, from.z), new float3(to.x, to.y, to.z) },
            TangentMode.Broken);

        var profile = RunProfileFor(hub.through, hub.through.riverName);

        var mouths = new List<RiverRunMesh.Mouth>();
        void Open(LevelSelectDesignerData.DesignerPath side, Vector3 dir)
        {
            if (side == null || side == hub.tooNarrow) return;
            mouths.Add(new RiverRunMesh.Mouth
            {
                riverName = side.riverName,
                centre    = go.transform.InverseTransformPoint(hub.centre),
                direction = go.transform.InverseTransformDirection(dir).normalized,
                collar    = hub.collar,
            });
        }
        Open(hub.plusSide,   hub.across);
        Open(hub.minusSide, -hub.across);

        var notches = ToNotches(mouths);
        if (!SampleRun(spline, MeshEdge, profile, notches, out var centres, out var forwards))
        {
            Debug.LogWarning($"[LevelSelectDesigner] Crossroads hub at {hub.nodeId} could not be swept.");
            return;
        }

        Vector3 alongLocal = go.transform.InverseTransformDirection(hub.along);
        Debug.Log($"[CrossroadsDbg] Hub {hub.nodeId} end rings: first {Vector3.Angle(forwards[0], alongLocal):F2}°, " +
                  $"last {Vector3.Angle(forwards[forwards.Count - 1], alongLocal):F2}° off along " +
                  $"(lengths {forwards[0].magnitude:F3} / {forwards[forwards.Count - 1].magnitude:F3}).");

        var built = RiverMeshBuilder.BuildRun(profile, centres, forwards, notches, MeshEdge,
                                              capStart: false, capEnd: false, StoneShadingForBuild,
                                              StoneDesignation.CrossroadsHubs, CrossroadsHubKinds);
        if (IsNaturalRun(hub.through))
            ShadeAsNaturalRun(built, go.transform.localToWorldMatrix, true, centres, mouths);

        var mesh = SaveGeneratedMesh(runName, built);
        if (mesh == null) return;

        var runGO = NewMeshChild(go, runName, mesh);
        runGO.transform.localPosition = Vector3.zero;
        runGO.transform.localRotation = Quaternion.identity;
        runGO.GetComponent<MeshRenderer>().sharedMaterial = RunMaterialFor(hub.through);

        var record = runGO.AddComponent<RiverRunMesh>();
        runGO.AddComponent<RiverRunFogRepellers>();

        // Filed under the river running through. The '#pool' tag is what everything that finds a
        // run's drawn path by its id cuts at, as it does for a leg.
        record.riverName         = hub.through.riverName;
        record.pathId            = $"{hub.through.pathId}#pool-crossroads-{hub.nodeId}";
        record.crossroadsNodeId  = hub.nodeId;
        record.meshAssetName     = runName;
        record.waterSortingOrder = WaterSortingOrder(hub.through);
        record.capStart          = false;
        record.capEnd            = false;
        record.naturalRun        = IsNaturalRun(hub.through);
        record.RecordSpline(spline);
        record.mouths            = mouths;
        record.pathNodes         = new List<RiverRunMesh.PathNode>();

        RefreshWater(record, profile, centres, forwards);
        RefreshBanks(record, profile, centres, forwards, notches, false, false);

        Debug.Log($"[LevelSelectDesigner] Crossroads hub on '{hub.through.segmentId}' at {hub.nodeId}: " +
                  $"'{hub.plusSide.segmentId}' and '{hub.minusSide.segmentId}' leave either side " +
                  $"({mouths.Count} opening(s), {centres.Count} rings).");
    }

    // The hub's own stones for its outer, rim and channel — Auto (0) leaves a part on the River
    // Runs choice. Null with no structure preset to read them from.
    private Vector3? CrossroadsHubKinds
    {
        get
        {
            var sh = StoneShadingForBuild;
            if (sh == null) return null;
            return new Vector3((float)sh.crossroadsHubOuterFaces, (float)sh.crossroadsHubRim,
                               (float)sh.crossroadsHubChannel);
        }
    }
}

#endif
