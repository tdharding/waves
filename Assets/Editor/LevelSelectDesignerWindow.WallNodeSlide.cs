using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Alt+drag a wall node (Select or Wall mode) to slide it along its wall instead of moving it
/// freely — the wall counterpart of <see cref="BeginNodeSlide"/>.
///
/// The wall's line from the node before to the node after is taken as it stands when the drag
/// starts (curved or straight, as each stretch is built), and the node follows the point on it
/// nearest the mouse. It can't pass the nodes either side of it.
///
/// One node only. An open wall's end nodes and a node beside a gap don't slide — Alt+click just
/// picks them and drags them as usual.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    /// The line the wall node is sliding along, flat world XZ; null when it is dragged freely.
    private List<Vector2> _wallSlideLine;

    /// Points along each stretch of the line taken for a slide.
    private const int WallSlideSteps = 64;

    /// Called on every wall node pick: sets up a slide when Alt is held and the node can slide.
    private void BeginWallNodeSlide(Event e, LevelSelectDesignerData.DesignerWall wall, int i)
    {
        _wallSlideLine = null;
        if (!e.alt || e.shift || wall == null) return;

        int  n      = wall.nodes.Count;
        bool middle = wall.closed ? n >= 3 : i > 0 && i < n - 1;
        if (!middle || i < 0 || i >= n) return;

        int prev = (i - 1 + n) % n;
        if (wall.nodes[prev].gapToNext || wall.nodes[i].gapToNext) return;

        var line = new List<Vector2>();
        AddWallSlideStretch(wall, prev, line, NodeSlideEndGap, 1f);
        AddWallSlideStretch(wall, i,    line, 0f, 1f - NodeSlideEndGap);
        _wallSlideLine = line;
    }

    /// The stretch from node <paramref name="a"/> on to the next, between <paramref name="from"/>
    /// and <paramref name="to"/> along it — the same curve <see cref="WallMesh.CentreLines"/> builds.
    private static void AddWallSlideStretch(LevelSelectDesignerData.DesignerWall wall, int a,
                                            List<Vector2> line, float from, float to)
    {
        var  nodes  = wall.nodes;
        int  n      = nodes.Count;
        int  b      = (a + 1) % n;
        bool closed = wall.closed;
        int  before = closed ? (a - 1 + n) % n : Mathf.Max(a - 1, 0);
        int  after  = closed ? (b + 1) % n     : Mathf.Min(b + 1, n - 1);

        for (int step = 0; step <= WallSlideSteps; step++)
        {
            float t = Mathf.Lerp(from, to, step / (float)WallSlideSteps);
            line.Add(nodes[a].curvedToNext
                ? WallSlideCatmullRom(nodes[before].positionXZ, nodes[a].positionXZ,
                                      nodes[b].positionXZ, nodes[after].positionXZ, t)
                : Vector2.Lerp(nodes[a].positionXZ, nodes[b].positionXZ, t));
        }
    }

    private static Vector2 WallSlideCatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                       (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    /// Where a dragged wall node goes for the mouse at <paramref name="canvas"/> (less the drag
    /// offset): on the slide line when sliding, else straight under the mouse.
    private Vector2 WallNodeDragTo(Vector2 canvas)
    {
        if (_wallSlideLine == null || _wallSlideLine.Count < 2) return CanvasToWorld2D(canvas);

        Vector2 best  = _wallSlideLine[0];
        float   bestD = float.MaxValue;
        for (int k = 0; k < _wallSlideLine.Count - 1; k++)
        {
            Vector2 wa = _wallSlideLine[k], wb = _wallSlideLine[k + 1];
            Vector2 ca = (Vector2)WorldToCanvas(new Vector3(wa.x, 0f, wa.y));
            Vector2 cb = (Vector2)WorldToCanvas(new Vector3(wb.x, 0f, wb.y));

            Vector2 seg = cb - ca;
            float   len = seg.sqrMagnitude;
            float   t   = len > 1e-8f ? Mathf.Clamp01(Vector2.Dot(canvas - ca, seg) / len) : 0f;
            float   d   = (ca + seg * t - canvas).sqrMagnitude;
            if (d < bestD) { bestD = d; best = Vector2.Lerp(wa, wb, t); }
        }
        return best;
    }
}

#endif
