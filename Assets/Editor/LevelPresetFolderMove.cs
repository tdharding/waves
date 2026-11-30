using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-off: moves the old LevelSelectRiverPresets folder to LevelPresets and sorts its presets
/// into one folder per kind (Water, Structure, Landscape, LandscapeMaps, Lighting, Effects).
///
/// Done through AssetDatabase.MoveAsset so every preset keeps its guid — the worlds, interiors and
/// scenes that hold them stay linked, including anything open and unsaved in the editor. Checks the
/// links before and after and logs every line under [LevelPresetFolderMove].
///
/// Safe to run twice: a second run finds nothing left to move. Delete this file once it has run.
/// </summary>
public static class LevelPresetFolderMove
{
    const string OldFolder = "Assets/ScriptsData/DataScripts/LevelSelectRiverPresets";
    const string Tag = "[LevelPresetFolderMove]";

    static readonly (System.Type type, string folder)[] Kinds =
    {
        (typeof(LevelSelectRiverWaterPreset),     LevelSelectRiverPresetLibrary.WaterFolder),
        (typeof(LevelSelectRiverStructurePreset), LevelSelectRiverPresetLibrary.StructureFolder),
        (typeof(LevelSelectLandscapePreset),      LevelSelectRiverPresetLibrary.LandscapeFolder),
        (typeof(LandscapeMapsPreset),             LevelSelectRiverPresetLibrary.LandscapeMapsFolder),
        (typeof(LevelSelectLightingPreset),       LevelSelectRiverPresetLibrary.LightingFolder),
        (typeof(EffectsPreset),                   LevelSelectRiverPresetLibrary.EffectsFolder),
    };

    [MenuItem("Tools/Scene and Assets/Move Level Presets Into Folders", false, 300)]
    static void Run()
    {
        string root = LevelSelectRiverPresetLibrary.Folder;
        var log = new List<string>();
        int problems = 0;

        // ── Before: every preset's guid, and every link the worlds and scenes hold ──
        string source = AssetDatabase.IsValidFolder(OldFolder) ? OldFolder : root;
        var presetGuids = AssetDatabase.FindAssets("t:ScriptableObject", new[] { source }).ToList();
        var missingBefore = MissingLinks();
        var sceneLinksBefore = SceneLinks(presetGuids);
        log.Add($"Before: {presetGuids.Count} presets in {source}; {missingBefore.Count} missing links in level data.");

        // ── Rename the folder ──
        if (AssetDatabase.IsValidFolder(OldFolder))
        {
            if (AssetDatabase.IsValidFolder(root))
            {
                Debug.LogError($"{Tag} Both {OldFolder} and {root} exist — nothing moved. Merge them by hand.");
                return;
            }
            string err = AssetDatabase.MoveAsset(OldFolder, root);
            if (!string.IsNullOrEmpty(err)) { Debug.LogError($"{Tag} Folder rename failed: {err}"); return; }
            log.Add($"Renamed {OldFolder} → {root}");
        }

        // ── Sort each preset sitting loose in the root into its kind's folder ──
        foreach (string guid in presetGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetDirectoryName(path)?.Replace('\\', '/') != root) continue;

            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            var kind = Kinds.FirstOrDefault(k => k.type == type);
            if (kind.folder == null) { log.Add($"Left in place (no folder for {type?.Name}): {path}"); continue; }

            LevelSelectRiverPresetLibrary.EnsureFolder(kind.folder);
            string dest = $"{kind.folder}/{Path.GetFileName(path)}";
            string err = AssetDatabase.MoveAsset(path, dest);
            if (string.IsNullOrEmpty(err)) log.Add($"Moved {Path.GetFileName(path)} → {kind.folder}");
            else { log.Add($"FAILED {path}: {err}"); problems++; }
        }

        AssetDatabase.Refresh();

        // ── After: same guids, all resolving, no new missing links ──
        foreach (string guid in presetGuids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path) || AssetDatabase.LoadMainAssetAtPath(path) == null)
            { log.Add($"LOST guid {guid}"); problems++; }
        }

        var missingAfter = MissingLinks();
        foreach (string m in missingAfter.Except(missingBefore)) { log.Add($"NEW missing link: {m}"); problems++; }
        foreach (string m in missingBefore) log.Add($"Already missing before the move (unchanged): {m}");

        foreach (var scene in sceneLinksBefore)
        {
            foreach (string guid in scene.Value)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                bool ok = !string.IsNullOrEmpty(path) && AssetDatabase.LoadMainAssetAtPath(path) != null;
                log.Add($"{Path.GetFileName(scene.Key)} → {(ok ? path : "BROKEN " + guid)}");
                if (!ok) problems++;
            }
        }

        foreach (string line in HeldPresets(root)) log.Add(line);

        log.Add(problems == 0 ? "DONE — every link resolves." : $"DONE with {problems} problem(s) — see lines above.");
        foreach (string line in log) Debug.Log($"{Tag} {line}");

        EditorUtility.DisplayDialog("Move Level Presets Into Folders",
            problems == 0 ? "Presets moved. Every world, interior and scene link still resolves."
                          : $"{problems} problem(s) — see the Console ({Tag}).", "OK");
    }

    /// <summary>Every object link in level and interior data that points at something now gone.</summary>
    static List<string> MissingLinks()
    {
        var missing = new List<string>();
        var guids = AssetDatabase.FindAssets("t:LevelSelectDesignerData")
                    .Concat(AssetDatabase.FindAssets("t:InteriorDesignerData"));

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null) continue;

            var it = new SerializedObject(asset).GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                if (it.objectReferenceValue == null && it.objectReferenceEntityIdValue != EntityId.None)
                    missing.Add($"{Path.GetFileName(path)} › {it.propertyPath}");
            }
        }
        return missing;
    }

    /// <summary>Each level's and interior's links into the preset folder, where they now point.</summary>
    static List<string> HeldPresets(string root)
    {
        var lines = new List<string>();
        var guids = AssetDatabase.FindAssets("t:LevelSelectDesignerData")
                    .Concat(AssetDatabase.FindAssets("t:InteriorDesignerData"));

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var asset = AssetDatabase.LoadMainAssetAtPath(path);
            if (asset == null) continue;

            var it = new SerializedObject(asset).GetIterator();
            while (it.Next(true))
            {
                if (it.propertyType != SerializedPropertyType.ObjectReference || it.objectReferenceValue == null) continue;
                string held = AssetDatabase.GetAssetPath(it.objectReferenceValue);
                if (held.StartsWith(root + "/"))
                    lines.Add($"{Path.GetFileName(path)} › {it.propertyPath} → {held}");
            }
        }
        return lines;
    }

    /// <summary>Which of the presets each level and interior scene file points at, by guid.</summary>
    static Dictionary<string, List<string>> SceneLinks(List<string> presetGuids)
    {
        var links = new Dictionary<string, List<string>>();
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string text = File.ReadAllText(path);
            var held = presetGuids.Where(text.Contains).ToList();
            if (held.Count > 0) links[path] = held;
        }
        return links;
    }
}
