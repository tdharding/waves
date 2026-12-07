// The level select's baked reflections on the river water, shaped by the river water's own Wave
// Bands (River Tuner > Water Lines > Wave Bands) — the same bands, moving, waving and meandering
// with them, softened with distance from the boat as they are.
//
// Two settings, in River Tuner > Reflections:
//   Wave Band Cover — how much the band lines hide the reflection; at 1 it shows only in the gaps.
//   Wave Band Cover Outer — the reverse: how much the gaps between the lines hide it; at 1 it shows
//                     only on the lines.
//   Wave Band Bend  — how far each band tilts the mirror, as a ridge of the Bend Shape curve would,
//                     so the reflection breaks into slices along the bands.
//   Wave Band Bend Shape — that ridge, its own curve (not the boat light's Bump Shape).
//   Wave Band Bend Limit — the most the mirror may tilt; 0 no limit.
//   Wave Band Bend Grain — the bands' grain tilting the mirror a little, speck by speck, on the
//                     lines only, so each slice looks worn.
// All 0, or the bands' Strength 0, and it is LevelSelectReflection exactly.
//
// Drop the LevelSelectReflectionRiver subgraph where LevelSelectReflection would go — same Colour,
// Normal and Position in, same colour out. The wave water keeps LevelSelectReflection: its bands are
// its own (WaveBands.hlsl), not the river's.

#ifndef LEVELSELECT_REFLECTION_RIVER_INCLUDED
#define LEVELSELECT_REFLECTION_RIVER_INCLUDED

#include "RiverEdgeRipples.hlsl"
#include "LevelSelectReflection.hlsl"

// x Wave Band Cover (0..1, on the lines), y Wave Band Bend, z Wave Band Cover Outer (0..1, in the
// gaps between the lines). Pushed by RiverReflectionSettings.Push().
float4 _LevelSelectReflectionWaveBands;

// x Bend Limit (tilt, 0 = none), y Bend Grain (tilt, 0 = none); z, w unused.
float4 _LevelSelectReflectionBend;

// The Wave Band Bend Shape curve, evenly across one band, back edge first. Must match
// RiverReflectionSettings.BendShapeSamples.
#define LSREFLECT_BEND_SHAPE_SAMPLES 128
float _LevelSelectReflectionBendShape[LSREFLECT_BEND_SHAPE_SAMPLES];

// The bend ridge's height at one point of the band family, read off the Bend Shape curve as
// RiverWaveBandBumpHeight reads the Bump Shape: across the band the point is in, flat between bands.
float LSReflect_BendHeight(float cyc)
{
    float w = clamp(_RiverWaveBandWidth, 0.01, 0.98);
    float x = (frac(cyc) - (0.5 - 0.5 * w)) / w;   // 0 on the band's back edge, 1 on its front
    if (x <= 0.0 || x >= 1.0) return 0.0;

    float f = x * (LSREFLECT_BEND_SHAPE_SAMPLES - 1);
    int   i = min((int)f, LSREFLECT_BEND_SHAPE_SAMPLES - 2);
    return lerp(_LevelSelectReflectionBendShape[i], _LevelSelectReflectionBendShape[i + 1], f - i);
}

// The tilt held to the Limit — how much is capped, the direction kept.
float2 LSReflect_Limit(float2 tilt)
{
    float limit = _LevelSelectReflectionBend.x;
    if (limit <= 0.0) return tilt;

    float m = length(tilt);
    return m > limit ? tilt * (limit / m) : tilt;
}

void LevelSelectReflectionRiver_float(float3 Colour, float3 Normal, float3 WorldPos, out float3 Out)
{
    float  cover = 0.0;
    float2 tilt  = float2(0.0, 0.0);

    float coverInner = saturate(_LevelSelectReflectionWaveBands.x);
    float coverOuter = saturate(_LevelSelectReflectionWaveBands.z);
    float bend       = max(_LevelSelectReflectionWaveBands.y, 0.0);
    float grain      = max(_LevelSelectReflectionBend.y, 0.0);
    if (_RiverWaveBandStrength > 0.0 && (coverInner > 0.0 || coverOuter > 0.0 || bend > 0.0 || grain > 0.0))
    {
        float soften = RiverDistanceSoften(WorldPos);

        // Read where the lake's Ripple Areas have pushed the bands to (Wave Bands — Ripple
        // Movement), so the reflection keeps to the bands: both copies while they're being carried.
        RiverRippleTaps taps = RiverWaveBandTaps(WorldPos);
        [unroll] for (int tap = 0; tap < 2; tap++)
        {
            float w = tap == 0 ? taps.W0 : taps.W1;
            if (w <= 0.0) continue;
            float3 pos = tap == 0 ? taps.P0 : taps.P1;
            float  cyc = RiverWaveBandCycle(pos);

            // The band's profile is 1 on a line, 0 in the gap: Wave Band Cover hides the reflection
            // on the lines, Wave Band Cover Outer the reverse, in the gaps.
            if (coverInner > 0.0 || coverOuter > 0.0)
            {
                float onLine = RiverWaveBandProfile(cyc, saturate(_RiverWaveBandSoftness));
                cover += lerp(coverOuter, coverInner, onLine) * soften * w;
            }

            // The ridge's slope, as RiverWaveBandBoatBump takes it: two more samples a short step
            // along x and z. Height in band spacings, so the bands' Frequency cancels out of the tilt.
            if (bend > 0.0)
            {
                float e  = RIVER_WAVE_BAND_BUMP_STEP / max(_RiverWaveBandFrequency, 1e-4);
                float h0 = LSReflect_BendHeight(cyc);
                float hx = LSReflect_BendHeight(RiverWaveBandCycle(pos + float3(e, 0.0, 0.0)));
                float hz = LSReflect_BendHeight(RiverWaveBandCycle(pos + float3(0.0, 0.0, e)));
                float k  = bend / RIVER_WAVE_BAND_BUMP_STEP;
                tilt += -float2(hx - h0, hz - h0) * k * soften * w;
            }

            // Bend Grain: the bands' grain, at their Grain Size, as two noises — one per axis, the
            // second from a fixed offset — tilting the mirror up to Bend Grain either way, on the lines.
            if (grain > 0.0)
            {
                float  onLine = RiverWaveBandProfile(cyc, saturate(_RiverWaveBandSoftness));
                float2 p      = pos.xz / max(_RiverWaveBandGrainSize, 0.0001);
                float2 n      = float2(RiverEdgeGradientNoise(p), RiverEdgeGradientNoise(p + 31.7));
                tilt += n * 2.0 * grain * onLine * soften * w;
            }
        }

        tilt = LSReflect_Limit(tilt);
    }

    LSReflect_Core(Colour, Normal, WorldPos, tilt, cover, Out);
}

void LevelSelectReflectionRiver_half(half3 Colour, half3 Normal, float3 WorldPos, out half3 Out)
{
    float3 o;
    LevelSelectReflectionRiver_float(Colour, Normal, WorldPos, o);
    Out = o;
}

#endif
