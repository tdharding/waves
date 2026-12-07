using System;
using UnityEngine;

/// <summary>
/// The map boat's trail — the family of white lines BoatWakeBandsController draws behind it — as
/// a set of numbers on the river water preset, so the trail is tuned in the Level Select River
/// Tuner beside the water it is drawn on.
///
/// The controller still does the drawing: speed, turning and the drift phase are worked out on the
/// boat every frame. It just takes these numbers in place of its own Mask Shape / Wave Pattern /
/// Turning / Wave Band Disruption fields whenever a level select world is pumping its aesthetics. Inside a level nothing
/// pumps, <see cref="Current"/> is null, and the controller uses its own fields as before.
///
/// Defaults are the LevelSelectBoat prefab's values, so a preset saved before this existed looks
/// the same.
/// </summary>
[Serializable]
public class BoatTrailSettings
{
    [TunerSection("Trail")]

    [Tooltip("How strong the whole trail is — everything below scaled together. 1 = as set below; " +
             "0 = no trail.")]
    [Min(0f)] public float overallStrength = 1f;

    [Tooltip("How much the lighting and shadows darken the trail. 1 = the trail is lit and shadowed " +
             "with the water, as it always was, so in shadow it goes dark; 0 = it stays white " +
             "whatever the light.")]
    [Range(0f, 1f)] public float shadowAmount = 1f;

    [TunerSection("Mask Shape")]

    [Tooltip("Slides the cap's front edge along the boat's forward axis. Positive is toward the bow.")]
    public float capOffset = 0.02f;

    [Tooltip("How wide the flat front of the cap is. Wide reads as a shallow curve hugging the hull; narrow tightens toward a semicircle; 0 is a single point.")]
    public float capWidth = -0.77f;

    [Tooltip("Holds the innermost line clear of the hull.")]
    public float beam = -0.26f;

    [Tooltip("The span the family fills, measured outward from the beam.")]
    public float wakeWidth = 0.11f;

    [Tooltip("How much wider the family gets per unit travelled back.")]
    public float flare = 0.16f;

    [Tooltip("How far behind the boat the trail reaches when barely moving.")]
    public float minLength = 0.27f;

    [Tooltip("How far behind the boat the trail reaches at full speed.")]
    public float maxLength = 0.54f;

    [Tooltip("How far AHEAD of the cap the family persists before fading. Must be positive — a negative value collapses the fade range and cuts the cap off entirely.")]
    public float noseFade = 0.79f;

    [Tooltip("Where along the length the family starts fading, as a fraction of it.")]
    [Range(0f, 1f)] public float tailFade = 0f;

    [TunerSection("Wave Pattern")]

    [Tooltip("Peak whiteness of a line. 0 removes the trail entirely.")]
    public float strength = 0.32f;

    [Tooltip("How many lines fill the family.")]
    [Range(1f, 8f)] public float count = 3f;

    [Tooltip("Fraction of its cycle a line fills.")]
    [Range(0.01f, 0.98f)] public float lineWidth = 0.592f;

    [Tooltip("0 = hard-edged line; 1 = falls away from its centre.")]
    [Range(0f, 1f)] public float softness = 0f;

    [Tooltip("How far the lines are pushed off true, in band-widths.")]
    public float distortStrength = 1f;

    [Tooltip("How fine the distortion field is. Wants to be several times finer than the trail is long, or the whole trail sits inside one noise cell and it becomes a constant sideways shift instead of a wobble.")]
    public float distortScale = 8f;

    [Tooltip("How fast the family drifts outward from the hull when barely moving.")]
    public float minPhaseSpeed = 0.05f;

    [Tooltip("How fast the family drifts outward from the hull at full speed.")]
    public float maxPhaseSpeed = 0.2f;

    [TunerSection("Turning")]

    [Tooltip("How far the trail bends into the arc the boat is turning through. 0 leaves it straight behind. Negative flips the direction of the bend.")]
    public float turnStrength = 1.54f;

    [Tooltip("How quickly the bend follows the boat. Low is smooth and laggy, high snaps to the current turn. Purely smoothing — it does not change how hard the trail bends.")]
    [Range(0.01f, 20f)] public float turnResponse = 1.59f;

    [Tooltip("Upper limit on the bend, in radians per world unit behind, applied before Turn Strength. Stops a spin-on-the-spot or a single bad frame from coiling the trail up.")]
    public float turnClamp = 1.43f;

    // Moved here off the LevelSelectBoat prefab's BoatWakeBandsController (2026-11-21), so the
    // whole trail lives in the one preset. Defaults are the prefab's numbers.
    [TunerSection("Wave Band Disruption")]

    [Tooltip("How much the WaveBands lines wobble at the boat, in band-widths. 0 skips it entirely.")]
    public float waveBandDistort = 3.87f;

    [Tooltip("How far that disturbance reaches, in world units.")]
    public float waveBandReach = 0.55f;

    [Tooltip("0 = the wobble eases away invisibly; 1 = it holds, then stops on a visible crease.")]
    [Range(0f, 1f)] public float waveBandBevel = 1f;

    [Tooltip("How fine the boat's disturbance is. Entirely the boat's own — independent of the level's wave band meander scale.")]
    public float waveBandScale = 3.29f;

    // ─────────────────────────────────────────────────────────────
    // HANDING OVER
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — wins over the world's preset for the same reason
    /// <see cref="RiverEdgeRippleSettings.Live"/> does.
    /// </summary>
    public static BoatTrailSettings Live;

    private static readonly BoatTrailSettings Default = new BoatTrailSettings();

    private static BoatTrailSettings _world;
    private static int _worldFrame = -10;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        _world      = null;
        _worldFrame = -10;
    }

    /// <summary>
    /// Called by <see cref="LevelSelectDesignerData.ApplyAesthetics"/> every frame. Stamped with
    /// the frame, so a world that has stopped pumping (another scene loaded) stops being heard.
    /// </summary>
    public static void Push(BoatTrailSettings settings)
    {
        _world      = settings ?? Default;
        _worldFrame = Time.frameCount;
    }

    /// <summary>
    /// The numbers the boat should draw its trail with: the tuner's while it drives, the world's
    /// otherwise — or null when no level select world is pumping, so the controller keeps its own.
    /// </summary>
    public static BoatTrailSettings Current =>
        Time.frameCount - _worldFrame <= 1 ? (Live ?? _world) : null;

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(BoatTrailSettings other)
    {
        if (other == null) return;

        capOffset = other.capOffset;
        capWidth  = other.capWidth;
        beam      = other.beam;
        wakeWidth = other.wakeWidth;
        flare     = other.flare;
        minLength = other.minLength;
        maxLength = other.maxLength;
        noseFade  = other.noseFade;
        tailFade  = other.tailFade;

        overallStrength = other.overallStrength;
        shadowAmount    = other.shadowAmount;

        strength        = other.strength;
        count           = other.count;
        lineWidth       = other.lineWidth;
        softness        = other.softness;
        distortStrength = other.distortStrength;
        distortScale    = other.distortScale;
        minPhaseSpeed   = other.minPhaseSpeed;
        maxPhaseSpeed   = other.maxPhaseSpeed;

        turnStrength = other.turnStrength;
        turnResponse = other.turnResponse;
        turnClamp    = other.turnClamp;

        waveBandDistort = other.waveBandDistort;
        waveBandReach   = other.waveBandReach;
        waveBandBevel   = other.waveBandBevel;
        waveBandScale   = other.waveBandScale;
    }
}
