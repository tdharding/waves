using UnityEngine;

/// <summary>
/// A river archway's shape as one — its opening, pillars, stone above and corners — the part an
/// archway preset saves. Where the archway sits (Offset Along) and its Occlusion are not part of
/// it; those stay with each archway.
/// </summary>
[System.Serializable]
public class ArchwaySettings
{
    [Tooltip("How high the top of the opening is above the rim.")]
    [Min(0.01f)] public float archHeight = 0.3f;

    [Tooltip("How deep the archway is, along the river.")]
    [Min(0.005f)] public float thickness = 0.06f;

    [Tooltip("How far each pillar reaches out from the channel's edge, over the rim.")]
    [Min(0.005f)] public float pillarWidth = 0.06f;

    [Tooltip("How much stone stands above the top of the opening.")]
    [Min(0.005f)] public float archDepth = 0.05f;

    [Tooltip("Rounds off the archway's two top outer corners.")]
    public bool curvedCorners = false;

    [Tooltip("How far round each curved corner reaches — kept within the stone beside and " +
             "above the opening.")]
    [Min(0f)] public float cornerRadius = 0.04f;

    public ArchwaySettings Clone() => (ArchwaySettings)MemberwiseClone();

    /// <summary>The archway's own shape, as a copy — nothing is shared with it.</summary>
    public static ArchwaySettings Of(LevelSelectDesignerData.DesignerArchway archway) => new ArchwaySettings
    {
        archHeight    = archway.archHeight,
        thickness     = archway.thickness,
        pillarWidth   = archway.pillarWidth,
        archDepth     = archway.archDepth,
        curvedCorners = archway.curvedCorners,
        cornerRadius  = archway.cornerRadius,
    };

    /// <summary>Puts this shape on the archway.</summary>
    public void ApplyTo(LevelSelectDesignerData.DesignerArchway archway)
    {
        archway.archHeight    = archHeight;
        archway.thickness     = thickness;
        archway.pillarWidth   = pillarWidth;
        archway.archDepth     = archDepth;
        archway.curvedCorners = curvedCorners;
        archway.cornerRadius  = cornerRadius;
    }
}

/// <summary>
/// A river archway's shape, saved so it can be put on another archway from the dropdown in the
/// Level Select Designer. Archways linked to it change with it.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Archway Preset")]
public class ArchwayPreset : ScriptableObject
{
    public ArchwaySettings archway = new ArchwaySettings();

    /// <summary>Takes the settings, as a copy — nothing is shared with them.</summary>
    public void CopyFrom(ArchwaySettings source) => archway = (source ?? new ArchwaySettings()).Clone();

    /// <summary>The preset's settings as a fresh copy — nothing is shared with it.</summary>
    public ArchwaySettings Build() => (archway ?? new ArchwaySettings()).Clone();
}
