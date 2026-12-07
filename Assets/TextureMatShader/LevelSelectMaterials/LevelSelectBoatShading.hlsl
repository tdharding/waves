// The procedural boat's stone (LevelSelectBoatShader) — RiverRunShading.hlsl's stone, with the
// soul fish's light baked onto it.
//
// Three differences from the river stone:
//   - The soul's light. Every corner of the boat was given, when the boat was built, the way from
//     it to the middle of the soul fish's head (UV4 — BoatDesignBuilder.BakeSoulLight). Here that
//     becomes light: full at the head, fading to nothing at the Boat Material preset's Soul Light
//     Radius, on the faces turned to the soul — by the normal the stone's normal map groups bend,
//     as the scene's lights are — times its Strength and Colour. It lights the stone (its colour,
//     decals, seams and grain, unlit) and goes out on SoulLight; the graph adds it AFTER the Level
//     Select Shadow, on top of what the scene's light and shadow left — so the baked shadow never
//     puts it out, and it never covers the scene's shading either.
//   - No Boat Light. That light is measured from the bottom of the boat, so on the boat itself it
//     lit the wrong faces; it still lights everything round the boat.
//   - No soul fish lamp. The soul's instanced light (the one that lights the stone, landscape and
//     fog round the boat) is skipped here: the baked light above takes its place on the boat.
//     Street lights and every other lamp still light it, as they light the stone.
//
// The boat's numbers are written per part through a property block by BoatDesignModel, every
// frame — BoatMaterialPreset.ApplyTo.
//
// GUID a65dc2e3819ab0643ad4fef7cd5f36fe — LevelSelectBoatShading.shadersubgraph and
// LevelSelectBoatShader.shadergraph point their Custom Function nodes at it.

#ifndef LEVEL_SELECT_BOAT_SHADING_INCLUDED
#define LEVEL_SELECT_BOAT_SHADING_INCLUDED

#include "Assets/ScriptsData/VisualEffectGraphScripts/InstancedLights.hlsl"

// xyz the middle of the soul fish's head in this part's own space (every part is built at the
// boat's origin, and the head sits on the mast's line, so the Shoulder turning never moves it);
// w 1 when the boat has a soul fish on top, 0 when not.
float4 _LevelSelectBoatSoul;

// x the Soul Light Radius in metres, y its Strength.
float4 _LevelSelectBoatSoulLight;

// The Soul Light Colour.
float4 _LevelSelectBoatSoulLightColour;

// TEMP — the Gizmo Manager's Boat Light view (BoatMaterialPreset.DebugView): 0 off, 1 the baked
// shadow (green lit, red shadowed), 2 the stone before the shadow, 3 the light alone. Remove once
// the boat's missing scene lighting is found.
float _LevelSelectBoatDebugView;

// How near a lamp has to be to the head's middle to be taken for the soul's own. The soul's lamp
// stands exactly there; no street light ever stands this close to the boat's soul.
#define LEVEL_SELECT_BOAT_SOUL_LAMP_SKIP 0.05

// The instanced lamps, as InstancedLights_float lights them, without the soul fish's own.
void LevelSelectBoatLamps(float3 worldPos, float3 n, out float lamps)
{
    lamps = 0.0;

    int    count   = min((int)_InstLightCount, INST_LIGHT_MAX);
    float  inner   = saturate(_InstLightFalloff);
    float3 nn      = dot(n, n) > 1e-8 ? normalize(n) : float3(0.0, 1.0, 0.0);
    bool   hasSoul = _LevelSelectBoatSoul.w > 0.5;
    float3 soul    = TransformObjectToWorld(_LevelSelectBoatSoul.xyz);

    for (int i = 0; i < INST_LIGHT_MAX; i++)
    {
        if (i >= count) break;

        float4 lamp = _InstLightPositions[i];
        if (hasSoul && distance(lamp.xyz, soul) < LEVEL_SELECT_BOAT_SOUL_LAMP_SKIP) continue;

        float radial, ndl;
        InstancedLightPoint(worldPos, nn, lamp.xyz, lamp.w, inner, radial, ndl);
        lamps += radial * ndl * _InstLightBrightness[i];
    }

    lamps *= _InstLightIntensity;
}

#define RIVER_RUN_LAMPS(worldPos, n, lamps) LevelSelectBoatLamps(worldPos, n, lamps)

#include "Assets/TextureMatShader/LevelSelectMaterials/RiverRunShading.hlsl"

// The soul's light on this pixel. SoulData is UV4 as the builder baked it: xyz the way from here
// to the head's middle in the part's own space, w 1 where it was baked at all. n is the world
// normal the light falls on — the stone's bent one, so the normal map groups shape it.
float3 LevelSelectBoatSoulLight(float4 soulData, float3 n)
{
    if (soulData.w < 0.5 || _LevelSelectBoatSoul.w < 0.5) return float3(0.0, 0.0, 0.0);

    // Into the world, scale and all, so its length is the distance in metres.
    float3 toSoul = mul((float3x3)UNITY_MATRIX_M, soulData.xyz);
    float  dist   = length(toSoul);
    float3 dir    = dist > 1e-5 ? toSoul / dist : float3(0.0, 1.0, 0.0);
    float3 nn     = dot(n, n) > 1e-8 ? normalize(n) : dir;

    float radius = max(_LevelSelectBoatSoulLight.x, 1e-4);
    float reach  = 1.0 - smoothstep(0.0, radius, dist);
    float facing = saturate(dot(nn, dir));

    return _LevelSelectBoatSoulLightColour.rgb * (_LevelSelectBoatSoulLight.y * reach * facing);
}

// RiverRunShading_float's outputs, the stone without the Boat Light, plus SoulLight — the soul's
// light on the unlit stone, for adding after the Level Select Shadow.
void LevelSelectBoatShading_float(
    float4 SeamData,
    float3 WorldNormal,
    float3 WorldPos,
    float3 BaseColour,
    float2 GrainUV,
    float4 FaceData,
    float4 GradientData,
    float4 SoulData,
    out float3 Colour,
    out float3 Tint,
    out float  Blend,
    out float  Seam,
    out float  Waterline,
    out float  Light,
    out float4 DecalsAbove,
    out float3 DecalsAboveKeep,
    out float3 Normal,
    out float  UnderWater,
    out float4 ShadowKey,
    out float3 SoulLight)
{
    float3 unlit;
    RiverRunShadeStoneWithUnlit(SeamData, WorldNormal, WorldPos, BaseColour, GrainUV, FaceData, GradientData,
                                Colour, Tint, Blend, Seam, Waterline, Light, DecalsAbove, DecalsAboveKeep,
                                Normal, UnderWater, unlit);

    float stoneRow = (float)RiverRunStoneIndex(FaceData);
    ShadowKey = FaceData.w >= 0.5 ? float4(LSSHADOW_SHEET_STONE, stoneRow, stoneRow, 0.0)
                                  : float4(0.0, 0.0, 0.0, 0.0);

    // The soul's light ON the stone — its own colour, decals, seams and grain — added to whatever the
    // scene's light and shadow left there, rather than laid over it as flat colour.
    SoulLight = LevelSelectBoatSoulLight(SoulData, Normal) * unlit;

    // TEMP — the Boat Light view. The view goes out on SoulLight (added after the shadow) with the
    // stone, decals and Shadow Key emptied, so nothing after this node changes it.
    if (_LevelSelectBoatDebugView > 0.5)
    {
        float3 show;
        if (_LevelSelectBoatDebugView < 1.5)
        {
            float lit = LevelSelectShadowLit(WorldNormal, WorldPos);
            show = float3(1.0 - lit, lit, 0.0);
        }
        else if (_LevelSelectBoatDebugView < 2.5) show = Colour;
        else                                      show = Light.xxx;

        SoulLight       = show;
        Colour          = float3(0.0, 0.0, 0.0);
        DecalsAbove     = float4(0.0, 0.0, 0.0, 0.0);
        DecalsAboveKeep = float3(1.0, 1.0, 1.0);
        ShadowKey       = float4(0.0, 0.0, 0.0, 0.0);
    }
}

void LevelSelectBoatShading_half(
    half4 SeamData,
    half3 WorldNormal,
    half3 WorldPos,
    half3 BaseColour,
    half2 GrainUV,
    half4 FaceData,
    half4 GradientData,
    half4 SoulData,
    out half3 Colour,
    out half3 Tint,
    out half  Blend,
    out half  Seam,
    out half  Waterline,
    out half  Light,
    out half4 DecalsAbove,
    out half3 DecalsAboveKeep,
    out half3 Normal,
    out half  UnderWater,
    out half4 ShadowKey,
    out half3 SoulLight)
{
    float3 c, t, k, nb, sl;
    float  b, s, w, l, u;
    float4 d, key;
    LevelSelectBoatShading_float(SeamData, WorldNormal, WorldPos, BaseColour, GrainUV, FaceData, GradientData,
                                 SoulData, c, t, b, s, w, l, d, k, nb, u, key, sl);
    Colour          = (half3)c;
    Tint            = (half3)t;
    Blend           = (half)b;
    Seam            = (half)s;
    Waterline       = (half)w;
    Light           = (half)l;
    DecalsAbove     = (half4)d;
    DecalsAboveKeep = (half3)k;
    Normal          = (half3)nb;
    UnderWater      = (half)u;
    ShadowKey       = (half4)key;
    SoulLight       = (half3)sl;
}

#endif
