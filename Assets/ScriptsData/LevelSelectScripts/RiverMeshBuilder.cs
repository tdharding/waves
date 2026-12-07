using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the river run geometry from a <see cref="RiverProfile"/>.
///
/// A run is the cross-section swept along the path its spline traces — one unbroken mesh
/// per river, including straight through its junctions. A branch does not get a piece of
/// its own: it is cut into the run it meets as a <see cref="RiverNotch"/>, a channel of the
/// branch's own width and depth carved down through the rim. The branch's own run then
/// simply stops against that wall.
///
/// Meshes are built in the segment's local space. The rim top is y = 0 and the run hangs
/// below the path by <see cref="RiverProfile.depth"/>; the rim is held flat to world up
/// along the whole sweep, so the run never rolls with the curve.
/// </summary>
public static partial class RiverMeshBuilder
{
    // Fewest segments across the half-ellipse channel floor, however coarse the detail is
    // set — a narrow river still has to read as a curve rather than a V.
    // Procedural Generation > Complexity > River Runs (GeneratedMeshComplexity) — was fixed at 6.
    private static int MinChannelSegments => GeneratedMeshComplexity.Current.RiverFewestChannelColumns;

    private const float TwoPi = Mathf.PI * 2f;

    // Stands in the water surface's edge data wherever there is no edge on that side at all —
    // across a junction mouth, out into a pool, or in the middle of an open bowl. Far enough
    // out that nothing drawn along an edge reaches it, and a plain number rather than infinity
    // so it interpolates across a face like any other distance.
    private const float NoEdge = 1000f;

    // Which of the two waters a surface is, left in the last channel of its frame so one shader
    // can draw a river's bank lines and a pool's rings without being told which it is looking at.
    // Water generated before there was a frame to bake carries no channel at all, which reads as
    // 0 — the shader takes that as "no frame" and falls back to what it drew before, rather than
    // reading a river's numbers off a pool.
    private const float RiverKind = 1f;
    private const float PoolKind  = 2f;
    // A lake is no circle: its shore distance is baked on each corner (UV1.x) rather than worked
    // out round the object's origin, which drew a phantom circle of rings on lake water.
    private const float LakeKind  = 3f;

    // The first two points of a cross-section are the underside corners; everything
    // after them is top surface, and so can be cut into by a notch.
    private const int TopProfileStart = 2;

    // How sharply the surface has to turn for the fold to count as a SEAM — one of the lines
    // the run is shaded along. The channel floor is a half-ellipse cut into flat facets, and
    // at the coarsest detail the section allows those facets turn about 35 degrees into one
    // another at their steepest; the corners that matter — rim top into channel, rim top into
    // outer wall, wall into underside — all turn 60 degrees or more. Sitting the line between
    // the two keeps the shading on the real corners and off the channel's own faceting.
    private const float SeamAngle = 45f;

    // How level a face has to be to count as part of the flat lip: within 0.05 degrees of flat.
    // The rim is built dead flat — every lip face measured on the World2 pools sits under 0.02 —
    // so this only has to clear the arithmetic. It used to be 0.81 degrees (0.9999), and that let
    // the near-flat facets of a wide bowl count as lip: one ring of them came in just under the
    // line and the next just over it, and a seam was drawn round the bowl between two faces
    // turning a fraction of a degree. 1,068 of those were on the World2 pools.
    private const float LevelFace = 0.9999996f;

    // How far the faces either side of the end of the flat lip have to turn for the end to be a
    // seam. Level against not-level is what finds the lip's end where a bowl leaves it too gently
    // for SeamAngle (5 to 20 degrees on the World2 pools); a fold of under 2 degrees is no corner
    // anyone can see, and a line drawn along it reads as a mistake.
    private const float LipEndTurn = 2f;

    // How much nearer a seam has to be before it beats another one outright. Two seams meeting
    // at a corner are both at nothing from it and the arithmetic that placed them took different
    // routes, so they answer a hair apart; inside this they count as level and the face is free
    // to keep whichever of them it has the better use for.
    private const float SeamTie = 1e-5f;

    // Stands in for "this side of the face is not a seam" in the shading data. Far enough out
    // that no authored extent reaches it, and a plain number rather than infinity so it
    // interpolates across a face like any other distance — the same trick NoEdge plays on the
    // water.
    private const float NoSeam = 1000f;

    // What UV2.x tells the run shader a face is, so the stone can be given a colour of its own
    // for each part of a run: the OUTER faces the piece shows the world — the outer walls, the
    // underside, the open ends — the RIM lip laid flat round the top, and the INNER faces of the
    // channel the water runs down. A mesh built before any of this carries no UV2 at all, which
    // reads as 0, and the shader takes that as "no kind" and leaves the stone the colour the
    // graph handed it.
    //
    // Worked out here rather than in the shader for the same reason the seams are: a steep
    // channel wall and an outer wall are both very nearly vertical, and telling them apart needs
    // to know which side of the piece a face is on, which is only known where it was built.
    private const float FaceOuter = 1f;
    private const float FaceRim   = 2f;
    private const float FaceInner = 3f;

    // The same three as a kind fixed on a face of a river piece that should still be the RUN'S
    // outer, rim or inner — so it takes whichever stone the River Runs choices give that, rather
    // than A, B or C. Only a negative number can say it: every positive one is a stone type.
    private static float RunPart(float kind) => -kind;

    // Left in UV2.w to say that the kind in UV2.x is a real one — see where it is written.
    private const float FaceMark = 1f;

    // Added to UV2.z on a piece that moves — RIVER_RUN_FOLLOWS_OBJECT in RiverRunShading.hlsl.
    private const float FollowsObjectMark = 2f;

    // Times a lollipop tower face's TowerScalePart (orb 1, stem 2), added to UV2.z on top of the
    // two marks above — RIVER_RUN_TOWER_PART_MARK in RiverRunShading.hlsl.
    private const float TowerPartMark = 4f;

    // UV3 on a stone face that is part of a face group — the Seam Clean Up Tool's — carries where
    // the face is within the GROUP's bounds, so a stone type's gradient runs once across the whole
    // group instead of starting again in every mesh it is built in: x left to right, y bottom to
    // top, each 0 to 1. z and w carry these two marks, which RiverRunShading.hlsl checks for
    // (RIVER_RUN_GROUP_MARK_Z/_W) before it trusts the rest — a mesh with no UV3 does not read
    // zeros there but whatever was left in the stream, and no seam distance, height off the rim
    // or face kind is ever this negative z.
    public const float GroupGradientMarkZ = -7.5f;
    public const float GroupGradientMarkW = 4.25f;

    // UV3 on a wall face (WallMesh.BuildFace) carries where each point is on the face's baked normal
    // map in x and y. w is this mark (RiverRunShading.hlsl's WALL_FACE_MARK_W) and z is
    // WallFaceMarkZ minus the face's facing angle plus pi — so z runs -20 to -26.3, saying which way
    // the face looks, which the shader needs to turn the map's right/up/out back into the world.
    public const float WallFaceMarkZ = -20f;
    public const float WallFaceMarkW = 6.75f;

    // How far a face has to lean off vertical before it counts as looking upward. The channel is
    // the only part of a run that does — the outer walls and the end caps are built exactly
    // vertical, and the underside faces straight down — so this only has to clear the arithmetic
    // rather than settle how steep is steep.
    private const float UpwardFace = 0.001f;

    // How far below the rim top a face may sit and still be the flat lip, over and above the
    // joint groove it is allowed to be dipped by. The groove is the only reason that band is not
    // zero; the whisker on top of it is for a rim riding a climbing sweep, where a corner reads
    // its height off the nearest centre rather than off its own.
    private const float RimWhisker = 0.005f;

    /// <summary>
    /// Where a branch meets a run: the branch's whole section, arriving on this run's
    /// centreline at <see cref="centre"/> and heading away along <see cref="direction"/>.
    /// Both are in the run mesh's local space.
    ///
    /// A mouth is not stamped into the run's surface. The run gives up whole cells over the
    /// stretch the branch covers and a patch carries the branch's section across them, so
    /// the branch's rim runs on into the run's rim and the two outer edges meet at a corner
    /// rather than one of them stopping against a wall.
    /// </summary>
    public struct RiverNotch
    {
        public Vector3 centre;
        public Vector3 direction;
        public float   innerWidth;
        public float   riverDepth;

        /// <summary>The branch's own shape. Its rim is what runs on across the run's rim, so
        /// a mouth needs the whole section and not just the channel it opens.</summary>
        public RiverProfile profile;

        /// <summary>How far out along <see cref="direction"/> the branch's own run stops —
        /// where the mouth patch picks its section up. Falls back to the width the two
        /// sections work out to when it is left at zero.</summary>
        public float collar;
    }

    // ══════════════════════════════════════════════════════════════
    // RUN
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Sweeps the cross-section through <paramref name="centres"/>, each ring turned to face
    /// its entry in <paramref name="forwards"/>. All lists are in the mesh's own local space.
    ///
    /// A branch is not stamped into the surface. The run gives up whole cells over the stretch
    /// each of its <paramref name="notches"/> covers — from the rim it opens through in to the
    /// centreline — and <see cref="BuildRunMouthPatch"/> carries the branch's own section
    /// across them. So the branch's rim runs on into this one and their two outer edges meet
    /// at a corner that is a real edge of the mesh, rather than one stopping against the other.
    ///
    /// <paramref name="edge"/> is the target length of an edge anywhere in the mesh — the same
    /// number a pool is built from, so a run and the pool it meets carry the same density.
    /// An end that runs into a pool, or out of the river it branches off, is left uncapped:
    /// the patch there carries the section on, and a cap would be a wall across the middle.
    /// </summary>
    public static Mesh BuildRun(
        RiverProfile profile, IList<Vector3> centres, IList<Vector3> forwards,
        IList<RiverNotch> notches, float edge, bool capStart = true, bool capEnd = true,
        RiverRunShadingSettings shading = null,
        StoneDesignation designation = StoneDesignation.RiverRuns, Vector3? ownKinds = null,
        List<BuiltPorthole> builtPortholes = null)
    {
        builtPortholes?.Clear();

        // A crossroads hub is swept exactly as a run is, but is a piece of its own: its faces
        // carry its Designation, and the stones it is given for its outer, rim and channel.
        var b = new MeshBuild { NextDesignation = designation, OwnKinds = ownKinds };
        if (profile == null || centres == null || forwards == null || centres.Count < 2)
            return b.ToMesh("RiverRun");

        edge = Mathf.Max(edge, 0.005f);

        var loop = BuildCrossSectionLoop(profile, edge);
        var grid = new RunGrid(profile, centres, forwards, edge);
        if (grid.Rings < 2) return b.ToMesh("RiverRun");

        // The section is the same all the way along now that nothing is stamped into it, so
        // every ring is that one outline and the caps are triangulated from it.
        var ring = new Vector3[grid.Rings][];
        for (int j = 0; j < grid.Rings; j++)
        {
            // An end left uncapped is an end a patch carries on from — a joint. The two sides
            // stand on the very same ring, but they are separate meshes with their own normals
            // and their own planar UVs, so flush they read as a crease rather than as a join.
            // Dipping the shared ring's top face, which the patch dips its matching row to
            // match, turns that line into a groove both pieces run down into: the river reads
            // as blocks laid end to end rather than as one surface that failed to be seamless.
            float dip = profile.jointGroove > 0f &&
                        ((j == 0 && !capStart) || (j == grid.Rings - 1 && !capEnd))
                      ? profile.jointGroove
                      : 0f;

            ring[j] = new Vector3[loop.Count];
            for (int i = 0; i < loop.Count; i++)
            {
                // The loop opens on its two underside corners, so everything from 2 on is the
                // top surface — the only part a joint shows in.
                float y = loop[i].y - (i >= 2 ? dip : 0f);
                ring[j][i] = grid.Line(j, loop[i].x) + Vector3.up * y;
            }
        }

        var mouths = ResolveRunMouths(profile, notches, grid, edge);

        // Walls — one flat quad per cross-section edge per step along the sweep. A cell a mouth
        // runs through is cut along the mouth's own side lines, so the rings stop exactly on
        // them and the patch picks up from there.
        // With its outer walls off, a run is its top surface over the underside, and the
        // landscape is brought up to meet its rim instead.
        int rightWall = 1, leftWall = loop.Count - 1;

        // An outer flare's points sit either side of the top surface in the loop (see
        // BuildCrossSectionLoop): the faces between them, and the walls they stand on, are the
        // run's skirt. A mouth cuts the skirt along the branch's own side lines, straight down.
        int  flareCount = (loop.Count - 2 - grid.xs.Count) / 2;
        bool flared     = flareCount > 0;

        // A porthole builds both outer walls across its own stretch, with the hole cut out.
        var holes = RunPortholes(profile, grid, mouths, ring, loop.Count);
        ReportPortholes(profile, holes, builtPortholes);

        for (int j = 0; j < grid.Rings - 1; j++)
        for (int i = 0; i < loop.Count; i++)
        {
            if (profile.wallsOff && (i == rightWall || i == leftWall)) continue;
            if ((i == rightWall || i == leftWall) && InPortholeStretch(holes, j)) continue;

            int  i2      = (i + 1) % loop.Count;
            bool flareAt = IsFlareFace(i, flareCount, grid.Columns, loop.Count);
            b.NextLabel = flareAt ? "Outer Flare" : SectionLabel(profile, loop, i, rightWall, leftWall);

            if (flared && (flareAt || i == rightWall || i == leftWall))
            {
                BuildRunSkirtFace(b, mouths, grid, ring[j][i], ring[j][i2], ring[j + 1][i2], ring[j + 1][i]);
                continue;
            }

            if (CutByMouth(b, mouths, grid, loop.Count, flareCount, i, j,
                           ring[j][i], ring[j][i2], ring[j + 1][i2], ring[j + 1][i])) continue;

            b.Quad(ring[j][i], ring[j][i2], ring[j + 1][i2], ring[j + 1][i]);
        }

        foreach (var hole in holes) BuildRunPorthole(b, hole, ring, loop.Count, grid, shading);

        // Caps at each end of the run.
        b.NextLabel = "End";
        if (capEnd)   CapRun(b, ring[grid.Rings - 1], loop, false);
        if (capStart) CapRun(b, ring[0],              loop, true);

        b.NextLabel = null;
        foreach (var mouth in mouths) BuildRunMouthPatch(b, mouth, grid, edge);

        // The run's rim rides the sweep, so the shading is measured off the centres it was
        // swept through rather than off the world — a river that climbs takes its waterline
        // up with it.
        //
        // The deepest joint groove anywhere in the piece goes with it: a groove dips the rim,
        // and a rim dipped further than the lip is allowed to fall would stop reading as rim.
        // A run carries its branches' grooves as well as its own, because a mouth patch dips
        // its row to whatever the branch arriving asked for.
        float groove = profile.jointGroove;
        foreach (var mouth in mouths)
            if (mouth.branch != null) groove = Mathf.Max(groove, mouth.branch.jointGroove);

        b.ShadeSeams(grid.centre, groove);

        return b.ToMesh("RiverRun");
    }

    // The designer overlay's name for the stretch of a run's section from loop[i] to the next point.
    private static string SectionLabel(RiverProfile profile, List<Vector2> loop, int i, int rightWall, int leftWall)
    {
        if (i == 0) return "Underside";
        if (i == rightWall || i == leftWall) return "Outer Wall";
        float across = Mathf.Abs((loop[i].x + loop[(i + 1) % loop.Count].x) * 0.5f);
        return across < profile.innerWidth * 0.5f ? "Channel" : "Rim";
    }

    private static void CapRun(MeshBuild b, Vector3[] ring, List<Vector2> shape, bool reversed)
    {
        var tris = Triangulate(shape);
        for (int i = 0; i < tris.Count; i += 3)
        {
            int a = tris[i], c = tris[i + 1], d = tris[i + 2];
            if (reversed) b.Tri(ring[d], ring[c], ring[a]);
            else          b.Tri(ring[a], ring[c], ring[d]);
        }
    }


    /// <summary>
    /// Closed cross-section outline in XY (x across, y up), counter-clockwise, starting at
    /// the two underside corners so everything after them is top surface. Rim top is y = 0.
    /// </summary>
    private static List<Vector2> BuildCrossSectionLoop(RiverProfile profile, float edge)
    {
        float halfOuter = profile.OuterWidth * 0.5f;
        float halfInner = profile.innerWidth * 0.5f;

        // An outer flare carries the outer corner on out past the rim's edge, so the outer walls
        // and the underside they stand on move out with it. Its points sit between the underside
        // corner and the rim's outermost column on each side: foot first on the right, rim edge
        // first on the left, so the loop still runs round counter-clockwise.
        var   flare = FlarePoints(CornersOf(profile), edge);
        float foot  = halfOuter + FlareReach(profile);

        var loop = new List<Vector2>();
        loop.Add(new Vector2(-foot, -profile.depth));
        loop.Add(new Vector2( foot, -profile.depth));

        // A flare falls from the rim top as it stands, so its points ride the Rim Height too.
        float lift = profile.RimLift;

        foreach (var f in flare)
            loop.Add(new Vector2(halfOuter + f.x, lift - f.y));

        foreach (float x in TopColumns(profile, edge))
            loop.Add(new Vector2(x, -SectionCut(profile, x)));

        for (int k = flare.Count - 1; k >= 0; k--)
            loop.Add(new Vector2(-(halfOuter + flare[k].x), lift - flare[k].y));

        return loop;
    }

    // ══════════════════════════════════════════════════════════════
    // OUTER FLARE
    // ══════════════════════════════════════════════════════════════
    //
    // The outer corner stretched: it starts to turn where it always did on the rim, but runs on
    // out past the rim's edge by the Outer Flare and drops by the same before it comes down
    // vertical. Below that the outer wall goes on down as it always did. Only the part past the
    // rim's edge is new geometry — inside it is the rim's own corner, just a longer curve.

    /// <summary>How far past the rim's outer edge the outer flare reaches. 0 without one.</summary>
    public static float FlareReach(RiverProfile p) => p == null ? 0f : CornersOf(p).flare;

    /// <summary>How far below the rim top the foot of the outer flare is — where the vertical
    /// outer wall starts. 0 without a flare.</summary>
    public static float FlareFootFall(RiverProfile p)
    {
        if (p == null) return 0f;
        var c = CornersOf(p);
        return c.flare > 0f ? c.outerY - p.RimLift : 0f;
    }

    // How far round the stretched corner the rim's outer edge comes: the angle the quarter
    // ellipse has turned through there, a quarter turn with no flare.
    private static float OuterEdgeAngle(RimCorners c)
    {
        float rx = c.outerX + c.flare;
        return rx > 0f ? Mathf.Asin(Mathf.Clamp01(c.outerX / rx)) : HalfPi;
    }

    // The stretched corner's steps on the rim itself, by angle as an unstretched corner's are.
    private static int OuterCornerSteps(RimCorners c, float edge)
    {
        if (c.flare <= 0f) return CornerSteps(c.outerX, c.outerY, edge);

        float rx  = c.outerX + c.flare;
        float arc = OuterEdgeAngle(c) * Mathf.Sqrt((rx * rx + c.outerY * c.outerY) * 0.5f);
        return Mathf.Max(MinRimCornerSegments, Mathf.CeilToInt(arc / edge));
    }

    /// <summary>
    /// The outer flare's points past the rim's outer edge, foot first: x how far out past the
    /// edge, y how far below the rim top. Stepped by angle round the rest of the stretched corner,
    /// so the curve is even however steep it gets. The rim's edge itself is not among them — it
    /// is the rim's own outermost column. Empty without a flare.
    /// </summary>
    private static List<Vector2> FlarePoints(RimCorners c, float edge)
    {
        var pts = new List<Vector2>();
        if (c.flare <= 0f) return pts;

        edge = Mathf.Max(edge, 0.001f);

        float rx   = c.outerX + c.flare;
        float from = OuterEdgeAngle(c);
        float arc  = (HalfPi - from) * Mathf.Sqrt((rx * rx + c.outerY * c.outerY) * 0.5f);
        int   n    = Mathf.Max(MinRimCornerSegments, Mathf.CeilToInt(arc / edge));

        for (int k = 0; k < n; k++)
        {
            float t = k == 0 ? HalfPi : HalfPi - (HalfPi - from) * k / n;
            pts.Add(new Vector2(k == 0 ? c.flare : rx * Mathf.Sin(t) - c.outerX,
                                c.outerY * (1f - Mathf.Cos(t))));
        }
        return pts;
    }

    // Fewest segments round a rounded rim corner, however coarse the detail is set — at the
    // detail the worlds are built at, a rim is only one or two edges wide. Kept low: every
    // corner step is a column the run carries and a pool's mouth has to fan into its own.
    // Procedural Generation > Complexity > River Runs (GeneratedMeshComplexity) — was fixed at 3.
    private static int MinRimCornerSegments => GeneratedMeshComplexity.Current.RiverFewestRimCornerSteps;

    // Deepest a rounded corner may fall, as a share of the room under it: the channel has to keep
    // a floor below the inner corner, and the outer wall some height below the outer one.
    private const float MaxCornerDrop = 0.9f;

    private const float HalfPi = Mathf.PI * 0.5f;

    // The two rounded corners of one rim: how far across each one reaches and how far it falls.
    // Both nothing on a flat rim, which is every Structural River Run.
    private struct RimCorners
    {
        public float innerX, innerY;   // the channel side
        public float outerX, outerY;   // the outer wall side

        // How far the outer corner carries on past the rim's outer edge — the Outer Flare. The
        // corner then reaches outerX + flare across and outerY down (which takes the flare too).
        public float flare;

        public bool Any => innerX > 0f || outerX > 0f;
    }

    private static RimCorners CornersOf(RiverProfile p)
    {
        var c = new RimCorners();
        float k = Mathf.Clamp01(p.rimRounding);
        if (k > 0f && p.rimWidth > 0.0001f)
        {
            // With the walls off the outer edge stays level, to meet the ground, and the whole
            // rounding goes to the channel side. With them on, each corner takes half the rim.
            if (p.wallsOff)
                c.innerX = k * p.rimWidth;
            else
                c.innerX = c.outerX = k * p.rimWidth * 0.5f;

            c.innerY = Mathf.Min(c.innerX, ChannelBelowRim(p) * MaxCornerDrop);
            c.outerY = Mathf.Min(c.outerX, DepthBelowRim(p) * MaxCornerDrop);
        }

        // The flare stretches the outer corner out and down by the same amount. A square corner
        // has nothing to stretch, so there the flare is a corner of its own, starting right on
        // the rim's edge.
        if (!p.wallsOff && p.outerFlare > 0f)
        {
            c.flare  = p.outerFlare;
            c.outerY = Mathf.Min(c.outerX + c.flare, DepthBelowRim(p) * MaxCornerDrop);
        }
        return c;
    }

    // ── Rim Height ──
    // A river's Rim Height moves its rim top off y = 0 while the channel floor, the underside and
    // the water stay put. Every corner and curve of the section is worked out below the rim as it
    // now stands (these two), and SectionCut / the pool's floor then add the lift back on, so
    // everything built from them — run, mouth patches, pool, water edges — moves together.

    // The channel floor below the rim top as it now stands.
    private static float ChannelBelowRim(RiverProfile p) => p.riverDepth + p.RimLift;

    // The underside below the rim top as it now stands.
    private static float DepthBelowRim(RiverProfile p) => p.depth + p.RimLift;

    /// <summary>
    /// How far below the rim top the top surface lies, <paramref name="across"/> from the
    /// centreline (either side). The one place the section's shape is decided — the run, its
    /// grid, its mouth patches and a pool's mouth patches all read it, so they always agree.
    ///
    /// A flat rim is exactly <see cref="ChannelFloor"/>. A rounded one turns each corner on a
    /// quarter ellipse, and the channel then hangs from the foot of the inner corner instead of
    /// the rim top: it still bottoms out at the river depth, and meets the corner on a vertical
    /// tangent, so the bank runs down into it without a crease.
    ///
    /// <paramref name="outerCorner"/> false reads the rim as if its outer corner were square. A
    /// mouth patch carries a branch's section in across another rim, and its sides must land on
    /// that rim's own surface — the branch's outer corner belongs to its own wall, which stops
    /// where the patch starts.
    /// </summary>
    public static float SectionCut(RiverProfile p, float across, bool outerCorner = true)
        => SectionCutBelowRim(p, across, outerCorner) - p.RimLift;

    // SectionCut measured from the rim top as it now stands — see Rim Height above.
    private static float SectionCutBelowRim(RiverProfile p, float across, bool outerCorner)
    {
        float a         = Mathf.Abs(across);
        float halfInner = p.innerWidth * 0.5f;
        float channel   = ChannelBelowRim(p);

        var c = CornersOf(p);
        if (!c.Any) return ChannelFloor(a, halfInner, channel);

        if (a < halfInner)
        {
            float k = a / halfInner;
            return c.innerY + (channel - c.innerY) * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
        }

        float fromInner = a - halfInner;
        if (c.innerX > 0f && fromInner < c.innerX)
            return CornerFall(c.innerX - fromInner, c.innerX, c.innerY);

        float fromOuter = p.OuterWidth * 0.5f - a;
        if (outerCorner && c.outerX > 0f && fromOuter < c.outerX)
            return CornerFall(c.outerX - fromOuter, c.outerX + c.flare, c.outerY);

        return 0f;
    }

    // A quarter ellipse from level (d = 0) to a vertical face (d = rx): how far it has fallen
    // d in from where it starts to turn.
    private static float CornerFall(float d, float rx, float ry)
    {
        float t = Mathf.Clamp01(d / rx);
        return ry * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - t * t)));
    }

    private static int CornerSteps(float rx, float ry, float edge)
    {
        float arc = HalfPi * Mathf.Sqrt((rx * rx + ry * ry) * 0.5f);
        return Mathf.Max(MinRimCornerSegments, Mathf.CeilToInt(arc / edge));
    }

    // Where a rounded rim is cut across, as distances from the centreline, outer edge inwards,
    // ending on the channel edge. A corner is stepped by angle so its points sit evenly round
    // the curve rather than bunching where it is steep.
    private static List<float> RoundedRimColumns(
        RimCorners c, float halfOuter, float halfInner, float edge)
    {
        var d = new List<float>();

        float flatFrom = halfOuter - c.outerX;   // where the outer corner comes level
        float flatTo   = halfInner + c.innerX;   // where the inner corner starts to fall

        if (c.outerX > 0f && c.flare <= 0f)
        {
            int n = CornerSteps(c.outerX, c.outerY, edge);
            for (int i = 0; i < n; i++)
                d.Add(flatFrom + c.outerX * Mathf.Cos(HalfPi * i / n));
        }
        else if (c.outerX > 0f)
        {
            // Stretched by a flare: only the part of the longer curve on the rim, from the edge
            // in to where it comes level. The rest is the flare's.
            float rx    = c.outerX + c.flare;
            float edgeA = OuterEdgeAngle(c);
            int   n     = OuterCornerSteps(c, edge);
            for (int i = 0; i < n; i++)
                d.Add(i == 0 ? flatFrom + c.outerX : flatFrom + rx * Mathf.Sin(edgeA * (n - i) / n));
        }

        float flat = flatFrom - flatTo;
        if (flat > 0.0001f)
        {
            int n = Mathf.Max(1, Mathf.CeilToInt(flat / edge));
            for (int i = 0; i < n; i++)
                d.Add(Mathf.Lerp(flatFrom, flatTo, (float)i / n));
        }

        if (c.innerX > 0f)
        {
            int n = CornerSteps(c.innerX, c.innerY, edge);
            for (int i = 0; i < n; i++)
                d.Add(flatTo - c.innerX * Mathf.Sin(HalfPi * i / n));
        }

        d.Add(halfInner);
        return d;
    }

    /// <summary>
    /// Where the top surface is cut across the width, right rim inwards, over the channel and
    /// out across the left rim. The rims are stepped too, so a mouth cuts cleanly through them.
    ///
    /// The count comes off <paramref name="edge"/> alone, and a pool sizes its mouths by the
    /// same call — so the lines of a river's section have somewhere to run when it meets one.
    /// </summary>
    public static List<float> TopColumns(RiverProfile profile, float edge)
    {
        var xs = new List<float>();
        if (profile == null) return xs;

        float halfOuter = profile.OuterWidth * 0.5f;
        float halfInner = profile.innerWidth * 0.5f;
        edge = Mathf.Max(edge, 0.001f);

        // Always an even number of steps, so the centreline is a line of the section rather
        // than something that falls between two of them. A branch arriving runs its channel
        // all the way in to that line, and has to have vertices there to land on.
        int channelSteps = ChannelSteps(profile, edge);

        // A rounded rim is stepped round its corners; every run that has one carries the same
        // columns, because every caller reads them from here.
        var corners = CornersOf(profile);
        if (corners.Any)
        {
            var rim = RoundedRimColumns(corners, halfOuter, halfInner, edge);
            xs.AddRange(rim);
            for (int i = 1; i < channelSteps; i++)
                xs.Add(halfInner - profile.innerWidth * i / channelSteps);
            for (int i = rim.Count - 1; i >= 0; i--)
                xs.Add(-rim[i]);
            return xs;
        }

        int rimSteps     = FlatRimSteps(profile, edge);

        for (int i = 0; i <= rimSteps; i++)
            xs.Add(rimSteps == 0 ? halfOuter
                                 : Mathf.Lerp(halfOuter, halfInner, (float)i / rimSteps));
        for (int i = 1; i < channelSteps; i++)
            xs.Add(halfInner - profile.innerWidth * i / channelSteps);
        for (int i = 0; i <= rimSteps; i++)
            xs.Add(rimSteps == 0 ? -halfOuter
                                 : Mathf.Lerp(-halfInner, -halfOuter, (float)i / rimSteps));

        return xs;
    }

    private static int ChannelSteps(RiverProfile profile, float edge)
    {
        int n = Mathf.Max(MinChannelSegments, Mathf.CeilToInt(profile.innerWidth / edge));
        return (n & 1) != 0 ? n + 1 : n;
    }

    private static int FlatRimSteps(RiverProfile profile, float edge)
        => profile.rimWidth <= 0.0001f ? 0 : Mathf.Max(1, Mathf.CeilToInt(profile.rimWidth / edge));

    // How many columns the section would have with a flat rim — exactly TopColumns' count for a
    // Structural River Run, edge-long columns for a rounded one.
    private static int FlatRimColumns(RiverProfile profile, float edge)
    {
        edge = Mathf.Max(edge, 0.001f);
        return ChannelSteps(profile, edge) + 2 * FlatRimSteps(profile, edge);
    }

    // Half-ellipse: full depth on the centreline, flush with the rim at the channel edge.
    private static float ChannelFloor(float across, float halfInner, float riverDepth)
    {
        if (halfInner <= 0f || across >= halfInner) return 0f;
        float k = across / halfInner;
        return riverDepth * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
    }

    // ══════════════════════════════════════════════════════════════
    // WATER
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Sweeps the water surface along the same centres the run was swept along: a flat
    /// ribbon the full inner width, held <paramref name="waterLevel"/> below the rim top.
    /// Sunk water buries its own edges in the channel wall, so there is never a seam at the
    /// waterline.
    ///
    /// The centres are the rim top of the run, so a run that climbs or drops carries its
    /// water with it — the surface keeps the same distance from the rim the whole way.
    ///
    /// A branch passes the river it leaves as <paramref name="join"/>, and its water is cut on
    /// that river's ribbon edge so the two butt — see <see cref="RiverJoin"/>. UV3 is left for
    /// the designer, which writes the mouths a water meets onto it once everything is built.
    /// </summary>
    public static Mesh BuildWater(
        RiverProfile profile, float waterLevel,
        IList<Vector3> centres, IList<Vector3> forwards,
        RiverJoin? join = null)
    {
        var b = new MeshBuild();
        if (centres == null || forwards == null || centres.Count < 2) return b.ToMesh("RiverWater");

        int rings = Mathf.Min(centres.Count, forwards.Count);
        if (rings < 2) return b.ToMesh("RiverWater");

        WaterSides(profile, waterLevel, centres, forwards,
                   out var left, out var right, out var halves, out var shores, out var along,
                   out var halvesL, out var shoresL);

        // A branch's water stops on the edge of the river it leaves rather than running on over
        // it. Each side is cut where it crosses that edge, so the end lies along it however the
        // branch leans; the rings behind a cut fold onto it, and the faces between them collapse
        // and are dropped.
        var alongL = (float[])along.Clone();
        var alongR = (float[])along.Clone();
        int first  = 0;
        if (join.HasValue && join.Value.edge != null && join.Value.edge.Length >= 2)
        {
            // That river's water edge as it was really built, so the end follows its bend
            // exactly rather than a straight line across it — see BuildJoinEnd.
            int cutL = CutAtEdge(join.Value.edge, left,  alongL, out float edgeL);
            int cutR = CutAtEdge(join.Value.edge, right, alongR, out float edgeR);
            if (cutL >= 0 && cutR >= 0)
                first = BuildJoinEnd(b, join.Value.edge, edgeL, edgeR, cutL, cutR,
                                     left, right, alongL, alongR, halves, shores,
                                     halvesL, shoresL, centres, forwards);
        }
        else if (join.HasValue && join.Value.ribbon > 0f)
        {
            int cutL = CutAtJoin(join.Value, left,  alongL);
            int cutR = CutAtJoin(join.Value, right, alongR);
            if (cutL >= 0 && cutR >= 0) first = Mathf.Min(cutL, cutR);
        }

        for (int j = first; j < rings - 1; j++)
        {
            // The lines run the whole length of the ribbon — across a junction mouth and over a
            // pool's rim — with nothing easing them off at either end.
            int k = j + 1;
            b.Quad(left[j], left[k], right[k], right[j],
                   RunEdgeData(shoresL[j], shores[j], -halvesL[j], alongL[j]),
                   RunEdgeData(shoresL[k], shores[k], -halvesL[k], alongL[k]),
                   RunEdgeData(shoresL[k], shores[k],  halves[k],  alongR[k]),
                   RunEdgeData(shoresL[j], shores[j],  halves[j],  alongR[j]),
                   RunFlowData(-halvesL[j], alongL[j]),
                   RunFlowData(-halvesL[k], alongL[k]),
                   RunFlowData( halves[k], alongR[k]),
                   RunFlowData( halves[j], alongR[j]));
        }

        return b.ToMesh("RiverWater");
    }

    /// <summary>
    /// Cuts one side of a branch's water where it crosses the edge of the river it leaves: every
    /// corner behind the crossing is moved onto it, with the distance along the channel it lies
    /// at. The side runs straight between rings, so the crossing is exact. Hands back the ring the
    /// crossing lies after, or -1 where the side never crosses and is left whole.
    /// </summary>
    private static int CutAtJoin(RiverJoin join, Vector3[] side, float[] along)
    {
        for (int j = 0; j < side.Length - 1; j++)
        {
            float o0 = join.PastEdge(side[j]);
            float o1 = join.PastEdge(side[j + 1]);

            // Already out past the edge where the water starts: nothing over that river to cut.
            if (j == 0 && o0 >= 0f) return -1;
            if (o1 < 0f) continue;

            float   t = o0 / (o0 - o1);
            Vector3 p = Vector3.Lerp(side[j], side[j + 1], t);
            float   a = Mathf.Lerp(along[j], along[j + 1], t);

            for (int k = 0; k <= j; k++)
            {
                side[k]  = p;
                along[k] = a;
            }
            return j;
        }
        return -1;
    }

    /// <summary>
    /// The two side lines of a river's water as <see cref="BuildWater"/> lays them, ring by ring:
    /// the ribbon's own edges, the waterline each ring reads, and the distance along the channel.
    /// A branch reads the river it leaves through this, so it is cut on exactly the edge that
    /// river's water was built to.
    ///
    /// <paramref name="halves"/> and <paramref name="shores"/> are the right side's;
    /// <paramref name="halvesL"/> and <paramref name="shoresL"/> the left's. They differ only where
    /// Bank Noise moves each bank its own way — see RiverMeshBuilder.BankNoise.cs.
    /// </summary>
    public static void WaterSides(
        RiverProfile profile, float waterLevel,
        IList<Vector3> centres, IList<Vector3> forwards,
        out Vector3[] left, out Vector3[] right,
        out float[] halves, out float[] shores, out float[] along,
        out float[] halvesL, out float[] shoresL)
    {
        int rings = Mathf.Min(centres.Count, forwards.Count);

        float half = WaterRibbonHalfWidth(profile, waterLevel);
        float y    = -waterLevel;

        // Where the channel wall comes up through the surface. The ribbon is the full inner
        // width and buries its own edges in that wall, so the line the water is actually seen
        // to end on is this far in from the edge it is built to — and that line, not the mesh
        // edge, is what the surface reads to draw ripples along its banks.
        float shore = WaterHalfWidth(profile, waterLevel);

        // Where a width override widens or narrows the channel, the ribbon and its waterline move
        // with it, ring by ring, just as the run's own section does.
        var   widths    = InnerWidthsAlong(profile, centres);
        float baseInner = profile.innerWidth * 0.5f;
        halves  = new float[rings];
        shores  = new float[rings];
        halvesL = new float[rings];
        shoresL = new float[rings];

        // Each bank moved out by its Bank Noise, read at the same place along the run as the run's
        // own rings read it, so the ribbon's edges stay buried and its waterlines stay on the bank.
        var shifts = BankShiftsAlong(profile, centres);
        var ramp   = shifts != null ? BankRampOf(profile) : default;

        left  = new Vector3[rings];
        right = new Vector3[rings];
        along = new float[rings];

        for (int j = 0; j < rings; j++)
        {
            Vector3 fwd = forwards[j];
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-8f) fwd = Vector3.forward;
            fwd.Normalize();

            float inner = widths != null ? widths[j] * 0.5f : baseInner;
            halves[j] = AcrossAt(half,  baseInner, inner);
            shores[j] = AcrossAt(shore, baseInner, inner);
            halvesL[j] = halves[j];
            shoresL[j] = shores[j];

            if (shifts != null)
            {
                float squeeze = inner / Mathf.Max(baseInner, 1e-6f);
                halves[j]  += BankOutward(ramp, half,  shifts[j].x, squeeze);
                shores[j]  += BankOutward(ramp, shore, shifts[j].x, squeeze);
                halvesL[j] += BankOutward(ramp, half,  shifts[j].y, squeeze);
                shoresL[j] += BankOutward(ramp, shore, shifts[j].y, squeeze);
            }

            // Flat to world up, exactly as the run's rim is, so the two never disagree.
            Vector3 across = Vector3.Cross(Vector3.up, fwd);
            left[j]  = centres[j] - across * halvesL[j] + Vector3.up * y;
            right[j] = centres[j] + across * halves[j] + Vector3.up * y;

            if (j > 0) along[j] = along[j - 1] + Vector3.Distance(centres[j - 1], centres[j]);
        }
    }

    /// <summary>
    /// <see cref="CutAtJoin"/> on the edge the river it leaves was really built to, rather than a
    /// straight line across the junction. Where the side first crosses <paramref name="edge"/>
    /// (seen from above), every corner behind is moved onto the crossing — at the edge's own
    /// height there, so the two waters meet without a step. <paramref name="edgeAt"/> is where on
    /// the edge it crossed: segment index plus the fraction along it. -1 where it never crosses.
    /// </summary>
    private static int CutAtEdge(Vector3[] edge, Vector3[] side, float[] along, out float edgeAt)
    {
        edgeAt = -1f;
        for (int j = 0; j < side.Length - 1; j++)
        {
            float bestT = float.MaxValue, bestU = 0f;
            int   bestI = -1;
            for (int i = 0; i < edge.Length - 1; i++)
            {
                if (!CrossFlat(side[j], side[j + 1], edge[i], edge[i + 1], out float t, out float u))
                    continue;
                if (t < bestT) { bestT = t; bestU = u; bestI = i; }
            }
            if (bestI < 0) continue;

            Vector3 p = Vector3.Lerp(side[j], side[j + 1], bestT);
            p.y = Mathf.Lerp(edge[bestI].y, edge[bestI + 1].y, bestU);
            float a = Mathf.Lerp(along[j], along[j + 1], bestT);

            for (int k = 0; k <= j; k++)
            {
                side[k]  = p;
                along[k] = a;
            }
            edgeAt = bestI + bestU;
            return j;
        }
        return -1;
    }

    // Where two lines cross seen from above: t along p0→p1, u along q0→q1, both 0..1.
    private static bool CrossFlat(Vector3 p0, Vector3 p1, Vector3 q0, Vector3 q1,
                                  out float t, out float u)
    {
        t = u = 0f;
        float rx = p1.x - p0.x, rz = p1.z - p0.z;
        float sx = q1.x - q0.x, sz = q1.z - q0.z;
        float den = rx * sz - rz * sx;
        if (Mathf.Abs(den) < 1e-12f) return false;

        float qx = q0.x - p0.x, qz = q0.z - p0.z;
        t = (qx * sz - qz * sx) / den;
        u = (qx * rz - qz * rx) / den;
        return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
    }

    /// <summary>
    /// Lays the end of a branch's water exactly along the bent edge of the river it leaves.
    ///
    /// Each side of the branch is cut where it crosses that edge, but a straight end between the
    /// two cuts is not the edge: that river bends, so its edge bows away from the straight line
    /// (a crack of bed between the two waters) or out past it (the two waters lying one over the
    /// other, which shows on see-through water). So the end is built from the edge's own corners
    /// between the two cuts, zipped onto the first ring of the branch standing wholly clear of
    /// that edge; the rings between are given up to it. Hands back that ring, from which the
    /// ribbon carries on as usual — or, where no ring stands clear, the straight end as before.
    /// </summary>
    private static int BuildJoinEnd(
        MeshBuild b, Vector3[] edge, float edgeL, float edgeR, int cutL, int cutR,
        Vector3[] left, Vector3[] right, float[] alongL, float[] alongR,
        float[] halves, float[] shores, float[] halvesL, float[] shoresL,
        IList<Vector3> centres, IList<Vector3> forwards)
    {
        int straight = Mathf.Min(cutL, cutR);
        int rings    = left.Length;
        if (edgeL < 0f || edgeR < 0f) return straight;

        // The edge's own corners between the two cuts, walking from the left cut to the right.
        var bottom = new List<Vector3> { left[cutL] };
        if (edgeL < edgeR)
            for (int i = Mathf.FloorToInt(edgeL) + 1; i <= Mathf.CeilToInt(edgeR) - 1; i++) bottom.Add(edge[i]);
        else
            for (int i = Mathf.CeilToInt(edgeL) - 1; i >= Mathf.FloorToInt(edgeR) + 1; i--) bottom.Add(edge[i]);
        bottom.Add(right[cutR]);

        Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        Vector3 Ahead(int r)
        {
            Vector3 f = Flat(forwards[r]);
            return f.sqrMagnitude < 1e-8f ? Vector3.zero : f.normalized;
        }

        // The first ring with the whole of the end behind it, toward the other river.
        int top = -1;
        for (int r = Mathf.Max(cutL, cutR) + 1; r < rings && top < 0; r++)
        {
            Vector3 fwd = Ahead(r);
            Vector3 row = Flat(right[r] - left[r]);
            if (fwd == Vector3.zero || row.sqrMagnitude < 1e-8f) continue;
            Vector3 into = Vector3.Cross(Vector3.up, row).normalized;
            if (Vector3.Dot(into, fwd) < 0f) into = -into;

            bool clear = true;
            foreach (var p in bottom)
                if (Vector3.Dot(Flat(p - left[r]), into) > -1e-4f) { clear = false; break; }
            if (clear) top = r;
        }
        if (top < 0) return straight;

        // Up the left side to that ring, across it, and back down the right side.
        var upper = new List<Vector3>();
        var upperData = new List<(Vector4 e, Vector4 f)>();
        for (int k = cutL + 1; k <= top; k++)
        {
            upper.Add(left[k]);
            upperData.Add((RunEdgeData(shoresL[k], shores[k], -halvesL[k], alongL[k]), RunFlowData(-halvesL[k], alongL[k])));
        }
        for (int k = top; k >= cutR + 1; k--)
        {
            upper.Add(right[k]);
            upperData.Add((RunEdgeData(shoresL[k], shores[k], halves[k], alongR[k]), RunFlowData(halves[k], alongR[k])));
        }

        // The edge's corners read the branch as its ring there does: across its centreline,
        // along its channel.
        Vector3 c0     = centres[top];
        Vector3 ahead  = Ahead(top);
        Vector3 across = Vector3.Cross(Vector3.up, ahead);
        var bottomData = new List<(Vector4 e, Vector4 f)>(bottom.Count);
        foreach (var p in bottom)
        {
            Vector3 d = Flat(p - c0);
            float x = Vector3.Dot(d, across);
            float a = alongL[top] + Vector3.Dot(d, ahead);
            bottomData.Add((RunEdgeData(shoresL[top], shores[top], x, a), RunFlowData(x, a)));
        }

        // The end is one polygon: along the edge from the left cut to the right, up the right
        // side to that ring, across it and back down the left side. Clipped into triangles ear
        // by ear, so a bowed edge never folds a face over another.
        var poly = new List<Vector3>(bottom);
        var data = new List<(Vector4 e, Vector4 f)>(bottomData);
        for (int i = upper.Count - 1; i >= 0; i--) { poly.Add(upper[i]); data.Add(upperData[i]); }

        float Area2(Vector3 a, Vector3 c, Vector3 d) => (c.x - a.x) * (d.z - a.z) - (c.z - a.z) * (d.x - a.x);

        float winding = 0f;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector3 a = poly[i], c = poly[(i + 1) % poly.Count];
            winding += a.x * c.z - c.x * a.z;
        }
        float sign = winding >= 0f ? 1f : -1f;

        bool Inside(Vector3 p, Vector3 a, Vector3 c, Vector3 d)
        {
            const float eps = 1e-7f;
            return sign * Area2(a, c, p) > eps && sign * Area2(c, d, p) > eps && sign * Area2(d, a, p) > eps;
        }

        void Face(int i0, int i1, int i2)
        {
            Vector3 p0 = poly[i0], p1 = poly[i1], p2 = poly[i2];
            var d0 = data[i0]; var d1 = data[i1]; var d2 = data[i2];
            if (Vector3.Cross(p1 - p0, p2 - p0).y < 0f) { (p1, p2) = (p2, p1); (d1, d2) = (d2, d1); }
            b.Tri(p0, p1, p2, d0.e, d1.e, d2.e, d0.f, d1.f, d2.f);
        }

        var open = new List<int>(poly.Count);
        for (int i = 0; i < poly.Count; i++) open.Add(i);

        int guard = poly.Count * poly.Count;
        while (open.Count > 3 && guard-- > 0)
        {
            int ear = -1;
            for (int k = 0; k < open.Count && ear < 0; k++)
            {
                int ia = open[(k + open.Count - 1) % open.Count], ib = open[k], ic = open[(k + 1) % open.Count];
                if (sign * Area2(poly[ia], poly[ib], poly[ic]) <= 1e-9f) continue;   // reflex or flat

                bool empty = true;
                foreach (int o in open)
                {
                    if (o == ia || o == ib || o == ic) continue;
                    if (Inside(poly[o], poly[ia], poly[ib], poly[ic])) { empty = false; break; }
                }
                if (empty) ear = k;
            }

            // Only flat corners left (corners of the edge lying on a straight line): take the
            // least bent, whose face is nothing — Tri drops it — rather than a reflex one.
            if (ear < 0)
            {
                float best = float.MinValue;
                for (int k = 0; k < open.Count; k++)
                {
                    int ia = open[(k + open.Count - 1) % open.Count], ib = open[k], ic = open[(k + 1) % open.Count];
                    float a = sign * Area2(poly[ia], poly[ib], poly[ic]);
                    if (a > best) { best = a; ear = k; }
                }
            }

            int pa = open[(ear + open.Count - 1) % open.Count], pb = open[ear], pc = open[(ear + 1) % open.Count];
            Face(pa, pb, pc);
            open.RemoveAt(ear);
        }
        if (open.Count == 3) Face(open[0], open[1], open[2]);

        return top;
    }

    /// <summary>
    /// The longest a stretch of water is left between two rings once smoothed — Procedural
    /// Generation > Complexity > River Runs (GeneratedMeshComplexity), was fixed at 0.1.
    /// </summary>
    public static float WaterSmoothEdge => GeneratedMeshComplexity.Current.RiverWaterSmoothStep;

    /// <summary>
    /// The water's sweep with its height made smooth to ride on. A run's rings lie a whole
    /// Detail apart and its water climbs or drops in straight pieces between them, so the slope
    /// turns a corner at every ring — and the boat, which reads its height off this surface,
    /// feels every one. This fills each gap with rings no more than
    /// <paramref name="maxEdge"/> apart whose height follows a curve through the original
    /// rings, so the slope changes gradually instead.
    ///
    /// Across the ground the new rings sit on the straight line between the old ones, as the
    /// run's own walls do. The curve never rises above or falls below the rings either side of
    /// it (monotone), so water held level into a pool does not dip before it. The heights are
    /// then eased over <see cref="WaterSmoothRadius"/> (<see cref="EaseWaterHeights"/>), with
    /// the first and last rings held exactly, so the water still meets the pool and the river
    /// it leaves edge to edge.
    /// </summary>
    public static void SmoothWaterSweep(
        IList<Vector3> centres, IList<Vector3> forwards, float maxEdge,
        out List<Vector3> smoothCentres, out List<Vector3> smoothForwards)
    {
        int n = Mathf.Min(centres.Count, forwards.Count);
        smoothCentres  = new List<Vector3>(n);
        smoothForwards = new List<Vector3>(n);
        if (n < 2)
        {
            for (int i = 0; i < n; i++) { smoothCentres.Add(centres[i]); smoothForwards.Add(forwards[i]); }
            return;
        }

        // Ground distance between rings, and the slope of each straight piece.
        var gap   = new float[n - 1];
        var slope = new float[n - 1];
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 d = centres[i + 1] - centres[i];
            float   y = d.y;
            d.y = 0f;
            gap[i]   = d.magnitude;
            slope[i] = gap[i] > 1e-5f ? y / gap[i] : 0f;
        }

        // How steep the curve runs through each ring: level where the water turns from climbing
        // to dropping, otherwise a blend of the pieces either side weighted by their lengths.
        var tangent = new float[n];
        tangent[0]     = slope[0];
        tangent[n - 1] = slope[n - 2];
        for (int i = 1; i < n - 1; i++)
        {
            float a = slope[i - 1], b = slope[i];
            if (a * b <= 0f) { tangent[i] = 0f; continue; }

            float wa = 2f * gap[i] + gap[i - 1];
            float wb = gap[i] + 2f * gap[i - 1];
            tangent[i] = (wa + wb) / (wa / a + wb / b);
        }

        float edge = Mathf.Max(0.01f, maxEdge);
        for (int i = 0; i < n - 1; i++)
        {
            Vector3 c0 = centres[i], c1 = centres[i + 1];
            Vector3 f0 = forwards[i], f1 = forwards[i + 1];
            float   h  = gap[i];

            smoothCentres.Add(c0);
            smoothForwards.Add(f0);

            int pieces = Mathf.Max(1, Mathf.CeilToInt(h / edge));
            for (int k = 1; k < pieces; k++)
            {
                float t  = (float)k / pieces;
                float t2 = t * t, t3 = t2 * t;

                Vector3 c = Vector3.Lerp(c0, c1, t);
                c.y = (2f * t3 - 3f * t2 + 1f) * c0.y
                    + (t3 - 2f * t2 + t)       * h * tangent[i]
                    + (-2f * t3 + 3f * t2)     * c1.y
                    + (t3 - t2)                * h * tangent[i + 1];

                Vector3 f = Vector3.Lerp(f0, f1, t);
                if (f.sqrMagnitude < 1e-8f) f = f0;

                smoothCentres.Add(c);
                smoothForwards.Add(f.normalized);
            }
        }

        smoothCentres.Add(centres[n - 1]);
        smoothForwards.Add(forwards[n - 1]);

        EaseWaterHeights(smoothCentres, WaterSmoothRadius);
    }

    /// <summary>How far either way a ring's height is averaged with its neighbours'.</summary>
    public const float WaterSmoothRadius = 1f;

    /// <summary>
    /// Averages each ring's height with its neighbours' within <paramref name="radius"/>,
    /// nearer ones counting more, so a sharp change in slope is spread over a couple of metres
    /// rather than taken in one ring. The ends are held: the average fades out over the last
    /// radius at each end, so the first and last rings keep their height exactly and the water
    /// still meets the pool or river there. On the rivers as built it moves the surface a few
    /// centimetres at most.
    /// </summary>
    private static void EaseWaterHeights(List<Vector3> centres, float radius)
    {
        int n = centres.Count;
        if (n < 3 || radius <= 0f) return;

        var along = new float[n];
        for (int i = 1; i < n; i++)
        {
            Vector3 d = centres[i] - centres[i - 1];
            d.y = 0f;
            along[i] = along[i - 1] + d.magnitude;
        }

        float length = along[n - 1];
        var   eased  = new float[n];

        for (int i = 0; i < n; i++)
        {
            float sum = 0f, weight = 0f;
            for (int j = i; j >= 0 && along[i] - along[j] < radius; j--)
            {
                float w = 1f - (along[i] - along[j]) / radius;
                sum += w * centres[j].y; weight += w;
            }
            for (int j = i + 1; j < n && along[j] - along[i] < radius; j++)
            {
                float w = 1f - (along[j] - along[i]) / radius;
                sum += w * centres[j].y; weight += w;
            }

            float e = Mathf.Clamp01(Mathf.Min(along[i], length - along[i]) / radius);
            e = e * e * (3f - 2f * e);
            eased[i] = Mathf.Lerp(centres[i].y, sum / weight, e);
        }

        for (int i = 0; i < n; i++)
        {
            Vector3 c = centres[i];
            c.y = eased[i];
            centres[i] = c;
        }
    }

    /// <summary>
    /// The river a branch leaves, as its water sees it: a straight line across the junction.
    ///
    /// A branch's water runs back across the mouth and stops on the edge of that river's water,
    /// cut along it (<see cref="ribbon"/>), so the two butt and nothing lies over anything.
    ///
    /// The river is taken as straight across the junction: its tangent there — unless
    /// <see cref="edge"/> hands over the edge that river's water was really built to.
    /// </summary>
    public struct RiverJoin
    {
        /// <summary>That river's water edge on this branch's side, as it was really built, in the
        /// water's own space — a stretch of it either side of the junction. When set the water is
        /// cut on it rather than on the straight line, and the end between the two cuts
        /// end is laid along it (see BuildJoinEnd). Null falls back to the straight line.</summary>
        public Vector3[] edge;

        /// <summary>A point on that river's centreline, in the water's own space.</summary>
        public Vector3 point;

        /// <summary>Flat unit direction across that river, facing out toward the branch.</summary>
        public Vector3 across;

        /// <summary>Half the width of that river's water.</summary>
        public float shore;

        /// <summary>Half the width that river's water is BUILT to — the edge of its ribbon, which
        /// is the line this water is cut on and stops at. 0 leaves it uncut.</summary>
        public float ribbon;

        private float Out(Vector3 corner)
        {
            Vector3 d = corner - point;
            d.y = 0f;
            return Vector3.Dot(d, across);
        }

        /// <summary>Metres a corner lies out past the edge of that river's water, toward the
        /// branch; negative over that river's water.</summary>
        public float PastEdge(Vector3 corner) => Out(corner) - ribbon;
    }

    /// <summary>
    /// The frame one corner of a river's water is drawn in: which way is along it, which way is
    /// across it, and how much of it is really there.
    ///
    /// A river's lines lie along its banks, so along is metres down the channel and across is
    /// metres off the centreline. Because both are measured on the sweep itself rather than in
    /// the world, they follow the river round its bends — which is what carries the lines round
    /// a branch as it curves away from the river it left.
    ///
    /// The third channel is always 1: no water laps over another's any more.
    /// </summary>
    private static Vector4 RunFlowData(float across, float along)
        => new Vector4(along, across, 1f, RiverKind);

    /// <summary>
    /// What one corner of the water surface knows about the edges it lies between: how far it
    /// is from the waterline on either side, and how far along the channel it sits.
    ///
    /// Both distances are straight lines in <paramref name="across"/>, which is what lets two
    /// vertices a whole channel apart carry them — a distance to the NEARER edge would be a
    /// fold down the middle, and a ribbon two vertices wide has nowhere to put the fold. The
    /// surface takes the smaller of the two and gets the fold for nothing.
    ///
    /// Negative on the far side of a waterline, out where the wall has the water buried. That
    /// water is never seen, so nothing is spent hiding it.
    ///
    /// <c>.w</c> is always 0: it was the length of a lap, and nothing laps now.
    /// </summary>
    /// <paramref name="shoreL"/> and <paramref name="shoreR"/> are how far out each waterline is
    /// — the same unless Bank Noise has moved the two banks apart.
    private static Vector4 RunEdgeData(float shoreL, float shoreR, float across, float along)
        => new Vector4(shoreL + across, shoreR - across, along, 0f);

    // ══════════════════════════════════════════════════════════════
    // BANKS
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Half the width of the water: where the channel wall comes up through the surface.
    ///
    /// The channel is a half-ellipse, so the water is always narrower than the inner width —
    /// how much narrower depends on how deep it is held. Water lying deeper than the channel
    /// is cut has no width at all, and water level with the rim spans the whole channel.
    /// </summary>
    public static float WaterHalfWidth(RiverProfile profile, float waterLevel)
    {
        if (profile == null) return 0f;

        // Measured from the rim top as it stands (Rim Height) — the water itself stays put.
        float channel   = ChannelBelowRim(profile);
        waterLevel     += profile.RimLift;

        float halfInner = profile.innerWidth * 0.5f;
        if (waterLevel <= 0f)      return halfInner;
        if (waterLevel >= channel) return 0f;

        // A rounded bank falls before the channel starts, so water held above the foot of its
        // corner meets the bank out on the rim, wider than the channel.
        var c = CornersOf(profile);
        if (c.Any)
        {
            if (waterLevel < c.innerY)
            {
                float s = 1f - waterLevel / c.innerY;   // CornerFall solved for d
                return halfInner + c.innerX * (1f - Mathf.Sqrt(Mathf.Max(0f, 1f - s * s)));
            }

            float below = channel - c.innerY;
            if (below <= 0.0001f) return 0f;
            float q = (waterLevel - c.innerY) / below;
            return halfInner * Mathf.Sqrt(Mathf.Max(0f, 1f - q * q));
        }

        float k = waterLevel / channel;
        return halfInner * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
    }

    /// <summary>
    /// Half the width the water ribbon is BUILT to, which is wider than the water is seen to be:
    /// its edges are buried in the bank. That is the channel edge for a flat rim. Water meeting a
    /// rounded bank out on the rim is carried halfway on from there to where the rim comes level,
    /// which is still under the bank.
    /// </summary>
    public static float WaterRibbonHalfWidth(RiverProfile profile, float waterLevel)
    {
        float halfInner = profile.innerWidth * 0.5f;
        var   c         = CornersOf(profile);
        if (!c.Any) return halfInner;

        float shore = WaterHalfWidth(profile, waterLevel);
        if (shore <= halfInner) return halfInner;
        return (shore + halfInner + c.innerX) * 0.5f;
    }

    /// <summary>
    /// The run's banks, as the boat meets them: a wall standing on each waterline, open
    /// wherever a branch arrives so the boat can turn into it.
    ///
    /// This is collision only — nothing draws it. It is a plain wall rather than a strip of
    /// the channel's own curve because a curved wall, under a boat held at a fixed height, is
    /// something to be climbed, and a straight one is something to be stopped by. It reaches
    /// from the deepest the channel is cut up to the rim top, so the boat can neither slip
    /// under it nor ride over it, and every face is turned to look at the water — one side
    /// only, because a wall laid down both ways round pushes a boat that touches it out and
    /// back in at once, and shakes it to pieces between them.
    ///
    /// Built along the same centres, from the same grid and the same mouths as
    /// <see cref="BuildRun"/>, so its openings stand exactly where the run's do — and closed
    /// off at whichever ends that run is capped at, so a river that stops somewhere is one the
    /// boat is stopped at too.
    /// </summary>
    public static Mesh BuildRunBanks(
        RiverProfile profile, float waterLevel,
        IList<Vector3> centres, IList<Vector3> forwards,
        IList<RiverNotch> notches, float edge,
        bool capStart = true, bool capEnd = true, IList<RimNode> rims = null)
    {
        var b = new MeshBuild();
        if (profile == null || centres == null || forwards == null || centres.Count < 2)
            return b.ToMesh("RiverBanks");

        float half = WaterHalfWidth(profile, waterLevel);
        if (half <= 0.0001f) return b.ToMesh("RiverBanks");

        edge = Mathf.Max(edge, 0.005f);

        var grid = new RunGrid(profile, centres, forwards, edge);
        if (grid.Rings < 2) return b.ToMesh("RiverBanks");

        var mouths = ResolveRunMouths(profile, notches, grid, edge);

        // Resolved exactly as the rim nodes' own piece resolves them, so one that was left out
        // has no bank round it either. Quiet, because the piece has already said why.
        var rimShapes = ResolveRimShapes(profile, rims, grid, true);

        // The rim top — raised with Rim Height, so a raised rim is not stone the boat can drive
        // into above its bank. A lowered rim keeps the bank at the old top: taller never hurts.
        float topY = Mathf.Max(0f, profile.RimLift);
        float botY = -profile.riverDepth;     // the deepest the channel is cut

        for (int side = 0; side < 2; side++)
        {
            float x   = side == 0 ? half : -half;
            int   col = NearestColumn(grid, x);

            // Where along this bank each mouth opens it, as ring index plus the fraction of the
            // way on to the next. A mouth that can carry its branch's banks in to this one opens
            // exactly between where they meet it; one that cannot falls back to the whole rings
            // the run gave up, as before.
            var gaps = new List<Vector2>();
            foreach (var mouth in mouths)
            {
                if ((mouth.step > 0) != (side == 0)) continue;

                if (BranchBanks(b, grid, mouth, x, waterLevel, botY, topY, out Vector2 gap))
                {
                    gaps.Add(gap);
                }
                else
                {
                    RunMouthRings(mouth, grid, col, col, out int ringLo, out int ringHi);
                    gaps.Add(new Vector2(ringLo, ringHi));
                }
            }

            foreach (var shape in rimShapes)
                if ((shape.side > 0) == (side == 0))
                    RimBank(b, grid, shape, x, botY, topY, waterLevel, edge, gaps);

            for (int j = 0; j < grid.Rings - 1; j++)
            {
                Vector3 a = grid.Line(j,     x);
                Vector3 c = grid.Line(j + 1, x);

                // Looking back across the channel at the water it holds in.
                Vector3 inward = grid.right[j] * (side == 0 ? -1f : 1f);

                foreach (var piece in OutsideGaps(j, j + 1, gaps))
                    Wall(b, Vector3.Lerp(a, c, piece.x - j), Vector3.Lerp(a, c, piece.y - j),
                         botY, topY, inward);
            }
        }

        // The ends. A run left open at one end carries on into a pool or out of the river it
        // branches from, and a wall there would be a wall across open water.
        if (capStart) Cap(b, grid, 0,              1, half, botY, topY);
        if (capEnd)   Cap(b, grid, grid.Rings - 1, grid.Rings - 2, half, botY, topY);

        return b.ToMesh("RiverBanks");
    }

    /// <summary>
    /// The banks across a branch's mouth: the branch's own two waterlines, carried dead straight
    /// from where its run stops in to where each meets this run's waterline. Without them the
    /// joining piece is open water at both sides, and the boat drives straight out of it.
    ///
    /// Hands back the stretch of this run's bank between those two meeting points — the opening
    /// the branch really needs, rather than the whole outer width of it.
    /// </summary>
    private static bool BranchBanks(
        MeshBuild b, RunGrid grid, RunMouth mouth, float x, float waterLevel,
        float botY, float topY, out Vector2 gap)
    {
        gap = default;

        float half = WaterHalfWidth(mouth.branch, waterLevel);
        if (half <= 0.0001f) return false;

        // Far enough in to reach the centreline from the widest the branch can lean.
        float reach = mouth.collar + mouth.halfOuter / Mathf.Sin(MinFromAxis);

        if (!BankMeets(grid, x, mouth.centre + mouth.dir * mouth.collar + mouth.right * half,
                       -mouth.dir, reach, out float s0, out Vector3 h0)) return false;
        if (!BankMeets(grid, x, mouth.centre + mouth.dir * mouth.collar - mouth.right * half,
                       -mouth.dir, reach, out float sM, out Vector3 hM)) return false;

        // As deep as whichever of the two channels is cut deeper, so neither can be slipped under.
        float bot = Mathf.Min(botY, -mouth.branch.riverDepth);

        // And as high as whichever rim stands higher.
        float top = Mathf.Max(topY, mouth.branch.RimLift);

        Wall(b, mouth.centre + mouth.dir * mouth.collar + mouth.right * half, h0,
             bot, top, -mouth.right);
        Wall(b, mouth.centre + mouth.dir * mouth.collar - mouth.right * half, hM,
             bot, top,  mouth.right);

        gap = new Vector2(Mathf.Min(s0, sM), Mathf.Max(s0, sM));
        return true;
    }

    /// <summary>
    /// Where a line walked in from <paramref name="from"/> first meets one of the run's waterlines
    /// — as ring index plus fraction along the run, and as the point itself.
    /// </summary>
    private static bool BankMeets(
        RunGrid grid, float x, Vector3 from, Vector3 dir, float reach,
        out float s, out Vector3 hit)
    {
        s   = 0f;
        hit = from;

        float best = float.MaxValue;
        for (int j = 0; j < grid.Rings - 1; j++)
        {
            Vector3 a = grid.Line(j,     x);
            Vector3 c = grid.Line(j + 1, x);

            // Flat: ray from + dir*t against segment a + (c-a)*u.
            float ex = c.x - a.x, ez = c.z - a.z;
            float den = dir.x * ez - dir.z * ex;
            if (Mathf.Abs(den) < 1e-8f) continue;

            float px = a.x - from.x, pz = a.z - from.z;
            float t  = (px * ez - pz * ex) / den;
            float u  = (px * dir.z - pz * dir.x) / den;

            if (t < 0f || t > reach || u < 0f || u > 1f || t >= best) continue;

            best = t;
            s    = j + u;
            hit  = Vector3.Lerp(a, c, u);
        }
        return best < float.MaxValue;
    }

    /// <summary>The parts of the stretch <paramref name="lo"/>–<paramref name="hi"/> that no gap
    /// covers.</summary>
    private static List<Vector2> OutsideGaps(float lo, float hi, List<Vector2> gaps)
    {
        var pieces = new List<Vector2> { new Vector2(lo, hi) };
        if (gaps == null) return pieces;

        foreach (var g in gaps)
        {
            var next = new List<Vector2>(pieces.Count + 1);
            foreach (var p in pieces)
            {
                if (g.y <= p.x || g.x >= p.y) { next.Add(p); continue; }
                if (g.x > p.x + 1e-5f) next.Add(new Vector2(p.x, g.x));
                if (g.y < p.y - 1e-5f) next.Add(new Vector2(g.y, p.y));
            }
            pieces = next;
        }
        return pieces;
    }

    /// <summary>
    /// The pool's banks: a wall standing wherever the pool's own stone comes up through the
    /// water — round the bowl, in along each mouth to where its river's banks take over, and
    /// round the island when one stands above the water.
    ///
    /// Read off the faces the pool is actually built from rather than worked out beside them.
    /// A wall laid by reckoning — a circle at the waterline radius, and each river's banks
    /// carried dead straight in to meet it — cut across every mouth corner the stone rounds or
    /// steps, and stood out in the water at one corner while it buried itself in the stone at
    /// the other. Traced off the stone, it is wherever the shore is seen to be.
    ///
    /// Only the faces the water lies against are read: the outer wall, the underside and the
    /// Outer Flare skirt all pass down through the water's height too, but out under the
    /// ground where no boat goes. Each piece of wall looks the way its face leans, which is
    /// down the slope into the water.
    /// </summary>
    public static Mesh BuildPoolBanks(
        RiverProfile profile, float waterLevel,
        float poolRadius, float islandRadius, float floorDepth,
        IList<PoolMouth> mouths, float edge)
    {
        var b = new MeshBuild();
        if (profile == null) return b.ToMesh("RiverPoolBanks");

        if (floorDepth <= 0f) floorDepth = profile.riverDepth;

        var stone = PoolStone(profile, poolRadius, islandRadius, floorDepth, mouths, edge);

        // As deep as the deepest channel meeting it, so a mouth cut deeper than the bowl
        // cannot be slipped under where its river comes in.
        // As high as the highest rim there, raised by Rim Height (a lowered one keeps the old top).
        float topY = Mathf.Max(0f, profile.RimLift);
        float botY = -floorDepth;
        if (mouths != null)
            foreach (var m in mouths)
                if (m.profile != null)
                {
                    botY = Mathf.Min(botY, -m.profile.riverDepth);
                    topY = Mathf.Max(topY, m.profile.RimLift);
                }

        // The water is found from the middle of the pool. Where an island stands there instead,
        // it is found in the channel beside it, the nearest water to the middle there is.
        var shore = stone.Shoreline(-waterLevel, Vector3.zero);
        foreach (var piece in shore)
            Wall(b, piece.a, piece.c, botY, topY, piece.water);

        if (mouths != null)
            foreach (var m in mouths)
                RiverBankStep(b, shore, m, waterLevel, botY, topY);

        return b.ToMesh("RiverPoolBanks");
    }

    /// <summary>
    /// Closes the step where a river's banks end against the pool's shore. The river's banks
    /// stand at the width its channel's curve meets the water; the stone is built of flat
    /// facets across that curve, which meet the water a little way off it. So on the line the
    /// river stops at, its bank ends a short step from where the pool's shore begins, and a
    /// boat finds the crack between them unless a wall closes it.
    /// </summary>
    private static void RiverBankStep(
        MeshBuild b, List<MeshBuild.ShorePiece> shore, PoolMouth m, float waterLevel,
        float botY, float topY)
    {
        if (m.profile == null) return;

        float half = WaterHalfWidth(m.profile, waterLevel);
        if (half <= 0.0001f) return;

        Vector3 dir = new Vector3(m.direction.x, 0f, m.direction.z);
        if (dir.sqrMagnitude < 1e-8f) return;
        dir.Normalize();

        Vector3 centre = new Vector3(m.centre.x, 0f, m.centre.z);
        Vector3 right  = Vector3.Cross(Vector3.up, dir);

        // The shore's loose ends — a point only one piece of shore reaches. Where the pool's
        // shore runs out into a river, it stops on the line that river ends at.
        var reach = new Dictionary<Vector3, int>();
        foreach (var piece in shore)
        {
            reach[piece.a] = reach.TryGetValue(piece.a, out int na) ? na + 1 : 1;
            reach[piece.c] = reach.TryGetValue(piece.c, out int nc) ? nc + 1 : 1;
        }

        // No further than half the channel: anything beyond is some other river's shore.
        float within = m.profile.innerWidth * 0.5f;

        for (int side = -1; side <= 1; side += 2)
        {
            Vector3 bank = centre + right * (half * side);

            Vector3 end  = bank;
            float   best = within * within;
            foreach (var kv in reach)
            {
                if (kv.Value != 1) continue;
                float sq = (kv.Key - bank).sqrMagnitude;
                if (sq < best) { best = sq; end = kv.Key; }
            }

            if ((end - bank).sqrMagnitude < 1e-8f) continue;

            // The water stands on whichever side reaches out across the step: back up the river
            // when its banks are the wider of the two, out into the pool when the shore is.
            float across = Vector3.Dot(end - centre, right * side);
            Wall(b, bank, end, botY, topY, across < half ? dir : -dir);
        }
    }

    /// <summary>A wall right across the channel at one end of a run, facing back down it.</summary>
    private static void Cap(MeshBuild b, RunGrid grid, int ring, int towards, float half,
                            float botY, float topY)
    {
        Vector3 left  = grid.Line(ring, -half);
        Vector3 right = grid.Line(ring,  half);

        Vector3 inward = grid.centre[Mathf.Clamp(towards, 0, grid.Rings - 1)] - grid.centre[ring];
        inward.y = 0f;

        Wall(b, left, right, botY, topY, inward);
    }

    /// <summary>
    /// One panel of a bank: the segment a-c stood up between two heights, wound so that it
    /// looks the way <paramref name="inward"/> points — at the water it is there to hold.
    /// </summary>
    private static void Wall(MeshBuild b, Vector3 a, Vector3 c, float botY, float topY,
                             Vector3 inward)
    {
        Vector3 a0 = new Vector3(a.x, a.y + botY, a.z);
        Vector3 a1 = new Vector3(a.x, a.y + topY, a.z);
        Vector3 c0 = new Vector3(c.x, c.y + botY, c.z);
        Vector3 c1 = new Vector3(c.x, c.y + topY, c.z);

        // Which way this winding ends up looking, measured rather than worked out, so it is
        // right whichever way round the run was swept.
        Vector3 facing = Vector3.Cross(a1 - a0, c1 - a1);

        if (Vector3.Dot(facing, inward) >= 0f) b.Quad(a0, a1, c1, c0);
        else                                   b.Quad(c0, c1, a1, a0);
    }

    /// <summary>The column line of the run's section lying nearest a given place across it —
    /// how a bank asks the mouths whether it is open where it stands.</summary>
    private static int NearestColumn(RunGrid grid, float x)
    {
        int   best     = 0;
        float bestDist = float.MaxValue;

        for (int c = 0; c <= grid.Columns; c++)
        {
            float d = Mathf.Abs(grid.xs[c] - x);
            if (d < bestDist) { bestDist = d; best = c; }
        }
        return best;
    }


    // ══════════════════════════════════════════════════════════════
    // WHERE A BRANCH MEETS A RUN
    // ══════════════════════════════════════════════════════════════

    // A branch meeting the river almost head-on has no mouth to speak of — the two
    // channels never separate — so the heading is held off the axis.
    private const float MinFromAxis = 20f * Mathf.Deg2Rad;

    /// <summary>
    /// How far out along its own heading a branch's run has to stop for the whole of its last
    /// ring to stand clear of the river it leaves — half its own outer width sheared across,
    /// not just its centreline. Stopping on the centreline alone is what left one rim corner
    /// hanging past the river with nothing under it and buried the other one in the rim.
    ///
    /// One edge further out again, so the last ring clears the wall rather than sitting on it
    /// and the patch has a collar to carry across.
    /// </summary>
    public static float RunCollar(RiverProfile main, RiverProfile branch, float branchAngleRad,
                                  float edge)
    {
        if (branch == null) branch = main;

        float angle = ClampBranchAngle(branchAngleRad);
        return CollarFor(main, branch, Mathf.Abs(Mathf.Sin(angle)), Mathf.Abs(Mathf.Cos(angle)),
                         edge);
    }

    private static float CollarFor(RiverProfile main, RiverProfile branch,
                                   float sin, float cos, float edge)
    {
        // A flared branch's last ring reaches out past its rim by the flare, and all of that has
        // to clear the river too — at a slant, its flare would otherwise stand up in the river's
        // channel.
        sin = Mathf.Max(sin, Mathf.Sin(MinFromAxis));
        return (main.OuterWidth * 0.5f + (branch.OuterWidth * 0.5f + FlareReach(branch)) * cos) / sin
             + Mathf.Max(edge, 0.005f);
    }

    /// <summary>
    /// How much of the main river the branch mouth takes up, measured along the river.
    /// Used as the half-gap when the spline is split for the boat's routing.
    /// </summary>
    public static float JunctionSpan(RiverProfile main, RiverProfile branch, float branchAngleRad)
    {
        if (branch == null) branch = main;

        float angle = ClampBranchAngle(branchAngleRad);
        float sin   = Mathf.Max(Mathf.Sin(Mathf.Abs(angle)), 0.001f);
        float cos   = Mathf.Abs(Mathf.Cos(angle));

        // The mouth is the branch's whole section sheared across the width of the main river.
        return (main.OuterWidth * 0.5f * cos + branch.OuterWidth * 0.5f) / sin + main.rimWidth;
    }

    private static float ClampBranchAngle(float angleRad)
    {
        float a    = Mathf.Repeat(angleRad + Mathf.PI, Mathf.PI * 2f) - Mathf.PI; // -pi..pi
        float sign = a < 0f ? -1f : 1f;
        float mag  = Mathf.Clamp(Mathf.Abs(a), MinFromAxis, Mathf.PI - MinFromAxis);
        return sign * mag;
    }

    /// <summary>
    /// The run as the mouth code reads it: a ring of cross-sections, the same columns across
    /// every one of them, and how far along the run each ring sits — so a mouth can say where
    /// along the run one of its own lines crosses one of the run's columns.
    /// </summary>
    private class RunGrid
    {
        public readonly RiverProfile profile;
        public readonly Vector3[]    centre;
        public readonly Vector3[]    right;
        public readonly float[]      arc;
        public readonly List<float>  xs;
        public readonly float[]      colY;

        // Half the channel's width at each ring, where a width override changes it along the run;
        // null where the run is its profile's one width the whole way.
        private readonly float[]     halfInner;

        // How far each bank is moved out at each ring by the run's Bank Noise; null for none.
        private readonly Vector2[]   bankShift;
        private readonly BankRamp    bankRamp;

        public int Rings   => centre.Length;
        public int Columns => xs.Count - 1;

        public RunGrid(RiverProfile profile, IList<Vector3> centres, IList<Vector3> forwards,
                       float edge)
        {
            this.profile = profile;

            int n  = Mathf.Min(centres.Count, forwards.Count);
            centre = new Vector3[n];
            right  = new Vector3[n];
            arc    = new float[n];
            xs     = TopColumns(profile, edge);
            colY   = new float[xs.Count];

            for (int c = 0; c < xs.Count; c++)
                colY[c] = -SectionCut(profile, xs[c]);

            var widths = InnerWidthsAlong(profile, centres);
            if (widths != null)
            {
                halfInner = new float[n];
                for (int j = 0; j < n; j++) halfInner[j] = widths[j] * 0.5f;
            }

            bankShift = BankShiftsAlong(profile, centres);
            if (bankShift != null) bankRamp = BankRampOf(profile);

            for (int j = 0; j < n; j++)
            {
                Vector3 fwd = forwards[j];
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 1e-8f) fwd = Vector3.forward;
                fwd.Normalize();

                centre[j] = centres[j];
                right[j]  = Vector3.Cross(Vector3.up, fwd);
                arc[j]    = j == 0 ? 0f
                                   : arc[j - 1] + Vector3.Distance(centres[j - 1], centres[j]);
            }
        }

        /// <summary>A vertex of the run's top surface — the same point the sweep laid down.</summary>
        public Vector3 At(int j, int col)
        {
            col = Mathf.Clamp(col, 0, Columns);
            return Line(j, xs[col]) + Vector3.up * colY[col];
        }

        /// <summary>
        /// The point on ring <paramref name="j"/>'s rim line that stands where
        /// <paramref name="x"/> does across the profile's own section — moved with the channel's
        /// width at that ring (see <see cref="AcrossAt"/>).
        /// </summary>
        public Vector3 Line(int j, float x) => centre[j] + right[j] * Across(j, x);

        /// <summary>How far across ring <paramref name="j"/> the section's point <paramref name="x"/> stands.</summary>
        public float Across(int j, float x)
        {
            float across = halfInner == null ? x : AcrossAt(x, profile.innerWidth * 0.5f, halfInner[j]);
            if (bankShift == null) return across;

            // The bank wobbles on the channel as it stands at this ring, so a narrowed one has
            // less room to.
            float squeeze = halfInner == null ? 1f : halfInner[j] / Mathf.Max(profile.innerWidth * 0.5f, 1e-6f);
            return across + BankAcross(bankRamp, x, bankShift[j], squeeze);
        }

        /// <summary>Half the channel's width at a ring.</summary>
        public float HalfInnerAt(int j) => halfInner == null ? profile.innerWidth * 0.5f : halfInner[j];

        /// <summary>Half the channel's width that far along the run, eased between its rings.</summary>
        public float HalfInnerAtArc(float s)
        {
            if (halfInner == null) return profile.innerWidth * 0.5f;
            int   j    = RingAt(s);
            int   k    = Mathf.Min(j + 1, Rings - 1);
            float span = arc[k] - arc[j];
            float t    = span < 1e-6f ? 0f : Mathf.Clamp01((s - arc[j]) / span);
            return Mathf.Lerp(halfInner[j], halfInner[k], t);
        }

        /// <summary>The most any ring's channel is widened past the profile's own, each side.</summary>
        public float MaxWiden
        {
            get
            {
                float most = 0f;
                if (halfInner != null)
                    foreach (float h in halfInner) most = Mathf.Max(most, h - profile.innerWidth * 0.5f);
                return most;
            }
        }

        /// <summary>
        /// The section as it stands at one spot along the run — the profile at the channel's
        /// width there. For what is built round one spot (a rim node, a bridge) rather than swept.
        /// </summary>
        public RiverProfile ProfileAtArc(float s)
            => halfInner == null ? profile : profile.WithInnerWidth(HalfInnerAtArc(s) * 2f);

        /// <summary>
        /// How far along the run one of its column lines crosses a line running across it —
        /// solved against the rings themselves, so the answer is a place the run really has.
        /// A line that never crosses is taken at whichever end it runs off.
        /// </summary>
        public float Cross(int col, Vector3 origin, Vector3 normal)
        {
            float prev = Offset(0, col, origin, normal);
            if (prev == 0f) return arc[0];

            for (int j = 1; j < Rings; j++)
            {
                float here = Offset(j, col, origin, normal);
                if (here == 0f) return arc[j];
                if ((prev < 0f) != (here < 0f))
                    return Mathf.Lerp(arc[j - 1], arc[j], prev / (prev - here));
                prev = here;
            }
            return prev < 0f ? arc[Rings - 1] : arc[0];
        }

        private float Offset(int j, int col, Vector3 origin, Vector3 normal)
        {
            Vector3 rel = At(j, col) - origin;
            return rel.x * normal.x + rel.z * normal.z;
        }

        /// <summary>The point that far along the run, on one of its column lines.</summary>
        public Vector3 PointAt(float s, int col)
        {
            int   j    = RingAt(s);
            int   k    = Mathf.Min(j + 1, Rings - 1);
            float span = arc[k] - arc[j];
            float t    = span < 1e-6f ? 0f : Mathf.Clamp01((s - arc[j]) / span);
            return Vector3.Lerp(At(j, col), At(k, col), t);
        }

        /// <summary>The last ring at or before that point along the run.</summary>
        public int RingAt(float s)
        {
            int lo = 0, hi = Mathf.Max(0, Rings - 2);
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (arc[mid] <= s) lo = mid; else hi = mid - 1;
            }
            return Mathf.Clamp(lo, 0, Mathf.Max(0, Rings - 2));
        }
    }

    /// <summary>
    /// A branch resolved against the run it opens into: which of the run's columns it crosses,
    /// where along the run each line of its section has to land, and how far out its own run
    /// stops.
    /// </summary>
    private struct RunMouth
    {
        public RiverProfile main;
        public RiverProfile branch;

        /// <summary>Run-local: where the branch leaves the run's centreline, the way it heads
        /// off, and its own cross axis. All flat, the last two unit.</summary>
        public Vector3 centre, dir, right;

        public float halfOuter;   // half the branch's outer width
        public int   columns;     // one fewer than the lines of the branch's section

        /// <summary>The run's columns the mouth runs between: the rim edge it opens through,
        /// the channel edge where its sides stop running straight, and the centreline it ends
        /// on. <see cref="step"/> is +1 or -1 — which way it reads across the section.</summary>
        public int edgeCol, channelCol, centreCol, step;

        /// <summary>How far out along <see cref="dir"/> the branch's own run stops.</summary>
        public float collar;

        /// <summary>Where along the run each line of the branch's section lands once it
        /// reaches the centreline — one per column, on rings the run really has.</summary>
        public float[] fan;
    }

    /// <summary>
    /// Works out, for each branch, how far across the run its mouth reaches and where every
    /// line of its section has to come down.
    ///
    /// The mouth ends on the run's centreline, and its lines land there on the run's own
    /// vertices — one ring per line of the branch's section. That is the one place the two
    /// have to agree exactly, and the run is sampled to hold those rings for it.
    /// </summary>
    private static List<RunMouth> ResolveRunMouths(
        RiverProfile profile, IList<RiverNotch> notches, RunGrid grid, float edge)
    {
        var mouths = new List<RunMouth>();
        if (notches == null) return mouths;

        int m = grid.Columns;

        foreach (var n in notches)
        {
            var branch = n.profile;
            if (branch == null) continue;

            Vector3 dir = n.direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) continue;
            dir.Normalize();

            var us   = TopColumns(branch, edge);
            int cols = us.Count - 1;

            // A run with fewer rings than the mouth has lines has nowhere to put it. Leave it
            // whole rather than take a slice out that nothing fills.
            if (cols < 2 || grid.Rings - 1 < cols) continue;

            // Which rim the branch leaves through. The run's columns read from +x to -x, so a
            // mouth on the +x side reads from column 0 inwards, and one on the -x side from
            // the far end inwards.
            int     nearRing  = grid.RingAt(NearestArc(grid, n.centre));
            Vector3 rightHere = grid.right[nearRing];
            float   side      = dir.x * rightHere.x + dir.z * rightHere.z;
            float   sin       = Mathf.Abs(side);
            if (sin < 1e-6f) continue;

            var mouth = new RunMouth
            {
                main      = profile,
                branch    = branch,
                centre    = n.centre,
                dir       = dir,
                right     = Vector3.Cross(Vector3.up, dir),
                halfOuter = branch.OuterWidth * 0.5f,
                columns   = cols,
                centreCol = m / 2,
                edgeCol   = side > 0f ? 0 : m,
                step      = side > 0f ? 1 : -1,
                collar    = n.collar > 0.0001f
                          ? n.collar
                          : CollarFor(profile, branch, sin,
                                      Mathf.Sqrt(Mathf.Max(0f, 1f - sin * sin)), edge),
            };

            mouth.channelCol = ChannelColumn(grid, mouth);

            // Where each line of the branch's section crosses the centreline, then pulled onto
            // the run's own rings — the patch's innermost row is those vertices, so the two
            // halves of the section meet along the centreline without a seam.
            mouth.fan = new float[cols + 1];
            for (int j = 0; j <= cols; j++)
                mouth.fan[j] = grid.Cross(mouth.centreCol, mouth.centre + mouth.right * us[j],
                                          mouth.right);

            bool forward = mouth.fan[cols] >= mouth.fan[0];
            int  lo      = Mathf.Clamp(
                grid.RingAt(Mathf.Min(mouth.fan[0], mouth.fan[cols])),
                0, grid.Rings - 1 - cols);

            for (int j = 0; j <= cols; j++)
                mouth.fan[j] = grid.arc[lo + (forward ? j : cols - j)];

            mouths.Add(mouth);
        }
        return mouths;
    }

    // How far along the run a point sits, judged off the nearest ring centre.
    private static float NearestArc(RunGrid grid, Vector3 at)
    {
        int   best = 0;
        float near = float.MaxValue;

        for (int j = 0; j < grid.Rings; j++)
        {
            Vector3 d = grid.centre[j] - at;
            d.y = 0f;

            float sq = d.sqrMagnitude;
            if (sq < near) { near = sq; best = j; }
        }
        return grid.arc[best];
    }

    // The column at the channel edge on a mouth's side — as far in as its sides stay the
    // branch's own straight lines, because past it the rim has ended and there is no corner
    // left to carry.
    private static int ChannelColumn(RunGrid grid, RunMouth mouth)
    {
        float halfInner = grid.profile.innerWidth * 0.5f;

        int col = mouth.edgeCol;
        while (col != mouth.centreCol && Mathf.Abs(grid.xs[col]) > halfInner + 0.0001f)
            col += mouth.step;
        return col;
    }

    // Whether one of the run's columns is inside the stretch of the section a mouth covers —
    // from the rim it opens through in to the centreline, and no further.
    private static bool InMouthColumns(RunMouth mouth, int col)
        => mouth.step > 0 ? col >= mouth.edgeCol && col <= mouth.centreCol
                          : col <= mouth.edgeCol && col >= mouth.centreCol;

    /// <summary>
    /// Where one line of a branch's section runs as it crosses one of the run's columns: the
    /// straight line the branch carries in, eased onto the run's own vertices once it is past
    /// the channel edge and there is no rim corner left to hold.
    /// </summary>
    private static float RunColumnArc(RunMouth mouth, RunGrid grid, int col, float u, float fan)
    {
        float w = RunFanWeight(mouth, col);
        if (w >= 1f) return fan;

        float straight = grid.Cross(col, mouth.centre + mouth.right * u, mouth.right);
        return w <= 0f ? straight : Mathf.Lerp(straight, fan, w);
    }

    // How far across the run a column is: 0 out at the rim, where the mouth is still the
    // branch's own straight slot, to 1 on the centreline, where it is the run's own vertices.
    private static float RunFanWeight(RunMouth mouth, int col)
    {
        int from = mouth.channelCol;
        int to   = mouth.centreCol;
        if (from == to) return 1f;

        float k = (float)(col - from) / (to - from);
        if (k <= 0f) return 0f;
        if (k >= 1f) return 1f;
        return k * k * (3f - 2f * k);   // eased, so the sides leave straight without a corner
    }

    // Where a mouth's two sides cross one of the run's columns, measured along the run.
    private static void RunMouthSides(
        RunMouth mouth, RunGrid grid, int col, out float side0, out float sideM)
    {
        side0 = RunColumnArc(mouth, grid, col,  mouth.halfOuter, mouth.fan[0]);
        sideM = RunColumnArc(mouth, grid, col, -mouth.halfOuter, mouth.fan[mouth.columns]);
    }

    /// <summary>
    /// The whole rings a mouth takes out across a band of the run's columns. Its sides are the
    /// branch's own straight lines out at the rim and the run's own vertices in at the
    /// centreline, so they are not a constant distance along the run and neither column alone
    /// is always the wider of the two: the band is taken across everywhere all four sides
    /// reach, rounded outwards. So the slice the run gives up always holds the patch that
    /// fills it.
    /// </summary>
    private static void RunMouthRings(
        RunMouth mouth, RunGrid grid, int colA, int colB, out int ringLo, out int ringHi)
    {
        RunMouthSides(mouth, grid, colA, out float a0, out float aM);
        RunMouthSides(mouth, grid, colB, out float b0, out float bM);

        float lo = Mathf.Min(Mathf.Min(a0, aM), Mathf.Min(b0, bM));
        float hi = Mathf.Max(Mathf.Max(a0, aM), Mathf.Max(b0, bM));

        ringLo = grid.RingAt(lo);
        ringHi = Mathf.Min(grid.RingAt(hi) + 1, grid.Rings - 1);
    }

    // Closer than this, two points of a cut face are the same point.
    private const float CutWeld = 1e-5f;

    /// <summary>
    /// One corner of a face of the sweep: where it is, which ring and column of the section it
    /// stands on, and whether it is down on the underside rather than up on the top surface.
    /// </summary>
    private struct FaceCorner
    {
        public Vector3 p;
        public int     ring, col;
        public bool    under;
    }

    // Which column of the section a point of the cross-section loop stands on. The loop opens
    // on its two underside corners, -x then +x, and each sits under the outermost column. An
    // outer flare's points come between those corners and the top surface; they stand on no
    // column, and the faces between them are never asked here.
    private static int LoopColumn(int index, int columns, int flareCount)
        => index == 0 ? columns : index == 1 ? 0 : index - 2 - flareCount;

    // Whether the face from loop point i to the next is one of the outer flare's — between the
    // flare's points, or from the last of them onto the rim's outermost column (either side).
    private static bool IsFlareFace(int i, int flareCount, int columns, int loopCount)
    {
        if (flareCount <= 0) return false;
        int topFirst = 2 + flareCount, topLast = topFirst + columns;
        return (i >= 2 && i < topFirst) || (i >= topLast && i < loopCount - 1);
    }

    /// <summary>
    /// Builds one face of the sweep that a mouth runs through, cut along the mouth's two side
    /// lines — the part of the face beyond each side is kept, the part between them is left
    /// for the patch. Returns false when no mouth reaches the face, so it is built whole.
    ///
    /// Within one band of columns a side is a straight line from where it crosses one column
    /// to where it crosses the next, and the patch's own edge is that same line. Each ring
    /// the side crosses gets a vertex on it (<see cref="RingCrossing"/>), and the patch puts
    /// a vertex there too, so the rim reads as rings meeting the side line — no fans, no
    /// slivers, and nothing either piece has that the other lacks.
    /// </summary>
    private static bool CutByMouth(
        MeshBuild b, List<RunMouth> mouths, RunGrid grid, int loopCount, int flareCount, int i, int j,
        Vector3 c0, Vector3 c1, Vector3 c2, Vector3 c3)
    {
        // The underside is never cut into — a mouth only takes the top surface and the outer
        // wall below the rim it opens through.
        if (mouths == null || mouths.Count == 0 || i == 0) return false;

        int m    = grid.Columns;
        int i2   = (i + 1) % loopCount;
        int colA = LoopColumn(i, m, flareCount), colB = LoopColumn(i2, m, flareCount);

        foreach (var mouth in mouths)
        {
            if (!InMouthColumns(mouth, colA) || !InMouthColumns(mouth, colB)) continue;

            RunMouthRings(mouth, grid, colA, colB, out int ringLo, out int ringHi);
            if (j < ringLo || j >= ringHi) continue;

            // The same order the whole quad is wound in.
            var face = new[]
            {
                new FaceCorner { p = c0, ring = j,     col = colA, under = i  < 2 },
                new FaceCorner { p = c1, ring = j,     col = colB, under = i2 < 2 },
                new FaceCorner { p = c2, ring = j + 1, col = colB, under = i2 < 2 },
                new FaceCorner { p = c3, ring = j + 1, col = colA, under = i  < 2 },
            };

            RunMouthSides(mouth, grid, colA, out float a0, out float aM);
            RunMouthSides(mouth, grid, colB, out float b0, out float bM);
            bool zeroIsHigh = a0 + b0 >= aM + bM;

            EmitConvex(b, KeepBeyondSide(grid, face, colA, a0, colB, b0, zeroIsHigh ? 1f : -1f));
            EmitConvex(b, KeepBeyondSide(grid, face, colA, aM, colB, bM, zeroIsHigh ? -1f : 1f));
            return true;
        }
        return false;
    }

    /// <summary>
    /// The part of a face lying beyond one of a mouth's sides — further along the run than the
    /// side when <paramref name="sign"/> is +1, less far when it is -1. The side crosses the
    /// face's column <paramref name="colA"/> at <paramref name="sideA"/> along the run and
    /// <paramref name="colB"/> at <paramref name="sideB"/>, and runs straight between the two.
    /// </summary>
    private static List<Vector3> KeepBeyondSide(
        RunGrid grid, FaceCorner[] face, int colA, float sideA, int colB, float sideB, float sign)
    {
        var kept = new List<Vector3>(6);

        for (int k = 0; k < face.Length; k++)
        {
            FaceCorner here = face[k], next = face[(k + 1) % face.Length];

            float sHere = here.col == colA ? sideA : sideB;
            float sNext = next.col == colA ? sideA : sideB;
            bool  inHere = sign * (grid.arc[here.ring] - sHere) >= 0f;
            bool  inNext = sign * (grid.arc[next.ring] - sNext) >= 0f;

            if (inHere) kept.Add(here.p);
            if (inHere == inNext) continue;

            if (here.col == next.col)
            {
                // Along a column: the side crosses it at exactly the point the patch has there.
                Vector3 p = grid.PointAt(sHere, here.col);
                if (here.under)
                    p += Vector3.up * (-grid.profile.depth - grid.colY[here.col]);
                kept.Add(p);
            }
            else
            {
                // Across a ring: where the side's straight line crosses it.
                int lo = Mathf.Min(colA, colB), hi = Mathf.Max(colA, colB);
                kept.Add(RingCrossing(grid, here.ring, lo, lo == colA ? sideA : sideB,
                                                       hi, hi == colA ? sideA : sideB));
            }
        }

        // A side passing exactly through a corner lands a crossing on top of it.
        for (int k = kept.Count - 1; k >= 0 && kept.Count > 0; k--)
        {
            int prev = (k + kept.Count - 1) % kept.Count;
            if (prev != k && (kept[k] - kept[prev]).sqrMagnitude < CutWeld * CutWeld)
                kept.RemoveAt(k);
        }
        return kept;
    }

    /// <summary>
    /// Where a mouth's side crosses one ring, between two neighbouring columns. The point is
    /// put ON the side's straight line, so it lies exactly on the patch's edge. Always asked
    /// with the lower column first, so the run and the patch get the very same numbers.
    /// </summary>
    private static Vector3 RingCrossing(
        RunGrid grid, int ring, int colLo, float sideLo, int colHi, float sideHi)
    {
        Vector3 p0 = grid.PointAt(sideLo, colLo);
        Vector3 p1 = grid.PointAt(sideHi, colHi);
        Vector3 a  = grid.At(ring, colLo);
        Vector3 c  = grid.At(ring, colHi);

        float dx = p1.x - p0.x, dz = p1.z - p0.z;
        float ex = c.x - a.x,   ez = c.z - a.z;
        float den = dx * ez - dz * ex;

        float t = Mathf.Abs(den) < 1e-12f
                ? 0.5f
                : ((a.x - p0.x) * ez - (a.z - p0.z) * ex) / den;

        return Vector3.Lerp(p0, p1, Mathf.Clamp01(t));
    }

    /// <summary>
    /// Every ring a mouth's side crosses between two neighbouring columns, in order from
    /// <paramref name="colFrom"/> to <paramref name="colTo"/> — the vertices the patch's edge
    /// needs so it matches the cut faces of the run beside it.
    /// </summary>
    private static List<Vector3> SideCrossings(
        RunGrid grid, int colFrom, float sideFrom, int colTo, float sideTo)
    {
        var pts = new List<Vector3>();

        int   lo    = Mathf.Min(colFrom, colTo), hi = Mathf.Max(colFrom, colTo);
        float sLo   = lo == colFrom ? sideFrom : sideTo;
        float sHi   = hi == colFrom ? sideFrom : sideTo;
        float aMin  = Mathf.Min(sideFrom, sideTo), aMax = Mathf.Max(sideFrom, sideTo);

        Vector3 from = grid.PointAt(sideFrom, colFrom);
        Vector3 to   = grid.PointAt(sideTo,   colTo);

        for (int j = 0; j < grid.Rings; j++)
        {
            float s = grid.arc[j];
            if (s <= aMin || s >= aMax) continue;

            Vector3 p = RingCrossing(grid, j, lo, sLo, hi, sHi);
            if ((p - from).sqrMagnitude < CutWeld * CutWeld ||
                (p - to).sqrMagnitude   < CutWeld * CutWeld) continue;
            pts.Add(p);
        }

        if (sideFrom > sideTo) pts.Reverse();
        return pts;
    }

    /// <summary>
    /// Fills a convex outline in the order it is wound. Fanned from whichever corner leaves no
    /// triangle flat — a corner with points in a straight line either side of it would, and a
    /// flat triangle is dropped and leaves its neighbours meeting at a vertex it no longer has.
    /// </summary>
    private static void EmitConvex(MeshBuild b, List<Vector3> poly)
    {
        int n = poly.Count;
        if (n < 3) return;

        for (int apex = 0; apex < n; apex++)
        {
            bool clean = true;
            for (int k = 1; k < n - 1 && clean; k++)
            {
                Vector3 e1 = poly[(apex + k) % n]     - poly[apex];
                Vector3 e2 = poly[(apex + k + 1) % n] - poly[apex];
                float   s  = Vector3.Cross(e1, e2).sqrMagnitude;
                clean = s > 1e-6f * e1.sqrMagnitude * e2.sqrMagnitude;
            }
            if (!clean) continue;

            for (int k = 1; k < n - 1; k++)
                b.Tri(poly[apex], poly[(apex + k) % n], poly[(apex + k + 1) % n]);
            return;
        }

        // No clean corner — fan from the middle instead, which a convex outline always allows.
        Vector3 mid = Vector3.zero;
        foreach (var p in poly) mid += p;
        mid /= n;
        for (int k = 0; k < n; k++) b.Tri(mid, poly[k], poly[(k + 1) % n]);
    }

    /// <summary>
    /// The piece that carries a branch's section across the run it leaves. One grid: its
    /// outermost row is the branch's own last ring, standing a collar clear of the run, and
    /// its innermost row lies along the run's centreline on the run's own vertices.
    ///
    /// Out across the collar and the rim, every line of the section is the branch's own
    /// straight line carried on — so the rim keeps its width and the branch's outer edge runs
    /// on to meet the run's outer edge at a corner. Only past the channel edge, down where
    /// there is no corner left to hold, does the section ease round onto the centreline.
    ///
    /// The run is cut along the patch's two outermost lines (<see cref="CutByMouth"/>), so the
    /// patch's sides are the edge of the run beside it. Wherever a ring of the run meets one
    /// of those sides, the patch carries a vertex there too.
    /// </summary>
    private static void BuildRunMouthPatch(MeshBuild b, RunMouth mouth, RunGrid grid, float edge)
    {
        var us = TopColumns(mouth.branch, edge);
        int m  = us.Count - 1;
        if (m != mouth.columns || m < 2) return;

        float floorY     = -mouth.main.depth;

        // Rows outermost first: the branch's own last ring, then one on every column of the
        // run the mouth crosses, in as far as the centreline. A row's column is -1 for the
        // branch's own ring, which is not on the run at all.
        var rows   = new List<Vector3[]>();
        var rowCol = new List<int>();

        var row0 = new Vector3[m + 1];
        for (int j = 0; j <= m; j++)
        {
            // Dipped by the joint groove, exactly as the branch dips its own first ring.
            float cut = SectionCut(mouth.branch, us[j]);
            row0[j] = mouth.centre + mouth.dir * mouth.collar + mouth.right * us[j]
                    + Vector3.up * -(cut + mouth.branch.jointGroove);
        }
        rows.Add(row0);
        rowCol.Add(-1);

        int steps = Mathf.Abs(mouth.centreCol - mouth.edgeCol);
        for (int k = 0; k <= steps; k++)
        {
            int col = mouth.edgeCol + mouth.step * k;
            var pts = new Vector3[m + 1];

            // The branch's channel gives way exactly as the run's own takes over, so it holds
            // its depth the whole way across the rim and only lifts once there is a channel
            // under it. Stepping it off the row instead makes the water climb a hump crossing
            // the rim. A run with no channel of its own has nothing to hand over to, so there
            // it is stepped off the rows after all.
            // Read with the run's outer corner square: that corner is where the run falls away to
            // its outer wall, and across a mouth there is no wall — the branch carries on through.
            // Left in, a rounded run sank the whole branch, banks and channel, by the corner's
            // full fall right on its outer edge: a trench across the mouth.
            float mainCut = SectionCut(mouth.main, grid.xs[col], outerCorner: false);
            float wall    = SectionCut(mouth.main, grid.xs[col]) - mainCut;
            float v = ChannelBelowRim(mouth.main) > 0.0001f
                    ? Mathf.Clamp01((mainCut + mouth.main.RimLift) / ChannelBelowRim(mouth.main))
                    : (float)(k + 1) / (steps + 1);

            for (int j = 0; j <= m; j++)
            {
                // The run's own floor, with the branch's channel fading out of it. Out at the
                // branch's last ring that is the branch's section untouched; on the centreline
                // the run's own floor untouched; and down both sides the branch's term is
                // already zero — so the patch meets the run exactly, on every edge.
                //
                // Measured down from the run's own point, which already stands at mainCut below
                // the rim, so a side lands on exactly the point the run was cut at. A rounded
                // branch's outer corner stays out on its own last ring: over this run the sides
                // are this run's surface, so they read the branch as square-cornered.
                float cut = SectionCut(mouth.branch, us[j], outerCorner: false);

                // Where the two outer corners overlap, the branch and the run are two blocks
                // side by side and the top is whichever stands higher: the branch's own corner
                // out on the run's edge, easing to the run's as it crosses the rim. The two
                // sides keep the run's point exactly, so the cut faces beside them still meet.
                float rise = j == 0 || j == m
                           ? 0f
                           : wall - Mathf.Min(wall, SectionCut(mouth.branch, us[j]) - cut);

                // The run's point already stands on its rim as it is (Rim Height), so the
                // branch's channel is hung from there, measured from its own rim top.
                cut += mouth.branch.RimLift;

                Vector3 p = grid.PointAt(RunColumnArc(mouth, grid, col, us[j], mouth.fan[j]), col);
                pts[j] = new Vector3(p.x, p.y + rise - (1f - v) * cut, p.z);
            }
            rows.Add(pts);
            rowCol.Add(col);
        }

        if (rows.Count < 2) return;

        Vector3 n0   = Vector3.Cross(rows[0][1] - rows[0][0], rows[1][1] - rows[0][1]);
        bool    flip = n0.y < 0f;

        // Row by row. Out on the run, the two outermost strips carry a vertex wherever a ring of
        // the run crosses their side, because the run was cut along that side at those rings.
        for (int k = 0; k < rows.Count - 1; k++)
        {
            int colOut = rowCol[k], colIn = rowCol[k + 1];
            bool onRun = colOut >= 0;

            float o0 = 0f, oM = 0f, i0 = 0f, iM = 0f;
            if (onRun)
            {
                RunMouthSides(mouth, grid, colOut, out o0, out oM);
                RunMouthSides(mouth, grid, colIn,  out i0, out iM);
            }

            for (int j = 0; j < m; j++)
            {
                Vector3 p = rows[k][j],         q = rows[k][j + 1];
                Vector3 s = rows[k + 1][j + 1], t = rows[k + 1][j];

                if (!onRun || (j != 0 && j != m - 1))
                {
                    if (flip) b.Quad(q, p, t, s);
                    else      b.Quad(p, q, s, t);
                    continue;
                }

                var poly = new List<Vector3> { p, q };
                if (j == m - 1) poly.AddRange(SideCrossings(grid, colOut, oM, colIn, iM));
                poly.Add(s);
                poly.Add(t);
                if (j == 0)     poly.AddRange(SideCrossings(grid, colIn, i0, colOut, o0));

                if (flip) poly.Reverse();
                EmitConvex(b, poly);
            }

            // Only the collar hangs clear of the run, so only the collar has an underside.
            if (k > 0) continue;

            b.NextLabel = "Underside";
            for (int j = 0; j < m; j++)
            {
                Vector3 p = Underside(rows[k][j],         floorY);
                Vector3 q = Underside(rows[k][j + 1],     floorY);
                Vector3 s = Underside(rows[k + 1][j + 1], floorY);
                Vector3 t = Underside(rows[k + 1][j],     floorY);
                if (flip) b.Quad(p, q, s, t);
                else      b.Quad(t, s, q, p);
            }
            b.NextLabel = null;
        }

        // The collar between the branch's open end and the run's rim stands clear of both, so
        // it carries its own sides down — and they are the branch's own sides, dead straight,
        // from the end of its run to where they meet the run's outer corner. A flared branch
        // carries its whole skirt down them instead, stopped on the run's own outer edge.
        if (FlareReach(mouth.branch) > 0f)
        {
            Vector3 host0 = grid.right[grid.RingAt(NearestArc(grid, rows[1][0]))] * mouth.step;
            Vector3 hostM = grid.right[grid.RingAt(NearestArc(grid, rows[1][m]))] * mouth.step;

            b.NextLabel = "Outer Flare";
            BuildCollarSkirt(b, rows[0][0], rows[1][0],  mouth.right, mouth.branch, edge, floorY, host0);
            BuildCollarSkirt(b, rows[0][m], rows[1][m], -mouth.right, mouth.branch, edge, floorY, hostM);
            b.NextLabel = null;
            return;
        }

        b.NextLabel = "Outer Wall";
        MouthWall(b, rows[0][0], rows[1][0], floorY, rows[0][0] - mouth.centre);
        MouthWall(b, rows[0][m], rows[1][m], floorY, rows[0][m] - mouth.centre);
        b.NextLabel = null;
    }

    // ══════════════════════════════════════════════════════════════
    // POOL
    // ══════════════════════════════════════════════════════════════

    /// <summary>A river arriving at a pool: where its run stopped, and the section it carries.</summary>
    public struct PoolMouth
    {
        /// <summary>Pool-local. The centre of the run's last ring.</summary>
        public Vector3 centre;

        /// <summary>Pool-local, unit, pointing back out along the run the way it came.</summary>
        public Vector3 direction;

        /// <summary>The arriving river's own shape — the section the patch carries round.</summary>
        public RiverProfile profile;
    }

    // A mouth resolved against the pool it opens into: where its sides run, how many columns
    // wide it is, and how far in it reaches.
    private struct MouthSpan
    {
        public PoolMouth mouth;

        /// <summary>The two column lines the mouth was cut between, down at the ring it
        /// reaches in to. Out at the rim its sides are the run's own straight lines instead.</summary>
        public float     angleLo;
        public float     angleHi;

        public int       columns;
        public float     innerRadius;

        /// <summary>At and outside this the mouth is the run's own slot, carried in dead
        /// straight — the pool's rim, and the collar standing off it. Inside it the sides ease
        /// round into the pool's own fan, down where the bowl is smooth and there is no crease
        /// left to keep straight.</summary>
        public float     straightRadius;

        /// <summary>The way the run heads back out, and the way its section runs across. Both
        /// flat and unit, in the pool's local space.</summary>
        public Vector3   dir;
        public Vector3   right;

        /// <summary>Half the arriving river's outer width — where its outermost line runs.</summary>
        public float     halfOuter;

        /// <summary>The heading the run arrives on, and one column of the rings it crosses.</summary>
        public float     midAngle;
        public float     step;

        /// <summary>Which side of the mouth column zero of the arriving section runs down.</summary>
        public bool      startAtLo;

        public float FanStart => startAtLo ? angleLo : angleHi;
        public float FanEnd   => startAtLo ? angleHi : angleLo;
    }

    /// <summary>
    /// How many columns each of a pool's rings carries.
    ///
    /// One column is exactly as wide as one column of the arriving river's section, measured
    /// out at the rim edge. That is the whole reason a mouth comes out the width of the river
    /// that made it: it is cut as many columns wide as that river's section has, so the two
    /// only agree if a column and a section step are the same size.
    ///
    /// The count is held all the way down to <see cref="holdRadius"/> — the furthest a mouth
    /// reaches in — so a mouth's sides stay on a column line at every ring they cross. Below
    /// that it halves, keeping every ring's columns a subset of the ring outside it, which is
    /// what stops the middle of a bowl turning into slivers.
    /// </summary>
    private struct ColumnLadder
    {
        public int   baseColumns;
        public float holdRadius;
        public float columnWidth;

        public int At(float radius)
        {
            if (radius >= holdRadius - 0.0001f) return baseColumns;

            int n = baseColumns;
            while (n >= 16 && (n & 1) == 0 && TwoPi * radius / (n / 2) <= columnWidth) n /= 2;

            // Halving an even count can land on an odd one — 386 goes to 193 — and an odd ring
            // stops the halving dead at the very first step, so a ring that should have come
            // right down keeps nearly every column it started with. It also cannot be filled
            // with a grid, which needs the same number of steps down each pair of opposite
            // sides. Stepping back to the even count above costs one halving and fixes both.
            if ((n & 1) != 0) n *= 2;

            return n;
        }
    }

    /// <summary>
    /// A pool is the run's own cross-section bent into a circle — the same rim, the same
    /// half-ellipse channel floor, revolved about the centre. One number separates the shapes:
    /// an <paramref name="islandRadius"/> of 0 gives an open bowl, anything larger leaves a
    /// plinth in the middle flush with the rim, and a pool that several rivers cut into is a
    /// roundabout.
    ///
    /// A river arriving does not have its shape stamped onto the pool's surface. It takes a
    /// slice of the pool out — whole cells, between two of the pool's own column lines — and
    /// <see cref="BuildMouthPatch"/> fills that slice with a grid carrying the river's section
    /// round into the bowl. So a mouth's edges are edges of the mesh, rather than a shape
    /// approximated by wherever the vertices happened to fall.
    ///
    /// <paramref name="floorDepth"/> is how far the floor drops at its deepest — the middle of a
    /// bowl, or the centre of the ring channel. Passing 0 takes the river's own channel depth.
    /// <paramref name="edge"/> is the target length of an edge anywhere in the mesh; every count
    /// here comes off it, so a pool carries the same density of detail as the rivers meeting it.
    ///
    /// Built in the pool's local space with the rim top at y = 0, hanging below it by
    /// <see cref="RiverProfile.depth"/> — the same convention a run uses, so the two mate.
    /// </summary>
    public static Mesh BuildPool(
        RiverProfile profile, float poolRadius, float islandRadius, float floorDepth,
        IList<PoolMouth> mouths, float edge)
        => PoolStone(profile, poolRadius, islandRadius, floorDepth, mouths, edge).ToMesh("RiverPool");

    /// <summary>
    /// Every face of the pool, laid down but not yet made into a mesh — what
    /// <see cref="BuildPool"/> draws, and what <see cref="BuildPoolBanks"/> reads the shore off.
    /// </summary>
    private static MeshBuild PoolStone(
        RiverProfile profile, float poolRadius, float islandRadius, float floorDepth,
        IList<PoolMouth> mouths, float edge)
    {
        var b = new MeshBuild { NextDesignation = StoneDesignation.RiverRuns };
        if (profile == null) return b;

        poolRadius   = Mathf.Max(poolRadius, 0.01f);
        islandRadius = Mathf.Clamp(islandRadius, 0f, poolRadius - 0.01f);
        if (floorDepth <= 0f) floorDepth = profile.riverDepth;
        edge = Mathf.Max(edge, 0.005f);

        float outer = poolRadius + profile.rimWidth;
        var   pc    = PoolCornersOf(profile, poolRadius, islandRadius, floorDepth);

        // Bank Noise moves the bank round the circle — see RiverMeshBuilder.BankNoise.cs.
        var warp = PoolBankWarpOf(profile, poolRadius, islandRadius, floorDepth, mouths);
        if (warp != null) b.Warp = warp.Apply;

        var spans  = ResolveMouths(mouths, poolRadius, islandRadius, outer, edge);
        var ladder = BuildLadder(spans, outer, edge);

        // Where the rings stop and the grid takes over. Inside this there is nothing but smooth
        // bowl: no mouth reaches in this far, no crease runs round here, and the rings serve no
        // purpose but to meet each other at the very middle. A plinth stops them at its own edge
        // instead, because the flat top of a plinth is a crease and a ring is what holds it — and
        // a rounded plinth where its corner starts, so the rings carry the corner round.
        float gridRadius = islandRadius > 0f
                         ? islandRadius - pc.islandX
                         : Mathf.Min(ladder.holdRadius, poolRadius);

        var radii  = BuildPoolRadii(profile, poolRadius, islandRadius, spans, edge, gridRadius, pc);
        if (radii.Count < 2) return b;

        // Now the rings are known, each mouth is pulled onto one of them and squared up to its
        // columns — so its inner row of vertices IS that ring's, and its sides ARE column lines.
        for (int i = 0; i < spans.Count; i++) spans[i] = SnapMouth(spans[i], radii, ladder);

        // A river far too wide for the pool it meets would take most of the circle out and
        // leave nothing to arrive at. Leave that pool whole rather than hollow it out.
        spans.RemoveAll(s => WidestMouth(s, outer) > TwoPi * 0.75f);

        var ring = new Vector3[radii.Count][];
        for (int i = 0; i < radii.Count; i++)
        {
            int   n = ladder.At(radii[i]);
            float y = -PoolFloor(radii[i], islandRadius, poolRadius, floorDepth, pc);

            ring[i] = new Vector3[n];
            for (int j = 0; j < n; j++)
                ring[i][j] = PoolDirection(TwoPi * j / n) * radii[i] + Vector3.up * y;
        }

        // Top surface — island, channel and rim in one sheet, with the cells a mouth takes
        // left out of it entirely.
        for (int i = 0; i < radii.Count - 1; i++)
        {
            float mid = (radii[i] + radii[i + 1]) * 0.5f;
            b.NextLabel = mid < islandRadius ? "Island" : mid < poolRadius ? "Pool" : "Rim";
                StitchRings(b, ring[i], ring[i + 1], radii[i], radii[i + 1], spans);
        }

        // The middle, filled with a grid off the innermost ring. It used to be closed by fanning
        // that ring across itself, which kept the faces off the very centre but still ran every
        // one of them back to a single corner of it — hundreds of slivers meeting at a point
        // sitting off to one side of the calmest part of the pool. The grid has no such corner:
        // its cells are square-ish right across the middle, and the ring it is filled to is left
        // exactly where it was, so the rings outside still meet it vertex for vertex.
        b.NextLabel = islandRadius > 0f ? "Island" : "Pool";
        PoolMiddle(b, ring[0], radii[0], spans, islandRadius, poolRadius, floorDepth, pc);

        // Outer wall, and the underside it stands on. The wall breaks across a mouth — the
        // patch carries its own sides down through that gap. With its outer walls off, a pool
        // is its top surface over the underside, and the landscape comes up to meet its rim.
        int   last   = radii.Count - 1;
        int   na     = ring[last].Length;
        float floorY = -profile.depth;
        float below  = radii[Mathf.Max(0, last - 1)];

        Vector3 hub = new Vector3(0f, floorY, 0f);

        // A flared pool's skirt runs out past the rim's edge, and the wall and the underside
        // with it.
        var   flare = pc.wallsOff ? new List<Vector2>() : PoolFlarePoints(pc, edge);
        float foot  = outer + (flare.Count > 0 ? pc.rim.flare : 0f);

        for (int j = 0; j < na; j++)
        {
            int j2 = (j + 1) % na;
            Vector3 top  = ring[last][j], top2 = ring[last][j2];
            Vector3 bot  = new Vector3(top.x,  floorY, top.z);
            Vector3 bot2 = new Vector3(top2.x, floorY, top2.z);

            if (flare.Count > 0)
            {
                bot  = PoolDirection(TwoPi * j  / na) * foot + Vector3.up * floorY;
                bot2 = PoolDirection(TwoPi * j2 / na) * foot + Vector3.up * floorY;

                if (!InAnyMouth(spans, below, outer, TwoPi * (j + 0.5f) / na))
                    BuildPoolSkirt(b, top, TwoPi * j / na, top2, TwoPi * j2 / na, flare, outer, floorY);
            }

            b.NextLabel = "Outer Wall";
            if (flare.Count == 0 && !pc.wallsOff && !InAnyMouth(spans, below, outer, TwoPi * (j + 0.5f) / na))
                b.Quad(top, bot, bot2, top2);

            // The flat the wall stands on stays a fan. It is the one hub left in the piece and
            // it is deliberate: nobody ever looks at the bottom of a pool, and a grid laid off a
            // ring this wide would cost a hundred times the faces this does.
            b.NextLabel = "Underside";
            b.Tri(hub, bot2, bot);
        }

        b.NextLabel = null;
        foreach (var span in spans)
            BuildMouthPatch(b, span, poolRadius, islandRadius, floorDepth,
                            outer, radii, profile.depth, edge, pc);

        // A pool is built with its rim top flat at y = 0, so there is no line to measure off.
        // Its mouths still dip to the groove of whichever river arrives, though, so the deepest
        // of those goes with it — see the same call in BuildRun.
        float groove = 0f;
        foreach (var span in spans)
            if (span.mouth.profile != null)
                groove = Mathf.Max(groove, span.mouth.profile.jointGroove);

        b.ShadeSeams(null, groove);

        // A rounded rim rolls off its flat into each corner without a crease, as a natural run's
        // does — so there is no lip edge to find. Asked anyway, the test put a hard line wherever
        // a face tipped past level: round every ring of every corner, and in zigzags across the
        // mouths, which the lighting drew as bands and jagged steps.
        b.RoundedRim = pc.Any;

        return b;
    }


    /// <summary>
    /// Fills the middle of the bowl with a grid laid inside its innermost ring.
    ///
    /// The ring itself is handed to <see cref="GridFill"/> untouched and comes back untouched,
    /// so the ring outside it still meets it vertex for vertex and there is nothing to stitch.
    /// Only the height has to be put back: the fill works in a straight line between the points
    /// it was given, and the bowl is a curve, so a point invented inside the ring is dropped onto
    /// the pool's own floor at whatever radius it landed at. On the ring that answer is the
    /// height the ring already had, exactly, which is why the border does not move.
    /// </summary>
    private static void PoolMiddle(
        MeshBuild b, Vector3[] ring, float radius, List<MouthSpan> spans,
        float islandRadius, float poolRadius, float floorDepth, PoolCorners pc)
    {
        // The ring handed in carries every column the mouths need, and a grid laid straight off
        // it is that fine right across the middle — over a thousand cells on a floor that is all
        // but flat. Nothing reaches in here, so each ring in from it halves its columns, until a
        // grid inside the last is a handful of cells.
        while (ring.Length >= 2 * MinMiddleColumns)
        {
            int next = ring.Length / 2;
            if ((next & 1) != 0) next++;                 // the grid needs an even count
            if (next < MinMiddleColumns) break;

            // Stepped in about as far as one of its own cells is wide, so the band between is
            // square-ish rather than a strip of slivers.
            float r = radius / (1f + TwoPi / next);
            float y = -PoolFloor(r, islandRadius, poolRadius, floorDepth, pc);

            var inner = new Vector3[next];
            for (int j = 0; j < next; j++)
                inner[j] = PoolDirection(TwoPi * j / next) * r + Vector3.up * y;

            ZipRings(b, inner, ring);
            ring   = inner;
            radius = r;
        }

        // Turned so the grid's corners fall between the rivers, exactly as the water's is. The
        // rings outside carry the mouths in, so the lines the grid runs back from them want to
        // be the straight middle of a side rather than the shear of a corner.
        int n = ring.Length;

        var ringAngles = new List<float>(n);
        for (int j = 0; j < n; j++) ringAngles.Add(TwoPi * j / n);

        var keepClear = new List<float>();
        if (spans != null)
            foreach (var span in spans)
            {
                keepClear.Add(Mathf.Repeat(span.midAngle, TwoPi));
                keepClear.Add(Mathf.Repeat(span.angleLo,  TwoPi));
                keepClear.Add(Mathf.Repeat(span.angleHi,  TwoPi));
            }

        var grid = GridFill(ring, GridTurn(ringAngles, keepClear));
        if (grid == null)
        {
            // Too few points to make a grid of — close it the old way rather than leave a hole.
            for (int j = 1; j + 1 < ring.Length; j++) b.Tri(ring[0], ring[j], ring[j + 1]);
            return;
        }

        int p = grid.Length - 1;
        int q = grid[0].Length - 1;

        // The border is already at the height its ring put it at, so only the inside is dropped
        // onto the floor — which keeps the two bit for bit the same rather than merely equal.
        for (int i = 1; i < p; i++)
            for (int j = 1; j < q; j++)
            {
                Vector3 v = grid[i][j];
                float   r = new Vector2(v.x, v.z).magnitude;

                grid[i][j] = new Vector3(
                    v.x, -PoolFloor(r, islandRadius, poolRadius, floorDepth, pc), v.z);
            }

        EmitGrid(b, grid);
    }

    // Fewest columns the middle of a pool steps down to before it is filled with a grid.
    private static int MinMiddleColumns => GeneratedMeshComplexity.Current.RiverFewestPoolMiddleColumns;   // was 8

    // Stitches a ring to the one outside it when the two carry any number of columns, both
    // starting at heading 0: whichever ring has the nearer point next takes the triangle. The
    // headings are compared as whole numbers, so two points on the same heading always agree.
    private static void ZipRings(MeshBuild b, Vector3[] inner, Vector3[] outer)
    {
        int ni = inner.Length, no = outer.Length;
        if (ni < 3 || no < 3) return;

        int i = 0, o = 0;
        while (i < ni || o < no)
        {
            bool takeOuter = i >= ni || (o < no && (long)(o + 1) * ni <= (long)(i + 1) * no);

            if (takeOuter)
            {
                b.Tri(inner[i % ni], outer[o % no], outer[(o + 1) % no]);
                o++;
            }
            else
            {
                b.Tri(inner[i % ni], outer[o % no], inner[(i + 1) % ni]);
                i++;
            }
        }
    }

    /// <summary>
    /// Turns a finished grid into faces, wound to face up whichever way round its outline was
    /// handed in.
    /// </summary>
    private static void EmitGrid(MeshBuild b, Vector3[][] grid)
    {
        int p = grid.Length - 1;
        int q = grid[0].Length - 1;

        bool up = Vector3.Cross(grid[1][0] - grid[0][0], grid[1][1] - grid[1][0]).y >= 0f;

        for (int i = 0; i < p; i++)
            for (int j = 0; j < q; j++)
            {
                Vector3 a = grid[i][j],         c = grid[i + 1][j];
                Vector3 d = grid[i + 1][j + 1], e = grid[i][j + 1];

                if (up) b.Quad(a, c, d, e);
                else    b.Quad(a, e, d, c);
            }
    }

    /// <summary>
    /// The piece that carries a river's section round into the pool. One grid: its first row
    /// is the run's own last ring, its last row lies on the ring the mouth reaches in to, and
    /// it has exactly as many columns as the run's top surface — so every line of the section
    /// runs on into the bowl instead of stopping against it.
    ///
    /// Out across the collar and the pool's rim, every one of those lines is the run's own
    /// straight line carried on — so the rim keeps its width and its two corners arrive
    /// parallel, the outer one running to where it meets the rim's outer corner and the inner
    /// one on to where the bowl starts. Only past the rim, down on the smooth of the bowl
    /// where there is no corner left to hold, does the section ease round into the pool's own
    /// fan and land on the ring it reaches in to.
    ///
    /// The pool gives up whole cells, which stop a little wide of where the straight sides
    /// come in, so every row carries a shoulder either side out to that cell line. A shoulder
    /// sits on the pool's own surface at the pool's own vertices, so it reads as rim rather
    /// than as part of the river, and the two never leave a gap between them.
    /// </summary>
    private static void BuildMouthPatch(
        MeshBuild b, MouthSpan span, float poolRadius, float islandRadius, float floorDepth,
        float outer, List<float> radii, float depth, float edge, PoolCorners pc)
    {
        var branch = span.mouth.profile;
        if (branch == null || span.dir.sqrMagnitude < 1e-8f) return;

        var xs = TopColumns(branch, edge);
        int m  = xs.Count - 1;
        if (m != span.columns || m < 2) return;

        float halfInner = branch.innerWidth * 0.5f;
        float reach     = Mathf.Max(0.0001f, outer - span.innerRadius);

        // The pool as if its rim's outer corner were square. That corner is where the pool falls
        // away to its outer wall, and across a mouth there is no wall: the river carries straight
        // on through it. Left in, a rounded pool dropped the whole river — banks, channel and all
        // — by the corner's full fall right on the pool's outer edge, a trough across the mouth
        // that only climbed back out on the flat of the rim.
        var   square = pc;
        square.rim.outerX = 0f;

        // Across the pool the river stands on the POOL's rim, as a branch stands on the run it
        // leaves at a junction: its section as if it had the pool's Rim Height, so its channel
        // floor stays where it is and only its banks move. A pool takes its Rim Height from the
        // first river at it, so another river arriving with a different one used to hold its own
        // rim right across the pool's — a step down both sides of the mouth against the pool
        // beside it. The collar, the one band clear of both, now takes up the difference, as a
        // junction's collar does. Only the run's own last ring (row0) keeps the river's own.
        var onPool = branch;
        if (Mathf.Abs(branch.RimLift - pc.lift) > 1e-5f)
        {
            onPool = branch.Clone();
            onPool.rimHeight = pc.lift;
        }

        // Everything below is measured from each rim top as it stands (Rim Height): the pool's
        // and the river's falls are then added back on, blended as the river hands over to the pool.
        float poolLift  = pc.lift;
        float riverLift = onPool.RimLift;
        float poolIn    = PoolFloor(span.innerRadius, islandRadius, poolRadius, floorDepth, square) + poolLift;

        // A rounded rim's inner corner, the river's and the pool's alike, falls to a foot and the
        // channel hangs below it. Where a bank crosses the pool's rim the two corners are one
        // rim turning a corner, so each point takes the DEEPER of the two falls rather than both
        // added — which puts a mitre straight from where the channel meets the bowl out to where
        // the two outer walls meet, and stops the river's bank carrying on across the pool's rim.
        // Only what hangs below the feet is blended, exactly as the whole depth used to be. A
        // flat rim has no corners, so both feet are nothing and this is the old patch exactly.
        float poolFoot  = pc.rim.innerY;
        float riverFoot = CornersOf(onPool).innerY;
        float bowlIn    = poolIn - Mathf.Min(poolIn, poolFoot);
        bool  rounded   = pc.Any || CornersOf(branch).Any;

        // Rows outermost first: the run's own last ring, then every pool ring the mouth
        // crosses. A row's radius is -1 for the run's own ring, which is not on a circle.
        var rows = new List<Vector3[]>();
        var rowR = new List<float>();

        var row0 = new Vector3[m + 1];
        for (int j = 0; j <= m; j++)
        {
            // Dipped by the joint groove, exactly as the run dips its own last ring, so the
            // two still stand on one ring and the seam between them is a groove by design.
            float cut = SectionCut(branch, xs[j]);
            row0[j] = span.mouth.centre + span.right * xs[j]
                    + Vector3.up * -(cut + branch.jointGroove);
        }
        rows.Add(row0);
        rowR.Add(-1f);

        for (int i = radii.Count - 1; i >= 0; i--)
        {
            float r = radii[i];
            if (r > outer + 0.0001f) continue;
            if (r < span.innerRadius - 0.0001f) break;

            // The river's channel gives way exactly as the pool's own takes over, so it holds
            // its depth the whole way across the rim and only lifts once there is a bowl under
            // it. Stepping it off the radius instead leaves the river already half faded where
            // the pool has yet to cut anything at all, and the floor humps up into a bar of
            // stone right on the channel edge — standing proud of the water, cutting the pool
            // off from the river it just arrived from. The junction mouth learned this first.
            // Measured against the bowl at the ring the mouth reaches in to, so the handover
            // is complete exactly there and the patch still lands on the pool's own floor
            // without a step — which is the one thing the radius ramp did get right.
            float pool     = PoolFloor(r, islandRadius, poolRadius, floorDepth, square);
            float wall     = PoolFloor(r, islandRadius, poolRadius, floorDepth, pc) - pool;
            pool          += poolLift;
            float poolRim  = Mathf.Min(pool, poolFoot);
            float poolBowl = pool - poolRim;

            // Off the bowl alone, so the river holds its whole section across the rim — the
            // rim's own rounding is not bowl, and fading the channel over it stood a bar of stone
            // across the mouth right where the rim ends.
            float v        = bowlIn > 0.0001f
                           ? Mathf.Clamp01(poolBowl / bowlIn)
                           : Mathf.Clamp01((outer - r) / reach);

            var pts = new Vector3[m + 1];

            for (int j = 0; j <= m; j++)
            {
                // The pool's own floor, with the river's channel fading out of it. At the rim
                // that is the river's section untouched; on the ring the mouth reaches in to,
                // the pool's floor untouched; and down both sides the channel term is already
                // zero — so the patch meets the pool exactly, on every edge.
                // Over the pool's own rim the sides are the pool's surface, so a rounded river's
                // outer corner is left out on its last ring, as at a junction.
                float cut = SectionCut(onPool, xs[j], outerCorner: false);

                // Where the two outer corners overlap, the river and the pool are two blocks
                // side by side and the top is whichever stands higher: the river's own corner
                // out at the pool's edge, so the collar is the run swept straight on, easing to
                // the pool's as the river crosses its rim. The two sides are the pool's, exactly,
                // so the shoulders beside them still meet them.
                float fall = j == 0 || j == m
                           ? wall
                           : Mathf.Min(wall, SectionCut(onPool, xs[j]) - cut);
                cut += riverLift;

                // The two inner corners mitred, the bowl, the outer corners, and the river's
                // channel below its foot fading out as the bowl takes over. The river's corner
                // fades too, so a pool whose foot sits higher than the river's is still met on
                // its own floor at the ring the mouth reaches in to.
                float riverRim = Mathf.Min(cut, riverFoot);
                float channel  = cut - riverRim;

                float y   = -(Mathf.Max(poolRim, (1f - v) * riverRim) + poolBowl + fall
                            + (1f - v) * channel)
                          + Mathf.Lerp(riverLift, poolLift, v);
                float fan = Mathf.Lerp(span.FanStart, span.FanEnd, (float)j / m);

                pts[j] = PoolDirection(MouthColumnAngle(span, xs[j], fan, r)) * r
                       + Vector3.up * y;
            }
            rows.Add(pts);
            rowR.Add(r);
        }

        if (rows.Count < 2) return;

        Vector3 n0     = Vector3.Cross(rows[0][1] - rows[0][0], rows[1][1] - rows[0][1]);
        bool    flip   = n0.y < 0f;
        float   floorY = -depth;

        // Band by band, each with its own shoulders out to the cells the pool gave up across
        // that band — judged the same way the pool judged them, so the two always meet.
        for (int k = 0; k < rows.Count - 1; k++)
        {
            float rOut = rowR[k], rIn = rowR[k + 1];

            // The collar keeps the run's own sides and no shoulder at all — it is the section
            // swept straight on to the rim, and the ring inside it picks the shoulder up.
            bool collar = rOut < 0f && rows.Count > 2;

            for (int j = 0; j < m; j++)
            {
                Vector3 p = rows[k][j],         q = rows[k][j + 1];
                Vector3 s = rows[k + 1][j + 1], t = rows[k + 1][j];

                // A rounded bank turns into the pool's rim along its mitre, and the pool steps
                // its corners exactly as the river steps its own, so that line runs from corner to
                // corner of these cells: down p to s on the bank at +x, q to t on the one at -x.
                // Split across it instead, a cell folds the wrong way over the crease and stands a
                // triangle proud of it.
                if (!rounded)
                {
                    if (flip) b.Quad(q, p, t, s);
                    else      b.Quad(p, q, s, t);
                }
                else if (xs[j] + xs[j + 1] >= 0f)
                {
                    if (flip) b.Quad(p, t, s, q);
                    else      b.Quad(p, q, s, t);
                }
                else
                {
                    if (flip) b.Quad(q, p, t, s);
                    else      b.Quad(q, s, t, p);
                }
            }

            if (!collar)
            {
                MouthCells(span, rOut < 0f ? rIn : rOut, rIn, out float cell0, out float cellM);
                MouthSides(span, Mathf.Max(rOut, span.innerRadius), out float o0, out float oM);
                MouthSides(span, Mathf.Max(rIn,  span.innerRadius), out float i0, out float iM);

                MouthShoulder(b, span, rOut, rIn, o0, i0, cell0,
                              rows[k][0], rows[k + 1][0],
                              islandRadius, poolRadius, floorDepth, pc, !flip);
                MouthShoulder(b, span, rOut, rIn, oM, iM, cellM,
                              rows[k][m], rows[k + 1][m],
                              islandRadius, poolRadius, floorDepth, pc, flip);
            }

            // Only the collar hangs clear of the pool, so only the collar has an underside.
            if (k > 0) continue;

            b.NextLabel = "Underside";
            for (int j = 0; j < m; j++)
            {
                Vector3 p = Underside(rows[k][j],         floorY);
                Vector3 q = Underside(rows[k][j + 1],     floorY);
                Vector3 s = Underside(rows[k + 1][j + 1], floorY);
                Vector3 t = Underside(rows[k + 1][j],     floorY);
                if (flip) b.Quad(p, q, s, t);
                else      b.Quad(t, s, q, p);
            }
            b.NextLabel = null;
        }

        // The collar between the run's open end and the pool's rim stands clear of both, so it
        // carries its own sides down — and they are the run's own sides, dead straight, from
        // the end of the run to the point where they meet the rim's outer corner. A run with its
        // outer walls off has none to carry on.
        // A flared river carries its whole skirt down them instead, stopped on the pool's edge.
        if (FlareReach(branch) > 0f)
        {
            b.NextLabel = "Outer Flare";
            BuildCollarSkirt(b, rows[0][0], rows[1][0],  span.right, branch, edge, floorY, rows[1][0]);
            BuildCollarSkirt(b, rows[0][m], rows[1][m], -span.right, branch, edge, floorY, rows[1][m]);
            b.NextLabel = null;
        }
        else if (!branch.wallsOff)
        {
            b.NextLabel = "Outer Wall";
            MouthWall(b, rows[0][0], rows[1][0], floorY, rows[0][0] - span.mouth.centre);
            MouthWall(b, rows[0][m], rows[1][m], floorY, rows[0][m] - span.mouth.centre);
            b.NextLabel = null;
        }

        // The pool broke its outer wall at whole cells, a shoulder wide of where those sides
        // come in. Carry the wall on round the rim across each shoulder, so it is never open —
        // unless the pool has no outer wall to carry.
        if (rows.Count < 3 || pc.wallsOff) return;

        MouthCells(span, rowR[1], rowR[2], out float w0, out float wM);
        MouthSides(span, rowR[1], out float s0, out float sM);

        // A flared pool carries its skirt on round the shoulder instead, and closes it where it
        // stops at the mouth's side.
        if (pc.rim.flare > 0f)
        {
            var flare = PoolFlarePoints(pc, edge);
            ShoulderSkirt(b, span, rowR[1], s0, w0, flare, floorY, islandRadius, poolRadius, floorDepth, pc);
            ShoulderSkirt(b, span, rowR[1], sM, wM, flare, floorY, islandRadius, poolRadius, floorDepth, pc);
            b.NextLabel = null;
            return;
        }

        b.NextLabel = "Outer Wall";
        ShoulderWall(b, span, rowR[1], s0, w0, floorY, islandRadius, poolRadius, floorDepth, pc);
        ShoulderWall(b, span, rowR[1], sM, wM, floorY, islandRadius, poolRadius, floorDepth, pc);
        b.NextLabel = null;
    }

    // The pool's skirt along a shoulder's own arc, broken at the same cell lines, and closed at
    // the mouth's side where it stops.
    private static void ShoulderSkirt(
        MeshBuild b, MouthSpan span, float r, float side, float boundary, List<Vector2> flare,
        float floorY, float islandRadius, float poolRadius, float floorDepth, PoolCorners pc)
    {
        var angles = ShoulderAngles(side, boundary, span.step);
        for (int i = 0; i < angles.Count - 1; i++)
        {
            Vector3 p = ShoulderPoint(r, angles[i],     islandRadius, poolRadius, floorDepth, pc);
            Vector3 q = ShoulderPoint(r, angles[i + 1], islandRadius, poolRadius, floorDepth, pc);
            BuildPoolSkirt(b, p, angles[i], q, angles[i + 1], flare, r, floorY);
        }

        Vector3 end = ShoulderPoint(r, side, islandRadius, poolRadius, floorDepth, pc);
        BuildPoolSkirtEnd(b, end, side, span.midAngle, flare, r, floorY);
    }

    /// <summary>
    /// The flat step from one of a mouth's sides out to the cell line the pool gave up at, on
    /// the pool's own surface. It carries a vertex at every cell line it crosses, on both of
    /// its rings — the pool's own cells stop at those lines, and a shoulder that ran straight
    /// past them would leave the ring seamed even though nothing is missing.
    ///
    /// The two rings cross a different number of lines, so the strip is stitched rather than
    /// squared off: whichever side has the nearer line next takes the triangle.
    /// </summary>
    private static void MouthShoulder(
        MeshBuild b, MouthSpan span, float rOut, float rIn,
        float sideOut, float sideIn, float boundary,
        Vector3 sideOutPt, Vector3 sideInPt,
        float islandRadius, float poolRadius, float floorDepth, PoolCorners pc, bool flip)
    {
        var outA = ShoulderAngles(sideOut, boundary, span.step);
        var inA  = ShoulderAngles(sideIn,  boundary, span.step);

        // The run's own ring is not on a circle, so every point of its side is the one point.
        Vector3 OutPt(int i) => rOut < 0f
                              ? sideOutPt
                              : ShoulderPoint(rOut, outA[i], islandRadius, poolRadius, floorDepth, pc);
        Vector3 InPt(int j)  => j == 0
                              ? sideInPt
                              : ShoulderPoint(rIn, inA[j], islandRadius, poolRadius, floorDepth, pc);

        // With no circle to cross there are no lines to land on, so the strip fans off that
        // one point instead.
        if (rOut < 0f) outA = new List<float> { sideOut, sideOut };

        float sign = boundary >= sideIn ? 1f : -1f;
        int   i = 0, j = 0;

        while (i < outA.Count - 1 || j < inA.Count - 1)
        {
            bool takeOut = j >= inA.Count - 1
                        || (i < outA.Count - 1 && sign * outA[i + 1] <= sign * inA[j + 1]);

            if (takeOut)
            {
                if (flip) b.Tri(OutPt(i + 1), OutPt(i), InPt(j));
                else      b.Tri(OutPt(i), OutPt(i + 1), InPt(j));
                i++;
            }
            else
            {
                if (flip) b.Tri(OutPt(i), InPt(j), InPt(j + 1));
                else      b.Tri(OutPt(i), InPt(j + 1), InPt(j));
                j++;
            }
        }
    }

    // The wall standing down from a shoulder's own arc, broken at the same cell lines.
    private static void ShoulderWall(
        MeshBuild b, MouthSpan span, float r, float side, float boundary, float floorY,
        float islandRadius, float poolRadius, float floorDepth, PoolCorners pc)
    {
        var angles = ShoulderAngles(side, boundary, span.step);
        for (int i = 0; i < angles.Count - 1; i++)
        {
            Vector3 p = ShoulderPoint(r, angles[i],     islandRadius, poolRadius, floorDepth, pc);
            Vector3 q = ShoulderPoint(r, angles[i + 1], islandRadius, poolRadius, floorDepth, pc);
            MouthWall(b, p, q, floorY, p);
        }
    }

    // A shoulder's own line, from a mouth's side out to the cell the pool gave up at, with
    // every cell line in between.
    private static List<float> ShoulderAngles(float side, float boundary, float step)
    {
        var angles = new List<float> { side };
        step = Mathf.Max(step, 1e-5f);

        float eps = step * 0.001f;
        if (boundary > side)
            for (float k = Mathf.Ceil(side / step); k * step < boundary - eps; k += 1f)
            {
                if (k * step > side + eps) angles.Add(k * step);
            }
        else
            for (float k = Mathf.Floor(side / step); k * step > boundary + eps; k -= 1f)
            {
                if (k * step < side - eps) angles.Add(k * step);
            }

        angles.Add(boundary);
        return angles;
    }

    private static Vector3 ShoulderPoint(
        float r, float angle, float islandRadius, float poolRadius, float floorDepth,
        PoolCorners pc)
        => PoolDirection(angle) * r
         + Vector3.up * -PoolFloor(r, islandRadius, poolRadius, floorDepth, pc);

    /// <summary>
    /// Where one line of the arriving section runs at a distance from the pool centre: the
    /// straight line the run carries in, eased into the pool's own fan once it is past the rim.
    /// </summary>
    private static float MouthColumnAngle(MouthSpan s, float x, float fanAngle, float r)
    {
        float straight = StraightAngle(s.mouth.centre, s.right, s.dir, x, r);
        float w        = FanWeight(s, r);
        return w <= 0f ? straight : straight + DeltaRad(straight, fanAngle) * w;
    }

    // Where the line the section carries in — offset x across the run — crosses the circle at
    // r. A line running too far out to reach that circle is taken at its closest approach
    // instead, so the answer never jumps as a mouth reaches past the middle of a small pool.
    private static float StraightAngle(
        Vector3 centre, Vector3 right, Vector3 dir, float x, float r)
    {
        Vector3 a = centre + right * x;
        Vector3 d = -dir;                                    // inward, the way the run runs

        float ad   = a.x * d.x + a.z * d.z;
        float disc = ad * ad - (a.x * a.x + a.z * a.z) + r * r;
        float t    = disc > 0f ? -ad - Mathf.Sqrt(disc) : -ad;

        Vector3 p = a + d * t;
        return Mathf.Atan2(p.x, p.z);
    }

    // How far a ring is into the bowl: 0 out at the rim, where the mouth is still the run's own
    // straight slot, to 1 on the ring it reaches in to, where it is the pool's own fan.
    private static float FanWeight(MouthSpan s, float r)
    {
        if (s.straightRadius <= s.innerRadius) return 1f;   // no room for a straight slot
        if (r >= s.straightRadius)             return 0f;
        if (r <= s.innerRadius)                return 1f;

        float k = (s.straightRadius - r) / Mathf.Max(0.0001f, s.straightRadius - s.innerRadius);
        return k * k * (3f - 2f * k);        // eased, so the sides leave straight without a corner
    }

    /// <summary>
    /// The whole cells a mouth takes out across a band of the pool. A mouth's sides are the
    /// run's own straight lines out at the rim and the pool's fan down in the bowl, so they
    /// are not a constant angle and neither ring alone is always the wider of the two: the
    /// band is taken across everywhere all four sides reach, rounded outwards. So the slice
    /// the pool gives up always holds the patch that fills it, however the run came in.
    /// </summary>
    private static void MouthCells(
        MouthSpan s, float rA, float rB, out float cell0, out float cellM)
    {
        MouthSides(s, Mathf.Max(rA, s.innerRadius), out float a0, out float aM);
        MouthSides(s, Mathf.Max(rB, s.innerRadius), out float b0, out float bM);

        float lo = Mathf.Min(Mathf.Min(a0, aM), Mathf.Min(b0, bM));
        float hi = Mathf.Max(Mathf.Max(a0, aM), Mathf.Max(b0, bM));

        float step  = Mathf.Max(s.step, 1e-5f);
        float loEnd = Mathf.Floor(lo / step) * step;
        float hiEnd = Mathf.Ceil (hi / step) * step;

        bool zeroIsHigh = a0 + b0 >= aM + bM;
        cell0 = zeroIsHigh ? hiEnd : loEnd;
        cellM = zeroIsHigh ? loEnd : hiEnd;
    }

    // Where a mouth's two sides run on the ring at r — unwrapped about the heading the run
    // arrives on, so the two stay either side of it however the mouth sits against the pool.
    private static void MouthSides(MouthSpan s, float r, out float side0, out float sideM)
    {
        side0 = s.midAngle
              + DeltaRad(s.midAngle, MouthColumnAngle(s,  s.halfOuter, s.FanStart, r));
        sideM = s.midAngle
              + DeltaRad(s.midAngle, MouthColumnAngle(s, -s.halfOuter, s.FanEnd,   r));
    }

    // The most of the pool a mouth ever takes out, over the rings it crosses.
    private static float WidestMouth(MouthSpan s, float outer)
    {
        float widest = 0f;
        for (int i = 0; i <= 8; i++)
        {
            float r = Mathf.Lerp(outer, s.innerRadius, i / 8f);
            MouthCells(s, r, r, out float a, out float c);
            widest = Mathf.Max(widest, Mathf.Abs(a - c));
        }
        return widest;
    }

    private static float DeltaRad(float from, float to)
        => Mathf.DeltaAngle(from * Mathf.Rad2Deg, to * Mathf.Rad2Deg) * Mathf.Deg2Rad;

    private static Vector3 Underside(Vector3 p, float floorY) => new Vector3(p.x, floorY, p.z);

    // One quad standing down from an edge to the underside, turned to face outward.
    private static void MouthWall(
        MeshBuild b, Vector3 top, Vector3 top2, float floorY, Vector3 outward)
    {
        Vector3 bot  = Underside(top,  floorY);
        Vector3 bot2 = Underside(top2, floorY);

        Vector3 n = Vector3.Cross(bot - top, bot2 - bot);
        if (Vector3.Dot(n, outward) >= 0f) b.Quad(top, bot, bot2, top2);
        else                               b.Quad(top, top2, bot2, bot);
    }

    /// <summary>
    /// Works out how wide each arriving river's mouth is and how far into the pool it reaches.
    ///
    /// A mouth is as many columns wide as the arriving run's top surface has, and both counts
    /// come off the same target edge length — so the mouth comes out the width of the river
    /// that made it, and every line of that river's section has a column to run into.
    /// </summary>
    private static List<MouthSpan> ResolveMouths(
        IList<PoolMouth> mouths, float poolRadius, float islandRadius, float outer, float edge)
    {
        var spans = new List<MouthSpan>();
        if (mouths == null) return spans;

        float channelR = PoolChannelRadius(poolRadius, islandRadius);

        foreach (var mouth in mouths)
        {
            if (mouth.profile == null) continue;

            int columns = TopColumns(mouth.profile, edge).Count - 1;
            if (columns < 2) continue;

            Vector3 dir = mouth.direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) continue;
            dir.Normalize();

            // In as far as the pool's deepest ring, where the mouth's floor and the pool's are
            // already the same depth — but never so far in that the ring there is too short to
            // hold the mouth. Measured as if the rim were flat: a rounded rim's corner steps are
            // narrow columns, not edge-long ones, and counting them held a natural mouth out at
            // the bowl's shallow edge, where its floor rose to meet the bowl clean out of the water.
            float innerRadius = Mathf.Max(channelR, FlatRimColumns(mouth.profile, edge) * edge / Mathf.PI);
            innerRadius = Mathf.Min(innerRadius, poolRadius * 0.9f);

            spans.Add(new MouthSpan
            {
                mouth       = mouth,
                columns     = columns,
                innerRadius = innerRadius,

                // The mouth is the run's own slot out across the rim, and only bends into the
                // pool's fan once it is inside the channel edge. Held to the pool's own rim,
                // so a rim that is stepped finer or coarser makes no difference to where the
                // straight ends — that is the crease it has to carry to.
                straightRadius = StraightReach(mouth.centre, dir,
                                               mouth.profile.OuterWidth * 0.5f,
                                               poolRadius, outer),

                dir       = dir,
                right     = Vector3.Cross(Vector3.up, dir),
                halfOuter = mouth.profile.OuterWidth * 0.5f,
                midAngle  = Mathf.Atan2(mouth.centre.x, mouth.centre.z),
            });
        }
        return spans;
    }

    /// <summary>
    /// How far in a mouth can keep the run's own straight sides: to the channel edge, where the
    /// rim ends and there is no corner left to carry — but never past the ring its outermost
    /// line so much as touches, since a straight line cannot reach a circle smaller than its
    /// own standoff. A river too wide for the pool to hold a straight slot at all gets 0, and
    /// falls back to being turned round the pool's own fan the whole way, as it always was.
    /// </summary>
    private static float StraightReach(
        Vector3 centre, Vector3 dir, float halfOuter, float poolRadius, float outer)
    {
        float standoff = Mathf.Max(SideStandoff(centre, dir,  halfOuter),
                                   SideStandoff(centre, dir, -halfOuter));
        float reach = Mathf.Max(poolRadius, standoff);
        return reach > outer ? 0f : reach;
    }

    // How close to the pool centre one of a mouth's outer lines ever runs.
    private static float SideStandoff(Vector3 centre, Vector3 dir, float x)
    {
        Vector3 right = Vector3.Cross(Vector3.up, dir);
        Vector3 a     = centre + right * x;
        return Mathf.Abs(a.x * dir.z - a.z * dir.x);
    }

    // Pulls a mouth onto a ring the pool actually has and squares its two sides up to whole
    // columns of that ring. From that ring outwards the count never changes, so the sides set
    // here stay on a column line at every ring further out that they cross.
    private static MouthSpan SnapMouth(MouthSpan span, List<float> radii, ColumnLadder ladder)
    {
        float nearest = radii[0];
        foreach (float r in radii)
            if (Mathf.Abs(r - span.innerRadius) < Mathf.Abs(nearest - span.innerRadius))
                nearest = r;

        float step = TwoPi / ladder.At(nearest);
        float mid  = span.midAngle;
        int   lo   = Mathf.RoundToInt((mid - span.columns * step * 0.5f) / step);

        span.innerRadius = nearest;
        span.step        = step;
        span.angleLo     = lo * step;
        span.angleHi     = (lo + span.columns) * step;

        // Which side of the mouth column zero of the arriving section runs down, so the
        // section's own straight lines and the fan they ease into agree on their order.
        Vector3 first = span.mouth.centre + span.right * span.halfOuter;
        float   a0    = Mathf.Atan2(first.x, first.z) * Mathf.Rad2Deg;

        span.startAtLo = Mathf.Abs(Mathf.DeltaAngle(a0, span.angleLo * Mathf.Rad2Deg))
                       < Mathf.Abs(Mathf.DeltaAngle(a0, span.angleHi * Mathf.Rad2Deg));
        return span;
    }

    /// <summary>
    /// Sizes the pool's columns off the rivers meeting it: one column as wide as one step of
    /// the arriving section, measured at the rim edge — so a mouth cut as many columns wide as
    /// that section has comes out the width of the river, right where the two meet. A pool
    /// nothing runs into has nothing to match, so it falls back to the target edge length.
    ///
    /// The count is then held in as far as the deepest mouth reaches. That makes a mouth a
    /// constant angle rather than a constant width, so it does narrow going down into the bowl
    /// — the price of its sides being column lines, and the reason it is anchored out at the
    /// rim rather than in at the bottom, where the same effect would flare it instead.
    /// </summary>
    private static ColumnLadder BuildLadder(List<MouthSpan> spans, float outer, float edge)
    {
        float width = edge;
        float hold  = outer;
        bool  found = false;

        foreach (var s in spans)
        {
            if (s.mouth.profile == null || s.columns < 2) continue;

            if (!found) width = s.mouth.profile.OuterWidth / s.columns;
            hold  = Mathf.Min(hold, s.innerRadius);
            found = true;
        }

        width = Mathf.Max(width, 0.001f);

        int n = Mathf.Clamp(Mathf.RoundToInt(TwoPi * Mathf.Max(outer, 0.001f) / width), 8, 2048);
        if ((n & 1) != 0) n++;

        return new ColumnLadder
        {
            baseColumns = n,
            holdRadius  = Mathf.Max(hold, 0.001f),
            columnWidth = width,
        };
    }

    // Stitches a ring to the one outside it. The outer ring carries the same columns or twice
    // as many, so a mouth's sides stay on a column line the whole way through.
    private static void StitchRings(
        MeshBuild b, Vector3[] inner, Vector3[] outer,
        float innerRadius, float outerRadius, List<MouthSpan> spans)
    {
        int ni = inner.Length, no = outer.Length;
        if (ni < 3 || no < ni) return;

        int ratio = Mathf.Max(1, no / ni);

        for (int i = 0; i < ni; i++)
        {
            if (InAnyMouth(spans, innerRadius, outerRadius, TwoPi * (i + 0.5f) / ni)) continue;

            Vector3 a = inner[i], c = inner[(i + 1) % ni];
            for (int k = 0; k < ratio; k++)
                b.Tri(a, outer[(i * ratio + k) % no], outer[(i * ratio + k + 1) % no]);
            b.Tri(a, outer[(i * ratio + ratio) % no], c);
        }
    }

    // Whether the band of cells between two rings has been taken out by a mouth. Both rings
    // are asked: a mouth's sides are the run's own straight lines out at the rim, so the slice
    // it takes widens going in, and neither ring alone is always the wider of the two.
    private static bool InAnyMouth(List<MouthSpan> spans, float rInner, float rOuter, float angle)
    {
        if (spans == null) return false;

        foreach (var s in spans)
        {
            // Both rings have to be inside the mouth's reach: a band straddling the ring it
            // reaches in to belongs to the pool, and the patch does not come out that far.
            if (Mathf.Min(rInner, rOuter) < s.innerRadius - 0.0001f) continue;

            MouthCells(s, rInner, rOuter, out float cell0, out float cellM);
            float lo = Mathf.Min(cell0, cellM);
            float hi = Mathf.Max(cell0, cellM);

            if (Mathf.Repeat(angle - lo, TwoPi) <= hi - lo) return true;
        }
        return false;
    }

    /// <summary>
    /// The pool's water: a flat sheet held <paramref name="waterLevel"/> below the rim top,
    /// spanning the bowl exactly as a run's ribbon spans its inner width — so its edges bury
    /// themselves in the channel wall and there is never a seam at the waterline.
    ///
    /// An open bowl is filled with a GRID rather than fanned out of its middle. A fan gives the
    /// middle of the pool a hub with every face in the sheet meeting at it: hundreds of slivers
    /// where the water is calmest, and every field read across it — how far the shore is, how the
    /// rings lie — pinched down to a point. The grid has no such place, and its outline is the
    /// circle itself, vertex for vertex: the boundary is handed to <see cref="GridFill"/> and
    /// comes back untouched, so nothing that meets the pool's edge has to be moved to suit what
    /// fills it.
    ///
    /// The grid is TURNED so that its four sides face the rivers rather than its four corners —
    /// see <see cref="GridStart"/>. A grid laid inside a circle has to bend somewhere, and it
    /// bends at its corners; a river arriving on a corner meets lines running across it at an
    /// angle, and a river arriving on a side meets lines running straight into it.
    ///
    /// Where a river arrives, the sheet reaches out PAST the circle rather than being cut from
    /// it. A run's water ends on a straight line right across its channel, and a circle only
    /// touches that line at the one point the river came in on — so a round pool would leave a
    /// crescent of daylight either side of the centreline, widest out at the river's own edges.
    /// The river takes a run of the circle's own points and carries them STRAIGHT DOWN ITS OWN
    /// AXIS to that line, which gives a strip with parallel sides and even columns, carrying the
    /// grid's lines on into the river. Carried out from the pool's middle instead — which is what
    /// this did first — the same strip splays as it goes and meets the river's square end at an
    /// angle, which is what made a mess of the joint.
    ///
    /// Keeping those strips OUTSIDE the grid rather than folding them into its outline is what
    /// makes the fill safe: an outline that detours out into three rivers is no longer convex,
    /// and a grid laid across a shape like that folds over on itself.
    ///
    /// A pool with a plinth in the middle holds a ring of water rather than a disc, which has no
    /// middle to be fanned out of — that one keeps its rings, stepped in at <paramref
    /// name="edge"/> the same way, so its cells come out the size of the grid's.
    /// </summary>
    public static Mesh BuildPoolWater(
        RiverProfile profile, float waterLevel,
        float poolRadius, float islandRadius, float edge,
        IList<PoolMouth> mouths = null, float floorDepth = 0f)
    {
        var b = new MeshBuild();
        if (profile == null) return b.ToMesh("RiverPoolWater");

        poolRadius   = Mathf.Max(poolRadius, 0.01f);
        islandRadius = Mathf.Clamp(islandRadius, 0f, poolRadius - 0.01f);
        edge         = Mathf.Max(edge, 0.005f);
        if (floorDepth <= 0f) floorDepth = profile.riverDepth;

        // Moved with the bank by the same Bank Noise the pool's stone is, so it stays buried in it.
        var warp = PoolBankWarpOf(profile, poolRadius, islandRadius, floorDepth, mouths);
        if (warp != null) b.Warp = warp.ApplyWater;

        // Every river that meets this pool, each carrying the line its strip runs out to: where
        // the river's own water really ends.
        bool island = islandRadius > 0f;

        // Where the bowl comes up through the water, out at the wall and in at the island, and
        // the circles the sheet is BUILT to. Those are the channel's own edges on a flat rim; a
        // rounded bank can hold the waterline out on its corner, and the sheet is then carried
        // on under it, as a run's ribbon is (see WaterRibbonHalfWidth).
        PoolWaterEdges(profile, poolRadius, islandRadius, floorDepth, waterLevel,
                       out float outerShore, out float innerShore,
                       out float waterRadius, out float waterInner);

        var flats = WaterFlats(profile, poolRadius, islandRadius, floorDepth, waterLevel,
                               mouths, edge);

        var angles = PoolWaterAngles(waterRadius, flats, edge);
        if (angles.Count < 3) return b.ToMesh("RiverPoolWater");

        float y = -waterLevel;

        // A pool's rings are drawn in world space from the pool's own centre. What its surface
        // carries is the SAME on every vertex — the two waterline radii, for Pool Reach, and the
        // circle its strips set off from — so nothing can change along a face edge. Where its
        // mouths open the shore is not baked at all: see PoolWaterMouths.
        System.Func<Vector3, bool, Vector4> edges = (flat, open)
            => new Vector4(outerShore, innerShore, waterRadius, 0f);

        int n = angles.Count;

        // The pool's own circle: the outline the sheet inside is filled to, and the line every
        // strip sets off from. Held flat, with the water's own height put on at the last moment,
        // because everything read off a corner is read off where it lies rather than how deep.
        var rim = new Vector3[n];
        for (int j = 0; j < n; j++) rim[j] = PoolDirection(angles[j]) * waterRadius;

        // Which river, if any, owns the cell between one heading and the next. A cell belongs to
        // whichever river's water crosses it, and the two headings a cell lies between were put
        // on the list by those very crossings — so a cell is never half in and half out, and a
        // strip starts and stops on a clean radial edge.
        var owner = WaterOwners(angles, flats, waterRadius);

        // ── The sheet inside the circle ──────────────────────────────────────
        if (island) PoolWaterRings(b, angles, waterRadius, waterInner, edge, y, edges);
        else        PoolWaterGrid (b, rim, GridTurn(angles, RiverHeadings(flats, waterRadius)),
                                  y, edges);

        // ── The strips running out into the rivers ───────────────────────────
        for (int j = 0; j < n; j++)
        {
            if (owner[j] < 0) continue;

            int  k = (j + 1) % n;
            var  f = flats[owner[j]];

            Vector3 o1 = CarryDownRiver(rim[j], f, f.distance);
            Vector3 o2 = CarryDownRiver(rim[k], f, f.distance);

            Vector4 eo1 = edges(o1, true);
            Vector4 eo2 = edges(o2, true);

            Vector4 fo1 = PoolFlowData(o1, 1f);
            Vector4 fo2 = PoolFlowData(o2, 1f);

            // The two rim corners a strip sets off from are open water as well: there is no wall
            // across a mouth for the ripples to end on, so they carry on out into the river.
            b.Quad(rim[j] + Vector3.up * y, o1 + Vector3.up * y,
                   o2     + Vector3.up * y, rim[k] + Vector3.up * y,
                   edges(rim[j], true), eo1, eo2, edges(rim[k], true),
                   PoolFlowData(rim[j], 1f), fo1, fo2, PoolFlowData(rim[k], 1f));
        }

        return b.ToMesh("RiverPoolWater");
    }

    /// <summary>
    /// One river opening a pool's shore, as the water's lines see it — pool-local and flat.
    ///
    /// The shore the lines are drawn from is the one really seen: the pool's waterline circle
    /// with a gap where the river comes in, and the river's own two waterlines running out from
    /// the two corners of that gap. Measured from that, a pool's rings bend round each corner and
    /// carry on down the river as its bank lines, rather than running straight across the mouth.
    /// </summary>
    public struct PoolWaterMouth
    {
        /// <summary>Flat and unit, pointing back out along the river.</summary>
        public Vector3 dir;

        /// <summary>Where each of the river's waterlines meets the pool's outer waterline.</summary>
        public Vector3 cornerA, cornerB;

        /// <summary>How far out along <see cref="dir"/> the river's own water starts — the end of
        /// the pool's strip, where the two waters butt.</summary>
        public float butt;

        /// <summary>Half the width of the river's water: its waterline either side.</summary>
        public float shore;
    }

    /// <summary>
    /// The mouths <see cref="BuildPoolWater"/> opens, given the same numbers, with the pool's
    /// outer waterline radius. Worked off the very lines the strips are built on, so the corners
    /// and the butt line are where the water really turns and ends. A river whose waterlines never
    /// cross the pool's — wider than the pool it arrives at — is left out.
    /// </summary>
    public static List<PoolWaterMouth> PoolWaterMouths(
        RiverProfile profile, float waterLevel,
        float poolRadius, float islandRadius, float edge,
        IList<PoolMouth> mouths, float floorDepth, out float outerShore)
    {
        var result = new List<PoolWaterMouth>();
        outerShore = 0f;
        if (profile == null) return result;

        poolRadius   = Mathf.Max(poolRadius, 0.01f);
        islandRadius = Mathf.Clamp(islandRadius, 0f, poolRadius - 0.01f);
        edge         = Mathf.Max(edge, 0.005f);
        if (floorDepth <= 0f) floorDepth = profile.riverDepth;

        PoolWaterEdges(profile, poolRadius, islandRadius, floorDepth, waterLevel,
                       out outerShore, out _, out _, out _);

        float r = outerShore;
        foreach (var f in WaterFlats(profile, poolRadius, islandRadius, floorDepth, waterLevel,
                                     mouths, edge))
        {
            float shore  = WaterHalfWidth(f.section, waterLevel);
            float centre = Vector3.Dot(f.end, f.across);
            float a      = centre - shore;
            float c      = centre + shore;
            if (shore <= 0f || Mathf.Abs(a) >= r || Mathf.Abs(c) >= r) continue;

            result.Add(new PoolWaterMouth
            {
                dir     = f.dir,
                cornerA = f.across * a + f.dir * Mathf.Sqrt(r * r - a * a),
                cornerB = f.across * c + f.dir * Mathf.Sqrt(r * r - c * c),
                butt    = f.distance,
                shore   = shore,
            });
        }

        return result;
    }

    /// <summary>
    /// Carries a point on the pool's circle straight down a river's axis until it reaches the
    /// line at <paramref name="to"/>. Down the AXIS, so the point keeps the offset it had across
    /// the river and the strip comes out with parallel sides.
    ///
    /// A line already behind the point leaves it where it is, which collapses that face — a
    /// river whose water ends inside the pool has no strip to draw, and the builder drops a face
    /// with no width rather than turning it inside out.
    /// </summary>
    private static Vector3 CarryDownRiver(Vector3 v, WaterFlat f, float to)
        => v + f.dir * Mathf.Max(0f, to - Vector3.Dot(v, f.dir));

    /// <summary>
    /// Where one river breaks the pool's circle: the two headings at which its own water edges —
    /// the lines running down it half its inner width either side of its centreline — cross that
    /// circle. Between them the pool's water leaves the circle and runs on down the river.
    ///
    /// Returned lo first, going forward to hi the way that passes through the river itself. A
    /// river wider than the pool it arrives at never crosses, and gets no strip.
    /// </summary>
    private static bool FlatSpan(WaterFlat f, float poolRadius, out float lo, out float hi)
    {
        lo = hi = 0f;

        float centre = Vector3.Dot(f.end, f.across);       // how far off the middle it arrives
        float left   = centre - f.halfWidth;
        float right  = centre + f.halfWidth;

        if (Mathf.Abs(left) >= poolRadius || Mathf.Abs(right) >= poolRadius) return false;

        Vector3 a = f.across * right
                  + f.dir * Mathf.Sqrt(poolRadius * poolRadius - right * right);
        Vector3 c = f.across * left
                  + f.dir * Mathf.Sqrt(poolRadius * poolRadius - left * left);

        lo = Mathf.Repeat(Mathf.Atan2(c.x, c.z), TwoPi);
        hi = Mathf.Repeat(Mathf.Atan2(a.x, a.z), TwoPi);
        return true;
    }

    /// <summary>
    /// Which river owns each cell of the pool's edge, or -1 for a cell that sees nothing but the
    /// circle. Owned once: two rivers overlapping would otherwise each draw the cell they share,
    /// and two faces in the same place read as one face drawn twice.
    /// </summary>
    private static int[] WaterOwners(List<float> angles, List<WaterFlat> flats, float poolRadius)
    {
        int n = angles.Count;

        var owner = new int[n];
        for (int j = 0; j < n; j++) owner[j] = -1;

        for (int i = 0; i < flats.Count; i++)
        {
            if (!FlatSpan(flats[i], poolRadius, out float lo, out float hi)) continue;

            float span = Mathf.Repeat(hi - lo, TwoPi);

            for (int j = 0; j < n; j++)
            {
                if (owner[j] >= 0) continue;

                float m = MidAngle(angles[j], angles[(j + 1) % n]);
                if (Mathf.Repeat(m - lo, TwoPi) < span) owner[j] = i;
            }
        }

        return owner;
    }

    /// <summary>The heading halfway between two, taken the short way round the back.</summary>
    private static float MidAngle(float a1, float a2)
        => Mathf.Repeat(a1 + Mathf.Repeat(a2 - a1, TwoPi) * 0.5f, TwoPi);

    /// <summary>
    /// Fills the open bowl with the grid, wound so that it faces up whichever way round its
    /// outline was handed in. Too few points to make a grid of leaves the pool empty rather than
    /// fanned — a circle stepped at the target edge length never has fewer than twelve.
    /// </summary>
    private static void PoolWaterGrid(
        MeshBuild b, Vector3[] rim, int turn, float y,
        System.Func<Vector3, bool, Vector4> edges)
    {
        var grid = GridFill(rim, turn);
        if (grid == null) return;

        int p = grid.Length - 1;
        int q = grid[0].Length - 1;

        bool flip = Vector3.Cross(grid[1][0] - grid[0][0], grid[1][1] - grid[1][0]).y < 0f;

        for (int i = 0; i < p; i++)
            for (int j = 0; j < q; j++)
            {
                Vector3 a = grid[i][j],         c = grid[i + 1][j];
                Vector3 d = grid[i + 1][j + 1], e = grid[i][j + 1];

                // Not forced open: the edge data decides from the corner's heading whether a
                // river opens the wall that way.
                Vector4 ea = edges(a, false), ec = edges(c, false);
                Vector4 ed = edges(d, false), ee = edges(e, false);

                Vector3 ya = a + Vector3.up * y, yc = c + Vector3.up * y;
                Vector3 yd = d + Vector3.up * y, ye = e + Vector3.up * y;

                if (flip)
                    b.Quad(ya, ye, yd, yc, ea, ee, ed, ec,
                           PoolFlowData(a, 1f), PoolFlowData(e, 1f),
                           PoolFlowData(d, 1f), PoolFlowData(c, 1f));
                else
                    b.Quad(ya, yc, yd, ye, ea, ec, ed, ee,
                           PoolFlowData(a, 1f), PoolFlowData(c, 1f),
                           PoolFlowData(d, 1f), PoolFlowData(e, 1f));
            }
    }

    /// <summary>
    /// Fills the ring of water round a plinth. There is no middle here to be fanned out of, so
    /// this stays rings — but stepped in at the target edge length rather than crossed in one
    /// jump, so a cell comes out as square as the grid's and everything read across it is read
    /// at the same scale.
    /// </summary>
    private static void PoolWaterRings(
        MeshBuild b, List<float> angles, float poolRadius, float islandRadius, float edge,
        float y, System.Func<Vector3, bool, Vector4> edges)
    {
        int steps = Mathf.Max(1, Mathf.CeilToInt((poolRadius - islandRadius) / edge));
        int n     = angles.Count;

        for (int i = 0; i < steps; i++)
        {
            float rOut = Mathf.Lerp(poolRadius, islandRadius, (float)i       / steps);
            float rIn  = Mathf.Lerp(poolRadius, islandRadius, (float)(i + 1) / steps);

            for (int j = 0; j < n; j++)
            {
                Vector3 d1 = PoolDirection(angles[j]);
                Vector3 d2 = PoolDirection(angles[(j + 1) % n]);

                Vector3 a = d1 * rIn,  c = d1 * rOut;
                Vector3 d = d2 * rOut, e = d2 * rIn;

                b.Quad(a + Vector3.up * y, c + Vector3.up * y,
                       d + Vector3.up * y, e + Vector3.up * y,
                       edges(a, false), edges(c, false), edges(d, false), edges(e, false),
                       PoolFlowData(a, 1f), PoolFlowData(c, 1f),
                       PoolFlowData(d, 1f), PoolFlowData(e, 1f));
            }
        }
    }

    /// <summary>
    /// Lays a grid of quads inside a closed outline, KEEPING every point of that outline exactly
    /// where it was — the outline is the grid's own border, so whatever met the shape before
    /// still meets it, vertex for vertex, and there is nothing to stitch.
    ///
    /// The outline is cut into four sides of p, q, p and q steps, and every point inside is read
    /// off all four of them at once: how far along its row says where the two side-to-side
    /// borders put it, how far down its column says where the two top-to-bottom ones do, and the
    /// four corners are taken back off so they are not counted twice. On a border the two terms
    /// that do not belong cancel exactly against the corners, which is why a border point comes
    /// back untouched rather than nearly untouched.
    ///
    /// It needs an EVEN number of points, since opposite sides must hold the same count — the
    /// caller sees to that. Convexity is the other thing it needs and cannot check: a shape that
    /// bends back into itself gets a grid that folds over. The pool hands it the circle alone for
    /// exactly that reason, and stands its mouths off the outside.
    /// </summary>
    private static Vector3[][] GridFill(IList<Vector3> outline, int turn = 0)
    {
        int n = outline.Count;
        if (n < 8 || (n & 1) != 0) return null;

        GridSides(n, out int p, out int q);
        if (q < 1) return null;

        // Where the first side starts. Every point of the outline is still used, and used once —
        // turning the grid only moves which four of them its corners land on.
        System.Func<int, Vector3> at = i => outline[((i + turn) % n + n) % n];

        Vector3 c0 = at(0);
        Vector3 c1 = at(p);
        Vector3 c2 = at(p + q);
        Vector3 c3 = at(2 * p + q);

        var grid = new Vector3[p + 1][];

        for (int i = 0; i <= p; i++)
        {
            grid[i] = new Vector3[q + 1];

            float   u    = (float)i / p;
            Vector3 near = at(i);                               // c0 -> c1 along one side
            Vector3 far  = at(2 * p + q - i);                   // c3 -> c2 along the other

            for (int j = 0; j <= q; j++)
            {
                float   v     = (float)j / q;
                Vector3 left  = at(n - j);                      // c0 -> c3 down one side
                Vector3 right = at(p + j);                      // c1 -> c2 down the other

                grid[i][j] = (1f - v) * near + v * far
                           + (1f - u) * left + u * right
                           - ((1f - u) * (1f - v) * c0 + u * (1f - v) * c1
                            + (1f - u) *        v  * c3 + u *        v  * c2);
            }
        }

        // The border, put back exactly as it came in. The sum above cancels down to the border
        // point on a border, but it cancels in ALGEBRA — in floats it lands a few millionths
        // off, and a vertex a few millionths off its neighbour is a vertex that can round into
        // the next bucket when the finished mesh is asked which of its faces touch. That reads
        // as an open edge, and an open edge gets a seam drawn down it. Copied rather than
        // computed, there is nothing to round.
        for (int i = 0; i <= p; i++)
        {
            grid[i][0] = at(i);
            grid[i][q] = at(2 * p + q - i);
        }
        for (int j = 0; j <= q; j++)
        {
            grid[0][j] = at(n - j);
            grid[p][j] = at(p + j);
        }

        return grid;
    }

    /// <summary>
    /// The frame one corner of a pool's water is drawn in. A pool is a bowl with a middle rather
    /// than a channel with two banks, so its lines are rings coming out of that middle — and what
    /// is carried for them is the OFFSET from that middle, flat, in the pool's own space. The
    /// shader takes the radius as its length, per pixel, and takes nothing else off it — the
    /// heading is worked out only for the debug view, because a drawing measured in headings
    /// pinches into a whorl at the middle where every direction meets.
    ///
    /// It used to carry the heading and the radius themselves, and that is what drew the
    /// starburst. A corner's numbers are INTERPOLATED across the face between them, and an angle
    /// does not survive being interpolated: an open bowl is a fan of triangles meeting at one
    /// point, that point has no heading of its own, and every triangle in the fan was handed a
    /// different invented one — so the wander read a different number at the middle of each and
    /// stepped across every edge of the fan. A position interpolates exactly, because the surface
    /// really is flat, so the rings come out as true circles at any tessellation.
    /// </summary>
    private static Vector4 PoolFlowData(Vector3 offset, float fade)
        => new Vector4(offset.x, offset.z, Mathf.Clamp01(fade), PoolKind);

    /// <summary>
    /// The straight line each arriving river's water ends on, in the pool's own space: the way
    /// the run heads back out, how far out along it that line lies, and how far across it the
    /// water really runs.
    ///
    /// Worked out from the very numbers the run's water was carried on by — its last ring,
    /// carried in by <see cref="PoolWaterReach"/>, spanning the arriving river's inner width —
    /// so the line this ends on and the line that ends on are one line.
    /// </summary>
    private static List<WaterFlat> WaterFlats(
        RiverProfile profile, float poolRadius, float islandRadius, float floorDepth,
        float waterLevel, IList<PoolMouth> mouths, float edge)
    {
        var flats = new List<WaterFlat>();
        if (mouths == null) return flats;

        // The reach is measured back INWARD from where the arriving run stopped.
        float reach = Mathf.Max(0f, PoolWaterReach(profile, poolRadius, islandRadius, floorDepth,
                                                   waterLevel, edge));

        foreach (var m in mouths)
        {
            Vector3 dir = m.direction;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-8f) continue;
            dir.Normalize();

            Vector3 centre = m.centre;
            centre.y = 0f;

            Vector3 end = centre - dir * reach;
            float   d   = Vector3.Dot(end, dir);

            // A river reaching in past the pool's own middle has no line left to hold — leave
            // that one round rather than turning the water inside out.
            if (d <= 0.01f) continue;

            var section = m.profile != null ? m.profile : profile;

            flats.Add(new WaterFlat
            {
                dir         = dir,
                across      = Vector3.Cross(Vector3.up, dir).normalized,
                end         = end,
                distance    = d,
                halfWidth   = WaterRibbonHalfWidth(section, waterLevel),
                section     = section,
            });
        }

        return flats;
    }

    /// <summary>
    /// The headings the water's edge is built on: the pool's own even columns, with the two
    /// headings every river breaks that circle at forced in among them.
    ///
    /// Those crossings are where a river's strip starts and stops, so a cell falls wholly inside
    /// one or wholly outside it and the step between them is a clean radial edge by construction.
    /// The build used to carry a heading a hair either side of each of them, because the strip
    /// was then part of the pool's own fan and the step had to be faked by a pair of headings
    /// 0.002 apart. It is a grid now, and a pair that close is two cell lines running right
    /// across it a few millimetres apart — which is the one thing that folds a grid over on
    /// itself. The nudges went with the fan that needed them.
    /// </summary>
    private static List<float> PoolWaterAngles(
        float poolRadius, List<WaterFlat> flats, float edge)
    {
        int columns = Mathf.Clamp(Mathf.RoundToInt(TwoPi * poolRadius / edge), 12, 1024);

        var angles = new List<float>(columns + (flats != null ? flats.Count * 2 : 0));
        for (int j = 0; j < columns; j++) angles.Add(TwoPi * j / columns);

        var crossings = new List<float>();
        if (flats != null)
            foreach (var f in flats)
                if (FlatSpan(f, poolRadius, out float lo, out float hi))
                {
                    crossings.Add(lo);
                    crossings.Add(hi);
                }

        // A crossing landing all but on a column of its own would leave a cell line a whisker
        // from its neighbour, running the width of the pool. The crossing is the one that has to
        // be where it is — a column is only there to keep the steps even — so the column gives
        // way.
        float merge = TwoPi / columns * 0.25f;
        foreach (float c in crossings)
            angles.RemoveAll(a => Mathf.Abs(DeltaRad(a, c)) < merge);
        angles.AddRange(crossings);

        angles.Sort();
        angles = Dedupe(angles, merge);

        // The last heading is as close to the first as any other neighbouring pair, once the
        // way round the back is counted.
        if (angles.Count > 2 &&
            TwoPi - angles[angles.Count - 1] + angles[0] <= merge)
            angles.RemoveAt(angles.Count - 1);

        // Opposite sides of a grid hold the same number of steps, so the outline it is filled to
        // has to hold an even number of headings. The widest gap is the one that can least afford
        // to be split, so it is the one that is.
        if ((angles.Count & 1) != 0 && angles.Count >= 3)
        {
            int   at   = 0;
            float span = -1f;

            for (int j = 0; j < angles.Count; j++)
            {
                float gap = Mathf.Repeat(angles[(j + 1) % angles.Count] - angles[j], TwoPi);
                if (gap > span) { span = gap; at = j; }
            }

            angles.Insert(at + 1, Mathf.Repeat(angles[at] + span * 0.5f, TwoPi));
            angles.Sort();
        }

        return angles;
    }

    /// <summary>
    /// How many steps go down each pair of a grid's opposite sides. Opposite sides must carry the
    /// same count, so a closed outline of n points is cut into p, q, p and q — which is the whole
    /// reason n has to be even.
    /// </summary>
    private static void GridSides(int n, out int p, out int q)
    {
        int half = n / 2;
        p = Mathf.Max(1, Mathf.RoundToInt(half * 0.5f));
        q = half - p;
    }

    /// <summary>
    /// Which point of an outline a grid should start its first side at, so that its four corners
    /// fall as far as possible from the headings handed in.
    ///
    /// A grid laid inside a circle has to bend somewhere, and where it bends is its corners: the
    /// cells there are sheared and the lines running through them arrive at an angle to
    /// everything else. So the corners are put where nothing is happening, and whatever meets the
    /// circle gets the straight middle of a side instead — which is what lets a river's strip
    /// carry the grid's own lines on into it rather than cutting across them.
    ///
    /// Judged on the WORST corner rather than the average one. A turn that sits three rivers
    /// beautifully and puts a corner straight through the fourth is the one arrangement that has
    /// to be ruled out, and an average happily hides it.
    /// </summary>
    private static int GridTurn(List<float> outlineAngles, IList<float> keepClear)
    {
        int n = outlineAngles.Count;
        if (n < 8 || (n & 1) != 0 || keepClear == null || keepClear.Count == 0) return 0;

        GridSides(n, out int p, out int q);

        var atCorner = new int[] { 0, p, p + q, 2 * p + q };

        int   best      = 0;
        float bestWorst = -1f;

        for (int s = 0; s < n; s++)
        {
            float worst = Mathf.PI;

            foreach (int c in atCorner)
            {
                float corner = outlineAngles[(s + c) % n];

                foreach (float k in keepClear)
                    worst = Mathf.Min(worst, Mathf.Abs(DeltaRad(corner, k)));
            }

            if (worst > bestWorst) { bestWorst = worst; best = s; }
        }

        return best;
    }

    /// <summary>
    /// The headings a pool's grid has to keep its corners away from: the middle of every river
    /// that meets it and both of that river's edges, so a wide one is kept clear by its whole
    /// width rather than by its centreline alone.
    /// </summary>
    private static List<float> RiverHeadings(List<WaterFlat> flats, float poolRadius)
    {
        var headings = new List<float>();
        if (flats == null) return headings;

        foreach (var f in flats)
        {
            headings.Add(Mathf.Repeat(Mathf.Atan2(f.dir.x, f.dir.z), TwoPi));

            if (!FlatSpan(f, poolRadius, out float lo, out float hi)) continue;

            headings.Add(lo);
            headings.Add(hi);
        }

        return headings;
    }

    // A mouth's water edge: the straight line the arriving run's water surface ends on, held as
    // the plane it lies in and how far across that plane the water actually runs.
    private struct WaterFlat
    {
        /// <summary>Pool-local, flat and unit, pointing back out along the run.</summary>
        public Vector3 dir;

        /// <summary>Pool-local, flat and unit, running along the line itself.</summary>
        public Vector3 across;

        /// <summary>Pool-local, the middle of the run's last row of water.</summary>
        public Vector3 end;

        /// <summary>How far out along <see cref="dir"/> the line lies.</summary>
        public float   distance;

        /// <summary>How far the arriving river's water reaches either side of its centreline,
        /// which is exactly what its ribbon spans: half its inner width, or wider where a rounded
        /// bank holds the waterline out on the rim.</summary>
        public float   halfWidth;

        /// <summary>The arriving river's own cross-section — what its waterline is read off.</summary>
        public RiverProfile section;
    }

    /// <summary>
    /// The ring the pool is deepest along — the ring a boat travels round it on, and the ring
    /// a river's mouth reaches in to. An open bowl is deepest at its centre.
    /// </summary>
    public static float PoolChannelRadius(float poolRadius, float islandRadius)
        => islandRadius > 0f ? (poolRadius + islandRadius) * 0.5f : 0f;

    /// <summary>
    /// How far from the pool centre a river's own run has to stop: clear of the pool's outer
    /// wall by a collar, which the mouth patch turns the section round in — the pool's answer
    /// to <see cref="RunCollar"/>.
    /// </summary>
    public static float PoolEdgeDistance(RiverProfile profile, float poolRadius, float edge)
        => poolRadius + (profile != null ? profile.rimWidth : 0f)
         + PoolCollar(profile, poolRadius, edge);

    /// <summary>
    /// The gap left between a run's last ring and the pool's rim. That ring is a straight line
    /// across a curved wall, so it has to stand off far enough that all of it clears — and far
    /// enough that the collar is a band of real width rather than a crease.
    /// </summary>
    public static float PoolCollar(RiverProfile profile, float poolRadius, float edge)
    {
        edge = Mathf.Max(0.01f, edge);
        if (profile == null) return edge;

        float outer = poolRadius + profile.rimWidth;
        float half  = Mathf.Min(profile.OuterWidth * 0.5f, outer * 0.99f);
        float bulge = outer - Mathf.Sqrt(Mathf.Max(0f, outer * outer - half * half));

        return Mathf.Max(edge, bulge * 1.25f);
    }

    /// <summary>
    /// How far a river's water carries on past the end of its run to reach the water lying in
    /// the pool: across the collar, then across the rim.
    /// </summary>
    public static float PoolWaterReach(
        RiverProfile profile, float poolRadius, float islandRadius, float floorDepth,
        float waterLevel, float edge)
    {
        if (profile == null) return PoolCollar(null, poolRadius, edge);

        // Only as far as the circle the pool's own water is built to, which a rounded bank
        // carries out past the channel edge — so the two still end on one line.
        PoolWaterEdges(profile, poolRadius, islandRadius, floorDepth, waterLevel,
                       out _, out _, out float waterRadius, out _);

        return PoolCollar(profile, poolRadius, edge) + profile.rimWidth
             - Mathf.Max(0f, waterRadius - poolRadius);
    }

    /// <summary>
    /// Where a pool's water meets its banks, out at the rim (<paramref name="outerShore"/>) and in
    /// at the island (<paramref name="innerShore"/>, -1 for an open bowl), and the two circles its
    /// sheet is built to. On a flat rim those are the channel's own edges, under which the sheet
    /// buries itself. A rounded bank falls before the channel starts, so water held above the foot
    /// of its corner meets it out on the rim — and the sheet is then carried halfway on from there
    /// to where the corner comes level, still under the bank, exactly as a run's ribbon is.
    /// </summary>
    private static void PoolWaterEdges(
        RiverProfile profile, float poolRadius, float islandRadius, float floorDepth,
        float waterLevel,
        out float outerShore, out float innerShore, out float waterRadius, out float waterInner)
    {
        poolRadius   = Mathf.Max(poolRadius, 0.01f);
        islandRadius = Mathf.Clamp(islandRadius, 0f, poolRadius - 0.01f);
        if (floorDepth <= 0f) floorDepth = profile.riverDepth;

        bool  island      = islandRadius > 0f;
        var   pc          = PoolCornersOf(profile, poolRadius, islandRadius, floorDepth);
        var   c           = pc.rim;

        // Measured from the rim top as it stands (Rim Height): the water and the floor stay put.
        waterLevel += pc.lift;
        floorDepth += pc.lift;
        float channelHalf = island ? (poolRadius - islandRadius) * 0.5f : poolRadius;
        float mid         = island ? islandRadius + channelHalf : 0f;

        waterRadius = poolRadius;
        waterInner  = islandRadius;

        if (c.Any && waterLevel > 0f && waterLevel < c.innerY)
        {
            // Out on the corners: CornerFall solved for how far round each one the water lies.
            float s     = 1f - waterLevel / c.innerY;
            float round = 1f - Mathf.Sqrt(Mathf.Max(0f, 1f - s * s));

            outerShore  = poolRadius + c.innerX * round;
            innerShore  = island ? islandRadius - pc.islandX * round : -1f;
            waterRadius = (outerShore + poolRadius + c.innerX) * 0.5f;
            if (island) waterInner = (innerShore + islandRadius - pc.islandX) * 0.5f;
            return;
        }

        // The bowl hangs from the foot of the corners, which is the rim top on a flat rim.
        float foot      = c.Any ? c.innerY : 0f;
        float below     = floorDepth - foot;
        float sunk      = below > 0.0001f ? Mathf.Clamp01((waterLevel - foot) / below) : 1f;
        float halfWater = channelHalf * Mathf.Sqrt(Mathf.Max(0f, 1f - sunk * sunk));

        outerShore = mid + halfWater;
        innerShore = island ? mid - halfWater : -1f;
    }

    private static Vector3 PoolDirection(float angle)
        => new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));

    /// <summary>
    /// The rounded corners of a pool built as a Landscape Natural River Run, off its river's
    /// stamped profile: the rim's two corners exactly as the river's own, and the island's edge
    /// rounded like the rim's channel side. All nothing on a structural pool.
    /// </summary>
    private struct PoolCorners
    {
        public RimCorners rim;
        public float      islandX;    // how far in from the island's edge its corner reaches
        public float      outer;      // the rim's outer edge
        public bool       wallsOff;
        public float      lift;       // the river's Rim Height (RiverProfile.RimLift)

        public bool Any => rim.Any;
    }

    private static PoolCorners PoolCornersOf(
        RiverProfile p, float poolRadius, float islandRadius, float floorDepth)
    {
        var pc = new PoolCorners
        {
            rim      = CornersOf(p),
            outer    = poolRadius + p.rimWidth,
            wallsOff = p.wallsOff,
            lift     = PoolLift(p, floorDepth),
        };

        // The bowl keeps a floor below the foot of its corners, as a run's channel does.
        pc.rim.innerY = Mathf.Min(pc.rim.innerY, (floorDepth + pc.lift) * MaxCornerDrop);

        // The island's corner stands on the island, as the rim's stands on the rim, so the
        // channel keeps its width. Half the island at most, so a flat top is left to fill.
        if (islandRadius > 0f) pc.islandX = Mathf.Min(pc.rim.innerX, islandRadius * 0.5f);
        return pc;
    }

    /// <summary>
    /// The pool's own top surface at a radius: the island's plinth, then the channel floor cast
    /// as the same half-ellipse a run uses, then flat out across the rim.
    ///
    /// A natural pool rounds the rim's corners as its river's section does (see
    /// <see cref="SectionCut"/>), and the island's edge too; the bowl then hangs from the foot
    /// of those corners, still reaching <paramref name="floorDepth"/> at its deepest.
    /// </summary>
    private static float PoolFloor(
        float r, float islandRadius, float poolRadius, float floorDepth, PoolCorners pc)
        => PoolFloorBelowRim(r, islandRadius, poolRadius, floorDepth + pc.lift, pc) - pc.lift;

    // A pool's flare points, their falls measured from y = 0 like the pool's skirt reads them, so
    // the skirt hangs off the rim top as it stands (Rim Height).
    private static List<Vector2> PoolFlarePoints(PoolCorners pc, float edge)
    {
        var pts = FlarePoints(pc.rim, edge);
        if (pc.lift != 0f)
            for (int i = 0; i < pts.Count; i++) pts[i] = new Vector2(pts[i].x, pts[i].y - pc.lift);
        return pts;
    }

    // A pool's Rim Height: its river's, kept above the pool's own floor as a run's is kept above
    // its channel floor.
    public static float PoolLift(RiverProfile p, float floorDepth)
    {
        if (floorDepth <= 0f) floorDepth = p.riverDepth;
        return Mathf.Max(p.rimHeight, -(Mathf.Min(floorDepth, p.depth) - 0.002f));
    }

    // PoolFloor measured from the rim top as it now stands — the bowl hangs from there down to
    // the same floor, and the island top moves with the rim.
    private static float PoolFloorBelowRim(
        float r, float islandRadius, float poolRadius, float floorDepth, PoolCorners pc)
    {
        var c = pc.rim;
        if (!c.Any)
        {
            if (r >= poolRadius)    return 0f;                                      // rim
            if (islandRadius <= 0f) return ChannelFloor(r, poolRadius, floorDepth); // open bowl
            if (r <= islandRadius)  return 0f;                                      // island top

            float half = (poolRadius - islandRadius) * 0.5f;
            return ChannelFloor(Mathf.Abs(r - (islandRadius + half)), half, floorDepth);
        }

        if (r >= poolRadius)
        {
            float fromInner = r - poolRadius;
            if (c.innerX > 0f && fromInner < c.innerX)
                return CornerFall(c.innerX - fromInner, c.innerX, c.innerY);

            float fromOuter = Mathf.Max(0f, pc.outer - r);
            if (c.outerX > 0f && fromOuter < c.outerX)
                return CornerFall(c.outerX - fromOuter, c.outerX + c.flare, c.outerY);

            return 0f;
        }

        if (islandRadius <= 0f) return HungChannel(r, poolRadius, floorDepth, c.innerY);

        if (r <= islandRadius)
        {
            float fromEdge = islandRadius - r;
            return pc.islandX > 0f && fromEdge < pc.islandX
                 ? CornerFall(pc.islandX - fromEdge, pc.islandX, c.innerY)
                 : 0f;
        }

        float halfChannel = (poolRadius - islandRadius) * 0.5f;
        return HungChannel(Mathf.Abs(r - (islandRadius + halfChannel)), halfChannel,
                           floorDepth, c.innerY);
    }

    // The bowl's half-ellipse hung from the foot of a rounded corner rather than from the rim
    // top: still full depth at its deepest, and meeting the corner on a vertical tangent.
    private static float HungChannel(float across, float half, float depth, float footY)
    {
        if (half <= 0f || across >= half) return footY;
        float k = across / half;
        return footY + (depth - footY) * Mathf.Sqrt(Mathf.Max(0f, 1f - k * k));
    }

    // Radial samples out to the far edge of the rim, stepped at the target edge length, with
    // the island edge, the channel edge, the outer edge and the ring each mouth reaches in to
    // landing exactly on a sample — so those creases stay sharp and the mouths meet them.
    private static List<float> BuildPoolRadii(
        RiverProfile profile, float poolRadius, float islandRadius,
        List<MouthSpan> spans, float edge, float innermost, PoolCorners pc)
    {
        var rs = EvenPoolRadii(profile, poolRadius, islandRadius, spans, edge, innermost);
        if (!pc.Any) return rs;

        // A rounded corner is stepped by angle, as a run steps its own (RoundedRimColumns), so its
        // rings sit evenly round the curve rather than bunching where it is steep. The even rings
        // inside a corner give way to those.
        var c       = pc.rim;
        var corners = new List<Vector2>();   // each corner's span, inner radius first
        var steps   = new List<float>();

        void Corner(float flat, float rx, float ry, float dir)
        {
            if (rx <= 0f) return;
            int n = CornerSteps(rx, ry, edge);
            for (int i = 0; i <= n; i++)
                steps.Add(flat + dir * rx * Mathf.Sin(HalfPi * i / n));
            corners.Add(new Vector2(Mathf.Min(flat, flat + dir * rx), Mathf.Max(flat, flat + dir * rx)));
        }

        Corner(poolRadius + c.innerX, c.innerX, c.innerY, -1f);

        if (c.flare <= 0f)
            Corner(pc.outer - c.outerX, c.outerX, c.outerY, 1f);
        else if (c.outerX > 0f)
        {
            // Stretched by a flare: only the part of the longer curve on the rim, stepped by angle
            // from where it starts to turn out to the rim's edge. The rest is the skirt's.
            float flat  = pc.outer - c.outerX;
            float rx    = c.outerX + c.flare;
            float edgeA = OuterEdgeAngle(c);
            int   n     = OuterCornerSteps(c, edge);
            for (int i = 0; i <= n; i++)
                steps.Add(i == n ? pc.outer : flat + rx * Mathf.Sin(edgeA * i / n));
            corners.Add(new Vector2(flat, pc.outer));
        }
        if (islandRadius > 0f) Corner(islandRadius - pc.islandX, pc.islandX, c.innerY, 1f);

        const float eps = 1e-5f;
        rs.RemoveAll(r => corners.Exists(s => r > s.x + eps && r < s.y - eps));
        foreach (float r in steps)
            if (r >= innermost - eps && r <= pc.outer + eps) rs.Add(r);

        rs.Sort();
        return Dedupe(rs, eps);
    }

    private static List<float> EvenPoolRadii(
        RiverProfile profile, float poolRadius, float islandRadius,
        List<MouthSpan> spans, float edge, float innermost)
    {
        float outer = poolRadius + profile.rimWidth;

        var key = new List<float>
        {
            innermost, islandRadius, PoolChannelRadius(poolRadius, islandRadius),
            poolRadius, outer
        };
        if (spans != null) foreach (var s in spans) key.Add(s.innerRadius);

        // Nothing inside the innermost ring: the grid fills that, and a ring in there would be
        // a ring the grid has to be stitched to rather than simply laid inside.
        key.RemoveAll(v => v < innermost - 0.0001f || v > outer);
        key.Sort();
        key = Dedupe(key, edge * 0.05f);

        var rs = new List<float>();
        for (int i = 0; i < key.Count - 1; i++)
        {
            float gap = key[i + 1] - key[i];
            int   n   = Mathf.Max(1, Mathf.CeilToInt(gap / edge));
            for (int j = 0; j < n; j++) rs.Add(key[i] + gap * j / n);
        }
        rs.Add(outer);

        // A river with no rim at all leaves the grid's own ring and the outer edge in the same
        // place, and one radius is not a band. Kept as two so the wall still has a ring to stand
        // on — the band between them has no width, and the builder drops a face with no width.
        if (rs.Count < 2) rs.Insert(0, innermost);

        return rs;
    }

    private static List<float> Dedupe(List<float> sorted, float epsilon)
    {
        var kept = new List<float>(sorted.Count);
        foreach (float v in sorted)
            if (kept.Count == 0 || v - kept[kept.Count - 1] > epsilon)
                kept.Add(v);
        return kept;
    }


    // ══════════════════════════════════════════════════════════════
    // STONE SHADING FOR OTHER PIECES
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Gives a finished mesh built somewhere else — an outpost, an arena wall, an archway, a
    /// tower — the same stone shading a run carries: seams on UV1, face kinds on UV2, and normals
    /// smoothed along everything that is not a seam. Every triangle is carried over as it was
    /// wound; the source's own normals and UVs are replaced, UV0 by the same planar projection a
    /// run uses.
    ///
    /// <paramref name="rimTopY"/> is the height of the rim top in the mesh's own space — what the
    /// waterline shading is placed off, so it has to be the river's rim, not the piece's top.
    /// <paramref name="lipY"/> is where the piece's own flat lip is when that is not the rim top;
    /// null reads the face kinds off the rim top as a run does.
    /// <paramref name="faceKinds"/>, when given, is one entry per source triangle: a
    /// <see cref="StoneFaceKind"/> that triangle takes whatever it looks like, or 0 to have it
    /// worked out as above — how a tower's parts are told which colour they are.
    /// <paramref name="faceParts"/>, when given, is one entry per source triangle: which part of
    /// the piece it belongs to. Two faces of different parts always meet at a seam, however gently
    /// they turn — how a tower's ramp gets its line where it meets the tier below and above.
    /// </summary>
    /// <param name="seamLines">When given, hands back every seam line the piece came out with,
    /// and lets the caller leave some of them undrawn — see <see cref="StoneSeamLines"/>.</param>
    /// <param name="surfaces">When given, filled with which surface each face of the finished
    /// mesh belongs to and that surface's width — see <see cref="StoneSurfaces"/>.</param>
    /// <param name="designation">Which Designation in the NomKabar Structure Material Tuner the piece is, so its
    /// faces take that Designation's Scale.</param>
    /// <param name="faceDesignations">When given, one entry per source triangle, winning over
    /// <paramref name="designation"/> — for a piece carrying another, like an outpost's tower.</param>
    /// <param name="faceLabels">When given, one entry per source triangle: the designer overlay's
    /// name for the bit it is part of. Left out, the names come from <see cref="PartLabels.Mark"/>.</param>
    /// <param name="rimHeights">When given, the rim top is read off the nearest of these points,
    /// seen from above, instead of <paramref name="rimTopY"/> — for a piece standing over a river that
    /// climbs or falls under it, such as an arena archway.</param>
    /// <param name="followsObject">For a piece that moves, such as the gate puzzle's handle: its
    /// decals and normal decals are laid off its own position, so they go with it.</param>
    /// <param name="faceTowerParts">When given, one entry per source triangle: which faces are a
    /// lollipop tower's orb and stem, so each can take its own Scale Override.</param>
    public static Mesh ShadeAsStone(Mesh source, float rimTopY = 0f, float? lipY = null,
                                    IList<float> faceKinds = null, IList<int> faceParts = null,
                                    StoneSeamLines seamLines = null, StoneSurfaces surfaces = null,
                                    StoneDesignation designation = StoneDesignation.None,
                                    IList<StoneDesignation> faceDesignations = null,
                                    IList<string> faceLabels = null,
                                    IList<Vector3> rimHeights = null,
                                    bool followsObject = false,
                                    IList<TowerScalePart> faceTowerParts = null,
                                    IList<Vector4> cornerData = null)
    {
        var b = new MeshBuild { SeamLines = seamLines, SurfaceInfo = surfaces, FollowsObject = followsObject };
        if (source == null) return b.ToMesh("Stone");

        var verts = source.vertices;
        var tris  = source.triangles;
        faceLabels ??= PartLabels.FaceLabels(verts, tris);
        bool carry = cornerData != null && cornerData.Count == verts.Length;
        for (int i = 0; i + 2 < tris.Length; i += 3)
        {
            int face = i / 3;
            if (carry) b.NextCorners = new[] { cornerData[tris[i]], cornerData[tris[i + 1]], cornerData[tris[i + 2]] };
            b.NextKind = faceKinds != null && face < faceKinds.Count ? faceKinds[face] : 0f;
            b.NextPart = faceParts != null && face < faceParts.Count ? faceParts[face] : 0;
            b.NextDesignation = faceDesignations != null && face < faceDesignations.Count
                              ? faceDesignations[face] : designation;
            b.NextLabel = faceLabels != null && face < faceLabels.Count ? faceLabels[face] : null;
            b.NextTowerPart = faceTowerParts != null && face < faceTowerParts.Count
                            ? faceTowerParts[face] : TowerScalePart.None;
            b.Tri(verts[tris[i]], verts[tris[i + 1]], verts[tris[i + 2]]);
        }
        b.NextKind = 0f;
        b.NextPart = 0;
        b.NextLabel = null;
        b.NextDesignation = StoneDesignation.None;
        b.NextTowerPart = TowerScalePart.None;
        b.NextCorners = null;

        b.ShadeSeams(rimTopY, lipY);
        b.RimHeights = rimHeights;
        var mesh = b.ToMesh(source.name);
        Object.DestroyImmediate(source);
        return mesh;
    }

    /// <summary>
    /// A stone piece's seam LINES — the seams running on end to end from one corner to the next,
    /// the way they read on screen — and which of them to leave undrawn. What the Seam Clean Up
    /// Tool works with.
    ///
    /// A removed line loses only its dark shading. The corner under it stays as hard as it was,
    /// and every other seam's fade keeps the width it had: the widths are still measured between
    /// all the seams, removed ones included, so taking one line away never widens the rest.
    /// </summary>
    public sealed class StoneSeamLines
    {
        /// <summary>Handed every line once the piece's seams are known, in mesh space; returns
        /// one entry per line, true to leave it undrawn. Null leaves every line drawn.</summary>
        public System.Func<IReadOnlyList<Vector3[]>, bool[]> Remove;

        /// <summary>Every line the piece came out with, removed ones included.</summary>
        public readonly List<Vector3[]> Lines   = new List<Vector3[]>();

        /// <summary>One entry per line: whether it was left undrawn.</summary>
        public readonly List<bool>      Removed = new List<bool>();
    }

    /// <summary>
    /// Which SURFACE each face of a finished stone piece belongs to — the faces joined by folds
    /// that are not seams, the same surfaces the normals are smoothed across — and each surface's
    /// width, the number its seam fades are a percentage of (UV2.y). One entry per triangle of the
    /// mesh, in its triangle order. What lets the Seam Clean Up Tool's face groups even the fades
    /// out across surfaces, and across the separate meshes a piece is built in.
    /// </summary>
    public sealed class StoneSurfaces
    {
        public int[]   Surface;
        public float[] Width;

        /// <summary>Which seam each face carries in each of UV1's three slots (x, y, z), as an
        /// index into the seams below; -1 for none. Three per face, in triangle order. What lets a
        /// caller change how far one seam's fade reaches on a face — see WallMesh.EvenJoinFades.</summary>
        public int[]     Slots;

        /// <summary>Every seam the slots point at, as drawn: where it runs, in mesh space.</summary>
        public Vector3[] SeamFrom, SeamTo;

        /// <summary>Per seam: for an open side — a real edge of the mesh, with one face only, such
        /// as where a wall chunk ends — that face; -1 for a fold between two faces.</summary>
        public int[]     SeamOpenFace;
    }

    // How far a seam may turn at a point and still be the same line running on. The curves a
    // piece is built with turn far less than this between steps — a porthole's circle the most,
    // at 22.5 degrees — and the corners that start a new line turn 90.
    private const float SeamLineTurn = 40f;

    // ══════════════════════════════════════════════════════════════
    // MESH PLUMBING
    // ══════════════════════════════════════════════════════════════

    // Every face gets its own vertices, so the run stays hard-edged and faceted.
    private class MeshBuild
    {
        // Set when the caller wants the piece's seam lines, and maybe some of them left undrawn.
        public StoneSeamLines SeamLines;

        // Set when the caller wants to know the piece's surfaces and their widths.
        public StoneSurfaces  SurfaceInfo;

        private readonly List<Vector3> _verts = new List<Vector3>();
        private readonly List<Vector3> _norms = new List<Vector3>();
        private readonly List<Vector2> _uvs   = new List<Vector2>();
        private readonly List<Vector4> _edges = new List<Vector4>();
        private readonly List<Vector4> _flows = new List<Vector4>();
        private readonly List<int>     _tris  = new List<int>();
        private bool                   _hasEdges;
        private bool                   _hasFlows;

        // Set when the piece is stone the run shader draws its seam and waterline shading on.
        // Water never asks for it — it has its own use for UV1 — so the two never collide.
        private bool             _shadeSeams;
        private IList<Vector3>   _rimLine;

        // How far under the rim top a face may sit and still be the flat lip. Whatever joint
        // groove the piece is dipped by, plus the whisker in RimWhisker.
        private float            _rimBand = RimWhisker;

        // Where the rim top sits when there is no rim line to read it off — 0 for a run or a
        // pool, which are built from their rim top; somewhere else for a piece built from
        // another origin, such as an arena wall standing on the water surface.
        private float            _rimTopY;

        // Rim-top points to read that height off instead, nearest seen from above, for a piece
        // over a river that climbs or falls under it. Only the height is read — the piece is
        // shaded otherwise as one with a flat rim top.
        public IList<Vector3>    RimHeights;

        // The height of the flat lip for a piece whose lip is NOT its rim top — an outpost's lip
        // is the top of its wall, standing well above the river it is beside. Null leaves the
        // face kinds read off the rim top as a run's are.
        private float?           _lipY;

        // Set on a pool whose rim is rounded: its top has no flat lip ending at a corner, so the
        // end-of-the-lip test is not asked of it — see Topology.
        public bool              RoundedRim;

        // Set on a piece that moves, such as the gate puzzle's handle: its decals and normal
        // decals are laid off its own position rather than the world's, so they go with it.
        public bool              FollowsObject;

        // A river piece — a run, a pool, a rim node or a walkway — rather than some other piece
        // shaded as stone. Its worked-out faces are the run's outer, rim and inner, which take
        // the stone the River Runs choices give them; anything else's take A, B and C.
        private bool             _runPiece;

        // A face kind a caller has fixed, one per face actually added — 0 where it is left to
        // FaceKinds to work out. NextKind is what the next face added carries.
        private readonly List<float> _fixedKinds = new List<float>();
        public float                 NextKind;

        // The stone types a run piece of its own (a crossroads hub) gives its outer, rim and
        // inner faces in place of the River Runs choices — x, y, z as StoneFaceKind. A part left
        // at 0 (Auto) still takes the River Runs choice. Null for every ordinary run.
        public Vector3?              OwnKinds;

        // Which part of the piece each face actually added belongs to — faces of different parts
        // always meet at a seam. NextPart is what the next face added carries; 0 for everything
        // that never says, so a piece that never sets it is one part and nothing changes.
        private readonly List<int>   _parts = new List<int>();
        public int                   NextPart;

        // Which Designation in the NomKabar Structure Material Tuner each face actually added was built as — baked
        // beside the face mark so the shader can find that Designation's Scale. NextDesignation is
        // what the next face added carries; a walkway mesh changes it as it moves on to bridges.
        private readonly List<StoneDesignation> _designations = new List<StoneDesignation>();
        public StoneDesignation                 NextDesignation;

        // Whether each face actually added is a lollipop tower's orb or stem — baked beside the
        // run part mark so the shader can give it that part's Scale Override. NextTowerPart is
        // what the next face added carries; None for everything else.
        private readonly List<TowerScalePart> _towerParts = new List<TowerScalePart>();
        public TowerScalePart                 NextTowerPart;

        // The designer overlay's name for the bit each face actually added belongs to — see
        // PartLabels. NextLabel is what the next face added carries; null names it nothing.
        private readonly List<string> _labels = new List<string>();
        public string                 NextLabel;

        // UV3 handed through from a source mesh, one per corner of each face actually added — a wall
        // face's normal map place (WallMesh.BuildFace). NextCorners is what the next face's three
        // corners carry; null gives them zeros. Stays null, and UV3 unwritten, until a face has some.
        private List<Vector4>         _corners;
        public Vector4[]              NextCorners;

        // Moves every corner before the face is laid down — a pool's Bank Noise (see
        // PoolBankWarp). One function of position, so corners that met still meet.
        public System.Func<Vector3, Vector3> Warp;

        public void Tri(Vector3 a, Vector3 b, Vector3 c)
            => Tri(a, b, c,
                   Vector4.zero, Vector4.zero, Vector4.zero,
                   Vector4.zero, Vector4.zero, Vector4.zero, false, false);

        /// <summary>
        /// A face that carries edge data with it — how far each of its corners lies from the
        /// water's edge. Only the water surfaces build with this; everything else goes through
        /// the plain overload and gets zeroes it never reads.
        /// </summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector4 ea, Vector4 eb, Vector4 ec)
            => Tri(a, b, c, ea, eb, ec,
                   Vector4.zero, Vector4.zero, Vector4.zero, true, false);

        /// <summary>
        /// A face carrying both what its corners know about their edges and the frame the water
        /// is drawn in — which way is along, which way is across, and whether it is a river or a
        /// pool.
        /// </summary>
        public void Tri(Vector3 a, Vector3 b, Vector3 c,
                        Vector4 ea, Vector4 eb, Vector4 ec,
                        Vector4 fa, Vector4 fb, Vector4 fc)
            => Tri(a, b, c, ea, eb, ec, fa, fb, fc, true, true);

        private void Tri(Vector3 a, Vector3 b, Vector3 c,
                         Vector4 ea, Vector4 eb, Vector4 ec,
                         Vector4 fa, Vector4 fb, Vector4 fc,
                         bool carriesEdges, bool carriesFlows)
        {
            if (Warp != null) { a = Warp(a); b = Warp(b); c = Warp(c); }

            Vector3 n = Vector3.Cross(b - a, c - b);
            if (n.sqrMagnitude < 1e-12f) return;          // collapsed, e.g. a zero-width rim
            n.Normalize();

            int i0 = _verts.Count;
            _verts.Add(a); _verts.Add(b); _verts.Add(c);
            _norms.Add(n); _norms.Add(n); _norms.Add(n);
            _uvs.Add(PlanarUV(a, n)); _uvs.Add(PlanarUV(b, n)); _uvs.Add(PlanarUV(c, n));
            _edges.Add(ea); _edges.Add(eb); _edges.Add(ec);
            _flows.Add(fa); _flows.Add(fb); _flows.Add(fc);
            _tris.Add(i0); _tris.Add(i0 + 1); _tris.Add(i0 + 2);
            _fixedKinds.Add(NextKind);
            _parts.Add(NextPart);
            _designations.Add(NextDesignation);
            _towerParts.Add(NextTowerPart);
            _labels.Add(NextLabel);

            if (NextCorners != null && NextCorners.Length == 3)
            {
                if (_corners == null)
                {
                    _corners = new List<Vector4>(_verts.Count);
                    for (int k = 0; k < i0; k++) _corners.Add(Vector4.zero);
                }
                _corners.Add(NextCorners[0]); _corners.Add(NextCorners[1]); _corners.Add(NextCorners[2]);
            }
            else if (_corners != null)
            {
                _corners.Add(Vector4.zero); _corners.Add(Vector4.zero); _corners.Add(Vector4.zero);
            }

            _hasEdges |= carriesEdges;
            _hasFlows |= carriesFlows;
        }

        /// <summary>
        /// Asks for the shading data the run shader reads off UV1 — how far every corner of
        /// every face lies from the seams around it, and how far it sits below the rim top.
        /// Worked out from the finished mesh in <see cref="ToMesh"/> rather than handed in
        /// face by face, because a fold is only a seam once you can see BOTH faces that make
        /// it, and no one adding a triangle knows what will land against it later.
        ///
        /// It is also what asks for the face kinds on UV2 and for the normals to be smoothed
        /// along everything that is not a seam. All three read the same folds, so they are asked
        /// for together: a corner the shading draws a line along is exactly a corner the
        /// smoothing has to leave hard.
        ///
        /// <paramref name="rimLine"/> is the line the rim top runs along — a run's sweep of
        /// centres, so a river that climbs carries its rim height with it. A pool is built
        /// with its rim top flat at y = 0, so it passes null and everything measures off that.
        ///
        /// <paramref name="jointGroove"/> is the deepest the top surface is dipped anywhere in
        /// the piece, which is how far the flat lip is allowed to fall and still be the lip.
        /// </summary>
        public void ShadeSeams(IList<Vector3> rimLine, float jointGroove)
        {
            _shadeSeams = true;
            _runPiece   = true;
            _rimLine    = rimLine;
            _rimBand    = Mathf.Max(0f, jointGroove) + RimWhisker;
        }

        /// <summary>
        /// The same shading for a piece with a flat rim top at <paramref name="rimTopY"/>, and
        /// optionally a lip of its own at <paramref name="lipY"/> — see <see cref="_lipY"/>.
        /// </summary>
        public void ShadeSeams(float rimTopY, float? lipY)
        {
            ShadeSeams(null, 0f);
            _runPiece = false;
            _rimTopY  = rimTopY;
            _lipY     = lipY;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Tri(a, b, c);
            Tri(a, c, d);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                         Vector4 ea, Vector4 eb, Vector4 ec, Vector4 ed)
        {
            Tri(a, b, c, ea, eb, ec);
            Tri(a, c, d, ea, ec, ed);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                         Vector4 ea, Vector4 eb, Vector4 ec, Vector4 ed,
                         Vector4 fa, Vector4 fb, Vector4 fc, Vector4 fd)
        {
            Tri(a, b, c, ea, eb, ec, fa, fb, fc);
            Tri(a, c, d, ea, ec, ed, fa, fc, fd);
        }

        /// <summary>One piece of shore: where a face crosses the water, flat at y = 0, and which
        /// way the water lies from it.</summary>
        public struct ShorePiece
        {
            public Vector3 a, c, water;
        }

        // Faces that cross the water's height but never hold any water: they stand outside the
        // piece, or under it.
        private static bool UnderGround(string label) =>
            label == "Outer Wall" || label == "Underside" || label == "Outer Flare";

        // Corners closer than this are the same corner, as far as the water spreading is
        // concerned. Far below anything a boat could pass through.
        private const float ShoreMatch = 1e-3f;

        private static Vector3Int ShoreCell(Vector3 p) => new Vector3Int(
            Mathf.FloorToInt(p.x / ShoreMatch), Mathf.FloorToInt(p.y / ShoreMatch),
            Mathf.FloorToInt(p.z / ShoreMatch));

        // How far a face has to look up before the water can lie against it. A wall standing
        // straight up — a mouth's side carried down through the gap it opens — looks level.
        private const float ShoreFacesUp = 1e-3f;

        /// <summary>
        /// The lowest corner of any face the water could lie against — somewhere the water is
        /// sure to be. A lake's middle is no such place: a bent lake's middle can fall outside
        /// it, out on the rim's rounded outer edge where it dips under the water's height.
        /// </summary>
        public Vector3 DeepestWater()
        {
            Vector3 deepest = Vector3.zero;
            float   lowest  = float.MaxValue;
            for (int f = 0; f < _tris.Count / 3; f++)
            {
                int t = f * 3;
                if (UnderGround(_labels[f]) || _norms[_tris[t]].y <= ShoreFacesUp) continue;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = _verts[_tris[t + k]];
                    if (p.y < lowest) { lowest = p.y; deepest = p; }
                }
            }
            return deepest;
        }

        /// <summary>
        /// Where the faces built so far cross the height <paramref name="y"/>, as the water
        /// standing there meets them — piece by piece, one per face that crosses it.
        ///
        /// Only the shore the water can actually reach counts. The water is found from
        /// <paramref name="waterAt"/>, somewhere it is known to lie, and spread from there across
        /// the faces under it, corner by corner under the surface. A rim rounded off on its
        /// outside dips under the water's height too, out under the ground; between it and the
        /// pool stands the dry rim top, so the water never reaches it and it is left out.
        ///
        /// A crossing on an edge two faces share is worked from the edge's lower end in both,
        /// so the two pieces meeting there meet exactly, with no crack for a boat to find.
        /// </summary>
        public List<ShorePiece> Shoreline(float y, Vector3 waterAt)
        {
            var shore = new List<ShorePiece>();
            int faces = _tris.Count / 3;

            // Faces the water could lie against: looking up, not underground, and dipping under
            // the surface somewhere. The one the water is found in first is wholly under it,
            // nearest the place it was said to be.
            var holds    = new bool[faces];
            int seed     = -1;
            float seedSq = float.MaxValue;

            for (int f = 0; f < faces; f++)
            {
                int t = f * 3;
                if (UnderGround(_labels[f]) || _norms[_tris[t]].y <= ShoreFacesUp) continue;

                Vector3 p0 = _verts[_tris[t]], p1 = _verts[_tris[t + 1]], p2 = _verts[_tris[t + 2]];
                if (Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y)) >= y) continue;
                holds[f] = true;

                if (Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y)) >= y) continue;

                Vector3 mid = (p0 + p1 + p2) / 3f - waterAt;
                float   sq  = mid.x * mid.x + mid.z * mid.z;
                if (sq < seedSq) { seedSq = sq; seed = f; }
            }

            if (seed < 0) return shore;

            // Which of those faces meet at each corner under the water. A mouth's patch is
            // worked out apart from the bowl it opens into, so a corner the two share can differ
            // in its last digits — they are matched by where they lie, not by the exact number.
            var meet = new Dictionary<Vector3Int, List<int>>();
            for (int f = 0; f < faces; f++)
            {
                if (!holds[f]) continue;
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = _verts[_tris[f * 3 + k]];
                    if (p.y >= y) continue;

                    var cell = ShoreCell(p);
                    if (!meet.TryGetValue(cell, out var list)) meet[cell] = list = new List<int>();
                    list.Add(f);
                }
            }

            var wet  = new bool[faces];
            var next = new Queue<int>();
            wet[seed] = true;
            next.Enqueue(seed);

            while (next.Count > 0)
            {
                int f = next.Dequeue();
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = _verts[_tris[f * 3 + k]];
                    if (p.y >= y) continue;

                    // The cells round it too, so two corners either side of a cell's edge
                    // still find each other.
                    var cell = ShoreCell(p);
                    for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!meet.TryGetValue(cell + new Vector3Int(dx, dy, dz), out var list)) continue;
                        foreach (int g in list)
                            if (!wet[g]) { wet[g] = true; next.Enqueue(g); }
                    }
                }
            }

            var cut = new List<Vector3>(3);
            for (int f = 0; f < faces; f++)
            {
                if (!wet[f]) continue;

                int     t = f * 3;
                Vector3 n = _norms[_tris[t]];

                cut.Clear();
                for (int k = 0; k < 3; k++)
                {
                    Vector3 p = _verts[_tris[t + k]];
                    Vector3 q = _verts[_tris[t + (k + 1) % 3]];

                    // Lying exactly at the water's height counts as above it, on every face
                    // alike, so a corner there is crossed once rather than twice or never.
                    bool pUp = p.y >= y, qUp = q.y >= y;
                    if (pUp == qUp) continue;

                    Vector3 lo = pUp ? q : p;
                    Vector3 hi = pUp ? p : q;
                    float   u  = (y - lo.y) / (hi.y - lo.y);

                    cut.Add(new Vector3(lo.x + (hi.x - lo.x) * u, 0f, lo.z + (hi.z - lo.z) * u));
                }

                if (cut.Count != 2 || (cut[1] - cut[0]).sqrMagnitude < 1e-12f) continue;

                // A face that looks up leans the way its slope runs down — into the water.
                shore.Add(new ShorePiece { a = cut[0], c = cut[1], water = new Vector3(n.x, 0f, n.z) });
            }

            return shore;
        }

        // Projected off whichever axis the face points along most — keeps the marble
        // texture roughly the same scale on the rim, the walls and the channel.
        private static Vector2 PlanarUV(Vector3 p, Vector3 n)
        {
            Vector3 a = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            if (a.y >= a.x && a.y >= a.z) return new Vector2(p.x, p.z);
            if (a.x >= a.z)               return new Vector2(p.z, p.y);
            return new Vector2(p.x, p.y);
        }

        // ══════════════════════════════════════════════════════════
        // SEAM SHADING
        // ══════════════════════════════════════════════════════════
        //
        // What the run shader draws its dark lines along. A SEAM is a hard corner of the
        // finished piece: the rim top folding down into the channel, the rim top folding over
        // into the outer wall, the wall standing on the underside, and the open ends where one
        // generated piece butts onto the next. The gentle facets the channel floor is cut into
        // are NOT seams — they are one curved surface described in flats, and a line drawn down
        // each of them would read as a mistake.
        //
        // Every corner carries how far it lies from the THREE nearest seams around it, and the
        // shader takes the smallest of the three. Three rather than one is what lets a single
        // face be shaded from both of the seams it lies between: the rim top is one strip with a
        // seam down each side of it, and the outer wall is one quad from the rim top all the way
        // down to the underside. A single distance per corner could only ramp from one end of
        // either to the other; three of them meet in the middle instead, which is what puts a
        // line on both edges of the rim and both ends of the wall with the middle left alone.
        //
        // WHICH three, though, is settled per CORNER and not per face: each of a face's three
        // corners brings the seam nearest to it, and those are the three the face carries. That
        // is what stops the shading breaking. A corner's nearest seam is the nearest thing there
        // is to it, so no other slot can come out smaller — and every face meeting at that
        // corner therefore draws the same number on it, whatever else it happens to be carrying.
        // Deciding it per face instead is what used to break: the ring of faces around one face
        // is not the ring around the face beside it, so the two answered about the corner they
        // shared from different lists and drew a hard edge down the middle of a smooth surface.
        //
        // Where two corners bring the same seam there is a slot going spare, and it is filled
        // with the next seam nearest the face — a seam can cross the middle of a face without
        // being the closest thing to any of its corners, and it still has to draw on it.
        //
        // Distances are to the STRETCH of a seam rather than to the endless line it lies on. A
        // line carries on past both ends of its seam and inks whatever stands beyond it, which
        // on a pool — where every seam is a chord — means cutting a band back across the bowl.
        //
        // A slot with no seam to fill it carries NoSeam, so it never wins that smallest-of-three
        // and the shading simply runs out where the faces around a seam do.
        //
        // The fourth number is how far the corner sits OFF the rim top — zero on the rim, and
        // negative everywhere under it. That is what the waterline shading is placed off: the
        // water lies a fixed distance beneath the rim, so a river that climbs carries its water
        // up with it and a height measured off the world would drift away from it.
        /// <summary>
        /// What the finished piece knows about itself: which corners are really the same point,
        /// which of its folds are seams, which faces stand around each point, and how far off
        /// the rim top each point sits.
        ///
        /// Worked out once and handed to all three of the passes that read it — the seam
        /// shading, the face kinds and the smoothing. They have to agree: a fold the shading
        /// draws a line along is exactly a fold the smoothing has to leave hard, and two passes
        /// answering that separately would eventually disagree about one of them.
        /// </summary>
        private class Topology
        {
            public readonly int                        Faces;
            public readonly int[]                      Id;      // corner -> the point it really is
            public readonly List<Vector3>              Point;
            public readonly float[]                    OffRim;  // per point, off the rim top
            public readonly Dictionary<long, SideFold> Folds;
            public readonly Dictionary<int, List<int>> Around;  // point -> the faces meeting there

            public Topology(MeshBuild b)
            {
                Faces = b._tris.Count / 3;

                // Faces are built with their own copies of every corner, so the same point in
                // space arrives many times over. Round them onto a millimetre grid to find the
                // ones that are really the same point — a millimetre is far below anything the
                // section has in it, and coarse enough that two faces meeting exactly still
                // land together after the arithmetic that placed them took different routes.
                var welded = new Dictionary<Vector3Int, int>(b._verts.Count);
                Id    = new int[b._verts.Count];
                Point = new List<Vector3>();
                for (int i = 0; i < b._verts.Count; i++)
                {
                    Vector3 p = b._verts[i];
                    var     k = new Vector3Int(Mathf.RoundToInt(p.x * 1000f),
                                               Mathf.RoundToInt(p.y * 1000f),
                                               Mathf.RoundToInt(p.z * 1000f));
                    if (!welded.TryGetValue(k, out int w))
                    {
                        w = Point.Count;
                        welded.Add(k, w);
                        Point.Add(p);
                    }
                    Id[i] = w;
                }

                // Which sides are seams. There are three ways to be one, and a side is a seam if
                // it is any of them.
                //
                // ONE FACE ONLY — an open end of the piece, where a run butts onto the patch
                // that carries it on. Always a seam; it is a real edge of the mesh.
                //
                // A HARD TURN — the two faces fold away from each other by more than SeamAngle.
                // That is the rim over the outer wall, the wall onto the underside, and, on a
                // river and on the ring channel of a roundabout, the rim down into the channel.
                //
                // THE END OF THE FLAT LIP — one face is level and the other is not. The rim is a
                // flat lip laid round every piece, and where that lip ends is a corner however
                // gently the ground beyond it falls away. It has to be said separately because an
                // open bowl is the run's channel spread over the WHOLE pool rather than over a
                // channel's width, so it leaves the rim at a shallow angle a turn test cannot
                // tell from the bowl's own faceting — and that edge is exactly the line a pool is
                // drawn along.
                //
                // Level means level WITH THE WORLD, so it is only asked of a piece whose lip
                // really is flat in the world — a pool, a tower, an outpost. A run's lip rides
                // its sweep: where the river climbs, the lip climbs with it and tilts off flat
                // by however steeply it is rising. The rise is never even, so along any run the
                // tilt wanders back and forth across the threshold, and every crossing put a
                // line straight across the rim in the middle of a stretch with no corner in it.
                // A run has no need of the test either — its channel is cut to a width, so it
                // leaves the lip at a real corner the turn test sees.
                //
                // Nor does a pool with a rounded rim. Its lip rolls into the bowl and over to the
                // wall on a curve, so there is no corner where it ends: "level" only says which
                // facets of that curve happen to be within a degree of flat, and the line between
                // them and the rest wanders through the faces.
                //
                // A CHANGE OF PART — the two faces were built as different parts of the piece (a
                // tower's base, ramp and second base). A steep ramp turns off the tier below by
                // less than SeamAngle, but the join is still a corner the piece was built with.
                //
                // Level against not-level only counts where the two faces really turn — at least
                // LipEndTurn. Two faces lying all but flat either side of the line are one surface.
                //
                // A face whose corners weld onto fewer than three points is left out altogether.
                float cosLimit   = Mathf.Cos(SeamAngle * Mathf.Deg2Rad);
                float cosLipEnd  = Mathf.Cos(LipEndTurn * Mathf.Deg2Rad);
                bool  flatLip  = (b._rimLine == null || b._rimLine.Count == 0) && !b.RoundedRim;
                Folds          = new Dictionary<long, SideFold>(b._tris.Count);

                for (int t = 0; t < Faces; t++)
                {
                    // A sliver whose corners land on one point once welded has no sides worth the
                    // name. Left in, the side it folds onto itself is used by it alone, so it read
                    // as an open edge — a seam no longer than a point, drawn as a dark spot on a
                    // flat face — and its two other sides counted the same side twice over.
                    int w0 = Id[b._tris[t * 3]], w1 = Id[b._tris[t * 3 + 1]], w2 = Id[b._tris[t * 3 + 2]];
                    if (w0 == w1 || w1 == w2 || w2 == w0) continue;

                    Vector3 n     = b._norms[b._tris[t * 3]];
                    bool    level = flatLip && n.y > LevelFace;
                    for (int e = 0; e < 3; e++)
                    {
                        long key = SideKey(Id[b._tris[t * 3 + e]],
                                           Id[b._tris[t * 3 + (e + 1) % 3]]);
                        if (Folds.TryGetValue(key, out SideFold fold))
                        {
                            fold.count++;
                            float cosTurn = Vector3.Dot(fold.normal, n);
                            if (cosTurn < cosLimit)                         fold.sharp = true;
                            if (fold.level != level && cosTurn < cosLipEnd) fold.sharp = true;
                            if (b._parts[fold.first] != b._parts[t])        fold.sharp = true;
                            fold.second = t;
                            Folds[key]  = fold;
                        }
                        else
                        {
                            Folds.Add(key, new SideFold
                            {
                                count = 1, normal = n, level = level, sharp = false,
                                first = t, second = -1,
                            });
                        }
                    }
                }

                // Which faces meet at each point, so a face can be handed the seams of everything
                // standing around it and not just the ones it happens to own.
                Around = new Dictionary<int, List<int>>(Point.Count);
                for (int t = 0; t < Faces; t++)
                for (int e = 0; e < 3; e++)
                {
                    int w = Id[b._tris[t * 3 + e]];
                    if (!Around.TryGetValue(w, out List<int> list))
                    {
                        list = new List<int>(6);
                        Around.Add(w, list);
                    }
                    if (list.Count == 0 || list[list.Count - 1] != t) list.Add(t);
                }

                // How far off the rim top each point sits, worked out once per point rather than
                // once per copy of it.
                OffRim = new float[Point.Count];
                for (int i = 0; i < Point.Count; i++)
                    OffRim[i] = Point[i].y - b.RimTopAt(Point[i]);
            }
        }

        /// <summary>
        /// Every seam in the piece, gathered once. A face used to be handed only the seams of the
        /// faces standing around it, which is what left the shading breaking: the ring of faces
        /// around one face is not the ring around the face beside it, so two faces meeting at a
        /// corner were answering about that corner from different lists and drawing two
        /// different answers on the one point.
        /// </summary>
        /// <param name="seamOf">Which seam runs along a side, for the sides that are seams.
        /// A face looks its own three sides up in here, so that a fold is always shaded from
        /// the seam lying along it — see <see cref="SeamShading"/>.</param>
        private static List<SeamEdge> Seams(Topology mesh, out Dictionary<long, int> seamOf)
        {
            var seam = new List<SeamEdge>(mesh.Folds.Count);
            seamOf   = new Dictionary<long, int>(mesh.Folds.Count);
            foreach (var pair in mesh.Folds)
            {
                SideFold fold = pair.Value;
                if (fold.count > 1 && !fold.sharp) continue;
                seamOf.Add(pair.Key, seam.Count);
                int p1 = (int)(pair.Key >> 32), p2 = (int)(pair.Key & 0xFFFFFFFFL);
                seam.Add(new SeamEdge
                {
                    on1 = mesh.Point[p1],
                    on2 = mesh.Point[p2],
                    p1  = p1,
                    p2  = p2,
                });
            }
            return seam;
        }

        /// <summary>
        /// The seam nearest each POINT of the piece, and how far off it is, worked out for the
        /// point itself rather than for any of the faces meeting there. That is what makes the
        /// shading join up: whichever face asks about a corner, the nearest seam to it is the
        /// same seam, so the smallest of the three comes out the same on both sides of every fold.
        /// </summary>
        private static void NearestSeams(Topology mesh, List<SeamEdge> seam,
                                         out int[] closest, out float[] distance)
        {
            closest  = new int[mesh.Point.Count];
            distance = new float[mesh.Point.Count];
            for (int i = 0; i < mesh.Point.Count; i++)
            {
                float best = seam.Count == 0 ? 0f : float.MaxValue;
                for (int k = 0; k < seam.Count; k++)
                {
                    float d = SeamDistance(seam[k], mesh.Point[i]);
                    if (d < best) { best = d; closest[i] = k; }
                }
                distance[i] = best;
            }
        }

        /// <param name="slots">When given (three per face), filled with which seam each face
        /// carries in each slot, -1 for none — see <see cref="StoneSurfaces.Slots"/>.</param>
        private List<Vector4> SeamShading(Topology mesh, List<SeamEdge> seam,
                                          Dictionary<long, int> seamOf,
                                          int[] closest, float[] distance,
                                          int[] slots = null)
        {
            int faces   = mesh.Faces;
            var shading = new List<Vector4>(_verts.Count);
            for (int i = 0; i < _verts.Count; i++) shading.Add(Vector4.zero);
            if (faces == 0 || seam.Count == 0) return shading;

            int[]   id     = mesh.Id;
            float[] offRim = mesh.OffRim;

            var keep = new int[3];
            var own  = new int[3];

            for (int t = 0; t < faces; t++)
            {
                int     ia = _tris[t * 3], ib = _tris[t * 3 + 1], ic = _tris[t * 3 + 2];
                Vector3 a  = _verts[ia], b = _verts[ib], c = _verts[ic];

                // Which of the face's own three SIDES are seams. A fold has to be shaded from
                // the seam lying along it, and that is not something the corners can be trusted
                // to bring on their own — see below.
                int owned = 0;
                for (int e = 0; e < 3; e++)
                {
                    long side = SideKey(id[_tris[t * 3 + e]],
                                        id[_tris[t * 3 + (e + 1) % 3]]);
                    if (seamOf.TryGetValue(side, out int s)) own[owned++] = s;
                }

                // A face carries the seam nearest each of its own three corners. Three corners,
                // three slots — and because a corner's own nearest seam is always among them,
                // no other slot can ever undercut it, which is exactly why the two faces either
                // side of a fold cannot disagree about the corners they share.
                //
                // Where a corner stands on a side of its own face that is a seam, THAT is the
                // seam it carries. A seam is a stretch between two points, so a line of them
                // runs end to end and a corner along it lies on two at once — nothing at all
                // from either, and nothing to choose between them. Left to pick, the two
                // corners of a side would as readily take the seam butting onto each end as the
                // one running along between them, and a side shaded from its two neighbours
                // instead of from itself is measured out from its ends rather than along its
                // length: the dark runs in from both corners and gives out half a side's length
                // in, leaving the line broken in the middle of a fold that is dead straight.
                // Swapping in the side's own seam costs the corner nothing — it is at the same
                // nothing from it — and hands the face the one seam it certainly has to draw.
                int n = 0;
                for (int e = 0; e < 3; e++)
                {
                    int   point = id[_tris[t * 3 + e]];
                    int   k     = closest[point];
                    float near  = distance[point] + SeamTie;
                    for (int i = 0; i < owned; i++)
                        if (SeamDistance(seam[own[i]], _verts[_tris[t * 3 + e]]) <= near)
                        {
                            k = own[i];
                            break;
                        }

                    bool held = false;
                    for (int i = 0; i < n && !held; i++) held = keep[i] == k;
                    if (!held) keep[n++] = k;
                }

                // Any side of the face still without a slot takes one before anything further
                // off does. A sliver with a seam down all three of its sides has corners at
                // nothing from more seams than it has slots for, and the ones it has to draw
                // are its own.
                for (int i = 0; i < owned && n < 3; i++)
                {
                    bool held = false;
                    for (int j = 0; j < n && !held; j++) held = keep[j] == own[i];
                    if (!held) keep[n++] = own[i];
                }

                // Corners sharing a nearest seam leave slots going spare. Fill them with the
                // next seams nearest the face, so a seam crossing the middle of a face still
                // draws on it even though no corner of it was the closest thing around.
                if (n < 3)
                {
                    // The two nearest of what is left, found in one pass over the seams rather
                    // than one pass per slot — this runs for nearly every face of every piece.
                    int   brought = n;
                    int   first = -1, second = -1;
                    float near1 = float.MaxValue, near2 = float.MaxValue;

                    for (int k = 0; k < seam.Count; k++)
                    {
                        bool held = false;
                        for (int i = 0; i < brought && !held; i++) held = keep[i] == k;
                        if (held) continue;

                        float d = Mathf.Min(SeamDistance(seam[k], a),
                                  Mathf.Min(SeamDistance(seam[k], b), SeamDistance(seam[k], c)));

                        if      (d < near1) { near2 = near1; second = first;
                                              near1 = d;     first  = k; }
                        else if (d < near2) { near2 = d;     second = k; }
                    }

                    if (n < 3 && first  >= 0) keep[n++] = first;
                    if (n < 3 && second >= 0) keep[n++] = second;
                }

                shading[ia] = CornerShading(seam, keep, n, a, offRim[id[ia]]);
                shading[ib] = CornerShading(seam, keep, n, b, offRim[id[ib]]);
                shading[ic] = CornerShading(seam, keep, n, c, offRim[id[ic]]);

                if (slots != null)
                    for (int i = 0; i < 3; i++) slots[t * 3 + i] = i < n ? keep[i] : -1;
            }

            return shading;
        }

        /// <summary>How far one corner stands from each of the seams its face carries, with any
        /// slot left over holding NoSeam so it never wins the smallest of the three.</summary>
        private static Vector4 CornerShading(
            List<SeamEdge> seam, int[] keep, int n, Vector3 p, float offRim)
        {
            return new Vector4(
                n > 0 ? SeamDistance(seam[keep[0]], p) : NoSeam,
                n > 1 ? SeamDistance(seam[keep[1]], p) : NoSeam,
                n > 2 ? SeamDistance(seam[keep[2]], p) : NoSeam,
                offRim);
        }

        // ══════════════════════════════════════════════════════════
        // FACE KINDS
        // ══════════════════════════════════════════════════════════
        //
        // Which part of the run every face belongs to, for the shader to pick the stone's colour
        // off. Three answers: the OUTER faces the piece shows the world, the RIM lip laid flat
        // round the top, and the INNER faces of the channel the water runs down.
        //
        // Two questions settle it. Does the face look upward at all? Only the channel does — the
        // outer walls and the end caps stand exactly vertical, the underside faces straight down
        // — so anything that does not is outer. And of the ones that do, is the WHOLE face still
        // up at the rim top? Then it is the lip. The whole of it, because the topmost facet of
        // the channel starts at the rim and drops away from it, and a face with one corner on the
        // rim and the rest below is the wall under the lip rather than the lip itself.
        //
        // UV2.y carries the width of the surface the face belongs to — see SurfaceWidths.
        private List<Vector4> FaceKinds(Topology mesh, float[] widths)
        {
            var kinds = new List<Vector4>(_verts.Count);
            for (int i = 0; i < _verts.Count; i++) kinds.Add(Vector4.zero);

            for (int t = 0; t < mesh.Faces; t++)
            {
                Vector3 n = _norms[_tris[t * 3]];

                float lowest = float.MaxValue;
                for (int e = 0; e < 3; e++)
                    lowest = Mathf.Min(lowest, mesh.OffRim[mesh.Id[_tris[t * 3 + e]]]);

                float kind = n.y <= UpwardFace     ? FaceOuter
                           : lowest > -_rimBand    ? FaceRim
                                                   : FaceInner;

                // A piece with a lip of its own reads the lip off that height instead: level with
                // it is the lip, below it is the inside, and anything standing up ABOVE it — a
                // tower on an outpost — is part of what the piece shows the world.
                if (_lipY.HasValue && n.y > UpwardFace)
                {
                    float low = float.MaxValue, high = float.MinValue;
                    for (int e = 0; e < 3; e++)
                    {
                        float y = mesh.Point[mesh.Id[_tris[t * 3 + e]]].y - _lipY.Value;
                        low  = Mathf.Min(low, y);
                        high = Mathf.Max(high, y);
                    }

                    kind = high > _rimBand ? FaceOuter
                         : low > -_rimBand ? FaceRim
                                           : FaceInner;
                }

                // Whether the kind is one of the run's own three, looked up live in the shader
                // through the River Runs choices, or a stone type taken exactly as it is.
                bool runPart = _runPiece;

                // A kind the caller fixed for this face wins over anything worked out above. A
                // negative one is a run part fixed on the face — see RunPart.
                if      (_fixedKinds[t] > 0f) { kind = _fixedKinds[t];  runPart = false; }
                else if (_fixedKinds[t] < 0f) { kind = -_fixedKinds[t]; runPart = true;  }

                // A run piece with stones of its own swaps the run's outer, rim or inner for the
                // stone it was given for that part.
                if (runPart && OwnKinds.HasValue)
                {
                    float own = kind == FaceOuter ? OwnKinds.Value.x
                              : kind == FaceRim   ? OwnKinds.Value.y
                                                  : OwnKinds.Value.z;
                    if (own > 0f) { kind = own; runPart = false; }
                }

                // FaceMark in w says the kind in x is a real one. A channel the mesh does not
                // have does not arrive at the shader as zero — it comes through carrying
                // whatever was left in the stream, which on these pieces is the seam data, and
                // metres-to-the-nearest-seam rounds to 1, 2 and 3 as readily as a kind does. The
                // mark is what a run that has not been rebuilt cannot accidentally produce.
                //
                // z marks a run part: 1 says x is the run's outer, rim or inner, 0 a stone type.
                // 2 on top says the piece moves and its pattern is laid off its own position —
                // see FollowsObject. 4 times a TowerScalePart on top says it is a lollipop tower's
                // orb or stem, for that part's Scale Override.
                //
                // The mark carries the face's Designation on top of it — 1 + the Designation — so
                // the shader can look up that Designation's Scale. None adds nothing, which is the
                // plain mark a piece built before Designations were baked carries.
                var carried = new Vector4(kind, widths[t],
                                          (runPart ? 1f : 0f) + (FollowsObject ? FollowsObjectMark : 0f) +
                                          (float)_towerParts[t] * TowerPartMark,
                                          FaceMark + (float)_designations[t]);
                for (int e = 0; e < 3; e++) kinds[_tris[t * 3 + e]] = carried;
            }

            return kinds;
        }

        // ══════════════════════════════════════════════════════════
        // SMOOTHING
        // ══════════════════════════════════════════════════════════
        //
        // Every face is built with its own copies of its corners, so the piece comes out of the
        // sweep completely hard-edged. That is right at the seams and wrong everywhere else: the
        // channel is one curved surface cut into flats, and the outer wall is a straight wall
        // that facets its way round every bend the river takes. Left hard, both of them read as
        // a run of separate panels rather than as stone.
        //
        // So the normals are averaged across every fold that is NOT a seam, and left alone across
        // every fold that is. Which is why this reads the same folds the shading does: the lines
        // the run is drawn along and the corners it is allowed to be hard at have to be the same
        // list, or a seam would be smoothed away from under its own line.
        //
        // The rim is untouched by all of this. It is dead flat, and the lip meeting anything at
        // all is one of the three ways of being a seam, so nothing it touches ever averages into
        // it — the lip keeps its own crisp corners while the wall and the channel go smooth.
        /// <summary>
        /// Which faces are one surface: everything reachable through folds that are not seams.
        /// One entry per face, the same number for every face of the same surface.
        /// </summary>
        private static int[] Surfaces(Topology mesh)
        {
            var group = new int[mesh.Faces];
            for (int i = 0; i < mesh.Faces; i++) group[i] = i;

            int Root(int face)
            {
                while (group[face] != face)
                {
                    group[face] = group[group[face]];
                    face        = group[face];
                }
                return face;
            }

            foreach (SideFold fold in mesh.Folds.Values)
            {
                // Two faces exactly, folding gently. One face is an open edge and three is a mesh
                // that has folded back on itself — neither is a surface running on.
                if (fold.count != 2 || fold.sharp || fold.second < 0) continue;

                int a = Root(fold.first), b = Root(fold.second);
                if (a != b) group[a] = b;
            }

            var surface = new int[mesh.Faces];
            for (int i = 0; i < mesh.Faces; i++) surface[i] = Root(i);
            return surface;
        }

        // ══════════════════════════════════════════════════════════
        // SURFACE WIDTHS
        // ══════════════════════════════════════════════════════════
        //
        // What the seam extent is a percentage of. The width of a surface is how far across it
        // is between the seams bounding it — a rim strip's width, a wall's height, a channel's
        // width bank to bank, a tower stem's height — so one percentage shades a wide river and
        // a thin one, a tall wall and a short one, each in proportion to itself.
        //
        // Measured as twice the deepest any part of the surface lies from its nearest seam: the
        // middle of a strip is half its width from either edge. Sampled at every corner, and at
        // the middle of each face's longest side — a wall or a rim built as one quad from edge to
        // edge has every corner ON a seam, and the diagonal it is split along crosses its middle.
        private float[] SurfaceWidths(Topology mesh, int[] surface, List<SeamEdge> seam,
                                      float[] pointToSeam)
        {
            var widths = new float[mesh.Faces];
            if (seam.Count == 0) return widths;

            var deepest = new Dictionary<int, float>();
            for (int t = 0; t < mesh.Faces; t++)
            {
                int     ia = _tris[t * 3], ib = _tris[t * 3 + 1], ic = _tris[t * 3 + 2];
                Vector3 a  = _verts[ia],   b  = _verts[ib],       c  = _verts[ic];

                float far = Mathf.Max(pointToSeam[mesh.Id[ia]],
                            Mathf.Max(pointToSeam[mesh.Id[ib]], pointToSeam[mesh.Id[ic]]));

                float ab = (b - a).sqrMagnitude, bc = (c - b).sqrMagnitude, ca = (a - c).sqrMagnitude;
                Vector3 mid = ab >= bc && ab >= ca ? (a + b) * 0.5f
                            : bc >= ca             ? (b + c) * 0.5f
                                                   : (c + a) * 0.5f;

                float best = float.MaxValue;
                for (int k = 0; k < seam.Count; k++)
                    best = Mathf.Min(best, SeamDistance(seam[k], mid));
                far = Mathf.Max(far, best);

                deepest.TryGetValue(surface[t], out float held);
                if (far > held) deepest[surface[t]] = far;
            }

            for (int t = 0; t < mesh.Faces; t++)
                widths[t] = deepest.TryGetValue(surface[t], out float d) ? d * 2f : 0f;
            return widths;
        }

        private List<Vector3> SmoothedNormals(Topology mesh, int[] surfaceOf)
        {
            int Surface(int face) => surfaceOf[face];

            // One normal per point per surface, so a point standing on a seam still holds a
            // separate normal for each side of it. Weighted by the angle the face turns through
            // at that corner, so a quad split into two triangles does not count double along the
            // diagonal it was split on.
            var gathered = new Dictionary<long, Vector3>(_verts.Count);
            for (int t = 0; t < mesh.Faces; t++)
            {
                int     surface = Surface(t);
                Vector3 n       = _norms[_tris[t * 3]];

                for (int e = 0; e < 3; e++)
                {
                    int     i = _tris[t * 3 + e];
                    Vector3 p = _verts[i];
                    Vector3 u = _verts[_tris[t * 3 + (e + 1) % 3]] - p;
                    Vector3 v = _verts[_tris[t * 3 + (e + 2) % 3]] - p;

                    long key = ((long)mesh.Id[i] << 32) | (uint)surface;
                    gathered.TryGetValue(key, out Vector3 sum);
                    gathered[key] = sum + n * Vector3.Angle(u, v);
                }
            }

            var smoothed = new List<Vector3>(_norms);
            for (int t = 0; t < mesh.Faces; t++)
            {
                int surface = Surface(t);
                for (int e = 0; e < 3; e++)
                {
                    int     i   = _tris[t * 3 + e];
                    Vector3 sum = gathered[((long)mesh.Id[i] << 32) | (uint)surface];

                    // Faces meeting back to back cancel each other out. Nothing here builds that,
                    // but a normal of no length would be a hole in the lighting rather than a
                    // wrong answer, so the face's own is kept instead.
                    smoothed[i] = sum.sqrMagnitude > 1e-12f ? sum.normalized : _norms[i];
                }
            }

            return smoothed;
        }

        private struct SideFold
        {
            public int     count;
            public Vector3 normal;
            public bool    level;   // the first face of the fold lies flat — part of the rim lip
            public bool    sharp;

            /// <summary>The two faces the fold is between — the second is -1 while only one has
            /// been seen. What the smoothing walks along to find the faces that are one
            /// surface.</summary>
            public int     first, second;
        }

        /// <summary>One seam of the finished piece — the stretch of it between two points.</summary>
        private struct SeamEdge
        {
            public Vector3 on1, on2;
            public int     p1, p2;    // the welded points it runs between
        }

        /// <summary>
        /// The seams gathered into LINES: each one the seams running on end to end through points
        /// where only the two of them meet, without turning by more than SeamLineTurn. A corner, a
        /// T or a sharp turn ends a line. Each comes back as its welded points in order and the
        /// seams along it.
        /// </summary>
        private static List<(List<int> points, List<int> seams)> SeamChains(Topology mesh, List<SeamEdge> seam)
        {
            var at = new Dictionary<int, List<int>>();
            void Meet(int point, int k)
            {
                if (!at.TryGetValue(point, out List<int> list)) at.Add(point, list = new List<int>(2));
                list.Add(k);
            }
            for (int k = 0; k < seam.Count; k++) { Meet(seam[k].p1, k); Meet(seam[k].p2, k); }

            float cosTurn = Mathf.Cos(SeamLineTurn * Mathf.Deg2Rad);
            var   used    = new bool[seam.Count];

            // Carries a line on from its last point for as long as it runs on.
            void Walk(List<int> points, List<int> along)
            {
                while (true)
                {
                    int       q    = points[points.Count - 1];
                    List<int> here = at[q];
                    if (here.Count != 2) return;

                    int next = here[0] == along[along.Count - 1] ? here[1] : here[0];
                    if (used[next]) return;

                    int     r    = seam[next].p1 == q ? seam[next].p2 : seam[next].p1;
                    Vector3 into = mesh.Point[q] - mesh.Point[points[points.Count - 2]];
                    Vector3 on   = mesh.Point[r] - mesh.Point[q];
                    if (Vector3.Dot(into.normalized, on.normalized) < cosTurn) return;

                    used[next] = true;
                    points.Add(r);
                    along.Add(next);
                }
            }

            var chains = new List<(List<int>, List<int>)>();
            for (int k = 0; k < seam.Count; k++)
            {
                if (used[k]) continue;
                used[k] = true;

                var ahead       = new List<int> { seam[k].p1, seam[k].p2 };
                var aheadSeams  = new List<int> { k };
                Walk(ahead, aheadSeams);

                var behind      = new List<int> { seam[k].p2, seam[k].p1 };
                var behindSeams = new List<int> { k };
                Walk(behind, behindSeams);

                // Behind, turned round, then ahead — seam k is in both, so it is taken once.
                var points = new List<int>(behind.Count + ahead.Count);
                for (int i = behind.Count - 1; i >= 2; i--) points.Add(behind[i]);
                points.AddRange(ahead);

                var seams = new List<int>(behindSeams.Count + aheadSeams.Count);
                for (int i = behindSeams.Count - 1; i >= 1; i--) seams.Add(behindSeams[i]);
                seams.AddRange(aheadSeams);

                chains.Add((points, seams));
            }
            return chains;
        }

        /// <summary>
        /// The seams left drawn once <see cref="SeamLines"/> has had its say: every line handed
        /// over, and the seams along any line it removes left out. <paramref name="drawnOf"/> is
        /// <see cref="Seams"/>' side lookup for what is left.
        /// </summary>
        private List<SeamEdge> DrawnSeams(Topology mesh, List<SeamEdge> seam, out Dictionary<long, int> drawnOf)
        {
            var chains = SeamChains(mesh, seam);
            var lines  = new List<Vector3[]>(chains.Count);
            foreach (var (points, _) in chains)
            {
                var line = new Vector3[points.Count];
                for (int i = 0; i < points.Count; i++) line[i] = mesh.Point[points[i]];
                lines.Add(line);
            }

            bool[] removed = SeamLines.Remove?.Invoke(lines);
            var    gone    = new bool[seam.Count];
            for (int c = 0; c < chains.Count; c++)
            {
                bool off = removed != null && c < removed.Length && removed[c];
                SeamLines.Lines.Add(lines[c]);
                SeamLines.Removed.Add(off);
                if (off) foreach (int k in chains[c].seams) gone[k] = true;
            }

            var drawn = new List<SeamEdge>(seam.Count);
            drawnOf   = new Dictionary<long, int>(seam.Count);
            for (int k = 0; k < seam.Count; k++)
            {
                if (gone[k]) continue;
                drawnOf.Add(SideKey(seam[k].p1, seam[k].p2), drawn.Count);
                drawn.Add(seam[k]);
            }
            return drawn;
        }

        /// <summary>
        /// Seam shading for a piece whose every seam was removed: no seam anywhere, but still how
        /// far off the rim top each corner sits, so the waterline shading carries on. All zeros
        /// would read as "never baked" and switch the shading off altogether.
        /// </summary>
        private List<Vector4> NoSeamShading(Topology mesh)
        {
            var shading = new List<Vector4>(_verts.Count);
            for (int i = 0; i < _verts.Count; i++)
                shading.Add(new Vector4(NoSeam, NoSeam, NoSeam, mesh.OffRim[mesh.Id[i]]));
            return shading;
        }

        private static long SideKey(int a, int b)
        {
            int lo = a < b ? a : b, hi = a < b ? b : a;
            return ((long)lo << 32) | (uint)hi;
        }

        /// <summary>
        /// How far <paramref name="p"/> stands from the seam — from the STRETCH of it that is
        /// really there, not from the endless line it lies on. Measuring off the line let a
        /// seam draw on faces it ran nowhere near, because the line carried on out past both
        /// ends of the seam and swept across whatever stood beyond it. That showed up most on
        /// a pool, where every seam is a chord and its line cuts back across the bowl.
        /// </summary>
        private static float SeamDistance(SeamEdge seam, Vector3 p)
        {
            Vector3 along = seam.on2 - seam.on1;
            float   len2  = along.sqrMagnitude;
            if (len2 < 1e-12f) return Vector3.Distance(seam.on1, p);

            float t = Mathf.Clamp01(Vector3.Dot(p - seam.on1, along) / len2);
            return Vector3.Distance(seam.on1 + along * t, p);
        }

        /// <summary>
        /// The height of the rim top over this point. A run's rim rides its sweep, so the
        /// answer is the height of the nearest centre it was swept through, looked at from
        /// above; a pool holds its rim flat at zero and has no line to read.
        /// </summary>
        private float RimTopAt(Vector3 p)
        {
            var line = _rimLine != null && _rimLine.Count > 0 ? _rimLine : RimHeights;
            if (line == null || line.Count == 0) return _rimTopY;

            float best = float.MaxValue, y = 0f;
            for (int i = 0; i < line.Count; i++)
            {
                Vector3 c  = line[i];
                float   dx = c.x - p.x, dz = c.z - p.z;
                float   dd = dx * dx + dz * dz;
                if (dd < best) { best = dd; y = c.y; }
            }
            return y;
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (_verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(_verts);

            // Stone works out three things from the one reading of its folds: where its seams
            // run, which part of the run each face is, and which of its corners are allowed to
            // stay hard. Water asks for none of it — it has its own use for both spare channels.
            var stone = _shadeSeams && !_hasEdges && _tris.Count > 0 ? new Topology(this) : null;

            List<SeamEdge>        seams    = null;
            Dictionary<long, int> seamOf   = null;
            int[]                 surfaces = null, closest = null;
            float[]               toSeam   = null;
            // The seams actually drawn — all of them, unless the caller left some lines undrawn.
            // Only the drawing reads these: the smoothing and the surface widths go on reading
            // every seam, so a removed line keeps its hard corner and the fades either side of
            // it keep their widths.
            List<SeamEdge>        drawn       = null;
            Dictionary<long, int> drawnOf     = null;
            int[]                 drawnNear   = null;
            float[]               toDrawn     = null;
            if (stone != null)
            {
                seams    = Seams(stone, out seamOf);
                surfaces = Surfaces(stone);
                NearestSeams(stone, seams, out closest, out toSeam);

                drawn = seams; drawnOf = seamOf; drawnNear = closest; toDrawn = toSeam;
                if (SeamLines != null)
                {
                    drawn = DrawnSeams(stone, seams, out drawnOf);
                    if (drawn.Count != seams.Count) NearestSeams(stone, drawn, out drawnNear, out toDrawn);
                }
            }

            mesh.SetNormals(stone != null ? SmoothedNormals(stone, surfaces) : _norms);
            mesh.SetUVs(0, _uvs);

            // Which seam sits in which slot, for a caller that wants to know.
            int[] slots = null;
            if (stone != null && SurfaceInfo != null)
            {
                slots = new int[stone.Faces * 3];
                for (int i = 0; i < slots.Length; i++) slots[i] = -1;
            }

            if      (_hasEdges)   mesh.SetUVs(1, _edges);
            else if (stone != null)
                mesh.SetUVs(1, drawn.Count == 0 && seams.Count > 0
                                   ? NoSeamShading(stone)
                                   : SeamShading(stone, drawn, drawnOf, drawnNear, toDrawn, slots));
            float[] widths = stone != null ? SurfaceWidths(stone, surfaces, seams, toSeam) : null;
            if      (_hasFlows)   mesh.SetUVs(2, _flows);
            else if (stone != null)
                mesh.SetUVs(2, FaceKinds(stone, widths));
            if (_corners != null && _corners.Count == _verts.Count) mesh.SetUVs(3, _corners);
            if (stone != null && SurfaceInfo != null)
            {
                SurfaceInfo.Surface = surfaces;
                SurfaceInfo.Width   = widths;
                SurfaceInfo.Slots   = slots;

                SurfaceInfo.SeamFrom     = new Vector3[drawn.Count];
                SurfaceInfo.SeamTo       = new Vector3[drawn.Count];
                SurfaceInfo.SeamOpenFace = new int[drawn.Count];
                for (int k = 0; k < drawn.Count; k++)
                {
                    SurfaceInfo.SeamFrom[k] = drawn[k].on1;
                    SurfaceInfo.SeamTo[k]   = drawn[k].on2;
                    SurfaceInfo.SeamOpenFace[k] =
                        stone.Folds.TryGetValue(SideKey(drawn[k].p1, drawn[k].p2), out SideFold fold) && fold.count == 1
                            ? fold.first : -1;
                }
            }
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateBounds();
            PartLabels.Attach(mesh, _labels, _verts, _tris);
            return mesh;
        }
    }

    /// <summary>Ear clipping for the end caps — the outline is simple, but not convex.</summary>
    private static List<int> Triangulate(List<Vector2> loop)
    {
        var tris = new List<int>();
        int n = loop.Count;
        if (n < 3) return tris;

        bool ccw   = SignedArea(loop) > 0f;
        var  index = new List<int>(n);
        for (int i = 0; i < n; i++) index.Add(ccw ? i : n - 1 - i);

        int guard = n * n;
        while (index.Count > 3 && guard-- > 0)
        {
            bool clipped = false;
            for (int i = 0; i < index.Count; i++)
            {
                int ia = index[(i + index.Count - 1) % index.Count];
                int ib = index[i];
                int ic = index[(i + 1) % index.Count];

                Vector2 a = loop[ia], b = loop[ib], c = loop[ic];
                if (Cross(b - a, c - b) <= 0f) continue;              // reflex corner

                bool clean = true;
                foreach (int other in index)
                {
                    if (other == ia || other == ib || other == ic) continue;
                    if (InTriangle(loop[other], a, b, c)) { clean = false; break; }
                }
                if (!clean) continue;

                tris.Add(ia); tris.Add(ib); tris.Add(ic);
                index.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped) break;                                      // degenerate outline
        }
        if (index.Count == 3) { tris.Add(index[0]); tris.Add(index[1]); tris.Add(index[2]); }

        // Ear clipping ran counter-clockwise; hand the winding back the way it came in.
        if (!ccw)
        {
            for (int i = 0; i < tris.Count; i += 3)
            {
                int swap    = tris[i];
                tris[i]     = tris[i + 2];
                tris[i + 2] = swap;
            }
        }
        return tris;
    }

    private static float SignedArea(List<Vector2> loop)
    {
        float area = 0f;
        for (int i = 0; i < loop.Count; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
            area += a.x * b.y - b.x * a.y;
        }
        return area * 0.5f;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d0 = Cross(b - a, p - a);
        float d1 = Cross(c - b, p - b);
        float d2 = Cross(a - c, p - c);
        return d0 >= 0f && d1 >= 0f && d2 >= 0f;
    }
}
