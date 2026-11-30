using UnityEngine;

/// <summary>
/// How a gate puzzle is shaped, plays and sounds — tuned in Tools > Level Design > Gate Puzzle Tuner
/// and picked per screen in the Level Select Designer (Screen > Interact > Shows: Gate Puzzle).
///
/// The puzzle is built by Generate, like every other river run stone piece: a slab across the
/// screen with the two pathways cut into it as grooves and the four nodes as cups, and the sphere
/// on its rod standing out of the grooves. Its stone comes from the NomKabar Structure Material Tuner's Gate
/// Puzzles Designation. The shape is baked, so a change to it shows after the next Generate; the
/// play, sound and cinematic settings are read while it is played.
///
/// Sizes are shares of the screen's shorter side, so a preset fits any screen.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Gate Puzzle Preset", fileName = "GatePuzzlePreset")]
public class GatePuzzlePreset : ScriptableObject
{
    [Header("Backdrop")]
    [Tooltip("How far the backdrop's face stands out from the screen, as a share of the screen's " +
             "shorter side. The grooves and cups are cut into it from the face, so a deeper cut " +
             "goes further in and never moves the face; neither is ever cut deeper than this.")]
    [Min(0.002f)] public float slabThickness = 0.035f;

    [Header("Pathways")]
    [Tooltip("How wide the two grooves are, as a share of the screen's shorter side.")]
    [Min(0.001f)] public float pathwayWidth = 0.035f;

    [Tooltip("How deep the grooves are cut into the backdrop, as a share of the screen's shorter " +
             "side. Never deeper than the backdrop's Thickness.")]
    [Min(0.001f)] public float grooveDepth = 0.02f;

    [Tooltip("The radius of the hollow where the grooves cross, as a share of the screen's shorter " +
             "side. Too small to reach past the grooves' corners, and they just cross.")]
    [Min(0f)] public float centreSize = 0.035f;

    [Tooltip("How far W and E are from the middle — the horizontal pathway's half length — as a " +
             "share of the screen's shorter side.")]
    [Min(0.01f)] public float armLength = 0.34f;

    [Tooltip("How far N and S are from the middle — the vertical pathway's half length — as a share " +
             "of the screen's shorter side. Below zero: the same as the horizontal, as presets were " +
             "before the two were apart.")]
    public float verticalLength = -1f;

    /// <summary>The vertical pathway's half length — the horizontal's, for a preset never given one.</summary>
    public float VerticalLength => verticalLength < 0f ? armLength : Mathf.Max(verticalLength, 0.01f);

    [Header("Nodes")]
    [Tooltip("The radius of each of the four cups, as a share of the screen's shorter side. Also how " +
             "near the sphere has to come to one to reach it.")]
    [Min(0.001f)] public float nodeSize = 0.085f;

    [Tooltip("How deep the cups are cut into the backdrop, as a share of the screen's shorter side. " +
             "Deeper or shallower than the grooves, a step is cut where a groove meets a cup. Never " +
             "deeper than the backdrop's Thickness.")]
    [Min(0.001f)] public float cupDepth = 0.03f;

    [Header("Sphere")]
    [Tooltip("The sphere's radius, as a share of the screen's shorter side.")]
    [Min(0.001f)] public float sphereSize = 0.06f;

    [Tooltip("How many sides the sphere has round its middle.")]
    [Range(3, 32)] public int sphereSides = 8;

    [Tooltip("How many bands of faces the sphere has from top to bottom.")]
    [Range(2, 16)] public int sphereRows = 6;

    [Header("Rod")]
    [Tooltip("How far the sphere's middle stands out from the backdrop's face on its rod, as a share of " +
             "the screen's shorter side.")]
    [Min(0f)] public float rodLength = 0.12f;

    [Tooltip("How thick the rod is across, as a share of the screen's shorter side.")]
    [Min(0.001f)] public float rodWidth = 0.025f;

    [Header("Material")]
    [Tooltip("Use Scale below on the backdrop, grooves and cups in place of the Gate Puzzles " +
             "Designation's Scale in the NomKabar Structure Material Tuner — grain, decals, normal maps and seams alike.")]
    public bool overrideScale;

    [Tooltip("The Scale the backdrop, grooves and cups take while Override Scale is on.")]
    [Min(0.01f)] public float textureScale = 1f;

    [Tooltip("Slides the stone's pattern across the backdrop, grooves and cups — grain, decals, normal " +
             "maps and seams — x right, y up, as a share of the screen's shorter side. The light and " +
             "the gradient stay where they are.")]
    public Vector2 textureOffset;

    [Tooltip("Use Handle Scale below on the moving sphere and rod in place of the Gate Puzzles " +
             "Designation's Scale.")]
    public bool overrideHandleScale;

    [Tooltip("The Scale the moving sphere and rod take while Override Handle Scale is on.")]
    [Min(0.01f)] public float handleTextureScale = 1f;

    [Header("Play")]
    [Tooltip("How long the sphere takes to glide back to the middle along the pathway, in seconds.")]
    [Min(0f)] public float returnTime = 0.45f;

    [Tooltip("How long the sphere is held on E once solved, before the screen closes, in seconds.")]
    [Min(0f)] public float solvedPause = 0.6f;

    [Header("Sound")]
    [Tooltip("Loops while the sphere is dragged, louder the faster it moves.")]
    public AudioClip scrapeSound;

    [Tooltip("How loud the scrape is at full speed.")]
    [Range(0f, 1f)] public float scrapeVolume = 1f;

    [Tooltip("How fast the sphere has to move for the scrape to be at full volume, in arm lengths " +
             "per second. Slower is quieter, and still is silent.")]
    [Min(0.01f)] public float fullVolumeSpeed = 2f;

    [Tooltip("How quickly the volume follows the sphere's speed, in seconds. Higher is smoother.")]
    [Min(0f)] public float volumeSmoothing = 0.08f;

    [Header("Cinematic")]
    [Tooltip("Once solved, the view cuts to the gate's Gate Camera while the gate fades, holds, then " +
             "comes back. Needs Gate Camera ticked on the pool (Soul Fish Area).")]
    public bool cinematic;

    [Tooltip("How long the view stays on the gate once it has faded, in seconds.")]
    [Min(0f)] public float cinematicHold = 1.5f;

    public void CopySettingsFrom(GatePuzzlePreset other)
    {
        if (other == null) return;

        slabThickness   = other.slabThickness;
        pathwayWidth    = other.pathwayWidth;
        grooveDepth     = other.grooveDepth;
        centreSize      = other.centreSize;
        armLength       = other.armLength;
        verticalLength  = other.verticalLength;
        nodeSize        = other.nodeSize;
        cupDepth        = other.cupDepth;
        sphereSize      = other.sphereSize;
        sphereSides     = other.sphereSides;
        sphereRows      = other.sphereRows;
        rodLength       = other.rodLength;
        rodWidth        = other.rodWidth;
        overrideScale       = other.overrideScale;
        textureScale        = other.textureScale;
        textureOffset       = other.textureOffset;
        overrideHandleScale = other.overrideHandleScale;
        handleTextureScale  = other.handleTextureScale;
        returnTime      = other.returnTime;
        solvedPause     = other.solvedPause;
        scrapeSound     = other.scrapeSound;
        scrapeVolume    = other.scrapeVolume;
        fullVolumeSpeed = other.fullVolumeSpeed;
        volumeSmoothing = other.volumeSmoothing;
        cinematic       = other.cinematic;
        cinematicHold   = other.cinematicHold;
    }

    /// <summary>Whether the two build the same puzzle — everything Generate bakes into its mesh.</summary>
    public bool SameShape(GatePuzzlePreset other) =>
        other != null &&
        slabThickness  == other.slabThickness  &&
        pathwayWidth   == other.pathwayWidth   &&
        grooveDepth    == other.grooveDepth    &&
        centreSize     == other.centreSize     &&
        armLength      == other.armLength      &&
        verticalLength == other.verticalLength &&
        nodeSize       == other.nodeSize       &&
        cupDepth       == other.cupDepth       &&
        sphereSize     == other.sphereSize     &&
        sphereSides    == other.sphereSides    &&
        sphereRows     == other.sphereRows     &&
        rodLength      == other.rodLength      &&
        rodWidth       == other.rodWidth;

    // ─────────────────────────────────────────────────────────────
    // LIVE
    //
    // While the Gate Puzzle Tuner has Apply Live on, its working copy stands in for the preset it
    // has loaded: puzzles being played read their play, sound and cinematic settings from it, and
    // Generate builds the shape from it.
    // ─────────────────────────────────────────────────────────────

    private static GatePuzzlePreset _liveFor, _liveValues;
    private static GatePuzzlePreset _default;

    /// <summary>Goes up every time the tuner changes what puzzles should use.</summary>
    public static int Version { get; private set; }

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(GatePuzzlePreset preset, GatePuzzlePreset values)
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

    /// <summary>Says the live values, or a saved preset, changed.</summary>
    public static void Changed() => Version++;

    /// <summary>Raised when the screens wearing a preset need their puzzle built again.</summary>
    public static event System.Action<GatePuzzlePreset> ShapeChanged;

    /// <summary>Tells the designer the screens wearing <paramref name="preset"/> need rebuilding.</summary>
    public static void ShapeEdited(GatePuzzlePreset preset)
    {
        if (preset != null) ShapeChanged?.Invoke(preset);
    }

    /// <summary>
    /// The settings a puzzle wearing <paramref name="preset"/> should use: the tuner's while it is
    /// live on that preset, the preset's own otherwise, and the defaults when it has none.
    /// </summary>
    public static GatePuzzlePreset Resolve(GatePuzzlePreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<GatePuzzlePreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
