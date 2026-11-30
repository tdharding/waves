using System;
using UnityEngine;

/// <summary>
/// How the soul zone drawn along a soul route looks. How fast it draws out once its souls are
/// released is Zone Draw Speed on <see cref="TravellingSoulFishController"/>. Carried on the river water preset beside the water lines,
/// authored in the Level Select River Tuner, and pushed by
/// <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
///
/// The band's WIDTH is not here: it is each route's own Band Width in the Level Select Designer,
/// the width the designer already draws it at. Where the band goes is pushed separately, every
/// frame, by <see cref="TravellingSoulFishController"/>.
/// </summary>
[Serializable]
public class RiverSoulZoneSettings
{
    [Tooltip("Master multiplier on the zone. 0 hides it without stopping it drawing out.")]
    [Range(0f, 1f)] public float strength = 1f;

    [Tooltip("The colour under the grain — the darkest the band gets; the grain only lightens it.")]
    public Color baseColour = Color.white;

    [Tooltip("Brightness of the band's colour. Above 1 pushes it brighter than the image. Only the " +
             "colour — how much of the water it covers stays the same.")]
    [Min(0f)] public float brightness = 1f;

    [Tooltip("Width of the band, as a multiplier on each route's own Band Width in the Level " +
             "Select Designer. 1 = exactly as authored.")]
    [Min(0f)] public float width = 1f;

    [Tooltip("Where the soft edge begins, as a fraction of the band's half-width. 0 fades all the " +
             "way from the centre line; near 1 is a hard edge.")]
    [Range(0f, 1f)] public float fadeStart = 0.6f;

    [Tooltip("How far the outer path reaches past the band's edge on each side, in metres — a wider " +
             "copy of the band round it, with the same look and soft edge. 0 = no outer path.")]
    [Min(0f)] public float outerPathWidth = 1f;

    [Tooltip("How strong the outer path is beside the band itself: 1 = as strong as the band, 0 = " +
             "none. Where the two overlap the stronger shows.")]
    [Range(0f, 1f)] public float outerPathStrength = 0.35f;

    [Tooltip("How far the drawn band's middle swings to either side of the route's line, in " +
             "metres — an even wavy line down the river. 0 = straight.")]
    [Min(0f)] public float meanderWidth = 0f;

    [Tooltip("How many metres along the route from one swing of the drawn band's wave to the same " +
             "point on the next.")]
    [Min(0.1f)] public float meanderLength = 4f;

    [Tooltip("How far either side of a turn, in metres along the route, the drawn band's line is " +
             "eased round it — the bigger, the wider and smoother the curve at a junction or bend. " +
             "0 = the route's own sharp corners.")]
    [Min(0f)] public float cornerSmoothing = 0f;

    [Tooltip("Width of one grain cell in world units — the same gradient-noise grain the river " +
             "stone uses. 0 = no grain, a plain band of the Base Colour.")]
    [Min(0f)] public float grainSize = 0.1f;

    [Tooltip("How far the grain lifts the Base Colour towards white. 0 = no grain, 1 = its " +
             "lightest flecks are white.")]
    [Range(0f, 1f)] public float grainStrength = 0.5f;

    [Tooltip("World units per second the grain flows down the route.")]
    public float scrollSpeed = 0.3f;

    [TunerSection("Soul Juice Tank Release")]
    [Tooltip("World units per second the water in a soul juice tank's bowl drains down once E is " +
             "pressed. When it is gone the pool round the tower fills.")]
    [Min(0.001f)] public float drainSpeed = 0.05f;

    [Tooltip("World units per second the zone grows across the pool round the tower, out to its " +
             "Pool Fill Radius (on its Soul Juice Tank preset). Then the souls set off along their routes.")]
    [Min(0.01f)] public float fillSpeed = 1f;

    [TunerSection("Soul Path Glow")]
    [Tooltip("How brightly a soul route's band lights the walls, rims, banks, hills and fog " +
             "around it, once the band has drawn out past them. 0 leaves the glow out. Live — no " +
             "need to bake again. Soul juice tank pools have their own Pool Glow Strength in the " +
             "Lighting window.")]
    [Range(0f, 10f)] public float glowStrength = 1f;

    [Tooltip("How far the soul route's glow reaches from the band, in metres. Baked — press Bake " +
             "Soul Path Glow after changing it.")]
    [Range(0.5f, 20f)] public float glowReach = 3f;

    [Tooltip("How many metres the glow takes to come up behind the band's front as it draws out " +
             "along its route. 0 comes up at once. Live.")]
    [Min(0f)] public float glowRevealSoftness = 2f;

    [TunerSection("Fish Glow")]
    [Tooltip("How far the soft white glow on the water reaches round each fish swimming on the " +
             "river, in metres from the fish's middle. Fish in a tank's bowl have none. Live.")]
    [Min(0f)] public float fishGlowRadius = 1f;

    [Tooltip("How bright the glow on the water round each river fish is. 0 = no glow, 1 = white " +
             "at the fish. Live.")]
    [Range(0f, 1f)] public float fishGlowIntensity = 0.5f;

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — wins over the world's preset for the same reason
    /// <see cref="RiverEdgeRippleSettings.Live"/> does: the aesthetics pump re-pushes the preset
    /// every tick and would drag a slider straight back.
    /// </summary>
    public static RiverSoulZoneSettings Live;

    /// <summary>No zone drawn — what a world with no preset gets. It still draws out, unseen.</summary>
    private static readonly RiverSoulZoneSettings None = new RiverSoulZoneSettings { strength = 0f };

    private static readonly int StrengthId    = Shader.PropertyToID("_TravelSoulZoneStrength");
    private static readonly int FadeStartId   = Shader.PropertyToID("_TravelSoulZoneFadeStart");
    private static readonly int WidthId       = Shader.PropertyToID("_TravelSoulZoneWidth");
    private static readonly int BrightnessId  = Shader.PropertyToID("_TravelSoulZoneBrightness");
    private static readonly int BaseColourId  = Shader.PropertyToID("_TravelSoulZoneBaseColour");
    private static readonly int GrainSizeId     = Shader.PropertyToID("_TravelSoulZoneGrainSize");
    private static readonly int GrainStrengthId = Shader.PropertyToID("_TravelSoulZoneGrainStrength");
    private static readonly int ScrollSpeedId = Shader.PropertyToID("_TravelSoulZoneScrollSpeed");
    private static readonly int MeanderId     = Shader.PropertyToID("_TravelSoulZoneMeander");
    private static readonly int OuterPathId   = Shader.PropertyToID("_TravelSoulZoneOuter");
    private static readonly int GlowStrengthId = Shader.PropertyToID("_SoulGlowStrength");
    private static readonly int GlowSoftnessId = Shader.PropertyToID("_SoulGlowSoftness");    private static readonly int FishGlowId     = Shader.PropertyToID("_TravelSoulFishGlow");

    /// <summary>The numbers in force: the tuner's while it drives, this world's otherwise.</summary>
    public static RiverSoulZoneSettings Resolve(RiverSoulZoneSettings settings) => Live ?? settings ?? None;

    /// <summary>
    /// Publishes the look to the shaders. Every frame, not once — bare globals are emptied by the
    /// next shader reimport and nothing brings them back but the next push.
    /// </summary>
    public static void Push(RiverSoulZoneSettings settings) => Resolve(settings).Apply();

    private void Apply()
    {
        Shader.SetGlobalFloat(StrengthId,    strength);
        Shader.SetGlobalFloat(FadeStartId,   fadeStart);
        Shader.SetGlobalFloat(WidthId,       width);
        Shader.SetGlobalFloat(BrightnessId,  brightness);
        Shader.SetGlobalColor(BaseColourId,  baseColour);
        Shader.SetGlobalFloat(GrainSizeId,     grainSize);
        Shader.SetGlobalFloat(GrainStrengthId, grainStrength);
        Shader.SetGlobalFloat(ScrollSpeedId, scrollSpeed);
        Shader.SetGlobalVector(MeanderId, new Vector4(Mathf.Max(meanderWidth, 0f),
                                                      Mathf.Max(meanderLength, 0.1f), 0f, 0f));
        Shader.SetGlobalVector(OuterPathId, new Vector4(Mathf.Max(outerPathWidth, 0f),
                                                        Mathf.Clamp01(outerPathStrength), 0f, 0f));
        Shader.SetGlobalFloat(GlowStrengthId, glowStrength);
        Shader.SetGlobalFloat(GlowSoftnessId, glowRevealSoftness);        Shader.SetGlobalVector(FishGlowId, new Vector4(Mathf.Max(fishGlowRadius, 0f),
                                                       Mathf.Clamp01(fishGlowIntensity), 0f, 0f));
    }

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(RiverSoulZoneSettings other)
    {
        if (other == null) return;

        strength    = other.strength;
        width       = other.width;
        brightness  = other.brightness;
        baseColour  = other.baseColour;
        fadeStart   = other.fadeStart;
        outerPathWidth    = other.outerPathWidth;
        outerPathStrength = other.outerPathStrength;
        meanderWidth  = other.meanderWidth;
        meanderLength = other.meanderLength;
        cornerSmoothing = other.cornerSmoothing;
        grainSize     = other.grainSize;
        grainStrength = other.grainStrength;
        scrollSpeed = other.scrollSpeed;
        drainSpeed  = other.drainSpeed;
        fillSpeed   = other.fillSpeed;
        glowStrength      = other.glowStrength;
        glowReach          = other.glowReach;
        glowRevealSoftness = other.glowRevealSoftness;
        fishGlowRadius    = other.fishGlowRadius;
        fishGlowIntensity = other.fishGlowIntensity;
    }
}
