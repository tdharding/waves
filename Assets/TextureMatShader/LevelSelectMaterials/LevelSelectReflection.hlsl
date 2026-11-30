// The level select's baked reflections — the world mirrored in the river water and the wave water.
//
// Bake Reflections (Level Select River Tuner, LevelSelectReflectionBaker) looks straight down on the whole
// level and keeps three maps: how high the first thing below each texel stands, its shade
// (r how squarely it faces the light, g whether the light reaches it), and its colour (its
// material's texture × colour × the mesh's vertex colour). Here each water pixel sends the camera's
// line of sight on, bounced off its own surface, and steps it through the height map until it goes
// under something; the colour there, darkened by its shade, is what it reflects.
// The camera can turn any way — only the world is baked.
//
// Drop the LevelSelectReflection subgraph after the water's Level Select Shadow: Colour in, the
// same colour out with the reflection laid over it. Normal is the water's world normal — the waves'
// tilt, which Wave Wobble scales; WorldPos is the water pixel.
//
// Every setting is a bare $Globals uniform pushed every frame — the maps and their square by
// LevelSelectLight.Push(), the look by RiverReflectionSettings.Push() off the river water preset —
// so the node needs no other wiring. Nothing here is declared by LevelSelectShadow.hlsl, so the two
// can share a graph — the reflection has its own Shadow Darkness, in _LevelSelectReflectionMarch.y.

#ifndef LEVELSELECT_REFLECTION_INCLUDED
#define LEVELSELECT_REFLECTION_INCLUDED

// Height of the first thing below each texel, in world metres; far below anything where nothing is.
TEXTURE2D(_LevelSelectReflectionHeight);
SAMPLER(sampler_LevelSelectReflectionHeight);

// r how squarely it faces the light (0..1), g whether the light reaches it; with smaller copies for Blur.
TEXTURE2D(_LevelSelectReflectionShade);
SAMPLER(sampler_LevelSelectReflectionShade);

// What colour it is, with smaller copies for Blur. sRGB, so it reads back linear. White for a
// bake from before the Colour map.
TEXTURE2D(_LevelSelectReflectionColour);
SAMPLER(sampler_LevelSelectReflectionColour);

// xy the world x, z of the maps' corner; z their width in metres (0 = nothing baked); w texels a side.
float4 _LevelSelectReflectionRect;

// x Strength, y Fade Distance (metres), z Blur (levels of the shade map's smaller copies), w Wave Wobble.
float4 _LevelSelectReflectionParams;

// x Steps, y Shadow Darkness.
float4 _LevelSelectReflectionMarch;

// x Light Facing (0 flat, 1 full facing shade), y Fade Curve (power on the fade, 1 even),
// z Angle Fade (0 none, 1 nothing looking straight down), w Shore Fade (metres; 0 a hard edge).
float4 _LevelSelectReflectionLook;

// The most steps any pixel takes, whatever Steps says — a fixed loop length for the compiler.
#define LSREFLECT_MAX_STEPS 64

// Halvings that close in on the edge once a step has gone under something, so edges are sharp
// however few the steps.
#define LSREFLECT_REFINE 5

// Below this a texel holds nothing (the bake writes -1e9).
#define LSREFLECT_NOTHING -1e8

// How far the world above a water pixel may stand over the pixel itself before it counts as a
// roof (a bridge, an arch) the pixel is under — less, and it is the bank right at the water's edge.
#define LSREFLECT_UNDER 0.05

// How steeply, at the least, the reflected line of sight rises off the water — side on to the
// camera it would otherwise skim the surface for ever.
#define LSREFLECT_MIN_RISE 0.02

float LSReflect_HeightAt(float2 xz)
{
    float2 uv = (xz - _LevelSelectReflectionRect.xy) / _LevelSelectReflectionRect.z;
    if (any(uv < 0.0) || any(uv > 1.0)) return LSREFLECT_NOTHING;
    return SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionHeight, sampler_LevelSelectReflectionHeight, uv, 0).r;
}

void LevelSelectReflection_float(float3 Colour, float3 Normal, float3 WorldPos, out float3 Out)
{
    Out = Colour;

    float width    = _LevelSelectReflectionRect.z;
    float strength = _LevelSelectReflectionParams.x;
    if (width <= 0.0 || strength <= 0.0) return;

    float reach = max(_LevelSelectReflectionParams.y, 1e-3);
    int   steps = clamp((int)_LevelSelectReflectionMarch.x, 1, LSREFLECT_MAX_STEPS);

    // The mirror: straight up, tilted by the waves as much as Wave Wobble says.
    float3 n      = dot(Normal, Normal) > 1e-8 ? normalize(Normal) : float3(0.0, 1.0, 0.0);
    float  wobble = _LevelSelectReflectionParams.w;
    float3 mirror = normalize(float3(n.x * wobble, 1.0, n.z * wobble));

    float3 toEye = _WorldSpaceCameraPos.xyz - WorldPos;
    toEye = dot(toEye, toEye) > 1e-8 ? normalize(toEye) : float3(0.0, 1.0, 0.0);
    float3 ray = reflect(-toEye, mirror);
    ray.y = max(ray.y, LSREFLECT_MIN_RISE);
    ray   = normalize(ray);

    // How far along the line of sight it met something, or -1 for nothing within reach.
    float met = -1.0;
    bool  underRoof = false;

    if (LSReflect_HeightAt(WorldPos.xz) > WorldPos.y + LSREFLECT_UNDER)
    {
        met = 0.0;   // under a roof: the bake only saw its top, so the water shows that
        underRoof = true;
    }
    else
    {
        float stepLength = reach / steps;
        float before     = 0.0;
        [loop] for (int i = 1; i <= LSREFLECT_MAX_STEPS; i++)
        {
            if (i > steps) break;
            float  along = stepLength * i;
            float3 p     = WorldPos + ray * along;
            if (LSReflect_HeightAt(p.xz) >= p.y)
            {
                // Gone under between the last step and this one: halve the gap to find the edge.
                float lo = before, hi = along;
                [unroll] for (int k = 0; k < LSREFLECT_REFINE; k++)
                {
                    float  mid = (lo + hi) * 0.5;
                    float3 q   = WorldPos + ray * mid;
                    if (LSReflect_HeightAt(q.xz) >= q.y) hi = mid; else lo = mid;
                }
                met = hi;
                break;
            }
            before = along;
        }
    }

    if (met < 0.0) return;

    float3 hitAt = WorldPos + ray * met;
    float2 uv    = saturate((hitAt.xz - _LevelSelectReflectionRect.xy) / width);
    float2 shade = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionShade, sampler_LevelSelectReflectionShade,
                                        uv, _LevelSelectReflectionParams.z).rg;

    // Facing the light by as much as Light Facing says, darkened where it is shadowed by the
    // reflection's own Shadow Darkness.
    float4 look      = _LevelSelectReflectionLook;
    float darkness   = _LevelSelectReflectionMarch.y;
    float facing     = lerp(1.0, shade.r, saturate(look.x));
    float brightness = saturate(facing * lerp(1.0 - darkness, 1.0, shade.g));
    float3 colour    = SAMPLE_TEXTURE2D_LOD(_LevelSelectReflectionColour, sampler_LevelSelectReflectionColour,
                                            uv, _LevelSelectReflectionParams.z).rgb;
    // The brightness is a tone as a painter would pick it (0.5 is mid grey), so it darkens the
    // colour as it would in gamma — the same greys the reflection had before, on white things.
#ifdef UNITY_COLORSPACE_GAMMA
    float3 reflected = colour * brightness;
#else
    float3 reflected = colour * SRGBToLinear(brightness);
#endif

    // Fading out towards the Fade Distance, along the Fade Curve.
    float fade = pow(saturate(1.0 - met / reach), max(look.y, 0.01));

    // Weaker looking down on the water than across it: toEye.y is 1 straight down, 0 side on.
    float angle = lerp(1.0, 1.0 - saturate(toEye.y), saturate(look.z));

    // Coming in from where a bank meets the water over the Shore Fade. Not under a roof, which is
    // met at once and would otherwise fade out whole.
    float shore = (look.w > 0.0 && !underRoof) ? saturate(met / look.w) : 1.0;

    Out = lerp(Colour, reflected, saturate(strength * fade * angle * shore));
}

void LevelSelectReflection_half(half3 Colour, half3 Normal, float3 WorldPos, out half3 Out)
{
    float3 o;
    LevelSelectReflection_float(Colour, Normal, WorldPos, o);
    Out = o;
}

#endif
