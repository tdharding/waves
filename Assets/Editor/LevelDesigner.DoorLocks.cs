using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Locked arena doors and soul path stop off points — both wait on Events.
///
/// A door is ticked Locked in its arena's Entrances box: it lets nothing in until it is unlocked
/// by pressing E at it, offered once its Needs Event has been triggered (straight away without
/// one). The runtime is LevelSelectArenaController's locked doors. A stop off point is a pool
/// destination on a soul juice path: the juice goes right round the pool and holds there, the
/// fish on it circle, until its Needs Event has been triggered. The canvas marks each with a stop
/// sign in the Souls tool. The runtime is TravellingSoulFishController.Stops.
/// </summary>
public partial class LevelDesigner
{
    // ─────────────────────────────────────────────
    // ARENA ENTRANCES
    // ─────────────────────────────────────────────

    /// <summary>
    /// One door's Enter Prompt and Enter Reach. The primary door's live on the arena, each other
    /// door's on its secondary entrance; an entrance with neither has no door. Generate builds the
    /// door from them; a change here is written straight onto the door already standing.
    /// </summary>
    private void DrawEntranceEnter(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        bool primary = entranceIndex == arena.entranceIndex;
        var  sec     = primary ? null
                     : arena.secondaryEntrances?.Find(s => s != null && s.entranceIndex == entranceIndex);
        if (!primary && sec == null) return;

        string prompt = primary ? arena.enterPrompt : sec.enterPrompt;
        float  reach  = primary ? arena.enterReach  : sec.enterReach;

        EditorGUI.BeginChangeCheck();
        prompt = EditorGUILayout.TextField(
            new GUIContent("Enter Prompt", "What the Enter prompt reads at this door. Empty = \"Enter\" " +
                                           "and the level's name. The key is added by the prompt itself."),
            prompt ?? "");
        reach = EditorGUILayout.Slider(
            new GUIContent("Enter Reach", "How near the boat has to be to this door to be offered Enter, " +
                                          "flat across the water. Also the door's trigger sphere, where " +
                                          "souls swimming in are counted into the level."),
            reach, 0.1f, 20f);
        if (!EditorGUI.EndChangeCheck()) return;

        Undo.RecordObject(_data, "Door Enter");
        if (primary) { arena.enterPrompt = prompt; arena.enterReach = reach; }
        else         { sec.enterPrompt   = prompt; sec.enterReach   = reach; }
        MarkDirty();

        // The door already standing takes it now, as the boat exits do.
        var door = SceneArenaDoor(arena, entranceIndex);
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

    /// <summary>The door Generate built for this entrance in the open scene, or none.</summary>
    private static LevelSelectEnter SceneArenaDoor(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        foreach (var tag in Object.FindObjectsByType<LevelSelectDesignerArenaTag>(FindObjectsSortMode.None))
        {
            if (tag.nodeId != arena.nodeId) continue;
            foreach (var enter in tag.GetComponentsInChildren<LevelSelectEnter>(true))
                if (enter.entranceIndex == entranceIndex) return enter;
        }
        return null;
    }

    /// <summary>The Locked tick in one arena entrance's box, with its unlock under it.</summary>
    private void DrawEntranceDoorLock(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        var doorLock = arena.DoorLockAt(entranceIndex);

        EditorGUI.BeginChangeCheck();
        bool locked = EditorGUILayout.Toggle(
            new GUIContent("Locked", "The door lets nothing in until it is unlocked by pressing E at it."),
            doorLock is { locked: true });
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Door Locked");
            arena.doorLocks ??= new List<LevelSelectDesignerData.DesignerDoorLock>();
            if (doorLock == null)
            {
                doorLock = new LevelSelectDesignerData.DesignerDoorLock { entranceIndex = entranceIndex };
                arena.doorLocks.Add(doorLock);
            }
            doorLock.locked = locked;
            // Its unlock cinematic's pinned cameras start from where the door stands now.
            doorLock.unlockCinematicPinnedAt = DoorNodePosition(arena, entranceIndex);
            MarkDirty();
        }

        if (doorLock == null || !doorLock.locked) return;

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

        DrawDoorUnlockCinematic(arena, doorLock);

        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// The locked door's Cinematic on unlock: the same Preset, Open and Pin Cameras as a node's. Its
    /// trigger is always the door's own Press E (the Prompt and Reach above) — the press that
    /// unlocks the door plays it too. Read by the runtime as the map loads, so nothing to rebuild.
    /// </summary>
    private void DrawDoorUnlockCinematic(LevelSelectDesignerData.DesignerArena arena,
                                         LevelSelectDesignerData.DesignerDoorLock doorLock)
    {
        EditorGUILayout.Space(2);
        EditorGUI.BeginChangeCheck();
        bool on = EditorGUILayout.ToggleLeft(new GUIContent("Cinematic on unlock",
            "Pressing E to unlock this door also plays a camera sequence. A Play Once preset that has " +
            "played just unlocks the door."),
            doorLock.unlockCinematic);

        var  preset    = doorLock.unlockCinematicPreset;
        bool pin       = doorLock.unlockCinematicPinCameras;
        if (on)
        {
            EditorGUI.indentLevel++;
            DrawCinematicPresetFields("door", $"door|{arena.nodeId}|{doorLock.entranceIndex}",
                                      "No preset — pressing E only unlocks the door.", ref preset, ref pin);
            EditorGUI.indentLevel--;
        }
        bool changed = EditorGUI.EndChangeCheck();
        if (!changed) return;

        Undo.RecordObject(_data, "Door Unlock Cinematic");
        // Pinning starts from where the door stands now — on switching it on, or on a new preset.
        if (on != doorLock.unlockCinematic || preset != doorLock.unlockCinematicPreset ||
            pin != doorLock.unlockCinematicPinCameras)
            doorLock.unlockCinematicPinnedAt = DoorNodePosition(arena, doorLock.entranceIndex);
        doorLock.unlockCinematic           = on;
        doorLock.unlockCinematicPreset     = preset;
        doorLock.unlockCinematicPinCameras = pin;
        MarkDirty();
        Repaint();
    }

    /// <summary>A locked door whose unlock plays a cinematic.</summary>
    private static bool HasDoorUnlockCinematic(LevelSelectDesignerData.DesignerDoorLock doorLock)
        => doorLock != null && doorLock.locked && doorLock.unlockCinematic;

    /// <summary>Every locked door in the map with Cinematic on unlock, with its arena.</summary>
    private IEnumerable<(LevelSelectDesignerData.DesignerArena arena, LevelSelectDesignerData.DesignerDoorLock doorLock)>
        DoorUnlockCinematics()
    {
        foreach (var arena in _data.arenas)
        {
            if (arena?.doorLocks == null) continue;
            foreach (var doorLock in arena.doorLocks)
                if (HasDoorUnlockCinematic(doorLock)) yield return (arena, doorLock);
        }
    }

    /// <summary>
    /// Where a door's node stands: the arena's own node for its primary entrance, otherwise that
    /// entrance's node (the arena's when it has none).
    /// </summary>
    private Vector3 DoorNodePosition(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        string nodeId = entranceIndex == arena.entranceIndex
            ? arena.nodeId
            : arena.secondaryEntrances?.Find(s => s != null && s.entranceIndex == entranceIndex)?.nodeId;
        return _data.NodeWorldPosition(string.IsNullOrEmpty(nodeId) ? arena.nodeId : nodeId);
    }

    // ─────────────────────────────────────────────
    // SOUL PATH STOP OFF POINTS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Under every destination on a soul path: its Needs Event (the soul juice and fish wait there
    /// until it is triggered) and Triggers Event (fired when the soul juice reaches it). A pool on a
    /// soul juice path can be a Stop Off Point first — the juice goes right round the pool instead,
    /// it holds for good with no Needs Event, and its Event fires once the juice is right round.
    /// </summary>
    private void DrawRoutePointEvents(LevelSelectDesignerData.SoulRoute route, LevelSelectDesignerData.SoulRoutePoint point)
    {
        bool canStop = _data.RouteStartsAtSoulJuiceTank(route) &&
                       (_data.PoolAt(point.nodeId) != null ||
                        point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower);

        if (canStop)
        {
            EditorGUI.BeginChangeCheck();
            bool stop = EditorGUILayout.Toggle(
                new GUIContent("Stop Off Point", "The soul juice goes right round this pool (or this tower's ring) and " +
                                                 "holds there, and the fish on it circle it, until its Needs Event is triggered."),
                point.stop);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_data, "Stop Off Point");
                point.stop = stop;
                MarkDirty();
            }
        }

        bool isStop = canStop && point.stop;
        if (isStop) EditorGUI.indentLevel++;

        EditorGUI.BeginChangeCheck();
        string needsEvent = DrawEventPicker(new GUIContent("Needs Event", isStop
            ? "The Event that lets the soul juice and fish on from here once it has been triggered. " +
              "None = they hold here for good."
            : "The soul juice and fish stop at this destination until this Event is triggered. " +
              "None = they don't stop."), point.needsEvent);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Destination Needs Event");
            point.needsEvent = needsEvent;
            MarkDirty();
        }
        if (isStop && string.IsNullOrEmpty(point.needsEvent))
            EditorGUILayout.HelpBox("No Needs Event — the soul juice and fish hold here for good.", MessageType.Info);

        EditorGUI.BeginChangeCheck();
        string triggersEvent = DrawTriggersEvent(point.triggersEvent, isStop
            ? "the soul juice going right round this pool"
            : "the soul juice reaching this destination");
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Destination Triggers Event");
            point.triggersEvent = triggersEvent;
            MarkDirty();
        }

        if (isStop) EditorGUI.indentLevel--;
    }

    // ─────────────────────────────────────────────
    // CANVAS
    // ─────────────────────────────────────────────

    /// <summary>A small stop sign on every stop off point, in the Souls tool.</summary>
    private void DrawSoulStopSigns()
    {
        if (_mode != DesignerMode.SoulRoute) return;
        if (Event.current.type != EventType.Repaint) return;
        if (_data?.soulRoutes == null) return;

        float size   = Mathf.Max(LevelSelectDesignerSettings.SoulStopSignSize, 2f);
        Color colour = LevelSelectDesignerSettings.SoulStopSignColour;

        foreach (var route in _data.soulRoutes)
        {
            if (route == null || !_data.RouteStartsAtSoulJuiceTank(route)) continue;
            foreach (var point in route.points)
                if (point != null && point.stop &&
                    (_data.PoolAt(point.nodeId) != null ||
                     point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower))
                    DrawStopSign(WorldToCanvas(WorldPosOfNode(point.nodeId)), size, colour);
        }
    }

    // A filled octagon with a white edge just inside it.
    private static void DrawStopSign(Vector2 centre, float size, Color colour)
    {
        float r    = size * 0.5f;
        var   face = new Vector3[8];
        var   edge = new Vector3[9];
        for (int i = 0; i < 8; i++)
        {
            float   a   = (22.5f + 45f * i) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            face[i] = centre + dir * r;
            edge[i] = centre + dir * r * 0.8f;
        }
        edge[8] = edge[0];

        Handles.color = Faded(colour);
        Handles.DrawAAConvexPolygon(face);
        Handles.color = Faded(Color.white);
        DrawSolidLine(Mathf.Max(1f, size * 0.09f), edge);
    }
}
