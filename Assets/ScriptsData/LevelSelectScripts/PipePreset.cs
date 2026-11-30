using UnityEngine;

/// <summary>
/// A pipe's settings as one — its height, thicknesses, ring and whether it is a Soul Juice Pipe —
/// the part a pipe preset saves. Each node's own height, thickness, hub and socket link stay on
/// the pipe, as do Occlusion and where it runs.
/// </summary>
[System.Serializable]
public class PipeSettings
{
    [Tooltip("How far the pipe's centre line stands above the ground under each node that doesn't " +
             "override it. Below 0 sinks it.")]
    public float height = 0.5f;

    [Tooltip("Ticked, Height counts up from the ground under each node, so the pipe rises and falls " +
             "with the landscape. Unticked, Height counts up from the flat water surface everywhere, so " +
             "the pipe runs level and can go straight through hills and mountains.")]
    public bool followLandscape = true;

    [Tooltip("Tick so the nodes over the water (ground under them below the water surface) stand " +
             "Height Above Water above the flat water surface, not Height above the ground. Nodes " +
             "over land keep Height. Only counts while Follow Landscape is ticked.")]
    public bool useHeightAboveWater;

    [Tooltip("How far the pipe's centre line stands above the flat water surface at each node over " +
             "the water, when Use Height Above Water is ticked.")]
    public float heightAboveWater = 0.5f;

    [Tooltip("The pipe's thickness, across the outside. The bends are rounded to match it.")]
    [Min(0.01f)] public float pipeThickness = 0.2f;

    [Tooltip("Thickness of the pipe's wall — the hollow is what is left inside it.")]
    [Min(0f)] public float wallThickness = 0.03f;

    [Tooltip("Thickness of each support stem. Each ring is as long as this.")]
    [Min(0.005f)] public float supportThickness = 0.06f;

    [Tooltip("How far each ring stands out beyond the pipe.")]
    [Min(0f)] public float ringOverhang = 0.02f;

    [Tooltip("A Soul Juice Pipe: its stone takes the Soul Juice Pipes Designation in the NomKabar " +
             "Structure Material Tuner instead of the Pipes one.")]
    public bool soulJuicePipe;

    public PipeSettings Clone() => (PipeSettings)MemberwiseClone();

    /// <summary>The pipe's own settings, as a copy — nothing is shared with it.</summary>
    public static PipeSettings Of(LevelSelectDesignerData.DesignerPipe pipe) => new PipeSettings
    {
        height              = pipe.height,
        followLandscape     = pipe.followLandscape,
        useHeightAboveWater = pipe.useHeightAboveWater,
        heightAboveWater    = pipe.heightAboveWater,
        pipeThickness       = pipe.pipeThickness,
        wallThickness       = pipe.wallThickness,
        supportThickness    = pipe.supportThickness,
        ringOverhang        = pipe.ringOverhang,
        soulJuicePipe       = pipe.soulJuicePipe,
    };

    /// <summary>Puts these settings on the pipe — nothing is shared with it.</summary>
    public void ApplyTo(LevelSelectDesignerData.DesignerPipe pipe)
    {
        pipe.height              = height;
        pipe.followLandscape     = followLandscape;
        pipe.useHeightAboveWater = useHeightAboveWater;
        pipe.heightAboveWater    = heightAboveWater;
        pipe.pipeThickness       = pipeThickness;
        pipe.wallThickness       = wallThickness;
        pipe.supportThickness    = supportThickness;
        pipe.ringOverhang        = ringOverhang;
        pipe.soulJuicePipe       = soulJuicePipe;
    }
}

/// <summary>
/// A pipe's settings, saved so they can be put on another pipe from the Pipe Preset row in the
/// designer. Pipes linked to it change with it.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Pipe Preset")]
public class PipePreset : ScriptableObject
{
    public PipeSettings pipe = new PipeSettings();

    /// <summary>Takes the settings, as a copy — nothing is shared with them.</summary>
    public void CopyFrom(PipeSettings source) => pipe = (source ?? new PipeSettings()).Clone();

    /// <summary>The preset's settings as a fresh copy — nothing is shared with it.</summary>
    public PipeSettings Build() => (pipe ?? new PipeSettings()).Clone();
}
