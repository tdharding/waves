// The boat's light on the map — the level select's take on the light the boat carries inside a
// level (the darkness mask on the Waves water, InstancedLights.hlsl on everything else). Two parts,
// both added on top of the world's own light, since nothing out here is dark to begin with:
//
//   the pool   — every surface within Radius of the boat brightens by Strength, fading to nothing
//                over Softness past it (the same 1 - smoothstep shape as the boat light inside);
//   the facing — within the same pool, the faces turned towards the boat brighten by a further
//                Facing Strength, N·L against the boat, the way an instanced light lights the near
//                side of what it stands beside.
//
// The river water takes only the pool: it lies flat and faces straight up, so it would face the
// boat the same everywhere.
//
// All bare $Globals. Settings pushed by LevelSelectLight.Push() from ApplyAesthetics; the boat's
// position by LevelSelectBoatToShaders each LateUpdate, under its own name because RiverRunShader
// already declares _BoatWorldCenter as a graph property and a second declaration would clash. No
// light in the scene → Strength and Facing Strength 0 → nothing added.
//
// Included by RiverRunShading.hlsl and LandscapeShading.hlsl, and the LevelSelectBoatLight
// subgraph's node on the water, so it is guarded.

#ifndef LEVEL_SELECT_BOAT_LIGHT_INCLUDED
#define LEVEL_SELECT_BOAT_LIGHT_INCLUDED

// The instanced light points (street lights, Power Warp orbs, the soul fish) — the water takes
// them in its Boat Light node, lit the same as the stone: N·L against the water's up, times the
// structure preset's Lamp Light. No lights in the scene = no count = nothing added.
#include "Assets/ScriptsData/VisualEffectGraphScripts/InstancedLights.hlsl"

// Guarded: RiverRunShading.hlsl declares it too.
#ifndef RIVER_RUN_LAMP_LIGHT_DECLARED
#define RIVER_RUN_LAMP_LIGHT_DECLARED
float _RiverRunLampLight;
#endif

// The boat's position, the light's numbers and LevelSelectBoatLightPool — shared with
// LevelSelectReflection.hlsl, so in a file of their own.
#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectBoatLightPool.hlsl"

// How much brighter the water's wave bands and edge ripples come out inside the pool: 0 leaves
// them as they are, 1 doubles them at full pool. Read by RiverEdgeRipples.hlsl.
float _LevelSelectBoatLightWaterLines;

// The soft light round the same soul: x Radius, y Strength. Pushed by LevelSelectLight.Push().
float4 _LevelSelectBoatSoftLight;

// How much the boat lights this point, before its colour. Facing 0 leaves the facing part out.
float LevelSelectBoatLightAmount(float3 n, float3 worldPos, float facing)
{
    float3 d      = _LevelSelectBoatLightCentre.xyz - worldPos;
    float  dist   = length(d);
    float  radial = LevelSelectBoatLightPool(worldPos);

    float ndl = saturate(dot(n, d / max(dist, 1e-4)));

    // The soft light (2026-12-06): a second pool round the same soul, brightest at the soul and
    // fading all the way out to its own Radius. Faded with the soul like the pool above.
    float softRadius = max(_LevelSelectBoatSoftLight.x, 1e-4);
    float soft = (1.0 - smoothstep(0.0, softRadius, dist)) * saturate(_LevelSelectBoatLightCentre.w)
               * _LevelSelectBoatSoftLight.y;

    return radial * (_LevelSelectBoatLight.z + ndl * _LevelSelectBoatLight.w * facing) + soft;
}

// The boat's light added onto a colour. n must be unit length.
float3 LevelSelectBoatLightOnto(float3 colour, float3 n, float3 worldPos, float facing)
{
    return colour + _LevelSelectBoatLightColour.rgb * LevelSelectBoatLightAmount(n, worldPos, facing);
}

// The subgraph's node, for the river water — the boat's pool only, plus the instanced light
// points the way the stone takes them.
void LevelSelectBoatLight_float(float3 In, float3 WorldPos, out float3 Out)
{
    float3 up = float3(0.0, 1.0, 0.0);
    float lamps, lampsNear;
    InstancedLights_float(WorldPos, up, lamps, lampsNear);
    Out = LevelSelectBoatLightOnto(In, up, WorldPos, 0.0) + lamps * _RiverRunLampLight;
}

void LevelSelectBoatLight_half(half3 In, float3 WorldPos, out half3 Out)
{
    float3 o;
    LevelSelectBoatLight_float(In, WorldPos, o);
    Out = o;
}

#endif
