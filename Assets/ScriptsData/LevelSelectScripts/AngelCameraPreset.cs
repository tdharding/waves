using UnityEngine;

/// <summary>
/// The Angel View — the level select camera stood above the angel, looking down the line from her
/// to the boat (<see cref="LevelSelectCameraController"/>, its Angel View Key). Tuned in
/// Tools > Characters > Angel Camera Tuner and given to the controller's Angel Camera Preset slot.
///
/// The same arrangement as the other tuners' presets: while the tuner's Apply Live is on, its
/// working copy stands in for the preset it was loaded from (<see cref="Resolve"/>), and nothing
/// reaches the asset until Save. With no preset, the view uses these defaults.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Characters/Angel Camera Preset", fileName = "AngelCameraPreset")]
public class AngelCameraPreset : ScriptableObject
{
    [Header("Angel View")]
    [Tooltip("How far above the angel the camera sits, in world units. Negative sits below her.")]
    public float verticalOffset = 1f;

    [Tooltip("How far the camera sits to one side of the line from the angel to the boat, in world " +
             "units. Positive is to the right looking towards the boat, negative to the left.")]
    public float horizontalOffset = 0f;

    [Tooltip("Extra distance back along the line from the boat through the angel, in world units, so " +
             "the camera stands behind her and she is in the shot. 0 sits right at her.")]
    public float distanceBehind = 0f;

    [Tooltip("How long the camera takes to catch up with where it should be, in seconds, so it rides " +
             "out the angel's swoops instead of copying every one. 0 is locked to her.")]
    [Min(0f)] public float smoothing = 0f;

    public void CopySettingsFrom(AngelCameraPreset other)
    {
        if (other == null) return;

        verticalOffset   = other.verticalOffset;
        horizontalOffset = other.horizontalOffset;
        distanceBehind   = other.distanceBehind;
        smoothing        = other.smoothing;
    }

    // ── Live (the Angel Camera Tuner's working copy) ──

    private static AngelCameraPreset _liveFor, _liveValues;
    private static AngelCameraPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(AngelCameraPreset preset, AngelCameraPreset values)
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
    /// The values a camera wearing <paramref name="preset"/> uses: the tuner's working copy while it
    /// is live for that preset, else the preset, else the defaults.
    /// </summary>
    public static AngelCameraPreset Resolve(AngelCameraPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<AngelCameraPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
