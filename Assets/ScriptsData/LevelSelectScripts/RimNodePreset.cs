using UnityEngine;

/// <summary>
/// A rim node's settings saved so they can be put on another rim node from the Rim Node panel in
/// the Level Designer — side, shape, sizes, what stands on top and every screen
/// setting (size, depth, interact prompt and reach, shows, fade, screen camera, gate puzzle preset).
///
/// Left out, so they stay with the node they are set on: which poster a screen shows, and which
/// pool's gate a gate puzzle opens. That way one screen preset can be reused with a different
/// poster on each node.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Rim Node Preset", fileName = "RimNodePreset")]
public class RimNodePreset : ScriptableObject
{
    public LevelSelectDesignerData.DesignerRimNode rimNode = new LevelSelectDesignerData.DesignerRimNode();

    /// <summary>Takes a rim node's settings, as a copy, without its node, posters or gates.</summary>
    public void CopyFrom(LevelSelectDesignerData.DesignerRimNode source)
    {
        var copy = (source ?? new LevelSelectDesignerData.DesignerRimNode()).Clone();
        copy.nodeId = null;
        copy.preset = null;
        copy.opensGate = "";
        if (copy.interact != null) copy.interact.posterName = "";
        if (copy.bothLeft != null)
        {
            copy.bothLeft.opensGate = "";
            if (copy.bothLeft.interact != null) copy.bothLeft.interact.posterName = "";
        }
        rimNode = copy;
    }

    /// <summary>
    /// Puts the preset's settings on <paramref name="target"/>, keeping its node, the poster each
    /// side shows and the gate each side opens.
    /// </summary>
    public void ApplyTo(LevelSelectDesignerData.DesignerRimNode target)
    {
        if (target == null) return;

        string nodeId      = target.nodeId;
        string rightPoster = target.interact?.posterName;
        string leftPoster  = target.bothLeft?.interact?.posterName;
        string rightGate   = target.opensGate;
        string leftGate    = target.bothLeft?.opensGate;
        bool   rightWarp   = target.towerPowerWarpEffect;            // Power Warp: the node's own, not the preset's
        bool   leftWarp    = target.bothLeft != null && target.bothLeft.towerPowerWarpEffect;
        var    rightWarpPreset = target.towerPowerWarpPreset;           // and its Power Warp Preset
        var    leftWarpPreset  = target.bothLeft?.towerPowerWarpPreset;

        var from = (rimNode ?? new LevelSelectDesignerData.DesignerRimNode()).Clone();
        from.nodeId    = nodeId;
        from.preset    = this;
        from.opensGate = rightGate ?? "";
        from.interact ??= new LevelSelectDesignerData.DesignerInteract();
        from.interact.posterName = rightPoster;
        from.bothLeft ??= new LevelSelectDesignerData.RimNodeTopping();
        from.bothLeft.opensGate = leftGate ?? "";
        from.bothLeft.interact ??= new LevelSelectDesignerData.DesignerInteract();
        from.bothLeft.interact.posterName = leftPoster;
        from.towerPowerWarpEffect          = rightWarp;
        from.bothLeft.towerPowerWarpEffect = leftWarp;
        from.towerPowerWarpPreset          = rightWarpPreset;
        from.bothLeft.towerPowerWarpPreset = leftWarpPreset;

        target.CopyFrom(from);
    }
}
