using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A Lake Island Preset's Paint mode: its painted maps (<see cref="LakeIsland.maps"/>) painted
/// straight onto the islands wearing it, in the Scene view, with the Landscape Maps Tuner's brush
/// (<see cref="LandscapePaintBrush"/> — the same maths, rows and settings, per tab):
///   Height   black = Low, white = High, metres above the island's Height — the ground's shape
///            (it replaced the hill points: Archive/LakeIslandHillPoints/)
///   Noise    white = full rocky noise, pushing by Noise Height
///   Texture  Red, Blue and Yellow, worn as the Landscape Tuner's Red, Blue and Yellow variants
///
/// The maps lie in the preset's own space, round the island's middle at Scale 1 and no Turn, so
/// every island wearing the preset wears the same painting, turned and scaled with it; a stroke on
/// any of them paints them all. A Texture stroke shows on the islands as it is drawn (Apply Live
/// on, not Locked), through their <see cref="LakeIslandTextureMap"/>; a Height or Noise stroke
/// changes the ground's mesh, so the islands rebuild when the pen lifts. Every stroke is handed
/// over as an edit when the pen lifts.
///
/// While Paint is on, the open map is laid over the islands (LandscapeMapsOverlay.shader, Scene
/// view only, this window in front) with the brush ring; Show Map hides it, leaving the ground as
/// it will look. The shape and point handles step aside while painting. The Texture map shows on
/// Landscape Natural lakes only (a Structural lake's islands are stone); only their islands take
/// the brush.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    [SerializeField] private bool _islandPaint;   // Paint mode on

    private const string K_IslandPaintTab     = "LSD_IslandPaint_Tab";

    /// <summary>Show Map: the open map over the islands while Paint is on — shared with the Landscape Maps Tuner.</summary>
    private static bool IslandPaintShowMap
    {
        get => LandscapePaintBrush.ShowMap;
        set => LandscapePaintBrush.ShowMap = value;
    }

    /// <summary>0 Height, 1 Noise, 2 Texture.</summary>
    private static int IslandPaintTab
    {
        get => Mathf.Clamp(EditorPrefs.GetInt(K_IslandPaintTab, LandscapePaintBrush.HeightTab), 0, 2);
        set => EditorPrefs.SetInt(K_IslandPaintTab, Mathf.Clamp(value, 0, 2));
    }

    private static LandscapePaintBrush.Settings IslandBrush => LandscapePaintBrush.For(IslandPaintTab);

    private static readonly int IslandPaintHint = "LakeIslandPaintBrush".GetHashCode();

    private bool    _ipBrushOn;          // the mouse is over a paintable island
    private LevelSelectDesignerData.DesignerLakeIsland _ipBrushIsland;
    private Vector2 _ipBrushLocal;       // where on it, in the preset's own space
    private Vector2 _ipBrushWorld;       // and on the map (world XZ), for the ring
    private bool    _ipPicking;          // eye dropper armed
    private bool    _ipIsPicking;        // eye dropper held down
    private bool    _ipPainting;
    private int     _ipUndoGroup;
    private Vector2 _ipLastLocal;
    private LevelSelectDesignerData.DesignerLakeIsland _ipLastIsland;
    private SceneView _ipStrokeView;
    private float[][] _ipStrokeStartPaint;   // Texture Draw: the colours as the stroke found them
    private float[]   _ipStrokeCover;        // and the most cover each cell has had this stroke
    private bool[]    _ipStrokeTouched;      // Lower / Higher: the cells this stroke has stepped
    private float[]   _ipStrokeStartCells;   // Height Draw / Lower / Higher with Softness: the greys as the stroke found them
    private float[]   _ipStrokeCellCover;    // and the most cover each cell has had this stroke

    private Material              _ipOverlayMaterial;
    private Texture2D             _ipOverlay;
    private Color32[]             _ipOverlayPixels;
    private bool                  _ipOverlayDirty = true;
    private int                   _ipOverlayTab   = -1;
    private MaterialPropertyBlock _ipBlock;

    private bool IslandPainting => _islandPaint && _working is LakeIslandPreset;

    /// <summary>The copy's maps, ready to paint (a legacy Texture map upgraded, old hills carried over).</summary>
    private static LandscapeMaps IslandMaps(LakeIslandPreset p)
    {
        p.island ??= LakeIsland.CodeDefault();
        p.island.CarryOverHills();
        p.island.maps ??= LakeIsland.NewMaps();
        p.island.maps.UpgradeTexture();
        return p.island.maps;
    }

    /// <summary>The open tab's grid (the Texture map's Red: its three share their size and area).</summary>
    private static LandscapeMapGrid IslandGrid(LandscapeMaps maps, int tab) => tab switch
    {
        LandscapePaintBrush.HeightTab => maps.height,
        LandscapePaintBrush.NoiseTab  => maps.noise,
        _                             => maps.paintRed,
    };

    /// <summary>The grids a tab's size, area and strokes go to: one, or the Texture map's three together.</summary>
    private static LandscapeMapGrid[] IslandGrids(LandscapeMaps maps, int tab)
        => tab == LandscapePaintBrush.TextureTab ? maps.PaintGrids : new[] { IslandGrid(maps, tab) };

    private void EnableIslandPaint()
    {
        RenderPipelineManager.beginCameraRendering += DrawIslandPaintOverlay;
        Undo.undoRedoPerformed += OnIslandPaintUndo;
    }

    private void DisableIslandPaint()
    {
        RenderPipelineManager.beginCameraRendering -= DrawIslandPaintOverlay;
        Undo.undoRedoPerformed -= OnIslandPaintUndo;
        _ipPainting = _ipIsPicking = false;
        if (_ipOverlay != null) DestroyImmediate(_ipOverlay);
        _ipOverlay = null;
        if (_ipOverlayMaterial != null) DestroyImmediate(_ipOverlayMaterial);
        _ipOverlayMaterial = null;
        _ipOverlayDirty    = true;
    }

    // An undone (or redone) stroke: the islands wear the copy as it is now.
    private void OnIslandPaintUndo()
    {
        if (_working is not LakeIslandPreset) return;
        _ipOverlayDirty = true;
        if (_applyLive && _showingWorking && !_generateLock.Hold()) ShowWorking();
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private void DrawIslandPaintPanel(LakeIslandPreset p)
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Painted Maps", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            bool paint = GUILayout.Toggle(_islandPaint, new GUIContent("Paint",
                "Paint the islands wearing this preset in the Scene view: their Height, Noise and Texture maps."),
                EditorStyles.miniButtonLeft);
            if (paint != _islandPaint)
            {
                _islandPaint = paint;
                if (!paint) _ipPicking = false;
                SceneView.RepaintAll();
            }
            using (new EditorGUI.DisabledScope(!_islandPaint))
            {
                bool show = GUILayout.Toggle(IslandPaintShowMap, new GUIContent("Show Map",
                    LandscapePaintBrush.ShowMapTip + " Shared with the Landscape Maps Tuner."),
                    EditorStyles.miniButtonRight);
                if (show != IslandPaintShowMap) IslandPaintShowMap = show;
            }
        }

        if (!_islandPaint) return;

        int tab = GUILayout.Toolbar(IslandPaintTab, LandscapePaintBrush.Tabs);
        if (tab != IslandPaintTab)
        {
            IslandPaintTab = tab;
            _ipPicking      = false;
            _ipOverlayDirty = true;
            SceneView.RepaintAll();
        }

        var maps = IslandMaps(p);
        var grid = IslandGrid(maps, tab);

        EditorGUI.BeginChangeCheck();
        int density = EditorGUILayout.DelayedIntField(
            new GUIContent("Grid Density", "Cells across this painted map. Changing it stretches what is painted to fit."),
            grid.density);
        if (EditorGUI.EndChangeCheck())
        {
            density = Mathf.Clamp(density, 1, LandscapeMaps.MaxCells);
            Commit("Island Map Density", () =>
            {
                foreach (var g in IslandGrids(IslandMaps(p), tab))
                {
                    g.density = density;
                    if (g.HasArea && !g.IsEmpty) g.Resize(g.area.width, g.area.height);
                }
            });
            _ipOverlayDirty = true;
            SceneView.RepaintAll();
        }

        if (tab == LandscapePaintBrush.HeightTab)
        {
            EditorGUI.BeginChangeCheck();
            float low  = EditorGUILayout.FloatField(new GUIContent("Low",
                "Metres above the island's Height where the map is black (Overall Scale scales it)."), maps.low);
            // Delayed: the painting is re-mapped once the new High is typed (Enter), not on every key.
            float high = EditorGUILayout.DelayedFloatField(new GUIContent("High",
                "Metres above the island's Height where the map is white (Overall Scale scales it). " +
                LandscapePaintBrush.KeepGroundHighTip), maps.high);
            if (EditorGUI.EndChangeCheck())
            {
                Commit("Island Height Map", () =>
                {
                    var m = IslandMaps(p);
                    if (high != m.high) high = LandscapePaintBrush.KeepGroundForNewHigh(m, high);
                    m.low  = low;
                    m.high = high;
                });
                _ipOverlayDirty = true;   // the greys under the brush moved
                SceneView.RepaintAll();
            }
        }
        else if (tab == LandscapePaintBrush.NoiseTab)
        {
            EditorGUI.BeginChangeCheck();
            float noiseHeight = EditorGUILayout.FloatField(new GUIContent("Noise Height",
                "How far full (white) rocky noise pushes the ground, in metres (Overall Scale scales it)."), maps.noiseHeight);
            if (EditorGUI.EndChangeCheck())
                Commit("Island Noise Map", () => IslandMaps(p).noiseHeight = noiseHeight);
        }

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        var brush = IslandBrush;
        if (LandscapePaintBrush.DrawPanel(brush, ref _ipPicking,
                "Eye dropper: click (or drag) on an island to take the colour from the painting, then carry on drawing.",
                tab == LandscapePaintBrush.HeightTab ? "Black = Low, white = High." : "Black = smooth, white = full rocky noise."))
            SceneView.RepaintAll();

        string hint = brush.Mode switch
        {
            1 when brush.Texture => "Drag over the edges of painted areas to feather them. Go over again, or with a bigger brush, to feather further.",
            1 => "Drag over painted cells to blur them into even slopes.",
            2 => "Each stroke darkens the cells it crosses by Lower By.",
            3 => "Each stroke lightens the cells it crosses by Higher By.",
            _ when _ipPicking    => "Click on an island in the Scene view to take the colour from the painting.",
            _ when brush.Texture => "Click and drag on an island in the Scene view to paint. Erase takes it back to the Lake Islands variant.",
            _ => "Click and drag on an island in the Scene view to paint. The islands rebuild when you lift the pen.",
        };
        EditorGUILayout.LabelField(hint + " Every island wearing this preset wears the same painting.",
                                   EditorStyles.wordWrappedMiniLabel);

        if (!brush.Texture)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Whole Map", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(grid.IsEmpty))
            {
                float amount = EditorGUILayout.Slider(
                    new GUIContent("Amount", "How much Lower All / Raise All darkens or lightens every cell: 1 is black to white."),
                    brush.WholeAmount, 0f, 1f);
                if (amount != brush.WholeAmount) brush.WholeAmount = amount;

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Lower All", "Darkens every cell of this map by Amount.")))
                        ShiftIslandMap(p, tab, -brush.WholeAmount);
                    if (GUILayout.Button(new GUIContent("Raise All", "Lightens every cell of this map by Amount.")))
                        ShiftIslandMap(p, tab, brush.WholeAmount);
                }
            }
        }

        if (LevelDesigner.PaintableIslands(_preset as LakeIslandPreset).Count == 0)
            EditorGUILayout.HelpBox("No generated island on a Landscape Natural lake wears this preset — nothing to paint " +
                                    "on. (A Structural lake's islands are stone.)", MessageType.Info);
    }

    /// <summary>Moves every cell of a grey map by <paramref name="delta"/>, clamped 0–1.</summary>
    private void ShiftIslandMap(LakeIslandPreset p, int tab, float delta)
    {
        if (delta == 0f || IslandGrid(IslandMaps(p), tab).IsEmpty) return;
        Commit(delta < 0f ? "Lower All Island Map" : "Raise All Island Map", () =>
        {
            var g = IslandGrid(IslandMaps(p), tab);
            for (int i = 0; i < g.cells.Length; i++) g.cells[i] = Mathf.Clamp01(g.cells[i] + delta);
        });
        _ipOverlayDirty = true;
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────

    private void HandleIslandPaint(SceneView view, LakeIslandPreset p)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        LandscapePaintBrush.SizeKeys(IslandBrush, this);   // [ ] brush size

        var  e   = Event.current;
        int  id  = GUIUtility.GetControlID(IslandPaintHint, FocusType.Passive);
        bool hot = GUIUtility.hotControl == id;

        // A stroke the Scene view lost hold of (Escape, a window taking the mouse) still ends.
        if (!hot && view == _ipStrokeView && (_ipPainting || _ipIsPicking) && e.type == EventType.Layout)
            FinishIslandStroke(p);

        switch (e.GetTypeForControl(id))
        {
            case EventType.Layout:
                // Clicks on the islands come here rather than selecting what is under them.
                if (_ipBrushOn || hot) HandleUtility.AddDefaultControl(id);
                break;

            case EventType.MouseMove:
                if (AimIslandBrush(e.mousePosition)) view.Repaint();
                break;

            case EventType.MouseDown:
                if (e.button != 0 || e.alt) break;
                AimIslandBrush(e.mousePosition);
                if (!_ipBrushOn || HandleUtility.nearestControl != id) break;

                GUIUtility.hotControl = id;
                _ipStrokeView         = view;
                if (_ipPicking && IslandBrush.Mode == 0)
                {
                    _ipIsPicking = true;
                    PickIslandColour(p);
                }
                else BeginIslandStroke(p);
                e.Use();
                break;

            case EventType.MouseDrag:
                if (!hot) break;
                AimIslandBrush(e.mousePosition);
                if (_ipIsPicking)
                {
                    if (_ipBrushOn) PickIslandColour(p);
                }
                else if (_ipPainting && _ipBrushOn)
                {
                    // A new island part way through starts the line again there.
                    Vector2 from = _ipBrushIsland == _ipLastIsland ? _ipLastLocal : _ipBrushLocal;
                    PaintIslandStroke(p, from, _ipBrushLocal);
                    _ipLastLocal  = _ipBrushLocal;
                    _ipLastIsland = _ipBrushIsland;
                }
                view.Repaint();
                e.Use();
                break;

            case EventType.MouseUp:
                if (!hot || e.button != 0) break;
                GUIUtility.hotControl = 0;
                FinishIslandStroke(p);
                e.Use();
                break;

            case EventType.MouseLeaveWindow:
                if (!hot && _ipBrushOn) { _ipBrushOn = false; view.Repaint(); }
                break;
        }
    }

    /// <summary>Puts the brush where the mouse meets an island's ground; true when that moved it.</summary>
    private bool AimIslandBrush(Vector2 mouse)
    {
        bool    was   = _ipBrushOn;
        Vector2 wasAt = _ipBrushWorld;
        var     ray   = HandleUtility.GUIPointToWorldRay(mouse);

        _ipBrushOn = false;
        float best = float.MaxValue;
        foreach (var (island, ground) in LevelDesigner.PaintableIslands(_preset as LakeIslandPreset))
        {
            var filter   = ground.GetComponent<MeshFilter>();
            var renderer = ground.GetComponent<Renderer>();
            if (filter == null || filter.sharedMesh == null) continue;
            if (renderer != null && (!renderer.bounds.IntersectRay(ray, out float reach) || reach > best)) continue;
            if (!LandscapePaintBrush.RayToMesh(ray, filter.sharedMesh, ground.transform.localToWorldMatrix, out var at)) continue;

            float dist = Vector3.Distance(ray.origin, at);
            if (dist >= best) continue;
            best           = dist;
            _ipBrushOn     = true;
            _ipBrushIsland = island;
            _ipBrushWorld  = new Vector2(at.x, at.z);
            _ipBrushLocal  = island.ToLocal(_ipBrushWorld);
        }
        return was != _ipBrushOn || (_ipBrushOn && wasAt != _ipBrushWorld);
    }

    private void BeginIslandStroke(LakeIslandPreset p)
    {
        Undo.IncrementCurrentGroup();
        _ipUndoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Paint Island Map");

        _ipPainting         = true;
        _ipStrokeStartPaint = null;   // the cover starts again from what is painted now
        _ipStrokeCover      = null;
        _ipStrokeTouched    = null;   // and every cell may be stepped again
        _ipStrokeStartCells = null;   // and Height's soft cover starts again
        _ipStrokeCellCover  = null;
        _ipLastLocal        = _ipBrushLocal;
        _ipLastIsland       = _ipBrushIsland;
        PaintIslandStroke(p, _ipBrushLocal, _ipBrushLocal);
    }

    private void FinishIslandStroke(LakeIslandPreset p)
    {
        if (_ipIsPicking)
        {
            _ipIsPicking = false;
            _ipPicking   = false;
            Repaint();
            SceneView.RepaintAll();
            return;
        }
        if (!_ipPainting) return;
        _ipPainting = false;
        Undo.CollapseUndoOperations(_ipUndoGroup);

        // Handed over as an edit: the islands' own settings take it (Apply Live), as any edit here —
        // a Height or Noise stroke rebuilds them, a Texture stroke only re-hands their maps.
        Commit("Paint Island Map", () => { });
        _saveReminder?.Edited();
        Repaint();
    }

    /// <summary>
    /// The open tab's cells, laid over the island the first time (<see cref="LakeIsland.MapArea"/>);
    /// grown (never stretched) to take in <paramref name="cover"/>.
    /// </summary>
    private static void EnsureIslandGrids(LandscapeMaps maps, LakeIsland s, int tab, Rect cover)
    {
        var grids = IslandGrids(maps, tab);
        var first = grids[0];
        if (first.IsEmpty || !first.HasArea)
        {
            var area = s.MapArea();
            first.density = Mathf.Clamp(first.density, 1, LandscapeMaps.MaxCells);
            first.area    = area;
            first.cells   = new float[0];
            first.cellsX  = first.cellsZ = 0;
            first.Resize(area.width, area.height);
        }
        foreach (var g in grids)
        {
            if (g == first || (!g.IsEmpty && g.cells.Length == first.cells.Length)) continue;
            // A Texture colour missing beside the others: blank, the same shape.
            g.density = first.density;
            g.cellsX  = first.cellsX;
            g.cellsZ  = first.cellsZ;
            g.area    = first.area;
            g.cells   = new float[first.cells.Length];
        }
        foreach (var g in grids) g.GrowToCover(cover);
    }

    /// <summary>Paints the brush along the line from <paramref name="from"/> to <paramref name="to"/> (the preset's own space).</summary>
    private void PaintIslandStroke(LakeIslandPreset p, Vector2 from, Vector2 to)
    {
        Undo.RecordObject(_working, "Paint Island Map");
        int   tab   = IslandPaintTab;
        var   brush = LandscapePaintBrush.For(tab);
        var   maps  = IslandMaps(p);
        var   grid  = IslandGrid(maps, tab);

        float radius = brush.Size * 0.5f;   // in cells
        float cellW  = grid.IsEmpty || !grid.HasArea
            ? p.island.MapArea().width / Mathf.Max(1, grid.density)
            : grid.area.width / grid.cellsX;
        float reach  = (radius + 1f) * cellW;
        var   cover  = Rect.MinMaxRect(Mathf.Min(from.x, to.x) - reach, Mathf.Min(from.y, to.y) - reach,
                                       Mathf.Max(from.x, to.x) + reach, Mathf.Max(from.y, to.y) + reach);
        int cellsBefore = grid.cells?.Length ?? 0;
        EnsureIslandGrids(maps, p.island, tab, cover);
        bool grew = cellsBefore != grid.cells.Length;
        var  area = grid.area;
        cellW = area.width / grid.cellsX;

        int mode = brush.Mode;
        if (brush.Texture && mode == 0 && (_ipStrokeCover == null || _ipStrokeCover.Length != grid.cells.Length || grew))
        {
            // (A grown map starts the stroke's cover again: its cells have moved.)
            var paint = maps.PaintGrids;
            _ipStrokeStartPaint = new float[paint.Length][];
            for (int i = 0; i < paint.Length; i++) _ipStrokeStartPaint[i] = (float[])paint[i].cells.Clone();
            _ipStrokeCover = new float[grid.cells.Length];
        }
        if (mode >= 2 && (_ipStrokeTouched == null || _ipStrokeTouched.Length != grid.cells.Length || grew))
            _ipStrokeTouched = new bool[grid.cells.Length];

        float colour   = brush.Colour;
        int   drawMode = brush.DrawMode;
        float opacity  = brush.Opacity;
        float softness = brush.Softness;
        float strength = brush.BlendStrength;
        float step1    = brush.StepAmount;

        float heightSoftness = tab == LandscapePaintBrush.HeightTab ? softness : 0f;   // every Height mode
        if (heightSoftness > 0f && mode != 1 && (_ipStrokeStartCells == null || _ipStrokeStartCells.Length != grid.cells.Length || grew))
        {
            // (A grown map starts the stroke's cover again: its cells have moved.)
            _ipStrokeStartCells = (float[])grid.cells.Clone();
            _ipStrokeCellCover  = new float[grid.cells.Length];
        }

        // Stamped along the stroke at half a brush apart, so a fast drag leaves no gaps.
        float step    = Mathf.Max(radius * 0.5f, 0.5f) * cellW;
        int   stamps  = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / step));
        bool  changed = grew;
        for (int s = 0; s <= stamps; s++)
        {
            var at = Vector2.Lerp(from, to, s / (float)stamps);
            if (brush.Texture)
            {
                if (mode == 1)
                    foreach (var g in maps.PaintGrids)
                        changed |= LandscapePaintBrush.BlendCells(g, area, at, radius, strength);
                else
                    changed |= LandscapePaintBrush.StampPaint(maps, area, at, radius, brush.Picked, opacity, softness,
                                                             _ipStrokeStartPaint, _ipStrokeCover);
                continue;
            }
            changed |= mode switch
            {
                1 => LandscapePaintBrush.BlendCells(grid, area, at, radius, strength, heightSoftness),
                2 => LandscapePaintBrush.StepCells(grid, area, at, radius, -step1, _ipStrokeTouched,
                                                   heightSoftness, _ipStrokeStartCells, _ipStrokeCellCover),
                3 => LandscapePaintBrush.StepCells(grid, area, at, radius,  step1, _ipStrokeTouched,
                                                   heightSoftness, _ipStrokeStartCells, _ipStrokeCellCover),
                _ => LandscapePaintBrush.StampCells(grid, area, at, radius, colour, drawMode,
                                                    heightSoftness, _ipStrokeStartCells, _ipStrokeCellCover),
            };
        }
        if (!changed) return;

        _ipOverlayDirty = true;
        // The Texture map shows on the islands straight away; Height and Noise wait for the pen to lift.
        if (brush.Texture && _applyLive && !_generateLock.Locked)
            LevelDesigner.ShowIslandTextureMap(_preset as LakeIslandPreset, maps);
    }

    /// <summary>Eye dropper: the brush takes the cell under it — its grey, or the colour it has most of.</summary>
    private void PickIslandColour(LakeIslandPreset p)
    {
        int  tab   = IslandPaintTab;
        var  brush = LandscapePaintBrush.For(tab);
        var  maps  = IslandMaps(p);
        var  grid  = IslandGrid(maps, tab);
        if (!grid.IsEmpty && grid.CellAt(grid.area, _ipBrushLocal, out int x, out int z))
        {
            int k = z * grid.cellsX + x;
            brush.Colour = brush.Texture ? LandscapePaintBrush.MostAt(maps, k) : grid.cells[k];
        }
        else if (brush.Texture) brush.Colour = LandscapeMaps.TextureNone;
        Repaint();
    }

    // ─────────────────────────────────────────────
    // OVERLAY
    // ─────────────────────────────────────────────

    private static readonly int OverlayMainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int OverlayAreaId    = Shader.PropertyToID("_MapArea");
    private static readonly int OverlayFrameId   = Shader.PropertyToID("_MapFrame");
    private static readonly int OverlayAlphaId   = Shader.PropertyToID("_MapAlpha");
    private static readonly int OverlayBrushId   = Shader.PropertyToID("_Brush");
    private static readonly int OverlayColourId  = Shader.PropertyToID("_BrushColour");

    /// <summary>
    /// Lays the open map (Show Map) and the brush ring over every island wearing this preset —
    /// Scene view cameras only, while this window is open in front with Paint on.
    /// </summary>
    private void DrawIslandPaintOverlay(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.SceneView) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || !IslandPainting || !TunerSceneHelpers.IsOpen(this)) return;
        if (_working is not LakeIslandPreset p) return;

        if (_ipOverlayMaterial == null)
        {
            var shader = Shader.Find("Hidden/Waves/LandscapeMapsOverlay");
            if (shader == null) return;
            _ipOverlayMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        int  tab     = IslandPaintTab;
        var  maps    = IslandMaps(p);
        var  grid    = IslandGrid(maps, tab);
        bool showMap = IslandPaintShowMap && !grid.IsEmpty && grid.HasArea;
        if (showMap && (_ipOverlayDirty || _ipOverlay == null || _ipOverlayTab != tab))
        {
            LandscapePaintBrush.BuildOverlay(maps, tab, ref _ipOverlay, ref _ipOverlayPixels);
            _ipOverlayDirty = false;
            _ipOverlayTab   = tab;
        }

        float cellW = grid.IsEmpty || !grid.HasArea
            ? p.island.MapArea().width / Mathf.Max(1, grid.density)
            : grid.area.width / grid.cellsX;
        float ringCells = _ipPicking ? 0.5f : IslandBrush.Size * 0.5f;

        _ipBlock ??= new MaterialPropertyBlock();
        foreach (var (island, ground) in LevelDesigner.PaintableIslands(_preset as LakeIslandPreset))
        {
            var filter = ground.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;

            float size = Mathf.Max(0.05f, island.scale) * island.Overall;
            float a    = -island.turn * Mathf.Deg2Rad;
            bool  ring = (_ipBrushOn || _ipPainting) && island == _ipBrushIsland;

            _ipBlock.Clear();
            _ipBlock.SetTexture(OverlayMainTexId, showMap ? _ipOverlay : Texture2D.blackTexture);
            _ipBlock.SetVector(OverlayAreaId, showMap
                ? new Vector4(grid.area.xMin, grid.area.yMin, grid.area.width, grid.area.height)
                : Vector4.zero);
            _ipBlock.SetVector(OverlayFrameId, new Vector4(island.positionXZ.x, island.positionXZ.y,
                                                           Mathf.Cos(a) / size, Mathf.Sin(a) / size));
            _ipBlock.SetFloat(OverlayAlphaId, 0.8f);
            _ipBlock.SetVector(OverlayBrushId, ring
                ? new Vector4(_ipBrushWorld.x, _ipBrushWorld.y, ringCells * cellW * size, LevelSelectDesignerSettings.HillRingWidth)
                : Vector4.zero);
            _ipBlock.SetColor(OverlayColourId, LevelSelectDesignerSettings.HillSelectedColour);

            Graphics.DrawMesh(filter.sharedMesh, ground.transform.localToWorldMatrix, _ipOverlayMaterial,
                              ground.layer, camera, 0, _ipBlock);
        }
    }
}
