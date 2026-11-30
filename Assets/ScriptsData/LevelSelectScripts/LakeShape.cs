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
/// An island is ground inside its own shoreline, drawn as a ring of nodes like a lake's, with a
/// wobble of Bank Noise on the shore. Inside, its painted Height and Noise maps shape its top the
/// way the landscape's maps do (the same maths, LandscapeHillHeight).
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

    // ══════════════════════════════════════════════════════════════
    // ROUND — a lake or a wall laid on a circle (Shape: Round)
    // ══════════════════════════════════════════════════════════════

    private const float TwoPi = Mathf.PI * 2f;

    /// <summary>How far a dragged node on a circle stops short of the nodes either side, as a share of the room between them.</summary>
    private const float RoundSlideEndGap = 0.05f;

    /// <summary>The angle of a point round a centre (x, z), radians, counter-clockwise from world +X seen from above.</summary>
    public static float AngleRound(Vector2 centre, Vector2 p) => Mathf.Atan2(p.y - centre.y, p.x - centre.x);

    /// <summary>The point on a circle at an angle (<see cref="AngleRound"/>'s).</summary>
    public static Vector2 PointRound(Vector2 centre, float radius, float angle)
        => centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;

    /// <summary>
    /// How far round the circle it is from one angle on to another, going the given way:
    /// counter-clockwise gives 0 up to 2π, clockwise 0 down to −2π.
    /// </summary>
    public static float SweepRound(float from, float to, bool clockwise)
    {
        float d = Mathf.Repeat(to - from, TwoPi);
        if (clockwise && d > 0f) d -= TwoPi;
        return d;
    }

    /// <summary>
    /// Fits nodes (x, z, in their drawn order) onto a circle, for a wall or lake switched to Round.
    /// The centre is the middle of the nodes and the radius their average distance from it. Each
    /// node moves straight out from (or in towards) the centre, keeping its direction. Where that
    /// would put the nodes out of their drawn order round the circle (a bent shape, a banana or an
    /// L), they are spaced evenly round it in drawn order instead, from the first node.
    /// <paramref name="clockwise"/> is which way round they run, first to last, seen from above.
    /// </summary>
    public static List<Vector2> FitRound(IList<Vector2> nodes, bool closed,
                                         out Vector2 centre, out float radius, out bool clockwise)
    {
        int n = nodes?.Count ?? 0;
        var placed = new List<Vector2>(n);
        centre    = Centre(nodes);
        radius    = 1f;
        clockwise = false;
        if (n == 0) return placed;

        float sum = 0f;
        foreach (var p in nodes) sum += Vector2.Distance(p, centre);
        if (sum / n > 0.01f) radius = sum / n;

        var angles = new float[n];
        for (int i = 0; i < n; i++) angles[i] = AngleRound(centre, nodes[i]);

        // Which way round: a closed ring the way its nodes wind, an open line the way it turns overall.
        if (closed && n >= 3) clockwise = SignedArea(nodes) < 0f;
        else
        {
            float turn = 0f;
            for (int i = 0; i < n - 1; i++) turn += Mathf.DeltaAngle(angles[i] * Mathf.Rad2Deg, angles[i + 1] * Mathf.Rad2Deg);
            clockwise = turn < 0f;
        }

        // In order: each node a step further round the same way, the whole going round once at most.
        bool  inOrder = n >= 2;
        float total   = 0f;
        int   steps   = closed ? n : n - 1;
        for (int k = 0; k < steps && inOrder; k++)
        {
            float s = Mathf.Abs(SweepRound(angles[k], angles[(k + 1) % n], clockwise));
            if (s < 1e-4f) inOrder = false;
            total += s;
        }
        if (inOrder) inOrder = closed ? Mathf.Abs(total - TwoPi) < 1e-3f : total < TwoPi - 1e-4f;

        for (int i = 0; i < n; i++)
        {
            float a = inOrder ? angles[i] : angles[0] + (clockwise ? -1f : 1f) * TwoPi * i / n;
            placed.Add(PointRound(centre, radius, a));
        }
        return placed;
    }

    /// <summary>
    /// Where a node dragged toward <paramref name="want"/> stands on a circle: straight out from the
    /// centre toward it, but held short of the nodes either side of it (<paramref name="before"/>
    /// and <paramref name="after"/>, wrapping round the ends) so it never passes them — the room
    /// between them is the way the nodes run round. With no neighbours it goes anywhere round.
    /// </summary>
    public static Vector2 SlideRound(Vector2 centre, float radius, Vector2 want,
                                     Vector2? before, Vector2? after, bool clockwise)
    {
        float a = AngleRound(centre, want);
        if (before.HasValue && after.HasValue)
        {
            float from = AngleRound(centre, before.Value);
            float span = Mathf.Abs(SweepRound(from, AngleRound(centre, after.Value), clockwise));
            if (span < 1e-5f) span = TwoPi;   // the same node both sides: anywhere round but on it
            float gap = span * RoundSlideEndGap;
            float at  = Mathf.Abs(SweepRound(from, a, clockwise));
            if (at < gap || at > span - gap)
            {
                // Out of the room between them: held at whichever end is nearer round the circle.
                float toStart = at < gap ? gap - at : TwoPi - at + gap;
                float toEnd   = at > span - gap ? at - (span - gap) : at + TwoPi - (span - gap);
                at = toStart <= toEnd ? gap : span - gap;
            }
            a = from + (clockwise ? -at : at);
        }
        return PointRound(centre, Mathf.Max(radius, 0.01f), a);
    }

    /// <summary>
    /// The closed shoreline round a circle through <paramref name="nodes"/> (x, z, in outline
    /// order, standing on it), running from node to node the way they go round, sampled about every
    /// <paramref name="spacing"/>, counter-clockwise seen from above as <see cref="SampleOutline"/>'s.
    /// Every node is a sample exactly. Empty under three nodes.
    /// </summary>
    public static List<Vector2> SampleRoundOutline(IList<Vector2> nodes, Vector2 centre, float radius,
                                                   bool clockwise, float spacing)
    {
        var outline = new List<Vector2>();
        int n = nodes?.Count ?? 0;
        if (n < 3) return outline;

        spacing = Mathf.Max(spacing, 0.005f);
        radius  = Mathf.Max(radius, 0.01f);
        for (int i = 0; i < n; i++)
        {
            float a     = AngleRound(centre, nodes[i]);
            float sweep = SweepRound(a, AngleRound(centre, nodes[(i + 1) % n]), clockwise);
            int   steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(sweep) * radius / spacing));
            outline.Add(nodes[i]);
            for (int s = 1; s < steps; s++) outline.Add(PointRound(centre, radius, a + sweep * s / steps));
        }
        if (clockwise) outline.Reverse();

        for (int i = outline.Count - 1; i > 0 && outline.Count > 3; i--)
            if ((outline[i] - outline[i - 1]).sqrMagnitude < 1e-10f) outline.RemoveAt(i);
        return outline;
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
    /// One island, ready to be asked about — its shoreline, its hills and its bank, all in the
    /// same flat space as the points it is asked about.
    /// </summary>
    public class Island
    {
        /// <summary>The shoreline, sampled (see <see cref="SampleOutline"/>).</summary>
        public Vector2[] outline;

        /// <summary>
        /// The ground's shape on its top: the island's painted Height and Noise maps, read as the
        /// landscape reads its own (<see cref="LandscapeHillHeight.Surface.maps"/>); null for none.
        /// </summary>
        public LandscapeHillHeight.Surface hills;

        /// <summary>Added to a point before the hills are asked about it — the hills are laid in
        /// world X/Z, the island in its own space.</summary>
        public Vector2   hillOffset;

        /// <summary>
        /// From world X/Z into the space the maps lie in (the preset's own, round the island's
        /// middle): xy the middle, zw cos and sin of minus its Turn over its size. zw both 0: world.
        /// </summary>
        public Vector4   mapFrame;

        /// <summary>What the maps' heights are multiplied by — the island's Overall Scale.</summary>
        public float     heightScale = 1f;

        public float     bankNoise;
        public float     bankNoiseLength = 4f;
        public int       seed;

        /// <summary>The island's own Height: its top, above the lake's rim top (0). The hills stand on it.</summary>
        public float     top;

        /// <summary>How far the bank takes to go from the island's top down to the floor.</summary>
        public float     bank      = 0.5f;

        /// <summary>The lake's floor, below the rim top.</summary>
        public float     floorDepth = 0.3f;

        /// <summary>How much further down the lake's basin goes, below the floor — the island's
        /// ground carries on down to meet it.</summary>
        public float     basinDepth;

        public bool Valid => outline != null && outline.Length >= 3;

        /// <summary>
        /// How far inside the island's shore (its top edge, level with the rim) a point lies —
        /// negative out in the water.
        /// </summary>
        public float Inside(Vector2 p)
        {
            if (!Valid) return float.MinValue;

            float d = DepthInside(outline, p);
            if (bankNoise > 0f)
            {
                float len = Mathf.Max(0.1f, bankNoiseLength);
                float n   = Mathf.PerlinNoise(p.x / len + seed * 0.137f + 31.7f,
                                              p.y / len - seed * 0.211f + 17.3f) * 2f - 1f;
                d -= n * bankNoise;
            }
            return d;
        }

        /// <summary>
        /// The island's ground at a point, measured from the lake's rim top (0) — its top at
        /// <see cref="top"/>, up for its hills, down its bank into the water and on under the floor.
        /// </summary>
        public float Height(Vector2 p) => Height(p, out _);

        /// <summary>
        /// The same, with how far inside the shoreline <paramref name="p"/> is (<see cref="Inside"/>):
        /// at or past the foot of the bank (−bank) the ground is under the lake floor.
        /// </summary>
        public float Height(Vector2 p, out float inside)
        {
            float d    = inside = Inside(p);
            float bank = Mathf.Max(0.01f, this.bank);

            float y;
            if (d >= 0f)      y = top;
            else if (d > -bank)
            {
                float t = -d / bank;
                y = top - (top + floorDepth) * t * t * t * (t * (t * 6f - 15f) + 10f);
            }
            else              y = -floorDepth - (-d - bank);   // carries on down, under the floor

            // The painted ground eases in from the shore over the bank's width, so the top edge stays level.
            if (d > 0f && hills != null && (hills.hillCount > 0 || hills.maps != null))
            {
                Vector2 q = p + hillOffset;
                if (mapFrame.z != 0f || mapFrame.w != 0f)
                {
                    float dx = q.x - mapFrame.x, dz = q.y - mapFrame.y;
                    q = new Vector2(dx * mapFrame.z - dz * mapFrame.w, dx * mapFrame.w + dz * mapFrame.z);
                }
                y += hills.Height(q, 0f) * heightScale * Mathf.Clamp01(d / bank);
            }
            return y;
        }

        /// <summary>The flat box the island's ground reaches over, under the floor included.</summary>
        public Rect Bounds()
        {
            if (!Valid) return new Rect();
            Vector2 lo = outline[0], hi = outline[0];
            foreach (var n in outline) { lo = Vector2.Min(lo, n); hi = Vector2.Max(hi, n); }
            float pad = bank + bankNoise + floorDepth * 0.5f + basinDepth + 0.05f;
            lo -= Vector2.one * pad;
            hi += Vector2.one * pad;
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
    }

    /// <summary>
    /// The point nearest <paramref name="p"/> that lies at least <paramref name="margin"/> inside a
    /// closed counter-clockwise outline — <paramref name="p"/> itself when it already does.
    /// </summary>
    public static Vector2 ClampInside(IList<Vector2> loop, Vector2 p, float margin)
    {
        if (loop == null || loop.Count < 3 || DepthInside(loop, p) >= margin) return p;

        float   best = float.MaxValue;
        Vector2 at   = p;
        for (int i = 0; i < loop.Count; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % loop.Count];
            Vector2 ab = b - a;
            if (ab.sqrMagnitude < 1e-12f) continue;
            float   t  = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            Vector2 q  = a + ab * t;
            float   d  = (q - p).sqrMagnitude;
            if (d >= best) continue;
            best = d;
            Vector2 dir = ab.normalized;
            at = q + new Vector2(-dir.y, dir.x) * margin;   // left of a counter-clockwise loop is in
        }
        return at;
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
