using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One interior level as the Interior Designer draws it: the water, the walls round it, and the
/// pieces standing in it. GENERATE bakes it into the open scene; nothing here is read while the
/// level plays — the scene's <see cref="InteriorLevel"/> carries what the game needs.
///
/// Heights are measured from the water. Every piece stands on the water and its stone goes down
/// the one Depth Below Water underneath it, so no piece shows where it ends.
///
/// The pieces are Level Select's own — its walls, freestanding blocks and columns, outposts,
/// lollipop towers and soul fish bowls — built by the same builders and shaded by the same stone,
/// so an interior matches the world outside it.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Interior Designer Data")]
public class InteriorDesignerData : ScriptableObject
{
    [Tooltip("The scene this interior is generated into — picked in the Internal Environment Designer's toolbar, " +
             "as a Level Select world's is.")]
    public string targetScenePath = "";

    [Tooltip("The prefabs the interior's scene needs — boat, camera, water, sonar, UI, pause menu and the " +
             "like. Scene Deploy puts any the scene is missing into it.")]
    public List<GameObject> scenePrefabs = new List<GameObject>();

    [Tooltip("Every poster this interior's interact points can show. Can be the map's own library.")]
    public LevelSelectPosterLibrary posterLibrary;

    // ─────────────────────────────────────────────
    // WATER
    // ─────────────────────────────────────────────

    [Header("Water")]
    [Tooltip("World height of the water. Every piece stands on it.")]
    public float waterlineY = 0f;

    [Tooltip("How far the stone goes down below the water — walls, structures, outposts and bowls " +
             "are all built down to here.")]
    [Min(0f)] public float depthBelowWater = 1f;

    [Tooltip("The Waves Tuner preset the water plays.")]
    public WavePreset wavePreset;

    // ─────────────────────────────────────────────
    // LOOK
    // ─────────────────────────────────────────────

    [Header("Look")]
    [Tooltip("The stone material — Level Select's river material.")]
    public Material stoneMaterial;

    [Tooltip("The outposts' material. Empty = the stone material.")]
    public Material outpostMaterial;

    [Tooltip("The stone shading preset (the NomKabar Structure Material Tuner's stone types and designations).")]
    public LevelSelectRiverStructurePreset structurePreset;

    // ─────────────────────────────────────────────
    // CAMERA AND BOAT
    // ─────────────────────────────────────────────

    [Header("Camera")]
    [Tooltip("The follow camera's profile in this interior.")]
    public CameraProfile cameraProfile;

    [Header("Boat Start")]
    [Tooltip("Where the boat starts, on the map.")]
    public Vector2 boatStart = Vector2.zero;

    [Tooltip("Which way the boat faces at the start, in degrees, clockwise seen from above (0 = +Z).")]
    public float boatHeading = 0f;

    // ─────────────────────────────────────────────
    // PIECES
    // ─────────────────────────────────────────────

    // The walls are the designers' shared walls (Level Select's), drawn with the same tool.
    public List<LevelSelectDesignerData.DesignerWall> walls = new List<LevelSelectDesignerData.DesignerWall>();
    // The pipes the same: the designers' shared pipes (Level Select's), drawn with the same tool.
    public List<LevelSelectDesignerData.DesignerPipe> pipes = new List<LevelSelectDesignerData.DesignerPipe>();
    public List<InteriorStructure> structures = new List<InteriorStructure>();
    public List<InteriorOutpost>   outposts   = new List<InteriorOutpost>();
    public List<InteriorWhirlpool> whirlpools = new List<InteriorWhirlpool>();
    public List<InteriorFishBowl>  fishBowls  = new List<InteriorFishBowl>();

    [Header("Whirlpools")]
    [Tooltip("How deep every whirlpool pulls the water down.")]
    [Range(0f, 20f)] public float whirlpoolDepth = 5f;

    [Tooltip("How hard every whirlpool swirls.")]
    [Range(0f, 10f)] public float whirlpoolSwirl = 2f;

    [Tooltip("The side, ring and step counts the generated pieces are built with — Procedural " +
             "Generation > Complexity.")]
    public GeneratedMeshComplexity complexity = new GeneratedMeshComplexity();

    /// <summary>The most whirlpools the water can show at once.</summary>
    public const int MaxWhirlpools = 8;

    // Ids are handed out one above the highest ever given, never reused.
    [SerializeField, HideInInspector] private int lastId;

    public string NewId(string prefix) => $"{prefix}{++lastId}";

    [Tooltip("The wall the water is sized to — the wave plane covers it and the water is masked just " +
             "outside it. Ticked as Outer Wall in the wall's panel.")]
    [HideInInspector] public string outerWallId = "";

    /// <summary>The wall the water is sized to, or null when none is ticked.</summary>
    public LevelSelectDesignerData.DesignerWall OuterWall =>
        string.IsNullOrEmpty(outerWallId) ? null
        : walls.Find(w => w != null && w.wallId == outerWallId && w.nodes.Count >= 2);
}

// ─────────────────────────────────────────────────────────────
// FREESTANDING STRUCTURES
// ─────────────────────────────────────────────────────────────

public enum InteriorStructureShape { Block, RoundColumn }
public enum InteriorStructureTop   { None, LollipopTower }

/// <summary>A block or round column standing in the water, with nothing or a lollipop tower on top.</summary>
[Serializable]
public class InteriorStructure
{
    public string structureId;

    [Tooltip("Where its centre stands on the map.")]
    public Vector2 positionXZ;

    public InteriorStructureShape shape = InteriorStructureShape.Block;

    [Min(0.01f)] public float width  = 2f;
    [Min(0.01f)] public float depth  = 2f;
    [Min(0.01f)] public float radius = 1f;

    [Tooltip("How far its top stands above the water.")]
    [Min(0f)] public float height = 1.5f;

    [Tooltip("Which way it is turned, in degrees, clockwise seen from above.")]
    public float turn = 0f;

    public InteriorStructureTop top = InteriorStructureTop.None;
    public LollipopTowerPreset towerPreset;
    [Min(0.001f)] public float towerScale = 1f;

    [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
    public bool fogRepel = true;

    public bool IsRound => shape == InteriorStructureShape.RoundColumn;

    /// <summary>How far it reaches from its centre, roughly — for picking it on the map.</summary>
    public float Reach => IsRound ? radius : 0.5f * Mathf.Sqrt(width * width + depth * depth);
}

// ─────────────────────────────────────────────────────────────
// OUTPOSTS
// ─────────────────────────────────────────────────────────────

/// <summary>
/// An outpost standing free in the water: an Installation Outpost preset — its block, walls,
/// columns and tower — at its own placement and scale.
/// </summary>
[Serializable]
public class InteriorOutpost
{
    public string outpostId;

    [Tooltip("Where its centre stands on the map.")]
    public Vector2 positionXZ;

    [Tooltip("Which way it is turned, in degrees, clockwise seen from above.")]
    public float turn = 0f;

    public InstallationOutpostPreset preset;
    [Min(0.001f)] public float scale = 1f;

    [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
    public bool fogRepel = true;
}

// ─────────────────────────────────────────────────────────────
// WHIRLPOOLS
// ─────────────────────────────────────────────────────────────

/// <summary>A whirlpool in the water — the grid levels' whirlpool, pulling the boat in.</summary>
[Serializable]
public class InteriorWhirlpool
{
    public string whirlpoolId;
    public Vector2 positionXZ;
    [Min(0.01f)] public float radius = 5f;
}

// ─────────────────────────────────────────────────────────────
// FISH BOWL TOWERS
// ─────────────────────────────────────────────────────────────

/// <summary>
/// A fish bowl tower, first version: a soul fish bowl (base tiers, column and stone bowl) from its
/// preset, standing in the water. What it holds and how it breaks come later.
/// </summary>
[Serializable]
public class InteriorFishBowl
{
    public string fishBowlId;
    public Vector2 positionXZ;
    public SoulFishBowlPreset preset;
    [Min(0.001f)] public float scale = 1f;

    [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
    public bool fogRepel = true;
}
