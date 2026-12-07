using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A Lighting Zone's effects — what the Level Select Light becomes while the boat is in a zone
/// wearing this preset. Picked in a zone's panel in the Level Designer; edited in the Preset Editor.
/// The zone's Fade Radius and Outer Radius stay with each zone.
///
/// Read every frame by the zones in play rather than copied into them, so while the Preset Editor's
/// Apply Live is on they show its copy (<see cref="ShowLive"/>) and can be tuned as the game runs.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Lighting Zone Preset", fileName = "LightingZonePreset")]
public class LightingZonePreset : ScriptableObject
{
    [Tooltip("The Level Select Light's Strength while the boat is inside the zone's Fade Radius.")]
    [Range(0f, 10f)] public float lightStrength = 2.02f;

    [Tooltip("The Level Select Light's Shadow Darkness while the boat is inside the zone's Fade Radius.")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;

    [Tooltip("The boat light's Reflection Fill while the boat is inside the zone's Fade Radius — its " +
             "Colour laid over the reflections round the boat. Higher in a dark zone makes it show more.")]
    [Range(0f, 1f)] public float reflectionFill = 0f;

    [Tooltip("Laid over the lit areas of every main material (landscape, stone, river water, fog) while " +
             "the boat is in the zone — each pixel's brightness looked up on it, on top of the material's own.")]
    public Gradient lightGradient = Ramp(Color.black, Color.white);

    [Tooltip("How much of the Light Gradient shows. 0 = none.")]
    [Range(0f, 1f)] public float lightGradientOpacity = 0f;

    [Tooltip("Laid over the shadowed areas of every main material while the boat is in the zone — each " +
             "pixel's brightness looked up on it, on top of the material's own Shadow Gradient.")]
    public Gradient darkGradient = Ramp(Color.black, Color.black);

    [Tooltip("How much of the Dark Gradient shows. 0 = none.")]
    [Range(0f, 1f)] public float darkGradientOpacity = 0f;

    [Tooltip("Replaces the Distant Fade Planes' Plane 1 (near) Gradient Map while the boat is in the zone — " +
             "the colours the near fade goes to.")]
    public Gradient fadePlane1Gradient = DistantFadePlane.White();

    [Tooltip("How far Plane 1's Gradient Map is replaced by the one above. 0 = not at all (the light's own).")]
    [Range(0f, 1f)] public float fadePlane1Opacity = 0f;

    [Tooltip("Replaces the Distant Fade Planes' Plane 2 (far) Gradient Map while the boat is in the zone — " +
             "the colours the far fade goes to, and the sky's with Fade Sky on.")]
    public Gradient fadePlane2Gradient = DistantFadePlane.White();

    [Tooltip("How far Plane 2's Gradient Map is replaced by the one above. 0 = not at all (the light's own).")]
    [Range(0f, 1f)] public float fadePlane2Opacity = 0f;

    public static Gradient Ramp(Color from, Color to)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(from, 0f), new GradientColorKey(to, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    // ── The Preset Editor's copy, while it shows on the world ──

    static readonly Dictionary<LightingZonePreset, LightingZonePreset> s_live =
        new Dictionary<LightingZonePreset, LightingZonePreset>();

    /// <summary>The zones wearing <paramref name="preset"/> show <paramref name="copy"/> instead, until <see cref="StopLive"/>.</summary>
    public static void ShowLive(LightingZonePreset preset, LightingZonePreset copy)
    {
        if (preset == null) return;
        if (copy == null) s_live.Remove(preset);
        else              s_live[preset] = copy;
    }

    /// <summary>The zones wearing <paramref name="preset"/> go back to it as saved.</summary>
    public static void StopLive(LightingZonePreset preset)
    {
        if (preset != null) s_live.Remove(preset);
    }

    /// <summary>What the zones wearing <paramref name="preset"/> show now: the Preset Editor's copy
    /// while it is live, otherwise the preset. Null for no preset.</summary>
    public static LightingZonePreset Showing(LightingZonePreset preset)
    {
        if (preset == null) return null;
        return s_live.TryGetValue(preset, out var copy) && copy != null ? copy : preset;
    }
}
