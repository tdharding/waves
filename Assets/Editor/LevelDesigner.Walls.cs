using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Walls: plain slabs standing out of the water, drawn node by node — the Grid Designer's spline
/// walls brought over, but built as ONE mesh along the nodes rather than a tile every few
/// centimetres. In the river material, with a mesh collider of the same shape.
///
/// The wall tool itself — map, panel and building — is the designers' shared one
/// (DesignerCore/WallCoreModule.cs), so the Interior Designer's walls are the same tool.
/// This file is what Level Select gives it: its walls, the frame they're built in (from the rim
/// top, Canvas World Y, down to the Drop), where they're parented, and its own bits — Wall mode,
/// the Seam Clean Up spots (SeamCleanUp partial) and the one-off opening-height conversion.
/// </summary>
public partial class LevelDesigner
{
    private const string WallsParent = "WALLS";

    // ─────────────────────────────────────────────
    // FOR THE SHARED WALL TOOL
    // ─────────────────────────────────────────────

    protected override System.Collections.Generic.List<LevelSelectDesignerData.DesignerWall> DesignerWalls => _data?.walls;

    // Where the rivers' rim top is, in the world. Walls are built from it, the same as pipes.
    protected override float WallRimTopY   => _data.canvasWorldY;
    protected override float WallWaterY    => -_data.WaterSurfaceDrop;
    protected override float WallBaseDepth => _data.RunDepth;

    protected override string WallOpeningsFrom => "the baseline (Canvas World Y) — the Drop never moves it";

    protected override GameObject FindWallsParent() => GameObject.Find(WallsParent);

    protected override bool WallPanelShown => _mode == DesignerMode.Wall || _mode == DesignerMode.Select;

    // ─────────────────────────────────────────────
    // LEVEL SELECT'S OWN
    // ─────────────────────────────────────────────

    /// <summary>
    /// Older data measured archway and porthole heights up from the wall's base, so changing the
    /// Drop moved them. Turns them to up from the baseline, once, at the Drop the data has now —
    /// every opening stays exactly where it was. Left unsaved, so Save keeps it.
    /// </summary>
    private void ConvertWallOpeningsToBaseline()
    {
        if (_data == null || _data.wallOpeningsFromBaseline) return;
        _data.wallOpeningsFromBaseline = true;

        float drop = _data.RunDepth;
        bool  any  = false;
        foreach (var wall in _data.walls)
        {
            if (wall == null) continue;
            foreach (var n in wall.nodes)
            {
                n.archHeight     -= drop;
                n.portholeHeight -= drop;
                any = true;
            }
        }

        if (any)
        {
            hasUnsavedChanges = true;
            _consoleStatusMsg = "Wall archway and porthole heights now measure from the baseline (Canvas World Y) — Save to keep.";
        }
    }

    /// <summary>
    /// Keeps every wall's Seam Clean Up spots on their own nodes as nodes are added and deleted —
    /// see <see cref="LevelSelectDesignerData.DesignerWall.SyncSpotNodes"/>. Spots from before
    /// node ids are tied to the node at their place the first time round, before any edit.
    /// </summary>
    private void SyncWallSpotNodes()
    {
        if (_data == null) return;
        foreach (var wall in _data.walls) wall?.SyncSpotNodes();
    }
}

#endif
