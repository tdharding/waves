// The level select's baked shadows, cast by the LevelSelectLight.
//
// Bake Shadows (Lighting window) sends a ray out from the light through every texel of a
// shadow map and stores how far it got before it met something. Here a pixel looks up the texel
// for its own direction from the light: if it is farther away than that, something stands between
// it and the light, and it is in shadow. The light never moves, so the map is baked once.
//
// Drop the LevelSelectShadow subgraph between a graph's colour and its output: Colour in, the same
// colour out with the shadows laid in. Its Shadow Key says whose Shadow Gradient the shadow maps
// the colour through (see Shadow Gradients below); left at zero it is the plain darkening. The
// same key picks its Light Gradient, for where it is lit (see Light Gradients below).
//
// The map is octahedral — the sphere of directions folded flat, straight down at its centre.
// LSShadow_Fold must stay the inverse of LevelSelectShadowBaker.Unfold.

#ifndef LEVELSELECT_SHADOW_INCLUDED
#define LEVELSELECT_SHADOW_INCLUDED

// Distance from the light to the first thing in each direction.
TEXTURE2D(_LevelSelectShadowMap);

// xyz where the light stood when the map was baked; w the map's size in texels — 0 when nothing
// is baked, which leaves everything lit.
float4 _LevelSelectShadowFrom;

// x Darkness (0 none, 1 black), y Edge Softness in texels of a 2048 map.
float4 _LevelSelectShadowParams;

// About how wide a texel is, as an angle, times the map size. The fold stretches texels towards
// its edges, so this is on the generous side; it sets how far a surface is lifted off itself
// before it is compared, so that it never shadows itself by rounding.
#define LSSHADOW_TEXEL_ANGLE 3.0

// The map size the lift and the Edge Softness were tuned on. Both are measured against it
// whatever size the map is baked at, so a bigger map only sharpens the shadows' shapes — the
// lift and the soft edge stay the same width in the world.
#define LSSHADOW_TUNED_SIZE 2048.0

// A direction from the light → its place on the map, 0..1.
float2 LSShadow_Fold(float3 d)
{
    d /= abs(d.x) + abs(d.y) + abs(d.z);
    float2 ab = d.xz;
    if (d.y > 0.0)   // above the light: folded out into the corners
    {
        float2 s = float2(ab.x >= 0.0 ? 1.0 : -1.0, ab.y >= 0.0 ? 1.0 : -1.0);
        ab = (1.0 - abs(ab.yx)) * s;
    }
    return ab * 0.5 + 0.5;
}

// How lit a point at this distance is, at one place on the map (in texels): the four nearest
// texels each say lit or not, blended by how close the place is to each — so even a hard edge is
// a texel wide rather than stepped.
float LSShadow_Lit(float2 texel, float dist, int last)
{
    float2 t = texel - 0.5;
    float2 i = floor(t);
    float2 f = t - i;
    int2   p = int2(i);

    float s00 = LOAD_TEXTURE2D(_LevelSelectShadowMap, clamp(p,              int2(0, 0), int2(last, last))).r;
    float s10 = LOAD_TEXTURE2D(_LevelSelectShadowMap, clamp(p + int2(1, 0), int2(0, 0), int2(last, last))).r;
    float s01 = LOAD_TEXTURE2D(_LevelSelectShadowMap, clamp(p + int2(0, 1), int2(0, 0), int2(last, last))).r;
    float s11 = LOAD_TEXTURE2D(_LevelSelectShadowMap, clamp(p + int2(1, 1), int2(0, 0), int2(last, last))).r;

    float l00 = dist <= s00 ? 1.0 : 0.0;
    float l10 = dist <= s10 ? 1.0 : 0.0;
    float l01 = dist <= s01 ? 1.0 : 0.0;
    float l11 = dist <= s11 ? 1.0 : 0.0;
    return lerp(lerp(l00, l10, f.x), lerp(l01, l11, f.x), f.y);
}

// How lit a point is by the baked map: 1 out in the light (or with nothing baked), 0 deep in a
// shadow, soft between across the Edge Softness.
float LevelSelectShadowLit(float3 Normal, float3 WorldPos)
{
    float size = _LevelSelectShadowFrom.w;
    if (size < 1.0) return 1.0;

    float3 from = _LevelSelectShadowFrom.xyz;
    float  soft = max(_LevelSelectShadowParams.y, 0.0);

    // How wide a texel is out here, in metres. The surface is lifted off itself along its normal
    // and pulled towards the light by about that much (more for a softer edge, which looks wider).
    float texelWorld = length(WorldPos - from) * (LSSHADOW_TEXEL_ANGLE / LSSHADOW_TUNED_SIZE);
    float3 p = WorldPos + normalize(Normal) * texelWorld * (1.0 + soft);

    float3 v    = p - from;
    float  dist = length(v);
    float2 texel = LSShadow_Fold(v / max(dist, 1e-5)) * size;
    dist -= texelWorld * (1.0 + soft);

    int last = (int)size - 1;
    float lit;
    if (soft < 0.01)
    {
        lit = LSShadow_Lit(texel, dist, last);
    }
    else
    {
        // A 4×4 spread of lookups across the soft edge's width.
        lit = 0.0;
        float spread = soft / 1.5 * (size / LSSHADOW_TUNED_SIZE);
        [unroll] for (int y = 0; y < 4; y++)
        [unroll] for (int x = 0; x < 4; x++)
            lit += LSShadow_Lit(texel + (float2(x, y) - 1.5) * spread, dist, last);
        lit *= 1.0 / 16.0;
    }
    return lit;
}

// The plain shadow: the colour darkened by Darkness where the map says it is shaded. Kept for
// the code that asks only how lit a point is (River Edge Ripples hands in white).
void LevelSelectShadow_float(float3 Colour, float3 Normal, float3 WorldPos, out float3 Out)
{
    float darkness = saturate(_LevelSelectShadowParams.x);
    if (_LevelSelectShadowFrom.w < 1.0 || darkness <= 0.0)
    {
        Out = Colour;
        return;
    }

    Out = Colour * lerp(1.0 - darkness, 1.0, LevelSelectShadowLit(Normal, WorldPos));
}

void LevelSelectShadow_half(half3 Colour, half3 Normal, half3 WorldPos, out half3 Out)
{
    float3 colour;
    LevelSelectShadow_float(Colour, Normal, WorldPos, colour);
    Out = colour;
}

// ── Shadow Gradients ──
// In the shadow a pixel's brightness is looked up on a Shadow Gradient — dark tones at its left,
// light at its right — and the colour it lands on takes the pixel's place, as a gradient map
// would. The shadow is the mask, and Darkness is how strongly the mask lets the gradient through:
// 0 no shadow at all, 1 the gradient's colour in full. A solid black gradient is exactly the
// plain shadow above.
//
// Which gradient comes in on the Shadow Key, handed out by the shading in front of the shadow:
//   x the sheet — 0 none (plain black, the plain shadow), 1 the landscape variants, 2 the stone
//     types, 3 the river water, 4 the fog;
//   y the row on that sheet (a variant's or a stone type's place in its list, 0 A, 1 B …);
//   z a second row, w how much of it — where two variants blend, so do their shadows.
// The water and the fog each have the one row, and say so on the Shadow Key's own field.

#define LSSHADOW_SHEET_LANDSCAPE 1.0
#define LSSHADOW_SHEET_STONE     2.0
#define LSSHADOW_SHEET_WATER     3.0
#define LSSHADOW_SHEET_FOG       4.0

// How many rows each sheet holds, and how wide every row is — LevelSelectShadowGradients.Rows*
// and .Width.
#define LSSHADOW_LANDSCAPE_ROWS 16.0
#define LSSHADOW_STONE_ROWS     16.0
#define LSSHADOW_GRADIENT_W     64.0

TEXTURE2D(_LandscapeShadowGradients);
TEXTURE2D(_RiverRunStoneShadowGradients);
TEXTURE2D(_RiverWaterShadowGradient);
TEXTURE2D(_FogShadowGradient);

// One sampler for all four, so they cost a graph one sampler slot between them.
SAMPLER(sampler_LSShadowGradient_Linear_Clamp);

// 1 where that sheet has been pushed: x landscape, y stone, z water, w fog. A sheet nobody has
// pushed yet reads as black — the plain shadow — rather than as whatever an unbound texture holds.
float4 _LevelSelectShadowGradientsOn;

// The colour at t (0 dark .. 1 light) along one row of one sheet.
float3 LSShadow_GradientRow(float sheet, float row, float t)
{
    float  u  = (0.5 + t * (LSSHADOW_GRADIENT_W - 1.0)) / LSSHADOW_GRADIENT_W;
    float2 uv;

    if (sheet < LSSHADOW_SHEET_LANDSCAPE + 0.5)
    {
        if (_LevelSelectShadowGradientsOn.x < 0.5) return float3(0.0, 0.0, 0.0);
        uv = float2(u, (clamp(row, 0.0, LSSHADOW_LANDSCAPE_ROWS - 1.0) + 0.5) / LSSHADOW_LANDSCAPE_ROWS);
        return SAMPLE_TEXTURE2D_LOD(_LandscapeShadowGradients, sampler_LSShadowGradient_Linear_Clamp, uv, 0).rgb;
    }
    if (sheet < LSSHADOW_SHEET_STONE + 0.5)
    {
        if (_LevelSelectShadowGradientsOn.y < 0.5) return float3(0.0, 0.0, 0.0);
        uv = float2(u, (clamp(row, 0.0, LSSHADOW_STONE_ROWS - 1.0) + 0.5) / LSSHADOW_STONE_ROWS);
        return SAMPLE_TEXTURE2D_LOD(_RiverRunStoneShadowGradients, sampler_LSShadowGradient_Linear_Clamp, uv, 0).rgb;
    }
    if (sheet < LSSHADOW_SHEET_WATER + 0.5)
    {
        if (_LevelSelectShadowGradientsOn.z < 0.5) return float3(0.0, 0.0, 0.0);
        return SAMPLE_TEXTURE2D_LOD(_RiverWaterShadowGradient, sampler_LSShadowGradient_Linear_Clamp, float2(u, 0.5), 0).rgb;
    }
    if (_LevelSelectShadowGradientsOn.w < 0.5) return float3(0.0, 0.0, 0.0);
    return SAMPLE_TEXTURE2D_LOD(_FogShadowGradient, sampler_LSShadowGradient_Linear_Clamp, float2(u, 0.5), 0).rgb;
}

// A colour's brightness as the eye reads it, 0..1 — where it falls along a gradient. Taken in
// sRGB, as a paint program's gradient map would, so the middle of the gradient is mid grey on
// screen rather than a much darker linear half.
float LSShadow_Brightness(float3 colour)
{
    float l = saturate(dot(max(colour, 0.0), float3(0.2126, 0.7152, 0.0722)));
#if !defined(UNITY_COLORSPACE_GAMMA)
    l = l <= 0.0031308 ? l * 12.92 : 1.055 * pow(l, 1.0 / 2.4) - 0.055;
#endif
    return saturate(l);
}

// What the shadow turns this colour into: its brightness looked up on the key's gradient(s).
float3 LSShadow_Mapped(float4 key, float3 colour)
{
    if (key.x < 0.5) return float3(0.0, 0.0, 0.0);

    float  t = LSShadow_Brightness(colour);
    float3 a = LSShadow_GradientRow(key.x, key.y, t);
    if (key.w <= 1e-4) return a;
    return lerp(a, LSShadow_GradientRow(key.x, key.z, t), saturate(key.w));
}

// ── Light Gradients ──
// The same out in the light: a lit pixel's brightness is looked up on its Light Gradient, in full
// wherever the light falls and fading out across a shadow's soft edge. The same Shadow Key picks
// the row; key 0 has no Light Gradient and is left as it is. Black to white, the default, leaves
// a grey colour as it is.

TEXTURE2D(_LandscapeLightGradients);
TEXTURE2D(_RiverRunStoneLightGradients);
TEXTURE2D(_RiverWaterLightGradient);
TEXTURE2D(_FogLightGradient);

// 1 where that Light sheet has been pushed: x landscape, y stone, z water, w fog. One nobody has
// pushed yet leaves the colour as it is.
float4 _LevelSelectLightGradientsOn;

// Whether this key has a Light Gradient to look up at all.
bool LSLight_Has(float4 key)
{
    if (key.x < 0.5 || key.x > LSSHADOW_SHEET_FOG + 0.5) return false;
    if (key.x < LSSHADOW_SHEET_LANDSCAPE + 0.5) return _LevelSelectLightGradientsOn.x > 0.5;
    if (key.x < LSSHADOW_SHEET_STONE + 0.5)     return _LevelSelectLightGradientsOn.y > 0.5;
    if (key.x < LSSHADOW_SHEET_WATER + 0.5)     return _LevelSelectLightGradientsOn.z > 0.5;
    return _LevelSelectLightGradientsOn.w > 0.5;
}

// The colour at t (0 dark .. 1 light) along one row of one Light sheet.
float3 LSLight_GradientRow(float sheet, float row, float t)
{
    float u = (0.5 + t * (LSSHADOW_GRADIENT_W - 1.0)) / LSSHADOW_GRADIENT_W;

    if (sheet < LSSHADOW_SHEET_LANDSCAPE + 0.5)
    {
        float2 uv = float2(u, (clamp(row, 0.0, LSSHADOW_LANDSCAPE_ROWS - 1.0) + 0.5) / LSSHADOW_LANDSCAPE_ROWS);
        return SAMPLE_TEXTURE2D_LOD(_LandscapeLightGradients, sampler_LSShadowGradient_Linear_Clamp, uv, 0).rgb;
    }
    if (sheet < LSSHADOW_SHEET_STONE + 0.5)
    {
        float2 uv = float2(u, (clamp(row, 0.0, LSSHADOW_STONE_ROWS - 1.0) + 0.5) / LSSHADOW_STONE_ROWS);
        return SAMPLE_TEXTURE2D_LOD(_RiverRunStoneLightGradients, sampler_LSShadowGradient_Linear_Clamp, uv, 0).rgb;
    }
    if (sheet < LSSHADOW_SHEET_WATER + 0.5)
        return SAMPLE_TEXTURE2D_LOD(_RiverWaterLightGradient, sampler_LSShadowGradient_Linear_Clamp, float2(u, 0.5), 0).rgb;
    return SAMPLE_TEXTURE2D_LOD(_FogLightGradient, sampler_LSShadowGradient_Linear_Clamp, float2(u, 0.5), 0).rgb;
}

// What the light turns this colour into (only for a key LSLight_Has).
float3 LSLight_Mapped(float4 key, float3 colour)
{
    float  t = LSShadow_Brightness(colour);
    float3 a = LSLight_GradientRow(key.x, key.y, t);
    if (key.w <= 1e-4) return a;
    return lerp(a, LSLight_GradientRow(key.x, key.z, t), saturate(key.w));
}

// Colour, Normal, WorldPos as LevelSelectShadow; Key the Shadow Key above. The light's gradient
// goes on where it is lit, then the shadow's where it is not — both looked up from the colour as
// it came in.
// ── Lighting Zone Gradients ──
// While the boat is in a Lighting Zone: its Light Gradient over the lit areas and its Dark Gradient
// over the shadowed ones, on top of each material's own, at the zone's opacities (× how far in).
// Row 0 light, row 1 dark; pushed by LevelSelectLightingZone every frame (0 opacities = none).
// Guarded: LevelSelectReflection.hlsl reads them too, and both can sit in one graph.
#ifndef LIGHTING_ZONE_GRADIENTS_DECLARED
#define LIGHTING_ZONE_GRADIENTS_DECLARED
TEXTURE2D(_LightingZoneGradients);
float4 _LightingZoneGradientParams;   // x light opacity, y dark opacity
#endif

float3 LSZone_Mapped(float row, float3 colour)
{
    float t = LSShadow_Brightness(colour);
    float u = (0.5 + t * (LSSHADOW_GRADIENT_W - 1.0)) / LSSHADOW_GRADIENT_W;
    return SAMPLE_TEXTURE2D_LOD(_LightingZoneGradients, sampler_LSShadowGradient_Linear_Clamp,
                                float2(u, (row + 0.5) * 0.5), 0).rgb;
}

void LevelSelectShadowMapped_float(float3 Colour, float3 Normal, float3 WorldPos, float4 Key, out float3 Out)
{
    float darkness = saturate(_LevelSelectShadowParams.x);
    bool  light    = LSLight_Has(Key);
    bool  shadow   = _LevelSelectShadowFrom.w >= 1.0 && darkness > 0.0;
    float2 zone   = saturate(_LightingZoneGradientParams.xy);
    bool   zoned  = zone.x > 0.0 || zone.y > 0.0;
    if (!light && !shadow && !zoned)
    {
        Out = Colour;
        return;
    }

    // 1 everywhere when nothing is baked: all of it is out in the light.
    float lit = LevelSelectShadowLit(Normal, WorldPos);

    float3 c = Colour;
    if (light && lit > 0.0) c = lerp(Colour, LSLight_Mapped(Key, Colour), lit);

    float mask = shadow ? (1.0 - lit) * darkness : 0.0;
    if (mask > 0.0) c = lerp(c, LSShadow_Mapped(Key, Colour), mask);

    // The Lighting Zone the boat is in, on top.
    if (zone.x > 0.0 && lit > 0.0)  c = lerp(c, LSZone_Mapped(0.0, c), lit * zone.x);
    if (zone.y > 0.0 && lit < 1.0)  c = lerp(c, LSZone_Mapped(1.0, c), (1.0 - lit) * zone.y);

    Out = c;
}

void LevelSelectShadowMapped_half(half3 Colour, half3 Normal, half3 WorldPos, half4 Key, out half3 Out)
{
    float3 colour;
    LevelSelectShadowMapped_float(Colour, Normal, WorldPos, Key, colour);
    Out = colour;
}

// ── Building a key where several variants share a pixel ──
// Keeps the two heaviest rows: pick = (row A, weight A, row B, weight B), rows below zero empty.
// Start from LSSHADOW_PICK_NONE.
#define LSSHADOW_PICK_NONE float4(-1.0, 0.0, -1.0, 0.0)

void LSShadow_PickAdd(inout float4 pick, float row, float weight)
{
    if (weight <= 1e-5) return;

    if      (abs(pick.x - row) < 0.5) pick.y += weight;
    else if (abs(pick.z - row) < 0.5) pick.w += weight;
    else if (weight > pick.w)         pick.zw = float2(row, weight);

    if (pick.w > pick.y) pick = pick.zwxy;
}

float4 LSShadow_PickKey(float sheet, float4 pick)
{
    if (pick.x < -0.5 || pick.y <= 0.0) return float4(0.0, 0.0, 0.0, 0.0);
    bool  two   = pick.z > -0.5 && pick.w > 0.0;
    float blend = two ? pick.w / (pick.y + pick.w) : 0.0;
    return float4(sheet, pick.x, two ? pick.z : pick.x, blend);
}

#endif
