using System;
using UnityEngine;

/// <summary>
/// How the baked reflections look on the river water and the wave water — everything about them
/// that can change after the bake. Carried on the river water preset, authored in the Level Select
/// River Tuner's Reflections section, and pushed by <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
///
/// The baked maps themselves, and the Bake Resolution they are baked at, stay on the scene's
/// <see cref="LevelSelectLight"/>: they are made from that scene's world and saved with it.
/// Drawn by LevelSelectReflection.hlsl.
///
/// The defaults are what the reflections looked like when these lived on the light, so the five
/// that came with the move (Shadow Darkness aside) start out doing nothing.
/// </summary>
[Serializable]
public class RiverReflectionSettings
{
    [Tooltip("How much the reflection shows over the water. 0 leaves it out; 1 is the reflection " +
             "alone where it is nearest.")]
    [Range(0f, 1f)] public float strength = 0.5f;

    [Tooltip("How far from the water, in metres along the reflected line of sight, a thing can " +
             "stand and still be reflected — fading out towards it.")]
    [Range(0.1f, 50f)] public float fadeDistance = 6f;

    [Tooltip("How the reflection fades towards the Fade Distance. 1 fades evenly; below 1 it holds " +
             "on and drops away near the end; above 1 it fades quickly close to the water.")]
    [Range(0.25f, 4f)] public float fadeCurve = 1f;

    [Tooltip("How soft the reflection is. 0 is sharp; each 1 halves the detail.")]
    [Range(0f, 6f)] public float blur = 1f;

    [Tooltip("How much the waves and ripples bend the reflection. 0 is a flat mirror; 1 follows " +
             "the water's own surface; past 1 exaggerates it.")]
    [Range(0f, 4f)] public float waveWobble = 1f;

    [Tooltip("How many steps each water pixel takes along its reflected line of sight to find what " +
             "it meets. More is finer edges and costs more.")]
    [Range(4, 64)] public int steps = 24;

    [Tooltip("How much the reflected things are shaded by which way they face the light. 1 is " +
             "full shading — faces turned away go dark; 0 reflects every face as if it faced the " +
             "light square on, so only the shadows are left.")]
    [Range(0f, 1f)] public float lightFacing = 1f;

    [Tooltip("How dark the light's baked shadows are in the reflection. 0 leaves them out; 1 is " +
             "the darkest. The reflection's own — the light's Shadow Darkness is left alone.")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;

    [Tooltip("How much weaker the reflection is where the camera looks down on the water rather " +
             "than across it, as real water does. 0 is the same from any angle; 1 leaves no " +
             "reflection at all looking straight down.")]
    [Range(0f, 1f)] public float angleFade = 0f;

    [Tooltip("How many metres along the reflected line of sight the reflection takes to come in " +
             "from where a bank meets the water — softening the hard line at the water's edge. " +
             "0 leaves the line hard.")]
    [Range(0f, 5f)] public float shoreFade = 0f;

    [Tooltip("The reflection's tones: its brightness — how squarely what is reflected faces the " +
             "light, darkened in its shadow by the Shadow Darkness — looked up from dark at the " +
             "left to light at the right. Black to white leaves it grey.")]
    public Gradient gradient = LevelSelectShadowGradients.BlackToWhite();

    // Whether the Gradient Map has been set at all. Unity's own default gradient is white, which
    // would wash the reflection out, so an unset one is read as black to white.
    [HideInInspector] public bool gradientSet;

    // Set once these numbers have been taken off the scene's light, where they lived before the
    // move — so a preset takes them only once, and a copy of one never takes them again.
    [HideInInspector] public bool takenFromLight;

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — wins over the world's preset, as
    /// <see cref="RiverDepthSettings.Live"/> does.
    /// </summary>
    public static RiverReflectionSettings Live;

    /// <summary>What a world with no preset gets — the defaults.</summary>
    private static readonly RiverReflectionSettings Default = new RiverReflectionSettings();

    private static readonly int GradientId = Shader.PropertyToID("_LevelSelectReflectionGradient");
    private static readonly int ParamsId   = Shader.PropertyToID("_LevelSelectReflectionParams");
    private static readonly int MarchId    = Shader.PropertyToID("_LevelSelectReflectionMarch");
    private static readonly int LookId     = Shader.PropertyToID("_LevelSelectReflectionLook");

    // The Gradient Map drawn out, redrawn only when the gradient changes.
    private static Texture2D _gradientTex;
    private static int       _gradientHash;

    /// <summary>The numbers in force: the tuner's while it drives, this world's otherwise.</summary>
    public static RiverReflectionSettings Resolve(RiverReflectionSettings settings) => Live ?? settings ?? Default;

    /// <summary>
    /// Publishes the look to the shaders. Every frame, not once — bare globals are emptied by the
    /// next shader reimport and nothing brings them back but the next push. The maps and the square
    /// they cover are pushed by <see cref="LevelSelectLight.Push"/>.
    /// </summary>
    public static void Push(RiverReflectionSettings settings) => Resolve(settings).Apply();

    private void Apply()
    {
        EnsureGradient();
        Shader.SetGlobalTexture(GradientId, GradientTexture(gradient));
        Shader.SetGlobalVector(ParamsId, new Vector4(strength, fadeDistance, blur, waveWobble));
        Shader.SetGlobalVector(MarchId,  new Vector4(steps, shadowDarkness, 0f, 0f));
        Shader.SetGlobalVector(LookId,   new Vector4(lightFacing, fadeCurve, angleFade, shoreFade));
    }

    /// <summary>An unset Gradient Map is black to white.</summary>
    public void EnsureGradient()
    {
        if (gradientSet && gradient != null) return;
        gradient    = LevelSelectShadowGradients.BlackToWhite();
        gradientSet = true;
    }

    /// <summary>
    /// Takes the numbers the reflections had while they lived on the light, once. The new ones
    /// keep their do-nothing defaults; Shadow Darkness takes the light's, which it borrowed then.
    /// </summary>
    public void TakeFromLight(LevelSelectLight light)
    {
        if (light == null) return;

        strength       = light.reflectionStrength;
        fadeDistance   = light.reflectionFadeDistance;
        blur           = light.reflectionBlur;
        waveWobble     = light.reflectionWaveWobble;
        steps          = light.reflectionSteps;
        shadowDarkness = light.shadowDarkness;
        gradient       = LevelSelectShadowGradients.CopyLight(light.reflectionGradientSet ? light.reflectionGradient : null);
        gradientSet    = true;
        takenFromLight = true;
    }

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(RiverReflectionSettings other)
    {
        if (other == null) return;

        strength       = other.strength;
        fadeDistance   = other.fadeDistance;
        fadeCurve      = other.fadeCurve;
        blur           = other.blur;
        waveWobble     = other.waveWobble;
        steps          = other.steps;
        lightFacing    = other.lightFacing;
        shadowDarkness = other.shadowDarkness;
        angleFade      = other.angleFade;
        shoreFade      = other.shoreFade;
        gradient       = LevelSelectShadowGradients.CopyLight(other.gradientSet ? other.gradient : null);
        gradientSet    = true;
        takenFromLight = other.takenFromLight;
    }

    private static Texture2D GradientTexture(Gradient g)
    {
        const int width = LevelSelectShadowGradients.Width;

        int hash = 17 + (int)g.mode;
        foreach (var key in g.colorKeys)
            hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();

        if (_gradientTex == null)
        {
            _gradientTex = new Texture2D(width, 1, TextureFormat.RGBA32, false, false)
            {
                name       = "ReflectionGradient",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
            _gradientHash = hash + 1;   // never matches: draw it
        }

        if (_gradientHash != hash)
        {
            var pixels = new Color32[width];
            for (int x = 0; x < width; x++)
            {
                Color c = g.Evaluate(x / (float)(width - 1));
                c.a = 1f;
                pixels[x] = c;
            }
            _gradientTex.SetPixels32(pixels);
            _gradientTex.Apply(false, false);
            _gradientHash = hash;
        }
        return _gradientTex;
    }
}
