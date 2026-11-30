using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Setting by hand which node the boat starts at on a save that has never seen the map.
///
/// Rarely used, so it lives as one button under Setup in the right panel: press it, click a
/// node, and the boat's start moves there — and the boat in the scene with it, no GENERATE
/// needed (LiveStarts.cs). Left unset, the boat starts at the head of the main river as it
/// always has.
/// </summary>
public partial class LevelDesigner
{
    private bool _pickingBoatStart;

    private void DrawBoatStartSection()
    {
        EditorGUILayout.Space(2);

        if (_pickingBoatStart)
        {
            EditorGUILayout.HelpBox("Click a node — or anywhere on a lake's water — to start the boat there. Esc to cancel.",
                                    MessageType.Info);
            if (GUILayout.Button("Cancel")) _pickingBoatStart = false;
            return;
        }

        if (GUILayout.Button("SetBoatStartingPosition"))
            _pickingBoatStart = true;

        DrawBoatStartDoorDropDown();

        EditorGUI.BeginChangeCheck();
        float facing = EditorGUILayout.Slider(
            new GUIContent("Facing Direction",
                "Which way the boat faces at its start, in degrees turned from the way it would face " +
                "anyway — down the river, or in toward the lake's middle. 0 leaves it facing that way. " +
                "The arrow on the canvas shows it."),
            _data.boatStartFacing, -180f, 180f);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Boat Start Facing Direction");
            _data.boatStartFacing = facing;
            MarkDirty();
            PlaceBoatLive();
            Repaint();
        }

        if (_data.HasBoatStartDoor)
        {
            var row = BeginPanelRow();
            row.Label($"Boat starts at {BoatStartDoorLabel()}", EditorStyles.miniLabel);
            if (row.Button("Back to main river", EditorStyles.miniButton, width: 120))
            {
                Undo.RecordObject(_data, "Clear Boat Start");
                ClearBoatStart();
                MarkDirty();
                PlaceBoatLive();
            }
            row.Dispose();
        }
        else if (_data.boatStartOnLake)
        {
            var row = BeginPanelRow();
            row.Label("Boat starts on a lake", EditorStyles.miniLabel);
            if (row.Button("Back to main river", EditorStyles.miniButton, width: 120))
            {
                Undo.RecordObject(_data, "Clear Boat Start");
                _data.boatStartOnLake = false;
                _data.boatStartNodeId = "";
                MarkDirty();
                PlaceBoatLive();
            }
            row.Dispose();
        }
        else if (_data.HasBoatStartNode)
        {
            var row = BeginPanelRow();
            row.Label("Boat starts at a set node", EditorStyles.miniLabel);
            if (row.Button("Back to main river", EditorStyles.miniButton, width: 120))
            {
                Undo.RecordObject(_data, "Clear Boat Start");
                _data.boatStartNodeId = "";
                MarkDirty();
                PlaceBoatLive();
            }
            row.Dispose();
        }
    }

    /// <summary>Takes the canvas click while picking. True when the event was handled.</summary>
    private bool HandleBoatStartPick(Event e)
    {
        if (!_pickingBoatStart) return false;

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            _pickingBoatStart = false;
            Repaint();
            e.Use();
            return true;
        }

        if (e.type != EventType.MouseDown || e.button != 0) return false;

        string nodeId = FindNodeAtCanvas(e.mousePosition);
        if (nodeId == null)
        {
            // On a lake's water: put down right there.
            if (TryPickLakeBoatSpot(e.mousePosition, out Vector3 spot, out Vector3 facing))
            {
                Undo.RecordObject(_data, "Set Boat Start");
                ClearBoatStart();
                _data.boatStartOnLake       = true;
                _data.boatStartLakePosition = spot;
                _data.boatStartLakeForward  = facing;
                _data.boatStartNodeId       = "";
                _pickingBoatStart           = false;
                MarkDirty();
                PlaceBoatLive();
                Debug.Log($"[LevelSelectDesigner] Boat start set on a lake at {spot}.");
                Repaint();
            }
            e.Use();
            return true;   // missed everything — stay armed
        }

        Undo.RecordObject(_data, "Set Boat Start");
        ClearBoatStart();
        _data.boatStartNodeId = nodeId;
        _pickingBoatStart     = false;
        MarkDirty();
        PlaceBoatLive();

        Debug.Log($"[LevelSelectDesigner] Boat start set to node '{nodeId}'.");
        Repaint();
        e.Use();
        return true;
    }

    /// <summary>Back to the head of the main river: no start door, node or lake spot.</summary>
    private void ClearBoatStart()
    {
        _data.boatStartDoorArena    = "";
        _data.boatStartDoorEntrance = 0;
        _data.boatStartDoorWall     = "";
        _data.boatStartDoorWallNode = "";
        _data.boatStartOnLake       = false;
        _data.boatStartNodeId       = "";
    }

    /// <summary>
    /// Where the boat starts, as the game puts it there on a save that has never seen the map: out
    /// of the start door when one is set — at its boat exit, turned by the Facing Direction —
    /// otherwise the start node, lake spot or head of the main river. A start door that no longer
    /// stands falls through to the river, as it does in the game.
    /// </summary>
    private bool TryGetBoatStartHere(out Vector3 position, out Vector3 forward)
    {
        if (_data.HasBoatStartDoor && TryBoatStartDoorExit(out position, out forward))
        {
            forward = Quaternion.Euler(0f, _data.boatStartFacing, 0f) * forward;
            return true;
        }
        return _data.TryGetBoatStart(out position, out forward, out _);
    }

    // One door the boat can start out of: an arena's (its node + entrance) or a wall node's.
    private struct StartDoor
    {
        public string arenaNodeId; public int entrance;
        public string wallId; public string wallNodeId;
        public string label;

        public bool Is(LevelSelectDesignerData d) => !string.IsNullOrEmpty(arenaNodeId)
            ? arenaNodeId == d.boatStartDoorArena && entrance == d.boatStartDoorEntrance
            : wallId == d.boatStartDoorWall && wallNodeId == d.boatStartDoorWallNode;

        public bool Is(LevelSelectDesignerData.DesignerDoorLink link) => !string.IsNullOrEmpty(arenaNodeId)
            ? arenaNodeId == link.arenaNodeId && entrance == link.entrance
            : wallId == link.wallId && wallNodeId == link.wallNodeId;
    }

    /// <summary>Every door in this level, arena doors first, whatever level each leads to.</summary>
    private List<StartDoor> StartDoors() => DoorsOf(_data);

    /// <summary>Every door in a level, arena doors first, whatever level each leads to.</summary>
    private static List<StartDoor> DoorsOf(LevelSelectDesignerData level)
    {
        var doors = new List<StartDoor>();
        if (level == null) return doors;

        for (int a = 0; a < level.arenas.Count; a++)
        {
            var arena = level.arenas[a];
            if (arena == null || string.IsNullOrEmpty(arena.nodeId)) continue;
            // Only arenas that stand: Generate builds none whose node has gone from the river.
            if (level.nodes.Find(n => n != null && n.id == arena.nodeId) == null) continue;
            // Arena N = its numeral in the Arenas list (carved on its door); Entrance as in its Entrances box.
            string name = $"Arena {a + 1}";
            doors.Add(new StartDoor { arenaNodeId = arena.nodeId, entrance = arena.entranceIndex,
                                      label = $"{name} — Entrance {arena.entranceIndex + 1}" });
            if (arena.secondaryEntrances == null) continue;
            foreach (var sec in arena.secondaryEntrances)
                if (sec != null)
                    doors.Add(new StartDoor { arenaNodeId = arena.nodeId, entrance = sec.entranceIndex,
                                              label = $"{name} — Entrance {sec.entranceIndex + 1}" });
        }

        for (int w = 0; w < level.walls.Count; w++)
        {
            var wall = level.walls[w];
            if (wall == null) continue;
            for (int i = 0; i < wall.nodes.Count; i++)
            {
                var node = wall.nodes[i];
                if (node == null || !node.hasEntrance || string.IsNullOrEmpty(node.nodeId)) continue;
                doors.Add(new StartDoor { wallId = wall.wallId, wallNodeId = node.nodeId,
                                          label = $"Wall {w + 1} — node {i + 1} entrance" });
            }
        }
        return doors;
    }

    /// <summary>
    /// The boat exit of the start door, worked out the way Generate writes it onto the door. False
    /// when that door no longer stands.
    /// </summary>
    private bool TryBoatStartDoorExit(out Vector3 position, out Vector3 forward)
    {
        position = Vector3.zero;
        forward  = Vector3.forward;

        if (!string.IsNullOrEmpty(_data.boatStartDoorArena))
        {
            var arena = _data.arenas.Find(a => a != null && a.nodeId == _data.boatStartDoorArena);
            if (arena == null) return false;
            int entrance = _data.boatStartDoorEntrance;
            string doorNodeId = entrance == arena.entranceIndex
                ? arena.nodeId
                : arena.secondaryEntrances?.Find(s => s != null && s.entranceIndex == entrance)?.nodeId;
            return doorNodeId != null && TryDoorBoatExit(arena, doorNodeId, out position, out forward);
        }

        var wall = _data.walls.Find(w => w != null && w.wallId == _data.boatStartDoorWall);
        if (wall == null) return false;
        int index = wall.nodes.FindIndex(n => n != null && n.nodeId == _data.boatStartDoorWallNode);
        if (index < 0 || !wall.nodes[index].hasEntrance) return false;
        return TryWallDoorBoatExit(wall, index, WallNodes(wall), out position, out forward);
    }

    /// <summary>
    /// Start Door: every door in the level — arena doors, then wall entrances. Picking one starts
    /// the boat out of it; None leaves the start to the node, lake spot or head of the main river.
    /// </summary>
    private void DrawBoatStartDoorDropDown()
    {
        var doors  = StartDoors();
        var labels = new string[doors.Count + 1];
        labels[0] = "None";
        int current = 0;
        for (int i = 0; i < doors.Count; i++)
        {
            labels[i + 1] = doors[i].label;
            if (_data.HasBoatStartDoor && doors[i].Is(_data)) current = i + 1;
        }

        EditorGUI.BeginChangeCheck();
        int picked = EditorGUILayout.Popup(
            new GUIContent("Start Door",
                "Start the boat out of a door instead — at that door's boat exit, facing away from it, " +
                "as if just come back through it. None leaves the start to the node, lake spot or " +
                "head of the main river."),
            current, labels);
        if (!EditorGUI.EndChangeCheck() || picked == current) return;

        Undo.RecordObject(_data, "Set Boat Start Door");
        ClearBoatStart();
        if (picked > 0)
        {
            var door = doors[picked - 1];
            _data.boatStartDoorArena    = door.arenaNodeId ?? "";
            _data.boatStartDoorEntrance = door.entrance;
            _data.boatStartDoorWall     = door.wallId ?? "";
            _data.boatStartDoorWallNode = door.wallNodeId ?? "";
            Debug.Log($"[LevelSelectDesigner] Boat start set to {door.label}.");
        }
        MarkDirty();
        PlaceBoatLive();
        Repaint();
    }

    /// <summary>The start door as the panel names it.</summary>
    private string BoatStartDoorLabel()
    {
        string missing = TryBoatStartDoorExit(out _, out _) ? "" : " (not found)";
        foreach (var door in StartDoors())
            if (door.Is(_data)) return door.label + missing;
        return "a door" + missing;
    }

    /// <summary>
    /// Stands the boat in the scene where a save that has never seen the map starts it — the
    /// same choice LevelSelectDataController makes at load: the set node, otherwise the head of
    /// the main river, or the pool either sits in. Run at the end of Generate, once the rivers
    /// and their water are built. No boat in the scene, and nothing is touched.
    /// </summary>
    private void PlaceBoatAtStart()
    {
        var control = _data.boatControl != null
            ? _data.boatControl
            : FindAnyObjectByType<LevelSelectBoatControl>();

        Transform boat = control != null ? control.BoatTransform : null;
        if (boat == null)
        {
            var go = GameObject.Find("LevelSelectBoat");
            if (go != null) boat = go.transform;
        }
        if (boat == null) return;

        if (!TryGetBoatStartHere(out Vector3 position, out Vector3 startForward))
        {
            Debug.LogWarning("[LevelSelectDesigner] No start door, no start node and no main river — boat left where it is.");
            return;
        }
        Quaternion rotation = Quaternion.LookRotation(startForward, Vector3.up);

        // Settled on the water the way PlaceAt settles it at load. The water was only just
        // built, so physics is told where it is before looking for it.
        Physics.SyncTransforms();
        if (control != null && control.TrySampleSurface(position, out float y))
            position.y = y;

        Undo.RecordObject(boat, "Place Boat At Start");
        boat.SetPositionAndRotation(position, rotation);

        // Nothing runs LevelSelectBoatToShaders.LateUpdate in edit mode, so the boat-centred
        // effects (white fade, boat light, darkness mask) are told where the boat now is here.
        if (control != null) LevelSelectBoatToShaders.Push(control);
        else                 LevelSelectBoatToShaders.Push(boat);
        SceneView.RepaintAll();

        Debug.Log($"[LevelSelectDesigner] Boat placed at its start, {position}.");
    }
}

#endif
