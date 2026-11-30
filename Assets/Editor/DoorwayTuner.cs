using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes a pool doorway — the keyhole cut through the rim wall and the gate filling it — and saves
/// what you land on to a <see cref="DoorwayPreset"/>, which a pool picks in the Level Select
/// Designer (Pool > Rim Wall > Doorway Preset).
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — the gates wearing it follow the
/// look straight away, and the designer rebuilds the walls of the pools wearing it when the shape
/// moves (after its usual rebuild pause). Nothing reaches the preset asset until Save. Turning the
/// toggle off, loading, or closing the window hands the pools back to the preset's saved settings.
/// </summary>
public class DoorwayTuner : EditorWindow, ITunerFreshLoad
{
    public const string Folder = "Assets/ScriptsData/DataScripts/DoorwayPresets";

    [MenuItem("Tools/Level Design/Doorway Tuner", false, 105)]
    public static void Open() => GetWindow<DoorwayTuner>("Doorway Tuner").Show();

    public static void Open(DoorwayPreset preset)
    {
        var w = GetWindow<DoorwayTuner>("Doorway Tuner");
        if (preset != null && preset != w.activePreset && PresetEditing.ConfirmLeave(w)) w.SetActivePreset(preset);
        w.Show();
    }

    /// <summary>
    /// Opens the tuner with no preset, its fields set by <paramref name="seed"/> — a pool's own
    /// numbers, from before it had a preset — ready to Save as New.
    /// </summary>
    public static void OpenFrom(System.Action<DoorwayPreset> seed)
    {
        var w = GetWindow<DoorwayTuner>("Doorway Tuner");
        w.SetActivePreset(null);
        seed?.Invoke(w.working);
        w._so = new SerializedObject(w.working);
        w.Show();
    }

    private const string PrefPreset = "DoorwayTuner_PresetGUID";

    [SerializeField] private DoorwayPreset activePreset;
    [SerializeField] private DoorwayPreset loadedPreset;
    [SerializeField] private bool          applyLive = true;
    [SerializeField] private DoorwayPreset working;

    // The keyhole shape the pools wearing the active preset were last told to build, so a shape
    // edit asks for a rebuild and an edit to the gate's look alone does not.
    private DoorwayPreset _builtShape;

    // The Lock beside Apply Live: shape edits wait for Generate instead of rebuilding.
    [SerializeField] private TunerGenerateLock _generateLock = new TunerGenerateLock();

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(DoorwayTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        _generateLock ??= new TunerGenerateLock();
        _generateLock.ForWindow(nameof(DoorwayTuner));

        if (working == null)
        {
            working = CreateInstance<DoorwayPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<DoorwayPreset>(path);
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
    // which would stand in for the preset on every pool wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            DoorwayPreset.SetLive(activePreset, working);
        else
            DoorwayPreset.EndLive();
        _generateLock.Bypass(Refresh);
    }

    private void HandBack()
    {
        DoorwayPreset.EndLive();
        _generateLock.Bypass(Refresh);
    }

    // The gates look again in their own Update, which the editor only runs when asked; the walls
    // are rebuilt by the designer when the shape the pools show has moved.
    private void Refresh()
    {
        RebuildIfShapeMoved();
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    // What the pools wearing the active preset were built from: its saved settings.
    private void NoteBuiltShape()
    {
        if (_builtShape == null)
        {
            _builtShape = CreateInstance<DoorwayPreset>();
            _builtShape.hideFlags = HideFlags.HideAndDontSave;
        }
        _builtShape.CopySettingsFrom(DoorwayPreset.Resolve(activePreset));
    }

    private void RebuildIfShapeMoved()
    {
        if (activePreset == null || _builtShape == null) return;
        var shown = DoorwayPreset.Resolve(activePreset);
        if (shown.SameShape(_builtShape)) { _generateLock.Clear(); return; }
        if (_generateLock.Hold()) return;   // locked: waits for Generate

        _builtShape.CopySettingsFrom(shown);
        DoorwayPreset.ShapeEdited(activePreset);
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
        DoorwayPreset.Changed();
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

        Section("Shape", "The keyhole cut through the rim wall. Its foot is the river's channel width; " +
                         "Head Height places the head, and the body follows it.");
        Field(nameof(DoorwayPreset.headRadius),    "Head Radius");
        Field(nameof(DoorwayPreset.headHeight),    "Head Height");
        Field(nameof(DoorwayPreset.neckWidth),     "Neck Width");
        Field(nameof(DoorwayPreset.shoulderWidth), "Shoulder Width");
        Field(nameof(DoorwayPreset.smoothness),    "Smoothness");

        Section("Gate", "The grid filling the keyhole on a Soul Fish Area pool.");
        Field(nameof(DoorwayPreset.cellSize),       "Cell Size");
        Field(nameof(DoorwayPreset.lineWidth),      "Line Width");
        Field(nameof(DoorwayPreset.lineBrightness), "Line Brightness");
        Field(nameof(DoorwayPreset.lineOpacity),    "Line Opacity");
        Field(nameof(DoorwayPreset.fillBrightness), "Fill Brightness");
        Field(nameof(DoorwayPreset.fillOpacity),    "Fill Opacity");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties())
        {
            DoorwayPreset.Changed();
            Refresh();
        }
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
                               "The doorway presets kept in " + Folder + ". A pool wears whichever the " +
                               "Level Designer gives it."),
                activePreset, Folder);

            var chosen = (DoorwayPreset)EditorGUILayout.ObjectField(
                picked, typeof(DoorwayPreset), false, GUILayout.Width(150f));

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
                "drives the pools wearing the active preset (Level Designer > a pool's Rim Wall " +
                "> Doorway Preset).",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(DoorwayPreset preset)
    {
        HandBack();
        activePreset = preset;
        RememberPreset();
        NoteBuiltShape();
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
        TunerFreshLoad.Logged(nameof(DoorwayTuner), activePreset, false);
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
                "Save Doorway",
                reminder +
                $"Overwrite '{activePreset.name}' with the current tuner values?\n\n" +
                TunerSaveChanges.Describe(activePreset, p => p.CopySettingsFrom(working)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(activePreset, "Save Doorway");
        activePreset.CopySettingsFrom(working);
        EditorUtility.SetDirty(activePreset);
        AssetDatabase.SaveAssetIfDirty(activePreset);
        DoorwayPreset.Changed();
        _generateLock.Bypass(Refresh);

        Debug.Log($"[DoorwayTuner] Saved to {activePreset.name}");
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
            "Save Doorway Preset", "NewDoorwayPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<DoorwayPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        NoteBuiltShape();
        TakeOver();

        Debug.Log($"[DoorwayTuner] Saved new preset at {path}");
    }
}
