using System;
using UnityEngine;

/// <summary>
/// A freestanding structure's settings as one — the part a Freestanding Structure preset saves:
/// its shape and size, what stands on top (and the tower, turret or outpost preset it wears),
/// Occlusion and Fog Repeller. Where it stands, its Turn, its angel perch (her talk and events
/// are the map's own) and its Texture Scale Override stay with each structure.
/// </summary>
[Serializable]
public class FreestandingStructureSettings
{
    [Tooltip("A rectangular block, or a round column.")]
    public LevelSelectDesignerData.StructureShape shape = LevelSelectDesignerData.StructureShape.RoundColumn;

    [Tooltip("The block's size along its own x.")]
    [Min(0.01f)] public float width = 0.8f;

    [Tooltip("The block's size along its own z.")]
    [Min(0.01f)] public float depth = 0.8f;

    [Tooltip("The round column's radius.")]
    [Min(0.01f)] public float radius = 0.4f;

    [Tooltip("How far its top stands above the ground under its centre.")]
    [Min(0f)] public float height = 0.6f;

    [Tooltip("What stands on top.")]
    public LevelSelectDesignerData.StructureTop top = LevelSelectDesignerData.StructureTop.Lollipop;

    [Tooltip("The lollipop tower on top, when Top is Lollipop.")]
    public LollipopTower tower = new LollipopTower();

    [Tooltip("The tower preset the lollipop is built from. None: the lollipop kept here.")]
    public LollipopTowerPreset towerPreset;

    [Tooltip("The turret on top, when Top is Turret.")]
    public TurretTower turret = new TurretTower();

    [Tooltip("The turret preset the turret is built from. None: the turret kept here.")]
    public TurretTowerPreset turretPreset;

    [Tooltip("Scales the tower or turret on top.")]
    [Min(0.001f)] public float towerScale = 1f;

    [Tooltip("The outpost on top, when Top is Outpost — its size is always the structure's.")]
    public LevelSelectDesignerData.DesignerOutpost outpost = new LevelSelectDesignerData.DesignerOutpost();

    [Tooltip("Fades it when it stands between the camera and the boat.")]
    public bool occlusion;
    public OcclusionStyle occlusionStyle;

    [Tooltip("Pushes fog away from it, with the FogMap's Rock numbers.")]
    public bool fogRepel = true;
    [Tooltip("Uses Fog Repel Radius instead of the structure's own size.")]
    public bool fogRepelOverride;
    [Tooltip("The radius fog is held off from, when Override Radius is ticked.")]
    [Min(0f)] public float fogRepelRadius = 0.5f;

    public FreestandingStructureSettings Clone()
    {
        var c = (FreestandingStructureSettings)MemberwiseClone();
        c.tower   = tower?.Clone();
        c.turret  = turret?.Clone();
        c.outpost = outpost?.Clone();
        return c;
    }

    /// <summary>The structure's own settings, as a copy — nothing is shared with it.</summary>
    public static FreestandingStructureSettings Of(LevelSelectDesignerData.DesignerStructure s) => new FreestandingStructureSettings
    {
        shape            = s.shape,
        width            = s.width,
        depth            = s.depth,
        radius           = s.radius,
        height           = s.height,
        top              = s.top,
        tower            = s.tower?.Clone(),
        towerPreset      = s.towerPreset,
        turret           = s.turret?.Clone(),
        turretPreset     = s.turretPreset,
        towerScale       = s.towerScale,
        outpost          = s.outpost?.Clone(),
        occlusion        = s.occlusion,
        occlusionStyle   = s.occlusionStyle,
        fogRepel         = s.fogRepel,
        fogRepelOverride = s.fogRepelOverride,
        fogRepelRadius   = s.fogRepelRadius,
    };

    /// <summary>Puts these settings on the structure, as copies. Where it stands, its Turn, perch and Texture Scale Override are left.</summary>
    public void ApplyTo(LevelSelectDesignerData.DesignerStructure s)
    {
        s.shape            = shape;
        s.width            = width;
        s.depth            = depth;
        s.radius           = radius;
        s.height           = height;
        s.top              = top;
        s.tower            = tower?.Clone() ?? new LollipopTower();
        s.towerPreset      = towerPreset;
        s.turret           = turret?.Clone() ?? new TurretTower();
        s.turretPreset     = turretPreset;
        s.towerScale       = towerScale;
        s.outpost          = outpost?.Clone() ?? new LevelSelectDesignerData.DesignerOutpost();
        s.occlusion        = occlusion;
        s.occlusionStyle   = occlusionStyle;
        s.fogRepel         = fogRepel;
        s.fogRepelOverride = fogRepelOverride;
        s.fogRepelRadius   = fogRepelRadius;
    }

    /// <summary>
    /// A copy with every size multiplied by <paramref name="k"/> — the body, the tower or turret on
    /// top (through its Placement Scale), and an outpost top's walls, columns, opening, slope,
    /// portholes and carvings. A lake island's placement point stands its structure this way.
    /// </summary>
    public FreestandingStructureSettings Scaled(float k)
    {
        var c = Clone();
        if (Mathf.Approximately(k, 1f)) return c;

        c.width          *= k;
        c.depth          *= k;
        c.radius         *= k;
        c.height         *= k;
        c.towerScale     *= k;
        c.fogRepelRadius *= k;

        var o = c.outpost;
        if (o != null)
        {
            o.wallThickness *= k;
            o.wallHeight    *= k;
            o.towerOffset   *= k;
            o.columnHeight  *= k;
            o.columnRadius  *= k;
            o.towerScale    *= k;
            o.openingWidth  *= k;
            o.openingOffset *= k;
            o.landingLength *= k;
            o.slopeLength   *= k;
            o.slopeWidth    *= k;
            if (o.portholes != null)
                foreach (var h in o.portholes)
                    if (h != null) { h.radius *= k; h.height *= k; h.offsetAlong *= k; h.boreDepth *= k; }
            if (o.carvings != null)
                foreach (var cv in o.carvings)
                    if (cv != null) { cv.scale *= k; cv.height *= k; cv.offsetAlong *= k; }
        }
        return c;
    }
}

/// <summary>
/// A freestanding structure's settings, saved so they can be put on another structure from the
/// dropdown in the Level Designer, or stood on a lake island by its preset's
/// placement points. Linked: editing it changes every structure using it.
///
/// The one named "Default FreestandingStructure" is what an island's Structure point with no preset stands.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Freestanding Structure Preset")]
public class FreestandingStructurePreset : ScriptableObject
{
    public FreestandingStructureSettings structure = new FreestandingStructureSettings();

    /// <summary>Takes the settings, as a copy — nothing is shared with them.</summary>
    public void CopyFrom(FreestandingStructureSettings source)
        => structure = (source ?? new FreestandingStructureSettings()).Clone();

    /// <summary>The preset's settings as a fresh copy — nothing is shared with it.</summary>
    public FreestandingStructureSettings Build() => (structure ?? new FreestandingStructureSettings()).Clone();
}
