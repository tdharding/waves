#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Wall Carvings — a bespoke normal map carving from the Wall Carving Library on one face of a
/// wall, at a node: slid up and down, along the wall either way, sized by Scale and turned by
/// Rotation. Inside the carving's shape it takes the place of the tiled grid normal map.
///
/// Nothing about it is in the wall's mesh: each chunk is handed the carvings that reach onto it
/// (<see cref="WallCarvings"/>), and the stone shader draws them. So changing a carving is live and
/// never rebuilds the wall; a rebuild hands them out again. The rows, placing and handing out are
/// shared with every other carving (<see cref="CarvingCore"/>); this is only the wall's own part.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>The one Wall Carving Library — see <see cref="CarvingCore.Library"/>.</summary>
    protected static WallCarvingLibrary WallCarvingLibraryAsset(bool make) => CarvingCore.Library(make);

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// The node's Carving rows. Drawn inside the node panel's own change check, but its changes
    /// are kept out of it — the panel would rebuild the wall, and a carving needs no rebuild.
    /// </summary>
    protected void DrawWallCarvingRows(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var  node         = wall.nodes[index];
        bool panelChanged = GUI.changed;

        EditorGUI.BeginChangeCheck();
        bool hasCarving = EditorGUILayout.Toggle(
            new GUIContent("Carving", "Draw a bespoke carving from the Wall Carving Library on one face of the " +
                                      "wall here. Inside its shape it takes the place of the tiled grid normal map."),
            node.hasCarving);

        var side = node.carvingSide;
        var v = new CarvingCore.Rows
        {
            name = node.carvingName, height = node.carvingHeight, offsetAlong = node.carvingOffsetAlong,
            scale = node.carvingScale, rotation = node.carvingRotation, strength = node.carvingStrength,
        };
        if (hasCarving)
        {
            EditorGUI.indentLevel++;
            CarvingCore.DrawRows(ref v, CarvingCore.Library(make: true),
                () => side = (LevelSelectDesignerData.WallCarvingSide)EditorGUILayout.EnumPopup(
                    new GUIContent("Side", "Which face of the wall the carving is on: Left or Right looking along the " +
                                           "wall from its first node."),
                    side),
                $"How high the carving's middle is, above {WallOpeningsFrom}.",
                "How far along the wall the carving's middle sits from this node — either way.");
            EditorGUI.indentLevel--;
        }
        bool changed = EditorGUI.EndChangeCheck();
        GUI.changed = panelChanged;

        if (!changed) return;

        Undo.RecordObject(DesignData, "Edit Wall Carving");
        node.hasCarving         = hasCarving;
        node.carvingName        = v.name ?? "";
        node.carvingSide        = side;
        node.carvingHeight      = v.height;
        node.carvingOffsetAlong = v.offsetAlong;
        node.carvingScale       = Mathf.Max(0.0001f, v.scale);
        node.carvingRotation    = v.rotation;
        node.carvingStrength    = Mathf.Max(0f, v.strength);
        MarkDirty();
        ApplyWallCarvingsLive(wall);
    }

    // ─────────────────────────────────────────────
    // WHERE THEY SIT
    // ─────────────────────────────────────────────

    /// <summary>Every carving on the wall where it sits in the world, with the node it belongs to.</summary>
    protected List<(int node, WallCarvings.Placed placed)> WallCarvingPlacements(LevelSelectDesignerData.DesignerWall wall)
    {
        var list = new List<(int, WallCarvings.Placed)>();
        if (wall?.nodes == null || wall.nodes.Count < 2) return list;

        List<WallMesh.Node> nodes = null;
        for (int i = 0; i < wall.nodes.Count; i++)
        {
            var n = wall.nodes[i];
            if (n == null || !n.hasCarving || string.IsNullOrEmpty(n.carvingName)) continue;

            nodes ??= WallNodes(wall);
            if (!WallMesh.PlaceAlong(nodes, wall.closed, i, n.carvingOffsetAlong, out Vector3 at, out Vector3 along))
                continue;

            // Left looking along the line, the wall's other face to the right.
            Vector3 left   = Vector3.Cross(along, Vector3.up).normalized;
            Vector3 facing = n.carvingSide == LevelSelectDesignerData.WallCarvingSide.Left ? left : -left;

            // Up from the walls' frame like a porthole's centre; out to the face from the centre line.
            Vector3 centre = new Vector3(at.x, WallRimTopY + n.carvingHeight, at.z) + facing * (wall.thickness * 0.5f);

            list.Add((i, CarvingCore.Place(n.carvingName, centre, facing, n.carvingScale, wall.thickness,
                                           n.carvingStrength, n.carvingRotation)));
        }
        return list;
    }

    // ─────────────────────────────────────────────
    // HANDING THEM TO THE CHUNKS
    // ─────────────────────────────────────────────

    /// <summary>A carving was edited: hands the wall's carvings out to its chunks again, with no rebuild.</summary>
    protected void ApplyWallCarvingsLive(LevelSelectDesignerData.DesignerWall wall)
    {
        if (wall == null) return;
        var record = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
        if (record != null) ApplyWallCarvings(wall, record.gameObject, undo: true);
        SceneView.RepaintAll();
    }

    /// <summary>
    /// Gives each chunk under <paramref name="go"/> the carvings whose box reaches onto it — up to
    /// <see cref="WallCarvings.MaxPerChunk"/> each, its own node's first.
    /// </summary>
    protected void ApplyWallCarvings(LevelSelectDesignerData.DesignerWall wall, GameObject go, bool undo)
    {
        var container = go != null ? go.transform.Find(WallChunksChild) : null;
        if (container == null) return;

        var placements = WallCarvingPlacements(wall);
        var library    = CarvingCore.Library(make: placements.Count > 0);
        var boxes      = placements.Select(p => CarvingCore.BoundsOf(p.placed, library != null ? library.Find(p.placed.carvingName) : null))
                                   .ToList();

        int dropped = 0;
        foreach (Transform chunk in container)
        {
            var renderer = chunk.GetComponent<Renderer>();
            if (renderer == null) continue;

            // Grown a hair, so a carving lying flat on the chunk's face still counts as touching it.
            var chunkBox = renderer.bounds;
            chunkBox.Expand(0.001f);

            var on = new List<WallCarvings.Placed>();
            for (int k = 0; k < placements.Count; k++)
            {
                if (!chunkBox.Intersects(boxes[k])) continue;
                if (on.Count >= WallCarvings.MaxPerChunk) { dropped++; continue; }
                on.Add(placements[k].placed);
            }

            CarvingCore.SetOn(chunk.gameObject, on, undo, "Edit Wall Carving");
        }

        if (dropped > 0)
            _consoleStatusMsg = $"{WallLabel(wall)}: {dropped} carving(s) left off — a chunk can draw {WallCarvings.MaxPerChunk} at most.";
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>Each carving as a short bar on the face it is on, as wide as it is.</summary>
    protected void DrawWallCarvingMarks(LevelSelectDesignerData.DesignerWall wall)
    {
        foreach (var (_, placed) in WallCarvingPlacements(wall))
        {
            // Along the face whatever its turn, so the bar keeps its width from above.
            Vector3 half = CarvingCore.UprightRight(placed.facing) * (placed.width * 0.5f);
            Handles.color = Faded(LevelSelectDesignerSettings.WallOutlineColour);
            DrawSolidLine(4f, (Vector3)WorldToCanvas(placed.centre - half), (Vector3)WorldToCanvas(placed.centre + half));
        }
    }
}

#endif
