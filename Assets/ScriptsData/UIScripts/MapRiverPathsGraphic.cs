using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// The river paths on the level select Tab map (<see cref="LevelSelectMapUI"/>): one band per
/// designer path, following its nodes, as wide as the river's channel at each point times the
/// Map Tuner's Thickness. Laid over its rect (the map), in the canvas way up.
///
/// Built by the map, not added by hand.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class MapRiverPathsGraphic : MaskableGraphic
{
    // Each path: world XZ points and the channel's half width at each, in world units.
    private readonly List<List<Vector2>> _points = new();
    private readonly List<List<float>>   _halves = new();
    private Rect  _worldRect;
    private float _thickness = 1f;

    /// <summary>Hands over the paths to draw; the band is redrawn.</summary>
    public void SetPaths(List<List<Vector2>> points, List<List<float>> halves, Rect worldRect)
    {
        _points.Clear(); _points.AddRange(points);
        _halves.Clear(); _halves.AddRange(halves);
        _worldRect = worldRect;
        SetVerticesDirty();
    }

    public void SetThickness(float thickness)
    {
        if (Mathf.Approximately(thickness, _thickness)) return;
        _thickness = thickness;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_worldRect.width <= 0f || _worldRect.height <= 0f) return;

        Rect    r     = rectTransform.rect;
        float   scale = r.width / _worldRect.width;   // map pixels per world unit (the map keeps the world's shape)
        Color32 col   = color;

        // The canvas way up: screen right is world -X, screen up is world -Z.
        Vector2 ToMap(Vector2 xz) => new Vector2(
            r.xMin + (_worldRect.xMax - xz.x) / _worldRect.width  * r.width,
            r.yMin + (_worldRect.yMax - xz.y) / _worldRect.height * r.height);

        for (int p = 0; p < _points.Count; p++)
        {
            var pts = _points[p];
            var hw  = _halves[p];
            int n   = pts.Count;
            if (n < 2) continue;

            int start = vh.currentVertCount;
            for (int i = 0; i < n; i++)
            {
                Vector2 here = ToMap(pts[i]);
                Vector2 inDir  = i > 0     ? (here - ToMap(pts[i - 1])).normalized : Vector2.zero;
                Vector2 outDir = i < n - 1 ? (ToMap(pts[i + 1]) - here).normalized : Vector2.zero;
                Vector2 dir    = (inDir + outDir);
                if (dir.sqrMagnitude < 1e-8f) dir = outDir.sqrMagnitude > 0f ? outDir : inDir;
                dir.Normalize();

                Vector2 side  = new Vector2(-dir.y, dir.x);
                // Mitred at a bend so the band keeps its width, capped so a sharp turn doesn't spike.
                float   mitre = 1f;
                if (inDir.sqrMagnitude > 0f && outDir.sqrMagnitude > 0f)
                    mitre = Mathf.Min(1f / Mathf.Max(Vector2.Dot(side, new Vector2(-inDir.y, inDir.x)), 0.25f), 4f);

                float half = hw[i] * _thickness * scale * mitre;
                vh.AddVert(here + side * half, col, Vector2.zero);
                vh.AddVert(here - side * half, col, Vector2.zero);
            }

            for (int i = 0; i < n - 1; i++)
            {
                int a = start + i * 2;
                vh.AddTriangle(a, a + 1, a + 3);
                vh.AddTriangle(a, a + 3, a + 2);
            }
        }
    }
}
