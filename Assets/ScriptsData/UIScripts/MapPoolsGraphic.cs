using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

/// <summary>
/// The pools on the level select Tab map (<see cref="LevelSelectMapUI"/>): one filled disc per
/// designer pool, its pool's own water radius times the Map Tuner's Pool Size. Laid over its rect
/// (the map), in the canvas way up.
///
/// Built by the map, not added by hand.
/// </summary>
[RequireComponent(typeof(CanvasRenderer))]
public class MapPoolsGraphic : MaskableGraphic
{
    private const int Segments = 48;

    private readonly List<Vector2> _centres = new();   // world XZ
    private readonly List<float>   _radii   = new();   // world units
    private Rect  _worldRect;
    private float _size = 1f;

    /// <summary>Hands over the pools to draw; the discs are redrawn.</summary>
    public void SetPools(List<Vector2> centres, List<float> radii, Rect worldRect)
    {
        _centres.Clear(); _centres.AddRange(centres);
        _radii.Clear();   _radii.AddRange(radii);
        _worldRect = worldRect;
        SetVerticesDirty();
    }

    public void SetSize(float size)
    {
        if (Mathf.Approximately(size, _size)) return;
        _size = size;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (_worldRect.width <= 0f || _worldRect.height <= 0f) return;

        Rect    r     = rectTransform.rect;
        float   scale = r.width / _worldRect.width;   // map pixels per world unit
        Color32 col   = color;

        for (int p = 0; p < _centres.Count; p++)
        {
            // The canvas way up: screen right is world -X, screen up is world -Z.
            Vector2 c = new Vector2(
                r.xMin + (_worldRect.xMax - _centres[p].x) / _worldRect.width  * r.width,
                r.yMin + (_worldRect.yMax - _centres[p].y) / _worldRect.height * r.height);
            float radius = _radii[p] * _size * scale;
            if (radius <= 0f) continue;

            int centre = vh.currentVertCount;
            vh.AddVert(c, col, Vector2.zero);
            for (int s = 0; s < Segments; s++)
            {
                float a = s * Mathf.PI * 2f / Segments;
                vh.AddVert(c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, col, Vector2.zero);
            }
            for (int s = 0; s < Segments; s++)
                vh.AddTriangle(centre, centre + 1 + s, centre + 1 + (s + 1) % Segments);
        }
    }
}
