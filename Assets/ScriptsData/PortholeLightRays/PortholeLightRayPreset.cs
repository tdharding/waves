using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How a porthole's light rays look: a round beam the size of the hole, leading out of it away
/// from the Level Select Light. Worn by a Porthole Light Rays tick (its preset row sits under the
/// tick), on river portholes and wall portholes, and shared: every porthole wearing it changes
/// with it. Edited in the Preset Editor; read every frame by each <see cref="PortholeLightRay"/>,
/// so Apply Live shows straight away.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Porthole Light Ray Preset", fileName = "PortholeLightRayPreset")]
public class PortholeLightRayPreset : ScriptableObject
{
    [Tooltip("How far the beam reaches out from the middle of the hole, in world units.")]
    [Min(0f)] public float length = 4f;

    [Tooltip("How bright the beam is: the Gradient Ramp's colour is multiplied by this. Over 1 goes " +
             "brighter than the ramp.")]
    [Min(0f)] public float brightness = 1f;

    [Tooltip("The beam's colour and strength along its length — the left end at the hole, the right end " +
             "at the far tip. Alpha is how strongly it shows there.")]
    public Gradient gradientRamp = Fade();

    [Tooltip("How strongly the whole beam shows. 0 = not at all.")]
    [Range(0f, 1f)] public float opacity = 0.5f;

    /// <summary>The default Gradient Ramp: white all the way, full at the hole, fading out to the tip.</summary>
    public static Gradient Fade()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    // ── The Preset Editor's copy, while it shows on the portholes ──

    static readonly Dictionary<PortholeLightRayPreset, PortholeLightRayPreset> s_live =
        new Dictionary<PortholeLightRayPreset, PortholeLightRayPreset>();

    /// <summary>The rays wearing <paramref name="preset"/> show <paramref name="copy"/> instead, until <see cref="StopLive"/>.</summary>
    public static void ShowLive(PortholeLightRayPreset preset, PortholeLightRayPreset copy)
    {
        if (preset == null) return;
        if (copy == null) s_live.Remove(preset);
        else              s_live[preset] = copy;
    }

    /// <summary>The rays wearing <paramref name="preset"/> go back to it as saved.</summary>
    public static void StopLive(PortholeLightRayPreset preset)
    {
        if (preset != null) s_live.Remove(preset);
    }

    /// <summary>What a ray wearing <paramref name="preset"/> shows now: the Preset Editor's copy
    /// while it is live, otherwise the preset. Null for no preset.</summary>
    public static PortholeLightRayPreset Showing(PortholeLightRayPreset preset)
    {
        if (preset == null) return null;
        return s_live.TryGetValue(preset, out var copy) && copy != null ? copy : preset;
    }
}
