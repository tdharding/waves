// How the level select's landscape hills are shaded.
//
// The same idea as the river runs' stone, kept entirely separate from it: stone VARIANTS (A–D
// always, more added in the tuner), each a colour with its own grain, and DESIGNATIONS that each
// wear one of them.
//
// The ground can be PAINTED Red, Blue or Yellow on the Texture tab of the designer's Landscape
// Maps. Each colour is a designation; unpainted ground is the Landscape designation. The painting
// is read here, blended between its cells, so a pixel can be part one designation and part
// another (Soften Edges, on the designer's Texture tab). Nothing else — height, steepness, the rocky noise — picks a variant.
//
// Every setting is a bare $Global pushed each frame by LandscapeShadingSettings — there is no
// property block behind any of them, so nothing here has a material value to fall back on.
// Authored in Tools > Waves > Level Select Landscape Tuner.

#ifndef LANDSCAPE_SHADING_INCLUDED
#define LANDSCAPE_SHADING_INCLUDED

// What the landscape starts as, under every variant. Alpha is ignored.
float4 _LandscapeBaseColour;

// The most variants there can be. Must match LandscapeShadingSettings.MaxVariants.
#define LANDSCAPE_VARIANTS 16

// Each variant's colour, by its place in the list (0 A, 1 B …). Alpha is how much it covers the
// base colour.
float4 _LandscapeVariantColours[LANDSCAPE_VARIANTS];

// Each variant's grain: x size in metres per noise cell (0 turns it off), y strength.
float4 _LandscapeVariantGrains[LANDSCAPE_VARIANTS];

// Which variant each designation wears, by its place in the list. x Landscape, y Red, z Blue,
// w Yellow.
float4 _LandscapeDesignationVariants;

// Which variant the Landscape Natural River Runs wear (their pools and pool rim walls too), by its
// place in the list. Below zero they follow the ground underneath, painted or not.
float  _LandscapeNaturalRunVariant;

// The Natural River Basin: the natural runs and pools under the water and up the bank. Its
// variant, below zero following the ground as Natural Runs can; x Reach, y Fade, in metres above
// the water. The height comes in on UV2.y, known where UV2.z is 1 (LandscapeShadingSettings.
// BasinHeightKnown) — a pool rim wall, or a run built before the basin, has none.
float  _LandscapeBasinVariant;
float4 _LandscapeBasin;

// The variant a natural run's or pool's outer faces wear — outer walls, outer flare, the outer half
// of a rounded rim, underside, ends — marked UV2.z = 2 (LandscapeShadingSettings.NaturalOuterFace).
// Below zero they follow the ground underneath. Never basin.
float  _LandscapeNaturalOuterVariant;

// Which variant the NomKabar trees and the Blob Structures wear, by its place in the list. Neither
// is ever painted.
float  _LandscapeTreeVariant;
float  _LandscapeBlobStructureVariant;

// Which variant the Landscape Natural lakes and their islands wear (UV2.x 4 and 5). Never painted.
float  _LandscapeLakeVariant;
float  _LandscapeLakeIslandVariant;

// The lakes' and the islands' own Basin, as the Natural Runs have theirs: the variant (never
// following the ground — they are never painted), and x Reach, y Fade in metres above the water.
// The height comes in on UV2.y where UV2.z is 1; a lake's outer faces are UV2.z 2 and never basin.
float  _LandscapeLakeBasinVariant;
float4 _LandscapeLakeBasin;
float  _LandscapeLakeIslandBasinVariant;
float4 _LandscapeLakeIslandBasin;

// The painted Texture map, pushed by LandscapeTool: one texel per cell, r Red, g Blue, b Yellow,
// each how much of the cell that colour is (Blend on the designer's Texture tab feathers them).
// Area: xy the min world X/Z it lies from, zw one over its width and depth. Size: xy the cells,
// z 1 when something is painted — at 0 everything is Landscape and the map is never read.
TEXTURE2D(_LandscapePaintMap);
float4 _LandscapePaintArea;
float4 _LandscapePaintSize;

// The light — the scene's LevelSelectLight object, shared with the river runs: where it stands
// and how strong it is.
float4 _LevelSelectLightPosition;
float  _LevelSelectLightStrength;

// The boat's light, added over it on the hills (not the trees, nor the spikes).
#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectBoatLight.hlsl"

// For the Shadow Key handed on to the Level Select Shadow: which variants' Shadow Gradients.
#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectShadow.hlsl"

// Which way the noise leans in the cell at p — arithmetic rather than a sine, so every machine
// agrees where the grain is.
float2 LandscapeNoiseDir(float2 p)
{
    p = fmod(p, 289.0);
    float x = fmod((34.0 * p.x + 1.0) * p.x, 289.0) + p.y;
    x = fmod((34.0 * x + 1.0) * x, 289.0);
    x = frac(x / 41.0) * 2.0 - 1.0;
    return normalize(float2(x - floor(x + 0.5), abs(x) - 0.5));
}

// Gradient noise about zero, the same shape as the Gradient Noise node.
float LandscapeGradientNoise(float2 p)
{
    float2 ip = floor(p);
    float2 fp = frac(p);

    float d00 = dot(LandscapeNoiseDir(ip),                    fp);
    float d01 = dot(LandscapeNoiseDir(ip + float2(0.0, 1.0)), fp - float2(0.0, 1.0));
    float d10 = dot(LandscapeNoiseDir(ip + float2(1.0, 0.0)), fp - float2(1.0, 0.0));
    float d11 = dot(LandscapeNoiseDir(ip + float2(1.0, 1.0)), fp - float2(1.0, 1.0));

    fp = fp * fp * fp * (fp * (fp * 6.0 - 15.0) + 10.0);
    return lerp(lerp(d00, d10, fp.x), lerp(d01, d11, fp.x), fp.y);
}

// What one variant's grain multiplies its colour by — about 1, so graining never darkens overall.
//
// Laid on from three sides and blended by which way the surface faces. Laid only from above, the
// grain would smear into long streaks down a cliff, which is exactly where it is most visible.
float LandscapeGrain(float3 worldPos, float3 n, float size, float strength)
{
    if (size <= 0.0 || strength <= 0.0) return 1.0;

    float3 w = abs(n);
    w = w * w * w * w;
    w /= max(w.x + w.y + w.z, 1e-5);

    float noise = LandscapeGradientNoise(worldPos.zy / size) * w.x
                + LandscapeGradientNoise(worldPos.xz / size) * w.y
                + LandscapeGradientNoise(worldPos.xy / size) * w.z;

    return max(0.0, 1.0 + noise * 2.0 * strength);
}

// How much of a point each designation has: x Landscape (unpainted), y Red, z Blue, w Yellow,
// adding up to 1.
//
// The painted cells are read smoothly between their centres — Catmull-Rom, the height map's own
// curve — so an unblended edge fades across about a cell, and a blended one as far as it was
// blurred. Where the colours together come to more than all of the pixel they share it out;
// whatever they leave is the unpainted Landscape.
//
// LandscapeMaps.PaintWeights is the same maths in C#, for the designer's canvas — change one,
// change the other.

// Catmull-Rom's four weights along each axis, for the cells at -1, 0, +1 and +2 round uv (in
// cells, centres on whole numbers); i is the cell at 0. Shared by the landscape's and the
// islands' Texture maps.
void LandscapePaintTaps(float2 uv, out float2 i, out float wx[4], out float wz[4])
{
    i = floor(uv);
    float2 t  = uv - i;
    float2 t2 = t * t, t3 = t2 * t;
    float2 w0 = 0.5 * (-t + 2.0 * t2 - t3);
    float2 w1 = 0.5 * (2.0 - 5.0 * t2 + 3.0 * t3);
    float2 w2 = 0.5 * (t + 4.0 * t2 - 3.0 * t3);
    float2 w3 = 0.5 * (-t2 + t3);
    wx[0] = w0.x; wx[1] = w1.x; wx[2] = w2.x; wx[3] = w3.x;
    wz[0] = w0.y; wz[1] = w1.y; wz[2] = w2.y; wz[3] = w3.y;
}

// The three colours read, as shares of the pixel: x the unpainted rest, then Red, Blue, Yellow.
float4 LandscapePaintShares(float3 painted)
{
    float3 kept = saturate(painted);

    float sum = kept.r + kept.g + kept.b;
    if (sum > 1.0) { kept /= sum; sum = 1.0; }
    return float4(1.0 - sum, kept);
}

float4 LandscapePaintWeights(float3 worldPos)
{
    if (_LandscapePaintSize.z < 0.5) return float4(1.0, 0.0, 0.0, 0.0);

    int2   cells = (int2)(_LandscapePaintSize.xy + 0.5);
    float2 uv    = (worldPos.xz - _LandscapePaintArea.xy) * _LandscapePaintArea.zw * _LandscapePaintSize.xy - 0.5;
    float2 i;
    float  wx[4], wz[4];
    LandscapePaintTaps(uv, i, wx, wz);

    float3 painted = float3(0.0, 0.0, 0.0);
    [unroll]
    for (int z = 0; z < 4; z++)
    {
        [unroll]
        for (int x = 0; x < 4; x++)
        {
            int2 c = clamp((int2)i + int2(x - 1, z - 1), int2(0, 0), cells - 1);
            painted += wx[x] * wz[z] * LOAD_TEXTURE2D(_LandscapePaintMap, c).rgb;
        }
    }
    return LandscapePaintShares(painted);
}

// A lake island's own Texture map — painted from its Island Preset, handed to each island's ground
// by its LakeIslandTextureMap (a MaterialPropertyBlock: nothing else ever sets these, so everything
// else reads 0 and is never island-painted). The map lies in the preset's own space, round the
// island's middle at Scale 1 and no Turn, so it turns and scales with the island.
//   Frame  xy the island's middle (world X/Z), zw cos and sin of minus its Turn, over its size
//   Area   xy the map's min corner in the preset's space, zw one over its width/depth
//   Size   xy the cells, z 1 when something is painted
TEXTURE2D(_IslandPaintMap);
float4 _IslandPaintFrame;
float4 _IslandPaintArea;
float4 _IslandPaintSize;

// How much of a point on an island is the unpainted Lake Islands variant (x), Red, Blue and Yellow.
// The same read as LandscapePaintWeights, from the island's map.
float4 IslandPaintWeights(float3 worldPos)
{
    if (_IslandPaintSize.z < 0.5) return float4(1.0, 0.0, 0.0, 0.0);

    float2 d     = worldPos.xz - _IslandPaintFrame.xy;
    float2 local = float2(d.x * _IslandPaintFrame.z - d.y * _IslandPaintFrame.w,
                          d.x * _IslandPaintFrame.w + d.y * _IslandPaintFrame.z);
    int2   cells = (int2)(_IslandPaintSize.xy + 0.5);
    float2 uv    = (local - _IslandPaintArea.xy) * _IslandPaintArea.zw * _IslandPaintSize.xy - 0.5;
    float2 i;
    float  wx[4], wz[4];
    LandscapePaintTaps(uv, i, wx, wz);

    float3 painted = float3(0.0, 0.0, 0.0);
    [unroll]
    for (int z = 0; z < 4; z++)
    {
        [unroll]
        for (int x = 0; x < 4; x++)
        {
            int2 c = clamp((int2)i + int2(x - 1, z - 1), int2(0, 0), cells - 1);
            painted += wx[x] * wz[z] * LOAD_TEXTURE2D(_IslandPaintMap, c).rgb;
        }
    }
    return LandscapePaintShares(painted);
}

// The variant at a place in the list, clamped into it.
int LandscapeVariantIndex(float variant)
{
    return clamp((int)(variant + 0.5), 0, LANDSCAPE_VARIANTS - 1);
}

// The grained colour of the variant at this place in the list (0 A, 1 B …), laid over the base
// colour by its alpha. The grain is the variant's alone; the base underneath stays clean.
float3 LandscapeVariant(float variant, float3 worldPos, float3 n)
{
    int    v      = LandscapeVariantIndex(variant);
    float4 colour = _LandscapeVariantColours[v];
    float4 grain  = _LandscapeVariantGrains[v];

    return lerp(_LandscapeBaseColour.rgb, colour.rgb * LandscapeGrain(worldPos, n, grain.x, grain.y),
                saturate(colour.a));
}

// ── The decals ─────────────────────────────────────────────────────
//
// Hand-drawn marks stamped over the landscape, the spikes and the trees — a simpler copy of the
// river runs' decal groups (RiverRunShading.hlsl), kept entirely apart from them: no sort order,
// nothing above the lighting. Each group is laid onto the ground by its Blend Mode, the later
// group on top, under the light.
//
// Every drawing in the landscape decal folder is gathered onto ONE sheet of equal cells, because
// the drawing is picked per pixel — a texture per drawing would mean every one bound and read.
// The groups are scattered (or tiled) on all three of the world's planes and mixed by how much
// the surface faces each, so a decal carries over a hillside or round a tree arm without a cut.
//
// Which groups draw where is the variant: each of A–D ticks its groups, a bit per group, and
// whatever wears that variant takes them. The trees and the Blob Structures share the landscape's
// material and each wear their own designation's variant; they say which they are in UV2.x (1 a
// tree, 3 a blob), so they are never painted. The tiles carry no UV2 and read 0, the landscape.

TEXTURE2D(_LandscapeDecalSheet);
SAMPLER(sampler_LandscapeDecalSheet);

// x columns, y rows, z how many cells hold a drawing, w pixels down one cell. z at zero is what
// keeps the decals inert before a sheet has been pushed.
float4 _LandscapeDecalLayout;

// Must match LandscapeShadingSettings.MaxDecalGroups and MaxDecalPicks.
#define LANDSCAPE_DECAL_GROUPS 8
#define LANDSCAPE_DECAL_PICKS  64

// x Spacing, y and z the smallest and largest Scale, w Amount.
float4 _LandscapeDecalGroupScatter[LANDSCAPE_DECAL_GROUPS];

// x Opacity, y the share given a random quarter turn, z the first of the group's picks, w how many.
float4 _LandscapeDecalGroupLook[LANDSCAPE_DECAL_GROUPS];

// x Tiled (1 on). y the Blend Tiles noise scale in metres, 0 off. z its softness. w the seed.
float4 _LandscapeDecalGroupTiling[LANDSCAPE_DECAL_GROUPS];

// Each group's Blend Mode, by the number of DecalBlendMode in RiverRunShadingSettings — the same
// list the runs use. Add new modes at the end there and here together.
float _LandscapeDecalGroupBlend[LANDSCAPE_DECAL_GROUPS];

#define LANDSCAPE_DECAL_BLEND_NORMAL    0
#define LANDSCAPE_DECAL_BLEND_MULTIPLY  1
#define LANDSCAPE_DECAL_BLEND_SCREEN    2
#define LANDSCAPE_DECAL_BLEND_ADD       3
#define LANDSCAPE_DECAL_BLEND_SUBTRACT  4
#define LANDSCAPE_DECAL_BLEND_OVERLAY   5
#define LANDSCAPE_DECAL_BLEND_SOFTLIGHT 6

// Which groups each variant takes, by its place in the list — one bit per group as a whole
// number in a float. Whatever wears a variant — a designation, the spikes — takes its groups.
float _LandscapeDecalVariantMasks[LANDSCAPE_VARIANTS];

// Whether bit g of a designation's mask is set — read by arithmetic, which every target answers
// the same.
float LandscapeDesignationBit(float mask, int g)
{
    return fmod(floor(mask / exp2((float)g)), 2.0);
}

// How much of a pixel group g draws on: each designation's weight here, if it ticks the group.
// masks and weights pair up component by component.
float LandscapeGroupWeight(float4 masks, float4 weights, int g)
{
    return weights.x * LandscapeDesignationBit(masks.x, g)
         + weights.y * LandscapeDesignationBit(masks.y, g)
         + weights.z * LandscapeDesignationBit(masks.z, g)
         + weights.w * LandscapeDesignationBit(masks.w, g);
}

// The sheet cells every group picks among, each group's a run of this list.
float _LandscapeDecalPicks[LANDSCAPE_DECAL_PICKS];

// The transparent pixels round each drawing on the sheet. Must match the library's Padding.
#define LANDSCAPE_DECAL_PADDING 2.0

// How far blended tiles' borders can wander off the cell edge, as a share of a tile — the same
// fixed number as the runs'.
#define LANDSCAPE_DECAL_TILE_WANDER 0.5

// How hard the three planes' mix is pulled toward whichever the surface faces most, and the share
// under which a plane is dropped altogether — the runs' numbers, for the runs' reasons.
#define LANDSCAPE_DECAL_SHARPEN     4.0
#define LANDSCAPE_DECAL_PLANE_FLOOR 0.02

// Four independent numbers from one grid cell, by arithmetic alone, so every machine agrees where
// the decals stand. x whether the place is taken, yz where in its cell, w how big.
float4 LandscapeDecalHash(float2 c)
{
    float4 p = frac(c.xyxy * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p += dot(p, p.wzxy + 33.33);
    return frac((p.xxyz + p.yzzw) * p.zywx);
}

// One group's decals at one point on ONE of the three planes: rgb already times its coverage,
// a the coverage. uv is the world position flattened onto the plane, in metres; footprint how
// much of it one screen pixel covers, taken by the caller before anything was skipped.
float4 LandscapeDecals(float2 uv, float footprint, float4 scatter, float4 look, float4 tiling)
{
    float4 nothing = float4(0.0, 0.0, 0.0, 0.0);

    float2 grid    = _LandscapeDecalLayout.xy;
    int    held    = (int)(_LandscapeDecalLayout.z + 0.5);
    float  cellPix = _LandscapeDecalLayout.w;

    float spacing   = scatter.x;
    float amount    = scatter.w;
    float largest   = max(scatter.y, scatter.z);
    float small     = min(scatter.y, scatter.z);
    float rotation  = look.y;
    float firstPick = look.z;
    float pickCount = look.w;

    // Tiled: every place taken and every decal exactly as wide as its cell.
    bool tile = tiling.x > 0.5;
    if (tile) { amount = 1.0; small = spacing; largest = spacing; }

    if (held <= 0 || grid.x < 1.0 || grid.y < 1.0 || cellPix < 1.0) return nothing;
    if (spacing <= 0.0 || amount <= 0.0 || largest <= 0.0)          return nothing;
    if (pickCount < 0.5)                                            return nothing;

    float2 shift = tiling.w * float2(37.0, 59.0);

    // The rings of neighbouring cells whose decals could reach this pixel, from the group's
    // uniforms only, held to three. A tile never leaves its own cell.
    int rings = tile ? 0 : clamp(1 + (int)floor(largest / (2.0 * spacing)), 1, 3);

    float2 home = floor(uv / spacing);
    int    lo   = -rings;
    int    hi   = rings;

    // Blend Tiles: which tile shows is decided at a position pushed about by gradient noise, and
    // the four tiles round the nearest corner of it share the pixel. Each is still read at this
    // pixel's own place in its grid, so the drawings need to tile.
    bool   blendOn = tile && tiling.y > 0.0;
    float2 blend   = float2(0.0, 0.0);
    if (blendOn)
    {
        float2 n = uv / tiling.y + shift;
        float2 push = float2(LandscapeGradientNoise(n),
                             LandscapeGradientNoise(n + float2(17.31, -41.7)));
        float2 q = uv / spacing + push * LANDSCAPE_DECAL_TILE_WANDER - 0.5;

        float soft = max(saturate(tiling.z) * 0.5, 1e-3);
        blend = smoothstep(0.5 - soft, 0.5 + soft, frac(q));
        home  = floor(q);
        lo    = 0;
        hi    = 1;
    }

    float4 over = nothing;

    for (int y = lo; y <= hi; y++)
    {
        for (int x = lo; x <= hi; x++)
        {
            float2 c = home + float2(x, y);
            float4 h = LandscapeDecalHash(c + shift);

            if (!tile && h.x > amount) continue;

            float size = lerp(small, largest, h.w);
            if (size <= 1e-5) continue;

            // Where this pixel falls across the decal, 0 to 1 either way.
            float2 local;
            float  share = 1.0;
            if (blendOn)
            {
                share = (x == 0 ? 1.0 - blend.x : blend.x) * (y == 0 ? 1.0 - blend.y : blend.y);
                if (share < 1e-4) continue;
                local = frac(uv / spacing);
            }
            else if (tile)
            {
                local = saturate(uv / spacing - c);
            }
            else
            {
                float2 centre = (c + h.yz) * spacing;
                local = (uv - centre) / size + 0.5;
                if (any(local < 0.0) || any(local > 1.0)) continue;
            }

            // Which of the group's drawings this place drew, and its cell on the sheet.
            float4 h2  = LandscapeDecalHash(c + shift + 19.19);
            int   at   = (int)(firstPick + min(floor(h2.x * pickCount), pickCount - 1.0));
            float slot = min(_LandscapeDecalPicks[clamp(at, 0, LANDSCAPE_DECAL_PICKS - 1)],
                             (float)held - 1.0);

            // A quarter turn for the share Rotation Amount asks for, by 90, 180 or 270.
            if (h2.y < rotation)
            {
                int turns = min(1 + (int)floor(h2.z * 3.0), 3);
                local = turns == 1 ? float2(local.y, 1.0 - local.x)
                      : turns == 2 ? 1.0 - local
                                   : float2(1.0 - local.y, local.x);
            }
            float2 cell = float2(fmod(slot, grid.x), floor(slot / grid.x));

            // An EXPLICIT mip, which is what makes a read inside all the skipping above legal.
            float lod = log2(max(footprint * cellPix / size, 1e-5));
            lod = clamp(lod, 0.0, log2(cellPix) - 1.0);

            // A tile reads only its drawing, never the transparent padding round it, or every
            // join shows as a hairline.
            if (tile)
            {
                lod = clamp(lod, 0.0, max(log2(cellPix) - 3.0, 0.0));
                float texel = exp2(ceil(lod));
                float inset = texel * (ceil(LANDSCAPE_DECAL_PADDING / texel) + 0.5);
                local = (inset + local * (cellPix - 2.0 * inset)) / cellPix;
            }

            float4 mark = SAMPLE_TEXTURE2D_LOD(_LandscapeDecalSheet, sampler_LandscapeDecalSheet,
                                               (cell + local) / grid, lod);

            // Blended tiles are shared out, not stacked.
            if (blendOn)
            {
                over += share * float4(mark.rgb * mark.a, mark.a);
                continue;
            }

            over.rgb = mark.rgb * mark.a + over.rgb * (1.0 - mark.a);
            over.a   = mark.a           + over.a   * (1.0 - mark.a);
        }
    }

    return over;
}

// One finished group, mixed as a single layer, laid onto the ground under it by the group's Blend
// Mode — the runs' RiverRunDecalBlendOnto. mixed is premultiplied, rgb already times its coverage
// in a, and each mode is faded in by that coverage, so where no decal is the ground is untouched.
float3 LandscapeDecalBlendOnto(float3 base, float4 mixed, int mode)
{
    float3 c = mixed.rgb;
    float  a = mixed.a;

    if (mode == LANDSCAPE_DECAL_BLEND_MULTIPLY) return base * (1.0 - a + c);
    if (mode == LANDSCAPE_DECAL_BLEND_SCREEN)   return base * (1.0 - c) + c;
    if (mode == LANDSCAPE_DECAL_BLEND_ADD)      return base + c;
    if (mode == LANDSCAPE_DECAL_BLEND_SUBTRACT) return max(base - c, 0.0);

    if (mode == LANDSCAPE_DECAL_BLEND_OVERLAY || mode == LANDSCAPE_DECAL_BLEND_SOFTLIGHT)
    {
        if (a < 1e-4) return base;
        float3 m = saturate(c / a);
        float3 b = saturate(base);

        float3 laid = mode == LANDSCAPE_DECAL_BLEND_OVERLAY
            ? lerp(2.0 * b * m, 1.0 - 2.0 * (1.0 - b) * (1.0 - m), step(0.5, b))
            : (1.0 - 2.0 * m) * b * b + 2.0 * m * b;
        return lerp(base, laid, a);
    }

    return c + base * (1.0 - a);
}

// Every group the variants' bits tick, laid onto the ground colour in list order by each one's
// Blend Mode, the later on top. masks are the four variants' bits, weights how much of this pixel
// wears each — a group fades with the share of the pixel whose variants tick it.
float3 LandscapeDecalsOnBlend(float3 ground, float3 worldPos, float3 n, float4 masks, float4 weights)
{
    // Every derivative taken up here, before a single plane or group has been skipped.
    float3 dx = ddx(worldPos);
    float3 dy = ddy(worldPos);

    float footXZ = max(length(float2(dx.x, dx.z)), length(float2(dy.x, dy.z)));
    float footZY = max(length(float2(dx.z, dx.y)), length(float2(dy.z, dy.y)));
    float footXY = max(length(float2(dx.x, dx.y)), length(float2(dy.x, dy.y)));

    float3 w = pow(max(abs(n), 1e-4), LANDSCAPE_DECAL_SHARPEN);
    w /= max(w.x + w.y + w.z, 1e-5);
    w  = step(LANDSCAPE_DECAL_PLANE_FLOOR, w) * w;
    w /= max(w.x + w.y + w.z, 1e-5);

    if (dot(step(0.5, masks), step(1e-5, weights)) < 0.5) return ground;

    [loop]
    for (int g = 0; g < LANDSCAPE_DECAL_GROUPS; g++)
    {
        float share = LandscapeGroupWeight(masks, weights, g);
        if (share <= 1e-5) continue;

        float4 scatter = _LandscapeDecalGroupScatter[g];
        float4 look    = _LandscapeDecalGroupLook[g];
        float4 tiling  = _LandscapeDecalGroupTiling[g];

        float4 mixed = float4(0.0, 0.0, 0.0, 0.0);
        if (w.y > 0.0) mixed += w.y * LandscapeDecals(worldPos.xz, footXZ, scatter, look, tiling);
        if (w.x > 0.0) mixed += w.x * LandscapeDecals(worldPos.zy, footZY, scatter, look, tiling);
        if (w.z > 0.0) mixed += w.z * LandscapeDecals(worldPos.xy, footXY, scatter, look, tiling);

        // Opacity once, on the finished mix, colour and coverage alike — and the share of the
        // pixel the group is drawn on.
        mixed *= saturate(look.x) * saturate(share);

        ground = LandscapeDecalBlendOnto(ground, mixed, (int)(_LandscapeDecalGroupBlend[g] + 0.5));
    }

    return ground;
}


// ── The normal map decals ──────────────────────────────────────────
//
// Real normal maps on a sheet of their own, laid out like the decal sheet but LINEAR, so a texel
// reads back as the direction it was drawn as — the landscape's copy of the river runs' normal map
// decal groups (RiverRunNormalDecalsOnStone), kept apart from them. Always tiled. They paint
// nothing: they bend the normal the light, the boat's light and the River Glow are worked out from.
// Which groups bend where is the designation, exactly as for the decals.

TEXTURE2D(_LandscapeNormalDecalSheet);
SAMPLER(sampler_LandscapeNormalDecalSheet);

// x columns, y rows, z how many cells hold a normal map, w pixels down one cell. z at zero keeps
// an unpushed sheet from bending anything, as with the decal sheet.
float4 _LandscapeNormalDecalLayout;

// Must match LandscapeShadingSettings.MaxNormalDecalGroups and MaxNormalDecalPicks.
#define LANDSCAPE_NORMAL_DECAL_GROUPS 8
#define LANDSCAPE_NORMAL_DECAL_PICKS  64

// Each normal map group: x the tile width in metres, y Strength — 1 the relief as drawn — z the
// first of its picks, w how many.
float4 _LandscapeNormalDecalGroupTiles[LANDSCAPE_NORMAL_DECAL_GROUPS];

// x the Blend Tiles noise scale in metres, 0 off. y its softness. z the seed.
float4 _LandscapeNormalDecalGroupBlend[LANDSCAPE_NORMAL_DECAL_GROUPS];

float _LandscapeNormalDecalPicks[LANDSCAPE_NORMAL_DECAL_PICKS];

// Which normal map groups each variant takes, by its place in the list, one bit per group.
float _LandscapeNormalDecalVariantMasks[LANDSCAPE_VARIANTS];

// One normal map group's tiles at one point on ONE of the three planes: the tangent normal's
// xy, -1 to 1 — how far the drawn relief leans along the plane's two axes. Zero is flat.
//
// The same tiling as a Tiled decal group: the same cells, the same pick per cell, the same Blend
// Tiles wander — so a colour group and a normal map group on the same Spacing and Seed line up.
float2 LandscapeNormalDecalTiles(float2 uv, float footprint, float spacing, float firstPick,
                                 float pickCount, float seed, float2 tileBlend)
{
    float2 grid    = _LandscapeNormalDecalLayout.xy;
    int    held    = (int)(_LandscapeNormalDecalLayout.z + 0.5);
    float  cellPix = _LandscapeNormalDecalLayout.w;

    if (held <= 0 || grid.x < 1.0 || grid.y < 1.0 || cellPix < 1.0) return float2(0.0, 0.0);
    if (spacing <= 0.0 || pickCount < 0.5)                           return float2(0.0, 0.0);

    float2 shift = seed * float2(37.0, 59.0);
    float2 home  = floor(uv / spacing);
    int    hi    = 0;

    // Blend Tiles: exactly as LandscapeDecals does it — the choice of tile wanders, the reads
    // stay square on the grid.
    bool   blendOn = tileBlend.x > 0.0;
    float2 blend   = float2(0.0, 0.0);
    if (blendOn)
    {
        float2 n = uv / tileBlend.x + shift;
        float2 push = float2(LandscapeGradientNoise(n),
                             LandscapeGradientNoise(n + float2(17.31, -41.7)));
        float2 q = uv / spacing + push * LANDSCAPE_DECAL_TILE_WANDER - 0.5;

        float soft = max(saturate(tileBlend.y) * 0.5, 1e-3);
        blend = smoothstep(0.5 - soft, 0.5 + soft, frac(q));
        home  = floor(q);
        hi    = 1;
    }

    // The mip, and the inset that keeps every read clear of the padding round the cell — the
    // tile's own, from LandscapeDecals.
    float lod = log2(max(footprint * cellPix / spacing, 1e-5));
    lod = clamp(lod, 0.0, max(log2(cellPix) - 3.0, 0.0));
    float texel = exp2(ceil(lod));
    float inset = texel * (ceil(LANDSCAPE_DECAL_PADDING / texel) + 0.5);

    float2 lean = float2(0.0, 0.0);

    for (int y = 0; y <= hi; y++)
    {
        for (int x = 0; x <= hi; x++)
        {
            float2 c = home + float2(x, y);

            float  share = 1.0;
            float2 local;
            if (blendOn)
            {
                share = (x == 0 ? 1.0 - blend.x : blend.x) * (y == 0 ? 1.0 - blend.y : blend.y);
                if (share < 1e-4) continue;
                local = frac(uv / spacing);
            }
            else
            {
                local = saturate(uv / spacing - c);
            }

            float4 h2   = LandscapeDecalHash(c + shift + 19.19);
            int    at   = (int)(firstPick + min(floor(h2.x * pickCount), pickCount - 1.0));
            float  slot = min(_LandscapeNormalDecalPicks[clamp(at, 0, LANDSCAPE_NORMAL_DECAL_PICKS - 1)],
                              (float)held - 1.0);
            float2 cell = float2(fmod(slot, grid.x), floor(slot / grid.x));

            local = (inset + local * (cellPix - 2.0 * inset)) / cellPix;
            float3 drawn = SAMPLE_TEXTURE2D_LOD(_LandscapeNormalDecalSheet, sampler_LandscapeNormalDecalSheet,
                                                (cell + local) / grid, lod).rgb;

            // Shared out like blended colour tiles, so where two fade into each other the lean is
            // the mix of the two rather than the sum.
            lean += share * (drawn.xy * 2.0 - 1.0);
        }
    }

    return lean;
}

// The ground's normal, bent by the normal map groups the variants' bits tick. n is the
// surface's own normal, normalised; masks and weights as for LandscapeDecalsOnBlend — a group
// bends by the share of the pixel whose variants tick it.
//
// Laid on the same three planes as the decals and mixed by the same weights. Each plane's lean is
// along that plane's own two world axes and simply added to the normal — so it needs no tangents,
// since the relief is read off the world rather than off a UV that flips.
float3 LandscapeNormalDecalsOnBlend(float3 worldPos, float3 n, float4 masks, float4 weights)
{
    // Every derivative taken up here, before a single plane or group has been skipped.
    float3 dx = ddx(worldPos);
    float3 dy = ddy(worldPos);

    float footXZ = max(length(float2(dx.x, dx.z)), length(float2(dy.x, dy.z)));
    float footZY = max(length(float2(dx.z, dx.y)), length(float2(dy.z, dy.y)));
    float footXY = max(length(float2(dx.x, dx.y)), length(float2(dy.x, dy.y)));

    float3 w = pow(max(abs(n), 1e-4), LANDSCAPE_DECAL_SHARPEN);
    w /= max(w.x + w.y + w.z, 1e-5);
    w  = step(LANDSCAPE_DECAL_PLANE_FLOOR, w) * w;
    w /= max(w.x + w.y + w.z, 1e-5);

    if (dot(step(0.5, masks), step(1e-5, weights)) < 0.5) return n;

    float3 bend = float3(0.0, 0.0, 0.0);

    [loop]
    for (int g = 0; g < LANDSCAPE_NORMAL_DECAL_GROUPS; g++)
    {
        float share = LandscapeGroupWeight(masks, weights, g);
        if (share <= 1e-5) continue;

        float4 tiles     = _LandscapeNormalDecalGroupTiles[g];
        float4 blend     = _LandscapeNormalDecalGroupBlend[g];
        float  spacing   = tiles.x;
        float  strength  = tiles.y * saturate(share);
        float2 tileBlend = blend.xy;
        float  seed      = blend.z;

        if (strength <= 0.0) continue;

        // The planes as the decals flatten them: up-facing reads x and z, x-facing z and y,
        // z-facing x and y — each lean put back along the two world axes it was read across.
        float2 t;
        if (w.y > 0.0)
        {
            t = LandscapeNormalDecalTiles(worldPos.xz, footXZ, spacing, tiles.z, tiles.w, seed, tileBlend);
            bend += w.y * strength * float3(t.x, 0.0, t.y);
        }
        if (w.x > 0.0)
        {
            t = LandscapeNormalDecalTiles(worldPos.zy, footZY, spacing, tiles.z, tiles.w, seed, tileBlend);
            bend += w.x * strength * float3(0.0, t.y, t.x);
        }
        if (w.z > 0.0)
        {
            t = LandscapeNormalDecalTiles(worldPos.xy, footXY, spacing, tiles.z, tiles.w, seed, tileBlend);
            bend += w.z * strength * float3(t.x, t.y, 0.0);
        }
    }

    float3 bent = n + bend;
    return dot(bent, bent) > 1e-8 ? normalize(bent) : n;
}


// Half lambert toward the world's light, multiplied by Strength: below 1 darker (0 is black),
// past 1 up to 10x brighter. Below zero means no light in the scene — flat and unlit. Shared
// with the spikes, which stand in the landscape and so are lit the same way.
float LandscapeLight(float3 n, float3 worldPos)
{
    float3 toLight = _LevelSelectLightPosition.xyz - worldPos;
    toLight = dot(toLight, toLight) > 1e-8 ? normalize(toLight) : float3(0.0, 1.0, 0.0);

    float ndl = dot(n, toLight) * 0.5 + 0.5;
    return _LevelSelectLightStrength < 0.0 ? 1.0 : saturate(ndl) * _LevelSelectLightStrength;
}

// The stone a pixel wears before the light — each designation in its variant by its share, with
// its variants' decals — and the normal bent by their normal map groups. own is a variant worn
// whole, in the Landscape slot with its groups; below zero the pixel follows the ground underneath:
// the paint weights, each designation in its own variant.
//
// weight is how much of the pixel this surface is (a basin fading in shares it), and each variant
// worn goes into shadowPick by its share of that — for the Shadow Key.
//
// islandPaint: an island's ground above its Basin — own (the Lake Islands variant) is worn where its
// Texture map is unpainted, and Red, Blue and Yellow wear their designations' variants as on the
// landscape.
void LandscapeSurface(float own, bool islandPaint, float3 WorldPos, float3 n, float weight,
                      inout float4 shadowPick, out float3 stone, out float3 bent)
{
    bool   whole = own >= -0.5;
    float4 paint = islandPaint ? IslandPaintWeights(WorldPos)
                 : whole       ? float4(1.0, 0.0, 0.0, 0.0)
                               : LandscapePaintWeights(WorldPos);

    // Which variant each slot wears — x Landscape, y Red, z Blue, w Yellow. A designation with
    // none of this pixel is skipped, so its grain costs nothing.
    float4 worn = _LandscapeDesignationVariants;
    if (whole) worn.x = own;

    LSShadow_PickAdd(shadowPick, LandscapeVariantIndex(worn.x), paint.x * weight);
    LSShadow_PickAdd(shadowPick, LandscapeVariantIndex(worn.y), paint.y * weight);
    LSShadow_PickAdd(shadowPick, LandscapeVariantIndex(worn.z), paint.z * weight);
    LSShadow_PickAdd(shadowPick, LandscapeVariantIndex(worn.w), paint.w * weight);
    stone = float3(0.0, 0.0, 0.0);
    if (paint.x > 1e-5) stone += LandscapeVariant(worn.x, WorldPos, n) * paint.x;
    if (paint.y > 1e-5) stone += LandscapeVariant(worn.y, WorldPos, n) * paint.y;
    if (paint.z > 1e-5) stone += LandscapeVariant(worn.z, WorldPos, n) * paint.z;
    if (paint.w > 1e-5) stone += LandscapeVariant(worn.w, WorldPos, n) * paint.w;

    // The decals go on the stone, under the light: each designation takes its variant's groups,
    // by its share of the pixel.
    float4 decalMasks = float4(_LandscapeDecalVariantMasks[LandscapeVariantIndex(worn.x)],
                               _LandscapeDecalVariantMasks[LandscapeVariantIndex(worn.y)],
                               _LandscapeDecalVariantMasks[LandscapeVariantIndex(worn.z)],
                               _LandscapeDecalVariantMasks[LandscapeVariantIndex(worn.w)]);
    stone = LandscapeDecalsOnBlend(stone, WorldPos, n, decalMasks, paint);

    // The normal bent by the variants' normal map groups. Only the lighting reads it: the grain
    // and the decals go on being laid along the surface's own n, so the relief changes how the
    // ground is lit and nothing about where things sit on it.
    float4 bendMasks = float4(_LandscapeNormalDecalVariantMasks[LandscapeVariantIndex(worn.x)],
                              _LandscapeNormalDecalVariantMasks[LandscapeVariantIndex(worn.y)],
                              _LandscapeNormalDecalVariantMasks[LandscapeVariantIndex(worn.z)],
                              _LandscapeNormalDecalVariantMasks[LandscapeVariantIndex(worn.w)]);
    bent = LandscapeNormalDecalsOnBlend(WorldPos, n, bendMasks, paint);
}

// Normal : the smooth hill normal, from CalculateHills' Normal output. The mesh's own normal is
//          flat — the hills are raised in the shader — so it has to come in from there. Nothing
//          is judged by steepness any more, but the grain is still laid along it.
// Noise  : CalculateHills' Noise output. Unused since the NoiseUp/NoiseDown parts went — left on
//          the wire so the subgraph needs no rewiring.
// UV2    : UV channel 2, read inside the subgraph. x says what shares this material with the
//          tiles (LandscapeShadingSettings.TreeMark / NaturalRunMark / BlobStructureMark): 1 a
//          NomKabar tree, 2 a Landscape Natural River Run, its pool or pool rim wall, 3 a Blob
//          Structure; the tiles carry none and read 0. A tree or a blob is never painted: it
//          wears its own designation's variant. A natural run wears its own Natural Runs
//          variant, or follows the painted ground like a tile when that is Landscape. On a
//          natural run or pool, z 2 is an outer face, wearing the Outer Faces variant; z 1 says y
//          is the height above the water in metres — the Basin, worn up to Basin Reach and faded
//          into Natural Runs over Basin Fade. 4 a lake and 5 an island the same, each with its
//          own Basin; a lake's outer faces (z 2) wear the Lakes variant.
// Colour : the landscape, each designation in its variant, grained, decaled and lit.
// BentNormal : Normal bent by the normal map decal groups — the one the light is worked out from,
//          handed out for the River Glow.
// ShadowKey : which variants' Shadow Gradients the Level Select Shadow maps this pixel through —
//          the two that cover most of it, blended by how much of it each covers.
void LandscapeShading_float(float3 Normal, float3 WorldPos, float2 Noise, float4 UV2,
                            out float3 Colour, out float3 BentNormal, out float4 ShadowKey)
{
    float3 n = normalize(Normal);

    // 1 a tree, 2 a natural run, 3 a blob — read with room either side, as the mark is a whole
    // number.
    bool tree    = abs(UV2.x - 1.0) < 0.5;
    bool natural = abs(UV2.x - 2.0) < 0.5;
    bool blob    = abs(UV2.x - 3.0) < 0.5;
    bool lake    = abs(UV2.x - 4.0) < 0.5;
    bool island  = abs(UV2.x - 5.0) < 0.5;

    // The variant worn whole, or below zero the ground underneath: a tile always follows it; a
    // natural run does while Natural Runs is Landscape; a tree or a blob wears its own.
    float own = -1.0;
    bool outerFace = natural && abs(UV2.z - 2.0) < 0.5;
    if (natural)   own = _LandscapeNaturalRunVariant;
    if (outerFace) own = _LandscapeNaturalOuterVariant;
    if (tree)      own = _LandscapeTreeVariant;
    if (blob)      own = _LandscapeBlobStructureVariant;
    if (lake)      own = _LandscapeLakeVariant;
    if (island)    own = _LandscapeLakeIslandVariant;

    // Whose Basin this is: the Natural Runs', or a lake's or an island's own.
    float  basinVariant = _LandscapeBasinVariant;
    float2 basinLine    = _LandscapeBasin.xy;
    if (lake)   { basinVariant = _LandscapeLakeBasinVariant;       basinLine = _LandscapeLakeBasin.xy; }
    if (island) { basinVariant = _LandscapeLakeIslandBasinVariant; basinLine = _LandscapeLakeIslandBasin.xy; }

    // How much of a natural run, pool, lake or island is basin: all of it up to Reach above the
    // water, none past Reach + Fade, eased between. With Fade 0 the line is hard. Never an outer face.
    float basin = 0.0;
    if ((natural || lake || island) && abs(UV2.z - 1.0) < 0.5)
    {
        float reach = basinLine.x, fade = basinLine.y;
        basin = fade > 1e-5 ? 1.0 - saturate((UV2.y - reach) / fade)
                            : (UV2.y <= reach ? 1.0 : 0.0);
        basin = basin * basin * (3.0 - 2.0 * basin);
    }
    // Wearing what its own designation wears, the basin changes nothing — and costs nothing.
    if (abs(basinVariant - own) < 0.5 ||
        (basinVariant < -0.5 && own < -0.5)) basin = 0.0;

    float3 stone, bent;
    float4 pick = LSSHADOW_PICK_NONE;
    if (basin >= 1.0)
    {
        LandscapeSurface(basinVariant, false, WorldPos, n, 1.0, pick, stone, bent);
    }
    else
    {
        // An island wears its own Texture map above its Basin (none painted: the Lake Islands variant).
        LandscapeSurface(own, island, WorldPos, n, 1.0 - basin, pick, stone, bent);
        if (basin > 0.0)
        {
            float3 basinStone, basinBent;
            LandscapeSurface(basinVariant, false, WorldPos, n, basin, pick, basinStone, basinBent);
            stone = lerp(stone, basinStone, basin);
            bent  = normalize(lerp(bent, basinBent, basin));
        }
    }
    BentNormal = bent;
    ShadowKey  = LSShadow_PickKey(LSSHADOW_SHEET_LANDSCAPE, pick);

    Colour = stone * LandscapeLight(BentNormal, WorldPos);

    // The boat lights the hills and the natural runs — a tree or a blob shares this material but
    // keeps out of it.
    if (!tree && !blob)
        Colour = LevelSelectBoatLightOnto(Colour, BentNormal, WorldPos, 1.0);
}

void LandscapeShading_half(half3 Normal, half3 WorldPos, half2 Noise, half4 UV2,
                           out half3 Colour, out half3 BentNormal, out half4 ShadowKey)
{
    float3 colour, bent;
    float4 key;
    LandscapeShading_float(Normal, WorldPos, Noise, UV2, colour, bent, key);
    Colour     = colour;
    BentNormal = bent;
    ShadowKey  = key;
}

#endif
