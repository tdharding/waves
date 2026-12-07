// River Sonar Reveal — the level select sonar. Inside a circle round the boat the river water stops
// being water: you see what is under the surface (the bed, the walls, fish), coloured by how deep it
// lies through the Depth Gradient. Outside the circle the water is untouched.
//
// The circle is measured flat (X/Z) from the boat, so it is the same circle on every river, pool
// and lake it reaches. Radius 0 = the water is left exactly as it was.
//
// Edge Width softens the circle's rim: the reveal is full out to Radius - Edge Width, and the water
// is back to normal at Radius.
//
// DEPTH: for each water pixel, the scene depth gives the point behind it; its depth is how far it lies
// straight down from this bit of surface. 0 = the left end of the Depth Gradient, Max Depth (and
// deeper) = the right end. The gradient's alpha is how much its colour covers the view there:
// 0 = the plain view underneath, 1 = the gradient's colour.
//
// The view underneath comes from the Opaque Texture (on in PC_RPAsset), so transparent things
// behind the water are not in it.
//
// Goes last on the water's Colour and Alpha (after River Water Grain, before White Fade).
//
// Settings: LevelSelectSonarPreset, tuned in Tools > Level Design > Sonar Tuner. LevelSelectSonar (on the
// boat, put there by the Level Designer; opens the circle on the S key) pushes these globals every frame.

#ifndef RIVER_SONAR_REVEAL_INCLUDED
#define RIVER_SONAR_REVEAL_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

float4 _RiverSonarRevealCentre;   // .xyz = the boat, the middle of the circle
float  _RiverSonarRevealRadius;   // world units from the boat the circle reaches right now; 0 = off
float  _RiverSonarRevealEdge;     // world units the rim softens over, inside Radius
float  _RiverSonarMaxDepth;       // world units below the surface the Depth Gradient's right end sits at
TEXTURE2D(_RiverSonarDepthRamp);  // the Depth Gradient, baked left to right (rgb + alpha)
SAMPLER(sampler_RiverSonarDepthRamp);

void RiverSonarReveal_float(float3 ColourIn, float AlphaIn, float3 WorldPos, float4 ScreenPos,
                            out float3 Colour, out float Alpha)
{
    Colour = ColourIn;
    Alpha  = AlphaIn;
#if !defined(SHADERGRAPH_PREVIEW)
    if (_RiverSonarRevealRadius <= 0.0) return;

    float d      = length(WorldPos.xz - _RiverSonarRevealCentre.xz);
    float edge   = max(_RiverSonarRevealEdge, 1e-5);
    float inside = 1.0 - smoothstep(_RiverSonarRevealRadius - edge, _RiverSonarRevealRadius, d);
    if (inside <= 0.0) return;

    float2 uv  = ScreenPos.xy;
    float  raw = SampleSceneDepth(uv);
#if !UNITY_REVERSED_Z
    raw = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, raw);
#endif
    float3 behind = ComputeWorldSpacePosition(uv, raw, UNITY_MATRIX_I_VP);

    float  depth = max(WorldPos.y - behind.y, 0.0);
    float  t     = saturate(depth / max(_RiverSonarMaxDepth, 1e-5));
    float4 ramp  = SAMPLE_TEXTURE2D_LOD(_RiverSonarDepthRamp, sampler_RiverSonarDepthRamp, float2(t, 0.5), 0);

    float3 view = lerp(SampleSceneColor(uv), ramp.rgb, ramp.a);

    Colour = lerp(ColourIn, view, inside);
    Alpha  = lerp(AlphaIn, 1.0, inside);
#endif
}

void RiverSonarReveal_half(half3 ColourIn, half AlphaIn, half3 WorldPos, half4 ScreenPos,
                           out half3 Colour, out half Alpha)
{
    float3 c; float a;
    RiverSonarReveal_float(ColourIn, AlphaIn, WorldPos, ScreenPos, c, a);
    Colour = (half3)c;
    Alpha  = (half)a;
}

#endif // RIVER_SONAR_REVEAL_INCLUDED
