using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes a gate puzzle and saves what you land on to a <see cref="GatePuzzlePreset"/>, which a
/// screen picks in the Level Select Designer (Screen > Interact > Shows: Gate Puzzle).
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — a puzzle being played reads its
/// play, sound and cinematic from it, and Generate builds the shape from it. Nothing reaches the
/// preset asset until Save. Turning the toggle off, loading, or closing the window hands the
/// screens back to the preset's saved settings.
///
/// The shape is baked into the generated puzzle, so a shape edit asks the designer to rebuild the
/// rim nodes whose screens wear the preset (as the Doorway Tuner does for pool walls). The stone of
/// each part is picked in the NomKabar Structure Material Tuner's Gate Puzzles Designation.
/// </summary>
public class GatePuzzleTuner : EditorWindow, ITunerFreshLoad
{
    public const string Folder = "Assets/ScriptsData/DataScripts/GatePuzzlePresets";

    // What a fresh tuner scrapes with, until a preset says otherwise.
    private const string DefaultScrapePath = "Assets/SoundMusicFX/GatePuzzle/RockScrapeLoop.wav";

    [MenuItem("Tools/Level Design/Gate Puzzle Tuner", false, 104)]
    public static void Open() => GetWindow<GatePuzzleTuner>("Gate Puzzle Tuner").Show();

    public static void Open(GatePuzzlePreset preset)
    {
        var w = GetWindow<GatePuzzleTuner>("Gate Puzzle Tuner");
        if (preset != null && preset != w.activePreset && PresetEditing.ConfirmLeave(w)) w.SetActivePreset(preset);
        w.Show();
    }

    private const string PrefPreset = "GatePuzzleTuner_PresetGUID";

    [SerializeField] private GatePuzzlePreset activePreset;
    [SerializeField] private GatePuzzlePreset loadedPreset;
    [SerializeField] private bool             applyLive = true;
    [SerializeField] private GatePuzzlePreset working;

    // The shape the screens wearing the active preset were last told to build, so a shape edit
    // asks for a rebuild and an edit to play, sound or cinematic alone does not.
    private GatePuzzlePreset _builtShape;

    // The Lock beside Apply Live: shape edits wait for Generate instead of rebuilding.
    [SerializeField] private TunerGenerateLock _generateLock = new TunerGenerateLock();

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(GatePuzzleTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        _generateLock ??= new TunerGenerateLock();
        _generateLock.ForWindow(nameof(GatePuzzleTuner));

        if (working == null)
        {
            working = CreateInstance<GatePuzzlePreset>();
            working.scrapeSound = AssetDatabase.LoadAssetAtPath<AudioClip>(DefaultScrapePath);

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<GatePuzzlePreset>(path);
            }
        }

        // DontSave, not HideAndDontSave — that one carries NotEditable, which greys out every
        // field drawn from this copy.
        working.hideFlags = HideFlags.DontSave;

        _so = new SerializedObject(working);
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.update += RemindToSave;
        NoteBuiltShape();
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
        if (working != null)     DestroyImmediate(working);
        if (_builtShape != null) DestroyImmediate(_builtShape);
    }

    // Only once the row's preset was really loaded: before that the fields may hold defaults,
    // which would stand in for the preset on every screen wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            GatePuzzlePreset.SetLive(activePreset, working);
        else
            GatePuzzlePreset.EndLive();
        _generateLock.Bypass(Refresh);
    }

    private void HandBack()
    {
        GatePuzzlePreset.EndLive();
        _generateLock.Bypass(Refresh);
    }

    // Anything showing the live values is drawn again; the screens' puzzles are rebuilt by the
    // designer when the shape they show has moved.
    private void Refresh()
    {
        RebuildIfShapeMoved();
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    // What the screens wearing the active preset were built from: its saved settings.
    private void NoteBuiltShape()
    {
        if (_builtShape == null)
        {
            _builtShape = CreateInstance<GatePuzzlePreset>();
            _builtShape.hideFlags = HideFlags.HideAndDontSave;
        }
        _builtShape.CopySettingsFrom(GatePuzzlePreset.Resolve(activePreset));
    }

    private void RebuildIfShapeMoved()
    {
        if (activePreset == null || _builtShape == null) return;
        var shown = GatePuzzlePreset.Resolve(activePreset);
        if (shown.SameShape(_builtShape)) { _generateLock.Clear(); return; }
        if (_generateLock.Hold()) return;   // locked: waits for Generate

        _builtShape.CopySettingsFrom(shown);
        GatePuzzlePreset.ShapeEdited(activePreset);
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
        GatePuzzlePreset.Changed();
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
            _generateLock.DrawToolbar(applyLive, RebuildIfShapeMoved);
            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live",
                                         EditorStyles.toolbarButton, GUILayout.Width(80));
        }

        DrawPresetRow();

        if (_so == null || _so.targetObject != working) _so = new SerializedObject(working);
        _so.Update();

        EditorGUILayout.Space();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        EditorGUILayout.HelpBox(
            "The shape is built into the river: with Apply Live on, the screens wearing this preset " +
            "rebuild after the Rebuild Delay (the Level Designer must be open). Each part's stone is picked in the NomKabar Structure Material Tuner > Designation: Gate Puzzles.",
            MessageType.None);

        Section("Backdrop", "The slab across the screen the grooves and cups are cut into.");
        Field(nameof(GatePuzzlePreset.slabThickness), "Thickness");

        Section("Pathways", "Grooves cut into the backdrop.");
        Field(nameof(GatePuzzlePreset.pathwayWidth), "Width");
        Field(nameof(GatePuzzlePreset.grooveDepth),  "Depth");
        Field(nameof(GatePuzzlePreset.centreSize),   "Centre Size");
        Field(nameof(GatePuzzlePreset.armLength),    "Horizontal Length");

        // Shown as what it comes to — the horizontal's, until it is given its own.
        var vertical = _so.FindProperty(nameof(GatePuzzlePreset.verticalLength));
        EditorGUI.BeginChangeCheck();
        float shown = EditorGUILayout.FloatField(new GUIContent("Vertical Length", vertical.tooltip),
                                                 working.VerticalLength);
        if (EditorGUI.EndChangeCheck()) vertical.floatValue = Mathf.Max(shown, 0.01f);

        Section("Nodes", "Cups cut into the backdrop at the grooves' ends.");
        Field(nameof(GatePuzzlePreset.nodeSize), "Size");
        Field(nameof(GatePuzzlePreset.cupDepth), "Depth");

        Section("Sphere", null);
        Field(nameof(GatePuzzlePreset.sphereSize),  "Size");
        Field(nameof(GatePuzzlePreset.sphereSides), "Sides");
        Field(nameof(GatePuzzlePreset.sphereRows),  "Rows");

        Section("Rod", "The sphere is fixed on it, standing out of the grooves.");
        Field(nameof(GatePuzzlePreset.rodLength), "Length");
        Field(nameof(GatePuzzlePreset.rodWidth),  "Width");

        Section("Material", "Over the NomKabar Structure Material Tuner's Gate Puzzles Designation, on these screens only. Live — no rebuild.");
        Field(nameof(GatePuzzlePreset.overrideScale), "Override Scale");
        using (new EditorGUI.DisabledScope(!working.overrideScale))
            Field(nameof(GatePuzzlePreset.textureScale), "Scale");
        Field(nameof(GatePuzzlePreset.textureOffset), "Offset");
        Field(nameof(GatePuzzlePreset.overrideHandleScale), "Override Handle Scale");
        using (new EditorGUI.DisabledScope(!working.overrideHandleScale))
            Field(nameof(GatePuzzlePreset.handleTextureScale), "Handle Scale");

        Section("Play", null);
        Field(nameof(GatePuzzlePreset.returnTime),  "Return Time");
        Field(nameof(GatePuzzlePreset.solvedPause), "Solved Pause");

        Section("Sound", null);
        Field(nameof(GatePuzzlePreset.scrapeSound),     "Scrape Sound");
        Field(nameof(GatePuzzlePreset.scrapeVolume),    "Volume");
        Field(nameof(GatePuzzlePreset.fullVolumeSpeed), "Full Volume Speed");
        Field(nameof(GatePuzzlePreset.volumeSmoothing), "Volume Smoothing");

        Section("Cinematic", null);
        Field(nameof(GatePuzzlePreset.cinematic), "Cinematic");
        using (new EditorGUI.DisabledScope(!working.cinematic))
            Field(nameof(GatePuzzlePreset.cinematicHold), "Hold");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties())
        {
            GatePuzzlePreset.Changed();
            Refresh();
        }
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
                               "The gate puzzle presets kept in " + Folder + ". A screen wears whichever " +
                               "the Level Designer gives it."),
                activePreset, Folder);

            var chosen = (GatePuzzlePreset)EditorGUILayout.ObjectField(
                picked, typeof(GatePuzzlePreset), false, GUILayout.Width(150f));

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
                "Assign a preset to enable Load and Save, or tune first and Save as New. Apply Live " +
                "drives the screens wearing the active preset (Level Designer > a rim node's " +
                "Screen > Interact > Shows: Gate Puzzle > Preset).",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(GatePuzzlePreset preset)
    {
        HandBack();
        activePreset = preset;
        RememberPreset();
        NoteBuiltShape();
        Refresh();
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

    // Unity just opened: throw away the values the window carried over and load them fresh from
    // the preset in the Active Preset row (the designer names none for this tuner as a whole).
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        TunerFreshLoad.Logged(nameof(GatePuzzleTuner), activePreset, false);
        if (activePreset == null) return;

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

        if (ask && !EditorUtility.DisplayDialog(
                "Save Gate Puzzle",
                reminder +
                $"Overwrite '{activePreset.name}' with the current tuner values?\n\n" +
                TunerSaveChanges.Describe(activePreset, p => p.CopySettingsFrom(working)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(activePreset, "Save Gate Puzzle");
        activePreset.CopySettingsFrom(working);
        EditorUtility.SetDirty(activePreset);
        AssetDatabase.SaveAssetIfDirty(activePreset);
        GatePuzzlePreset.Changed();
        _generateLock.Bypass(Refresh);

        Debug.Log($"[GatePuzzleTuner] Saved to {activePreset.name}");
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
            "Save Gate Puzzle Preset", "NewGatePuzzlePreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<GatePuzzlePreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        NoteBuiltShape();
        Refresh();
        TakeOver();

        Debug.Log($"[GatePuzzleTuner] Saved new preset at {path}");
    }
}
