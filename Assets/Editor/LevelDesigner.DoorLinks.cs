using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Where a door leads: another Level Designer level, and the door in it the boat comes out of.
/// Every arena door (in its arena's Entrances box) and every wall entrance has the two drop downs,
/// Level then Door. Generate writes the link onto the door it builds (<see cref="LevelSelectEnter"/>:
/// the level's scene and the door there); pressing E loads that scene and the boat comes out of
/// that door. Picking a level switches its scene on in Build Settings so the game can load it.
/// </summary>
public partial class LevelDesigner
{
    private static readonly HashSet<string> _doorListLogged = new HashSet<string>();   // TEMP [DoorLink] list log

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// Level and Door for one door. True when either changed, the link already written (with undo
    /// on the designer data).
    /// </summary>
    private bool DrawDoorLinkRows(LevelSelectDesignerData.DesignerDoorLink link)
    {
        if (link == null) return false;
        bool changed = false;

        // ── Level: every other Level Designer level ──
        var levels = OtherLevels();
        var names  = new string[levels.Count + 1];
        names[0] = "(none)";
        int current = 0;
        for (int i = 0; i < levels.Count; i++)
        {
            names[i + 1] = levels[i].name;
            if (levels[i] == link.level) current = i + 1;
        }

        EditorGUI.BeginChangeCheck();
        int picked = EditorGUILayout.Popup(
            new GUIContent("Level", "The Level Designer level this door leads into."), current, names);
        if (EditorGUI.EndChangeCheck() && picked != current)
        {
            Undo.RecordObject(_data, "Door Level");
            link.level       = picked > 0 ? levels[picked - 1] : null;
            link.arenaNodeId = "";
            link.entrance    = 0;
            link.wallId      = "";
            link.wallNodeId  = "";
            if (link.level != null) SwitchOnInBuildSettings(link.level);
            MarkDirty();
            changed = true;
        }

        if (link.level == null)
        {
            EditorGUILayout.LabelField("No level picked — the door leads nowhere.", EditorStyles.miniLabel);
            return changed;
        }

        // ── Door: that level's arena doors and wall entrances ──
        var doors = DoorsOf(link.level);
        // TEMP: what the Door drop down lists, once per level per session.
        if (_doorListLogged.Add(link.level.name))
            Debug.Log($"[DoorLink] '{link.level.name}' doors listed ({doors.Count}): " +
                      string.Join(", ", doors.ConvertAll(d => d.label)) +
                      $"  | picked: arena '{link.arenaNodeId}' entrance {link.entrance}, wall '{link.wallId}' node '{link.wallNodeId}'");
        if (doors.Count == 0)
        {
            EditorGUILayout.LabelField("That level has no doors — add an arena or a wall entrance there.",
                                       EditorStyles.miniLabel);
            return changed;
        }

        var labels = new string[doors.Count + 1];
        labels[0] = "(none)";
        int currentDoor = 0;
        for (int i = 0; i < doors.Count; i++)
        {
            labels[i + 1] = doors[i].label;
            if (link.HasDoor && doors[i].Is(link)) currentDoor = i + 1;
        }

        EditorGUI.BeginChangeCheck();
        int pickedDoor = EditorGUILayout.Popup(
            new GUIContent("Door", "The door in that level the boat comes out of, at its boat exit."),
            currentDoor, labels);
        if (EditorGUI.EndChangeCheck() && pickedDoor != currentDoor)
        {
            Undo.RecordObject(_data, "Door Link");
            var door = pickedDoor > 0 ? doors[pickedDoor - 1] : default;
            link.arenaNodeId = door.arenaNodeId ?? "";
            link.entrance    = door.entrance;
            link.wallId      = door.wallId ?? "";
            link.wallNodeId  = door.wallNodeId ?? "";
            MarkDirty();
            changed = true;
        }

        if (!link.HasDoor)
            EditorGUILayout.LabelField("No door picked — the door leads nowhere.", EditorStyles.miniLabel);
        else if (currentDoor == 0)
            EditorGUILayout.LabelField("The picked door no longer stands in that level — pick it again.",
                                       EditorStyles.miniLabel);
        else if (string.IsNullOrEmpty(link.level.targetScenePath))
            EditorGUILayout.LabelField("That level has no scene yet.", EditorStyles.miniLabel);

        return changed;
    }

    /// <summary>An arena door's Level and Door, written straight onto the door already standing.</summary>
    private void DrawArenaDoorLink(LevelSelectDesignerData.DesignerArena arena, int entranceIndex)
    {
        var link = arena.DoorLinkAt(entranceIndex);
        if (link == null || !DrawDoorLinkRows(link)) return;

        var door = SceneArenaDoor(arena, entranceIndex);
        if (door == null) return;
        Undo.RecordObject(door, "Door Link");
        ApplyDoorLink(door, link, LevelSelectDoors.ArenaKey(arena.nodeId, entranceIndex));
        EditorUtility.SetDirty(door);
    }

    /// <summary>A wall entrance's Level and Door; the wall's entrances are built again with it.</summary>
    private void DrawWallDoorLink(LevelSelectDesignerData.DesignerWall wall, LevelSelectDesignerData.WallNode node)
    {
        node.doorLink ??= new LevelSelectDesignerData.DesignerDoorLink();
        if (DrawDoorLinkRows(node.doorLink)) RebuildWallEntrancesAfterEdit(wall);
    }

    // ─────────────────────────────────────────────
    // ONTO THE DOOR
    // ─────────────────────────────────────────────

    /// <summary>
    /// Writes a door's own name and where it leads onto its <see cref="LevelSelectEnter"/>: the
    /// level's scene and the door there. Unlinked, it leads nowhere and says so.
    /// </summary>
    private static void ApplyDoorLink(LevelSelectEnter enter, LevelSelectDesignerData.DesignerDoorLink link, string ownKey)
    {
        enter.doorKey = ownKey;

        if (link != null && link.IsSet && !string.IsNullOrEmpty(link.level.targetScenePath))
        {
            enter.toScene     = Path.GetFileNameWithoutExtension(link.level.targetScenePath);
            enter.toDoorKey   = link.DoorKey;
            enter.toLevelName = link.level.name;
        }
        else
        {
            enter.toScene     = "";
            enter.toDoorKey   = "";
            enter.toLevelName = "";
            Debug.LogWarning($"[DoorLink] '{enter.name}' has no Level and Door picked (or the level has no scene) — " +
                             "it leads nowhere.", enter);
        }
        enter.sceneToLoad = enter.toScene;
    }

    // ─────────────────────────────────────────────
    // LEVELS
    // ─────────────────────────────────────────────

    /// <summary>Every Level Designer level in the project but the one open, by name.</summary>
    private List<LevelSelectDesignerData> OtherLevels()
    {
        if (_levelOptions == null)
        {
            var found = new List<LevelSelectDesignerData>();
            foreach (var guid in AssetDatabase.FindAssets("t:LevelSelectDesignerData"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<LevelSelectDesignerData>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null) found.Add(asset);
            }
            found.Sort((a, b) => string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
            _levelOptions = found.ToArray();
        }

        var list = new List<LevelSelectDesignerData>();
        foreach (var level in _levelOptions)
            if (level != null && level != _sourceData) list.Add(level);
        return list;
    }

    /// <summary>The level's scene in Build Settings and switched on, so a door can load it.</summary>
    private static void SwitchOnInBuildSettings(LevelSelectDesignerData level)
    {
        string path = level.targetScenePath;
        if (string.IsNullOrEmpty(path)) return;

        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        int at = scenes.FindIndex(s => s.path == path);
        if (at >= 0 && scenes[at].enabled) return;

        if (at >= 0) scenes[at] = new EditorBuildSettingsScene(path, true);
        else         scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        Debug.Log($"[DoorLink] '{level.name}' scene switched on in Build Settings ({path}).");
    }
}

#endif
