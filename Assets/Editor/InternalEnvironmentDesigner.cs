using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The Interior Designer: the interior levels' designer, where water is everything and the pieces
/// stand in it. Draw the walls round the water and drop pieces in it on the map, then GENERATE
/// bakes the lot into the open scene — no LevelSpawner. PLAYTEST generates and plays.
///
/// It sits in the designers' shared frame (DesignerCore/DesignerCore.cs) as the Level Select
/// Designer does: GENERATE, PLAYTEST and whatever is selected on the left, the map in the middle,
/// the level's own settings on the right.
///
/// The map is looked at from above the way the Level Select Designer's is. Middle-drag or
/// Space+drag pans, the scroll wheel zooms, F frames everything.
///
/// Tools:
///   Select ▾     the designers' shared Select tool: click to pick, Shift+click to add or take
///                away, drag to move what's picked, D duplicates, Delete removes. Pipe Select under
///                its arrow picks and moves whole pipes.
///   Add ▾        Walls and Pipes (click to lay nodes; Enter, Esc or a double-click finishes;
///                right-click a node to delete it), Freestanding Structure, Outpost, Whirlpool, Fish
///                Bowl Tower (click to drop one).
///   Boat Start   click where the boat starts; its heading is in the panel.
///
/// The pieces are Level Select's: the same walls, blocks, columns, outposts, lollipop towers and
/// soul fish bowls, built by the same builders, so an interior matches the world outside.
/// </summary>
public partial class InternalEnvironmentDesigner : DesignerCore
{
    [MenuItem("Tools/Level Design/Internal Environment Designer", false, 102)]
    public static void Open() => GetWindow<InternalEnvironmentDesigner>("Internal Environment Designer");

    private const string K_DataPath = "InteriorDesigner_DataPath";
    private const string K_Zoom     = "InteriorDesigner_Zoom";
    private const string K_ViewX    = "InteriorDesigner_ViewX";
    private const string K_ViewZ    = "InteriorDesigner_ViewZ";

    protected override string LeftPanelWidthKey  => "InteriorDesigner_LeftW";
    protected override string RightPanelWidthKey => "InteriorDesigner_RightW";

    // The interior's own scene, for the designers' shared scene link (DesignerCore/SceneCoreModule.cs).
    protected override string LinkedScenePath
    {
        get => _data != null ? _data.targetScenePath : null;
        set
        {
            if (_data == null) return;
            Undo.RecordObject(_data, "Link Scene");
            _data.targetScenePath = value;
            EditorUtility.SetDirty(_data);
            AssetDatabase.SaveAssetIfDirty(_data);
            _so?.Update();
        }
    }

    /// <summary>Where interior scenes live, and the scene New copies for each new interior.</summary>
    private const string ScenesDir     = "Assets/Scenes/Interiors";
    private const string TemplateScene = ScenesDir + "/InteriorTemplate.unity";

    private InteriorDesignerData _data;
    private SerializedObject     _so;

    // ─────────────────────────────────────────────
    // TOOLS
    // ─────────────────────────────────────────────

    private enum Tool { Select, PipeSelect, Walls, Pipes, Structure, Outpost, Whirlpool, FishBowl, BoatStart }

    private Tool _tool = Tool.Select;

    // A tool picked from the Add menu, switched to on the next GUI pass — the menu's callback runs
    // outside OnGUI, and switching tool lets go of focus, which only works inside it.
    private Tool? _pendingTool;

    private static readonly (Tool tool, string label, string shortLabel)[] AddTools =
    {
        (Tool.Walls,     "Walls",                  "Walls"),
        (Tool.Pipes,     "Pipes",                  "Pipes"),
        (Tool.Structure, "Freestanding Structure", "Structure"),
        (Tool.Outpost,   "Outpost",                "Outpost"),
        (Tool.Whirlpool, "Whirlpool",              "Whirlpool"),
        (Tool.FishBowl,  "Fish Bowl Tower",        "Fish Bowl"),
    };

    // ─────────────────────────────────────────────
    // SELECTION
    // ─────────────────────────────────────────────

    private enum Piece { None, Wall, Pipe, Structure, Outpost, Whirlpool, FishBowl, BoatStart }

    // The one the panel shows — the last picked.
    private Piece  _selPiece = Piece.None;
    private string _selId;
    private int    _selNode = -1;   // a wall's or pipe's node, when one is selected

    // Everything picked with it, and dragging it all by one offset, is the designers' shared
    // Select tool's (DesignerCore/SelectCoreModule.cs) — the kinds it picks are in the
    // InternalEnvironmentDesigner.Select partial.

    /// <summary>Shows one thing in the panel and picks it alone. Nothing lets go of everything.</summary>
    private void Select(Piece piece, string id, int node = -1)
    {
        ShowPiece(piece, id, node);
        if (piece == Piece.None) ClearPicked();
        else                     PickAlone(KindOf(piece, node), PickIdOf(piece, id, node));
    }

    private void ClearSelection() => Select(Piece.None, null);

    /// <summary>Shows one thing in the panel without touching what is picked.</summary>
    private void ShowPiece(Piece piece, string id, int node = -1)
    {
        if (piece == Piece.None && _selPiece != Piece.None) SelectUndoDbgNote("ShowPiece(None)");   // [SelectUndoDbg] temporary
        _selPiece = piece;
        _selId    = id;
        _selNode  = node;
        SyncWallSelection();
        SyncPipeSelection();
        GUIUtility.keyboardControl = 0;
        Repaint();
    }

    // The shared wall tool's selection follows the interior's: the wall (and node) shown, or none.
    private void SyncWallSelection()
    {
        _selectedWallId   = _selPiece == Piece.Wall ? _selId   : null;
        _selectedWallNode = _selPiece == Piece.Wall ? _selNode : -1;
    }

    // The shared pipe tool's the same way (a support picked in the Pipes tool stays its own).
    private void SyncPipeSelection()
    {
        if (_selPiece == Piece.Pipe)
        {
            if (_selectedPipeId != _selId || _selectedPipeNode != _selNode) _selectedPipeSupport = -1;
            _selectedPipeId   = _selId;
            _selectedPipeNode = _selNode;
        }
        else
        {
            _selectedPipeId      = null;
            _selectedPipeNode    = -1;
            _selectedPipeSupport = -1;
        }
    }

    /// <summary>True when the piece (or the wall's or pipe's node) is shown or picked — drawn picked on the map.</summary>
    private bool PieceHighlighted(Piece piece, string id, int node = -1)
        => (_selPiece == piece && _selId == id && _selNode == node) ||
           IsPicked(KindOf(piece, node), PickIdOf(piece, id, node));

    // ─────────────────────────────────────────────
    // VIEW
    // ─────────────────────────────────────────────

    // The view itself — _viewCenter, _zoom, panning, the map's rect and focus — is the designers'
    // shared one (DesignerCore/MapCoreModule.cs).
    protected override string ViewCenterXKey => K_ViewX;
    protected override string ViewCenterZKey => K_ViewZ;
    protected override string ZoomKey        => K_Zoom;

    private Vector2 _leftScroll;
    private Vector2 _rightScroll;
    private bool    _foldWater      = true;
    private bool    _foldLook       = true;
    private bool    _foldCamera;
    private bool    _foldBoatStart;
    private bool    _foldWhirlpools;
    private bool    _foldPieces     = true;
    private bool    _foldProcGen;
    private bool    _foldComplexity;

    /// <summary>A map point (world X and Z, as the interior's pieces store them) on the map.</summary>
    private Vector2 MapToCanvas(Vector2 xz) => WorldToCanvas(new Vector3(xz.x, 0f, xz.y));

    // ─────────────────────────────────────────────
    // LIFETIME
    // ─────────────────────────────────────────────

    private void OnEnable()
    {
        LoadViewPrefs(12f);
        LoadPanelWidths(260f, 280f);

        string path = EditorPrefs.GetString(K_DataPath, "");
        if (!string.IsNullOrEmpty(path)) SetData(AssetDatabase.LoadAssetAtPath<InteriorDesignerData>(path));

        Undo.undoRedoPerformed += OnUndoRedo;
        LevelSelectPresetEditorWindow.PresetEdited += OnPresetEdited;
    }

    private void OnDisable()
    {
        SaveViewPrefs();
        Undo.undoRedoPerformed -= OnUndoRedo;
        LevelSelectPresetEditorWindow.PresetEdited -= OnPresetEdited;
        FlushTowerRebuilds();
    }

    private void OnUndoRedo()
    {
        SelectUndoDbgOnUndo();   // [SelectUndoDbg] temporary
        _so?.Update();
        // An edit still waiting to rebuild was just undone (or redone) along with its mesh.
        DropTowerRebuilds();
        Repaint();
    }

    // ─────────────────────────────────────────────
    // FOR THE SHARED CORE
    // ─────────────────────────────────────────────

    protected override Object DesignData => _data;

    protected override void MarkDirty()
    {
        if (_data != null) EditorUtility.SetDirty(_data);
    }

    protected override Material StoneMaterial => _data != null ? _data.stoneMaterial : null;

    // Procedural Generation > Complexity (DesignerCore/ComplexityCoreModule.cs). Every kind
    // rebuilds live (InternalEnvironmentDesigner.LiveRebuild.cs, RebuildForComplexity).
    protected override GeneratedMeshComplexity Complexity => _data != null ? _data.complexity : null;
    protected override ComplexityKind ComplexityKinds =>
        ComplexityKind.Walls | ComplexityKind.Pipes | ComplexityKind.LollipopTowers |
        ComplexityKind.RoundStructures | ComplexityKind.Outposts | ComplexityKind.SoulFishBowls;

    protected override LevelSelectPosterLibrary PosterLibrary
    {
        get => _data != null ? _data.posterLibrary : null;
        set { if (_data != null) _data.posterLibrary = value; }
    }

    protected override RiverRunShadingSettings StructureShading =>
        _data != null && _data.structurePreset != null ? _data.structurePreset.runShading : null;

    // The stone's look, while the designer is open, so the scene shows it as the game will.
    private void OnInspectorUpdate()
    {
        // Only while its own scene is open — with a Level Select world open, that world's look stands.
        if (_data != null && !EditorApplication.isPlaying && LinkedSceneIsOpen)
            InteriorDataController.PushStoneLook(_data.structurePreset);

        UseComplexity();
        CheckLiveRebuilds();   // pieces only GENERATE used to build, built again as they change
    }

    private void SetData(InteriorDesignerData data)
    {
        if (_isDrawingWall) FinishDrawingWall();
        if (_isDrawingPipe) FinishDrawingPipe();
        _data = data;
        _so   = data != null ? new SerializedObject(data) : null;
        ClearSelection();
        EditorPrefs.SetString(K_DataPath, data != null ? AssetDatabase.GetAssetPath(data) : "");
    }

    /// <summary>Records the data for undo before a change made from the map.</summary>
    private void RecordData(string what)
    {
        Undo.RecordObject(_data, what);
        EditorUtility.SetDirty(_data);
    }

    // ─────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────

    private void OnGUI()
    {
        if (_data == null) _so = null;   // the asset was deleted
        if (_so != null) _so.Update();

        DrawFrame();

        if (_so != null && _so.ApplyModifiedProperties()) Repaint();
    }

    // ─────────────────────────────────────────────
    // BARS
    // ─────────────────────────────────────────────

    protected override void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);

        var picked = (InteriorDesignerData)EditorGUILayout.ObjectField(_data, typeof(InteriorDesignerData), false, GUILayout.Width(220f));
        if (picked != _data) SetData(picked);

        // The interior's scene and Open Scene — the designers' shared scene link.
        if (_data != null) DrawSceneLinkControls();

        GUILayout.Space(6f);
        if (GUILayout.Button(new GUIContent("New", "Make a new interior: its designer data, and its own scene copied from " +
                                                   "the interior template scene."), EditorStyles.toolbarButton, GUILayout.Width(36f)))
            NewData();

        GUILayout.FlexibleSpace();

        GUI.enabled = _data != null;
        if (GUILayout.Button(new GUIContent("Frame All", "Fit everything on the map in view (F)."), EditorStyles.toolbarButton, GUILayout.Width(64f)))
            FrameAll();
        GUI.enabled = true;

        EditorGUILayout.EndHorizontal();
    }

    protected override void DrawModeBar()
    {
        if (_pendingTool.HasValue && Event.current.type == EventType.Layout)
        {
            SetTool(_pendingTool.Value);
            _pendingTool = null;
        }

        BeginModeBar();
        GUI.enabled = _data != null;

        DrawSelectButton();   // Select ▾ Pipe Select — the designers' shared Select tool

        GUILayout.Space(6f);
        DrawAddMenu();

        if (GUILayout.Toggle(_tool == Tool.BoatStart, new GUIContent("Boat Start", "Click on the map where the boat starts."),
                             EditorStyles.toolbarButton, GUILayout.Width(72f)) && _tool != Tool.BoatStart)
            SetTool(Tool.BoatStart);

        GUI.enabled = true;
        GUILayout.FlexibleSpace();

        // The same settings window as the Level Select Designer's — one set of settings for both.
        if (GUILayout.Button(new GUIContent("Settings", "The designers' settings — shared with the Level Designer."),
                             EditorStyles.toolbarButton, GUILayout.Width(64f)))
            LevelSelectDesignerSettingsWindow.Open();
        EditorGUILayout.EndHorizontal();
    }

    /// <summary>The Add dropdown: every tool that puts something on the map. Reads "Add: Walls" while one is on.</summary>
    private void DrawAddMenu()
    {
        int active = System.Array.FindIndex(AddTools, a => a.tool == _tool);
        var label  = new GUIContent(active >= 0 ? $"Add: {AddTools[active].shortLabel}" : "Add",
                                    "Put something in the interior — walls, structures, outposts, whirlpools, fish bowl towers.");

        Rect rect = GUILayoutUtility.GetRect(label, EditorStyles.toolbarDropDown, GUILayout.MinWidth(70f));
        var  prev = GUI.backgroundColor;
        if (active >= 0) GUI.backgroundColor = new Color(0.55f, 0.8f, 1f);
        bool open = EditorGUI.DropdownButton(rect, label, FocusType.Passive, EditorStyles.toolbarDropDown);
        GUI.backgroundColor = prev;
        if (!open) return;

        var menu = new GenericMenu();
        foreach (var add in AddTools)
        {
            var tool = add.tool;
            menu.AddItem(new GUIContent(add.label), _tool == tool, () => { _pendingTool = tool; Repaint(); });
        }
        menu.DropDown(rect);
    }

    private void SetTool(Tool tool)
    {
        if (tool == _tool) return;
        if (_isDrawingWall) FinishDrawingWall();
        if (_isDrawingPipe) FinishDrawingPipe();
        ClearPicked();   // what the Select tool picked goes with it (the panel keeps what it shows)
        _tool = tool;
        GUIUtility.keyboardControl = 0;
        Repaint();
    }

    // ─────────────────────────────────────────────
    // PANELS
    // ─────────────────────────────────────────────

    /// <summary>GENERATE and PLAYTEST pinned at the top, then whatever is selected.</summary>
    protected override void DrawLeftPanel()
    {
        BeginPanel(_leftPanelWidth);
        EditorGUIUtility.labelWidth = Mathf.Max(90f, _leftPanelWidth * 0.45f);

        if (_data == null)
        {
            EditorGUILayout.HelpBox("Pick an interior in the toolbar, or make one with New.", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        DrawGenerateBlock();
        var sep = GUILayoutUtility.GetRect(0f, 1f, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(sep, new Color(0.12f, 0.12f, 0.12f, 1f));

        _leftScroll = BeginSelectionScroll(_leftScroll);
        EditorGUILayout.Space(4f);
        if (_tool == Tool.PipeSelect) DrawPipeSelectList();   // Pipe Select shows only the pipes it has picked
        else                          DrawSelectedPanel();
        EndSelectionScroll(_leftScroll);
        EditorGUILayout.EndVertical();
    }

    /// <summary>
    /// GENERATE and PLAYTEST — only while this interior's own scene is the open one, so the interior
    /// is never built into a Level Select world or another interior's scene.
    /// </summary>
    private void DrawGenerateBlock()
    {
        EditorGUILayout.Space(4f);

        // GENERATE, amber while changes held by Lock Generate are waiting, and the lock beside it —
        // the designers' shared GENERATE row (DesignerCore), which also greys it, saying why, while
        // the interior's own scene isn't the open one.
        bool canBuild = DrawGenerateRow(true, "GENERATE", "Bake the interior into its scene.",
                        () => EditorApplication.delayCall += () => { if (_data != null) Generate(); });

        var prev = GUI.backgroundColor;
        GUI.enabled = canBuild;
        GUI.backgroundColor = canBuild ? new Color(0.55f, 0.8f, 1f) : Color.gray;
        if (GUILayout.Button(new GUIContent("PLAYTEST", "GENERATE, then play the interior's scene."), GUILayout.Height(26f)))
            EditorApplication.delayCall += () => { if (_data != null) Playtest(); };

        GUI.enabled = true;
        GUI.backgroundColor = prev;

        // The pinned feedback line — copied, pasted...
        if (!string.IsNullOrEmpty(_consoleStatusMsg))
            EditorGUILayout.LabelField(_consoleStatusMsg, EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(4f);
    }

    /// <summary>The level's own settings, each in its section, then every piece in it.</summary>
    protected override void DrawRightPanel()
    {
        BeginPanel(_rightPanelWidth);
        EditorGUIUtility.labelWidth = Mathf.Max(90f, _rightPanelWidth * 0.45f);
        _rightScroll = EditorGUILayout.BeginScrollView(_rightScroll);

        if (_data != null)
        {
            EditorGUILayout.Space(4f);
            DrawEventsSection();
            DrawSetupSubFoldout(ref _foldDeploy, "Scene Deploy", DrawSceneDeploy);
            DrawSetupSubFoldout(ref _foldWater, "Water", () =>
            {
                Field(_so, "waterlineY");
                Field(_so, "depthBelowWater");
                PresetField<WavePreset>(_so.FindProperty("wavePreset"), WavePresetFolder, "Wave", "Interior|wavePreset");
                if (_data.OuterWall == null)
                    EditorGUILayout.HelpBox("Tick Outer Wall on one wall — the water is sized to it.", MessageType.Info);
            });
            DrawSetupSubFoldout(ref _foldLook, "Look", () =>
            {
                Field(_so, "stoneMaterial");
                Field(_so, "outpostMaterial");
                PresetField<LevelSelectRiverStructurePreset>(_so.FindProperty("structurePreset"),
                    LevelSelectRiverPresetLibrary.StructureFolder, "River Structure", "Interior|structurePreset");
            });
            DrawSetupSubFoldout(ref _foldCamera, "Camera", () => Field(_so, "cameraProfile"));
            DrawSetupSubFoldout(ref _foldBoatStart, "Boat Start", () =>
            {
                Field(_so, "boatStart");
                Field(_so, "boatHeading");
            });
            DrawSetupSubFoldout(ref _foldWhirlpools, "Whirlpools", () =>
            {
                Field(_so, "whirlpoolDepth");
                Field(_so, "whirlpoolSwirl");
            });
            DrawSetupSubFoldout(ref _foldPieces, "Pieces", DrawPieceLists);
            DrawSetupSubFoldout(ref _foldProcGen, "Procedural Generation", () =>
                DrawSetupSubFoldout(ref _foldComplexity, "Complexity", DrawComplexitySection));
        }

        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    // ─────────────────────────────────────────────
    // MAP
    // ─────────────────────────────────────────────

    /// <summary>
    /// The map, in the designers' shared map view: its space and scrollbars laid out, events read
    /// in window space, then drawn clipped to the map so nothing shows over the panels.
    /// </summary>
    protected override void DrawCanvas()
    {
        bool showBars = LayoutCanvas(out Rect fullRect);
        DrawCanvasBackground();
        if (_canvasRect.width < 10f) return;

        // The ◎ Show in Scene button in the corner takes its click before the map does.
        if (_data != null && !HandleShowInSceneButton(Event.current)) HandleCanvasEvents(Event.current);

        var absolute = BeginCanvasClip();
        if (Event.current.type == EventType.Repaint)
        {
            DrawCanvasGrid();
            Handles.BeginGUI();
            DrawMap();
            Handles.EndGUI();
        }
        EndCanvasClip(absolute);

        if (_data != null) DrawShowInSceneButton();   // ◎ — the picked thing in the Scene view
        DrawSelectBox();                              // the Select tool's box, while one is dragged

        if (showBars) DrawCanvasScrollbars(fullRect);
    }

    /// <summary>Everything placed, with a margin — what the scrollbars reach.</summary>
    protected override Rect CanvasContentBounds()
    {
        const float margin = 20f;
        if (_data == null) return new Rect(-margin, -margin, margin * 2f, margin * 2f);

        var pts = PiecePositions();
        Vector2 min = pts[0], max = pts[0];
        foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
        return new Rect(min.x - margin, min.y - margin, (max.x - min.x) + margin * 2f, (max.y - min.y) + margin * 2f);
    }

    // ─────────────────────────────────────────────
    // CANVAS INPUT
    // ─────────────────────────────────────────────

    private void HandleCanvasEvents(Event e)
    {
        bool inCanvas = _canvasRect.Contains(e.mousePosition);
        bool typing   = GUIUtility.keyboardControl != 0;

        // The map takes keyboard focus when clicked, and Space is held for panning — shared core.
        HandleCanvasFocus(e, inCanvas);
        HandleSpaceKey(e, inCanvas);

        if (e.type == EventType.KeyDown && !typing && _canvasFocused)
        {
            switch (e.keyCode)
            {
                case KeyCode.Delete:
                case KeyCode.Backspace:
                    // The Walls and Pipes tools take away the node or support picked in them; every
                    // other tool removes what the panel shows, the way the Select tool does.
                    if (_tool == Tool.Walls)
                    {
                        DeleteSelectedWallPart();
                        if (SelectedWall == null) ClearSelection();
                        else                      Select(Piece.Wall, _selectedWallId, _selectedWallNode);
                        e.Use();
                    }
                    else if (_tool == Tool.Pipes)
                    {
                        DeleteSelectedPipePart();
                        if (SelectedPipe == null) ClearSelection();
                        e.Use();
                    }
                    else if (DeleteShownPick(ActiveSelectTool)) { _so?.Update(); e.Use(); }
                    break;
                case KeyCode.D:
                    if (_tool != Tool.Walls && _tool != Tool.Pipes && DuplicateShownPick(ActiveSelectTool))
                    {
                        _so?.Update();
                        e.Use();
                    }
                    break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.Escape:
                    if      (_isDrawingWall) { FinishDrawingWall(); e.Use(); }
                    else if (_isDrawingPipe) { FinishDrawingPipe(); e.Use(); }
                    break;
                case KeyCode.F:
                    FrameAll(); e.Use(); break;
            }
        }
        if (!inCanvas && !_canvasFocused && !IsSelectDragging && !_isDraggingWall && !_isDraggingPipe && !_isPanning) return;

        // Space + left-drag or middle-drag pans, the scroll wheel zooms — shared core, with the
        // Invert Pan settings the Level Select Designer uses.
        HandlePanAndZoom(e, inCanvas);
        ShowPanCursor(inCanvas);
        if (_spaceHeld || _isPanning) return;

        // A drag the shared Select tool started — the Boat Start and Add tools pick and drag
        // through it too, so it's carried on whichever tool is on.
        if (HandleSelectDrags(e))
        {
            if (e.type == EventType.Used) _so?.Update();
            return;
        }

        // A wall or pipe node held in its own tool, carried on even off the map.
        bool dragEvent = e.type == EventType.MouseDrag || e.type == EventType.MouseUp;
        if (dragEvent && _isDraggingWall && _tool == Tool.Walls) { HandleWallNodeDrag(e); return; }
        if (dragEvent && _isDraggingPipe && _tool == Tool.Pipes) { HandlePipeDrag(e);     return; }

        if (!inCanvas && !IsSelectDragging) return;   // a Select box carries on off the map

        switch (_tool)
        {
            case Tool.Select:
            case Tool.PipeSelect: HandleSelectTool(e);    break;   // the designers' shared Select tool
            case Tool.Walls:      HandleWallMode(e);      break;
            case Tool.Pipes:      HandlePipeMode(e);      break;
            case Tool.BoatStart:  HandleBoatStartTool(e); break;
            default:              HandlePlaceTool(e);     break;
        }
        if (e.type == EventType.Used) _so?.Update();
    }

    private void HandleBoatStartTool(Event e)
    {
        if (e.type != EventType.MouseDown || e.button != 0) return;
        RecordData("Set Boat Start");
        _data.boatStart = CanvasToWorld2D(e.mousePosition);
        Select(Piece.BoatStart, null);
        BeginPickedDrag(e.mousePosition);
        e.Use();
    }

    /// <summary>Freestanding Structure, Outpost, Whirlpool, Fish Bowl Tower: click one to pick it, click empty water to drop one.</summary>
    private void HandlePlaceTool(Event e)
    {
        if (e.type != EventType.MouseDown || e.button != 0) return;

        Piece kind = _tool switch
        {
            Tool.Structure => Piece.Structure,
            Tool.Outpost   => Piece.Outpost,
            Tool.Whirlpool => Piece.Whirlpool,
            _              => Piece.FishBowl,
        };

        // One of the tool's own kind under the mouse is picked and dragged, through the shared Select tool.
        string hit = SelectVariants[0].KindNamed(KindOf(kind))?.Find?.Invoke(e.mousePosition);
        if (hit != null)
        {
            Select(kind, hit);
            BeginPickedDrag(e.mousePosition);
            e.Use();
            return;
        }

        Vector2 at = CanvasToWorld2D(e.mousePosition);
        RecordData("Add");
        switch (kind)
        {
            case Piece.Structure:
            {
                var s = new InteriorStructure { structureId = _data.NewId("Structure"), positionXZ = at };
                _data.structures.Add(s);
                Select(Piece.Structure, s.structureId);
                break;
            }
            case Piece.Outpost:
            {
                var o = new InteriorOutpost { outpostId = _data.NewId("Outpost"), positionXZ = at };
                _data.outposts.Add(o);
                Select(Piece.Outpost, o.outpostId);
                break;
            }
            case Piece.Whirlpool:
            {
                if (_data.whirlpools.Count >= InteriorDesignerData.MaxWhirlpools)
                {
                    ShowNotification(new GUIContent($"The water shows {InteriorDesignerData.MaxWhirlpools} whirlpools at most."));
                    break;
                }
                var w = new InteriorWhirlpool { whirlpoolId = _data.NewId("Whirlpool"), positionXZ = at };
                _data.whirlpools.Add(w);
                Select(Piece.Whirlpool, w.whirlpoolId);
                break;
            }
            default:
            {
                var f = new InteriorFishBowl { fishBowlId = _data.NewId("FishBowl"), positionXZ = at };
                _data.fishBowls.Add(f);
                Select(Piece.FishBowl, f.fishBowlId);
                break;
            }
        }
        _so.Update();
        e.Use();
    }

    /// <summary>Where everything placed stands on the map, the boat's start first.</summary>
    private List<Vector2> PiecePositions()
    {
        var pts = new List<Vector2> { _data.boatStart };
        foreach (var w in _data.walls)      if (w != null) foreach (var n in w.nodes) pts.Add(n.positionXZ);
        foreach (var p in _data.pipes)      if (p != null) foreach (var n in p.nodes) pts.Add(n.positionXZ);
        foreach (var s in _data.structures) if (s != null) pts.Add(s.positionXZ);
        foreach (var o in _data.outposts)   if (o != null) pts.Add(o.positionXZ);
        foreach (var w in _data.whirlpools) if (w != null) pts.Add(w.positionXZ);
        foreach (var f in _data.fishBowls)  if (f != null) pts.Add(f.positionXZ);
        return pts;
    }

    private void FrameAll()
    {
        if (_data == null) return;
        var pts = PiecePositions();

        Vector2 min = pts[0], max = pts[0];
        foreach (var p in pts) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }

        _viewCenter = (min + max) * 0.5f;
        Vector2 size = max - min + Vector2.one * 4f;
        _zoom = Mathf.Clamp(Mathf.Min(_canvasRect.width / size.x, _canvasRect.height / size.y), 0.5f, 400f);
        SaveViewPrefs();
        Repaint();
    }

    // ─────────────────────────────────────────────
    // CANVAS DRAWING
    // ─────────────────────────────────────────────

    // The map's background and grid are the shared core's (MapBackground, DrawCanvasGrid).
    private static readonly Color WaterFill  = new Color(0.35f, 0.5f, 0.65f, 0.12f);
    private static readonly Color WaterEdge  = new Color(0.45f, 0.65f, 0.85f, 0.6f);
    private static readonly Color StoneFill  = new Color(0.62f, 0.62f, 0.62f, 0.85f);
    private static readonly Color Picked     = new Color(1f, 0.8f, 0.25f, 1f);
    private static readonly Color NodeDot    = new Color(0.95f, 0.95f, 0.95f, 1f);

    private void DrawMap()
    {
        if (_data == null)
        {
            GUI.Label(new Rect(_canvasRect.x + 12f, _canvasRect.y + 12f, 400f, 20f),
                      "Pick or make an Interior Designer Data in the panel.", EditorStyles.whiteLabel);
            return;
        }

        DrawWater();
        foreach (var w in _data.whirlpools) if (w != null) DrawWhirlpool(w);
        DrawWalls();   // the shared wall tool's map drawing
        foreach (var s in _data.structures) if (s != null) DrawStructure(s);
        foreach (var o in _data.outposts)   if (o != null) DrawOutpost(o);
        foreach (var f in _data.fishBowls)  if (f != null) DrawFishBowl(f);
        // The shared pipe tool's map drawing, and the shared interact reaches read off the scene — at
        // their Level Select Settings > Gizmo Visibility opacity, as on the Level Designer's map.
        DrawLayer(LevelSelectDesignerSettings.ShowPipes, LevelSelectDesignerSettings.PipeOpacity, DrawPipes);
        DrawLayer(LevelSelectDesignerSettings.ShowInteractReach && LinkedSceneIsOpen,
                  LevelSelectDesignerSettings.InteractReachOpacity, DrawInteractReaches);
        DrawBoatStart();

        string hint = _tool switch
        {
            Tool.Walls     => _isDrawingWall ? "Click to lay nodes — Enter, Esc or double-click finishes." : "Click to start a wall. Right-click a node to delete it.",
            Tool.Pipes     => _isDrawingPipe ? "Click to lay nodes — Enter, Esc or double-click finishes."
                                             : "Click to start a pipe — Shift+click a pipe to add a support — drag to move — right-click/Delete to remove — D duplicates the picked pipe",
            Tool.BoatStart => "Click where the boat starts.",
            Tool.Select or Tool.PipeSelect => ActiveSelectTool?.Hint ?? "",
            _              => "Click to drop one — click one to pick it, drag to move — D duplicates — Delete removes",
        };
        GUI.Label(new Rect(_canvasRect.x + 8f, _canvasRect.yMax - 20f, _canvasRect.width - 16f, 18f), hint, EditorStyles.whiteMiniLabel);
    }

    private void DrawWater()
    {
        if (!WaterFromOuterWall(out var centre, out float width, out float radius)) return;

        float h = width * 0.5f;
        var square = new Vector3[]
        {
            MapToCanvas(centre + new Vector2(-h, -h)), MapToCanvas(centre + new Vector2(h, -h)),
            MapToCanvas(centre + new Vector2(h, h)),   MapToCanvas(centre + new Vector2(-h, h)),
        };
        Handles.color = WaterFill;
        Handles.DrawAAConvexPolygon(square);
        Ring(centre, radius, 2f, WaterEdge);
    }

    private void DrawWhirlpool(InteriorWhirlpool w)
    {
        bool picked = PieceHighlighted(Piece.Whirlpool, w.whirlpoolId);
        Color c = picked ? Picked : new Color(0.55f, 0.75f, 0.95f, 0.8f);
        Ring(w.positionXZ, w.radius, 2f, c);
        Ring(w.positionXZ, w.radius * 0.5f, 1.5f, new Color(c.r, c.g, c.b, 0.5f));
        Dot(w.positionXZ, 4f, c);
    }

    private void DrawStructure(InteriorStructure s)
    {
        bool picked = PieceHighlighted(Piece.Structure, s.structureId);
        if (s.IsRound)
        {
            Handles.color = StoneFill;
            Handles.DrawSolidDisc(MapToCanvas(s.positionXZ), Vector3.forward, s.radius * _zoom);
            if (picked) Ring(s.positionXZ, s.radius, 2.5f, Picked);
        }
        else
        {
            var corners = TurnedRect(s.positionXZ, s.turn, s.width, s.depth);
            Handles.color = StoneFill;
            Handles.DrawAAConvexPolygon(corners);
            if (picked) Outline(corners, 2.5f, Picked);
        }
        if (s.top == InteriorStructureTop.LollipopTower) Dot(s.positionXZ, 4f, NodeDot);
    }

    private void DrawOutpost(InteriorOutpost o)
    {
        bool picked = PieceHighlighted(Piece.Outpost, o.outpostId);
        Vector2 size = OutpostSize(o);
        var corners = TurnedRect(o.positionXZ, o.turn, size.x, size.y);
        Handles.color = new Color(0.5f, 0.5f, 0.52f, 0.85f);
        Handles.DrawAAConvexPolygon(corners);
        Outline(corners, picked ? 2.5f : 1.5f, picked ? Picked : NodeDot);
        if (o.preset == null)
            GUI.Label(new Rect(MapToCanvas(o.positionXZ) + new Vector2(6f, -8f), new Vector2(120f, 16f)), "no preset", EditorStyles.whiteMiniLabel);
    }

    private void DrawFishBowl(InteriorFishBowl f)
    {
        bool picked = PieceHighlighted(Piece.FishBowl, f.fishBowlId);
        float r = FishBowlRadius(f);
        Handles.color = StoneFill;
        Handles.DrawSolidDisc(MapToCanvas(f.positionXZ), Vector3.forward, r * _zoom);
        Ring(f.positionXZ, r * 0.75f, 1.5f, new Color(0.45f, 0.65f, 0.85f, 0.9f));
        if (picked) Ring(f.positionXZ, r, 2.5f, Picked);
    }

    private void DrawBoatStart()
    {
        bool picked = PieceHighlighted(Piece.BoatStart, null);
        float   rad = _data.boatHeading * Mathf.Deg2Rad;
        Vector2 fwd = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
        Vector2 side = new Vector2(fwd.y, -fwd.x);
        float   len = 12f / _zoom;
        Vector2 p = _data.boatStart;
        var tri = new Vector3[]
        {
            MapToCanvas(p + fwd * len), MapToCanvas(p - fwd * len * 0.6f + side * len * 0.6f),
            MapToCanvas(p - fwd * len * 0.6f - side * len * 0.6f),
        };
        Handles.color = picked ? Picked : new Color(0.4f, 0.9f, 0.5f, 1f);
        Handles.DrawAAConvexPolygon(tri);
    }

    // ── Drawing helpers ──

    /// <summary>A circle of the given world radius as a thick line.</summary>
    private void Ring(Vector2 centre, float radius, float width, Color colour)
    {
        const int steps = 48;
        var pts = new Vector3[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            pts[i] = MapToCanvas(centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius);
        }
        Handles.color = colour;
        Handles.DrawAAPolyLine(width, pts);
    }

    /// <summary>A dot of a fixed size on screen.</summary>
    private void Dot(Vector2 at, float pixels, Color colour)
    {
        Handles.color = colour;
        Handles.DrawSolidDisc(MapToCanvas(at), Vector3.forward, pixels);
    }

    private void Outline(Vector3[] corners, float width, Color colour)
    {
        var pts = new Vector3[corners.Length + 1];
        corners.CopyTo(pts, 0);
        pts[corners.Length] = corners[0];
        Handles.color = colour;
        Handles.DrawAAPolyLine(width, pts);
    }

    /// <summary>A width × depth rectangle centred on <paramref name="centre"/>, turned clockwise seen from above.</summary>
    private Vector3[] TurnedRect(Vector2 centre, float turn, float width, float depth)
    {
        var rot = Quaternion.Euler(0f, turn, 0f);
        float hw = width * 0.5f, hd = depth * 0.5f;
        Vector2 Corner(float x, float z)
        {
            Vector3 o = rot * new Vector3(x, 0f, z);
            return centre + new Vector2(o.x, o.z);
        }
        return new Vector3[]
        {
            MapToCanvas(Corner(-hw, -hd)), MapToCanvas(Corner(hw, -hd)),
            MapToCanvas(Corner(hw, hd)),   MapToCanvas(Corner(-hw, hd)),
        };
    }

    private static bool InsideTurnedRect(Vector2 p, Vector2 centre, float turn, float width, float depth)
    {
        Vector3 local = Quaternion.Euler(0f, -turn, 0f) * new Vector3(p.x - centre.x, 0f, p.y - centre.y);
        return Mathf.Abs(local.x) <= width * 0.5f && Mathf.Abs(local.z) <= depth * 0.5f;
    }

    private static bool InsideStructure(InteriorStructure s, Vector2 p)
        => s.IsRound ? Vector2.Distance(p, s.positionXZ) <= s.radius
                     : InsideTurnedRect(p, s.positionXZ, s.turn, s.width, s.depth);

    private static bool InsideOutpost(InteriorOutpost o, Vector2 p)
    {
        Vector2 size = OutpostSize(o);
        return InsideTurnedRect(p, o.positionXZ, o.turn, size.x, size.y);
    }

    /// <summary>An outpost's footprint at its scale — its preset's width and depth.</summary>
    private static Vector2 OutpostSize(InteriorOutpost o)
        => o.preset != null ? new Vector2(o.preset.width, o.preset.depth) * o.scale : Vector2.one * o.scale;

    private static float FishBowlRadius(InteriorFishBowl f)
        => (f.preset != null && f.preset.tower != null ? f.preset.tower.bowlRadius : 0.6f) * f.scale;

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    /// <summary>
    /// Where every interior's designer data lives, beside the Level Select worlds' own folder
    /// (Assets/ScriptsData/DataScripts/LevelSelectWorldData).
    /// </summary>
    private const string DataDir = "Assets/ScriptsData/DataScripts/InteriorData";

    /// <summary>
    /// A new interior's designer data. The save box opens in the interiors' folder (made if it isn't
    /// there yet) with the next free name filled in, so a plain Save puts it where it belongs.
    /// </summary>
    private void NewData()
    {
        EnsureFolder(DataDir);
        string suggested = System.IO.Path.GetFileNameWithoutExtension(
            AssetDatabase.GenerateUniqueAssetPath($"{DataDir}/Interior.asset"));

        string path = EditorUtility.SaveFilePanelInProject("New Interior", suggested, "asset",
                                                           "Where to save the new interior's designer data.", DataDir);
        if (string.IsNullOrEmpty(path)) return;
        var data = CreateInstance<InteriorDesignerData>();

        // Its own scene, copied from the interior template and named after it — the way a new
        // Level Select world gets its scene.
        string sceneName = System.IO.Path.GetFileNameWithoutExtension(path);
        data.targetScenePath = CopySceneFromTemplate(TemplateScene, ScenesDir, sceneName, "InteriorDesigner");

        AssetDatabase.CreateAsset(data, path);
        AssetDatabase.SaveAssets();
        SetData(data);

        if (string.IsNullOrEmpty(data.targetScenePath))
            ShowNotification(new GUIContent($"No interior template scene yet ({TemplateScene}) — " +
                                             "link a scene in the toolbar."));
        else OpenLinkedScene();
    }

    private void DrawPieceLists()
    {
        void Row(string label, bool on, System.Action pick)
        {
            if (GUILayout.Toggle(on, label, EditorStyles.miniButton) && !on) pick();
        }

        EditorGUI.indentLevel++;
        foreach (var w in _data.walls)
            if (w != null) Row($"{(w.wallId == _data.outerWallId ? "Outer " : "")}Wall {_data.walls.IndexOf(w) + 1}  ({w.nodes.Count} nodes)",
                               _selPiece == Piece.Wall && _selId == w.wallId, () => Select(Piece.Wall, w.wallId));
        foreach (var p in _data.pipes)
            if (p != null) Row($"Pipe {_data.pipes.IndexOf(p) + 1}  ({p.nodes.Count} nodes)",
                               _selPiece == Piece.Pipe && _selId == p.pipeId, () => Select(Piece.Pipe, p.pipeId));
        foreach (var s in _data.structures)
            if (s != null) Row($"Structure  {s.structureId}", _selPiece == Piece.Structure && _selId == s.structureId,
                               () => Select(Piece.Structure, s.structureId));
        foreach (var o in _data.outposts)
            if (o != null) Row($"Outpost  {o.outpostId}", _selPiece == Piece.Outpost && _selId == o.outpostId,
                               () => Select(Piece.Outpost, o.outpostId));
        foreach (var w in _data.whirlpools)
            if (w != null) Row($"Whirlpool  {w.whirlpoolId}", _selPiece == Piece.Whirlpool && _selId == w.whirlpoolId,
                               () => Select(Piece.Whirlpool, w.whirlpoolId));
        foreach (var f in _data.fishBowls)
            if (f != null) Row($"Fish Bowl Tower  {f.fishBowlId}", _selPiece == Piece.FishBowl && _selId == f.fishBowlId,
                               () => Select(Piece.FishBowl, f.fishBowlId));
        EditorGUI.indentLevel--;
    }

    private void DrawSelectedPanel()
    {
        DrawPickedNote();   // "3 picked — ..." (the shared Select tool)

        // Several of one kind picked: a change below goes to them all (GroupEditCoreModule.cs).
        // The fields write through _so, so it's applied before the change is looked for.
        BeginGroupEdit();
        DrawSelectedPieceProps();
        if (_so != null && _so.ApplyModifiedProperties()) Repaint();
        EndGroupEdit();
        _so?.Update();
    }

    private void DrawSelectedPieceProps()
    {
        switch (_selPiece)
        {
            case Piece.Wall:
                if (SelectedWall == null) { ClearSelection(); break; }
                DrawSelectedWallProps();   // the shared wall tool's panel
                break;
            case Piece.Pipe:
                if (SelectedPipe == null) { ClearSelection(); break; }
                DrawSelectedPipeProps();   // the shared pipe tool's panel
                break;
            case Piece.Structure: DrawStructurePanel(); break;
            case Piece.Outpost:   DrawListPanel("outposts",   _data.outposts.FindIndex(o => o != null && o.outpostId == _selId),     "Outpost",
                                                "positionXZ", "turn", "preset", "scale", "fogRepel"); break;
            case Piece.Whirlpool: DrawListPanel("whirlpools", _data.whirlpools.FindIndex(w => w != null && w.whirlpoolId == _selId), "Whirlpool",
                                                "positionXZ", "radius"); break;
            case Piece.FishBowl:  DrawListPanel("fishBowls",  _data.fishBowls.FindIndex(f => f != null && f.fishBowlId == _selId),   "Fish Bowl Tower",
                                                "positionXZ", "preset", "scale", "fogRepel"); break;
            case Piece.BoatStart:
                SelectionHeading("Boat Start");
                Field(_so, "boatStart");
                Field(_so, "boatHeading");
                break;
            default:
                EditorGUILayout.HelpBox("Nothing selected.", MessageType.None);
                break;
        }
    }

    private void DrawListPanel(string list, int index, string title, params string[] fields)
    {
        if (index < 0) { ClearSelection(); return; }
        SelectionHeading(title);
        var item = _so.FindProperty(list).GetArrayElementAtIndex(index);
        foreach (var f in fields)
        {
            // Fog Repeller: every placed piece's tick (DesignerCore), under the same name.
            if (f != "preset") { Field(item, f, f == "fogRepel" ? FogRepelLabel.text : null); continue; }

            // The piece's preset — the core preset row.
            var p   = item.FindPropertyRelative(f);
            var key = "Interior|" + list + "|" + _selId;
            if (list == "fishBowls")
                PresetField<SoulFishBowlPreset>(p, LevelDesigner.SoulFishBowlPresetFolder, "Soul Fish Bowl",
                                                key, PickedFieldMixed(f));
            else
                PresetField<InstallationOutpostPreset>(p, LevelDesigner.OutpostPresetFolder, "Outpost",
                                                       key, PickedFieldMixed(f));
        }
        if (GUILayout.Button("Delete")) EditorApplication.delayCall += () => { DeleteSelection(); Repaint(); };
    }

    private void DrawStructurePanel()
    {
        int index = _data.structures.FindIndex(s => s != null && s.structureId == _selId);
        if (index < 0) { ClearSelection(); return; }
        var s    = _data.structures[index];
        var item = _so.FindProperty("structures").GetArrayElementAtIndex(index);

        SelectionHeading("Freestanding Structure");
        Field(item, "positionXZ");
        Field(item, "shape");
        if (s.IsRound) Field(item, "radius");
        else { Field(item, "width"); Field(item, "depth"); }
        Field(item, "height");
        Field(item, "turn");
        Field(item, "top");
        if (s.top == InteriorStructureTop.LollipopTower)
        {
            PresetField<LollipopTowerPreset>(item.FindPropertyRelative("towerPreset"), LollipopPresetFolder,
                "Lollipop Tower", "Interior|structureTower|" + s.structureId, PickedFieldMixed("towerPreset"));
            Field(item, "towerScale");
        }
        Field(item, "fogRepel", FogRepelLabel.text);   // every placed piece's tick (DesignerCore)
        if (GUILayout.Button("Delete")) EditorApplication.delayCall += () => { DeleteSelection(); Repaint(); };
    }

    // Where the Wave Effects Tuner keeps its presets.
    private const string WavePresetFolder = "Assets/ScriptsData/DataScripts/WavePreset";

    /// <summary>
    /// A preset field — the core preset row (pick, Edit, New), written through the property so Undo
    /// and group edits go as for any other field. New copies the preset in it (a fresh one with none).
    /// <paramref name="key"/> names this one field, so a New comes back to it.
    /// </summary>
    private void PresetField<T>(SerializedProperty p, string folder, string what, string key, bool mixed = false)
        where T : ScriptableObject
    {
        if (p == null) return;
        var current = p.objectReferenceValue as T;

        bool wasMixed = EditorGUI.showMixedValue;
        EditorGUI.showMixedValue = mixed;
        var picked = DrawPresetRow(new GUIContent(p.displayName, p.tooltip), current, folder, what,
                                   () => CopyOfPreset(current), key: key);
        EditorGUI.showMixedValue = wasMixed;

        if (picked != current) p.objectReferenceValue = picked;
    }

    private static void Field(SerializedObject so, string name)
    {
        var p = so.FindProperty(name);
        if (p != null) EditorGUILayout.PropertyField(p, true);
    }

    private void Field(SerializedProperty parent, string name, string label = null)
    {
        var p = parent.FindPropertyRelative(name);
        if (p == null) return;
        // "—" while the picked ones of this kind don't agree on it.
        bool mixed = EditorGUI.showMixedValue;
        EditorGUI.showMixedValue = PickedFieldMixed(name);
        if (label != null) EditorGUILayout.PropertyField(p, new GUIContent(label, p.tooltip), true);
        else               EditorGUILayout.PropertyField(p, true);
        EditorGUI.showMixedValue = mixed;
    }
}

#endif
