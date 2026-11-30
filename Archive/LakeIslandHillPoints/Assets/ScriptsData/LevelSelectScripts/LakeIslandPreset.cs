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

    public List<Hill> hills = new();

    [Tooltip("The island's own Texture map: how much Red, Blue and Yellow each cell is, painted on the islands in " +
             "the Scene view from the Island Preset's Paint mode. Laid over the island's shape round its middle, so " +
             "it moves, turns and scales with each island. Red, Blue and Yellow wear the Landscape Tuner's Red, " +
             "Blue and Yellow variants; unpainted ground keeps the Lake Islands variant. Only its Texture grids " +
             "are used. Landscape Natural lakes only — a Structural lake's islands are stone.")]
    public LandscapeMaps textureMap = new();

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
        c.textureMap = new LandscapeMaps();
        c.textureMap.CopyPaintFrom(textureMap);
        return c;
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
