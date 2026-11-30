using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Locked arena doors and the soul path stop off points that wait for them.
///
/// A door is ticked Locked in its arena's Entrances box: sailing into it does nothing until it
/// is unlocked — for now by pressing E at the door, offered only once the soul juice has reached
/// the stop off point waiting for it. A stop off point is a pool destination on a soul juice path:
/// the juice goes right round the pool and holds there, the fish on it circle, until its Release
/// Criteria (Door Unlock: one of the locked doors) is met. The canvas marks each with a stop sign
/// in the Souls tool. The runtime is TravellingSoulFishController.Stops.
/// </summary>
public partial class ExternalEnvironmentDesigner
{
    // ─────────────────────────────────────────────
    // ARENA ENTRANCES
    // ─────────────────────────────────────────────

    /// <summary>The Locked tick in one arena entrance's box, with its unlock under it.</summary>
    private void DrawEntranceDoorLock(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        var doorLock = arena.DoorLockAt(entranceIndex);

        EditorGUI.BeginChangeCheck();
        bool locked = EditorGUILayout.Toggle(
            new GUIContent("Locked", "Sailing into this door does nothing until it is unlocked."),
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
        var unlock = (LevelSelectDesignerData.DoorUnlock)EditorGUILayout.EnumPopup(
            new GUIContent("Unlock", "How the door is unlocked. Press E: at the door, once the soul juice has " +
                                     "reached the soul path stop off point waiting for it."),
            doorLock.unlock);
        string prompt = EditorGUILayout.TextField(
            new GUIContent("Prompt", "What the prompt reads at the door. The key is added by the prompt itself."),
            doorLock.prompt);
        float radius = EditorGUILayout.Slider(
            new GUIContent("Reach", "How near the boat has to be to the door, flat across the water."),
            doorLock.radius, 0f, 20f);
        string needsEvent = DrawEventPicker(new GUIContent("Needs Event",
            "The Event that has to have been triggered before E unlocks this door. None = the soul juice " +
            "going right round the stop off point that waits for this door."), doorLock.needsEvent);
        string triggersEvent = DrawTriggersEvent(doorLock.triggersEvent, "unlocking this door");
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Door Unlock");
            doorLock.unlock        = unlock;
            doorLock.prompt        = prompt;
            doorLock.radius        = radius;
            doorLock.needsEvent    = needsEvent;
            doorLock.triggersEvent = triggersEvent;
            MarkDirty();
        }

        var waiting = StopsWaitingFor(arena.nodeId, entranceIndex);
        if (!string.IsNullOrEmpty(doorLock.needsEvent))
            foreach (string stop in waiting)
                EditorGUILayout.LabelField("Stop", stop, EditorStyles.miniLabel);
        else if (waiting.Count == 0)
            EditorGUILayout.HelpBox("No soul path stop off point waits for this door, so it can't be unlocked. " +
                                    "Choose it as a stop's Door in the Souls tool.", MessageType.Warning);
        else
            foreach (string stop in waiting)
                EditorGUILayout.LabelField("Stop", stop, EditorStyles.miniLabel);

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

    /// <summary>The stop off points on soul juice paths whose Door is this one.</summary>
    private List<string> StopsWaitingFor(string arenaNodeId, int entranceIndex)
    {
        var labels = new List<string>();
        foreach (var route in _data.soulRoutes)
        {
            if (route == null || !_data.RouteStartsAtSoulJuiceTank(route)) continue;
            foreach (var point in route.points)
                if (point != null && point.stop &&
                    point.releaseCriteria == LevelSelectDesignerData.SoulRoutePoint.ReleaseCriteria.DoorUnlock &&
                    point.releaseDoorArena == arenaNodeId && point.releaseDoorEntrance == entranceIndex)
                    labels.Add($"{route.displayName}, pool {NodeLabel(point.nodeId)}");
        }
        return labels;
    }

    // ─────────────────────────────────────────────
    // SOUL PATH STOP OFF POINTS
    // ─────────────────────────────────────────────

    /// <summary>
    /// Under a pool destination on a soul juice path: the Stop Off Point tick, with its Release
    /// Criteria and (Door Unlock) the locked door it waits for.
    /// </summary>
    private void DrawRoutePointStop(LevelSelectDesignerData.SoulRoute route, LevelSelectDesignerData.SoulRoutePoint point)
    {
        if (!_data.RouteStartsAtSoulJuiceTank(route) || _data.PoolAt(point.nodeId) == null) return;

        EditorGUI.BeginChangeCheck();
        bool stop = EditorGUILayout.Toggle(
            new GUIContent("Stop Off Point", "The soul juice goes right round this pool and holds there, and the " +
                                             "fish on it circle the pool, until the Release Criteria is met."),
            point.stop);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Stop Off Point");
            point.stop = stop;
            MarkDirty();
        }

        if (!point.stop) return;

        EditorGUI.indentLevel++;

        EditorGUI.BeginChangeCheck();
        var criteria = (LevelSelectDesignerData.SoulRoutePoint.ReleaseCriteria)EditorGUILayout.EnumPopup(
            new GUIContent("Release Criteria", "What lets the soul juice and fish on from here."),
            point.releaseCriteria);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Stop Release Criteria");
            point.releaseCriteria = criteria;
            MarkDirty();
        }

        if (point.releaseCriteria == LevelSelectDesignerData.SoulRoutePoint.ReleaseCriteria.DoorUnlock)
            DrawStopDoor(point);

        EditorGUI.BeginChangeCheck();
        string triggersEvent = DrawTriggersEvent(point.triggersEvent,
            "the soul juice going right round this pool");
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Stop Triggers Event");
            point.triggersEvent = triggersEvent;
            MarkDirty();
        }

        EditorGUI.indentLevel--;
    }

    // The Door dropdown: every arena door ticked Locked.
    private void DrawStopDoor(LevelSelectDesignerData.SoulRoutePoint point)
    {
        var arenas  = new List<string>();
        var doors   = new List<int>();
        var options = new List<GUIContent> { new GUIContent("(none)") };

        foreach (var arena in _data.arenas)
        {
            if (arena?.doorLocks == null) continue;
            foreach (var doorLock in arena.doorLocks)
            {
                if (doorLock == null || !doorLock.locked) continue;
                arenas.Add(arena.nodeId);
                doors.Add(doorLock.entranceIndex);
                options.Add(new GUIContent($"{ArenaLabel(arena.nodeId)} — Entrance {doorLock.entranceIndex}"));
            }
        }

        int current = 0;
        for (int i = 0; i < arenas.Count; i++)
            if (arenas[i] == point.releaseDoorArena && doors[i] == point.releaseDoorEntrance) current = i + 1;

        // Chosen once, but no longer ticked Locked: kept and said so until another is picked.
        bool stale = current == 0 && !string.IsNullOrEmpty(point.releaseDoorArena) && point.releaseDoorEntrance >= 0;
        if (stale)
        {
            options.Add(new GUIContent($"{ArenaLabel(point.releaseDoorArena)} — Entrance {point.releaseDoorEntrance} " +
                                       "(not locked)"));
            current = options.Count - 1;
        }

        EditorGUI.BeginChangeCheck();
        int picked = EditorGUILayout.Popup(
            new GUIContent("Door", "The locked arena door whose unlocking releases this stop."),
            current, options.ToArray());
        if (EditorGUI.EndChangeCheck() && picked != current)
        {
            Undo.RecordObject(_data, "Stop Door");
            bool isDoor = picked >= 1 && picked <= arenas.Count;
            point.releaseDoorArena    = isDoor ? arenas[picked - 1] : "";
            point.releaseDoorEntrance = isDoor ? doors[picked - 1] : -1;
            MarkDirty();
        }

        if (arenas.Count == 0)
            EditorGUILayout.HelpBox("No locked doors — tick Locked on an arena entrance (arena panel, Entrances).",
                                    MessageType.Info);
        else if (stale)
            EditorGUILayout.HelpBox("That door isn't ticked Locked, so this stop doesn't hold.", MessageType.Warning);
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
                if (point != null && point.stop && _data.PoolAt(point.nodeId) != null)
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

        Handles.color = colour;
        Handles.DrawAAConvexPolygon(face);
        Handles.color = Color.white;
        DrawSolidLine(Mathf.Max(1f, size * 0.09f), edge);
    }
}
