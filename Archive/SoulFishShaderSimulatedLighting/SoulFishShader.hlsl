#ifndef SOUL_FISH_SHADER_INCLUDED
#define SOUL_FISH_SHADER_INCLUDED

// SoulFishShader.hlsl — the look of SoulFishShader.shadergraph, in one Custom Function node
// (name SoulFishShading). Made for the Level Select boat's soul fish, for any fish after it.
//
// Lit the way the soul fish pipe (SoulFishTubeSpline) is: Simulated Lighting's made-up light —
// the surface's facing dotted with Light Angle, remapped from In Min Max to Out Min Max, then
// multiplied by Dither Factor and the dithered Shadow Intensity. The only change is that the
// facing is bent by a real normal map first.
//
// The normal map is one of the NomKabar structures' (RiverRunDecals/NormalMaps). It is laid on
// from three sides in the object's own space, so it rides with the fish and needs no UVs:
//   Normal Scale    = the size of one tile, in the object's units.
//   Normal Strength = how far it bends the facing. 0 = flat.
// Those maps import as plain sRGB textures (the NomKabar sheet reads the files themselves), so a
// sample is turned back into the file's own value before it is read as a direction. Green is up.
//
// Luminescence is the fish's own light: added on top of the lighting, so the shadowed side never
// goes darker than it. 0 = lit exactly as the pipe (below black clamped to black).

float SoulFish_FileValue(float linearValue)
{
    float c = saturate(linearValue);
    return c <= 0.0031308 ? c * 12.92 : 1.055 * pow(c, 1.0 / 2.4) - 0.055;
}

// One side's bend (tangent xy), scaled by Normal Strength.
float2 SoulFish_Bend(UnityTexture2D map, float2 uv, float strength)
{
    float4 s = SAMPLE_TEXTURE2D(map.tex, map.samplerstate, uv);
    float2 file = float2(SoulFish_FileValue(s.r), SoulFish_FileValue(s.g));
    return (file * 2.0 - 1.0) * strength;
}

// Shader Graph's Dither node: In less a 4x4 threshold picked by the pixel.
float SoulFish_Dither(float In, float4 ScreenPosition)
{
    float2 uv = ScreenPosition.xy * _ScreenParams.xy;
    float SOUL_FISH_DITHER[16] =
    {
         1.0 / 17.0,  9.0 / 17.0,  3.0 / 17.0, 11.0 / 17.0,
        13.0 / 17.0,  5.0 / 17.0, 15.0 / 17.0,  7.0 / 17.0,
         4.0 / 17.0, 12.0 / 17.0,  2.0 / 17.0, 10.0 / 17.0,
        16.0 / 17.0,  8.0 / 17.0, 14.0 / 17.0,  6.0 / 17.0
    };
    uint index = (uint(uv.x) % 4) * 4 + uint(uv.y) % 4;
    return In - SOUL_FISH_DITHER[index];
}

void SoulFishShading_float(
    float3 ObjectPosition,     // Position node, Object space
    float3 ObjectNormal,       // Normal Vector node, Object space
    float4 ScreenPosition,     // Screen Position node, Raw (as Simulated Lighting)
    UnityTexture2D NormalMap,
    float  NormalScale,
    float  NormalStrength,
    float4 BaseColour,
    float3 LightAngle,
    float2 InMinMax,
    float2 OutMinMax,
    float  ShadowIntensity,
    float  DitherMultiplier,
    float  DitherFactor,
    float  Luminescence,
    out float3 Colour)
{
    // ── Facing, bent by the normal map from three sides ──
    float3 n = normalize(ObjectNormal);
    float3 w = pow(abs(n), 4.0);
    w /= max(w.x + w.y + w.z, 1e-5);

    float3 p = ObjectPosition / max(NormalScale, 1e-5);
    float2 bx = SoulFish_Bend(NormalMap, p.zy, NormalStrength);   // side facing X: u along Z, v along Y
    float2 by = SoulFish_Bend(NormalMap, p.xz, NormalStrength);   // side facing Y: u along X, v along Z
    float2 bz = SoulFish_Bend(NormalMap, p.xy, NormalStrength);   // side facing Z: u along X, v along Y

    float3 bent = n + w.x * float3(0.0, bx.y, bx.x)
                    + w.y * float3(by.x, 0.0, by.y)
                    + w.z * float3(bz.x, bz.y, 0.0);
    float3 normalWS = normalize(TransformObjectToWorldNormal(normalize(bent)));

    // ── Simulated Lighting, as on the soul fish pipe ──
    float lit = dot(normalWS, LightAngle);   // Light Angle is not normalised, as in Simulated Lighting
    float remapped = OutMinMax.x + (lit - InMinMax.x) * (OutMinMax.y - OutMinMax.x) / (InMinMax.y - InMinMax.x);
    float light = remapped * DitherFactor * SoulFish_Dither(ShadowIntensity, ScreenPosition * DitherMultiplier);

    Colour = BaseColour.rgb * (max(light, 0.0) + Luminescence);
}

void SoulFishShading_half(
    half3 ObjectPosition,
    half3 ObjectNormal,
    half4 ScreenPosition,
    UnityTexture2D NormalMap,
    half  NormalScale,
    half  NormalStrength,
    half4 BaseColour,
    half3 LightAngle,
    half2 InMinMax,
    half2 OutMinMax,
    half  ShadowIntensity,
    half  DitherMultiplier,
    half  DitherFactor,
    half  Luminescence,
    out half3 Colour)
{
    float3 c;
    SoulFishShading_float((float3)ObjectPosition, (float3)ObjectNormal, (float4)ScreenPosition, NormalMap,
                          (float)NormalScale, (float)NormalStrength, (float4)BaseColour, (float3)LightAngle,
                          (float2)InMinMax, (float2)OutMinMax, (float)ShadowIntensity, (float)DitherMultiplier,
                          (float)DitherFactor, (float)Luminescence, c);
    Colour = (half3)c;
}

#endif
