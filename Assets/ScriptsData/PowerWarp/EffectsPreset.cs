using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A world's screen effects — the settings that hold for every one of them. Picked in the External
/// Environment Designer's ScenePresets fold out; edited in the Preset Editor.
///
/// Power Warp, a pinch or bulge of the screen round a lollipop's orb: how each warp bends is its own
/// Power Warp Preset, on the tick; what is here applies to all of them. And the Angel, Boat and Soul
/// Fish Glow, which the scene's BrightnessGlowController reads from here.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Effects Preset", fileName = "EffectsPreset")]
public class EffectsPreset : ScriptableObject
{
    [Tooltip("Power Warps further than this from the camera, in world units, are not drawn — measured " +
             "to the orb's centre. In play a warp passing out of it shrinks away over its Fade Time, and " +
             "grows back coming into it. With no warp in reach the effect costs nothing. 0 = no limit.")]
    [Min(0f)] public float drawDistance = 0f;

    // ── Angel / Boat / Soul Fish Glow ──
    // The outer glow round everything on each Glow rendering layer. Read every frame by the scene's
    // BrightnessGlowController; the Target each glow is sized against stays on that controller,
    // since a preset cannot hold a scene object.

    /// <summary>One outer glow's settings — the same for the angel, the boat and the soul fish.</summary>
    [System.Serializable]
    public class OuterGlow
    {
        [Tooltip("Master fade for the outer glow round everything on this Glow rendering layer. 0 = off " +
                 "(and nothing extra is drawn).")]
        [Range(0f, 1f)] public float opacity = 0f;

        [Tooltip("How far the glow reaches out, in world units. Used while the controller's Glow Target " +
                 "is set: the glow keeps the same size in the world — bigger as the camera comes in or " +
                 "zooms, smaller as it pulls away.")]
        [Range(0f, 3f)] public float worldSize = 0.3f;

        [Tooltip("Camera distance where the glow starts to fade. Nearer than this it is at full Opacity. " +
                 "Used while the controller's Glow Target is set.")]
        [Min(0f)] public float fadeStart = 15f;

        [Tooltip("Camera distance where the glow has faded out completely. Used while the controller's " +
                 "Glow Target is set.")]
        [Min(0f)] public float fadeEnd = 40f;

        [Tooltip("How far the glow reaches out, as a fraction of screen height. Used while the " +
                 "controller's Glow Target is empty.")]
        [Range(0f, 0.15f)] public float size = 0.04f;

        [Tooltip("How bright and full the glow is. Higher keeps it solid further out before it fades.")]
        [Range(0f, 4f)] public float strength = 1.5f;

        [Tooltip("How the glow meets the picture. Lift rides the brightness lift with the glow points " +
                 "(Brightness Intensity scales it). The others lay it on as a white layer: Add brightens " +
                 "everything evenly, Screen brightens darks most and never clips, Overlay doubles darks " +
                 "and whites out lights, Soft Light is a gentle lift strongest in the mid-tones.")]
        public BrightnessGlowController.OuterGlowBlend blend = BrightnessGlowController.OuterGlowBlend.Lift;

        [Tooltip("Scales the picture's saturation under the glow, as far as the glow reaches. 1 = " +
                 "unchanged, 0 = grey, above 1 = richer colour. Works with every Blend.")]
        [Range(0f, 3f)] public float saturation = 1f;
    }

    [Tooltip("The outer glow round everything on the Glow rendering layer (the angel).")]
    public OuterGlow angelGlow = new OuterGlow();

    [Tooltip("The outer glow round everything on the Boat Glow rendering layer.")]
    public OuterGlow boatGlow = new OuterGlow();

    [Tooltip("The outer glow round everything on the Soul Fish Glow rendering layer (the Level Select " +
             "boat puts its soul fish there).")]
    public OuterGlow soulFishGlow = new OuterGlow { opacity = 1f, worldSize = 0.05f, size = 0.02f };

    // ── Angel Light Point ──

    [Tooltip("How far the angel lights things around her, in world units — an instanced light point " +
             "at the middle of her body, the same lights the street lamps and orbs give. Shares the 16 " +
             "light points with them. 0 = no light.")]
    [Min(0f)] public float angelLightPointRadius = 1.5f;

    [Tooltip("How bright the angel's light point is. 1 = as bright as a street lamp; every light point " +
             "is also scaled by the InstancedLightManager's Intensity.")]
    [Min(0f)] public float angelLightPointBrightness = 1f;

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
