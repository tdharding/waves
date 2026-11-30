using UnityEngine;

/// <summary>
/// How the angel behaves in play — tuned in Tools > Characters > Angel Behaviour Tuner and given
/// to <see cref="AngelCompanion"/>'s Behaviour Preset slot on the angel prefab.
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save. With no preset, she uses these defaults.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Characters/Angel Behaviour Preset", fileName = "AngelBehaviourPreset")]
public class AngelBehaviourPreset : ScriptableObject
{
    [Header("Perch to Perch Hops")]
    [Tooltip("How far above the higher of the two rock tips she flies between them.")]
    [Min(0f)] public float hopHeight = 2f;

    [Tooltip("How long she takes to lift off the rock and climb to the hop's height, in seconds.")]
    [Min(0f)] public float hopLiftOffTime = 1f;

    [Tooltip("How long she takes to come down from the hop's height onto the next rock, in seconds. " +
             "She is in her landing pose for all of it.")]
    [Min(0f)] public float hopLandingTime = 1f;

    [Tooltip("How fast she flies between the lift off and the landing, in units per second. Rocks " +
             "too close to reach this speed are flown slower, so the lift off and landing still " +
             "take their own times.")]
    [Min(0.01f)] public float hopSpeed = 4f;

    public void CopySettingsFrom(AngelBehaviourPreset other)
    {
        if (other == null) return;

        hopHeight      = other.hopHeight;
        hopLiftOffTime = other.hopLiftOffTime;
        hopLandingTime = other.hopLandingTime;
        hopSpeed       = other.hopSpeed;
    }

    // ── Live (the Angel Behaviour Tuner's working copy) ──

    private static AngelBehaviourPreset _liveFor, _liveValues;
    private static AngelBehaviourPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(AngelBehaviourPreset preset, AngelBehaviourPreset values)
    {
        _liveFor    = preset;
        _liveValues = values;
    }

    public static void EndLive()
    {
        _liveFor    = null;
        _liveValues = null;
    }

    /// <summary>
    /// The values an angel wearing <paramref name="preset"/> uses: the tuner's working copy while it
    /// is live for that preset, else the preset, else the defaults.
    /// </summary>
    public static AngelBehaviourPreset Resolve(AngelBehaviourPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<AngelBehaviourPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
