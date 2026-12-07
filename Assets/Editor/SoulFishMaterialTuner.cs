using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes how a soul fish looks on SoulFishShader — its body, normal map, crease glow and face — and
/// saves what you land on to a <see cref="SoulFishPreset"/>, which the Boat Design preset's Soul Fish
/// Preset row hands to the boat's fish.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — every fish wearing it shows the new
/// values as you tune. Nothing reaches the preset asset until Save (through <see cref="TunerSave"/>,
/// so every Save leaves a copy in TunerHistory). Turning the toggle off, loading, or closing the
/// window hands the fish back to the preset's saved settings.
/// </summary>
public class SoulFishMaterialTuner : EditorWindow, ITunerFollowsLevel
{
    public const string Folder = SoulFishPreset.AssetFolder;

    [MenuItem("Tools/Tuners/Soul Fish Material Tuner", false, 223)]
    public static void Open() => GetWindow<SoulFishMaterialTuner>("Soul Fish Material Tuner").Show();

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(SoulFishPreset preset)
    {
        var w = GetWindow<SoulFishMaterialTuner>("Soul Fish Material Tuner");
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

    private const string PrefPreset = "SoulFishMaterialTuner_PresetGUID";

    [SerializeField] private SoulFishPreset activePreset;
    [SerializeField] private SoulFishPreset loadedPreset;
    [SerializeField] private bool           applyLive = true;
    [SerializeField] private SoulFishPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder =
        new TunerUnsavedReminder(nameof(SoulFishMaterialTuner));
    private Vector2 _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<SoulFishPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<SoulFishPreset>(path);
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
    // which would stand in for the preset on the fish wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            SoulFishPreset.SetLive(activePreset, working);
        else
            SoulFishPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        SoulFishPreset.EndLive();
        Refresh();
    }

    // The boat writes the fish's look in its Update, which edit mode runs when asked to.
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

        DrawSceneFishNote();

        Section("Body", null);
        Field(nameof(SoulFishPreset.bodyColour),     "Body Colour");
        Field(nameof(SoulFishPreset.shadowStrength), "Shadow Strength");
        Field(nameof(SoulFishPreset.shadowGradient), "Shadow Gradient");
        Field(nameof(SoulFishPreset.lightGradient),  "Light Gradient");

        Section("Normal Map", "Import the map as Unity's \"Normal map\" texture type.");
        Field(nameof(SoulFishPreset.normalMap),      "Normal Map");
        Field(nameof(SoulFishPreset.normalTiling),   "Normal Tiling");
        Field(nameof(SoulFishPreset.normalStrength), "Normal Strength");

        Section("Creases", null);
        Field(nameof(SoulFishPreset.creaseMap), "Crease Map");
        EditorGUILayout.HelpBox("Black = deepest crease, white = ridge top. Same tiling as the normal map.",
                                MessageType.None);
        Field(nameof(SoulFishPreset.creaseColour),         "Crease Colour");
        Field(nameof(SoulFishPreset.creaseStrength),       "Crease Strength");
        Field(nameof(SoulFishPreset.creaseDepth),          "Crease Depth");
        Field(nameof(SoulFishPreset.creaseSoftness),       "Crease Softness");
        Field(nameof(SoulFishPreset.creaseShadowStrength), "Crease Shadow Strength");

        Section("Face", "On the front of the head; it turns with the Shoulder.");
        Field(nameof(SoulFishPreset.faceColour),       "Face Colour");
        Field(nameof(SoulFishPreset.faceRadius),       "Face Radius");
        Field(nameof(SoulFishPreset.faceDecal),        "Face Decal");
        Field(nameof(SoulFishPreset.faceScale),        "Face Scale");
        Field(nameof(SoulFishPreset.faceOffset),       "Face Offset");
        Field(nameof(SoulFishPreset.faceEdgeSoftness), "Face Edge Softness");
        Field(nameof(SoulFishPreset.faceLight),        "Face Light");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
    }

    // Which preset the open scene's boat fish wears, so Apply Live reaching it (or not) is plain to see.
    private void DrawSceneFishNote()
    {
        var model  = FindAnyObjectByType<BoatDesignModel>();
        var design = model != null && model.preset != null ? model.preset.design : null;
        if (design == null)
        {
            EditorGUILayout.HelpBox("No Boat Design Model with a preset in the open scene.", MessageType.None);
            return;
        }

        if (design.boatMastTop != BoatTop.SoulFish)
        {
            EditorGUILayout.HelpBox($"The scene's boat ('{model.preset.name}') has no soul fish on top.",
                                    MessageType.None);
            return;
        }

        var worn = design.soulFishPreset;
        if (worn == null)
            EditorGUILayout.HelpBox(
                $"The scene's boat ('{model.preset.name}') has no Soul Fish Preset, so its fish wears the " +
                "defaults and Apply Live does not reach it. Pick one in the Boat Design preset's Soul Fish " +
                "Preset row.", MessageType.Warning);
        else if (worn != activePreset)
            EditorGUILayout.HelpBox(
                $"The scene's fish wears '{worn.name}', not the active preset, so Apply Live does not reach it.",
                MessageType.Warning);
        else
            EditorGUILayout.HelpBox("The scene's fish wears the active preset. Apply Live shows every edit on it.",
                                    MessageType.None);
    }

    private static void Section(string title, string note)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        if (note != null) EditorGUILayout.LabelField(note, EditorStyles.miniLabel);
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
                               "The soul fish presets kept in " + Folder + ". A fish wears whichever its " +
                               "Boat Design preset's Soul Fish Preset row names."),
                activePreset, Folder);

            var chosen = (SoulFishPreset)EditorGUILayout.ObjectField(
                picked, typeof(SoulFishPreset), false, GUILayout.Width(150f));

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
                "Boat Design preset's Soul Fish Preset row (Preset Editor), so Apply Live reaches the fish.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(SoulFishPreset preset)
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

    // The level's fish: the Soul Fish Preset of the level's Boat Design preset.
    public Object PresetFor(LevelSelectDesignerData level)
        => level != null && level.boatDesignPreset != null && level.boatDesignPreset.design != null
         ? level.boatDesignPreset.design.soulFishPreset : null;

    public Object LoadedPreset => loadedPreset;

    // Unity just opened, or the designer's level changed: throw away the values the window carried
    // and load them fresh — the level's fish preset when it names one, else the row's.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = PresetFor(designer) as SoulFishPreset;
        if (fromDesigner != null && fromDesigner != activePreset) HandBack();
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(SoulFishMaterialTuner), activePreset, fromDesigner != null);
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

        TunerSave.Save(nameof(SoulFishMaterialTuner), "Save Soul Fish Preset",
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
            "Save Soul Fish Preset", "NewSoulFishPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<SoulFishPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        TunerSave.RecordNew(preset, nameof(SoulFishMaterialTuner));
        Debug.Log($"[SoulFishMaterialTuner] Saved new preset at {path}");
    }
}
