using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// A pool doorway's keyhole and the gate filling it — tuned in Tools > Level Design > Doorway
/// Tuner and picked per pool in the Level Select Designer (Pool > Rim Wall > Doorway Preset).
///
/// The shape is the keyhole cut through the pool's rim wall where a doorway closes a mouth; its
/// foot is always the arriving river's channel width; Head Height places the head up from the
/// rim top, and the body and the top follow from it and the head's size. The gate
/// is the white grid filling the keyhole on a Soul Fish Area pool.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Doorway Preset", fileName = "DoorwayPreset")]
public class DoorwayPreset : ScriptableObject
{
    [Header("Shape")]
    [Tooltip("Radius of the round head at the top of the keyhole.")]
    [Min(0.001f)] public float headRadius = 0.3f;

    [Tooltip("How high the middle of the head sits above the rim top. The body and neck follow it — " +
             "the neck meets the body a little under the head, further for a bigger head — and the " +
             "top of the keyhole is a Head Radius above. Taller than the wall cuts through its top.")]
    [Min(0f)] public float headHeight = 0.6f;

    // The top of the head, from before Head Height placed it; below zero once taken. A preset saved
    // then is read with its head where it was (see OnEnable).
    [SerializeField, HideInInspector] private float totalHeight = -1f;

    [Tooltip("Width across the neck, where the body meets the head.")]
    [Min(0.001f)] public float neckWidth = 0.25f;

    [Tooltip("Width across the shoulders, at the top of the body. Wider than the neck, the side runs " +
             "up from the foot to this width and curves round and in to the neck. 0 leaves the sides " +
             "running straight in to the neck.")]
    [Min(0f)] public float shoulderWidth = 0f;

    [Tooltip("How smoothly the shoulders, neck and head run into each other. 0 a flat shoulder meeting " +
             "the side at a corner; 1 a sweep from the side in to the neck as tall as the shoulder is " +
             "wide; higher, the sweep starts further down the side and the neck grows longer, so it " +
             "bends out into the head more gently.")]
    [FormerlySerializedAs("shoulderRoundness")]
    [Range(0f, ArenaDoorMesh.MaxSmoothness)] public float smoothness = 1f;

    [Header("Gate — on a Soul Fish Area pool")]
    [Tooltip("How big each square of the grid is, in world units.")]
    [Min(0.001f)] public float cellSize = 0.08f;

    [Tooltip("How thick the grid's lines are, as a share of a square.")]
    [Range(0.01f, 0.5f)] public float lineWidth = 0.12f;

    [Tooltip("How bright the grid's lines are: 0 black, 1 white.")]
    [Range(0f, 1f)] public float lineBrightness = 1f;

    [Tooltip("How solid the grid's lines are: 0 not there, 1 solid.")]
    [Range(0f, 1f)] public float lineOpacity = 1f;

    [Tooltip("How bright the fill between the lines is: 0 black, 1 white.")]
    [Range(0f, 1f)] public float fillBrightness = 1f;

    [Tooltip("How solid the fill between the lines is: 0 clear, 1 solid.")]
    [Range(0f, 1f)] public float fillOpacity = 0.12f;

    // A preset saved with a Total Height has its head centred a radius under that top.
    private void OnEnable()
    {
        if (totalHeight < 0f) return;
        headHeight  = Mathf.Max(0f, totalHeight - headRadius);
        totalHeight = -1f;
    }

    public void CopySettingsFrom(DoorwayPreset other)
    {
        if (other == null) return;

        headRadius        = other.headRadius;
        headHeight        = other.headHeight;
        neckWidth         = other.neckWidth;
        shoulderWidth     = other.shoulderWidth;
        smoothness        = other.smoothness;
        totalHeight      = -1f;
        cellSize          = other.cellSize;
        lineWidth         = other.lineWidth;
        lineBrightness    = other.lineBrightness;
        lineOpacity       = other.lineOpacity;
        fillBrightness    = other.fillBrightness;
        fillOpacity       = other.fillOpacity;
    }

    /// <summary>Whether the keyhole's shape is the same as <paramref name="other"/>'s — the gate's look aside.</summary>
    public bool SameShape(DoorwayPreset other) =>
        other != null &&
        headRadius        == other.headRadius        &&
        headHeight        == other.headHeight        &&
        neckWidth         == other.neckWidth         &&
        shoulderWidth     == other.shoulderWidth     &&
        smoothness        == other.smoothness;

    // ─────────────────────────────────────────────────────────────
    // LIVE
    //
    // While the Doorway Tuner has Apply Live on, its working copy stands in for the preset it has
    // loaded: gates wearing it follow the look as it moves, and the designer rebuilds the walls of
    // the pools wearing it when the shape moves.
    // ─────────────────────────────────────────────────────────────

    private static DoorwayPreset _liveFor, _liveValues;
    private static DoorwayPreset _default;

    /// <summary>Goes up every time what gates should show may have changed, so they know to look again.</summary>
    public static int Version { get; private set; }

    /// <summary>
    /// A preset's keyhole shape may have changed — live, saved or handed back — so the pools
    /// wearing it need their walls rebuilt. The Level Select Designer listens.
    /// </summary>
    public static event System.Action<DoorwayPreset> ShapeChanged;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(DoorwayPreset preset, DoorwayPreset values)
    {
        _liveFor    = preset;
        _liveValues = values;
        Version++;
    }

    public static void EndLive()
    {
        if (_liveFor == null && _liveValues == null) return;
        _liveFor    = null;
        _liveValues = null;
        Version++;
    }

    /// <summary>The gates should look again — the live values, or a saved preset, changed.</summary>
    public static void Changed() => Version++;

    /// <summary>Tells the designer the walls of the pools wearing <paramref name="preset"/> need rebuilding.</summary>
    public static void ShapeEdited(DoorwayPreset preset)
    {
        if (preset != null) ShapeChanged?.Invoke(preset);
    }

    /// <summary>Whether the tuner's working copy is standing in for <paramref name="preset"/>.</summary>
    public static bool IsLive(DoorwayPreset preset) => preset != null && preset == _liveFor && _liveValues != null;

    /// <summary>
    /// The settings a doorway wearing <paramref name="preset"/> should show: the tuner's while it
    /// is live on that preset, the preset's own otherwise, and the defaults when it has none.
    /// </summary>
    public static DoorwayPreset Resolve(DoorwayPreset preset)
    {
        if (IsLive(preset)) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<DoorwayPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
