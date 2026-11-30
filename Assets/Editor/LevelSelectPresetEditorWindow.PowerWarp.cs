using UnityEditor;
using UnityEngine;

/// <summary>
/// The Preset Editor's pages for the screen effects:
///
///   Power Warp Preset ... how one warp bends — worn by each Power Warp Effect tick, shared
///   Effects Preset ...... what holds for every warp in the world (Draw Distance)
///
/// Both are read every frame rather than built in, so while Apply Live is on the towers and the
/// world are pointed at this window's copy (<see cref="PowerWarpPreset.ShowLive"/>,
/// <see cref="EffectsPreset.ShowLive"/>) until it is handed back.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    // Points what reads these presets every frame at the copy, live; or back at the saved preset.
    private void ShowEffectsLive(bool live)
    {
        if (_preset is PowerWarpPreset warp)
        {
            if (live) PowerWarpPreset.ShowLive(warp, _working as PowerWarpPreset);
            else      PowerWarpPreset.StopLive(warp);
        }
        else if (_preset is EffectsPreset effects)
        {
            if (live) EffectsPreset.ShowLive(effects, _working as EffectsPreset);
            else      EffectsPreset.StopLive(effects);
        }
        else return;

        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    // ─────────────────────────────────────────────
    // POWER WARP
    // ─────────────────────────────────────────────

    private void DrawPowerWarp(PowerWarpPreset p)
    {
        EditorGUILayout.LabelField("Every lollipop wearing this preset under its Power Warp Effect tick bends the " +
                                   "screen like this. The tick itself stays with each tower.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        // Plain fields, not a SerializedObject: the copy is HideAndDontSave, whose NotEditable flag
        // greys every PropertyField out.
        EditorGUI.BeginChangeCheck();
        bool  on         = EditorGUILayout.Toggle(WarpLabel(nameof(p.on), "On"), p.on);
        var   kind       = (PowerWarpPreset.Kind)EditorGUILayout.EnumPopup(WarpLabel(nameof(p.kind), "Pinch / Bulge"), p.kind);
        float radius     = Mathf.Max(0f, EditorGUILayout.FloatField(WarpLabel(nameof(p.radius)), p.radius));
        float feather    = EditorGUILayout.Slider(WarpLabel(nameof(p.feather)),    p.feather,    0f, 1f);
        float strength   = EditorGUILayout.Slider(WarpLabel(nameof(p.strength)),   p.strength,   0f, 1f);
        float brightness = EditorGUILayout.Slider(WarpLabel(nameof(p.brightness)), p.brightness, 0f, 1f);
        var   gradient   = EditorGUILayout.GradientField(
            WarpLabel(nameof(p.brightnessGradient), "Brightness Gradient Map"),
            p.brightnessGradient ?? PowerWarpPreset.White(), false);
        float fadeTime   = Mathf.Max(0f, EditorGUILayout.FloatField(WarpLabel(nameof(p.fadeTime)), p.fadeTime));
        float lightPoint = Mathf.Max(0f, EditorGUILayout.FloatField(WarpLabel(nameof(p.lightPointRadius)), p.lightPointRadius));
        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Power Warp Preset", () =>
            {
                p.on         = on;
                p.kind       = kind;
                p.radius     = radius;
                p.feather    = feather;
                p.strength   = strength;
                p.brightness = brightness;
                p.fadeTime   = fadeTime;
                p.lightPointRadius = lightPoint;

                // Its own copy, so the field's gradient is never shared with the preset's.
                var g = new Gradient { mode = gradient.mode, colorSpace = gradient.colorSpace };
                g.SetKeys(gradient.colorKeys, gradient.alphaKeys);
                p.brightnessGradient = g;
            });
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    // A Power Warp Preset field's label, with the tooltip written on the field itself.
    private static GUIContent WarpLabel(string field, string label = null)
        => FieldLabel(typeof(PowerWarpPreset), field, label);

    // ─────────────────────────────────────────────
    // EFFECTS
    // ─────────────────────────────────────────────

    private void DrawEffects(EffectsPreset p)
    {
        EditorGUILayout.LabelField("What holds for every screen effect in the world wearing this preset. How each " +
                                   "Power Warp bends is its own Power Warp Preset, under its tower's tick.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        EditorGUILayout.LabelField("Power Warp", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float drawDistance = Mathf.Max(0f, EditorGUILayout.FloatField(
            FieldLabel(typeof(EffectsPreset), nameof(p.drawDistance)), p.drawDistance));
        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Effects Preset", () => p.drawDistance = drawDistance);
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    // A field's label (its own name, nicified, unless given), with the tooltip written on the field.
    private static GUIContent FieldLabel(System.Type type, string field, string label = null)
    {
        var info = type.GetField(field);
        var tip  = info != null
            ? (TooltipAttribute)System.Attribute.GetCustomAttribute(info, typeof(TooltipAttribute))
            : null;
        return new GUIContent(label ?? ObjectNames.NicifyVariableName(field), tip?.tooltip);
    }
}
