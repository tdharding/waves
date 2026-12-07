using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes the level select sonar (<see cref="LevelSelectSonar"/>) — its key, the see-through circle
/// it opens on the river water round the boat, and how fast that opens and closes — and saves what
/// you land on to a <see cref="LevelSelectSonarPreset"/>, which the sonar wears through its Preset slot.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — a sonar in play mode wearing it
/// opens on the new values as you tune. Nothing reaches the preset asset until Save (through
/// <see cref="TunerSave"/>, so every Save leaves a copy in TunerHistory). Turning the toggle off,
/// loading, or closing the window hands the sonar back to the preset's saved settings.
/// </summary>
public class LevelSelectSonarTuner : EditorWindow, ITunerFollowsLevel
{
    public const string Folder = "Assets/ScriptsData/DataScripts/SonarPresets";

    [MenuItem("Tools/Level Design/Sonar Tuner", false, 108)]
    public static void Open() => GetWindow<LevelSelectSonarTuner>("Sonar Tuner").Show();

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(LevelSelectSonarPreset preset)
    {
        var w = GetWindow<LevelSelectSonarTuner>("Sonar Tuner");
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

    private const string PrefPreset = "LevelSelectSonarTuner_PresetGUID";

    [SerializeField] private LevelSelectSonarPreset activePreset;
    [SerializeField] private LevelSelectSonarPreset loadedPreset;
    [SerializeField] private bool                   applyLive = true;
    [SerializeField] private LevelSelectSonarPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder =
        new TunerUnsavedReminder(nameof(LevelSelectSonarTuner));
    private Vector2 _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<LevelSelectSonarPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<LevelSelectSonarPreset>(path);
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
    // which would stand in for the preset on the sonar wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            LevelSelectSonarPreset.SetLive(activePreset, working);
        else
            LevelSelectSonarPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        LevelSelectSonarPreset.EndLive();
        Refresh();
    }

    private static void Refresh() => EditorApplication.QueuePlayerLoopUpdate();

    /// <summary>The Apply Live switch.</summary>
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

    // In play mode the note under the preset row says how open the sonar is right now.
    private void OnInspectorUpdate()
    {
        if (EditorApplication.isPlaying) Repaint();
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

        DrawSceneSonarNote();

        Section("Key");
        Field(nameof(LevelSelectSonarPreset.sonarKey), "Sonar Key");

        Section("Reveal");
        Field(nameof(LevelSelectSonarPreset.radius),    "Radius");
        Field(nameof(LevelSelectSonarPreset.edgeWidth), "Edge Width");

        Section("Timing");
        Field(nameof(LevelSelectSonarPreset.openTime),  "Open Time");
        Field(nameof(LevelSelectSonarPreset.closeTime), "Close Time");

        Section("Depth");
        Field(nameof(LevelSelectSonarPreset.depthGradient), "Depth Gradient");
        Field(nameof(LevelSelectSonarPreset.maxDepth),      "Max Depth");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
    }

    // Which preset the boat's sonar wears, so Apply Live reaching it (or not) is plain to see.
    private void DrawSceneSonarNote()
    {
        var sonar = FindAnyObjectByType<LevelSelectSonar>();
        if (sonar == null)
        {
            EditorGUILayout.HelpBox(
                "The boat has no sonar yet. In the Level Designer press Deploy on the Scene Deploy › " +
                "Player Boat GO row to add it.", MessageType.Warning);
            return;
        }

        var worn = sonar.Preset;
        if (worn == null)
        {
            EditorGUILayout.HelpBox(
                "The boat's sonar has no preset, so it runs on the defaults and Apply Live does not reach " +
                "it. Pick one in the Level Designer's ScenePresets › Sonar Preset row.", MessageType.Warning);
        }
        else if (worn != activePreset)
        {
            EditorGUILayout.HelpBox(
                $"The boat's sonar wears '{worn.name}', not the active preset, so Apply Live does not reach it.",
                MessageType.Warning);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "The boat's sonar wears the active preset. Apply Live drives it in play mode.",
                MessageType.None);
        }

        if (EditorApplication.isPlaying)
            EditorGUILayout.LabelField(
                $"Sonar {(sonar.IsOpen ? "open" : "closed")} — circle reaches {sonar.CurrentRadius:0.###} now.",
                EditorStyles.miniLabel);
    }

    private static void Section(string title)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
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
                               "The sonar presets kept in " + Folder + ". The boat's sonar wears whichever " +
                               "the Level Designer's Sonar Preset row names."),
                activePreset, Folder);

            var chosen = (LevelSelectSonarPreset)EditorGUILayout.ObjectField(
                picked, typeof(LevelSelectSonarPreset), false, GUILayout.Width(150f));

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
                "Assign a preset to enable Load and Save, or tune first and Save as New. Then pick it in " +
                "the Level Designer's ScenePresets › Sonar Preset row, which puts it on the boat's sonar so " +
                "Apply Live reaches it.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(LevelSelectSonarPreset preset)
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

    public Object PresetFor(LevelSelectDesignerData level) => level != null ? level.sonarPreset : null;
    public Object LoadedPreset => loadedPreset;

    // Unity just opened, or the designer's level changed: throw away the values the window carried
    // and load them fresh — the level's Sonar Preset when it names one, else the row's.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = designer != null ? designer.sonarPreset : null;
        if (fromDesigner != null && fromDesigner != activePreset) HandBack();
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LevelSelectSonarTuner), activePreset, fromDesigner != null);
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

        TunerSave.Save(nameof(LevelSelectSonarTuner), "Save Sonar Preset",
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
            "Save Sonar Preset", "NewSonarPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<LevelSelectSonarPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        TunerSave.RecordNew(preset, nameof(LevelSelectSonarTuner));
        Debug.Log($"[LevelSelectSonarTuner] Saved new preset at {path}");
    }
}
