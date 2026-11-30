using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

#if UNITY_EDITOR

/// <summary>
/// Lakes — Add > Lake. A lake's shoreline is a ring of nodes, each with its own Curve; any of them
/// can be the end of a river, drawn in Draw mode as from any other node, or joined to a loose river
/// end with Select's Join (which adds an adjoining river between the two). The river is trimmed
/// clear of the lake's outer edge and its section carried in through the rim at whatever angle it
/// was drawn (RiverMeshBuilder.Lakes.cs).
///
/// Lake mode: click empty map to start a lake, click to add nodes, click the first node (or Enter,
/// or double-click) to close it — Esc cancels. Click a lake to pick it; drag its nodes. Its
/// settings, and its islands, show alone in the left panel. Islands are added from the panel:
/// Add Island, then click in the lake; Add Island Node, then click to add another node.
///
/// Islands are banked ground round their nodes (Scale, Bank Noise, a Height per node for hills).
/// Spikes, trees, blobs, spheres and freestanding structures stand on them, as on the landscape.
/// </summary>
public partial class ExternalEnvironmentDesigner
{
    private const string LakesParent = "LAKES";

    private string _selectedLakeId;
    private string _selectedIslandId;
    private string _selectedIslandNodeId;

    private bool   _isDrawingLake;
    private string _drawingLakeId;

    private bool   _addingIsland;
    private bool   _addingIslandNode;

    private bool   _isDraggingLakePoint;
    private string _dragLakeNodeId;
    private string _dragIslandNodeId;

    // What each generated lake was last built from, so an edit anywhere rebuilds it once settled.
    private readonly Dictionary<string, string> _lakeBuiltFrom = new();
    private double _lakeRebuildDueAt;

    // Filled on Generate: each lake's outer edge in world X/Z, which its rivers are trimmed clear of.
    private readonly Dictionary<string, List<Vector2>> _lakeOuterWorld = new();

    private LevelSelectDesignerData.DesignerLake SelectedLake => _data?.LakeById(_selectedLakeId);

    private LevelSelectDesignerData.DesignerLakeIsland SelectedIsland
        => SelectedLake?.islands?.Find(i => i != null && i.id == _selectedIslandId);

    // ══════════════════════════════════════════════════════════════
    // SHAPE
    // ══════════════════════════════════════════════════════════════

    /// <summary>The lake's own origin: the middle of its nodes, on its rim top.</summary>
    private Vector3 LakeOrigin(LevelSelectDesignerData.DesignerLake lake)
    {
        Vector3 sum = Vector3.zero;
        int     n   = 0;
        foreach (var o in lake.outline)
        {
            var node = _data.nodes.Find(d => d.id == o?.nodeId);
            if (node == null) continue;
            sum += node.worldPosition;
            n++;
        }
        if (n == 0) return new Vector3(0f, lake.height, 0f);
        sum /= n;
        return new Vector3(sum.x, lake.height, sum.z);
    }

    private static Vector2 XZ(Vector3 v) => new Vector2(v.x, v.z);

    private bool LakeWallsOff(LevelSelectDesignerData.DesignerLake lake)
        => !lake.outerWalls && lake.landscapeInfluence && lake.landscapeToOuterRim;

    private static bool IsNaturalLake(LevelSelectDesignerData.DesignerLake lake)
        => lake.runType == LevelSelectDesignerData.RunType.LandscapeNaturalRiverRun;

    // How far apart the lake's columns stand round its shoreline: three times the mesh edge, so a
    // lake's long shore isn't built as finely as a river's section.
    private float LakeOutlineSpacing => MeshEdge * 3f;

    /// <summary>Everything the builder needs for one lake, in its own space.</summary>
    private RiverMeshBuilder.LakeSettings LakeSettingsFor(
        LevelSelectDesignerData.DesignerLake lake, Vector3 origin, IList<RiverLakeMesh.Arrival> arrivals)
    {
        var s = new RiverMeshBuilder.LakeSettings
        {
            rimWidth        = lake.rimWidth,
            shoreWidth      = lake.shoreWidth,
            floorDepth      = lake.floorDepth,
            basinDepth      = lake.basinDepth,
            basinRings      = lake.basinRings,
            depth           = _data.RunDepth,
            rimRounding     = lake.rimRounding,
            wallsOff        = LakeWallsOff(lake),
            bankNoise       = lake.bankNoise,
            bankNoiseLength = lake.bankNoiseLength,
            seed            = LakeShape.Seed(lake.id),
            waterLevel      = _data.waterLevel,
            edge            = MeshEdge,
            shading         = StoneShadingForBuild,
        };
        foreach (var p in _data.LakeOutlineXZ(lake, LakeOutlineSpacing))
            s.outline.Add(p - XZ(origin));

        if (arrivals != null)
            foreach (var a in arrivals)
            {
                var path = _data.paths.Find(p => p != null && p.pathId == a.pathId) ?? PathForRiver(a.riverName);
                s.mouths.Add(new RiverMeshBuilder.LakeMouth
                {
                    centre    = a.centre,
                    direction = a.direction,
                    profile   = RunProfileFor(path, a.riverName),
                    riverName = a.riverName,
                });
            }
        return s;
    }

    /// <summary>The lake's islands, in its own space, ready to be built or asked about.</summary>
    private List<LakeShape.Island> LakeIslands(LevelSelectDesignerData.DesignerLake lake, Vector3 origin)
    {
        var list = new List<LakeShape.Island>();
        if (lake?.islands == null) return list;
        foreach (var isl in lake.islands)
        {
            if (isl?.nodes == null || isl.nodes.Count == 0) continue;
            list.Add(new LakeShape.Island
            {
                nodes           = isl.nodes.Select(n => n.positionXZ - XZ(origin)).ToArray(),
                heights         = isl.nodes.Select(n => n.height).ToArray(),
                scale           = Mathf.Max(0.05f, isl.scale),
                bankNoise       = isl.bankNoise,
                bankNoiseLength = isl.bankNoiseLength,
                seed            = LakeShape.Seed(isl.id),
                bank            = Mathf.Max(0.05f, Mathf.Min(isl.scale, lake.shoreWidth)),
                floorDepth      = Mathf.Max(0.01f, lake.floorDepth),
                basinDepth      = lake.basinRings > 0 ? Mathf.Max(0f, lake.basinDepth) : 0f,
            });
        }
        return list;
    }

    /// <summary>
    /// The ground of an island at a point on the map, in world height — what spikes, trees and
    /// structures stand on there. False when no island's ground stands above the water there.
    /// </summary>
    private bool LakeIslandGroundY(Vector2 xz, out float y)
    {
        y = float.MinValue;
        bool found = false;
        if (_data?.lakes == null) return false;
        foreach (var lake in _data.lakes)
        {
            if (lake?.islands == null || lake.islands.Count == 0) continue;
            var origin = LakeOrigin(lake);
            foreach (var isl in LakeIslands(lake, origin))
            {
                Vector2 p = xz - XZ(origin);
                if (!isl.Bounds().Contains(p)) continue;
                float h = isl.Height(p);
                if (h < -_data.waterLevel) continue;
                y = Mathf.Max(y, origin.y + h);
                found = true;
            }
        }
        return found;
    }

    // ══════════════════════════════════════════════════════════════
    // KEEPING THE NODES IN STEP — every Layout
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Every outline node stands at its lake's height; an outline entry whose node has gone is
    /// dropped, and a finished lake left with fewer than three nodes goes. Then, once nothing is
    /// being dragged, any generated lake whose shape or settings changed is rebuilt.
    /// </summary>
    private void SyncLakes()
    {
        if (_data?.lakes == null) return;

        for (int l = _data.lakes.Count - 1; l >= 0; l--)
        {
            var lake = _data.lakes[l];
            if (lake == null) { _data.lakes.RemoveAt(l); continue; }
            lake.outline.RemoveAll(o => o == null || _data.nodes.Find(n => n.id == o.nodeId) == null);

            foreach (var o in lake.outline)
            {
                var node = _data.nodes.Find(n => n.id == o.nodeId);
                if (node != null && Mathf.Abs(node.worldPosition.y - lake.height) > 1e-5f)
                    node.worldPosition = new Vector3(node.worldPosition.x, lake.height, node.worldPosition.z);
            }

            bool drawing = _isDrawingLake && lake.id == _drawingLakeId;
            if (!drawing && lake.outline.Count < 3)
            {
                foreach (var o in lake.outline) DeleteNode(o.nodeId);
                _data.lakes.RemoveAt(l);
                if (_selectedLakeId == lake.id) _selectedLakeId = null;
                MarkDirty();
            }
        }

        if (_data.lakes.Count == 0) return;
        if (_isDraggingLakePoint || IsSelectDragging || GUIUtility.hotControl != 0) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _lakeRebuildDueAt || now < _lakeNextCheckAt) return;
        _lakeNextCheckAt = now + 0.4;   // a look a few times a second, not every pass

        foreach (var lake in _data.lakes)
        {
            string sig = LakeSignature(lake);
            bool   seen = _lakeBuiltFrom.TryGetValue(lake.id, out var was);
            if (seen && was == sig) continue;
            _lakeBuiltFrom[lake.id] = sig;
            if (!seen) continue;   // first look since the window opened: as it was generated

            if (FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None).Any(r => r.lakeId == lake.id))
                RebuildLake(lake);
        }
    }

    private double _lakeNextCheckAt;

    // A rebuild waits this long after the last edit, so dragging a slider doesn't rebuild every step.
    private void LakeEdited() => _lakeRebuildDueAt = EditorApplication.timeSinceStartup +
                                                     Mathf.Max(0.05f, LevelSelectDesignerSettings.RebuildDelay);

    private string LakeSignature(LevelSelectDesignerData.DesignerLake lake)
    {
        var sb = new System.Text.StringBuilder(JsonUtility.ToJson(lake));
        foreach (var o in lake.outline)
        {
            var node = _data.nodes.Find(n => n.id == o.nodeId);
            if (node != null) sb.Append(node.worldPosition.ToString("F4"));
        }
        sb.Append(MeshEdge.ToString("F4")).Append(_data.waterLevel.ToString("F4"));
        return sb.ToString();
    }

    // ══════════════════════════════════════════════════════════════
    // THE MAP
    // ══════════════════════════════════════════════════════════════

    private void HandleLakeMode(Event e)
    {
        if (_isDrawingLake) { HandleLakeDrawing(e); return; }

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            // An island node, then a lake node, then the lake itself.
            if (FindIslandNodeAt(e.mousePosition, out var hitLake, out var hitIsland, out var hitNode))
            {
                _selectedLakeId       = hitLake.id;
                _selectedIslandId     = hitIsland.id;
                _selectedIslandNodeId = hitNode.id;
                _selectedNodeId       = null;
                _addingIsland = _addingIslandNode = false;
                Undo.RecordObject(_data, "Move Island Node");
                _isDraggingLakePoint = true;
                _dragIslandNodeId    = hitNode.id;
                _dragLakeNodeId      = null;
                Repaint(); e.Use(); return;
            }

            string nodeId = FindNodeAtCanvas(e.mousePosition);
            var    ofNode = nodeId != null ? _data.LakeOfNode(nodeId) : null;
            if (ofNode != null)
            {
                _selectedLakeId       = ofNode.id;
                _selectedNodeId       = nodeId;
                _selectedIslandNodeId = null;
                _addingIsland = _addingIslandNode = false;
                Undo.RecordObject(_data, "Move Lake Node");
                _isDraggingLakePoint = true;
                _dragLakeNodeId      = nodeId;
                _dragIslandNodeId    = null;
                Repaint(); e.Use(); return;
            }

            Vector3 world = CanvasToWorldPos(e.mousePosition);
            var     lake  = SelectedLake;

            if (_addingIsland && lake != null)
            {
                Undo.RecordObject(_data, "Add Island");
                var island = new LevelSelectDesignerData.DesignerLakeIsland { id = Guid.NewGuid().ToString() };
                island.nodes.Add(new LevelSelectDesignerData.DesignerIslandNode
                    { id = Guid.NewGuid().ToString(), positionXZ = XZ(world) });
                lake.islands.Add(island);
                _selectedIslandId     = island.id;
                _selectedIslandNodeId = island.nodes[0].id;
                _addingIsland         = false;
                LakeEdited(); MarkDirty(); Repaint(); e.Use(); return;
            }

            if (_addingIslandNode && SelectedIsland != null)
            {
                Undo.RecordObject(_data, "Add Island Node");
                var node = new LevelSelectDesignerData.DesignerIslandNode
                    { id = Guid.NewGuid().ToString(), positionXZ = XZ(world) };
                SelectedIsland.nodes.Add(node);
                _selectedIslandNodeId = node.id;
                _addingIslandNode     = false;
                LakeEdited(); MarkDirty(); Repaint(); e.Use(); return;
            }

            var inside = _data.LakeAt(world, CanvasLakeSpacing);
            if (inside != null)
            {
                _selectedLakeId       = inside.id;
                _selectedNodeId       = null;
                _selectedIslandId     = null;
                _selectedIslandNodeId = null;
                Repaint(); e.Use(); return;
            }

            // Empty map: a new lake starts here.
            Undo.RecordObject(_data, "Draw Lake");
            var newLake = new LevelSelectDesignerData.DesignerLake
            {
                id     = Guid.NewGuid().ToString(),
                name   = NextLakeName(),
                height = world.y,
            };
            var first = AddNode(world, LevelSelectDesignerData.NodeType.Waypoint);
            newLake.outline.Add(new LevelSelectDesignerData.DesignerLakeNode { nodeId = first.id });
            _data.lakes.Add(newLake);
            _isDrawingLake        = true;
            _drawingLakeId        = newLake.id;
            _selectedLakeId       = newLake.id;
            _selectedNodeId       = null;
            _selectedIslandId     = null;
            _selectedIslandNodeId = null;
            MarkDirty(); Repaint(); e.Use(); return;
        }

        if (e.type == EventType.MouseDrag && e.button == 0 && _isDraggingLakePoint)
        {
            Vector2 at = XZ(CanvasToWorldPos(e.mousePosition));
            if (_dragLakeNodeId != null)
            {
                var node = _data.nodes.Find(n => n.id == _dragLakeNodeId);
                if (node != null) node.worldPosition = new Vector3(at.x, node.worldPosition.y, at.y);
            }
            else if (_dragIslandNodeId != null)
            {
                var n = SelectedIsland?.nodes.Find(x => x.id == _dragIslandNodeId);
                if (n != null) n.positionXZ = at;
            }
            LakeEdited(); MarkDirty(); Repaint(); e.Use(); return;
        }

        if (e.type == EventType.MouseUp && e.button == 0 && _isDraggingLakePoint)
        {
            _isDraggingLakePoint = false;
            _dragLakeNodeId = _dragIslandNodeId = null;
            LakeEdited(); Repaint(); e.Use(); return;
        }

        if (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace))
        {
            if (DeleteSelectedLakePoint()) e.Use();
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && (_addingIsland || _addingIslandNode))
        {
            _addingIsland = _addingIslandNode = false;
            Repaint(); e.Use();
        }
    }

    private void HandleLakeDrawing(Event e)
    {
        var lake = _data.LakeById(_drawingLakeId);
        if (lake == null) { _isDrawingLake = false; return; }

        bool finish = (e.type == EventType.MouseDown && e.button == 0 && e.clickCount >= 2) ||
                      (e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter));
        if (finish) { FinishDrawingLake(); e.Use(); return; }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            Undo.RecordObject(_data, "Cancel Lake");
            foreach (var o in lake.outline) _data.nodes.RemoveAll(n => n.id == o.nodeId);
            _data.lakes.Remove(lake);
            _isDrawingLake  = false;
            _drawingLakeId  = null;
            _selectedLakeId = null;
            MarkDirty(); Repaint(); e.Use(); return;
        }

        if (e.type == EventType.MouseDown && e.button == 0 && e.clickCount == 1)
        {
            // Back on the first node closes the shoreline.
            var firstNode = _data.nodes.Find(n => n.id == lake.outline[0].nodeId);
            if (firstNode != null && lake.outline.Count >= 3 &&
                Vector2.Distance(WorldToCanvas(firstNode.worldPosition), e.mousePosition) <= SNAP_RADIUS)
            {
                FinishDrawingLake(); e.Use(); return;
            }

            Undo.RecordObject(_data, "Draw Lake");
            Vector3 world = CanvasToWorldPos(e.mousePosition);
            world.y = lake.height;
            var node = AddNode(world, LevelSelectDesignerData.NodeType.Waypoint);
            lake.outline.Add(new LevelSelectDesignerData.DesignerLakeNode { nodeId = node.id });
            MarkDirty(); Repaint(); e.Use(); return;
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag) Repaint();
    }

    private void FinishDrawingLake()
    {
        var lake = _data.LakeById(_drawingLakeId);
        _isDrawingLake = false;
        _drawingLakeId = null;
        if (lake == null) return;

        if (lake.outline.Count < 3)
        {
            foreach (var o in lake.outline) _data.nodes.RemoveAll(n => n.id == o.nodeId);
            _data.lakes.Remove(lake);
            _selectedLakeId   = null;
            _consoleStatusMsg = "A lake needs at least three nodes.";
        }
        else
        {
            _consoleStatusMsg = $"Lake '{lake.name}' drawn — Generate to build it.";
        }
        MarkDirty();
        Repaint();
    }

    private string NextLakeName()
    {
        for (int i = 1; ; i++)
        {
            string name = $"Lake_{i:D2}";
            if (!_data.lakes.Exists(l => l != null && l.name == name)) return name;
        }
    }

    private bool FindIslandNodeAt(Vector2 canvas,
                                  out LevelSelectDesignerData.DesignerLake lake,
                                  out LevelSelectDesignerData.DesignerLakeIsland island,
                                  out LevelSelectDesignerData.DesignerIslandNode node)
    {
        lake = null; island = null; node = null;
        float reach = Mathf.Max(NODE_RADIUS, LevelSelectDesignerSettings.NodeDotSize) + 4f;
        foreach (var l in _data.lakes)
        {
            if (l?.islands == null) continue;
            foreach (var i in l.islands)
                foreach (var n in i.nodes)
                {
                    Vector3 w = new Vector3(n.positionXZ.x, l.height, n.positionXZ.y);
                    if (Vector2.Distance(WorldToCanvas(w), canvas) > reach) continue;
                    lake = l; island = i; node = n;
                    return true;
                }
        }
        return false;
    }

    /// <summary>Delete in Lake mode: the picked island node (the island with its last), or the
    /// picked outline node while the lake keeps three.</summary>
    private bool DeleteSelectedLakePoint()
    {
        var lake = SelectedLake;
        if (lake == null) return false;

        var island = SelectedIsland;
        if (island != null && _selectedIslandNodeId != null)
        {
            Undo.RecordObject(_data, "Delete Island Node");
            island.nodes.RemoveAll(n => n.id == _selectedIslandNodeId);
            if (island.nodes.Count == 0) { lake.islands.Remove(island); _selectedIslandId = null; }
            _selectedIslandNodeId = null;
            LakeEdited(); MarkDirty(); Repaint();
            return true;
        }

        if (_selectedNodeId != null && _data.LakeOfNode(_selectedNodeId) == lake)
        {
            if (lake.outline.Count <= 3)
            {
                _consoleStatusMsg = "A lake keeps at least three nodes — Delete Lake removes it.";
                Repaint();
                return true;
            }
            Undo.RecordObject(_data, "Delete Lake Node");
            DeleteNode(_selectedNodeId);
            _selectedNodeId = null;
            LakeEdited(); MarkDirty(); Repaint();
            return true;
        }
        return false;
    }

    // A sensible spacing for drawing the shoreline on the map: a few pixels, never finer than the mesh.
    private float CanvasLakeSpacing => Mathf.Max(MeshEdge, 4f / Mathf.Max(_zoom, 1e-4f));

    private void DrawLakes()
    {
        if (Event.current.type != EventType.Repaint || _data?.lakes == null) return;

        foreach (var lake in _data.lakes)
        {
            if (lake == null) continue;
            bool  picked = lake.id == _selectedLakeId;
            Color col    = Faded(picked ? Color.Lerp(lake.editorColor, Color.white, 0.45f) : lake.editorColor);

            if (_isDrawingLake && lake.id == _drawingLakeId)
            {
                var pts = lake.outline
                    .Select(o => _data.nodes.Find(n => n.id == o.nodeId))
                    .Where(n => n != null)
                    .Select(n => (Vector3)WorldToCanvas(n.worldPosition)).ToList();
                pts.Add(Event.current.mousePosition);
                Handles.color = col;
                if (pts.Count >= 2) DrawSolidLine(2f, pts.ToArray());
                continue;
            }

            var outline = _data.LakeOutlineXZ(lake, CanvasLakeSpacing);
            if (outline.Count < 3) continue;

            // The shoreline, the rim's outer edge and the foot of the bank.
            DrawLakeLoop(outline, 0f, col, picked ? 3f : 2f);
            DrawLakeLoop(outline, -lake.rimWidth, new Color(col.r, col.g, col.b, col.a * 0.6f), 1.5f);
            DrawLakeLoop(outline, lake.shoreWidth, new Color(col.r, col.g, col.b, col.a * 0.35f), 1f);

            Vector2 mid = LakeShape.Centre(outline);
            var style = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
            DrawShadowedLabel(new Rect(WorldToCanvas(new Vector3(mid.x, 0f, mid.y)) - new Vector2(60f, 8f),
                                       new Vector2(120f, 16f)), new GUIContent(lake.name), style);

            foreach (var island in lake.islands)
            {
                bool islandPicked = island.id == _selectedIslandId;
                foreach (var n in island.nodes)
                {
                    Vector2 c = WorldToCanvas(new Vector3(n.positionXZ.x, 0f, n.positionXZ.y));
                    Handles.color = Faded(new Color(0.55f, 0.85f, 0.45f, islandPicked ? 1f : 0.7f));
                    DrawThickCircle(c, Mathf.Max(3f, island.scale * _zoom), islandPicked ? 2.5f : 1.5f);
                    bool nodePicked = n.id == _selectedIslandNodeId;
                    Handles.color = nodePicked ? Color.white : Faded(new Color(0.55f, 0.85f, 0.45f));
                    DrawThickCircle(c, NODE_RADIUS * 0.6f, 3f);
                    if (Mathf.Abs(n.height) > 1e-4f)
                        GUI.Label(new Rect(c.x + 6f, c.y - 7f, 60f, 14f), $"↑{n.height:0.##}", EditorStyles.miniLabel);
                }
            }
        }
    }

    // A closed outline drawn offset in by d (out for negative), along its own normals.
    private void DrawLakeLoop(List<Vector2> outline, float d, Color colour, float width)
    {
        int n   = outline.Count;
        var pts = new Vector3[n + 1];
        for (int i = 0; i <= n; i++)
        {
            int     k = i % n;
            Vector2 t = (outline[(k + 1) % n] - outline[(k + n - 1) % n]).normalized;
            Vector2 p = outline[k] + new Vector2(-t.y, t.x) * d;
            pts[i] = WorldToCanvas(new Vector3(p.x, 0f, p.y));
        }
        Handles.color = colour;
        DrawSolidLine(width, pts);
    }

    // ══════════════════════════════════════════════════════════════
    // THE LEFT PANEL — a lake shows alone
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The lake panel, in place of everything else: always in Lake mode, and in Select mode while
    /// one of a lake's nodes is the node picked (and no Join is waiting). True when it drew.
    /// </summary>
    private bool DrawLakePanelExclusive()
    {
        if (_data?.lakes == null) return false;

        if (_mode == DesignerMode.Select)
        {
            if (JoinPicked || _selectedNodeId == null) return false;
            var ofNode = _data.LakeOfNode(_selectedNodeId);
            if (ofNode == null) return false;
            _selectedLakeId = ofNode.id;
            DrawLakePanel(ofNode);
            return true;
        }

        if (_mode != DesignerMode.Lake) return false;

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Lakes", EditorStyles.boldLabel);
        if (_data.lakes.Count == 0)
            EditorGUILayout.LabelField("Click empty map to start a lake.", EditorStyles.wordWrappedMiniLabel);
        foreach (var lake in _data.lakes)
        {
            if (lake == null) continue;
            bool on   = lake.id == _selectedLakeId;
            var  prev = GUI.backgroundColor;
            GUI.backgroundColor = Color.Lerp(lake.editorColor, Color.black, 0.3f);
            if (GUILayout.Button((on ? "● " : "  ") + lake.name, EditorStyles.miniButton))
            {
                _selectedLakeId       = on ? null : lake.id;
                _selectedIslandId     = null;
                _selectedIslandNodeId = null;
                _selectedNodeId       = null;
            }
            GUI.backgroundColor = prev;
        }

        var picked = SelectedLake;
        if (picked != null) DrawLakePanel(picked);
        return true;
    }

    private bool _foldLakeEdge = true, _foldLakeNodes, _foldLakeInfluence, _foldLakeIslands = true;

    private void DrawLakePanel(LevelSelectDesignerData.DesignerLake lake)
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField(lake.name, EditorStyles.boldLabel);

        EditorGUI.BeginChangeCheck();
        Undo.RecordObject(_data, "Edit Lake");

        lake.name = EditorGUILayout.TextField("Name", lake.name);
        float height = EditorGUILayout.FloatField(
            new GUIContent("Height", "The height of the lake's rim top. Every outline node stands at it."), lake.height);
        if (!Mathf.Approximately(height, lake.height)) lake.height = height;
        lake.runType = (LevelSelectDesignerData.RunType)EditorGUILayout.EnumPopup(
            new GUIContent("Run Type", "Structural: stone, the Lakes Designation (Stone Type D to start). " +
                                       "Landscape Natural: the landscape's material, the Landscape Tuner's Lakes Designation."),
            lake.runType);
        lake.editorColor = EditorGUILayout.ColorField("Color", lake.editorColor);

        // ── The edge ──
        _foldLakeEdge = EditorGUILayout.Foldout(_foldLakeEdge, "Edge", true);
        if (_foldLakeEdge)
        {
            EditorGUI.indentLevel++;
            lake.rimWidth   = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Rim Width", "Width of the solid lip round the lake, outside its shoreline."), lake.rimWidth));
            lake.shoreWidth = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Shore Width", "How far in from the shoreline the shore slopes down before the floor is flat."), lake.shoreWidth));
            lake.floorDepth = Mathf.Max(0.01f, EditorGUILayout.FloatField(
                new GUIContent("Floor Depth", "How far the foot of the bank sits below the rim top — never shallower than the deepest river arriving."), lake.floorDepth));
            lake.basinDepth = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Basin Depth", "How much deeper than the Floor Depth the lake's middle sits. The floor steps down to it ring by ring."), lake.basinDepth));
            lake.basinRings = Mathf.Max(0, EditorGUILayout.IntField(
                new GUIContent("Basin Rings", "How many rings the basin steps down in, from the foot of the bank to the middle. 0 leaves the floor flat."), lake.basinRings));
            lake.rimRounding = EditorGUILayout.Slider(
                new GUIContent("Rim Rounding", "0 keeps the rim flat with square corners, 1 rounds it fully."), lake.rimRounding, 0f, 1f);
            using (new EditorGUI.DisabledScope(!(lake.landscapeInfluence && lake.landscapeToOuterRim)))
                lake.outerWalls = EditorGUILayout.Toggle(
                    new GUIContent("Outer Walls", "Off leaves the lake without outer walls, so the landscape runs straight onto " +
                                                  "its rim. Needs Landscape Influence and Landscape to Outer Rim on."), lake.outerWalls);
            lake.bankNoise = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Bank Noise Amount", "How far, in world units, the shore wobbles in and out at the waterline. 0 is a smooth shore."),
                lake.bankNoise));
            using (new EditorGUI.DisabledScope(lake.bankNoise <= 0f))
                lake.bankNoiseLength = Mathf.Max(0.1f, EditorGUILayout.FloatField(
                    new GUIContent("Bank Noise Length", "How far round the shore one wobble runs — and how far it takes to ease out at a mouth."),
                    lake.bankNoiseLength));
            EditorGUI.indentLevel--;
        }

        // ── Landscape Influence ──
        _foldLakeInfluence = EditorGUILayout.Foldout(_foldLakeInfluence, "Landscape Influence Settings", true);
        if (_foldLakeInfluence)
        {
            EditorGUI.indentLevel++;
            lake.landscapeInfluence = EditorGUILayout.Toggle(
                new GUIContent("Landscape Influence", "Lets the lake shape the landscape round it."), lake.landscapeInfluence);
            lake.cutoutGap = EditorGUILayout.FloatField(
                new GUIContent("Cutout Gap", "How far out past the lake's outer edge the landscape is cut away. Negative tucks it in under the rim."),
                lake.cutoutGap);
            if (lake.landscapeInfluence)
            {
                EditorGUI.indentLevel++;
                lake.landscapeToOuterRim = EditorGUILayout.Toggle(
                    new GUIContent("Landscape to Outer Rim", "Brings the landscape up to the rim top along the lake's outer edge."),
                    lake.landscapeToOuterRim);
                using (new EditorGUI.DisabledScope(!lake.landscapeToOuterRim))
                {
                    lake.influenceDistance = Mathf.Max(0f, EditorGUILayout.FloatField(
                        new GUIContent("Influence Distance", "How far out past the outer edge the landscape is shaped."), lake.influenceDistance));
                    lake.influenceStrength = EditorGUILayout.Slider(
                        new GUIContent("Influence Strength", "How far the landscape is drawn up toward the rim top."), lake.influenceStrength, 0f, 1f);
                    lake.influenceVerticalOffset = EditorGUILayout.FloatField(
                        new GUIContent("Vertical Offset", "Moves the influenced landscape up or down, in metres."), lake.influenceVerticalOffset);
                    lake.influenceSmoothFactor = Mathf.Max(0f, EditorGUILayout.FloatField(
                        new GUIContent("Smooth Factor", "Calms the hills' rocky noise further out round the influenced area."), lake.influenceSmoothFactor));
                }
                EditorGUI.indentLevel--;
            }
            EditorGUI.indentLevel--;
        }

        // ── The picked node ──
        int at = _selectedNodeId != null ? lake.outline.FindIndex(o => o.nodeId == _selectedNodeId) : -1;
        if (at >= 0)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Node {at + 1} of {lake.outline.Count}", EditorStyles.boldLabel);
            lake.outline[at].curve = EditorGUILayout.Slider(
                new GUIContent("Curve", "How rounded the shoreline is through this node: 0 a sharp corner, 1 fully rounded."),
                lake.outline[at].curve, 0f, 1f);
            var row = BeginPanelRow();
            if (row.Button("Add Node Before", EditorStyles.miniButtonLeft))  InsertLakeNode(lake, at);
            if (row.Button("Add Node After",  EditorStyles.miniButtonMid))   InsertLakeNode(lake, at + 1);
            using (new EditorGUI.DisabledScope(lake.outline.Count <= 3))
                if (row.Button("Delete Node", EditorStyles.miniButtonRight))
                {
                    DeleteNode(_selectedNodeId);
                    _selectedNodeId = null;
                }
            row.Dispose();
            EditorGUILayout.EndVertical();
        }

        _foldLakeNodes = EditorGUILayout.Foldout(_foldLakeNodes, $"Nodes ({lake.outline.Count})", true);
        if (_foldLakeNodes)
        {
            EditorGUI.indentLevel++;
            for (int i = 0; i < lake.outline.Count; i++)
            {
                using (var row = BeginPanelRow())
                {
                    bool on = lake.outline[i].nodeId == _selectedNodeId;
                    if (row.Button((on ? "● " : "  ") + $"Node {i + 1}", EditorStyles.miniButton, 70))
                        _selectedNodeId = on ? null : lake.outline[i].nodeId;
                    row.Fit(100f);
                    lake.outline[i].curve = EditorGUILayout.Slider(lake.outline[i].curve, 0f, 1f, GUILayout.MinWidth(100f));
                }
            }
            EditorGUI.indentLevel--;
        }

        // ── Islands ──
        _foldLakeIslands = EditorGUILayout.Foldout(_foldLakeIslands, $"Islands ({lake.islands.Count})", true);
        if (_foldLakeIslands) DrawLakeIslands(lake);

        if (EditorGUI.EndChangeCheck())
        {
            LakeEdited();
            MarkDirty();
        }

        EditorGUILayout.Space(6);
        var lakeRow = BeginPanelRow();
        bool built = FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None).Any(r => r.lakeId == lake.id);
        using (new EditorGUI.DisabledScope(!built))
            if (lakeRow.Button(new GUIContent("Rebuild Lake", built ? "Rebuild this lake now with the rivers it last met."
                                                                      : "Generate first — the lake isn't built yet.")))
                RebuildLake(lake);
        var prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(1f, 0.45f, 0.45f);
        if (lakeRow.Button("Delete Lake", width: 90))
        {
            Undo.RecordObject(_data, "Delete Lake");
            DeleteLake(lake);
            GUI.backgroundColor = prevBg;
            GUIUtility.ExitGUI();
        }
        GUI.backgroundColor = prevBg;
        lakeRow.Dispose();

        if (!built)
            EditorGUILayout.HelpBox("Not built yet — GENERATE builds it, and trims the rivers that meet it.", MessageType.None);
    }

    private void DrawLakeIslands(LevelSelectDesignerData.DesignerLake lake)
    {
        EditorGUI.indentLevel++;

        var prev = GUI.backgroundColor;
        if (_addingIsland) GUI.backgroundColor = new Color(0.55f, 0.85f, 0.45f);
        bool arm = GUILayout.Toggle(_addingIsland, new GUIContent("Add Island", "Then click in the lake where it goes."),
                                    GUI.skin.button);
        GUI.backgroundColor = prev;
        if (arm != _addingIsland)
        {
            if (arm && _mode != DesignerMode.Lake) SetMode(DesignerMode.Lake);   // lets go of any arming
            _addingIsland     = arm;
            _addingIslandNode = false;
        }
        if (_addingIsland) EditorGUILayout.HelpBox("Click in the lake to place the island. Esc cancels.", MessageType.Info);

        LevelSelectDesignerData.DesignerLakeIsland remove = null;
        for (int k = 0; k < lake.islands.Count; k++)
        {
            var island = lake.islands[k];
            bool open  = island.id == _selectedIslandId;
            var row = BeginPanelRow();
            if (row.FillButton((open ? "▾ " : "▸ ") + $"Island {k + 1}", EditorStyles.miniButton, reserve: 26))
            {
                _selectedIslandId     = open ? null : island.id;
                _selectedIslandNodeId = null;
            }
            if (row.Button("✕", EditorStyles.miniButton, width: 22)) remove = island;
            row.Dispose();
            if (!open) continue;

            EditorGUI.indentLevel++;
            island.scale = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Scale", "How far the island's ground reaches out from each of its nodes."), island.scale));
            island.bankNoise = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Bank Noise Amount", "How far, in world units, the island's shore wobbles in and out."), island.bankNoise));
            using (new EditorGUI.DisabledScope(island.bankNoise <= 0f))
                island.bankNoiseLength = Mathf.Max(0.1f, EditorGUILayout.FloatField(
                    new GUIContent("Bank Noise Length", "How far round the shore one wobble runs."), island.bankNoiseLength));

            LevelSelectDesignerData.DesignerIslandNode removeNode = null;
            for (int i = 0; i < island.nodes.Count; i++)
            {
                var n = island.nodes[i];
                using (var islandNodeRow = BeginPanelRow())
                {
                    bool on = n.id == _selectedIslandNodeId;
                    if (islandNodeRow.Button((on ? "● " : "  ") + $"Node {i + 1}", EditorStyles.miniButton, 70))
                        _selectedIslandNodeId = on ? null : n.id;
                    float labelW = EditorGUIUtility.labelWidth;
                    EditorGUIUtility.labelWidth = 46f;
                    islandNodeRow.Fit(100f);
                    n.height = EditorGUILayout.FloatField(new GUIContent("Height", "How high a hill this node raises."), n.height,
                                                          GUILayout.MinWidth(100f));
                    EditorGUIUtility.labelWidth = labelW;
                    if (islandNodeRow.Button("✕", EditorStyles.miniButton, 22)) removeNode = n;
                }
            }
            if (removeNode != null)
            {
                island.nodes.Remove(removeNode);
                if (island.nodes.Count == 0) remove = island;
            }

            prev = GUI.backgroundColor;
            if (_addingIslandNode) GUI.backgroundColor = new Color(0.55f, 0.85f, 0.45f);
            bool armNode = GUILayout.Toggle(_addingIslandNode,
                new GUIContent("Add Island Node", "Then click where the island's next node goes."), GUI.skin.button);
            GUI.backgroundColor = prev;
            if (armNode != _addingIslandNode)
            {
                if (armNode && _mode != DesignerMode.Lake) SetMode(DesignerMode.Lake);
                _addingIslandNode = armNode;
                _addingIsland     = false;
            }
            EditorGUI.indentLevel--;
        }

        if (remove != null)
        {
            lake.islands.Remove(remove);
            if (_selectedIslandId == remove.id) { _selectedIslandId = null; _selectedIslandNodeId = null; }
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>A node into the outline at <paramref name="at"/>, halfway between its neighbours.</summary>
    private void InsertLakeNode(LevelSelectDesignerData.DesignerLake lake, int at)
    {
        int     n    = lake.outline.Count;
        Vector3 a    = _data.NodeWorldPosition(lake.outline[(at - 1 + n) % n].nodeId);
        Vector3 b    = _data.NodeWorldPosition(lake.outline[at % n].nodeId);
        var     node = AddNode((a + b) * 0.5f, LevelSelectDesignerData.NodeType.Waypoint);
        lake.outline.Insert(Mathf.Clamp(at, 0, n), new LevelSelectDesignerData.DesignerLakeNode
            { nodeId = node.id, curve = 1f });
        _selectedNodeId = node.id;
    }

    private void DeleteLake(LevelSelectDesignerData.DesignerLake lake)
    {
        var ids = lake.outline.Select(o => o.nodeId).ToList();
        _data.lakes.Remove(lake);
        foreach (var id in ids) DeleteNode(id);
        foreach (var r in FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None).Where(r => r.lakeId == lake.id).ToList())
            Undo.DestroyObjectImmediate(r.gameObject);
        if (_selectedLakeId == lake.id) _selectedLakeId = null;
        _selectedIslandId = _selectedIslandNodeId = null;
        _selectedNodeId = null;
        MarkDirty();
        RefreshLandscapeInfluence();
    }

    // ══════════════════════════════════════════════════════════════
    // GENERATE
    // ══════════════════════════════════════════════════════════════

    /// <summary>Before the rivers are built: each lake's outer edge, which they are trimmed clear of.</summary>
    private void PrepareLakes()
    {
        _lakeOuterWorld.Clear();
        if (_data?.lakes == null) return;
        foreach (var lake in _data.lakes)
        {
            if (lake == null || lake.outline.Count < 3) continue;
            var origin = LakeOrigin(lake);
            var edge   = RiverMeshBuilder.LakeOuterEdge(LakeSettingsFor(lake, origin, null));
            _lakeOuterWorld[lake.id] = edge.Select(p => p + XZ(origin)).ToList();
        }
    }

    /// <summary>
    /// Cuts one end of a river off clear of the lake it meets: where the run's whole last ring first
    /// stands outside the lake's outer edge. Does nothing when that end isn't on a lake.
    /// </summary>
    private bool TrimAgainstLake(
        ref Spline spline, Transform space, LevelSelectDesignerData.DesignerPath path,
        string nodeId, bool fromEnd)
    {
        var lake = _data.LakeOfNode(nodeId);
        if (lake == null || spline == null || spline.Count < 2) return false;
        if (!_lakeOuterWorld.TryGetValue(lake.id, out var outer) || outer.Count < 3) return false;

        var   profile = RunProfileFor(path, path.riverName);
        float half    = profile.OuterWidth * 0.5f + RiverMeshBuilder.FlareReach(profile);
        float gap     = MeshEdge * 0.5f + 0.01f;

        Spline s = spline;
        float Clear(float u)
        {
            float3  p3  = s.EvaluatePosition(u);
            float3  t3  = s.EvaluateTangent(u);
            Vector3 p   = space.TransformPoint(new Vector3(p3.x, p3.y, p3.z));
            Vector3 t   = space.TransformDirection(new Vector3(t3.x, 0f, t3.z));
            t.y = 0f;
            if (t.sqrMagnitude < 1e-10f) return -1f;
            t.Normalize();
            Vector2 right = new Vector2(t.z, -t.x);
            float   worst = float.MaxValue;
            for (int k = -4; k <= 4; k++)
            {
                Vector2 q = XZ(p) + right * (half * k / 4f);
                worst = Mathf.Min(worst, -LakeShape.DepthInside(outer, q));
            }
            return worst - gap;
        }

        const int Steps = 256;
        float prevU = fromEnd ? 1f : 0f;
        if (Clear(prevU) >= 0f) return false;   // the end is already clear of the lake
        float tCut = -1f;
        for (int i = 1; i <= Steps; i++)
        {
            float u = fromEnd ? 1f - (float)i / Steps : (float)i / Steps;
            if (Clear(u) < 0f) { prevU = u; continue; }
            float inside = prevU, outside = u;
            for (int k = 0; k < 28; k++)
            {
                float mid = (inside + outside) * 0.5f;
                if (Clear(mid) < 0f) inside = mid; else outside = mid;
            }
            tCut = outside;
            break;
        }
        if (tCut < 0f)
        {
            Debug.LogWarning($"[LevelSelectDesigner] River '{path.riverName}' never gets clear of lake " +
                             $"'{lake.name}' — left untrimmed there.");
            return false;
        }

        if (!CutSplineAt(ref spline, path, tCut, fromEnd)) return false;
        (fromEnd ? _poolOpenEnd : _poolOpenStart).Add(path.pathId);
        return true;
    }

    // The spline resampled from one end to tCut, the cut exact — as a pool's trim does it.
    private bool CutSplineAt(ref Spline spline, LevelSelectDesignerData.DesignerPath path, float tCut, bool fromEnd)
    {
        int subs  = path.curveSubdivisions > 0 ? path.curveSubdivisions : 5;
        int steps = subs * Mathf.Max(1, spline.Count - 1);
        const float MinKnotGap = 0.02f;

        var positions = new List<float3>();
        void Place(float3 p)
        {
            if (positions.Count > 0 && math.distance(positions[positions.Count - 1], p) < MinKnotGap) return;
            positions.Add(p);
        }

        if (!fromEnd) Place(spline.EvaluatePosition(tCut));
        else          Place(spline.EvaluatePosition(0f));

        foreach (float t in ResampleTs(spline, steps, path.angularHeights))
            if (fromEnd ? (t > 0f && t < tCut) : (t > tCut && t < 1f))
                Place(spline.EvaluatePosition(t));

        float3 last = spline.EvaluatePosition(fromEnd ? tCut : 1f);
        if (positions.Count > 0 && math.distance(positions[positions.Count - 1], last) < MinKnotGap)
            positions[positions.Count - 1] = last;
        else
            positions.Add(last);

        if (positions.Count < 2) return false;
        spline = SplineSplitUtility.BuildSplineFromPositions(positions, TangentMode.AutoSmooth);
        StraightenHeights(spline, path.angularHeights);
        return true;
    }

    /// <summary>
    /// Where each river meeting this lake really ended up — read off the generated runs, at the
    /// end on the lake — in the lake's own space.
    /// </summary>
    private List<RiverLakeMesh.Arrival> LakeArrivals(LevelSelectDesignerData.DesignerLake lake, Vector3 origin)
    {
        var list  = new List<RiverLakeMesh.Arrival>();
        var nodes = new HashSet<string>(lake.outline.Select(o => o.nodeId));
        float near = lake.rimWidth + MeshEdge * 4f + 2f;

        foreach (var record in FindObjectsByType<RiverRunMesh>(FindObjectsSortMode.None))
        {
            if (record.knots == null || record.knots.Count < 2) continue;
            var path = PathForRun(record);
            if (path == null || path.nodeIds.Count < 2) continue;

            var spline = record.ToSpline();
            for (int end = 0; end < 2; end++)
            {
                string nodeId = end == 0 ? path.nodeIds[0] : path.nodeIds[path.nodeIds.Count - 1];
                if (!nodes.Contains(nodeId)) continue;

                float   t   = end == 0 ? 0f : 1f;
                float3  p3  = spline.EvaluatePosition(t);
                float3  t3  = spline.EvaluateTangent(t);
                Vector3 p   = record.transform.TransformPoint(new Vector3(p3.x, p3.y, p3.z));
                Vector3 dir = record.transform.TransformDirection(new Vector3(t3.x, 0f, t3.z));
                if (end == 0) dir = -dir;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-10f) continue;

                Vector3 node = _data.NodeWorldPosition(nodeId);
                if (Vector2.Distance(XZ(p), XZ(node)) > near + RunProfileFor(path, path.riverName).OuterWidth * 3f) continue;

                if (Mathf.Abs(p.y - origin.y) > 0.0005f)
                    Debug.Log($"[LevelSelectDesigner] River '{path.riverName}' reaches lake '{lake.name}' " +
                              $"{p.y - origin.y:F3} off its rim height.");

                list.Add(new RiverLakeMesh.Arrival
                {
                    riverName = path.riverName,
                    pathId    = path.pathId,
                    centre    = new Vector3(p.x - origin.x, 0f, p.z - origin.z),
                    direction = dir.normalized,
                });
            }
        }
        return list;
    }

    private void GenerateLakes(GameObject parent)
    {
        if (_data?.lakes == null) return;
        foreach (var lake in _data.lakes)
        {
            if (lake == null || lake.outline.Count < 3) continue;
            GenerateLake(lake, parent);
        }
    }

    // One lake, new, against the rivers' runs as they stand.
    private void GenerateLake(LevelSelectDesignerData.DesignerLake lake, GameObject parent)
    {
        var origin = LakeOrigin(lake);
        string name = LakeMeshName(lake);
        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Generate Lake");
        go.transform.SetParent(parent.transform, false);
        go.transform.position = origin;
        go.transform.rotation = Quaternion.identity;

        var record = go.AddComponent<RiverLakeMesh>();
        record.lakeId        = lake.id;
        record.meshAssetName = name;
        record.arrivals      = LakeArrivals(lake, origin);

        BuildLakeObjects(lake, record);
        _lakeBuiltFrom[lake.id] = LakeSignature(lake);
    }

    /// <summary>Rebuilds one generated lake from its data and the rivers it last met.</summary>
    private void RebuildLake(LevelSelectDesignerData.DesignerLake lake)
    {
        if (lake == null) return;
        if (HeldByGenerateLock("RebuildLake", lake.id)) return;

        var record = FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None).FirstOrDefault(r => r.lakeId == lake.id);
        if (record == null) return;

        // The lake's origin moves with its nodes; the rivers it met stay where they were.
        var     origin = LakeOrigin(lake);
        Vector3 moved  = record.transform.position - origin;
        foreach (var a in record.arrivals) a.centre += new Vector3(moved.x, 0f, moved.z);
        Undo.RecordObject(record.transform, "Rebuild Lake");
        record.transform.position = origin;

        BuildLakeObjects(lake, record);
        _lakeBuiltFrom[lake.id] = LakeSignature(lake);
        RefreshLandscapeInfluence();
    }

    // The stone, the water, the banks and the islands, under the lake's object.
    private void BuildLakeObjects(LevelSelectDesignerData.DesignerLake lake, RiverLakeMesh record)
    {
        var  go       = record.gameObject;
        var  origin   = go.transform.position;
        var  settings = LakeSettingsFor(lake, origin, record.arrivals);
        var  islands  = LakeIslands(lake, origin);
        bool natural  = IsNaturalLake(lake);

        // ── Stone ──
        var built = RiverMeshBuilder.BuildLake(settings, out string report);
        if (!string.IsNullOrEmpty(report))
            Debug.LogWarning($"[LevelSelectDesigner] Lake '{lake.name}': {report}", go);
        if (natural) ShadeAsLake(built, go.transform.localToWorldMatrix, LandscapeShadingSettings.LakeMark);

        var mesh = SaveGeneratedMesh(record.meshAssetName, built);
        var stoneGO = ChildMesh(go, record.meshAssetName, mesh);
        stoneGO.GetComponent<MeshRenderer>().sharedMaterial = LakeMaterial(lake);
        record.naturalRun = natural;

        // ── Water ──
        string waterName = record.meshAssetName.Replace("Lake_", "LakeWater_");
        var    oldWater  = go.transform.Find(waterName);
        if (_data.waterFilled)
        {
            var water   = SaveGeneratedMesh(waterName, RiverMeshBuilder.BuildLakeWater(settings, islands));
            var waterGO = ChildMesh(go, waterName, water);
            waterGO.GetComponent<MeshRenderer>().sharedMaterial = _data.waterMaterial;
            MakeWaterSampleable(waterGO, water);
            SetWaterSorting(waterGO, PoolWaterSortingLayer, 0);
            record.waterMeshAssetName = waterName;

            string banksName = record.meshAssetName.Replace("Lake_", "LakeBanks_");
            var    banks     = SaveGeneratedMesh(banksName, RiverMeshBuilder.BuildLakeBanks(settings, islands));
            EnsureCollisionChild(go.transform, banksName, banks, go.transform.Find(banksName));
        }
        else if (oldWater != null)
        {
            Undo.DestroyObjectImmediate(oldWater.gameObject);
            record.waterMeshAssetName = null;
        }

        // ── Islands ──
        var keep = new HashSet<string>();
        for (int i = 0; i < islands.Count; i++)
        {
            var    data       = lake.islands.Where(x => x?.nodes != null && x.nodes.Count > 0).ElementAt(i);
            string islandName = $"{record.meshAssetName.Replace("Lake_", "LakeIsland_")}_{SanitiseAssetName(data.id)}";
            keep.Add(islandName);

            var ground = RiverMeshBuilder.BuildLakeIsland(islands[i], MeshEdge);
            if (natural) ShadeAsLake(ground, go.transform.localToWorldMatrix, LandscapeShadingSettings.LakeIslandMark);
            else         ground = RiverMeshBuilder.ShadeLakeIsland(ground, StoneShadingForBuild);

            var islandMesh = SaveGeneratedMesh(islandName, ground);
            var islandGO   = ChildMesh(go, islandName, islandMesh);
            islandGO.GetComponent<MeshRenderer>().sharedMaterial = LakeMaterial(lake);
            // Not ?? — in the editor a missing component comes back as Unity's fake null, which ??
            // takes as real, so the collider was never added and the next line threw.
            if (!islandGO.TryGetComponent<MeshCollider>(out var col)) col = islandGO.AddComponent<MeshCollider>();
            col.sharedMesh = null;
            col.sharedMesh = islandMesh;
        }
        foreach (Transform child in go.transform.Cast<Transform>().ToList())
            if (child.name.StartsWith("LakeIsland_") && !keep.Contains(child.name))
                Undo.DestroyObjectImmediate(child.gameObject);

        EditorUtility.SetDirty(record);
        Debug.Log($"[LevelSelectDesigner] Lake '{lake.name}' runType={(natural ? "Natural" : "Structural")} " +
                  $"nodes={lake.outline.Count} outline={settings.outline.Count} mouths={settings.mouths.Count} " +
                  $"islands={islands.Count} rim={lake.rimWidth} shore={lake.shoreWidth} floor={lake.floorDepth}");
    }

    // A child carrying a mesh, made once and refilled after.
    private GameObject ChildMesh(GameObject parent, string name, Mesh mesh)
    {
        var existing = parent.transform.Find(name);
        if (existing == null) return NewMeshChild(parent, name, mesh);

        var go = existing.gameObject;
        if (!go.TryGetComponent<MeshFilter>(out var f)) f = go.AddComponent<MeshFilter>();
        f.sharedMesh = mesh;
        if (go.GetComponent<MeshRenderer>() == null) go.AddComponent<MeshRenderer>();
        EditorUtility.SetDirty(f);
        return go;
    }

    private Material LakeMaterial(LevelSelectDesignerData.DesignerLake lake)
    {
        if (!IsNaturalLake(lake)) return _data.riverMaterial;
        var landscape = LandscapeMaterial();
        return landscape != null ? landscape : _data.riverMaterial;
    }

    // A natural lake or island in the landscape's material: its noise, and the mark saying which
    // Landscape Tuner Designation it wears.
    private void ShadeAsLake(Mesh mesh, Matrix4x4 toWorld, float mark)
    {
        if (mesh == null) return;
        ApplyLandscapeNoise(mesh, toWorld);
        var marks = new List<Vector4>(mesh.vertexCount);
        for (int i = 0; i < mesh.vertexCount; i++) marks.Add(new Vector4(mark, 0f, 0f, 0f));
        mesh.SetUVs(2, marks);
    }

    private static string LakeMeshName(LevelSelectDesignerData.DesignerLake lake)
        => $"Lake_{SanitiseAssetName(lake.id)}";

    // ══════════════════════════════════════════════════════════════
    // LANDSCAPE INFLUENCE
    // ══════════════════════════════════════════════════════════════

    private bool AnyLakeInfluence => _data?.lakes != null &&
        _data.lakes.Exists(l => l != null && l.landscapeInfluence && l.landscapeToOuterRim);

    /// <summary>
    /// Every generated lake that lifts the landscape: a line round just inside its outer edge
    /// carrying the lift. The ground under the lake itself is cut away by its whole outline (see
    /// <see cref="TraceLakeCuts"/>), not by lines.
    /// </summary>
    private void TraceLakes(List<RiverEdgeLine> lines)
    {
        float landscapeShelf = LandscapeShelf(FindLandscapeTool());

        foreach (var record in FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None))
        {
            var lake = _data.LakeById(record.lakeId);
            if (lake == null) continue;
            bool lifts = lake.landscapeInfluence && lake.landscapeToOuterRim;
            if (!lifts) continue;

            var origin = record.transform.position;
            var outer  = RiverMeshBuilder.LakeOuterEdge(LakeSettingsFor(lake, origin, null));
            if (outer.Count < 3) continue;

            // How deep the lake is from its outer edge in, at its deepest, on a coarse grid.
            Vector2 lo = outer[0], hi = outer[0];
            foreach (var p in outer) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            float cell = Mathf.Max(MeshEdge, Mathf.Max(hi.x - lo.x, hi.y - lo.y) / 48f);
            int   nx = Mathf.CeilToInt((hi.x - lo.x) / cell), nz = Mathf.CeilToInt((hi.y - lo.y) / cell);
            var   depth = new float[nx + 1, nz + 1];
            float deepest = 0f;
            for (int ix = 0; ix <= nx; ix++)
                for (int iz = 0; iz <= nz; iz++)
                {
                    depth[ix, iz] = LakeShape.DepthInside(outer, lo + new Vector2(ix * cell, iz * cell));
                    deepest = Mathf.Max(deepest, depth[ix, iz]);
                }
            if (deepest <= 0f) continue;

            // One band of width 2r round the edge: a ring at depth r, its outer side on the lake's
            // outer edge, at most 2 m in.
            float r     = deepest / (2f * Mathf.Clamp(Mathf.CeilToInt(deepest / 2f), 1, 4));
            float y     = origin.y + lake.influenceVerticalOffset;
            float shelf = LakeWallsOff(lake) ? landscapeShelf : -1f;

            foreach (var loop in Contours(depth, nx, nz, lo, cell, r))
            {
                var pts = loop.Select(p => new Vector3(p.x + origin.x, y, p.y + origin.z)).ToList();
                if (pts.Count < 2) continue;
                pts.Add(pts[0]);
                lines.Add(new RiverEdgeLine
                {
                    points   = pts,
                    half     = r,
                    reach    = Mathf.Max(0f, lake.influenceDistance),
                    strength = Mathf.Clamp01(lake.influenceStrength),
                    shelf    = shelf,
                    cutGap   = lake.cutoutGap,
                    smooth   = Mathf.Max(0f, lake.influenceSmoothFactor),
                });
            }
        }
    }

    // How far a lake's traced outline may stray from its real outer edge.
    private const float LakeCutTolerance = 0.02f;

    /// <summary>
    /// Every generated lake's outer edge into the landscape, so the ground is cut away under the
    /// whole lake, exactly, whatever its shape — narrow arms and sharp corners included. Done
    /// for every lake, natural or structural, whether or not anything has Landscape Influence.
    /// </summary>
    private void TraceLakeCuts(LandscapeTool tool)
    {
        var points = new List<Vector2>();
        var counts = new List<int>();
        var gaps   = new List<float>();

        foreach (var record in FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None))
        {
            var lake = _data?.LakeById(record.lakeId);
            if (lake == null) continue;

            var origin = record.transform.position;
            var outer  = RiverMeshBuilder.LakeOuterEdge(LakeSettingsFor(lake, origin, null));
            if (outer.Count < 3) continue;

            // Thinned: straight stretches collapse to their ends, bends keep their points.
            var loop = outer.Select(p => new Vector3(p.x, 0f, p.y)).ToList();
            loop.Add(loop[0]);
            var keep = ThinIndices(loop, null, LakeCutTolerance);
            keep.RemoveAt(keep.Count - 1);   // the closing point is the first again
            if (keep.Count < 3) continue;

            foreach (int k in keep) points.Add(new Vector2(outer[k].x + origin.x, outer[k].y + origin.z));
            counts.Add(keep.Count);
            gaps.Add(lake.cutoutGap);
        }

        tool.SetLakeCuts(points, counts, gaps);
        Debug.Log($"[LevelSelectDesigner] Lake cuts: {counts.Count} lakes, {points.Count} outline points " +
                  $"({string.Join(", ", counts)}).");
    }

    /// <summary>The closed lines where a grid of values crosses <paramref name="level"/> — marching squares.</summary>
    private static List<List<Vector2>> Contours(float[,] v, int nx, int nz, Vector2 lo, float cell, float level)
    {
        var segs = new List<(Vector2 a, Vector2 b)>();
        Vector2 P(int ix, int iz) => lo + new Vector2(ix * cell, iz * cell);
        Vector2 E(int ax, int az, int bx, int bz)
        {
            float va = v[ax, az], vb = v[bx, bz];
            float t  = Mathf.Abs(vb - va) > 1e-9f ? (level - va) / (vb - va) : 0.5f;
            return Vector2.Lerp(P(ax, az), P(bx, bz), Mathf.Clamp01(t));
        }

        for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                int c = (v[ix, iz] > level ? 1 : 0) | (v[ix + 1, iz] > level ? 2 : 0) |
                        (v[ix + 1, iz + 1] > level ? 4 : 0) | (v[ix, iz + 1] > level ? 8 : 0);
                if (c == 0 || c == 15) continue;
                Vector2 s0 = E(ix, iz, ix + 1, iz), s1 = E(ix + 1, iz, ix + 1, iz + 1);
                Vector2 s2 = E(ix, iz + 1, ix + 1, iz + 1), s3 = E(ix, iz, ix, iz + 1);
                switch (c)
                {
                    case 1: case 14: segs.Add((s3, s0)); break;
                    case 2: case 13: segs.Add((s0, s1)); break;
                    case 3: case 12: segs.Add((s3, s1)); break;
                    case 4: case 11: segs.Add((s1, s2)); break;
                    case 6: case 9:  segs.Add((s0, s2)); break;
                    case 7: case 8:  segs.Add((s3, s2)); break;
                    case 5:  segs.Add((s3, s0)); segs.Add((s1, s2)); break;
                    case 10: segs.Add((s0, s1)); segs.Add((s2, s3)); break;
                }
            }

        // Chain the pieces end to end.
        var loops = new List<List<Vector2>>();
        var used  = new bool[segs.Count];
        float eps = cell * 1e-3f;
        for (int s = 0; s < segs.Count; s++)
        {
            if (used[s]) continue;
            used[s] = true;
            var loop = new List<Vector2> { segs[s].a, segs[s].b };
            bool grew = true;
            while (grew)
            {
                grew = false;
                Vector2 tail = loop[loop.Count - 1];
                for (int k = 0; k < segs.Count; k++)
                {
                    if (used[k]) continue;
                    if ((segs[k].a - tail).sqrMagnitude < eps * eps) { loop.Add(segs[k].b); used[k] = true; grew = true; break; }
                    if ((segs[k].b - tail).sqrMagnitude < eps * eps) { loop.Add(segs[k].a); used[k] = true; grew = true; break; }
                }
            }
            loops.Add(loop);
        }
        return loops;
    }

    // ══════════════════════════════════════════════════════════════
    // JOIN — a lake node and a loose river end
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Adds the adjoining river: a new path from the river's loose end to the lake node, carrying
    /// the river's settings, the two meeting end to end at a river join (as a split river does).
    /// </summary>
    private LevelSelectDesignerData.DesignerPath JoinRiverToLake(
        LevelSelectDesignerData.DesignerPath river, string endNodeId, string lakeNodeId)
    {
        bool riverEndsHere = river.nodeIds[river.nodeIds.Count - 1] == endNodeId;

        var link = JsonUtility.FromJson<LevelSelectDesignerData.DesignerPath>(JsonUtility.ToJson(river));
        link.pathId  = Guid.NewGuid().ToString();
        link.nodeIds = riverEndsHere ? new List<string> { endNodeId, lakeNodeId }
                                     : new List<string> { lakeNodeId, endNodeId };

        if (river.segmentType == LevelSelectDesignerData.SegmentType.MainRiver)
            link.segmentType = LevelSelectDesignerData.SegmentType.PrimaryBranch;
        var    idMatch = System.Text.RegularExpressions.Regex.Match(river.segmentId ?? "", @"^(.+)_\d+$");
        string prefix  = river.segmentType == LevelSelectDesignerData.SegmentType.MainRiver || !idMatch.Success
                       ? "Branch" : idMatch.Groups[1].Value;
        link.segmentId = NextSegmentId(prefix);

        link.isLeftPath = link.isRightPath = false;
        link.tJunctionBidirectional = false;
        link.leadsToArena      = false;
        link.arenaGridDataGuid = null;
        link.influenceCancelledNodes?.Clear();

        _data.paths.Insert(_data.paths.IndexOf(river) + 1, link);
        _data.riverJoins ??= new List<LevelSelectDesignerData.DesignerRiverJoin>();
        if (_data.RiverJoinAt(endNodeId) == null)
            _data.riverJoins.Add(new LevelSelectDesignerData.DesignerRiverJoin { nodeId = endNodeId });

        var lake = _data.LakeOfNode(lakeNodeId);
        _consoleStatusMsg = $"Added '{link.segmentId}' from '{river.segmentId}' to lake '{lake?.name}'. Generate to build it.";
        Debug.Log($"[LevelSelectDesigner] {_consoleStatusMsg}");
        return link;
    }

    // ══════════════════════════════════════════════════════════════
    // THE BOAT ON A LAKE
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// A boat start or playtest click that missed every node: when it landed on a lake, the boat is
    /// put there — anywhere on the water — facing in toward the lake's middle.
    /// </summary>
    private bool TryPickLakeBoatSpot(Vector2 canvas, out Vector3 position, out Vector3 forward)
    {
        position = forward = Vector3.zero;
        Vector3 world = CanvasToWorldPos(canvas);
        var     lake  = _data.LakeAt(world, CanvasLakeSpacing);
        if (lake == null) return false;

        var outline = _data.LakeOutlineXZ(lake, CanvasLakeSpacing);
        if (!LakeShape.Contains(outline, XZ(world))) return false;   // on the rim, not the water

        position = new Vector3(world.x, lake.height, world.z);
        Vector2 mid = LakeShape.Centre(outline) - XZ(world);
        forward = mid.sqrMagnitude > 1e-4f ? new Vector3(mid.x, 0f, mid.y).normalized : Vector3.forward;
        return true;
    }
}

#endif
