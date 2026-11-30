using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A lake island's shape and look: its ring of shoreline nodes, how high its top stands, the
/// wobble on its shore and its hills — all round its middle, at Scale 1 and no Turn. Where each
/// island stands, its Scale and its Turn stay with the island.
/// </summary>
[Serializable]
public class LakeIsland
{
    /// <summary>One hill on an island, as a landscape hill point, at an offset from the island's middle.</summary>
    [Serializable]
    public class Hill
    {
        [Tooltip("Where the hill stands, in world X and Z from the island's middle (the middle of its nodes).")]
        public Vector2 offset;

        [Tooltip("How high the hill rises on top of the island's Height.")]
        public float height = 1f;

        [Tooltip("How far the hill reaches out from its middle.")]
        [Min(0.05f)] public float scale = 1f;

        [Tooltip("1 = smooth rounded hill. Lower flattens the top and steepens the sides; 0 is a " +
                 "plateau with near-vertical cliffs.")]
        [Range(0f, 1f)] public float smoothness = 1f;

        [Tooltip("Rocky noise across this hill's shape. 0 = none.")]
        [Range(0f, 1f)] public float noise;

        public Hill Clone() => (Hill)MemberwiseClone();
    }

    /// <summary>One node of the island's shoreline, at an offset from its middle, before it is scaled and turned.</summary>
    [Serializable]
    public class ShapeNode
    {
        [Tooltip("Where the node stands, in world X and Z from the island's middle, at Scale 1 and no Turn.")]
        public Vector2 offset;

        [Tooltip("How rounded the island's shore is through this node: 0 a sharp corner, 1 fully rounded.")]
        [Range(0f, 1f)] public float curve = 1f;

        public ShapeNode Clone() => (ShapeNode)MemberwiseClone();
    }

    [Tooltip("The island's shoreline nodes in loop order — where its top edge meets the bank going down " +
             "into the water. At least three.")]
    public List<ShapeNode> shape = DefaultShape();

    /// <summary>What stands on a placement point.</summary>
    /// <remarks>Structure was Tower (a lollipop on a default block); kept at the same number so saved points carry over.</remarks>
    public enum PieceKind { Tree, Blob, Spike, Structure, Sphere }

    /// <summary>
    /// A placement point: a piece the preset stands on every island using it — a NomKabar tree, a
    /// blob, a spike, a freestanding structure (from its Freestanding Structure preset) or a
    /// structure sphere — with its own preset, Turn and Scale.
    /// </summary>
    [Serializable]
    public class Point
    {
        [HideInInspector] public string id = Guid.NewGuid().ToString();

        [Tooltip("Where the piece stands, in world X and Z from the island's middle, at Scale 1 and no Turn.")]
        public Vector2 offset;

        [Tooltip("What stands here.")]
        public PieceKind kind = PieceKind.Tree;

        [Tooltip("The piece's own preset: a NomKabar Tree preset, a Blob Structure preset, a spike shape, a " +
                 "Freestanding Structure preset, or a Lollipop Tower preset (spheres). None: the piece's default.")]
        public ScriptableObject preset;

        [Tooltip("How far the piece is turned, in degrees, on top of the island's Turn.")]
        public float turn;

        [Tooltip("The piece's size. A structure's every size — body, top and all — is multiplied by it.")]
        [Min(0.01f)] public float scale = 1f;

        public Point Clone() => (Point)MemberwiseClone();
    }

    public List<Point> points = new();

    [Tooltip("How far the island's top stands above the lake's rim top (negative sinks it). Its hills " +
             "stand on top of it.")]
    public float height;

    [Tooltip("How far, in world units, the island's shore wobbles in and out. 0 is a smooth shore.")]
    [Min(0f)] public float bankNoise;

    [Tooltip("How far round the shore, in world units, one wobble of the Bank Noise runs.")]
    [Min(0.1f)] public float bankNoiseLength = 4f;

    // LEGACY: hills as hill points, before the painted maps (2026-11-30). Turned into the Height and
    // Noise maps once by CarryOverHills, then emptied. Archive/LakeIslandHillPoints/.
    [HideInInspector] public List<Hill> hills = new();

    [Tooltip("The island's painted maps, from the Island Preset's Paint mode in the Scene view — laid over the " +
             "island's shape round its middle, so they move, turn and scale with each island:\n" +
             "  Height  black = Low, white = High, in metres above the island's Height (Overall Scale scales them)\n" +
             "  Noise   white = full rocky noise, pushing by Noise Height\n" +
             "  Texture how much Red, Blue and Yellow: they wear the Landscape Tuner's Red, Blue and Yellow " +
             "variants; unpainted ground keeps the Lake Islands variant (Landscape Natural lakes only).")]
    [UnityEngine.Serialization.FormerlySerializedAs("textureMap")]
    public LandscapeMaps maps = NewMaps();

    /// <summary>An island's maps as they start: a couple of metres from black to white, a little noise.</summary>
    public static LandscapeMaps NewMaps() => new LandscapeMaps { low = 0f, high = 2f, noiseHeight = 0.3f };

    public static LakeIsland CodeDefault() => new LakeIsland();

    /// <summary>The shape every island starts with when nothing else gives one: six rounded nodes round its middle.</summary>
    public static List<ShapeNode> DefaultShape()
    {
        var list = new List<ShapeNode>();
        const float R = 2f;
        for (int i = 0; i < 6; i++)
        {
            float a = i * Mathf.PI * 2f / 6f;
            list.Add(new ShapeNode { offset = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R, curve = 1f });
        }
        return list;
    }

    /// <summary>A shape of fewer than three nodes (one saved before shapes were kept here) takes the default.</summary>
    public bool EnsureShape()
    {
        shape ??= new List<ShapeNode>();
        shape.RemoveAll(n => n == null);
        if (shape.Count >= 3) return false;
        shape = DefaultShape();
        return true;
    }

    public LakeIsland Clone()
    {
        var c = (LakeIsland)MemberwiseClone();
        c.hills = new List<Hill>();
        if (hills != null) foreach (var h in hills) if (h != null) c.hills.Add(h.Clone());
        c.shape = new List<ShapeNode>();
        if (shape != null) foreach (var n in shape) if (n != null) c.shape.Add(n.Clone());
        c.points = new List<Point>();
        if (points != null) foreach (var p in points) if (p != null) c.points.Add(p.Clone());
        c.maps = NewMaps();
        c.maps.CopyFrom(maps);
        return c;
    }

    /// <summary>
    /// Hills kept as hill points (before the painted maps) turned into the Height and Noise maps,
    /// laid over the shape as a first stroke would be — the same ground, near enough — then emptied.
    /// Maps already painted are left alone. True when anything changed.
    /// </summary>
    public bool CarryOverHills()
    {
        if (hills == null || hills.Count == 0) return false;
        var list = hills.FindAll(h => h != null && Mathf.Abs(h.height) > 1e-5f);
        hills = new List<Hill>();
        maps ??= NewMaps();
        if (list.Count == 0 || !maps.height.IsEmpty || !maps.noise.IsEmpty) return true;

        Rect  area    = MapArea();
        var   heights = new LandscapeMapGrid { density = 32, area = area };
        var   noises  = new LandscapeMapGrid { density = 32, area = area };
        heights.Resize(area.width, area.height);
        noises.Resize(area.width, area.height);

        // The hills as the landscape's hill points, at Scale 1 in the preset's own space.
        var points = new List<LevelSelectDesignerData.LandscapeHillPoint>();
        float tallest = 0f;
        foreach (var h in list)
        {
            points.Add(new LevelSelectDesignerData.LandscapeHillPoint
            {
                positionXZ = h.offset, height = h.height, scale = Mathf.Max(0.05f, h.scale),
                smoothness = h.smoothness, noise = 0f,
            });
            tallest = Mathf.Max(tallest, Mathf.Abs(h.height));
        }
        var surface = LandscapeHillHeight.BuildSurface(points, 1f, 1f, null, null, null);

        float lo = 0f, hi = 0f;
        var raw   = new float[heights.cells.Length];
        var rough = new float[heights.cells.Length];
        for (int z = 0; z < heights.cellsZ; z++)
        for (int x = 0; x < heights.cellsX; x++)
        {
            var at = new Vector2(area.xMin + (x + 0.5f) / heights.cellsX * area.width,
                                 area.yMin + (z + 0.5f) / heights.cellsZ * area.height);
            int k = z * heights.cellsX + x;
            raw[k] = surface.SmoothHeight(at, 0f);
            lo = Mathf.Min(lo, raw[k]);
            hi = Mathf.Max(hi, raw[k]);

            // Each hill's rocky noise, as much as it pushed there, measured against the tallest hill.
            float push = 0f;
            foreach (var h in list)
            {
                if (h.noise <= 0f) continue;
                float r = Mathf.Max(0.05f, h.scale);
                float t = Mathf.Clamp01(Vector2.Distance(at, h.offset) / r);
                float e = Mathf.Min(1f - Mathf.Clamp01(h.smoothness), 0.999f);
                float f = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - e) / (1f - e)));
                push += f * h.noise * Mathf.Abs(h.height);
            }
            rough[k] = tallest > 0f ? Mathf.Clamp01(push / tallest) : 0f;
        }

        maps.low  = lo;
        maps.high = hi > lo + 1e-4f ? hi : lo + 1f;
        for (int k = 0; k < raw.Length; k++) heights.cells[k] = Mathf.InverseLerp(maps.low, maps.high, raw[k]);
        maps.height = heights;

        bool anyNoise = false;
        foreach (float v in rough) anyNoise |= v > 0f;
        if (anyNoise)
        {
            System.Array.Copy(rough, noises.cells, rough.Length);
            maps.noise       = noises;
            maps.noiseHeight = tallest;
        }
        return true;
    }

    /// <summary>
    /// Where an island's maps are first laid: round its shape's nodes, with a quarter of the shape's
    /// width round them and its Bank Noise (the bank reaches out past the nodes).
    /// </summary>
    public Rect MapArea()
    {
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = -min;
        if (shape != null)
            foreach (var n in shape)
                if (n != null) { min = Vector2.Min(min, n.offset); max = Vector2.Max(max, n.offset); }
        if (min.x > max.x) { min = new Vector2(-2f, -2f); max = new Vector2(2f, 2f); }
        float pad = Mathf.Max(max.x - min.x, max.y - min.y) * 0.25f + Mathf.Max(0f, bankNoise);
        return Rect.MinMaxRect(min.x - pad, min.y - pad, max.x + pad, max.y + pad);
    }
}

/// <summary>
/// A lake island's settings — its shape, Height, Bank Noise, hills and placement points — saved so they can be put
/// on another island. Linked: editing it changes every island using it. Where the island stands,
/// its Scale and its Turn stay with each island.
///
/// The one named "Default LakeIsland" is what every new island starts as.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Lake Island Preset")]
public class LakeIslandPreset : ScriptableObject
{
    public LakeIsland island = LakeIsland.CodeDefault();

    /// <summary>Takes the island's settings, as a copy — nothing is shared with it.</summary>
    public void CopyFrom(LakeIsland source) => island = (source ?? LakeIsland.CodeDefault()).Clone();

    /// <summary>The preset's settings as a fresh copy — nothing is shared with it.</summary>
    public LakeIsland Build() => (island ?? LakeIsland.CodeDefault()).Clone();
}
