using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// A Lake Island Preset's Paint mode: its Texture map (<see cref="LakeIsland.textureMap"/>) painted
/// straight onto the islands wearing it, in the Scene view — the Landscape Maps Tuner's Texture
/// brush (<see cref="LandscapePaintBrush"/>: the same Draw / Blend, Erase / Red / Blue / Yellow,
/// Size, Opacity, Softness, eye dropper and settings).
///
/// The map lies in the preset's own space, round the island's middle at Scale 1 and no Turn, so
/// every island wearing the preset wears the same painting, turned and scaled with it; a stroke on
/// any of them paints them all. Each stroke shows on the islands as it is drawn (Apply Live on,
/// not Locked), through their <see cref="LakeIslandTextureMap"/> — no rebuild — and is handed over
/// as an edit when the pen lifts.
///
/// While Paint is on, the map is laid over the islands in its colours (LandscapeMapsOverlay.shader,
/// Scene view only, this window in front) with the brush ring; Show Map hides the colours, leaving
/// the ground as it will look. The shape, hill and point handles step aside while painting.
/// Landscape Natural lakes only: a Structural lake's islands are stone.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    [SerializeField] private bool _islandPaint;   // Paint mode on

    private const string K_IslandPaintShowMap = "LSD_IslandPaint_ShowMap";

    /// <summary>Show Map: the painting's colours over the islands while Paint is on.</summary>
    private static bool IslandPaintShowMap
    {
        get => EditorPrefs.GetBool(K_IslandPaintShowMap, true);
        set => EditorPrefs.SetBool(K_IslandPaintShowMap, value);
    }

    // How far round the island's shape a first stroke lays the map, as a share of the shape's width.
    private const float IslandMapMargin = 0.25f;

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
    private float[][] _ipStrokeStartPaint;
    private float[]   _ipStrokeCover;

    private Material              _ipOverlayMaterial;
    private Texture2D             _ipOverlay;
    private Color32[]             _ipOverlayPixels;
    private bool                  _ipOverlayDirty = true;
    private MaterialPropertyBlock _ipBlock;

    private bool IslandPainting => _islandPaint && _working is LakeIslandPreset;

    private LandscapeMaps IslandTextureMap(LakeIslandPreset p)
    {
        p.island ??= LakeIsland.CodeDefault();
        p.island.textureMap ??= new LandscapeMaps();
        p.island.textureMap.UpgradeTexture();
        return p.island.textureMap;
    }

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

    private void OnIslandPaintUndo()
    {
        if (_working is not LakeIslandPreset p) return;
        _ipOverlayDirty = true;
        if (_applyLive && !_generateLock.Locked) LevelDesigner.ShowIslandTextureMap(_preset as LakeIslandPreset, IslandTextureMap(p));
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private void DrawIslandPaintPanel(LakeIslandPreset p)
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Texture Map", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            bool paint = GUILayout.Toggle(_islandPaint, new GUIContent("Paint",
                "Paint the islands wearing this preset in the Scene view: Red, Blue and Yellow wear the Landscape " +
                "Tuner's Red, Blue and Yellow variants; unpainted ground keeps the Lake Islands variant."),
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
                    "The painting's colours over the islands in the Scene view. Off: the ground as it will look."),
                    EditorStyles.miniButtonRight);
                if (show != IslandPaintShowMap) { IslandPaintShowMap = show; SceneView.RepaintAll(); }
            }
        }

        if (!_islandPaint) return;

        var map  = IslandTextureMap(p);
        var grid = map.paintRed;
        EditorGUI.BeginChangeCheck();
        int density = EditorGUILayout.DelayedIntField(
            new GUIContent("Grid Density", "Cells across the island's painted map. Changing it stretches what is painted to fit."),
            grid.density);
        if (EditorGUI.EndChangeCheck())
        {
            density = Mathf.Clamp(density, 1, LandscapeMaps.MaxCells);
            Commit("Island Texture Map Density", () =>
            {
                foreach (var g in IslandTextureMap(p).PaintGrids)
                {
                    g.density = density;
                    if (g.HasArea && !g.IsEmpty) g.Resize(g.area.width, g.area.height);
                }
            });
            _ipOverlayDirty = true;
            SceneView.RepaintAll();
        }

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
        if (LandscapePaintBrush.DrawPanel(ref _ipPicking,
                "Eye dropper: click (or drag) on an island to take the colour from the painting, then carry on drawing."))
            SceneView.RepaintAll();

        string hint = LandscapePaintBrush.Mode == 1
            ? "Drag over the edges of painted areas to feather them. Go over again, or with a bigger brush, to feather further."
            : _ipPicking
                ? "Click on an island in the Scene view to take the colour from the painting."
                : "Click and drag on an island in the Scene view to paint. Every island wearing this preset wears the " +
                  "same painting. Erase takes it back to the Lake Islands variant.";
        EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);

        if (LevelDesigner.PaintableIslands(_preset as LakeIslandPreset).Count == 0)
            EditorGUILayout.HelpBox("No generated island on a Landscape Natural lake wears this preset — nothing to paint " +
                                    "on. (A Structural lake's islands are stone.)", MessageType.Info);
    }

    // ─────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────

    private void HandleIslandPaint(SceneView view, LakeIslandPreset p)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;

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
                if (_ipPicking && LandscapePaintBrush.Mode == 0)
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
        Undo.SetCurrentGroupName("Paint Island Texture Map");

        _ipPainting         = true;
        _ipStrokeStartPaint = null;   // the cover starts again from what is painted now
        _ipStrokeCover      = null;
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

        // Handed over as an edit: the islands' own settings take it (Apply Live), as any edit here.
        Commit("Paint Island Texture Map", () => { });
        _saveReminder?.Edited();
        Repaint();
    }

    /// <summary>
    /// The extent the map is first laid over: the shape's nodes, with <see cref="IslandMapMargin"/>
    /// of its width round them (the bank and Bank Noise reach out past the nodes).
    /// </summary>
    private static Rect IslandMapArea(LakeIsland s)
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
        if (s.shape != null)
            foreach (var n in s.shape)
                if (n != null) { min = Vector2.Min(min, n.offset); max = Vector2.Max(max, n.offset); }
        if (min.x > max.x) { min = new Vector2(-2f, -2f); max = new Vector2(2f, 2f); }
        float pad = Mathf.Max(max.x - min.x, max.y - min.y) * IslandMapMargin + s.bankNoise;
        return Rect.MinMaxRect(min.x - pad, min.y - pad, max.x + pad, max.y + pad);
    }

    /// <summary>The map's cells, laid over the island the first time; grown (never stretched) to take in <paramref name="cover"/>.</summary>
    private static void EnsureIslandGrids(LandscapeMaps map, LakeIsland s, Rect cover)
    {
        var first = map.paintRed;
        if (first.IsEmpty || !first.HasArea)
        {
            var area = IslandMapArea(s);
            foreach (var g in map.PaintGrids)
            {
                g.density = Mathf.Clamp(first.density, 1, LandscapeMaps.MaxCells);
                g.area    = area;
                g.cells   = new float[0];
                g.cellsX  = g.cellsZ = 0;
                g.Resize(area.width, area.height);
            }
        }
        foreach (var g in map.PaintGrids)
        {
            if (g == first || (!g.IsEmpty && g.cells.Length == first.cells.Length)) continue;
            // A colour missing beside the others: blank, the same shape.
            g.density = first.density;
            g.cellsX  = first.cellsX;
            g.cellsZ  = first.cellsZ;
            g.area    = first.area;
            g.cells   = new float[first.cells.Length];
        }
        foreach (var g in map.PaintGrids) g.GrowToCover(cover);
    }

    /// <summary>Paints the brush along the line from <paramref name="from"/> to <paramref name="to"/> (the preset's own space).</summary>
    private void PaintIslandStroke(LakeIslandPreset p, Vector2 from, Vector2 to)
    {
        Undo.RecordObject(_working, "Paint Island Texture Map");
        var map  = IslandTextureMap(p);
        var grid = map.paintRed;

        float radius = LandscapePaintBrush.Size * 0.5f;   // in cells
        float cellW  = grid.IsEmpty ? IslandMapArea(p.island).width / Mathf.Max(1, grid.density) : grid.area.width / grid.cellsX;
        float reach  = (radius + 1f) * cellW;
        var   cover  = Rect.MinMaxRect(Mathf.Min(from.x, to.x) - reach, Mathf.Min(from.y, to.y) - reach,
                                       Mathf.Max(from.x, to.x) + reach, Mathf.Max(from.y, to.y) + reach);
        int cellsBefore = grid.cells?.Length ?? 0;
        EnsureIslandGrids(map, p.island, cover);
        var area = grid.area;
        cellW = area.width / grid.cellsX;

        int  mode = LandscapePaintBrush.Mode;
        if (mode == 0 && (_ipStrokeCover == null || _ipStrokeCover.Length != grid.cells.Length || cellsBefore != grid.cells.Length))
        {
            // (A grown map starts the stroke's cover again: its cells have moved.)
            var paint = map.PaintGrids;
            _ipStrokeStartPaint = new float[paint.Length][];
            for (int i = 0; i < paint.Length; i++) _ipStrokeStartPaint[i] = (float[])paint[i].cells.Clone();
            _ipStrokeCover = new float[grid.cells.Length];
        }

        int   picked   = LandscapePaintBrush.Colour;
        float opacity  = LandscapePaintBrush.Opacity;
        float softness = LandscapePaintBrush.Softness;
        float strength = LandscapePaintBrush.BlendStrength;

        // Stamped along the stroke at half a brush apart, so a fast drag leaves no gaps.
        float step    = Mathf.Max(radius * 0.5f, 0.5f) * cellW;
        int   stamps  = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / step));
        bool  changed = false;
        for (int s = 0; s <= stamps; s++)
        {
            var at = Vector2.Lerp(from, to, s / (float)stamps);
            if (mode == 1)
                foreach (var g in map.PaintGrids)
                    changed |= LandscapePaintBrush.BlendCells(g, area, at, radius, strength);
            else
                changed |= LandscapePaintBrush.StampPaint(map, area, at, radius, picked, opacity, softness,
                                                         _ipStrokeStartPaint, _ipStrokeCover);
        }
        if (!changed && cellsBefore == grid.cells.Length) return;

        _ipOverlayDirty = true;
        if (_applyLive && !_generateLock.Locked) LevelDesigner.ShowIslandTextureMap(_preset as LakeIslandPreset, map);
    }

    /// <summary>Eye dropper: the colour the cell under the brush has most of becomes the brush's.</summary>
    private void PickIslandColour(LakeIslandPreset p)
    {
        var map  = IslandTextureMap(p);
        var grid = map.paintRed;
        int pick = LandscapeMaps.TextureNone;
        if (!grid.IsEmpty && grid.CellAt(grid.area, _ipBrushLocal, out int x, out int z))
            pick = LandscapePaintBrush.MostAt(map, z * grid.cellsX + x);
        LandscapePaintBrush.Colour = pick;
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
    /// Lays the painting (Show Map) and the brush ring over every island wearing this preset —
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

        var  map     = IslandTextureMap(p);
        var  grid    = map.paintRed;
        bool showMap = IslandPaintShowMap && !grid.IsEmpty && grid.HasArea;
        if (showMap && (_ipOverlayDirty || _ipOverlay == null))
        {
            LandscapePaintBrush.BuildOverlay(map, ref _ipOverlay, ref _ipOverlayPixels);
            _ipOverlayDirty = false;
        }

        float cellW = grid.IsEmpty || !grid.HasArea
            ? IslandMapArea(p.island).width / Mathf.Max(1, grid.density)
            : grid.area.width / grid.cellsX;
        float ringCells = _ipPicking ? 0.5f : LandscapePaintBrush.Size * 0.5f;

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
