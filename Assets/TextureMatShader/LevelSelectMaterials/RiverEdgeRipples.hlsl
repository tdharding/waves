// The lines drawn on the level select's water.
//
// There are two different waters out there and they are not the same shape, so they do not get
// the same lines. A RIVER is a channel with two banks, and its lines lie along those banks. A
// POOL is a bowl with a middle, and its lines are rings coming out of that middle. THE RIVER IS
// DRAWN HERE AND THE POOL IS NOT: a pool's water is handed straight over to PoolRings.hlsl at
// the gate below, and everything in this file after that gate belongs to rivers alone.
//
// A river reads the frame the mesh builder bakes into its surface, because its lines have to
// follow the channel round its bends. A pool reads NOTHING off its mesh but the fact that it is a
// pool and which mouth records are its own: its rings are measured in world space from the pool
// object's own origin and the shore those records describe, so however the pool's water happens
// to be cut into faces, the rings cannot tell.
//
// TWO MOVEMENTS ON A RIVER, and they are separate on purpose:
//   * Speed carries the LINES themselves — inward across the channel. Leave it at 0 and the
//     lines stand still.
//   * Distortion Speed carries the DISTORTION along the lines while they stand still. This is
//     the one the water is meant to read as, with Speed at 0.
// A pool is the same pair: Pool Speed carries its rings out from the middle, and Pool Distortion
// Speed spins its noise field round the pool's centre while the rings stand still.
//
// This is the same family of effects as the interior level's rock rings and wave bands, built the
// same way on purpose, so the two scenes read as the same water:
//   * a line is a WINDOW cut out of its cycle, not a sine, so widening one lights more of the
//     cycle without also brightening it;
//   * the phase is SUBTRACTED, which is what drifts the lines rather than pulsing them;
//   * the wander is a gradient noise field, a strength and a scale, like _RockRingDistort* —
//     each water has a SECOND one laid over the first, off its own strength, scale and speed,
//     which is dead at 0 and leaves the water as the one field made it;
//   * the WINDOW a line is cut with has its own Width per water — Width the river lines', Pool
//     Width the rings'. Strength and Softness are shared, so however differently the two are cut
//     they cannot drift apart in brightness or softness;
//   * the output is white by construction and floored at zero, so whatever it feeds, an Add can
//     only ever brighten. Turning Strength to 0 returns the water exactly to what it was.
// The top is deliberately left open: Strength above 1 keeps its overbright headroom for bloom.

#ifndef RIVER_EDGE_RIPPLES_INCLUDED
#define RIVER_EDGE_RIPPLES_INCLUDED

#define RIVER_RIPPLE_TWO_PI 6.28318530718

// A pool is a different shape of water and gets a different drawing, kept in its own file so
// nothing a river's lines do can reach a ring. See the gate below.
#include "PoolRings.hlsl"

// The boat's pool of light brightens the bands and ripples inside it (Water Lines Boost).
#include "LevelSelectBoatLight.hlsl"

// The Ripple Areas' normal is lit by the Level Select Light and darkened in its baked shadows.
// Both files are guarded, and the water graph's own Level Select Lighting and Level Select Shadow
// nodes include them too — whichever comes first declares the globals once.
#include "LevelSelectLighting.hlsl"
#include "LevelSelectShadow.hlsl"

// ── Globals ──────────────────────────────────────────────────────────────────
// Bare $Globals, not blackboard properties, exactly as the interior water's effects are. Nothing
// on disk remembers them: there is no entry in any material's property block, so a shader reimport
// or a scene reload leaves them at 0 until something puts them back. What puts them back is
// LevelSelectDesignerData.ApplyAesthetics, re-pushed EVERY FRAME — by LevelSelectDataController in
// play mode and by LevelSelectAestheticsPump out of it — which is what makes a reimport self-heal
// on the next tick instead of quietly emptying the rivers.
//
// The numbers themselves are authored in the Level Select River Tuner and kept on a
// LevelSelectRiverPreset, which the designer holds one of per world.

// Strength and Softness are shared by rivers and pools, so the two waters cannot drift apart.
// Width is the RIVER lines' — a pool's rings carry their own below.
float _RiverEdgeRippleStrength;   // peak whiteness of a line; 0 = the effect is gone
float _RiverEdgeRippleWidth;      // fraction of its cycle a river line fills
float _RiverEdgeRippleSoftness;   // 0 = a hard-edged line or ring; 1 = falls away from its centre

// Rivers.
float _RiverEdgeRippleSpacing;         // metres between one line and the next
float _RiverEdgeRippleSpeed;           // metres per second the LINES travel; 0 holds them still
float _RiverEdgeRippleReach;           // PERCENT of the river's width inward from a bank its lines carry
float _RiverEdgeRippleBevel;           // 0 = they ease away; 1 = they hold, then stop on a crease
float _RiverEdgeRippleDistortStrength; // in line-widths: 0.1 shifts a line by a tenth of a spacing
float _RiverEdgeRippleDistortScale;    // frequency of that noise field
float _RiverEdgeRippleDistortSpeed;    // metres per second the distortion travels down a channel
float _RiverEdgeRippleFlowSpace;       // 1 = the field travels along the lines; 0 = pinned to world
float _RiverEdgeRippleSecondDistortStrength; // a SECOND wander over the first, also in line-widths; 0 = off
float _RiverEdgeRippleSecondDistortScale;    // frequency of that second field
float _RiverEdgeRippleSecondDistortSpeed;    // metres per second the second wander travels down a channel

// Pools.
float _RiverEdgeRipplePoolSpacing;         // metres between one ring and the next
float _RiverEdgeRipplePoolReach;           // metres inward from the pool's waterline rings carry
float _RiverEdgeRipplePoolSpeed;           // metres per second the rings travel outward
float _RiverEdgeRipplePoolDistortStrength; // in ring-widths
float _RiverEdgeRipplePoolDistortScale;    // world-space frequency of that noise field
float _RiverEdgeRipplePoolDistortSpeed;    // turns per second the field spins round the centre
float _RiverEdgeRipplePoolWidth;           // fraction of its cycle a ring fills — the rings' own
float _RiverEdgeRipplePoolSecondDistortStrength; // a SECOND wander over the first, also in ring-widths; 0 = off
float _RiverEdgeRipplePoolSecondDistortScale;    // world-space frequency of that second field
float _RiverEdgeRipplePoolSecondDistortSpeed;    // turns per second the second field spins round the centre

// Joins.
float _RiverEdgeRippleJoinOverlap;         // metres past a butt line one water's look hands over to the next's

// Where the waters open into one another — RiverWaterMouth.cs, pushed by ApplyAesthetics every
// frame, always this long. One record per pool mouth, in world XZ:
//   A  (pool centre x, z, unit direction out along the river x, z)
//   B  (one corner x, z, the other corner x, z) — where the river's waterlines meet the pool's
//   C  (pool's outer waterline radius, metres out along A's direction to the butt line, kind, 0)
//   D  zero
// A junction — a branch leaving a river, recorded against that river — is laid out differently:
//   A  (one corner x, z, the other corner x, z) — where the branch's waterlines meet the river's near one
//   B  (branch heading x, z, a point on the branch's centreline x, z)
//   C  (branch waterline half-width, the branch's along at that point, kind 1, 1 = near bank is UV1.y)
//   D  (unit direction across the river toward the branch x, z, butt line as dot(p, that), reach)
// A water surface's UV3 says which records are its own; see RiverEdgeLines.
#define RIVER_MOUTH_MAX 64
#define RIVER_MOUTHS_PER_POOL 8
#define RIVER_JUNCTIONS_PER_RIVER 8
float4 _RiverMouthA[RIVER_MOUTH_MAX];
float4 _RiverMouthB[RIVER_MOUTH_MAX];
float4 _RiverMouthC[RIVER_MOUTH_MAX];
float4 _RiverMouthD[RIVER_MOUTH_MAX];

// The grain: one still gradient noise field over every water, river and pool alike.
float _RiverEdgeRippleGrainStrength;       // how far the grain pushes the colour either way; 0 = none
float _RiverEdgeRippleGrainSize;           // metres across one grain
float _RiverEdgeRippleGrainAlpha;          // how far the same grain thins the alpha; 0 = none, 1 = clear at its darkest — out past the radius
float _RiverEdgeRippleGrainAlphaInner;     // the same at the boat, easing out to the above by the radius
float _RiverEdgeRippleGrainAlphaRadius;    // metres from the boat where the water is back to Grain Alpha

// Wave Bands: the interior water's family of lines running right across the map in one direction
// (WaveBands.hlsl), brought over with the boat's disturbance but not the rocks'. World-space, so one field
// runs straight across every river, pool and join. Drawn UNDER the edge lines and pool rings —
// see RiverEdgeRipples_float. Same units as the interior's, so its presets' numbers carry over.
float _RiverWaveBandAngle;           // degrees — which way the family of lines runs across the map
float _RiverWaveBandFrequency;       // bands per world unit
float _RiverWaveBandSpeed;           // radians of phase per second, as the interior's; one band per 2pi
float _RiverWaveBandStrength;        // peak whiteness of a band; 0 = the bands are gone
float _RiverWaveBandWidth;           // fraction of its cycle a band fills
float _RiverWaveBandSoftness;        // 0 = a hard-edged band; 1 = falls away from its centre
float _RiverWaveBandWaviness;        // how far a band swings side to side, in band-widths
float _RiverWaveBandWavinessScale;   // how often that swing repeats along a band's length
float _RiverWaveBandMeanderStrength; // irregular drift on top of the swing, in band-widths
float _RiverWaveBandMeanderScale;    // world-space frequency of that drift
float _RiverWaveBandGrainStrength;   // how hard the bands' grain bites — gaps speckled, bands worn; 0 = none
float _RiverWaveBandGrainSize;       // world size of one speck of it; its own, not the water's Grain Size

// Distance From Boat: past Radius (+ Feather to come in fully) the grain — the water's and the bands'
// — and the Wave Bands themselves are lessened by Amount. Not the river lines or pool rings.
float _RiverDistanceSoftenAmount;    // 0 = no change; 1 = gone in the distance
float _RiverDistanceSoftenRadius;    // metres from the boat kept at full
float _RiverDistanceSoftenFeather;   // metres past the radius the softening takes to come in

// The boat disturbs the bands as it does inside a level (WaveBands.hlsl's boat term): added into
// the same band coordinate, so the lines wobble as they pass it rather than parting round it. The
// boat's position is _LevelSelectBoatPosition, from LevelSelectBoatLight.hlsl above.
float _RiverWaveBandBoatDistort;     // how much the bands wobble at the boat, in band-widths; 0 = off
float _RiverWaveBandBoatReach;       // how far that reaches, in metres
float _RiverWaveBandBoatBevel;       // 0 = the wobble eases away; 1 = it holds, then stops on a crease
float _RiverWaveBandBoatScale;       // how fine the boat's disturbance is — its own, not the meander's
float _RiverWaveBandBoatSpread;      // the triangle behind the boat: full opening angle, in degrees
float _RiverWaveBandBoatAhead;       // metres ahead of the boat's middle the triangle's point sits

// .xz = the boat's heading, flat and normalised (LevelSelectBoatToShaders). Zero before anything
// has pushed it — the disturbance then falls back to the old round area.
float4 _LevelSelectBoatForward;

// The same wobble over the whole water instead of round the boat: no reach, no bevel, its own scale.
float _RiverWaveBandDisturbStrength; // how much the bands wobble everywhere, in band-widths; 0 = off
float _RiverWaveBandDisturbScale;    // how fine that wobble is

// Ripple Movement: the lake's Ripple Areas push the grain and the bands the way their waves travel —
// Rock forward on a crest and back in a trough, Carry steadily along. See RiverRippleAreaPush.
float _RiverEdgeRippleGrainRippleRock;        // metres the water's grain is pushed at a full crest; 0 = off
float _RiverEdgeRippleGrainRippleCarry;       // metres per second it is carried along; 0 = off
float _RiverEdgeRippleGrainRippleCarryCycle;  // seconds before the carried grain starts over
float _RiverWaveBandRippleRock;               // the same for the bands and the bands' grain
float _RiverWaveBandRippleCarry;
float _RiverWaveBandRippleCarryCycle;

// The bands as raised ridges for the boat's light: the near side of each band lighter, the far side
// darker, inside the boat light's pool only. See RiverWaveBandBoatBump.
float _RiverWaveBandBumpStrength;    // ridge height in band spacings; 0 = off

// The ridge's shape across one band — the tuner's Bump Shape curve, as evenly spaced heights from the
// band's back edge (first) to its front (last). Must match RiverEdgeRippleSettings.BumpShapeSamples.
#define RIVER_WAVE_BAND_BUMP_SHAPE_SAMPLES 128
float _RiverWaveBandBumpShape[RIVER_WAVE_BAND_BUMP_SHAPE_SAMPLES];

// Low resolution: the whole effect drawn in square blocks. See RiverEdgeBlocks below.
float _RiverEdgeRippleBlockSize;           // metres (or screen pixels) across one block; 0 = full resolution
float _RiverEdgeRippleBlockScreen;         // 1 = blocks are screen pixels; 0 = metres pinned to the world
float _RiverEdgeRippleLowResStyle;         // 0 = square blocks; 1 = scatter (Block Size is then the radius)
float _RiverEdgeRippleScatterGrain;        // scatter: size of one grain that reads from its own random point

// 0 off. 1 bands, 2 along, 3 fade, 4 both — see the Debug output below.
float _RiverEdgeRippleDebug;

// The same quintic the rest of the water eases with (WaterSurface.hlsl / RockRings.hlsl), so the
// ripples die away on the same curve as everything else rather than a curve of their own.
float RiverEdgeSmootherStep(float h)
{
    return h * h * h * (h * (h * 6.0 - 15.0) + 10.0);
}

// Gradient noise matching Shader Graph's own node, so the field behaves the way it does when you
// preview one in the graph. Its own copy rather than a shared include: this is the only file the
// level select water pulls in, and the interior water's copy is guarded for a different reason.
float2 RiverEdgeNoiseDir(float2 p)
{
    p = fmod(p, 289.0);
    float x = fmod((34.0 * p.x + 1.0) * p.x, 289.0) + p.y;
    x = fmod((34.0 * x + 1.0) * x, 289.0);
    x = frac(x / 41.0) * 2.0 - 1.0;
    return normalize(float2(x - floor(x + 0.5), abs(x) - 0.5));
}

float RiverEdgeGradientNoise(float2 p)
{
    float2 ip = floor(p);
    float2 fp = frac(p);

    float d00 = dot(RiverEdgeNoiseDir(ip),                    fp);
    float d01 = dot(RiverEdgeNoiseDir(ip + float2(0.0, 1.0)), fp - float2(0.0, 1.0));
    float d10 = dot(RiverEdgeNoiseDir(ip + float2(1.0, 0.0)), fp - float2(1.0, 0.0));
    float d11 = dot(RiverEdgeNoiseDir(ip + float2(1.0, 1.0)), fp - float2(1.0, 1.0));

    fp = fp * fp * fp * (fp * (fp * 6.0 - 15.0) + 10.0);
    return lerp(lerp(d00, d10, fp.x), lerp(d01, d11, fp.x), fp.y);
}

// Two random numbers in 0-1 from a grid cell — the scatter's grain.
float2 RiverEdgeHash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

// ── Low resolution ───────────────────────────────────────────────────────────
// Moves every input to the middle of the block this pixel sits in, so every pixel in a block reads
// the same numbers and draws the same colour — the whole effect comes out chunky.
//
// The world position can simply be snapped, but the frame is baked into the mesh and only exists
// where the pixel is. So the snap is turned into a step across the SCREEN — how many pixels right
// and down the block's middle lies — and every input is carried that far on its own screen
// derivatives. The frame is near-linear over a block, so that lands where the mesh would have.
//
// Blocks are metres on the world's XZ (stuck to the water, lined up across every join) or pixels
// on screen (the same size wherever the water is). Kind and lap length are not moved: they are one
// number per mesh. Nor is UV3, for the same reason — it says which mouths, and is one per mesh.
void RiverEdgeBlocks(inout float4 EdgeData, inout float4 FlowData, inout float3 WorldPos)
{
    float size = _RiverEdgeRippleBlockSize;
    if (size <= 0.0001) return;

    bool   onScreen = _RiverEdgeRippleBlockScreen > 0.5;
    float2 q;
    if (onScreen)
    {
        float4 clip = TransformWorldToHClip(WorldPos);
        q = (clip.xy / clip.w * 0.5 + 0.5) * _ScreenParams.xy;
    }
    else
    {
        q = WorldPos.xz;
    }

    // Where this pixel reads from. Blocks: the middle of its square. Scatter: a random point up
    // to Block Size away, the same for every pixel in one grain, so the effect's edges break up
    // into sand. The grain is on the same grid as the blocks would be — the world's, or the
    // screen's — so world scatter holds still on the water as the camera moves.
    float2 toMiddle;
    if (_RiverEdgeRippleLowResStyle > 0.5)
    {
        float2 cell = floor(q / max(_RiverEdgeRippleScatterGrain, 0.0001));
        float2 r    = RiverEdgeHash22(cell);
        float  a    = r.y * RIVER_RIPPLE_TWO_PI;
        toMiddle    = float2(cos(a), sin(a)) * sqrt(r.x) * size;   // even over the disc
    }
    else
    {
        toMiddle = (floor(q / size) + 0.5) * size - q;
    }

    // Solve toMiddle = sx * ddx(q) + sy * ddy(q) for the screen step (sx, sy).
    float2 qx  = ddx(q);
    float2 qy  = ddy(q);
    float  det = qx.x * qy.y - qx.y * qy.x;
    if (abs(det) < 1e-12) return;   // water seen edge-on: nothing sensible to step across

    float sx = (toMiddle.x * qy.y - toMiddle.y * qy.x) / det;
    float sy = (toMiddle.y * qx.x - toMiddle.x * qx.y) / det;

    EdgeData.xyz += ddx(EdgeData.xyz) * sx + ddy(EdgeData.xyz) * sy;
    FlowData.xyz += ddx(FlowData.xyz) * sx + ddy(FlowData.xyz) * sy;
    WorldPos    += ddx(WorldPos)     * sx + ddy(WorldPos)     * sy;

    // On the world grid the answer is known exactly; put it back so neighbouring blocks cannot
    // drift apart by the derivatives' rounding.
    if (!onScreen) WorldPos.xz = q + toMiddle;
}

// EdgeData is UV1, straight off a river's generated water — how far this corner lies from the
// lines the water is really seen to end on:
//   .x  metres to the waterline on one side   .y  metres to the waterline on the other
//   .z  metres along the channel              .w  unused, 0 (was a lap's length)
//
// Both distances are held as straight lines across the water rather than as a distance to the
// nearer of the two, because a water ribbon is only two vertices wide and a nearest-edge distance
// folds down the middle. The fold is made here, per pixel, where it costs a min(). A pool carries
// the same numbers on every vertex: .x its outer waterline radius, .y its island's (-1 for none),
// .z the radius of its circle — where its strips set off down the rivers — and .w 0.
//
// FlowData is UV2:
//   .x  ALONG   river: metres down the channel
//   .y  ACROSS  river: metres off the centreline
//   .z  unused, 1 (was the lap ramp — no water laps over another's now)
//   .w  KIND    0 none, 1 river, 2 pool, 3 lake
//
// A lake's UV1 is its own: .x metres to the shore (negative under the bank), .y the deepest
// point's distance from the shore, .zw that deepest point, mesh-local x, z.
//
// MouthData is UV3: which of the mouth records above this water reads — the same on every
// corner of a mesh, so it never changes across a face:
//   pool   .x first record + 1   .y how many — every mouth that pool opens
//   river  .x record + 1 of the pool mouth at its start   .y the same at its end
//          .z first record + 1 of the junctions its branches open   .w how many
// 0 is none. Water built before the records existed reads 0 everywhere and draws as it always
// did: plain rings, plain bank lines.
//
// Water generated before any of this existed carries no UV2 at all, which reads as zero — kind 0.
// That falls back to lines along the banks with a world-pinned distortion. Rebuild Runs is what
// gives a surface its frame.
//
// Ripples : >= 0, already scaled by Strength. 0 anywhere no line falls, so it stays neutral into
//           an Add. Not capped at 1. Carries the Wave Bands too, under the lines.
// Edge    : metres to the nearer waterline (rivers; 0 on a pool).
// Mask    : 1 where the lines are at full, 0 where they are gone, on the curve they fade with.
// Fade    : THE ALPHA THE WATER IS DRAWN AT — wired into the water graph's Alpha. 1 on any framed
//           surface (every water butts onto the next, nothing laps), 0 on water with no frame, and
//           thinned by Grain Alpha.
// Debug   : a colour showing the frame this pixel was drawn in — black while Debug is off.
// DebugMix: 1 while Debug is on, 0 otherwise. Lerp BaseColor towards Debug by this.
// Grain   : SIGNED, centred on 0 — brightens and darkens by up to about Grain Strength. Add it to
//           BaseColor. Sampled in world XZ so it runs straight across every join, and it does not
//           move. 0 everywhere at Grain Strength 0, so the water is exactly as it was.
//
// The record a number on UV3 names, or -1 for none.
int RiverMouthRecord(float n)
{
    int k = (int)round(n) - 1;
    return (k >= 0 && k < RIVER_MOUTH_MAX) ? k : -1;
}

// Metres from a point on a pool to the shore the pool REALLY has: its outer waterline circle, with
// a gap wherever a river comes in, and that river's two waterlines running on out from the gap's
// corners. Measured from that, the rings bend round each corner and carry on down the river as
// its bank lines, rather than running on across the mouth as though the circle were whole.
//
// Away from every mouth this is exactly the circle's distance — a corner, or a waterline running
// out from one, is never nearer than the circle is — so the body of the pool is untouched.
// Negative out under the bank, as the circle's own distance is; nothing there is seen.
float PoolShoreDistance(float2 p, float2 centre, float outerShore, float4 MouthData)
{
    float2 offset = p - centre;
    float  arc    = outerShore - length(offset);

    int first = RiverMouthRecord(MouthData.x);
    if (first < 0) return arc;
    int count = min((int)round(MouthData.y), RIVER_MOUTHS_PER_POOL);

    float banks = 1e6;
    float gap   = 1e6;
    bool  inGap = false;

    [loop]
    for (int i = 0; i < count; i++)
    {
        int k = first + i;
        if (k >= RIVER_MOUTH_MAX) break;

        float2 dir = _RiverMouthA[k].zw;
        float2 ka  = _RiverMouthB[k].xy - centre;
        float2 kb  = _RiverMouthB[k].zw - centre;

        // Inside the wedge the two corners make with the pool's middle there is no circle — the
        // river has taken it — and the nearest the shore comes is one of those corners.
        float turn   = ka.x * kb.y - ka.y * kb.x;
        float ca     = ka.x * offset.y - ka.y * offset.x;
        float cb     = offset.x * kb.y - offset.y * kb.x;
        bool  within = turn >= 0.0 ? (ca >= 0.0 && cb >= 0.0) : (ca <= 0.0 && cb <= 0.0);

        float2 pa = offset - ka;
        float2 pb = offset - kb;
        float  da = length(pa);
        float  db = length(pb);
        if (within) { inGap = true; gap = min(gap, min(da, db)); }

        // The river's waterlines, each a line running out from its corner down the river: square
        // across to it once past the corner, straight to the corner before it.
        float ra = dot(pa, dir) > 0.0 ? abs(pa.x * dir.y - pa.y * dir.x) : da;
        float rb = dot(pb, dir) > 0.0 ? abs(pb.x * dir.y - pb.y * dir.x) : db;
        banks = min(banks, min(ra, rb));
    }

    return min(inGap ? gap : arc, banks);
}

// A pool's rings at one pixel. Ring is how far out from the pool's middle the ring falling here
// lies — the radius itself in the body of the pool, bent round a mouth's corners near one. Shore
// is metres to the shore, for Pool Reach. Used by the pool's own water and by a river's first
// Join Overlap metres, so the two draw the same rings where they meet.
void PoolRingsAt(float2 p, float2 centre, float ring, float shore,
                 out float Ripples, out float Mask)
{
    float2 offset = p - centre;

    // The noise field is the rock rings' — world scale — but turned round the pool's centre by
    // Pool Distortion Speed, so the wobble travels round the rings while they stand still. A
    // turn about the centre has no seam and no pinch: the middle just turns on the spot.
    float distort = 0.0;
    if (abs(_RiverEdgeRipplePoolDistortStrength) > 0.0001)
    {
        float  turn = _Time.y * _RiverEdgeRipplePoolDistortSpeed * RIVER_RIPPLE_TWO_PI;
        float  c = cos(turn), sn = sin(turn);
        float2 spun = float2(offset.x * c - offset.y * sn, offset.x * sn + offset.y * c);

        distort = RiverEdgeGradientNoise((centre + spun) * _RiverEdgeRipplePoolDistortScale)
                * _RiverEdgeRipplePoolDistortStrength;
    }

    // The second wander, laid over the first: the two are ADDED into the one push, so what
    // this moves is the ring the spacing and the first field have already made. Its own turn
    // about the centre, at its own speed, so it can turn slower, faster or the other way
    // rather than being carried round with the first. Its field is offset far enough to be a
    // different patch of noise — at a matching scale the two would otherwise land on top of
    // each other and only ever read as one stronger wander. Its own guard, so it draws with
    // the first at 0 as readily as over it. The river's second wander is the same idea in the
    // channel's frame.
    if (abs(_RiverEdgeRipplePoolSecondDistortStrength) > 0.0001)
    {
        float  turn2 = _Time.y * _RiverEdgeRipplePoolSecondDistortSpeed * RIVER_RIPPLE_TWO_PI;
        float  c2 = cos(turn2), sn2 = sin(turn2);
        float2 spun2 = float2(offset.x * c2 - offset.y * sn2, offset.x * sn2 + offset.y * c2);

        distort += RiverEdgeGradientNoise((centre + spun2) * _RiverEdgeRipplePoolSecondDistortScale
                                          + float2(37.1, 17.3))
                 * _RiverEdgeRipplePoolSecondDistortStrength;
    }

    // Strength and Softness are the shared ones — the two waters keep the same brightness and
    // edge. The Width is the rings' own, so a pool can carry fatter lines than its rivers.
    PoolRings(ring, distort, _Time.y,
              max(_RiverEdgeRipplePoolSpacing, 0.0001),
              _RiverEdgeRippleStrength,
              _RiverEdgeRipplePoolSpeed,
              _RiverEdgeRipplePoolWidth,
              _RiverEdgeRippleSoftness,
              Ripples, Mask);

    // Pool Reach: the rings belong to the waterline, strongest there and gone Reach metres
    // in, on the river lines' own curve. Out past it, under the bank, they stay at full.
    Mask     = RiverEdgeSmootherStep(1.0 - saturate(shore / max(_RiverEdgeRipplePoolReach, 0.0001)));
    Ripples *= Mask;
}

// Join Overlap, on a river's water: for the first this-many metres past the line it butts onto a
// pool's water, the river's lines cross-fade over from the pool's rings — the pool's own rings,
// drawn on the river's own shore distance, which near a mouth is the distance the pool's strip
// draws them on too — so nothing changes on the butt line itself. 0 hands over on the line.
void RiverJoinOverlap(float2 p, float shore, float4 MouthData,
                      inout float Ripples, inout float Mask)
{
    float overlap = max(_RiverEdgeRippleJoinOverlap, 0.0);
    int   at      = -1;
    float lines   = 1.0;   // how far over to the river's own lines; 1 = wholly the river's

    [unroll]
    for (int i = 0; i < 2; i++)
    {
        int k = RiverMouthRecord(i == 0 ? MouthData.x : MouthData.y);
        if (k < 0) continue;

        // Metres on down the river past the butt line.
        float past = dot(p - _RiverMouthA[k].xy, _RiverMouthA[k].zw) - _RiverMouthC[k].y;
        float t    = overlap > 0.0001 ? RiverEdgeSmootherStep(saturate(past / overlap))
                                      : (past >= 0.0 ? 1.0 : 0.0);
        if (t < lines) { lines = t; at = k; }
    }
    if (at < 0 || lines >= 1.0) return;

    float ringRipples, ringMask;
    PoolRingsAt(p, _RiverMouthA[at].xy, _RiverMouthC[at].x - shore, shore, ringRipples, ringMask);

    Ripples = lerp(ringRipples, Ripples, lines);
    Mask    = lerp(ringMask,    Mask,    lines);
}

// Metres from a point on a river to the shore it REALLY has where branches leave it: its near
// bank with a gap wherever a branch opens, and that branch's two waterlines running on out from
// the gap's corners. Measured from that, the bank lines round each corner and carry on down the
// branch as its own bank lines, rather than running straight across the mouth.
//
// Away from every mouth this is exactly min(EdgeData.x, EdgeData.y) — a corner, or a waterline
// running out from one, is never nearer than the bank is — so the rest of the river is untouched.
//
// Toward is how far over to the BRANCH's look this pixel is: 1 on the line the branch's water
// butts onto, gone Join Overlap metres back into the river and Join Overlap out to either side of
// the branch's width. There the lines take the branch's own wander and Reach, so they arrive at
// the butt line exactly as the branch's water draws them. At names the junction it is toward.
float RiverJunctionShore(float2 p, float4 EdgeData, float4 MouthData, out float Toward, out int At)
{
    Toward = 0.0;
    At     = -1;

    float e = min(EdgeData.x, EdgeData.y);

    int first = RiverMouthRecord(MouthData.z);
    if (first < 0) return e;
    int count = min((int)round(MouthData.w), RIVER_JUNCTIONS_PER_RIVER);

    float overlap = max(_RiverEdgeRippleJoinOverlap, 0.0001);
    float corners = 1e6;    // nearest of every mouth's corners and branch waterlines

    // Each bank kept on its own: opened wherever any mouth's gap falls across it, and read
    // unsigned anywhere near a mouth on it. One "bank left standing" shared by every mouth let the
    // last mouth looked at put back a bank an earlier one had opened — the two mouths of a
    // crossroads, facing each other across the river, shut one another.
    bool openX = false, openY = false;   // a gap falls across this bank here
    bool nearX = false, nearY = false;   // near a mouth on this bank

    [loop]
    for (int i = 0; i < count; i++)
    {
        int k = first + i;
        if (k >= RIVER_MOUTH_MAX) break;

        // A record that is not a junction — never pushed, or pushed from data older than this
        // mesh — is left out, so the river draws as it would with no junction rather than
        // reading a zero-width branch at the world's origin.
        if (abs(_RiverMouthC[k].z - 1.0) > 0.5) continue;

        float2 ka   = _RiverMouthA[k].xy;
        float2 kb   = _RiverMouthA[k].zw;
        float2 dir  = _RiverMouthB[k].xy;
        float2 o    = _RiverMouthB[k].zw;
        float  hb   = _RiverMouthC[k].x;
        float2 n    = _RiverMouthD[k].xy;
        float  cut  = _RiverMouthD[k].z;
        float2 side = float2(dir.y, -dir.x);   // the branch's right, as its own UV2.y runs

        // Toward the branch: back from the butt line, and within the branch's width either side.
        float past = dot(p, n) - cut;                  // 0 on the butt line, negative into the river
        float wide = abs(dot(p - o, side)) - hb;       // negative inside the branch's waterlines
        float t    = RiverEdgeSmootherStep(saturate(1.0 + past / overlap))
                   * (1.0 - RiverEdgeSmootherStep(saturate(wide / overlap)));
        if (t > Toward) { Toward = t; At = k; }

        if (length(p - (ka + kb) * 0.5) > _RiverMouthD[k].w) continue;

        // The branch's waterlines, each running out from its corner down the branch: square
        // across to it once past the corner, straight to the corner before it. The branch's own
        // water measures square across to the whole LINE, behind the corner too — which is only
        // different where a leaning branch has its water there — so on the way to the butt line
        // these hand over to that, and the two waters agree on it.
        float2 pa = p - ka;
        float2 pb = p - kb;
        float  la = abs(dot(pa, side));
        float  lb = abs(dot(pb, side));
        float  ra = lerp(dot(pa, dir) > 0.0 ? la : length(pa), la, t);
        float  rb = lerp(dot(pb, dir) > 0.0 ? lb : length(pb), lb, t);
        corners = min(corners, min(ra, rb));

        // Square across from the gap between the corners there is no near bank: the branch has
        // taken it. Either side of the gap the near bank is there, but measured UNSIGNED: a
        // leaning branch's water runs out past the river's waterline beyond its sharp corner,
        // where the signed distance has already gone negative.
        bool   nearIsY = _RiverMouthC[k].w > 0.5;
        float2 along   = float2(-n.y, n.x);
        bool   gap     = dot(pa, along) * dot(pb, along) <= 0.0;
        if (nearIsY) { nearY = true; openY = openY || gap; }
        else         { nearX = true; openX = openX || gap; }
    }

    // A bank a gap has opened is reached round that gap's corners instead, already in corners.
    float bankX = openX ? 1e6 : (nearX ? abs(EdgeData.x) : EdgeData.x);
    float bankY = openY ? 1e6 : (nearY ? abs(EdgeData.y) : EdgeData.y);
    return min(min(bankX, bankY), corners);
}

// A river line's wander at one pixel, in the frame given: along and across the channel in flow
// space, or nailed to the world. Both fields, added — see the river lines below.
float RiverLineWander(float along, float side, float2 world, bool flow)
{
    float wander  = 0.0;

    if (abs(_RiverEdgeRippleDistortStrength) > 0.0001)
    {
        float2 p = flow ? float2(along - _Time.y * _RiverEdgeRippleDistortSpeed, side) : world;
        wander += RiverEdgeGradientNoise(p * _RiverEdgeRippleDistortScale) * _RiverEdgeRippleDistortStrength;
    }

    if (abs(_RiverEdgeRippleSecondDistortStrength) > 0.0001)
    {
        float2 p2 = flow ? float2(along - _Time.y * _RiverEdgeRippleSecondDistortSpeed, side) : world;
        wander += RiverEdgeGradientNoise(p2 * _RiverEdgeRippleSecondDistortScale + float2(37.1, 17.3))
                * _RiverEdgeRippleSecondDistortStrength;
    }

    return wander;
}

// The lines and rings alone, on numbers RiverEdgeRipples_float has already put through the blocks.
// The grain and the Wave Bands go on out there, so the early returns in here cannot skip them.
void RiverEdgeLines(
    float4 EdgeData,
    float4 FlowData,
    float3 WorldPos,
    float4 MouthData,
    out float  Ripples,
    out float  Edge,
    out float  Mask,
    out float  Fade,
    out float3 Debug,
    out float  DebugMix)
{
    Ripples  = 0.0;
    Edge     = 0.0;
    Mask     = 0.0;
    Fade     = 1.0;
    Debug    = float3(0.0, 0.0, 0.0);
    DebugMix = 0.0;

    float kind   = FlowData.w;
    bool  framed = kind > 0.5;
    bool  isPool = kind > 1.5 && kind < 2.5;
    bool  isLake = kind > 2.5;

    // ── A lake ─────────────────────────────────────────────────────────
    // No circle: the shore distance is baked on every corner (UV1.x, negative under the bank),
    // with the deepest point's distance (UV1.y) and that point itself, mesh-local (UV1.zw). The
    // rings are drawn off that, so they follow the outline, rivers' banks and islands.
    if (isLake)
    {
        float  shore  = EdgeData.x;
        float  deep   = EdgeData.y;
        float2 centre = mul(UNITY_MATRIX_M, float4(EdgeData.z, 0.0, EdgeData.w, 1.0)).xz;
        Edge = max(shore, 0.0);

        PoolRingsAt(WorldPos.xz, centre, deep - shore, shore, Ripples, Mask);

        if (_RiverEdgeRippleDebug > 0.5)
        {
            float2 offset = WorldPos.xz - centre;
            float  b = frac((deep - shore) / max(_RiverEdgeRipplePoolSpacing, 0.0001));
            float  a = frac(atan2(offset.x, offset.y) / RIVER_RIPPLE_TWO_PI);

            float mode = _RiverEdgeRippleDebug;
            if      (mode < 1.5) Debug = float3(b, b * 0.25, 0.0);
            else if (mode < 2.5) Debug = float3(0.0, a, a * 0.35);
            else if (mode < 3.5) Debug = float3(Fade, Fade * 0.6, 1.0 - Fade);
            else                 Debug = float3(b, a, 0.35);

            DebugMix = 1.0;
        }

        return;
    }

    // ── The gate ───────────────────────────────────────────────────────
    // A pool's water leaves here and never comes back. Its rings are measured from the pool
    // object's own origin in WORLD space — every pool's water object sits on its pool's centre —
    // so nothing baked into the faces reaches the drawing, and there is no line in the mesh for
    // the rings to change along.
    if (isPool)
    {
        float poolSpacing = max(_RiverEdgeRipplePoolSpacing, 0.0001);

        float3 centre = UNITY_MATRIX_M._m03_m13_m23;
        float2 offset = WorldPos.xz - centre.xz;
        float  radius = length(offset);

        // How far this pixel lies from the shore really seen — the circle, opened at each mouth
        // and carried on down that river's banks. The ring drawn here is the one that far in from
        // the outer waterline: the radius itself in the body of the pool, bent round a mouth's
        // corners near one. The island's side is left measured off its circle, as it was.
        float shore = PoolShoreDistance(WorldPos.xz, centre.xz, EdgeData.x, MouthData);
        float e     = shore;
        if (EdgeData.y >= 0.0) e = min(e, radius - EdgeData.y);
        Edge = e;

        PoolRingsAt(WorldPos.xz, centre.xz, EdgeData.x - shore, e, Ripples, Mask);

        if (_RiverEdgeRippleDebug > 0.5)
        {
            float b = frac((EdgeData.x - shore) / poolSpacing);   // the rings as drawn, bends and all
            float a = frac(atan2(offset.x, offset.y) / RIVER_RIPPLE_TWO_PI);

            float mode = _RiverEdgeRippleDebug;
            if      (mode < 1.5) Debug = float3(b, b * 0.25, 0.0);              // bands, red
            else if (mode < 2.5) Debug = float3(0.0, a, a * 0.35);              // along, green
            else if (mode < 3.5) Debug = float3(Fade, Fade * 0.6, 1.0 - Fade);  // the alpha
            else                 Debug = float3(b, a, 0.35);                    // both, as a check

            DebugMix = 1.0;
        }

        return;
    }

    float spacing = max(_RiverEdgeRippleSpacing, 0.0001);

    // River water built before there was any edge data carries none, and a mesh with no UV1 reads
    // as zero — a waterline under every pixel at once. It draws nothing instead: rebuild the runs
    // and it comes back.
    if (EdgeData.x == 0.0 && EdgeData.y == 0.0)
    {
        Fade = 0.0;
        return;
    }

    // The fold: whichever bank this pixel is nearer to is the one it belongs to. Both banks draw
    // the same pattern from their own edge, so a channel is ripples down each side with clear
    // water between them. Where a branch leaves, the near bank is opened and its lines round the
    // mouth's corners instead — see RiverJunctionShore.
    float toward;
    int   junction;
    float e = RiverJunctionShore(WorldPos.xz, EdgeData, MouthData, toward, junction);
    Edge = e;

    // ── Where the lines stop ─────────────────────────────────────────────────
    // A river's lines belong to its banks, so they are strongest on the waterline and gone by
    // Reach. Reach is a PERCENTAGE of the river's width here, not metres, so every river carries
    // its lines in proportion to itself. The two distances are straight lines to the two
    // waterlines, so together they are the width at this pixel — nothing needs rebuilding.
    // Near a branch's butt line it is the branch's width, which is what its own water reads there.
    float width = EdgeData.x + EdgeData.y;
    if (junction >= 0) width = lerp(width, 2.0 * _RiverMouthC[junction].x, toward);
    float reach = _RiverEdgeRippleReach * 0.01 * width;
    float h    = 1.0 - saturate(e / max(reach, 0.0001));
    float mask = lerp(RiverEdgeSmootherStep(h), h, saturate(_RiverEdgeRippleBevel));

    Mask = mask;

    // ── The frame ────────────────────────────────────────────────────────────
    // band  — the coordinate the lines are cut across, so a step of Spacing in it is one line.
    // along — the coordinate that runs ALONG a line, which is the way the distortion travels.
    // side  — the second axis of the distortion's own space, so the noise is a field.
    float band  = e;                                 // metres in from the nearer bank
    float along = framed ? FlowData.x : EdgeData.z;  // metres down the channel
    float side  = framed ? FlowData.y : 0.0;

    // ── Debug ────────────────────────────────────────────────────────────────
    // Which way is the generated frame lying. Read off the frame BEFORE the distortion goes on, so
    // a wrong axis is not hidden behind a wobble.
    if (_RiverEdgeRippleDebug > 0.5)
    {
        float b = frac(band / spacing);
        float a = frac(along / spacing);

        float mode = _RiverEdgeRippleDebug;
        if      (mode < 1.5) Debug = float3(b, b * 0.25, 0.0);              // bands, red
        else if (mode < 2.5) Debug = float3(0.0, a, a * 0.35);              // along, green
        else if (mode < 3.5) Debug = float3(Fade, Fade * 0.6, 1.0 - Fade);  // the alpha
        else                 Debug = float3(b, a, 0.35);                    // both, as a check

        // Unframed water is the one thing worth calling out rather than drawing: it has no frame
        // at all, and every mode above would draw it as though it had one.
        if (!framed) Debug = float3(0.5, 0.0, 0.5);

        DebugMix = 1.0;
    }

    if (_RiverEdgeRippleStrength <= 0.0 || mask <= 0.0) return;

    // Counted in whole lines rather than metres, so the window below is a plain fraction of a
    // cycle and the distortion is measured in line-widths.
    float s = band / spacing;

    // The distortion: one noise field. In flow space it is sampled in the line's own frame, so it
    // travels exactly along the lines and follows a channel round its bends; pinned to the world
    // instead, the field is nailed to the map.
    //
    // The second wander is laid over the first: it pushes the ALREADY-PUSHED line rather than
    // sharing the work with it. Its field is the same frame, offset far enough that it is a
    // different patch of noise — at a matching scale the two would otherwise land on top of each
    // other and only ever read as one stronger wander. Both in RiverLineWander.
    //
    // Unframed water has no channel to follow and is always nailed to the world.
    bool  flow   = framed && _RiverEdgeRippleFlowSpace > 0.5;
    float wander = RiverLineWander(along, side, WorldPos.xz, flow);

    // Toward a branch's butt line the wander hands over to the branch's own — its frame run on
    // straight back from where its water starts, which is exactly what its water reads on the line.
    if (flow && junction >= 0 && toward > 0.0)
    {
        float2 dir    = _RiverMouthB[junction].xy;
        float2 offset = WorldPos.xz - _RiverMouthB[junction].zw;
        float  bAlong = _RiverMouthC[junction].y + dot(offset, dir);
        float  bSide  = dot(offset, float2(dir.y, -dir.x));
        wander = lerp(wander, RiverLineWander(bAlong, bSide, WorldPos.xz, true), toward);
    }

    s += wander;

    // SUBTRACTING the phase is what carries the LINES themselves: a crest sits where the cycle
    // comes round, and that place is Speed metres further along every second.
    float cyc     = s - _Time.y * (_RiverEdgeRippleSpeed / spacing);
    float centred = abs(frac(cyc) - 0.5) * 2.0;   // 0 at a line's centre, 1 at the cycle edge

    // The window. Held just under 1 so neighbouring lines always keep a seam between them rather
    // than merging into a wash. Softness slides the inner edge of the falloff in toward the
    // centre. The epsilon keeps the two apart, since smoothstep divides by the gap.
    float w     = clamp(_RiverEdgeRippleWidth, 0.01, 0.98);
    float soft  = saturate(_RiverEdgeRippleSoftness);
    float inner = w * (1.0 - soft);
    float outer = max(w, inner + 1e-4);
    float pulse = 1.0 - smoothstep(inner, outer, centred);

    // Softness past 1 blurs the lines. 1 to 5.5 rounds the window into a smooth swell — a cosine
    // across the cycle — and 5.5 to 10 flattens that swell to an even glow. Both hold the line's
    // AVERAGE brightness, (inner + outer) / 2 of the cycle, so blurring spreads the light rather
    // than dimming or brightening the water. The swell's height is held inside 0..1 so it stays
    // white by construction.
    float blur = saturate((_RiverEdgeRippleSoftness - 1.0) / 9.0);
    if (blur > 0.0)
    {
        float mean  = (inner + outer) * 0.5;
        float swell = mean + min(mean, 1.0 - mean) * cos(centred * 3.14159265);
        pulse = blur < 0.5 ? lerp(pulse, swell, blur * 2.0)
                           : lerp(swell, mean, blur * 2.0 - 1.0);
    }

    Ripples = max(pulse * mask * _RiverEdgeRippleStrength, 0.0);
}

// ── Wave Bands ───────────────────────────────────────────────────────────────
// WaveBands.hlsl's lines, minus the rocks (the boat is in): one direction across the whole map, a
// shared sine swing, a noise meander off it, cut as a window. In world XZ, so the one field runs
// straight across rivers, pools and every join with nothing baked into the mesh. The phase is
// _Time rather than CPU-accumulated — nothing here pushes a phase — in the interior's units, so a
// Speed copied from a WavePreset moves the same.
//
// The grain is the interior's: ONE field flipped through the band mask, so it speckles white in
// the gaps and eats into the bands at the same time. Its own size, apart from the water's colour
// grain, so the two grains sit at different scales rather than lining up. Floored on the way out,
// so a heavy grain wears a band to nothing but never darkens the water underneath.

// Where a point sits in the band family, in cycles — one band per whole number. Everything that moves
// a band (swing, meander, boat wobble, travel) is in here, so the mask and the bump read the same
// bands.
float RiverWaveBandCycle(float3 WorldPos)
{
    float  a    = radians(_RiverWaveBandAngle);
    float2 dir  = float2(cos(a), sin(a));
    float2 perp = float2(-dir.y, dir.x);

    float s = dot(WorldPos.xz, dir) * _RiverWaveBandFrequency;

    if (abs(_RiverWaveBandWaviness) > 0.0001)
    {
        s += sin(dot(WorldPos.xz, perp) * _RiverWaveBandWavinessScale) * _RiverWaveBandWaviness;
    }

    if (abs(_RiverWaveBandMeanderStrength) > 0.0001)
    {
        s += RiverEdgeGradientNoise(WorldPos.xz * _RiverWaveBandMeanderScale) * _RiverWaveBandMeanderStrength;
    }

    // The boat, exactly as WaveBands.hlsl's: into s, not sideways, so the family stays one family.
    // The noise offset is a FIXED seed, not the boat's position — a moving offset would slide the
    // field under itself every frame and churn instead of sitting in the water the boat passes.
    //
    // Confined to a triangle behind the boat: its point Ahead of the boat's middle, opening Spread
    // degrees, Reach metres long. h is how far in from the triangle's nearest edge — its far end or
    // either side — so Bevel shapes the fall-off to every edge alike.
    if (abs(_RiverWaveBandBoatDistort) > 0.0001)
    {
        float2 off   = WorldPos.xz - _LevelSelectBoatPosition.xz;
        float2 fwd   = _LevelSelectBoatForward.xz;
        float  reach = max(_RiverWaveBandBoatReach, 0.0001);
        float  h;

        if (dot(fwd, fwd) > 0.25)
        {
            fwd = normalize(fwd);
            float back    = _RiverWaveBandBoatAhead - dot(off, fwd);          // metres behind the point
            float side    = abs(off.x * fwd.y - off.y * fwd.x);               // metres off the centre line
            float halfTan = tan(radians(clamp(_RiverWaveBandBoatSpread, 1.0, 179.0) * 0.5));
            h = back > 0.0
              ? min(1.0 - back / reach, 1.0 - side / max(back * halfTan, 1e-5))
              : 0.0;
        }
        else
        {
            h = 1.0 - length(off) / reach;
        }

        if (h > 0.0)
        {
            h = saturate(h);
            float profile = lerp(RiverEdgeSmootherStep(h), h, saturate(_RiverWaveBandBoatBevel));
            float local   = RiverEdgeGradientNoise(WorldPos.xz * max(_RiverWaveBandBoatScale, 1e-4) + 17.3);
            s += local * profile * _RiverWaveBandBoatDistort;
        }
    }

    // The boat's term with the reach taken away, so it covers all the water. A different fixed
    // seed from the boat's, so where the two overlap they don't simply line up and double.
    if (abs(_RiverWaveBandDisturbStrength) > 0.0001)
    {
        s += RiverEdgeGradientNoise(WorldPos.xz * max(_RiverWaveBandDisturbScale, 1e-4) + 41.7)
           * _RiverWaveBandDisturbStrength;
    }

    return s - _Time.y * _RiverWaveBandSpeed * (1.0 / RIVER_RIPPLE_TWO_PI);
}

// One band's shape across its cycle: 1 at its middle, 0 between bands, falling away by soft.
float RiverWaveBandProfile(float cyc, float soft)
{
    float centred = abs(frac(cyc) - 0.5) * 2.0;

    float w     = clamp(_RiverWaveBandWidth, 0.01, 0.98);
    float inner = w * (1.0 - soft);
    float outer = max(w, inner + 1e-4);
    return saturate(1.0 - smoothstep(inner, outer, centred));
}

// The mask on its own — 1 on a band, 0 between — so the water's colour grain (RiverWaterGrain) can
// stand aside on the bands and leave them to their own grain. 0 everywhere with the bands off.
float RiverWaveBandMask(float3 WorldPos)
{
    if (_RiverWaveBandStrength <= 0.0) return 0.0;
    return RiverWaveBandProfile(RiverWaveBandCycle(WorldPos), saturate(_RiverWaveBandSoftness));
}

// How far apart the bump's slope samples are, in band spacings. Fixed, not a setting: fine enough to
// catch a hard-edged ridge, coarse enough to stay clear of float noise at the map's far corners.
#define RIVER_WAVE_BAND_BUMP_STEP 0.02

// The ridge's height at one point of the band family: the Bump Shape curve read across the band the
// point is in, back edge to front, straight-line between its samples. Between the bands the water is
// flat, at 0. The band is centred on half a cycle and fills Width of it, as RiverWaveBandProfile's.
float RiverWaveBandBumpHeight(float cyc)
{
    float w = clamp(_RiverWaveBandWidth, 0.01, 0.98);
    float x = (frac(cyc) - (0.5 - 0.5 * w)) / w;   // 0 on the band's back edge, 1 on its front
    if (x <= 0.0 || x >= 1.0) return 0.0;

    float f = x * (RIVER_WAVE_BAND_BUMP_SHAPE_SAMPLES - 1);
    int   i = min((int)f, RIVER_WAVE_BAND_BUMP_SHAPE_SAMPLES - 2);
    return lerp(_RiverWaveBandBumpShape[i], _RiverWaveBandBumpShape[i + 1], f - i);
}

// The bands lit as ridges by the boat. The Bump Shape curve is a height field, its
// slope taken from two more samples a short step along x and z; that slope tilts the water's normal,
// and the boat lights it N·L — signed, so the side facing the boat comes out lighter and the side
// away darker. Flat water's own N·L is taken off, so water between bands is left exactly as it was.
// Strength is the boat light's Facing Strength, scaled by its pool; outside the pool nothing is
// sampled at all, which is what keeps it cheap.
//
// Height is in band spacings (Bump Strength × profile / Frequency), so the frequency cancels out of
// the slope: the same Bump Strength gives the same tilt however closely the bands are packed.
float RiverWaveBandBoatBump(float3 WorldPos)
{
    if (_RiverWaveBandStrength <= 0.0 || _RiverWaveBandBumpStrength <= 0.0) return 0.0;
    if (_LevelSelectBoatLight.w <= 0.0) return 0.0;

    float pool = LevelSelectBoatLightPool(WorldPos);
    if (pool <= 0.0) return 0.0;

    float e = RIVER_WAVE_BAND_BUMP_STEP / max(_RiverWaveBandFrequency, 1e-4);

    float h0 = RiverWaveBandBumpHeight(RiverWaveBandCycle(WorldPos));
    float hx = RiverWaveBandBumpHeight(RiverWaveBandCycle(WorldPos + float3(e, 0, 0)));
    float hz = RiverWaveBandBumpHeight(RiverWaveBandCycle(WorldPos + float3(0, 0, e)));

    float  k = _RiverWaveBandBumpStrength / RIVER_WAVE_BAND_BUMP_STEP;
    float3 n = normalize(float3(-(hx - h0) * k, 1.0, -(hz - h0) * k));

    float3 toBoat = _LevelSelectBoatLightCentre.xyz - WorldPos;
    float3 l      = toBoat / max(length(toBoat), 1e-4);

    return (dot(n, l) - l.y) * pool * _LevelSelectBoatLight.w;
}

// ── Ripple Areas ─────────────────────────────────────────────────────────────
// Circles of a lake's water (placed in the External Environment Designer) where waves rise and
// fall: rings out from the middle (Radial) or straight waves one way across (Linear), bent by
// noise so they're never stamped. Each area wears its own Ripple Area Preset, so every number
// but where it is and its shape comes per area. Signed — the crests lighten the water by Up
// Brightness, the troughs darken it by Down Brightness — and the waves tilt the water's normal by
// Normal Strength, lit by the Level Select Light. The boat rides the same wave: RippleAreas.Sum in
// RippleAreas.cs is RiverRippleAreaSum's height in C#, line for line, so change one, change the other.
#define RIVER_RIPPLE_AREA_MAX 32
float4 _RiverRippleAreaA[RIVER_RIPPLE_AREA_MAX];   // (middle x, z, Radius, Fade Radius)
float4 _RiverRippleAreaB[RIVER_RIPPLE_AREA_MAX];   // (kind: 0 none, 1 radial, 2 linear; direction x, z; Normal Softness 0..1)
float4 _RiverRippleAreaC[RIVER_RIPPLE_AREA_MAX];   // (Spacing m, Speed m/s, Distort Strength, Distort Scale)
float4 _RiverRippleAreaD[RIVER_RIPPLE_AREA_MAX];   // (Up Brightness, Down Brightness, Wave Height m, Normal Strength)
float  _RiverRippleAreaCount;

// How far apart the normal's slope samples are, in the area's wave spacings — as the Wave Bands'
// bump: fine enough to follow a crest, coarse enough to stay clear of float noise far out.
#define RIVER_RIPPLE_AREA_NORMAL_STEP 0.02

// The Ripple Areas' Distort noise: RiverEdgeGradientNoise's field, its corner hash worked out in
// whole numbers. The boat rides these waves off a C# copy (RippleAreas.cs), so the GPU and C# must
// get the SAME noise, and in floats they don't: the GPU does fmod as a multiply by 1/289 and keeps
// the fraction, which lands a hair off the whole number, and the hash's next multiply blows that
// hair up. In patches a corner then points another way and the drawn waves bend away from the
// boat's (up to a crest against a trough: the boat sinks). Whole numbers are exact on every GPU
// and in C#. Unsigned for the remainder: a signed one is slow on the GPU (and warns).
int RiverRippleAreaMod289(int v)
{
    uint r = (uint)abs(v) % 289u;
    return v < 0 ? -(int)r : (int)r;   // keeps the sign, as fmod and C#'s % do
}

float2 RiverRippleAreaNoiseDir(float2 p)
{
    int2 q = int2(RiverRippleAreaMod289((int)p.x), RiverRippleAreaMod289((int)p.y));
    int  x = RiverRippleAreaMod289((34 * q.x + 1) * q.x) + q.y;
    x = RiverRippleAreaMod289((34 * x + 1) * x);
    float f = frac(x / 41.0) * 2.0 - 1.0;
    return normalize(float2(f - floor(f + 0.5), abs(f) - 0.5));
}

float RiverRippleAreaNoise(float2 p)
{
    float2 ip = floor(p);
    float2 fp = frac(p);

    float d00 = dot(RiverRippleAreaNoiseDir(ip),                    fp);
    float d01 = dot(RiverRippleAreaNoiseDir(ip + float2(0.0, 1.0)), fp - float2(0.0, 1.0));
    float d10 = dot(RiverRippleAreaNoiseDir(ip + float2(1.0, 0.0)), fp - float2(1.0, 0.0));
    float d11 = dot(RiverRippleAreaNoiseDir(ip + float2(1.0, 1.0)), fp - float2(1.0, 1.0));

    fp = fp * fp * fp * (fp * (fp * 6.0 - 15.0) + 10.0);
    return lerp(lerp(d00, d10, fp.x), lerp(d01, d11, fp.x), fp.y);
}

// One area's wave at a point: -1 in a trough to +1 on a crest, times how far in the point is —
// full inside the Fade Radius, easing to nothing at the Radius. 0 outside the area.
float RiverRippleAreaOne(int i, float2 p)
{
    float4 a = _RiverRippleAreaA[i];
    float4 b = _RiverRippleAreaB[i];
    float4 c = _RiverRippleAreaC[i];

    float2 d    = p - a.xy;
    float  dist = length(d);
    if (dist >= a.z) return 0.0;

    float spacing = max(c.x, 1e-3);
    float travel  = _Time.y * c.y / spacing;
    float wander  = abs(c.z) > 1e-4 ? RiverRippleAreaNoise(p * c.w) * c.z : 0.0;

    float h = 1.0 - saturate((dist - a.w) / max(a.z - a.w, 1e-4));
    float s = (b.x > 1.5 ? dot(d, b.yz) : dist) / spacing + wander - travel;
    return cos(s * RIVER_RIPPLE_TWO_PI) * RiverEdgeSmootherStep(h);
}

// Every area the point is in, each by its own preset: Height in metres (the water and the boat
// lift by it), Shade (crests lighter by Up Brightness, troughs darker by Down Brightness) and,
// asked for, Slope — the x and z gradient of the waves as the normal sees them, Normal Strength
// wave spacings tall. Where areas overlap they're held to one wave's worth, as one area alone.
void RiverRippleAreaSum(float2 p, bool slope, out float Height, out float Shade, out float2 Slope)
{
    Height = 0.0;
    Shade  = 0.0;
    Slope  = 0.0;

    int count = min((int)_RiverRippleAreaCount, RIVER_RIPPLE_AREA_MAX);
    if (count <= 0) return;

    float total = 0.0;
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _RiverRippleAreaA[i];
        if (_RiverRippleAreaB[i].x < 0.5) continue;
        float2 d = p - a.xy;
        if (dot(d, d) >= a.z * a.z) continue;   // outside: no noise worked out at all

        float4 k = _RiverRippleAreaD[i];
        float  w = RiverRippleAreaOne(i, p);
        total  += w;
        Height += w * k.z;
        Shade  += w >= 0.0 ? w * k.x : w * k.y;

        if (slope && abs(k.w) > 1e-6)
        {
            float e = RIVER_RIPPLE_AREA_NORMAL_STEP * max(_RiverRippleAreaC[i].x, 1e-3);
            // Height Normal Strength × Spacing, over a step of STEP × Spacing: the Spacing cancels,
            // so the same Normal Strength tilts the same however far apart the waves are.
            float g = k.w / RIVER_RIPPLE_AREA_NORMAL_STEP;
            Slope += float2(RiverRippleAreaOne(i, p + float2(e, 0.0)) - w,
                            RiverRippleAreaOne(i, p + float2(0.0, e)) - w) * g;
        }
    }

    float over = max(abs(total), 1.0);
    Height /= over;
    Shade  /= over;
    Slope  /= over;
}

// ── Ripple Movement ──────────────────────────────────────────────────────────
// Which way, and how hard, the Ripple Areas push whatever sits on the water at a point. Each area
// pushes the way its waves travel: out from the middle on a Radial area, along its Angle on a Linear
// one, turned round where its Speed is negative. Rock is that way times the area's wave (-1 in a
// trough to +1 on a crest), held to one wave's worth where areas overlap, as RiverRippleAreaSum;
// Carry is that way times how far in the point is (full inside the Fade Radius, nothing at the
// Radius), held to length 1. Both 0 outside every area.
void RiverRippleAreaPush(float2 p, out float2 Rock, out float2 Carry)
{
    Rock  = 0.0;
    Carry = 0.0;

    int count = min((int)_RiverRippleAreaCount, RIVER_RIPPLE_AREA_MAX);
    if (count <= 0) return;

    float total = 0.0;
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _RiverRippleAreaA[i];
        float4 b = _RiverRippleAreaB[i];
        if (b.x < 0.5) continue;
        float2 d  = p - a.xy;
        float  d2 = dot(d, d);
        if (d2 >= a.z * a.z) continue;

        float2 dir = b.x > 1.5 ? b.yz : d * rsqrt(max(d2, 1e-8));
        if (_RiverRippleAreaC[i].y < 0.0) dir = -dir;

        float h = RiverEdgeSmootherStep(1.0 - saturate((sqrt(d2) - a.w) / max(a.z - a.w, 1e-4)));
        float w = RiverRippleAreaOne(i, p);
        total += w;
        Rock  += dir * w;
        Carry += dir * h;
    }

    Rock /= max(abs(total), 1.0);
    float c = length(Carry);
    if (c > 1.0) Carry /= c;
}

// Where to read a thing pushed by the ripples, as two taps to blend. Rock moves both taps alike. Carry
// can't run on for ever — the field would stretch wherever the push changes — so two copies take
// turns: each travels for one Cycle, fading in and back out, and starts over while the other is at
// full. With Carry off the second tap's weight is 0 and it needn't be read. Separation is how far
// apart the two copies sit, in metres, for a noise to tell whether they're the same speck.
struct RiverRippleTaps
{
    float3 P0;
    float3 P1;
    float  W0;
    float  W1;
    float  Separation;
};

RiverRippleTaps RiverRippleTapsFor(float3 WorldPos, float2 rockDir, float2 carryDir,
                                   float rock, float carry, float cycle)
{
    RiverRippleTaps t;
    float2 rockOffset = rockDir * rock;
    t.P0 = WorldPos;
    t.P0.xz -= rockOffset;
    t.P1 = t.P0;
    t.W0 = 1.0;
    t.W1 = 0.0;
    t.Separation = 0.0;

    if (abs(carry) > 1e-5 && dot(carryDir, carryDir) > 1e-8)
    {
        cycle = max(cycle, 0.05);
        float  phase0 = frac(_Time.y / cycle);
        float  phase1 = frac(phase0 + 0.5);
        float2 run    = carryDir * carry * cycle;   // metres one copy travels in one Cycle
        t.P0.xz -= run * (phase0 - 0.5);
        t.P1.xz -= run * (phase1 - 0.5);
        t.W0 = 1.0 - abs(2.0 * phase0 - 1.0);
        t.W1 = 1.0 - t.W0;
        t.Separation = length(run) * 0.5;
    }
    return t;
}

// Two noise taps blended without the speckle washing out halfway through a Cycle: where the copies
// sit a speck or more apart they're unrelated noise, and their mix is put back to one noise's
// contrast; where they're the same speck it's left alone, so it never comes out stronger.
float RiverRippleTapsNoise(float n0, float n1, RiverRippleTaps t, float speck)
{
    float n = n0 * t.W0 + n1 * t.W1;
    if (t.W1 <= 0.0) return n;
    float apart = saturate(t.Separation / max(speck, 1e-4));
    return n * lerp(1.0, rsqrt(max(t.W0 * t.W0 + t.W1 * t.W1, 0.5)), apart);
}

// The two ripple pushes, worked out once for both users: the water's grain and the bands.
bool RiverRippleMovementOn(float rock, float carry)
{
    return _RiverRippleAreaCount >= 0.5 && (abs(rock) > 1e-5 || abs(carry) > 1e-5);
}

RiverRippleTaps RiverWaveBandTaps(float3 WorldPos)
{
    float2 rockDir = 0.0, carryDir = 0.0;
    if (RiverRippleMovementOn(_RiverWaveBandRippleRock, _RiverWaveBandRippleCarry))
        RiverRippleAreaPush(WorldPos.xz, rockDir, carryDir);
    return RiverRippleTapsFor(WorldPos, rockDir, carryDir, _RiverWaveBandRippleRock,
                              _RiverWaveBandRippleCarry, _RiverWaveBandRippleCarryCycle);
}

// The waves' tilted normal in the Level Select Light — half lambert, as LevelSelectLighting.hlsl
// lights the water, with flat water's own taken off so the water between waves is left exactly as
// it was: the side facing the light comes out lighter, the side away darker. Times the light's
// Strength, and darkened in its baked shadows by the shadows' Darkness, like everything under them.
float RiverRippleAreaNormalLight(float3 WorldPos, float2 slope)
{
    if (_LevelSelectLightStrength <= 0.0 || dot(slope, slope) < 1e-12) return 0.0;

    float3 n = normalize(float3(-slope.x, 1.0, -slope.y));

    float3 toLight = _LevelSelectLightPosition.xyz - WorldPos;
    float3 l = dot(toLight, toLight) > 1e-8 ? normalize(toLight) : float3(0.0, 1.0, 0.0);

    float light = (dot(n, l) - l.y) * 0.5 * _LevelSelectLightStrength;

    float3 lit;
    LevelSelectShadow_float(float3(1.0, 1.0, 1.0), n, WorldPos, lit);
    return light * lit.x;
}

// ── Normal Softness ──
// A strong Normal Strength tilts the slopes so far that the normal swings from facing the light
// to facing away within a sliver either side of each crest and trough — a hard line. Softness
// blurs the LIT normal (not the slope: blurring a wave's slope only lowers it, the turn stays as
// sharp) across the waves, so the light and dark fade into each other over a wider band.

// The waves' height as the normal sees them — Normal Strength wave spacings tall — every area by
// its own preset, held to one wave's worth where they overlap, as RiverRippleAreaSum's Slope.
float RiverRippleAreaNormalHeight(float2 p)
{
    int count = min((int)_RiverRippleAreaCount, RIVER_RIPPLE_AREA_MAX);
    float total = 0.0, h = 0.0;
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _RiverRippleAreaA[i];
        if (_RiverRippleAreaB[i].x < 0.5) continue;
        float2 d = p - a.xy;
        if (dot(d, d) >= a.z * a.z) continue;

        float w = RiverRippleAreaOne(i, p);
        total += w;
        h     += w * _RiverRippleAreaD[i].w * max(_RiverRippleAreaC[i].x, 1e-3);
    }
    return h / max(abs(total), 1.0);
}

// The area deepest in at this point that wants its normal blurred: how far to blur either side
// (Softness × a quarter of its Spacing, so Softness 1 blurs across half a wave) and which way across
// the waves — out from the middle (Radial) or along the Angle (Linear), turned by the Distort noise
// the way the waves themselves are. False when no area here has any Softness.
bool RiverRippleAreaBlur(float2 p, out float Reach, out float2 Across)
{
    Reach  = 0.0;
    Across = float2(1.0, 0.0);

    int count = min((int)_RiverRippleAreaCount, RIVER_RIPPLE_AREA_MAX);
    float best = 0.0;
    int   pick = -1;
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _RiverRippleAreaA[i];
        float4 b = _RiverRippleAreaB[i];
        if (b.x < 0.5 || b.w <= 1e-4 || abs(_RiverRippleAreaD[i].w) <= 1e-6) continue;
        float dist = length(p - a.xy);
        if (dist >= a.z) continue;
        float h = 1.0 - saturate((dist - a.w) / max(a.z - a.w, 1e-4));
        if (h > best) { best = h; pick = i; }
    }
    if (pick < 0) return false;

    float4 a = _RiverRippleAreaA[pick];
    float4 b = _RiverRippleAreaB[pick];
    float4 c = _RiverRippleAreaC[pick];
    float  spacing = max(c.x, 1e-3);

    float2 d   = p - a.xy;
    float2 dir = b.x > 1.5 ? b.yz : (dot(d, d) > 1e-8 ? normalize(d) : float2(1.0, 0.0));

    // Across the waves is up the slope of their phase: the direction over Spacing, plus how the
    // Distort noise's bend changes from here.
    float2 phase = dir / spacing;
    if (abs(c.z) > 1e-4)
    {
        float2 q  = p * c.w;
        float  n0 = RiverRippleAreaNoise(q);
        float  e  = 0.01;
        float2 dn = float2(RiverRippleAreaNoise(q + float2(e, 0.0)) - n0,
                           RiverRippleAreaNoise(q + float2(0.0, e)) - n0) / e;
        phase += dn * c.w * c.z;
    }
    Across = dot(phase, phase) > 1e-12 ? normalize(phase) : dir;
    Reach  = b.w * 0.25 * spacing;
    return true;
}

// The light as a running total over the slope g (the waves' tilt along Across): the lit value is
// (l.y − k·g) / √(1 + g²) − l.y, with k the light's lean along Across, and this is its integral —
// so the light's AVERAGE between two slopes comes out exactly, however sharply it turns between them.
float RiverRippleAreaLightTotal(float g, float k, float ly)
{
    float r = sqrt(1.0 + g * g);
    float asinhG = sign(g) * log(abs(g) + r);   // asinh, kept exact for big negative slopes
    return ly * asinhG - k * r - ly * g;
}

// The waves' normal in the Level Select Light, as RiverRippleAreaNormalLight, blurred across the
// waves: seven stretches along Across, Reach either side, weighted 1-6-15-20-15-6-1 (a soft bell).
// Each stretch gives the light AVERAGED across it, not read at one point — with a strong Normal
// Strength the light flips from lit to dark within a sliver far thinner than a stretch, and seven
// point reads drew that flip seven times over, as hard steps. Darkened in the baked shadows as the
// unblurred one is.
float RiverRippleAreaSoftNormalLight(float3 WorldPos, float Reach, float2 Across)
{
    if (_LevelSelectLightStrength <= 0.0) return 0.0;

    float3 toLight = _LevelSelectLightPosition.xyz - WorldPos;
    float3 l = dot(toLight, toLight) > 1e-8 ? normalize(toLight) : float3(0.0, 1.0, 0.0);
    float  k = dot(Across, l.xz);

    // Nine heights, a third of Reach apart. The slope between each neighbouring pair belongs to the
    // point halfway between them; the seven stretches run from one of those halfway points to the
    // next, centred where the seven lit points used to be.
    float gap = max(Reach / 3.0, 1e-4);   // not "step": that's an HLSL intrinsic
    float h[9];
    [unroll] for (int i = 0; i < 9; i++)
        h[i] = RiverRippleAreaNormalHeight(WorldPos.xz + Across * ((i - 4) * gap));

    float g[8], total[8];
    [unroll] for (int m = 0; m < 8; m++)
    {
        g[m]     = (h[m + 1] - h[m]) / gap;
        total[m] = RiverRippleAreaLightTotal(g[m], k, l.y);
    }

    static const float weight[7] = { 1.0, 6.0, 15.0, 20.0, 15.0, 6.0, 1.0 };
    float sum = 0.0;
    [unroll] for (int j = 0; j < 7; j++)
    {
        float span = g[j + 1] - g[j];
        float avg;
        // The totals grow with the slope, so "hardly any change" is judged against the slope's size:
        // below that the difference of two big totals is float noise.
        if (abs(span) > 1e-2 * (1.0 + max(abs(g[j]), abs(g[j + 1]))))
            avg = (total[j + 1] - total[j]) / span;
        else
        {
            // Hardly any change in slope across the stretch: its light is the light at its middle.
            float gm = 0.5 * (g[j] + g[j + 1]);
            avg = (l.y - k * gm) * rsqrt(1.0 + gm * gm) - l.y;
        }
        sum += avg * weight[j];
    }
    float light = sum / 64.0 * 0.5 * _LevelSelectLightStrength;

    float  gMid = (h[5] - h[3]) / (2.0 * gap);
    float3 mid  = normalize(float3(-Across.x * gMid, 1.0, -Across.y * gMid));

    float3 lit;
    LevelSelectShadow_float(float3(1.0, 1.0, 1.0), mid, WorldPos, lit);
    return light * lit.x;
}

// The Ripple Areas on the water's colour: Up/Down Brightness and the normal in the light, signed —
// blurred where the area has Normal Softness, exact where it has none.
float RiverRippleAreas(float3 WorldPos)
{
    float  reach;
    float2 across;
    bool   blur = RiverRippleAreaBlur(WorldPos.xz, reach, across);

    float height, shade;
    float2 slope;
    RiverRippleAreaSum(WorldPos.xz, !blur, height, shade, slope);
    return shade + (blur ? RiverRippleAreaSoftNormalLight(WorldPos, reach, across)
                         : RiverRippleAreaNormalLight(WorldPos, slope));
}

// The lake's water lifted by the same wave, in the VERTEX stage — what the RiverRippleAreaDisplace
// subgraph feeds the water graph's Vertex Position. Lake water only (UV2.w is 3 on a lake): a
// river's ribbon and a pool's fan are far too sparse to carry waves this fine, so they stay flat.
// How smooth the waves come out is the lake water's own grid — Complexity > Lakes > Water Cell
// Size — which wants to be a quarter of the Spacing or finer. The boat rises by exactly this
// (RippleAreas.HeightAt), off the flat collider underneath.
void RiverRippleAreaDisplace_float(float3 PositionOS, float4 FlowData, out float3 Out)
{
    Out = PositionOS;
    if (FlowData.w < 2.5 || _RiverRippleAreaCount < 0.5) return;

    float3 ws = TransformObjectToWorld(PositionOS);
    float height, shade;
    float2 slope;
    RiverRippleAreaSum(ws.xz, false, height, shade, slope);
    ws.y += height;
    Out = TransformWorldToObject(ws);
}

void RiverRippleAreaDisplace_half(half3 PositionOS, half4 FlowData, out half3 Out)
{
    float3 o;
    RiverRippleAreaDisplace_float(PositionOS, FlowData, o);
    Out = (half3)o;
}

// 1 near the boat, easing down to 1 - Amount past Radius + Feather. Multiplies the grain's and the
// Wave Bands' strengths, so 1 everywhere at Amount 0 and the water is exactly as it was.
float RiverDistanceSoften(float3 WorldPos)
{
    if (_RiverDistanceSoftenAmount <= 0.0) return 1.0;
    float d = length(WorldPos.xz - _LevelSelectBoatPosition.xz);
    float t = saturate((d - _RiverDistanceSoftenRadius) / max(_RiverDistanceSoftenFeather, 0.0001));
    return 1.0 - saturate(_RiverDistanceSoftenAmount) * RiverEdgeSmootherStep(t);
}

// The band mask where the Ripple Areas have pushed the bands to (RiverWaveBandTaps): both copies'
// masks blended while they're being carried, just the one otherwise.
float RiverWaveBandMaskPushed(RiverRippleTaps t)
{
    float m = RiverWaveBandMask(t.P0) * t.W0;
    if (t.W1 > 0.0) m += RiverWaveBandMask(t.P1) * t.W1;
    return m;
}

// The ridges' light, likewise read where the bands have been pushed to, so they stay on the bands.
float RiverWaveBandBoatBumpPushed(RiverRippleTaps t)
{
    float b = RiverWaveBandBoatBump(t.P0) * t.W0;
    if (t.W1 > 0.0) b += RiverWaveBandBoatBump(t.P1) * t.W1;
    return b;
}

float RiverWaveBands(float3 WorldPos, RiverRippleTaps t)
{
    if (_RiverWaveBandStrength <= 0.0) return 0.0;

    float soften   = RiverDistanceSoften(WorldPos);
    float bandMask = RiverWaveBandMaskPushed(t);
    float bands    = bandMask * _RiverWaveBandStrength * soften;

    // (1 - 2 * bandMask) runs +1 in open water to -1 on a band — add in the gaps, take away on the
    // bands. Lifted to 0..1 so the gaps speckle evenly instead of half the field pushing below zero.
    // Pushed with the bands, so it rides along on them.
    if (_RiverWaveBandGrainStrength > 0.0001)
    {
        float  speck = max(_RiverWaveBandGrainSize, 0.0001);
        float  n0    = RiverEdgeGradientNoise(t.P0.xz / speck);
        float  n1    = t.W1 > 0.0 ? RiverEdgeGradientNoise(t.P1.xz / speck) : 0.0;
        float  grain = saturate(RiverRippleTapsNoise(n0, n1, t, speck) + 0.5);
        bands += grain * _RiverWaveBandGrainStrength * soften * (1.0 - 2.0 * bandMask);
    }

    return max(bands, 0.0);
}

void RiverEdgeRipples_float(
    float4 EdgeData,
    float4 FlowData,
    float3 WorldPos,
    float4 MouthData,
    out float  Ripples,
    out float  Edge,
    out float  Mask,
    out float  Fade,
    out float3 Debug,
    out float  DebugMix)
{
    // First, so everything after — grain, fades, bands, lines and rings — reads the block's numbers.
    RiverEdgeBlocks(EdgeData, FlowData, WorldPos);

    RiverEdgeLines(EdgeData, FlowData, WorldPos, MouthData, Ripples, Edge, Mask, Fade, Debug, DebugMix);

    // A river's first stretch past a pool hands over from the pool's rings. Only on a framed
    // river with edge data — a pool's water, or water with no frame, has nothing to hand over.
    bool river = FlowData.w > 0.5 && FlowData.w < 1.5;
    if (river && Fade > 0.0) RiverJoinOverlap(WorldPos.xz, Edge, MouthData, Ripples, Mask);

    // ── The edges over the bands ─────────────────────────────────────────────
    // The edge lines and pool rings sit ON TOP: the bands are taken out wherever a line is lit, by
    // as much as it is lit, so where the two cross the line draws rather than the two adding up
    // brighter. Between the lines the bands show at full.
    // Read before the bands go in, so the bump below is taken out by the same lines.
    float cover = saturate(Ripples / max(_RiverEdgeRippleStrength, 0.0001));

    // Where the lake's Ripple Areas have pushed the bands to — once, for the bands and their bump.
    RiverRippleTaps bandTaps = RiverWaveBandTaps(WorldPos);

    float bands = RiverWaveBands(WorldPos, bandTaps);
    if (bands > 0.0)
    {
        Ripples += bands * (1.0 - cover);
    }

    // The bands' ridges in the boat's light, light side and dark side. Signed, so Ripples can go
    // below 0 here — it is added onto the water's colour before the lighting, so that darkens it.
    // Not part of the boost below: Facing Strength alone says how strong it is.
    float bump = RiverWaveBandBoatBumpPushed(bandTaps) * (1.0 - cover);

    // The Ripple Areas' waves, crests lighter and troughs darker — signed, like the bump, and
    // under the edge lines and pool rings the same way the bands are.
    float rippleAreas = RiverRippleAreas(WorldPos) * (1.0 - cover);

    // ── The boat's light on the lines ────────────────────────────────────────
    // Inside the boat light's pool the bands and ripples together come out brighter, by the pool's
    // own shape, so they fade back to normal over the light's Softness. Last, so the bands' cover
    // above still reads the unboosted lines. 0 leaves the water as it was.
    if (_LevelSelectBoatLightWaterLines > 0.0)
    {
        Ripples *= 1.0 + _LevelSelectBoatLightWaterLines * LevelSelectBoatLightPool(WorldPos);
    }

    Ripples += bump + rippleAreas;
}

// Shader Graph appends _float or _half to the function name depending on graph precision, and a
// File custom function has to supply whichever it asks for. Forwards to the float version — the
// globals are float and the maths is cheap.
void RiverEdgeRipples_half(
    half4 EdgeData,
    half4 FlowData,
    half3 WorldPos,
    half4 MouthData,
    out half  Ripples,
    out half  Edge,
    out half  Mask,
    out half  Fade,
    out half3 Debug,
    out half  DebugMix)
{
    float  r, e, m, f, dm;
    float3 d;
    RiverEdgeRipples_float(EdgeData, FlowData, WorldPos, MouthData, r, e, m, f, d, dm);
    Ripples  = (half)r;
    Edge     = (half)e;
    Mask     = (half)m;
    Fade     = (half)f;
    Debug    = (half3)d;
    DebugMix = (half)dm;
}

// ── The grain, last ──────────────────────────────────────────────────────────
// The grain on the water's FINISHED colour, lit and shadowed, so it goes near the end of the water
// graph — after the boat light, before the White Fade — and can see how dark the water has come
// out. It weighs by that darkness: full Strength and Alpha on black, none on white, so the grain
// lives in the darks and leaves the lit water and the white lines clean. (Laid on before the
// lighting, as it used to be, the lighting multiplied it — strongest in the lights.)
//
// One still gradient noise field over every water, river and pool alike. The noise runs about
// ±0.5, doubled so Strength is roughly the most it moves the colour. The alpha thins where the
// grain runs dark: 0 leaves the alpha alone, 1 takes the darkest of the grain fully clear while
// its lightest stays solid. Its own subgraph, River Water Grain.
void RiverWaterGrain_float(float3 In, float InAlpha, float3 WorldPos, out float3 Out, out float OutAlpha)
{
    Out      = In;
    OutAlpha = InAlpha;

    if (abs(_RiverEdgeRippleGrainStrength) <= 0.0001 && _RiverEdgeRippleGrainAlpha <= 0.0001
        && _RiverEdgeRippleGrainAlphaInner <= 0.0001) return;

    // Grain Alpha round the boat: Inner at the boat, easing smoothly out to Grain Alpha at Grain
    // Alpha Radius.
    float grainAlpha = _RiverEdgeRippleGrainAlpha;
    if (abs(_RiverEdgeRippleGrainAlphaInner - _RiverEdgeRippleGrainAlpha) > 0.0001)
    {
        float bd     = length(WorldPos.xz - _LevelSelectBoatPosition.xz);
        float radius = max(_RiverEdgeRippleGrainAlphaRadius, 0.0001);
        float h      = RiverEdgeSmootherStep(1.0 - saturate(bd / radius));
        grainAlpha   = lerp(_RiverEdgeRippleGrainAlpha, _RiverEdgeRippleGrainAlphaInner, h);
    }

    // Read where the lake's Ripple Areas have pushed the grain to (Grain — Ripple Movement).
    float2 rockDir = 0.0, carryDir = 0.0;
    if (RiverRippleMovementOn(_RiverEdgeRippleGrainRippleRock, _RiverEdgeRippleGrainRippleCarry))
        RiverRippleAreaPush(WorldPos.xz, rockDir, carryDir);
    RiverRippleTaps grainTaps = RiverRippleTapsFor(WorldPos, rockDir, carryDir,
        _RiverEdgeRippleGrainRippleRock, _RiverEdgeRippleGrainRippleCarry, _RiverEdgeRippleGrainRippleCarryCycle);

    float speck = max(_RiverEdgeRippleGrainSize, 0.0001);
    float n0    = RiverEdgeGradientNoise(grainTaps.P0.xz / speck);
    float n1    = grainTaps.W1 > 0.0 ? RiverEdgeGradientNoise(grainTaps.P1.xz / speck) : 0.0;
    float noise = RiverRippleTapsNoise(n0, n1, grainTaps, speck);
    float dark  = 1.0 - saturate(dot(In, float3(0.299, 0.587, 0.114)));

    // Off the wave bands: each band keeps only its own grain, so the two never sit on top of each
    // other. The mask is read where the bands themselves are drawn — through the same Low Resolution
    // step — so the clean stripe lines up with the band, block for block. The two data slots are
    // throwaways; only the position's step matters here.
    if (_RiverWaveBandStrength > 0.0)
    {
        float4 unusedEdge = 0.0;
        float4 unusedFlow = 0.0;
        float3 bandPos    = WorldPos;
        RiverEdgeBlocks(unusedEdge, unusedFlow, bandPos);
        dark *= 1.0 - RiverWaveBandMaskPushed(RiverWaveBandTaps(bandPos));
    }

    // Distance From Boat lessens both the colour and the alpha grain alike.
    float soften = RiverDistanceSoften(WorldPos);

    Out      = max(In + noise * 2.0 * _RiverEdgeRippleGrainStrength * soften * dark, 0.0);
    OutAlpha = InAlpha * (1.0 - saturate(grainAlpha) * soften * saturate(0.5 - noise) * dark);
}

void RiverWaterGrain_half(half3 In, half InAlpha, float3 WorldPos, out half3 Out, out half OutAlpha)
{
    float3 o;
    float  a;
    RiverWaterGrain_float(In, InAlpha, WorldPos, o, a);
    Out      = (half3)o;
    OutAlpha = (half)a;
}

#endif
