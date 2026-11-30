using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How a lake's Ripple Area's waves move — everything but where it is and its shape (Type,
/// Angle, Radius, Fade Radius), which stay with each area, and how the waves are lit (Up/Down
/// Brightness, Normal Strength/Softness), which is the same for every area and lives on the
/// Level Select River Tuner's water preset (Water Lines ▸ Lake Ripple Areas). Each area wears one, picked in the
/// Level Designer's left panel when the area is selected; Edit opens it in the
/// Preset Editor, where every area wearing it changes with it.
///
/// Read every frame by <see cref="RippleAreas.Push"/> (no rebuild — the shader and the boat read
/// the numbers live). While the Preset Editor has it open with Apply Live on, the areas wear the
/// window's copy instead (<see cref="ShowLive"/>), so an edit shows before it is saved.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Ripple Area Preset")]
public class RippleAreaPreset : ScriptableObject
{
    [Tooltip("Metres from one wave's crest to the next.")]
    [Min(0.001f)] public float spacing = 0.3f;

    [Tooltip("Metres per second the waves travel — out from the middle on a Radial area, along " +
             "its Angle on a Linear one. Negative runs them the other way; 0 holds them still.")]
    public float speed = 0.06f;

    [Tooltip("How far the waves are bent out of true, in wave spacings, so they aren't uniform. " +
             "0 = perfect rings and straight lines.")]
    public float distortStrength = 1.5f;

    [Tooltip("How fine that bending's noise is, in world space. Small numbers are long slow " +
             "wanders.")]
    public float distortScale = 0.8f;

    [Tooltip("How far the lake's water rises on a crest and sinks in a trough, in metres — and the " +
             "boat with it. How smooth the waves come out is the lake water's grid (Complexity > " +
             "Lakes > Water Cell Size), which wants to be a quarter of the Spacing or finer. " +
             "0 = the water stays flat.")]
    public float waveHeight = 0.02f;

    // ── The Preset Editor's copy, while it shows on the areas ──

    static readonly Dictionary<RippleAreaPreset, RippleAreaPreset> s_live = new Dictionary<RippleAreaPreset, RippleAreaPreset>();

    /// <summary>The areas wearing <paramref name="preset"/> show <paramref name="copy"/> instead, until <see cref="StopLive"/>.</summary>
    public static void ShowLive(RippleAreaPreset preset, RippleAreaPreset copy)
    {
        if (preset == null) return;
        if (copy == null) s_live.Remove(preset);
        else              s_live[preset] = copy;
    }

    /// <summary>The areas wearing <paramref name="preset"/> go back to it as saved.</summary>
    public static void StopLive(RippleAreaPreset preset)
    {
        if (preset != null) s_live.Remove(preset);
    }

    /// <summary>What an area wearing <paramref name="preset"/> shows now: the Preset Editor's copy
    /// while it is live, otherwise the preset. Null for no preset.</summary>
    public static RippleAreaPreset Showing(RippleAreaPreset preset)
    {
        if (preset == null) return null;
        return s_live.TryGetValue(preset, out var copy) && copy != null ? copy : preset;
    }
}
