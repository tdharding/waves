using System;
using UnityEngine;

/// <summary>
/// The level select river water's colour, and how it changes with depth — deep water takes on the
/// Depth Colour, water over the banks and the shallows keeps the Water Colour. Depth is measured
/// straight down from the surface to the river bed (RiverWaterDepth.hlsl). Carried on the river
/// water preset beside the water lines, authored in the Level Select River Tuner, and pushed by
/// <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
///
/// The defaults are what BranchWaterMaterial held when these were material properties, so a
/// preset saved before they moved here looks the same.
/// </summary>
[Serializable]
public class RiverDepthSettings
{
    // Drawn at the top of the Level Select River Tuner rather than in its Depth section.
    [Tooltip("The water's own colour, on every river and pool. The lines, grain and depth all " +
             "go on over it.")]
    public Color waterColour = new Color(0.836478f, 0.836478f, 0.836478f, 1f);

    [Tooltip("How far below the surface the river bed has to be before the Depth Colour begins, " +
             "in metres, measured straight down. Shallower water keeps the Water Colour.")]
    [Min(0f)] public float depthStart = 0f;

    [Tooltip("How far below the surface the river bed has to be before the water takes on the " +
             "Depth Colour fully, in metres, measured straight down. Smaller reaches it closer to " +
             "the banks. At or below Depth Start, the colour comes in all at once at Depth Start.")]
    [Min(0f)] public float depth = 0.09f;

    [Tooltip("The colour deep water turns into, laid over the Water Colour like a normal layer. " +
             "The lines, wave bands and wake still go on over it.")]
    public Color depthColour = new Color(0.5f, 0.5f, 0.5f, 1f);

    [Tooltip("How much of the Depth Colour shows. 0 leaves the water as it is.")]
    [Range(0f, 1f)] public float depthOpacity = 0.7f;

    // Drawn at the top of the Level Select River Tuner, under the Water Colour.
    [Tooltip("What the water turns into in the Level Select Light's baked shadows: each pixel's " +
             "brightness is looked up along the gradient — dark tones at its left, light at its " +
             "right — and takes that colour, by as much as the light's Shadow Darkness. Solid " +
             "black is the plain shadow. The travelling soul fish stay out of it.")]
    public Gradient shadowGradient = LevelSelectShadowGradients.Black();

    // Whether the Shadow Gradient has been set at all. Off on a preset saved before there were
    // Shadow Gradients, which then gets the plain black one.
    [HideInInspector] public bool shadowGradientSet;

    // Drawn under the Shadow Gradient.
    [Tooltip("What the water turns into out in the Level Select Light, wherever the baked shadows " +
             "leave it lit: each pixel's brightness is looked up along the gradient — dark tones at " +
             "its left, light at its right — and takes that colour. Black to white leaves it as it " +
             "is. The travelling soul fish stay out of it.")]
    public Gradient lightGradient = LevelSelectShadowGradients.BlackToWhite();

    // Whether the Light Gradient has been set at all. Off on a preset saved before there were
    // Light Gradients, which then gets black to white.
    [HideInInspector] public bool lightGradientSet;

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — wins over the world's preset for the same reason
    /// <see cref="RiverEdgeRippleSettings.Live"/> does: the aesthetics pump re-pushes the preset
    /// every tick and would drag a slider straight back.
    /// </summary>
    public static RiverDepthSettings Live;

    /// <summary>What a world with no preset gets — the defaults.</summary>
    private static readonly RiverDepthSettings Default = new RiverDepthSettings();

    private static readonly int WaterColourId  = Shader.PropertyToID("_RiverWaterColour");
    private static readonly int DepthStartId   = Shader.PropertyToID("_RiverDepthStart");
    private static readonly int DepthId        = Shader.PropertyToID("_RiverDepth");
    private static readonly int DepthColourId  = Shader.PropertyToID("_RiverDepthColour");
    private static readonly int DepthOpacityId = Shader.PropertyToID("_RiverDepthOpacity");

    /// <summary>The numbers in force: the tuner's while it drives, this world's otherwise.</summary>
    public static RiverDepthSettings Resolve(RiverDepthSettings settings) => Live ?? settings ?? Default;

    /// <summary>
    /// Publishes the depth to the shaders. Every frame, not once — bare globals are emptied by the
    /// next shader reimport and nothing brings them back but the next push.
    /// </summary>
    public static void Push(RiverDepthSettings settings) => Resolve(settings).Apply();

    private void Apply()
    {
        Shader.SetGlobalColor(WaterColourId,  waterColour);
        Shader.SetGlobalFloat(DepthStartId,   depthStart);
        Shader.SetGlobalFloat(DepthId,        depth);
        Shader.SetGlobalColor(DepthColourId,  depthColour);
        Shader.SetGlobalFloat(DepthOpacityId, depthOpacity);

        EnsureShadowGradient();
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.Water, shadowGradient);
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.LightWater, lightGradient);
    }

    /// <summary>Settings saved before Shadow Gradients take the plain black one — the plain shadow
    /// they always had — and before Light Gradients black to white, which leaves the light as it
    /// was.</summary>
    public void EnsureShadowGradient()
    {
        if (!shadowGradientSet || shadowGradient == null)
        {
            shadowGradient    = LevelSelectShadowGradients.Black();
            shadowGradientSet = true;
        }
        if (!lightGradientSet || lightGradient == null)
        {
            lightGradient    = LevelSelectShadowGradients.BlackToWhite();
            lightGradientSet = true;
        }
    }

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(RiverDepthSettings other)
    {
        if (other == null) return;

        waterColour  = other.waterColour;
        depthStart   = other.depthStart;
        depth        = other.depth;
        depthColour  = other.depthColour;
        depthOpacity = other.depthOpacity;
        shadowGradient    = LevelSelectShadowGradients.Copy(other.shadowGradient);
        shadowGradientSet = other.shadowGradientSet;
        lightGradient     = LevelSelectShadowGradients.CopyLight(other.lightGradient);
        lightGradientSet  = other.lightGradientSet;
    }
}
