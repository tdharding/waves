using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How one Power Warp bends the screen round a lollipop's orb. Worn by a Power Warp Effect tick
/// (its preset row sits under the tick), and shared: every tower wearing it changes with it.
/// Edited in the Preset Editor.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Power Warp Preset", fileName = "PowerWarpPreset")]
public class PowerWarpPreset : ScriptableObject
{
    /// <summary>Which way the screen bends. Never reorder — saved as a number.</summary>
    public enum Kind { Pinch = 0, Bulge = 1 }

    [Tooltip("Whether the warp shows at the start. Switching it off shrinks the radius to nothing over " +
             "Fade Time, then the warp is off; switching it on grows it back the same way. Game code " +
             "can do the same with PowerWarp.SetOn.")]
    public bool on = true;

    [Tooltip("Pinch pulls the picture in towards the orb; Bulge swells it out from the orb.")]
    public Kind kind = Kind.Bulge;

    [Tooltip("How far the warp reaches from the orb's centre, in world units — so it shrinks with " +
             "distance as the tower does.")]
    [Min(0f)] public float radius = 0.3f;

    [Tooltip("How much of the radius, in from its edge, the warp fades away over. 0 = full strength " +
             "right to the edge; 1 = fading all the way from the middle.")]
    [Range(0f, 1f)] public float feather = 0.5f;

    [Tooltip("How hard the picture bends. 0 = not at all.")]
    [Range(0f, 1f)] public float strength = 0.5f;

    [Tooltip("How much the picture inside the radius is taken to its Brightness Gradient Map, fading " +
             "out over the feather like the bend. 0 = not at all; 1 = all the way in the middle. The " +
             "tower, boat and angel are left as they are.")]
    [Range(0f, 1f)] public float brightness = 0f;

    [Tooltip("What Brightness takes the picture to: each pixel's own brightness looked up on this " +
             "gradient — dark pixels take the left, light pixels the right. Colour is what it goes to; " +
             "alpha how strongly it goes there. All white is a plain lift to white.")]
    public Gradient brightnessGradient = White();

    [Tooltip("Seconds the radius takes to shrink to nothing when switched off (or when the camera moves " +
             "past the Effects Preset's Draw Distance), and to grow back when switched on.")]
    [Min(0f)] public float fadeTime = 1f;

    [Tooltip("An instanced light point at the centre of each orb, lighting what is round it, as far " +
             "as this in world units (grown with the tower like Radius). It grows and shrinks with the " +
             "warp over Fade Time and is out while the warp is switched off. 0 = no light.")]
    [Min(0f)] public float lightPointRadius = 1.5f;

    /// <summary>The default Brightness Gradient Map: all white, full strength — a plain lift to white.</summary>
    public static Gradient White()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    // ── The Preset Editor's copy, while it shows on the towers ──

    static readonly Dictionary<PowerWarpPreset, PowerWarpPreset> s_live = new Dictionary<PowerWarpPreset, PowerWarpPreset>();

    /// <summary>The towers wearing <paramref name="preset"/> show <paramref name="copy"/> instead, until <see cref="StopLive"/>.</summary>
    public static void ShowLive(PowerWarpPreset preset, PowerWarpPreset copy)
    {
        if (preset == null) return;
        if (copy == null) s_live.Remove(preset);
        else              s_live[preset] = copy;
    }

    /// <summary>The towers wearing <paramref name="preset"/> go back to it as saved.</summary>
    public static void StopLive(PowerWarpPreset preset)
    {
        if (preset != null) s_live.Remove(preset);
    }

    /// <summary>What a tower wearing <paramref name="preset"/> shows now: the Preset Editor's copy
    /// while it is live, otherwise the preset. Null for no preset.</summary>
    public static PowerWarpPreset Showing(PowerWarpPreset preset)
    {
        if (preset == null) return null;
        return s_live.TryGetValue(preset, out var copy) && copy != null ? copy : preset;
    }
}
