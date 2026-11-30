using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// The level select Tab map. Tab shows it, Tab again hides it.
///
/// What it shows is the Level Designer's canvas map: the landscape height map,
/// built from the same data with the same maths (<see cref="LandscapeHillHeight.Surface"/>, the
/// hill points, the painted Landscape Maps, the river and lake cuts), the same way up as the
/// canvas (world max X on the left, min Z at the top). Runs, pools and lakes are cut out of it
/// and show the Cut Colour. The boat is a pointer on top, turned to its heading.
///
/// How it opens, lays out and draws comes from its <see cref="MapTunerPreset"/> (Tools > Level
/// Design > Map Tuner); with none, that preset's defaults. It builds its own screen overlay, so
/// nothing needs wiring beyond the designer data and the boat. The ground is sampled once at Start,
/// and again only when the preset's Resolution changes; a colour change only recolours it.
///
/// First version, 2026-11-16. The old Tab map (node lines, hand-built UI) is in
/// Archive/LevelSelectMapUI/.
/// </summary>
public class LevelSelectMapUI : MonoBehaviour
{
    [Header("Data & Control")]
    [SerializeField] private LevelSelectDesignerData designerData;
    [SerializeField] private LevelSelectBoatControl boatControl;

    [Header("Look")]
    [Tooltip("How the map opens, lays out and draws — tuned in Tools > Level Design > Map Tuner. " +
             "Empty: the Map Tuner Preset's defaults.")]
    [SerializeField] private MapTunerPreset preset;

    private const int MapBlock = 16;            // pixels per side sharing one list of hills and river lines
    private const int PointerTextureSize = 64;

    private LandscapeTool _tool;
    private Rect          _worldRect;           // x/y = min world X/Z, width/height = extent
    private Texture2D     _mapTexture;
    private Texture2D     _pointerTexture;

    // The sampled ground, kept so a colour change only recolours it.
    private float[] _heights;
    private int     _gridW, _gridH, _sampledRes;
    private float   _middle, _lowest, _highest;
    private int     _drawnFrom;

    private CanvasGroup   _group;
    private RectTransform _canvasRect;
    private Canvas        _canvas;
    private Image         _backing;   // the map's frame: the Cut Colour, and the mask the zoomed map is clipped to
    private RectTransform _map;
    private RectTransform _pointer;
    private MapRiverPathsGraphic _rivers;
    private MapPoolsGraphic      _pools;
    private Vector2       _laidOutFor;
    private float         _laidOutPadding = -1f;

    private bool  _isOpen;
    private float _currentAlpha;

    // Zoom (1 = the whole map in the frame) and pan (the map's offset in the frame, in canvas units).
    private float   _zoom = 1f;
    private Vector2 _pan;
    private bool    _dragging;
    private Vector2 _dragFrom;

    // What opening the map paused, to put back when it closes.
    private float          _timeScaleBefore = 1f;
    private bool           _lookLockedBefore;
    private CursorLockMode _cursorLockBefore;
    private bool           _cursorVisibleBefore;

    /// <summary>True while the Tab map is open — the game is paused and the scroll wheel is the map's.</summary>
    public static bool IsOpen { get; private set; }

    private readonly List<int> _nearHills = new(), _nearLifts = new(), _nearCuts = new(), _nearLakes = new();

    private MapTunerPreset Look => MapTunerPreset.Resolve(preset);

    private void Start()
    {
        if (designerData == null)
        {
            Debug.LogWarning("[Tab Map] No Designer Data assigned — the map has nothing to draw.", this);
            return;
        }

        BuildOverlay();
        Redraw();
        BuildRiverPaths();
        BuildPools();
        _group.alpha = 0f;
    }

    private void OnDestroy()
    {
        if (_mapTexture     != null) Destroy(_mapTexture);
        if (_pointerTexture != null) Destroy(_pointerTexture);
    }

    // Leaving the scene (or turning the map off) with it open still hands the game back.
    private void OnDisable()
    {
        if (_isOpen) Close();
    }

    private void Update()
    {
        if (_group == null) return;
        var look = Look;

        // Not over the pause menu: Escape's pause has the game until it resumes.
        if (Input.GetKeyDown(look.toggleKey) && !PauseManager.IsPaused)
        {
            if (_isOpen) Close(); else Open();
        }

        float target = _isOpen ? 1f : 0f;
        _currentAlpha = Mathf.MoveTowards(_currentAlpha, target, Time.unscaledDeltaTime * look.fadeSpeed);
        _group.alpha  = _currentAlpha;

        // Escape's pause menu over the open map: the map steps aside and leaves the menu the game
        // (and the cursor) as it set them.
        if (_isOpen && PauseManager.IsPaused)
        {
            _isOpen = IsOpen = false;
            _dragging = false;
            if (boatControl != null) boatControl.SetLookLocked(_lookLockedBefore);
        }

        if (_isOpen) HoldPaused();
        if (_currentAlpha <= 0f) return;

        if (look.DrawnFingerprint() != _drawnFrom) Redraw();
        if (_canvasRect.rect.size != _laidOutFor || !Mathf.Approximately(look.padding, _laidOutPadding)) LayOut();
        if (_rivers.color != look.riverPathColour) _rivers.color = look.riverPathColour;
        _rivers.SetThickness(look.riverPathThickness);
        if (_pools.color != look.poolColour) _pools.color = look.poolColour;
        _pools.SetSize(look.poolSize);

        if (_isOpen && !PauseManager.IsPaused) ZoomAndPan(look);
        ApplyZoomAndPan();
        UpdatePointer(look);
    }

    // ── Open + close: the game pauses while the map is up ──

    private void Open()
    {
        _isOpen = IsOpen = true;

        _timeScaleBefore     = Time.timeScale;
        _cursorLockBefore    = Cursor.lockState;
        _cursorVisibleBefore = Cursor.visible;
        if (boatControl != null) _lookLockedBefore = boatControl.LookLocked;

        // Each opening starts on the whole map.
        _zoom     = 1f;
        _pan      = Vector2.zero;
        _dragging = false;

        HoldPaused();
    }

    private void Close()
    {
        _isOpen = IsOpen = false;
        _dragging = false;

        if (!PauseManager.IsPaused) Time.timeScale = _timeScaleBefore;
        if (boatControl != null) boatControl.SetLookLocked(_lookLockedBefore);
        Cursor.lockState = _cursorLockBefore;
        Cursor.visible   = _cursorVisibleBefore;
    }

    // Every frame while open, so a resume from the pause menu, or the camera taking the cursor
    // for an orbit, doesn't start the game under the map.
    private void HoldPaused()
    {
        if (!PauseManager.IsPaused) Time.timeScale = 0f;
        if (boatControl != null) boatControl.SetLookLocked(true);   // the mouse is the map's, not the camera's
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible   = true;
    }

    // ── Zoom + pan ──

    // Scroll zooms about the point under the mouse; holding the left button drags the map.
    private void ZoomAndPan(MapTunerPreset look)
    {
        var frame = _backing.rectTransform;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(frame, Input.mousePosition, null, out Vector2 mouse);

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            float wanted = Mathf.Clamp(_zoom * Mathf.Pow(1f + look.zoomStep, scroll), 1f, Mathf.Max(1f, look.maxZoom));
            // The map point under the mouse stays under it.
            Vector2 under = (mouse - _pan) / _zoom;
            _pan  = mouse - under * wanted;
            _zoom = wanted;
        }

        if (Input.GetMouseButtonDown(0)) { _dragging = true; _dragFrom = Input.mousePosition; }
        if (!Input.GetMouseButton(0)) _dragging = false;
        if (_dragging)
        {
            Vector2 now   = Input.mousePosition;
            float   scale = _canvas != null && _canvas.scaleFactor > 0f ? _canvas.scaleFactor : 1f;
            _pan     += (now - _dragFrom) / scale;
            _dragFrom = now;
        }
    }

    // Keeps the map covering its frame, then places it.
    private void ApplyZoomAndPan()
    {
        Vector2 size  = _backing.rectTransform.rect.size;
        Vector2 limit = size * (_zoom - 1f) * 0.5f;
        _pan = new Vector2(Mathf.Clamp(_pan.x, -limit.x, limit.x), Mathf.Clamp(_pan.y, -limit.y, limit.y));

        _map.localScale       = new Vector3(_zoom, _zoom, 1f);
        _map.anchoredPosition = _pan;
    }

    // ── Pools ──

    // Every designer pool, at its node, as big as its own water: its Pool Shape's Pool Radius.
    private void BuildPools()
    {
        var centres = new List<Vector2>();
        var radii   = new List<float>();

        if (designerData.pools != null && designerData.nodes != null)
        {
            foreach (var pool in designerData.pools)
            {
                if (pool == null || string.IsNullOrEmpty(pool.nodeId)) continue;
                var node = designerData.nodes.Find(n => n != null && n.id == pool.nodeId);
                if (node == null) continue;

                centres.Add(new Vector2(node.worldPosition.x, node.worldPosition.z));
                radii.Add(designerData.PoolShapeFor(pool).poolRadius);
            }
        }

        _pools.SetPools(centres, radii, _worldRect);
        Debug.Log($"[Tab Map] {centres.Count} pools.", this);
    }

    // ── River paths ──

    // Every designer path through its nodes, with the channel's half width at each point from the
    // river's own settings: its River Profile's Inner Width, and the node width overrides along it
    // (eased between nodes as the run is built). An end on a pool stops at the pool's water edge.
    private void BuildRiverPaths()
    {
        if (designerData.paths == null || designerData.nodes == null) return;

        var nodes = new Dictionary<string, Vector3>();
        foreach (var node in designerData.nodes)
            if (node != null && !string.IsNullOrEmpty(node.id)) nodes[node.id] = node.worldPosition;

        var allPoints = new List<List<Vector2>>();
        var allHalves = new List<List<float>>();
        const int Pieces = 8;

        foreach (var path in designerData.paths)
        {
            if (path == null || path.nodeIds == null || path.nodeIds.Count < 2) continue;

            var corners = new List<Vector2>(path.nodeIds.Count);
            bool missing = false;
            foreach (string id in path.nodeIds)
            {
                if (!nodes.TryGetValue(id, out var wp)) { missing = true; break; }
                corners.Add(new Vector2(wp.x, wp.z));
            }
            if (missing) continue;

            TrimEndAtPool(corners, path.nodeIds[0], 0, 1);
            TrimEndAtPool(corners, path.nodeIds[path.nodeIds.Count - 1], corners.Count - 1, corners.Count - 2);

            var profile = designerData.ProfileFor(path.riverName);
            var points  = new List<Vector2>();
            var halves  = new List<float>();
            for (int i = 0; i < corners.Count; i++)
            {
                float w = InnerWidthAtNode(profile, path.nodeIds[i]);
                points.Add(corners[i]);
                halves.Add(w * 0.5f);
                if (i == corners.Count - 1) break;

                float next = InnerWidthAtNode(profile, path.nodeIds[i + 1]);
                if (Mathf.Approximately(w, next)) continue;
                for (int k = 1; k < Pieces; k++)
                {
                    float t = (float)k / Pieces;
                    points.Add(Vector2.Lerp(corners[i], corners[i + 1], t));
                    halves.Add(RiverMeshBuilder.EaseWidth(w, next, t, path.angularWidths) * 0.5f);
                }
            }

            allPoints.Add(points);
            allHalves.Add(halves);
        }

        _rivers.SetPaths(allPoints, allHalves, _worldRect);
        Debug.Log($"[Tab Map] {allPoints.Count} river paths.", this);
    }

    private float InnerWidthAtNode(RiverProfile profile, string nodeId)
    {
        var over = designerData.RiverWidthAt(nodeId);
        return over != null && over.enabled ? Mathf.Max(0.001f, over.innerWidth) : profile.innerWidth;
    }

    private void TrimEndAtPool(List<Vector2> points, string nodeId, int end, int neighbour)
    {
        var pool = designerData.PoolAt(nodeId);
        if (pool == null) return;

        float   reach  = designerData.PoolShapeFor(pool).poolRadius;
        Vector2 dir    = points[neighbour] - points[end];
        float   length = dir.magnitude;
        if (length <= reach) return;
        points[end] += dir / length * reach;
    }

    // ── Overlay ──

    private void BuildOverlay()
    {
        var root = new GameObject("Tab Map", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        root.transform.SetParent(transform, false);

        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode   = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        _canvas = canvas;

        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode         = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight  = 0.5f;

        _group = root.GetComponent<CanvasGroup>();
        _group.interactable   = false;
        _group.blocksRaycasts = false;
        _canvasRect = (RectTransform)root.transform;

        // The frame: what shows through where the rivers cut the ground away, and the mask the
        // map is clipped to when zoomed in.
        var backing = new GameObject("Map Frame", typeof(RectTransform), typeof(Image), typeof(RectMask2D));
        backing.transform.SetParent(root.transform, false);
        _backing = backing.GetComponent<Image>();
        _backing.raycastTarget = false;
        Centred((RectTransform)backing.transform);

        // The map fills the frame at zoom 1; zoom scales it and pan moves it.
        var map = new GameObject("Landscape", typeof(RectTransform), typeof(RawImage));
        map.transform.SetParent(backing.transform, false);
        map.GetComponent<RawImage>().raycastTarget = false;
        _map = Centred((RectTransform)map.transform);

        // The river paths and pools, filling the map's rect, under the boat.
        _rivers = Fill<MapRiverPathsGraphic>("River Paths", map.transform);
        _pools  = Fill<MapPoolsGraphic>("Pools", map.transform);

        var pointer = new GameObject("Boat", typeof(RectTransform), typeof(RawImage));
        pointer.transform.SetParent(map.transform, false);
        pointer.GetComponent<RawImage>().raycastTarget = false;
        _pointer = Centred((RectTransform)pointer.transform);
    }

    private static T Fill<T>(string name, Transform parent) where T : MaskableGraphic
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(T));
        go.transform.SetParent(parent, false);
        var r = (RectTransform)go.transform;
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        var g = go.GetComponent<T>();
        g.raycastTarget = false;
        return g;
    }

    private static RectTransform Centred(RectTransform r)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0.5f, 0.5f);
        r.anchoredPosition = Vector2.zero;
        return r;
    }

    // Fits the map inside the screen less the padding, keeping its shape.
    private void LayOut()
    {
        float padding = Look.padding;
        _laidOutFor     = _canvasRect.rect.size;
        _laidOutPadding = padding;
        if (_worldRect.width <= 0f || _worldRect.height <= 0f) return;

        float availW = Mathf.Max(1f, _laidOutFor.x - padding * 2f);
        float availH = Mathf.Max(1f, _laidOutFor.y - padding * 2f);
        float scale  = Mathf.Min(availW / _worldRect.width, availH / _worldRect.height);
        var   size   = new Vector2(_worldRect.width * scale, _worldRect.height * scale);

        _map.sizeDelta = size;
        _backing.rectTransform.sizeDelta = size;
    }

    private void UpdatePointer(MapTunerPreset look)
    {
        Transform boat = boatControl != null ? boatControl.BoatTransform : null;
        if (boat == null || _worldRect.width <= 0f || _worldRect.height <= 0f)
        {
            _pointer.gameObject.SetActive(false);
            return;
        }
        _pointer.gameObject.SetActive(true);
        _pointer.sizeDelta  = new Vector2(look.pointerSize, look.pointerSize);
        _pointer.localScale = new Vector3(1f / _zoom, 1f / _zoom, 1f);   // the same size at any zoom

        // The canvas way up: screen right is world -X, screen up is world -Z.
        Vector3 p = boat.position;
        float   u = (_worldRect.xMax - p.x) / _worldRect.width;
        float   v = (_worldRect.yMax - p.z) / _worldRect.height;
        Vector2 size = _map.rect.size;
        _pointer.anchoredPosition = new Vector2((u - 0.5f) * size.x, (v - 0.5f) * size.y);

        Vector3 f = boat.forward;
        if (f.x * f.x + f.z * f.z > 1e-6f)
        {
            float angle = Mathf.Atan2(-f.z, -f.x) * Mathf.Rad2Deg - 90f;   // the arrow is drawn pointing up
            _pointer.localRotation = Quaternion.Euler(0f, 0f, angle);
        }
    }

    // ── Drawing ──

    // Samples the ground again if the Resolution moved, then recolours it and redraws the arrow.
    private void Redraw()
    {
        var look = Look;
        int res  = Mathf.Clamp(look.resolution, 16, 2048);

        if (_heights == null || res != _sampledRes)
        {
            if (!SampleLandscape(res)) { _drawnFrom = look.DrawnFingerprint(); return; }
        }

        ColourLandscape(look);
        _backing.color = look.cutColour;

        if (_pointerTexture != null) Destroy(_pointerTexture);
        _pointerTexture = BuildPointerTexture(PointerTextureSize, look);
        _pointer.GetComponent<RawImage>().texture = _pointerTexture;

        _drawnFrom = look.DrawnFingerprint();
        LayOut();
    }

    // The canvas landscape map's heights (LevelDesigner.LandscapeMap): smooth height,
    // no rocky noise, NaN where a run, pool or lake cuts the ground away.
    private bool SampleLandscape(int resolution)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        if (designerData.landscapeTilesX <= 0 || designerData.landscapeTilesZ <= 0 || designerData.landscapeTileSize <= 0f)
        {
            Debug.LogWarning("[Tab Map] The designer data has no landscape tile area — nothing to draw.", this);
            return false;
        }

        if (_tool == null) _tool = FindAnyObjectByType<LandscapeTool>();

        float tile = designerData.landscapeTileSize;
        _worldRect = new Rect(designerData.landscapeOffset.x, designerData.landscapeOffset.y,
                              designerData.landscapeTilesX * tile, designerData.landscapeTilesZ * tile);

        float extent = Mathf.Max(_worldRect.width, _worldRect.height);
        int   w      = Mathf.Max(2, Mathf.RoundToInt(resolution * _worldRect.width  / extent));
        int   h      = Mathf.Max(2, Mathf.RoundToInt(resolution * _worldRect.height / extent));
        float stepX  = _worldRect.width  / w;
        float stepZ  = _worldRect.height / h;

        var hills = designerData.hillPointsOn ? designerData.hillPoints
                                              : new List<LevelSelectDesignerData.LandscapeHillPoint>();
        float globalHeight = _tool != null ? _tool.heightMultiplier : 1f;

        var surface = LandscapeHillHeight.BuildSurface(
            hills, globalHeight, designerData.landscapeNoiseScale,
            _tool != null ? _tool.riverEdgePoints   : null,
            _tool != null ? _tool.riverEdgeReach    : null,
            _tool != null ? _tool.riverEdgeStrength : null,
            null,
            _tool != null ? _tool.riverEdgeCutGap   : null,
            _tool != null ? _tool.riverEdgeSmooth   : null,
            _tool != null ? _tool.maps              : null,
            _tool != null ? _tool.mapArea           : default);
        if (_tool != null) surface.SetLakes(_tool.lakeCutPoints, _tool.lakeCutCounts, _tool.lakeCutGaps);

        float baseY = designerData.landscapeWorldY + designerData.landscapeHeightOffset;

        // The gradient's middle: the top of the base hill (the biggest hill point over 50 radius),
        // or the tile base with none.
        LevelSelectDesignerData.LandscapeHillPoint baseHill = null;
        foreach (var hp in hills)
            if (hp != null && hp.scale > 50f && (baseHill == null || hp.scale > baseHill.scale))
                baseHill = hp;
        float middle = baseHill != null ? baseHill.height * globalHeight : 0f;

        // Pixel (i, j): i runs left to right (world X high to low), j bottom to top (world Z high
        // to low) — a texture's row 0 is at the bottom, as it is on the canvas.
        Vector2 Xz(int i, int j) => new Vector2(_worldRect.xMax - (i + 0.5f) * stepX,
                                                _worldRect.yMax - (j + 0.5f) * stepZ);

        var heights = new float[w * h];
        float lowest = middle, highest = middle;
        for (int bj = 0; bj < h; bj += MapBlock)
        for (int bi = 0; bi < w; bi += MapBlock)
        {
            int ei = Mathf.Min(bi + MapBlock, w);
            int ej = Mathf.Min(bj + MapBlock, h);
            Vector2 a = Xz(bi, bj), b = Xz(ei - 1, ej - 1);
            FindNear(surface, Mathf.Min(a.x, b.x), Mathf.Max(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.y, b.y));

            for (int j = bj; j < ej; j++)
            for (int i = bi; i < ei; i++)
            {
                int     k  = j * w + i;
                Vector2 xz = Xz(i, j);
                if (surface.Cut(xz) < 0f) { heights[k] = float.NaN; continue; }

                float height = surface.SmoothHeight(xz, baseY);
                heights[k] = height;
                if (height < lowest)  lowest  = height;
                if (height > highest) highest = height;
            }
        }

        _heights    = heights;
        _gridW      = w;
        _gridH      = h;
        _sampledRes = resolution;
        _middle     = middle;
        _lowest     = lowest;
        _highest    = highest;

        Debug.Log($"[Tab Map] Sampled {w}×{h} over X {_worldRect.xMin:0.#}..{_worldRect.xMax:0.#}, " +
                  $"Z {_worldRect.yMin:0.#}..{_worldRect.yMax:0.#} in {watch.Elapsed.TotalMilliseconds:0} ms " +
                  $"({surface.hillCount} hills, {surface.edgeCount} river edge points, " +
                  $"landscape {(_tool != null ? _tool.name : "NOT FOUND")}).", this);
        return true;
    }

    // The Height Gradient: left the lowest ground on the map, middle the base hill's top, right the
    // highest. Read once into a table. Cut ground is left clear, so the Cut Colour shows through.
    private void ColourLandscape(MapTunerPreset look)
    {
        var grad  = look.heightGradient ?? MapTunerPreset.DefaultGradient();
        var table = new Color32[256];
        for (int n = 0; n < table.Length; n++) table[n] = grad.Evaluate(n / (table.Length - 1f));

        float up = Mathf.Max(_highest - _middle, 1e-3f), down = Mathf.Max(_middle - _lowest, 1e-3f);
        var pixels = new Color32[_gridW * _gridH];
        for (int k = 0; k < pixels.Length; k++)
        {
            float c = _heights[k];
            if (float.IsNaN(c)) { pixels[k] = new Color32(0, 0, 0, 0); continue; }

            float above = c - _middle;
            float t = Mathf.Clamp01(above >= 0f ? 0.5f + 0.5f * above / up : 0.5f - 0.5f * -above / down);
            var   col = table[Mathf.RoundToInt(t * (table.Length - 1))];
            col.a = 255;
            pixels[k] = col;
        }

        if (_mapTexture == null || _mapTexture.width != _gridW || _mapTexture.height != _gridH)
        {
            if (_mapTexture != null) Destroy(_mapTexture);
            _mapTexture = new Texture2D(_gridW, _gridH, TextureFormat.RGBA32, false)
            {
                name       = "Tab Map Landscape",
                filterMode = FilterMode.Bilinear,
                wrapMode   = TextureWrapMode.Clamp,
            };
        }
        _mapTexture.SetPixels32(pixels);
        _mapTexture.Apply(false);
        _map.GetComponent<RawImage>().texture = _mapTexture;
    }

    // The hills and river lines that can reach this block of pixels — as the canvas map does.
    private void FindNear(LandscapeHillHeight.Surface s, float minX, float maxX, float minZ, float maxZ)
    {
        _nearHills.Clear();
        _nearLifts.Clear();
        _nearCuts.Clear();

        for (int i = 0; i < s.hillCount; i++)
        {
            Vector4 hill   = s.hills[i];
            float   radius = hill.w;
            if (radius <= 0f) continue;

            float nx = Mathf.Clamp(hill.x, minX, maxX);
            float nz = Mathf.Clamp(hill.z, minZ, maxZ);
            float dx = hill.x - nx, dz = hill.z - nz;
            if (dx * dx + dz * dz < radius * radius) _nearHills.Add(i);
        }

        for (int i = 0; i < s.edgeCount; i++)
        {
            Vector4 p    = s.edgePoints[i];
            Vector4 q    = s.EdgeEnd(i);
            float   half = Mathf.Max(Mathf.Abs(p.w), Mathf.Abs(q.w));

            if (Overlaps(p, q, half + 0.1f, minX, maxX, minZ, maxZ)) _nearCuts.Add(i);

            float reach = s.edgeReach[i] * (1f + LandscapeTool.RiverEdgeSmoothAt(s.edgeSmooth, i));
            if (reach >= 0f && Overlaps(p, q, half + reach + 0.1f, minX, maxX, minZ, maxZ)) _nearLifts.Add(i);
        }

        s.nearHills = _nearHills;
        s.nearLifts = _nearLifts;
        s.nearCuts  = _nearCuts;
        s.FindNearLakes(_nearLakes, minX, maxX, minZ, maxZ, 0.1f);
        s.nearLakes = _nearLakes;
    }

    private static bool Overlaps(Vector4 p, Vector4 q, float grow, float minX, float maxX, float minZ, float maxZ)
        => Mathf.Max(p.x, q.x) + grow >= minX && Mathf.Min(p.x, q.x) - grow <= maxX &&
           Mathf.Max(p.z, q.z) + grow >= minZ && Mathf.Min(p.z, q.z) - grow <= maxZ;

    // ── Boat pointer ──

    // An arrowhead pointing up in the Pointer Colour, edged in the Pointer Edge Colour.
    private static Texture2D BuildPointerTexture(int size, MapTunerPreset look)
    {
        Vector2[] shape =
        {
            new Vector2(0.50f, 0.96f),   // tip
            new Vector2(0.86f, 0.06f),
            new Vector2(0.50f, 0.28f),   // notch
            new Vector2(0.14f, 0.06f),
        };
        float edge = look.pointerEdgeWidth, soft = 1.5f / size;   // edge width, anti-alias width (0–1 of the texture)

        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name       = "Tab Map Boat",
            filterMode = FilterMode.Bilinear,
            wrapMode   = TextureWrapMode.Clamp,
        };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var   p    = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
            float dist = DistanceToOutline(shape, p);
            float sd   = Inside(shape, p) ? -dist : dist;   // negative inside

            float alpha = Mathf.Clamp01(0.5f - sd / soft);
            float fill  = edge <= 0f ? 1f : Mathf.Clamp01((-sd - edge) / soft + 0.5f);
            Color c     = Color.Lerp(look.pointerEdgeColour, look.pointerColour, fill);
            c.a *= alpha;
            px[y * size + x] = c;
        }
        tex.SetPixels32(px);
        tex.Apply(false);
        return tex;
    }

    private static bool Inside(Vector2[] poly, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[i], b = poly[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    private static float DistanceToOutline(Vector2[] poly, Vector2 p)
    {
        float best = float.MaxValue;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[j], ab = poly[i] - a;
            float   t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-9f));
            best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
        }
        return best;
    }
}
