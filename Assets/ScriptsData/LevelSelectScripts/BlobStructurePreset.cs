using UnityEngine;

/// <summary>
/// A BlobStructure's settings — the hill, its thickness and its list of holes — saved so they
/// can be put on another blob from the dropdown in the Level Select Designer. Where it stands, its
/// turn and its Placement Scale are not part of it; those stay with each placement.
///
/// The one named "Default BlobStructure" is what every newly placed blob starts as.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Blob Structure Preset")]
public class BlobStructurePreset : ScriptableObject
{
    public BlobStructure blob = BlobStructure.CodeDefault();

    /// <summary>Takes the blob's settings, as a copy — nothing is shared with it.</summary>
    public void CopyFrom(BlobStructure source) => blob = (source ?? BlobStructure.CodeDefault()).Clone();

    /// <summary>The preset's settings as a fresh blob — nothing is shared with it.</summary>
    public BlobStructure Build() => (blob ?? BlobStructure.CodeDefault()).Clone();
}
