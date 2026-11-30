using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A world's screen effects — the settings that hold for every one of them. Picked in the External
/// Environment Designer's ScenePresets fold out; edited in the Preset Editor.
///
/// So far the one effect: Power Warp, a pinch or bulge of the screen round a lollipop's orb. How
/// each warp bends is its own Power Warp Preset, on the tick; what is here applies to all of them.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Effects Preset", fileName = "EffectsPreset")]
public class EffectsPreset : ScriptableObject
{
    [Tooltip("Power Warps further than this from the camera, in world units, are not drawn — measured " +
             "to the orb's centre. In play a warp passing out of it shrinks away over its Fade Time, and " +
             "grows back coming into it. With no warp in reach the effect costs nothing. 0 = no limit.")]
    [Min(0f)] public float drawDistance = 0f;

    // ── The Preset Editor's copy, while it shows on the world ──

    static readonly Dictionary<EffectsPreset, EffectsPreset> s_live = new Dictionary<EffectsPreset, EffectsPreset>();

    /// <summary>The world wearing <paramref name="preset"/> shows <paramref name="copy"/> instead, until <see cref="StopLive"/>.</summary>
    public static void ShowLive(EffectsPreset preset, EffectsPreset copy)
    {
        if (preset == null) return;
        if (copy == null) s_live.Remove(preset);
        else              s_live[preset] = copy;
    }

    /// <summary>The world wearing <paramref name="preset"/> goes back to it as saved.</summary>
    public static void StopLive(EffectsPreset preset)
    {
        if (preset != null) s_live.Remove(preset);
    }

    /// <summary>What the world wearing <paramref name="preset"/> shows now: the Preset Editor's copy
    /// while it is live, otherwise the preset. Null for no preset.</summary>
    public static EffectsPreset Showing(EffectsPreset preset)
    {
        if (preset == null) return null;
        return s_live.TryGetValue(preset, out var copy) && copy != null ? copy : preset;
    }
}
