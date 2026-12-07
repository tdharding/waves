using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Where a designer preset with no tuner of its own is edited — outposts, lollipop towers, turrets,
/// soul juice tanks and fish bowls, NomKabar trees, blobs, freestanding structures, lake islands,
/// walls, bridges, archways, rim nodes, arena doors and lake Ripple Areas. The core preset row
/// (<see cref="DesignerCore.DrawPresetRow{T}"/>) only picks a preset; its Edit / New open it here
/// through <see cref="PresetEditing"/>, and every one of its settings lives here.
///
/// The window edits its own copy of the preset, as the tuners do: the asset is untouched until
/// Save (Save as New writes the copy to a new preset instead). While Apply Live is on, every
/// placed thing using the preset shows the copy — each edit is handed to the open designer
/// through <see cref="PresetEdited"/>, which puts the settings on them and rebuilds them after
/// the usual tower pause. Apply Live off, Load or closing the window hands them back the saved
/// preset. One window per preset, so an outpost preset and the tower preset it carries can be
/// open side by side.
/// </summary>
public partial class LevelSelectPresetEditorWindow : EditorWindow, ITunerFreshLoad
{
    /// <summary>Raised with the preset whose settings the placed ones should take.</summary>
    public static event System.Action<ScriptableObject> PresetEdited;

    [SerializeField] private ScriptableObject _preset;
    [SerializeField] private ScriptableObject _working;     // the copy edited here, until Save
    [SerializeField] private bool             _applyLive = true;
    [SerializeField] private bool             _showingWorking;   // the placed ones wear the copy, not the preset
    [SerializeField] private TunerGenerateLock _generateLock = new TunerGenerateLock();   // Lock beside Apply Live: edits wait for Generate
    private Vector2 _scroll;
    private TunerUnsavedReminder _saveReminder;
    private bool _closed;   // OnDestroy has run: the designer's map stops reading this window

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
        bool isNew = window == null;
        if (isNew)
        {
            window = CreateInstance<LevelSelectPresetEditorWindow>();
            window._preset = preset;
            window.minSize = new Vector2(300f, 260f);
            window.EnsureWorking();
        }
        window.titleContent = new GUIContent(preset.name);
        // New windows stay in front of the designer and Scene view (a utility window can't dock).
        // One already open is only brought forward — re-showing an open window can break it.
        if (isNew) window.ShowUtility();
        else       window.Show();
        window.Focus();
        if (preset is LakeIslandPreset or RippleAreaPreset) RepaintDesigners();
        if (preset is BoatDesignPreset) window.ShowBoatAlone();
    }

    private void OnEnable()
    {
        _generateLock ??= new TunerGenerateLock();
        _generateLock.ForWindow(nameof(LevelSelectPresetEditorWindow));
        Undo.undoRedoPerformed  += Repaint;
        Undo.undoRedoPerformed  += RefreshBoatAlone;
        TunerSceneHelpers.Show(this, OnSceneGUI);
        EnableIslandPaint();   // a Lake Island Preset's Paint mode (IslandPaint.cs)
        EditorApplication.update += RemindToSave;
        EditorApplication.update += TickWaterfallPreview;
        EditorApplication.update += TickPlayTap;
        EditorSceneManager.sceneSaving += StopPreviewOnSave;
        KeepInFront.Track(this);   // stays above the floating Unity window you click
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed  -= Repaint;
        Undo.undoRedoPerformed  -= RefreshBoatAlone;
        TunerSceneHelpers.Hide(this);
        DisableIslandPaint();
        EditorApplication.update -= RemindToSave;
        EditorApplication.update -= TickWaterfallPreview;
        EditorApplication.update -= TickPlayTap;
        EditorSceneManager.sceneSaving -= StopPreviewOnSave;
        KeepInFront.Untrack(this);
        StopWaterfallPreview();
        HandBackPlayTap();
    }

    // Closed: the placed ones go back to the preset as saved, and the copy goes.
    private void OnDestroy()
    {
        HandBackSaved();
        _closed = true;
        if (_preset is BoatDesignPreset boat) BoatDesignStage.Close(boat);   // the boat shown on its own goes too
        bool island = _preset is LakeIslandPreset or RippleAreaPreset;   // the map stops drawing its handles / crests
        if (_working != null) DestroyImmediate(_working);
        _working = null;
        if (island) EditorApplication.delayCall += RepaintDesigners;   // once this window has gone
    }

    private void OnSceneGUI(SceneView view)
    {
        if (_preset == null || !EnsureWorking()) return;
        if (_working is BlobStructurePreset blob) DrawBlobHoleHandles(blob);
        if (_working is LollipopTowerPreset lollipop) DrawLollipopHoleHandles(lollipop);
        if (_working is LakeIslandPreset island)
        {
            if (_islandPaint) HandleIslandPaint(view, island);   // Paint mode: the brush (IslandPaint.cs)
            DrawIslandSceneHandles(island);
        }
        if (_working is InstallationOutpostPreset outpost)
        {
            DrawOutpostPortholeHandles(outpost);
            DrawOutpostCarvingHandles(outpost);
        }
        if (_working is RimWallPreset rimWall) DrawRimWallHandles(rimWall);
    }

    private void OnGUI()
    {
        if (IslandPainting) LandscapePaintBrush.SizeKeys(IslandBrush, this);   // [ ] brush size, with this window in focus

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
            _generateLock.DrawToolbar(_applyLive, ShowWorking);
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

        if (!Resources.FindObjectsOfTypeAll<LevelDesigner>().Any())
            EditorGUILayout.HelpBox("The Level Designer isn't open — Save still writes the preset, but " +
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
            case FreestandingStructurePreset p: DrawFreestandingStructure(p); break;
            case LakeIslandPreset p:          DrawLakeIsland(p); break;
            case WallPreset p:                DrawWall(p);      break;
            case PipePreset p:                DrawPipe(p);      break;
            case BridgePreset p:              DrawBridge(p);    break;
            case ArchwayPreset p:             DrawArchway(p);   break;
            case RimWallPreset p:             DrawRimWall(p);   break;
            case RimNodePreset p:             DrawRimNode(p);   break;
            case ArenaDoorPreset p:           DrawArenaDoor(p); break;
            case RippleAreaPreset p:          DrawRippleArea(p); break;
            case BoatDesignPreset p:          DrawBoatDesign(p); break;
            case PowerWarpPreset p:           DrawPowerWarp(p); break;
            case EffectsPreset p:             DrawEffects(p);   break;
            case LightingZonePreset p:        DrawLightingZone(p); break;
            case PortholeLightRayPreset p:    DrawPortholeLightRay(p); break;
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
        FreestandingStructurePreset => "Freestanding Structure",
        LakeIslandPreset          => "Lake Island",
        WallPreset                => "Wall",
        PipePreset                => "Pipe",
        BridgePreset              => "Bridge",
        ArchwayPreset             => "Archway",
        RimWallPreset             => "Rim Wall",
        RimNodePreset             => "Rim Node",
        ArenaDoorPreset           => "Arena Door",
        RippleAreaPreset          => "Ripple Area",
        BoatDesignPreset          => "Boat Design",
        PowerWarpPreset           => "Power Warp",
        EffectsPreset             => "Effects",
        LightingZonePreset        => "Lighting Zone",
        PortholeLightRayPreset    => "Porthole Light Ray",
        _                         => preset.GetType().Name,
    };

    // Writes an edit into the copy edited here, and shows it on the placed ones while Apply Live is on.
    private void Commit(string undoName, System.Action write)
    {
        Undo.RecordObject(_working, undoName);
        write();
        if (_applyLive && !_generateLock.Hold()) ShowWorking();
        RefreshBoatAlone();   // the boat on its own shows the copy, live or not
    }

    // ─────────────────────────────────────────────
    // THE COPY, LOAD AND SAVE
    // ─────────────────────────────────────────────

    // The copy edited here — made from the preset as saved when there isn't one. False when it can't be.
    private bool EnsureWorking()
    {
        if (_preset == null) return false;
        if (_working != null && _working.GetType() == _preset.GetType()) return true;

        // An Island Preset still keeping hill points: into its painted maps first, so the copy has them.
        if (_preset is LakeIslandPreset islandPreset) LevelDesigner.CarryOverPresetHills(islandPreset);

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
        _generateLock.Clear();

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

        // Ripple Areas read their preset every frame rather than on a rebuild, so they're pointed
        // at the copy until it's handed back.
        if (_preset is RippleAreaPreset ripple) RippleAreaPreset.ShowLive(ripple, _working as RippleAreaPreset);
        ShowEffectsLive(true);   // Power Warp and Effects presets, the same way
    }

    // The placed ones go back to the preset as saved.
    private void HandBackSaved()
    {
        _generateLock.Clear();   // the edits waiting under the lock go too
        if (_preset is RippleAreaPreset ripple) RippleAreaPreset.StopLive(ripple);
        ShowEffectsLive(false);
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

    // Unity just opened: throw away the working copy carried over from the last session and load
    // it fresh from the preset this window edits.
    public void FreshLoad(LevelSelectDesignerData designer)
    {
        TunerFreshLoad.Logged(nameof(LevelSelectPresetEditorWindow), _preset, false);
        if (_preset == null || _working == null) return;

        LoadFromPreset();
    }

    private void LoadFromPreset()
    {
        Undo.RecordObject(_working, "Load Preset");
        CopyValues(_preset, _working);
        HandBackSaved();
        RefreshBoatAlone();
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

        _generateLock.Clear();
        _showingWorking = false;
        if (_preset is RippleAreaPreset ripple) RippleAreaPreset.StopLive(ripple);   // the preset is the copy now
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
        bool boatAlone  = _preset is BoatDesignPreset oldBoat && BoatDesignStage.IsShowing(oldBoat);
        _preset         = made;
        _working.name   = made.name;
        _saveReminder   = null;
        titleContent    = new GUIContent(made.name);
        if (boatAlone) ShowBoatAlone();   // the stage follows the window onto the new preset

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
    private static void ClearDesignerTowerFlag() => LevelDesigner.s_towerFieldsEdited = false;

    // ─────────────────────────────────────────────
    // TOWERS
    // ─────────────────────────────────────────────

    private void DrawLollipop(LollipopTowerPreset p)
    {
        if (p.tower != null && p.tower.destruction && p.tower.orbShape == LollipopTower.OrbShape.Sphere)
            EditorGUILayout.LabelField(LevelDesigner.PlacedLollipopsUsing(_preset as LollipopTowerPreset).Count > 0
                                           ? "Drag a hole's handle over the orb in the Scene view to move it."
                                           : "Hole handles show in the Scene view on lollipops using this preset, " +
                                             "once they have been rebuilt — none are found.",
                                       EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var tower = LevelDesigner.DrawLollipopTowerFields(p.tower, onInnerPresetCreated: made =>
            Commit("New Lollipop Tower Preset", () =>
            {
                p.tower ??= new LollipopTower();
                p.tower.innerLollipopPreset = made;
            }), context: "Preset:" + AssetDatabase.GetAssetPath(_preset),
            onTopPresetCreated: made =>
                Commit("New Lollipop Tower Preset", () =>
                {
                    p.tower ??= new LollipopTower();
                    p.tower.topLollipopPreset = made;
                    p.tower.topLollipopScale  = p.tower.TopLollipopFitScale(made);
                }));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Lollipop Tower Preset", () => p.tower = tower);
    }

    private void DrawTurret(TurretTowerPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var turret = LevelDesigner.DrawTurretTowerFields(p.turret);
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Turret Tower Preset", () => p.turret = turret);
    }

    private void DrawSoulJuiceTank(SoulJuiceTankPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var tower = LevelDesigner.DrawSoulJuiceTankFields(p.tower);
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
                                    "one in the Level Designer.", MessageType.Info);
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
        var tower = LevelDesigner.DrawSoulFishBowlFields(p.tower);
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
        var tree = LevelDesigner.DrawNomKabarTreeFields(p.tree, "Preset:" + AssetDatabase.GetAssetPath(_preset));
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
            EditorGUILayout.LabelField(LevelDesigner.PlacedBlobStructuresUsing(_preset as BlobStructurePreset).Count > 0
                                           ? "Drag a hole's or spherical blob's handle in the Scene view to move it."
                                           : "Hole and spherical blob handles show in the Scene view on blobs using " +
                                             "this preset — none are placed.",
                                       EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var blob = LevelDesigner.DrawBlobStructureFields(p.blob, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Blob Structure Preset", () => p.blob = blob);
    }

    private void DrawFreestandingStructure(FreestandingStructurePreset p)
    {
        if (p.name == "Default FreestandingStructure")
            EditorGUILayout.LabelField("An island's Structure placement point with no preset stands this.",
                                       EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.LabelField("Where each structure stands, its Turn, angel perch and Texture Scale Override stay " +
                                   "with the structure. An island point stands it at the point's Scale.",
                                   EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var structure = LevelDesigner.DrawFreestandingStructureSettingsFields(
            p.structure, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Freestanding Structure Preset", () => p.structure = structure);
    }

    private void DrawLakeIsland(LakeIslandPreset p)
    {
        if (p.name == "Default LakeIsland")
            EditorGUILayout.LabelField("Every new island starts as this. Islands already placed keep their own " +
                                       "settings.", EditorStyles.wordWrappedMiniLabel);

        EditorGUILayout.LabelField("While this window is open, its shape nodes and placement points are handles " +
                                   "on the Level Designer's map and in the Scene view, on every island " +
                                   "using it — drag them in either. Paint paints its Height, Noise and Texture maps " +
                                   "on the islands in the Scene view.",
                                   EditorStyles.wordWrappedMiniLabel);

        DrawIslandPaintPanel(p);   // Paint mode: Height / Noise / Texture + Show Map (IslandPaint.cs)
        EditorGUILayout.Space(4);

        EditorGUI.BeginChangeCheck();
        var island = LevelDesigner.DrawLakeIslandSettingsFields(p.island, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Lake Island Preset", () => p.island = island);
    }

    /// <summary>
    /// The Scene view, while an Island Preset is open here: on every island using it, its outline
    /// as the copy here has it, and a handle on each shape node (green) and placement point (blue),
    /// slid across the island's top. The same edits as the designer's map handles.
    /// </summary>
    private void DrawIslandSceneHandles(LakeIslandPreset p)
    {
        var s = p.island;
        if (s == null) return;
        var green = new Color(0.55f, 0.85f, 0.45f);
        var blue  = new Color(0.55f, 0.75f, 1f);

        foreach (var (island, rimTop) in LevelDesigner.IslandsUsing(_preset as LakeIslandPreset))
        {
            float y = rimTop + s.height * island.Overall;
            Vector3 At(Vector2 offset)
            {
                Vector2 w = island.ToWorld(offset);
                return new Vector3(w.x, y, w.y);
            }

            // Its outline, as the copy here has it.
            var outline = LevelSelectDesignerData.IslandOutlineXZ(island, 0.1f, s);
            if (outline.Count >= 3)
            {
                var pts = outline.Select(q => new Vector3(q.x, y, q.y)).ToList();
                pts.Add(pts[0]);
                Handles.color = green;
                Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f, pts.ToArray());
            }

            // Paint mode: the handles step aside, so a click on the island paints (IslandPaint.cs).
            if (_islandPaint) continue;

            void Handle(LevelDesigner.PresetHandle what, int i, Vector2 offset, Color colour, string label)
            {
                Vector3 at = At(offset);
                Handles.color = colour;
                Handles.Label(at, "  " + label, EditorStyles.whiteMiniLabel);
                EditorGUI.BeginChangeCheck();
                float   size = HandleUtility.GetHandleSize(at) * 0.08f;
                Vector3 to   = Handles.Slider2D(at, Vector3.up, Vector3.right, Vector3.forward, size, Handles.SphereHandleCap, 0f);
                if (!EditorGUI.EndChangeCheck()) return;
                var local = island.ToLocal(new Vector2(to.x, to.z));
                Commit(LevelDesigner.MoveHandleUndoName(what),
                       () => LevelDesigner.SetHandleOffset(p.island, what, i, local));
                RepaintDesigners();
                Repaint();
            }

            for (int i = 0; s.shape != null && i < s.shape.Count; i++)
                if (s.shape[i] != null) Handle(LevelDesigner.PresetHandle.ShapeNode, i, s.shape[i].offset, green, $"Node {i + 1}");
            for (int i = 0; s.points != null && i < s.points.Count; i++)
                if (s.points[i] != null) Handle(LevelDesigner.PresetHandle.Point, i, s.points[i].offset, blue,
                                                $"Point {i + 1} {s.points[i].kind}");
        }
        Handles.color = Color.white;
    }

    // ── The designer's map, while an Island Preset is open here ──

    /// <summary>
    /// The copy being edited of <paramref name="preset"/>, when a window here has it open — what the
    /// designer's map draws its handles from. Null when none has.
    /// </summary>
    internal static LakeIsland EditedIslandPreset(LakeIslandPreset preset)
    {
        if (preset == null) return null;
        foreach (var w in Resources.FindObjectsOfTypeAll<LevelSelectPresetEditorWindow>())
            if (!w._closed && w._preset == preset && w.EnsureWorking() && w._working is LakeIslandPreset working)
                return working.island ??= LakeIsland.CodeDefault();
        return null;
    }

    /// <summary>
    /// A handle on the designer's map was dragged: the edit goes into the copy being edited, and
    /// shows on the islands while Apply Live is on — as an edit made in the window does.
    /// </summary>
    internal static void EditIslandPresetFromMap(LakeIslandPreset preset, string undoName, System.Action<LakeIsland> write)
    {
        foreach (var w in Resources.FindObjectsOfTypeAll<LevelSelectPresetEditorWindow>())
        {
            if (w._closed || w._preset != preset || !w.EnsureWorking() || w._working is not LakeIslandPreset working) continue;
            w.Commit(undoName, () => write(working.island ??= LakeIsland.CodeDefault()));
            w._saveReminder?.Edited();
            w.Repaint();
            return;
        }
    }

    // ── The designer's map, while a Ripple Area Preset is open here ──

    /// <summary>
    /// The copy being edited of <paramref name="preset"/>, when a window here has it open — what the
    /// designer's map draws every area wearing it's crests from. Null when none has.
    /// </summary>
    internal static RippleAreaPreset EditedRippleAreaPreset(RippleAreaPreset preset)
    {
        if (preset == null) return null;
        foreach (var w in Resources.FindObjectsOfTypeAll<LevelSelectPresetEditorWindow>())
            if (!w._closed && w._preset == preset && w.EnsureWorking() && w._working is RippleAreaPreset working)
                return working;
        return null;
    }

    // ─────────────────────────────────────────────
    // RIPPLE AREA
    // ─────────────────────────────────────────────

    // Every setting of the preset, with the tooltips on its fields. Where each area is, its Type,
    // Angle, Radius and Fade Radius stay with the area.
    private void DrawRippleArea(RippleAreaPreset p)
    {
        EditorGUILayout.LabelField("Every Ripple Area wearing this preset takes these. Where each area is, its Type, " +
                                   "Angle, Radius and Fade Radius stay with the area. Up/Down Brightness and Normal " +
                                   "Strength/Softness are the same for every area: Level Select River Tuner ▸ Water " +
                                   "Lines ▸ Lake Ripple Areas.", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.LabelField("While this window is open, the Level Designer's map draws the wave " +
                                   "crests of every area wearing it, standing still.", EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        // Plain fields, not a SerializedObject: the copy is HideAndDontSave, whose NotEditable flag
        // greys every PropertyField out.
        EditorGUI.BeginChangeCheck();
        float spacing  = Mathf.Max(0.001f, EditorGUILayout.FloatField(RippleLabel(nameof(p.spacing)),         p.spacing));
        float speed    =                   EditorGUILayout.FloatField(RippleLabel(nameof(p.speed)),           p.speed);
        float dStrength =                  EditorGUILayout.FloatField(RippleLabel(nameof(p.distortStrength)), p.distortStrength);
        float dScale   =                   EditorGUILayout.FloatField(RippleLabel(nameof(p.distortScale)),    p.distortScale);
        float height   =                   EditorGUILayout.FloatField(RippleLabel(nameof(p.waveHeight)),      p.waveHeight);
        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Ripple Area Preset", () =>
            {
                p.spacing         = spacing;
                p.speed           = speed;
                p.distortStrength = dStrength;
                p.distortScale    = dScale;
                p.waveHeight      = height;
            });
            RepaintDesigners();   // the crests follow the copy, live or not
        }
    }

    // A Ripple Area Preset field's label, with the tooltip written on the field itself.
    private static GUIContent RippleLabel(string field)
    {
        var info = typeof(RippleAreaPreset).GetField(field);
        var tip  = info != null
            ? (TooltipAttribute)System.Attribute.GetCustomAttribute(info, typeof(TooltipAttribute))
            : null;
        return new GUIContent(ObjectNames.NicifyVariableName(field), tip?.tooltip);
    }

    // The designer's map shows (or stops showing) an Island Preset's handles as a window opens or closes on it.
    private static void RepaintDesigners()
    {
        foreach (var d in Resources.FindObjectsOfTypeAll<LevelDesigner>()) d.Repaint();
    }

    /// <summary>
    /// A handle on each hole of every placed lollipop using this preset, dragged over its orb to
    /// move it — the preset's, so every lollipop using it follows. Each hole's edge is drawn on the
    /// orb round it, numbered as in the list.
    /// </summary>
    private void DrawLollipopHoleHandles(LollipopTowerPreset p)
    {
        var tower = p.tower;
        if (tower == null || !tower.destruction || tower.orbShape != LollipopTower.OrbShape.Sphere) return;
        var holes = tower.Holes;
        if (holes.Count == 0) return;

        foreach (var (frame, basePos, scale) in LevelDesigner.PlacedLollipopsUsing(_preset as LollipopTowerPreset))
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

        foreach (var (frame, scale) in LevelDesigner.PlacedBlobStructuresUsing(_preset as BlobStructurePreset))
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

    /// <summary>
    /// A handle on each carving of every placed outpost block using this preset, dragged across
    /// the face it is on to move it — the preset's, so every outpost using it follows. Its box on
    /// the face (Scale across, the map's shape up, turned by Rotation) is drawn round it, numbered
    /// as in the list. Placed as LevelDesigner.OutpostCarvingPlacements places them.
    /// </summary>
    private void DrawOutpostCarvingHandles(InstallationOutpostPreset p)
    {
        var list = p.carvings;
        if (list == null || list.Count == 0) return;
        var library = CarvingCore.Library(make: false);

        foreach (var (frame, along, _, blockWidth, blockDepth, _) in LevelDesigner.PlacedOutpostsUsing(_preset as InstallationOutpostPreset))
        {
            if (frame == null) continue;
            // Each block at the size it was built — a freestanding structure's is its own, not the preset's.
            float hw = Mathf.Max(0.005f, blockWidth) * 0.5f;
            float d  = Mathf.Max(0.01f, blockDepth);

            using (new Handles.DrawingScope(Color.white, frame.localToWorldMatrix))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    var c = list[i];
                    if (c == null || !c.enabled) continue;

                    // The block's frame: x along the river (turned for the bank), y up from the rim
                    // top, z away from the river — its face toward the river at 0, the back at d.
                    bool    onEnd = c.face == LevelSelectDesignerData.OutpostCarvingFace.UpstreamEnd ||
                                    c.face == LevelSelectDesignerData.OutpostCarvingFace.DownstreamEnd;
                    Vector3 centre, facing, across;
                    if (onEnd)
                    {
                        float end = c.face == LevelSelectDesignerData.OutpostCarvingFace.DownstreamEnd ? along : -along;
                        centre = new Vector3(hw * end + 0.001f * end, c.height, d * 0.5f + c.offsetAlong);
                        facing = new Vector3(end, 0f, 0f);
                        across = Vector3.forward;
                    }
                    else
                    {
                        bool back = c.face == LevelSelectDesignerData.OutpostCarvingFace.BackFace;
                        centre = new Vector3(c.offsetAlong * along, c.height, back ? d + 0.001f : -0.001f);
                        facing = back ? Vector3.forward : Vector3.back;
                        across = Vector3.right;
                    }

                    // Its box, as the shader lays it: Scale wide, the map's shape high, turned on the face.
                    var   map    = library != null && !string.IsNullOrEmpty(c.carvingName) ? library.Find(c.carvingName) : null;
                    float width  = Mathf.Max(0.0001f, c.scale);
                    float height = map != null ? width * map.height / Mathf.Max(1f, map.width) : width;
                    Vector3 right = CarvingCore.UprightRight(facing);
                    if (c.rotation != 0f) right = (Quaternion.AngleAxis(c.rotation, facing) * right).normalized;
                    Vector3 up = Vector3.Cross(right, facing).normalized;
                    Vector3 hr = right * (width * 0.5f), hu = up * (height * 0.5f);
                    Handles.DrawAAPolyLine(Texture2D.whiteTexture, 3f,
                        centre - hr - hu, centre + hr - hu, centre + hr + hu, centre - hr + hu, centre - hr - hu);
                    Handles.Label(centre, $"  Carving {i + 1}", EditorStyles.whiteMiniLabel);

                    EditorGUI.BeginChangeCheck();
                    float   size = HandleUtility.GetHandleSize(centre) * 0.09f;
                    Vector3 to   = Handles.Slider2D(centre, facing, across, Vector3.up,
                                                    size, Handles.SphereHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;

                    float offsetAlong = onEnd ? to.z - d * 0.5f : to.x * along, h = to.y;
                    int   index       = i;
                    Commit("Move Outpost Carving", () =>
                    {
                        p.carvings[index].offsetAlong = offsetAlong;
                        p.carvings[index].height      = h;
                    });
                    Repaint();
                }
            }
        }
    }

    /// <summary>
    /// A handle on each porthole of every placed outpost block using this preset, dragged across
    /// the face it is bored into to move it — the preset's, so every outpost using it follows. Each
    /// one's circle on its face is drawn round it, numbered as in the list.
    /// </summary>
    private void DrawOutpostPortholeHandles(InstallationOutpostPreset p)
    {
        var list = p.portholes;
        if (list == null || list.Count == 0) return;
        foreach (var (frame, along, drop, blockWidth, blockDepth, blockHeight) in LevelDesigner.PlacedOutpostsUsing(_preset as InstallationOutpostPreset))
        {
            if (frame == null) continue;
            float d = Mathf.Max(0.01f, blockDepth);

            // The portholes that are on, as the block takes them, so each circle sits where the
            // block keeps it (in under the floor, clear of the ends) — not where the numbers alone say.
            var source = new List<int>();
            var bores  = new List<InstallationOutpostMesh.Porthole>();
            for (int i = 0; i < list.Count; i++)
            {
                var h = list[i];
                if (h == null || !h.enabled) continue;
                source.Add(i);
                bores.Add(new InstallationOutpostMesh.Porthole
                {
                    back      = h.face == LevelSelectDesignerData.OutpostPortholeFace.BackFace,
                    centre    = h.offsetAlong * along,
                    height    = h.height,
                    radius    = h.radius,
                    boreDepth = h.boreDepth,
                });
            }

            using (new Handles.DrawingScope(Color.white, frame.localToWorldMatrix))
            {
                foreach (var (built, at, radius, back) in
                         InstallationOutpostMesh.PortholeCircles(bores, blockWidth, blockDepth, blockHeight, drop))
                {
                    int i = source[built];

                    // The block's frame: x along the river (turned for the bank), y up from the rim
                    // top, z away from the river — its face toward the river at 0, the back face at d.
                    float   z      = back ? d + 0.001f : -0.001f;
                    Vector3 centre = new Vector3(at.x, at.y, z);

                    DrawFaceOval(centre, radius, radius, 0f, Vector2.one);
                    Handles.Label(centre, $"  Porthole {i + 1}", EditorStyles.whiteMiniLabel);

                    EditorGUI.BeginChangeCheck();
                    float   size = HandleUtility.GetHandleSize(centre) * 0.09f;
                    Vector3 to   = Handles.Slider2D(centre, Vector3.forward, Vector3.right, Vector3.up,
                                                    size, Handles.SphereHandleCap, 0f);
                    if (!EditorGUI.EndChangeCheck()) continue;

                    float offsetAlong = to.x * along, height = to.y;
                    int   index       = i;
                    Commit("Move Outpost Porthole", () =>
                    {
                        p.portholes[index].offsetAlong = offsetAlong;
                        p.portholes[index].height      = height;
                    });
                    Repaint();
                }
            }
        }
    }

    // ─────────────────────────────────────────────
    // WALL
    // ─────────────────────────────────────────────

    private void DrawWall(WallPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var wall = LevelDesigner.DrawWallSettingsFields(p.wall);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Wall Preset", () => p.wall = wall);
    }

    // ─────────────────────────────────────────────
    // PIPE
    // ─────────────────────────────────────────────

    private void DrawPipe(PipePreset p)
    {
        EditorGUI.BeginChangeCheck();
        var pipe = LevelDesigner.DrawPipeSettingsFields(p.pipe);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Pipe Preset", () => p.pipe = pipe);
    }

    // ─────────────────────────────────────────────
    // BRIDGE
    // ─────────────────────────────────────────────

    private void DrawBridge(BridgePreset p)
    {
        EditorGUI.BeginChangeCheck();
        var bridge = LevelDesigner.DrawBridgeSettingsFields(p.bridge);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Bridge Preset", () => p.bridge = bridge);
    }

    // ─────────────────────────────────────────────
    // ARCHWAY
    // ─────────────────────────────────────────────

    private void DrawArchway(ArchwayPreset p)
    {
        EditorGUI.BeginChangeCheck();
        var archway = LevelDesigner.DrawArchwaySettingsFields(p.archway);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Archway Preset", () => p.archway = archway);
    }

    // ─────────────────────────────────────────────
    // RIM NODE + ARENA DOOR
    // ─────────────────────────────────────────────

    // Every rim node setting but which poster each screen shows and which gate it opens — those
    // stay with each node. Drawn by the open Level Designer.
    private void DrawRimNode(RimNodePreset p)
    {
        EditorGUILayout.LabelField("Every rim node using this preset takes these settings. Which poster each screen " +
                                   "shows and which gate a gate puzzle opens stay with each node.",
                                   EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var node = LevelDesigner.DrawRimNodePresetPage(
            _preset as RimNodePreset, p.rimNode, "Preset:" + AssetDatabase.GetAssetPath(_preset));
        ClearDesignerTowerFlag();
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Rim Node Preset", () => p.rimNode = node);
    }

    private void DrawArenaDoor(ArenaDoorPreset p)
    {
        EditorGUILayout.LabelField("Every arena door using this preset takes this shape — and the default door, when " +
                                   "this is the first preset in its folder.", EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        var door = LevelDesigner.DrawArenaDoorPresetFields(p.door);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Arena Door Preset", () => p.door = door);
    }

    // ─────────────────────────────────────────────
    // OUTPOST
    // ─────────────────────────────────────────────

    // Whether the outpost page is set up for freestanding structures rather than river runs.
    private static bool Freestanding(InstallationOutpostPreset p)
        => p.usedOn == InstallationOutpostPreset.OutpostUsedOn.FreestandingStructures;

    private void DrawOutpost(InstallationOutpostPreset p)
    {
        // Only how the page reads: the same saved settings either way.
        EditorGUI.BeginChangeCheck();
        var usedOn = (InstallationOutpostPreset.OutpostUsedOn)EditorGUILayout.EnumPopup(
            new GUIContent("Used On", "What this preset is used on. River Runs names its faces and columns after " +
                                      "the river; Freestanding Structures names them Front / Back / Left / Right and " +
                                      "hides the size, which is the structure's own. The settings are the same either " +
                                      "way — nothing built changes."),
            p.usedOn);
        if (EditorGUI.EndChangeCheck())
            Commit("Edit Outpost Used On", () => p.usedOn = usedOn);

        bool free = Freestanding(p);
        EditorGUILayout.LabelField(free
            ? "Width, Depth and Height are each structure's own. Front and Back are the block's faces along its " +
              "Width; Left / Right are its ends (the Scene handles show which is which). Portholes and carvings " +
              "go on Block structures only — a Round Column has no flat face."
            : "On a freestanding structure the size comes from the structure, and the " +
              "Downstream / Upstream columns are its Right / Left.",
            EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        EditorGUI.BeginChangeCheck();
        float width  = p.width, depth = p.depth, height = p.height;
        if (!free)
        {
            width = EditorGUILayout.FloatField(
                new GUIContent("Width", "How far it runs along the river."), p.width);
            depth = EditorGUILayout.FloatField(
                new GUIContent("Depth", "How far it reaches away from the river, out from the run's outer edge."), p.depth);
            height = EditorGUILayout.FloatField(
                new GUIContent("Height", "How far its floor stands above the rim top of the river run."), p.height);
        }
        float wallThickness = EditorGUILayout.FloatField(
            new GUIContent("Wall Thickness", "Thickness of the wall around the top."), p.wallThickness);
        float wallHeight = EditorGUILayout.FloatField(
            new GUIContent("Wall Height", "How far the wall around the top stands above the floor."), p.wallHeight);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Tower", EditorStyles.miniBoldLabel);
        var towerKind = LevelDesigner.DrawTowerKindField(p.towerKind);
        bool columnDownstream  = p.columnDownstream;
        bool towerOnDownstream = p.towerOnDownstream;
        bool columnUpstream    = p.columnUpstream;
        bool towerOnUpstream   = p.towerOnUpstream;
        if (free)
        {
            const string tip = "A round column on the block's back corner at its {0} end, centred in the wall's " +
                               "corner and running all the way down.";
            LevelDesigner.DrawOutpostColumnRow("Right Column", "", ref columnDownstream, ref towerOnDownstream,
                                               string.Format(tip, "Right"));
            LevelDesigner.DrawOutpostColumnRow("Left Column",  "", ref columnUpstream,   ref towerOnUpstream,
                                               string.Format(tip, "Left"));
        }
        else
        {
            LevelDesigner.DrawOutpostColumnRow("Downstream Column", "down", ref columnDownstream, ref towerOnDownstream);
            LevelDesigner.DrawOutpostColumnRow("Upstream Column",   "up",   ref columnUpstream,   ref towerOnUpstream);
        }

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
                new GUIContent("Offset Along", free
                    ? "Moves the tower along the block from the floor's centre — toward its Right end when positive."
                    : "Moves the tower along the river from the floor's centre."),
                p.towerOffset.x);
            offsetAway = EditorGUILayout.FloatField(
                new GUIContent("Offset Away", free
                    ? "Moves the tower toward the Back face from the floor's centre."
                    : "Moves the tower away from the river from the floor's centre."),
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
                p.turretPreset, LevelDesigner.TurretPresetFolder, "Turret Tower",
                () => { var made = CreateInstance<TurretTowerPreset>(); made.CopyFrom(p.turret); return made; },
                made => Commit("New Turret Tower Preset", () => { p.turretPreset = made; p.turret = made.Build(); }));
            if (turretPreset != p.turretPreset && turretPreset != null) turret = turretPreset.Build();
            if (turretPreset == null) NoPresetNote("turret");
        }
        else
        {
            towerPreset = DrawPresetLink(
                new GUIContent("Tower Preset", "The lollipop tower standing on this outpost — its sizes are set in the preset."),
                p.towerPreset, LevelDesigner.LollipopPresetFolder, "Lollipop Tower",
                () => { var made = CreateInstance<LollipopTowerPreset>(); made.CopyFrom(p.tower); return made; },
                made => Commit("New Lollipop Tower Preset", () => { p.towerPreset = made; p.tower = made.Build(); }));
            if (towerPreset != p.towerPreset && towerPreset != null) tower = towerPreset.Build();
            if (towerPreset == null) NoPresetNote("tower");
        }

        float towerScale = EditorGUILayout.FloatField(
            new GUIContent("Placement Scale", "Scales the whole tower on every outpost using this preset."),
            p.towerScale);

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
                p.towerScale        = Mathf.Max(0.001f, towerScale);
            });

        DrawOutpostPortholes(p);
        DrawOutpostCarvings(p);
    }

    // The faces' names on a freestanding structure, in the saved faces' order.
    private static readonly GUIContent[] FreestandingCarvingFaces =
        { new("Front"), new("Back"), new("Left End"), new("Right End") };
    private static readonly GUIContent[] FreestandingPortholeFaces = { new("Front"), new("Back") };

    // The carvings on the block's outside faces, each with its own settings, added and removed here.
    private void DrawOutpostCarvings(InstallationOutpostPreset p)
    {
        bool free = Freestanding(p);
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Carvings", EditorStyles.miniBoldLabel);

        var library = CarvingCore.Library(make: false);

        var list = p.carvings ?? new List<LevelSelectDesignerData.DesignerOutpostCarving>();
        int remove = -1;
        for (int i = 0; i < list.Count; i++)
        {
            var c = list[i];
            if (c == null) continue;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.BeginHorizontal();
            bool enabled = EditorGUILayout.ToggleLeft(
                new GUIContent($"Carving {i + 1}", "Whether the carving is on. Kept when off, so its settings come back."),
                c.enabled);
            if (GUILayout.Button("Remove", GUILayout.Width(64))) remove = i;
            EditorGUILayout.EndHorizontal();

            var face = c.face;
            var v = new CarvingCore.Rows
            {
                name = c.carvingName, height = c.height, offsetAlong = c.offsetAlong,
                scale = c.scale, rotation = c.rotation, strength = c.strength,
            };
            using (new EditorGUI.DisabledScope(!enabled))
            {
                if (free)
                    CarvingCore.DrawRows(ref v, library,
                        // Same saved faces: River Face = Front, Upstream End = Left End, Downstream End = Right End.
                        () => face = (LevelSelectDesignerData.OutpostCarvingFace)EditorGUILayout.Popup(
                            new GUIContent("Face", "Which outside face it is on: the front, the back, or the left or " +
                                                   "right end."),
                            (int)face, FreestandingCarvingFaces),
                        "How high the carving's middle is above the ground under the structure's centre.",
                        "Moves the carving across its face from the middle — on the front and back toward the Right " +
                        "end when positive; on the ends toward the Back.");
                else
                    CarvingCore.DrawRows(ref v, library,
                        () => face = (LevelSelectDesignerData.OutpostCarvingFace)EditorGUILayout.EnumPopup(
                            new GUIContent("Face", "Which outside face it is on: toward the river, the back, or the end up " +
                                                   "or down the path the way it was drawn."),
                            face),
                        "How high the carving's middle is above the river run's rim top.",
                        "Moves the carving across its face from the middle — on the river and back faces down the path " +
                        "the way it was drawn when positive; on the ends away from the river.");
            }

            if (EditorGUI.EndChangeCheck())
                Commit("Edit Outpost Carving", () =>
                {
                    c.enabled     = enabled;
                    c.carvingName = v.name ?? "";
                    c.face        = face;
                    c.height      = v.height;
                    c.offsetAlong = v.offsetAlong;
                    c.scale       = Mathf.Max(0.0001f, v.scale);
                    c.rotation    = v.rotation;
                    c.strength    = Mathf.Max(0f, v.strength);
                });
            EditorGUILayout.EndVertical();
        }

        if (remove >= 0)
            Commit("Remove Outpost Carving", () => p.carvings.RemoveAt(remove));

        if (GUILayout.Button("Add Carving"))
            Commit("Add Outpost Carving", () =>
            {
                p.carvings ??= new List<LevelSelectDesignerData.DesignerOutpostCarving>();
                p.carvings.Add(new LevelSelectDesignerData.DesignerOutpostCarving());
            });
    }

    // The round holes bored into the block, each with its own settings, added and removed here.
    private void DrawOutpostPortholes(InstallationOutpostPreset p)
    {
        bool free = Freestanding(p);
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Portholes", EditorStyles.miniBoldLabel);

        var list = p.portholes ?? new List<LevelSelectDesignerData.DesignerOutpostPorthole>();
        int remove = -1;
        for (int i = 0; i < list.Count; i++)
        {
            var h = list[i];
            if (h == null) continue;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();

            EditorGUILayout.BeginHorizontal();
            bool enabled = EditorGUILayout.ToggleLeft(
                new GUIContent($"Porthole {i + 1}", "Whether the porthole is on. Kept when off, so its settings come back."),
                h.enabled);
            if (GUILayout.Button("Remove", GUILayout.Width(64))) remove = i;
            EditorGUILayout.EndHorizontal();

            var   face        = h.face;
            float radius      = h.radius, height = h.height, offsetAlong = h.offsetAlong, boreDepth = h.boreDepth;
            using (new EditorGUI.DisabledScope(!enabled))
            {
                face = free
                    // Same saved faces: River Face = Front.
                    ? (LevelSelectDesignerData.OutpostPortholeFace)EditorGUILayout.Popup(
                        new GUIContent("Face", "Which face it is bored into: the front, or the back."),
                        (int)h.face, FreestandingPortholeFaces)
                    : (LevelSelectDesignerData.OutpostPortholeFace)EditorGUILayout.EnumPopup(
                        new GUIContent("Face", "Which face it is bored into: the one toward the river, or the back face."),
                        h.face);
                radius = EditorGUILayout.FloatField(
                    new GUIContent("Radius", "The porthole's radius. Kept small enough to fit in the block under its floor."),
                    h.radius);
                height = EditorGUILayout.FloatField(
                    new GUIContent("Height", (free
                        ? "How high the porthole's centre is above the ground under the structure's centre."
                        : "How high the porthole's centre is above the river run's rim top.") +
                        " Kept so the hole stays in the block under its floor."),
                    h.height);
                offsetAlong = EditorGUILayout.FloatField(
                    new GUIContent("Offset Along", free
                        ? "Moves the porthole along the block from its middle — toward its Right end when positive."
                        : "Moves the porthole along the block from its middle — down the path the way it was drawn " +
                          "when positive."),
                    h.offsetAlong);
                boreDepth = EditorGUILayout.FloatField(
                    new GUIContent("Bore Depth", "How far it is bored in from its face. As deep as the block or more " +
                                                 "goes right through and out of the other face."),
                    h.boreDepth);
            }

            if (EditorGUI.EndChangeCheck())
                Commit("Edit Outpost Porthole", () =>
                {
                    h.enabled     = enabled;
                    h.face        = face;
                    h.radius      = Mathf.Max(0f, radius);
                    h.height      = height;
                    h.offsetAlong = offsetAlong;
                    h.boreDepth   = Mathf.Max(0.001f, boreDepth);
                });
            EditorGUILayout.EndVertical();
        }

        if (remove >= 0)
            Commit("Remove Outpost Porthole", () => p.portholes.RemoveAt(remove));

        if (GUILayout.Button("Add Porthole"))
            Commit("Add Outpost Porthole", () =>
            {
                p.portholes ??= new List<LevelSelectDesignerData.DesignerOutpostPorthole>();
                p.portholes.Add(new LevelSelectDesignerData.DesignerOutpostPorthole());
            });
    }

    private static void NoPresetNote(string what)
        => EditorGUILayout.LabelField($"No {what} preset — New saves the {what} this preset already has as one.",
                                      EditorStyles.wordWrappedMiniLabel);

    // ─────────────────────────────────────────────
    // THE PRESET ROW
    // ─────────────────────────────────────────────

    /// <summary>
    /// The old name of the core preset row, <see cref="DesignerCore.DrawPresetRow{T}"/>, which
    /// every preset slot draws. Kept so code written against it goes on working.
    /// </summary>
    public static T DrawPresetLink<T>(GUIContent label, T current, string folder, string what,
                                      System.Func<T> makeFromCurrent, System.Action<T> onCreated)
        where T : ScriptableObject
        => DesignerCore.DrawPresetRow(label, current, folder, what, makeFromCurrent, onCreated);

    /// <summary>True for the kinds of preset this window has a page for (see <see cref="PresetEditing"/>).</summary>
    internal static bool Edits(ScriptableObject preset) => preset is InstallationOutpostPreset
        or LollipopTowerPreset or TurretTowerPreset or SoulJuiceTankPreset or SoulFishBowlPreset
        or NomKabarTreePreset or BlobStructurePreset or FreestandingStructurePreset or LakeIslandPreset
        or WallPreset or PipePreset or BridgePreset or ArchwayPreset or RimWallPreset or RimNodePreset or ArenaDoorPreset
        or RippleAreaPreset or BoatDesignPreset or PowerWarpPreset or EffectsPreset or LightingZonePreset
        or PortholeLightRayPreset;
}
