using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The names of a generated mesh's bits, kept inside the mesh's own asset so the Level Select
/// designer overlay can write them on the piece when it is selected — see <see cref="PartLabels"/>.
/// Also the names of the presets the piece was built from (its tower preset, outpost preset…),
/// for the overlay's "Preset:" line, and the presets themselves, for the Scene view's right-click
/// Edit Preset.
/// Written by the designer each time the mesh is generated; nothing else writes it.
/// </summary>
public class GeneratedPartLabelSet : ScriptableObject
{
    public List<PartLabel> labels = new List<PartLabel>();
    public List<string>    presets = new List<string>();
    public List<ScriptableObject> presetAssets = new List<ScriptableObject>();
}
