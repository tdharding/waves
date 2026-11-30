using UnityEngine;

/// <summary>
/// The world's Distant Fade Planes — see <see cref="DistantFadeSettings"/>. Its own preset rather
/// than a part of the structure or landscape preset because it belongs to neither: everything
/// wearing the DistantFadePlane subgraph shares it. Kept in the river presets folder, held by the
/// Level Select Designer and pushed by <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select Distant Fade Preset")]
public class LevelSelectDistantFadePreset : ScriptableObject
{
    // The two planes (each with its own Gradient Map), the rising gradient and the sky.
    public DistantFadeSettings distantFade = new DistantFadeSettings();
}
