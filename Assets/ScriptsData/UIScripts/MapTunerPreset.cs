using UnityEngine;

/// <summary>
/// How the level select Tab map (<see cref="LevelSelectMapUI"/>) opens, lays out and draws —
/// tuned in Tools > Level Design > Map Tuner and given to the map's Preset slot.
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save. With no preset, the map uses these defaults.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Map Tuner Preset", fileName = "MapTunerPreset")]
public class MapTunerPreset : ScriptableObject
{
    public static readonly int[] Resolutions = { 64, 128, 256, 512, 1024 };

    [Header("Open + Close")]
    [Tooltip("The key that shows the map, and hides it again.")]
    public KeyCode toggleKey = KeyCode.Tab;

    [Tooltip("How fast the map fades in and out — the whole fade takes 1 / this seconds.")]
    [Min(0.01f)] public float fadeSpeed = 5f;

    [Header("Layout")]
    [Tooltip("The gap between the map and the screen's edge, in pixels at 1920×1080.")]
    [Min(0f)] public float padding = 40f;

    [Header("Landscape")]
    [Tooltip("How many pixels the landscape is drawn across on its longer side.")]
    public int resolution = 256;

    [Tooltip("The ground's tone by height: left the lowest ground on the map, middle the top of the " +
             "base hill (the biggest hill point over 50 radius), right the highest.")]
    public Gradient heightGradient = DefaultGradient();

    [Tooltip("What shows through where runs, pools and lakes cut the ground away.")]
    public Color cutColour = new Color(0.15f, 0.15f, 0.15f, 1f);

    [Header("River Paths")]
    [Tooltip("The colour the river paths are drawn in.")]
    public Color riverPathColour = new Color(0.9f, 0.9f, 0.9f, 1f);

    [Tooltip("How thick each river path is drawn, times that river's own channel width — its River " +
             "Profile's Inner Width, and any node width overrides along it. 1 = the true width.")]
    [Min(0f)] public float riverPathThickness = 1f;

    [Header("Pools")]
    [Tooltip("The colour the pools are drawn in.")]
    public Color poolColour = new Color(0.9f, 0.9f, 0.9f, 1f);

    [Tooltip("How big each pool is drawn, times that pool's own water radius (its Pool Shape's " +
             "Pool Radius). 1 = the true size.")]
    [Min(0f)] public float poolSize = 1f;

    [Header("Zoom + Pan")]
    [Tooltip("How far in the scroll wheel zooms, times the whole-map view.")]
    [Min(1f)] public float maxZoom = 6f;

    [Tooltip("How much one scroll wheel step zooms in or out (0.15 = 15%).")]
    [Range(0.01f, 1f)] public float zoomStep = 0.15f;

    [Header("Boat Pointer")]
    [Tooltip("How big the boat's arrow is, in pixels at 1920×1080.")]
    [Min(1f)] public float pointerSize = 28f;

    [Tooltip("The arrow's colour.")]
    public Color pointerColour = Color.white;

    [Tooltip("The colour of the arrow's edge.")]
    public Color pointerEdgeColour = Color.black;

    [Tooltip("How wide the arrow's edge is, as a share of the arrow's size.")]
    [Range(0f, 0.3f)] public float pointerEdgeWidth = 0.06f;

    /// <summary>The canvas map's default greys: 0.05 at the bottom, flat ground 0.38, white at the top.</summary>
    public static Gradient DefaultGradient()
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.05f, 0.05f, 0.05f), 0f),
                new GradientColorKey(new Color(0.38f, 0.38f, 0.38f), 0.5f),
                new GradientColorKey(Color.white, 1f),
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    public void CopySettingsFrom(MapTunerPreset other)
    {
        if (other == null) return;

        toggleKey         = other.toggleKey;
        fadeSpeed         = other.fadeSpeed;
        padding           = other.padding;
        resolution        = other.resolution;
        heightGradient    = CopyGradient(other.heightGradient);
        cutColour         = other.cutColour;
        riverPathColour    = other.riverPathColour;
        riverPathThickness = other.riverPathThickness;
        poolColour         = other.poolColour;
        poolSize           = other.poolSize;
        maxZoom            = other.maxZoom;
        zoomStep           = other.zoomStep;
        pointerSize      = other.pointerSize;
        pointerColour     = other.pointerColour;
        pointerEdgeColour = other.pointerEdgeColour;
        pointerEdgeWidth  = other.pointerEdgeWidth;
    }

    public static Gradient CopyGradient(Gradient from)
    {
        if (from == null) return DefaultGradient();
        var g = new Gradient { mode = from.mode };
        g.SetKeys(from.colorKeys, from.alphaKeys);
        return g;
    }

    /// <summary>Everything the drawn textures are made from, so the map knows when to redraw them.</summary>
    public int DrawnFingerprint()
    {
        unchecked
        {
            int h = 17;
            h = h * 31 + resolution;
            h = h * 31 + cutColour.GetHashCode();
            h = h * 31 + pointerColour.GetHashCode();
            h = h * 31 + pointerEdgeColour.GetHashCode();
            h = h * 31 + pointerEdgeWidth.GetHashCode();
            if (heightGradient != null)
            {
                h = h * 31 + (int)heightGradient.mode;
                foreach (var k in heightGradient.colorKeys) h = h * 31 + k.color.GetHashCode() * 7 + k.time.GetHashCode();
            }
            return h;
        }
    }

    // ── Live (the Map Tuner's working copy) ──

    private static MapTunerPreset _liveFor, _liveValues;
    private static MapTunerPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(MapTunerPreset preset, MapTunerPreset values)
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
    /// The values a map wearing <paramref name="preset"/> uses: the tuner's working copy while it is
    /// live for that preset, else the preset, else the defaults.
    /// </summary>
    public static MapTunerPreset Resolve(MapTunerPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<MapTunerPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
