using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The ◎ button on a river, wall or pipe node: turns the Scene view to look at the node — same
/// angle and zoom, centred on it — and flashes a marker there for a moment so it can be found.
/// The button and the marker are the designers' shared core's (DesignerCore/DesignerWindow.Helpers.cs);
/// a wall node's place is the shared wall tool's (WallNodeWorld).
/// </summary>
public partial class LevelSelectDesignerWindow
{
    // Where each kind of node stands in the world.
    private Vector3 PipeNodeWorld(LevelSelectDesignerData.DesignerPipe pipe, int index)
    {
        var n = pipe.nodes[index];
        return new Vector3(n.positionXZ.x, PipeRimTopY - _data.WaterSurfaceDrop + pipe.HeightAt(index), n.positionXZ.y);
    }
}

#endif
