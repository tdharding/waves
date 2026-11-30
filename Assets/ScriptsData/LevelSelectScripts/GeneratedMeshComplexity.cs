using System;
using UnityEngine;

/// <summary>
/// How finely the designers' generated pieces are cut: the side, ring and step counts each mesh
/// builder used to have fixed in its code, now authored under Procedural Generation > Complexity.
/// Every default is the number the builder had, so nothing changes until one is edited.
///
/// Each designer keeps its own on its data asset and hands it to the builders through
/// <see cref="Current"/> before it builds — the builders read their counts from there. Nothing
/// rebuilds in play, so the game only ever sees the meshes as the designer saved them.
/// </summary>
[Serializable]
public class GeneratedMeshComplexity
{
    /// <summary>What the builders read their counts from — set by whichever designer is building.</summary>
    public static GeneratedMeshComplexity Current = new GeneratedMeshComplexity();

    // ── River Runs ────────────────────────────────
    // Their Edge Length is Level Select's own splineInstantiateSpacing, drawn beside these.
    [Tooltip("Structural river runs: how far apart the rings along a run stand — the stone, and the " +
             "water that rides on them. Follows Edge Length until it is changed here (0 = follow it).")]
    [Min(0f)] public float riverRingSpacing = 0f;
    [Tooltip("The fewest columns across a run's channel floor, however coarse Edge Length makes it.")]
    [Min(1)] public int riverFewestChannelColumns = 6;
    [Tooltip("Natural river runs only (the rounded rims and Outer Flare — a structural run's rim is " +
             "flat): the fewest pieces each rounded corner is cut into, however coarse Edge Length makes it.")]
    [Min(1)] public int riverFewestRimCornerSteps = 3;
    [Tooltip("Natural river runs: how far apart the rings along a run stand — the bank, and the water " +
             "riding on them. Until changed here it is 1.25× the structural Ring Spacing, as natural " +
             "runs always were (0 = that). Across nothing changes, so their pools and junctions still " +
             "meet them line for line.")]
    [Min(0f)] public float riverNaturalRingSpacing = 0f;

    // Ring Spacing Min is riverRingSpacing / riverNaturalRingSpacing above (kept by name). The rings
    // stand Min apart in the tightest bends and spread out towards Max on the straights.
    [Tooltip("Structural river runs: how far apart the rings may spread on a straight. Bends pull " +
             "them back in towards Ring Spacing Min (see Bend Angle). 0 = the same as Min, so every " +
             "ring stands Min apart, as before.")]
    [Min(0f)] public float riverRingSpacingMax = 0f;
    [Tooltip("Structural river runs: a small random nudge to every gap between rings, everywhere " +
             "along the run. 0 is off; 0.2 lets each gap be up to 20% longer or shorter. Seeded per " +
             "path, so regenerating gives the same rings.")]
    [Range(0f, 0.9f)] public float riverRingSpacingDiversity = 0f;
    [Tooltip("Natural river runs: how far apart the rings may spread on a straight. Until changed " +
             "here it is 1.25× the structural Ring Spacing Max (0 = that).")]
    [Min(0f)] public float riverNaturalRingSpacingMax = 0f;
    [Tooltip("Natural river runs: a small random nudge to every gap between rings, everywhere along " +
             "the run. 0 is off; 0.2 lets each gap be up to 20% longer or shorter. Seeded per path.")]
    [Range(0f, 0.9f)] public float riverNaturalRingSpacingDiversity = 0f;
    [Tooltip("Both kinds of run: the most the river may turn, in degrees, between one ring and the " +
             "next. Where it would turn more, the rings close in (down to Ring Spacing Min). Smaller " +
             "keeps bends smoother; bigger lets the rings spread out on curves too.")]
    [Min(0.1f)] public float riverRingBendAngle = 5f;

    [Tooltip("River water: the longest stretch left between two rings once the water's slope is " +
             "smoothed for the boat to ride. The water is a flat ribbon across, so this is its only " +
             "detail of its own — along it, it takes the run's rings.")]
    [Min(0.005f)] public float riverWaterSmoothStep = 0.1f;

    [Tooltip("How finely each porthole through a run's wall is rounded: the fewest rings set across " +
             "it. An outpost's porthole circle takes twice this, so the two meet.")]
    [Min(2)] public int riverPortholeSteps = 16;
    [Tooltip("River archways: how many straight pieces round each half of the arch, springing to crown.")]
    [Min(1)] public int riverArchwaySteps = 5;
    [Tooltip("River archways: how many straight pieces round each curved top corner.")]
    [Min(1)] public int riverArchwayCornerSteps = 4;
    [Tooltip("Pools: the fewest columns the middle of a pool steps down to before it is filled with a grid.")]
    [Min(3)] public int riverFewestPoolMiddleColumns = 8;

    // ── Lakes ─────────────────────────────────────
    [Tooltip("The lake water's surface is a grid of squares: how wide each square is. SMALLER is " +
             "finer and heavier. 0 = as before: twice Edge Length, opened up on a big lake so it is " +
             "never more than 80 squares across.")]
    [Min(0f)] public float lakeWaterCellSize = 0f;
    // Shoreline Spacing, for every lake (the field kept its old name from when it was natural lakes only).
    [Tooltip("How far apart the points round a lake's shoreline stand, in metres. The rim, shore, " +
             "outer wall, underside and banks all follow these points. BIGGER is lighter. " +
             "0 = as before: three times Edge Length.")]
    [Min(0f)] public float lakeNaturalShorelineSpacing = 0f;
    [Tooltip("How far apart the rings down a lake's bank stand — from the rim, down the shore, to the " +
             "foot of the bank — in metres. BIGGER is lighter. 0 = as before: twice Edge Length.")]
    [Min(0f)] public float lakeBankRingSpacing = 0f;
    [Tooltip("How far apart the points along each ring of a lake's floor stand, in metres. Never closer " +
             "than the gap between the floor's rings themselves (the lake's Basin Rings). BIGGER is " +
             "lighter. 0 = as before: twice Edge Length.")]
    [Min(0f)] public float lakeFloorPointSpacing = 0f;

    // ── Lake Islands ──────────────────────────────
    [Tooltip("An island's ground is a grid of squares: how wide each square is. SMALLER is finer " +
             "and heavier. 0 = as before: twice Edge Length, opened up on a big island so it is " +
             "never more than 70 squares across.")]
    [Min(0f)] public float lakeIslandGroundCellSize = 0f;
    [Tooltip("How far apart the points round an island's shoreline are set when it is built — the " +
             "curve its bank follows. SMALLER follows the shape more closely. 0 = as before: twice " +
             "Edge Length.")]
    [Min(0f)] public float lakeIslandShorelineSpacing = 0f;
    [Tooltip("Under the lake floor, where an island's ground fans out down into the basin: how wide " +
             "each square is there. Rounded to a whole number of Ground Cell Size squares (never " +
             "finer), so the two join with no gaps. BIGGER is lighter. 0 = the same as Ground Cell Size.")]
    [Min(0f)] public float lakeIslandLowerCellSize = 0f;

    // ── Landscape ─────────────────────────────────
    // Its Tile Subdivisions is Level Select's own landscapeTileSubdivisions, drawn beside this.
    [Tooltip("Ground triangles near a river or lake edge are split this many times each way before " +
             "being clipped to the edge, so the cut follows the curve. Lower is lighter but the cut " +
             "edge is coarser.")]
    [Range(1, 16)] public int landscapeEdgeSplit = 4;

    // ── Walls ─────────────────────────────────────
    [Tooltip("How many pieces each curved stretch of a wall is cut into.")]
    [Min(1)] public int wallCurveSteps = 12;
    [Tooltip("How many sides a wall node's column is built with.")]
    [Min(3)] public int wallColumnSides = 32;
    [Tooltip("How many pieces an archway is cut into across its width.")]
    [Min(2)] public int wallArchSteps = 12;
    [Tooltip("How many pieces a porthole's circle is cut into along the wall, each half round.")]
    [Min(2)] public int wallPortholeSteps = 16;
    [Tooltip("How many pieces a Destruction hole's edge is cut into, from one side of its top round to the other.")]
    [Min(2)] public int wallHoleSteps = 64;
    [Tooltip("How many pieces each curved top corner of a Destruction hole is cut into.")]
    [Min(1)] public int wallHoleCornerSteps = 32;
    [Tooltip("Points along each spike of a Destruction hole's edge.")]
    [Min(1)] public int wallHoleSpikeSteps = 16;

    // ── Pipes ─────────────────────────────────────
    [Tooltip("How many sides round each pipe.")]
    [Min(3)] public int pipeSides = 16;
    [Tooltip("How many sides round each support stem.")]
    [Min(3)] public int pipeStemSides = 12;
    [Tooltip("How many pieces each rounded bend is cut into.")]
    [Min(1)] public int pipeBendSteps = 4;
    [Tooltip("How many sides round a hub's ring, and round a soul juice tank's hubs, tap and intake.")]
    [Min(3)] public int pipeHubSides = 12;
    [Tooltip("How many pieces a straight leg is cut into when its two ends are different thicknesses.")]
    [Min(1)] public int pipeTaperSteps = 8;
    [Tooltip("How many sides round a soul juice tank's tap flow.")]
    [Min(3)] public int tankFlowSides = 16;

    // ── Lollipop Towers ───────────────────────────
    [Tooltip("How many sides round the orb, stem, bases, ramps, seat and cap.")]
    [Min(3)] public int towerSides = 24;
    [Tooltip("How many rings the orb is cut into, top to bottom.")]
    [Min(2)] public int towerOrbRings = 16;
    [Tooltip("How many pieces round the doughnut.")]
    [Min(3)] public int towerDoughnutSides = 20;
    [Tooltip("How many pieces round the doughnut's ring, cut across.")]
    [Min(3)] public int towerDoughnutTubeSides = 10;
    [Tooltip("The broken (Destruction) orb's grid, round it.")]
    [Min(3)] public int towerBrokenOrbSides = 96;
    [Tooltip("The broken (Destruction) orb's grid, top to bottom.")]
    [Min(2)] public int towerBrokenOrbRings = 48;
    [Tooltip("How many points each Destruction hole's edge is looked up at, round it.")]
    [Min(8)] public int towerHoleEdgeSteps = 256;

    // ── Turret Towers ─────────────────────────────
    [Tooltip("How many sides round the turret's hollow nose. Its body is a lollipop tower's.")]
    [Min(3)] public int turretNoseSides = 24;

    // ── Round Structures ──────────────────────────
    [Tooltip("How many sides round a freestanding Round Column.")]
    [Min(3)] public int roundStructureSides = 48;

    // ── Outposts ──────────────────────────────────
    [Tooltip("How many sides round an outpost's columns, and the columns standing on a Round Column.")]
    [Min(3)] public int outpostColumnSides = 24;

    // ── NomKabar Trees ────────────────────────────
    [Tooltip("How many sides round the bell and stem.")]
    [Min(3)] public int treeSides = 18;
    [Tooltip("How many sides round each arm.")]
    [Min(3)] public int treeArmSides = 14;
    [Tooltip("How many rings down the bell.")]
    [Min(1)] public int treeBellRings = 11;
    [Tooltip("How many rings the ball the arms meet at is cut into, top to bottom.")]
    [Min(2)] public int treeHubRings = 11;
    [Tooltip("How many points the arm's bend is worked out at. Only the shape of the curve: the " +
             "rings along the arm are spaced by Arm Ring Spacing.")]
    [Min(2)] public int treeArmSteps = 42;
    [Tooltip("How far apart the rings along each arm stand, as a share of the arm's radius " +
             "(at most 160 rings an arm). SMALLER is finer and heavier.")]
    [Min(0.05f)] public float treeArmRingSpacing = 0.8f;
    [Tooltip("Rows down each join's flare, from the arm's ring to the ball.")]
    [Min(1)] public int treeJoinRows = 6;

    // ── Blob Structures ───────────────────────────
    [Tooltip("The grid's cell, as a share of a quarter of the blob's radius. Bigger is coarser.")]
    [Min(0.05f)] public float blobCellScale = 1.4907f;
    [Tooltip("The fewest cells across the blob, however coarse Cell Scale makes it.")]
    [Min(2)] public int blobFewestCells = 32;
    [Tooltip("The most cells across the blob, however fine Cell Scale makes it.")]
    [Min(2)] public int blobMostCells = 148;

    // ── Arena Walls ───────────────────────────────
    [Tooltip("How many pieces a round arena wall is cut into, round it.")]
    [Min(8)] public int arenaWallSegments = 96;
    [Tooltip("The fewest pieces round an arena archway's crown, however coarse Edge Length makes it, " +
             "so a narrow arch still reads as a curve.")]
    [Min(2)] public int arenaArchwayFewestCrownSteps = 8;

    // ── Soul Fish Bowls ───────────────────────────
    [Tooltip("How many sides round the bowl and its column. Its base tiers are a lollipop tower's.")]
    [Min(3)] public int fishBowlSides = 48;
    [Tooltip("How many rings round the bowl's underside.")]
    [Min(1)] public int fishBowlUndersideRings = 10;
    [Tooltip("How many rings down the bowl's basin.")]
    [Min(1)] public int fishBowlBasinRings = 8;

    // ── Gate Puzzles ──────────────────────────────
    [Tooltip("How many sides the gate puzzle's round cuts are made with, to the whole circle. Its " +
             "sphere's sides and rows are in its Gate Puzzle preset.")]
    [Min(3)] public int gatePuzzleCircleSides = 10;
    [Tooltip("How many sides round the gate puzzle's rods.")]
    [Min(3)] public int gatePuzzleRodSides = 6;

    // ─────────────────────────────────────────────
    // WHAT THE BUILDERS READ — never below what each shape needs to hold together
    // ─────────────────────────────────────────────

    // Halved by the builders, so kept even.
    static int Even(int v, int min) { v = Mathf.Max(min, v); return v + (v & 1); }

    /// <summary>The rings' spacing along a run — <paramref name="edgeLength"/> until set.</summary>
    public float RiverRingSpacing(float edgeLength) => riverRingSpacing > 0f ? Mathf.Max(0.01f, riverRingSpacing) : edgeLength;
    public int   RiverFewestChannelColumns => Mathf.Max(1, riverFewestChannelColumns);
    public int   RiverFewestRimCornerSteps => Mathf.Max(1, riverFewestRimCornerSteps);
    public float RiverWaterSmoothStep      => Mathf.Max(0.005f, riverWaterSmoothStep);
    /// <summary>A natural run's ring spacing — 1.25× the structural one's until set.</summary>
    public float RiverNaturalRingSpacing(float edgeLength) =>
        riverNaturalRingSpacing > 0f ? Mathf.Max(0.01f, riverNaturalRingSpacing) : RiverRingSpacing(edgeLength) * 1.25f;
    /// <summary>The rings' widest spacing on a straight — Min until set, never below it.</summary>
    public float RiverRingSpacingMax(float edgeLength) =>
        Mathf.Max(RiverRingSpacing(edgeLength), riverRingSpacingMax);
    /// <summary>A natural run's widest spacing — 1.25× the structural Max until set, never below its Min.</summary>
    public float RiverNaturalRingSpacingMax(float edgeLength) =>
        Mathf.Max(RiverNaturalRingSpacing(edgeLength),
                  riverNaturalRingSpacingMax > 0f ? riverNaturalRingSpacingMax : RiverRingSpacingMax(edgeLength) * 1.25f);
    public float RiverRingSpacingDiversity        => Mathf.Clamp(riverRingSpacingDiversity, 0f, 0.9f);
    public float RiverNaturalRingSpacingDiversity => Mathf.Clamp(riverNaturalRingSpacingDiversity, 0f, 0.9f);
    public float RiverRingBendAngle               => Mathf.Max(0.1f, riverRingBendAngle);
    public int   RiverPortholeSteps        => Mathf.Max(2, riverPortholeSteps);
    public int   RiverArchwaySteps         => Mathf.Max(1, riverArchwaySteps);
    public int   RiverArchwayCornerSteps   => Mathf.Max(1, riverArchwayCornerSteps);
    public int   RiverFewestPoolMiddleColumns => Mathf.Max(3, riverFewestPoolMiddleColumns);
    public int   LandscapeEdgeSplit        => Mathf.Clamp(landscapeEdgeSplit, 1, 16);

    /// <summary>
    /// The lake water grid's square — Water Cell Size once set, else as it always was: twice
    /// <paramref name="edgeLength"/>, never more than 80 across a lake <paramref name="size"/> wide.
    /// </summary>
    public float LakeWaterCell(float edgeLength, float size) =>
        lakeWaterCellSize > 0f ? Mathf.Max(0.01f, lakeWaterCellSize) : Mathf.Max(edgeLength * 2f, size / 80f);

    /// <summary>The water grid's square as the Complexity row shows it before it is set: twice <paramref name="edgeLength"/>.</summary>
    public float LakeWaterCellShown(float edgeLength) =>
        lakeWaterCellSize > 0f ? Mathf.Max(0.01f, lakeWaterCellSize) : edgeLength * 2f;

    /// <summary>How far apart every lake's shoreline is sampled — Shoreline Spacing once set, else three times <paramref name="edgeLength"/>.</summary>
    public float LakeShorelineSpacing(float edgeLength) =>
        lakeNaturalShorelineSpacing > 0f ? Mathf.Max(0.01f, lakeNaturalShorelineSpacing) : edgeLength * 3f;

    /// <summary>How far apart the rings down a lake's bank stand — Bank Ring Spacing once set, else twice <paramref name="edgeLength"/>.</summary>
    public float LakeBankRingSpacing(float edgeLength) =>
        lakeBankRingSpacing > 0f ? Mathf.Max(0.01f, lakeBankRingSpacing) : edgeLength * 2f;

    /// <summary>How far apart the points along a lake floor's rings stand — Floor Point Spacing once set, else twice <paramref name="edgeLength"/>.</summary>
    public float LakeFloorPointSpacing(float edgeLength) =>
        lakeFloorPointSpacing > 0f ? Mathf.Max(0.01f, lakeFloorPointSpacing) : edgeLength * 2f;

    /// <summary>
    /// An island ground grid's square — Ground Cell Size once set, else as it always was: twice
    /// <paramref name="edgeLength"/>, never more than 70 across an island <paramref name="size"/> wide.
    /// </summary>
    public float LakeIslandGroundCell(float edgeLength, float size) =>
        lakeIslandGroundCellSize > 0f
            ? Mathf.Max(0.01f, lakeIslandGroundCellSize)
            : Mathf.Max(2f * Mathf.Max(0.005f, edgeLength), size / 70f);

    /// <summary>How far apart an island's shoreline is sampled — Shoreline Spacing once set, else twice <paramref name="edgeLength"/>.</summary>
    public float LakeIslandShorelineSpacing(float edgeLength) =>
        lakeIslandShorelineSpacing > 0f ? Mathf.Max(0.01f, lakeIslandShorelineSpacing) : edgeLength * 2f;

    /// <summary>
    /// How many ground squares each way make one square under the lake floor — Lower Cell Size
    /// over <paramref name="groundCell"/>, rounded; 1 until it is set.
    /// </summary>
    public int LakeIslandLowerBlock(float groundCell) =>
        lakeIslandLowerCellSize > 0f && groundCell > 0f
            ? Mathf.Max(1, Mathf.RoundToInt(lakeIslandLowerCellSize / groundCell))
            : 1;

    public int WallCurveSteps      => Mathf.Max(1, wallCurveSteps);
    public int WallColumnSides     => Mathf.Max(3, wallColumnSides);
    public int WallArchSteps       => Even(wallArchSteps, 2);
    public int WallPortholeSteps   => Even(wallPortholeSteps, 2);
    public int WallHoleSteps       => Mathf.Max(2, wallHoleSteps);
    public int WallHoleCornerSteps => Mathf.Max(1, wallHoleCornerSteps);
    public int WallHoleSpikeSteps  => Mathf.Max(1, wallHoleSpikeSteps);

    public int PipeSides      => Mathf.Max(3, pipeSides);
    public int PipeStemSides  => Mathf.Max(3, pipeStemSides);
    public int PipeBendSteps  => Mathf.Max(1, pipeBendSteps);
    public int PipeHubSides   => Mathf.Max(3, pipeHubSides);
    public int PipeTaperSteps => Mathf.Max(1, pipeTaperSteps);
    public int TankFlowSides  => Mathf.Max(3, tankFlowSides);

    public int TowerSides             => Mathf.Max(3, towerSides);
    public int TowerOrbRings          => Mathf.Max(2, towerOrbRings);
    public int TowerDoughnutSides     => Mathf.Max(3, towerDoughnutSides);
    public int TowerDoughnutTubeSides => Mathf.Max(3, towerDoughnutTubeSides);
    public int TowerBrokenOrbSides    => Mathf.Max(3, towerBrokenOrbSides);
    public int TowerBrokenOrbRings    => Mathf.Max(2, towerBrokenOrbRings);
    public int TowerHoleEdgeSteps     => Mathf.Max(8, towerHoleEdgeSteps);

    public int TurretNoseSides     => Mathf.Max(3, turretNoseSides);
    public int RoundStructureSides => Mathf.Max(3, roundStructureSides);
    public int OutpostColumnSides  => Mathf.Max(3, outpostColumnSides);

    public int TreeSides     => Mathf.Max(3, treeSides);
    public int TreeArmSides  => Mathf.Max(3, treeArmSides);
    public int TreeBellRings => Mathf.Max(1, treeBellRings);
    public int TreeHubRings  => Mathf.Max(2, treeHubRings);
    public int TreeArmSteps  => Mathf.Max(2, treeArmSteps);
    public float TreeArmRingSpacing => Mathf.Max(0.05f, treeArmRingSpacing);
    public int TreeJoinRows  => Mathf.Max(1, treeJoinRows);

    public float BlobCellScale   => Mathf.Max(0.05f, blobCellScale);
    public int   BlobFewestCells => Mathf.Max(2, Mathf.Min(blobFewestCells, blobMostCells));
    public int   BlobMostCells   => Mathf.Max(2, Mathf.Max(blobFewestCells, blobMostCells));

    public int ArenaWallSegments => Mathf.Max(8, arenaWallSegments);
    public int ArenaArchwayFewestCrownSteps => Mathf.Max(2, arenaArchwayFewestCrownSteps);

    public int FishBowlSides          => Mathf.Max(3, fishBowlSides);
    public int FishBowlUndersideRings => Mathf.Max(1, fishBowlUndersideRings);
    public int FishBowlBasinRings     => Mathf.Max(1, fishBowlBasinRings);

    public int GatePuzzleCircleSides => Mathf.Max(3, gatePuzzleCircleSides);
    public int GatePuzzleRodSides    => Mathf.Max(3, gatePuzzleRodSides);

    /// <summary>
    /// Every count copied from <paramref name="from"/> onto this one. This object is kept, so
    /// whatever points at it (<see cref="Current"/>) sees the new counts.
    /// </summary>
    public void CopyFrom(GeneratedMeshComplexity from)
    {
        if (from == null || from == this) return;
        JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(from), this);
    }
}
