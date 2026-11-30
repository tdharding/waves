using UnityEditor;
using UnityEngine;

/// <summary>
/// Tunes the level select Tab map (<see cref="LevelSelectMapUI"/>) and saves what you land on to a
/// <see cref="MapTunerPreset"/>, which the map wears through its Preset slot.
///
/// The same arrangement as the other tuners: the window edits its own working copy, and while
/// Apply Live is on that copy stands in for the active preset — a map in play mode wearing it
/// redraws as you tune. Nothing reaches the preset asset until Save. Turning the toggle off,
/// loading, or closing the window hands the map back to the preset's saved settings.
/// </summary>
public class MapTuner : EditorWindow, ITunerFreshLoad
{
    public const string Folder = "Assets/ScriptsData/DataScripts/MapTunerPresets";

    [MenuItem("Tools/Level Design/Map Tuner", false, 106)]
    public static void Open() => GetWindow<MapTuner>("Map Tuner").Show();

    private const string PrefPreset = "MapTuner_PresetGUID";

    [SerializeField] private MapTunerPreset activePreset;
    [SerializeField] private MapTunerPreset loadedPreset;
    [SerializeField] private bool           applyLive = true;
    [SerializeField] private MapTunerPreset working;

    private SerializedObject _so;
    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(MapTuner));
    private Vector2          _scroll;

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        if (working == null)
        {
            working = CreateInstance<MapTunerPreset>();
            // A fresh tuner starts from the canvas map's Height Gradient, as the map first drew.
            working.heightGradient = MapTunerPreset.CopyGradient(LevelSelectDesignerSettings.MapGradient);

            if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
            {
                string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
                if (!string.IsNullOrEmpty(path))
                    activePreset = AssetDatabase.LoadAssetAtPath<MapTunerPreset>(path);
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
    // which would stand in for the preset on the map wearing it.
    private void TakeOver()
    {
        if (applyLive && TunerLoadedPreset.IsLoaded(activePreset, loadedPreset))
            MapTunerPreset.SetLive(activePreset, working);
        else
            MapTunerPreset.EndLive();
        Refresh();
    }

    private void HandBack()
    {
        MapTunerPreset.EndLive();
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
            "The Tab map in play mode. Apply Live drives the map whose Preset slot (LevelSelectMapUI, " +
            "on SCRIPTS2 > MapController) holds the active preset; press Tab in play mode to see it.",
            MessageType.None);

        Section("Open + Close", null);
        Field(nameof(MapTunerPreset.toggleKey), "Toggle Key");
        Field(nameof(MapTunerPreset.fadeSpeed), "Fade Speed");

        Section("Layout", null);
        Field(nameof(MapTunerPreset.padding), "Padding");

        Section("Landscape", "The Level Designer's canvas height map.");
        var res = _so.FindProperty(nameof(MapTunerPreset.resolution));
        var names = new GUIContent[MapTunerPreset.Resolutions.Length];
        for (int i = 0; i < names.Length; i++) names[i] = new GUIContent(MapTunerPreset.Resolutions[i].ToString());
        res.intValue = EditorGUILayout.IntPopup(new GUIContent("Resolution", res.tooltip), res.intValue,
                                                names, MapTunerPreset.Resolutions);
        Field(nameof(MapTunerPreset.heightGradient), "Height Gradient");
        Field(nameof(MapTunerPreset.cutColour),      "Cut Colour");

        Section("River Paths", "Each path's width comes from its river's settings (River Profile Inner Width + node width overrides); Thickness scales it.");
        Field(nameof(MapTunerPreset.riverPathColour),    "Colour");
        Field(nameof(MapTunerPreset.riverPathThickness), "Thickness");

        Section("Pools", "Each pool's size comes from its own Pool Shape (Pool Radius); Size scales it.");
        Field(nameof(MapTunerPreset.poolColour), "Colour");
        Field(nameof(MapTunerPreset.poolSize),   "Size");

        Section("Zoom + Pan", "Scroll to zoom about the mouse, hold the left button to drag. Each opening starts on the whole map.");
        Field(nameof(MapTunerPreset.maxZoom),  "Max Zoom");
        Field(nameof(MapTunerPreset.zoomStep), "Zoom Step");

        Section("Boat Pointer", null);
        Field(nameof(MapTunerPreset.pointerSize),       "Size");
        Field(nameof(MapTunerPreset.pointerColour),     "Colour");
        Field(nameof(MapTunerPreset.pointerEdgeColour), "Edge Colour");
        Field(nameof(MapTunerPreset.pointerEdgeWidth),  "Edge Width");

        EditorGUILayout.EndScrollView();

        if (_so.ApplyModifiedProperties()) Refresh();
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
                               "The map tuner presets kept in " + Folder + ". The map wears whichever " +
                               "is in its Preset slot."),
                activePreset, Folder);

            var chosen = (MapTunerPreset)EditorGUILayout.ObjectField(
                picked, typeof(MapTunerPreset), false, GUILayout.Width(150f));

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
                "the map's Preset slot (LevelSelectMapUI) so Apply Live reaches it.",
                MessageType.Info);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // PRESETS
    // ─────────────────────────────────────────────────────────────

    private void SetActivePreset(MapTunerPreset preset)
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
        TunerFreshLoad.Logged(nameof(MapTuner), activePreset, false);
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
                "Save Map",
                reminder +
                $"Overwrite '{activePreset.name}' with the current tuner values?\n\n" +
                TunerSaveChanges.Describe(activePreset, p => p.CopySettingsFrom(working)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(activePreset, "Save Map");
        activePreset.CopySettingsFrom(working);
        EditorUtility.SetDirty(activePreset);
        AssetDatabase.SaveAssetIfDirty(activePreset);
        Refresh();

        Debug.Log($"[MapTuner] Saved to {activePreset.name}");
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
            "Save Map Tuner Preset", "NewMapTunerPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(Folder));
        if (string.IsNullOrEmpty(path)) return;

        HandBack();

        var preset = CreateInstance<MapTunerPreset>();
        preset.CopySettingsFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset = preset;
        loadedPreset = preset;
        RememberPreset();
        TakeOver();

        Debug.Log($"[MapTuner] Saved new preset at {path}");
    }
}
