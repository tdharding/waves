using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Several river nodes picked at once in Select mode.
///
/// Shift+click a node to add it, Shift+click a picked node to take it away. Dragging any picked
/// node moves them all by one offset. Each node moves as it would on its own: lead-ins, compass
/// entrances and in-between nodes stay where their owner puts them, and an arena's other doors
/// stay on its ring. The node clicked last is the one the left panel shows (_selectedNodeId).
/// </summary>
public partial class LevelSelectDesignerWindow
{
    // The picked nodes and their drag — the designers' shared group picking (DesignerCore/PickedGroup.cs).
    private readonly PickedGroup        _nodeGroup     = new();
    private readonly GroupDrag<Vector3> _nodeGroupDrag = new();   // each picked node's position at the start

    private List<string> _multiNodeIds        => _nodeGroup.Ids;
    private bool         _isDraggingNodeGroup => _nodeGroupDrag.IsDragging;

    /// The group only counts while the node the left panel shows is still one of it — anything
    /// that picks something else clears _selectedNodeId, and so drops the group with it.
    private bool NodeGroupActive
        => _mode == DesignerMode.Select && _multiNodeIds.Count > 1 &&
           _selectedNodeId != null && _multiNodeIds.Contains(_selectedNodeId);

    private bool IsNodeMultiSelected(string nodeId)
        => NodeGroupActive && _multiNodeIds.Contains(nodeId);

    /// Shift+click on a node. Returns the node the left panel should now show (null when the
    /// last picked node was taken away).
    private string ToggleNodeInGroup(string nodeId)
    {
        // Starting fresh: keep the node already picked alone, if there is one.
        if (!NodeGroupActive)
        {
            _nodeGroup.Clear();
            if (_selectedNodeId != null && _selectedNodeId != nodeId) _multiNodeIds.Add(_selectedNodeId);
        }

        // Taken away: the panel shows the one picked before it, or nothing.
        return _nodeGroup.Toggle(nodeId) ? nodeId : _nodeGroup.Last;
    }

    /// A plain click: a node already in the group keeps the group (so it can be dragged);
    /// any other node starts again on its own.
    private void PickNodeAlone(string nodeId)
    {
        if (IsNodeMultiSelected(nodeId)) return;
        _multiNodeIds.Clear();
        _multiNodeIds.Add(nodeId);
    }

    /// Notes where every picked node starts. Returns false when there is no group to drag.
    private bool BeginNodeGroupDrag(Vector2 mouse)
    {
        _nodeGroupDrag.End();
        if (!NodeGroupActive) return false;

        // The group drag is on even when none of its nodes can move, so the click still counts as one.
        _nodeGroupDrag.Begin(CanvasToWorld2D(mouse));
        foreach (string id in _multiNodeIds)
        {
            if (IsLockedNode(id) || IsPlacedInBetween(id) || FindArenaForSecondaryNode(id) != null) continue;
            var node = _data.nodes.Find(n => n.id == id);
            if (node != null) _nodeGroupDrag.Add(id, node.worldPosition);
        }
        return true;
    }

    private void DragNodeGroup(Vector2 mouse)
    {
        if (_nodeGroupDrag.Count == 0) return;

        Vector2 offset = _nodeGroupDrag.Offset(CanvasToWorld2D(mouse), _data, "Move Nodes");
        var     delta  = new Vector3(offset.x, 0f, offset.y);
        foreach (var node in _data.nodes)
            if (_nodeGroupDrag.TryGetStart(node.id, out Vector3 start))
                node.worldPosition = start + delta;
        SyncInBetweenNodes();

        MarkDirty();
        Repaint();
    }

    private void EndNodeGroupDrag() => _nodeGroupDrag.End();
}

#endif
