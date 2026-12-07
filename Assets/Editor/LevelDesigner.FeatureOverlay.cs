using System.Collections.Generic;
using System.Text;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The Level Designer's own Designer Overlay lines (see FeatureOverlayCoreModule.cs):
/// a selected river node's carving, outlined on the run's outer wall where the stone shader draws it.
/// Read off the runs as they were last built, as the carving itself is.
/// </summary>
public partial class LevelDesigner
{
    // The selected river nodes — the one the panel shows and any picked — that carry a carving.
    private List<string> OverlayCarvingNodes()
    {
        var ids = new List<string>();
        if (_data == null) return ids;

        void Add(string id)
        {
            if (!string.IsNullOrEmpty(id) && !ids.Contains(id) && RiverCarvingOn(id) != null) ids.Add(id);
        }

        Add(_selectedNodeId);
        foreach (string id in PickedIds(NodeKindName)) Add(id);
        return ids;
    }

    protected override void AddOwnFeatureOverlay(List<Vector3[]> lines)
    {
        // The selected river node's or pool's rim wall: portholes and carvings (LevelDesigner.RimWallPresets.cs).
        AddRimWallFeatureOverlay(lines);

        var ids = OverlayCarvingNodes();
        if (ids.Count == 0) return;

        var library = CarvingCore.Library(make: false);
        foreach (var record in FindObjectsByType<RiverRunMesh>())
        {
            if (record == null || record.pathNodes == null) continue;
            foreach (string id in ids)
            {
                if (!record.pathNodes.Exists(p => p != null && p.nodeId == id)) continue;
                foreach (var placed in RunCarvingPlacements(record, id))
                    lines.Add(CarvingOutline(placed, library));
            }
        }
    }

    protected override void AddOwnFeatureOverlaySignature(StringBuilder sb)
    {
        AddRimWallOverlaySignature(sb);
        foreach (string id in OverlayCarvingNodes())
            sb.Append(id).Append('|').Append(JsonUtility.ToJson(_data.RiverCarvingAt(id))).Append('|');
    }
}

#endif
