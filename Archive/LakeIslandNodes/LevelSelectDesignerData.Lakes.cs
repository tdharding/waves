using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lakes — a larger body of water than a pool, its shoreline drawn as a ring of nodes. Each
/// outline node has its own Curve (how rounded the shoreline is through it), and any of them can
/// be the end of a river: the river is trimmed clear of the lake's outer edge and its section is
/// carried in through the rim, as it is into a pool, at whatever angle it was drawn.
///
/// The outline nodes are ordinary <see cref="DesignerNode"/>s, so a river path can start or end
/// on one; the lake holds them in loop order. The whole lake is one height.
///
/// Islands sit inside a lake: banked ground rising out of the water round one node or several,
/// with a Scale (how far the ground reaches from its nodes), Bank Noise on its shore, and a
/// Height on each node that raises a hill there.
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

    /// <summary>One node of an island: where its ground is gathered round, and how high.</summary>
    [Serializable]
    public class DesignerIslandNode
    {
        public string  id;
        public Vector2 positionXZ;

        [Tooltip("How high a hill this node raises on the island, above the lake's rim top. 0 " +
                 "leaves the island level with the rim here.")]
        public float height;
    }

    /// <summary>Banked ground rising out of a lake round one node or several.</summary>
    [Serializable]
    public class DesignerLakeIsland
    {
        public string id;
        public List<DesignerIslandNode> nodes = new();

        [Tooltip("How far the island's ground reaches out from each of its nodes before it goes " +
                 "down into the water.")]
        [Min(0.05f)] public float scale = 1f;

        [Tooltip("How far, in world units, the island's shore wobbles in and out. 0 is a smooth shore.")]
        [Min(0f)] public float bankNoise;

        [Tooltip("How far round the shore, in world units, one wobble of the Bank Noise runs.")]
        [Min(0.1f)] public float bankNoiseLength = 4f;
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

        public Color editorColor = new Color(0.35f, 0.7f, 1f);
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
