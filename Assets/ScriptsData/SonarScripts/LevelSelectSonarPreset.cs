using UnityEngine;

/// <summary>
/// The level select sonar (<see cref="LevelSelectSonar"/>): the key that opens it, and the circle
/// round the boat inside which the river water goes see-through. Tuned in Tools > Level Design >
/// Sonar Tuner and put on the boat's LevelSelectSonar by the Level Designer's Sonar Preset row.
///
/// Stage one: the surface reveal only. The grid lines on the geometry under the water come later,
/// in this same preset.
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save. With no preset, the sonar uses these defaults.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Sonar Preset", fileName = "SonarPreset")]
public class LevelSelectSonarPreset : ScriptableObject
{
    [Header("Key")]
    [Tooltip("Press to open the sonar; press again to close it.")]
    public KeyCode sonarKey = KeyCode.S;

    [Header("Reveal")]
    [Tooltip("How far from the boat the see-through circle reaches once fully open, in world units. " +
             "It is measured flat, so it is the same circle on every river, pool and lake it reaches.")]
    [Min(0f)] public float radius = 0.5f;
    [Tooltip("How wide the circle's rim is, in world units, inside Radius: the water is fully see-through " +
             "out to Radius minus this, and back to normal at Radius. 0 = a hard edge.")]
    [Min(0f)] public float edgeWidth = 0.1f;

    [Header("Timing")]
    [Tooltip("Seconds the circle takes to grow from nothing to Radius. 0 = opens at once.")]
    [Min(0f)] public float openTime = 1f;
    [Tooltip("Seconds the circle takes to shrink from Radius back to nothing. 0 = closes at once.")]
    [Min(0f)] public float closeTime = 1f;

    [Header("Depth")]
    [Tooltip("Colours what is seen under the water inside the circle by how deep it lies below the surface: " +
             "left end = at the surface, right end = Max Depth and deeper. Alpha = how much the colour covers " +
             "the view there (0 = the plain view underneath).")]
    public Gradient depthGradient = DefaultDepthGradient();
    [Tooltip("How far below the surface, in world units, the Depth Gradient's right end sits.")]
    [Min(0.0001f)] public float maxDepth = 0.1f;

    // Black to white, all at alpha 0: no colour until it is tuned.
    private static Gradient DefaultDepthGradient()
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    public void CopySettingsFrom(LevelSelectSonarPreset other)
    {
        if (other == null) return;

        sonarKey  = other.sonarKey;
        radius    = other.radius;
        edgeWidth = other.edgeWidth;
        openTime  = other.openTime;
        closeTime = other.closeTime;
        maxDepth  = other.maxDepth;

        var g = new Gradient();
        if (other.depthGradient != null)
        {
            g.mode = other.depthGradient.mode;
            g.SetKeys(other.depthGradient.colorKeys, other.depthGradient.alphaKeys);
        }
        depthGradient = g;
    }

    // ── Live (the Sonar Tuner's working copy) ──

    private static LevelSelectSonarPreset _liveFor, _liveValues;
    private static LevelSelectSonarPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(LevelSelectSonarPreset preset, LevelSelectSonarPreset values)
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
    /// The values a sonar wearing <paramref name="preset"/> uses: the tuner's working copy while it
    /// is live for that preset, else the preset, else the defaults.
    /// </summary>
    public static LevelSelectSonarPreset Resolve(LevelSelectSonarPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<LevelSelectSonarPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
