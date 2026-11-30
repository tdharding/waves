using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A world's screen effects, one list per effect. Picked in the External Environment Designer's
/// ScenePresets fold out; the lists fill themselves from what is ticked in the scene, and each
/// entry carries the settings for that one tower.
///
/// So far the one effect: Power Warp, a pinch or bulge of the screen round a lollipop's orb.
/// </summary>
[CreateAssetMenu(menuName = "NomKabar/Effects Preset", fileName = "EffectsPreset")]
public class EffectsPreset : ScriptableObject
{
    [Tooltip("One entry per lollipop with Power Warp Effect ticked. An entry whose tower is unticked " +
             "or gone stays, marked deleted, so its settings come back if it is ticked again.")]
    public List<PowerWarpEntry> powerWarps = new List<PowerWarpEntry>();

    /// <summary>The entry for <paramref name="key"/>, or null.</summary>
    public PowerWarpEntry PowerWarpFor(string key)
    {
        if (string.IsNullOrEmpty(key) || powerWarps == null) return null;
        foreach (var e in powerWarps)
            if (e != null && e.towerKey == key) return e;
        return null;
    }
}

/// <summary>One tower's Power Warp.</summary>
[Serializable]
public class PowerWarpEntry
{
    /// <summary>Which way the screen bends. Never reorder — saved as a number.</summary>
    public enum Kind { Pinch = 0, Bulge = 1 }

    [Tooltip("The tower this is for — the name it is built under.")]
    public string towerKey;

    [Tooltip("Set when the tower is unticked or no longer in the scene. Kept so its settings come " +
             "back if it is ticked again; it does nothing meanwhile.")]
    public bool deleted;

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

    [Tooltip("How much the picture inside the radius is lifted towards white, fading out over the " +
             "feather like the bend. 0 = not at all; 1 = white in the middle. The tower, boat and angel " +
             "are left as they are.")]
    [Range(0f, 1f)] public float brightness = 0f;

    [Tooltip("Seconds the radius takes to shrink to nothing when switched off, and to grow back when " +
             "switched on.")]
    [Min(0f)] public float fadeTime = 1f;
}
