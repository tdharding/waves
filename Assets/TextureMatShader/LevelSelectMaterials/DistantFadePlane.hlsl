// The level select's Distant Fade Planes (once the White Fade): two fades out from the boat, each
// washing colour towards its own Gradient Map with distance — true at the boat, full by its
// Radius, at its Opacity. Plane 1 is the near one, Plane 2 the far one: where Plane 2 reaches it
// overrides Plane 1, laid on top of it.
//
// Each plane's Fade Sharpness sets where its fade starts: at 0 it eases in all the way from the
// boat out to Radius; at 1 it is a hard edge at Radius.
//
// A plane's Gradient Map is what it fades to: the object's own brightness looked up on the
// plane's gradient, as a paint program's gradient map would — dark at the left, light at the
// right — its colour what the fade goes to and its alpha how strongly it goes there. Both planes
// read the brightness of the object's TRUE colour, so Plane 2 recolours what is there rather than
// Plane 1's recolouring of it.
//
// Each plane ADDS its own grain of gradient noise to the object's brightness BEFORE the map is
// read — its own size, amount and sideways scroll — so the grain comes out in the map's colours,
// pushing towards its light end. The grain lies on a sphere round the boat, the size of the
// plane's Radius: each pixel takes the grain where the line of sight from the camera meets that
// sphere, so turning shows other sides of it and moving slides it past — a big sphere slowly, a
// small one quickly. Each plane's grain can also be bent by its own Wavy Distortion: sine waves
// running up the sphere that push the grain round it, from side to side.
//
// Over each plane, as far as that plane reaches, its own Vertical Overlay: a gradient read from
// the bottom of the screen to the top (white to clear by default), at its own Opacity. Its Horizon
// Lock reads that height from a steady camera instead, so it does not rock with the waves.
//
// Then, AFTER both planes and their saturation, the height fade: its own Rising Picture ADDED
// below Gradient Bottom, easing to nothing by world Y = 1 — separate from the planes, as the old
// White Fade's gradient was. The Rising Picture is a ramp read from the bottom of the screen to the
// top (colour in rgb, how strongly in a), with a grain of 2D gradient noise pinned to the screen,
// scrolling sideways, that only ever adds white.
//
// The fades are straight blends to the map, so HDR colour above 1 is pulled down to it too.
//
// Every setting is a bare $Global, pushed every frame by DistantFadeSettings from the
// LevelSelectLight's distantFade (LevelSelectLight.Push), and tuned in the Distant Fade Planes section of the Level Select
// Lighting window.

#ifndef DISTANT_FADE_PLANE_INCLUDED
#define DISTANT_FADE_PLANE_INCLUDED

// Where the boat is. Its own name rather than _BoatWorldCenter: RiverRunShader declares that one
// as a graph property, and a second declaration here would not compile there. Pushed alongside
// it by LevelSelectBoatToShaders.
float4 _DistantFadeCentre;

// ── Plane 1 (near) ──
float  _DistantFadeRadius1;          // metres from the boat to where the fade is full
float  _DistantFadeOpacity1;         // how far it pulls towards its map, 0 to 1
float  _DistantFadeSharpness1;       // 0 = eases in from the boat, 1 = a hard edge at Radius
float  _DistantFadeSaturationShift1; // Saturation - 1, so an unset global (0) changes nothing
float4 _DistantFadeGrain1;           // x size (shares of Radius), y brightness added before the map, z scroll speed
float4 _DistantFadeWaves1;           // x wave size (shares of Radius), y strength, z speed up

// ── Plane 2 (far) ──
float  _DistantFadeRadius2;
float  _DistantFadeOpacity2;
float  _DistantFadeSharpness2;
float  _DistantFadeSaturationShift2;
float4 _DistantFadeGrain2;
float4 _DistantFadeWaves2;

// World Y the rising gradient is full at, easing out by DISTANT_FADE_GRADIENT_TOP.
float  _DistantFadeGradientBottom;
#define DISTANT_FADE_GRADIENT_TOP 1.0

// The height fade's Rising Picture ramp, bottom of the screen at u = 0 and top at u = 1. Colour in
// rgb, how strongly it is added in a.
TEXTURE2D(_DistantFadeRisingRamp);
SAMPLER(sampler_DistantFadeRisingRamp);

// The height fade's grain: x its size as a share of the screen's height, y how much white it adds
// at most, z how fast it scrolls sideways in screen heights a second — minus goes left.
float4 _DistantFadeRisingGrain;

// The two planes' Gradient Maps, one row each: Plane 1 the bottom row, Plane 2 the top. Dark at
// u = 0, light at u = 1. Colour in rgb, how strongly the fade goes to it in a.
TEXTURE2D(_DistantFadeGradientMaps);
SAMPLER(sampler_DistantFadeGradientMaps);
#define DISTANT_FADE_ROW_1 0.25
#define DISTANT_FADE_ROW_2 0.75

// The two planes' Vertical Overlays, one row each like the maps: bottom of the screen at u = 0,
// top at u = 1. Colour in rgb, how strongly in a. Laid over each plane as far as it reaches, at
// the overlay's own Opacity — not scaled by the plane's Opacity.
TEXTURE2D(_DistantFadeOverlays);
SAMPLER(sampler_DistantFadeOverlays);
float  _DistantFadeOverlayOpacity1;
float  _DistantFadeOverlayOpacity2;

// Each overlay's Horizon Lock: 0 reads it by height on the real screen, 1 by height on the steady
// camera's screen (DistantFadeSteadyView), the waves' bob and tilt taken out, blended between.
float  _DistantFadeHorizonLock1;
float  _DistantFadeHorizonLock2;
float4x4 _DistantFadeSteadyViewProj; // the steady camera's (non-GPU) view-projection

// One corner's direction for the gradient noise, from an integer hash — no sin, so it holds still
// at any grain size.
float3 DistantFadeNoiseDir(float3 cell)
{
    uint3 q = (uint3)(int3)cell;
    uint  h = (q.x * 0x8da6b343u) ^ (q.y * 0xd8163841u) ^ (q.z * 0xcb1ab31fu);
    h = (h ^ (h >> 16)) * 0x7feb352du;
    h = (h ^ (h >> 15)) * 0x846ca68bu;
    h ^= h >> 16;
    float3 v = float3(h & 0x3ffu, (h >> 10) & 0x3ffu, (h >> 20) & 0x3ffu) * (2.0 / 1023.0) - 1.0;
    return v * rsqrt(max(dot(v, v), 1e-4));
}

// 3D gradient noise, about -0.7 to 0.7. 3D so the grain wraps its sphere with no seam.
float DistantFadeNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = p - i;
    float3 u = f * f * (3.0 - 2.0 * f);

    float n000 = dot(DistantFadeNoiseDir(i),                         f);
    float n100 = dot(DistantFadeNoiseDir(i + float3(1.0, 0.0, 0.0)), f - float3(1.0, 0.0, 0.0));
    float n010 = dot(DistantFadeNoiseDir(i + float3(0.0, 1.0, 0.0)), f - float3(0.0, 1.0, 0.0));
    float n110 = dot(DistantFadeNoiseDir(i + float3(1.0, 1.0, 0.0)), f - float3(1.0, 1.0, 0.0));
    float n001 = dot(DistantFadeNoiseDir(i + float3(0.0, 0.0, 1.0)), f - float3(0.0, 0.0, 1.0));
    float n101 = dot(DistantFadeNoiseDir(i + float3(1.0, 0.0, 1.0)), f - float3(1.0, 0.0, 1.0));
    float n011 = dot(DistantFadeNoiseDir(i + float3(0.0, 1.0, 1.0)), f - float3(0.0, 1.0, 1.0));
    float n111 = dot(DistantFadeNoiseDir(i + float3(1.0, 1.0, 1.0)), f - float3(1.0, 1.0, 1.0));

    float nz0 = lerp(lerp(n000, n100, u.x), lerp(n010, n110, u.x), u.y);
    float nz1 = lerp(lerp(n001, n101, u.x), lerp(n011, n111, u.x), u.y);
    return lerp(nz0, nz1, u.z);
}

// Where the line of sight from the camera through this world position meets a sphere of this
// radius round the boat — relative to the boat, in shares of the radius, so about 1 out from it.
// The camera is normally inside the sphere, so the line always meets it on the far side; from
// outside, a line that misses takes its nearest point to the sphere instead.
float3 DistantFadeSpherePoint(float3 worldPos, float radius)
{
    radius = max(radius, 1e-3);
    float3 d = normalize(worldPos - _WorldSpaceCameraPos);
    float3 o = (_WorldSpaceCameraPos - _DistantFadeCentre.xyz) / radius;
    float  b = dot(o, d);
    float  t = -b + sqrt(max(b * b - dot(o, o) + 1.0, 0.0));
    return o + t * d;
}

// A colour's brightness as the eye reads it, 0..1 — where it falls along a Gradient Map. Taken in
// sRGB, as a paint program's gradient map would, so the middle of the gradient is mid grey on
// screen rather than a much darker linear half.
float DistantFadeBrightness(float3 colour)
{
    float l = saturate(dot(max(colour, 0.0), float3(0.2126, 0.7152, 0.0722)));
#if !defined(UNITY_COLORSPACE_GAMMA)
    l = l <= 0.0031308 ? l * 12.92 : 1.055 * pow(l, 1.0 / 2.4) - 0.055;
#endif
    return saturate(l);
}

// One plane's grain: the brightness it adds here before the map is read, 0 up to its amount.
// Sizes and speeds are in shares of the sphere's radius, so the grain looks the same size from
// the boat however big the sphere is.
float DistantFadeGrain(float3 worldPos, float radius, float4 grain, float4 waves)
{
    float3 p = DistantFadeSpherePoint(worldPos, radius);

    // Wavy distortion: sine waves running up the sphere, one every Wave Size, pushing the grain
    // round it from side to side by up to Wave Strength. Strength 0 leaves it straight. The
    // scroll turns the grain round the sphere too, about the boat's up.
    float wave = sin((p.y - _Time.y * waves.z) / max(waves.x, 1e-4) * 6.2831853);
    float a    = wave * waves.y - _Time.y * grain.z;
    float sa, ca;
    sincos(a, sa, ca);
    p = float3(p.x * ca + p.z * sa, p.y, p.z * ca - p.x * sa);

    // The noise taken 0 to 1, so it only ever adds.
    return saturate(DistantFadeNoise(p / max(grain.x, 1e-4)) * (0.5 / 0.7) + 0.5) * grain.y;
}

// What a plane fades to at this pixel: the colour's brightness, with the plane's grain added to
// it FIRST, looked up on the plane's Gradient Map row — so the grain comes out in the map's own
// colours, pushing towards its light end; a how strongly.
float4 DistantFadeMapped(float3 colour, float row, float3 worldPos, float radius, float4 grain, float4 waves)
{
    float t = saturate(DistantFadeBrightness(colour) + DistantFadeGrain(worldPos, radius, grain, waves));
    return SAMPLE_TEXTURE2D_LOD(_DistantFadeGradientMaps, sampler_DistantFadeGradientMaps,
                                float2(t, row), 0);
}

// 0 at the boat (or inside the sharp edge), 1 at Radius and beyond. Kept a hair under Radius at
// full sharpness, where smoothstep's two edges would otherwise meet.
float DistantFadeReach(float d, float radius, float sharpness)
{
    radius = max(radius, 1e-4);
    float start = min(radius * saturate(sharpness), radius - 1e-4);
    return smoothstep(start, radius, d);
}

// ── The height fade's Rising Picture (the old White Fade's Screen Picture, as it was) ──

// One corner's direction for the 2D screen grain, from an integer hash.
float2 DistantFadeRisingNoiseDir(float2 cell)
{
    uint2 q = (uint2)(int2)cell;
    uint  h = (q.x * 0x8da6b343u) ^ (q.y * 0xd8163841u);
    h = (h ^ (h >> 16)) * 0x7feb352du;
    h = (h ^ (h >> 15)) * 0x846ca68bu;
    h ^= h >> 16;
    float a = (float)(h & 0xffffu) * (6.2831853 / 65536.0);
    return float2(cos(a), sin(a));
}

// 2D gradient noise, about -0.7 to 0.7.
float DistantFadeRisingNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = p - i;
    float2 u = f * f * (3.0 - 2.0 * f);

    float n00 = dot(DistantFadeRisingNoiseDir(i),                    f);
    float n10 = dot(DistantFadeRisingNoiseDir(i + float2(1.0, 0.0)), f - float2(1.0, 0.0));
    float n01 = dot(DistantFadeRisingNoiseDir(i + float2(0.0, 1.0)), f - float2(0.0, 1.0));
    float n11 = dot(DistantFadeRisingNoiseDir(i + float2(1.0, 1.0)), f - float2(1.0, 1.0));

    return lerp(lerp(n00, n10, u.x), lerp(n01, n11, u.x), u.y);
}

// What the height fade adds at this pixel: rgb the ramp with the grain's white added, a how strongly.
float4 DistantFadeRisingPicture(float3 worldPos)
{
    float4 screen = ComputeScreenPos(TransformWorldToHClip(worldPos));
    float2 uv     = screen.xy / max(screen.w, 1e-5);

    float4 picture = SAMPLE_TEXTURE2D_LOD(_DistantFadeRisingRamp, sampler_DistantFadeRisingRamp,
                                          float2(saturate(uv.y), 0.5), 0);

    // In screen heights, so the grain stays round whatever shape the screen is.
    float  aspect = _ScreenParams.x / max(_ScreenParams.y, 1.0);
    float2 p      = float2(uv.x * aspect - _Time.y * _DistantFadeRisingGrain.z, uv.y)
                  / max(_DistantFadeRisingGrain.x, 1e-4);

    // The noise taken 0 to 1, so it only ever adds.
    float grain = saturate(DistantFadeRisingNoise(p) * (0.5 / 0.7) + 0.5);
    picture.rgb += grain * _DistantFadeRisingGrain.y;
    return picture;
}

// A plane's Vertical Overlay at this pixel: its row read by the pixel's height on screen, bottom
// to top: on the real screen at Horizon Lock 0, on the steady camera's at 1. rgb the colour, a how
// strongly.
float4 DistantFadeOverlay(float3 worldPos, float row, float horizonLock)
{
    float4 screen = ComputeScreenPos(TransformWorldToHClip(worldPos));
    float  vReal  = screen.y / max(screen.w, 1e-5);

    // Plain (non-GPU) projection, so y is up whatever the platform: bottom 0, top 1.
    float4 steady  = mul(_DistantFadeSteadyViewProj, float4(worldPos, 1.0));
    float  vSteady = steady.y / max(steady.w, 1e-5) * 0.5 + 0.5;

    float  v = saturate(lerp(vReal, vSteady, saturate(horizonLock)));
    return SAMPLE_TEXTURE2D_LOD(_DistantFadeOverlays, sampler_DistantFadeOverlays, float2(v, row), 0);
}

// Colour blended to the mapped colour by `fade`, as far as the map's alpha lets it.
float3 DistantFadeBlend(float3 c, float4 mapped, float fade)
{
    return lerp(c, lerp(c, mapped.rgb, mapped.a), fade);
}

// Colour pushed towards (or away from) its own grey: shift -1 = grey, 0 = as it is, above 0 =
// richer.
float3 DistantFadeSaturate(float3 c, float shift)
{
    float grey = dot(c, float3(0.2126, 0.7152, 0.0722));
    return max(grey + (c - grey) * (1.0 + shift), 0.0);
}

void DistantFadePlane_float(float3 In, float3 WorldPos, out float3 Out)
{
    float d = length(WorldPos - _DistantFadeCentre.xyz);

    // Both maps read the object's true colour; each grain on its own plane's sphere.
    float4 mapped1 = DistantFadeMapped(In, DISTANT_FADE_ROW_1, WorldPos, _DistantFadeRadius1,
                                       _DistantFadeGrain1, _DistantFadeWaves1);
    float4 mapped2 = DistantFadeMapped(In, DISTANT_FADE_ROW_2, WorldPos, _DistantFadeRadius2,
                                       _DistantFadeGrain2, _DistantFadeWaves2);

    float reach1 = DistantFadeReach(d, _DistantFadeRadius1, _DistantFadeSharpness1);
    float reach2 = DistantFadeReach(d, _DistantFadeRadius2, _DistantFadeSharpness2);

    // Plane 1 with its Vertical Overlay on top, then Plane 2 and its overlay over that —
    // overriding it as far as Plane 2 reaches. Each overlay at its own Opacity, not the plane's.
    float3 c = DistantFadeBlend(In, mapped1, reach1 * _DistantFadeOpacity1);
    c        = DistantFadeBlend(c,  DistantFadeOverlay(WorldPos, DISTANT_FADE_ROW_1, _DistantFadeHorizonLock1),
                                reach1 * _DistantFadeOverlayOpacity1);
    c        = DistantFadeBlend(c,  mapped2, reach2 * _DistantFadeOpacity2);
    c        = DistantFadeBlend(c,  DistantFadeOverlay(WorldPos, DISTANT_FADE_ROW_2, _DistantFadeHorizonLock2),
                                reach2 * _DistantFadeOverlayOpacity2);

    // Each plane's saturation over its own distance — not scaled by Opacity.
    c = DistantFadeSaturate(c, _DistantFadeSaturationShift1 * reach1);
    c = DistantFadeSaturate(c, _DistantFadeSaturationShift2 * reach2);

    // The height fade, afterwards and apart from the planes: the Rising Picture added below
    // Gradient Bottom, easing to nothing by world Y = 1.
    float4 picture = DistantFadeRisingPicture(WorldPos);
    float  rise    = 1.0 - smoothstep(_DistantFadeGradientBottom, DISTANT_FADE_GRADIENT_TOP, WorldPos.y);
    Out = c + rise * picture.rgb * picture.a;
}

#endif
