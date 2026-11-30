using System;
using UnityEngine;

/// <summary>
/// How a soul juice tank's tap pours once it is released: the waterfall from the spout down to
/// the pool's water — how fast, how wide and how it is textured — the splash where it lands, and
/// how far across the pool the zone then fills.
/// Carried on the tank (<see cref="SoulJuiceTank.tap"/>), so it is part of the Soul Juice Tank
/// preset, and copied onto the generated tank's <see cref="SoulJuiceTankBowl"/> for the runtime.
/// World units throughout — not scaled with the placement.
/// </summary>
[Serializable]
public class SoulJuiceTap
{
    [Header("Tap Waterfall")]
    [Tooltip("World units per second the soul juice pours down from the spout to the pool's water. " +
             "Once it lands, the pool fills.")]
    [Min(0.01f)] public float pourSpeed = 1f;

    [Tooltip("Width of the waterfall, as a multiplier on the tap's open mouth. 1 = exactly the " +
             "mouth. The zone covering it widens with it.")]
    [Min(0f)] public float width = 1f;

    [Tooltip("The waterfall's radius where it meets the water, as a multiplier on its radius at the " +
             "spout. 1 = straight down; above 1 widens as it falls, below 1 narrows.")]
    [Min(0f)] public float bottomRadius = 1f;

    [Tooltip("The waterfall's colour under its grain — the darkest it gets; the grain only lightens it.")]
    public Color baseColour = Color.white;

    [Tooltip("Brightness of the waterfall's colour. Above 1 pushes it brighter than the image.")]
    [Min(0f)] public float brightness = 1f;

    [Tooltip("Width of one grain cell on the waterfall in world units. 0 = no grain, plain Base Colour.")]
    [Min(0f)] public float grainSize = 0.1f;

    [Tooltip("How far the grain lifts the Base Colour towards white. 0 = no grain, 1 = its " +
             "lightest flecks are white.")]
    [Range(0f, 1f)] public float grainStrength = 0.5f;

    [Tooltip("World units per second the grain runs down the waterfall.")]
    public float grainSpeed = 0.3f;

    [Header("Tap Splash")]
    [Tooltip("Seconds between one splash and the next where the waterfall meets the water. The " +
             "splash prefab is Tap Splash Prefab on the Travelling Soul Fish Controller.")]
    [Min(0.02f)] public float splashInterval = 0.4f;

    [Tooltip("Size of the splash, as a multiplier on the prefab's own. 1 = as the prefab is.")]
    [Min(0f)] public float splashSize = 1f;

    [Tooltip("World units the splash sits above (or, negative, below) where the waterfall meets the water.")]
    public float splashHeight = 0f;

    [Tooltip("Shortest time, in seconds, a splash drop lives. Each drop gets a time between this and " +
             "Lifetime Max. Needs the splash's VFX Graph to expose a float named \"Lifetime Min\".")]
    [Min(0f)] public float splashLifetimeMin = 0.17f;

    [Tooltip("Longest time, in seconds, a splash drop lives. Needs the splash's VFX Graph to expose " +
             "a float named \"Lifetime Max\".")]
    [Min(0f)] public float splashLifetimeMax = 2.13f;

    [Tooltip("How dense the splash's Voronoi cells are as a drop starts out — the low end of the " +
             "range it grows through over its life. Needs the splash's VFX Graph to expose a float " +
             "named \"Cell Density Start\".")]
    public float splashCellDensityStart = 3.13f;

    [Tooltip("How dense the splash's Voronoi cells are as a drop dies — higher is smaller cells. " +
             "Needs the splash's VFX Graph to expose a float named \"Cell Density End\".")]
    public float splashCellDensityEnd = 73.7f;

    [Tooltip("The size of the round shape the splash's Voronoi cells are cut into. Needs the " +
             "splash's VFX Graph to expose a float named \"Max Radius\".")]
    [Min(0f)] public float splashMaxRadius = 0.44f;

    [Header("Pool Fill")]
    [Tooltip("How far across the pool's water round the tower the zone fills: 0 = the island's " +
             "edge, 1 = the pool's outer edge. Worked out from each pool's own size. Not affected " +
             "by the soul zone's Width.")]
    [Range(0f, 1f)] public float poolFillRadius = 1f;

    [Tooltip("How much of the pool fill fades out softly at its edge, as a part of its radius in from " +
             "the edge: 0 = a hard edge, 1 = soft all the way from the middle. In place of the soul " +
             "zone's Fade Start (0.886 = its 0.114).")]
    [Range(0f, 1f)] public float poolFillEdgeSoftness = 0.886f;

    [Tooltip("Brightness of the zone filling the pool's water round the tower, in place of the soul " +
             "zone's Brightness. Above 1 pushes it brighter than the image. Only the colour — how " +
             "much of the water it covers stays the same.")]
    [Min(0f)] public float poolFillBrightness = 1f;

    [Tooltip("Width of one grain cell on the pool fill in world units, in place of the soul zone's " +
             "Grain Size. 0 = no grain, plain Base Colour.")]
    [Min(0f)] public float poolFillGrainSize = 0.1f;

    [Tooltip("How far the pool fill's grain lifts the Base Colour towards white. 0 = no grain, 1 = " +
             "its lightest flecks are white.")]
    [Range(0f, 1f)] public float poolFillGrainStrength = 0.5f;

    [Tooltip("World units per second the grain spreads out across the pool fill in circles from where " +
             "the tap's waterfall meets the water (the tank's middle with no waterfall).")]
    public float poolFillGrainSpeed = 0.3f;

    public SoulJuiceTap Clone() => (SoulJuiceTap)MemberwiseClone();
}
