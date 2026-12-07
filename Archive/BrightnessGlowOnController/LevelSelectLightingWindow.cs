using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// The level select's lighting in one window: the scene's <see cref="LevelSelectLight"/> and every
/// bake made from it — the shadows, the river glow and the soul path glow — each with how big its
/// baked map is.
///
/// It edits the light directly — the light is the working copy. The river runs, the hills and the
/// spikes are all turned against that one light, and every material reads the same bakes off it.
/// The aesthetics pump re-pushes it every tick, so an edit here, or moving the object in the scene
/// view, is live at once. A <see cref="LevelSelectLightingPreset"/> keeps a copy of its values:
/// Load puts them on the light, Save writes the light's back.
/// </summary>
public partial class LevelSelectLightingWindow : EditorWindow, ITunerFollowsLevel
{
    [MenuItem("Tools/Tuners/Level Select Lighting", false, 219)]
    public static void Open() => GetWindow<LevelSelectLightingWindow>("Lighting");

    private const string PrefPreset = "LevelSelectLightingWindow_PresetGUID";

    // Where a light stands if there is no world to ask — the default the designer data carries.
    private static readonly Vector3 FallbackPosition = new Vector3(362.3f, 259.8f, -3.2f);

    private static readonly string[] SizeNames =
        System.Array.ConvertAll(LevelSelectShadowBaker.Sizes, s => $"{s} × {s}");

    [SerializeField] private LevelSelectLightingPreset activePreset;
    // The preset the light's values came from; Save is held until it matches activePreset.
    [SerializeField] private LevelSelectLightingPreset loadedPreset;

    // The scene light loadedPreset was put on (Load, picking a preset, Save as New). Opening a
    // scene brings in that scene's own light, holding whatever its scene file was saved with —
    // so any other light, or the same scene opened again, is not loaded (2026-11-25: the
    // reminder kept offering to put a reopened scene's old Vertical Overlay back over the preset).
    [SerializeField] private LevelSelectLight loadedLight;

    /// <summary>
    /// The preset the scene's light holds the values of: loadedPreset while the light is still the
    /// one it was loaded onto, otherwise null. Every "is it loaded?" check goes through this.
    /// </summary>
    private LevelSelectLightingPreset LoadedNow =>
        loadedPreset != null && loadedLight != null && loadedLight == LevelSelectLight.Current
            ? loadedPreset : null;

    private Vector2 _scroll;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(LevelSelectLightingWindow));

    private void OnEnable()
    {
        if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
            if (!string.IsNullOrEmpty(path))
                activePreset = AssetDatabase.LoadAssetAtPath<LevelSelectLightingPreset>(path);
        }

        EditorApplication.update += RemindToSave;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorSceneManager.sceneOpened += OnSceneOpened;
        OnEnableLitAreas();
        _dbgWasLoaded = TunerLoadedPreset.IsLoaded(activePreset, LoadedNow);
        DbgState("OnEnable");
    }

    private void OnDisable()
    {
        EditorApplication.update -= RemindToSave;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorSceneManager.sceneOpened -= OnSceneOpened;
        OnDisableLitAreas();
    }

    // A scene opened: its light holds what its scene file was saved with, not the preset, so the
    // window is no longer loaded. The unsaved mark goes at once — before the Level Designer's
    // reload of the level's preset asks Save / Don't Save about changes that went with the old light.
    private void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
    {
        if (loadedPreset == null || LoadedNow != null) return;

        if (hasUnsavedChanges) hasUnsavedChanges = false;
        Debug.Log($"[LevelSelectLightingWindow] Scene '{scene.name}' opened: its light is not the one " +
                  $"'{loadedPreset.name}' was loaded onto — Values not loaded until Load " +
                  "(or the Level Designer loads the level's preset).");
        Repaint();
    }

    // The scene's light is the working copy, and leaving play mode puts it back as it was before
    // play — so a Save made during play left the light on the old values, and the "unsaved
    // changes" prompt then offered to save those old values over the preset (2026-11-22, lost
    // the user's Distant Fade Planes tuning). A Save, Save as New or Load during play is
    // remembered here, and the Active Preset goes back onto the scene light once play ends.
    private const string SavedInPlayKey = "LevelSelectLightingWindow_SavedInPlay";

    private static void MarkIfPlaying()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) SessionState.SetBool(SavedInPlayKey, true);
    }

    private void OnPlayModeChanged(PlayModeStateChange state)
    {
        DbgState($"Play mode changed: {state} (savedInPlay flag={SessionState.GetBool(SavedInPlayKey, false)})");
        if (state != PlayModeStateChange.EnteredEditMode) return;
        if (!SessionState.GetBool(SavedInPlayKey, false)) return;
        SessionState.EraseBool(SavedInPlayKey);

        // Straight away, not on a delayCall: the 10-min reminder runs on the very next editor
        // update, saw the reverted light as "changes" and offered to save them over the preset
        // before a delayed load had run (log, 2026-11-22).
        var light = LevelSelectLight.Current;
        if (light == null || activePreset == null)
        {
            Debug.LogWarning("[LevelSelectLightingWindow] Play mode ended after a Save, but there is " +
                             "no light or Active Preset to put the saved values back on.");
            return;
        }
        LoadFromPreset(light);
        Debug.Log($"[LevelSelectLightingWindow] Play mode ended: put '{activePreset.name}' " +
                  "(saved during play) back on the scene light.");
    }

    private void OnGUI()
    {
        // An edit, Load or Save brings the "unsaved changes?" check forward, so closing straight
        // after asks right. In a finally, so a button that ends in ExitGUI still counts.
        EditorGUI.BeginChangeCheck();
        try     { DrawTuner(); }
        finally
        {
            if (EditorGUI.EndChangeCheck())
            {
                _saveReminder.Edited();
                // [LightingDebug] TEMP: an edit, at most once a second.
                if (EditorApplication.timeSinceStartup - _dbgLastEditLog > 1.0)
                {
                    _dbgLastEditLog = EditorApplication.timeSinceStartup;
                    DbgState("Edit in window");
                }
            }

            // [LightingDebug] TEMP: the "Values not loaded" state changing.
            bool loaded = TunerLoadedPreset.IsLoaded(activePreset, LoadedNow);
            if (loaded != _dbgWasLoaded)
            {
                _dbgWasLoaded = loaded;
                DbgState(loaded ? "Row now LOADED (Save enabled)" : "Row now NOT LOADED (Save greyed)");
            }
        }
    }

    // ── [LightingDebug] TEMP ── remove once the lost-save cause is found.
    private double _dbgLastEditLog;
    private bool _dbgWasLoaded = true;

    private static string DbgPlane(DistantFadePlane p) => p == null ? "null" :
        $"r={p.radius:0.###} op={p.opacity:0.###} sharp={p.fadeSharpness:0.###} sat={p.saturation:0.###} " +
        $"grain={p.grainSize:0.###}/{p.grainAmount:0.###}/{p.scrollSpeed:0.###} " +
        $"wave={p.waveSize:0.###}/{p.waveStrength:0.###}/{p.waveSpeed:0.###}";

    private static string DbgFade(DistantFadeSettings f) => f == null ? "null" :
        $"P1[{DbgPlane(f.plane1)}] P2[{DbgPlane(f.plane2)}] bottom={f.gradientBottom:0.###} sky={f.fadeSky}";

    private void DbgState(string what, LevelSelectLight light = null)
    {
        light ??= LevelSelectLight.Current;
        string presetPath = activePreset != null ? AssetDatabase.GetAssetPath(activePreset) : null;
        string fileTime = !string.IsNullOrEmpty(presetPath) && System.IO.File.Exists(presetPath)
            ? System.IO.File.GetLastWriteTime(presetPath).ToString("HH:mm:ss") : "-";
        Debug.Log(
            $"[LightingDebug] {what} | playing={EditorApplication.isPlaying} " +
            $"willChange={EditorApplication.isPlayingOrWillChangePlaymode}\n" +
            $"  activePreset={(activePreset != null ? activePreset.name : "null")} " +
            $"loadedPreset={(loadedPreset != null ? loadedPreset.name : "null")} " +
            $"loadedLight={(loadedLight != null ? $"{loadedLight.GetEntityId()} scene={loadedLight.gameObject.scene.name}" : "null")} " +
            $"isLoaded={TunerLoadedPreset.IsLoaded(activePreset, LoadedNow)} " +
            $"presetDirty={(activePreset != null && EditorUtility.IsDirty(activePreset))} fileWritten={fileTime}\n" +
            $"  light={(light != null ? $"{light.name} id={light.GetEntityId()} scene={light.gameObject.scene.name}" : "null")}\n" +
            $"  LIGHT  {(light != null ? DbgFade(light.distantFade) : "-")}\n" +
            $"  PRESET {(activePreset != null ? DbgFade(activePreset.distantFade) : "-")}");
    }

    private void DrawTuner()
    {
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        // First, so the light can be found in the scene quickly.
        var current = LevelSelectLight.Current;
        if (current != null && GUILayout.Button("Select Light Object"))
            Selection.activeGameObject = current.gameObject;

        EditorGUILayout.LabelField(
            "The made-up light the river runs, the landscape and the spikes are all turned " +
            "against. It is the LevelSelectLight object in the scene: where it stands is where " +
            "the light comes from, and its Strength is the one strength all three share. The " +
            "scene's light is what the world is lit by; a preset keeps a copy of its position " +
            "and numbers (not the bakes, which are saved with the scene).",
            EditorStyles.wordWrappedMiniLabel);

        var light = LevelSelectLight.Current;
        if (light == null)
        {
            EditorGUILayout.HelpBox(
                "No LevelSelectLight in the scene, so the runs, hills and spikes are flat and " +
                "unlit, and there is no Distant Fade — it lives on the light.",
                MessageType.Warning);
            if (GUILayout.Button("Spawn Light")) Spawn();

            // This one doesn't need the light: the outer glow is on the scene's
            // BrightnessGlowController. The Distant Fade Planes live on the light, so none here.
            Section("Angel / Boat / Soul Fish Glow", DrawOuterGlow);

            EditorGUILayout.EndScrollView();
            return;
        }

        if (GUILayout.Button(new GUIContent("Bake All Lighting",
                "Bakes the Shadows, the River Glow and the Soul Path Glow one after another, each " +
                "with its own settings below. Cancelling one stops the rest. The Reflections are baked " +
                "separately, from the Level Select River Tuner."),
                GUILayout.Height(28f)))
            BakeAll(light);

        DrawPresetRow(light);

        // Every section below is a fold out, closed until clicked, and only one is open at a time.
        EditorGUILayout.Space();
        Section("Light",               () => DrawLight(light));
        Section("Boat Light",          () => DrawBoatLight(light));
        Section("Shadows",             () => DrawShadowBake(light));
        // Reflections live in the Level Select River Tuner (its look and its Bake button both);
        // Bake All above does not bake them.
        Section("River Glow",          () => DrawRiverGlow(light));
        Section("Soul Path Glow",      () => DrawSoulPathGlow(light));
        Section("Lit Areas",           () => DrawLitAreas(light));
        Section("Angel / Boat / Soul Fish Glow", DrawOuterGlow);
        Section("Distant Fade Planes", () => DistantFadeTunerSection.Draw(light));

        EditorGUILayout.EndScrollView();
    }

    // Which section is open — null for none. One at a time.
    [SerializeField] private string openSection;

    private static GUIStyle _sectionStyle;
    private static GUIStyle SectionStyle => _sectionStyle ??=
        new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };

    /// <summary>
    /// A fold out that closes whichever other section is open. Opening or closing one is not an
    /// edit, so it is kept out of the unsaved-changes check around it.
    /// </summary>
    private void Section(string title, System.Action draw)
    {
        EditorGUILayout.Space(2f);
        bool was     = openSection == title;
        bool changed = GUI.changed;
        bool now     = EditorGUILayout.Foldout(was, title, true, SectionStyle);
        GUI.changed  = changed;
        if (now != was) openSection = now ? title : null;
        if (!now) return;

        draw();
        EditorGUILayout.Space(4f);
    }

    /// <summary>
    /// Every bake in this window in turn — the same as pressing Bake Shadows, Bake River Glow and
    /// Bake Soul Path Glow. One that is cancelled, or can't bake, stops the ones after it. The
    /// Reflections are not part of it: they bake from the Level Select River Tuner.
    /// </summary>
    private static void BakeAll(LevelSelectLight light)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();

        if (!LevelSelectShadowBaker.Bake(light))
        {
            Debug.LogWarning("[LevelSelectLightingWindow] Bake All stopped at the Shadows — the glows were not baked.");
            return;
        }
        CheckAllLitAreas(light);

        if (!RiverGlowBaker.Bake(light))
        {
            Debug.LogWarning("[LevelSelectLightingWindow] Bake All stopped at the River Glow — the Soul Path Glow was not baked.");
            return;
        }

        var data = TunerMaterialLinks.WorldData();
        if (data == null)
        {
            Debug.LogWarning("[LevelSelectLightingWindow] Bake All baked the Shadows and River Glow, but no Level " +
                             "Select designer data was found, so the Soul Path Glow was not baked.");
            return;
        }
        var look = RiverSoulZoneSettings.Resolve(data.waterPreset != null ? data.waterPreset.soulZone : null);
        if (!SoulPathGlowBaker.Bake(light, data, look))
        {
            Debug.LogWarning("[LevelSelectLightingWindow] Bake All stopped at the Soul Path Glow.");
            return;
        }

        Debug.Log($"[LevelSelectLightingWindow] Bake All Lighting done in {timer.Elapsed.TotalSeconds:0.#} s — " +
                  "Shadows, River Glow and Soul Path Glow.");
    }

    // The scene view moving the light, or a bake finishing, should show here without a hover.
    private void OnInspectorUpdate()
    {
        TickLitAreas();
        Repaint();
    }

    private static void DrawLight(LevelSelectLight light)
    {
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField("Light", light, typeof(LevelSelectLight), true);

        EditorGUI.BeginChangeCheck();
        Vector3 position = EditorGUILayout.Vector3Field(
            new GUIContent("Position", "Where the light stands, in world space — the object's " +
                                       "position."),
            light.transform.position);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(light.transform, "Move Level Select Light");
            light.transform.position = position;
            Refresh();
        }

        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("strength"));
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }
    }

    /// <summary>
    /// The light the boat carries round the map, added over the world's light on the river runs,
    /// the hills and the river water. Live — it follows the boat.
    /// </summary>
    private static void DrawBoatLight(LevelSelectLight light)
    {
        EditorGUILayout.LabelField(
            "A pool of light round the boat on the river runs, the landscape hills and the river " +
            "water, with the faces turned towards the boat brightening more. Not on the spikes " +
            "or the trees. Facing Strength leaves the water out — it faces straight up. Wave " +
            "Bands & Ripples brightens the water's lines inside the pool.",
            EditorStyles.wordWrappedMiniLabel);

        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("boatLightRadius"), new GUIContent("Radius"));
        EditorGUILayout.PropertyField(so.FindProperty("boatLightSoftness"), new GUIContent("Softness"));
        EditorGUILayout.PropertyField(so.FindProperty("boatLightStrength"), new GUIContent("Strength"));
        EditorGUILayout.PropertyField(so.FindProperty("boatLightFacing"), new GUIContent("Facing Strength"));
        EditorGUILayout.PropertyField(so.FindProperty("boatLightColour"), new GUIContent("Colour"));
        EditorGUILayout.PropertyField(so.FindProperty("boatLightWaterLines"), new GUIContent("Wave Bands & Ripples"));
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }
    }

    /// <summary>
    /// The shadows are baked, not live — the map's size, the button, and whether the bake still
    /// matches where the light stands and how big the map is meant to be.
    /// </summary>
    private static void DrawShadowBake(LevelSelectLight light)
    {
        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("shadowDarkness"),
                                      new GUIContent("Shadow Darkness"));
        EditorGUILayout.PropertyField(so.FindProperty("shadowEdgeSoftness"),
                                      new GUIContent("Shadow Edge Softness"));

        var sizeProp = so.FindProperty("shadowMapSize");
        int index = System.Array.IndexOf(LevelSelectShadowBaker.Sizes, LevelSelectShadowBaker.SizeOf(light));
        int picked = EditorGUILayout.Popup(new GUIContent("Shadow Map Size", sizeProp.tooltip), index, SizeNames);
        if (picked != index) sizeProp.intValue = LevelSelectShadowBaker.Sizes[picked];
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }

        int size = LevelSelectShadowBaker.SizeOf(light);
        if (light.shadowMap == null)
            EditorGUILayout.HelpBox("No shadows baked yet, so there are none.", MessageType.Info);
        else if (Vector3.Distance(light.shadowBakedFrom, light.transform.position) > 0.001f)
            EditorGUILayout.HelpBox("The light has moved since the shadows were baked — they are " +
                                    "still cast from where it stood. Bake again to move them.",
                                    MessageType.Warning);
        else if (light.shadowMap.width != size)
            EditorGUILayout.HelpBox($"The baked map is {light.shadowMap.width} × {light.shadowMap.height}. " +
                                    $"Bake again to make it {size} × {size}.", MessageType.Warning);
        else
            EditorGUILayout.LabelField("Shadows baked from where the light stands. Bake again after " +
                                       "moving anything that casts them.",
                                       EditorStyles.wordWrappedMiniLabel);

        if (GUILayout.Button("Bake Shadows"))
        {
            LevelSelectShadowBaker.Bake(light);
            CheckAllLitAreas(light);
        }
    }

    /// <summary>
    /// The light the river water throws onto everything around it, walls blocking it. Strength is
    /// live; Reach and Resolution are baked, so the section says when the bake no longer matches
    /// them.
    /// </summary>
    private static void DrawRiverGlow(LevelSelectLight light)
    {
        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("glowStrength"), new GUIContent("Glow Strength"));
        EditorGUILayout.PropertyField(so.FindProperty("glowKeepColour"), new GUIContent("Keep Bank Colour"));
        EditorGUILayout.PropertyField(so.FindProperty("glowFacing"), new GUIContent("Glow Facing"));
        EditorGUILayout.PropertyField(so.FindProperty("glowReach"), new GUIContent("Glow Reach"));
        EditorGUILayout.PropertyField(so.FindProperty("riverGlowResolution"), new GUIContent("Resolution"));
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }

        if (light.riverGlowAtlas == null || light.riverGlowBricks == null)
            EditorGUILayout.HelpBox("No river glow baked yet, so there is none.", MessageType.Info);
        else if (Mathf.Abs(light.riverGlowBakedReach - light.glowReach) > 0.0001f)
            EditorGUILayout.HelpBox($"Glow Reach has changed since the glow was baked — it still " +
                                    $"reaches {light.riverGlowBakedReach:0.##} m. Bake again to " +
                                    "change it.", MessageType.Warning);
        else if (Mathf.Abs(light.riverGlowBakedResolution - light.riverGlowResolution) > 0.0001f)
            EditorGUILayout.HelpBox($"Resolution has changed since the glow was baked — it was baked " +
                                    $"at {light.riverGlowBakedResolution:0.##}. Bake again to change it.",
                                    MessageType.Warning);
        else
            EditorGUILayout.LabelField("Glow baked. Bake again after changing the rivers or " +
                                       "anything that blocks the glow.",
                                       EditorStyles.wordWrappedMiniLabel);

        if (GUILayout.Button("Bake River Glow")) RiverGlowBaker.Bake(light);
    }

    /// <summary>
    /// Bake Soul Path Glow: bakes with the river water preset's Glow Reach and Width (the River
    /// Tuner's, while it is applying live) and this light's Resolution, and says when what is
    /// baked no longer matches them or the routes.
    /// </summary>
    private static void DrawSoulPathGlow(LevelSelectLight light)
    {
        EditorGUILayout.LabelField(
            "The soul path glow is baked round every soul route's band and comes up behind the " +
            "band's front as it draws out. Out of play mode every route shows whole. Glow Reach and " +
            "Width are set in the Soul Zone section of the Level Select River Tuner. Bake again " +
            "after changing them, the Resolution, the routes or the rivers.",
            EditorStyles.wordWrappedMiniLabel);

        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("soulGlowResolution"), new GUIContent("Resolution"));
        EditorGUILayout.PropertyField(so.FindProperty("soulPoolGlowStrength"), new GUIContent("Pool Glow Strength"));
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }

        var data = TunerMaterialLinks.WorldData();
        if (data == null)
        {
            EditorGUILayout.HelpBox("No Level Select designer data found in the scene — the routes " +
                                    "come from it.", MessageType.Info);
            return;
        }

        var look = RiverSoulZoneSettings.Resolve(data.waterPreset != null ? data.waterPreset.soulZone : null);
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.FloatField("Glow Reach", look.glowReach);
            EditorGUILayout.FloatField("Width", look.width);
        }

        if (light.soulGlowAtlas == null || light.soulGlowBricks == null || light.soulGlowRoutes == null)
            EditorGUILayout.HelpBox("No soul path glow baked yet.", MessageType.Info);
        else if (Mathf.Abs(light.soulGlowBakedReach - look.glowReach) > 0.0001f)
            EditorGUILayout.HelpBox($"Glow Reach is {look.glowReach:0.##} m but the baked glow " +
                                    $"reaches {light.soulGlowBakedReach:0.##} m. Bake again to " +
                                    "match.", MessageType.Warning);
        else if (Mathf.Abs(light.soulGlowBakedResolution - light.soulGlowResolution) > 0.0001f)
            EditorGUILayout.HelpBox($"Resolution has changed since the glow was baked — it was baked " +
                                    $"at {light.soulGlowBakedResolution:0.##}. Bake again to change it.",
                                    MessageType.Warning);
        else if (!SoulPathGlowBaker.RoutesMatch(light, data))
            EditorGUILayout.HelpBox("The soul routes or soul juice tanks have changed since the glow was baked. Bake " +
                                    "again to match.", MessageType.Warning);

        if (GUILayout.Button("Bake Soul Path Glow")) SoulPathGlowBaker.Bake(light, data, look);
    }

    /// <summary>
    /// How the angel's, the boat's and the soul fish's outer glow meet the picture. These live on the scene's
    /// BrightnessGlowController, not the light, so they are not part of a lighting preset.
    /// </summary>
    private static void DrawOuterGlow()
    {
        var glow = Object.FindFirstObjectByType<BrightnessGlowController>();
        if (glow == null)
        {
            EditorGUILayout.HelpBox("No BrightnessGlowController in the scene, so there is no angel " +
                                    "or boat glow.", MessageType.Info);
            return;
        }

        EditorGUILayout.LabelField(
            "Set on the scene's BrightnessGlowController, so a lighting preset does not keep them.",
            EditorStyles.wordWrappedMiniLabel);

        var so = new SerializedObject(glow);
        so.Update();
        DrawGlowField(so, "angelGlowBlend", "Angel Glow Blend");
        DrawGlowField(so, "angelGlowSaturation", "Angel Glow Saturation");
        DrawGlowField(so, "boatGlowBlend", "Boat Glow Blend");
        DrawGlowField(so, "boatGlowSaturation", "Boat Glow Saturation");
        DrawGlowField(so, "soulFishGlowBlend", "Soul Fish Glow Blend");
        DrawGlowField(so, "soulFishGlowSaturation", "Soul Fish Glow Saturation");
        so.ApplyModifiedProperties();
    }

    // Own label, the controller's tooltip.
    private static void DrawGlowField(SerializedObject so, string field, string label)
    {
        var prop = so.FindProperty(field);
        EditorGUILayout.PropertyField(prop, new GUIContent(label, prop.tooltip));
    }

    private static void Refresh()
    {
        LevelSelectLight.Push();
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────────────────────
    // PRESET
    // ─────────────────────────────────────────────────────────────

    private void DrawPresetRow(LevelSelectLight light)
    {
        EditorGUILayout.Space();

        var tint = TunerLoadedPreset.TintRow(activePreset, LoadedNow);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset",
                               "The lighting presets kept in " + LevelSelectRiverPresetLibrary.Folder +
                               ". Picking one loads it onto the scene's light."),
                activePreset);

            var chosen = (LevelSelectLightingPreset)EditorGUILayout.ObjectField(
                picked, typeof(LevelSelectLightingPreset), false, GUILayout.Width(150f));

            if (chosen != activePreset)
            {
                Debug.Log($"[LightingDebug] Active Preset picked: {(activePreset != null ? activePreset.name : "null")} → {(chosen != null ? chosen.name : "null")}");
                activePreset = chosen;
                RememberPreset();
                if (activePreset != null) LoadFromPreset(light);
            }
        }
        GUI.backgroundColor = tint;

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(activePreset == null))
            {
                if (GUILayout.Button("Load")) { DbgState("Load button clicked", light); LoadFromPreset(light); }
                using (new EditorGUI.DisabledScope(!TunerLoadedPreset.IsLoaded(activePreset, LoadedNow)))
                    if (GUILayout.Button("Save")) { DbgState("Save button clicked", light); SaveToPreset(light); }
            }
            if (GUILayout.Button("Save as New")) { DbgState("Save as New clicked", light); SaveAsNewPreset(light); }
        }

        // Loaded once, but onto a light that has gone since — the scene was opened (again).
        string why = activePreset != null && activePreset == loadedPreset && LoadedNow == null
            ? "the scene's light holds what its scene file was saved with, not this preset"
            : null;
        TunerLoadedPreset.DrawNotLoaded(activePreset, LoadedNow, reason: why);

        if (activePreset == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or tune first and Save as New.",
                MessageType.Info);
        }
    }

    private void RememberPreset()
    {
        if (activePreset == null)
        {
            EditorPrefs.DeleteKey(PrefPreset);
            return;
        }

        EditorPrefs.SetString(
            PrefPreset,
            AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(activePreset)));
    }

    // The level's lighting preset — but only while that level's scene is the open one, since
    // loading puts it onto the open scene's light, and another level's light must never take it.
    private static LevelSelectLightingPreset LevelPreset(LevelSelectDesignerData level)
    {
        if (level == null || level.lightingPreset == null) return null;
        var open = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;
        return !string.IsNullOrEmpty(level.targetScenePath) && level.targetScenePath == open
            ? level.lightingPreset : null;
    }

    /// <summary>
    /// The Level Designer's Load All Presets with this window closed: the level's lighting preset
    /// put straight onto the open scene's light, the same way Load does. Returns the preset loaded,
    /// or null when there is none for the open scene or no light in it.
    /// </summary>
    public static LevelSelectLightingPreset LoadLevelPresetWithoutTuner(LevelSelectDesignerData level)
    {
        var preset = LevelPreset(level);
        var light  = LevelSelectLight.Current;
        if (preset == null || light == null)
        {
            Debug.Log($"[LevelSelectLightingWindow] Load All Presets (tuner closed): nothing loaded — " +
                      $"{(preset == null ? "no lighting preset for the open scene" : "no light in the open scene")}.");
            return null;
        }

        Undo.RecordObjects(new Object[] { light, light.transform }, "Load Level Select Lighting");
        preset.ApplyTo(light);
        EditorUtility.SetDirty(light);
        EditorSceneManager.MarkSceneDirty(light.gameObject.scene);
        Refresh();
        Debug.Log($"[LevelSelectLightingWindow] Load All Presets (tuner closed): '{preset.name}' loaded onto the scene's light.");
        return preset;
    }

    public Object PresetFor(LevelSelectDesignerData level) => LevelPreset(level);
    // Null once the scene's light is not the one it was loaded onto, so the Level Designer
    // reopening a level loads its preset again even when it is the same preset.
    public Object LoadedPreset => LoadedNow;

    // Unity just opened, or the Level Designer switched level: load the preset onto the scene's
    // light again, so its "Loaded" mark is never one carried over from the last session. The
    // level's lighting preset wins while its scene is open; otherwise the Active Preset row. With
    // no light in the open scene, nothing is loaded and Save stays held.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var light = Object.FindFirstObjectByType<LevelSelectLight>();
        if (light == null)
        {
            loadedPreset = null;
            loadedLight  = null;
            Debug.Log("[TunerFreshLoad] LevelSelectLightingWindow: no light in the open scene — nothing loaded.");
            return;
        }

        var fromDesigner = LevelPreset(designer);
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LevelSelectLightingWindow), activePreset, fromDesigner != null);
        DbgState("FreshLoad", light);
        if (activePreset == null) return;

        if (fromDesigner != null) RememberPreset();
        LoadFromPreset(light);
    }

    /// <summary>
    /// Opens the window on <paramref name="preset"/> — the designer's Lighting Preset row's Edit —
    /// loading it onto the scene's light, after Save / Cancel / Don't Save if the window holds
    /// unsaved changes to another.
    /// </summary>
    public static void Open(LevelSelectLightingPreset preset)
    {
        var w = GetWindow<LevelSelectLightingWindow>("Lighting");
        if (preset == null || preset == w.activePreset) return;
        if (!PresetEditing.ConfirmLeave(w)) return;

        w.activePreset = preset;
        w.RememberPreset();
        var light = LevelSelectLight.Current;
        if (light != null) w.LoadFromPreset(light);
        else
        {
            w.loadedPreset = null;
            w.loadedLight  = null;
            Debug.Log("[LevelSelectLightingWindow] No light in the open scene — the preset is in the row, nothing loaded.");
        }
        w.Repaint();
    }

    private void LoadFromPreset(LevelSelectLight light)
    {
        if (activePreset == null) { Debug.Log("[LightingDebug] LoadFromPreset: no Active Preset — nothing loaded."); return; }

        DbgState("LoadFromPreset BEFORE apply", light);
        Undo.RecordObjects(new Object[] { light, light.transform }, "Load Level Select Lighting");
        activePreset.ApplyTo(light);
        EditorUtility.SetDirty(light);
        loadedPreset = activePreset;
        loadedLight  = light;
        MarkIfPlaying();
        Refresh();
        Repaint();
        DbgState("LoadFromPreset AFTER apply", light);
    }

    private void SaveToPreset(LevelSelectLight light, string reminder = null, bool ask = true)
    {
        DbgState($"SaveToPreset entered (ask={ask}, reminder={(reminder != null)})", light);
        if (!TunerLoadedPreset.IsLoaded(activePreset, LoadedNow))
        {
            Debug.Log("[LightingDebug] SaveToPreset RETURNED EARLY: values not loaded (activePreset != loadedPreset, or the scene's light is not the one it was loaded onto).");
            return;
        }

        bool saved = TunerSave.Save(nameof(LevelSelectLightingWindow), "Save Lighting",
            $"Overwrite '{activePreset.name}' with the current light values?",
            activePreset, p => p.CopyFrom(light),
            reminder != null ? TunerSave.Route.Reminder
                : ask ? TunerSave.Route.SaveButton : TunerSave.Route.ClosePrompt,
            reminder, ask);
        if (!saved)
        {
            Debug.Log("[LightingDebug] SaveToPreset: dialog CANCELLED — nothing written.");
            return;
        }

        MarkIfPlaying();
        DbgState("SaveToPreset after save", light);
    }

    // Ten minutes of changes the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave()
    {
        var light = LevelSelectLight.Current;

        _saveReminder.Tick(this, activePreset,
            () => light != null && TunerLoadedPreset.IsLoaded(activePreset, LoadedNow)
                ? TunerSaveChanges.List(activePreset, p => p.CopyFrom(light))
                : null,
            (unsaved, message) => (hasUnsavedChanges, saveChangesMessage) = (unsaved, message),
            reminder => { DbgState("10-min reminder Save", light); SaveToPreset(light, reminder); });
    }

    // Save on the "unsaved changes" prompt when closing — that prompt has listed them already.
    public override void SaveChanges()
    {
        var light = LevelSelectLight.Current;
        DbgState("SaveChanges (window closing / unsaved-changes prompt)", light);
        if (light != null) SaveToPreset(light, ask: false);
        base.SaveChanges();
    }

    private void SaveAsNewPreset(LevelSelectLight light)
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Level Select Lighting Preset", "NewLevelSelectLightingPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(LevelSelectRiverPresetLibrary.LightingFolder));
        if (string.IsNullOrEmpty(path)) return;

        var preset = CreateInstance<LevelSelectLightingPreset>();
        preset.CopyFrom(light);

        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        loadedLight  = light;
        MarkIfPlaying();
        RememberPreset();

        TunerSave.RecordNew(preset, nameof(LevelSelectLightingWindow));
        Debug.Log($"[LevelSelectLightingWindow] Saved new preset at {path}");
    }

    /// <summary>
    /// Stands a new light under LEVELSELECT_SCRIPTS, where the world was lit from before the
    /// light became an object, so spawning it changes nothing on screen.
    /// </summary>
    private static void Spawn()
    {
        var data = TunerMaterialLinks.WorldData();

        var parent = GameObject.Find("LEVELSELECT_SCRIPTS");
        if (parent == null)
        {
            parent = new GameObject("LEVELSELECT_SCRIPTS");
            Undo.RegisterCreatedObjectUndo(parent, "Spawn Level Select Light");
        }

        var go = new GameObject("LevelSelectLight");
        Undo.RegisterCreatedObjectUndo(go, "Spawn Level Select Light");
        go.transform.SetParent(parent.transform, false);
        go.transform.position = data != null ? data.lightPosition : FallbackPosition;
        Undo.AddComponent<LevelSelectLight>(go);

        Selection.activeGameObject = go;
        Refresh();
    }
}
