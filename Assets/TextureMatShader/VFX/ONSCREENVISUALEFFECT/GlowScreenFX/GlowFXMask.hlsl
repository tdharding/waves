#ifndef GLOW_FX_MASK_INCLUDED
#define GLOW_FX_MASK_INCLUDED

// Must equal BrightnessGlowController.MAX_POINTS. Unused slots cost nothing per pixel — the loop
// runs to _GlowPointCount, not to this — so this is only a register/uniform budget.
#define GLOW_FX_MAX 16

// Set each frame by BrightnessGlowController via Shader.SetGlobalVectorArray / SetGlobalFloat
// xy = screen UV (0-1), z = radius (UV space), w = softness
float4 _GlowPoints[GLOW_FX_MAX];
float  _GlowPointCount;

// Per-point extras, same indexing as _GlowPoints. x = that point's own opacity (0-1), yzw reserved.
// Pushed in the same call as _GlowPoints, so the two arrays can never disagree on a frame.
float4 _GlowPointParams[GLOW_FX_MAX];

float  _GlowOpacity;

// Angel glow. The silhouette of everything on the Glow rendering layer, drawn white by
// GlowFXRendererFeature; the three knobs come from BrightnessGlowController.
TEXTURE2D(_AngelGlowMask);
SAMPLER(sampler_AngelGlowMask);
float _AngelGlowSize;       // how far the glow reaches, as a fraction of screen height
float _AngelGlowStrength;   // how bright and full it is before it fades
float _AngelGlowOpacity;    // master fade; 0 = off, and the feature skips the silhouette too

// Boat glow: the same treatment on the Boat Glow rendering layer, with its own three knobs.
TEXTURE2D(_BoatGlowMask);
SAMPLER(sampler_BoatGlowMask);
float _BoatGlowSize;
float _BoatGlowStrength;
float _BoatGlowOpacity;

// Soul fish glow: the same again on the Soul Fish Glow rendering layer, with its own three knobs.
TEXTURE2D(_SoulFishGlowMask);
SAMPLER(sampler_SoulFishGlowMask);
float _SoulFishGlowSize;
float _SoulFishGlowStrength;
float _SoulFishGlowOpacity;

// How each outer glow meets the picture. 0 = Lift: maxed into the point mask above and lifted by
// _BrightnessIntensity, as it always was. 1 Add, 2 Screen, 3 Overlay, 4 Soft Light: left out of the
// mask and blended as a white layer onto the finished colour by GlowFXBlend instead.
float _AngelGlowBlend;
float _BoatGlowBlend;
float _SoulFishGlowBlend;

// Scales the picture's saturation under each outer glow, by how much glow covers it. 1 = unchanged,
// 0 = grey, above 1 = richer. Applied by GlowFXBlend in every blend mode, Lift included.
float _AngelGlowSaturation;
float _BoatGlowSaturation;
float _SoulFishGlowSaturation;

#define ANGEL_GLOW_TAPS 32

// Blurs the silhouette and keeps only what spills OUTSIDE it, so the light spreads off the edges
// without washing over the angel. The taps are a spiral turned per pixel, which trades the
// stepping a fixed pattern would leave for a fine grain.
float GlowFX_OuterGlow(TEXTURE2D_PARAM(mask, maskSampler), float2 uv, float2 screenSize,
                       float size, float strength, float opacity)
{
    float2 radius = float2(size * screenSize.y / screenSize.x, size);
    float2 px     = uv * screenSize;
    float  turn   = 6.2831853 * frac(52.9829189 * frac(dot(px, float2(0.06711056, 0.00583715))));

    float sum = 0.0, weights = 0.0;
    [loop] for (int i = 0; i < ANGEL_GLOW_TAPS; i++)
    {
        float  r = sqrt((i + 0.5) / ANGEL_GLOW_TAPS);
        float  a = i * 2.39996323 + turn;
        float  w = 1.0 - r;   // nearer taps count for more, so the glow fades out softly
        float2 o = float2(cos(a), sin(a)) * r * radius;
        sum     += SAMPLE_TEXTURE2D_LOD(mask, maskSampler, uv + o, 0).r * w;
        weights += w;
    }

    float inside = SAMPLE_TEXTURE2D_LOD(mask, maskSampler, uv, 0).r;
    return saturate(sum / weights * strength) * (1.0 - inside) * opacity;
}

// Round point: plain radial falloff, in aspect-corrected UV so it stays circular on screen.
float GlowFX_Disc(float2 p, float2 centre, float radius, float softness)
{
    float dist = length(p - centre);
    return 1.0 - smoothstep(radius - softness, radius, dist);
}

void GlowFXMask_float(float2 UV, float2 ScreenSize, out float Mask)
{
    Mask = 0.0;
    float aspect = ScreenSize.x / ScreenSize.y;
    float2 p = float2(UV.x * aspect, UV.y);
    int count = (int)_GlowPointCount;

    for (int i = 0; i < count; i++)
    {
        float4 pt = _GlowPoints[i];
        float2 c  = float2(pt.x * aspect, pt.y);

        float m = GlowFX_Disc(p, c, pt.z, pt.w);

        m *= _GlowPointParams[i].x;   // this point's own opacity

        // max, not add: overlapping points stay at the brightness of the strongest one rather than
        // stacking into a blown-out blob where two lamps are close together on screen.
        Mask = max(Mask, m);
    }

    Mask *= _GlowOpacity;

    // In Lift mode it rides the same brightness lift as the points; max for the same reason as above.
    // Any other mode is blended later by GlowFXBlend.
    if (_AngelGlowOpacity > 0.0 && (int)_AngelGlowBlend == 0)
        Mask = max(Mask, GlowFX_OuterGlow(TEXTURE2D_ARGS(_AngelGlowMask, sampler_AngelGlowMask), UV, ScreenSize,
                                          _AngelGlowSize, _AngelGlowStrength, _AngelGlowOpacity));

    if (_BoatGlowOpacity > 0.0 && (int)_BoatGlowBlend == 0)
        Mask = max(Mask, GlowFX_OuterGlow(TEXTURE2D_ARGS(_BoatGlowMask, sampler_BoatGlowMask), UV, ScreenSize,
                                          _BoatGlowSize, _BoatGlowStrength, _BoatGlowOpacity));

    if (_SoulFishGlowOpacity > 0.0 && (int)_SoulFishGlowBlend == 0)
        Mask = max(Mask, GlowFX_OuterGlow(TEXTURE2D_ARGS(_SoulFishGlowMask, sampler_SoulFishGlowMask), UV, ScreenSize,
                                          _SoulFishGlowSize, _SoulFishGlowStrength, _SoulFishGlowOpacity));
}

void GlowFXMask_half(half2 UV, half2 ScreenSize, out half Mask)
{
    float fMask;
    GlowFXMask_float((float2)UV, (float2)ScreenSize, fMask);
    Mask = (half)fMask;
}

// A white layer at coverage g, blended onto c. The blend is worked on c clamped to 0-1 and never
// allowed below c, so HDR highlights the glow passes over are never pulled down.
float3 GlowFX_BlendWhite(float3 c, float g, int mode)
{
    float3 s = saturate(c);
    if (mode == 1) return c + g;                     // Add
    if (mode == 2) return c + g * (1.0 - s);         // Screen
    float3 target = mode == 3
                  ? lerp(2.0 * s, 1.0, step(0.5, s)) // Overlay: darks doubled, lights to white
                  : s * (2.0 - s);                   // Soft Light: a gentle lift, strongest in the mids
    return lerp(c, max(c, target), g);
}

// Saturation first, so the white layer goes on over the re-saturated picture. Lift's brightening
// was already done in GlowFXMask, so for Lift only the saturation is left to do here.
float3 GlowFX_ApplyOuterGlow(float3 c, float g, int mode, float saturation)
{
    float lum = dot(c, float3(0.2126, 0.7152, 0.0722));
    c = lerp(c, max(lum + (c - lum) * saturation, 0.0), g);
    return mode != 0 ? GlowFX_BlendWhite(c, g, mode) : c;
}

// Runs after the brightness Lerp, on the finished colour. An outer glow in Lift mode at Saturation 1
// was handled whole in GlowFXMask and passes straight through. In Lift mode with Saturation moved off
// 1 the glow's blur runs a second time here, once for the mask and once for the saturation.
void GlowFXBlend_float(float3 Colour, float2 UV, float2 ScreenSize, out float3 Out)
{
    Out = Colour;

    int angelMode = (int)_AngelGlowBlend;
    if (_AngelGlowOpacity > 0.0 && (angelMode != 0 || _AngelGlowSaturation != 1.0))
        Out = GlowFX_ApplyOuterGlow(Out, GlowFX_OuterGlow(TEXTURE2D_ARGS(_AngelGlowMask, sampler_AngelGlowMask), UV,
                                        ScreenSize, _AngelGlowSize, _AngelGlowStrength, _AngelGlowOpacity),
                                    angelMode, _AngelGlowSaturation);

    int boatMode = (int)_BoatGlowBlend;
    if (_BoatGlowOpacity > 0.0 && (boatMode != 0 || _BoatGlowSaturation != 1.0))
        Out = GlowFX_ApplyOuterGlow(Out, GlowFX_OuterGlow(TEXTURE2D_ARGS(_BoatGlowMask, sampler_BoatGlowMask), UV,
                                        ScreenSize, _BoatGlowSize, _BoatGlowStrength, _BoatGlowOpacity),
                                    boatMode, _BoatGlowSaturation);

    int soulFishMode = (int)_SoulFishGlowBlend;
    if (_SoulFishGlowOpacity > 0.0 && (soulFishMode != 0 || _SoulFishGlowSaturation != 1.0))
        Out = GlowFX_ApplyOuterGlow(Out, GlowFX_OuterGlow(TEXTURE2D_ARGS(_SoulFishGlowMask, sampler_SoulFishGlowMask), UV,
                                        ScreenSize, _SoulFishGlowSize, _SoulFishGlowStrength, _SoulFishGlowOpacity),
                                    soulFishMode, _SoulFishGlowSaturation);
}

void GlowFXBlend_half(half3 Colour, half2 UV, half2 ScreenSize, out half3 Out)
{
    float3 fOut;
    GlowFXBlend_float((float3)Colour, (float2)UV, (float2)ScreenSize, fOut);
    Out = (half3)fOut;
}

#endif
