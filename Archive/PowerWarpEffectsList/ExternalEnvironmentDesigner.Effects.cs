using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// ScenePresets › Effects Preset: the world's screen effects. The row picks the preset; under it
/// the Power Warps list fills itself from every lollipop with Power Warp Effect ticked in the
/// scene, one entry each, carrying that tower's settings. An entry whose tower is unticked or
/// gone stays, greyed and marked deleted, so ticking it again brings its settings back.
/// </summary>
public partial class ExternalEnvironmentDesigner
{
    private bool _foldPowerWarps = true;
    private readonly HashSet<string> _openPowerWarps = new HashSet<string>();
    private double _nextPowerWarpSync;

    private void DrawEffectsPresetSection()
    {
        var effects = DrawPresetRow(
            new GUIContent("Effects Preset",
                           "This world's screen effects — so far the Power Warp round each lollipop with " +
                           "Power Warp Effect ticked. Its list, below, fills itself from the ticked towers; " +
                           "each entry carries that tower's settings. None means no effects."),
            _data.effectsPreset, LevelSelectRiverPresetLibrary.Folder, "Effects",
            () => CopyOfPreset(_data.effectsPreset), key: "World|effectsPreset",
            edit: _ => { _foldPowerWarps = true; Repaint(); });

        if (effects != _data.effectsPreset)
        {
            Undo.RecordObject(_data, "Set Effects Preset");
            _data.effectsPreset = effects;
            MarkDirty();

            _data.ApplyAesthetics();
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        var preset = _data.effectsPreset;
        if (preset == null) return;
        if (preset.powerWarps == null) preset.powerWarps = new List<PowerWarpEntry>();

        SyncPowerWarps(preset);
        DrawPowerWarpList(preset);
    }

    /// <summary>
    /// Brings the list in line with the scene: a new entry for each ticked tower without one, and
    /// each entry marked deleted, or not, by whether its tower is ticked in the scene. Only with
    /// this world's own scene open, out of play — another scene would mark every entry deleted.
    /// Looked at twice a second rather than every repaint.
    /// </summary>
    private void SyncPowerWarps(EffectsPreset preset)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorApplication.timeSinceStartup < _nextPowerWarpSync) return;
        _nextPowerWarpSync = EditorApplication.timeSinceStartup + 0.5;

        string scenePath = _data.targetScenePath;
        if (!string.IsNullOrEmpty(scenePath) &&
            UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != scenePath)
            return;

        var ticked = new Dictionary<string, PowerWarpSource>();
        foreach (var s in FindObjectsByType<PowerWarpSource>(FindObjectsInactive.Include))
        {
            if (s == null || !s.ticked || string.IsNullOrEmpty(s.key)) continue;
            if (EditorUtility.IsPersistent(s)) continue;   // a prefab asset, not the scene
            ticked[s.key] = s;
        }

        // Written straight onto the asset, with no undo of its own: it follows the ticks, which
        // carry their own undo, and undoing it alone would only have it put straight back.
        bool changed = false;
        foreach (var kv in ticked)
        {
            var e = preset.PowerWarpFor(kv.Key);
            if (e == null)
            {
                preset.powerWarps.Add(new PowerWarpEntry
                {
                    towerKey = kv.Key,
                    radius   = Mathf.Max(0.001f, kv.Value.suggestedRadius),
                });
                _openPowerWarps.Add(kv.Key);
                changed = true;
            }
            else if (e.deleted)
            {
                e.deleted = false;
                changed = true;
            }
        }
        foreach (var e in preset.powerWarps)
        {
            if (e == null || e.deleted || ticked.ContainsKey(e.towerKey)) continue;
            e.deleted = true;
            changed = true;
        }

        if (!changed) return;
        EditorUtility.SetDirty(preset);
        Repaint();
    }

    private void DrawPowerWarpList(EffectsPreset preset)
    {
        int live = 0;
        foreach (var e in preset.powerWarps) if (e != null && !e.deleted) live++;

        EditorGUI.indentLevel++;
        _foldPowerWarps = EditorGUILayout.Foldout(_foldPowerWarps,
            new GUIContent($"Power Warps ({live})",
                           "One per lollipop with Power Warp Effect ticked. Greyed entries are deleted — " +
                           "their tower is unticked or not in the scene — and come back with their " +
                           "settings if it is ticked again. A tower built before Power Warp needs " +
                           "regenerating before its tick shows here."),
            true);

        if (_foldPowerWarps)
        {
            EditorGUI.indentLevel++;
            if (preset.powerWarps.Count == 0)
                EditorGUILayout.LabelField("Tick Power Warp Effect on a lollipop to add it here.",
                                           EditorStyles.wordWrappedMiniLabel);

            foreach (var e in preset.powerWarps)
                if (e != null) DrawPowerWarpEntry(preset, e);
            EditorGUI.indentLevel--;
        }
        EditorGUI.indentLevel--;
    }

    private void DrawPowerWarpEntry(EffectsPreset preset, PowerWarpEntry e)
    {
        using (new EditorGUI.DisabledScope(e.deleted))
        {
            bool open    = _openPowerWarps.Contains(e.towerKey);
            bool nowOpen = EditorGUILayout.Foldout(open && !e.deleted,
                                                   e.deleted ? $"{e.towerKey}   (deleted)" : e.towerKey, true);
            if (!e.deleted && nowOpen != open)
            {
                if (nowOpen) _openPowerWarps.Add(e.towerKey);
                else         _openPowerWarps.Remove(e.towerKey);
            }
            if (e.deleted || !nowOpen) return;

            EditorGUI.indentLevel++;
            EditorGUI.BeginChangeCheck();

            bool on = EditorGUILayout.Toggle(
                new GUIContent("On", "Whether the warp shows at the start. Switching it off shrinks the " +
                                     "radius to nothing over Fade Time, then the warp is off; on grows it " +
                                     "back. Game code can do the same with PowerWarp.SetOn."),
                e.on);
            var kind = (PowerWarpEntry.Kind)EditorGUILayout.EnumPopup(
                new GUIContent("Pinch / Bulge", "Pinch pulls the picture in towards the orb; Bulge swells it out from the orb."),
                e.kind);
            float radius = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Radius", "How far the warp reaches from the orb's centre, in world units — " +
                                         "it shrinks with distance as the tower does."),
                e.radius));
            float feather = EditorGUILayout.Slider(
                new GUIContent("Feather", "How much of the radius, in from its edge, the warp fades away " +
                                          "over. 0 = full strength right to the edge."),
                e.feather, 0f, 1f);
            float strength = EditorGUILayout.Slider(
                new GUIContent("Strength", "How hard the picture bends. 0 = not at all."),
                e.strength, 0f, 1f);
            float brightness = EditorGUILayout.Slider(
                new GUIContent("Brightness", "How much the picture inside the radius is lifted towards white, " +
                                             "fading out over the feather like the bend. 0 = not at all. The " +
                                             "tower, boat and angel are left as they are."),
                e.brightness, 0f, 1f);
            float fadeTime = Mathf.Max(0f, EditorGUILayout.FloatField(
                new GUIContent("Fade Time", "Seconds the radius takes to shrink to nothing when switched " +
                                            "off, and to grow back when switched on."),
                e.fadeTime));

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(preset, "Edit Power Warp");
                e.on       = on;
                e.kind     = kind;
                e.radius   = radius;
                e.feather  = feather;
                e.strength = strength;
                e.brightness = brightness;
                e.fadeTime = fadeTime;
                EditorUtility.SetDirty(preset);

                PowerWarp.Push(preset);
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }

            EditorGUI.indentLevel--;
        }
    }
}

#endif
