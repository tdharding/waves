#ifndef SOUL_FISH_SHADER_INCLUDED
#define SOUL_FISH_SHADER_INCLUDED

// SoulFishShader.hlsl — the whole look of SoulFishShader.shadergraph, in one Custom Function node
// (name SoulFishShading). Made for the Level Select boat's soul fish; any fish can wear it.
//
// Kept as plain as the stone and the landscape:
//   Body Colour, with the face painted on the head
//   → lit by the Level Select light (half lambert) and the street lights, as the stone is,
//     with the surface bent by the Normal Map first
//   → the boat's light added, as on the stone
//   → the baked shadow, through the fish's own Light Gradient and Shadow Gradient
//   → the crease glow added on top, which the shadow dims only as far as Crease Shadow Strength.
//
// Every number comes from a Soul Fish Preset (Soul Fish Material Tuner), written onto the fish's
// renderer by SoulFishPreset.ApplyTo — the material's own values are only what shows before that.
// The world's light, lamps, boat light and baked shadow are the same bare globals the stone reads.

#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectBoatLight.hlsl"
#include "Assets/TextureMatShader/LevelSelectMaterials/LevelSelectShadow.hlsl"

// Where the made-up light stands and how strong it is — off the scene's LevelSelectLight, the same
// pair RiverRunShading.hlsl reads.
float4 _LevelSelectLightPosition;
float  _LevelSelectLightStrength;

// ── Light ──

// Half lambert, exactly as the stone's RiverRunHalfLambert: 1 square on to the light, 0.5 side
// on, 0 turned away, times Strength. Below zero strength = no light in the scene: flat 1.
float SoulFish_HalfLambert(float3 n, float3 worldPos)
{
    float3 toLight = _LevelSelectLightPosition.xyz - worldPos;
    toLight = dot(toLight, toLight) > 1e-8 ? normalize(toLight) : float3(0.0, 1.0, 0.0);
    float ndl = dot(n, toLight) * 0.5 + 0.5;
    return _LevelSelectLightStrength < 0.0 ? 1.0 : saturate(ndl) * _LevelSelectLightStrength;
}

// The made-up light with the street lights added, as the stone's RiverRunLight.
float SoulFish_Light(float3 n, float3 worldPos)
{
    float lamps, lampsNear;
    InstancedLights_float(worldPos, n, lamps, lampsNear);
    return SoulFish_HalfLambert(n, worldPos) + lamps * _RiverRunLampLight;
}

// ── Normal map and crease map, laid on from three sides ──
// In the fish's own space (scaled to metres), so both ride with it and need no UVs.

float3 SoulFish_Weights(float3 n)
{
    float3 w = pow(abs(n), 4.0);
    return w / max(w.x + w.y + w.z, 1e-5);
}

// One side's bend (tangent xy). The map is imported as Unity's "Normal map" type.
float2 SoulFish_Bend(UnityTexture2D map, float2 uv, float strength)
{
    return UnpackNormalScale(SAMPLE_TEXTURE2D(map.tex, map.samplerstate, uv), strength).xy;
}

float SoulFish_Height(UnityTexture2D map, float2 uv)
{
    return SAMPLE_TEXTURE2D(map.tex, map.samplerstate, uv).r;
}

// ── The face ──
// Head: xyz the head's middle in the fish's own space, w its radius — 0 = no face.
// Looked at from the front (the fish's +Z, the boat's front): the head's surface is flattened onto
// a disc, -1..1 across. Offset slides the face across that disc, Scale sizes it; the round patch of
// Face Colour is Radius across, and the decal fills the square Scale across, centred on it.
// Returns the patch's coverage; the decal comes back in decal — exactly as drawn: its own colours
// in rgb, its alpha (the outline) in a.
float SoulFish_Face(float3 objectPos, float4 head, float2 offset, float scale, float radius,
                    float softness, UnityTexture2D decalMap, out float4 decal)
{
    decal = float4(0.0, 0.0, 0.0, 0.0);
    if (head.w <= 0.0) return 0.0;

    float3 d    = objectPos - head.xyz;
    float  dist = length(d);
    float3 dir  = d / max(dist, 1e-6);

    // Only the head's own surface (the faceted ball stays within a few percent of its radius;
    // the body's cone only touches that band where it meets the head, underneath), and only the
    // half that looks forward, faded over its rim.
    float onHead = step(abs(dist - head.w), head.w * 0.12);
    float front  = saturate(dir.z * 6.0);
    float keep   = onHead * front;

    // Across the face as seen from in front: right is the fish's -X.
    float2 q = (float2(-dir.x, dir.y) - offset) / max(scale, 1e-4);

    // The patch: a circle Radius across, its edge eased by the softness (at least a pixel).
    float r     = length(q);
    float rSoft = max(softness * radius, fwidth(r));
    float patch = 1.0 - smoothstep(radius - rSoft, radius + rSoft, r);

    // The decal, as drawn — nothing done to it. Sampled everywhere (no branch round a texture
    // read) and kept only inside its own square.
    float2 uv     = q * 0.5 + 0.5;
    float  inside = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
    float4 s      = SAMPLE_TEXTURE2D(decalMap.tex, decalMap.samplerstate, saturate(uv));
    decal = float4(s.rgb, s.a * inside * keep);

    return patch * keep;
}

// ── Gradients ──
// Gradients: the fish's own 64 x 2 sheet — row 0 (bottom) its Shadow Gradient, row 1 its Light
// Gradient, built by SoulFishPreset. GradientsOn 0 = nobody has written it yet: the plain shadow.
float3 SoulFish_Gradient(UnityTexture2D sheet, float row, float t)
{
    float2 uv = float2((0.5 + t * (LSSHADOW_GRADIENT_W - 1.0)) / LSSHADOW_GRADIENT_W, (row + 0.5) * 0.5);
    return SAMPLE_TEXTURE2D_LOD(sheet.tex, sampler_LSShadowGradient_Linear_Clamp, uv, 0).rgb;
}

void SoulFishShading_float(
    float3 ObjectPosition,          // Position node, Object space
    float3 ObjectNormal,            // Normal Vector node, Object space
    float4 BodyColour,
    UnityTexture2D Gradients,
    float  GradientsOn,
    float  ShadowStrength,
    UnityTexture2D NormalMap,
    float  NormalTiling,
    float  NormalStrength,
    UnityTexture2D CreaseMap,
    float4 CreaseColour,
    float  CreaseStrength,
    float  CreaseDepth,
    float  CreaseSoftness,
    float  CreaseShadowStrength,
    float4 FaceHead,
    float4 FaceColour,
    UnityTexture2D FaceDecal,
    float  FaceRadius,
    float  FaceScale,
    float2 FaceOffset,
    float  FaceEdgeSoftness,
    float  FaceLight,
    out float3 Colour)
{
    float3 n        = normalize(ObjectNormal);
    float3 worldPos = TransformObjectToWorld(ObjectPosition);
    float3 worldN   = normalize(TransformObjectToWorldNormal(n));

    // ── Normal map and crease map, from three sides ──
    float3 objectScale = float3(length(UNITY_MATRIX_M._m00_m10_m20),
                                length(UNITY_MATRIX_M._m01_m11_m21),
                                length(UNITY_MATRIX_M._m02_m12_m22));
    float3 p = ObjectPosition * objectScale * max(NormalTiling, 0.0);
    float3 w = SoulFish_Weights(n);

    float2 bx = SoulFish_Bend(NormalMap, p.zy, NormalStrength);   // side facing X: u along Z, v along Y
    float2 by = SoulFish_Bend(NormalMap, p.xz, NormalStrength);   // side facing Y: u along X, v along Z
    float2 bz = SoulFish_Bend(NormalMap, p.xy, NormalStrength);   // side facing Z: u along X, v along Y
    float3 bent = n + w.x * float3(0.0, bx.y, bx.x)
                    + w.y * float3(by.x, 0.0, by.y)
                    + w.z * float3(bz.x, bz.y, 0.0);
    float3 litN = normalize(TransformObjectToWorldNormal(normalize(bent)));

    float height = w.x * SoulFish_Height(CreaseMap, p.zy)
                 + w.y * SoulFish_Height(CreaseMap, p.xz)
                 + w.z * SoulFish_Height(CreaseMap, p.xy);

    // ── The colour: body, then the face on the head ──
    float4 decal;
    float  patch = SoulFish_Face(ObjectPosition, FaceHead, FaceOffset, FaceScale, FaceRadius,
                                 saturate(FaceEdgeSoftness), FaceDecal, decal);
    float3 base  = lerp(BodyColour.rgb, FaceColour.rgb, patch);
    base = lerp(base, decal.rgb, decal.a);
    float faceCover = saturate(max(patch, decal.a));

    // The face takes none of the normal map: the light (as far as Face Light lets it) falls on the
    // head's own smooth surface there.
    litN = normalize(lerp(litN, worldN, faceCover));

    // ── Lit as the stone is, with the boat's light added ──
    float3 c = base * SoulFish_Light(litN, worldPos);
    c = LevelSelectBoatLightOnto(c, litN, worldPos, 1.0);

    // ── The baked shadow, through the fish's own gradients ──
    float lit      = LevelSelectShadowLit(worldN, worldPos);   // 1 when nothing is baked
    bool  baked    = _LevelSelectShadowFrom.w >= 1.0;
    float darkness = baked ? saturate(_LevelSelectShadowParams.x) : 0.0;
    float mask     = (1.0 - lit) * saturate(darkness * max(ShadowStrength, 0.0));

    float3 shaded = c;
    if (GradientsOn > 0.5)
    {
        float t = LSShadow_Brightness(c);
        shaded = lerp(c, SoulFish_Gradient(Gradients, 1.0, t), lit);
        shaded = lerp(shaded, SoulFish_Gradient(Gradients, 0.0, t), mask);
    }
    else
    {
        shaded = c * (1.0 - mask);
    }

    // ── The face, as far out of the light as Face Light says ──
    // 0 = its own colours, untouched by the light and the shadow; 1 = lit like the body.
    shaded = lerp(shaded, base, faceCover * (1.0 - saturate(FaceLight)));

    // ── The crease glow ──
    // Full at black on the Crease Map, fading out from Crease Depth over Crease Softness. Added
    // after the light, so it glows rather than shades; the shadow dims it only as far as Crease
    // Shadow Strength lets it.
    float crease     = 1.0 - smoothstep(CreaseDepth, CreaseDepth + max(CreaseSoftness, 1e-4), height);
    float creaseDark = (1.0 - lit) * saturate(darkness * max(CreaseShadowStrength, 0.0));
    // The face sits on top: no glow under the Face Colour patch or the decal.
    float3 glow      = CreaseColour.rgb * max(CreaseStrength, 0.0) * crease * (1.0 - creaseDark) * (1.0 - faceCover);

    Colour = shaded + glow;
}

void SoulFishShading_half(
    half3 ObjectPosition,
    half3 ObjectNormal,
    half4 BodyColour,
    UnityTexture2D Gradients,
    half  GradientsOn,
    half  ShadowStrength,
    UnityTexture2D NormalMap,
    half  NormalTiling,
    half  NormalStrength,
    UnityTexture2D CreaseMap,
    half4 CreaseColour,
    half  CreaseStrength,
    half  CreaseDepth,
    half  CreaseSoftness,
    half  CreaseShadowStrength,
    half4 FaceHead,
    half4 FaceColour,
    UnityTexture2D FaceDecal,
    half  FaceRadius,
    half  FaceScale,
    half2 FaceOffset,
    half  FaceEdgeSoftness,
    half  FaceLight,
    out half3 Colour)
{
    float3 c;
    SoulFishShading_float((float3)ObjectPosition, (float3)ObjectNormal, (float4)BodyColour, Gradients,
                          (float)GradientsOn, (float)ShadowStrength, NormalMap, (float)NormalTiling,
                          (float)NormalStrength, CreaseMap, (float4)CreaseColour, (float)CreaseStrength,
                          (float)CreaseDepth, (float)CreaseSoftness, (float)CreaseShadowStrength,
                          (float4)FaceHead, (float4)FaceColour, FaceDecal,
                          (float)FaceRadius, (float)FaceScale, (float2)FaceOffset, (float)FaceEdgeSoftness,
                          (float)FaceLight, c);
    Colour = (half3)c;
}

#endif
