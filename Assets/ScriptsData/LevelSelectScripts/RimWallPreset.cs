using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A rim wall's settings as one — the part a rim wall preset saves: its thickness, the material
/// it is drawn in, how it fades, and its portholes and carvings. Where it stands (Side), how high
/// it stands (Height) and Run to End of River stay with each node, as a wall's Height stays with
/// each wall.
/// </summary>
[System.Serializable]
public class RimWallSettings
{
    [Tooltip("How much of the rim's width it takes, in the middle of the rim — 1 is the whole rim.")]
    [Range(0.05f, 1f)] public float thickness = 1f;

    [Tooltip("The material the wall is drawn in. None: the river material (on a pool, the pool's own).")]
    public Material materialOverride;

    [Tooltip("Fades the wall when it stands between the camera and the boat — even on the river the " +
             "boat is sailing.")]
    public bool occlusion;

    [Tooltip("How it fades with Occlusion on: Whole Object fades all of it, Screen Circle only a soft " +
             "circle round the boat on screen.")]
    public OcclusionStyle occlusionStyle;

    [Tooltip("Round holes cut straight across the wall's thickness.")]
    public List<LevelSelectDesignerData.DesignerRimWallPorthole> portholes = new();

    [Tooltip("Carvings from the Wall Carving Library on the wall's faces.")]
    public List<LevelSelectDesignerData.DesignerRimWallCarving> carvings = new();

    public RimWallSettings Clone()
    {
        var copy = (RimWallSettings)MemberwiseClone();
        copy.portholes = ClonePortholes(portholes);
        copy.carvings  = CloneCarvings(carvings);
        return copy;
    }

    public static List<LevelSelectDesignerData.DesignerRimWallPorthole> ClonePortholes(
        List<LevelSelectDesignerData.DesignerRimWallPorthole> list)
    {
        var copy = new List<LevelSelectDesignerData.DesignerRimWallPorthole>();
        if (list != null) foreach (var h in list) if (h != null) copy.Add(h.Clone());
        return copy;
    }

    public static List<LevelSelectDesignerData.DesignerRimWallCarving> CloneCarvings(
        List<LevelSelectDesignerData.DesignerRimWallCarving> list)
    {
        var copy = new List<LevelSelectDesignerData.DesignerRimWallCarving>();
        if (list != null) foreach (var c in list) if (c != null) copy.Add(c.Clone());
        return copy;
    }

    /// <summary>A river node's rim wall settings, as a copy — nothing is shared with it.</summary>
    public static RimWallSettings Of(LevelSelectDesignerData.DesignerRimWall wall) => new RimWallSettings
    {
        thickness        = wall.thickness,
        materialOverride = wall.materialOverride,
        occlusion        = wall.occlusion,
        occlusionStyle   = wall.occlusionStyle,
        portholes        = ClonePortholes(wall.portholes),
        carvings         = CloneCarvings(wall.carvings),
    };

    /// <summary>A pool's rim wall settings, as a copy — nothing is shared with it.</summary>
    public static RimWallSettings Of(LevelSelectDesignerData.PoolRimWall wall) => new RimWallSettings
    {
        thickness        = wall.thickness,
        materialOverride = wall.materialOverride,
        occlusion        = wall.occlusion,
        occlusionStyle   = wall.occlusionStyle,
        portholes        = ClonePortholes(wall.portholes),
        carvings         = CloneCarvings(wall.carvings),
    };

    /// <summary>Puts these settings on a river node's rim wall, as a copy.</summary>
    public void ApplyTo(LevelSelectDesignerData.DesignerRimWall wall)
    {
        wall.thickness        = thickness;
        wall.materialOverride = materialOverride;
        wall.occlusion        = occlusion;
        wall.occlusionStyle   = occlusionStyle;
        wall.portholes        = ClonePortholes(portholes);
        wall.carvings         = CloneCarvings(carvings);
    }

    /// <summary>Puts these settings on a pool's rim wall, as a copy.</summary>
    public void ApplyTo(LevelSelectDesignerData.PoolRimWall wall)
    {
        wall.thickness        = thickness;
        wall.materialOverride = materialOverride;
        wall.occlusion        = occlusion;
        wall.occlusionStyle   = occlusionStyle;
        wall.portholes        = ClonePortholes(portholes);
        wall.carvings         = CloneCarvings(carvings);
    }
}

/// <summary>
/// A rim wall's thickness, material, occlusion, portholes and carvings, saved so they can be put
/// on any river node's or pool's rim wall from the dropdown in the Level Designer. Rim walls
/// linked to it change with it.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Rim Wall Preset")]
public class RimWallPreset : ScriptableObject
{
    public RimWallSettings rimWall = new RimWallSettings();

    /// <summary>Takes the settings, as a copy — nothing is shared with them.</summary>
    public void CopyFrom(RimWallSettings source) => rimWall = (source ?? new RimWallSettings()).Clone();

    /// <summary>The preset's settings as a fresh copy — nothing is shared with it.</summary>
    public RimWallSettings Build() => (rimWall ?? new RimWallSettings()).Clone();
}
