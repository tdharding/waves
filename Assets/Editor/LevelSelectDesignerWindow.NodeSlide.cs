using System.Linq;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;

#if UNITY_EDITOR

/// <summary>
/// Alt+drag a river node in Select mode to slide it along its river instead of moving it freely.
///
/// The run's curve is taken as it stands when the drag starts, and the node follows the point on
/// that curve nearest the mouse — so the bends stay where they were rather than picking up a
/// wobble. Height comes from the curve too. The node can't pass the nodes either side of it.
///
/// One node only. Ends, junctions, pools, lead-ins, in-between nodes and an arena's other doors
/// don't slide — Alt+click just picks them.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    private bool   _isSlidingNode;
    private bool   _nodeSlideRecorded;
    private Spline _nodeSlideSpline;
    private float  _nodeSlideTMin, _nodeSlideTMax;

    /// Keeps the node a little clear of its neighbours, as a fraction of each curve between knots.
    private const float NodeSlideEndGap = 0.05f;

    /// Alt+click on a node. Picks it on its own and returns true when it can slide.
    private bool BeginNodeSlide(string nodeId)
    {
        _isSlidingNode   = false;
        _nodeSlideSpline = null;

        _multiNodeIds.Clear();
        _multiNodeIds.Add(nodeId);

        if (IsLockedNode(nodeId) || IsPlacedInBetween(nodeId) || FindArenaForSecondaryNode(nodeId) != null) return false;
        if (_data.PoolAt(nodeId) != null) return false;
        if (_data.paths.Count(p => p.nodeIds.Contains(nodeId)) != 1) return false;

        var path = _data.paths.Find(p => p.nodeIds.Contains(nodeId));
        int i    = path.nodeIds.IndexOf(nodeId);
        if (i <= 0 || i >= path.nodeIds.Count - 1) return false;

        var positions = path.nodeIds.Select(id => (float3)WorldPosOfNode(id)).ToList();
        _nodeSlideSpline = SplineSplitUtility.BuildSplineFromPositions(positions, TangentMode.AutoSmooth);
        StraightenHeights(_nodeSlideSpline, path.angularHeights);

        _nodeSlideTMin = _nodeSlideSpline.CurveToSplineT(i - 1 + NodeSlideEndGap);
        _nodeSlideTMax = _nodeSlideSpline.CurveToSplineT(i + 1 - NodeSlideEndGap);

        _nodeSlideRecorded = false;
        _isSlidingNode     = true;
        return true;
    }

    /// <param name="target">Where the node would sit on the canvas if it followed the mouse.</param>
    private void DragNodeSlide(Vector2 target)
    {
        var node = _data.nodes.Find(n => n.id == _draggingNodeId);
        if (node == null || _nodeSlideSpline == null) return;

        // Coarse pass over the span, then a fine pass round the best sample.
        const int steps = 120;
        float span  = _nodeSlideTMax - _nodeSlideTMin;
        float bestT = NearestSlideT(target, _nodeSlideTMin, _nodeSlideTMax, steps);
        float step  = span / steps;
        bestT       = NearestSlideT(target, Mathf.Max(_nodeSlideTMin, bestT - step),
                                            Mathf.Min(_nodeSlideTMax, bestT + step), 20);

        if (!_nodeSlideRecorded)
        {
            Undo.RecordObject(_data, "Slide Node");
            _nodeSlideRecorded = true;
        }

        node.worldPosition = (Vector3)_nodeSlideSpline.EvaluatePosition(bestT);
        SyncInBetweenNodes();
        MarkDirty();
        Repaint();
    }

    private float NearestSlideT(Vector2 target, float from, float to, int steps)
    {
        float bestT = from, bestD = float.MaxValue;
        for (int s = 0; s <= steps; s++)
        {
            float t = Mathf.Lerp(from, to, s / (float)steps);
            float d = (WorldToCanvas((Vector3)_nodeSlideSpline.EvaluatePosition(t)) - target).sqrMagnitude;
            if (d < bestD) { bestD = d; bestT = t; }
        }
        return bestT;
    }

    private void EndNodeSlide()
    {
        _isSlidingNode   = false;
        _nodeSlideSpline = null;
        _draggingNodeId  = null;
    }
}

#endif
