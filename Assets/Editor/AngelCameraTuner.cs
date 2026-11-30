using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes the Angel View (the level select camera above the angel, looking down the line from her
/// to the boat) and saves what you land on to an <see cref="AngelCameraPreset"/>, which the camera
/// wears through <see cref="LevelSelectCameraController"/>'s Angel Camera Preset slot.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — the camera in play mode picks up
/// each edit. Nothing reaches the preset asset until Save. Turning the toggle off, loading, or
/// closing the window hands the camera back to the preset's saved settings.
/// </summary>
public class AngelCameraTuner : EditorWindow, ITunerFreshLoad
{
    public const string Folder = "Assets/ScriptsData/DataScripts/AngelCameraPresets";

    [MenuItem("Tools/Characters/Angel Camera Tuner", false, 604)]
    public static void OpenWindow() => GetWindow<AngelCameraTuner>("Angel Camera Tuner").Show();

    /// <summary>Opens the tuner on <paramref name="preset"/> (asking first about unsaved changes to another).</summary>
    public static void Open(AngelCameraPreset preset)
    {
        var w = GetWindow<AngelCameraTuner>("Angel Camera Tuner");
        if (preset != null && preset != w.activePreset && PresetEditing.ConfirmLeave(w)) w.SetActivePreset(preset);
        w.Show();
    }

    private const string PrefPreset = "AngelCameraTuner_PresetGUID";

    [SerializeField] private AngelCameraPreset activePreset;
    [SerializeField] private AngelCameraPreset loadedPreset;
    [SerializeField] private bool              applyLive = true;
    [SerializeField] private AngelCameraPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(AngelCameraTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<AngelCameraPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<AngelCameraPreset>(path);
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
    // which would stand in for the preset on the camera wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            AngelCameraPreset.SetLive(activePreset, working);
        else
            AngelCameraPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        AngelCameraPreset.EndLive();
        Refresh();
    }

    private static void Refresh() => EditorApplication.QueuePlayerLoopUpdate();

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

        EditorGUILayout.HelpBox(
            "The level select camera in play mode. Apply Live drives the camera whose Angel Camera " +
            "Preset slot (LevelSelectCameraController) holds the active preset. Press its Angel View " +
            "Key (1) in play to switch to the view.",
            MessageType.None);

        Section("Angel View",
                "The camera above the angel, looking at the boat down the line from her to it.");
        Field(nameof(AngelCameraPreset.verticalOffset),   "Vertical Offset");
        Field(nameof(AngelCameraPreset.horizontalOffset), "Horizontal Offset");
        Field(nameof(AngelCameraPreset.distanceBehind),   "Distance Behind");
        Field(nameof(AngelCameraPreset.smoothing),        "Smoothing");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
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
                               "The angel camera presets kept in " + Folder + ". The camera wears " +
                               "whichever is in its Angel Camera Preset slot."),
                activePreset, Folder);

            var chosen = (AngelCameraPreset)EditorGUILayout.ObjectField(
                picked, typeof(AngelCameraPreset), false, GUILayout.Width(150f));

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
                "Assign a preset to enable Load and Save, or tune first and Save as New. Then put it in " +
                "the camera's Angel Camera Preset slot (LevelSelectCameraController) so Apply Live reaches it.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(AngelCameraPreset preset)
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

    // Unity just opened: throw away the values the window carried over and load them fresh from
    // the preset in the Active Preset row (the designer names none for this tuner).
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        TunerFreshLoad.Logged(nameof(AngelCameraTuner), activePreset, false);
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
                "Save Angel Camera",
                reminder +
                $"Overwrite '{activePreset.name}' with the current tuner values?\n\n" +
                TunerSaveChanges.Describe(activePreset, p => p.CopySettingsFrom(working)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(activePreset, "Save Angel Camera");
        activePreset.CopySettingsFrom(working);
        EditorUtility.SetDirty(activePreset);
        AssetDatabase.SaveAssetIfDirty(activePreset);
        Refresh();

        Debug.Log($"[AngelCameraTuner] Saved to {activePreset.name}");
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
            "Save Angel Camera Preset", "NewAngelCameraPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<AngelCameraPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        Debug.Log($"[AngelCameraTuner] Saved new preset at {path}");
    }
}
