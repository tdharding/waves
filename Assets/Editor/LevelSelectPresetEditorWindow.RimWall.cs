using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Preset Editor's Rim Wall page: a rim wall's thickness, material, occlusion, portholes and
/// carvings — the same fields the Level Designer shows under a node's or pool's Rim Wall
/// (<see cref="LevelDesigner.DrawRimWallSettingsFields"/>). In the Scene, a handle on each porthole
/// and carving of every rim wall wearing the preset, dragged along and up its face — the
/// preset's, so every wall using it follows, as the outposts' handles do.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    private void DrawRimWall(RimWallPreset p)
    {
        EditorGUILayout.LabelField("Every rim wall using this preset — on a river node or round a pool — takes " +
                                   "these settings. Side and Height stay with each node; Height with each pool.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        bool was = GUI.changed;
        GUI.changed = false;
        var edited = LevelDesigner.DrawRimWallSettingsFields(p.rimWall, false);
        if (GUI.changed)
        {
            Commit("Edit Rim Wall Preset", () => p.rimWall = edited);
            _rimWallPlacedAt = -1;
        }
        GUI.changed |= was;

        EditorGUILayout.LabelField("Offset Along is from each node along the wall on a river, and round the wall " +
                                   "clockwise from its north point on a pool.", EditorStyles.wordWrappedMiniLabel);
    }

    // The placed walls wearing the preset, worked out off the built runs — kept a moment, so a
    // drag doesn't sample every run each event.
    private List<LevelDesigner.PlacedRimWall> _rimWallPlaced;
    private double _rimWallPlacedAt = -1;

    private List<LevelDesigner.PlacedRimWall> PlacedRimWalls()
    {
        double now = EditorApplication.timeSinceStartup;
        if (_rimWallPlaced == null || _rimWallPlacedAt < 0 || now - _rimWallPlacedAt > 1.0)
        {
            _rimWallPlaced   = LevelDesigner.PlacedRimWallsUsing(_preset as RimWallPreset);
            _rimWallPlacedAt = now;
        }
        return _rimWallPlaced;
    }

    /// <summary>
    /// A handle on each porthole and carving of every placed rim wall wearing this preset, numbered
    /// as in the lists: a porthole's circle and a carving's box on the face toward the river,
    /// dragged along the wall and up it.
    /// </summary>
    private void DrawRimWallHandles(RimWallPreset p)
    {
        var settings = p.rimWall;
        if (settings == null || ((settings.portholes?.Count ?? 0) == 0 && (settings.carvings?.Count ?? 0) == 0)) return;
        var library = CarvingCore.Library(make: false);

        foreach (var placed in PlacedRimWalls())
        {
            if (placed.frame == null || placed.line == null) continue;
            var line = placed.line;

            using (new Handles.DrawingScope(Color.white, placed.frame.localToWorldMatrix))
                foreach (var (_, node) in placed.nodes)
                {
                    // Portholes.
                    for (int i = 0; settings.portholes != null && i < settings.portholes.Count; i++)
                    {
                        var h = settings.portholes[i];
                        if (h == null || !h.enabled || h.radius <= 0f) continue;
                        float a = line.AlongOf(node, h.offsetAlong);
                        if (placed.pool && (a < 0f || a > line.Length)) continue;

                        var circle = new RiverMeshBuilder.PlacedRimWallHole { along = a, radius = h.radius, height = h.height };
                        Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f, line.HoleOutline(circle, false));

                        int index = i;
                        if (DragOnFace(line, node, a, h.height, $"  Porthole {i + 1}", out float offset, out float height))
                            Commit("Move Rim Wall Porthole", () =>
                            {
                                p.rimWall.portholes[index].offsetAlong = offset;
                                p.rimWall.portholes[index].height      = height;
                            });
                    }

                    // Carvings.
                    for (int i = 0; settings.carvings != null && i < settings.carvings.Count; i++)
                    {
                        var c = settings.carvings[i];
                        if (c == null || !c.enabled) continue;
                        float a = line.AlongOf(node, c.offsetAlong);
                        if (placed.pool && (a < 0f || a > line.Length)) continue;

                        bool back = c.face == LevelSelectDesignerData.RimWallCarvingFace.BackFace;
                        line.Frame(a, out var inner, out var outer, out float rim, out var outward);
                        Vector3 centre = back ? outer : inner;
                        centre.y = rim + c.height;
                        Vector3 facing = back ? outward : -outward;

                        // Its box, as the shader lays it: Scale wide, the map's shape high, turned on the face.
                        var   map    = library != null && !string.IsNullOrEmpty(c.carvingName) ? library.Find(c.carvingName) : null;
                        float width  = Mathf.Max(0.0001f, c.scale);
                        float tall   = map != null ? width * map.height / Mathf.Max(1f, map.width) : width;
                        Vector3 right = CarvingCore.UprightRight(facing);
                        if (c.rotation != 0f) right = (Quaternion.AngleAxis(c.rotation, facing) * right).normalized;
                        Vector3 up = Vector3.Cross(right, facing).normalized;
                        Vector3 hr = right * (width * 0.5f), hu = up * (tall * 0.5f);
                        Vector3 lift = facing * 0.001f;
                        Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f,
                            centre - hr - hu + lift, centre + hr - hu + lift, centre + hr + hu + lift,
                            centre - hr + hu + lift, centre - hr - hu + lift);

                        int index = i;
                        if (DragOnFace(line, node, a, c.height, $"  Carving {i + 1}", out float offset, out float height, back))
                            Commit("Move Rim Wall Carving", () =>
                            {
                                p.rimWall.carvings[index].offsetAlong = offset;
                                p.rimWall.carvings[index].height      = height;
                            });
                    }
                }
        }
    }

    // A handle on a rim wall's face — toward the river, or the back one — at a feature's place,
    // labelled. True when dragged, with the feature's new offset from its node and height over the rim.
    private bool DragOnFace(RiverMeshBuilder.RimWallLine line, Vector3 node, float along, float height,
                            string label, out float offset, out float newHeight, bool back = false)
    {
        offset = 0f;
        newHeight = height;

        line.Frame(along, out var inner, out var outer, out float rim, out var outward);
        Vector3 centre = back ? outer : inner;
        centre.y = rim + height;
        Handles.Label(centre, label, EditorStyles.whiteMiniLabel);

        EditorGUI.BeginChangeCheck();
        float   size = HandleUtility.GetHandleSize(centre) * 0.09f;
        Vector3 to   = Handles.Slider2D(centre, back ? outward : -outward, line.Tangent(along), Vector3.up,
                                        size, Handles.SphereHandleCap, 0f);
        if (!EditorGUI.EndChangeCheck()) return false;

        float a = line.Nearest(to);
        line.Frame(a, out _, out _, out float rimThere, out _);
        offset    = line.OffsetOf(node, a);
        newHeight = to.y - rimThere;
        Repaint();
        return true;
    }
}
