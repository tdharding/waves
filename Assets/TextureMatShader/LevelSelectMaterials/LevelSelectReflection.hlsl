// The level select's baked reflections — the world mirrored in the river water and the wave water.
//
// Bake Reflections (Level Select River Tuner, LevelSelectReflectionBaker) looks straight down on the whole
// level and keeps three maps: how high the first thing below each texel stands, its shade
// (r how squarely it faces the light, g whether the light reaches it), and its colour (its
// material's texture × colour × the mesh's vertex colour). Here each water pixel sends the camera's
// line of sight on, bounced off its own surface, and walks it through the height map — every texel's
// cell it crosses, skipping the blocks it passes over — until it goes into something; the colour
// there, darkened by its shade, is what it reflects.
// The bake also keeps the open air under the first thing (a pipe, a bridge): its underside and the
// top of what is below. A line of sight can pass through that air, so a pipe's reflection lies where
// a mirror would put it — further off the pipe the lower the camera — not straight under it. Coming
// up into the underside, it takes the underside's own (mostly shadowed) shade.
// The camera can turn any way — only the world is baked.
//
// Drop the LevelSelectReflection subgraph after the water's Level Select Shadow: Colour in, the
// same colour out with the reflection laid over it. Normal is the water's world normal — unused
// since Wave Wobble went (2026-12-04); WorldPos is the water pixel.
//
// Every setting is a bare $Globals uniform pushed every frame — the maps and their square by
// LevelSelectLight.Push(), the look by RiverReflectionSettings.Push() off the river water preset —
// so the node needs no other wiring. Only the Lighting Zone gradients are shared with LevelSelectShadow.hlsl (guarded), so the two
// can share a graph — the reflection has its own Shadow Darkness, in _LevelSelectReflectionMarch.y.

#ifndef LEVELSELECT_REFLECTION_INCLUDED
#define LEVELSELECT_REFLECTION_INCLUDED

// The boat light's pool — its Reflection Fill shows inside it (Lighting window ▸ Boat Light).
#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectBoatLightPool.hlsl"

// Reflection Fill: how much of the boat light's colour is laid over the reflections inside its pool,
// 0 none to 1 in full — the light's own, or a Lighting Zone preset's while the boat is in the zone.
// Pushed by LevelSelectLight.Push(); 0 with no light.
float _LevelSelectBoatReflectionFill;

// Sky: the level's skybox (a Skybox Generator sky) in the water where the line of sight meets
// nothing — the same gradient and clouds as overhead, read through the skybox's own textures, pushed
// with the look by RiverReflectionSettings.Push() off RenderSettings.skybox. Read with the Colour
// map's sampler: the water shaders are at DX11's 16 samplers.
#include "Assets/Shaders/SkyGradientClouds.hlsl"
TEXTURE2D(_LevelSelectReflectionSkyGradient);
TEXTURE2D(_LevelSelectReflectionSkyClouds);
TEXTURE2D(_LevelSelectReflectionSkyCloudData);

// x Sky (0 none, 1 the sky alone where nothing is met), y cloud count, z atlas grid, w atlas pad.
float4 _LevelSelectReflectionSky;
// x pan speed (deg/s), y cloud opacity, z 1 = the level's skybox is a Skybox Generator sky (0: no sky).
float4 _LevelSelectReflectionSkyMore;

// Height of the first thing below each texel, in world metres; far below anything where nothing is.
TEXTURE2D(_LevelSelectReflectionHeight);
SAMPLER(sampler_LevelSelectReflectionHeight);

// r how squarely it faces the light (0..1), g whether the light reaches it; with smaller copies for Blur.
TEXTURE2D(_LevelSelectReflectionShade);
SAMPLER(sampler_LevelSelectReflectionShade);

// What colour it is, with smaller copies for Blur. sRGB, so it reads back linear. White for a
// bake from before the Colour map.
TEXTURE2D(_LevelSelectReflectionColour);
SAMPLER(sampler_LevelSelectReflectionColour);

// Under the first thing below each texel: r the height of its underside, g the top of what stands
// below the open air under it — far below anything for "none" (r none: solid all the way down, as
// a bank or a wall is; g none: nothing below). Read texel by texel and blended by hand
// (LSReflect_Read). One "none" texel
// for a bake from before the gaps, so everything stands solid to the ground as it used to.
TEXTURE2D(_LevelSelectReflectionGap);
SamplerState LSReflect_point_clamp_sampler;

// rg the underside's shade (how squarely it faces the light, whether the light reaches it — it
// mostly faces away, in its own shadow), ba the same for what is below the gap. Smaller copies for Blur.
TEXTURE2D(_LevelSelectReflectionUnderShade);
SAMPLER(sampler_LevelSelectReflectionUnderShade);

// The colour of what is below the gap, with smaller copies for Blur. The underside takes its top's colour.
TEXTURE2D(_LevelSelectReflectionBelowColour);
SAMPLER(sampler_LevelSelectReflectionBelowColour);

// The walls' sides: the level drawn looking sideways 4 ways — +x, -x, +z, -z, the way each picture
// looks — each way cut into slices of distance; layer = way * slices + slice. Rows run from the
// pictures' bottom (z of the params below) up; across, a picture's right runs -z, +z, +x, -x for
// the 4 ways. sRGB; black and alpha 0 where nothing was drawn, so a smaller copy's colour is its
// alpha's share (divided back out on reading). One clear layer when none are baked.
// Read with the Colour map's sampler (trilinear, clamped, the same as its own would be): the water
// shaders are at DX11's 16 samplers, and one more will not compile.
TEXTURE2D_ARRAY(_LevelSelectReflectionSides);

// x a slice's depth (metres), y slices each way, z the pictures' bottom (world y), w their height
// in metres — 0: no side pictures, so a side takes its top's colour.
float4 _LevelSelectReflectionSideParams;

// Which way each texel's sides face, baked from the heights smoothed so it turns evenly round a
// curve: rg the way out (x, z; 0.5 none), b how much of a side it is, a 1 — 0 for a bake from
// before it (one clear texel), when the water guesses from the heights texel by texel instead.
// Read with the height map's sampler (bilinear, clamped): no sampler of its own, as the Sides.
TEXTURE2D(_LevelSelectReflectionFacing);

// The highest top in each block of the height map's texels (x of the params below a side), taking
// in the row and column of texels past it — so every cell of the block (the square between four
// texels' centres, one blend of the heights) lies under it. The line of sight skips whole blocks it
// passes over. Read texel by texel with the gaps' point sampler: none of its own, as the Sides.
TEXTURE2D(_LevelSelectReflectionHighest);

// x texels a block, y blocks a side, z the highest top of all (the line of sight is done once it
// rises over it), w 1 — 0 for a bake from before it: one block over everything, never skipped.
float4 _LevelSelectReflectionHighestParams;

// TEMP — x 1: the reflection shows which side picture each pixel took (Show Side Pictures, River
// Tuner > Reflections; never saved). Remove once the stretch marks are gone.
// TEMP — y 1: Show Why Faint (2026-12-06): each water pixel painted by what weakens its reflection —
// black no bake / Strength 0, red nothing met within Fade Distance, green showing (amount >= 0.25),
// else the weakest factor: orange Fade Distance, yellow Angle Fade, magenta Shore Fade, blue Wave
// Band Cover, cyan Edge Softness. Remove once the dark-area reflections are explained.
float4 _LevelSelectReflectionDebug;

// xy the world x, z of the maps' corner; z their width in metres (0 = nothing baked); w texels a side.
float4 _LevelSelectReflectionRect;

// x Strength, y Fade Distance (metres), z Blur (levels of the shade map's smaller copies), w unused
// (was Wave Wobble).
float4 _LevelSelectReflectionParams;

// x unused (was Steps), y Shadow Darkness, z Edge Softness (metres; 0 hard edges).
float4 _LevelSelectReflectionMarch;

// x Light Facing (0 flat, 1 full facing shade), y Fade Curve (power on the fade, 1 even),
// z Angle Fade (0 none, 1 nothing looking straight down), w Shore Fade (metres; 0 a hard edge).
float4 _LevelSelectReflectionLook;

// The Lighting Zone the boat is in (play only; LevelSelectLight.Push). The reflection was baked in
// the light's own Strength and Shadow Darkness: x the zone's Strength over the light's, y the
// zone's shadowed brightness over the light's, z 1 once pushed (0: never pushed — as baked).
float4 _LevelSelectReflectionZone;

// The zone's Light Gradient (row 0) over the lit reflection and Dark Gradient (row 1) over the
// shadowed, as LevelSelectShadow.hlsl lays them on the world. Read with the Colour map's sampler:
// the water shaders are at DX11's 16 samplers.
#ifndef LIGHTING_ZONE_GRADIENTS_DECLARED
#define LIGHTING_ZONE_GRADIENTS_DECLARED
TEXTURE2D(_LightingZoneGradients);
float4 _LightingZoneGradientParams;   // x light opacity, y dark opacity
#endif

// A zone gradient's colour for this colour's brightness, as LSZone_Mapped does (brightness as on
// screen, so a mid grey lands mid gradient).
float3 LSReflect_ZoneMapped(float row, float3 colour)
{
    float t = saturate(dot(max(colour, 0.0), float3(0.2126, 0.7152, 0.0722)));
#if !defined(UNITY_COLORSPACE_GAMMA)
    t = t <= 0.0031308 ? t * 12.92 : 1.055 * pow(t, 1.0 / 2.4) - 0.055;
#endif
    float u = (0.5 + saturate(t) * 63.0) / 64.0;
    return SAMPLE_TEXTURE2D_LOD(_LightingZoneGradients, sampler_LevelSelectReflectionColour,
                                float2(u, (row + 0.5) * 0.5), 0).rgb;
}

// The reflected colour as the Lighting Zone the boat is in would light it. lit is how much of it
// the light reaches (the shade map's g). Leaves it as baked outside a zone.
float3 LSReflect_Zone(float3 reflected, float lit)
{
    float4 zone = _LevelSelectReflectionZone;
    if (zone.z > 0.5)
        reflected *= max(zone.x, 0.0) * lerp(max(zone.y, 0.0), 1.0, saturate(lit));

    float2 grad = saturate(_LightingZoneGradientParams.xy);
    if (grad.x > 0.0 && lit > 0.0) reflected = lerp(reflected, LSReflect_ZoneMapped(0.0, reflected), lit * grad.x);
    if (grad.y > 0.0 && lit < 1.0) reflected = lerp(reflected, LSReflect_ZoneMapped(1.0, reflected), (1.0 - lit) * grad.y);
    return reflected;
}

// The most blocks and cells one line of sight crosses — a fixed loop length for the compiler. A Fade
// Distance of 50 m over 4096 texels of 0.22 m crosses about 320 cells at the very most.
#define LSREFLECT_MAX_CELLS 400

// How far the line of sight may rise, in metres, between two looks inside a cell — so a steep one
// does not rise through a thin underside (a bridge's deck) between them — and the most looks a cell
// gets at a time. At least two: halfway across, and where it leaves.
#define LSREFLECT_SLAB       0.1
#define LSREFLECT_CELL_LOOKS 6

// Halvings that close in on the edge once a look has gone into something.
#define LSREFLECT_REFINE 5

// Edge Softness: steps through the next Edge Softness metres past where the line of sight went in,
// looking for where it comes out again, and halvings that close in on that.
#define LSREFLECT_EDGE_STEPS  6
#define LSREFLECT_EDGE_REFINE 4

// Below this a texel holds nothing (the bake writes -1e9).
#define LSREFLECT_NOTHING -1e8

// How far the world above a water pixel may stand over the pixel itself before it counts as a
// roof (a bridge, an arch) the pixel is under — less, and it is the bank right at the water's edge.
#define LSREFLECT_UNDER 0.05

// How steeply, at the least, the reflected line of sight rises off the water — side on to the
// camera it would otherwise skim the surface for ever.
#define LSREFLECT_MIN_RISE 0.02

float LSReflect_HeightAt(float2 xz)
{
    float2 uv = (xz - _LevelSelectReflectionRect.xy) / _LevelSelectReflectionRect.z;
    if (any(uv < 0.0) || any(uv > 1.0)) return LSREFLECT_NOTHING;
    return SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, sampler_LevelSelectReflectionHeight, uv, 0).r;
}

// What stands at a world x, z: x the top of the first thing, y its underside, z the top of what is
// below the open air under it (y, z far below anything for none).
// Blended between the 4 nearest texels as a bilinear read would. But at an overhang's edge (some of
// the 4 have an underside, some stand solid to the ground) the spot sides with whichever kind holds
// most of the blend, and blends only that kind's tops and undersides. Mixing the two kinds hung a
// thin solid curtain from every overhang's edge down to the ground: the overhang's top blended with
// the ground's beside it, and no underside left to open it. Once the line of sight looked in every
// cell it met those curtains, as stripes under archways and pipes. Now an overhang's edge stands
// straight up where the blend turns, and so does a wall under one.
// Undersides blend only among the texels that have one: "none" is far below anything and would drag
// any blend down. So a curved underside reads as a smooth curve, not a staircase of flat texel
// ceilings. Read texel by texel with the point sampler, so a bake from before the gaps (one "none"
// texel) still reads solid to the ground everywhere, its tops blended as before.
float3 LSReflect_Read(float2 xz)
{
    float2 uv = (xz - _LevelSelectReflectionRect.xy) / _LevelSelectReflectionRect.z;
    if (any(uv < 0.0) || any(uv > 1.0)) return float3(LSREFLECT_NOTHING, -1e9, -1e9);

    float  n  = max(_LevelSelectReflectionRect.w, 1.0);
    float2 p  = uv * n - 0.5;
    float2 i0 = floor(p);
    float2 f  = p - i0;

    float2 at00 = (i0 + float2(0.5, 0.5)) / n;
    float2 at10 = (i0 + float2(1.5, 0.5)) / n;
    float2 at01 = (i0 + float2(0.5, 1.5)) / n;
    float2 at11 = (i0 + float2(1.5, 1.5)) / n;

    float2 g00 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionGap, LSReflect_point_clamp_sampler, at00, 0).rg;
    float2 g10 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionGap, LSReflect_point_clamp_sampler, at10, 0).rg;
    float2 g01 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionGap, LSReflect_point_clamp_sampler, at01, 0).rg;
    float2 g11 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionGap, LSReflect_point_clamp_sampler, at11, 0).rg;

    float4 w    = float4((1.0 - f.x) * (1.0 - f.y), f.x * (1.0 - f.y), (1.0 - f.x) * f.y, f.x * f.y);
    float4 gx   = float4(g00.x, g10.x, g01.x, g11.x);
    float4 gy   = float4(g00.y, g10.y, g01.y, g11.y);
    float4 hasX = step(LSREFLECT_NOTHING, gx);
    float  wX   = dot(w, hasX);
    bool   over = wX >= 0.5;

    float3 r = float3(0.0, -1e9, -1e9);
    if (over)
    {
        // Mostly overhang: its texels' undersides, and what is below them where most of those have
        // something below.
        float4 hasY = hasX * step(LSREFLECT_NOTHING, gy);
        float  wY   = dot(w, hasY);
        r.y = dot(w * hasX, gx) / wX;
        r.z = wY >= 0.5 * wX ? dot(w * hasY, gy) / wY : -1e9;
    }

    // The tops: a plain bilinear read where all 4 are of one kind, else only the kind that won.
    float kinds = dot(hasX, float4(1.0, 1.0, 1.0, 1.0));
    if (kinds < 0.5 || kinds > 3.5)
    {
        r.x = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, sampler_LevelSelectReflectionHeight, uv, 0).r;
    }
    else
    {
        float4 h = float4(
            SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at00, 0).r,
            SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at10, 0).r,
            SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at01, 0).r,
            SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at11, 0).r);
        float4 mine = over ? hasX : 1.0 - hasX;
        r.x = dot(w * mine, h) / dot(w, mine);
    }
    return r;
}

// The side pictures have a quarter the top maps' texels along a side (SideShrink in the bake), so
// the same Blur reads them this many levels finer.
#define LSREFLECT_SIDE_LOD 2.0

// How upright a face must stand to take its colour from the side pictures, by its height-map
// normal's y: wholly from them below the first, wholly from above past the second.
#define LSREFLECT_SIDE_UPRIGHT 0.35
#define LSREFLECT_SIDE_FLAT    0.65

// One side picture at the point the line of sight met: way 0..3 (+x, -x, +z, -z, the way it looks),
// in the slice the point stands in. rgb its colour times a, a how much of it the picture drew (the
// pictures keep their colour as alpha's share, so two can be added and divided by their alphas).
float4 LSReflect_SidePicture(float3 hitAt, float way, float blur)
{
    float4 side   = _LevelSelectReflectionSideParams;
    float  width  = _LevelSelectReflectionRect.z;
    float2 corner = _LevelSelectReflectionRect.xy;

    bool  alongX = way < 1.5;
    float along  = alongX ? hitAt.x - corner.x : hitAt.z - corner.y;
    float slice  = clamp(floor(along / max(side.x, 1e-3)), 0.0, side.y - 1.0);

    // Across a picture its right runs -z, +z, +x, -x for the 4 ways.
    float2 right = way < 0.5 ? float2(0.0, -1.0)
                 : way < 1.5 ? float2(0.0,  1.0)
                 : way < 2.5 ? float2(1.0,  0.0)
                 :             float2(-1.0, 0.0);
    float2 centre = corner + width * 0.5;
    float2 uv     = float2(dot(hitAt.xz - centre, right) / width + 0.5, (hitAt.y - side.z) / side.w);
    if (any(uv < 0.0) || any(uv > 1.0)) return float4(0.0, 0.0, 0.0, 0.0);

    return SAMPLE_TEXTURE2D_ARRAY_LOD(_LevelSelectReflectionSides, sampler_LevelSelectReflectionColour, uv,
                                      way * side.y + slice, max(blur - LSREFLECT_SIDE_LOD, 0.0));
}

// A wall's side where the line of sight met it, from the side pictures: the two pictures looking
// against the way the face turns — one along x, one along z — blended by how much it turns each
// way, so a curve passes from one to the other evenly instead of flipping column by column. Which
// way it turns, and how much of a side it is, come from the baked facing map; a bake from before it
// guesses both from the heights either side, texel by texel, as it used to.
// rgb its colour, as the pictures drew it (already in the level's light); a how much of it to take
// — none where the face looks up more than out, or where no picture drew it. debugColour (TEMP):
// red/yellow the +x/-x pictures, blue/cyan the +z/-z, mixed as they were.
float4 LSReflect_SideColour(float3 hitAt, float3 ray, float blur, out float3 debugColour)
{
    debugColour = float3(0.0, 0.0, 0.0);

    float4 side = _LevelSelectReflectionSideParams;
    if (side.w <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);

    float  width = _LevelSelectReflectionRect.z;
    float2 uvTop = saturate((hitAt.xz - _LevelSelectReflectionRect.xy) / width);
    float4 baked = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionFacing, sampler_LevelSelectReflectionHeight, uvTop, 0);

    float2 turn;
    float  upright;
    if (baked.a > 0.5)
    {
        turn    = baked.rg * 2.0 - 1.0;
        upright = baked.b;
    }
    else
    {
        // Down the height map's slope, out towards the air. Where the rays met nothing the height
        // is far below anything; held near the hit so the slope stays sane.
        float  texel  = width / max(_LevelSelectReflectionRect.w, 1.0);
        float  floorY = hitAt.y - 50.0;
        float  hx1 = max(LSReflect_HeightAt(hitAt.xz + float2(texel, 0.0)), floorY);
        float  hx0 = max(LSReflect_HeightAt(hitAt.xz - float2(texel, 0.0)), floorY);
        float  hz1 = max(LSReflect_HeightAt(hitAt.xz + float2(0.0, texel)), floorY);
        float  hz0 = max(LSReflect_HeightAt(hitAt.xz - float2(0.0, texel)), floorY);
        float2 slope = float2(hx1 - hx0, hz1 - hz0) / (2.0 * texel);
        float3 n     = normalize(float3(-slope.x, 1.0, -slope.y));
        turn    = n.xz;
        upright = 1.0 - smoothstep(LSREFLECT_SIDE_UPRIGHT, LSREFLECT_SIDE_FLAT, n.y);
    }
    if (upright <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);

    // Along the line of sight where nothing says which way it turns.
    if (dot(turn, turn) < 1e-4) turn = -ray.xz;
    if (dot(turn, turn) < 1e-8) turn = float2(1.0, 0.0);
    turn = normalize(turn);

    // How much it turns along x and along z — the share each picture gets.
    float wx = turn.x * turn.x;
    float wz = turn.y * turn.y;
    float wayX = turn.x < 0.0 ? 0.0 : 1.0;
    float wayZ = turn.y < 0.0 ? 2.0 : 3.0;

    float4 cx = wx > 1e-3 ? LSReflect_SidePicture(hitAt, wayX, blur) : float4(0.0, 0.0, 0.0, 0.0);
    float4 cz = wz > 1e-3 ? LSReflect_SidePicture(hitAt, wayZ, blur) : float4(0.0, 0.0, 0.0, 0.0);

    debugColour = (wayX < 0.5 ? float3(1.0, 0.0, 0.0) : float3(1.0, 1.0, 0.0)) * wx
                + (wayZ < 2.5 ? float3(0.0, 0.3, 1.0) : float3(0.0, 1.0, 1.0)) * wz;

    float drawn = cx.a * wx + cz.a * wz;
    if (drawn < 1e-4) return float4(0.0, 0.0, 0.0, 0.0);

    float3 colour = (cx.rgb * wx + cz.rgb * wz) / drawn;
    return float4(colour, saturate(max(cx.a, cz.a)) * upright);
}

// What a point is inside: 0 the air, 1 the first thing below the bake's eye (from its top down to
// its underside), 2 what stands below that thing's underside.
int LSReflect_Inside(float3 p)
{
    float3 at = LSReflect_Read(p.xz);
    if (at.x < p.y) return 0;
    if (at.y <= LSREFLECT_NOTHING || p.y >= at.y) return 1;
    return p.y <= at.z ? 2 : 0;
}

// The highest of a cell's four texels: the cell running from texel c to texel c + 1 each way, the
// heights' blend across it never higher. n texels a side.
float LSReflect_CellHighest(int2 c, float n)
{
    float2 at  = (float2(c) + 0.5) / n;
    float  one = 1.0 / n;
    float  h00 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at, 0).r;
    float  h10 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at + float2(one, 0.0), 0).r;
    float  h01 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at + float2(0.0, one), 0).r;
    float  h11 = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, LSReflect_point_clamp_sampler, at + float2(one, one), 0).r;
    return max(max(h00, h10), max(h01, h11));
}

// Walks the line of sight from start along ray, out to tEnd metres, through every cell of the
// height map it crosses (the square between four texels' centres, one blend of the heights) — so
// nothing it passes is stepped over, however thin, and neighbouring pixels look in the same cells:
// no bands where one pixel's step lands in a thing and the next one's steps over it, as the old
// fixed Steps did. Blocks it passes over (the Highest map) are skipped whole, and so is a cell it
// passes over the highest texel of. In a cell it looks evenly along its way across: twice (halfway,
// and where it leaves), more as it rises (LSREFLECT_SLAB).
// True where it went into something: into the first look inside, last the look before it, in the air.
bool LSReflect_March(float3 start, float3 ray, float tEnd, out float last, out float into)
{
    last = 0.0;
    into = -1.0;

    float  n      = max(_LevelSelectReflectionRect.w, 1.0);
    float  perM   = n / _LevelSelectReflectionRect.z;
    float4 high   = _LevelSelectReflectionHighestParams;
    int    block  = max((int)high.x, 1);
    float  blocks = max(high.y, 1.0);
    float  rise   = max(ray.y, 1e-5);

    // Nothing stands over the highest top of all.
    tEnd = min(tEnd, (high.z - start.y) / rise);

    // Texel space: texel i's centre at i, so cell i runs from i to i + 1. far: which side of a cell
    // the line of sight leaves it by, each way.
    float2 o = (start.xz - _LevelSelectReflectionRect.xy) * perM - 0.5;
    float2 d = ray.xz * perM;
    d.x = abs(d.x) < 1e-6 ? (d.x < 0.0 ? -1e-6 : 1e-6) : d.x;
    d.y = abs(d.y) < 1e-6 ? (d.y < 0.0 ? -1e-6 : 1e-6) : d.y;
    int2   way = int2(d.x < 0.0 ? -1 : 1, d.y < 0.0 ? -1 : 1);
    float2 far = float2(d.x < 0.0 ? 0.0 : 1.0, d.y < 0.0 ? 0.0 : 1.0);

    // Out of the maps' square there is nothing.
    float2 leave = (far * n - 0.5 - o) / d;
    tEnd = min(tEnd, min(leave.x, leave.y));

    float t       = 0.0;
    bool  walking = false;   // through a block, cell by cell
    int2  b       = (int2)floor(o / block);
    int2  c       = int2(0, 0);

    [loop] for (int i = 0; i < LSREFLECT_MAX_CELLS; i++)
    {
        if (t >= tEnd) break;
        // The lowest the line of sight is from here on: it only rises.
        float y = start.y + ray.y * t;

        if (!walking)
        {
            float2 bNext = ((float2(b) + far) * block - o) / d;
            float2 bAt   = (clamp(float2(b), 0.0, blocks - 1.0) + 0.5) / blocks;
            float  bTop  = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHighest, LSReflect_point_clamp_sampler, bAt, 0).r;
            if (y > bTop)
            {
                // Over everything in the block: on to the next.
                t    = max(min(bNext.x, bNext.y), t);
                last = min(t, tEnd);
                if (bNext.x < bNext.y) b.x += way.x; else b.y += way.y;
                continue;
            }
            // Something in it stands higher: through it cell by cell, from the cell it is in.
            walking = true;
            int2 bFirst = b * block;
            c = clamp((int2)floor(o + d * t), bFirst, bFirst + (block - 1));
        }

        float2 cNext = ((float2(c) + far) - o) / d;
        float  cOut  = max(min(cNext.x, cNext.y), t);
        float  cTop  = LSReflect_CellHighest(c, n);
        if (y <= cTop)
        {
            // Looks from here to where it leaves the cell or rises over its highest texel — or,
            // rising steeply, as far as LSREFLECT_CELL_LOOKS looks LSREFLECT_SLAB apart reach, the
            // rest of the cell next time round.
            float overTop = t + (cTop - y) / rise;
            float chunk   = t + LSREFLECT_CELL_LOOKS * LSREFLECT_SLAB / rise;
            float upTo    = min(min(cOut, tEnd), min(overTop, chunk));
            int   looks   = clamp((int)ceil(ray.y * (upTo - t) / LSREFLECT_SLAB), 2, LSREFLECT_CELL_LOOKS);
            [loop] for (int k = 1; k <= LSREFLECT_CELL_LOOKS; k++)
            {
                if (k > looks) break;
                float a = lerp(t, upTo, (float)k / looks);
                if (LSReflect_Inside(start + ray * a) != 0)
                {
                    into = a;
                    return true;
                }
                last = a;
            }
            if (chunk < min(min(cOut, tEnd), overTop))
            {
                t = upTo;   // still in this cell, under its highest texel
                continue;
            }
        }
        last = min(cOut, tEnd);
        t    = cOut;
        if (cNext.x < cNext.y) c.x += way.x; else c.y += way.y;

        int2 cFirst = b * block;
        if (any(c < cFirst) || any(c >= cFirst + block))
        {
            // Out of the block: back to skipping blocks, from the one it came into.
            walking = false;
            b = (int2)floor(float2(c) / block);
        }
    }
    return false;
}

// The mirrored world alone — LSReflect_Core below lays the boat light's Reflection Fill over it.
void LSReflect_Mirror(float3 Colour, float3 Normal, float3 WorldPos, float2 bandTilt, float bandCover,
                      out float3 Out)
{
    Out = Colour;

    bool  why      = _LevelSelectReflectionDebug.y > 0.5;   // TEMP Show Why Faint
    float width    = _LevelSelectReflectionRect.z;
    float strength = _LevelSelectReflectionParams.x;

    // The mirror: straight up, tilted only by the Wave Bands' ridges as much as Wave Band Bend
    // says. Wave Wobble (the water's own normal tilting it) went 2026-12-04; Normal is unused.
    float3 mirror = normalize(float3(bandTilt.x, 1.0, bandTilt.y));

    float3 toEye = _WorldSpaceCameraPos.xyz - WorldPos;
    toEye = dot(toEye, toEye) > 1e-8 ? normalize(toEye) : float3(0.0, 1.0, 0.0);
    float3 ray = reflect(-toEye, mirror);
    ray.y = max(ray.y, LSREFLECT_MIN_RISE);
    ray   = normalize(ray);

    // Weaker looking down on the water than across it: toEye.y is 1 straight down, 0 side on.
    float4 look  = _LevelSelectReflectionLook;
    float  angle = lerp(1.0, 1.0 - saturate(toEye.y), saturate(look.z));

    // Hidden under the Wave Bands' lines as far as Wave Band Cover says.
    float cover = 1.0 - saturate(bandCover);

    // Sky: the sky the line of sight goes on to, as much as Sky says — weaker looking down and under
    // the band lines as the mirrored things are. It shows wherever nothing is met, and behind what is
    // met as far as that fades out (Fade Distance, Edge Softness), so things fade into the sky.
    float3 skyColour = Colour;
    float  skyAmount = 0.0;
    if (_LevelSelectReflectionSkyMore.z > 0.5 && _LevelSelectReflectionSky.x > 0.0)
    {
        skyColour = SkyGradientClouds(ray,
            TEXTURE2D_ARGS(_LevelSelectReflectionSkyGradient, sampler_LevelSelectReflectionColour),
            TEXTURE2D_ARGS(_LevelSelectReflectionSkyClouds, sampler_LevelSelectReflectionColour),
            _LevelSelectReflectionSkyCloudData,
            _LevelSelectReflectionSky.y, _LevelSelectReflectionSky.z, _LevelSelectReflectionSky.w,
            _LevelSelectReflectionSkyMore.x, _LevelSelectReflectionSkyMore.y);
        skyAmount = saturate(_LevelSelectReflectionSky.x * angle * cover);
    }
    float3 withSky = lerp(Colour, skyColour, skyAmount);

    if (width <= 0.0 || strength <= 0.0) { Out = why ? float3(0.0, 0.0, 0.0) : withSky; return; }

    float reach = max(_LevelSelectReflectionParams.y, 1e-3);

    // How far along the line of sight it met something, or -1 for nothing within reach; how far it
    // had come still in the air just before; and what it met (LSReflect_Inside).
    float met = -1.0;
    float metFrom = 0.0;
    int   metWhat = 1;
    bool  underRoof = false;

    // Something stands over this pixel. With open air between its underside and the water (a pipe,
    // a bridge), the line of sight goes up through that air and meets the underside, or passes out
    // beside it. With none (a bank's edge, or a bake from before the gaps), the bake only saw its
    // top, so the water shows that.
    float3 here    = LSReflect_Read(WorldPos.xz);
    bool   openAir = here.y > LSREFLECT_NOTHING && here.y > WorldPos.y;
    if (here.x > WorldPos.y + LSREFLECT_UNDER && !openAir)
    {
        met = 0.0;
        underRoof = true;
    }
    else
    {
        float lo, hi;
        if (LSReflect_March(WorldPos, ray, reach, lo, hi))
        {
            // Gone into something between the last look and this one: halve the gap to find the edge.
            [unroll] for (int k = 0; k < LSREFLECT_REFINE; k++)
            {
                float mid = (lo + hi) * 0.5;
                if (LSReflect_Inside(WorldPos + ray * mid) != 0) hi = mid; else lo = mid;
            }
            met     = hi;
            metFrom = lo;
            metWhat = LSReflect_Inside(WorldPos + ray * hi);
        }
    }

    if (met < 0.0) { Out = why ? float3(0.8, 0.0, 0.0) : withSky; return; }

    // Edge Softness: how far the line of sight runs inside what it met before coming out again.
    // Near an edge it only clips it — goes in a side and straight out the top or the end — so the
    // reflection fades there by how short that run is, and an outline fades into the water instead
    // of every pixel being wholly in or wholly out. Not under a roof, which is met before any run.
    float edge = 1.0;
    float soft = _LevelSelectReflectionMarch.z;
    if (soft > 0.0 && !underRoof)
    {
        float inside = met, outside = -1.0;
        [loop] for (int j = 1; j <= LSREFLECT_EDGE_STEPS; j++)
        {
            float a = met + soft * j / LSREFLECT_EDGE_STEPS;
            if (LSReflect_Inside(WorldPos + ray * a) == 0) { outside = a; break; }
            inside = a;
        }
        if (outside > 0.0)
        {
            [unroll] for (int k = 0; k < LSREFLECT_EDGE_REFINE; k++)
            {
                float mid = (inside + outside) * 0.5;
                if (LSReflect_Inside(WorldPos + ray * mid) != 0) inside = mid; else outside = mid;
            }
            edge = saturate(((inside + outside) * 0.5 - met) / soft);
        }
    }

    float3 hitAt = WorldPos + ray * met;
    float2 uv    = saturate((hitAt.xz - _LevelSelectReflectionRect.xy) / width);
    float  blur  = _LevelSelectReflectionParams.z;

    // Came up into it from the air underneath — the thing stood over where the line of sight was
    // just before — so it met the underside, not a side.
    float3 cameFrom  = WorldPos + ray * metFrom;
    bool   fromBelow = !underRoof && metWhat == 1 && LSReflect_Read(cameFrom.xz).x >= cameFrom.y;

    float2 shade;
    float3 colour;
    float4 side      = float4(0.0, 0.0, 0.0, 0.0);
    float3 debugSide = float3(0.0, 0.0, 0.0);
    if (metWhat == 2)
    {
        // What stands below a gap: its own shade and colour.
        shade  = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionUnderShade, sampler_LevelSelectReflectionUnderShade,
                                      uv, blur).ba;
        colour = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionBelowColour, sampler_LevelSelectReflectionBelowColour,
                                      uv, blur).rgb;
    }
    else
    {
        // The underside's own shade, the top's for a top or a side; the top's colour either way.
        shade  = fromBelow
               ? SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionUnderShade, sampler_LevelSelectReflectionUnderShade,
                                      uv, blur).rg
               : SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionShade, sampler_LevelSelectReflectionShade,
                                      uv, blur).rg;
        colour = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionColour, sampler_LevelSelectReflectionColour,
                                      uv, blur).rgb;

        // Met a wall's side rather than a top: its own colour, from the side pictures — laid over
        // once the top is shaded, below.
        if (!fromBelow && !underRoof)
            side = LSReflect_SideColour(hitAt, ray, blur, debugSide);
    }

    // Facing the light by as much as Light Facing says, darkened where it is shadowed by the
    // reflection's own Shadow Darkness.
    float darkness   = _LevelSelectReflectionMarch.y;
    float facing     = lerp(1.0, shade.r, saturate(look.x));
    float brightness = saturate(facing * lerp(1.0 - darkness, 1.0, shade.g));
    // The brightness is a tone as a painter would pick it (0.5 is mid grey), so it darkens the
    // colour as it would in gamma — the same greys the reflection had before, on white things.
#ifdef UNITY_COLORSPACE_GAMMA
    float3 reflected = colour * brightness;
#else
    float3 reflected = colour * SRGBToLinear(brightness);
#endif

    // A side as its picture drew it: already in the level's light and shadow, so not darkened again
    // by the top's shade — Light Facing and Shadow Darkness are for tops, undersides and below.
    reflected = lerp(reflected, side.rgb, side.a);

    // The Lighting Zone the boat is in: its Strength, Shadow Darkness and Light/Dark Gradients, as
    // it lays them on the world. A side goes by its top's light (the side pictures keep no shade).
    reflected = LSReflect_Zone(reflected, shade.g);

    // Colour Boost: each colour pushed away from its own grey, so tints show more in the water.
    float boost = _LevelSelectReflectionMarch.w;
    if (boost > 0.0)
    {
        float grey = dot(reflected, float3(0.2126, 0.7152, 0.0722));
        reflected  = max(lerp(grey.xxx, reflected, 1.0 + boost), 0.0);
    }

    // TEMP — Show Side Pictures: every reflected pixel at full strength, grey for a top, an
    // underside or below, the side pictures' colours where a side was taken.
    if (_LevelSelectReflectionDebug.x > 0.5)
    {
        Out = lerp(float3(0.25, 0.25, 0.25), debugSide, side.a);
        return;
    }

    // Fading out towards the Fade Distance, along the Fade Curve.
    float fade = pow(saturate(1.0 - met / reach), max(look.y, 0.01));

    // Coming in from where a bank meets the water over the Shore Fade. Not under a roof, which is
    // met at once and would otherwise fade out whole, nor an underside, which no bank meets.
    float shore = (look.w > 0.0 && !underRoof && !fromBelow) ? saturate(met / look.w) : 1.0;

    // TEMP — Show Why Faint: green where the reflection shows, else the colour of whatever weakens it most.
    if (why)
    {
        float amount = saturate(strength * fade * angle * shore * cover * edge);
        float3 c = float3(0.0, 0.8, 0.0);
        if (amount < 0.25)
        {
            float least = fade; c = float3(1.0, 0.5, 0.0);
            if (angle < least) { least = angle; c = float3(1.0, 1.0, 0.0); }
            if (shore < least) { least = shore; c = float3(1.0, 0.0, 1.0); }
            if (cover < least) { least = cover; c = float3(0.0, 0.2, 1.0); }
            if (edge  < least) { least = edge;  c = float3(0.0, 1.0, 1.0); }
        }
        Out = c;
        return;
    }

    // The sky behind what was met, as far as it fades out — none behind a thing in full. Shore Fade
    // is left out: the bank still stands there, it only softens its line on the water.
    float3 behind = lerp(Colour, skyColour, skyAmount * (1.0 - saturate(fade * edge)));
    Out = lerp(behind, reflected, saturate(strength * fade * angle * shore * cover * edge));
}

// The reflection, with what the river water's Wave Bands do to it (LevelSelectReflectionRiver.hlsl;
// none on the wave water): bandTilt the bands' slope added to the mirror's tilt in x and z,
// bandCover how much of the reflection a band line hides here, 0 none to 1 all.
//
// Then the boat light's Reflection Fill on top of it all — where something is mirrored and where
// nothing is: the light's colour inside its pool, fading over its Softness, hidden by the Wave Band
// Cover as the reflection is, so it breaks up and moves the same way. Not darkened by the shadows
// or the Lighting Zone — it is the boat's own light — so it shows most where the water is dark.
void LSReflect_Core(float3 Colour, float3 Normal, float3 WorldPos, float2 bandTilt, float bandCover,
                    out float3 Out)
{
    LSReflect_Mirror(Colour, Normal, WorldPos, bandTilt, bandCover, Out);

    float fill = saturate(_LevelSelectBoatReflectionFill);

    // TEMP — Show Fill (Gizmo Manager): red the fill laid on, blue the pool it would fill.
    if (_LevelSelectReflectionDebug.z > 0.5)
    {
        float pool = LevelSelectBoatLightPool(WorldPos);
        Out = float3(fill * pool * (1.0 - saturate(bandCover)), 0.0, pool * 0.6);
        return;
    }

    if (fill <= 0.0 || _LevelSelectReflectionDebug.x > 0.5 || _LevelSelectReflectionDebug.y > 0.5) return;

    float amount = fill * LevelSelectBoatLightPool(WorldPos) * (1.0 - saturate(bandCover));
    Out = lerp(Out, _LevelSelectBoatLightColour.rgb, amount);
}

// The wave water's node: no Wave Bands of the river's.
void LevelSelectReflection_float(float3 Colour, float3 Normal, float3 WorldPos, out float3 Out)
{
    LSReflect_Core(Colour, Normal, WorldPos, float2(0.0, 0.0), 0.0, Out);
}

void LevelSelectReflection_half(half3 Colour, half3 Normal, float3 WorldPos, out half3 Out)
{
    float3 o;
    LevelSelectReflection_float(Colour, Normal, WorldPos, o);
    Out = o;
}

#endif
