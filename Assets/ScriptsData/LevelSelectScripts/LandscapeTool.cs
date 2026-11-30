using UnityEngine;
using System.Collections.Generic;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// The level select landscape. The hills, their rocky noise and the river edges are BAKED into
/// each tile's mesh (see <see cref="LandscapeTileBaker"/>) — nothing about their shape is worked
/// out on the GPU. A tile is re-baked only when something that reaches it changes: a hill handle
/// moved, scaled, added or removed, the Height Multiplier or noise scale, the river edges, or the
/// tile itself. Edit mode only; in play the saved meshes are just drawn.
///
/// The baked meshes are saved as assets in the generated folder, so a scene reload or a build
/// needs no bake.
/// </summary>
[ExecuteAlways]
public class LandscapeTool : MonoBehaviour
{
    [Header("Settings")]
    [Tooltip("The landscape material. Assigned by the Level Designer.")]
    public Material targetMaterial;
    public Transform hillHandlesParent;
    [Range(0, 10)] public float heightMultiplier = 1.0f;

    [Tooltip("Frequency of the rocky noise on hills that have a Noise amount. Set by the Level " +
             "Select Designer.")]
    public float noiseScale = 0.25f;

    /// <summary>Most river edge points traced into the landscape.</summary>
    public const int MaxRiverEdgePoints = 256;

    // Where the river runs and pools stand, traced by the Level Select Designer whenever they are
    // built. Every run and pool is here, as long as at least one path has Landscape Influence on:
    // the landscape is cut away inside all of them, and lifted round the ones whose path asks.
    //   xyz  a point on a run's centreline, at its rim top (a pool: its centre)
    //   w    half the outer width (a pool: its outer radius); NEGATIVE where the line ends here,
    //        so the next point starts a new one. A point on its own is a disc.
    // Reach, one per point: the path's Influence Distance, or negative for cut-only.
    // Strength, one per point: the path's Influence Strength, 0..1 (missing reads as 1).
    // Shelf, one per point: negative (or missing) for the usual lift, just under the rim top. A
    // run with its outer walls off has the ground run straight onto its rim instead: lifted to
    // the rim top exactly and held level this far past its outer edge before easing back.
    // Cut gap, one per point: the path's Cutout Gap — how far past the outer edge the ground is
    // cut away, negative to tuck it in under the rim (missing reads as the default tuck).
    // Smooth, one per point: the path's Smooth Factor — the rocky noise is calmed over the reach
    // times (1 + this), so further out than the ground is lifted (missing reads as 0).
    [HideInInspector] public List<Vector4> riverEdgePoints   = new();
    [HideInInspector] public List<float>   riverEdgeReach    = new();
    [HideInInspector] public List<float>   riverEdgeStrength = new();
    [HideInInspector] public List<float>   riverEdgeShelf    = new();
    [HideInInspector] public List<float>   riverEdgeCutGap   = new();
    [HideInInspector] public List<float>   riverEdgeSmooth   = new();

    // Every generated lake's outer edge, traced by the designer: the ground is cut away inside it
    // exactly, however the lake is shaped.
    //   lakeCutPoints  world XZ round each outer edge, one lake after another
    //   lakeCutCounts  how many of those points each lake has
    //   lakeCutGaps    each lake's Cutout Gap, as a path's (negative tucks it in under the rim)
    [HideInInspector] public List<Vector2> lakeCutPoints = new();
    [HideInInspector] public List<int>     lakeCutCounts = new();
    [HideInInspector] public List<float>   lakeCutGaps   = new();

    // The painted base height, rocky noise and Texture maps, pushed by the Landscape Maps Tuner (its
    // working copy, while Apply Live is on) or the Level Designer (the level's preset), laid over
    // mapArea — the tile area: x/y the min world X/Z, width/height its extent.
    [HideInInspector] public LandscapeMaps maps    = new();
    [HideInInspector] public Rect          mapArea;

    /// <summary>The only thing the landscape shader still reads: the grain of the noise lean.</summary>
    static readonly int NoiseScaleId = Shader.PropertyToID("_HillNoiseScale");

    // The painted Texture map, as the landscape shader reads it: one texel per cell, r Red, g Blue,
    // b Yellow (how much of the cell each is, 0–1), laid over the grid's own world area. Not baked
    // into the tiles — the shader blends between the cells itself, so painting shows without a re-bake.
    static readonly int PaintMapId  = Shader.PropertyToID("_LandscapePaintMap");
    static readonly int PaintAreaId = Shader.PropertyToID("_LandscapePaintArea");
    static readonly int PaintSizeId = Shader.PropertyToID("_LandscapePaintSize");

    private Texture2D _paintMap;
    private Color32[] _paintPixels;
    private int       _paintVersion = 1, _paintBuiltVersion;

    // Bumped whenever the bake itself changes, so every tile re-bakes once.
    const int BakeVersion = 1;

    private readonly List<Transform> _hillHandles = new();
    private readonly LandscapeHillHeight.Surface _surface = new();

    // What each tile was last baked from. Each tick compares what reaches a tile against this,
    // and only the tiles that differ re-bake.
    private readonly Dictionary<LandscapeTileMesh, ulong> _bakedFrom = new();

    void OnEnable()
    {
        PushNoiseScale();
        ClearOldPropertyBlocks();
        MarkDirty();
    }

    void OnTransformChildrenChanged() => MarkDirty();
    void OnValidate()                 => MarkDirty();

    void OnDisable()
    {
        // The shader falls back to everything Landscape rather than reading a texture now gone.
        Shader.SetGlobalVector(PaintSizeId, Vector4.zero);
        Shader.SetGlobalTexture(PaintMapId, Texture2D.blackTexture);
        if (_paintMap != null) DestroyImmediate(_paintMap);
        _paintMap = null;
    }

    /// <summary>
    /// Something a tile is baked from changed (a tile's size or subdivisions, the river edges):
    /// asks for an edit-mode tick, which re-bakes whatever it reaches. The Texture map is rebuilt
    /// on that tick too.
    /// </summary>
    public void MarkDirty()
    {
        _paintVersion++;
#if UNITY_EDITOR
        EditorApplication.QueuePlayerLoopUpdate();
#endif
    }

    // TEMPORARY — [LandscapeMapsTimingDbg] (LandscapeMapsTuner.Brush.cs reads these).
    public static double PaintMapMsDbg, UpdateMsDbg;
    public static int    PaintMapBuildsDbg, UpdatesDbg;

    void Update()
    {
        long updateFromDbg = System.Diagnostics.Stopwatch.GetTimestamp();   // TEMPORARY
        try { UpdateTimed(); }
        finally
        {
            UpdateMsDbg += (System.Diagnostics.Stopwatch.GetTimestamp() - updateFromDbg) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            UpdatesDbg++;
        }
    }

    void UpdateTimed()
    {
        // A bare global: no value is kept on the material, so it is sent every tick.
        PushNoiseScale();
        long paintFromDbg = System.Diagnostics.Stopwatch.GetTimestamp();   // TEMPORARY
        bool paintBuildsDbg = _paintBuiltVersion != _paintVersion;
        PushPaintMap();
        if (paintBuildsDbg)
        {
            PaintMapMsDbg += (System.Diagnostics.Stopwatch.GetTimestamp() - paintFromDbg) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            PaintMapBuildsDbg++;
        }

        if (Application.isPlaying) return;

        // Edit mode only ticks when something in the scene changes, so every tick checks every
        // tile — cheap, as each only re-bakes if what reaches it is different. That catches a tile
        // moved (the Height Offset) as well as everything the tool is told about.
        ReadHills();

        _surface.globalHeight = heightMultiplier;
        _surface.noiseScale   = noiseScale;
        _surface.edgePoints   = riverEdgePoints;
        _surface.edgeReach    = riverEdgeReach;
        _surface.edgeStrength = riverEdgeStrength;
        _surface.edgeShelf    = riverEdgeShelf;
        _surface.edgeCutGap   = riverEdgeCutGap;
        _surface.edgeSmooth   = riverEdgeSmooth;
        _surface.edgeCount    = Mathf.Min(riverEdgePoints.Count, riverEdgeReach.Count, MaxRiverEdgePoints);
        _surface.SetLakes(lakeCutPoints, lakeCutCounts, lakeCutGaps);
        _surface.maps         = maps != null && !maps.IsEmpty ? maps : null;
        _surface.mapArea      = mapArea;

        foreach (var tile in GetComponentsInChildren<LandscapeTileMesh>())
            BakeIfChanged(tile);
    }

    void PushNoiseScale() => Shader.SetGlobalFloat(NoiseScaleId, noiseScale);

    /// <summary>
    /// Sends the painted Texture map to the landscape shader every tick: the texture (rebuilt only
    /// when the maps change), the world area it lies over, and its cell count. With nothing painted
    /// the size goes out as zero, which the shader reads as all Landscape before it samples.
    /// </summary>
    void PushPaintMap()
    {
        if (maps != null && maps.NeedsTextureUpgrade) { maps.UpgradeTexture(); _paintVersion++; }   // a legacy one-colour painting
        var grid = maps != null && !maps.PaintIsEmpty ? maps.paintRed : null;
        var area = grid != null ? grid.AreaOr(mapArea) : default;
        if (grid == null || grid.IsEmpty || area.width <= 0f || area.height <= 0f)
        {
            Shader.SetGlobalVector(PaintSizeId, Vector4.zero);
            Shader.SetGlobalTexture(PaintMapId, Texture2D.blackTexture);
            return;
        }

        int w = grid.cellsX, h = grid.cellsZ;
        if (_paintMap == null || _paintMap.width != w || _paintMap.height != h)
        {
            if (_paintMap != null) DestroyImmediate(_paintMap);
            _paintMap = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
            {
                name       = "LandscapePaintMap",
                hideFlags  = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Point,   // the shader reads cells by Load and blends them itself
                wrapMode   = TextureWrapMode.Clamp,
            };
            _paintBuiltVersion = 0;
        }

        if (_paintBuiltVersion != _paintVersion)
        {
            if (_paintPixels == null || _paintPixels.Length != w * h) _paintPixels = new Color32[w * h];
            float[] red = maps.paintRed.cells, blue = maps.paintBlue.cells, yellow = maps.paintYellow.cells;
            for (int i = 0; i < w * h; i++)
                _paintPixels[i] = new Color32(Byte(red, i), Byte(blue, i), Byte(yellow, i), 255);

            static byte Byte(float[] cells, int i)
                => cells != null && i < cells.Length ? (byte)Mathf.RoundToInt(Mathf.Clamp01(cells[i]) * 255f) : (byte)0;
            _paintMap.SetPixels32(_paintPixels);
            _paintMap.Apply(false);
            _paintBuiltVersion = _paintVersion;
        }

        Shader.SetGlobalTexture(PaintMapId, _paintMap);
        // xy the area's min world X/Z, zw one over its width/depth.
        Shader.SetGlobalVector(PaintAreaId, new Vector4(area.xMin, area.yMin, 1f / area.width, 1f / area.height));
        // xy the cell count, z 1 = painted.
        Shader.SetGlobalVector(PaintSizeId, new Vector4(w, h, 1f, 0f));
    }

    // The landscape used to be raised in its shader from a property block on every tile. The
    // block would keep the tiles out of the SRP batcher for nothing now, so it is cleared.
    void ClearOldPropertyBlocks()
    {
        foreach (var tile in GetComponentsInChildren<LandscapeTileMesh>())
        {
            var r = tile.GetComponent<Renderer>();
            if (r != null && r.HasPropertyBlock()) r.SetPropertyBlock(null);
        }
    }

    /// <summary>
    /// Replaces the river edges the landscape is lifted to and cut round. Called by the Level
    /// Select Designer when runs or pools are built, or a path's Landscape Influence changes.
    /// </summary>
    public void SetRiverEdges(IList<Vector4> points, IList<float> reach, IList<float> strength,
                              IList<float> shelf = null, IList<float> cutGap = null,
                              IList<float> smooth = null)
    {
        riverEdgePoints   = points   != null ? new List<Vector4>(points) : new List<Vector4>();
        riverEdgeReach    = reach    != null ? new List<float>(reach)    : new List<float>();
        riverEdgeStrength = strength != null ? new List<float>(strength) : new List<float>();
        riverEdgeShelf    = shelf    != null ? new List<float>(shelf)    : new List<float>();
        riverEdgeCutGap   = cutGap   != null ? new List<float>(cutGap)   : new List<float>();
        riverEdgeSmooth   = smooth   != null ? new List<float>(smooth)   : new List<float>();
        MarkDirty();
    }

    /// <summary>
    /// Replaces the lakes' outer edges the landscape is cut away inside. Called by the designer
    /// whenever lakes are built or removed.
    /// </summary>
    public void SetLakeCuts(IList<Vector2> points, IList<int> counts, IList<float> gaps)
    {
        lakeCutPoints = points != null ? new List<Vector2>(points) : new List<Vector2>();
        lakeCutCounts = counts != null ? new List<int>(counts)     : new List<int>();
        lakeCutGaps   = gaps   != null ? new List<float>(gaps)     : new List<float>();
        MarkDirty();
    }

    /// <summary>
    /// Replaces the painted maps the ground is raised and roughened by. Called by the Landscape Maps
    /// Tuner whenever its working copy changes, and by the Level Designer when the level's preset
    /// is picked; tiles they reach re-bake.
    /// </summary>
    public void SetMaps(LandscapeMaps source, Rect area)
    {
        maps ??= new LandscapeMaps();
        if (source != null) maps.CopyFrom(source);
        else                maps = new LandscapeMaps();
        mapArea = area;
        MarkDirty();
    }

    /// <summary>A traced point's Influence Strength; 1 where none was traced (edges traced before it existed).</summary>
    public static float RiverEdgeStrengthAt(IList<float> strength, int i)
        => strength != null && i < strength.Count ? Mathf.Clamp01(strength[i]) : 1f;

    /// <summary>A traced point's shelf: negative for the usual lift, where none was traced too.</summary>
    public static float RiverEdgeShelfAt(IList<float> shelf, int i)
        => shelf != null && i < shelf.Count ? shelf[i] : -1f;

    /// <summary>A traced point's Cutout Gap; the default tuck under the rim where none was traced.</summary>
    public static float RiverEdgeCutGapAt(IList<float> cutGap, int i)
        => cutGap != null && i < cutGap.Count ? cutGap[i] : -LandscapeHillHeight.RiverEdgeTuck;

    /// <summary>A traced point's Smooth Factor; 0 where none was traced.</summary>
    public static float RiverEdgeSmoothAt(IList<float> smooth, int i)
        => smooth != null && i < smooth.Count ? Mathf.Max(0f, smooth[i]) : 0f;

    // Reads the hill handles into the surface, so a handle dragged, scaled, added or removed is
    // caught without anything having to report it.
    void ReadHills()
    {
        _hillHandles.Clear();
        Transform source = hillHandlesParent != null ? hillHandlesParent : transform;
        foreach (Transform child in source)
            _hillHandles.Add(child);

        int count = Mathf.Min(_hillHandles.Count, LandscapeHillHeight.MaxHills);
        _surface.hillCount = count;

        for (int i = 0; i < count; i++)
        {
            var handle = _hillHandles[i];
            if (handle == null) continue;

            Vector3 pos    = handle.position;
            var     hill   = new Vector4(pos.x, pos.y, pos.z, handle.localScale.x);
            var     hp     = handle.GetComponent<HillPoint>();
            float   sharp  = hp != null ? 1f - Mathf.Clamp01(hp.smoothness) : 0f;
            float   noise  = hp != null ? Mathf.Clamp01(hp.noise) : 0f;

            _surface.hills[i]     = hill;
            _surface.sharpness[i] = sharp;
            _surface.noise[i]     = noise;
        }
    }

    // ── Baking ──

    void BakeIfChanged(LandscapeTileMesh tile)
    {
        var filter = tile.GetComponent<MeshFilter>();
        if (filter == null) return;

        Transform t     = tile.transform;
        int       cellsX = Mathf.Max(1, tile.subdivisionsX);
        int       cellsZ = Mathf.Max(1, tile.subdivisionsZ);

        Vector3 a = t.TransformPoint(Vector3.zero);
        Vector3 b = t.TransformPoint(new Vector3(tile.width, 0f, tile.depth));
        float minX = Mathf.Min(a.x, b.x), maxX = Mathf.Max(a.x, b.x);
        float minZ = Mathf.Min(a.z, b.z), maxZ = Mathf.Max(a.z, b.z);

        Vector3 cell      = t.TransformVector(new Vector3(tile.width / cellsX, 0f, tile.depth / cellsZ));
        float   cellReach = new Vector2(cell.x, cell.z).magnitude;

        FindNear(minX, maxX, minZ, maxZ, cellReach);

        ulong from = Fingerprint(tile, cellsX, cellsZ, minX, maxX, minZ, maxZ);
        bool  have = _bakedFrom.TryGetValue(tile, out ulong was) && was == from && IsBaked(tile, filter);
        if (have) return;

        var mesh = MeshFor(tile, filter);
        LandscapeTileBaker.Bake(mesh, _surface, t, tile.width, tile.depth, cellsX, cellsZ, tile.edgeSplit);
        _bakedFrom[tile] = from;

        var r = tile.GetComponent<Renderer>();
        if (r != null) r.ResetLocalBounds();   // the mesh's own box is right now

#if UNITY_EDITOR
        if (EditorUtility.IsPersistent(mesh)) EditorUtility.SetDirty(mesh);
#endif
    }

    // The hills and river lines that can reach this tile — everything else is too far away to
    // change a single vertex of it.
    readonly List<int> _nearHills = new(), _nearLifts = new(), _nearCuts = new(), _nearLakes = new();

    void FindNear(float minX, float maxX, float minZ, float maxZ, float cellReach)
    {
        _nearHills.Clear();
        _nearLifts.Clear();
        _nearCuts.Clear();

        // The normal is measured a step away, so a hill just past the tile still tilts its edge.
        float pad = LandscapeHillHeight.NormalStep;
        for (int i = 0; i < _surface.hillCount; i++)
        {
            Vector4 hill   = _surface.hills[i];
            float   radius = hill.w;
            if (radius <= 0f) continue;

            float nx = Mathf.Clamp(hill.x, minX - pad, maxX + pad);
            float nz = Mathf.Clamp(hill.z, minZ - pad, maxZ + pad);
            float dx = hill.x - nx, dz = hill.z - nz;
            if (dx * dx + dz * dz < radius * radius) _nearHills.Add(i);
        }

        for (int i = 0; i < _surface.edgeCount; i++)
        {
            Vector4 p    = _surface.edgePoints[i];
            Vector4 q    = _surface.EdgeEnd(i);
            float   half = Mathf.Max(Mathf.Abs(p.w), Mathf.Abs(q.w));

            // The cut is looked at a cell past the tile (to meet the next tile cleanly), and a line
            // only matters there within a couple of cells of its edge.
            float gap = Mathf.Max(0f, RiverEdgeCutGapAt(_surface.edgeCutGap, i));
            if (Overlaps(p, q, half + gap + 3f * cellReach, minX, maxX, minZ, maxZ)) _nearCuts.Add(i);

            float reach = _surface.edgeReach[i] * (1f + RiverEdgeSmoothAt(_surface.edgeSmooth, i));
            float shelf = Mathf.Max(0f, RiverEdgeShelfAt(_surface.edgeShelf, i));
            if (reach >= 0f && Overlaps(p, q, half + shelf + reach + pad, minX, maxX, minZ, maxZ)) _nearLifts.Add(i);
        }

        _surface.FindNearLakes(_nearLakes, minX, maxX, minZ, maxZ, 3f * cellReach);

        _surface.nearHills = _nearHills;
        _surface.nearLifts = _nearLifts;
        _surface.nearCuts  = _nearCuts;
        _surface.nearLakes = _nearLakes;
    }

    static bool Overlaps(Vector4 p, Vector4 q, float grow, float minX, float maxX, float minZ, float maxZ)
        => Mathf.Max(p.x, q.x) + grow >= minX && Mathf.Min(p.x, q.x) - grow <= maxX &&
           Mathf.Max(p.z, q.z) + grow >= minZ && Mathf.Min(p.z, q.z) - grow <= maxZ;

    // Everything this tile's bake depends on, boiled down to one number.
    ulong Fingerprint(LandscapeTileMesh tile, int cellsX, int cellsZ,
                      float minX, float maxX, float minZ, float maxZ)
    {
        ulong h = 14695981039346656037ul;
        void Add(float v) { unchecked { h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(v)) * 1099511628211ul; } }
        void AddV(Vector4 v) { Add(v.x); Add(v.y); Add(v.z); Add(v.w); }

        Add(BakeVersion);
        Add(tile.edgeSplit);
        Matrix4x4 m = tile.transform.localToWorldMatrix;
        for (int k = 0; k < 16; k++) Add(m[k]);
        Add(tile.width); Add(tile.depth); Add(cellsX); Add(cellsZ);
        Add(heightMultiplier); Add(noiseScale);

        foreach (int i in _nearHills)
        {
            Add(i); AddV(_surface.hills[i]); Add(_surface.sharpness[i]); Add(_surface.noise[i]);
        }
        Add(-1f);
        foreach (int i in _nearLifts)
        {
            Add(i); AddV(_surface.edgePoints[i]); AddV(_surface.EdgeEnd(i)); Add(_surface.edgeReach[i]);
            Add(RiverEdgeStrengthAt(_surface.edgeStrength, i));
            Add(RiverEdgeShelfAt(_surface.edgeShelf, i));
            Add(RiverEdgeSmoothAt(_surface.edgeSmooth, i));
        }
        Add(-2f);
        foreach (int i in _nearCuts)
        {
            Add(i); AddV(_surface.edgePoints[i]); AddV(_surface.EdgeEnd(i));
            Add(RiverEdgeCutGapAt(_surface.edgeCutGap, i));
        }
        Add(-3f);
        foreach (int i in _nearLakes)
        {
            Add(i); Add(_surface.LakeGap(i));
            _surface.ForEachLakePoint(i, p => { Add(p.x); Add(p.y); });
            Add(-4f);
        }
        Add(-5f);
        // The painted cells that reach this tile — padded a normal step, as the hills are.
        float pad = LandscapeHillHeight.NormalStep;
        if (_surface.maps != null)
            _surface.maps.Fingerprint(mapArea, minX - pad, maxX + pad, minZ - pad, maxZ + pad, Add);
        return h;
    }

    // ── Where the baked mesh lives ──

#if UNITY_EDITOR
    const string BakedDir = "Assets/Prefab/LevelSelectPrefabs/Generated";

    static string AssetNameFor(LandscapeTileMesh tile)
    {
        // Named by scene and place, so a regenerate over the same layout reuses the same assets.
        Vector3 p = tile.transform.position;
        return $"LandscapeTile_{tile.gameObject.scene.name}_{Mathf.RoundToInt(p.x * 100f)}_{Mathf.RoundToInt(p.z * 100f)}";
    }
#endif

    static bool IsBaked(LandscapeTileMesh tile, MeshFilter filter)
    {
#if UNITY_EDITOR
        return filter.sharedMesh != null && EditorUtility.IsPersistent(filter.sharedMesh) &&
               filter.sharedMesh.name == AssetNameFor(tile);
#else
        return filter.sharedMesh != null;
#endif
    }

    // The tile's saved mesh asset, made if it has none yet, and pointed to by the tile.
    Mesh MeshFor(LandscapeTileMesh tile, MeshFilter filter)
    {
#if UNITY_EDITOR
        if (IsBaked(tile, filter)) return filter.sharedMesh;

        string name = AssetNameFor(tile);
        string path = $"{BakedDir}/{name}.asset";

        // Not saved while the scene itself has never been saved: there is no name to file it under.
        if (string.IsNullOrEmpty(tile.gameObject.scene.name) || !AssetDatabase.IsValidFolder(BakedDir))
            return LooseMesh(filter);

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            mesh = new Mesh { name = name };
            AssetDatabase.CreateAsset(mesh, path);
        }

        filter.sharedMesh = mesh;
        PrefabUtility.RecordPrefabInstancePropertyModifications(filter);
        EditorSceneManager.MarkSceneDirty(tile.gameObject.scene);
        return mesh;
#else
        return LooseMesh(filter);
#endif
    }

    static Mesh LooseMesh(MeshFilter filter)
    {
        var mesh = filter.sharedMesh;
        if (mesh == null || IsAsset(mesh))
        {
            mesh = new Mesh { name = "LandscapeTile_Baked" };
            filter.sharedMesh = mesh;
        }
        return mesh;
    }

    static bool IsAsset(Mesh mesh)
    {
#if UNITY_EDITOR
        return EditorUtility.IsPersistent(mesh);
#else
        return false;
#endif
    }
}
