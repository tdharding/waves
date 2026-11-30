using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The one Save every main tuner uses (River, NomKabar Structure Material, Landscape, Lighting,
/// and the Fog Map window) — the Save button, the ten-minute reminder, the "unsaved changes"
/// prompts and Save as New all come through here.
///
/// Before a preset is overwritten, the file as it is on disk is copied into
/// <c>Waves/TunerHistory/&lt;preset&gt;/</c>, and every Save adds an entry to that folder's
/// <c>history.txt</c>: when, which tuner, which way it was saved, and each change as
/// "old → new". Copies are never deleted. To go back, copy a dated .asset over the preset.
///
/// Built 2026-11-22 after a save with no dialog (the close prompt) wrote play-mode-reverted
/// lighting over a tuned preset and left nothing to recover it from.
/// </summary>
public static class TunerSave
{
    /// <summary>Which way a Save was made, as written in the history.</summary>
    public enum Route { SaveButton, Reminder, ClosePrompt, SwitchPrompt, BeforePreview }

    /// <summary>Outside Assets, so Unity never imports the copies.</summary>
    public static string HistoryRoot =>
        Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "TunerHistory");

    /// <summary>
    /// Asks (when <paramref name="ask"/>), keeps a copy of the preset file, writes the tuner's
    /// values with <paramref name="write"/>, saves the asset and records it. Returns false if
    /// cancelled. <paramref name="question"/> is the first line of the dialog ("Overwrite X with …?").
    /// </summary>
    public static bool Save<T>(string tuner, string dialogTitle, string question,
                               T preset, Action<T> write,
                               Route route, string reminder = null, bool ask = true)
        where T : ScriptableObject
    {
        if (preset == null) return false;

        var changes = TunerSaveChanges.List(preset, write);

        if (ask && !EditorUtility.DisplayDialog(
                dialogTitle,
                reminder + question + "\n\n" +
                TunerSaveChanges.Describe(changes) +
                "\n\nPrevious values are kept in TunerHistory.",
                "Save", "Cancel"))
            return false;

        string copy = CopyBeforeSave(preset);

        Undo.RecordObject(preset, $"Save {preset.name}");
        write(preset);
        EditorUtility.SetDirty(preset);
        AssetDatabase.SaveAssetIfDirty(preset);

        Record(preset, tuner, RouteText(route), changes, copy);
        Debug.Log($"[{tuner}] Saved to {preset.name}" +
                  (copy != null ? $" (previous file kept: {copy})" : ""));
        return true;
    }

    /// <summary>
    /// For a window that edits the asset itself (the Fog Map): <paramref name="changes"/> are
    /// already listed by the window against its last-saved state. Keeps a copy of the file on
    /// disk, saves the asset and records it. No dialog — the window asks its own way, if at all.
    /// </summary>
    public static void SaveEdited(ScriptableObject asset, string tuner, Route route, List<string> changes)
    {
        if (asset == null) return;

        string copy = CopyBeforeSave(asset);
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);

        Record(asset, tuner, RouteText(route), changes ?? new List<string>(), copy);
        Debug.Log($"[{tuner}] Saved to {asset.name}" +
                  (copy != null ? $" (previous file kept: {copy})" : ""));
    }

    /// <summary>A new preset made with Save as New: its history starts here.</summary>
    public static void RecordNew(ScriptableObject preset, string tuner)
    {
        if (preset == null) return;
        Record(preset, tuner, "Save as New — preset created from the tuner's values",
               new List<string>(), null);
    }

    // ─────────────────────────────────────────────────────────────

    private static string RouteText(Route route)
    {
        string how = route switch
        {
            Route.SaveButton  => "Save button",
            Route.Reminder    => "10-minute reminder",
            Route.ClosePrompt   => "unsaved-changes prompt on close",
            Route.SwitchPrompt  => "unsaved-changes prompt on picking another one",
            Route.BeforePreview => "saved first by Refresh Preview",
            _                 => route.ToString(),
        };
        return EditorApplication.isPlaying ? how + ", during play mode" : how;
    }

    private static string FolderFor(ScriptableObject preset)
    {
        string name = preset.name;
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        string folder = Path.Combine(HistoryRoot, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // The preset as it is on disk, before this Save writes over it. Null if there is no file.
    private static string CopyBeforeSave(ScriptableObject preset)
    {
        try
        {
            string assetPath = AssetDatabase.GetAssetPath(preset);
            if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return null;

            string folder = FolderFor(preset);
            string stamp  = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
            string target = Path.Combine(folder, $"{stamp}.asset");
            for (int n = 2; File.Exists(target); n++)
                target = Path.Combine(folder, $"{stamp} ({n}).asset");

            File.Copy(assetPath, target);
            return Path.GetFileName(target);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[TunerSave] Could not keep a copy of {preset.name} before saving: {e.Message}");
            return null;
        }
    }

    private static void Record(ScriptableObject preset, string tuner, string how,
                               List<string> changes, string copy)
    {
        try
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== {DateTime.Now:yyyy-MM-dd HH:mm:ss}  ·  {tuner}  ·  {how}");
            sb.AppendLine($"Preset: {AssetDatabase.GetAssetPath(preset)}");
            if (copy != null) sb.AppendLine($"Previous file kept as: {copy}");
            if (changes.Count == 0) sb.AppendLine("No changes listed.");
            else
            {
                sb.AppendLine(changes.Count == 1 ? "1 change (old → new):" : $"{changes.Count} changes (old → new):");
                foreach (var c in changes) sb.AppendLine("  • " + c);
            }
            sb.AppendLine();

            File.AppendAllText(Path.Combine(FolderFor(preset), "history.txt"), sb.ToString(),
                               new UTF8Encoding(false));
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[TunerSave] Could not write the history for {preset.name}: {e.Message}");
        }
    }
}

#endif
