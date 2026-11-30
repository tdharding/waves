using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// River Select — the second tool under the Select button's arrow.
///
/// Click a river to pick it whole, Shift+click to add or take away more, and drag any picked river
/// to move every picked river together. The picking and dragging are the designers' shared Select
/// tool's (DesignerCore/SelectCoreModule.cs, with the River kind in the Select partial); this
/// file is River Select's left panel — the picked rivers, Merge Rivers, Copy / Paste and
/// Raise / Lower — and where a river's nodes start when it's dragged.
/// </summary>
public partial class LevelDesigner
{
    // The picked rivers, in the order picked.
    private List<string> _riverSelectIds => PickedIds(RiverKindName);

    private bool IsRiverSelected(string pathId)
        => _mode == DesignerMode.RiverSelect && IsPicked(RiverKindName, pathId);

    /// Where every node of a river starts, so a drag moves them by one offset — an arena's other
    /// doors too, since they stand round it and go wherever its own node goes.
    private object RiverDragStart(string pathId)
    {
        var path = _data.paths.Find(p => p.pathId == pathId);
        if (path == null) return null;

        var starts = new Dictionary<string, Vector3>();
        void Add(string nodeId)
        {
            if (string.IsNullOrEmpty(nodeId) || starts.ContainsKey(nodeId)) return;
            var node = _data.nodes.Find(n => n.id == nodeId);
            if (node != null) starts[nodeId] = node.worldPosition;
        }

        foreach (string nodeId in path.nodeIds) Add(nodeId);
        foreach (var arena in _data.arenas)
        {
            if (!starts.ContainsKey(arena.nodeId)) continue;
            foreach (var entrance in arena.secondaryEntrances) Add(entrance.nodeId);
        }
        return starts;
    }

    /// The left panel while River Select is on — just the picked rivers, nothing else.
    private void DrawRiverSelectList()
    {
        DrawMergeRiversPanel();

        var picked = _riverSelectIds;
        EditorGUILayout.Space(6);
        SelectionHeading($"Selected Rivers ({picked.Count})");
        DrawRiverCopyButtons();

        if (picked.Count == 0)
        {
            EditorGUILayout.LabelField("None — click a river on the canvas.", EditorStyles.miniLabel);
            ApplyPendingRiverPaste();
            return;
        }

        foreach (string pathId in picked)
        {
            var path = _data.paths.Find(p => p.pathId == pathId);
            if (path == null) continue;

            EditorGUILayout.BeginHorizontal();
            Rect swatch = GUILayoutUtility.GetRect(10f, 10f, GUILayout.Width(10f), GUILayout.Height(16f));
            if (Event.current.type == EventType.Repaint)
                EditorGUI.DrawRect(new Rect(swatch.x, swatch.y + 3f, 10f, 10f), path.editorColor);
            EditorGUILayout.LabelField(PathDisplayName(path));
            EditorGUILayout.EndHorizontal();
        }

        DrawRiverHeightOffset();
        ApplyPendingRiverPaste();
    }

    // Each picked node's height when these rivers were picked, so Raise / Lower reads as one
    // offset from there. Retaken whenever the picked rivers change.
    private readonly Dictionary<string, float> _riverHeightStart = new();
    private string _riverHeightPicked;

    /// <summary>
    /// Raise / Lower — moves every node of the picked rivers up or down by one amount, so each
    /// keeps its slopes. A node another, unpicked river also runs through stays where it is.
    /// Lead-ins and in-between nodes aren't moved here; they follow the nodes they hang off.
    /// Like a node's own height, it reaches the scene on the next Generate.
    /// </summary>
    private void DrawRiverHeightOffset()
    {
        var    rivers = _riverSelectIds;
        string picked = string.Join("|", rivers);
        if (picked != _riverHeightPicked)
        {
            _riverHeightPicked = picked;
            _riverHeightStart.Clear();
            foreach (string pathId in rivers)
            {
                var path = _data.paths.Find(p => p.pathId == pathId);
                if (path == null) continue;
                foreach (string nodeId in path.nodeIds)
                {
                    if (_riverHeightStart.ContainsKey(nodeId)) continue;
                    if (IsLockedNode(nodeId) || IsPlacedInBetween(nodeId)) continue;
                    if (_data.paths.Exists(p => !rivers.Contains(p.pathId) && p.nodeIds.Contains(nodeId)))
                        continue;
                    var node = _data.nodes.Find(n => n.id == nodeId);
                    if (node != null) _riverHeightStart[nodeId] = node.worldPosition.y;
                }
            }
        }

        // The offset shown is how far the first picked node now stands from where it started.
        float offset = 0f;
        foreach (var start in _riverHeightStart)
        {
            var node = _data.nodes.Find(n => n.id == start.Key);
            if (node == null) continue;
            offset = node.worldPosition.y - start.Value;
            break;
        }

        EditorGUILayout.Space(6);
        EditorGUILayout.BeginHorizontal();
        EditorGUI.BeginChangeCheck();
        GUI.enabled = _riverHeightStart.Count > 0;
        float newOffset = EditorGUILayout.FloatField(
            new GUIContent("↔ Raise / Lower",
                "Drag left to lower every node of the picked rivers, right to raise them, all by the " +
                "same amount — measured from where they stood when picked. Nodes shared with a river " +
                "that isn't picked stay put. GENERATE shows it in the scene."),
            offset, GUILayout.MinWidth(60f));
        bool changed = EditorGUI.EndChangeCheck();
        GUI.enabled = true;
        EditorGUILayout.EndHorizontal();
        if (!changed) return;

        Undo.RecordObject(_data, rivers.Count > 1 ? "Raise / Lower Rivers" : "Raise / Lower River");
        foreach (var start in _riverHeightStart)
        {
            var node = _data.nodes.Find(n => n.id == start.Key);
            if (node == null) continue;
            node.worldPosition = new Vector3(node.worldPosition.x, start.Value + newOffset, node.worldPosition.z);
        }
        SyncInBetweenNodes();
        HoldNodeHeightEdit();

        MarkDirty();
        Repaint();
    }
}

#endif
