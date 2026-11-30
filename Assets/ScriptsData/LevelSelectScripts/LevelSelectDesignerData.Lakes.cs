using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Something that can stand on a lake island — a tree, blob, spike, tower (freestanding
/// structure) or sphere. Placed with its own tool, it stands on the island's ground; one standing
/// inside an island when the island is dragged moves with it. One stood there by a placement
/// point of the island's preset carries the island's id and the point's.
/// </summary>
public interface IIslandPiece
{
    Vector2 PositionXZ    { get; set; }
    string  IslandId      { get; set; }
    string  IslandPointId { get; set; }
}

/// <summary>
/// Lakes — a larger body of water than a pool, its shoreline drawn as a ring of nodes. Each
/// outline node has its own Curve (how rounded the shoreline is through it), and any of them can
/// be the end of a river: the river is trimmed clear of the lake's outer edge and its section is
/// carried in through the rim, as it is into a pool, at whatever angle it was drawn.
///
/// The outline nodes are ordinary <see cref="DesignerNode"/>s, so a river path can start or end
/// on one; the lake holds them in loop order. The whole lake is one height.
///
/// Islands sit inside a lake: banked ground inside a ring of nodes, its Height, Bank Noise and
/// hills from its Island Preset (or its own, with none).
/// </summary>
public partial class LevelSelectDesignerData
{
    /// <summary>One node of a lake's outline, in loop order.</summary>
    [Serializable]
    public class DesignerLakeNode
    {
        public string nodeId;

        [Tooltip("How rounded the shoreline is through this node: 0 a sharp corner, 1 fully rounded.")]
        [Range(0f, 1f)] public float curve = 1f;
    }

    /// <summary>
    /// One node of an island's shoreline as islands were drawn before their shape moved into the
    /// island's settings (<see cref="LakeIsland.shape"/>). Read once, to carry an old island over.
    /// </summary>
    [Serializable]
    public class DesignerIslandRingNode
    {
        public string  id;
        public Vector2 positionXZ;

        [Tooltip("How rounded the island's shore is through this node: 0 a sharp corner, 1 fully rounded.")]
        [Range(0f, 1f)] public float curve = 1f;
    }

    /// <summary>
    /// An angel perch on the piece one of an island's placement points stands — set on the island,
    /// not in its preset, and handed to the piece whenever the island's pieces are put right.
    /// </summary>
    [Serializable]
    public class DesignerIslandPerch
    {
        [Tooltip("The placement point whose piece she lands on.")]
        public string pointId;

        [Tooltip("The landing itself — radii, priority, and what she says.")]
        public DesignerPerch perch = new DesignerPerch();
    }

    /// <summary>Banked ground rising out of a lake, inside a shoreline drawn as a ring of nodes.</summary>
    [Serializable]
    public class DesignerLakeIsland
    {
        public string id;

        [Tooltip("Where the island's middle stands on the map, in world X and Z.")]
        public Vector2 positionXZ;

        [Tooltip("How big the island is: its shape, and its hills' spread and reach, grow with it. " +
                 "Heights stay as set.")]
        [Min(0.05f)] public float scale = 1f;

        [Tooltip("The whole island's size, on top of Scale: its shape, Height, bank, Bank Noise, hills " +
                 "(heights too) and the pieces on its placement points all shrink or grow together.")]
        [Min(0.05f)] public float overallScale = 1f;

        [Tooltip("How far the island is turned about its middle, in degrees.")]
        public float turn;

        /// <summary>Overall Scale, held sensible (an island saved before it had one reads as 1).</summary>
        public float Overall => overallScale > 0f ? Mathf.Max(0.05f, overallScale) : 1f;

        [Tooltip("The island's shape, Height, Bank Noise and hills — its preset's, while it has one.")]
        public LakeIsland settings = LakeIsland.CodeDefault();

        [Tooltip("The Island Preset its settings come from. Linked: editing the preset changes every " +
                 "island using it. None: the island keeps its own.")]
        public LakeIslandPreset islandPreset;

        [Tooltip("Which of the pieces its preset's placement points stand here the angel can land on, " +
                 "and how — kept on the island, so islands sharing a preset can each perch differently.")]
        public List<DesignerIslandPerch> perches = new();

        [Tooltip("Pushes fog away from the island, with the FogMap's Rock numbers. Kept on the island, " +
                 "not in its preset. The pieces standing on it have their own.")]
        public bool fogRepel = true;

        // How the island's shoreline was kept before its shape moved into its settings — read once
        // (LevelDesigner.LakeIslands.cs) to carry an old island over, then emptied.
        [HideInInspector] public List<DesignerIslandRingNode> ring = new();

        /// <summary>The perch this island gives the piece on a placement point, or null.</summary>
        public DesignerPerch PerchFor(string pointId)
            => perches?.Find(p => p != null && p.pointId == pointId)?.perch;

        /// <summary>A point given from the island's middle (Scale 1, Overall Scale 1, no Turn), on the map.</summary>
        public Vector2 ToWorld(Vector2 offset)
        {
            float a = turn * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector2 o = offset * (Mathf.Max(0.05f, scale) * Overall);
            return positionXZ + new Vector2(o.x * c - o.y * s, o.x * s + o.y * c);
        }

        /// <summary>A point on the map, given from the island's middle (Scale 1, Overall Scale 1, no Turn).</summary>
        public Vector2 ToLocal(Vector2 world)
        {
            float a = -turn * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            Vector2 d = world - positionXZ;
            return new Vector2(d.x * c - d.y * s, d.x * s + d.y * c) / (Mathf.Max(0.05f, scale) * Overall);
        }
    }

    /// <summary>A lake: its outline nodes, its shape and look, and its islands.</summary>
    [Serializable]
    public class DesignerLake
    {
        public string id;
        public string name = "Lake";

        [Tooltip("The shoreline's nodes in loop order — the channel edge, where the rim ends and " +
                 "the shore goes down into the water.")]
        public List<DesignerLakeNode> outline = new();

        [Tooltip("Free Shape runs the shoreline through its nodes as drawn. Round makes it a circle " +
                 "round its centre, its nodes standing on the circle.")]
        public OutlineShape shape;

        [Tooltip("Round only: the circle's middle on the map, world X and Z.")]
        public Vector2 roundCentre;

        [Tooltip("Round only: the circle's radius — the shoreline's.")]
        [Min(0.01f)] public float roundRadius = 1f;

        // Round only: which way round the circle the nodes run, in outline order, seen from above.
        [HideInInspector] public bool roundClockwise;

        [Tooltip("The height of the lake's rim top. Every outline node stands at it.")]
        public float height;

        [Tooltip("What the lake is built as: the stone Structural, or Landscape Natural in the " +
                 "landscape's material.")]
        public RunType runType = RunType.LandscapeNaturalRiverRun;

        [Tooltip("Width of the solid lip round the lake, outside the shoreline.")]
        [Min(0f)] public float rimWidth = 0.1f;

        [Tooltip("How far in from the shoreline the shore slopes down before the floor is flat.")]
        [Min(0.05f)] public float shoreWidth = 0.8f;

        [Tooltip("How far the flat floor sits below the rim top. Never shallower than the " +
                 "deepest river arriving, so a river's channel always runs out onto the floor.")]
        [Min(0.01f)] public float floorDepth = 0.3f;

        [Tooltip("How much deeper than the Floor Depth the lake's middle sits. The floor steps " +
                 "down to it ring by ring from the foot of the bank.")]
        [Min(0f)] public float basinDepth = 2f;

        [Tooltip("How many rings the basin steps down in, from the foot of the bank to the " +
                 "middle. 0 leaves the floor flat.")]
        [Min(0)] public int basinRings = 6;

        [Tooltip("Landscape Natural only. 0 keeps the rim flat with square corners, 1 rounds it " +
                 "fully. With the outer walls off only the shore side rounds, so the outer edge " +
                 "stays level with the ground.")]
        [Range(0f, 1f)] public float rimRounding;

        [Tooltip("Landscape Natural only. Off leaves the lake without outer walls, so the " +
                 "landscape runs straight onto its rim.")]
        public bool outerWalls = true;

        [Tooltip("How far, in world units, the shore wobbles in and out at the waterline. The " +
                 "rim's outer edge stays put, and the wobble eases out at each river's mouth. 0 " +
                 "is a smooth shore.")]
        [Min(0f)] public float bankNoise;

        [Tooltip("How far round the shore, in world units, one wobble of the Bank Noise runs — " +
                 "and how far it takes to ease out at a mouth.")]
        [Min(0.1f)] public float bankNoiseLength = 4f;

        // ── Landscape Influence — as a path's ──
        [Tooltip("On cuts the landscape away under the lake. Off leaves the landscape whole, so it " +
                 "runs through the lake wherever it stands higher; the lake is built just the same.")]
        public bool cutLandscape = true;

        [Tooltip("Lets the lake shape the landscape round it.")]
        public bool landscapeInfluence;

        [Tooltip("Brings the landscape up to the rim top along the lake's outer edge.")]
        public bool landscapeToOuterRim = true;

        [Tooltip("How far out past the lake's outer edge the landscape is shaped, before it eases " +
                 "back to its own hills.")]
        [Min(0f)] public float influenceDistance = 10f;

        [Tooltip("How far the landscape is drawn up toward the rim top: 1 meets it, 0 leaves the " +
                 "hills as they are.")]
        [Range(0f, 1f)] public float influenceStrength = 1f;

        [Tooltip("Moves the influenced landscape up (positive) or down (negative) from the height " +
                 "it is drawn to, in metres.")]
        public float influenceVerticalOffset;

        [Tooltip("Calms the hills' rocky noise further out round the influenced area.")]
        [Min(0f)] public float influenceSmoothFactor;

        [Tooltip("How far out past the lake's outer edge the landscape is cut away. Negative tucks " +
                 "the landscape in under the rim instead.")]
        public float cutoutGap = -LandscapeHillHeight.RiverEdgeTuck;

        public List<DesignerLakeIsland> islands = new();

        [Tooltip("Patches of the lake's water where waves rise and fall — drawn on the water and " +
                 "ridden by the boat. Each one's look is its Ripple Area Preset.")]
        public List<DesignerRippleArea> rippleAreas = new();

        public Color editorColor = new Color(0.35f, 0.7f, 1f);
    }

    /// <summary>How a Ripple Area's waves lie.</summary>
    public enum RippleAreaType
    {
        /// <summary>Rings travelling out from the area's middle.</summary>
        Radial = 0,

        /// <summary>Straight waves travelling one way across it, like the Wave Bands.</summary>
        Linear = 1,
    }

    /// <summary>
    /// A Ripple Area: a circle of a lake's water where waves rise and fall. Full strength out to
    /// its Fade Radius, then easing away to nothing at its Radius. Drawn by the water's shader
    /// (RiverEdgeRipples.hlsl) and ridden by the boat, both off <see cref="RippleAreas"/>; nothing
    /// is built, so an edit shows at once. How its waves look and move is its
    /// <see cref="RippleAreaPreset"/> — linked, so every area wearing one changes with it.
    /// </summary>
    [Serializable]
    public class DesignerRippleArea
    {
        public string id;

        [Tooltip("Where the area's middle is on the map, in world X and Z.")]
        public Vector2 positionXZ;

        [Tooltip("Radial: rings travelling out from the middle. Linear: straight waves travelling " +
                 "one way across the area, like the Wave Bands.")]
        public RippleAreaType type = RippleAreaType.Radial;

        [Tooltip("Linear only: which way the waves travel across the map, in degrees — 0 along " +
                 "world X, 90 along world Z.")]
        public float angle;

        [Tooltip("How far out the waves reach from the middle. They're gone at this distance.")]
        [Min(0.01f)] public float radius = 2f;

        [Tooltip("Where the waves begin to fade out: full strength inside it, easing away to " +
                 "nothing at the Radius.")]
        [Min(0f)] public float fadeRadius = 1f;

        [Tooltip("How the waves look and move — brightness, spacing, speed, distortion, Wave Height " +
                 "and Normal Strength. Linked: every area wearing it changes with it. None = no waves.")]
        public RippleAreaPreset preset;
    }

    public List<DesignerLake> lakes = new();

    // ── The boat put down anywhere on a lake ──
    // A lake has no river through it to stand the boat on, so the start (and the playtest start)
    // can be a free spot on its water instead of a node. Set by clicking the lake while picking.

    [Tooltip("The boat starts on a lake, at Boat Start Lake Position, rather than on a node.")]
    public bool    boatStartOnLake;
    public Vector3 boatStartLakePosition;
    public Vector3 boatStartLakeForward = Vector3.forward;

    [Tooltip("The playtest boat starts on a lake, at Playtest Lake Position, rather than on a node.")]
    public bool    playtestBoatOnLake;
    public Vector3 playtestLakePosition;
    public Vector3 playtestLakeForward = Vector3.forward;

    /// <summary>What the playtest launch hands the scene in place of a node id when the playtest
    /// boat stands on a lake.</summary>
    public const string PlaytestLakeMarker = "@lake";

    /// <summary>The lake whose outline holds a node, or null.</summary>
    public DesignerLake LakeOfNode(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId) || lakes == null) return null;
        return lakes.Find(l => l?.outline != null && l.outline.Exists(n => n != null && n.nodeId == nodeId));
    }

    public bool IsLakeNode(string nodeId) => LakeOfNode(nodeId) != null;

    /// <summary>
    /// An island's shoreline as it runs, flat (x, z) on the map, from its shape's nodes and curves —
    /// placed, scaled and turned. <paramref name="shape"/> stands in for its own (a preset's copy being edited).
    /// </summary>
    public static List<Vector2> IslandOutlineXZ(DesignerLakeIsland island, float spacing, LakeIsland shape = null)
    {
        var nodes = (shape ?? island?.settings)?.shape;
        if (island == null || nodes == null) return new List<Vector2>();
        var pts    = new List<Vector2>();
        var curves = new List<float>();
        foreach (var n in nodes)
        {
            if (n == null) continue;
            pts.Add(island.ToWorld(n.offset));
            curves.Add(n.curve);
        }
        return pts.Count >= 3 ? LakeShape.SampleOutline(pts, curves, spacing) : new List<Vector2>();
    }

    public DesignerLake LakeById(string id)
    {
        if (string.IsNullOrEmpty(id) || lakes == null) return null;
        return lakes.Find(l => l != null && l.id == id);
    }

    /// <summary>A lake's outline as the shoreline runs, flat (x, z), from its nodes and curves.</summary>
    public List<Vector2> LakeOutlineXZ(DesignerLake lake, float spacing)
    {
        if (lake?.outline == null) return new List<Vector2>();
        var pts    = new List<Vector2>();
        var curves = new List<float>();
        foreach (var n in lake.outline)
        {
            if (n == null) continue;
            var node = nodes.Find(d => d.id == n.nodeId);
            if (node == null) continue;
            pts.Add(new Vector2(node.worldPosition.x, node.worldPosition.z));
            curves.Add(n.curve);
        }
        // Round: the shoreline runs round the circle from node to node; Curve plays no part.
        if (lake.shape == OutlineShape.Round)
            return LakeShape.SampleRoundOutline(pts, lake.roundCentre, lake.roundRadius, lake.roundClockwise, spacing);
        return LakeShape.SampleOutline(pts, curves, spacing);
    }

    /// <summary>The lake whose shoreline (plus its rim) holds a point seen from above, or null.</summary>
    public DesignerLake LakeAt(Vector3 world, float spacing = 0.25f)
    {
        if (lakes == null) return null;
        var p = new Vector2(world.x, world.z);
        foreach (var lake in lakes)
        {
            if (lake == null) continue;
            var outline = LakeOutlineXZ(lake, spacing);
            if (outline.Count >= 3 && LakeShape.Contains(outline, p)) return lake;
        }
        return null;
    }

    /// <summary>The free boat pose on a lake: the point, at the lake's rim height, facing the way set.
    /// The height is the lake's as it is now, not the one saved with the spot — a lake raised or
    /// lowered after the spot was picked would otherwise leave the boat in the air, too far above
    /// the water for it to find.</summary>
    static bool LakePose(DesignerLake lake, Vector3 at, Vector3 facing, out Vector3 position, out Vector3 forward)
    {
        position = new Vector3(at.x, lake.height, at.z);
        forward  = new Vector3(facing.x, 0f, facing.z);
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        forward.Normalize();
        return true;
    }
}
