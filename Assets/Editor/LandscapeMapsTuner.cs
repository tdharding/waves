using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The Landscape Maps Tuner — the painted landscape of a level, painted straight onto the
/// landscape tiles in the Scene view.
///
/// Three grids laid over the landscape tile area, held together in one <see cref="LandscapeMapsPreset"/>:
///   Height   black = Low, white = High: the base the hill points (when on) add to
///   Noise    white = full rocky noise, black = smooth, pushing by Noise Height
///   Texture  how much Red, Blue and Yellow: the designations the Level Select Landscape Tuner
///            shades by; unpainted ground is Landscape. Draw and Blend only.
///
/// Follows the tuner conventions: the window edits its own working copy, the Active Preset row
/// loads one, Save writes it back (through <see cref="TunerSave"/>), the save reminder and the
/// close prompt watch it. While Apply Live is on the working copy is the scene's painted ground —
/// the tiles re-bake as you paint; Apply Live off, or closing the window, hands the scene back the
/// saved maps of the preset the level wears (the Level Designer's ScenePresets › Landscape Maps
/// Preset). The Lock beside Apply Live holds the Height and Noise re-bakes for Generate; Texture
/// paint is shading only and still shows straight away.
///
/// While the window is open in front, the open tab's map is laid over the tiles in the Scene view
/// and clicking and dragging on them paints (<c>LandscapeMapsTuner.Brush.cs</c>).
///
/// Built 2026-11-25 from the Level Designer's Landscape Maps tool (archived in
/// Archive/DesignerLandscapeMaps/).
/// </summary>
public partial class LandscapeMapsTuner : EditorWindow, ITunerFollowsLevel
{
    private const string Title = "Landscape Maps";

    [MenuItem("Tools/Tuners/Landscape Maps Tuner", false, 222)]
    public static void Open() => Bring();

    /// <summary>
    /// Opens the tuner on <paramref name="preset"/> and loads it — a preset row's Edit / New, or the
    /// designer's Landscape button arrow. Asks first when the tuner holds unsaved changes to another
    /// preset.
    /// </summary>
    public static void Open(LandscapeMapsPreset preset)
    {
        var w = Bring();
        bool other = preset != w.activePreset;
        if (preset != null && (other || !TunerLoadedPreset.IsLoaded(w.activePreset, w.loadedPreset))
            && (!other || PresetEditing.ConfirmLeave(w)))
        {
            w.activePreset = preset;
            w.RememberPreset();
            w.LoadFromPreset();
        }
        w.Focus();
    }

    // Opens like the preset windows: a new one is a utility window, so it stays in front of the
    // designer and Scene view (KeepInFront lifts it back above the floating window you click). One
    // already open is only brought forward — re-showing an open window can break it.
    private static LandscapeMapsTuner Bring()
    {
        var all = Resources.FindObjectsOfTypeAll<LandscapeMapsTuner>();
        if (all.Length > 0)
        {
            all[0].Show();
            all[0].Focus();
            return all[0];
        }
        var w = CreateInstance<LandscapeMapsTuner>();
        w.titleContent = new GUIContent(Title);
        w.ShowUtility();
        w.Focus();
        return w;
    }

    // ─────────────────────────────────────────────────────────────
    // HOOKS THE LEVEL DESIGNER FILLS
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The level the Level Designer has open (its working data), set while the designer is open.
    /// With no designer open the tuner reads the level the designer last had.
    /// </summary>
    public static System.Func<LevelSelectDesignerData> CurrentLevel;

    /// <summary>
    /// The painted ground under the tiles has moved (a stroke finished, Load, Generate, Apply Live
    /// switched): the Level Designer stands the spikes and structures back on it.
    /// </summary>
    public static event System.Action GroundMoved;

    /// <summary>True while a stroke is being painted in the Scene view.</summary>
    public static bool IsPainting { get; private set; }

    // ─────────────────────────────────────────────────────────────
    // STATE
    // ─────────────────────────────────────────────────────────────

    private const string PrefPreset  = "LandscapeMapsTuner_PresetGUID";
    private const string DesignerKey = "LSD_DataPath";   // the Level Designer's K_DataPath

    [SerializeField] private LandscapeMapsPreset activePreset;
    // The preset the working copy came from; Save is held until it matches activePreset.
    [SerializeField] private LandscapeMapsPreset loadedPreset;
    [SerializeField] private bool                applyLive = true;
    [SerializeField] private LandscapeMaps       working   = new LandscapeMaps();
    // Set once the working copy has reached the scene (a Load or an edit), so a copy that was never
    // loaded is never pushed over the scene's painted ground.
    [SerializeField] private bool                touched;
    [SerializeField] private TunerGenerateLock   generateLock = new TunerGenerateLock();
    [SerializeField] private int                 tab;   // 0 Height, 1 Noise, 2 Texture

    private readonly TunerUnsavedReminder _saveReminder = new TunerUnsavedReminder(nameof(LandscapeMapsTuner));
    private Vector2 _scroll;

    // What was last pushed, and the active preset's maps as they are on disk — hashed once each.
    private ulong               _pushedHash;
    private LandscapeMapsPreset _savedHashFor;
    private ulong               _savedHash;

    // The scene's landscape, found again when it goes (a scene closed) — at most once a second.
    private LandscapeTool _tool;
    private double        _nextFind;
    private double        _nextAreaCheck;
    private readonly List<LandscapeTileMesh> _tiles = new List<LandscapeTileMesh>();

    private static readonly string[] TabLabels = { "Height", "Noise", "Texture" };

    // ─────────────────────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────────────────────

    private void OnEnable()
    {
        titleContent = new GUIContent(Title);
        generateLock.ForWindow(nameof(LandscapeMapsTuner));

        if (activePreset == null && EditorPrefs.HasKey(PrefPreset))
        {
            string path = AssetDatabase.GUIDToAssetPath(EditorPrefs.GetString(PrefPreset));
            if (!string.IsNullOrEmpty(path))
                activePreset = AssetDatabase.LoadAssetAtPath<LandscapeMapsPreset>(path);
        }

        EditorApplication.update += Drive;
        EditorApplication.update += RemindToSave;
        Undo.undoRedoPerformed   += OnUndoRedo;
        RenderPipelineManager.beginCameraRendering += DrawSceneOverlay;
        TunerSceneHelpers.Show(this, OnSceneGUI);
        KeepInFront.Track(this);   // stays above the floating Unity window you click

        // A recompile hands the window back with the scene already wearing its copy — only a copy
        // that differs reaches the tiles, so nothing re-bakes for nothing.
        TakeOver();
    }

    private void OnDisable()
    {
        EditorApplication.update -= Drive;
        EditorApplication.update -= RemindToSave;
        Undo.undoRedoPerformed   -= OnUndoRedo;
        RenderPipelineManager.beginCameraRendering -= DrawSceneOverlay;
        TunerSceneHelpers.Hide(this);
        KeepInFront.Untrack(this);

        IsPainting = false;
        DestroyOverlay();
    }

    // Closing (not a recompile): the scene goes back to the level's saved maps. Not in play — the
    // scene there is a copy that is thrown away.
    private void OnDestroy()
    {
        if (applyLive && !EditorApplication.isPlayingOrWillChangePlaymode) generateLock.Bypass(HandBack);
    }

    /// <summary>The Apply Live switch.</summary>
    public bool ApplyLive
    {
        get => applyLive;
        set
        {
            if (value == applyLive) return;
            applyLive = value;
            generateLock.Bypass(applyLive ? TakeOver : HandBack);
            generateLock.Clear();
            Repaint();
        }
    }

    /// <summary>True while the working copy may drive the scene: it came from the row's preset, or there is none and it was painted.</summary>
    private bool CanDrive => touched && CanEdit;

    /// <summary>Painting is open while the working copy came from the row's preset, or there is none yet.</summary>
    private bool CanEdit => activePreset == null || TunerLoadedPreset.IsLoaded(activePreset, loadedPreset);

    private void TakeOver()
    {
        if (!applyLive || !CanDrive || EditorApplication.isPlayingOrWillChangePlaymode) { SceneView.RepaintAll(); return; }
        generateLock.Bypass(() => PushIfDifferent(settle: true));
    }

    /// <summary>
    /// The scene gets the saved maps of the preset the level wears (or, with none named, this
    /// tuner's Active Preset). With neither, the scene keeps what it has.
    /// </summary>
    private void HandBack()
    {
        var preset = HandBackPreset;
        var tool   = FindTool();
        if (preset == null || tool == null) { SceneView.RepaintAll(); return; }

        if (LandscapeMapsHash(preset.maps) != LandscapeMapsHash(tool.maps) || tool.mapArea != TileArea(tool))
        {
            tool.SetMaps(preset.maps, TileArea(tool));
            MarkSceneDirty(tool);
            RaiseGroundMoved();
        }
        SceneView.RepaintAll();
    }

    private LandscapeMapsPreset HandBackPreset
    {
        get
        {
            var level = Level;
            return level != null && level.landscapeMapsPreset != null ? level.landscapeMapsPreset : activePreset;
        }
    }

    /// <summary>The Level Designer's open level, or the one it last had.</summary>
    private static LevelSelectDesignerData Level
    {
        get
        {
            var open = CurrentLevel?.Invoke();
            if (open != null) return open;
            string path = EditorPrefs.GetString(DesignerKey, "");
            return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<LevelSelectDesignerData>(path);
        }
    }

    // ─────────────────────────────────────────────────────────────
    // THE SCENE
    // ─────────────────────────────────────────────────────────────

    private LandscapeTool FindTool()
    {
        if (_tool != null) return _tool;
        double now = EditorApplication.timeSinceStartup;
        if (now < _nextFind) return null;
        _nextFind = now + 1.0;
        _tool = Object.FindAnyObjectByType<LandscapeTool>();
        return _tool;
    }

    /// <summary>The tiles under the landscape, refreshed into a reused list.</summary>
    private List<LandscapeTileMesh> Tiles(LandscapeTool tool)
    {
        _tiles.Clear();
        if (tool != null) tool.GetComponentsInChildren(_tiles);
        return _tiles;
    }

    /// <summary>
    /// The world area the tiles cover — x/y the min world X/Z, width/height their extent. Read off
    /// the tiles themselves, so it holds with the designer closed; the tool's own mapArea with none.
    /// </summary>
    private Rect TileArea(LandscapeTool tool)
    {
        if (tool == null) return default;
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var tile in Tiles(tool))
        {
            var t = tile.transform;
            Vector3 a = t.TransformPoint(Vector3.zero);
            Vector3 b = t.TransformPoint(new Vector3(tile.width, 0f, tile.depth));
            minX = Mathf.Min(minX, a.x, b.x); maxX = Mathf.Max(maxX, a.x, b.x);
            minZ = Mathf.Min(minZ, a.z, b.z); maxZ = Mathf.Max(maxZ, a.z, b.z);
        }
        return minX < maxX && minZ < maxZ ? Rect.MinMaxRect(minX, minZ, maxX, maxZ) : tool.mapArea;
    }

    /// <summary>
    /// Hands the working copy to the scene's LandscapeTool, which re-bakes the tiles it reaches.
    /// <paramref name="settle"/> also re-stands the spikes and structures on the new ground — left
    /// until a stroke ends while painting. With Apply Live off only the overlay follows.
    /// </summary>
    private void Push(bool settle)
    {
        using var timingDbg = LandscapeMapsTimingDbg.Time(LandscapeMapsTimingDbg.Push);   // TEMPORARY
        touched        = true;
        _overlayDirty  = true;
        _pushedHash    = LandscapeMapsHash(working);
        _saveReminder.Edited();   // the reminder only starts once the maps have moved since Unity opened
        SceneView.RepaintAll();
        Repaint();

        if (!applyLive) return;
        var tool = FindTool();
        if (tool == null) return;
        var area = TileArea(tool);

        // The Lock holds the ground (Height and Noise) back for Generate; the Texture map is shading
        // only, so it still reaches the scene, over the ground the scene already has.
        if (LandscapeMapGroundHash(working) != LandscapeMapGroundHash(tool.maps) && generateLock.Hold())
        {
            var shown = new LandscapeMaps();
            shown.CopyFrom(tool.maps);
            shown.CopyPaintFrom(working);
            tool.SetMaps(shown, area);
            MarkSceneDirty(tool);
            return;
        }

        tool.SetMaps(working, area);
        MarkSceneDirty(tool);
        generateLock.Clear();
        if (settle) RaiseGroundMoved();
    }

    /// <summary>Push, unless the scene already wears exactly the working copy.</summary>
    private void PushIfDifferent(bool settle)
    {
        var tool = FindTool();
        if (tool != null && LandscapeMapsHash(working) == LandscapeMapsHash(tool.maps) && tool.mapArea == TileArea(tool))
        {
            touched     = true;
            _pushedHash = LandscapeMapsHash(working);
            _overlayDirty = true;
            SceneView.RepaintAll();
            return;
        }
        Push(settle);
    }

    private static void MarkSceneDirty(LandscapeTool tool)
    {
        if (tool.gameObject.scene.IsValid()) EditorSceneManager.MarkSceneDirty(tool.gameObject.scene);
    }

    private static void RaiseGroundMoved()
    {
        try { GroundMoved?.Invoke(); }
        catch (System.Exception e) { Debug.LogException(e); }
    }

    private void Drive()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _nextAreaCheck) return;
        _nextAreaCheck = now + 0.25;
        KeepAreaInStep();
    }

    /// <summary>
    /// Keeps what is painted where it is in the world as the tiles' size, count or offset change: a
    /// grid without its own area is pinned to the tile area as it is now, and a grid grows (black
    /// cells at its edges) wherever the tiles reach past it. Tiles that shrink leave the painting as
    /// it was, ready for when they grow back.
    /// </summary>
    private void KeepAreaInStep()
    {
        if (!touched || IsPainting) return;
        var tool = FindTool();
        if (tool == null) return;
        var tiles = TileArea(tool);
        if (tiles.width <= 0f || tiles.height <= 0f) return;

        working.UpgradeTexture();   // a working copy carried over from before the colours had amounts
        bool moved = PlaceMapGrid(working.height, tiles);
        moved     |= PlaceMapGrid(working.noise,  tiles);
        foreach (var g in working.PaintGrids) moved |= PlaceMapGrid(g, tiles);
        if (moved && CanDrive) Push(false);   // also lays them over the new tile area
    }

    private static bool PlaceMapGrid(LandscapeMapGrid grid, Rect tiles)
    {
        if (grid.IsEmpty) return false;
        bool moved = false;
        if (!grid.HasArea) { grid.area = tiles; moved = true; }
        return grid.GrowToCover(tiles) | moved;
    }

    /// <summary>An undo or redo of the working copy reaches the scene too.</summary>
    private void OnUndoRedo()
    {
        _savedHashFor = null;   // the undo may have been a preset Save
        _overlayDirty = true;
        if (!touched || !CanEdit) return;
        if (LandscapeMapsHash(working) == _pushedHash) return;
        Push(true);
    }

    // ─────────────────────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────────────────────

    private void OnGUI()
    {
        LandscapePaintBrush.SizeKeys(LandscapePaintBrush.For(tab), this);   // [ ] brush size, with this window in focus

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
            // Shared with a Lake Island Preset's Paint. A view switch, not an edit to the maps.
            bool wasChanged = GUI.changed;
            LandscapePaintBrush.ShowMap = GUILayout.Toggle(LandscapePaintBrush.ShowMap,
                new GUIContent("Show Map", LandscapePaintBrush.ShowMapTip + " Shared with the island painter."),
                EditorStyles.toolbarButton, GUILayout.Width(72));
            GUI.changed = wasChanged;
            GUILayout.FlexibleSpace();
            generateLock.DrawToolbar(applyLive, () => Push(true));
            ApplyLive = GUILayout.Toggle(applyLive, "Apply Live", EditorStyles.toolbarButton, GUILayout.Width(80));
        }

        DrawPresetRow();

        EditorGUILayout.Space(6);
        int picked = GUILayout.Toolbar(tab, TabLabels);
        if (picked != tab)
        {
            tab           = picked;
            _overlayDirty = true;
            _picking      = false;
            SceneView.RepaintAll();
        }
        EditorGUILayout.Space(4);

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        DrawMapPanel();

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField(SceneHint, EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.EndScrollView();
    }

    private string SceneHint
    {
        get
        {
            if (FindTool() == null) return "No landscape in the open scene — nothing to paint on.";
            if (!CanEdit)           return "Load the Active Preset to paint.";
            string live = applyLive ? "" : " Apply Live is off: the tiles show the level's saved maps, the overlay shows this tuner's.";
            return "Paint in the Scene view: click and drag on the landscape tiles. Alt-drag still turns the " +
                   "camera. The open tab's map is laid over the tiles while this window is in front (Show Map)." + live;
        }
    }

    private void DrawPresetRow()
    {
        var tint = TunerLoadedPreset.TintRow(activePreset, loadedPreset);
        using (new EditorGUILayout.HorizontalScope())
        {
            var picked = LevelSelectRiverPresetLibrary.DrawPicker(
                new GUIContent("Active Preset",
                               "The landscape maps presets kept in " + LevelSelectRiverPresetLibrary.LandscapeMapsFolder +
                               ". The level wears whichever the Level Designer holds in ScenePresets › Landscape Maps Preset."),
                activePreset, LevelSelectRiverPresetLibrary.LandscapeMapsFolder);

            var chosen = (LandscapeMapsPreset)EditorGUILayout.ObjectField(
                picked, typeof(LandscapeMapsPreset), false, GUILayout.Width(150f));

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
            EditorGUILayout.HelpBox(
                "Assign a preset to enable Load and Save, or paint first and Save as New. The level " +
                "wears whichever landscape maps preset the Level Designer holds, not this one.",
                MessageType.Info);
    }

    private void RememberPreset()
    {
        if (activePreset == null) { EditorPrefs.DeleteKey(PrefPreset); return; }
        EditorPrefs.SetString(PrefPreset, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(activePreset)));
    }

    // ─────────────────────────────────────────────────────────────
    // LOAD / SAVE
    // ─────────────────────────────────────────────────────────────

    // The level picked in the Level Designer: its landscape maps preset.
    public Object PresetFor(LevelSelectDesignerData level) => level != null ? level.landscapeMapsPreset : null;
    public Object LoadedPreset => loadedPreset;

    // Unity just opened (or the level changed): throw away the painting the window carried over and
    // load it fresh — the level's preset when it names one, otherwise the one in the row.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        var fromDesigner = designer != null ? designer.landscapeMapsPreset : null;
        activePreset = TunerFreshLoad.Pick(fromDesigner, activePreset);
        TunerFreshLoad.Logged(nameof(LandscapeMapsTuner), activePreset, fromDesigner != null);
        if (activePreset == null) return;

        RememberPreset();
        LoadFromPreset();
    }

    private void LoadFromPreset()
    {
        if (activePreset == null) return;

        Undo.RecordObject(this, "Load Landscape Maps");
        working.CopyFrom(activePreset.maps);
        loadedPreset  = activePreset;
        _savedHashFor = null;
        _overlayDirty = true;
        _picking      = false;
        generateLock.Bypass(() => PushIfDifferent(settle: true));
        generateLock.Clear();
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (!TunerLoadedPreset.IsLoaded(activePreset, loadedPreset)) return;

        bool saved = TunerSave.Save(nameof(LandscapeMapsTuner), "Save Landscape Maps",
            $"Overwrite the landscape maps on '{activePreset.name}' with the current tuner values?",
            activePreset, p => p.maps.CopyFrom(working),
            reminder != null ? TunerSave.Route.Reminder
                : ask ? TunerSave.Route.SaveButton : TunerSave.Route.ClosePrompt,
            reminder, ask);
        if (!saved) return;

        _savedHashFor = null;
        // Saved is what the level wears now: painted ground held by the Lock goes down with it.
        if (generateLock.Waiting && applyLive) generateLock.Bypass(() => Push(true));
        generateLock.Clear();
    }

    // Ten minutes of painting the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave() => _saveReminder.Tick(this, activePreset,
        () => TunerLoadedPreset.IsLoaded(activePreset, loadedPreset) && touched && !SameAsSaved
            ? TunerSaveChanges.List(activePreset, p => p.maps.CopyFrom(working))
            : null,
        (unsaved, message) => (hasUnsavedChanges, saveChangesMessage) = (unsaved, message),
        reminder => SaveToPreset(reminder));

    // Save on the "unsaved changes" prompt when closing — that prompt has listed them already.
    public override void SaveChanges()
    {
        SaveToPreset(ask: false);
        base.SaveChanges();
    }

    /// <summary>The working copy hashes the same as the active preset's maps on disk — nothing to save.</summary>
    private bool SameAsSaved
    {
        get
        {
            if (activePreset == null) return true;
            if (_pushedHash == 0) _pushedHash = LandscapeMapsHash(working);   // after a recompile
            if (_savedHashFor != activePreset)
            {
                _savedHash    = LandscapeMapsHash(activePreset.maps);
                _savedHashFor = activePreset;
            }
            return _pushedHash == _savedHash;
        }
    }

    private void SaveAsNewPreset()
    {
        string path = EditorUtility.SaveFilePanelInProject(
            "Save Landscape Maps Preset", "NewLandscapeMapsPreset", "asset",
            "Choose save location", LevelSelectRiverPresetLibrary.EnsureFolder(LevelSelectRiverPresetLibrary.LandscapeMapsFolder));
        if (string.IsNullOrEmpty(path)) return;

        var preset = CreateInstance<LandscapeMapsPreset>();
        preset.maps.CopyFrom(working);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();

        activePreset  = preset;
        loadedPreset  = preset;
        _savedHashFor = null;
        RememberPreset();

        TunerSave.RecordNew(preset, nameof(LandscapeMapsTuner));
        Debug.Log($"[LandscapeMapsTuner] Saved new preset at {path}");
    }

    // ─────────────────────────────────────────────────────────────
    // HASHES
    // ─────────────────────────────────────────────────────────────

    /// <summary>What of the maps shapes the ground: the Height and Noise maps and their metres.</summary>
    private static ulong LandscapeMapGroundHash(LandscapeMaps maps)
    {
        if (maps == null) maps = new LandscapeMaps();
        ulong h = 14695981039346656037ul;
        void Add(float v) { unchecked { h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(v)) * 1099511628211ul; } }
        void Grid(LandscapeMapGrid g)
        {
            if (g == null || g.IsEmpty) { Add(-1f); return; }
            Add(g.cellsX); Add(g.cellsZ);
            Add(g.area.x); Add(g.area.y); Add(g.area.width); Add(g.area.height);
            foreach (float c in g.cells) Add(c);
        }
        Add(maps.low); Add(maps.high); Add(maps.noiseHeight);
        Grid(maps.height);
        Add(-7f);
        Grid(maps.noise);
        return h;
    }

    private static ulong LandscapeMapsHash(LandscapeMaps maps)
    {
        if (maps == null) maps = new LandscapeMaps();
        // A preset still holding a one-colour-per-cell Texture map hashes as the amounts it loads as,
        // so loading it alone never reads as unsaved.
        if (maps.NeedsTextureUpgrade) { var upgraded = new LandscapeMaps(); upgraded.CopyFrom(maps); maps = upgraded; }

        ulong h = 14695981039346656037ul;
        void Add(float v) { unchecked { h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(v)) * 1099511628211ul; } }
        void Grid(LandscapeMapGrid g)
        {
            Add(g.cellsX); Add(g.cellsZ);
            Add(g.area.x); Add(g.area.y); Add(g.area.width); Add(g.area.height);
            if (g.cells != null) foreach (float c in g.cells) Add(c);
        }
        Add(maps.low); Add(maps.high); Add(maps.noiseHeight);
        Grid(maps.height);
        Add(-7f);
        Grid(maps.noise);
        Add(-9f);
        foreach (var g in maps.PaintGrids) { if (g != null) Grid(g); Add(-11f); }
        return h;
    }
}
