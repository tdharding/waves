using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The Landscape Maps Tuner's brush: the open tab's panel (density, metres, brush, Whole Map), the
/// painting itself, and the Scene view — clicks and drags on the landscape tiles paint, and the
/// open map with the brush ring round the mouse is laid over the tiles
/// (Assets/Shaders/LandscapeMapsOverlay.shader, drawn on a second, see-through pass over the tile
/// meshes, in the Scene view only, while this window is open in front).
///
/// The brush maths are the Level Designer's Landscape Maps tool's, moved across unchanged
/// (Archive/DesignerLandscapeMaps/), and the brush settings keep its EditorPrefs keys.
/// </summary>
public partial class LandscapeMapsTuner
{
    private const float OverlayAlpha = 0.8f;
    private const int   MaxBrushSize = 64;

    private static readonly string[] TextureColours   = { "Erase", "Red", "Blue", "Yellow" };
    private static readonly string[] BrushModes        = { "Draw", "Blend", "Lower", "Higher" };
    private static readonly string[] TextureBrushModes = { "Draw", "Blend" };
    private static readonly string[] DrawModes         = { "Normal", "Lighter Colour", "Darker Colour" };

    // How each Texture map colour shows over the tiles; index = LandscapeMaps.Texture*.
    // LandscapePaintBrush's — one set for the tuner and a Lake Island Preset's Paint mode.
    private static readonly Color32[] TextureOverlayColours = LandscapePaintBrush.OverlayColours;

    // Brush settings are the window's, not the preset's — kept per tab between sessions. The keys
    // are the ones the designer's Landscape Maps used, so the brush carries over.
    private const string K_BrushColour   = "LSD_LandscapeMaps_BrushColour_";
    private const string K_BrushSize     = "LSD_LandscapeMaps_BrushSize_";
    private const string K_BrushMode     = "LSD_LandscapeMaps_BrushMode_";
    private const string K_BlendStrength = "LSD_LandscapeMaps_BlendStrength_";
    private const string K_StepAmount    = "LSD_LandscapeMaps_StepAmount_";
    private const string K_WholeAmount   = "LSD_LandscapeMaps_WholeAmount_";
    private const string K_DrawMode      = "LSD_LandscapeMaps_DrawMode_";
    private const string K_Opacity       = "LSD_LandscapeMaps_Opacity_";
    private const string K_Softness      = "LSD_LandscapeMaps_Softness_";

    private bool TextureTab => tab == 2;

    /// <summary>
    /// Draw: 0 Normal (the cell becomes the brush grey), 1 Lighter Colour (keeps whichever is
    /// lighter, the cell or the brush), 2 Darker Colour (keeps whichever is darker).
    /// </summary>
    private int DrawMode
    {
        get => TextureTab ? 0 : EditorPrefs.GetInt(K_DrawMode + tab, 0);   // Texture: Normal only
        set => EditorPrefs.SetInt(K_DrawMode + tab, Mathf.Clamp(value, 0, DrawModes.Length - 1));
    }

    /// <summary>
    /// Height and Noise: the brush grey, 0–1. Texture: the colour as a cell number — 0 Erase,
    /// 1 Red, 2 Blue, 3 Yellow (LandscapeMaps.Texture*).
    /// </summary>
    private float BrushColour
    {
        get => EditorPrefs.GetFloat(K_BrushColour + tab, 1f);
        set => EditorPrefs.SetFloat(K_BrushColour + tab,
                                    TextureTab ? Mathf.Clamp(Mathf.Round(value), 0f, 3f) : Mathf.Clamp01(value));
    }

    private int BrushSize
    {
        get => EditorPrefs.GetInt(K_BrushSize + tab, 3);
        set => EditorPrefs.SetInt(K_BrushSize + tab, Mathf.Clamp(value, 1, MaxBrushSize));
    }

    /// <summary>
    /// 0 Draw (sets cells to the brush grey), 1 Blend (blurs the cells under the brush),
    /// 2 Lower / 3 Higher (darkens / lightens the cells a stroke crosses). The Texture tab has
    /// Draw and Blend only.
    /// </summary>
    private int BrushMode
    {
        get => Mathf.Min(EditorPrefs.GetInt(K_BrushMode + tab, 0), BrushModeLabels.Length - 1);
        set => EditorPrefs.SetInt(K_BrushMode + tab, Mathf.Clamp(value, 0, BrushModeLabels.Length - 1));
    }

    private string[] BrushModeLabels => TextureTab ? TextureBrushModes : BrushModes;

    private bool UsesColour => BrushMode == 0;

    /// <summary>Blend: how far each pass moves a cell toward its blurred value, 0 none to 1 all the way.</summary>
    private float BlendStrength
    {
        get => EditorPrefs.GetFloat(K_BlendStrength + tab, 1f);
        set => EditorPrefs.SetFloat(K_BlendStrength + tab, Mathf.Clamp01(value));
    }

    /// <summary>Lower / Higher: how far one stroke darkens or lightens the cells it crosses, on the 0–1 grey.</summary>
    private float StepAmount
    {
        get => EditorPrefs.GetFloat(K_StepAmount + tab, 0.1f);
        set => EditorPrefs.SetFloat(K_StepAmount + tab, Mathf.Clamp01(value));
    }

    /// <summary>Whole Map: how far Lower All / Raise All moves every cell, on the 0–1 grey.</summary>
    private float WholeAmount
    {
        get => EditorPrefs.GetFloat(K_WholeAmount + tab, 0.1f);
        set => EditorPrefs.SetFloat(K_WholeAmount + tab, Mathf.Clamp01(value));
    }

    /// <summary>Texture Draw: how much of the colour one stroke lays down, 0 none to 1 all of it.</summary>
    private float Opacity
    {
        get => EditorPrefs.GetFloat(K_Opacity + tab, 1f);
        set => EditorPrefs.SetFloat(K_Opacity + tab, Mathf.Clamp01(value));
    }

    /// <summary>
    /// Texture Draw, and every Height mode: how far in from the brush's rim it fades out — 0 a hard
    /// edge, 1 fading all the way from the middle.
    /// </summary>
    private float Softness
    {
        get => EditorPrefs.GetFloat(K_Softness + tab, 0f);
        set => EditorPrefs.SetFloat(K_Softness + tab, Mathf.Clamp01(value));
    }

    // Texture Draw: the three colours as the stroke found them, and the most cover each cell has had
    // this stroke — so a stroke never lays down more than Opacity, however often it crosses a cell.
    private float[][] _strokeStartPaint;
    private float[]   _strokeCover;

    // Height Draw / Lower / Higher with Softness: the greys as the stroke found them, and the most
    // cover each cell has had this stroke — so a stroke never builds up past the brush's own fade.
    private float[] _strokeStartCells;
    private float[] _strokeCellCover;

    // Lower / Higher: the cells this stroke has already stepped, so each moves once per stroke.
    private bool[] _strokeTouched;

    private LandscapeMapGrid ActiveMapGrid => tab switch
    {
        0 => working.height,
        1 => working.noise,
        _ => working.paintRed,   // the Texture map's three grids share its size and area
    };

    /// <summary>
    /// The grids the open tab's size and area changes go to: the one grid, or on the Texture tab
    /// all three colours together.
    /// </summary>
    private LandscapeMapGrid[] ActiveMapGrids => TextureTab ? working.PaintGrids : new[] { ActiveMapGrid };

    private string TabName => TextureTab ? "Texture" : tab == 1 ? "Noise" : "Height";

    // ─────────────────────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────────────────────

    private void DrawMapPanel()
    {
        using (new EditorGUI.DisabledScope(!CanEdit))
        {
            DrawDensity(ActiveMapGrid);

            EditorGUI.BeginChangeCheck();
            float low = working.low, high = working.high, noiseHeight = working.noiseHeight;
            if (tab == 0)
            {
                low  = EditorGUILayout.FloatField(new GUIContent("Low",  "Metres above the tile base where the map is black."), low);
                // Delayed: the painting is re-mapped once the new High is typed (Enter), not on every key.
                high = EditorGUILayout.DelayedFloatField(new GUIContent("High",
                    "Metres above the tile base where the map is white. " + LandscapePaintBrush.KeepGroundHighTip), high);
            }
            else if (tab == 1)
            {
                noiseHeight = EditorGUILayout.FloatField(
                    new GUIContent("Noise Height", "How far full (white) rocky noise pushes the ground, in metres."), noiseHeight);
            }
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(this, "Landscape Maps");
                if (tab == 0 && high != working.high) high = LandscapePaintBrush.KeepGroundForNewHigh(working, high);
                working.low         = low;
                working.high        = high;
                working.noiseHeight = noiseHeight;
                Push(true);
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Brush", EditorStyles.boldLabel);
            if (TextureTab) DrawTextureColour();
            else            DrawGreyBrush();
            if (!UsesColour) _picking = false;
            int size = EditorGUILayout.IntSlider(new GUIContent("Size", "Brush width in cells." + LandscapePaintBrush.SizeKeysTip),
                                                 BrushSize, 1, MaxBrushSize);
            if (size != BrushSize) { BrushSize = size; SceneView.RepaintAll(); }

            if (tab == 0)   // one Softness for every Height mode, as Size is
            {
                float softness = EditorGUILayout.Slider(new GUIContent("Softness", LandscapePaintBrush.HeightSoftnessTip), Softness, 0f, 1f);
                if (softness != Softness) Softness = softness;
            }

            if (TextureTab && BrushMode == 0)
            {
                float opacity = EditorGUILayout.Slider(
                    new GUIContent("Opacity", "How much of the colour one stroke lays down: 1 covers the cells fully. Go over again with a new stroke to build it up."),
                    Opacity, 0f, 1f);
                if (opacity != Opacity) Opacity = opacity;

                float softness = EditorGUILayout.Slider(
                    new GUIContent("Softness", "How far the colour fades out toward the brush's edge: 0 a hard edge, 1 fading all the way from the middle."),
                    Softness, 0f, 1f);
                if (softness != Softness) Softness = softness;
            }
            else if (BrushMode == 1)
            {
                float strength = EditorGUILayout.Slider(
                    new GUIContent("Blend Strength", "How much each pass smooths: low eases the cells gently, 1 blurs them fully."),
                    BlendStrength, 0f, 1f);
                if (strength != BlendStrength) BlendStrength = strength;
            }
            else if (BrushMode >= 2)
            {
                float amount = EditorGUILayout.Slider(
                    new GUIContent(BrushMode == 2 ? "Lower By" : "Higher By",
                                   "How much each stroke darkens or lightens the cells it crosses: 1 is black to white."),
                    StepAmount, 0f, 1f);
                if (amount != StepAmount) StepAmount = amount;
            }
        }

        EditorGUILayout.Space(4);
        string hint = BrushMode switch
        {
            1 when TextureTab => "Drag over the edges of painted areas to feather them. Go over again, or with a bigger brush, to feather further.",
            1 => "Drag over painted cells to blur them into even slopes.",
            2 => "Each stroke darkens the cells it crosses by Lower By.",
            3 => "Each stroke lightens the cells it crosses by Higher By.",
            _ when _picking  => "Click on the tiles in the Scene view to take Colour from the painting.",
            _ when TextureTab => "Click and drag on the tiles to paint. Erase takes it back to Landscape.",
            _ => "Click and drag on the tiles to paint.",
        };
        EditorGUILayout.LabelField(hint, EditorStyles.wordWrappedMiniLabel);

        // Lower All / Raise All shift greys; the Texture map's cells are colours.
        if (TextureTab) return;

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Whole Map", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(!CanEdit || ActiveMapGrid.IsEmpty))
        {
            float amount = EditorGUILayout.Slider(
                new GUIContent("Amount", "How much Lower All / Raise All darkens or lightens every cell: 1 is black to white."),
                WholeAmount, 0f, 1f);
            if (amount != WholeAmount) WholeAmount = amount;

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Lower All", "Darkens every cell of this map by Amount.")))
                    ShiftWholeMap(-WholeAmount);
                if (GUILayout.Button(new GUIContent("Raise All", "Lightens every cell of this map by Amount.")))
                    ShiftWholeMap(WholeAmount);
            }
        }
    }

    /// <summary>The Height and Noise tabs' brush: mode, Draw's blend mode, the grey and the eye dropper.</summary>
    private void DrawGreyBrush()
    {
        int mode = GUILayout.Toolbar(BrushMode, BrushModes);
        if (mode != BrushMode) BrushMode = mode;

        if (UsesColour)
        {
            int drawMode = GUILayout.Toolbar(DrawMode, DrawModes, EditorStyles.miniButton);
            if (drawMode != DrawMode) DrawMode = drawMode;
        }

        using (new EditorGUI.DisabledScope(!UsesColour))
        using (new EditorGUILayout.HorizontalScope())
        {
            float colour = EditorGUILayout.Slider(
                new GUIContent("Colour", tab == 0 ? "Black = Low, white = High." : "Black = smooth, white = full rocky noise."),
                BrushColour, 0f, 1f, GUILayout.MinWidth(60f));
            if (colour != BrushColour) BrushColour = colour;

            Rect swatch = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(swatch, new Color(colour, colour, colour, 1f));

            DrawEyeDropper("Eye dropper: click (or drag) on the tiles to take Colour from the painting, then carry on drawing.");
        }
    }

    /// <summary>
    /// The Texture tab's brush: Draw / Blend, then Erase / Red / Blue / Yellow, a swatch of the
    /// picked one, and the eye dropper, which takes the colour the cell clicked has most of.
    /// </summary>
    private void DrawTextureColour()
    {
        int mode = GUILayout.Toolbar(BrushMode, TextureBrushModes);
        if (mode != BrushMode) BrushMode = mode;

        using (new EditorGUI.DisabledScope(!UsesColour))
        using (new EditorGUILayout.HorizontalScope())
        {
            int picked = Mathf.RoundToInt(BrushColour);
            int colour = GUILayout.Toolbar(picked, TextureColours);
            if (colour != picked) BrushColour = colour;

            Rect swatch = GUILayoutUtility.GetRect(18f, 18f, GUILayout.Width(18f));
            if (Event.current.type == EventType.Repaint)
            {
                if (colour == LandscapeMaps.TextureNone) EditorGUI.DrawRect(swatch, new Color(0.5f, 0.5f, 0.5f, 0.35f));
                else                                     EditorGUI.DrawRect(swatch, TextureOverlayColours[colour]);
            }

            DrawEyeDropper("Eye dropper: click (or drag) on the tiles to take the colour from the painting, then carry on drawing.");
        }
    }

    private void DrawEyeDropper(string tooltip)
    {
        var  dropper = EditorGUIUtility.TrIconContent("EyeDropper.Large", tooltip);
        bool picking = GUILayout.Toggle(_picking, dropper, EditorStyles.miniButton, GUILayout.Width(24f), GUILayout.Height(18f));
        if (picking == _picking) return;
        _picking = picking;
        SceneView.RepaintAll();
    }

    /// <summary>Moves every cell of the open tab's map by <paramref name="delta"/>, clamped 0–1.</summary>
    private void ShiftWholeMap(float delta)
    {
        var grid = ActiveMapGrid;
        if (grid.IsEmpty || delta == 0f) return;

        Undo.RecordObject(this, delta < 0f ? "Lower All Landscape Map" : "Raise All Landscape Map");
        for (int i = 0; i < grid.cells.Length; i++)
            grid.cells[i] = Mathf.Clamp01(grid.cells[i] + delta);
        Push(true);
    }

    private void DrawDensity(LandscapeMapGrid grid)
    {
        EditorGUI.BeginChangeCheck();
        int density = EditorGUILayout.DelayedIntField(
            new GUIContent("Grid Density", "Cells across the painted map's width. Changing it stretches what is painted to fit."),
            grid.density);
        if (!EditorGUI.EndChangeCheck()) return;

        var tiles = TileArea(FindTool());
        Undo.RecordObject(this, "Landscape Map Density");
        foreach (var g in ActiveMapGrids)   // the Texture map's three colours stretch together
        {
            g.density = Mathf.Clamp(density, 1, LandscapeMaps.MaxCells);
            if (!g.HasArea) g.area = tiles;
            if (g.HasArea) g.Resize(g.area.width, g.area.height);
        }
        Push(true);
    }

    // ─────────────────────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────────────────────

    private static readonly int BrushControlHint = "LandscapeMapsTunerBrush".GetHashCode();

    private bool    _brushOnGround;   // the mouse is over a tile
    private Vector2 _brushXZ;         // where on the ground, world XZ
    private bool    _picking;         // eye dropper armed: the next click samples Colour
    private bool    _isPicking;       // eye dropper held down, sampling as it drags
    private int     _strokeUndoGroup;
    private Vector2 _lastPaintXZ;
    private SceneView _strokeView;    // the Scene view the press was in

    /// <summary>The brush can do something with a click: paint, or take a colour.</summary>
    private bool BrushArmed => CanEdit || (_picking && UsesColour);

    private void OnSceneGUI(SceneView view)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var tool = FindTool();
        if (tool == null) return;

        LandscapePaintBrush.SizeKeys(LandscapePaintBrush.For(tab), this);   // [ ] brush size

        var  e   = Event.current;
        int  id  = GUIUtility.GetControlID(BrushControlHint, FocusType.Passive);
        bool hot = GUIUtility.hotControl == id;

        // A stroke the Scene view lost hold of (Escape, a window taking the mouse) still ends.
        if (!hot && view == _strokeView && (IsPainting || _isPicking) && e.type == EventType.Layout) FinishStroke();

        switch (e.GetTypeForControl(id))
        {
            case EventType.Layout:
                // Clicks on the tiles come here rather than selecting what is under them.
                if ((_brushOnGround && BrushArmed) || hot) HandleUtility.AddDefaultControl(id);
                break;

            case EventType.MouseMove:
                if (AimBrush(tool, e.mousePosition)) view.Repaint();
                break;

            case EventType.MouseDown:
                if (e.button != 0 || e.alt) break;
                AimBrush(tool, e.mousePosition);
                if (!_brushOnGround || !BrushArmed || HandleUtility.nearestControl != id) break;

                GUIUtility.hotControl = id;
                _strokeView           = view;
                if (_picking && UsesColour)
                {
                    // Eye dropper: press takes the cell's grey into Colour, dragging keeps taking it,
                    // letting go goes back to drawing. It reads the map without changing it.
                    _isPicking = true;
                    PickColourAt(_brushXZ);
                }
                else BeginStroke();
                e.Use();
                break;

            case EventType.MouseDrag:
                if (!hot) break;
                AimBrush(tool, e.mousePosition);
                if (_isPicking)
                {
                    if (_brushOnGround) PickColourAt(_brushXZ);
                }
                else if (IsPainting && _brushOnGround)
                {
                    PaintStroke(_lastPaintXZ, _brushXZ);
                    _lastPaintXZ = _brushXZ;
                }
                view.Repaint();
                e.Use();
                break;

            case EventType.MouseUp:
                if (!hot || e.button != 0) break;
                GUIUtility.hotControl = 0;
                FinishStroke();
                e.Use();
                break;

            case EventType.MouseLeaveWindow:
                if (!hot && _brushOnGround) { _brushOnGround = false; view.Repaint(); }
                break;
        }
    }

    private void BeginStroke()
    {
        Undo.IncrementCurrentGroup();
        _strokeUndoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Paint Landscape Map");

        IsPainting     = true;
        _strokeTouched = null;   // a fresh stroke steps every cell again
        _strokeStartPaint = null;   // and the Texture tab's cover starts again from what is painted now
        _strokeCover      = null;
        _strokeStartCells = null;   // and the Height tab's soft cover too
        _strokeCellCover  = null;
        _lastPaintXZ   = _brushXZ;
        LandscapeMapsTimingDbg.StrokeStarted();   // TEMPORARY
        PaintStroke(_lastPaintXZ, _lastPaintXZ);
    }

    private void FinishStroke()
    {
        if (_isPicking)
        {
            _isPicking = false;
            _picking   = false;
            Repaint();
            SceneView.RepaintAll();
            return;
        }
        if (!IsPainting) return;

        IsPainting = false;
        Undo.CollapseUndoOperations(_strokeUndoGroup);
        Push(true);   // the spikes and structures settle on the finished stroke
        LandscapeMapsTimingDbg.StrokeEnded(TabName, ActiveMapGrid.cellsX, ActiveMapGrid.cellsZ, generateLock.Locked);   // TEMPORARY
    }

    /// <summary>Puts the brush where the mouse meets the tiles; true when that moved it.</summary>
    private bool AimBrush(LandscapeTool tool, Vector2 mouse)
    {
        bool    was   = _brushOnGround;
        Vector2 wasXZ = _brushXZ;
        _brushOnGround = RayToGround(tool, HandleUtility.GUIPointToWorldRay(mouse), out var point);
        if (_brushOnGround) _brushXZ = new Vector2(point.x, point.z);
        return was != _brushOnGround || (_brushOnGround && wasXZ != _brushXZ);
    }

    // Unity's own ray-against-a-mesh, which the Scene view's picking uses — internal, so found by
    // reflection. Without it the brush meets each tile's flat base instead.
    private static readonly System.Reflection.MethodInfo IntersectRayMeshInfo =
        typeof(HandleUtility).GetMethod("IntersectRayMesh",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public,
            null, new[] { typeof(Ray), typeof(Mesh), typeof(Matrix4x4), typeof(RaycastHit).MakeByRefType() }, null);
    private static readonly object[] IntersectArgs = new object[4];
    private static bool _warnedNoIntersect;

    /// <summary>The nearest point where <paramref name="ray"/> meets a landscape tile's baked mesh.</summary>
    private bool RayToGround(LandscapeTool tool, Ray ray, out Vector3 point)
    {
        point = default;
        float best = float.MaxValue;
        bool  any  = false;

        if (IntersectRayMeshInfo == null && !_warnedNoIntersect)
        {
            _warnedNoIntersect = true;
            Debug.LogWarning("[LandscapeMapsTuner] HandleUtility.IntersectRayMesh not found — the brush meets each tile's flat base instead of its ground.");
        }

        foreach (var tile in Tiles(tool))
        {
            var filter   = tile.GetComponent<MeshFilter>();
            var renderer = tile.GetComponent<Renderer>();
            if (filter == null || filter.sharedMesh == null) continue;
            if (renderer != null && (!renderer.bounds.IntersectRay(ray, out float reach) || reach > best)) continue;

            var  t   = tile.transform;
            bool got = false;
            Vector3 at = default;
            if (IntersectRayMeshInfo != null)
            {
                IntersectArgs[0] = ray;
                IntersectArgs[1] = filter.sharedMesh;
                IntersectArgs[2] = t.localToWorldMatrix;
                IntersectArgs[3] = null;
                if ((bool)IntersectRayMeshInfo.Invoke(null, IntersectArgs))
                {
                    at  = ((RaycastHit)IntersectArgs[3]).point;
                    got = true;
                }
            }
            else
            {
                var plane = new Plane(t.up, t.position);
                if (plane.Raycast(ray, out float d))
                {
                    Vector3 local = t.InverseTransformPoint(ray.GetPoint(d));
                    if (local.x >= 0f && local.x <= tile.width && local.z >= 0f && local.z <= tile.depth)
                    {
                        at  = ray.GetPoint(d);
                        got = true;
                    }
                }
            }
            if (!got) continue;

            float dist = Vector3.Distance(ray.origin, at);
            if (dist >= best) continue;
            best  = dist;
            point = at;
            any   = true;
        }
        return any;
    }

    /// <summary>
    /// Eye dropper: sets the brush Colour to the open tab's cell at <paramref name="xz"/>. Outside
    /// the painting (or with nothing painted) Colour is left alone.
    /// </summary>
    private void PickColourAt(Vector2 xz)
    {
        var grid = ActiveMapGrid;
        var area = grid.AreaOr(TileArea(FindTool()));
        if (grid.IsEmpty || area.width <= 0f || area.height <= 0f) return;

        int x = Mathf.FloorToInt((xz.x - area.xMin) / area.width  * grid.cellsX);
        int z = Mathf.FloorToInt((xz.y - area.yMin) / area.height * grid.cellsZ);
        if (x < 0 || x >= grid.cellsX || z < 0 || z >= grid.cellsZ) return;
        int k = z * grid.cellsX + x;

        if (TextureTab)   // whichever the cell has most of, the unpainted Landscape (Erase) among them
        {
            int   best = LandscapeMaps.TextureNone;
            float most = 1f - working.paintRed.cells[k] - working.paintBlue.cells[k] - working.paintYellow.cells[k];
            for (int c = LandscapeMaps.TextureRed; c <= LandscapeMaps.TextureYellow; c++)
            {
                float amount = working.PaintGrid(c).cells[k];
                if (amount > most) { most = amount; best = c; }
            }
            BrushColour = best;
        }
        else BrushColour = grid.cells[k];
        Repaint();
    }

    // ─────────────────────────────────────────────────────────────
    // PAINTING
    // ─────────────────────────────────────────────────────────────

    /// <summary>Paints the brush along the line from <paramref name="from"/> to <paramref name="to"/> (world XZ).</summary>
    private void PaintStroke(Vector2 from, Vector2 to)
    {
        using var timingDbg = LandscapeMapsTimingDbg.Time(LandscapeMapsTimingDbg.Paint);   // TEMPORARY
        var tiles = TileArea(FindTool());
        if (tiles.width <= 0f || tiles.height <= 0f) return;

        var grid = ActiveMapGrid;
        Undo.RecordObject(this, "Paint Landscape Map");
        foreach (var g in ActiveMapGrids)
        {
            if (g.IsEmpty && g != grid && !grid.IsEmpty)   // a Texture colour missing beside the others: blank, the same shape
            {
                g.density = grid.density;
                g.cellsX  = grid.cellsX;
                g.cellsZ  = grid.cellsZ;
                g.area    = grid.area;
                g.cells   = new float[grid.cells.Length];
            }
            else if (g.IsEmpty)   // a first stroke lays a fresh grid over the tiles as they are
            {
                g.density = grid.density;
                g.area    = tiles;
                g.Resize(tiles.width, tiles.height);
            }
            if (!g.HasArea) g.area = tiles;
        }
        var area = grid.area;

        float colour        = BrushColour;
        float radius        = BrushSize * 0.5f;   // in cells
        int   mode          = BrushMode;
        float blendStrength = BlendStrength;
        float stepAmount    = StepAmount;
        int   drawMode      = DrawMode;
        if (mode >= 2 && (_strokeTouched == null || _strokeTouched.Length != grid.cells.Length))
            _strokeTouched = new bool[grid.cells.Length];

        float opacity  = Opacity;
        float softness = Softness;
        if (TextureTab && mode == 0 && (_strokeCover == null || _strokeCover.Length != grid.cells.Length))
        {
            var paint = working.PaintGrids;
            _strokeStartPaint = new float[paint.Length][];
            for (int i = 0; i < paint.Length; i++) _strokeStartPaint[i] = (float[])paint[i].cells.Clone();
            _strokeCover = new float[grid.cells.Length];
        }
        float heightSoftness = tab == 0 ? softness : 0f;   // every Height mode
        if (heightSoftness > 0f && mode != 1 && (_strokeStartCells == null || _strokeStartCells.Length != grid.cells.Length))
        {
            _strokeStartCells = (float[])grid.cells.Clone();
            _strokeCellCover  = new float[grid.cells.Length];
        }

        // Stamped along the stroke at half a brush apart, so a fast drag leaves no gaps.
        float cellW   = area.width / grid.cellsX;
        float step    = Mathf.Max(radius * 0.5f, 0.5f) * cellW;
        int   stamps  = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / step));
        bool  changed = false;
        for (int s = 0; s <= stamps; s++)
        {
            var at = Vector2.Lerp(from, to, s / (float)stamps);
            if (TextureTab)
            {
                // Draw: the picked colour over each cell by the brush's cover there, the other two
                // giving way (Erase: all three giving way).
                // Blend: each colour blurred on its own, so together they still never pass 1.
                if (mode == 1)
                    foreach (var g in working.PaintGrids)
                        changed |= BlendCells(g, area, at, radius, blendStrength);
                else
                    changed |= StampPaint(area, at, radius, Mathf.RoundToInt(colour), opacity, softness);
                continue;
            }
            changed |= mode switch
            {
                1 => BlendCells(grid, area, at, radius, blendStrength, heightSoftness),
                2 => StepCells(grid, area, at, radius, -stepAmount, heightSoftness),
                3 => StepCells(grid, area, at, radius,  stepAmount, heightSoftness),
                _ => StampCells(grid, area, at, radius, colour, drawMode, heightSoftness),
            };
        }

        if (changed) Push(false);
    }

    private bool StampCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float colour, int drawMode, float softness)
        => LandscapePaintBrush.StampCells(grid, area, xz, radius, colour, drawMode,
                                          softness, _strokeStartCells, _strokeCellCover);   // shared with a Lake Island Preset's Paint mode

    /// <summary>
    /// Texture Draw: lays <paramref name="picked"/> (0 Erase) over the cells under the brush. The
    /// brush's cover is <paramref name="opacity"/> in the middle, fading to nothing at the rim over
    /// the outer <paramref name="softness"/> of it. Each cell keeps the most cover it has had this
    /// stroke and is mixed from how the stroke found it, so one stroke never builds past Opacity;
    /// the three colours move together and never sum past 1.
    /// </summary>
    private bool StampPaint(Rect area, Vector2 xz, float radius, int picked, float opacity, float softness)
        => LandscapePaintBrush.StampPaint(working, area, xz, radius, picked, opacity, softness,
                                          _strokeStartPaint, _strokeCover);   // shared with a Lake Island Preset's Paint mode

    /// <summary>
    /// Lower / Higher: moves each cell under the brush by <paramref name="delta"/>, clamped 0–1 —
    /// once per stroke, however often the stroke passes over it. With <paramref name="softness"/>,
    /// cells toward the rim move less.
    /// </summary>
    private bool StepCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float delta, float softness)
        => LandscapePaintBrush.StepCells(grid, area, xz, radius, delta, _strokeTouched,
                                         softness, _strokeStartCells, _strokeCellCover);   // shared with a Lake Island Preset's Paint mode

    /// <summary>
    /// Blend: each cell under the brush becomes the average of the cells round it, a box half the
    /// brush wide (at least one cell each way), so steps between painted greys ease into slopes.
    /// Dragging over the same place again smooths it further. <paramref name="strength"/> is how far
    /// each pass moves a cell toward that average — with <paramref name="softness"/>, less toward the rim.
    /// </summary>
    private static bool BlendCells(LandscapeMapGrid grid, Rect area, Vector2 xz, float radius, float strength, float softness = 0f)
        => LandscapePaintBrush.BlendCells(grid, area, xz, radius, strength, softness);   // shared with a Lake Island Preset's Paint mode

    // ─────────────────────────────────────────────────────────────
    // OVERLAY
    // ─────────────────────────────────────────────────────────────

    private const string OverlayShaderName = "Hidden/Waves/LandscapeMapsOverlay";
    private static readonly int MainTexId     = Shader.PropertyToID("_MainTex");
    private static readonly int MapAreaId     = Shader.PropertyToID("_MapArea");
    private static readonly int MapAlphaId    = Shader.PropertyToID("_MapAlpha");
    private static readonly int BrushId       = Shader.PropertyToID("_Brush");
    private static readonly int BrushColourId = Shader.PropertyToID("_BrushColour");

    // The Texture tab's overlay is built at several pixels a cell, so the painted areas show with
    // the feathered edges they will have on the ground — capped at about this many pixels across,
    // as it is rebuilt on every stroke.
    private const int TextureOverlayPixels = 512, TextureOverlayMaxScale = 8;

    private Material  _overlayMaterial;
    private bool      _warnedNoShader;
    private Texture2D _overlay;
    private Color32[] _overlayPixels;
    private bool      _overlayDirty = true;
    private int       _overlayTab   = -1;

    private Material OverlayMaterial
    {
        get
        {
            if (_overlayMaterial != null) return _overlayMaterial;
            var shader = Shader.Find(OverlayShaderName);
            if (shader == null)
            {
                if (!_warnedNoShader) Debug.LogWarning($"[LandscapeMapsTuner] Shader '{OverlayShaderName}' not found — no map over the tiles.");
                _warnedNoShader = true;
                return null;
            }
            _overlayMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            return _overlayMaterial;
        }
    }

    /// <summary>
    /// Lays the open map (Show Map), and the brush ring, over every tile — Scene view cameras only,
    /// while this window is open in front. Before the camera culls, so the draws land in this frame.
    /// </summary>
    private void DrawSceneOverlay(ScriptableRenderContext context, Camera camera)
    {
        if (camera == null || camera.cameraType != CameraType.SceneView) return;
        if (EditorApplication.isPlayingOrWillChangePlaymode || !TunerSceneHelpers.IsOpen(this)) return;
        var tool = FindTool();
        if (tool == null) return;
        var mat = OverlayMaterial;
        if (mat == null) return;

        var tiles = TileArea(tool);   // also fills _tiles
        var grid  = ActiveMapGrid;
        var area  = grid.AreaOr(tiles);
        if (LandscapePaintBrush.ShowMap && !grid.IsEmpty && area.width > 0f && area.height > 0f)
        {
            EnsureOverlay(grid);
            mat.SetTexture(MainTexId, _overlay);
            mat.SetVector(MapAreaId, new Vector4(area.xMin, area.yMin, area.width, area.height));
        }
        else mat.SetVector(MapAreaId, Vector4.zero);
        mat.SetFloat(MapAlphaId, OverlayAlpha);

        bool ring = (_brushOnGround || IsPainting) && BrushArmed;
        mat.SetVector(BrushId, ring
            ? new Vector4(_brushXZ.x, _brushXZ.y, BrushWorldRadius(grid, tiles), LevelSelectDesignerSettings.HillRingWidth)
            : Vector4.zero);
        mat.SetColor(BrushColourId, LevelSelectDesignerSettings.HillSelectedColour);

        foreach (var tile in _tiles)
        {
            var filter = tile.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            Graphics.DrawMesh(filter.sharedMesh, tile.transform.localToWorldMatrix, mat, tile.gameObject.layer, camera);
        }
    }

    /// <summary>The brush's reach on the ground in world units — one cell while the eye dropper is armed.</summary>
    private float BrushWorldRadius(LandscapeMapGrid grid, Rect tiles)
    {
        var   area  = grid.IsEmpty ? tiles : grid.AreaOr(tiles);
        int   cells = grid.IsEmpty ? Mathf.Max(1, grid.density) : grid.cellsX;
        float cellW = area.width / cells;
        return (_picking ? 0.5f : BrushSize * 0.5f) * cellW;
    }

    /// <summary>Pixels per cell the overlay is built at: the cells themselves, but on the Texture tab several.</summary>
    private int OverlayScale(LandscapeMapGrid grid)
    {
        if (!TextureTab) return 1;
        int cells = Mathf.Max(1, Mathf.Max(grid.cellsX, grid.cellsZ));
        return Mathf.Clamp(TextureOverlayPixels / cells, 1, TextureOverlayMaxScale);
    }

    private void EnsureOverlay(LandscapeMapGrid grid)
    {
        int scale = OverlayScale(grid);
        if (!_overlayDirty && _overlayTab == tab && _overlay != null &&
            _overlay.width == grid.cellsX * scale && _overlay.height == grid.cellsZ * scale)
            return;
        BuildOverlay(grid, scale);
    }

    private void BuildOverlay(LandscapeMapGrid grid, int scale)
    {
        using var timingDbg = LandscapeMapsTimingDbg.Time(LandscapeMapsTimingDbg.Overlay);   // TEMPORARY
        bool texture = TextureTab;
        int  w = grid.cellsX * scale, h = grid.cellsZ * scale;
        if (_overlay == null || _overlay.width != w || _overlay.height != h)
        {
            if (_overlay != null) DestroyImmediate(_overlay);
            _overlay = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode  = TextureWrapMode.Clamp,
            };
        }
        // Greys as the cells were painted; the Texture tab's feathered edges smoothed between its pixels.
        _overlay.filterMode = texture ? FilterMode.Bilinear : FilterMode.Point;
        if (_overlayPixels == null || _overlayPixels.Length != w * h) _overlayPixels = new Color32[w * h];

        // Laid in the world as the grid is: pixel (i, j) runs with world X and Z from the area's min corner.
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            if (texture)   // the colours as the ground will wear them; unpainted left clear, so the tiles show through
            {
                // In cells from the min X / min Z edge, cell centres on whole numbers.
                float u = (i + 0.5f) / scale - 0.5f;
                float v = (j + 0.5f) / scale - 0.5f;
                working.PaintWeights(u, v, out float red, out float blue, out float yellow);
                _overlayPixels[j * w + i] = TexturePixel(red, blue, yellow);
                continue;
            }
            byte g = (byte)Mathf.RoundToInt(grid.cells[j * w + i] * 255f);
            _overlayPixels[j * w + i] = new Color32(g, g, g, 255);
        }
        _overlay.SetPixels32(_overlayPixels);
        _overlay.Apply(false);

        _overlayDirty = false;
        _overlayTab   = tab;
    }

    /// <summary>The overlay colours mixed by how much of the point each has, as see-through as the Landscape left.</summary>
    private static Color32 TexturePixel(float red, float blue, float yellow)
        => LandscapePaintBrush.TexturePixel(red, blue, yellow);

    private void DestroyOverlay()
    {
        if (_overlay != null) DestroyImmediate(_overlay);
        _overlay = null;
        if (_overlayMaterial != null) DestroyImmediate(_overlayMaterial);
        _overlayMaterial = null;
        _overlayDirty    = true;
    }
}

/// <summary>
/// TEMPORARY — [LandscapeMapsTimingDbg]: what one Landscape Maps stroke spends its time on, summed
/// over the stroke and written to the Console when the pen lifts. Remove once read. Moved here from
/// the Level Designer's Landscape Maps with the painting (2026-11-25).
/// </summary>
public static class LandscapeMapsTimingDbg
{
    public const int Paint = 0, Push = 1, Overlay = 2, Repaint = 3;
    static readonly string[] Names = { "Paint cells", "Push to scene", "Scene overlay", "Whole canvas repaint" };
    static readonly double[] Ms    = new double[Names.Length];
    static readonly int[]    Count = new int[Names.Length];
    static readonly System.Diagnostics.Stopwatch StrokeClock = new();

    public static bool Active;

    public readonly struct Scope : System.IDisposable
    {
        readonly int _part; readonly long _from;
        public Scope(int part) { _part = part; _from = System.Diagnostics.Stopwatch.GetTimestamp(); }
        public void Dispose()
        {
            if (!Active || _from == 0) return;
            Ms[_part]    += (System.Diagnostics.Stopwatch.GetTimestamp() - _from) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            Count[_part] += 1;
        }
    }

    public static Scope Time(int part) => new Scope(part);

    public static void StrokeStarted()
    {
        for (int i = 0; i < Ms.Length; i++) { Ms[i] = 0; Count[i] = 0; }
        LandscapeTool.PaintMapMsDbg = 0; LandscapeTool.PaintMapBuildsDbg = 0;
        LandscapeTool.UpdateMsDbg   = 0; LandscapeTool.UpdatesDbg        = 0;
        StrokeClock.Restart();
        Active = true;
    }

    public static void StrokeEnded(string tab, int cellsX, int cellsZ, bool locked)
    {
        if (!Active) return;
        Active = false;
        var sb = new System.Text.StringBuilder();
        sb.Append($"[LandscapeMapsTimingDbg] {tab} stroke {StrokeClock.Elapsed.TotalMilliseconds:F0} ms, grid {cellsX}×{cellsZ}, lock {(locked ? "on" : "off")}:");
        for (int i = 0; i < Ms.Length; i++)
            sb.Append($" {Names[i]} {Ms[i]:F1} ms/{Count[i]}x (avg {(Count[i] > 0 ? Ms[i] / Count[i] : 0):F2});");
        sb.Append($" LandscapeTool paint texture {LandscapeTool.PaintMapMsDbg:F1} ms/{LandscapeTool.PaintMapBuildsDbg}x;");
        sb.Append($" LandscapeTool Update {LandscapeTool.UpdateMsDbg:F1} ms/{LandscapeTool.UpdatesDbg}x");
        UnityEngine.Debug.Log(sb.ToString());
    }
}
