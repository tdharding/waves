using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The shape of a lake and its islands, seen from above — shared by the mesh builder and the
/// designer's canvas, so what is drawn on the map is what gets built.
///
/// A lake's shoreline runs through every one of its nodes. Each node's Curve sets how it is
/// passed through: 0 a sharp corner (straight lines either side), 1 fully rounded (a smooth
/// curve through it, as a Catmull-Rom spline would take it).
///
/// An island is ground gathered round its nodes: every node reaches Scale out, the reaches
/// blending smoothly where they meet, with a wobble of Bank Noise on the shore. Inside, each node
/// raises a hill of its own Height.
/// </summary>
public static class LakeShape
{
    // ══════════════════════════════════════════════════════════════
    // OUTLINE
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The closed shoreline through <paramref name="nodes"/> (x, z), sampled about every
    /// <paramref name="spacing"/>, counter-clockwise seen from above. Every node is a sample
    /// exactly, so a sharp corner stays sharp. Empty under three nodes.
    /// </summary>
    public static List<Vector2> SampleOutline(IList<Vector2> nodes, IList<float> curves, float spacing)
    {
        var outline = new List<Vector2>();
        int n = nodes != null ? nodes.Count : 0;
        if (n < 3) return outline;

        spacing = Mathf.Max(spacing, 0.005f);

        // Counter-clockwise, so the inward normal is the left-hand one all the way round.
        var pts = new List<Vector2>(nodes);
        var cs  = new List<float>(n);
        for (int i = 0; i < n; i++) cs.Add(curves != null && i < curves.Count ? Mathf.Clamp01(curves[i]) : 1f);
        if (SignedArea(pts) < 0f) { pts.Reverse(); cs.Reverse(); }

        // A node's tangent: the line from the node before to the node after, scaled by its Curve.
        var tan = new Vector2[n];
        for (int i = 0; i < n; i++)
            tan[i] = (pts[(i + 1) % n] - pts[(i + n - 1) % n]) * 0.5f * cs[i];

        for (int i = 0; i < n; i++)
        {
            Vector2 p0 = pts[i], p3 = pts[(i + 1) % n];
            Vector2 p1 = p0 + tan[i] / 3f;
            Vector2 p2 = p3 - tan[(i + 1) % n] / 3f;

            // Walk the segment densely to measure it, then lay samples evenly along it.
            const int Dense = 48;
            var   arc  = new float[Dense + 1];
            var   pos  = new Vector2[Dense + 1];
            pos[0] = p0;
            for (int k = 1; k <= Dense; k++)
            {
                pos[k] = Bezier(p0, p1, p2, p3, (float)k / Dense);
                arc[k] = arc[k - 1] + Vector2.Distance(pos[k - 1], pos[k]);
            }

            float len   = arc[Dense];
            int   steps = Mathf.Max(1, Mathf.CeilToInt(len / spacing));
            outline.Add(p0);
            int at = 1;
            for (int s = 1; s < steps; s++)
            {
                float want = len * s / steps;
                while (at < Dense && arc[at] < want) at++;
                float span = arc[at] - arc[at - 1];
                float f    = span > 1e-9f ? (want - arc[at - 1]) / span : 0f;
                outline.Add(Vector2.Lerp(pos[at - 1], pos[at], f));
            }
        }

        // Points closer than a hair (two nodes on top of each other) would give a zero normal.
        for (int i = outline.Count - 1; i > 0 && outline.Count > 3; i--)
            if ((outline[i] - outline[i - 1]).sqrMagnitude < 1e-10f) outline.RemoveAt(i);
        return outline;
    }

    private static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        float u = 1f - t;
        return u * u * u * a + 3f * u * u * t * b + 3f * u * t * t * c + t * t * t * d;
    }

    public static float SignedArea(IList<Vector2> loop)
    {
        float area = 0f;
        for (int i = 0; i < loop.Count; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
            area += a.x * b.y - b.x * a.y;
        }
        return area * 0.5f;
    }

    /// <summary>Whether a point lies inside a closed outline (even-odd).</summary>
    public static bool Contains(IList<Vector2> loop, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
        {
            Vector2 a = loop[i], b = loop[j];
            if ((a.y > p.y) != (b.y > p.y) &&
                p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    /// <summary>How far a point is from a closed outline — always positive.</summary>
    public static float DistanceTo(IList<Vector2> loop, Vector2 p)
    {
        float best = float.MaxValue;
        for (int i = 0; i < loop.Count; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
            Vector2 ab = b - a;
            float   t  = ab.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            best = Mathf.Min(best, (a + ab * t - p).sqrMagnitude);
        }
        return Mathf.Sqrt(best);
    }

    /// <summary>How far inside a closed outline a point lies — negative outside.</summary>
    public static float DepthInside(IList<Vector2> loop, Vector2 p)
    {
        float d = DistanceTo(loop, p);
        return Contains(loop, p) ? d : -d;
    }

    /// <summary>The middle of a closed outline: the mean of its points.</summary>
    public static Vector2 Centre(IList<Vector2> loop)
    {
        Vector2 c = Vector2.zero;
        if (loop == null || loop.Count == 0) return c;
        foreach (var p in loop) c += p;
        return c / loop.Count;
    }

    // ══════════════════════════════════════════════════════════════
    // ISLANDS
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// One island, ready to be asked about — its nodes, their hills and its shore, all in the
    /// same flat space as the points it is asked about.
    /// </summary>
    public class Island
    {
        public Vector2[] nodes;
        public float[]   heights;
        public float     scale     = 1f;
        public float     bankNoise;
        public float     bankNoiseLength = 4f;
        public int       seed;

        /// <summary>How far the bank takes to go from the rim top down to the floor.</summary>
        public float     bank      = 0.5f;

        /// <summary>The lake's floor, below the rim top.</summary>
        public float     floorDepth = 0.3f;

        /// <summary>How much further down the lake's basin goes, below the floor — the island's
        /// ground carries on down to meet it.</summary>
        public float     basinDepth;

        /// <summary>
        /// How far inside the island's shore (its top edge, level with the rim) a point lies —
        /// negative out in the water.
        /// </summary>
        public float Inside(Vector2 p)
        {
            if (nodes == null || nodes.Length == 0) return float.MinValue;

            float k = Mathf.Max(0.001f, scale * 0.5f);
            float d = Vector2.Distance(p, nodes[0]) - scale;
            for (int i = 1; i < nodes.Length; i++)
                d = SmoothMin(d, Vector2.Distance(p, nodes[i]) - scale, k);

            if (bankNoise > 0f)
            {
                float len = Mathf.Max(0.1f, bankNoiseLength);
                float n   = Mathf.PerlinNoise(p.x / len + seed * 0.137f + 31.7f,
                                              p.y / len - seed * 0.211f + 17.3f) * 2f - 1f;
                d += n * bankNoise;
            }
            return -d;
        }

        /// <summary>
        /// The island's ground at a point, measured from the lake's rim top (0) — up for its
        /// hills, down its bank into the water and on under the floor.
        /// </summary>
        public float Height(Vector2 p)
        {
            float d    = Inside(p);
            float bank = Mathf.Max(0.01f, this.bank);

            float y;
            if (d >= 0f)      y = 0f;
            else if (d > -bank)
            {
                float t = -d / bank;
                y = -floorDepth * t * t * t * (t * (t * 6f - 15f) + 10f);
            }
            else              y = -floorDepth - (-d - bank);   // carries on down, under the floor

            if (d > 0f && heights != null)
            {
                float sum = 0f, wsum = 0f;
                for (int i = 0; i < nodes.Length; i++)
                {
                    float r = Vector2.Distance(p, nodes[i]) / Mathf.Max(0.001f, scale);
                    if (r >= 1f) continue;
                    float w = (1f - r * r);
                    w *= w;
                    sum  += heights[i] * w;
                    wsum += w;
                }
                float hills = sum / Mathf.Max(1f, wsum);
                y += hills * Mathf.Clamp01(d / Mathf.Max(0.001f, scale * 0.5f));
            }
            return y;
        }

        /// <summary>The flat box the island's ground reaches over, under the floor included.</summary>
        public Rect Bounds()
        {
            if (nodes == null || nodes.Length == 0) return new Rect();
            Vector2 lo = nodes[0], hi = nodes[0];
            foreach (var n in nodes) { lo = Vector2.Min(lo, n); hi = Vector2.Max(hi, n); }
            float pad = scale + bank + bankNoise + floorDepth * 0.5f + basinDepth + 0.05f;
            lo -= Vector2.one * pad;
            hi += Vector2.one * pad;
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
    }

    // Polynomial smooth minimum: the two reaches blended over k where they meet.
    private static float SmoothMin(float a, float b, float k)
    {
        float h = Mathf.Clamp01(0.5f + 0.5f * (b - a) / k);
        return Mathf.Lerp(b, a, h) - k * h * (1f - h);
    }

    /// <summary>A stable seed from an id, so an island wobbles the same way every rebuild.</summary>
    public static int Seed(string id)
    {
        unchecked
        {
            uint h = 2166136261u;
            if (!string.IsNullOrEmpty(id))
                foreach (char c in id) { h ^= c; h *= 16777619u; }
            return (int)(h & 0x7FFFFFFF) % 100000;
        }
    }
}
