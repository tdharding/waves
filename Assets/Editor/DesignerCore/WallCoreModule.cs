using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — Walls: plain slabs standing out of the water, drawn node by node
/// and built as one mesh along the nodes (in chunks), in the stone, with a mesh collider of the
/// same shape. The same tool in every designer — map, panel and building — so a change to it
/// reaches them all.
///
/// Click empty space to start a wall and keep clicking to lay its nodes; Enter, Esc or a
/// double-click finishes it. Drag a node to move it (Alt+drag slides it along the wall);
/// right-click one, or select it and press Delete, to remove it. Delete with only the wall
/// selected removes the whole wall.
///
/// Each stretch between two nodes is curved or straight, or a gap — set in the wall's node list.
/// Height is measured from the water surface up to the wall's top: one height for the whole wall,
/// which any node can override. The sides go down to the designer's base. Any node can carry a
/// tower (lollipop or turret) with its own preset, scale and perch, a column, an archway, a
/// porthole, or a Destruction hole.
///
/// What each designer gives: its walls, the frame they're built in (where the water and the base
/// are), where the meshes are saved and the walls are parented, and any rows of its own in the
/// wall's panel (the Interior Designer's Outer Wall).
///
/// Moved out of the Level Select Designer (its Walls, WallNodeSlide, NodeCopy and NodePing
/// partials) with the same names, so its code goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER GIVES
    // ─────────────────────────────────────────────

    /// <summary>The designer's walls.</summary>
    protected abstract List<LevelSelectDesignerData.DesignerWall> DesignerWalls { get; }

    /// <summary>Where the walls are built from in the world: each wall's object stands at this height, its zero.</summary>
    protected abstract float WallRimTopY { get; }

    /// <summary>The water surface, up from <see cref="WallRimTopY"/>: wall heights are measured from it.</summary>
    protected abstract float WallWaterY { get; }

    /// <summary>How far below <see cref="WallRimTopY"/> the walls' base is.</summary>
    protected abstract float WallBaseDepth { get; }

    /// <summary>What archway and porthole heights are measured up from, as the panel says it.</summary>
    protected virtual string WallOpeningsFrom => "the baseline";

    /// <summary>The object the walls are built under, or null when there is none yet (a wall then waits for GENERATE).</summary>
    protected abstract GameObject FindWallsParent();

    /// <summary>False while walls can't be built live — the designer's scene isn't the open one.</summary>
    protected virtual bool CanBuildWallsLive => true;

    /// <summary>False while the wall panel isn't shown (in a mode with nothing to do with walls).</summary>
    protected virtual bool WallPanelShown => true;

    /// <summary>A new wall, before its first node. The designer can start it at its own sizes.</summary>
    protected virtual LevelSelectDesignerData.DesignerWall NewWall()
        => new LevelSelectDesignerData.DesignerWall { wallId = Guid.NewGuid().ToString() };

    /// <summary>The designer's own rows at the top of a wall's panel.</summary>
    protected virtual void DrawWallExtraRows(LevelSelectDesignerData.DesignerWall wall) { }

    /// <summary>The designer's own rows at the foot of a wall node's box.</summary>
    protected virtual void DrawWallNodeExtraRows(LevelSelectDesignerData.DesignerWall wall, int index) { }

    /// <summary>The designer's own things built with a wall, after its chunks, towers and faces.</summary>
    protected virtual void RefreshWallExtras(LevelSelectDesignerData.DesignerWall wall, GameObject go,
                                            List<WallMesh.Node> nodes) { }

    /// <summary>The seams a wall was just built with — for the Seam Clean Up Tool, where the designer has one.</summary>
    protected virtual void KeepWallSeams(LevelSelectDesignerData.DesignerWall wall, WallMesh.SeamReport report) { }

    /// <summary>True when the wall, or its node, is picked in the shared Select tool — drawn picked on the map.</summary>
    protected virtual bool IsWallPicked(string wallId)               => IsPicked(WallKind, wallId);
    protected virtual bool IsWallNodePicked(string wallId, int node) => IsPicked(WallNodeKind, NodeRef(wallId, node));

    // ─────────────────────────────────────────────
    // STATE
    // ─────────────────────────────────────────────

    protected const string WallTowersChild = "Towers";
    protected const string WallChunksChild = "Chunks";

    protected string  _selectedWallId;
    protected int     _selectedWallNode = -1;
    protected bool    _isDrawingWall;
    protected bool    _isDraggingWall;
    // Set once a held wall node really moves, so a click that only selects it doesn't rebuild.
    protected bool    _wallNodeMoved;
    protected Vector2 _wallDragOffset;

    protected static float WallNodeRadius => LevelSelectDesignerSettings.WallNodeSize;
    protected const float WallHitReach   = 7f;

    protected LevelSelectDesignerData.DesignerWall SelectedWall =>
        _selectedWallId == null ? null : DesignerWalls?.Find(w => w != null && w.wallId == _selectedWallId);

    protected LevelSelectDesignerData.DesignerWall WallById(string id) =>
        id == null ? null : DesignerWalls?.Find(w => w != null && w.wallId == id);

    // ─────────────────────────────────────────────
    // HEIGHTS AND SHAPE
    // ─────────────────────────────────────────────

    /// <summary>A wall's nodes as the builder takes them: world x and z, y the top up from the rim top.
    /// Archway and porthole heights are kept up from the baseline (the walls' own zero), so the base's
    /// depth never moves them; the builder takes them up from the wall's base, so the depth is added back here.</summary>
    protected List<WallMesh.Node> WallNodes(LevelSelectDesignerData.DesignerWall wall)
    {
        float water = WallWaterY;
        float drop  = WallBaseDepth;   // baseline down to the wall's base
        var   list  = new List<WallMesh.Node>(wall.nodes.Count);
        for (int i = 0; i < wall.nodes.Count; i++)
        {
            var n = wall.nodes[i];
            list.Add(new WallMesh.Node
            {
                top          = new Vector3(n.positionXZ.x, water + wall.HeightAt(i), n.positionXZ.y),
                curvedToNext = n.curvedToNext,
                gapToNext    = n.gapToNext,
                archway      = n.hasArchway,
                archWidth    = n.archWidth,
                archHeight   = drop + n.archHeight,
                porthole       = n.hasPorthole,
                portholeRadius = n.portholeRadius,
                portholeHeight = drop + n.portholeHeight,
                destruction        = n.HasDestruction,
                holeOffset         = n.holeOffset,
                holeWidth          = n.holeWidth,
                holeHeight         = n.holeHeight,
                holeEdgeComplexity = n.holeEdgeComplexity,
                holeEdgeDepth      = n.holeEdgeDepth,
                holeEdgeUnevenness = n.holeEdgeUnevenness,
                holeEdgeRoundness  = n.holeEdgeRoundness,
                holeCornerCurve      = n.holeCornerCurve,
                holeGrid                = n.holeGrid,
                holeGridSpacing         = n.holeGridSpacing,
                holeGridThickness       = n.holeGridThickness,
                holeGridReach           = n.holeGridReach,
                holeGridReachUnevenness = n.holeGridReachUnevenness,
                column       = n.hasColumn,
                columnRadius = n.columnRadius,
                columnHeight = n.columnHeight,
                lipHeight    = wall.LipHeight,
            });
        }

        // Round: every stretch runs round the circle, on the way the nodes go round.
        if (WallIsRound(wall))
            for (int i = 0; i < list.Count; i++)
            {
                var node = list[i];
                float from = LakeShape.AngleRound(wall.roundCentre, wall.nodes[i].positionXZ);
                float to   = LakeShape.AngleRound(wall.roundCentre, wall.nodes[(i + 1) % list.Count].positionXZ);
                node.onCircle     = true;
                node.circleCentre = wall.roundCentre;
                node.circleSweep  = LakeShape.SweepRound(from, to, wall.roundClockwise);
                list[i] = node;
            }
        return list;
    }

    // ─────────────────────────────────────────────
    // ROUND — Shape: Round lays the wall on a circle
    // ─────────────────────────────────────────────

    protected static bool WallIsRound(LevelSelectDesignerData.DesignerWall wall)
        => wall != null && wall.shape == LevelSelectDesignerData.OutlineShape.Round;

    /// <summary>Where node <paramref name="i"/> of a Round wall goes for a drag toward
    /// <paramref name="want"/>: on the circle, held short of the nodes either side.</summary>
    protected static Vector2 RoundWallNodeTo(LevelSelectDesignerData.DesignerWall wall, int i, Vector2 want)
    {
        int      n      = wall.nodes.Count;
        Vector2? before = n >= 2 ? wall.nodes[(i - 1 + n) % n].positionXZ : (Vector2?)null;
        Vector2? after  = n >= 2 ? wall.nodes[(i + 1) % n].positionXZ     : (Vector2?)null;
        return LakeShape.SlideRound(wall.roundCentre, wall.roundRadius, want, before, after, wall.roundClockwise);
    }

    /// <summary>Switched to Round: the circle fitted to the nodes, and every node put on it.</summary>
    protected static void FitWallRound(LevelSelectDesignerData.DesignerWall wall)
    {
        var placed = LakeShape.FitRound(wall.nodes.Select(n => n.positionXZ).ToList(), wall.closed,
                                        out var centre, out float radius, out bool clockwise);
        wall.roundCentre    = centre;
        wall.roundRadius    = radius;
        wall.roundClockwise = clockwise;
        for (int i = 0; i < wall.nodes.Count; i++) wall.nodes[i].positionXZ = placed[i];
    }

    /// <summary>Every node of a Round wall moved straight out from (or in towards) the centre to the radius.</summary>
    protected static void PutWallNodesOnCircle(LevelSelectDesignerData.DesignerWall wall)
    {
        foreach (var node in wall.nodes)
            node.positionXZ = LakeShape.PointRound(wall.roundCentre, wall.roundRadius,
                                                   LakeShape.AngleRound(wall.roundCentre, node.positionXZ));
    }

    // The Round wall whose centre is being dragged in Wall mode, and where it and its nodes started.
    private string    _wallCentreDragId;
    private Vector2   _wallCentreDragStart;
    private Vector2[] _wallCentreDragNodes;
    private Vector2   _wallCentreDragMouse;

    // True while the Select tool has a Round wall's centre picked (the wall's panel shows).
    protected bool _wallCentrePicked;

    /// <summary>The Round wall whose centre marker is under the mouse, top-most first.</summary>
    protected bool FindWallCentreAtCanvas(Vector2 canvas, out string wallId)
    {
        wallId = null;
        var walls = DesignerWalls;
        if (walls == null) return false;
        float reach = WallHitReach * WallHitReach;
        for (int w = walls.Count - 1; w >= 0; w--)
        {
            var wall = walls[w];
            if (!WallIsRound(wall)) continue;
            if ((canvas - (Vector2)WorldToCanvas(new Vector3(wall.roundCentre.x, 0f, wall.roundCentre.y))).sqrMagnitude > reach) continue;
            wallId = wall.wallId;
            return true;
        }
        return false;
    }

    /// <summary>A Round wall's centre put at <paramref name="centre"/>, its nodes carried with it from where they were.</summary>
    protected static void MoveWallCentre(LevelSelectDesignerData.DesignerWall wall, Vector2 centre, Vector2 startCentre, Vector2[] startNodes)
    {
        Vector2 by = centre - startCentre;
        wall.roundCentre = centre;
        for (int i = 0; i < wall.nodes.Count && i < startNodes.Length; i++)
            wall.nodes[i].positionXZ = startNodes[i] + by;
    }

    /// <summary>A Round wall's centre on the map: a small cross in a ring — drag it to move the whole circle.</summary>
    private void DrawWallCentre(LevelSelectDesignerData.DesignerWall wall, bool selected)
    {
        Vector2 at = WorldToCanvas(new Vector3(wall.roundCentre.x, 0f, wall.roundCentre.y));
        float   r  = WallNodeRadius + 1.5f;
        Handles.color = Faded(LevelSelectDesignerSettings.WallOutlineColour);
        Handles.DrawSolidDisc(at, Vector3.forward, r + 1.5f);
        Handles.color = Faded(selected && _wallCentrePicked ? LevelSelectDesignerSettings.WallSelColour
                                                            : LevelSelectDesignerSettings.WallBodyColour);
        Handles.DrawSolidDisc(at, Vector3.forward, r);
        Handles.color = Faded(LevelSelectDesignerSettings.WallOutlineColour);
        DrawSolidLine(1.5f, new Vector3(at.x - r, at.y), new Vector3(at.x + r, at.y));
        DrawSolidLine(1.5f, new Vector3(at.x, at.y - r), new Vector3(at.x, at.y + r));
    }

    /// <summary>The wall's centre lines as it is built — curved stretches curved, gaps left out.</summary>
    protected List<(List<Vector3> points, bool loop)> WallLines(LevelSelectDesignerData.DesignerWall wall)
        => wall.nodes.Count < 2 ? new List<(List<Vector3>, bool)>()
                                : WallMesh.CentreLines(WallNodes(wall), wall.closed);

    /// <summary>The wall's lip as the builder takes it — null when it has none.</summary>
    protected static WallLip WallLipFor(LevelSelectDesignerData.DesignerWall wall)
        => wall.hasLip && wall.lip != null && wall.lip.height > 0f ? wall.lip : null;

    protected static Vector3 WallNodeWorldFlat(LevelSelectDesignerData.WallNode node)
        => new Vector3(node.positionXZ.x, 0f, node.positionXZ.y);

    /// <summary>Where a wall's node stands in the world — on the wall's top.</summary>
    protected Vector3 WallNodeWorld(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var n = wall.nodes[index];
        return new Vector3(n.positionXZ.x, WallRimTopY + WallWaterY + wall.HeightAt(index), n.positionXZ.y);
    }

    // ─────────────────────────────────────────────
    // CANVAS — DRAWING
    // ─────────────────────────────────────────────

    protected void DrawWalls()
    {
        var walls = DesignerWalls;
        if (Event.current.type != EventType.Repaint || walls == null) return;

        foreach (var wall in walls)
        {
            if (wall == null || wall.nodes.Count == 0) continue;
            bool selected = wall.wallId == _selectedWallId || IsWallPicked(wall.wallId);

            var body = selected ? LevelSelectDesignerSettings.WallSelBodyColour : LevelSelectDesignerSettings.WallBodyColour;

            // The wall as a solid band its own thickness, curved where it will be curved.
            if (wall.nodes.Count >= 2)
            {
                float width = Mathf.Max(3f, wall.thickness * _zoom);
                foreach (var (points, loop) in WallMesh.CentreLines(WallNodes(wall), wall.closed))
                {
                    var canvas = points.Select(p => (Vector3)WorldToCanvas(p)).ToList();
                    if (loop && canvas.Count > 0) canvas.Add(canvas[0]);
                    Handles.color = Faded(body);
                    DrawSolidLine(width, canvas.ToArray());
                }
                DrawWallCarvingMarks(wall);
                DrawWallFaceMarks(wall);
            }

            if (WallIsRound(wall)) DrawWallCentre(wall, selected);

            // Nodes: solid dots, orange where the node has its own height; a tower's base as a
            // wider dark disc under it.
            for (int i = 0; i < wall.nodes.Count; i++)
            {
                var     node = wall.nodes[i];
                Vector2 at   = WorldToCanvas(WallNodeWorldFlat(node));

                // A column as a solid disc its own size, in the wall's colour.
                if (node.hasColumn)
                {
                    Handles.color = Faded(body);
                    Handles.DrawSolidDisc(at, Vector3.forward, Mathf.Max(WallNodeRadius + 2f, node.columnRadius * _zoom));
                }

                if (node.hasTower)
                {
                    float baseR = Mathf.Max(TowerBaseRadius(node.towerKind, node.tower, node.turret, node.towerScale),
                                            TowerOrbRadius (node.towerKind, node.tower, node.turret, node.towerScale));
                    Handles.color = Faded(LevelSelectDesignerSettings.WallTowerColour);
                    Handles.DrawSolidDisc(at, Vector3.forward, Mathf.Max(WallNodeRadius + 3f, baseR * _zoom));
                }

                bool nodeOn = (wall.wallId == _selectedWallId && i == _selectedWallNode) || IsWallNodePicked(wall.wallId, i);
                Handles.color = Faded(LevelSelectDesignerSettings.WallOutlineColour);
                Handles.DrawSolidDisc(at, Vector3.forward, WallNodeRadius + 1.5f);
                Handles.color = Faded(nodeOn              ? LevelSelectDesignerSettings.WallSelColour
                              : node.overrideHeight ? LevelSelectDesignerSettings.WallOwnHeightColour
                              : body);
                Handles.DrawSolidDisc(at, Vector3.forward, WallNodeRadius);
            }

            // The selected wall's node numbers beside its nodes — the same numbers its node list
            // gives ("Node 3").
            if (wall.wallId == _selectedWallId)
            {
                _nodeNumberStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleRight };
                for (int i = 0; i < wall.nodes.Count; i++)
                {
                    Vector2 at = WorldToCanvas(WallNodeWorldFlat(wall.nodes[i]));
                    if (!_canvasRect.Contains(at)) continue;
                    var text = new GUIContent((i + 1).ToString());
                    var size = _nodeNumberStyle.CalcSize(text);
                    DrawShadowedLabel(new Rect(at.x - WallNodeRadius - 4f - size.x, at.y - size.y * 0.5f, size.x, size.y),
                                      text, _nodeNumberStyle);
                }
            }
        }

        // The ghost stretch out to the cursor while a wall is being laid.
        var drawing = _isDrawingWall ? SelectedWall : null;
        if (drawing != null && drawing.nodes.Count > 0 && _canvasRect.Contains(Event.current.mousePosition))
        {
            Handles.color = Faded(LevelSelectDesignerSettings.WallGhostColour, 0.3f);   // its old alpha
            Handles.DrawDottedLine(WorldToCanvas(WallNodeWorldFlat(drawing.nodes[drawing.nodes.Count - 1])),
                                   Event.current.mousePosition, 5f);
        }
    }

    // ─────────────────────────────────────────────
    // CANVAS — HIT TESTING
    // ─────────────────────────────────────────────

    protected bool FindWallNodeAtCanvas(Vector2 canvas, out string wallId, out int node)
    {
        wallId = null; node = -1;
        foreach (var hit in WallNodesAtCanvas(canvas))
        {
            wallId = hit.wallId; node = hit.node;
            return true;
        }
        return false;
    }

    /// <summary>Every wall node under the cursor, top-most first — the first is <see cref="FindWallNodeAtCanvas"/>'s.</summary>
    protected IEnumerable<(string wallId, int node)> WallNodesAtCanvas(Vector2 canvas)
    {
        var walls = DesignerWalls;
        if (walls == null) yield break;
        float reach = WallHitReach * WallHitReach;
        for (int w = walls.Count - 1; w >= 0; w--)
        {
            var wall = walls[w];
            if (wall == null) continue;
            for (int i = wall.nodes.Count - 1; i >= 0; i--)
            {
                if ((canvas - WorldToCanvas(WallNodeWorldFlat(wall.nodes[i]))).sqrMagnitude > reach) continue;
                yield return (wall.wallId, i);
            }
        }
    }

    /// <summary>The wall under the cursor, measured against the line it is really built along.</summary>
    protected bool FindWallAtCanvas(Vector2 canvas, out string wallId)
    {
        wallId = null;
        var walls = DesignerWalls;
        if (walls == null) return false;
        for (int w = walls.Count - 1; w >= 0; w--)
        {
            var wall = walls[w];
            if (wall == null || wall.nodes.Count < 2) continue;

            float reach = Mathf.Max(WallHitReach, wall.thickness * _zoom * 0.5f + 3f);
            foreach (var (points, loop) in WallMesh.CentreLines(WallNodes(wall), wall.closed))
            {
                int legs = loop ? points.Count : points.Count - 1;
                for (int i = 0; i < legs; i++)
                {
                    Vector2 a = WorldToCanvas(points[i]);
                    Vector2 b = WorldToCanvas(points[(i + 1) % points.Count]);
                    if (WallSegmentDistance(canvas, a, b) > reach) continue;
                    wallId = wall.wallId;
                    return true;
                }
            }
        }
        return false;
    }

    private static float WallSegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float   t  = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
        return Vector2.Distance(p, a + ab * t);
    }

    // ─────────────────────────────────────────────
    // CANVAS — EDITING
    // ─────────────────────────────────────────────

    protected void HandleWallMode(Event e)
    {
        if (e.type == EventType.KeyDown)
        {
            if (_isDrawingWall && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter ||
                                   e.keyCode == KeyCode.Escape))
            {
                FinishDrawingWall();
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)
            {
                DeleteSelectedWallPart();
                e.Use();
                return;
            }
        }

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            if (_isDrawingWall)
            {
                if (e.clickCount >= 2) FinishDrawingWall();
                else                   AddWallNode(SelectedWall, e.mousePosition);
                e.Use();
                return;
            }

            // A Round wall's centre: drag it to move the whole circle.
            if (FindWallCentreAtCanvas(e.mousePosition, out string centreWall))
            {
                SelectWall(centreWall, -1);
                BeginWallCentreDrag(WallById(centreWall), e.mousePosition);
                e.Use();
                return;
            }

            if (FindWallNodeAtCanvas(e.mousePosition, out string nodeWall, out int node))
            {
                SelectWall(nodeWall, node);
                _wallDragOffset = e.mousePosition - WorldToCanvas(WallNodeWorldFlat(SelectedWall.nodes[node]));
                BeginWallNodeSlide(e, SelectedWall, node);   // Alt+drag slides it along the wall
                _isDraggingWall = true;
                _wallNodeMoved  = false;
                e.Use();
                return;
            }

            if (FindWallAtCanvas(e.mousePosition, out string wallId))
            {
                SelectWall(wallId, -1);
                e.Use();
                return;
            }

            // Empty space: a new wall starts here.
            Undo.RecordObject(DesignData, "Add Wall");
            var fresh = NewWall();
            DesignerWalls.Add(fresh);
            SelectWall(fresh.wallId, -1);
            _isDrawingWall = true;
            AddWallNode(fresh, e.mousePosition);
            e.Use();
            return;
        }

        // Right-click a wall node or line: its menu (NodeMenuCoreModule.cs).
        if (HandleNodeMenu(e, NodeMenuPaths.Walls)) return;

        HandleWallNodeDrag(e);
    }

    /// <summary>A held wall node following the mouse, and its wall rebuilt once it is let go.</summary>
    protected void HandleWallNodeDrag(Event e)
    {
        if (HandleWallCentreDrag(e)) return;

        if (e.type == EventType.MouseDrag && _isDraggingWall)
        {
            var wall = SelectedWall;
            if (wall != null && _selectedWallNode >= 0 && _selectedWallNode < wall.nodes.Count)
            {
                Undo.RecordObject(DesignData, "Move Wall Node");
                Vector2 to = WallNodeDragTo(e.mousePosition - _wallDragOffset);
                if (WallIsRound(wall)) to = RoundWallNodeTo(wall, _selectedWallNode, to);   // slides round the circle
                wall.nodes[_selectedWallNode].positionXZ = to;
                _wallNodeMoved = true;
                MarkDirty();
            }
            Repaint();
            e.Use();
            return;
        }

        if (e.type == EventType.MouseUp && _isDraggingWall)
        {
            _isDraggingWall = false;
            _wallSlideLine  = null;
            if (_wallNodeMoved) RebuildWall(SelectedWall);
            e.Use();
        }
    }

    /// <summary>Starts dragging a Round wall's centre from the mouse at <paramref name="canvas"/>.</summary>
    protected void BeginWallCentreDrag(LevelSelectDesignerData.DesignerWall wall, Vector2 canvas)
    {
        if (!WallIsRound(wall)) return;
        _wallCentreDragId    = wall.wallId;
        _wallCentreDragStart = wall.roundCentre;
        _wallCentreDragNodes = wall.nodes.Select(n => n.positionXZ).ToArray();
        _wallCentreDragMouse = CanvasToWorld2D(canvas);
        _wallNodeMoved       = false;
    }

    /// <summary>A Round wall's centre following the mouse, its nodes with it; rebuilt once let go. True while it has the drag.</summary>
    protected bool HandleWallCentreDrag(Event e)
    {
        if (_wallCentreDragId == null) return false;
        var wall = WallById(_wallCentreDragId);

        if (e.type == EventType.MouseDrag)
        {
            if (wall != null)
            {
                Undo.RecordObject(DesignData, "Move Wall Centre");
                MoveWallCentre(wall, _wallCentreDragStart + CanvasToWorld2D(e.mousePosition) - _wallCentreDragMouse,
                               _wallCentreDragStart, _wallCentreDragNodes);
                _wallNodeMoved = true;
                MarkDirty();
            }
            Repaint();
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            _wallCentreDragId = null;
            if (_wallNodeMoved && wall != null) RebuildWall(wall);
            e.Use();
            return true;
        }
        return false;
    }

    protected virtual void SelectWall(string wallId, int node)
    {
        _wallCentrePicked = false;
        _selectedWallId   = wallId;
        _selectedWallNode = node;
        GUI.FocusControl(null);
        Repaint();
    }

    protected void AddWallNode(LevelSelectDesignerData.DesignerWall wall, Vector2 canvas)
    {
        if (wall == null) return;
        Undo.RecordObject(DesignData, "Add Wall Node");
        wall.nodes.Add(new LevelSelectDesignerData.WallNode { positionXZ = CanvasToWorld2D(canvas) });
        _selectedWallNode = wall.nodes.Count - 1;
        MarkDirty();
        Repaint();
    }

    // A wall needs two nodes to be a wall; one finished with fewer is taken away again.
    protected void FinishDrawingWall()
    {
        _isDrawingWall = false;
        var wall = SelectedWall;
        if (wall != null && wall.nodes.Count < 2)
        {
            Undo.RecordObject(DesignData, "Remove Wall");
            RemoveWall(wall);
            MarkDirty();
        }
        else
        {
            RebuildWall(wall);
        }
        _selectedWallNode = -1;
        Repaint();
    }

    /// <summary>Removes the selected node, else the whole selected wall.</summary>
    protected void DeleteSelectedWallPart()
    {
        var wall = SelectedWall;
        if (wall == null) return;

        if (_selectedWallNode >= 0 && _selectedWallNode < wall.nodes.Count)
        {
            Undo.RecordObject(DesignData, "Delete Wall Node");
            wall.nodes.RemoveAt(_selectedWallNode);
            _selectedWallNode = -1;
            if (wall.nodes.Count < 2 && !_isDrawingWall) RemoveWall(wall);
            else                                         RebuildWall(wall);
            MarkDirty();
        }
        else
        {
            Undo.RecordObject(DesignData, "Delete Wall");
            RemoveWall(wall);
            MarkDirty();
        }
        Repaint();
    }

    protected void RemoveWall(LevelSelectDesignerData.DesignerWall wall)
    {
        DesignerWalls.Remove(wall);
        var record = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
        if (record != null) Undo.DestroyObjectImmediate(record.gameObject);
        _selectedWallId   = null;
        _selectedWallNode = -1;
        _isDrawingWall    = false;
    }

    // ─────────────────────────────────────────────
    // ALT+DRAG — SLIDING A NODE ALONG ITS WALL
    // ─────────────────────────────────────────────

    // Alt+drag a wall node to slide it along its wall instead of moving it freely. The wall's line
    // from the node before to the node after is taken as it stands when the drag starts (curved or
    // straight, as each stretch is built), and the node follows the point on it nearest the mouse.
    // It can't pass the nodes either side of it. One node only. An open wall's end nodes and a
    // node beside a gap don't slide — Alt+click just picks them and drags them as usual.

    /// How far short of the nodes either side a sliding node stops, as a share of each stretch.
    protected const float NodeSlideEndGap = 0.05f;

    /// The line the wall node is sliding along, flat world XZ; null when it is dragged freely.
    protected List<Vector2> _wallSlideLine;

    /// Points along each stretch of the line taken for a slide.
    private const int WallSlideSteps = 64;

    /// Called on every wall node pick: sets up a slide when Alt is held and the node can slide.
    protected void BeginWallNodeSlide(Event e, LevelSelectDesignerData.DesignerWall wall, int i)
    {
        _wallSlideLine = null;
        if (!e.alt || e.shift || wall == null) return;
        if (WallIsRound(wall)) return;   // a Round wall's nodes slide round the circle anyway

        int  n      = wall.nodes.Count;
        bool middle = wall.closed ? n >= 3 : i > 0 && i < n - 1;
        if (!middle || i < 0 || i >= n) return;

        int prev = (i - 1 + n) % n;
        if (wall.nodes[prev].gapToNext || wall.nodes[i].gapToNext) return;

        var line = new List<Vector2>();
        AddWallSlideStretch(wall, prev, line, NodeSlideEndGap, 1f);
        AddWallSlideStretch(wall, i,    line, 0f, 1f - NodeSlideEndGap);
        _wallSlideLine = line;
    }

    /// The stretch from node <paramref name="a"/> on to the next, between <paramref name="from"/>
    /// and <paramref name="to"/> along it — the same curve <see cref="WallMesh.CentreLines"/> builds.
    private static void AddWallSlideStretch(LevelSelectDesignerData.DesignerWall wall, int a,
                                            List<Vector2> line, float from, float to)
    {
        var  nodes  = wall.nodes;
        int  n      = nodes.Count;
        int  b      = (a + 1) % n;
        bool closed = wall.closed;
        int  before = closed ? (a - 1 + n) % n : Mathf.Max(a - 1, 0);
        int  after  = closed ? (b + 1) % n     : Mathf.Min(b + 1, n - 1);

        // Round: the stretch runs round the circle, as WallNodes hands it to the builder.
        if (WallIsRound(wall))
        {
            float start = LakeShape.AngleRound(wall.roundCentre, nodes[a].positionXZ);
            float sweep = LakeShape.SweepRound(start, LakeShape.AngleRound(wall.roundCentre, nodes[b].positionXZ),
                                               wall.roundClockwise);
            float r     = Vector2.Distance(nodes[a].positionXZ, wall.roundCentre);
            for (int step = 0; step <= WallSlideSteps; step++)
            {
                float t = Mathf.Lerp(from, to, step / (float)WallSlideSteps);
                line.Add(LakeShape.PointRound(wall.roundCentre, r, start + sweep * t));
            }
            return;
        }

        for (int step = 0; step <= WallSlideSteps; step++)
        {
            float t = Mathf.Lerp(from, to, step / (float)WallSlideSteps);
            line.Add(nodes[a].curvedToNext
                ? WallSlideCatmullRom(nodes[before].positionXZ, nodes[a].positionXZ,
                                      nodes[b].positionXZ, nodes[after].positionXZ, t)
                : Vector2.Lerp(nodes[a].positionXZ, nodes[b].positionXZ, t));
        }
    }

    private static Vector2 WallSlideCatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                       (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    /// Where a dragged wall node goes for the mouse at <paramref name="canvas"/> (less the drag
    /// offset): on the slide line when sliding, else straight under the mouse.
    protected Vector2 WallNodeDragTo(Vector2 canvas) => NodeSlideDragTo(_wallSlideLine, canvas);

    /// Where a dragged node goes for the mouse at <paramref name="canvas"/> (less the drag offset):
    /// the nearest point on <paramref name="line"/> (flat world XZ) when sliding, else straight
    /// under the mouse when it is null. Shared by wall and pipe nodes.
    protected Vector2 NodeSlideDragTo(List<Vector2> line, Vector2 canvas)
    {
        if (line == null || line.Count < 2) return CanvasToWorld2D(canvas);

        Vector2 best  = line[0];
        float   bestD = float.MaxValue;
        for (int k = 0; k < line.Count - 1; k++)
        {
            Vector2 wa = line[k], wb = line[k + 1];
            Vector2 ca = (Vector2)WorldToCanvas(new Vector3(wa.x, 0f, wa.y));
            Vector2 cb = (Vector2)WorldToCanvas(new Vector3(wb.x, 0f, wb.y));

            Vector2 seg = cb - ca;
            float   len = seg.sqrMagnitude;
            float   t   = len > 1e-8f ? Mathf.Clamp01(Vector2.Dot(canvas - ca, seg) / len) : 0f;
            float   d   = (ca + seg * t - canvas).sqrMagnitude;
            if (d < bestD) { bestD = d; best = Vector2.Lerp(wa, wb, t); }
        }
        return best;
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    protected void DrawSelectedWallProps()
    {
        if (!WallPanelShown) return;
        var wall = SelectedWall;
        if (wall == null) return;

        EditorGUILayout.Space(6);
        SelectionHeading("Wall");

        DrawWallExtraRows(wall);
        DrawWallSettings(wall);
        DrawWallScale(wall);
        DrawWallShape(wall);

        EditorGUI.BeginChangeCheck();
        bool closed = EditorGUILayout.Toggle(
            new GUIContent("Closed", "Join the last node back to the first."), wall.closed);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Wall");
            wall.closed = closed;
            MarkDirty();
            RebuildWall(wall);
        }

        if (OcclusionToggle(ref wall.occlusion, ref wall.occlusionStyle)) RebuildWall(wall);

        DrawWallNodeList(wall);

        EditorGUILayout.Space(2);
        GUI.backgroundColor = new Color(1f, 0.4f, 0.4f);
        if (GUILayout.Button("Delete Wall"))
        {
            Undo.RecordObject(DesignData, "Delete Wall");
            RemoveWall(wall);
            MarkDirty();
        }
        GUI.backgroundColor = Color.white;
    }

    /// <summary>
    /// The wall's Scale: changing it moves every node out from, or in towards, the middle of all
    /// the nodes by new ÷ old, so the whole layout grows or shrinks in place. Only where the nodes
    /// are changes — height, thickness and what stands on the nodes keep their sizes.
    /// </summary>
    protected void DrawWallScale(LevelSelectDesignerData.DesignerWall wall)
    {
        if (wall.scale <= 0f) wall.scale = 1f;   // walls saved before Scale existed
        EditorGUI.BeginChangeCheck();
        float scale = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Scale", "How big the wall's node layout is: changing it moves every node out " +
                                    "from, or in towards, the nodes' middle. 1 = the size it was drawn. " +
                                    "Height, thickness and what stands on the nodes keep their sizes."),
            wall.scale));
        if (!EditorGUI.EndChangeCheck() || Mathf.Approximately(scale, wall.scale)) return;

        Undo.RecordObject(DesignData, "Scale Wall");
        var nodes = wall.nodes;
        if (WallIsRound(wall))
        {
            // Round: the circle grows or shrinks round its own centre.
            wall.roundRadius = Mathf.Max(0.01f, wall.roundRadius * scale / wall.scale);
            PutWallNodesOnCircle(wall);
        }
        else if (nodes.Count > 0)
        {
            Vector2 middle = Vector2.zero;
            foreach (var node in nodes) middle += node.positionXZ;
            middle /= nodes.Count;

            float by = scale / wall.scale;
            foreach (var node in nodes)
                node.positionXZ = middle + (node.positionXZ - middle) * by;
        }
        wall.scale = scale;
        MarkDirty();
        RebuildAfterEdit(wall, () => RebuildWall(wall));
        Repaint();
    }

    /// <summary>
    /// The wall's Shape: Free Shape runs it through its nodes as drawn; Round fits a circle to the
    /// nodes (centre their middle, radius their average distance) and stands them on it — the
    /// wall then runs round the circle, an arc from first node to last with Closed off. Round
    /// shows the Radius; its centre is the marker on the map. Back to Free Shape, the nodes stay
    /// where they are on the circle.
    /// </summary>
    protected void DrawWallShape(LevelSelectDesignerData.DesignerWall wall)
    {
        EditorGUI.BeginChangeCheck();
        var shape = (LevelSelectDesignerData.OutlineShape)EditorGUILayout.EnumPopup(
            new GUIContent("Shape", "Free Shape: the wall runs through its nodes as drawn. Round: the wall is a " +
                                    "circle round its centre (the marker on the map — drag it to move the circle), " +
                                    "its nodes standing on it and sliding round it. With Closed off it is an arc " +
                                    "from the first node to the last."),
            wall.shape);
        if (EditorGUI.EndChangeCheck() && shape != wall.shape)
        {
            Undo.RecordObject(DesignData, "Wall Shape");
            wall.shape = shape;
            if (WallIsRound(wall)) FitWallRound(wall);
            MarkDirty();
            RebuildWall(wall);
            Repaint();
        }

        if (!WallIsRound(wall)) return;

        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        float radius = Mathf.Max(0.01f, EditorGUILayout.FloatField(
            new GUIContent("Radius", "The circle's radius, out from its centre to the wall's middle line. " +
                                     "Changing it moves every node straight out or in."), wall.roundRadius));
        if (EditorGUI.EndChangeCheck() && !Mathf.Approximately(radius, wall.roundRadius))
        {
            Undo.RecordObject(DesignData, "Wall Radius");
            wall.roundRadius = radius;
            PutWallNodesOnCircle(wall);
            MarkDirty();
            RebuildAfterEdit(wall, () => RebuildWall(wall));
            Repaint();
        }
        EditorGUI.indentLevel--;
    }

    internal const string WallPresetFolder = "Assets/ScriptsData/DataScripts/WallPresets";

    /// <summary>
    /// The wall's Height (its own, never in the preset), then its preset and the settings it
    /// carries — thickness and lip. Pick a preset
    /// from the dropdown to put its settings on this wall, Edit to open it in the preset editor
    /// (every wall using it changes with it), or New to save this wall's settings as one. Linked,
    /// the settings show here but are changed in the preset; with no preset they're edited here.
    /// </summary>
    protected void DrawWallSettings(LevelSelectDesignerData.DesignerWall wall)
    {
        var picked = LevelSelectPresetEditorWindow.DrawPresetLink(
            new GUIContent("Wall Preset", "The wall presets kept in " + WallPresetFolder +
                                          ". Picking one puts its thickness and lip on this wall; Edit changes them."),
            wall.wallPreset, WallPresetFolder, "Wall",
            () =>
            {
                var made = CreateInstance<WallPreset>();
                made.CopyFrom(WallSettings.Of(wall));
                return made;
            },
            made =>
            {
                if (DesignData == null) return;
                Undo.RecordObject(DesignData, "New Wall Preset");
                wall.wallPreset = made;
                MarkDirty();
                Repaint();
            });

        if (picked != wall.wallPreset)
        {
            Undo.RecordObject(DesignData, "Load Wall Preset");
            wall.wallPreset = picked;
            if (picked != null) picked.Build().ApplyTo(wall);
            MarkDirty();
            GUI.FocusControl(null);
            RebuildWall(wall);
        }

        // Height is the wall's own — never in the preset, so it stays editable while linked.
        EditorGUI.BeginChangeCheck();
        float height = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Height", "How far the wall's top stands above the water, at every node " +
                                     "that doesn't override it. The wall's own — not in the preset."), wall.height));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Wall Height");
            wall.height = height;
            MarkDirty();
            RebuildAfterEdit(wall, () => RebuildWall(wall));
        }

        if (wall.wallPreset != null)
        {
            using (new EditorGUI.DisabledScope(true))
                DrawWallSettingsFields(WallSettings.Of(wall));
            EditorGUILayout.LabelField("Set in the preset — Edit changes every wall using it.",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }

        EditorGUI.BeginChangeCheck();
        var edited = DrawWallSettingsFields(WallSettings.Of(wall));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Wall");
            edited.ApplyTo(wall);
            MarkDirty();
            RebuildAfterEdit(wall, () => RebuildWall(wall));
        }
    }

    /// <summary>
    /// A wall's thickness and lip fields. Hands back an edited copy, so the caller writes it only
    /// inside its own change check.
    /// </summary>
    internal static WallSettings DrawWallSettingsFields(WallSettings settings)
    {
        var edited = (settings ?? new WallSettings()).Clone();
        edited.thickness = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "The wall's thickness, across."), edited.thickness));
        edited.hasLip = EditorGUILayout.Toggle(
            new GUIContent("Lip", "Stand a square lip on the wall's top all the way along, going round every column."),
            edited.hasLip);
        if (!edited.hasLip) return edited;

        var lip = edited.lip;
        EditorGUI.indentLevel++;
        lip.height = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Height", "How far the lip stands above the wall's top."), lip.height));
        lip.thickness = Mathf.Max(0.001f, EditorGUILayout.FloatField(
            new GUIContent("Thickness", "The lip's thickness across, centred on the wall. Thicker than the " +
                                        "wall overhangs it both sides."), lip.thickness));
        lip.columnRing = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Column Ring", "How far the lip's ring round a column stands out from the column's " +
                                          "side. 0 leaves columns without one."), lip.columnRing));
        using (new EditorGUI.DisabledScope(lip.columnRing <= 0f))
            lip.columnSleeve = EditorGUILayout.Toggle(
                new GUIContent("Sleeve", "Carry each column's ring on down to the wall's base — a round " +
                                         "sleeve the ring's size round the column below the lip."), lip.columnSleeve);
        EditorGUI.indentLevel--;
        return edited;
    }

    /// <summary>
    /// Every node in order, with the stretch on to the next one under it — Curved or straight,
    /// and Gap — as in the Grid Designer's spline wall list.
    /// </summary>
    protected void DrawWallNodeList(LevelSelectDesignerData.DesignerWall wall)
    {
        int count = wall.nodes.Count;
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Nodes  ({count})", EditorStyles.miniBoldLabel);
        if (count >= 2)
        {
            using (var row = BeginPanelRow())
            {
                if (row.Button(new GUIContent("Straighten All", "Make every stretch of this wall straight."),
                                     EditorStyles.miniButtonLeft))
                    SetAllWallStretchesCurved(wall, false);
                if (row.Button(new GUIContent("Curve All", "Make every stretch of this wall curved."),
                                     EditorStyles.miniButtonRight))
                    SetAllWallStretchesCurved(wall, true);
            }
        }

        // One box per node, as the river nodes have: open a node and everything on it shows inside
        // its box. Only one is open at a time — the selected node, drawn first under "Selected:",
        // and again in its own place in the list, highlighted but closed.
        int insertAt = -1;
        foreach (var (i, atTop) in SelectedFirst(count, _selectedWallNode))
        {
            var node = wall.nodes[i];
            bool isSelected = i == _selectedWallNode;
            bool isOpen     = atTop;

            if (atTop) EditorGUILayout.LabelField("Selected:", EditorStyles.miniBoldLabel);

            var prevBg = GUI.backgroundColor;
            if (isSelected) GUI.backgroundColor = new Color(0.3f, 0.7f, 1f);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            GUI.backgroundColor = prevBg;

            using (var row = BeginPanelRow())
            {
                string label = $"{(isOpen ? "▼" : "▶")} Node {i + 1}" + (node.hasColumn ? "  ▮ column" : "") +
                               (node.hasTower ? "  ● tower" : "") +
                               (node.hasArchway ? "  ∩ arch" : "") +
                               (node.hasPorthole ? "  ◯ porthole" : "") +
                               (node.hasCarving ? "  ▣ carving" : "") +
                               (node.hasFace ? "  ☺ face" : "") +
                               (node.HasDestruction ? "  ◡ destruction" : "") +
                               (node.overrideHeight ? $"  h {node.height:0.##}" : "");
                if (row.Button(label, EditorStyles.label))
                    SelectWall(wall.wallId, isSelected ? -1 : i);

                // Before/After only on the open node, to keep the list readable.
                if (isOpen)
                {
                    DrawWallNodeCopyButtons(wall, i, row);
                    row.Fit(58 + 52);   // + Before and + After stay together
                    if (GUILayout.Button(new GUIContent("+ Before", "Add a node between this one and the one before it."),
                                         EditorStyles.miniButtonLeft, GUILayout.Width(58)))
                        insertAt = i;
                    if (GUILayout.Button(new GUIContent("+ After", "Add a node between this one and the one after it."),
                                         EditorStyles.miniButtonRight, GUILayout.Width(52)))
                        insertAt = i + 1;
                }
            }

            if (isOpen)
            {
                EditorGUI.indentLevel++;
                DrawWallNodeProps(wall, i);
                EditorGUI.indentLevel--;
            }

            // The stretch on to the next node — the last node only has one when the wall is closed.
            bool hasNext = i < count - 1 || wall.closed;
            if (hasNext)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(16);
                    EditorGUI.BeginChangeCheck();
                    bool curved = GUILayout.Toggle(node.curvedToNext,
                        new GUIContent("Curved", "The stretch to the next node bends through its neighbours. " +
                                                 "Off, it runs straight."), EditorStyles.miniButtonLeft);
                    bool gap = GUILayout.Toggle(node.gapToNext,
                        new GUIContent("Gap", "Leave out the wall between this node and the next."),
                        EditorStyles.miniButtonRight);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(DesignData, "Edit Wall Stretch");
                        node.curvedToNext = curved;
                        node.gapToNext    = gap;
                        MarkDirty();
                        RebuildWall(wall);
                    }
                }
            }

            EditorGUILayout.EndVertical();
            if (isOpen) EditorGUILayout.Space(6);
        }

        // Carried out once the list has finished drawing rather than changing it half way down.
        if (insertAt >= 0)
        {
            Undo.RecordObject(DesignData, "Add Wall Node");
            int added = InsertWallNode(wall, insertAt);
            SelectWall(wall.wallId, added);
            MarkDirty();
            RebuildWall(wall);
            Repaint();
        }
        ApplyPendingWallNodePaste();
    }

    /// <summary>
    /// Adds a node at `at` (0 = off the start, Count = off the end, else between at-1 and at):
    /// halfway between the two nodes either side, or off an open end by half the end stretch's
    /// length. On a closed wall both ends are the stretch from the last node back to the first.
    /// The new node's stretch on is curved or gapped the same as the stretch it split.
    /// Returns where the new node went.
    /// </summary>
    protected static int InsertWallNode(LevelSelectDesignerData.DesignerWall wall, int at)
    {
        var nodes = wall.nodes;
        int count = nodes.Count;
        if (wall.closed && (at <= 0 || at >= count)) at = count;

        int prev, next;
        LevelSelectDesignerData.WallNode fresh;
        if ((at > 0 && at < count) || wall.closed)
        {
            prev  = at - 1;
            next  = at % count;
            fresh = new LevelSelectDesignerData.WallNode
            {
                positionXZ   = (nodes[prev].positionXZ + nodes[next].positionXZ) * 0.5f,
                curvedToNext = nodes[prev].curvedToNext,
                gapToNext    = nodes[prev].gapToNext,
            };
        }
        else
        {
            bool atStart = at <= 0;
            prev = next = atStart ? 0 : count - 1;
            Vector2 end   = nodes[prev].positionXZ;
            Vector2 inner = nodes[atStart ? 1 : count - 2].positionXZ;
            fresh = new LevelSelectDesignerData.WallNode
            {
                positionXZ   = end + (end - inner) * 0.5f,
                curvedToNext = nodes[atStart ? 0 : count - 2].curvedToNext,
            };
            at = atStart ? 0 : count;
        }

        // A new node between two with their own heights sits between those heights.
        if (nodes[prev].overrideHeight || nodes[next].overrideHeight)
        {
            fresh.overrideHeight = true;
            fresh.height         = (wall.HeightAt(prev) + wall.HeightAt(next)) * 0.5f;
        }

        // Round: on the circle — halfway round the stretch it split, or off an open end by half
        // the end stretch's turn — and held short of the nodes either side.
        if (WallIsRound(wall))
        {
            Vector2 c   = wall.roundCentre;
            bool    cw  = wall.roundClockwise;
            float   ang;
            if (prev != next || count < 2)
            {
                float from = LakeShape.AngleRound(c, nodes[prev].positionXZ);
                ang = from + LakeShape.SweepRound(from, LakeShape.AngleRound(c, nodes[next].positionXZ), cw) * 0.5f;
            }
            else
            {
                bool  atStart = at == 0;
                float end     = LakeShape.AngleRound(c, nodes[prev].positionXZ);
                float inner   = LakeShape.AngleRound(c, nodes[atStart ? 1 : count - 2].positionXZ);
                float turn    = atStart ? LakeShape.SweepRound(end, inner, cw) : LakeShape.SweepRound(inner, end, cw);
                ang = end + (atStart ? -turn : turn) * 0.5f;
            }
            fresh.positionXZ = LakeShape.PointRound(c, wall.roundRadius, ang);
        }

        nodes.Insert(at, fresh);
        if (WallIsRound(wall) && nodes.Count >= 3) fresh.positionXZ = RoundWallNodeTo(wall, at, fresh.positionXZ);
        return at;
    }

    protected void SetAllWallStretchesCurved(LevelSelectDesignerData.DesignerWall wall, bool curved)
    {
        Undo.RecordObject(DesignData, curved ? "Curve All Wall Stretches" : "Straighten All Wall Stretches");
        foreach (var node in wall.nodes) node.curvedToNext = curved;
        MarkDirty();
        RebuildWall(wall);
    }

    /// <summary>A node's own height, and what stands on it — drawn inside its box in the node list.</summary>
    protected void DrawWallNodeProps(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var node = wall.nodes[index];

        EditorGUI.BeginChangeCheck();
        bool nodeOverride = EditorGUILayout.Toggle(
            new GUIContent("Override Height", "Give this node its own height. Left off, it takes the wall's."),
            node.overrideHeight);
        float nodeHeight;
        using (new EditorGUI.DisabledScope(!nodeOverride))
            nodeHeight = EditorGUILayout.FloatField(
                new GUIContent("Height", "How far the wall's top stands above the water at this node."),
                nodeOverride ? node.height : wall.height);

        bool hasColumn = EditorGUILayout.Toggle(
            new GUIContent("Column", "Make this node a round column, from the wall's base up past its " +
                                     "top. A tower on this node stands on the column's top."),
            node.hasColumn);
        float columnRadius = node.columnRadius, columnHeight = node.columnHeight;
        if (hasColumn)
        {
            EditorGUI.indentLevel++;
            columnRadius = EditorGUILayout.FloatField(
                new GUIContent("Radius", "The column's radius."), node.columnRadius);
            columnHeight = EditorGUILayout.FloatField(
                new GUIContent("Height", "How far the column's top stands above the wall's top here — " +
                                         "above the lip's top, when the wall has a lip."),
                node.columnHeight);
            EditorGUI.indentLevel--;
        }

        bool hasTower = EditorGUILayout.Toggle(
            new GUIContent("Tower", "Stand a tower on top of the wall at this node — a lollipop or a turret."),
            node.hasTower);

        var           towerKind  = node.towerKind;
        LollipopTower tower      = node.tower;
        TurretTower   turret     = node.turret;
        float         towerScale = node.towerScale;
        var           perch      = node.towerPerch;
        if (hasTower)
        {
            EditorGUI.indentLevel++;
            towerKind = DrawTowerKindField(node.towerKind);
            if (towerKind == LevelSelectDesignerData.TowerKind.Turret)
            {
                DrawTurretPresetRow(node.turretPreset, node.turret,
                                    p => node.turretPreset = p, t => node.turret = t);
                turret     = node.turret;   // read back: picking a preset just loaded it
                towerScale = DrawLollipopScaleField(node.towerScale);
            }
            else
            {
                DrawLollipopPresetRow(node.towerPreset, node.tower,
                                      p => node.towerPreset = p, t => node.tower = t);
                tower      = node.tower;   // read back: picking a preset just loaded it
                bool  texOn    = node.towerTextureScaleOverride;
                float texScale = node.towerTextureScale;
                if (DrawTextureScaleOverrideField(ref texOn, ref texScale, LollipopDesignation(node.towerPowerWarpEffect)))
                {
                    Undo.RecordObject(DesignData, "Edit Texture Scale Override");
                    node.towerTextureScaleOverride = texOn;
                    node.towerTextureScale         = texScale;
                    MarkDirty();
                    ApplyTextureScaleOverrideLive(WallTowerName(wall, index), texOn, texScale);
                }
                bool warp       = node.towerPowerWarpEffect;
                var  warpPreset = node.towerPowerWarpPreset;
                if (DrawPowerWarpTick(WallTowerName(wall, index), ref warp, ref warpPreset))
                {
                    bool tickChanged = warp != node.towerPowerWarpEffect;
                    Undo.RecordObject(DesignData, "Edit Power Warp Effect");
                    node.towerPowerWarpEffect = warp;
                    node.towerPowerWarpPreset = warpPreset;
                    MarkDirty();
                    ApplyPowerWarpLive(WallTowerName(wall, index), warp, warpPreset);
                    // Ticked lollipops wear the Power Warp Lollipops stone, baked: a rebuild.
                    if (tickChanged) RebuildAfterTowerEdit(wall, () => RebuildWall(wall));
                }
                towerScale = DrawLollipopScaleField(node.towerScale);
            }
            perch = DrawPerchBlock(node.towerPerch);
            EditorGUI.indentLevel--;
        }

        bool hasArchway = EditorGUILayout.Toggle(
            new GUIContent("Archway", "Cut an archway through the wall, centred on this node."),
            node.hasArchway);
        float archWidth = node.archWidth, archHeight = node.archHeight;
        if (hasArchway)
        {
            EditorGUI.indentLevel++;
            archWidth = EditorGUILayout.FloatField(
                new GUIContent("Width", "How wide the archway is, measured along the wall."), node.archWidth);
            archHeight = EditorGUILayout.FloatField(
                new GUIContent("Height", $"How high the top of the archway's round is, above {WallOpeningsFrom}. " +
                                         "The opening runs down to the wall's base."),
                node.archHeight);
            EditorGUI.indentLevel--;
        }

        bool hasPorthole = EditorGUILayout.Toggle(
            new GUIContent("Porthole", "Bore a round hole straight across the wall, centred on this node."),
            node.hasPorthole);
        float portholeRadius = node.portholeRadius, portholeHeight = node.portholeHeight;
        if (hasPorthole)
        {
            EditorGUI.indentLevel++;
            portholeRadius = EditorGUILayout.FloatField(
                new GUIContent("Radius", "The porthole's radius."), node.portholeRadius);
            portholeHeight = EditorGUILayout.FloatField(
                new GUIContent("Height", $"How high the porthole's centre is, above {WallOpeningsFrom}. " +
                                         "Reaching past the base or the top opens the wall there."),
                node.portholeHeight);

            // Its own change check: the tick builds or takes away the beam (a rebuild); the preset
            // alone goes straight to the built one.
            bool rays       = node.portholeLightRays;
            var  raysPreset = node.portholeLightRaysPreset;
            if (DrawPortholeLightRaysTick(WallPortholeRayKey(wall, index), ref rays, ref raysPreset))
            {
                bool tickChanged = rays != node.portholeLightRays;
                Undo.RecordObject(DesignData, "Edit Porthole Light Rays");
                node.portholeLightRays       = rays;
                node.portholeLightRaysPreset = raysPreset;
                MarkDirty();
                if (tickChanged) RebuildAfterTowerEdit(wall, () => RebuildWall(wall));
                else             ApplyPortholeLightRaysLive(WallPortholeRayKey(wall, index), raysPreset);
            }
            EditorGUI.indentLevel--;
        }

        DrawWallCarvingRows(wall, index);

        bool hasFace = EditorGUILayout.Toggle(
            new GUIContent("Face", "Set a giant NomKabar face (FaceNomKabarMesh1) on one face of the wall " +
                                   "here, its flat back against the wall."),
            node.hasFace);
        var   faceSide = node.faceSide;
        float faceHeight = node.faceHeight, faceOffsetAlong = node.faceOffsetAlong, faceScale = node.faceScale;
        if (hasFace)
        {
            EditorGUI.indentLevel++;
            faceSide = (LevelSelectDesignerData.WallCarvingSide)EditorGUILayout.EnumPopup(
                new GUIContent("Side", "Which face of the wall the face is on: Left or Right looking along the " +
                                       "wall from its first node."),
                node.faceSide);
            faceHeight = EditorGUILayout.FloatField(
                new GUIContent("Height", $"How high the face's middle is, above {WallOpeningsFrom}."),
                node.faceHeight);
            faceOffsetAlong = EditorGUILayout.FloatField(
                new GUIContent("Offset Along", "How far along the wall the face's middle sits from this node — either way."),
                node.faceOffsetAlong);
            faceScale = EditorGUILayout.FloatField(
                new GUIContent("Scale", "How big the face is: 1 = its size in Blender (about 9 wide, 11 tall, 4 deep)."),
                node.faceScale);
            bool  faceTexOn    = node.faceTextureScaleOverride;
            float faceTexScale = node.faceTextureScale;
            if (DrawTextureScaleOverrideField(ref faceTexOn, ref faceTexScale, StoneDesignation.Walls))
            {
                Undo.RecordObject(DesignData, "Edit Texture Scale Override");
                node.faceTextureScaleOverride = faceTexOn;
                node.faceTextureScale         = faceTexScale;
                MarkDirty();
                ApplyTextureScaleOverrideLive(WallFaceName(wall, index), faceTexOn, faceTexScale);
            }
            EditorGUI.indentLevel--;
        }

        // Not offered on a node with a column, a tower or a porthole — its settings are kept, and
        // the hole comes back once they're gone.
        bool destruction = node.destruction;
        float holeOffset = node.holeOffset, holeWidth = node.holeWidth, holeHeight = node.holeHeight;
        int   holeEdgeComplexity = node.holeEdgeComplexity;
        float holeEdgeDepth = node.holeEdgeDepth, holeEdgeUnevenness = node.holeEdgeUnevenness,
              holeEdgeRoundness = node.holeEdgeRoundness, holeCornerCurve = node.holeCornerCurve;
        bool  holeGrid = node.holeGrid;
        float holeGridSpacing = node.holeGridSpacing, holeGridThickness = node.holeGridThickness,
              holeGridReach = node.holeGridReach, holeGridReachUnevenness = node.holeGridReachUnevenness;
        if (!hasColumn && !hasTower && !hasPorthole)
        {
            destruction = EditorGUILayout.Toggle(
                new GUIContent("Destruction", "Breaks a hole down into the wall from its top here, through the lip too."),
                node.destruction);
            if (destruction)
            {
                EditorGUI.indentLevel++;
                holeOffset = EditorGUILayout.FloatField(
                    new GUIContent("Hole Offset", "How far along the wall the hole's middle sits from this node — either way."),
                    node.holeOffset);
                holeWidth = EditorGUILayout.FloatField(
                    new GUIContent("Hole Width", "How wide the hole is across its top, measured along the wall, " +
                                                 "before the edge's rounded shapes."),
                    node.holeWidth);
                holeHeight = EditorGUILayout.FloatField(
                    new GUIContent("Hole Height", "How far the hole reaches down from the wall's very top — the lip's " +
                                                  "top, when the wall has a lip — before the edge's rounded shapes."),
                    node.holeHeight);
                holeEdgeComplexity = EditorGUILayout.IntSlider(
                    new GUIContent("Hole Edge Complexity", "How many spikes of wall run evenly along the hole's whole " +
                                                           "edge, curved corners included, each pointing out from " +
                                                           "the edge into the hole. 0 = a plain round hole."),
                    node.holeEdgeComplexity, 0, 16);
                holeEdgeDepth = EditorGUILayout.Slider(
                    new GUIContent("Hole Edge Depth", "How far the spikes reach into the hole: at 1 each is as " +
                                                      "long as it is wide."),
                    node.holeEdgeDepth, 0f, 1f);
                holeEdgeUnevenness = EditorGUILayout.Slider(
                    new GUIContent("Hole Edge Unevenness", "How much the spikes differ from each other in length, " +
                                                           "width, spacing and where their tips sit. 0 = all alike."),
                    node.holeEdgeUnevenness, 0f, 1f);
                holeEdgeRoundness = EditorGUILayout.Slider(
                    new GUIContent("Hole Edge Roundness", "How smooth the spikes are: 0 = sharp points with sharp " +
                                                          "dips between, 1 = smooth waves."),
                    node.holeEdgeRoundness, 0f, 1f);
                holeCornerCurve = EditorGUILayout.Slider(
                    new GUIContent("Hole Corner Curve", "How far each top corner of the hole curves away: out along " +
                                                        "the wall's top by up to Hole Width, down the hole's side by " +
                                                        "up to Hole Height. 0 = sharp corners."),
                    node.holeCornerCurve, 0f, 1f);
                holeGrid = EditorGUILayout.Toggle(
                    new GUIContent("Hole Grid", "A grid of square bars inside the wall, left showing where the " +
                                                "hole broke it: each bar comes out of the hole's edge and reaches " +
                                                "into the hole."),
                    node.holeGrid);
                if (holeGrid)
                {
                    EditorGUI.indentLevel++;
                    holeGridSpacing = EditorGUILayout.FloatField(
                        new GUIContent("Grid Spacing", "How far apart the grid's bars are, along the wall and up it."),
                        node.holeGridSpacing);
                    holeGridThickness = EditorGUILayout.FloatField(
                        new GUIContent("Grid Thickness", "How thick each of the grid's square bars is."),
                        node.holeGridThickness);
                    holeGridReach = EditorGUILayout.FloatField(
                        new GUIContent("Grid Reach", "How far the grid's bars reach out of the hole's edge into the " +
                                                     "hole. Big enough, they meet across it and the grid fills the hole."),
                        node.holeGridReach);
                    holeGridReachUnevenness = EditorGUILayout.Slider(
                        new GUIContent("Grid Reach Unevenness", "How much the bars' reach differs from bar to bar. " +
                                                                "0 = all reach the same."),
                        node.holeGridReachUnevenness, 0f, 1f);
                    EditorGUI.indentLevel--;
                }
                EditorGUI.indentLevel--;
            }
        }

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(DesignData, "Edit Wall Node");
            // Switching the override on starts it from the height the node already had.
            if (nodeOverride && !node.overrideHeight) nodeHeight = wall.height;
            node.overrideHeight = nodeOverride;
            if (nodeOverride) node.height = Mathf.Max(0f, nodeHeight);
            node.hasColumn    = hasColumn;
            node.columnRadius = Mathf.Max(0.001f, columnRadius);
            node.columnHeight = Mathf.Max(0f, columnHeight);
            node.hasTower   = hasTower;
            node.towerKind  = towerKind;
            node.tower      = tower;
            node.turret     = turret;
            node.towerScale = towerScale;
            node.towerPerch = perch;
            node.hasArchway = hasArchway;
            node.archWidth  = Mathf.Max(0f, archWidth);
            // Below 0 is below the baseline — still on the wall, so not clamped.
            node.archHeight = archHeight;
            node.hasPorthole    = hasPorthole;
            node.portholeRadius = Mathf.Max(0f, portholeRadius);
            node.portholeHeight = portholeHeight;
            node.hasFace         = hasFace;
            node.faceSide        = faceSide;
            node.faceHeight      = faceHeight;   // below 0 is below the baseline, like a porthole's
            node.faceOffsetAlong = faceOffsetAlong;
            node.faceScale       = Mathf.Max(0.001f, faceScale);
            node.destruction        = destruction;
            node.holeOffset         = holeOffset;
            node.holeWidth          = Mathf.Max(0f, holeWidth);
            node.holeHeight         = Mathf.Max(0f, holeHeight);
            node.holeEdgeComplexity = holeEdgeComplexity;
            node.holeEdgeDepth      = holeEdgeDepth;
            node.holeEdgeUnevenness = holeEdgeUnevenness;
            node.holeEdgeRoundness  = holeEdgeRoundness;
            node.holeCornerCurve      = holeCornerCurve;
            // Ticking Hole Grid with its numbers still the defaults (made for the default hole)
            // starts them sized to this hole, in the same proportion to its width.
            var fresh = new LevelSelectDesignerData.WallNode();
            if (holeGrid && !node.holeGrid &&
                holeGridSpacing == fresh.holeGridSpacing && holeGridThickness == fresh.holeGridThickness &&
                holeGridReach == fresh.holeGridReach && fresh.holeWidth > 0f)
            {
                float scale = node.holeWidth / fresh.holeWidth;
                holeGridSpacing   *= scale;
                holeGridThickness *= scale;
                holeGridReach     *= scale;
            }
            node.holeGrid                = holeGrid;
            node.holeGridSpacing         = Mathf.Max(0.001f, holeGridSpacing);
            node.holeGridThickness       = Mathf.Max(0.0005f, holeGridThickness);
            node.holeGridReach           = Mathf.Max(0f, holeGridReach);
            node.holeGridReachUnevenness = holeGridReachUnevenness;
            MarkDirty();
            RebuildAfterTowerEdit(wall, () => RebuildWall(wall));
        }

        DrawWallNodeExtraRows(wall, index);
    }

    // ─────────────────────────────────────────────
    // NODE COPY / PASTE
    // ─────────────────────────────────────────────

    // A wall node carries everything in its box: height, column, tower, archway, porthole and
    // Destruction. It doesn't carry where the node is, and keeps its own Curved / Gap to the next
    // node. Paste makes the node match the copied one. The copy is taken when Copy is pressed, so
    // editing the first node afterwards changes nothing. Shared by every designer — copy a node in
    // one, paste it in another.

    protected static LevelSelectDesignerData.WallNode s_wallNodeCopy;
    protected static string                           s_wallNodeCopyLabel;

    /// <summary>Copy and Paste for a wall node's open box.</summary>
    protected void DrawWallNodeCopyButtons(LevelSelectDesignerData.DesignerWall wall, int index, PanelRow row = null)
    {
        row?.Fit(42 + 44);   // Copy and Paste stay together
        if (GUILayout.Button(new GUIContent("Copy", "Copy this node's height, column, tower, archway and " +
                                                    "porthole to paste onto another wall node."),
                             EditorStyles.miniButtonLeft, GUILayout.Width(42)))
        {
            s_wallNodeCopy      = CopyOf(wall.nodes[index]);
            s_wallNodeCopyLabel = $"Node {index + 1} of {WallLabel(wall)}";
            _consoleStatusMsg   = $"Copied {s_wallNodeCopyLabel}.";
        }

        using (new EditorGUI.DisabledScope(s_wallNodeCopy == null))
            if (GUILayout.Button(new GUIContent("Paste", s_wallNodeCopy == null
                                                    ? "Copy a wall node first."
                                                    : $"Make this node match {s_wallNodeCopyLabel} — its place " +
                                                      "and its Curved / Gap stay as they are."),
                                 EditorStyles.miniButtonRight, GUILayout.Width(44)))
                _pendingWallNodePaste = (wall.wallId, index);

        var node = wall.nodes[index];
        DrawNodeReferenceButton($"Node {index + 1} of {WallLabel(wall)}", node.nodeId,
                                $"x {node.positionXZ.x:0.##}, z {node.positionXZ.y:0.##}", row);
        DrawNodePingButton(WallNodeWorld(wall, index), row);
    }

    // Set by Paste on a wall node's box, carried out once the node list has finished drawing.
    private (string wallId, int index)? _pendingWallNodePaste;

    protected void ApplyPendingWallNodePaste()
    {
        if (_pendingWallNodePaste == null) return;
        var (wallId, index) = _pendingWallNodePaste.Value;
        _pendingWallNodePaste = null;

        var wall = WallById(wallId);
        if (wall != null) PasteWallNode(wall, index);
    }

    protected string WallLabel(LevelSelectDesignerData.DesignerWall wall)
        => $"wall {DesignerWalls.IndexOf(wall) + 1}";

    protected void PasteWallNode(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        if (s_wallNodeCopy == null || index < 0 || index >= wall.nodes.Count) return;

        Undo.RecordObject(DesignData, "Paste Wall Node");
        var old  = wall.nodes[index];
        var node = CopyOf(s_wallNodeCopy);
        node.positionXZ   = old.positionXZ;
        node.curvedToNext = old.curvedToNext;
        node.gapToNext    = old.gapToNext;
        node.nodeId       = old.nodeId;   // still the same node, so its seam spots stay on it
        NotStartPerch(node.towerPerch);
        wall.nodes[index] = node;

        MarkDirty();
        RebuildWall(wall);
        _consoleStatusMsg = $"Pasted {s_wallNodeCopyLabel}.";
        GUI.FocusControl(null);
        Repaint();
    }

    // ─────────────────────────────────────────────
    // PRESET EDITS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A preset was just edited in the preset editor: every wall using it — as its wall preset, or
    /// a tower preset on one of its nodes — takes its settings again, and is put on
    /// <paramref name="rebuilds"/>. Call inside an Undo record of the data.
    /// </summary>
    protected void TakeWallPresets(ScriptableObject preset, Dictionary<object, Action> rebuilds)
    {
        var walls = DesignerWalls;
        if (walls == null || preset == null) return;

        foreach (var wall in walls)
        {
            if (wall?.nodes == null) continue;
            var w = wall;
            bool changed = false;
            if (preset is WallPreset wp && w.wallPreset == wp) { wp.Build().ApplyTo(w); changed = true; }
            foreach (var node in w.nodes)
            {
                if (node == null) continue;
                if (preset is LollipopTowerPreset wl && node.towerPreset  == wl) { node.tower  = wl.Build(); changed = true; }
                if (preset is TurretTowerPreset   wt && node.turretPreset == wt) { node.turret = wt.Build(); changed = true; }
                if (HoldsInner(node.tower, preset)) changed = true;
            }
            if (changed) rebuilds[w] = () => RebuildWall(w);
        }
    }

    // ─────────────────────────────────────────────
    // GENERATION
    // ─────────────────────────────────────────────

    /// <summary>Builds every wall under <paramref name="wallsParent"/> — a full GENERATE.</summary>
    protected void GenerateWalls(GameObject wallsParent)
    {
        var walls = DesignerWalls;
        if (walls == null) return;

        foreach (var wall in walls)
        {
            if (wall == null || string.IsNullOrEmpty(wall.wallId) || wall.nodes.Count < 2) continue;

            var existing = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(WallMeshName(wall));
                Undo.RegisterCreatedObjectUndo(go, "Generate Wall");
                go.transform.SetParent(wallsParent.transform, false);
                go.AddComponent<WallMesh>();
            }

            BuildWall(wall, go);
        }
    }

    /// <summary>
    /// Rebuilds one wall in the scene. A wall not generated yet is built now, once the walls'
    /// parent is there — so a wall drawn after the last Generate still shows up as it is drawn.
    /// </summary>
    protected void RebuildWall(LevelSelectDesignerData.DesignerWall wall)
    {
        if (!CanBuildWallsLive) return;
        if (HeldByGenerateLock("RebuildWall", wall?.wallId)) return;
        if (wall == null || wall.nodes.Count < 2) return;

        var record = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
        if (record != null)
        {
            BuildWall(wall, record.gameObject);
        }
        else
        {
            var parent = FindWallsParent();
            if (parent == null) return;
            var go = new GameObject(WallMeshName(wall));
            Undo.RegisterCreatedObjectUndo(go, "Generate Wall");
            go.transform.SetParent(parent.transform, false);
            go.AddComponent<WallMesh>();
            BuildWall(wall, go);
        }
        AssetDatabase.SaveAssets();
    }

    protected void BuildWall(LevelSelectDesignerData.DesignerWall wall, GameObject go)
    {
        string name = WallMeshName(wall);

        // Built in world x and z, with y measured from the rim top, so the stone shading places
        // its waterline off the same rim the rivers use.
        Undo.RecordObject(go.transform, "Place Wall");
        go.name                 = name;
        go.transform.position   = new Vector3(0f, WallRimTopY, 0f);
        go.transform.rotation   = Quaternion.identity;
        go.transform.localScale = Vector3.one;

        wall.SyncSpotNodes();   // a node added or deleted just now moves the spots after it
        var nodes  = WallNodes(wall);
        var seams  = new WallMesh.SeamReport();
        var meshes = WallMesh.BuildChunks(nodes, wall.closed, wall.thickness, -WallBaseDepth, StoneShadingForBuild,
                                          wall.removedSeams, seams, wall.faceGroups, WallLipFor(wall));
        KeepWallSeams(wall, seams);

        // The wall's own mesh from when it was built as one piece — the chunks carry it now.
        var oneCollider = go.GetComponent<MeshCollider>();
        if (oneCollider != null) Undo.DestroyObjectImmediate(oneCollider);
        var oneRenderer = go.GetComponent<MeshRenderer>();
        if (oneRenderer != null) Undo.DestroyObjectImmediate(oneRenderer);
        var oneFilter = go.GetComponent<MeshFilter>();
        if (oneFilter != null) Undo.DestroyObjectImmediate(oneFilter);

        // One child per chunk, cleared and built afresh each time; the mesh assets are reused by name.
        var old = go.transform.Find(WallChunksChild);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var container = new GameObject(WallChunksChild);
        Undo.RegisterCreatedObjectUndo(container, "Generate Wall");
        container.transform.SetParent(go.transform, false);

        for (int k = 0; k < meshes.Count; k++)
        {
            string chunkName = WallChunkName(name, k);
            var    mesh      = SaveGeneratedMesh(chunkName, meshes[k], wall.wallPreset);
            if (mesh == null) continue;

            var chunk = NewMeshChild(container, chunkName, mesh);

            // Collides as exactly the shape it is drawn.
            chunk.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        // Chunks left over from a wall that had more of them last time.
        for (int k = meshes.Count; ; k++)
        {
            string stale = GeneratedMeshPath(WallChunkName(name, k));
            if (AssetDatabase.LoadAssetAtPath<Mesh>(stale) == null) break;
            AssetDatabase.DeleteAsset(stale);
        }

        var record = go.GetComponent<WallMesh>();
        record.wallId        = wall.wallId;
        record.meshAssetName = name;
        EditorUtility.SetDirty(record);

        // The chunks are new, so their carvings are handed out again.
        ApplyWallCarvings(wall, go, undo: false);

        RefreshWallTowers(wall, go, nodes);
        RefreshWallFaces(wall, go, nodes);
        RefreshWallExtras(wall, go, nodes);

        // The chunks collide already; its towers are given camera-only colliders when ticked.
        ApplyOcclusion(go, wall.occlusion, wall.occlusionStyle);

        // After the occlusion colliders, so a beam never gets one.
        RefreshWallPortholeLightRays(wall, go, nodes);
    }

    // What a wall porthole's built beam is found by.
    protected static string WallPortholeRayKey(LevelSelectDesignerData.DesignerWall wall, int index)
        => $"WallPorthole|{wall?.wallId}|{index}";

    /// <summary>
    /// A beam at every porthole node whose Porthole Light Rays is ticked, standing at the middle
    /// of the hole on the wall's centre line — cleared and built afresh with the wall.
    /// </summary>
    protected void RefreshWallPortholeLightRays(LevelSelectDesignerData.DesignerWall wall, GameObject go,
                                                List<WallMesh.Node> nodes)
    {
        ClearPortholeLightRays(go);
        if (wall == null || go == null || nodes == null) return;

        // The wall's base, in its own frame (y up from the rim top) — what the builder measures a
        // porthole's centre up from.
        float bottomY = -WallBaseDepth;
        for (int i = 0; i < wall.nodes.Count && i < nodes.Count; i++)
        {
            var node = wall.nodes[i];
            if (!node.hasPorthole || !node.portholeLightRays || node.portholeRadius <= 1e-4f) continue;
            if (!WallMesh.PlaceAlong(nodes, wall.closed, i, 0f, out Vector3 point, out _)) continue;

            var centre = new Vector3(point.x, bottomY + nodes[i].portholeHeight, point.z);
            PlacePortholeLightRay(go, $"LightRays_{i + 1}", WallPortholeRayKey(wall, i), centre,
                                  node.portholeRadius, node.portholeLightRaysPreset);
        }
    }

    /// <summary>
    /// Stands a tower on the wall's top at every node that carries one, under a "Towers" child of
    /// the wall — cleared and built afresh each time the wall is.
    /// </summary>
    protected void RefreshWallTowers(LevelSelectDesignerData.DesignerWall wall, GameObject go,
                                     List<WallMesh.Node> nodes)
    {
        var old = go.transform.Find(WallTowersChild);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        bool Builds(LevelSelectDesignerData.WallNode n) =>
            n.hasTower && (n.towerKind == LevelSelectDesignerData.TowerKind.Turret ? n.turret != null : n.tower != null);

        if (!wall.nodes.Exists(Builds)) return;

        var container = new GameObject(WallTowersChild);
        Undo.RegisterCreatedObjectUndo(container, "Generate Wall Towers");
        container.transform.SetParent(go.transform, false);

        for (int i = 0; i < wall.nodes.Count; i++)
        {
            var node = wall.nodes[i];
            if (!Builds(node)) continue;

            string towerName = WallTowerName(wall, i);

            if (node.towerKind == LevelSelectDesignerData.TowerKind.Turret)
            {
                var turret = node.turret.Scaled(node.towerScale);
                var built  = PlaceTurret(container.transform, towerName, turret, StoneMaterial,
                                         preset: node.turretPreset);
                if (built == null) continue;

                built.transform.localPosition = nodes[i].StandOn;
                built.transform.localRotation = Quaternion.identity;
                built.transform.localScale    = Vector3.one;

                ApplyPerch(built, node.towerPerch, Vector3.up * turret.TopY);
                MarkLollipopHoles(built, null, 0f);
                continue;
            }

            var    placed    = node.tower.Scaled(node.towerScale);
            var    mesh      = SaveGeneratedMesh(towerName, placed.Build(LollipopShadingForBuild(node.towerPowerWarpEffect)),
                                                 LollipopPresets(node.towerPreset, placed));
            if (mesh == null) continue;

            // The wall sits unrotated at the rim top, so the node's top is already local — the
            // column's top, where the node has one.
            var tower = NewMeshChild(container, towerName, mesh);
            tower.transform.localPosition = nodes[i].StandOn;
            tower.transform.localRotation = Quaternion.identity;
            tower.transform.localScale    = Vector3.one;

            // Her feet go on the top of the orb.
            ApplyPerch(tower, node.towerPerch, Vector3.up * placed.TopY);
            MarkLollipopHoles(tower, node.towerPreset, node.towerScale);
            MarkTextureScaleOverride(tower, towerName, node.towerTextureScaleOverride, node.towerTextureScale,
                                     LollipopDesignation(node.towerPowerWarpEffect));
            MarkPowerWarp(tower, towerName, node.towerPowerWarpEffect, node.towerPowerWarpPreset, placed);
            MarkPipeSockets(tower, towerName, placed);
        }
    }

    /// <summary>The Regenerate panel's Towers entry for one wall: its towers built again on their own.</summary>
    protected const string WallTowersKind = "RebuildWallTowers";

    /// <summary>Whether any of the wall's nodes carries a tower.</summary>
    protected static bool WallHasTowers(LevelSelectDesignerData.DesignerWall wall)
        => wall != null && wall.nodes.Exists(n => n.hasTower);

    /// <summary>
    /// Builds one wall's towers again, leaving the wall itself as it is. A wall not generated yet
    /// is built whole.
    /// </summary>
    protected void RebuildWallTowers(LevelSelectDesignerData.DesignerWall wall)
    {
        if (!CanBuildWallsLive) return;
        if (wall == null || wall.nodes.Count < 2) return;

        var record = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
        if (record == null) { RebuildWall(wall); return; }

        wall.SyncSpotNodes();
        RefreshWallTowers(wall, record.gameObject, WallNodes(wall));

        // The new towers take the wall's camera-only colliders, as on a full build.
        ApplyOcclusion(record.gameObject, wall.occlusion, wall.occlusionStyle);
        AssetDatabase.SaveAssets();
    }

    /// <summary>The name of the tower standing on a wall's node <paramref name="index"/>, as it is built.</summary>
    protected static string WallTowerName(LevelSelectDesignerData.DesignerWall wall, int index)
        => $"{WallMeshName(wall)}_Tower{index + 1}";

    // Named off the wall's id, which survives every regenerate — so the mesh asset is reused.
    protected static string WallMeshName(LevelSelectDesignerData.DesignerWall wall)
        => $"Wall_{SanitiseAssetName(wall.wallId)}";

    protected static string WallChunkName(string wallName, int chunk) => $"{wallName}_Chunk{chunk + 1}";

    // ─────────────────────────────────────────────
    // FACES — FaceNomKabarMesh1 set on a wall's side at a node
    // ─────────────────────────────────────────────

    protected const string WallFacesChild = "Faces";

    /// <summary>The face model, exported from Assets/Setpieces/FaceNomKabarMesh1.blend by Tools/Blender/export_wall_face.py.</summary>
    internal const string WallFaceModelPath = "Assets/Setpieces/FaceNomKabarMesh1_WallFace.json";

    static WallMesh.FaceShape s_wallFaceShape;
    static Hash128            s_wallFaceShapeHash;

    /// <summary>The face model, read again whenever its file is reimported. Null when it is missing.</summary>
    protected static WallMesh.FaceShape WallFaceShape()
    {
        var hash = AssetDatabase.GetAssetDependencyHash(WallFaceModelPath);
        if (s_wallFaceShape != null && hash == s_wallFaceShapeHash) return s_wallFaceShape;

        var file = AssetDatabase.LoadAssetAtPath<TextAsset>(WallFaceModelPath);
        s_wallFaceShape     = file != null ? WallMesh.FaceShape.FromJson(file.text) : null;
        s_wallFaceShapeHash = hash;
        return s_wallFaceShape;
    }

    /// <summary>
    /// Every face on the wall, in the wall's own frame (y up from the rim top): the middle of its
    /// back on the wall's side, which way it looks, and its scale.
    /// </summary>
    protected List<(int node, Vector3 centre, Vector3 facing, float scale)> WallFacePlacements(
        LevelSelectDesignerData.DesignerWall wall, List<WallMesh.Node> nodes = null)
    {
        var list = new List<(int, Vector3, Vector3, float)>();
        if (wall?.nodes == null || wall.nodes.Count < 2) return list;

        for (int i = 0; i < wall.nodes.Count; i++)
        {
            var n = wall.nodes[i];
            if (n == null || !n.hasFace) continue;

            nodes ??= WallNodes(wall);
            if (!WallMesh.PlaceAlong(nodes, wall.closed, i, n.faceOffsetAlong, out Vector3 at, out Vector3 along))
                continue;

            // Left looking along the line, the wall's other side to the right — as a carving's.
            Vector3 left   = Vector3.Cross(along, Vector3.up).normalized;
            Vector3 facing = n.faceSide == LevelSelectDesignerData.WallCarvingSide.Left ? left : -left;
            Vector3 centre = new Vector3(at.x, n.faceHeight, at.z) + facing * (wall.thickness * 0.5f);

            list.Add((i, centre, facing, Mathf.Max(0.001f, n.faceScale)));
        }
        return list;
    }

    /// <summary>
    /// Sets a face on the wall's side at every node that has one, under a "Faces" child of the
    /// wall — cleared and built afresh each time the wall is. Each collides as it is drawn.
    /// </summary>
    protected void RefreshWallFaces(LevelSelectDesignerData.DesignerWall wall, GameObject go,
                                    List<WallMesh.Node> nodes)
    {
        var old = go.transform.Find(WallFacesChild);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var placements = WallFacePlacements(wall, nodes);
        if (placements.Count == 0) return;

        var shape = WallFaceShape();
        if (shape == null)
        {
            _consoleStatusMsg = $"{WallLabel(wall)}: no face model at {WallFaceModelPath} — faces left off.";
            return;
        }

        var container = new GameObject(WallFacesChild);
        Undo.RegisterCreatedObjectUndo(container, "Generate Wall Faces");
        container.transform.SetParent(go.transform, false);

        foreach (var (node, centre, facing, scale) in placements)
        {
            string faceName = WallFaceName(wall, node);
            var    mesh     = SaveGeneratedMesh(faceName, WallMesh.BuildFace(shape, centre, facing, scale, StoneShadingForBuild));
            if (mesh == null) continue;

            // Built in the wall's own frame, so it stands at the wall's origin.
            var face = NewMeshChild(container, faceName, mesh);
            face.AddComponent<MeshCollider>().sharedMesh = mesh;

            var n = wall.nodes[node];
            MarkTextureScaleOverride(face, faceName, n.faceTextureScaleOverride, n.faceTextureScale,
                                     StoneDesignation.Walls);

            var map = face.AddComponent<WallFaceNormalMap>();
            map.normalMap = AssetDatabase.LoadAssetAtPath<Texture2D>(WallFaceNormalMapPath);
            map.Apply();
        }
    }

    /// <summary>The face's normal map, baked beside the model by the same export script.</summary>
    internal const string WallFaceNormalMapPath = "Assets/Setpieces/FaceNomKabarMesh1_WallFaceNormal.png";

    /// <summary>The face set on a wall's node <paramref name="index"/>, as it is built.</summary>
    protected static string WallFaceName(LevelSelectDesignerData.DesignerWall wall, int index)
        => $"{WallMeshName(wall)}_Face{index + 1}";

    /// <summary>Each face as a short bar just off the side it is on, as wide as it is.</summary>
    protected void DrawWallFaceMarks(LevelSelectDesignerData.DesignerWall wall)
    {
        var placements = WallFacePlacements(wall);
        if (placements.Count == 0) return;

        var   shape = WallFaceShape();
        float width = shape != null ? shape.width : 9f;
        float depth = shape != null ? shape.depth : 4f;
        foreach (var (_, centre, facing, scale) in placements)
        {
            Vector3 right = Vector3.Cross(Vector3.up, -facing).normalized * (width * scale * 0.5f);
            Vector3 front = centre + facing * (depth * scale * 0.5f);
            Handles.color = Faded(LevelSelectDesignerSettings.WallOutlineColour);
            DrawSolidLine(4f, (Vector3)WorldToCanvas(front - right), (Vector3)WorldToCanvas(front + right));
        }
    }
}

#endif
