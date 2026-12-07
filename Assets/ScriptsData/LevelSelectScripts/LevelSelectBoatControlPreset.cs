using UnityEngine;

/// <summary>
/// How the level select boat drives, turns, sits on the water and leans
/// (<see cref="LevelSelectBoatControl"/>) — tuned in Tools > Level Design > Boat Control Tuner and
/// given to the boat control's Preset slot.
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save. With no preset, the boat uses these defaults — the values
/// LevelSelectWorld2's boat had when they moved here (2026-11-29).
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Boat Control Preset", fileName = "BoatControlPreset")]
public class LevelSelectBoatControlPreset : ScriptableObject
{
    [Header("Speed")]
    [Tooltip("How fast the boat makes its own way forward.")]
    public float baseMoveSpeed    = 1f;
    [Tooltip("How fast it goes with Space held.")]
    public float boostedMoveSpeed = 2f;
    [Tooltip("How quickly it gets up to speed.")]
    public float acceleration     = 3f;
    [Tooltip("How quickly it slows down.")]
    public float deceleration     = 4f;

    [Header("Turning")]
    [Tooltip("How fast it turns at full lock, in degrees a second.")]
    public float maxTurnSpeed     = 40f;
    [Tooltip("How quickly the wheel winds over into a turn.")]
    public float turnAcceleration = 2f;
    [Tooltip("How quickly the wheel unwinds when the arrow is let go.")]
    public float turnDeceleration = 6f;

    [Tooltip("How far the Shoulder turns ahead of the boat, in degrees, while an arrow is held. " +
             "It turns there straight away; the boat turns at the speeds above and catches up. " +
             "0 = the Shoulder stays with the boat.")]
    [Range(0f, 180f)] public float shoulderLeadAngle = 30f;
    [Tooltip("How fast the Shoulder turns to its lead, and back to the front when the arrow is let go, " +
             "in degrees a second.")]
    [Min(0f)] public float shoulderTurnSpeed = 360f;

    [Header("Shift Handling")]
    [Tooltip("How much of its speed the boat keeps while Shift is held.")]
    public float shiftSpeedMultiplier = 0.5f;
    [Tooltip("How much harder it turns while Shift is held.")]
    public float shiftTurnMultiplier  = 3f;

    [Header("Anchoring")]
    [Tooltip("Press to anchor the boat where it is and hand the mouse to the camera; press " +
             "again to let go and get under way.")]
    public KeyCode anchorKey = KeyCode.Q;

    [Header("Water")]
    [Tooltip("How far above the boat the search for the water surface starts.")]
    public float surfaceProbeUp   = 4f;
    [Tooltip("How far below that it reaches. Wants to cover the deepest drop between two " +
             "rivers the boat can cross.")]
    public float surfaceProbeDown = 12f;
    [Tooltip("How far the boat rides above the surface it finds.")]
    public float floatOffset      = 0f;

    [Header("Slope Lean")]
    [Tooltip("How far ahead of and behind the boat the water is looked at to tell which way " +
             "it runs. Longer reads a smoother slope; shorter answers a short drop sooner.")]
    [Min(0.01f)] public float slopeProbeLength = 0.5f;
    [Tooltip("How far the hull tips with the slope, as a share of it. 1 lies flat along the " +
             "water; 0 stays level.")]
    [Range(0f, 1.5f)] public float slopeLean = 1f;
    [Tooltip("The most the hull is ever tipped, in degrees, whichever way the slope runs.")]
    [Min(0f)] public float maxSlopeLeanAngle = 30f;
    [Tooltip("How long the hull takes to settle into a new slope. 0 tips it at once.")]
    [Min(0f)] public float slopeLeanTime = 0.2f;

    [Header("Turn Lean")]
    [Tooltip("How far the hull rolls into a turn, in degrees, at full lock. It follows the wheel, " +
             "so it winds in and out at the Turning speeds above. 0 stays upright.")]
    [Range(0f, 30f)] public float turnLeanAngle = 6f;
    [Tooltip("How long the hull takes to settle into its roll. 0 rolls it at once.")]
    [Min(0f)] public float turnLeanTime = 0.15f;

    [Header("Collision")]
    [Tooltip("How fast the boat must be going when it bumps into something for the bump to be able to " +
             "knock the soul off — the same speeds as Base Move Speed and Boosted Move Speed.")]
    [Min(0f)] public float knockOffSpeed = 1.5f;
    [Tooltip("The chance, in percent, that a bump at or above the Knock Off Speed knocks the soul off " +
             "the boat. 0 = never.")]
    [Range(0f, 100f)] public float knockOffChance = 50f;

    public void CopySettingsFrom(LevelSelectBoatControlPreset other)
    {
        if (other == null) return;

        baseMoveSpeed        = other.baseMoveSpeed;
        boostedMoveSpeed     = other.boostedMoveSpeed;
        acceleration         = other.acceleration;
        deceleration         = other.deceleration;
        maxTurnSpeed         = other.maxTurnSpeed;
        turnAcceleration     = other.turnAcceleration;
        turnDeceleration     = other.turnDeceleration;
        shoulderLeadAngle    = other.shoulderLeadAngle;
        shoulderTurnSpeed    = other.shoulderTurnSpeed;
        shiftSpeedMultiplier = other.shiftSpeedMultiplier;
        shiftTurnMultiplier  = other.shiftTurnMultiplier;
        anchorKey            = other.anchorKey;
        surfaceProbeUp       = other.surfaceProbeUp;
        surfaceProbeDown     = other.surfaceProbeDown;
        floatOffset          = other.floatOffset;
        slopeProbeLength     = other.slopeProbeLength;
        slopeLean            = other.slopeLean;
        maxSlopeLeanAngle    = other.maxSlopeLeanAngle;
        slopeLeanTime        = other.slopeLeanTime;
        turnLeanAngle        = other.turnLeanAngle;
        turnLeanTime         = other.turnLeanTime;
        knockOffSpeed        = other.knockOffSpeed;
        knockOffChance       = other.knockOffChance;
    }

    // ── Live (the Boat Control Tuner's working copy) ──

    private static LevelSelectBoatControlPreset _liveFor, _liveValues;
    private static LevelSelectBoatControlPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(LevelSelectBoatControlPreset preset, LevelSelectBoatControlPreset values)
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
    /// The values a boat wearing <paramref name="preset"/> uses: the tuner's working copy while it
    /// is live for that preset, else the preset, else the defaults.
    /// </summary>
    public static LevelSelectBoatControlPreset Resolve(LevelSelectBoatControlPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<LevelSelectBoatControlPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
