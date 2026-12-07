using UnityEditor;
using UnityEngine;

/// <summary>
/// Drives the look of the level select's rivers live, and saves what you land on to a
/// <see cref="LevelSelectRiverWaterPreset"/> for the designer to hold.
///
/// The same arrangement as the Wave Effects Tuner: sliders push straight into the shader globals
/// so the scene view moves with the drag, and nothing is written to disk until Save. What is
/// different is who wins. The aesthetics pump re-pushes the designer's preset every editor tick,
/// so this window cannot simply push and hope — while Apply Live is on it hands its own numbers to
/// <see cref="RiverEdgeRippleSettings.Live"/>, which the push prefers over any preset. Turning the
/// toggle off, or closing the window, gives the world straight back to its own preset.
/// </summary>
public class LevelSelectRiverTuner : EditorWindow, ITunerFollowsLevel
{
    [MenuItem("Tools/Tuners/Level Select River Tuner", false, 220)]
    public static void Open() => GetWindow<LevelSelectRiverTuner>("Level Select River Tuner");

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(LevelSelectRiverWaterPreset preset)
    {
        var w = GetWindow<LevelSelectRiverTuner>("Level Select River Tuner");
        bool other = preset != w.activePreset;
        if (preset != null && (other || !TunerLoadedPreset.IsLoaded(w.activePreset, w.loadedPreset))
            && (!other || PresetEditing.ConfirmLeave(w)))
        {
            w.activePreset = preset;
            w.RememberPreset();
            w.LoadFromPreset();
        }
        w.Show();
        w.Focus();
    }

    private const string PrefPreset  = "LevelSelectRiverTuner_PresetGUID";

    [SerializeField] private LevelSelectRiverWaterPreset  activePreset;
    // The preset the values below came from; Save is held until it matches activePreset.
    [SerializeField] private LevelSelectRiverWaterPreset  loadedPreset;
    [SerializeField] private bool                    applyLive = true;
    [SerializeField] private RiverEdgeRippleSettings edgeRipples = new RiverEdgeRippleSettings();
    [SerializeField] private RiverSoulZoneSettings   soulZone    = new RiverSoulZoneSettings();
    [SerializeField] private RiverDepthSettings      depth       = new RiverDepthSettings();
    [SerializeField] private BoatTrailSettings       boatTrail   = new BoatTrailSettings();
    [SerializeField] private RiverReflectionSettings reflections = new RiverReflectionSettings();

    // Not part of the preset and never saved with one: it is a way of READING the water, not a
    // way the water is meant to look. The world holds its own on the designer data; this is the
    // tuner's, and it wins for as long as the window is open.
    [SerializeField] private RiverRippleDebugView    debugView = RiverRippleDebugView.Off;

    private SerializedObject _window;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(LevelSelectRiverTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        _window = new SerializedObject(this);

        if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
            if (!string.IsNullOrEmpty(path))
                activePreset = AssetDatabase.LoadAssetAtPath<LevelSelectRiverWaterPreset>(path);
        }

        // A pump of its own, so the window still drives a scene that has no designer data and no
        // controller in it — and so the numbers survive the shader reimport that empties them.
        EditorApplication.update += Drive;
        EditorApplication.update += RemindToSave;
        TakeOver();
    }

    private void OnDisable()
    {
        EditorApplication.update -= Drive;
        EditorApplication.update -= RemindToSave;
        RiverEdgeRippleSettings.LiveDebug = null;
        HandBack();
    }

    /// <summary>
    /// Puts this window's numbers in front of whatever preset the world holds.
    ///
    /// The debug view goes over whether or not Apply Live is on — it is not one of the numbers,
    /// it is how they are being looked at, and turning the numbers back over to the world is no
    /// reason to stop looking. It goes back to the world when the window closes.
    /// </summary>
    private void TakeOver()
    {
        RiverEdgeRippleSettings.Live      = applyLive ? edgeRipples : null;
        RiverSoulZoneSettings.Live        = applyLive ? soulZone    : null;
        RiverDepthSettings.Live           = applyLive ? depth       : null;
        BoatTrailSettings.Live            = applyLive ? boatTrail   : null;
        RiverReflectionSettings.Live      = applyLive ? reflections : null;
        RiverEdgeRippleSettings.LiveDebug = debugView;
        SceneView.RepaintAll();
    }

    /// <summary>
    /// The Apply Live switch. Turning it on puts this window's numbers in front of the preset;
    /// turning it off gives the world back. The toolbar button and the Editor Load Monitor both
    /// come through here.
    /// </summary>
    public bool ApplyLive
    {
        get => applyLive;
        set
        {
            if (value == applyLive) return;
            applyLive = value;
            if (applyLive) TakeOver(); else HandBack();
            Repaint();
        }
    }

    /// <summary>Gives the world back to its own preset.</summary>
    private void HandBack()
    {
        if (RiverEdgeRippleSettings.Live == edgeRipples) RiverEdgeRippleSettings.Live = null;
        if (RiverSoulZoneSettings.Live   == soulZone)    RiverSoulZoneSettings.Live   = null;
        if (RiverDepthSettings.Live      == depth)       RiverDepthSettings.Live      = null;
        if (BoatTrailSettings.Live       == boatTrail)   BoatTrailSettings.Live       = null;
        if (RiverReflectionSettings.Live == reflections) RiverReflectionSettings.Live = null;
        SceneView.RepaintAll();
    }

    // In play mode the controller is already calling ApplyAesthetics every frame, and that push
    // prefers Live, so the tuner is heard there without this doing anything. Out of play mode the
    // pump only runs where there is designer data or a controller to find, which is what this
    // covers — along with the reimport that empties the globals while a graph is being saved.
    private void Drive()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

        CatchUpReflections();

        // The debug view goes over on its own so it still lands in a scene the pump cannot find,
        // and whether or not this window is driving the numbers.
        RiverEdgeRippleSettings.PushDebug(debugView);

        if (!applyLive) return;

        RiverEdgeRippleSettings.Push(edgeRipples);
        RiverSoulZoneSettings.Push(soulZone);
        RiverDepthSettings.Push(depth);
        RiverReflectionSettings.Push(reflections);
    }

    // ─────────────────────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        // An edit, Load or Save brings the "unsaved changes?" check forward, so closing straight
        // after asks right. In a finally, so a button that ends in ExitGUI still counts.
        EditorGUI.BeginChangeCheck();
        try     { DrawTuner(); }
        finally { if (EditorGUI.EndChangeCheck()) _saveReminder.Edited(); }
    }

    private void DrawTuner()
    {
        // A preset from before Shadow Gradients shows the plain black one it draws with.
        depth?.EnsureShadowGradient();

        if (_window == null) _window = new SerializedObject(this);
        _window.Update();

        DrawToolbar();
        DrawPresetRow();

        EditorGUILayout.Space();

        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        // The water's own colour, first, because everything below goes on over it. It lives on the
        // depth settings, beside the Depth Colour it is blended away from.
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(_window.FindProperty("depth").FindPropertyRelative("waterColour"));
        // Beside it, the water's own look in the baked shadows, and out in the light.
        EditorGUILayout.PropertyField(_window.FindProperty("depth").FindPropertyRelative("shadowGradient"));
        EditorGUILayout.PropertyField(_window.FindProperty("depth").FindPropertyRelative("lightGradient"));
        // Up here rather than among the lines, because it reaches past them to the Wave Bands too.
        EditorGUILayout.PropertyField(_window.FindProperty("edgeRipples").FindPropertyRelative("overallSoftness"));
        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }

        EditorGUILayout.Space();

        var data = TunerMaterialLinks.WorldData();
        TunerMaterialLinks.Draw("LevelSelectRiverTuner_MaterialsOpen",
            new[] { "Water" },
            new[] { data != null ? data.waterMaterial : null });

        EditorGUILayout.Space();
        DrawDebugRow();

        EditorGUILayout.Space();

        // Every section below is a fold out, closed until clicked, and only one is open at a time;
        // the same goes for the fold outs inside a section. The settings' own section headings
        // (TunerSection) become those inner fold outs, so their titles are hidden while drawing.
        TunerSectionDrawer.Hidden = true;
        try
        {
            DrawSection("Water Lines", "edgeRipples", typeof(RiverEdgeRippleSettings),
                "Lines along a river's banks, drawn off a frame baked into the generated mesh, and " +
                "rings out of a pool's middle, measured in world space from the pool's centre.",
                "overallSoftness");

            DrawSection("Depth", "depth", typeof(RiverDepthSettings),
                "The water turns to the Depth Colour where the river bed is deep under it, measured " +
                "straight down from the surface: from Depth Start to Depth. Over the banks and in the " +
                "shallows it keeps its own colour. Live.",
                "waterColour,shadowGradient,lightGradient");

            DrawReflectionsSection();

            DrawSection("Soul Zone", "soulZone", typeof(RiverSoulZoneSettings),
                "The band drawn along a soul route when its souls are released. It draws out from the " +
                "route's origin at Zone Draw Speed (on the Travelling Soul Fish Controller) and the fish " +
                "follow behind it. Its width is each route's " +
                "Band Width in the Level Designer. Nothing shows until the TravellingSoulZone " +
                "subgraph is wired into the water graph.");

            DrawSection("Boat Trail", "boatTrail", typeof(BoatTrailSettings),
                "The white lines the boat leaves behind it. Drawn by the boat's Boat Wake Bands " +
                "Controller, which takes these numbers in place of its own on the map — so they only " +
                "show in play mode. Its Wave Band Disruption is in Water Lines ▸ Wave Bands — Boat " +
                "Disturbance.");
        }
        finally { TunerSectionDrawer.Hidden = false; }

        EditorGUILayout.EndScrollView();

        _window.ApplyModifiedProperties();
    }

    // Which section is open, and which fold out inside it — null for none. One at a time each.
    [SerializeField] private string openSection;
    [SerializeField] private string openSubsection;

    private static GUIStyle _sectionStyle;
    private static GUIStyle SectionStyle => _sectionStyle ??=
        new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };

    /// <summary>
    /// A fold out that closes whichever other one shares <paramref name="open"/>. Opening or closing
    /// one is not an edit, so it is kept out of the change checks around it.
    /// </summary>
    private static bool Fold(ref string open, string title, GUIStyle style, out bool toggled)
    {
        bool was     = open == title;
        bool changed = GUI.changed;
        bool now     = EditorGUILayout.Foldout(was, title, true, style);
        GUI.changed  = changed;
        toggled      = now != was;
        if (toggled) open = now ? title : null;
        return now;
    }

    private void DrawSection(string title, string property, System.Type type, string note, string skip = null)
    {
        EditorGUILayout.Space(2f);
        bool open = Fold(ref openSection, title, SectionStyle, out bool toggled);
        if (toggled) openSubsection = null;
        if (!open) return;

        EditorGUI.indentLevel++;
        EditorGUILayout.LabelField(note, EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        DrawChildren(_window.FindProperty(property), type, skip);
        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }
        EditorGUI.indentLevel--;
    }

    private static readonly string[] ReflectionSizeNames =
        System.Array.ConvertAll(LevelSelectReflectionBaker.Sizes, s => $"{s} × {s}");

    /// <summary>
    /// The Reflections section: the look, from the preset like every other section, then the bake —
    /// its resolution, whether it is up to date, and Bake Reflections. The bake and its resolution
    /// are the scene light's, not the preset's: the maps are made from this scene's world.
    /// </summary>
    private void DrawReflectionsSection()
    {
        const string title = "Reflections";

        EditorGUILayout.Space(2f);
        bool open = Fold(ref openSection, title, SectionStyle, out bool toggled);
        if (toggled) openSubsection = null;
        if (!open) return;

        EditorGUI.indentLevel++;
        EditorGUILayout.LabelField(
            "The hills, walls and structures mirrored in the river water and the wave water, seen " +
            "from wherever the camera is. Baked from above and from the sides, in the level's own " +
            "light and gradients; a wall's side shows as its picture drew it, and Light Facing and " +
            "Shadow Darkness shade only tops, undersides and what is below them. The boat and the angel move, so " +
            "they are not in it. Everything here is live after the bake — only the Bake Resolution " +
            "needs another one.",
            EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        DrawChildren(_window.FindProperty("reflections"), typeof(RiverReflectionSettings));
        if (EditorGUI.EndChangeCheck())
        {
            _window.ApplyModifiedProperties();
            TakeOver();
        }

        // TEMP — remove once the stretch marks are gone. Not part of the preset.
        bool wasChanged = GUI.changed;
        bool show = EditorGUILayout.Toggle(
            new GUIContent("Show Side Pictures (TEMP)",
                           "Paints every reflected pixel by where its colour came from: grey a top, an " +
                           "underside or below; red/yellow the +x/-x side pictures, blue/cyan the +z/-z, " +
                           "mixed where a side turns between them. Not saved."),
            RiverReflectionSettings.ShowSidePictures);
        if (show != RiverReflectionSettings.ShowSidePictures)
        {
            RiverReflectionSettings.ShowSidePictures = show;
            RiverReflectionSettings.PushDebug();
            SceneView.RepaintAll();
        }

        // TEMP — remove once the dark-area reflections are explained. Not part of the preset.
        bool why = EditorGUILayout.Toggle(
            new GUIContent("Show Why Faint (TEMP)",
                           "Paints every water pixel by what weakens its reflection: green showing, red " +
                           "nothing met within Fade Distance, orange Fade Distance, yellow Angle Fade, " +
                           "magenta Shore Fade, blue Wave Band Cover, cyan Edge Softness, black nothing " +
                           "baked or Strength 0. Not saved."),
            RiverReflectionSettings.ShowWhyFaint);
        if (why != RiverReflectionSettings.ShowWhyFaint)
        {
            RiverReflectionSettings.ShowWhyFaint = why;
            RiverReflectionSettings.PushDebug();
            LogWhyFaint();
            SceneView.RepaintAll();
        }
        GUI.changed = wasChanged;

        EditorGUILayout.Space(4f);
        DrawReflectionBake();
        EditorGUI.indentLevel--;
    }

    // TEMP [ReflWhy] — the numbers the reflection runs on, when Show Why Faint is switched.
    private static void LogWhyFaint()
    {
        var data  = TunerMaterialLinks.WorldData();
        var s     = RiverReflectionSettings.Resolve(data != null && data.waterPreset != null ? data.waterPreset.reflections : null);
        var light = LevelSelectLight.Current;
        Debug.Log($"[ReflWhy] on={RiverReflectionSettings.ShowWhyFaint} play={Application.isPlaying} " +
                  $"strength={s.strength} fadeDistance={s.fadeDistance} fadeCurve={s.fadeCurve} angleFade={s.angleFade} " +
                  $"shoreFade={s.shoreFade} edgeSoftness={s.edgeSoftness} cover={s.waveBandCover} coverOuter={s.waveBandCoverOuter} " +
                  $"zone={Shader.GetGlobalVector("_LevelSelectReflectionZone")} " +
                  $"params={Shader.GetGlobalVector("_LevelSelectReflectionParams")} look={Shader.GetGlobalVector("_LevelSelectReflectionLook")} " +
                  $"rect={Shader.GetGlobalVector("_LevelSelectReflectionRect")} highest={Shader.GetGlobalVector("_LevelSelectReflectionHighestParams")} " +
                  $"boatAt={Shader.GetGlobalVector("_LevelSelectBoatPosition")} " +
                  $"light={(light != null ? light.name : "none")}");
    }

    private static void DrawReflectionBake()
    {
        var light = LevelSelectLight.Current;
        if (light == null)
        {
            EditorGUILayout.HelpBox("No LevelSelectLight in the scene, so there is nothing to bake the " +
                                    "reflections onto — spawn one in Tools > Tuners > Level Select Lighting.",
                                    MessageType.Warning);
            return;
        }

        // Edited on the light, so kept out of the preset's unsaved-changes check.
        bool changed = GUI.changed;
        int index  = System.Array.IndexOf(LevelSelectReflectionBaker.Sizes, LevelSelectReflectionBaker.SizeOf(light));
        int picked = EditorGUILayout.Popup(
            new GUIContent("Bake Resolution",
                           "Texels along each side of the baked reflection maps, which cover the whole " +
                           "level. Bigger is finer — and slower to bake: 4096 is about 490 MB, 2048 about 120 MB. Kept on the " +
                           "scene's Level Select Light. Press Bake Reflections after changing it."),
            index, ReflectionSizeNames);
        if (picked != index)
        {
            Undo.RecordObject(light, "Reflection Bake Resolution");
            light.reflectionMapSize = LevelSelectReflectionBaker.Sizes[picked];
            EditorUtility.SetDirty(light);
        }
        GUI.changed = changed;

        int size = LevelSelectReflectionBaker.SizeOf(light);
        if (light.reflectionHeightMap == null || light.reflectionShadeMap == null || light.reflectionRect.z <= 0f)
            EditorGUILayout.HelpBox("No reflections baked yet, so the water reflects nothing.", MessageType.Info);
        else if (Vector3.Distance(light.reflectionBakedFrom, light.transform.position) > 0.001f)
            EditorGUILayout.HelpBox("The light has moved since the reflections were baked — they are " +
                                    "still shaded from where it stood. Bake again to move it.",
                                    MessageType.Warning);
        else if (light.reflectionHeightMap.width != size)
            EditorGUILayout.HelpBox($"The baked maps are {light.reflectionHeightMap.width} × " +
                                    $"{light.reflectionHeightMap.height}. Bake again to make them {size} × {size}.",
                                    MessageType.Warning);
        else if (light.reflectionGapMap == null)
            EditorGUILayout.HelpBox("Baked before the water could see under things — pipes and bridges " +
                                    "still reflect straight below them. Bake again.", MessageType.Warning);
        else if (light.reflectionSideMap == null)
            EditorGUILayout.HelpBox("Baked before the walls' sides had pictures of their own — a side " +
                                    "still reflects its top's colour. Bake again.", MessageType.Warning);
        else if (light.reflectionFacingMap == null)
            EditorGUILayout.HelpBox("Baked before the sides' facing was baked — the water still guesses " +
                                    "which way a side faces, texel by texel (stretch marks). Bake again.",
                                    MessageType.Warning);
        else if (light.reflectionHighestMap == null)
            EditorGUILayout.HelpBox("Baked before the Highest map — the water's line of sight looks in every " +
                                    "texel it crosses rather than skipping what it passes over, which is slow. " +
                                    "Bake again.", MessageType.Warning);
        else
            EditorGUILayout.LabelField("Reflections baked. Bake again after moving anything above the water.",
                                       EditorStyles.wordWrappedMiniLabel);

        if (GUILayout.Button("Bake Reflections"))
        {
            changed = GUI.changed;
            LevelSelectReflectionBaker.Bake(light);
            GUI.changed = changed;
        }
    }

    private const float CurveGraphHeight = 64f;

    /// <summary>
    /// The settings' fields in order. Those above the first TunerSection heading are always shown;
    /// each heading after that becomes a fold out holding the fields under it.
    /// </summary>
    private void DrawChildren(SerializedProperty parent, System.Type type, string skip = null)
    {
        const System.Reflection.BindingFlags Fields =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
            System.Reflection.BindingFlags.NonPublic;

        bool inSection = false;
        bool open      = true;

        var end   = parent.GetEndProperty();
        var field = parent.Copy();
        field.NextVisible(true);
        while (!SerializedProperty.EqualContents(field, end))
        {
            var info    = type.GetField(field.name, Fields);
            var section = info != null
                ? (TunerSectionAttribute)System.Attribute.GetCustomAttribute(info, typeof(TunerSectionAttribute))
                : null;
            if (section != null)
            {
                if (inSection) EditorGUI.indentLevel--;
                open      = Fold(ref openSubsection, section.title, EditorStyles.foldout, out _);
                inSection = true;
                EditorGUI.indentLevel++;
            }

            // skip may name several fields, comma separated.
            if (open && (skip == null || System.Array.IndexOf(skip.Split(','), field.name) < 0))
            {
                // A curve gets room to read as a graph rather than a one-line swatch. Click it
                // for Unity's curve editor.
                bool curve = field.propertyType == SerializedPropertyType.AnimationCurve;
                EditorGUILayout.PropertyField(field, true,
                    curve ? new[] { GUILayout.Height(CurveGraphHeight) } : new GUILayoutOption[0]);
            }
            if (!field.NextVisible(false)) break;
        }

        if (inSection) EditorGUI.indentLevel--;
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.FlexibleSpace();

            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live",
                                         EditorStyles.toolbarButton, GUILayout.Width(80));
        }
    }

    /// <summary>
    /// The view that answers "which way is this surface's frame lying" — the only question worth
    /// asking of a frame that was generated rather than authored.
    ///
    /// Kept out of the preset and out of Load/Save: it is a way of reading the water, not a way
    /// the water is meant to look, and a preset that could save it on would eventually ship it.
    /// It wins over whatever the world holds for as long as this window is open.
    /// </summary>
    private void DrawDebugRow()
    {
        EditorGUI.BeginChangeCheck();
        var chosen = (RiverRippleDebugView)EditorGUILayout.EnumPopup(
            new GUIContent("Debug View",
                           "Bands draws the coordinate the lines are cut from — stripes down a " +
                           "river's banks, rings round a pool. Along draws the one they run in, " +
                           "which crosses them at a right angle and is the way the distortion " +
                           "travels. Fade shows how much of a surface is really there. Purple " +
                           "means a surface has no frame at all — Rebuild Runs."),
            debugView);
        if (EditorGUI.EndChangeCheck())
        {
            debugView = chosen;
            _window = new SerializedObject(this);
            TakeOver();
        }

        if (debugView != RiverRippleDebugView.Off)
            EditorGUILayout.HelpBox(
                "Nothing changes until the RiverEdgeRipples subgraph's Debug and DebugMix " +
                "outputs are wired into the water graph: Lerp BaseColor towards Debug by " +
                "DebugMix. Goes back to the world's own setting when this window closes.",
                MessageType.Info);
    }

    private void DrawPresetRow()
    {
        // The folder's presets by name, and an object field beside it for one held from anywhere
        // else. Both drive the same field: the dropdown feeds the object field, so whichever was
        // touched is the one that differs from what is held.
        var tint = TunerLoadedPreset.TintRow(activePreset, loadedPreset);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset",
                               "The presets kept in " + LevelSelectRiverPresetLibrary.Folder +
                               ". One preset carries both of the river's looks — the ripple " +
                               "lines on the water and the shading of the stone runs — so this " +
                               "is the same preset the other tuner and the designer hold."),
                activePreset);

            var chosen = (LevelSelectRiverWaterPreset)EditorGUILayout.ObjectField(
                picked, typeof(LevelSelectRiverWaterPreset), false, GUILayout.Width(150f));

            if (chosen != activePreset)
            {
                activePreset = chosen;
                RememberPreset();
                if (activePreset != null) LoadFromPreset();
            }
        }
        GUI.backgroundColor = tint;

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(activePreset == null))
            {
                if (GUILayout.Button("Load")) LoadFromPreset();
                using (new EditorGUI.DisabledScope(!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)))
                    if (GUILayout.Button("Save")) SaveToPreset();
            }
            if (GUILayout.Button("Save as New")) SaveAsNewPreset();
        }

        TunerLoadedPreset.DrawNotLoaded(activePreset, loadedPreset);

        if (activePreset == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or tune first and Save as New. " +
                "The world reads whichever preset the Level Designer holds, not this one.",
                MessageType.None);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESET
    // ─────────────────────────────────────────────────────────────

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

    // Unity just opened: throw away the values the window carried over and load them fresh — the
    // designer's water preset when it names one, otherwise the one in the Active Preset row.
    // The level picked in the Level Designer: its water preset.
    public Object PresetFor(LevelSelectDesignerData level) => level != null ? level.waterPreset : null;
    public Object LoadedPreset => loadedPreset;

    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = designer != null ? designer.waterPreset : null;
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LevelSelectRiverTuner), activePreset, fromDesigner != null);
        if (activePreset == null) return;

        RememberPreset();
        LoadFromPreset();
    }

    /// <summary>
    /// The reflections' look lived on the scene's light until it moved onto this preset. While the
    /// window holds a preset that has not yet taken the light's numbers — or a copy made before the
    /// move — the preset takes them and the window follows, so neither Apply Live nor Save puts the
    /// plain defaults over the look the water had.
    /// </summary>
    private void CatchUpReflections()
    {
        if (reflections.takenFromLight || !TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        activePreset.TakeReflectionsFromLightOnce(LevelSelectLight.Current);
        if (!activePreset.reflections.takenFromLight) return;

        reflections.CopyFrom(activePreset.reflections);
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    private void LoadFromPreset()
    {
        if (activePreset == null) return;

        activePreset.TakeReflectionsFromLightOnce(LevelSelectLight.Current);

        edgeRipples.CopyFrom(activePreset.edgeRipples);
        soulZone.CopyFrom(activePreset.soulZone);
        depth.CopyFrom(activePreset.depth);
        boatTrail.CopyFrom(activePreset.boatTrail);
        reflections.CopyFrom(activePreset.reflections);
        loadedPreset = activePreset;
        _window = new SerializedObject(this);
        TakeOver();
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        TunerSave.Save(nameof(LevelSelectRiverTuner), "Save Level Select River Water Preset",
            $"Overwrite '{activePreset.name}' with the current tuner values?",
            activePreset, WriteTo,
            reminder != null ? TunerSave.Route.Reminder
                : ask ? TunerSave.Route.SaveButton : TunerSave.Route.ClosePrompt,
            reminder, ask);
    }

    private void WriteTo(LevelSelectRiverWaterPreset preset)
    {
        preset.edgeRipples.CopyFrom(edgeRipples);
        preset.soulZone.CopyFrom(soulZone);
        preset.depth.CopyFrom(depth);
        preset.boatTrail.CopyFrom(boatTrail);
        preset.reflections.CopyFrom(reflections);
    }

    // Ten minutes of changes the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave() => _saveReminder.Tick(this, activePreset,
        () => TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)
            ? TunerSaveChanges.List(activePreset, WriteTo)
            : null,
        (unsaved, message) => (hasUnsavedChanges, saveChangesMessage) = (unsaved, message),
        reminder => SaveToPreset(reminder));

    // Save on the "unsaved changes" prompt when closing — that prompt has listed them already.
    public override void SaveChanges()
    {
        SaveToPreset(ask: false);
        base.SaveChanges();
    }

    private void SaveAsNewPreset()
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Level Select River Water Preset", "NewLevelSelectWaterPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(LevelSelectRiverPresetLibrary.WaterFolder));
        if (string.IsNullOrEmpty(path)) return;

        var preset = CreateInstance<LevelSelectRiverWaterPreset>();
        preset.edgeRipples.CopyFrom(edgeRipples);
        preset.soulZone.CopyFrom(soulZone);
        preset.depth.CopyFrom(depth);
        preset.boatTrail.CopyFrom(boatTrail);
        preset.reflections.CopyFrom(reflections);

        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();
        EditorUtility.FocusProjectWindow();
        Selection.activeObject = preset;

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        Repaint();

        TunerSave.RecordNew(preset, nameof(LevelSelectRiverTuner));
        Debug.Log($"[LevelSelectRiverTuner] Preset saved to {path}");
    }
}
