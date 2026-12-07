using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes how the level select boat drives, turns, sits on the water and leans
/// (<see cref="LevelSelectBoatControl"/>) and saves what you land on to a
/// <see cref="LevelSelectBoatControlPreset"/>, which the boat control wears through its Preset slot.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — a boat in play mode wearing it
/// drives on the new values as you tune. Nothing reaches the preset asset until Save (through
/// <see cref="TunerSave"/>, so every Save leaves a copy in TunerHistory). Turning the toggle off,
/// loading, or closing the window hands the boat back to the preset's saved settings.
/// </summary>
public class LevelSelectBoatControlTuner : EditorWindow, ITunerFollowsLevel
{
    public const string Folder = "Assets/ScriptsData/DataScripts/BoatControlPresets";

    [MenuItem("Tools/Level Design/Boat Control Tuner", false, 107)]
    public static void Open() => GetWindow<LevelSelectBoatControlTuner>("Boat Control Tuner").Show();

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New. Asks
    /// first when the tuner holds unsaved changes to another preset.
    /// </summary>
    public static void Open(LevelSelectBoatControlPreset preset)
    {
        var w = GetWindow<LevelSelectBoatControlTuner>("Boat Control Tuner");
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

    private const string PrefPreset = "LevelSelectBoatControlTuner_PresetGUID";

    [SerializeField] private LevelSelectBoatControlPreset activePreset;
    [SerializeField] private LevelSelectBoatControlPreset loadedPreset;
    [SerializeField] private bool                         applyLive = true;
    [SerializeField] private LevelSelectBoatControlPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder =
        new TunerUnsavedReminder(nameof(LevelSelectBoatControlTuner));
    private Vector2 _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<LevelSelectBoatControlPreset>();

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<LevelSelectBoatControlPreset>(path);
            }
        }

        // DontSave, not HideAndDontSave — that one carries NotEditable, which greys out every
        // field drawn from this copy.
        working.hideFlags = HideFlags.DontSave;

        _so = new SerializedObject(working);
        Undo.undoRedoPerformed += OnUndoRedo;
        EditorApplication.update += RemindToSave;
        EditorApplication.update += RepaintSpeed;
        TakeOver();
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        EditorApplication.update -= RemindToSave;
        EditorApplication.update -= RepaintSpeed;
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
            LevelSelectBoatControlPreset.SetLive(activePreset, working);
        else
            LevelSelectBoatControlPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        LevelSelectBoatControlPreset.EndLive();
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

    // In play mode the speed readout at the top is redrawn ~10 times a second.
    private double _nextSpeedRepaint;
    private LevelSelectBoatControl _speedBoat;

    private void RepaintSpeed()
    {
        if (!EditorApplication.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _nextSpeedRepaint) return;
        _nextSpeedRepaint = now + 0.1;
        Repaint();
    }

    // The boat's current speed, shown at the top while the game runs.
    private void DrawCurrentSpeed()
    {
        if (!EditorApplication.isPlaying) { _speedBoat = null; return; }
        if (_speedBoat == null) _speedBoat = FindAnyObjectByType<LevelSelectBoatControl>();

        string text = _speedBoat != null
            ? $"Current Speed   {_speedBoat.CurrentSpeed:F2}"
            : "Current Speed   no boat in play";
        EditorGUILayout.LabelField(text, EditorStyles.boldLabel);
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

        DrawCurrentSpeed();
        DrawPresetRow();

        if (_so == null || _so.targetObject != working) _so = new SerializedObject(working);
        _so.Update();

        EditorGUILayout.Space();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        DrawSceneBoatNote();

        Section("Speed", null);
        Field(nameof(LevelSelectBoatControlPreset.baseMoveSpeed),    "Base Move Speed");
        Field(nameof(LevelSelectBoatControlPreset.boostedMoveSpeed), "Boosted Move Speed");
        Field(nameof(LevelSelectBoatControlPreset.acceleration),     "Acceleration");
        Field(nameof(LevelSelectBoatControlPreset.deceleration),     "Deceleration");

        Section("Turning", null);
        Field(nameof(LevelSelectBoatControlPreset.maxTurnSpeed),      "Max Turn Speed");
        Field(nameof(LevelSelectBoatControlPreset.turnAcceleration),  "Turn Acceleration");
        Field(nameof(LevelSelectBoatControlPreset.turnDeceleration),  "Turn Deceleration");
        Field(nameof(LevelSelectBoatControlPreset.shoulderLeadAngle), "Shoulder Lead Angle");
        Field(nameof(LevelSelectBoatControlPreset.shoulderTurnSpeed), "Shoulder Turn Speed");

        Section("Shift Handling", null);
        Field(nameof(LevelSelectBoatControlPreset.shiftSpeedMultiplier), "Speed Multiplier");
        Field(nameof(LevelSelectBoatControlPreset.shiftTurnMultiplier),  "Turn Multiplier");

        Section("Anchoring", null);
        Field(nameof(LevelSelectBoatControlPreset.anchorKey), "Anchor Key");

        Section("Water", null);
        Field(nameof(LevelSelectBoatControlPreset.surfaceProbeUp),   "Surface Probe Up");
        Field(nameof(LevelSelectBoatControlPreset.surfaceProbeDown), "Surface Probe Down");
        Field(nameof(LevelSelectBoatControlPreset.floatOffset),      "Float Offset");

        Section("Slope Lean", null);
        Field(nameof(LevelSelectBoatControlPreset.slopeProbeLength),  "Slope Probe Length");
        Field(nameof(LevelSelectBoatControlPreset.slopeLean),         "Slope Lean");
        Field(nameof(LevelSelectBoatControlPreset.maxSlopeLeanAngle), "Max Slope Lean Angle");
        Field(nameof(LevelSelectBoatControlPreset.slopeLeanTime),     "Slope Lean Time");

        Section("Turn Lean", null);
        Field(nameof(LevelSelectBoatControlPreset.turnLeanAngle), "Turn Lean Angle");
        Field(nameof(LevelSelectBoatControlPreset.turnLeanTime),  "Turn Lean Time");

        Section("Collision", null);
        Field(nameof(LevelSelectBoatControlPreset.knockOffSpeed),  "Knock Off Speed");
        Field(nameof(LevelSelectBoatControlPreset.knockOffChance), "Knock Off Chance (%)");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
    }

    // Which preset the open scene's boat control wears, so Apply Live reaching it (or not) is
    // plain to see.
    private void DrawSceneBoatNote()
    {
        var control = FindAnyObjectByType<LevelSelectBoatControl>();
        if (control == null)
        {
            EditorGUILayout.HelpBox("No LevelSelectBoatControl in the open scene.", MessageType.None);
            return;
        }

        var worn = control.Preset;
        if (worn == null)
        {
            EditorGUILayout.HelpBox(
                "The scene's boat control has no preset in its Preset slot, so it drives on the defaults " +
                "and Apply Live does not reach it. Pick one in the Level Designer's Boat Control Preset row.",
                MessageType.Warning);
        }
        else if (worn != activePreset)
        {
            EditorGUILayout.HelpBox(
                $"The scene's boat control wears '{worn.name}', not the active preset, so Apply Live " +
                "does not reach it.", MessageType.Warning);
        }
        else
        {
            EditorGUILayout.HelpBox(
                "The scene's boat control wears the active preset. Apply Live drives it in play mode.",
                MessageType.None);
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
                               "The boat control presets kept in " + Folder + ". The boat wears whichever " +
                               "is in the boat control's Preset slot."),
                activePreset, Folder);

            var chosen = (LevelSelectBoatControlPreset)EditorGUILayout.ObjectField(
                picked, typeof(LevelSelectBoatControlPreset), false, GUILayout.Width(150f));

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
                "the Level Designer's ScenePresets › Boat Control Preset row, which puts it on the scene's " +
                "boat control so Apply Live reaches it.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(LevelSelectBoatControlPreset preset)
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

    public Object PresetFor(LevelSelectDesignerData level) => level != null ? level.boatControlPreset : null;
    public Object LoadedPreset => loadedPreset;

    // Unity just opened, or the designer's level changed: throw away the values the window carried
    // and load them fresh — the level's Boat Control Preset when it names one, else the row's.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = designer != null ? designer.boatControlPreset : null;
        if (fromDesigner != null && fromDesigner != activePreset) HandBack();
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LevelSelectBoatControlTuner), activePreset, fromDesigner != null);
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

        TunerSave.Save(nameof(LevelSelectBoatControlTuner), "Save Boat Control Preset",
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
            "Save Boat Control Preset", "NewBoatControlPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<LevelSelectBoatControlPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        TunerSave.RecordNew(preset, nameof(LevelSelectBoatControlTuner));
        Debug.Log($"[LevelSelectBoatControlTuner] Saved new preset at {path}");
    }
}
