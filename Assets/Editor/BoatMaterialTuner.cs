using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes the procedural boat's own material — its own stone, started from the stone type it wore
/// in the NomKabar Structure Material Tuner, and the soul fish's light baked onto it — and saves
/// what you land on to a <see cref="BoatMaterialPreset"/>, which the Boat Design preset's Boat
/// Material Preset row hands to the boat.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — the boat wearing it shows the new
/// values as you tune. Nothing reaches the preset asset until Save (through <see cref="TunerSave"/>,
/// so every Save leaves a copy in TunerHistory). Turning the toggle off, loading, or closing the
/// window hands the boat back to the preset's saved settings.
/// </summary>
public class BoatMaterialTuner : EditorWindow, ITunerFollowsLevel
{
    public const string Folder = BoatMaterialPreset.AssetFolder;

    [MenuItem("Tools/Tuners/Boat Material Tuner", false, 224)]
    public static void Open() => GetWindow<BoatMaterialTuner>("Boat Material Tuner").Show();

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(BoatMaterialPreset preset)
    {
        var w = GetWindow<BoatMaterialTuner>("Boat Material Tuner");
        bool other = preset != w.activePreset;
        if (preset != null && (other || !TunerLoadedPreset.IsLoaded(w.activePreset, w.loadedPreset))
            && (!other || PresetEditing.ConfirmLeave(w)))
        {
            w.HandBack();
            w.activePreset = preset;
            w.RememberPreset();
            w.LoadFromPreset();
        }
        w.Show();
        w.Focus();
    }

    private const string PrefPreset = "BoatMaterialTuner_PresetGUID";

    [SerializeField] private BoatMaterialPreset activePreset;
    [SerializeField] private BoatMaterialPreset loadedPreset;
    [SerializeField] private bool               applyLive = true;
    [SerializeField] private BoatMaterialPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder =
        new TunerUnsavedReminder(nameof(BoatMaterialTuner));
    private Vector2 _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<BoatMaterialPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<BoatMaterialPreset>(path);
            }

            // Nothing to load: start from the stone the scene's boat wears now.
            if (activePreset == null)
            {
                var model = FindAnyObjectByType<BoatDesignModel>();
                working.TakeStoneFrom(model != null && model.preset != null ? model.preset.design : null,
                                      WorldShading());
            }
        }

        // DontSave, not HideAndDontSave — that one carries NotEditable, which greys out every
        // field drawn from this copy.
        working.hideFlags = HideFlags.DontSave;

        _so = new SerializedObject(working);
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.update += RemindToSave;
        TakeOver();
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        EditorApplication.update -= RemindToSave;
        HandBack();
    }

    private void OnDestroy()
    {
        if (working != null) DestroyImmediate(working);
    }

    // Only once the row's preset was really loaded: before that the fields may hold defaults,
    // which would stand in for the preset on the boat wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            BoatMaterialPreset.SetLive(activePreset, working);
        else
            BoatMaterialPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        BoatMaterialPreset.EndLive();
        Refresh();
    }

    // The boat writes its look in its Update, which edit mode runs when asked to.
    private static void Refresh()
    {
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    /// <summary>The Apply Live switch — also flipped by the Editor Load Monitor.</summary>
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

    private void OnUndoRedo()
    {
        _so?.Update();
        Refresh();
        Repaint();
    }

    // The world's NomKabar structure settings — the tuner's while it is driving — whose decal and
    // normal map groups the boat's stone ticks.
    private static RiverRunShadingSettings WorldShading()
    {
        if (RiverRunShadingSettings.Live != null) return RiverRunShadingSettings.Live;
        var world = TunerMaterialLinks.WorldData();
        return world != null && world.structurePreset != null ? world.structurePreset.runShading : null;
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
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.FlexibleSpace();
            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live",
                                         EditorStyles.toolbarButton, GUILayout.Width(80));
        }

        DrawPresetRow();

        if (_so == null || _so.targetObject != working) _so = new SerializedObject(working);
        _so.Update();

        EditorGUILayout.Space();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        DrawSceneBoatNote();

        DrawStone(_so.FindProperty(nameof(BoatMaterialPreset.stone)));

        Section("Soul Light", "The soul fish's light on the boat, baked when the boat is built. Shows on " +
                              "LevelSelectBoatMat.");
        Field(nameof(BoatMaterialPreset.soulLightRadius),   "Radius");
        Field(nameof(BoatMaterialPreset.soulLightStrength), "Strength");
        Field(nameof(BoatMaterialPreset.soulLightColour),   "Colour");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
    }

    // The boat's stone, drawn as the NomKabar Structure Material Tuner draws a stone type.
    private void DrawStone(SerializedProperty stone)
    {
        Section("Stone", "Every part but the soul fish. Started from the stone type the boat wore.");

        var useGradient = stone.FindPropertyRelative(nameof(StoneType.useGradient));
        if (!useGradient.boolValue)
            EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.colour)));

        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.grainSize)));
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.grainStrength)));
        EditorGUILayout.PropertyField(useGradient);
        if (useGradient.boolValue)
        {
            EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.gradient)));
            EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.gradientDirection)),
                                          new GUIContent("Direction"));
        }

        EditorGUILayout.LabelField("Seams", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.seamColour)));
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.seamStrength)));
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.seamExtentPercent)));

        EditorGUILayout.LabelField("Shadow", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.shadowGradient)));

        EditorGUILayout.LabelField("Light", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(stone.FindPropertyRelative(nameof(StoneType.lightGradient)));

        var shading = WorldShading();
        if (shading == null)
        {
            EditorGUILayout.HelpBox("No NomKabar structure preset on this level, so there are no decal or " +
                                    "normal map groups to tick.", MessageType.None);
            return;
        }

        EditorGUILayout.LabelField("Decal Groups", EditorStyles.miniBoldLabel);
        NomKabarStructureMaterialTuner.DrawStoneDecalGroupTicks(stone, shading);

        EditorGUILayout.LabelField("Normal Map Groups", EditorStyles.miniBoldLabel);
        NomKabarStructureMaterialTuner.DrawStoneNormalDecalGroupTicks(
            stone.FindPropertyRelative(nameof(StoneType.normalDecalGroups)), shading);
    }

    // Which preset the open scene's boat wears, and whether its Material shows the soul light, so
    // Apply Live reaching it (or not) is plain to see.
    private void DrawSceneBoatNote()
    {
        var model  = FindAnyObjectByType<BoatDesignModel>();
        var design = model != null && model.preset != null ? model.preset.design : null;
        if (design == null)
        {
            EditorGUILayout.HelpBox("No Boat Design Model with a preset in the open scene.", MessageType.None);
            return;
        }

        var worn = design.boatMaterialPreset;
        if (worn == null)
            EditorGUILayout.HelpBox(
                $"The scene's boat ('{model.preset.name}') has no Boat Material Preset, so it wears its Boat Stone " +
                "Type and Apply Live does not reach it. Pick one in the Boat Design preset's Boat Material Preset " +
                "row (Preset Editor).", MessageType.Warning);
        else if (worn != activePreset)
            EditorGUILayout.HelpBox($"The scene's boat wears '{worn.name}', not the active preset, so Apply Live " +
                                    "does not reach it.", MessageType.Warning);
        else
            EditorGUILayout.HelpBox("The scene's boat wears the active preset. Apply Live shows every edit on it.",
                                    MessageType.None);

        if (model.material == null || model.material.shader == null ||
            !model.material.shader.name.EndsWith("LevelSelectBoatShader"))
            EditorGUILayout.HelpBox(
                "The scene's boat Material isn't LevelSelectBoatMat, so it shows the stone but not the soul " +
                "light. Put LevelSelectBoatMat in the Boat Design Model's Material.", MessageType.Warning);
    }

    private static void Section(string title, string note)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        if (note != null) EditorGUILayout.LabelField(note, EditorStyles.wordWrappedMiniLabel);
    }

    private void Field(string property, string label)
    {
        var p = _so.FindProperty(property);
        EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip));
    }

    private void DrawPresetRow()
    {
        var before = TunerLoadedPreset.TintRow(activePreset, loadedPreset);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset",
                               "The boat material presets kept in " + Folder + ". A boat wears whichever its " +
                               "Boat Design preset's Boat Material Preset row names."),
                activePreset, Folder);

            var chosen = (BoatMaterialPreset)EditorGUILayout.ObjectField(
                picked, typeof(BoatMaterialPreset), false, GUILayout.Width(150f));

            if (chosen != activePreset) SetActivePreset(chosen);
        }
        GUI.backgroundColor = before;

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(activePreset == null))
                if (GUILayout.Button("Load")) LoadFromPreset();
            using (new EditorGUI.DisabledScope(!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)))
                if (GUILayout.Button("Save")) SaveToPreset();
            if (GUILayout.Button("Save as New")) SaveAsNewPreset();
        }

        TunerLoadedPreset.DrawNotLoaded(activePreset, loadedPreset);

        if (activePreset == null)
        {
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or tune first and Save as New. Then pick it in the " +
                "Boat Design preset's Boat Material Preset row (Preset Editor), so Apply Live reaches the boat.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(BoatMaterialPreset preset)
    {
        HandBack();
        activePreset = preset;
        RememberPreset();
        if (activePreset != null) LoadFromPreset();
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

    // The level's boat: the Boat Material Preset of the level's Boat Design preset.
    public Object PresetFor(LevelSelectDesignerData level)
        => level != null && level.boatDesignPreset != null && level.boatDesignPreset.design != null
         ? level.boatDesignPreset.design.boatMaterialPreset : null;

    public Object LoadedPreset => loadedPreset;

    // Unity just opened, or the designer's level changed: throw away the values the window carried
    // and load them fresh — the level's boat material when it names one, else the row's.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = PresetFor(designer) as BoatMaterialPreset;
        if (fromDesigner != null && fromDesigner != activePreset) HandBack();
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(BoatMaterialTuner), activePreset, fromDesigner != null);
        if (activePreset == null) return;

        RememberPreset();
        LoadFromPreset();
    }

    private void LoadFromPreset()
    {
        if (activePreset == null) return;

        working.CopySettingsFrom(activePreset);
        loadedPreset = activePreset;
        _so = new SerializedObject(working);
        TakeOver();
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (activePreset == null || !TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        TunerSave.Save(nameof(BoatMaterialTuner), "Save Boat Material Preset",
            $"Overwrite '{activePreset.name}' with the current tuner values?",
            activePreset, p => p.CopySettingsFrom(working),
            reminder != null ? TunerSave.Route.Reminder
                : ask ? TunerSave.Route.SaveButton : TunerSave.Route.ClosePrompt,
            reminder, ask);
        Refresh();
    }

    // Ten minutes of changes the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave() => _saveReminder.Tick(this, activePreset,
        () => working != null && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)
            ? TunerSaveChanges.List(activePreset, p => p.CopySettingsFrom(working))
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
            "Save Boat Material Preset", "NewBoatMaterialPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<BoatMaterialPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        TunerSave.RecordNew(preset, nameof(BoatMaterialTuner));
        Debug.Log($"[BoatMaterialTuner] Saved new preset at {path}");
    }
}
