using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Run Type — what a path's river run is built as (see <see cref="LevelSelectDesignerData.RunType"/>).
///
/// A Structural River Run is the stone run as it always was. A Landscape Natural River Run is the
/// same section in the landscape's own material, with two settings of its own: Rim Rounding, and
/// Outer Walls, which can come off where Landscape Influence brings the ground up to the rim to
/// stand in for them.
///
/// The style belongs to the path, not to the river's Run Shape, so it is stamped onto a COPY of
/// the river's profile (<see cref="RunProfileFor(LevelSelectDesignerData.DesignerPath, string)"/>)
/// for everything built from that run: the run, its water, its rim nodes, and the mouth patches
/// it is carried into a junction or a pool by. A pool is built as the river it takes its shape
/// from (<see cref="LevelSelectDesignerData.PoolRiverName"/>): rounded rim and island edge,
/// walls off, landscape material, and the ground lifted round it by that river's path.
/// </summary>
public partial class LevelDesigner
{
    private static bool IsNaturalRun(LevelSelectDesignerData.DesignerPath path)
        => path != null && path.runType == LevelSelectDesignerData.RunType.LandscapeNaturalRiverRun;

    // The walls only come off where the ground is brought up to the rim to stand in for them.
    private static bool RunWallsOff(LevelSelectDesignerData.DesignerPath path)
        => IsNaturalRun(path) && !path.outerWalls
        && path.landscapeInfluence && path.landscapeToOuterRim;

    // Two runs meeting end to end at a river split carry on into each other only when they are
    // built alike.
    private static string RunStyleKey(LevelSelectDesignerData.DesignerPath path)
        => IsNaturalRun(path)
         ? $"Natural|{Mathf.Clamp01(path.rimRounding):F4}|{RunWallsOff(path)}|{RunOuterFlare(path):F4}"
         : "Structural";

    // The flare is the outer corner stretched out and down, so it only exists with the walls on.
    private static float RunOuterFlare(LevelSelectDesignerData.DesignerPath path)
        => IsNaturalRun(path) && !RunWallsOff(path) ? Mathf.Max(0f, path.outerFlare) : 0f;

    // A Landscape Natural run's rings stand their own Ring Spacing apart (Procedural Generation >
    // Complexity > Natural River Runs; until set, 1.25× a structural run's, as they always were).
    // Stamped as a share of the structural spacing, which BuildRingStops multiplies back out.
    // Across the section nothing changes, so its pools and junctions still meet it line for line.
    private float NaturalRingSpacing
    {
        get
        {
            var   cx         = GeneratedMeshComplexity.Current;
            float structural = cx.RiverRingSpacing(MeshEdge);
            return cx.RiverNaturalRingSpacing(MeshEdge) / Mathf.Max(0.0001f, structural);
        }
    }

    // Ring Spacing Max, the same kind of share as the spacing above, for either kind of run.
    private float RingSpacingMaxShare(bool natural)
    {
        var   cx         = GeneratedMeshComplexity.Current;
        float structural = Mathf.Max(0.0001f, cx.RiverRingSpacing(MeshEdge));
        return (natural ? cx.RiverNaturalRingSpacingMax(MeshEdge) : cx.RiverRingSpacingMax(MeshEdge)) / structural;
    }

    /// <summary>The river's Run Shape, with this path's Run Type stamped on a copy of it.</summary>
    private RiverProfile RunProfileFor(LevelSelectDesignerData.DesignerPath path, string riverName)
    {
        var profile = _data.ProfileFor(riverName).Clone();
        profile.rimRounding = IsNaturalRun(path) ? Mathf.Clamp01(path.rimRounding) : 0f;
        profile.wallsOff    = RunWallsOff(path);
        profile.outerFlare  = RunOuterFlare(path);
        profile.ringSpacing = IsNaturalRun(path) ? NaturalRingSpacing : 1f;
        profile.ringSpacingMax       = RingSpacingMaxShare(IsNaturalRun(path));
        profile.ringSpacingDiversity = IsNaturalRun(path)
            ? GeneratedMeshComplexity.Current.RiverNaturalRingSpacingDiversity
            : GeneratedMeshComplexity.Current.RiverRingSpacingDiversity;
        profile.angularWidths = path != null ? Mathf.Clamp01(path.angularWidths) : 0f;

        // Bank Noise: a run's is only built once the run is sampled (RiverMeshBuilder.StampBankLine),
        // so a mouth patch read from this same copy stays as it was. A pool built from this copy
        // wobbles round its own circle instead (RiverMeshBuilder.PoolBankWarpOf).
        profile.bankNoise       = IsNaturalRun(path) ? Mathf.Max(0f, path.bankNoise) : 0f;
        profile.bankNoiseLength = path != null ? Mathf.Max(0.1f, path.bankNoiseLength) : 4f;
        // Off the drawn path's id, so a leg (cut at a pool or a crossroads hub) wobbles the same
        // on Generate as on a rebuild, which reads the drawn path.
        profile.bankNoiseSeed   = BankNoiseSeed(SourcePathId(path));
        profile.bankWaterLevel  = _data.waterLevel;
        profile.bankLine        = null;
        profile.bankQuiet       = null;
        profile.bankMouths      = null;
        return profile;
    }

    // A run's own copy also carries the width at each node of its path, in its own space.
    private RiverProfile RunProfileFor(RiverRunMesh record)
    {
        var path    = PathForRunOrRiver(record);
        var profile = RunProfileFor(path, record.riverName);
        StampRunWidths(profile, record);
        StampRunPortholes(profile, path, record);
        StampRunBankQuiet(profile, path, record);
        return profile;
    }

    // The same path always wobbles the same way: its seed comes off its id, not the session.
    private static int BankNoiseSeed(string pathId)
    {
        unchecked
        {
            uint h = 2166136261u;
            foreach (char ch in pathId ?? "") { h ^= ch; h *= 16777619u; }
            return (int)(h & 0x3FFFFFFF);
        }
    }

    /// <summary>
    /// Where a run's Bank Noise is held still: the path's nodes that build something from the
    /// run's section at one spot — a rim node, a bridge, an archway, a porthole — each over the
    /// run's width plus what it reaches along the river. The run's ends and its junction mouths
    /// are held by the builder itself.
    /// </summary>
    private void StampRunBankQuiet(RiverProfile profile, LevelSelectDesignerData.DesignerPath path,
                                   IList<string> nodeIds, IList<Vector3> positions)
    {
        profile.bankQuiet = null;
        if (profile.bankNoise <= 0f || nodeIds == null || positions == null) return;

        var   quiet = new List<Vector4>();
        float half  = profile.OuterWidth * 0.5f;
        int   n     = Mathf.Min(nodeIds.Count, positions.Count);
        for (int i = 0; i < n; i++)
        {
            string id    = nodeIds[i];
            float  reach = -1f;

            var rim = _data.RimNodeAt(id);
            if (rim != null) reach = Mathf.Max(reach, rim.radius);

            var bridge = _data.BridgeAt(id);
            if (bridge != null) reach = Mathf.Max(reach, bridge.deckWidth * 0.5f + Mathf.Abs(bridge.offsetAlong));

            var arch = path != null ? _data.ArchwayAt(id, SourcePathId(path)) ?? _data.ArchwayAt(id, path.pathId) : null;
            if (arch != null) reach = Mathf.Max(reach, arch.thickness * 0.5f);

            var hole = _data.RiverPortholeAt(id);
            if (hole != null && hole.enabled) reach = Mathf.Max(reach, hole.radius + Mathf.Abs(hole.offsetAlong));

            if (reach < 0f) continue;
            var p = positions[i];
            quiet.Add(new Vector4(p.x, p.y, p.z, reach + half));
        }
        if (quiet.Count > 0) profile.bankQuiet = quiet.ToArray();
    }

    private void StampRunBankQuiet(RiverProfile profile, LevelSelectDesignerData.DesignerPath path,
                                   RiverRunMesh record)
    {
        if (record?.pathNodes == null) { profile.bankQuiet = null; return; }
        StampRunBankQuiet(profile, path, record.pathNodes.Select(p => p.nodeId).ToList(),
                          record.pathNodes.Select(p => p.position).ToList());
    }

    private LevelSelectDesignerData.DesignerPath PathForRunOrRiver(RiverRunMesh record)
        => PathForRun(record) ?? PathForRiver(record.riverName);

    // A mouth or a join only knows the river by name; its path is the one drawn with that name.
    private RiverProfile RunProfileForRiver(string riverName)
        => RunProfileFor(PathForRiver(riverName), riverName);

    private LevelSelectDesignerData.DesignerPath PathForRiver(string riverName)
    {
        string name = riverName ?? "";
        return _data.paths.Find(p => p != null && (p.riverName ?? "") == name);
    }

    // A pool, and every river arriving at it, reads the path that actually reaches it — not the
    // first path drawn under that river's name. A river split into paths at a river split can be
    // built differently on each side, and only the one that arrives decides the pool.
    private LevelSelectDesignerData.DesignerPath PoolPath(LevelSelectDesignerData.DesignerPool pool)
    {
        var arrivals = _data.PathsAtPool(pool);
        return arrivals.Count > 0 ? arrivals[0].path : null;
    }

    private RiverProfile PoolProfileFor(LevelSelectDesignerData.DesignerPool pool)
        => RunProfileFor(PoolPath(pool), _data.PoolRiverName(pool));

    private RiverProfile ArrivingProfileFor(LevelSelectDesignerData.DesignerPool pool, string riverName)
    {
        string name = riverName ?? "";
        var    path = pool != null
                    ? _data.PathsAtPool(pool).Find(a => (a.path.riverName ?? "") == name).path
                    : null;
        return RunProfileFor(path ?? PathForRiver(riverName), riverName);
    }

    // The designer pool a generated pool was built from — its mesh is named off the pool's node.
    private LevelSelectDesignerData.DesignerPool PoolForRecord(RiverPoolMesh record)
        => record == null ? null : _data.pools.Find(p => p != null && PoolMeshName(p) == record.meshAssetName);

    /// <summary>The Run Type, under the path's river name. Its natural-run settings are drawn
    /// in the Run Shape section. Returns true when it changed, so the runs rebuild.</summary>
    private bool DrawPathRunType(LevelSelectDesignerData.DesignerPath path)
    {
        var type = (LevelSelectDesignerData.RunType)EditorGUILayout.EnumPopup(
            new GUIContent("Run Type",
                "What this path's river run is built as: the stone Structural River Run, or a " +
                "Landscape Natural River Run in the landscape's material."),
            path.runType);

        if (type == path.runType) return false;

        Undo.RecordObject(_data, "Edit Run Type");
        path.runType = type;
        EditorUtility.SetDirty(_data);
        return true;
    }

    /// <summary>A natural run's own two settings, drawn under Run Shape. They still belong to
    /// the path, not the river's shared shape. Returns true when either changed.</summary>
    private bool DrawNaturalRimSettings(LevelSelectDesignerData.DesignerPath path)
    {
        if (!IsNaturalRun(path)) return false;

        float rounding = path.rimRounding;
        bool  walls    = path.outerWalls;

        rounding = EditorGUILayout.Slider(
            new GUIContent("Rim Rounding",
                "0 keeps the rim flat with square corners, 1 rounds it fully. With the outer " +
                "walls off only the channel side rounds, so the outer edge stays level with " +
                "the ground."),
            rounding, 0f, 1f);

        // Only offered while the ground is brought up to the rim to take the walls' place.
        if (path.landscapeInfluence && path.landscapeToOuterRim)
            walls = EditorGUILayout.Toggle(
                new GUIContent("Outer Walls",
                    "Off leaves the run without outer walls, so the landscape runs straight " +
                    "onto its rim."),
                walls);

        // The outer corner stretched out and down past the rim — only while there is a wall.
        float flare = path.outerFlare;
        if (!RunWallsOff(path))
            flare = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Outer Flare",
                    "How far, in world units, the outer corner is stretched out past the rim's " +
                    "outer edge — and how far it drops by the same — before the outer wall goes " +
                    "on down vertically. 0 is the plain vertical wall. A junction's branch starts " +
                    "further out to clear it, which takes a Generate."),
                flare));

        // The banks wobbling in and out along the river, at the waterline.
        float noise = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Bank Noise Amount",
                "How far, in world units, each bank wobbles in and out at the waterline — each " +
                "bank on its own noise. The rim's outer edge stays put, and the water follows the " +
                "bank. Eases out at the run's ends, junction mouths, rim nodes, bridges, archways " +
                "and portholes. A pool assigned to this river wobbles round its circle the same " +
                "way, held still across each river's mouth. Held to what the bank has room for. " +
                "0 is a straight bank."),
            path.bankNoise));
        float noiseLength = Mathf.Max(0.1f, EditorGUILayout.FloatField(
            new GUIContent("Bank Noise Length",
                "How far along the river, in world units, one wobble of the Bank Noise runs — and " +
                "how far it takes to ease out."),
            path.bankNoiseLength));

        if (rounding == path.rimRounding && walls == path.outerWalls && flare == path.outerFlare &&
            noise == path.bankNoise && noiseLength == path.bankNoiseLength)
            return false;

        Undo.RecordObject(_data, "Edit Rim Rounding");
        path.rimRounding     = rounding;
        path.outerWalls      = walls;
        path.outerFlare      = flare;
        path.bankNoise       = noise;
        path.bankNoiseLength = noiseLength;
        EditorUtility.SetDirty(_data);
        return true;
    }

    /// <summary>
    /// Rebuilds what a change to a path's Run Type reaches: its own runs, the runs and pools it
    /// is carried into, and the landscape round them (the pool rebuild re-traces it). A path at
    /// a river split rebuilds every run, since whether the two ends there close off depends on
    /// both of them.
    /// </summary>
    private void ApplyRunType(LevelSelectDesignerData.DesignerPath path)
    {
        if (HeldByGenerateLock("ApplyRunType", path?.pathId)) return;
        if (path == null) return;

        bool atJoin = path.nodeIds.Count > 0 &&
                      (_data.RiverJoinAt(path.nodeIds[0]) != null ||
                       _data.RiverJoinAt(path.nodeIds[path.nodeIds.Count - 1]) != null);

        RebuildRunMeshes(atJoin ? null : path.riverName);
    }

    /// <summary>
    /// Whether the run ending at a river split on <paramref name="nodeId"/> is built differently
    /// from the run it meets there. If it is, neither carries on into the other: each closes on
    /// its own flat end, and only the water crosses.
    /// </summary>
    private bool RunStyleBreaksAt(LevelSelectDesignerData.DesignerPath path, string nodeId)
    {
        if (path == null || _data.RiverJoinAt(nodeId) == null) return false;

        string own  = SourcePathId(path);
        string mine = RunStyleKey(path);

        foreach (var other in _data.paths)
        {
            if (other == null || other.pathId == own || other.nodeIds.Count == 0) continue;
            if (other.nodeIds[0] != nodeId && other.nodeIds[other.nodeIds.Count - 1] != nodeId)
                continue;
            if (RunStyleKey(other) != mine) return true;
        }
        return false;
    }

    private Material RunMaterialFor(LevelSelectDesignerData.DesignerPath path)
    {
        if (!IsNaturalRun(path)) return _data.riverMaterial;

        var landscape = LandscapeMaterial();
        if (landscape != null) return landscape;

        Debug.LogWarning("[LevelSelectDesigner] Landscape Natural River Run: no landscape " +
                         "material found (LandscapeTool's, or 'LevelSelectLandscape'), so the " +
                         "run keeps the Run Material.");
        return _data.riverMaterial;
    }

    // The one the landscape tiles wear, found the way Generate Landscape Tiles finds it.
    private Material LandscapeMaterial()
    {
        var tool = FindLandscapeTool();
        if (tool != null && tool.targetMaterial != null) return tool.targetMaterial;

        var guids = AssetDatabase.FindAssets("LevelSelectLandscape t:Material");
        return guids.Length > 0
            ? AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guids[0]))
            : null;
    }

    /// <summary>
    /// Writes the landscape's rocky noise lean into a natural run's UV1, exactly as a landscape
    /// tile carries it (x the lean without its grain, y how much noise there is), read off the
    /// same hills at each vertex. The landscape material reads UV1 as that and nothing else, so
    /// the run's ups and downs carry on from the ground beside it. A structural run keeps its
    /// seam lines there instead.
    ///
    /// Read when the run is built, so a hill moved afterwards reaches the run on its next rebuild.
    /// </summary>
    /// <summary>
    /// What a natural run, pool or pool rim wall needs to wear the landscape material: the
    /// rocky noise on UV1, and UV2 saying "a natural run" — in place of the stone face kinds the
    /// builder left there, which the landscape shader would otherwise read as a tree.
    ///
    /// <paramref name="basin"/> (a run or a pool, never a rim wall) also sorts its faces for the
    /// Natural Runs designation's Outer Faces and Basin. An outer face (OuterFaceCorners) gets
    /// UV2.z = NaturalOuterFace. Every other face gets its height above the water, in world
    /// metres, in UV2.y with UV2.z = BasinHeightKnown. A run passes the <paramref name="rimLine"/>
    /// it was swept along — the rim top, which the water hangs Water Level under all the way, so a
    /// run that climbs keeps its basin. A pool passes none: its rim top is its own y = 0. With no
    /// water filled there is no basin, but the outer faces are still marked.
    ///
    /// <paramref name="mouths"/> are the rivers carried in across the piece — a run's junction
    /// mouths, a pool's arriving rivers — so the faces of each mouth's patch are sorted against
    /// that river as well as against the piece's own water (see <see cref="TurnedToWorld"/>).
    /// </summary>
    private void ShadeAsNaturalRun(Mesh mesh, Matrix4x4 toWorld, bool basin = false,
                                   IList<Vector3> rimLine = null, IList<RiverRunMesh.Mouth> mouths = null)
    {
        if (mesh == null) return;
        ApplyLandscapeNoise(mesh, toWorld);

        bool  water = basin && _data != null && _data.waterFilled;
        float drop  = water ? _data.waterLevel : 0f;
        var   verts = basin ? mesh.vertices : null;
        var outer = basin ? RunOuterFaceCorners(mesh, verts, rimLine, mouths) : null;

        var mark = new List<Vector4>(mesh.vertexCount);
        for (int i = 0; i < mesh.vertexCount; i++)
        {
            // The faces the run turns to the world wear the Outer Faces variant, never the basin,
            // however far below the water they reach.
            if (outer != null && outer[i])
            {
                mark.Add(new Vector4(LandscapeShadingSettings.NaturalRunMark, 0f,
                                     LandscapeShadingSettings.NaturalOuterFace, 0f));
                continue;
            }
            if (!water)
            {
                mark.Add(new Vector4(LandscapeShadingSettings.NaturalRunMark, 0f, 0f, 0f));
                continue;
            }

            Vector3 v     = verts[i];
            NearestOnRimLine(rimLine, v, out _, out float rimY);
            Vector3 level = new Vector3(v.x, rimY - drop, v.z);
            float   above = toWorld.MultiplyPoint3x4(v).y - toWorld.MultiplyPoint3x4(level).y;
            mark.Add(new Vector4(LandscapeShadingSettings.NaturalRunMark, above,
                                 LandscapeShadingSettings.BasinHeightKnown, 0f));
        }
        mesh.SetUVs(2, mark);
    }

    // The Designer Overlay names of the faces a run or pool turns to the world rather than to the
    // water — the builder's own labels (PartLabels).
    private static readonly HashSet<string> OuterFaceLabels = new HashSet<string>
        { "Outer Wall", "Outer Flare", "Underside", "End", "Porthole" };

    /// <summary>
    /// Per vertex: whether it is a corner of an outer face — one the builder labels as an outer
    /// face (OuterFaceLabels), or one turned to the world: <paramref name="leansOut"/> asks of every
    /// other face, by its label, its normal (the builder's own winding, MeshBuild.Tri, so the way it
    /// looks) and its middle. Every face the builder adds has corners of its own, so a vertex
    /// belongs to exactly one face. Null when the mesh carries no face names.
    /// </summary>
    private static bool[] OuterFaceCorners(Mesh mesh, Vector3[] verts,
                                           System.Func<string, Vector3, Vector3, bool> leansOut)
    {
        var labels = PartLabels.FacesOf(mesh);
        if (labels == null) return null;

        var tris  = mesh.triangles;
        var outer = new bool[mesh.vertexCount];
        for (int f = 0; f < labels.Length && f * 3 + 2 < tris.Length; f++)
        {
            string label = labels[f];
            int    i0 = tris[f * 3], i1 = tris[f * 3 + 1], i2 = tris[f * 3 + 2];

            bool isOuter = label != null && OuterFaceLabels.Contains(label);
            if (!isOuter)
            {
                Vector3 a = verts[i0], b = verts[i1], c = verts[i2];
                isOuter = leansOut(label, Vector3.Cross(b - a, c - b), (a + b + c) / 3f);
            }

            if (isOuter) outer[i0] = outer[i1] = outer[i2] = true;
        }
        return outer;
    }

    /// <summary>
    /// A run's or a pool's outer faces. A Rim face is outer when it leans away from the piece's own
    /// water: the outer half of a rounded rim, falling away to the outer wall — away measured across
    /// the run from its <paramref name="rimLine"/>, or out from a pool's middle.
    ///
    /// The faces of a mouth's patch carry no name, and carry ANOTHER river's section in across the
    /// piece — at a junction the branch's, at a pool the arriving river's. Its outer corner leans
    /// away from that river's line, not from the piece's own water, so asked the Rim question alone
    /// it was never outer: the collar's outer corner wore the Natural Runs variant, and where it fell
    /// below the water, the Basin's, a sliver at every junction and right across each pool mouth. So
    /// a patch face is sorted against both waters — the piece's and the nearest mouth's river.
    /// </summary>
    private static bool[] RunOuterFaceCorners(Mesh mesh, Vector3[] verts, IList<Vector3> rimLine,
                                              IList<RiverRunMesh.Mouth> mouths)
    {
        var rivers = RiverLinesOf(mouths);
        return OuterFaceCorners(mesh, verts, (label, n, mid) =>
        {
            if (label == "Rim") return TurnedToWorld(LeanAlong(n, AwayFromOwnWater(rimLine, mid)), 0f);
            if (label != null || rivers.Count == 0) return false;

            int nearest = 0;
            for (int r = 1; r < rivers.Count; r++)
                if (FlatDistance(rivers[r].centre, mid) < FlatDistance(rivers[nearest].centre, mid)) nearest = r;
            return TurnedToWorld(LeanAlong(n, AwayFromOwnWater(rimLine, mid)),
                                 LeanAlong(n, rivers[nearest].AwayFrom(mid)));
        });
    }

    // Out of a run's or a pool's own water at a point: across the run from the line it was swept
    // along, or out from a pool's middle.
    private static Vector2 AwayFromOwnWater(IList<Vector3> rimLine, Vector3 p)
    {
        if (rimLine == null) return new Vector2(p.x, p.z);
        NearestOnRimLine(rimLine, p, out Vector2 on, out _);
        return new Vector2(p.x, p.z) - on;
    }

    /// <summary>
    /// A river carried in across a piece that is not its own — through a junction's mouth, into a
    /// pool or a lake — as the line it runs along, flat, in the piece's own space.
    /// </summary>
    private struct RiverLine
    {
        public Vector2 centre, along;   // a point on its middle, and the way it runs (unit)
        public float   halfWidth;       // half its outer width — 0 where it is not known

        /// <summary>Out of this river's water at a point: across it from its middle.</summary>
        public Vector2 AwayFrom(Vector3 p)
        {
            Vector2 rel = new Vector2(p.x, p.z) - centre;
            return rel - along * Vector2.Dot(rel, along);
        }
    }

    private static List<RiverLine> RiverLinesOf(IList<RiverRunMesh.Mouth> mouths)
    {
        var lines = new List<RiverLine>();
        if (mouths == null) return lines;
        foreach (var m in mouths)
        {
            if (m == null) continue;
            var along = new Vector2(m.direction.x, m.direction.z);
            if (along.sqrMagnitude < 1e-8f) continue;
            lines.Add(new RiverLine { centre = new Vector2(m.centre.x, m.centre.z), along = along.normalized });
        }
        return lines;
    }

    private static float FlatDistance(Vector2 a, Vector3 p) => Vector2.Distance(a, new Vector2(p.x, p.z));

    // How far a face with normal n leans along a flat direction: the sine of its tilt off level,
    // times how squarely that tilt faces that way. 0 for a level face, or no direction.
    private static float LeanAlong(Vector3 n, Vector2 away)
    {
        Vector2 flat = new Vector2(n.x, n.z);
        if (away.sqrMagnitude <= 1e-8f || flat.sqrMagnitude <= 1e-10f) return 0f;
        return Vector2.Dot(flat, away.normalized) / n.magnitude;
    }

    /// <summary>
    /// Whether a face between two waters is turned to the world rather than to either: it leans
    /// away from one of them further than OuterRimLean, and further than it leans in toward the
    /// other. A rounded outer corner leans away from its own river and at most partly toward the
    /// other water; a channel wall or a rounded inner corner leans fully in toward its own, so
    /// never counts — however a junction is angled. With one water (the other 0) this is just
    /// "leans away from the water", the Rim test as it always was.
    /// </summary>
    private static bool TurnedToWorld(float awayFromOwn, float awayFromRiver) =>
        (awayFromOwn   > OuterRimLean && awayFromOwn   > -awayFromRiver) ||
        (awayFromRiver > OuterRimLean && awayFromRiver > -awayFromOwn);

    // How far a face must lean away from the water to count as an outer face: the sine of the
    // angle off level, ~3°. A flat rim top leans nowhere and stays where it is.
    private const float OuterRimLean = 0.05f;

    /// <summary>
    /// The nearest point across the ground (XZ) on the line a run was swept along, and the rim
    /// top's height there, between its two ends. No line (a pool) is its middle at height 0.
    /// </summary>
    private static void NearestOnRimLine(IList<Vector3> rimLine, Vector3 p, out Vector2 at, out float y)
    {
        at = Vector2.zero;
        y  = 0f;
        if (rimLine == null || rimLine.Count == 0) return;

        at = new Vector2(rimLine[0].x, rimLine[0].z);
        y  = rimLine[0].y;
        if (rimLine.Count == 1) return;

        float best = float.MaxValue;
        var   q    = new Vector2(p.x, p.z);
        for (int i = 0; i + 1 < rimLine.Count; i++)
        {
            Vector2 a   = new Vector2(rimLine[i].x, rimLine[i].z);
            Vector2 ab  = new Vector2(rimLine[i + 1].x, rimLine[i + 1].z) - a;
            float   len = ab.sqrMagnitude;
            float   t   = len > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / len) : 0f;
            Vector2 on  = a + ab * t;
            float   d   = (on - q).sqrMagnitude;
            if (d < best)
            {
                best = d;
                at   = on;
                y    = Mathf.Lerp(rimLine[i].y, rimLine[i + 1].y, t);
            }
        }
    }

    private void ApplyLandscapeNoise(Mesh mesh, Matrix4x4 toWorld)
    {
        if (mesh == null) return;

        var tool   = FindLandscapeTool();
        var ground = LandscapeHillHeight.BuildSurface(
            ActiveHillPoints,
            tool != null ? tool.heightMultiplier : 1f,
            tool != null ? tool.noiseScale       : _data.landscapeNoiseScale,
            null, null, null, null, null, null,
            tool != null ? tool.maps             : null,
            tool != null ? tool.mapArea          : default);

        var verts = mesh.vertices;
        var uv1   = new List<Vector2>(verts.Length);
        foreach (var v in verts)
        {
            Vector3 w     = toWorld.MultiplyPoint3x4(v);
            Vector3 noise = ground.Noise(new Vector2(w.x, w.z));
            uv1.Add(new Vector2(noise.y, noise.z));
        }
        mesh.SetUVs(1, uv1);
    }

    /// <summary>
    /// How far past a walls-off run's outer edge the ground is held level with its rim: one tile
    /// cell corner to corner, plus a little. The tile is planar between its vertices, so the
    /// triangle the edge falls in must have every corner fully lifted, or the ground sags below
    /// the rim right at the edge, with no wall there to hide it.
    /// </summary>
    private static float LandscapeShelf(LandscapeTool tool)
    {
        float cell = 0f;
        if (tool != null)
            foreach (var tile in tool.GetComponentsInChildren<LandscapeTileMesh>())
            {
                Vector3 step = tile.transform.TransformVector(new Vector3(
                    tile.width / Mathf.Max(1, tile.subdivisionsX), 0f,
                    tile.depth / Mathf.Max(1, tile.subdivisionsZ)));
                cell = Mathf.Max(cell, step.magnitude);
            }
        return cell * 1.1f;
    }
}

#endif
