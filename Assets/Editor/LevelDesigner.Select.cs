using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Select and River Select — the designers' shared Select tool
/// (DesignerCore/SelectCoreModule.cs), with what Level Select gives it to pick, top-most
/// first: shot cameras, freestanding structures, perch markers, spikes, NomKabar trees, blob
/// structures, structure spheres, river nodes, wall nodes, pipe nodes, obstacles, whole walls,
/// whole pipes, rivers. River Select picks only whole rivers. A whole pipe, picked by its line
/// between nodes, drags with everything picked (Pipe Select did that before it was retired).
///
/// A river node picked alone drags as it always has: lead-ins and in-between nodes stay where
/// their owner puts them, an arena's other doors stay on its ring, and Alt+drag slides it along
/// its river. Dragged with others, each moves by the one offset (the locked ones stay put).
/// </summary>
public partial class LevelDesigner
{
    // The Select tools under the Select button, in its menu's order.
    private static readonly DesignerMode[] SelectModes =
        { DesignerMode.Select, DesignerMode.RiverSelect };

    // What each kind of pick is called — "Node|<id>" in the picked group, "Move Nodes" in Undo.
    private const string NodeKindName       = "Node";
    private const string PathKindName       = "Path";
    private const string RiverKindName      = "River";
    private const string ObstacleKindName   = "Obstacle";
    private const string ShotCameraKindName = "Shot Camera";
    private const string StructureKindName  = "Structure";
    private const string PerchKindName      = "Perch Marker";
    private const string SpikeKindName      = "Spike";
    private const string TreeKindName       = "NomKabar Tree";
    private const string BlobKindName       = "Blob Structure";
    private const string SphereKindName     = "Structure Sphere";
    private const string IslandKindName     = "Island";

    private List<SelectVariant> _selectVariants;

    protected override IReadOnlyList<SelectVariant> SelectVariants => _selectVariants ??= BuildSelectVariants();

    protected override int  ActiveSelectVariant          => Array.IndexOf(SelectModes, _mode);
    protected override void UseSelectVariant(int index)  => SetMode(SelectModes[index]);

    /// <summary>A click on empty map: nothing on the river, wall or pipe, and no freestanding piece, stays shown.</summary>
    protected override void LetGoOfSelection()
    {
        SelectUndoDbgNote("LetGoOfSelection");   // [SelectUndoDbg] temporary
        LetGoOfFreestanding();
        _selectedShopNodeId = null;
        _selectedPathId     = null;
        _selectedNodeId     = null;
        _selectedObstacleId = null;
        _selectedPoolNodeId = null;
        ClearWallAndPipeSelection();
    }

    // ─────────────────────────────────────────────
    // THE MAP
    // ─────────────────────────────────────────────

    private void HandleSelectMode(Event e)
    {
        // Pick on Map, for a shot camera's clamp, takes the click before anything is picked.
        if (HandleShotCameraInput(e)) return;
        // An Island Preset open in the Preset Editor: its handles on the map come first (LakeIslands.cs).
        if (HandleIslandPresetHandles(e)) return;
        HandleSelectTool(e);
    }

    private void HandleRiverSelectMode(Event e)
    {
        // Right-click a node: Paste River Here is on the node menu (NodeMenu.cs).
        if (HandleRiverCopyCommands(e)) return;
        HandleSelectTool(e);
    }

    // ─────────────────────────────────────────────
    // THE NODE GROUP — for the Join and Merge Rivers boxes
    // ─────────────────────────────────────────────

    // The picked river nodes, in the order picked.
    private List<string> _multiNodeIds => PickedIds(NodeKindName);

    /// The node group counts while the node the left panel shows is one of several picked.
    private bool NodeGroupActive
        => _mode == DesignerMode.Select && _selectedNodeId != null &&
           IsPicked(NodeKindName, _selectedNodeId) && _multiNodeIds.Count > 1;

    private bool IsNodeMultiSelected(string nodeId)
        => _mode == DesignerMode.Select && IsPicked(NodeKindName, nodeId) && PickedSeveral;

    // ─────────────────────────────────────────────
    // WHAT CAN BE PICKED
    // ─────────────────────────────────────────────

    private List<SelectVariant> BuildSelectVariants()
    {
        Action others = LetGoOfAllButWallsAndPipes;

        var select = new SelectVariant
        {
            Label = "Select",
            Hint  = SelectHintText,
            Kinds = new[]
            {
                ShotCameraSelectKind(),
                StructureSelectKind(),
                PerchSelectKind(),
                LightingZoneSelectKind(),
                PieceSelectKind(SpikeKindName, () => _data.spikes, s => s.spikeId,
                                s => s.positionXZ, (s, p) => s.positionXZ = p,
                                SpikesAtCanvas,
                                () => _selectedSpikeId, id => ShowFreestanding(() => _selectedSpikeId = id),
                                s => PlaceSpikeObject(s), DeleteSelectedSpike, DuplicateSelectedSpike,
                                RebuildSpike),
                PieceSelectKind(TreeKindName, () => _data.nomKabarTrees, t => t.treeId,
                                t => t.positionXZ, (t, p) => t.positionXZ = p,
                                NomKabarTreesAtCanvas,
                                () => _selectedNomKabarTreeId, id => ShowFreestanding(() => _selectedNomKabarTreeId = id),
                                RebuildNomKabarTree, DeleteSelectedNomKabarTree, DuplicateSelectedNomKabarTree),
                PieceSelectKind(BlobKindName, () => _data.blobStructures, b => b.blobId,
                                b => b.positionXZ, (b, p) => b.positionXZ = p,
                                BlobStructuresAtCanvas,
                                () => _selectedBlobStructureId, id => ShowFreestanding(() => _selectedBlobStructureId = id),
                                RebuildBlobStructure, DeleteSelectedBlobStructure, DuplicateSelectedBlobStructure),
                PieceSelectKind(SphereKindName, () => _data.structureSpheres, s => s.sphereId,
                                s => s.positionXZ, (s, p) => s.positionXZ = p,
                                StructureSpheresAtCanvas,
                                () => _selectedStructureSphereId, id => ShowFreestanding(() => _selectedStructureSphereId = id),
                                RebuildStructureSphere, DeleteSelectedStructureSphere, DuplicateSelectedStructureSphere),
                WallCentreSelectKind(others),
                LakeCentreSelectKind(),
                RiverNodeSelectKind(),
                RippleAreaSelectKind(),
                IslandSelectKind(),
                WallNodeSelectKind(others),
                PipeNodeSelectKind(others),
                ObstacleSelectKind(),
                WallSelectKind(others),
                PipeSelectKind(others),
                PathSelectKind(),
            },
        };

        var river = new SelectVariant
        {
            Label   = "River Select",
            Tooltip = "pick and move whole rivers",
            Hint    = "Click a river to select it — Shift+click to add or remove rivers — drag to move the selected rivers together — Delete removes",
            Kinds   = new[] { RiverSelectKind() },
        };

        // The Designer Overlay's white line round what is picked: each freestanding piece's object.
        IEnumerable<GameObject> One(GameObject go) => go != null ? new[] { go } : null;
        select.KindNamed(StructureKindName).Objects = id => One(FindStructureObject(id));
        select.KindNamed(SpikeKindName).Objects     = id => One(FindSpikeObject(id));
        select.KindNamed(TreeKindName).Objects      = id => One(FindNomKabarTreeObject(id));
        select.KindNamed(BlobKindName).Objects      = id => One(FindBlobStructureObject(id));
        select.KindNamed(SphereKindName).Objects    = id => One(FindStructureSphereObject(id));

        return new List<SelectVariant> { select, river };
    }

    // Everything picked on its own — freestanding pieces and shot cameras — let go of.
    private void LetGoOfFreestanding()
    {
        _selectedPerchId           = null;
        _selectedLightingZoneId    = null;
        _selectedSpikeId           = null;
        _selectedNomKabarTreeId    = null;
        _selectedBlobStructureId   = null;
        _selectedStructureSphereId = null;
        _selectedStructureId       = null;
        _selectedShotCamera        = null;
        ClearIslandSelection();
    }

    // Before a wall or pipe is shown: no freestanding piece, and nothing on the river.
    private void LetGoOfAllButWallsAndPipes()
    {
        LetGoOfFreestanding();
        ClearRiverSelectionForWallOrPipe();
    }

    // A freestanding piece (perch marker, spike, tree, blob, sphere) shown alone — nothing on the
    // river, wall or pipe stays shown with it.
    private void ShowFreestanding(Action show)
    {
        LetGoOfFreestanding();
        show();
        _selectedNodeId      = null;
        _selectedPathId      = null;
        _selectedObstacleId  = null;
        _selectedArenaNodeId = null;
        _selectedShopNodeId  = null;
        _selectedPoolNodeId  = null;
        _selectedOutpostId   = null;
        _selectedEntranceIdx = -1;
        ClearWallAndPipeSelection();
        Repaint();
    }

    /// <summary>
    /// A piece standing at one point on the map: dragged with everything picked and rebuilt
    /// (<paramref name="moved"/>) once let go; Delete and D are its own tool's. <paramref name="findAll"/>
    /// gives every one under the mouse, top-most first — the first is the one a click picks.
    /// </summary>
    private SelectKind PieceSelectKind<T>(string name, Func<List<T>> list, Func<T, string> idOf,
                                          Func<T, Vector2> at, Action<T, Vector2> place,
                                          Func<Vector2, IEnumerable<string>> findAll, Func<string> shown, Action<string> show,
                                          Action<T> moved, Action delete, Action duplicate,
                                          Action<T> edited = null) where T : class
    {
        T ById(string id) => list()?.Find(x => x != null && idOf(x) == id);
        edited ??= moved;   // where moving it rebuilds it, so does an edit

        return new SelectKind(name)
        {
            // Several picked: a change in the panel goes to them all, and each rebuilds.
            Data      = id => ById(id) is T x ? new object[] { x } : null,
            Edited    = edited == null ? null : (Action<List<string>>)(ids =>
            {
                foreach (string id in ids) if (ById(id) is T x) edited(x);
            }),
            Find      = m => findAll(m)?.FirstOrDefault(),
            FindAll   = findAll,
            All       = () => list()?.Where(x => x != null).Select(idOf),
            Shown     = shown,
            Show      = show,
            Hold      = id => ById(id) is T x ? (object)at(x) : null,
            MoveBy    = (id, start, offset) => { if (ById(id) is T x) place(x, (Vector2)start + offset); },
            Moved     = ids => { foreach (string id in ids) if (ById(id) is T x) moved?.Invoke(x); },
            Delete    = delete    == null ? null : (Action<string>)(_ => delete()),
            Duplicate = duplicate == null ? null : (Func<string, string>)(_ => { duplicate(); return shown(); }),
        };
    }

    private SelectKind ShotCameraSelectKind() => new SelectKind(ShotCameraKindName)
    {
        Find  = m => FindShotCameraAtCanvas(m, out string link) ? link : null,
        All   = () =>
        {
            RefreshShotCameras();
            return _shotCameras.Where(c => c.transform != null).Select(c => c.link).ToList();
        },
        Shown = () => _selectedShotCamera,
        At    = link => _shotCameras.Find(c => c.link == link) is { transform: { } t } ? t.position : (Vector3?)null,
        Show  = link =>
        {
            ClearSelectionForLandscape();
            _selectedShotCamera = link;
            Repaint();
        },
        // Dragged with everything picked: the camera, its shots' Orbit Point, End Camera and View Target
        // point, and their saved copies in every preset (CameraClamps.cs). Its pin and clamp leave it be meanwhile.
        Hold   = ShotCameraHoldFor,
        MoveBy = (link, start, offset) => { if (start is ShotCameraHold hold) MoveShotCamera(hold, offset); },
        // A click picks it; it only moves once the mouse has really been dragged.
        DragDeadZone = RiverNodeDragDeadZone,
    };

    private SelectKind StructureSelectKind()
        => PieceSelectKind(StructureKindName, () => _data.structures, s => s.structureId,
                           s => s.positionXZ, (s, p) => s.positionXZ = p,
                           StructuresAtCanvas,
                           () => _selectedStructureId, SelectStructureAlone,
                           s => PlaceStructureObject(s), DeleteSelectedStructure, DuplicateSelectedStructure,
                           RebuildStructure);

    private SelectKind PerchSelectKind()
    {
        var kind = PieceSelectKind(PerchKindName, () => _data.perchMarkers, m => m.perchId,
                                   m => m.positionXZ, (m, p) => m.positionXZ = p,
                                   PerchMarkersAtCanvas,
                                   () => _selectedPerchId, id => ShowFreestanding(() => _selectedPerchId = id),
                                   null, DeleteSelectedPerchMarker, DuplicateSelectedPerchMarker);
        kind.Moved  = _ => RebuildPerchMarkers();   // every marker is built in one go
        kind.Edited = _ => RebuildPerchMarkers();
        return kind;
    }

    /// <summary>Copies the selected perch marker, stood just beside it, and selects the copy.</summary>
    private void DuplicateSelectedPerchMarker()
    {
        var selected = SelectedPerchMarker;
        if (selected == null) return;

        Undo.RecordObject(_data, "Duplicate Perch Marker");

        int    number = _data.perchMarkers.Count + 1;
        string id     = $"perch{number}";
        while (_data.perchMarkers.Exists(m => m.perchId == id)) id = $"perch{++number}";

        var dupe = selected.Clone();
        dupe.perchId     = id;
        dupe.positionXZ += new Vector2(24f / Mathf.Max(1e-4f, _zoom), 0f);   // a marker's width along, on the map
        // Only one perch should start her on the map — the copy doesn't take that over.
        if (dupe.perch != null) dupe.perch.startPerch = false;

        _data.perchMarkers.Insert(_data.perchMarkers.IndexOf(selected) + 1, dupe);
        _selectedPerchId = dupe.perchId;
        MarkDirty();
        RebuildPerchMarkers();
        Repaint();
    }

    // ── River nodes ──

    /// Map pixels the mouse must travel from the press before a river node moves.
    private const float RiverNodeDragDeadZone = 8f;

    private SelectKind RiverNodeSelectKind() => new SelectKind(NodeKindName)
    {
        Find    = m => FindNodeAtCanvas(m),
        FindAll = NodesAtCanvas,
        All     = () => _data.nodes.Where(n => n != null).Select(n => n.id),
        Shown = () => _selectedNodeId,
        Show  = ShowRiverNode,
        At    = id => _data.nodes.Find(n => n.id == id)?.worldPosition,
        // With others: each moves by the one offset, but lead-ins, in-between nodes and an arena's
        // other doors stay where their owner puts them.
        Hold = id =>
        {
            if (IsLockedNode(id) || IsPlacedInBetween(id) || FindArenaForSecondaryNode(id) != null) return null;
            var node = _data.nodes.Find(n => n.id == id);
            return node != null ? (object)node.worldPosition : null;
        },
        MoveBy = (id, start, offset) =>
        {
            var node = _data.nodes.Find(n => n.id == id);
            if (node != null) node.worldPosition = RoundLakeNodeTo(id, (Vector3)start + new Vector3(offset.x, 0f, offset.y));
        },
        Moving  = SyncInBetweenNodes,
        OwnDrag = BeginRiverNodeDrag,
        // A click picks it; it only moves once the mouse has really been dragged.
        DragDeadZone = RiverNodeDragDeadZone,
        // Several picked: the node and what stands on it (bridge, walkway, rim node, porthole...)
        // take a change made in the panel, each node's own of each.
        Data    = NodeAndItsRecords,
        Edited  = RebuildEditedNodes,
        // D on a lake's node copies the whole lake, islands and all (Lakes.cs); other nodes don't copy.
        Duplicate = id => _data.LakeOfNode(id) is { } lake ? DuplicateLake(lake, id) : null,
        Delete  = id =>
        {
            bool loneEnd = IsLeadInNode(id) && IsLeadInAtRiverEnd(id);
            if (IsLeadInNode(id) && !loneEnd)
            {
                _consoleStatusMsg = "That node is a lead-in — it is locked to its pool, arena or " +
                                    "junction. Remove that, or use Refresh Lead-ins on it.";
                Repaint();
                return;
            }
            Undo.RecordObject(_data, "Delete Node");
            if (loneEnd) ForgetLeadIn(id);
            DeleteNode(id);
            _selectedNodeId = null;
            MarkDirty();
            Repaint();
        },
    };

    // A lead-in with nothing past it: the end of the only river it is on (a river left as just
    // its pool, arena or junction and the lead-in). Deleting it ends that river at its owner, or
    // removes the river when only the owner would be left.
    private bool IsLeadInAtRiverEnd(string nodeId)
    {
        var on = _data.paths.FindAll(p => p.nodeIds.Contains(nodeId));
        if (on.Count != 1) return false;
        var ids = on[0].nodeIds;
        return ids[0] == nodeId || ids[ids.Count - 1] == nodeId;
    }

    // Takes a lead-in off its pool's, arena's or junction's list, so the owner forgets it.
    private void ForgetLeadIn(string nodeId)
    {
        _data.PoolOfLeadIn(nodeId)?.leadIns.RemoveAll(l => l.nodeId == nodeId);
        _data.ArenaOfLeadIn(nodeId)?.leadIns.RemoveAll(l => l.nodeId == nodeId);
        _data.JunctionOfLeadIn(nodeId)?.leadIns.RemoveAll(l => l.nodeId == nodeId);
    }

    private void ShowRiverNode(string nodeId)
    {
        LetGoOfFreestanding();
        var node             = _data.nodes.Find(n => n.id == nodeId);
        _selectedNodeId      = nodeId;
        _selectedObstacleId  = null;
        _selectedPathId      = _data.paths.Find(p => p.nodeIds.Contains(nodeId))?.pathId;
        _selectedArenaNodeId = node?.type == LevelSelectDesignerData.NodeType.ArenaEnd ? nodeId : null;
        _selectedShopNodeId  = node?.type == LevelSelectDesignerData.NodeType.ShopEnd  ? nodeId : null;
        _selectedPoolNodeId  = _data.PoolAt(nodeId) != null ? nodeId : null;
        _selectedEntranceIdx = -1;
        ClearWallAndPipeSelection();
        Repaint();
    }

    /// A river node picked alone: Alt+drag slides it along its river (Alt on one that can't slide
    /// just picks it); otherwise it follows the mouse as it always has.
    private Func<Event, bool> BeginRiverNodeDrag(Event e, string nodeId)
    {
        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node == null) return null;

        bool slide      = e.alt && !e.shift;
        _isSlidingNode  = slide && BeginNodeSlide(nodeId);
        _isDraggingNode = !slide;
        _draggingNodeId = nodeId;
        _dragOffset     = e.mousePosition - (Vector2)WorldToCanvas(node.worldPosition);
        return _isSlidingNode || _isDraggingNode ? CarryRiverNodeDrag : NoDrag;
    }

    private bool CarryRiverNodeDrag(Event e)
    {
        if (_isSlidingNode)
        {
            if (e.type == EventType.MouseDrag) { DragNodeSlide(e.mousePosition - _dragOffset); e.Use(); return true; }
            if (e.type == EventType.MouseUp)   { EndNodeSlide(); _isSlidingNode = false; return false; }
            return true;
        }

        if (!_isDraggingNode) return false;

        if (e.type == EventType.MouseDrag)
        {
            var node = _data.nodes.Find(n => n.id == _draggingNodeId);
            // Lead-ins and compass entrances are locked to their pool or arena — they move with it.
            // In-between nodes are placed off their neighbours.
            if (node != null && !IsLockedNode(node.id) && !IsPlacedInBetween(node.id))
            {
                Undo.RecordObject(_data, "Move Node");
                var np = CanvasToWorldPos(e.mousePosition - _dragOffset);

                // Secondary entrance nodes constrained to inner ring — position IS the direction
                var ownerArena = FindArenaForSecondaryNode(node.id);
                if (ownerArena != null)
                {
                    float   clampR     = GetArenaRadius(ownerArena);
                    Vector3 trueCenter = GetTrueArenaCenter(ownerArena);
                    Vector3 dir = np - trueCenter; dir.y = 0f;
                    if (dir.sqrMagnitude < 0.0001f) dir = Vector3.forward;
                    np   = trueCenter + dir.normalized * clampR;
                    np.y = trueCenter.y;
                }

                // A Round lake's node slides round its circle (Lakes.cs).
                node.worldPosition = RoundLakeNodeTo(node.id, new Vector3(np.x, node.worldPosition.y, np.z));
                MarkDirty();
                Repaint();
            }
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            _isDraggingNode = false;
            _draggingNodeId = null;
            return false;
        }
        return true;
    }

    // ── Lake islands ──

    /// <summary>
    /// A lake island: picked by clicking in it, shown alone in the panel. Dragged whole with
    /// everything picked, held inside its lake, and whatever stood inside it when the drag began
    /// goes with it. (Its shape nodes and hills are handles while its preset is open — LakeIslands.cs.)
    /// </summary>
    private SelectKind IslandSelectKind() => new SelectKind(IslandKindName)
    {
        Find  = m => FindIslandAt(XZ(CanvasToWorldPos(m)), out _, out var inside) ? inside.id : null,
        All   = () => _data.lakes.Where(l => l?.islands != null).SelectMany(l => l.islands)
                             .Where(i => i != null).Select(i => i.id),
        Shown = () => SelectedIsland?.id,
        Objects = id => IslandById(id).island is { } island && FindIslandObject(island) is { } go
                        ? new[] { go } : null,
        Show  = id =>
        {
            var (lake, island) = IslandById(id);
            if (island != null) ShowFreestanding(() => SelectIsland(lake, island));
        },
        At = id =>
        {
            var (lake, island) = IslandById(id);
            return lake != null && island != null ? IslandOrigin(lake, island) : (Vector3?)null;
        },
        // Where its middle, and the pieces standing inside it, were when the drag began.
        Hold = id =>
        {
            var (_, island) = IslandById(id);
            if (island == null) return null;
            return new IslandHold
            {
                at     = island.positionXZ,
                pieces = PiecesInside(island).Select(p => (p, p.PositionXZ)).ToList(),
            };
        },
        MoveBy = (id, start, offset) =>
        {
            var (lake, island) = IslandById(id);
            if (island == null || start is not IslandHold from) return;
            MoveIsland(lake, island, from.at + offset, from.pieces, offset);   // stops short of the lake's edge
        },
        Moving = IslandEdited,
        Moved  = _ => { IslandEdited(); MarkDirty(); },
        Delete = id =>
        {
            var (lake, island) = IslandById(id);
            if (island == null) return;
            Undo.RecordObject(_data, "Delete Island");
            RemoveIsland(lake, island);
            Repaint();
        },
        // D: a copy beside it in the same lake (LakeIslands.cs).
        Duplicate = id =>
        {
            var (lake, island) = IslandById(id);
            return island != null ? DuplicateIsland(lake, island) : null;
        },
        Data   = id => IslandById(id).island is { } island ? new object[] { island } : null,
        Edited = _ => IslandEdited(),
    };

    // An island as a Select drag began: its middle, and what stood inside it, where they were.
    private sealed class IslandHold
    {
        public Vector2 at;
        public List<(IIslandPiece piece, Vector2 at)> pieces;
    }

    // ── Obstacles and paths ──

    private SelectKind ObstacleSelectKind() => new SelectKind(ObstacleKindName)
    {
        Find  = m => FindObstacleAtCanvas(m),
        Shown = () => _selectedObstacleId,
        Show  = id =>
        {
            LetGoOfFreestanding();
            ClearWallAndPipeSelection();
            _selectedObstacleId = id;
            _selectedNodeId     = null;
            _selectedShopNodeId = null;
            _selectedPoolNodeId = null;
            Repaint();
        },
        At   = id => _data.obstacles.Find(o => o.obstacleId == id) is { } obs ? GetWorldPosOnPath(obs.pathId, obs.pathT) : null,
        Data = id => _data.obstacles.Find(o => o.obstacleId == id) is { } obs ? new object[] { obs } : null,
        // Dragged along its path, alone.
        OwnDrag = (e, id) =>
        {
            _isDraggingObstacle = true;
            _draggingObstacleId = id;
            return CarryObstacleDrag;
        },
    };

    private bool CarryObstacleDrag(Event e)
    {
        if (e.type == EventType.MouseDrag)
        {
            var obs = _data.obstacles.Find(o => o.obstacleId == _draggingObstacleId);
            var path = obs != null ? _data.paths.Find(p => p.pathId == obs.pathId) : null;
            if (path != null)
            {
                Undo.RecordObject(_data, "Move Obstacle");
                obs.pathT = Mathf.Clamp01(FindTOnPath(path, e.mousePosition));
                EditorUtility.SetDirty(_data);
                Repaint();
            }
            e.Use();
            return true;
        }
        if (e.type == EventType.MouseUp)
        {
            _isDraggingObstacle = false;
            _draggingObstacleId = null;
            return false;
        }
        return true;
    }

    // A river picked in plain Select: its panel, and a shop at either end shown with it. It isn't
    // dragged here — River Select moves whole rivers.
    // A river's runs in the scene — one per leg where pools cut it ("<pathId>#pool"), for the white line.
    private static IEnumerable<GameObject> RiverRunObjects(string pathId)
    {
        if (string.IsNullOrEmpty(pathId)) yield break;
        string leg = pathId + "#";
        foreach (var record in FindObjectsByType<RiverRunMesh>())
            if (record != null && !string.IsNullOrEmpty(record.pathId) &&
                (record.pathId == pathId || record.pathId.StartsWith(leg, StringComparison.Ordinal)))
                yield return record.gameObject;
    }

    private SelectKind PathSelectKind() => new SelectKind(PathKindName)
    {
        Find    = m => FindPathAtCanvas(m),
        ByLine  = true,
        Objects = RiverRunObjects,
        Shown  = () => _selectedPathId,
        Show   = ShowPath,
        At     = id => GetWorldPosOnPath(id, 0.5f),   // halfway along the river
        Delete = DeleteRiver,
        Data   = id => _data.paths.Find(p => p.pathId == id) is { } path ? new object[] { path } : null,
        Edited = ids => RebuildEditedRivers(ids),
    };

    // ── Group edits (DesignerCore/GroupEditCoreModule.cs) ──

    // A river node and every record standing on it, found by its nodeId in the data's lists.
    private object[] NodeAndItsRecords(string nodeId)
    {
        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node == null) return null;
        var parts = new List<object> { node };
        foreach (var field in typeof(LevelSelectDesignerData).GetFields(
                     System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
        {
            if (!(field.GetValue(_data) is System.Collections.IList list) || list == _data.nodes) continue;
            var elementType = field.FieldType.IsGenericType ? field.FieldType.GetGenericArguments()[0] : null;
            var key = elementType?.GetField("nodeId");
            if (key == null || key.FieldType != typeof(string)) continue;
            foreach (var record in list)
                if (record != null && (string)key.GetValue(record) == nodeId) parts.Add(record);
        }
        return parts.ToArray();
    }

    private void RebuildEditedNodes(List<string> nodeIds)
    {
        var pathIds = new List<string>();
        foreach (string nodeId in nodeIds)
        {
            RebuildRimNodesAt(nodeId);
            foreach (var path in _data.paths)
                if (path.nodeIds.Contains(nodeId) && !pathIds.Contains(path.pathId)) pathIds.Add(path.pathId);
        }
        RebuildEditedRivers(pathIds);
    }

    private void RebuildEditedRivers(List<string> pathIds)
    {
        var rivers = new List<string>();
        foreach (string pathId in pathIds)
        {
            var path = _data.paths.Find(p => p.pathId == pathId);
            if (path == null) continue;
            RebuildWalkwaysOnPath(pathId, true);
            if (!rivers.Contains(path.riverName)) rivers.Add(path.riverName);
        }
        foreach (string river in rivers) RebuildRunMeshes(river);
    }

    /// <summary>What makes a node or river what it is on the map — never copied by a group edit.</summary>
    protected override bool GroupEditSkips(System.Reflection.FieldInfo field)
    {
        var owner = field.DeclaringType;
        if (owner == typeof(LevelSelectDesignerData.DesignerNode))
            return field.Name == "type" || field.Name == "inBetween";
        if (owner == typeof(LevelSelectDesignerData.DesignerPath))
            return field.Name is "riverName" or "segmentType" or "isLeftPath" or "isRightPath" or "leadsToArena";
        if (owner == typeof(LevelSelectDesignerData.DesignerObstacle))
            return field.Name == "pathT";   // where it stands along its river
        if (owner == typeof(LevelSelectDesignerData.DesignerLakeIsland))
            return field.Name is "positionXZ" or "ring" or "perches";   // where it stands, and its perches, are its own
        return false;
    }

    private void ShowPath(string pathId)
    {
        LetGoOfFreestanding();

        // If the clicked path has a shop node at either end, auto-select it
        _selectedShopNodeId = null;
        var clickedPath = _data.paths.Find(p => p.pathId == pathId);
        if (clickedPath != null)
        {
            foreach (var nid in clickedPath.nodeIds)
            {
                var n = _data.nodes.Find(x => x.id == nid);
                if (n?.type == LevelSelectDesignerData.NodeType.ShopEnd &&
                    _data.shops.Exists(s => s.nodeId == nid))
                {
                    _selectedShopNodeId = nid;
                    break;
                }
            }
        }
        _selectedPathId     = pathId;
        _selectedNodeId     = null;
        _selectedObstacleId = null;
        _selectedPoolNodeId = null;
        ClearWallAndPipeSelection();
        Repaint();
    }

    private void DeleteRiver(string pathId)
    {
        Undo.RecordObject(_data, "Delete Path");
        DeletePath(pathId);
        if (_selectedPathId == pathId) _selectedPathId = null;
        MarkDirty();
        Repaint();
    }

    // ── River Select ──

    // A whole river: moved by all its nodes, so whatever hangs off them (pools, arenas, outposts,
    // obstacles, boat exits) goes with it, and an arena's other doors with its arena. A node shared
    // with a river that isn't picked moves too, so that river stretches to meet it.
    private SelectKind RiverSelectKind() => new SelectKind(RiverKindName)
    {
        Find    = m => FindPathAtCanvas(m),
        ByLine  = true,
        Objects = RiverRunObjects,
        Shown = () => _selectedPathId,
        Show  = pathId =>
        {
            // The river clicked last is the one the left panel shows.
            _selectedPathId      = pathId;
            _selectedNodeId      = null;
            _selectedObstacleId  = null;
            _selectedArenaNodeId = null;
            _selectedShopNodeId  = null;
            _selectedPoolNodeId  = null;
            _selectedEntranceIdx = -1;
            ClearWallAndPipeSelection();
            Repaint();
        },
        At     = id => GetWorldPosOnPath(id, 0.5f),   // halfway along the river
        Hold   = RiverDragStart,
        MoveBy = (id, start, offset) =>
        {
            var starts = (Dictionary<string, Vector3>)start;
            var delta  = new Vector3(offset.x, 0f, offset.y);
            foreach (var node in _data.nodes)
                if (starts.TryGetValue(node.id, out Vector3 from)) node.worldPosition = from + delta;
        },
        // In-between nodes on a river shared with an unpicked one land between its nodes.
        Moving = SyncInBetweenNodes,
        Delete = DeleteRiver,
    };
}

#endif
