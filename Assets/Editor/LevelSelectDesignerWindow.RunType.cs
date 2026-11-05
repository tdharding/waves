using System.Collections.Generic;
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
public partial class LevelSelectDesignerWindow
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

    /// <summary>The river's Run Shape, with this path's Run Type stamped on a copy of it.</summary>
    private RiverProfile RunProfileFor(LevelSelectDesignerData.DesignerPath path, string riverName)
    {
        var profile = _data.ProfileFor(riverName).Clone();
        profile.rimRounding = IsNaturalRun(path) ? Mathf.Clamp01(path.rimRounding) : 0f;
        profile.wallsOff    = RunWallsOff(path);
        profile.outerFlare  = RunOuterFlare(path);
        profile.angularWidths = path != null ? Mathf.Clamp01(path.angularWidths) : 0f;
        return profile;
    }

    // A run's own copy also carries the width at each node of its path, in its own space.
    private RiverProfile RunProfileFor(RiverRunMesh record)
    {
        var path    = PathForRunOrRiver(record);
        var profile = RunProfileFor(path, record.riverName);
        StampRunWidths(profile, record);
        StampRunPortholes(profile, path, record);
        return profile;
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

        if (rounding == path.rimRounding && walls == path.outerWalls && flare == path.outerFlare)
            return false;

        Undo.RecordObject(_data, "Edit Rim Rounding");
        path.rimRounding = rounding;
        path.outerWalls  = walls;
        path.outerFlare  = flare;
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
    /// </summary>
    private void ShadeAsNaturalRun(Mesh mesh, Matrix4x4 toWorld, bool basin = false,
                                   IList<Vector3> rimLine = null)
    {
        if (mesh == null) return;
        ApplyLandscapeNoise(mesh, toWorld);

        bool  water = basin && _data != null && _data.waterFilled;
        float drop  = water ? _data.waterLevel : 0f;
        var   verts = basin ? mesh.vertices : null;
        int byLabel = 0, byRim = 0, faces = 0;
        var outer = basin ? OuterFaceCorners(mesh, verts, rimLine, out byLabel, out byRim, out faces) : null;

        int outerVerts = 0, basinBelow = 0;
        var mark = new List<Vector4>(mesh.vertexCount);
        for (int i = 0; i < mesh.vertexCount; i++)
        {
            // The faces the run turns to the world wear the Outer Faces variant, never the basin,
            // however far below the water they reach.
            if (outer != null && outer[i])
            {
                outerVerts++;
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
            if (above < 0f) basinBelow++;
            mark.Add(new Vector4(LandscapeShadingSettings.NaturalRunMark, above,
                                 LandscapeShadingSettings.BasinHeightKnown, 0f));
        }
        mesh.SetUVs(2, mark);

        // DEBUG (Natural Runs Outer Faces / Basin): what the bake sorted — remove once confirmed.
        if (basin)
            Debug.Log($"[NaturalRunBasin] {mesh.name} ({(rimLine != null ? "run" : "pool")}): " +
                      $"labelled faces {(outer != null ? faces.ToString() : "NONE")}, outer by label " +
                      $"{(outer != null ? byLabel : 0)}, outer rim half {(outer != null ? byRim : 0)}, " +
                      $"outer verts {outerVerts}/{mesh.vertexCount}, basin verts under water {basinBelow}, " +
                      $"water filled {water} level {drop:F3}");
    }

    // The Designer Overlay names of the faces a run or pool turns to the world rather than to the
    // water — the builder's own labels (PartLabels).
    private static readonly HashSet<string> OuterFaceLabels = new HashSet<string>
        { "Outer Wall", "Outer Flare", "Underside", "End", "Porthole" };

    /// <summary>
    /// Per vertex: whether it is a corner of an outer face — one the builder labels as an outer
    /// face (OuterFaceLabels), or a Rim face turned away from the water: the outer half of a
    /// rounded rim, which falls away to the outer wall. Away is measured across the run from its
    /// <paramref name="rimLine"/>, or out from a pool's middle. Every face the builder adds has
    /// corners of its own, so a vertex belongs to exactly one face. Null when the mesh carries no
    /// face names.
    /// </summary>
    private static bool[] OuterFaceCorners(Mesh mesh, Vector3[] verts, IList<Vector3> rimLine,
                                           out int byLabel, out int byRim, out int faces)
    {
        byLabel = byRim = faces = 0;
        var labels = PartLabels.FacesOf(mesh);
        if (labels == null) return null;

        var tris  = mesh.triangles;
        var outer = new bool[mesh.vertexCount];
        for (int f = 0; f < labels.Length && f * 3 + 2 < tris.Length; f++)
        {
            string label = labels[f];
            if (label == null) continue;
            faces++;

            int     i0 = tris[f * 3], i1 = tris[f * 3 + 1], i2 = tris[f * 3 + 2];
            bool    isOuter = OuterFaceLabels.Contains(label);
            if (isOuter) byLabel++;
            else if (label == "Rim")
            {
                // The builder's own winding (MeshBuild.Tri), so this is the way the face looks.
                Vector3 a = verts[i0], b = verts[i1], c = verts[i2];
                Vector3 n = Vector3.Cross(b - a, c - b);
                Vector3 mid = (a + b + c) / 3f;

                Vector2 across;
                if (rimLine != null)
                {
                    NearestOnRimLine(rimLine, mid, out Vector2 on, out _);
                    across = new Vector2(mid.x, mid.z) - on;
                }
                else across = new Vector2(mid.x, mid.z);

                Vector2 flat = new Vector2(n.x, n.z);
                if (across.sqrMagnitude > 1e-8f && flat.sqrMagnitude > 1e-10f &&
                    Vector2.Dot(flat.normalized, across.normalized) * flat.magnitude / n.magnitude > OuterRimLean)
                {
                    isOuter = true;
                    byRim++;
                }
            }

            if (isOuter) outer[i0] = outer[i1] = outer[i2] = true;
        }
        return outer;
    }

    // How far a Rim face must lean away from the water to count as an outer face: the sine of the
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
