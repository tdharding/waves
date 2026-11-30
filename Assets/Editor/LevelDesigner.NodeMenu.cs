using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Rivers on the designers' right-click menu (DesignerCore/NodeMenuCoreModule.cs):
///
///   on a river node:  Add Node Before · Add Node After · Split River Here (each river through it
///                     in its own submenu when several meet), Make Junction Here · Join Rivers
///                     Here where rivers meet, Delete Node, and in River Select Paste River Here
///   on a river line:  Add Node Here, where it was clicked
///
/// Answers in the Select tools and the Draw tool.
/// </summary>
public partial class LevelDesigner
{
    protected override bool AddOwnNodeMenuItems(GenericMenu menu, Vector2 canvas, bool lines)
    {
        if (_data == null) return false;
        return lines ? AddRiverLineMenuItems(menu, canvas) : AddRiverNodeCanvasMenuItems(menu, canvas);
    }

    private bool AddRiverNodeCanvasMenuItems(GenericMenu menu, Vector2 canvas)
    {
        string nodeId = FindNodeAtCanvas(canvas);
        if (nodeId == null) return false;
        var rivers = _data.paths.FindAll(p => p != null && p.nodeIds.Contains(nodeId));
        if (rivers.Count == 0) return false;

        foreach (var river in rivers)
        {
            string prefix = rivers.Count > 1 ? $"{RiverMenuName(river)}/" : "";
            AddRiverNodeMenuItems(menu, river, river.nodeIds.IndexOf(nodeId), prefix);
        }
        AddRiverMeetingMenuItems(menu, rivers[0], nodeId);

        menu.AddSeparator("");
        string whyNot = IsLeadInNode(nodeId) && !IsLeadInAtRiverEnd(nodeId) ? "lead-in" : null;
        NodeMenuItem(menu, "Delete Node", whyNot, () =>
        {
            if (_data.nodes.Exists(n => n.id == nodeId)) RiverNodeSelectKind().Delete(nodeId);
        });

        // River Select: stand the copied river on this node.
        if (_mode == DesignerMode.RiverSelect)
        {
            menu.AddSeparator("");
            string why = WhyCannotPasteRiverAt(nodeId);
            string label = why == null ? $"Paste River Here — {s_riverCopy.label}" : "Paste River Here";
            NodeMenuItem(menu, label.Replace('/', '∕'), why?.Replace('/', '∕'), () => { PasteRivers(nodeId); Repaint(); });
        }
        return true;
    }

    private bool AddRiverLineMenuItems(GenericMenu menu, Vector2 canvas)
    {
        var (pathId, seg) = FindPathAndSegmentAtCanvas(canvas);
        var path = pathId != null ? _data.paths.Find(p => p.pathId == pathId) : null;
        if (path == null || seg < 0 || seg + 1 >= path.nodeIds.Count) return false;

        string whyNot = CanInsertNodeAt(path, seg + 1) ? null : "lead-in";
        NodeMenuItem(menu, "Add Node Here", whyNot, () => AddRiverNodeOnLine(pathId, seg, canvas));
        return true;
    }

    /// <summary>A waypoint on the river's line between nodes <paramref name="seg"/> and the next, where it was clicked.</summary>
    private void AddRiverNodeOnLine(string pathId, int seg, Vector2 canvas)
    {
        var path = _data != null ? _data.paths.Find(p => p.pathId == pathId) : null;
        if (path == null || seg < 0 || seg + 1 >= path.nodeIds.Count || !CanInsertNodeAt(path, seg + 1)) return;

        string  aId = path.nodeIds[seg], bId = path.nodeIds[seg + 1];
        Vector3 a   = _data.NodeWorldPosition(aId);
        Vector3 b   = _data.NodeWorldPosition(bId);
        Vector2 ca  = WorldToCanvas(a), cb = WorldToCanvas(b), ab = cb - ca;
        float   t   = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp(Vector2.Dot(canvas - ca, ab) / ab.sqrMagnitude, 0.01f, 0.99f) : 0.5f;

        Undo.RecordObject(_data, "Add Node");
        var added = AddNode(Vector3.Lerp(a, b, t), LevelSelectDesignerData.NodeType.Waypoint);
        InsertNodeBetween(path, aId, bId, added);
        SelectNodeInList(added.id);
        MarkDirty();
        Repaint();
    }

    // A river's name as a submenu heading — a slash would open another submenu.
    private static string RiverMenuName(LevelSelectDesignerData.DesignerPath river) =>
        (string.IsNullOrEmpty(river.segmentId) ? "River" : river.segmentId).Replace('/', '∕');
}

#endif
