using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Wall entrances: a wall node ticked Entrance is a way into a level, as an arena door is. Pick
/// the Level (another Level Designer level) and the Door there (DoorLinks.cs); the boat sails up,
/// the Enter prompt comes up and E loads that level, the boat coming out of that door. With an archway on the node the keyhole
/// door stands in it, halfway through the wall — the arena door's own builder and stone shading,
/// its opening the archway's, its shape the node's Door Preset, or with none the default door (the
/// first Arena Door preset). The boat comes back out on the node's Boat Exit side, its Boat Spawn
/// Distance out from the wall's face, facing away. A door can be Locked, as an arena door can.
///
/// Built with the wall, under its "Entrances" child (Entrance_N, with a Door child when there is
/// an archway): <see cref="LevelSelectEnter"/> + Enter point + trigger sphere, and a
/// <see cref="LevelSelectWallEntrance"/> holding the boat exit and standing the lock up at runtime.
/// </summary>
public partial class LevelDesigner
{
    private const string WallEntrancesChild = "Entrances";

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    protected override void DrawWallNodeExtraRows(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var node = wall.nodes[index];

        EditorGUI.BeginChangeCheck();
        bool has = EditorGUILayout.Toggle(
            new GUIContent("Entrance", "Make this node a way into a level, as an arena door is: press E near it " +
                                       "and the level loads. With an archway here, the door stands in it."),
            node.hasEntrance);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Wall Entrance");
            node.hasEntrance = has;
            MarkDirty();
            RebuildWallEntrancesAfterEdit(wall);
        }
        if (!node.hasEntrance) return;

        EditorGUI.indentLevel++;
        DrawWallDoorLink(wall, node);
        DrawWallEntranceEnter(wall, node);
        DrawWallEntranceBoatExit(wall, index);
        DrawWallEntranceDoor(wall, node);
        DrawWallEntranceLock(wall, index);
        EditorGUI.indentLevel--;
    }

    // Enter Prompt and Enter Reach, written straight onto the door already standing.
    private void DrawWallEntranceEnter(LevelSelectDesignerData.DesignerWall wall, LevelSelectDesignerData.WallNode node)
    {
        EditorGUI.BeginChangeCheck();
        string prompt = EditorGUILayout.TextField(
            new GUIContent("Enter Prompt", "What the Enter prompt reads at this door. Empty = \"Enter\" " +
                                           "and the level's name. The key is added by the prompt itself."),
            node.enterPrompt ?? "");
        float reach = EditorGUILayout.Slider(
            new GUIContent("Enter Reach", "How near the boat has to be to this door to be offered Enter, " +
                                          "flat across the water. Also the door's trigger sphere, where " +
                                          "souls swimming in are counted into the level."),
            node.enterReach, 0.1f, 20f);
        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, "Door Enter");
        node.enterPrompt = prompt;
        node.enterReach  = reach;
        MarkDirty();

        var door = SceneWallDoor(wall, node);
        if (door == null) return;
        var point  = door.GetComponent<LevelSelectInteractPoint>();
        var sphere = door.GetComponent<SphereCollider>();
        if (point != null)
        {
            Undo.RecordObject(point, "Door Enter");
            point.prompt = prompt;
            point.radius = reach;
        }
        if (sphere != null)
        {
            Undo.RecordObject(sphere, "Door Enter");
            sphere.radius = reach;
        }
    }

    // Which side the boat comes back out on, and how far out — restamped live.
    private void DrawWallEntranceBoatExit(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var node = wall.nodes[index];
        EditorGUI.BeginChangeCheck();
        var side = (LevelSelectDesignerData.WallCarvingSide)EditorGUILayout.EnumPopup(
            new GUIContent("Boat Exit Side", "Which side of the wall the boat comes back out on when it leaves the " +
                                             "level by this door: Left or Right looking along the wall from its first node."),
            node.boatExitSide);
        float distance = EditorGUILayout.FloatField(
            new GUIContent("Boat Spawn Distance", "How far out from the wall's face the boat appears, facing away " +
                                                  "from the wall. The dot on the canvas shows where."),
            node.boatSpawnDistance);
        if (!EditorGUI.EndChangeCheck()) return;

        bool sideChanged = side != node.boatExitSide;
        Undo.RecordObject(_data, "Edit Boat Spawn Distance");
        node.boatExitSide      = side;
        node.boatSpawnDistance = Mathf.Max(0f, distance);
        MarkDirty();

        // The door faces the side the boat comes and goes by, so turning it rebuilds the door.
        if (sideChanged) { RebuildWallEntrancesAfterEdit(wall); return; }

        var door  = SceneWallDoor(wall, node);
        var entry = door != null ? door.GetComponent<LevelSelectWallEntrance>() : null;
        if (entry == null) return;
        Undo.RecordObject(entry, "Edit Boat Spawn Distance");
        StampWallDoorBoatExit(entry, wall, index);
        EditorUtility.SetDirty(entry);
    }

    // The keyhole door in the node's archway: the preset it wears, or the default door with none.
    private void DrawWallEntranceDoor(LevelSelectDesignerData.DesignerWall wall, LevelSelectDesignerData.WallNode node)
    {
        if (!node.hasArchway)
        {
            EditorGUILayout.LabelField("No archway on this node — no door is built; the way in still works.",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }

        FollowFirstDoorPreset();
        var held   = node.doorPreset;
        var picked = DrawPresetRow(
            new GUIContent("Door Preset", "The door presets kept in " + DoorPresetFolder +
                                          ". The door takes the picked one's shape — Edit changes it on every door " +
                                          "using it. None = the default door (the folder's first preset)."),
            held, DoorPresetFolder, "Arena Door",
            () =>
            {
                var made = CreateInstance<ArenaDoorPreset>();
                made.CopyFrom(WallDoorFor(node));
                return made;
            },
            made =>
            {
                if (_data == null) return;
                Undo.RecordObject(_data, "New Door Preset");
                node.doorPreset = made;
                MarkDirty();
                Repaint();
                RebuildWallEntrances(wall);
            });

        if (picked == null)
        {
            string from = _data.defaultDoorPreset != null ? _data.defaultDoorPreset.name : "the default";
            EditorGUILayout.LabelField($"No preset — the door takes {from}'s shape.", EditorStyles.wordWrappedMiniLabel);
        }

        if (picked == held) return;
        Undo.RecordObject(_data, "Load Door Preset");
        node.doorPreset = picked;
        MarkDirty();
        GUI.FocusControl(null);
        RebuildWallEntrancesAfterEdit(wall);
    }

    // Locked, as an arena door: Prompt, Reach, Needs / Triggers Event, Cinematic on unlock.
    // Read by the runtime as the map loads, so nothing to rebuild.
    private void DrawWallEntranceLock(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var node = wall.nodes[index];
        node.doorLock ??= new LevelSelectDesignerData.DesignerDoorLock();
        var doorLock = node.doorLock;

        EditorGUI.BeginChangeCheck();
        bool locked = EditorGUILayout.Toggle(
            new GUIContent("Locked", "The door lets nothing in until it is unlocked by pressing E at it."),
            doorLock.locked);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Door Locked");
            doorLock.locked        = locked;
            doorLock.entranceIndex = node.entranceIndex;
            doorLock.unlockCinematicPinnedAt = WallDoorWorldPosition(wall, index);
            MarkDirty();
        }
        if (!doorLock.locked) return;

        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        string prompt = EditorGUILayout.TextField(
            new GUIContent("Prompt", "What the prompt reads at the door. The key is added by the prompt itself."),
            doorLock.prompt);
        float radius = EditorGUILayout.Slider(
            new GUIContent("Reach", "How near the boat has to be to the door, flat across the water."),
            doorLock.radius, 0f, 20f);
        string needsEvent = DrawEventPicker(new GUIContent("Needs Event",
            "The Event that has to have been triggered before E unlocks this door. None = E unlocks it " +
            "straight away."), doorLock.needsEvent);
        string triggersEvent = DrawTriggersEvent(doorLock.triggersEvent, "unlocking this door");
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Door Unlock");
            doorLock.prompt        = prompt;
            doorLock.radius        = radius;
            doorLock.needsEvent    = needsEvent;
            doorLock.triggersEvent = triggersEvent;
            MarkDirty();
        }

        EditorGUILayout.Space(2);
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.ToggleLeft(new GUIContent("Cinematic on unlock",
            "Pressing E to unlock this door also plays a camera sequence. A Play Once preset that has " +
            "played just unlocks the door."), doorLock.unlockCinematic);
        var  preset = doorLock.unlockCinematicPreset;
        bool pin    = doorLock.unlockCinematicPinCameras;
        if (on)
        {
            EditorGUI.indentLevel++;
            DrawCinematicPresetFields("door", $"walldoor|{wall.wallId}|{node.nodeId}",
                                      "No preset — pressing E only unlocks the door.", ref preset, ref pin);
            EditorGUI.indentLevel--;
        }
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Door Unlock Cinematic");
            if (on != doorLock.unlockCinematic || preset != doorLock.unlockCinematicPreset ||
                pin != doorLock.unlockCinematicPinCameras)
                doorLock.unlockCinematicPinnedAt = WallDoorWorldPosition(wall, index);
            doorLock.unlockCinematic           = on;
            doorLock.unlockCinematicPreset     = preset;
            doorLock.unlockCinematicPinCameras = pin;
            MarkDirty();
            Repaint();
        }
        EditorGUI.indentLevel--;
    }

    // ─────────────────────────────────────────────
    // WHERE IT STANDS
    // ─────────────────────────────────────────────

    /// <summary>The door shape a wall node's door takes: its preset's, else the default door.</summary>
    private ArenaDoorProfile WallDoorFor(LevelSelectDesignerData.WallNode node)
        => node.doorPreset != null ? node.doorPreset.ToProfile() : _data.defaultDoor;

    /// <summary>
    /// Where a wall node's door stands, in the wall's own frame (y up from the rim top) on the water,
    /// and which way it faces — out to its Boat Exit side. False for a node standing alone between gaps.
    /// </summary>
    private bool TryWallDoorPlace(LevelSelectDesignerData.DesignerWall wall, int index, List<WallMesh.Node> nodes,
                                  out Vector3 local, out Vector3 facing)
    {
        local = Vector3.zero; facing = Vector3.forward;
        if (wall == null || index < 0 || index >= wall.nodes.Count) return false;
        if (!WallMesh.PlaceAlong(nodes, wall.closed, index, 0f, out Vector3 at, out Vector3 along)) return false;

        // Left looking along the line, as a carving's and a face's sides are.
        Vector3 left = Vector3.Cross(along, Vector3.up);
        left.y = 0f;
        if (left.sqrMagnitude < 1e-8f) return false;
        left.Normalize();
        facing = wall.nodes[index].boatExitSide == LevelSelectDesignerData.WallCarvingSide.Left ? left : -left;
        local  = new Vector3(at.x, WallWaterY, at.z);
        return true;
    }

    /// <summary>The door's place on the water, in the world. The node's flat place when it has none.</summary>
    private Vector3 WallDoorWorldPosition(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        if (TryWallDoorPlace(wall, index, WallNodes(wall), out Vector3 local, out _))
            return local + Vector3.up * WallRimTopY;
        var p = wall.nodes[index].positionXZ;
        return new Vector3(p.x, WallRimTopY + WallWaterY, p.y);
    }

    /// <summary>Where the boat comes back out of a wall door, in the world, and the way it faces.</summary>
    private bool TryWallDoorBoatExit(LevelSelectDesignerData.DesignerWall wall, int index, List<WallMesh.Node> nodes,
                                     out Vector3 position, out Vector3 forward)
    {
        position = Vector3.zero; forward = Vector3.zero;
        if (!TryWallDoorPlace(wall, index, nodes, out Vector3 local, out Vector3 facing)) return false;

        var node = wall.nodes[index];
        position = local + facing * (wall.thickness * 0.5f + Mathf.Max(0f, node.boatSpawnDistance))
                 + Vector3.up * WallRimTopY;   // the wall stands unrotated at the rim top
        forward  = facing;
        return true;
    }

    private void StampWallDoorBoatExit(LevelSelectWallEntrance entry, LevelSelectDesignerData.DesignerWall wall, int index)
    {
        if (TryWallDoorBoatExit(wall, index, WallNodes(wall), out Vector3 position, out Vector3 forward))
        {
            entry.boatExitPosition = position;
            entry.boatExitForward  = forward;
        }
        else
        {
            entry.boatExitPosition = Vector3.zero;
            entry.boatExitForward  = Vector3.zero;
            Debug.LogWarning($"[WallEntrance] No boat exit for {WallLabel(wall)} node {index + 1} — the boat will " +
                             "go back where it went in when leaving by that door.");
        }
    }

    /// <summary>The door Generate built for this wall node in the open scene, or none.</summary>
    private static LevelSelectEnter SceneWallDoor(LevelSelectDesignerData.DesignerWall wall, LevelSelectDesignerData.WallNode node)
    {
        if (wall == null || node == null || string.IsNullOrEmpty(node.nodeId)) return null;
        foreach (var entry in Object.FindObjectsByType<LevelSelectWallEntrance>(FindObjectsSortMode.None))
            if (entry.wallId == wall.wallId && entry.nodeId == node.nodeId)
                return entry.GetComponent<LevelSelectEnter>();
        return null;
    }

    // ─────────────────────────────────────────────
    // BUILDING
    // ─────────────────────────────────────────────

    private static string WallDoorName(LevelSelectDesignerData.DesignerWall wall, int index)
        => $"{WallMeshName(wall)}_Door{index + 1}";

    /// <summary>
    /// Every entrance on the wall, under an "Entrances" child of it — cleared and built afresh each
    /// time the wall is: the Enter point, trigger sphere and boat exit, and the door when the node
    /// has an archway.
    /// </summary>
    protected override void RefreshWallExtras(LevelSelectDesignerData.DesignerWall wall, GameObject go,
                                              List<WallMesh.Node> nodes)
    {
        var old = go.transform.Find(WallEntrancesChild);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        if (!wall.nodes.Exists(n => n != null && n.hasEntrance)) return;

        var container = new GameObject(WallEntrancesChild);
        Undo.RegisterCreatedObjectUndo(container, "Generate Wall Entrances");
        container.transform.SetParent(go.transform, false);

        FollowFirstDoorPreset();
        int built = 0;

        for (int i = 0; i < wall.nodes.Count; i++)
        {
            var node = wall.nodes[i];
            if (node == null || !node.hasEntrance) continue;

            if (!TryWallDoorPlace(wall, i, nodes, out Vector3 local, out Vector3 facing))
            {
                Debug.LogWarning($"[WallEntrance] {WallLabel(wall)} node {i + 1}: no wall either side — entrance left off.", go);
                continue;
            }

            var entranceGO = new GameObject($"Entrance_{i + 1}");
            Undo.RegisterCreatedObjectUndo(entranceGO, "Generate Wall Entrance");
            entranceGO.transform.SetParent(container.transform, false);
            entranceGO.transform.localPosition = local;
            entranceGO.transform.localRotation = Quaternion.LookRotation(facing, Vector3.up);

            float reach = Mathf.Max(0.01f, node.enterReach);

            var sphere = entranceGO.AddComponent<SphereCollider>();
            sphere.isTrigger = true;
            sphere.radius    = reach;

            var point = entranceGO.AddComponent<LevelSelectInteractPoint>();
            point.prompt = node.enterPrompt ?? "";
            point.radius = reach;

            var enter = entranceGO.AddComponent<LevelSelectEnter>();
            enter.entranceIndex = node.entranceIndex;
            ApplyDoorLink(enter, node.doorLink, LevelSelectDoors.WallKey(wall.wallId, node.nodeId));

            var entry = entranceGO.AddComponent<LevelSelectWallEntrance>();
            entry.wallId = wall.wallId;
            entry.nodeId = node.nodeId;
            StampWallDoorBoatExit(entry, wall, i);

            if (node.hasArchway) BuildWallDoor(wall, i, entranceGO);
            built++;
        }

        Debug.Log($"[WallEntrance] {WallLabel(wall)}: built {built} entrance(s).", go);
    }

    /// <summary>
    /// The keyhole door filling a wall node's archway, as a "Door" child of its entrance: the arena
    /// door's builder, its opening the archway's (straight sides, round top), standing halfway
    /// through the wall with its frame standing proud toward the Boat Exit side.
    /// </summary>
    private void BuildWallDoor(LevelSelectDesignerData.DesignerWall wall, int index, GameObject entranceGO)
    {
        var node = wall.nodes[index];

        // The wall's archway as an arena archway: legs up to where its round springs, the round
        // above — half its width, or less when the opening is lower than that (as WallMesh cuts it).
        float halfW  = Mathf.Max(0.0005f, node.archWidth * 0.5f);
        float round  = Mathf.Max(0.001f, Mathf.Min(halfW, WallBaseDepth + node.archHeight));
        float spring = node.archHeight - round;   // up from the rim top; may be below it

        // The door is built up from y = 0, its legs never below it: a round springing below the rim
        // top moves the door's own zero down to the spring.
        float zero = Mathf.Min(0f, spring);
        var arch = new ArenaArchwayProfile
        {
            openingWidth = node.archWidth,
            legHeight    = spring - zero,
            archHeight   = round,
            thickness    = wall.thickness,
            depth        = wall.thickness,
        };

        float floor  = WallBaseDepth + zero;     // the wall's base, below the door's zero
        float waterY = WallWaterY - zero;        // the water, in the door's frame
        var   shape  = WallDoorFor(node).Resolve(arch, waterY);

        var mesh = SaveGeneratedMesh(WallDoorName(wall, index), BuildArenaDoorMesh(arch, shape, floor, waterY, 0f),
                                     node.doorPreset);
        if (mesh == null) return;

        // The entrance stands on the water; the door's zero is that far up, or the spring.
        var door = NewMeshChild(entranceGO, ArchwayDoorChild, mesh);
        door.transform.localPosition = new Vector3(0f, zero - WallWaterY, 0f);
        door.transform.localRotation = Quaternion.identity;
        door.transform.localScale    = Vector3.one;

        var renderer = door.GetComponent<MeshRenderer>();
        if (renderer != null)
            renderer.sharedMaterial = _data.arenaDoorMaterial != null ? _data.arenaDoorMaterial
                                    : _data.arenaWallMaterial != null ? _data.arenaWallMaterial
                                    : _data.riverMaterial;

        // Solid, as an arena door: the boat stops at it; the way in is the Enter prompt.
        var blocker = door.AddComponent<BoxCollider>();
        blocker.isTrigger = false;
        blocker.center    = mesh.bounds.center;
        blocker.size      = mesh.bounds.size;
    }

    /// <summary>A wall's entrances built again on their own, leaving the wall itself as it is.</summary>
    private void RebuildWallEntrances(LevelSelectDesignerData.DesignerWall wall)
    {
        if (!CanBuildWallsLive) return;
        if (HeldByGenerateLock("RebuildWall", wall?.wallId)) return;
        if (wall == null || wall.nodes.Count < 2) return;

        var record = FindObjectsOfType<WallMesh>().FirstOrDefault(r => r.wallId == wall.wallId);
        if (record == null) { RebuildWall(wall); return; }

        wall.SyncSpotNodes();
        RefreshWallExtras(wall, record.gameObject, WallNodes(wall));
        ApplyOcclusion(record.gameObject, wall.occlusion, wall.occlusionStyle);
        AssetDatabase.SaveAssets();
    }

    private void RebuildWallEntrancesAfterEdit(LevelSelectDesignerData.DesignerWall wall)
        => RebuildAfterEdit($"WallEntrances|{wall.wallId}", () => RebuildWallEntrances(wall));

    /// <summary>
    /// A door preset was just edited: every wall door wearing it is built again with its shape, and —
    /// when it is the first preset the default follows — every wall door with no preset too.
    /// </summary>
    private void TakeWallDoorPreset(ArenaDoorPreset preset, bool isDefault, Dictionary<object, System.Action> rebuilds)
    {
        if (preset == null || _data?.walls == null) return;
        foreach (var wall in _data.walls)
        {
            if (wall?.nodes == null) continue;
            bool touched = wall.nodes.Exists(node =>
                node != null && node.hasEntrance && node.hasArchway &&
                (node.doorPreset == preset || (node.doorPreset == null && isDefault)));
            if (touched)
            {
                var w = wall;
                rebuilds[$"WallEntrances|{w.wallId}"] = () => RebuildWallEntrances(w);
            }
        }
    }

    // ─────────────────────────────────────────────
    // CINEMATICS AND CANVAS
    // ─────────────────────────────────────────────

    /// <summary>Every locked wall door with Cinematic on unlock.</summary>
    private IEnumerable<(LevelSelectDesignerData.DesignerWall wall, int index, LevelSelectDesignerData.DesignerDoorLock doorLock)>
        WallDoorUnlockCinematics()
    {
        if (_data?.walls == null) yield break;
        foreach (var wall in _data.walls)
        {
            if (wall?.nodes == null) continue;
            for (int i = 0; i < wall.nodes.Count; i++)
            {
                var node = wall.nodes[i];
                if (node != null && node.hasEntrance && HasDoorUnlockCinematic(node.doorLock))
                    yield return (wall, i, node.doorLock);
            }
        }
    }

    /// <summary>A wall door's pinned unlock cameras follow its node, as an arena door's do.</summary>
    private void SyncWallDoorPinnedCameras()
    {
        foreach (var (wall, index, doorLock) in WallDoorUnlockCinematics())
        {
            if (!doorLock.unlockCinematicPinCameras) continue;
            var preset = doorLock.unlockCinematicPreset;
            if (preset == null) continue;

            Vector3 at    = WallDoorWorldPosition(wall, index);
            Vector3 delta = at - doorLock.unlockCinematicPinnedAt;
            if (delta.sqrMagnitude < 1e-10f) continue;

            Undo.RecordObject(_data, "Move Node");
            doorLock.unlockCinematicPinnedAt = at;
            ShiftPinnedCameras(preset, delta);
        }
    }

    /// <summary>The wall doors' rows in the Cinematics list.</summary>
    private void DrawWallDoorCinematicRows(List<(LevelSelectDesignerData.DesignerWall wall, int index,
                                           LevelSelectDesignerData.DesignerDoorLock doorLock)> doors)
    {
        foreach (var (wall, index, doorLock) in doors)
        {
            var w = wall; int i = index;
            DrawCinematicRow($"{WallLabel(wall)} node {index + 1} — Entrance unlock",
                "Selects this wall node, as clicking it on the canvas does.",
                () => { PickAlone(WallNodeKind, NodeRef(w.wallId, i)); SelectWall(w.wallId, i); },
                doorLock.unlockCinematicPreset, "no preset — only unlocks the door",
                $"Press E (\"{doorLock.prompt}\", reach {doorLock.radius:0.##}), unlocking the door",
                doorLock.unlockCinematicPinCameras);
        }
    }

    /// <summary>A boat exit dot for every wall door, as the arena doors have.</summary>
    private void DrawWallDoorBoatExits()
    {
        if (_data?.walls == null) return;
        foreach (var wall in _data.walls)
        {
            if (wall?.nodes == null || wall.nodes.Count < 2 || !wall.nodes.Exists(n => n != null && n.hasEntrance)) continue;
            var nodes = WallNodes(wall);
            for (int i = 0; i < wall.nodes.Count; i++)
            {
                if (wall.nodes[i] == null || !wall.nodes[i].hasEntrance) continue;
                if (TryWallDoorBoatExit(wall, i, nodes, out Vector3 world, out Vector3 forward))
                    DrawBoatExitMark(world, forward);
            }
        }
    }
}

#endif
