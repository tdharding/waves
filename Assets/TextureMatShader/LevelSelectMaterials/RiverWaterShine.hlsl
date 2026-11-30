// Shine points on the lakes' Ripple Area crests — PROTOTYPE.
//
// Two hand-drawn masks (black sparkles on white) lie over the water seen from above, each tiled
// at its own size, so the two layers sometimes overlap and sometimes show alone. A sparkle shows
// only on the crest of a Ripple Area's wave, and only out in the Level Select Light: in the baked
// shadows it is gone, faded across the shadow's soft edge like everything else.
//
// No animation: the masks stand still. The crests move through them, as the waves themselves do.
//
// Settings are the water preset's Lake Ripple Areas (River Tuner), pushed every frame by
// RiverEdgeRippleSettings — bare globals, like the rest of the water's.

#ifndef RIVER_WATER_SHINE_INCLUDED
#define RIVER_WATER_SHINE_INCLUDED

#include "RiverEdgeRipples.hlsl"   // the Ripple Areas' waves, and the baked shadow

// The two masks. White when none is set, which shows nothing.
TEXTURE2D(_RiverShineMask1);
TEXTURE2D(_RiverShineMask2);
SAMPLER(sampler_RiverShine_Linear_Repeat);

// x Strength (0 none, 1 white), y Layer 1 Size, z Layer 2 Size (metres one tile spans),
// w Crest Width (0..1 — how far down the wave from its top the shine reaches).
float4 _RiverShineParams;

// Layer 2's tiles start an odd fraction of a tile along, so its corners never sit on Layer 1's.
#define RIVER_SHINE_LAYER2_OFFSET float2(0.37, 0.61)

// TEMP [ShineDebug] 2026-11-22: 1 draws the shine BLACK, so it shows even on water that is
// already white at the crests. Back to 0 (or removed) once the shine is seen.
#define RIVER_SHINE_DEBUG_BLACK 1

// The Ripple Areas' wave at a point, -1 trough .. +1 crest, held to one wave's worth where areas
// overlap — as RiverRippleAreaSum, without the brightness or height each area's preset puts on it.
float RiverShineWave(float2 p)
{
    int count = min((int)_RiverRippleAreaCount, RIVER_RIPPLE_AREA_MAX);
    float total = 0.0;
    [loop] for (int i = 0; i < count; i++)
    {
        float4 a = _RiverRippleAreaA[i];
        if (_RiverRippleAreaB[i].x < 0.5) continue;
        float2 d = p - a.xy;
        if (dot(d, d) >= a.z * a.z) continue;
        total += RiverRippleAreaOne(i, p);
    }
    return total / max(abs(total), 1.0);
}

void RiverWaterShine_float(float3 Colour, float3 Normal, float3 WorldPos, out float3 Out)
{
    Out = Colour;

    float strength = saturate(_RiverShineParams.x);
    if (strength <= 0.0 || _RiverRippleAreaCount < 0.5) return;

    // On the crest: nothing below 1 - 2 × Crest Width, full at the very top of the wave.
    float width = max(saturate(_RiverShineParams.w), 1e-3) * 2.0;
    float crest = saturate((RiverShineWave(WorldPos.xz) - (1.0 - width)) / width);
    if (crest <= 0.0) return;

    // The masks: black is shine.
    float2 p  = WorldPos.xz;
    float  m1 = 1.0 - SAMPLE_TEXTURE2D(_RiverShineMask1, sampler_RiverShine_Linear_Repeat,
                                       p / max(_RiverShineParams.y, 1e-3)).r;
    float  m2 = 1.0 - SAMPLE_TEXTURE2D(_RiverShineMask2, sampler_RiverShine_Linear_Repeat,
                                       p / max(_RiverShineParams.z, 1e-3) + RIVER_SHINE_LAYER2_OFFSET).r;
    float shine = max(m1, m2) * crest;
    if (shine <= 0.0) return;

    // Out in the light only.
    shine *= LevelSelectShadowLit(Normal, WorldPos);

#if RIVER_SHINE_DEBUG_BLACK
    Out = lerp(Colour, float3(0.0, 0.0, 0.0), saturate(shine * strength));   // TEMP [ShineDebug]
#else
    Out = lerp(Colour, float3(1.0, 1.0, 1.0), saturate(shine * strength));
#endif
}

void RiverWaterShine_half(half3 Colour, half3 Normal, half3 WorldPos, out half3 Out)
{
    float3 o;
    RiverWaterShine_float(Colour, Normal, WorldPos, o);
    Out = (half3)o;
}

#endif
