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
        else if (_preset is LightingZonePreset zone)   // LightingZones page, below
        {
            if (live) LightingZonePreset.ShowLive(zone, _working as LightingZonePreset);
            else      LightingZonePreset.StopLive(zone);
        }
        else if (_preset is PortholeLightRayPreset rays)   // LevelSelectPresetEditorWindow.PortholeLightRays.cs
        {
            if (live) PortholeLightRayPreset.ShowLive(rays, _working as PortholeLightRayPreset);
            else      PortholeLightRayPreset.StopLive(rays);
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

        // Read every frame by the scene's BrightnessGlowController, so with Apply Live on an edit
        // here shows as the game runs. The Target each glow is sized against stays on the controller.
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Angel / Boat / Soul Fish Glow", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("The outer glow round each Glow rendering layer. The Target each is sized " +
                                   "against stays on the scene's BrightnessGlowController. With Apply Live on, " +
                                   "edits show in play.", EditorStyles.wordWrappedMiniLabel);
        DrawOuterGlow(p, "Angel Glow",     q => q.angelGlow,    (q, g) => q.angelGlow    = g);
        DrawOuterGlow(p, "Boat Glow",      q => q.boatGlow,     (q, g) => q.boatGlow     = g);
        DrawOuterGlow(p, "Soul Fish Glow", q => q.soulFishGlow, (q, g) => q.soulFishGlow = g);

        // Read every frame by the angel, so with Apply Live on an edit here shows as the game runs.
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Angel Light Point", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float angelLight = Mathf.Max(0f, EditorGUILayout.FloatField(
            FieldLabel(typeof(EffectsPreset), nameof(p.angelLightPointRadius)), p.angelLightPointRadius));
        float angelBright = Mathf.Max(0f, EditorGUILayout.FloatField(
            FieldLabel(typeof(EffectsPreset), nameof(p.angelLightPointBrightness)), p.angelLightPointBrightness));
        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Effects Preset", () =>
            {
                p.angelLightPointRadius     = angelLight;
                p.angelLightPointBrightness = angelBright;
            });
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    // One outer glow's rows. Plain fields onto a fresh OuterGlow, set back through Commit.
    private void DrawOuterGlow(EffectsPreset p, string heading,
                               System.Func<EffectsPreset, EffectsPreset.OuterGlow> get,
                               System.Action<EffectsPreset, EffectsPreset.OuterGlow> set)
    {
        var g = get(p) ?? new EffectsPreset.OuterGlow();
        var t = typeof(EffectsPreset.OuterGlow);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField(heading, EditorStyles.miniBoldLabel);
        EditorGUI.indentLevel++;
        EditorGUI.BeginChangeCheck();
        var n = new EffectsPreset.OuterGlow
        {
            opacity    = EditorGUILayout.Slider(FieldLabel(t, nameof(g.opacity)),   g.opacity,   0f, 1f),
            worldSize  = EditorGUILayout.Slider(FieldLabel(t, nameof(g.worldSize)), g.worldSize, 0f, 3f),
            fadeStart  = Mathf.Max(0f, EditorGUILayout.FloatField(FieldLabel(t, nameof(g.fadeStart)), g.fadeStart)),
            fadeEnd    = Mathf.Max(0f, EditorGUILayout.FloatField(FieldLabel(t, nameof(g.fadeEnd)),   g.fadeEnd)),
            size       = EditorGUILayout.Slider(FieldLabel(t, nameof(g.size)),      g.size,      0f, 0.15f),
            strength   = EditorGUILayout.Slider(FieldLabel(t, nameof(g.strength)),  g.strength,  0f, 4f),
            blend      = (BrightnessGlowController.OuterGlowBlend)EditorGUILayout.EnumPopup(
                             FieldLabel(t, nameof(g.blend)), g.blend),
            saturation = EditorGUILayout.Slider(FieldLabel(t, nameof(g.saturation)), g.saturation, 0f, 3f),
        };
        EditorGUI.indentLevel--;

        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Effects Preset", () => set(p, n));
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    // ─────────────────────────────────────────────
    // LIGHTING ZONE
    // ─────────────────────────────────────────────

    // Read every frame by the zones in play, so with Apply Live on an edit here shows as the game runs.
    private void DrawLightingZone(LightingZonePreset p)
    {
        EditorGUILayout.LabelField("What the Level Select Light becomes while the boat is in a Lighting Zone " +
                                   "wearing this preset — in full inside its Fade Radius, blending back out to its " +
                                   "Outer Radius. The radii stay with each zone. With Apply Live on, edits show in play.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        EditorGUI.BeginChangeCheck();
        float strength = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.lightStrength)),  p.lightStrength,  0f, 10f);
        float darkness = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.shadowDarkness)), p.shadowDarkness, 0f, 1f);
        float fill = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.reflectionFill)), p.reflectionFill, 0f, 1f);

        EditorGUILayout.Space(4);
        var lightGradient = EditorGUILayout.GradientField(
            FieldLabel(typeof(LightingZonePreset), nameof(p.lightGradient)),
            p.lightGradient ?? LightingZonePreset.Ramp(Color.black, Color.white), false);
        float lightOpacity = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.lightGradientOpacity), "Light Opacity"), p.lightGradientOpacity, 0f, 1f);

        EditorGUILayout.Space(4);
        var darkGradient = EditorGUILayout.GradientField(
            FieldLabel(typeof(LightingZonePreset), nameof(p.darkGradient)),
            p.darkGradient ?? LightingZonePreset.Ramp(Color.black, Color.black), false);
        float darkOpacity = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.darkGradientOpacity), "Dark Opacity"), p.darkGradientOpacity, 0f, 1f);

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Distant Fade Planes", EditorStyles.boldLabel);
        var fade1Gradient = EditorGUILayout.GradientField(
            FieldLabel(typeof(LightingZonePreset), nameof(p.fadePlane1Gradient), "Plane 1 Gradient"),
            p.fadePlane1Gradient ?? DistantFadePlane.White(), false);
        float fade1Opacity = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.fadePlane1Opacity), "Plane 1 Opacity"), p.fadePlane1Opacity, 0f, 1f);

        EditorGUILayout.Space(4);
        var fade2Gradient = EditorGUILayout.GradientField(
            FieldLabel(typeof(LightingZonePreset), nameof(p.fadePlane2Gradient), "Plane 2 Gradient"),
            p.fadePlane2Gradient ?? DistantFadePlane.White(), false);
        float fade2Opacity = EditorGUILayout.Slider(
            FieldLabel(typeof(LightingZonePreset), nameof(p.fadePlane2Opacity), "Plane 2 Opacity"), p.fadePlane2Opacity, 0f, 1f);

        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Lighting Zone Preset", () =>
            {
                p.lightStrength        = strength;
                p.shadowDarkness       = darkness;
                p.reflectionFill       = fill;
                p.lightGradientOpacity = lightOpacity;
                p.darkGradientOpacity  = darkOpacity;
                // Their own copies, so the fields' gradients are never shared with the preset's.
                p.lightGradient = CopyGradient(lightGradient);
                p.darkGradient  = CopyGradient(darkGradient);
                p.fadePlane1Opacity  = fade1Opacity;
                p.fadePlane2Opacity  = fade2Opacity;
                p.fadePlane1Gradient = CopyGradient(fade1Gradient);
                p.fadePlane2Gradient = CopyGradient(fade2Gradient);
            });
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }

    private static Gradient CopyGradient(Gradient from)
    {
        var g = new Gradient { mode = from.mode, colorSpace = from.colorSpace };
        g.SetKeys(from.colorKeys, from.alphaKeys);
        return g;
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
