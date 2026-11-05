using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Where a Level Select Designer preset is edited — an installation outpost, a lollipop tower, a
/// turret or a soul juice tank. The designer's preset rows only pick a preset (Edit / New open
/// this); every one of its settings lives here.
///
/// The window edits its own copy of the preset, as the tuners do: the asset is untouched until
/// Save (Save as New writes the copy to a new preset instead). While Apply Live is on, every
/// placed thing using the preset shows the copy — each edit is handed to the open designer
/// through <see cref="PresetEdited"/>, which puts the settings on them and rebuilds them after
/// the usual tower pause. Apply Live off, Load or closing the window hands them back the saved
/// preset. One window per preset, so an outpost preset and the tower preset it carries can be
/// open side by side.
/// </summary>
public class LevelSelectPresetEditorWindow : EditorWindow
{
    /// <summary>Raised with the preset whose settings the placed ones should take.</summary>
    public static event System.Action<ScriptableObject> PresetEdited;

    [SerializeField] private ScriptableObject _preset;
    [SerializeField] private ScriptableObject _working;     // the copy edited here, until Save
    [SerializeField] private bool             _applyLive = true;
    [SerializeField] private bool             _showingWorking;   // the placed ones wear the copy, not the preset
    private Vector2 _scroll;
    private TunerUnsavedReminder _saveReminder;

    // The Waterfall Preview (Soul Juice Tank presets): every tank in the open scene built from
    // this preset pours its tap with the copy's Tap Waterfall and Tap Splash, out of play. Never
    // saved — the flows go back as generated and the splashes (DontSave) go when it stops.
    private bool _previewWaterfall;
    private readonly List<SoulJuiceTankBowl> _previewBowls    = new List<SoulJuiceTankBowl>();
    private readonly SoulJuiceTapSplashes    _previewSplashes = new SoulJuiceTapSplashes();
    private GameObject _previewSplashPrefab;
    private double     _previewLastTime;

    // In play (Soul Juice Tank presets, Apply Live on): every tank built from this preset pours
    // with the copy's Tap Waterfall, Tap Splash and Pool Fill — a rebuild can't reach them mid-game.
    // Never saved; the play scene goes when play stops.
    private readonly List<SoulJuiceTankBowl> _playBowls = new List<SoulJuiceTankBowl>();
    private double _playBowlsFoundAt = -1;

    /// <summary>Opens the window editing <paramref name="preset"/>, or brings forward the one already on it.</summary>
    public static void Open(ScriptableObject preset)
    {
        if (preset == null) return;

        var window = Resources.FindObjectsOfTypeAll<LevelSelectPresetEditorWindow>()
                              .FirstOrDefault(w => w._preset == preset);
        if (window == null)
        {
            window = CreateInstance<LevelSelectPresetEditorWindow>();
            window._preset = preset;
            window.minSize = new Vector2(300f, 260f);
            window.EnsureWorking();
        }
        window.titleContent = new GUIContent(preset.name);
        window.Show();
        window.Focus();
    }

    private void OnEnable()
    {
        Undo.undoRedoPerformed  += Repaint;
        SceneView.duringSceneGui += OnSceneGUI;
        EditorApplication.update += RemindToSave;
        EditorApplication.update += TickWaterfallPreview;
        EditorApplication.update += TickPlayTap;
        EditorSceneManager.sceneSaving += StopPreviewOnSave;
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed  -= Repaint;
        SceneView.duringSceneGui -= OnSceneGUI;
        EditorApplication.update -= RemindToSave;
        EditorApplication.update -= TickWaterfallPreview;
        EditorApplication.update -= TickPlayTap;
        EditorSceneManager.sceneSaving -= StopPreviewOnSave;
        StopWaterfallPreview();
        HandBackPlayTap();
    }

    // Closed: the placed ones go back to the preset as saved, and the copy goes.
    private void OnDestroy()
    {
        HandBackSaved();
        if (_working != null) DestroyImmediate(_working);
    }

    private void OnSceneGUI(SceneView view)
    {
        if (_preset == null || !EnsureWorking()) return;
        if (_working is BlobStructurePreset blob) DrawBlobHoleHandles(blob);
        if (_working is LollipopTowerPreset lollipop) DrawLollipopHoleHandles(lollipop);
    }

    private void OnGUI()
    {
        // An edit, Load or Save brings the "unsaved changes?" check forward, so closing straight
        // after asks right. In a finally, so a button that ends in ExitGUI still counts.
        EditorGUI.BeginChangeCheck();
        try     { DrawTuner(); }
        finally { if (EditorGUI.EndChangeCheck()) _saveReminder?.Edited(); }
    }

    private void DrawTuner()
    {
        if (_preset == null || !EnsureWorking())
        {
            EditorGUILayout.HelpBox("The preset this window was editing is gone.", MessageType.Info);
            return;
        }
        titleContent = new GUIContent(_preset.name);

        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.FlexibleSpace();
            bool live = GUILayout.Toggle(_applyLive, "Apply Live", EditorStyles.toolbarButton, GUILayout.Width(80));
            if (live != _applyLive)
            {
                _applyLive = live;
                if (live) ShowWorking(); else HandBackSaved();
            }
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField($"{KindName(_preset)} Preset", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField(_preset, typeof(ScriptableObject), false);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(new GUIContent("Load", "Throw away the edits here and take the preset as saved."),
                                 EditorStyles.miniButtonLeft))
                LoadFromPreset();
            if (GUILayout.Button(new GUIContent("Save", "Write the edits here into the preset."),
                                 EditorStyles.miniButtonMid))
            {
                SaveToPreset();
                GUIUtility.ExitGUI();
            }
            if (GUILayout.Button(new GUIContent("Save as New", "Write the edits here into a new preset, and edit " +
                                                               "that one here. The preset as saved is left as it was."),
                                 EditorStyles.miniButtonRight))
            {
                SaveAsNewPreset();
                GUIUtility.ExitGUI();
            }
        }

        if (!Resources.FindObjectsOfTypeAll<LevelSelectDesignerWindow>().Any())
            EditorGUILayout.HelpBox("The Level Select Designer isn't open — Save still writes the preset, but " +
                                    "the placed ones using it only change while the designer is open.",
                                    MessageType.Info);

        EditorGUILayout.Space(4);
        _scroll = EditorGUILayout.BeginScrollView(_scroll);

        switch (_working)
        {
            case InstallationOutpostPreset p: DrawOutpost(p);   break;
            case LollipopTowerPreset p:       DrawLollipop(p);  break;
            case TurretTowerPreset p:         DrawTurret(p);    break;
            case SoulJuiceTankPreset p:      DrawSoulJuiceTank(p); break;
            case SoulFishBowlPreset p:       DrawSoulFishBowl(p); break;
            case NomKabarTreePreset p:        DrawNomKabarTree(p); break;
            case BlobStructurePreset p:       DrawBlobStructure(p); break;
            case WallPreset p:                DrawWall(p);      break;
            case BridgePreset p:              DrawBridge(p);    break;
            case ArchwayPreset p:             DrawArchway(p);   break;
        }

        EditorGUILayout.EndScrollView();
    }

    private static string KindName(ScriptableObject preset) => preset switch
    {
        InstallationOutpostPreset => "Installation Outpost",
        LollipopTowerPreset       => "Lollipop Tower",
        TurretTowerPreset         => "Turret Tower",
        SoulJuiceTankPreset      => "Soul Juice Tank",
        SoulFishBowlPreset       => "Soul Fish Bowl",
        NomKabarTreePreset        => "NomKabar Tree",
        BlobStructurePreset       => "Blob Structure",
        WallPreset                => "Wall",
        BridgePreset              => "Bridge",
        ArchwayPreset             => "Archway",
        _                         => preset.GetType().Name,
    };

    // Writes an edit into the copy edited here, and shows it on the placed ones while Apply Live is on.
    private void Commit(string undoName, System.Action write)
    {
        Undo.RecordObject(_working, undoName);
        write();
        if (_applyLive) ShowWorking();
    }

    // ─────────────────────────────────────────────
    // THE COPY, LOAD AND SAVE
    // ─────────────────────────────────────────────

    // The copy edited here — made from the preset as saved when there isn't one. False when it can't be.
    private bool EnsureWorking()
    {
        if (_preset == null) return false;
        if (_working != null && _working.GetType() == _preset.GetType()) return true;

        _working           = Instantiate(_preset);
        _working.name      = _preset.name;
        _working.hideFlags = HideFlags.HideAndDontSave;
        // A copy lost to a reload: what the placed ones show is no longer here, so they go back.
        HandBackSaved();
        return true;
    }

    // Copies every setting, leaving the target's own name and flags — a preset asset must never
    // take the copy's don't-save flag.
    private static void CopyValues(ScriptableObject from, ScriptableObject to)
    {
        var    flags = to.hideFlags;
        string name  = to.name;
        EditorUtility.CopySerialized(from, to);
        to.hideFlags = flags;
        to.name      = name;
    }

    /// <summary>
    /// The placed ones take the copy's settings. The designer reads them off the preset itself, so
    /// the copy is put on it just for the hand-over and the saved settings put straight back —
    /// nothing is written to disk.
    /// </summary>
    private void ShowWorking()
    {
        if (TankInPlay()) return;

        var saved = Instantiate(_preset);
        saved.hideFlags = HideFlags.HideAndDontSave;
        CopyValues(_working, _preset);
        try
        {
            PresetEdited?.Invoke(_preset);
        }
        finally
        {
            CopyValues(saved, _preset);
            DestroyImmediate(saved);
        }
        _showingWorking = true;
    }

    // The placed ones go back to the preset as saved.
    private void HandBackSaved()
    {
        if (!_showingWorking || _preset == null || TankInPlay()) return;
        _showingWorking = false;
        PresetEdited?.Invoke(_preset);
    }

    // A soul juice tank in play is never rebuilt from here: the new tank would start unpoured,
    // and the game would keep driving the one it replaced. Its tap goes over live instead
    // (TickPlayTap), and its other settings wait for a rebuild out of play.
    private bool TankInPlay()
    {
        if (!EditorApplication.isPlaying || _preset is not SoulJuiceTankPreset) return false;
        Debug.Log($"[PresetEditor DEBUG] '{_preset.name}' edited in play — tank not rebuilt, tap handed over live.");
        return true;
    }

    private void LoadFromPreset()
    {
        Undo.RecordObject(_working, "Load Preset");
        CopyValues(_preset, _working);
        HandBackSaved();
        GUI.FocusControl(null);
        Repaint();
    }

    private void SaveToPreset(string reminder = null, bool ask = true)
    {
        if (ask && !EditorUtility.DisplayDialog(
                $"Save {KindName(_preset)} Preset",
                reminder +
                $"Overwrite '{_preset.name}' with the values in this window? Every placed one using it " +
                "takes them.\n\n" +
                TunerSaveChanges.Describe(_preset, p => CopyValues(_working, p)),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(_preset, $"Save {KindName(_preset)} Preset");
        CopyValues(_working, _preset);
        EditorUtility.SetDirty(_preset);
        AssetDatabase.SaveAssetIfDirty(_preset);
        PassTowerToOutpostPresets(_preset);

        _showingWorking = false;
        PresetEdited?.Invoke(_preset);

        Debug.Log($"[LevelSelectPresetEditorWindow] Saved to {_preset.name}");
    }

    // Ten minutes of edits the preset hasn't got, and Save asks for itself; closing asks too.
    private void RemindToSave()
    {
        if (_preset == null || _working == null) return;
        _saveReminder ??= new TunerUnsavedReminder(
            nameof(LevelSelectPresetEditorWindow) + "_" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_preset)));
        _saveReminder.Tick(this, _preset, () => TunerSaveChanges.List(_preset, p => CopyValues(_working, p)),
                           (unsaved, message) => (hasUnsavedChanges, saveChangesMessage) = (unsaved, message),
                           reminder => SaveToPreset(reminder));
    }

    // Save on the "unsaved changes" prompt when closing — that prompt has listed them already.
    public override void SaveChanges()
    {
        if (_preset != null && _working != null) SaveToPreset(ask: false);
        base.SaveChanges();
    }

    private void SaveAsNewPreset()
    {
        string folder = System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(_preset))?.Replace('\\', '/');
        string path = EditorUtility.SaveFilePanelInProject(
            $"Save {KindName(_preset)} Preset", "New" + KindName(_preset).Replace(" ", "") + "Preset", "asset",
            "Choose save location", folder);
        if (string.IsNullOrEmpty(path)) return;

        var made = Instantiate(_working);
        made.hideFlags = HideFlags.None;
        AssetDatabase.CreateAsset(made, path);
        AssetDatabase.SaveAssets();

        // The edits now belong to the new preset: the old one's placed ones go back to it as saved.
        HandBackSaved();
        _preset         = made;
        _working.name   = made.name;
        _saveReminder   = null;
        titleContent    = new GUIContent(made.name);

        Debug.Log($"[LevelSelectPresetEditorWindow] Saved new preset at {path}");
    }

    // An outpost preset keeps its own copy of its tower preset's sizes, so a tower preset edit
    // is copied into every outpost preset that carries it — whether the designer is open or not.
    private static void PassTowerToOutpostPresets(ScriptableObject edited)
    {
        if (edited is not LollipopTowerPreset && edited is not TurretTowerPreset) return;

        foreach (string guid in AssetDatabase.FindAssets("t:" + nameof(InstallationOutpostPreset)))
        {
            var outpost = AssetDatabase.LoadAssetAtPath<InstallationOutpostPreset>(AssetDatabase.GUIDToAssetPath(guid));
            if (outpost == null) continue;

            if (edited is LollipopTowerPreset lollipop && outpost.towerPreset == lollipop)
            {
                Undo.RecordObject(outpost, "Edit Lollipop Tower Preset");
                outpost.tower = lollipop.Build();
            }
            else if (edited is TurretTowerPreset turret && outpost.turretPreset == turret)
            {
                Undo.RecordObject(outpost, "Edit Turret Tower Preset");
                outpost.turret = turret.Build();
            }
            else continue;

            EditorUtility.SetDirty(outpost);
            AssetDatabase.SaveAssetIfDirty(outpost);
        }
    }

    // The field helpers mark a tower edit for the designer's own change checks; nothing here
    // needs it, so it is taken back after each pass.
    private static void ClearDesignerTowerFlag() => LevelSelectDesignerWindow.s_towerFieldsEdited = false;

    // ─────────────────────────────────────────────
    // TOWERS
    // ─────────────────────────────────────────────

    private void DrawLollipop(LollipopTowerPreset p)
    {
        if (p.tower != null && p.tower.destruction)
            EditorGUILayout.LabelField(LevelSelectDesignerWindow.PlacedLollipopsUsing(_preset as LollipopTowerPreset).Count > 0
                                           ? "Drag a hole's handle over the orb in the Scene view to move it."
                                           : "Hole handles show in the Scene view on lollipops using this preset, " +
                                             "once they have been rebuilt — none are found.",
                                       EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var tower = LevelSelectDesignerWindow.DrawLollipopTowerFields(p.tower, onInnerPresetCreated: made =>
            Commit("New Lollipop Tower Preset", () =>
            {
                p.tower ??= new LollipopTower();
                p.tower.innerLollipopPreset = made;
            }), context: "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Lollipop Tower Preset", () => p.tower = tower);
    }

    private void DrawTurret(TurretTowerPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var turret = LevelSelectDesignerWindow.DrawTurretTowerFields(p.turret);
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Turret Tower Preset", () => p.turret = turret);
    }

    private void DrawSoulJuiceTank(SoulJuiceTankPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var tower = LevelSelectDesignerWindow.DrawSoulJuiceTankFields(p.tower);
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Soul Juice Tank Preset", () => p.tower = tower);

        DrawWaterfallPreview();
    }

    // ─────────────────────────────────────────────
    // WATERFALL PREVIEW
    // ─────────────────────────────────────────────

    private void DrawWaterfallPreview()
    {
        EditorGUILayout.Space(4);
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            var label = new GUIContent(
                _previewWaterfall ? "Stop Waterfall Preview" : "Preview Waterfall",
                "Every tank in the open scene built from this preset pours its tap down at Pour Speed, " +
                "then keeps pouring with its splash — out of play mode, with the Tap Waterfall and Tap " +
                "Splash in this window, saved or not. Press again to put them back. Nothing is saved; " +
                "saving the scene or pressing Play stops it.");
            if (GUILayout.Button(label, GUILayout.Height(22)))
            {
                if (_previewWaterfall) StopWaterfallPreview();
                else                   StartWaterfallPreview();
            }
        }

        if (!_previewWaterfall) return;

        if (_previewBowls.Count == 0)
            EditorGUILayout.HelpBox("No tank built from this preset has a tap in the open scene — rebuild " +
                                    "one in the Level Select Designer.", MessageType.Info);
        else if (_previewSplashPrefab == null)
            EditorGUILayout.HelpBox("No splash: set Tap Splash Prefab on the Travelling Soul Fish " +
                                    "Controller in the scene.", MessageType.Info);
    }

    private void StartWaterfallPreview()
    {
        StopWaterfallPreview();
        FindPreviewBowls();

        var controller = FindObjectOfType<TravellingSoulFishController>();
        _previewSplashPrefab = controller != null ? controller.TapSplashPrefab : null;
        _previewLastTime     = EditorApplication.timeSinceStartup;
        _previewWaterfall    = true;
    }

    // The tanks built from this preset, each put back unpoured so it pours from the spout.
    private void FindPreviewBowls()
    {
        _previewBowls.Clear();
        foreach (var bowl in FindObjectsOfType<SoulJuiceTankBowl>())
        {
            if (bowl == null || !bowl.HasFlow || bowl.preset == null || bowl.preset != _preset) continue;
            bowl.ResetFlow();
            _previewBowls.Add(bowl);
        }
    }

    // Pours each tap down at its Pour Speed, then keeps the splash going under it.
    private void TickWaterfallPreview()
    {
        if (!_previewWaterfall) return;

        // Put the taps back before play, so the game starts from the scene as generated.
        if (EditorApplication.isPlayingOrWillChangePlaymode || _working is not SoulJuiceTankPreset working)
        {
            StopWaterfallPreview();
            return;
        }

        // A rebuild that swapped a tank out loses it — find them again.
        if (_previewBowls.Any(b => b == null)) FindPreviewBowls();

        double now = EditorApplication.timeSinceStartup;
        float  dt  = Mathf.Min((float)(now - _previewLastTime), 0.1f);
        _previewLastTime = now;

        var tap = working.tower?.tap ?? new SoulJuiceTap();
        foreach (var bowl in _previewBowls)
        {
            bowl.PreviewTap(tap);
            bowl.ShapeFlow();
            bowl.Pour(Mathf.Max(tap.pourSpeed, 0.01f) * dt);
        }

        TravellingSoulFishController.PublishZoneFlows(_previewBowls);
        _previewSplashes.Update(_previewBowls, _previewSplashPrefab, dt, true);

        // Keeps the scene moving — the grain running down and the splash playing — with no input.
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    private void StopWaterfallPreview()
    {
        if (!_previewWaterfall) return;
        _previewWaterfall = false;

        foreach (var bowl in _previewBowls)
            if (bowl != null) bowl.ResetFlow();
        _previewBowls.Clear();
        _previewSplashes.Clear();
        _previewSplashPrefab = null;

        TravellingSoulFishController.PublishZoneFlows(_previewBowls);
        SceneView.RepaintAll();
        Repaint();
    }

    private void StopPreviewOnSave(UnityEngine.SceneManagement.Scene scene, string path) => StopWaterfallPreview();

    // ─────────────────────────────────────────────
    // LIVE TAP IN PLAY
    // ─────────────────────────────────────────────

    // Hands the copy's tap to the play scene's tanks every frame while Apply Live is on; their
    // own (as generated) back when it goes off.
    private void TickPlayTap()
    {
        if (!EditorApplication.isPlaying) { _playBowls.Clear(); _playBowlsFoundAt = -1; return; }

        var tap = _applyLive && _working is SoulJuiceTankPreset working ? working.tower?.tap : null;
        if (tap == null) { HandBackPlayTap(); return; }

        // Looked for again once a second while none are found, and whenever one has gone.
        double now = EditorApplication.timeSinceStartup;
        if (_playBowls.Any(b => b == null) || _playBowls.Count == 0 && now - _playBowlsFoundAt > 1.0)
        {
            _playBowls.Clear();
            foreach (var bowl in FindObjectsOfType<SoulJuiceTankBowl>())
                if (bowl != null && bowl.preset != null && bowl.preset == _preset) _playBowls.Add(bowl);
            _playBowlsFoundAt = now;
            if (_playBowls.Count > 0) // DEBUG
                Debug.Log($"[PresetEditor DEBUG] '{_preset.name}' tap handed live to {_playBowls.Count} tank(s): " +
                          string.Join(", ", _playBowls.Select(b => b.poolNodeId)));
        }

        foreach (var bowl in _playBowls) bowl.PreviewTap(tap);

        // DEBUG: each time the tap changes, how its waterfall stands.
        string json = JsonUtility.ToJson(tap);
        if (json != _debugLastTap)
        {
            _debugLastTap = json;
            foreach (var bowl in _playBowls)
            {
                var    f    = bowl.flow;
                var    mf   = f != null ? f.GetComponent<MeshFilter>() : null;
                string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "none";
                string flow = f == null ? "none"
                    : $"active {f.gameObject.activeInHierarchy}, scale {f.localScale:F4}, mesh {mesh}";
                Debug.Log($"[PresetEditor DEBUG] waterfall '{bowl.poolNodeId}' frame {Time.frameCount}: flow " +
                          $"{flow}, poured " +
                          $"{bowl.WorldPoured:F4} (all {bowl.Poured}), flowLength {bowl.flowLength:F4}, radius " +
                          $"{bowl.WorldFlowRadius:F4}→{bowl.WorldFlowTipRadius:F4}, zone flows " +
                          $"{Shader.GetGlobalFloat("_TravelSoulZoneFlowCount")}, zone strength " +
                          $"{Shader.GetGlobalFloat("_TravelSoulZoneStrength")}, tap {json}");
            }
        }
    }

    private string _debugLastTap; // DEBUG

    private void HandBackPlayTap()
    {
        foreach (var bowl in _playBowls)
            if (bowl != null) bowl.PreviewTap(null);
        _playBowls.Clear();
        _playBowlsFoundAt = -1;
    }

    private void DrawSoulFishBowl(SoulFishBowlPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var tower = LevelSelectDesignerWindow.DrawSoulFishBowlFields(p.tower);
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Soul Fish Bowl Preset", () => p.tower = tower);
    }

    private void DrawNomKabarTree(NomKabarTreePreset p)
    {
        if (p.name == "Default NomKabarTree")
            EditorGUILayout.LabelField("Every new NomKabarTree starts as this, and a tree's extra arms come from it " +
                                       "when its Arm Count is raised. Trees already placed keep their own settings.",
                                       EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var tree = LevelSelectDesignerWindow.DrawNomKabarTreeFields(p.tree, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit NomKabar Tree Preset", () => p.tree = tree);
    }

    private void DrawBlobStructure(BlobStructurePreset p)
    {
        if (p.name == "Default BlobStructure")
            EditorGUILayout.LabelField("Every new BlobStructure starts as this. Blobs already placed keep their own " +
                                       "settings.", EditorStyles.wordWrappedMiniLabel);

        if (p.blob?.holes?.Count > 0 || p.blob?.sphericalBlobs?.Count > 0)
            EditorGUILayout.LabelField(LevelSelectDesignerWindow.PlacedBlobStructuresUsing(_preset as BlobStructurePreset).Count > 0
                                           ? "Drag a hole's or spherical blob's handle in the Scene view to move it."
                                           : "Hole and spherical blob handles show in the Scene view on blobs using " +
                                             "this preset — none are placed.",
                                       EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var blob = LevelSelectDesignerWindow.DrawBlobStructureFields(p.blob, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Blob Structure Preset", () => p.blob = blob);
    }

    /// <summary>
    /// A handle on each hole of every placed lollipop using this preset, dragged over its orb to
    /// move it — the preset's, so every lollipop using it follows. Each hole's edge is drawn on the
    /// orb round it, numbered as in the list.
    /// </summary>
    private void DrawLollipopHoleHandles(LollipopTowerPreset p)
    {
        var tower = p.tower;
        if (tower == null || !tower.destruction) return;
        var holes = tower.Holes;
        if (holes.Count == 0) return;

        foreach (var (frame, basePos, scale) in LevelSelectDesignerWindow.PlacedLollipopsUsing(_preset as LollipopTowerPreset))
        {
            if (frame == null) continue;
            var     placed = tower.Scaled(scale);
            Vector3 centre = basePos + Vector3.up * placed.OrbCentreY;
            float   R      = Mathf.Max(0.001f, placed.orbRadius);

            using (new Handles.DrawingScope(Color.white, frame.localToWorldMatrix))
            {
                for (int i = 0; i < holes.Count; i++)
                {
                    var hole = holes[i];
                    if (hole == null) continue;

                    DrawOrbHoleEdge(centre, R, hole);
                    Vector3 at = centre + hole.Middle * R;
                    Handles.Label(at, $"  Hole {i + 1}", EditorStyles.whiteMiniLabel);

                    EditorGUI.BeginChangeCheck();
                    float   size = HandleUtility.GetHandleSize(at) * 0.09f;
                    Vector3 to   = Handles.FreeMoveHandle(at, size, Vector3.zero, Handles.SphereHandleCap);
                    if (!EditorGUI.EndChangeCheck()) continue;

                    // Where the mouse is over the orb, or — off its edge — straight out from its centre.
                    Vector3 d = OnOrb(frame, centre, R, out var hit) ? hit - centre : to - centre;
                    if (d.sqrMagnitude < 1e-12f) continue;
                    d.Normalize();

                    float around = Mathf.Atan2(d.z, d.x) * Mathf.Rad2Deg;
                    float upDown = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
                    int   index  = i;
                    Commit("Move Orb Hole", () =>
                    {
                        p.tower.ListHoles();
                        p.tower.holes[index].around = around;
                        p.tower.holes[index].upDown = upDown;
                    });
                    Repaint();
                }
            }
        }
    }

    // Where the mouse's ray first meets the orb (centre, R, in frame's space). False when it misses.
    private static bool OnOrb(Transform frame, Vector3 centre, float R, out Vector3 hit)
    {
        hit = Vector3.zero;
        Ray     ray    = HandleUtility.GUIPointToWorldRay(Event.current.mousePosition);
        Vector3 origin = frame.InverseTransformPoint(ray.origin);
        Vector3 dir    = frame.InverseTransformDirection(ray.direction).normalized;

        Vector3 off  = origin - centre;
        float   b    = Vector3.Dot(off, dir);
        float   c    = off.sqrMagnitude - R * R;
        float   disc = b * b - c;
        if (disc < 0f) return false;

        float t = -b - Mathf.Sqrt(disc);
        if (t < 0f) return false;
        hit = origin + dir * t;
        return true;
    }

    // A hole's edge drawn on the orb's surface, rounded shapes and all; hidden where the orb is in front.
    private static void DrawOrbHoleEdge(Vector3 centre, float R, LollipopTower.Hole hole)
    {
        const int Steps = 64;
        var     edge = hole.EdgeAngles(Steps);
        Vector3 d    = hole.Middle;
        hole.Across(out var e1, out var e2);

        var points = new Vector3[Steps + 1];
        for (int k = 0; k <= Steps; k++)
        {
            float theta = edge[k % Steps];
            float phi   = k * Mathf.PI * 2f / Steps;
            Vector3 dir = Mathf.Cos(theta) * d + Mathf.Sin(theta) * (Mathf.Cos(phi) * e1 + Mathf.Sin(phi) * e2);
            points[k] = centre + dir * (R * 1.003f);
        }

        var zTest = Handles.zTest;
        Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;
        Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f, points);
        Handles.zTest = zTest;
    }

    /// <summary>
    /// A handle on each hole and spherical blob of every placed blob using this preset, dragged
    /// across the blob's face to move it — the preset's, so every blob using it follows. Each one's
    /// outline on the face is drawn round it, numbered as in the list.
    /// </summary>
    private void DrawBlobHoleHandles(BlobStructurePreset p)
    {
        var holes = p.blob?.holes;
        var balls = p.blob?.sphericalBlobs;
        if ((holes == null || holes.Count == 0) && (balls == null || balls.Count == 0)) return;
        Vector2 stretch = p.blob.Stretch;   // the handles sit where the stretched structure has them

        foreach (var (frame, scale) in LevelSelectDesignerWindow.PlacedBlobStructuresUsing(_preset as BlobStructurePreset))
        {
            using (new Handles.DrawingScope(Color.white, frame.localToWorldMatrix))
            {
                for (int i = 0; holes != null && i < holes.Count; i++)
                {
                    var hole = holes[i];
                    if (hole == null) continue;

                    // The oval as it is built: Size across when round, stretched with its area kept.
                    float r = Mathf.Max(0.005f, hole.size) * 0.5f * scale;
                    float s = Mathf.Sqrt(Mathf.Max(0.05f, hole.stretch));
                    if (DragOnFace(hole.offset, scale, stretch, r * s, r / s, hole.rotation, $"Hole {i + 1}", out var offset))
                    {
                        int index = i;
                        Commit("Move Blob Hole", () => p.blob.holes[index].offset = offset);
                    }
                }

                for (int i = 0; balls != null && i < balls.Count; i++)
                {
                    var ball = balls[i];
                    if (ball == null) continue;

                    float r = Mathf.Max(0.005f, ball.radius) * scale;
                    float a = r * Mathf.Max(0.05f, ball.stretchHorizontal), b = r * Mathf.Max(0.05f, ball.stretchVertical);
                    if (DragOnFace(ball.position, scale, stretch, a, b, 0f, $"Spherical Blob {i + 1}", out var position))
                    {
                        int index = i;
                        Commit("Move Spherical Blob", () => p.blob.sphericalBlobs[index].position = position);
                    }
                }
            }
        }
    }

    /// <summary>
    /// One handle on the slab's middle plane, where the face's X and Y are the blob's own, with the
    /// oval it moves (<paramref name="a"/> across, <paramref name="b"/> up, turned) and its name.
    /// True when it was dragged, with where to.
    /// </summary>
    private bool DragOnFace(Vector2 at, float scale, Vector2 stretch, float a, float b, float rotation, string label,
                            out Vector2 moved)
    {
        var centre = new Vector3(at.x * stretch.x, at.y * stretch.y, 0f) * scale;
        DrawFaceOval(centre, a, b, rotation, stretch);
        Handles.Label(centre, "  " + label, EditorStyles.whiteMiniLabel);

        EditorGUI.BeginChangeCheck();
        float   size = HandleUtility.GetHandleSize(centre) * 0.09f;
        Vector3 to   = Handles.Slider2D(centre, Vector3.forward, Vector3.right, Vector3.up,
                                        size, Handles.SphereHandleCap, 0f);
        moved = new Vector2(to.x / stretch.x, to.y / stretch.y) / scale;
        if (!EditorGUI.EndChangeCheck()) return false;

        Repaint();
        return true;
    }

    // An oval on the face, a across and b up before it is turned.
    private static void DrawFaceOval(Vector3 centre, float a, float b, float rotation, Vector2 stretch)
    {
        float cos = Mathf.Cos(rotation * Mathf.Deg2Rad);
        float sin = Mathf.Sin(rotation * Mathf.Deg2Rad);

        const int Steps = 48;
        var points = new Vector3[Steps + 1];
        for (int k = 0; k <= Steps; k++)
        {
            float t = k * Mathf.PI * 2f / Steps;
            float u = Mathf.Cos(t) * a, v = Mathf.Sin(t) * b;
            points[k] = centre + new Vector3((u * cos - v * sin) * stretch.x, (u * sin + v * cos) * stretch.y, 0f);
        }
        Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f, points);
    }

    // ─────────────────────────────────────────────
    // WALL
    // ─────────────────────────────────────────────

    private void DrawWall(WallPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var wall = LevelSelectDesignerWindow.DrawWallSettingsFields(p.wall);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Wall Preset", () => p.wall = wall);
    }

    // ─────────────────────────────────────────────
    // BRIDGE
    // ─────────────────────────────────────────────

    private void DrawBridge(BridgePreset p)
    {
        EditorGUI.BeginChangeCheck();
        var bridge = LevelSelectDesignerWindow.DrawBridgeSettingsFields(p.bridge);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Bridge Preset", () => p.bridge = bridge);
    }

    // ─────────────────────────────────────────────
    // ARCHWAY
    // ─────────────────────────────────────────────

    private void DrawArchway(ArchwayPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var archway = LevelSelectDesignerWindow.DrawArchwaySettingsFields(p.archway);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Archway Preset", () => p.archway = archway);
    }

    // ─────────────────────────────────────────────
    // OUTPOST
    // ─────────────────────────────────────────────

    private void DrawOutpost(InstallationOutpostPreset p)
    {
        EditorGUILayout.LabelField("On a freestanding structure the size comes from the structure, and the " +
                                   "Downstream / Upstream columns are its Right / Left.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        EditorGUI.BeginChangeCheck();
        float width = EditorGUILayout.FloatField(
            new GUIContent("Width", "How far it runs along the river."), p.width);
        float depth = EditorGUILayout.FloatField(
            new GUIContent("Depth", "How far it reaches away from the river, out from the run's outer edge."), p.depth);
        float height = EditorGUILayout.FloatField(
            new GUIContent("Height", "How far its floor stands above the rim top of the river run."), p.height);
        float wallThickness = EditorGUILayout.FloatField(
            new GUIContent("Wall Thickness", "Thickness of the wall around the top."), p.wallThickness);
        float wallHeight = EditorGUILayout.FloatField(
            new GUIContent("Wall Height", "How far the wall around the top stands above the floor."), p.wallHeight);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Tower", EditorStyles.miniBoldLabel);
        var towerKind = LevelSelectDesignerWindow.DrawTowerKindField(p.towerKind);
        bool columnDownstream  = p.columnDownstream;
        bool towerOnDownstream = p.towerOnDownstream;
        bool columnUpstream    = p.columnUpstream;
        bool towerOnUpstream   = p.towerOnUpstream;
        LevelSelectDesignerWindow.DrawOutpostColumnRow("Downstream Column", "down", ref columnDownstream, ref towerOnDownstream);
        LevelSelectDesignerWindow.DrawOutpostColumnRow("Upstream Column",   "up",   ref columnUpstream,   ref towerOnUpstream);

        float columnHeight = p.columnHeight;
        float columnRadius = p.columnRadius;
        float offsetAlong  = p.towerOffset.x;
        float offsetAway   = p.towerOffset.y;
        if (columnDownstream || columnUpstream)
        {
            columnHeight = EditorGUILayout.FloatField(
                new GUIContent("Column Height", "How far the columns' tops stand above the floor."), p.columnHeight);
            columnRadius = EditorGUILayout.FloatField(
                new GUIContent("Column Radius", "Radius of the columns, centred in the wall's corner."), p.columnRadius);
        }
        // The floor tower only stands when no column carries one.
        if (!((columnDownstream && towerOnDownstream) || (columnUpstream && towerOnUpstream)))
        {
            offsetAlong = EditorGUILayout.FloatField(
                new GUIContent("Offset Along", "Moves the tower along the river from the floor's centre."),
                p.towerOffset.x);
            offsetAway = EditorGUILayout.FloatField(
                new GUIContent("Offset Away", "Moves the tower away from the river from the floor's centre."),
                p.towerOffset.y);
        }

        // The tower's own sizes live in its preset, edited in a window of its own.
        var towerPreset  = p.towerPreset;
        var turretPreset = p.turretPreset;
        var tower        = p.tower;
        var turret       = p.turret;
        if (towerKind == LevelSelectDesignerData.TowerKind.Turret)
        {
            turretPreset = DrawPresetLink(
                new GUIContent("Turret Preset", "The turret standing on this outpost — its sizes are set in the preset."),
                p.turretPreset, LevelSelectDesignerWindow.TurretPresetFolder, "Turret Tower",
                () => { var made = CreateInstance<TurretTowerPreset>(); made.CopyFrom(p.turret); return made; },
                made => Commit("New Turret Tower Preset", () => { p.turretPreset = made; p.turret = made.Build(); }));
            if (turretPreset != p.turretPreset && turretPreset != null) turret = turretPreset.Build();
            if (turretPreset == null) NoPresetNote("turret");
        }
        else
        {
            towerPreset = DrawPresetLink(
                new GUIContent("Tower Preset", "The lollipop tower standing on this outpost — its sizes are set in the preset."),
                p.towerPreset, LevelSelectDesignerWindow.LollipopPresetFolder, "Lollipop Tower",
                () => { var made = CreateInstance<LollipopTowerPreset>(); made.CopyFrom(p.tower); return made; },
                made => Commit("New Lollipop Tower Preset", () => { p.towerPreset = made; p.tower = made.Build(); }));
            if (towerPreset != p.towerPreset && towerPreset != null) tower = towerPreset.Build();
            if (towerPreset == null) NoPresetNote("tower");
        }

        ClearDesignerTowerFlag();

        if (EditorGUI.EndChangeCheck())
            Commit("Edit Outpost Preset", () =>
            {
                p.width             = Mathf.Max(0.01f, width);
                p.depth             = Mathf.Max(0.01f, depth);
                p.height            = Mathf.Max(0f, height);
                p.wallThickness     = Mathf.Max(0f, wallThickness);
                p.wallHeight        = Mathf.Max(0f, wallHeight);
                p.towerKind         = towerKind;
                p.columnDownstream  = columnDownstream;
                p.towerOnDownstream = towerOnDownstream;
                p.columnUpstream    = columnUpstream;
                p.towerOnUpstream   = towerOnUpstream;
                p.columnHeight      = Mathf.Max(0f, columnHeight);
                p.columnRadius      = Mathf.Max(0.001f, columnRadius);
                p.towerOffset       = new Vector2(offsetAlong, offsetAway);
                p.towerPreset       = towerPreset;
                p.turretPreset      = turretPreset;
                p.tower             = tower;
                p.turret            = turret;
            });
    }

    private static void NoPresetNote(string what)
        => EditorGUILayout.LabelField($"No {what} preset — New saves the {what} this preset already has as one.",
                                      EditorStyles.wordWrappedMiniLabel);

    // ─────────────────────────────────────────────
    // THE PRESET ROW
    // ─────────────────────────────────────────────

    /// <summary>
    /// A preset dropdown with Edit and New beside it — the row the designer shows wherever a
    /// preset is chosen. Returns whichever preset the dropdown now shows; the caller loads it.
    /// Edit opens <paramref name="current"/> here. New makes a preset from
    /// <paramref name="makeFromCurrent"/> (called on the click, so it captures the settings as
    /// they are), asks where to save it after this GUI pass, hands it to
    /// <paramref name="onCreated"/> and opens it.
    /// </summary>
    public static T DrawPresetLink<T>(GUIContent label, T current, string folder, string what,
                                      System.Func<T> makeFromCurrent, System.Action<T> onCreated)
        where T : ScriptableObject
    {
        T picked;
        using (new EditorGUILayout.HorizontalScope())
        {
            picked = LevelSelectRiverPresetLibrary.DrawPicker(label, current, folder);

            using (new EditorGUI.DisabledScope(current == null))
                if (GUILayout.Button(new GUIContent("Edit", $"Open this {what.ToLowerInvariant()} preset in its own " +
                                                            "window — every placed one using it changes with it."),
                                     EditorStyles.miniButtonLeft, GUILayout.Width(38f)))
                    Open(current);

            if (GUILayout.Button(new GUIContent("New", $"Save these settings as a new {what.ToLowerInvariant()} " +
                                                       "preset, use it here, and open it."),
                                 EditorStyles.miniButtonRight, GUILayout.Width(38f)))
            {
                var made = makeFromCurrent();
                // Opened after this GUI pass, so the file panel never lands inside a change check.
                EditorApplication.delayCall += () =>
                {
                    string assetPath = EditorUtility.SaveFilePanelInProject(
                        $"New {what} Preset", $"New{what.Replace(" ", "")}Preset", "asset", "Choose save location",
                        LevelSelectRiverPresetLibrary.EnsureFolder(folder));
                    if (string.IsNullOrEmpty(assetPath))
                    {
                        DestroyImmediate(made);
                        return;
                    }

                    AssetDatabase.CreateAsset(made, assetPath);
                    AssetDatabase.SaveAssets();
                    onCreated(made);
                    Open(made);
                };
            }
        }
        return picked;
    }
}
