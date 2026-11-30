using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Walls: the designers' shared wall tool (DesignerCore/WallCoreModule.cs) — the same map,
/// panel and building as the Level Select Designer's walls, with the same data, so a change to
/// the tool reaches both.
///
/// Add ▸ Walls draws them: click empty water to start one and keep clicking to lay its nodes;
/// Enter, Esc or a double-click finishes it. Drag a node to move it (Alt+drag slides it along the
/// wall), right-click one to delete it. Edits rebuild the wall in the interior's scene straight
/// away, through Lock Generate like Level Select's.
///
/// This file is what the interior gives the tool: its walls, their frame (heights up from the
/// water, the stone down the Depth Below Water), where they're built (INTERIOR/WALLS), and its own
/// Outer Wall tick — the wall the water is sized to.
///
/// Pipes the same way: the designers' shared pipe tool (DesignerCore/PipeCoreModule.cs),
/// built in the walls' frame under INTERIOR/PIPES. Add ▸ Pipes draws them; Pipe Select (under the
/// Select button's arrow) picks and moves whole pipes.
/// </summary>
public partial class InternalEnvironmentDesigner
{
    // ─────────────────────────────────────────────
    // FOR THE SHARED WALL TOOL
    // ─────────────────────────────────────────────

    protected override List<LevelSelectDesignerData.DesignerWall> DesignerWalls => _data != null ? _data.walls : null;

    // Built from the water: heights up from it, openings up from it, the stone down the Depth Below Water.
    protected override float WallRimTopY   => _data.waterlineY;
    protected override float WallWaterY    => 0f;
    protected override float WallBaseDepth => _data.depthBelowWater;

    protected override string WallOpeningsFrom => "the water";

    protected override GameObject FindWallsParent()
    {
        var root = GameObject.Find(RootName);
        var walls = root != null ? root.transform.Find(WallsChild) : null;
        return walls != null ? walls.gameObject : null;
    }

    // Only into the interior's own scene — never a Level Select world or another interior's.
    protected override bool CanBuildWallsLive => _data != null && LinkedSceneIsOpen;

    /// <summary>A new wall at the interior's sizes. The first wall drawn is the outer wall.</summary>
    protected override LevelSelectDesignerData.DesignerWall NewWall()
    {
        var wall = base.NewWall();
        wall.height    = 2f;
        wall.thickness = 0.5f;
        if (WallById(_data.outerWallId) == null) _data.outerWallId = wall.wallId;
        return wall;
    }

    /// <summary>Outer Wall — the interior's own row, at the top of the wall's panel.</summary>
    protected override void DrawWallExtraRows(LevelSelectDesignerData.DesignerWall wall)
    {
        bool isOuter = _data.outerWallId == wall.wallId;
        bool on = EditorGUILayout.Toggle(
            new GUIContent("Outer Wall", "The water is sized to this wall: the wave plane covers it and the water " +
                                         "is masked just outside it. Only one wall is the outer wall."),
            isOuter);
        if (on == isOuter) return;

        Undo.RecordObject(_data, "Outer Wall");
        _data.outerWallId = on ? wall.wallId : "";
        MarkDirty();
    }

    // The panel follows the shared tools' picking: a wall picked in the Select tool or the Walls
    // tool is the one the wall panel shows. What's picked with it is the Select tool's own.
    protected override void SelectWall(string wallId, int node)
    {
        if (wallId != null)
        {
            _selPiece = Piece.Wall; _selId = wallId; _selNode = node;
            SyncPipeSelection();
        }
        else if (_selPiece == Piece.Wall)
        {
            _selPiece = Piece.None; _selId = null; _selNode = -1;
        }
        base.SelectWall(wallId, node);
    }

    // ─────────────────────────────────────────────
    // FOR THE SHARED PIPE TOOL
    // ─────────────────────────────────────────────

    protected override List<LevelSelectDesignerData.DesignerPipe> DesignerPipes => _data != null ? _data.pipes : null;

    protected override GameObject FindPipesParent()
    {
        var root  = GameObject.Find(RootName);
        var pipes = root != null ? root.transform.Find(PipesChild) : null;
        return pipes != null ? pipes.gameObject : null;
    }

    // A pipe node clicked in the Select tool drops into the Pipes tool, so its tools are to hand.
    protected override void UsePipeTool() => SetTool(Tool.Pipes);

    // The panel follows the shared pipe tool's picking the same way as the walls'.
    protected override void SelectPipe(string pipeId, int node, int support)
    {
        if (pipeId != null)
        {
            _selPiece = Piece.Pipe; _selId = pipeId; _selNode = node;
            SyncWallSelection();
        }
        else if (_selPiece == Piece.Pipe)
        {
            _selPiece = Piece.None; _selId = null; _selNode = -1;
        }
        base.SelectPipe(pipeId, node, support);
    }

    // ─────────────────────────────────────────────
    // THE WATER
    // ─────────────────────────────────────────────

    /// <summary>
    /// The water as the outer wall sets it: centred in the wall, masked just outside it, and a
    /// square wave plane as wide as that circle — the tightest square that leaves no gap at the wall.
    /// </summary>
    private bool WaterFromOuterWall(out Vector2 centre, out float width, out float radius)
    {
        centre = Vector2.zero; width = 0f; radius = 0f;
        var wall = _data?.OuterWall;
        if (wall == null) return false;

        var lines = WallLines(wall);
        bool any = false;
        Vector2 min = default, max = default;
        foreach (var line in lines)
            foreach (var p in line.points)
            {
                var q = new Vector2(p.x, p.z);
                if (!any) { min = max = q; any = true; }
                else { min = Vector2.Min(min, q); max = Vector2.Max(max, q); }
            }
        if (!any) return false;

        centre = (min + max) * 0.5f;
        foreach (var line in lines)
            foreach (var p in line.points)
                radius = Mathf.Max(radius, Vector2.Distance(centre, new Vector2(p.x, p.z)));
        radius += wall.thickness * 0.5f;
        width   = radius * 2f;
        return true;
    }

    // ─────────────────────────────────────────────
    // PRESET EDITS
    // ─────────────────────────────────────────────

    /// <summary>A wall or tower preset was edited in the Preset Editor: the walls using it take it again and rebuild.</summary>
    private void OnPresetEdited(ScriptableObject preset)
    {
        if (_data == null || preset == null) return;

        Undo.RecordObject(_data, "Edit Preset");
        var rebuilds = new Dictionary<object, System.Action>();
        TakeWallPresets(preset, rebuilds);
        TakePipePresets(preset, rebuilds);   // DesignerCore/PipeCoreModule.cs
        RunPresetRebuilds(rebuilds);
    }
}

#endif
