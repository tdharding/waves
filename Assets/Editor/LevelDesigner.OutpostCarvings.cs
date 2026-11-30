using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Outpost carvings — normal maps from the Wall Carving Library on an installation outpost's
/// outside faces (see <see cref="LevelSelectDesignerData.DesignerOutpostCarving"/>): the face
/// toward the river, the back, or either end, up from the rim top, across the face and sized by
/// Scale. Kept in the outpost preset, like its portholes.
///
/// Nothing about them is in the block's mesh: the block is handed them (<see cref="WallCarvings"/>,
/// the same component a wall chunk carries) and the stone shader draws them. A block is one
/// renderer, so it draws <see cref="WallCarvings.MaxPerChunk"/> at most.
/// </summary>
public partial class LevelDesigner
{
    /// <summary>
    /// Gives one bank's block the carvings in its settings, placed on its faces in the world.
    /// Called after the block is built and placed, so its transform is where it stands.
    /// </summary>
    private void ApplyOutpostCarvings(LevelSelectDesignerData.DesignerOutpost s, GameObject block, Vector3 forward)
    {
        if (block == null) return;

        CarvingCore.HandOut(block, OutpostCarvingPlacements(s, block.transform, forward), undo: true,
                            "Edit Outpost Carving", out int dropped);

        if (dropped > 0)
            _consoleStatusMsg = $"{block.name}: {dropped} carving(s) left off — an outpost can draw " +
                                $"{WallCarvings.MaxPerChunk} at most.";
    }

    /// <summary>
    /// The carvings that are on and named, where they sit in the world. Worked out in the block's
    /// own frame — x along the river, z away from it from the river face (0) to the back (depth),
    /// y up from the rim top — then carried out by its transform.
    /// </summary>
    private static List<WallCarvings.Placed> OutpostCarvingPlacements(LevelSelectDesignerData.DesignerOutpost s,
                                                                      Transform block, Vector3 forward)
    {
        var list = new List<WallCarvings.Placed>();
        if (s?.carvings == null) return list;

        float hw = Mathf.Max(0.005f, s.width) * 0.5f;
        float d  = Mathf.Max(0.01f, s.depth);
        // The mesh's x runs one way on the right bank and the other on the left — the same bank
        // correction as the portholes' offset.
        float along = Vector3.Dot(block.right, forward) >= 0f ? 1f : -1f;
        // Drawn in from the face no further than the wall round the top is thick, so the wall's
        // inside faces, which look the same way, are left alone.
        float deep  = s.wallThickness > 0f ? s.wallThickness * 0.9f : Mathf.Min(hw, d) * 0.25f;

        foreach (var c in s.carvings)
        {
            if (c == null || !c.enabled || string.IsNullOrEmpty(c.carvingName)) continue;

            Vector3 centre, facing;
            switch (c.face)
            {
                case LevelSelectDesignerData.OutpostCarvingFace.BackFace:
                    centre = new Vector3(c.offsetAlong * along, c.height, d);
                    facing = Vector3.forward;
                    break;
                case LevelSelectDesignerData.OutpostCarvingFace.UpstreamEnd:
                case LevelSelectDesignerData.OutpostCarvingFace.DownstreamEnd:
                    float end = c.face == LevelSelectDesignerData.OutpostCarvingFace.DownstreamEnd ? along : -along;
                    centre = new Vector3(hw * end, c.height, d * 0.5f + c.offsetAlong);
                    facing = new Vector3(end, 0f, 0f);
                    break;
                default:
                    centre = new Vector3(c.offsetAlong * along, c.height, 0f);
                    facing = Vector3.back;
                    break;
            }

            list.Add(CarvingCore.Place(c.carvingName, block.TransformPoint(centre), block.TransformDirection(facing),
                                       c.scale, deep, c.strength, c.rotation));
        }
        return list;
    }
}

#endif
