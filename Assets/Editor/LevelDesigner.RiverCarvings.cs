using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// River carvings — a bespoke normal map carving from the Wall Carving Library on one of a river
/// run's outer walls, at a node (see <see cref="LevelSelectDesignerData.DesignerRiverCarving"/>):
/// on the Left or Right wall, slid up from the run's underside, along the river either way, and
/// sized by Scale. Inside the carving's shape it takes the place of the tiled grid normal map,
/// exactly as a wall node's Carving does.
///
/// Nothing about it is in the run's mesh: the run is handed the carvings on its nodes
/// (<see cref="WallCarvings"/>, the same component a wall chunk carries), and the stone shader
/// draws them. So changing a carving is live and never rebuilds the run; a rebuild hands them out
/// again. A run is one renderer, so it draws <see cref="WallCarvings.MaxPerChunk"/> at most.
/// </summary>
public partial class LevelDesigner
{
    // ─────────────────────────────────────────────
    // WHERE ONE CAN GO
    // ─────────────────────────────────────────────

    /// <summary>
    /// The same nodes a rim node can stand on, on a Structural River Run — a Landscape Natural
    /// River Run wears the landscape's material, which draws no carvings.
    /// </summary>
    private bool CanHoldRiverCarving(string nodeId, out string why)
    {
        bool ok = CanHoldRimNode(nodeId, out why);
        if (!ok)
        {
            if (why != null) why = why.Replace("Rim nodes", "Carvings");
            return false;
        }

        var path = _data.paths.Find(p => p.nodeIds.Contains(nodeId));
        if (path != null && IsNaturalRun(path))
        {
            why = "Carvings need a Structural River Run — this river's Run Type wears the landscape's material.";
            return false;
        }
        return true;
    }

    // The carving on a node when it is on, named and can stand there, else null.
    private LevelSelectDesignerData.DesignerRiverCarving RiverCarvingOn(string nodeId)
    {
        var carving = _data.RiverCarvingAt(nodeId);
        return carving != null && carving.enabled && !string.IsNullOrEmpty(carving.carvingName) &&
               CanHoldRiverCarving(nodeId, out _)
            ? carving : null;
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>The Carving tick for the selected node, and which carving, side, height, offset and scale.</summary>
    private void DrawSelectedRiverCarvingProps()
    {
        if (string.IsNullOrEmpty(_selectedNodeId)) return;

        var path = _data.paths.Find(p => p.nodeIds.Contains(_selectedNodeId));
        if (path == null) return;

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Carving", EditorStyles.boldLabel);

        if (!CanHoldRiverCarving(_selectedNodeId, out string why))
        {
            EditorGUILayout.LabelField(why, EditorStyles.wordWrappedMiniLabel);
            return;
        }

        var profile = _data.ProfileFor(path.riverName);
        var carving = _data.RiverCarvingAt(_selectedNodeId);

        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.Toggle(
            new GUIContent("Carving",
                "Draw a bespoke carving from the Wall Carving Library on one of the run's outer walls " +
                "here. Inside its shape it takes the place of the tiled grid normal map."),
            carving != null && carving.enabled);

        // A new one starts halfway up the outer wall.
        var side = carving?.side ?? LevelSelectDesignerData.WallCarvingSide.Left;
        var v = new CarvingCore.Rows
        {
            name        = carving?.carvingName ?? "",
            height      = carving?.height ?? profile.depth * 0.5f,
            offsetAlong = carving?.offsetAlong ?? 0f,
            scale       = carving?.scale ?? 0.15f,
            rotation    = carving?.rotation ?? 0f,
            strength    = carving?.strength ?? 1f,
        };

        if (on)
        {
            EditorGUI.indentLevel++;
            CarvingCore.DrawRows(ref v, CarvingCore.Library(make: true),
                () => side = (LevelSelectDesignerData.WallCarvingSide)EditorGUILayout.EnumPopup(
                    new GUIContent("Side", "Which outer wall the carving is on: Left or Right looking down the " +
                                           "river the way the path was drawn."),
                    side),
                "How high the carving's middle is above the run's underside.",
                "Moves the carving along the river from its node — the way the path was drawn when positive, " +
                "back when negative.");
            EditorGUI.indentLevel--;
        }

        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, "Edit River Carving");
        _data.riverCarvings ??= new List<LevelSelectDesignerData.DesignerRiverCarving>();
        if (carving == null)
        {
            carving = new LevelSelectDesignerData.DesignerRiverCarving { nodeId = _selectedNodeId };
            _data.riverCarvings.Add(carving);
        }
        carving.enabled     = on;
        carving.carvingName = v.name ?? "";
        carving.side        = side;
        carving.height      = v.height;
        carving.offsetAlong = v.offsetAlong;
        carving.scale       = Mathf.Max(0.0001f, v.scale);
        carving.rotation    = v.rotation;
        carving.strength    = Mathf.Max(0f, v.strength);

        MarkDirty();
        ApplyRunCarvingsOnNode(_selectedNodeId, undo: true);
        Repaint();
    }

    // ─────────────────────────────────────────────
    // WHERE THEY SIT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Every carving on the nodes of a run where it sits in the world: on the outer wall's face,
    /// read off the run's own centreline as it is built. Given <paramref name="onlyNodeId"/>, just
    /// that node's (the Designer Overlay's).
    /// </summary>
    private List<WallCarvings.Placed> RunCarvingPlacements(RiverRunMesh record, string onlyNodeId = null)
    {
        var list = new List<WallCarvings.Placed>();
        if (record?.pathNodes == null || record.knots == null || record.knots.Count < 2 ||
            _data.riverCarvings == null || _data.riverCarvings.Count == 0)
            return list;

        var path = PathForRunOrRiver(record);
        if (path == null || IsNaturalRun(path)) return list;

        RiverProfile  profile = null;
        List<Vector3> centres = null;
        float[]       arc     = null;

        foreach (var pathNode in record.pathNodes)
        {
            if (onlyNodeId != null && (pathNode == null || pathNode.nodeId != onlyNodeId)) continue;
            var carving = pathNode != null ? RiverCarvingOn(pathNode.nodeId) : null;
            if (carving == null) continue;

            if (centres == null)
            {
                profile = RunProfileFor(record);
                if (!SampleRun(record.ToSpline(), MeshEdge, profile, ToNotches(record.mouths),
                               out centres, out _) || centres.Count < 2)
                    return list;

                arc = new float[centres.Count];
                for (int i = 1; i < centres.Count; i++)
                    arc[i] = arc[i - 1] + Vector3.Distance(centres[i - 1], centres[i]);
            }

            // Along the centreline from the point on it nearest the node.
            float s = Mathf.Clamp(ArcNearest(centres, arc, pathNode.position) + carving.offsetAlong,
                                  0f, arc[arc.Length - 1]);
            PointOnLine(centres, arc, s, out Vector3 c, out Vector3 forward);
            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-10f) continue;
            forward.Normalize();

            // The run's own frame, in its space: right looking down the river.
            Vector3 right  = Vector3.Cross(Vector3.up, forward);
            Vector3 facing = carving.side == LevelSelectDesignerData.WallCarvingSide.Left ? -right : right;

            // On the outer wall's face, up from the underside (the centreline is the rim top).
            float   halfOuter = HalfOuterAtNode(profile, pathNode.nodeId);
            Vector3 local     = c + facing * halfOuter;
            local.y           = c.y - profile.depth + carving.height;

            // Drawn in from the face no further than the rim reaches, so the channel's far wall —
            // which looks the same way — is left alone.
            list.Add(CarvingCore.Place(carving.carvingName, record.transform.TransformPoint(local),
                                       record.transform.TransformDirection(facing), carving.scale,
                                       profile.rimWidth, carving.strength, carving.rotation));
        }
        return list;
    }

    // How far along a line of points the point on it nearest p is.
    private static float ArcNearest(List<Vector3> points, float[] arc, Vector3 p)
    {
        float best = float.MaxValue, at = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            Vector3 a = points[i - 1], ab = points[i] - a;
            float   len2 = ab.sqrMagnitude;
            float   t    = len2 > 1e-12f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2) : 0f;
            float   d    = (a + ab * t - p).sqrMagnitude;
            if (d < best) { best = d; at = Mathf.Lerp(arc[i - 1], arc[i], t); }
        }
        return at;
    }

    // The point a distance s along a line of points, and the way the line runs there.
    private static void PointOnLine(List<Vector3> points, float[] arc, float s, out Vector3 point, out Vector3 along)
    {
        int i = 1;
        while (i < points.Count - 1 && arc[i] < s) i++;
        float span = arc[i] - arc[i - 1];
        float t    = span > 1e-9f ? Mathf.Clamp01((s - arc[i - 1]) / span) : 0f;
        point = Vector3.Lerp(points[i - 1], points[i], t);
        along = points[i] - points[i - 1];
    }

    // ─────────────────────────────────────────────
    // HANDING THEM TO THE RUN
    // ─────────────────────────────────────────────

    /// <summary>A carving on a node was edited: hands the carvings out again to every run through it, with no rebuild.</summary>
    private void ApplyRunCarvingsOnNode(string nodeId, bool undo)
    {
        foreach (var record in FindObjectsOfType<RiverRunMesh>())
            if (record.pathNodes != null && record.pathNodes.Exists(p => p != null && p.nodeId == nodeId))
                ApplyRunCarvings(record, undo);
        SceneView.RepaintAll();
    }

    /// <summary>Gives a run the carvings on its nodes — the first <see cref="WallCarvings.MaxPerChunk"/> along it.</summary>
    private void ApplyRunCarvings(RiverRunMesh record, bool undo)
    {
        if (record == null) return;

        CarvingCore.HandOut(record.gameObject, RunCarvingPlacements(record), undo, "Edit River Carving", out int dropped);

        if (dropped > 0)
            _consoleStatusMsg = $"Run '{record.meshAssetName}': {dropped} carving(s) left off — a run can draw " +
                                $"{WallCarvings.MaxPerChunk} at most.";
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Each carving from above: a short bar on the outer edge it is on, as wide as it is. Drawn
    /// against the drawn path, which is close to the run but not on it.
    /// </summary>
    private void DrawRiverCarvings()
    {
        if (Event.current.type != EventType.Repaint || _data.riverCarvings == null ||
            _data.riverCarvings.Count == 0)
            return;

        foreach (var entry in _data.riverCarvings)
        {
            if (entry == null || RiverCarvingOn(entry.nodeId) == null) continue;

            var path = _data.paths.Find(p => p.nodeIds.Contains(entry.nodeId));
            if (path == null || path.nodeIds.Count < 2) continue;

            int     index  = path.nodeIds.IndexOf(entry.nodeId);
            var     profile = _data.ProfileFor(path.riverName);
            Vector3 right  = DrawnRightAt(path, index);
            Vector3 along  = Vector3.Cross(right, Vector3.up);
            Vector3 facing = entry.side == LevelSelectDesignerData.WallCarvingSide.Left ? -right : right;
            Vector3 at     = _data.NodeWorldPosition(entry.nodeId) + along * entry.offsetAlong
                           + facing * HalfOuterAtNode(profile, entry.nodeId);
            Vector3 half   = along * (Mathf.Max(0.0001f, entry.scale) * 0.5f);

            bool selected = entry.nodeId == _selectedNodeId;
            Handles.color = Faded(selected ? new Color(0.2f, 0.2f, 0.2f, 0.9f)
                                           : new Color(0.3f, 0.3f, 0.3f, 0.7f));
            DrawSolidLine(4f, (Vector3)WorldToCanvas(at - half), (Vector3)WorldToCanvas(at + half));
        }
    }
}

#endif
