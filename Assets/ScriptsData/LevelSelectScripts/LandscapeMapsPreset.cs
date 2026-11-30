using UnityEngine;

/// <summary>
/// One world's painted landscape: the base height, rocky noise and texture maps together. Painted in
/// the Landscape Maps Tuner, straight onto the tiles in the Scene view, which edits a working copy and only
/// writes here on Save. Kept in the river presets folder with the other world presets.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select Landscape Maps Preset")]
public class LandscapeMapsPreset : ScriptableObject
{
    public LandscapeMaps maps = new LandscapeMaps();
}
