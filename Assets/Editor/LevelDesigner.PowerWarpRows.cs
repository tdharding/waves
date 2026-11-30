using System.Collections.Generic;
using UnityEditor;

#if UNITY_EDITOR

/// <summary>
/// The Level Designer's rows for the core Power Warp list (TowerCoreModule): every
/// lollipop a picked piece builds through a preset, ticked in that piece's own panel.
///
///   a structure wearing a Freestanding Structure preset ... its Lollipop top, or its Outpost top's tower
///   a rim node wearing a Rim Node preset .................. each side's Lollipop Tower
///   a lake island ......................................... every Structure point's lollipop, named as in its Angel Perches
///
/// The tick and its Power Warp Preset are the placement's own fields, as before — never saved into a preset.
/// </summary>
public partial class LevelDesigner
{
    protected override void CollectPowerWarpRows(object piece, List<PowerWarpRow> rows)
    {
        switch (piece)
        {
            case LevelSelectDesignerData.DesignerStructure s:
                AddStructurePowerWarpRow(s, null, rows, () => RebuildStructure(s));
                break;

            case LevelSelectDesignerData.DesignerRimNode rim:
                AddRimNodePowerWarpRows(rim, rows);
                break;

            case LevelSelectDesignerData.DesignerLakeIsland island:
                AddIslandPowerWarpRows(island, rows);
                break;
        }
    }

    // A structure's one lollipop, if it has one: its Lollipop top, or the tower on its Outpost top.
    private void AddStructurePowerWarpRow(LevelSelectDesignerData.DesignerStructure s, string label,
                                          List<PowerWarpRow> rows, System.Action rebuild)
    {
        if (s == null) return;
        bool outpost = HasOutpostTop(s);
        bool lollipop = s.top == LevelSelectDesignerData.StructureTop.Lollipop;
        if (!lollipop && !(outpost && s.outpost != null &&
                           s.outpost.towerKind != LevelSelectDesignerData.TowerKind.Turret))
            return;

        label ??= outpost ? "Outpost Tower" : "Lollipop (Top)";
        string key = StructureObjectName(s.structureId);
        rows.Add(new PowerWarpRow(label, key,
                                  outpost ? s.outpost.towerPowerWarpEffect : s.towerPowerWarpEffect,
                                  outpost ? s.outpost.towerPowerWarpPreset : s.towerPowerWarpPreset, (on, preset) =>
        {
            bool tickChanged = on != (outpost ? s.outpost.towerPowerWarpEffect : s.towerPowerWarpEffect);
            Undo.RecordObject(_data, "Edit Power Warp Effect");
            if (outpost) { s.outpost.towerPowerWarpEffect = on; s.outpost.towerPowerWarpPreset = preset; }
            else         { s.towerPowerWarpEffect         = on; s.towerPowerWarpPreset         = preset; }
            MarkDirty();
            // The tower is built into the structure's mesh, so its mask is built with it: a rebuild.
            // A new preset alone goes straight onto the built tower.
            if (tickChanged) RebuildAfterEdit(s, rebuild);
            else             ApplyPowerWarpLive(key, on, preset);
        }));
    }

    // A rim node's Lollipop Towers, a side each.
    private void AddRimNodePowerWarpRows(LevelSelectDesignerData.DesignerRimNode rim, List<PowerWarpRow> rows)
    {
        foreach (int side in RimSides(rim.side))
        {
            var t = rim.ToppingOn(side);
            if (t.OnTop != LevelSelectDesignerData.RimNodeTopper.LollipopTower) continue;

            string label = rim.side != LevelSelectDesignerData.RimNodeSide.Both ? "Lollipop Tower"
                         : side < 0 ? "Lollipop Tower (Left)" : "Lollipop Tower (Right)";
            int at = side;
            string key = RimNodeTowerName(rim.nodeId, at);
            rows.Add(new PowerWarpRow(label, key, t.towerPowerWarpEffect, t.towerPowerWarpPreset, (on, preset) =>
            {
                Undo.RecordObject(_data, "Edit Power Warp Effect");
                var w = rim.ToppingOn(at);
                bool tickChanged = on != w.towerPowerWarpEffect;
                w.towerPowerWarpEffect = on;
                w.towerPowerWarpPreset = preset;
                rim.SetToppingOn(at, w);
                MarkDirty();
                ApplyPowerWarpLive(key, on, preset);
                // Ticked lollipops wear the Power Warp Lollipops stone, baked: a rebuild.
                string nodeId = rim.nodeId;
                if (tickChanged) RebuildAfterEdit("RimNode:" + nodeId, () => RebuildRimNodesAt(nodeId));
            }));
        }
    }

    // An island's Structure points, each standing one structure, named as in its Angel Perches list.
    private void AddIslandPowerWarpRows(LevelSelectDesignerData.DesignerLakeIsland island, List<PowerWarpRow> rows)
    {
        var points = IslandSettings(island).points;
        if (points == null) return;

        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            if (p == null || string.IsNullOrEmpty(p.id) || p.kind != LakeIsland.PieceKind.Structure) continue;
            if (!(PointPiece(island, p.id) is LevelSelectDesignerData.DesignerStructure s)) continue;

            string name = p.preset != null && PointPresetType(p.kind).IsInstanceOfType(p.preset) ? p.preset.name : "default";
            AddStructurePowerWarpRow(s, $"Point {i + 1}   {p.kind} — {name}", rows, () => RebuildIslandPointPiece(s));
        }
    }
}

#endif
