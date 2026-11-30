using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Turns a soul route's node ids into the line down the MIDDLE of the rivers it travels — the line
/// the soul zone is drawn along and the fish swim.
///
/// A route is authored as nodes, and a straight line node to node cuts every bend. The river the
/// player sees is the curve each generated run was swept along, kept on its
/// <see cref="RiverRunMesh"/>, so between two nodes the route follows that curve instead. Where
/// the route crosses a pool it comes in through one mouth, curves round the pool's channel ring
/// (the ring midway between island and rim) and leaves by the other mouth; an open pool with no
/// island is crossed on one smooth curve from mouth to mouth. A route that begins or ends in a pool
/// starts or stops on that ring, in line with its mouth — or in the middle of an open pool. A pool
/// that is a stop off point on the route is come into straight on, in the river's own direction,
/// until the line meets the ring; only then does it turn round it.
///
/// Across a lake there is no river to follow: the line runs free from the river in, through each
/// mouth and lake point (rounded through each by its Curve), round each lollipop tower's ring, to
/// the river out (see <see cref="LakeCrossing"/>).
///
/// Where no generated run holds a stretch (never generated, or generated before runs recorded
/// their nodes) that stretch falls back to the straight node-to-node line, and says so.
/// </summary>
public static class SoulRouteCurve
{
    // World units between samples of the line. Fine enough that a pool ring or a tight bend
    // reads as a curve; the zone thins this out again when it packs the line for the shader.
    private const float Step = 0.1f;

    /// <summary>One generated run's curve, sampled into world space, and where each of its nodes falls on it.</summary>
    public class RunLine
    {
        public RiverRunMesh              run;
        public List<Vector3>             points    = new List<Vector3>();
        public Dictionary<string, int>   nodeIndex = new Dictionary<string, int>();
    }

    /// <summary>Samples every generated run's curve once. Runs with no recorded curve are skipped.</summary>
    public static List<RunLine> SampleRuns(IEnumerable<RiverRunMesh> runs)
    {
        var lines = new List<RunLine>();

        foreach (var run in runs)
        {
            if (run == null || run.knots == null || run.knots.Count < 2) continue;
            if (run.pathNodes == null || run.pathNodes.Count == 0) continue;

            var spline = run.ToSpline();
            float length = spline.GetLength();
            int   n      = Mathf.Max(8, Mathf.CeilToInt(length / Step));

            var line = new RunLine { run = run };
            for (int i = 0; i <= n; i++)
            {
                float3 p = SplineUtility.EvaluatePosition(spline, (float)i / n);
                line.points.Add(run.transform.TransformPoint(p));
            }

            // Recorded in the segment's space, and the run sits on its segment at identity.
            foreach (var node in run.pathNodes)
            {
                if (node == null || string.IsNullOrEmpty(node.nodeId)) continue;
                line.nodeIndex[node.nodeId] = Nearest(line.points, run.transform.TransformPoint(node.position));
            }

            lines.Add(line);
        }

        return lines;
    }

    /// <summary>
    /// The line down the middle of the river along <paramref name="ids"/>, in travel order.
    /// <paramref name="nodeVertex"/> comes back with the index in the line where each id stands —
    /// for a pool crossed on the way, the middle of its curve round the pool.
    /// <paramref name="stopPools"/>: pool node ids that are stop off points on this route — those
    /// are come into straight on (see <see cref="StopPools"/>).
    /// </summary>
    public static List<Vector3> Build(
        LevelSelectDesignerData data, List<string> ids, List<RunLine> runs,
        IList<RiverPoolMesh> pools, out List<int> nodeVertex, List<string> problems,
        ICollection<string> stopPools = null)
    {
        var curve = new List<Vector3>();
        nodeVertex = new List<int>();
        if (ids == null || ids.Count == 0) return curve;

        for (int k = 0; k < ids.Count; k++) nodeVertex.Add(0);

        if (ids.Count == 1)
        {
            curve.Add(data.NodeWorldPosition(ids[0]));
            return curve;
        }

        for (int k = 0; k < ids.Count - 1; k++)
        {
            // Across a lake's open water: one free curve through its points, from where the river
            // in left off to where the river out begins.
            if (data.IsLakeRouteStep(ids[k], ids[k + 1]))
            {
                int m = k + 1;
                while (m < ids.Count - 1 && data.IsLakeRouteStep(ids[m], ids[m + 1])) m++;

                bool    riverOut = m < ids.Count - 1;
                Vector3 end = default, endDir = default;
                if (riverOut)
                {
                    var next = Stretch(data, ids[m], ids[m + 1], runs, problems);
                    end    = next[0];
                    endDir = next.Count >= 2 ? Flat(next[1] - next[0]) : Flat(next[0] - data.NodeWorldPosition(ids[m]));
                }
                LakeCrossing(data, ids, k, m, curve, nodeVertex, riverOut, end, endDir);
                k = m - 1;
                continue;
            }

            var stretch = Stretch(data, ids[k], ids[k + 1], runs, problems);

            var pool = data.PoolAt(ids[k]);
            if (pool != null)
            {
                PoolAt(data, pool, pools, out Vector3 centre, out float ring);
                Vector3 p1 = stretch[0];
                Vector3 d1 = stretch.Count >= 2 ? Flat(stretch[1] - stretch[0]) : Flat(p1 - centre);

                if (k == 0)
                {
                    // Setting off from a pool: on its ring in line with the mouth, or its middle.
                    PoolEnd(curve, centre, ring, p1, -d1, leaving: true);
                    nodeVertex[k] = 0;
                }
                else
                {
                    Vector3 p0 = curve[curve.Count - 1];
                    Vector3 d0 = curve.Count >= 2 ? Flat(p0 - curve[curve.Count - 2]) : Flat(centre - p0);
                    bool straightIn = stopPools != null && stopPools.Contains(ids[k]);
                    nodeVertex[k] = PoolCrossing(curve, centre, ring, p0, d0, p1, d1, straightIn);
                }
            }
            else
            {
                nodeVertex[k] = Mathf.Max(0, curve.Count - 1);
            }

            Append(curve, stretch);
        }

        int last     = ids.Count - 1;
        var lastPool = data.PoolAt(ids[last]);
        if (lastPool != null && curve.Count > 0)
        {
            PoolAt(data, lastPool, pools, out Vector3 centre, out float ring);
            Vector3 p0 = curve[curve.Count - 1];
            Vector3 d0 = curve.Count >= 2 ? Flat(p0 - curve[curve.Count - 2]) : Flat(centre - p0);
            PoolEnd(curve, centre, ring, p0, d0, leaving: false);
        }
        nodeVertex[last] = curve.Count - 1;

        return curve;
    }

    /// <summary>
    /// Evenly spaced points along <paramref name="line"/>, <paramref name="spacing"/> apart, with
    /// the arc length to each. The last point is always the line's own end.
    /// </summary>
    public static void Resample(List<Vector3> line, List<float> cumArc, float spacing,
                                List<Vector3> outPoints, List<float> outArc)
    {
        outPoints.Clear();
        outArc.Clear();
        if (line.Count == 0) return;

        float total = cumArc[cumArc.Count - 1];
        int   n     = Mathf.Max(1, Mathf.CeilToInt(total / Mathf.Max(spacing, 0.0001f)));

        for (int i = 0; i <= n; i++)
        {
            float s = total * i / n;
            outPoints.Add(PointAt(line, cumArc, s));
            outArc.Add(s);
        }
    }

    /// <summary>
    /// The fewest points of <paramref name="line"/> that keep it within <paramref name="tolerance"/>
    /// of itself, seen from above, with the arc length to each — close together round a pool's
    /// ring or a tight bend, far apart down a straight. The first and last points are always kept.
    /// </summary>
    public static void Simplify(List<Vector3> line, List<float> cumArc, float tolerance,
                                List<Vector3> outPoints, List<float> outArc)
    {
        outPoints.Clear();
        outArc.Clear();
        if (line.Count == 0) return;

        var keep = new bool[line.Count];
        keep[0] = keep[line.Count - 1] = true;

        var stack = new Stack<(int from, int to)>();
        if (line.Count > 2) stack.Push((0, line.Count - 1));
        while (stack.Count > 0)
        {
            var (from, to) = stack.Pop();
            Vector2 a  = new Vector2(line[from].x, line[from].z);
            Vector2 ab = new Vector2(line[to].x, line[to].z) - a;
            float   l2 = ab.sqrMagnitude;

            int   worst = -1;
            float most  = tolerance;
            for (int i = from + 1; i < to; i++)
            {
                Vector2 ap = new Vector2(line[i].x, line[i].z) - a;
                float   h  = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(ap, ab) / l2) : 0f;
                float   d  = (ap - ab * h).magnitude;
                if (d > most) { most = d; worst = i; }
            }
            if (worst < 0) continue;

            keep[worst] = true;
            if (worst - from > 1) stack.Push((from, worst));
            if (to - worst > 1)   stack.Push((worst, to));
        }

        for (int i = 0; i < line.Count; i++)
        {
            if (!keep[i]) continue;
            outPoints.Add(line[i]);
            outArc.Add(cumArc[i]);
        }
    }

    /// <summary>The point <paramref name="s"/> world units along <paramref name="line"/>.</summary>
    public static Vector3 PointAt(List<Vector3> line, List<float> cumArc, float s)
    {
        if (line.Count == 1 || s <= 0f) return line[0];
        if (s >= cumArc[cumArc.Count - 1]) return line[line.Count - 1];

        int lo = 0, hi = cumArc.Count - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) / 2;
            if (cumArc[mid] <= s) lo = mid; else hi = mid;
        }

        float span = cumArc[hi] - cumArc[lo];
        return Vector3.Lerp(line[lo], line[hi], span > 1e-6f ? (s - cumArc[lo]) / span : 0f);
    }

    // ─────────────────────────────────────────────
    // RIVER STRETCHES
    // ─────────────────────────────────────────────

    /// <summary>The run's own curve from node <paramref name="a"/> to node <paramref name="b"/>.</summary>
    private static List<Vector3> Stretch(LevelSelectDesignerData data, string a, string b,
                                         List<RunLine> runs, List<string> problems)
    {
        foreach (var line in runs)
        {
            if (!line.nodeIndex.TryGetValue(a, out int ia)) continue;
            if (!line.nodeIndex.TryGetValue(b, out int ib)) continue;

            var stretch = new List<Vector3>();
            int step = ib >= ia ? 1 : -1;
            for (int i = ia; ; i += step)
            {
                stretch.Add(line.points[i]);
                if (i == ib) break;
            }

            // A branch's run stops a collar clear of the river it joins, so its end is short of the
            // junction. Carry the stretch on to the junction itself, out on the other river's middle.
            JunctionEnd(data, a, stretch, atStart: true);
            JunctionEnd(data, b, stretch, atStart: false);
            return stretch;
        }

        problems?.Add($"no generated run holds the river from '{a}' to '{b}' — that stretch is drawn " +
                      "straight node to node. Generate in the Level Designer.");
        return new List<Vector3> { data.NodeWorldPosition(a), data.NodeWorldPosition(b) };
    }

    /// <summary>
    /// When <paramref name="nodeId"/> is a junction the run stops short of, puts the junction on
    /// that end of the stretch — at the stretch's own height, so it stays on the water.
    /// </summary>
    private static void JunctionEnd(LevelSelectDesignerData data, string nodeId, List<Vector3> stretch,
                                    bool atStart)
    {
        if (stretch.Count == 0 || !data.junctions.Exists(j => j != null && j.nodeId == nodeId)) return;

        int     end      = atStart ? 0 : stretch.Count - 1;
        Vector3 junction = data.NodeWorldPosition(nodeId);
        if (FlatDistance(stretch[end], junction) <= Step) return;

        junction.y = stretch[end].y;
        if (atStart) stretch.Insert(0, junction);
        else         stretch.Add(junction);
    }

    private static void Append(List<Vector3> curve, List<Vector3> points)
    {
        foreach (var p in points)
        {
            if (curve.Count > 0 && FlatDistance(curve[curve.Count - 1], p) < Step * 0.25f) continue;
            curve.Add(p);
        }
    }

    // ─────────────────────────────────────────────
    // LAKES
    // ─────────────────────────────────────────────

    // One point the free curve across a lake passes: a lake point (with its Curve), a mouth, or a
    // tower the line goes round on a ring. idIndex: which id of the walk it is, -1 for none.
    private struct LakeControl
    {
        public Vector3 p;
        public float   curve;
        public bool    tower;
        public float   ring;
        public int     idIndex;
    }

    /// <summary>
    /// The free curve across a lake's water, for the walk's ids <paramref name="k"/> to
    /// <paramref name="m"/>, added on to <paramref name="curve"/>: from its end (heading the way it
    /// was going), through each mouth and lake point — rounded through each by its Curve — and round
    /// each tower's ring, to <paramref name="end"/> arriving heading <paramref name="endDir"/> when
    /// <paramref name="hasEnd"/> (where the river out begins), or to the last id itself. Fills
    /// <paramref name="nodeVertex"/> for those ids — for a tower, the middle of its way round.
    /// </summary>
    public static void LakeCrossing(LevelSelectDesignerData data, List<string> ids, int k, int m,
                                    List<Vector3> curve, List<int> nodeVertex,
                                    bool hasEnd, Vector3 end, Vector3 endDir)
    {
        if (curve.Count == 0) curve.Add(data.NodeWorldPosition(ids[k]));

        Vector3 start    = curve[curve.Count - 1];
        Vector3 startDir = curve.Count >= 2 ? Flat(start - curve[curve.Count - 2]) : Vector3.zero;
        float   y        = start.y;

        var controls = new List<LakeControl> { new LakeControl { p = start, curve = 1f, idIndex = -1 } };
        SetVertex(nodeVertex, k, curve.Count - 1);

        for (int i = k; i <= m; i++)
        {
            Vector3 p = data.NodeWorldPosition(ids[i]);
            p.y = y;

            var tower = data.TowerOfRoutePoint(ids[i]);
            if (tower != null)
            {
                var point = TowerPoint(data, ids[i]);
                controls.Add(new LakeControl
                {
                    p = p, curve = 1f, tower = true, idIndex = i,
                    ring = Mathf.Max(0.1f, point != null ? point.ringRadius : 1.5f),
                });
                continue;
            }

            // A mouth or lake point the line is already at, or one the river out begins on, adds no turn.
            var last = controls[controls.Count - 1];
            if (!last.tower && FlatDistance(last.p, p) < Step) continue;
            if (i == m && hasEnd && FlatDistance(end, p) < Step) continue;

            var lakePoint = data.LakeRoutePoint(ids[i]);
            controls.Add(new LakeControl
            {
                p = p, curve = lakePoint != null ? Mathf.Clamp01(lakePoint.curve) : 1f, idIndex = i,
            });
        }

        if (hasEnd)
        {
            end.y = y;
            controls.Add(new LakeControl { p = end, curve = 1f, idIndex = -1 });
        }

        // Two towers one after the other: a point midway between their rings, so each crossing has
        // somewhere to leave for.
        for (int i = controls.Count - 1; i > 0; i--)
        {
            if (!controls[i].tower || !controls[i - 1].tower) continue;
            var a = controls[i - 1];
            var b = controls[i];
            Vector3 along = Flat(b.p - a.p);
            float   gap   = FlatDistance(a.p, b.p);
            Vector3 mid   = a.p + along * (a.ring + Mathf.Max(0f, gap - a.ring - b.ring) * 0.5f);
            mid.y = y;
            controls.Insert(i, new LakeControl { p = mid, curve = 1f, idIndex = -1 });
        }

        if (controls.Count < 2) return;

        // The way the line runs through each point: Catmull-Rom, eased by the point's Curve — 0 a
        // sharp corner, 1 fully rounded. The start keeps the river's heading, the end the river out's.
        var tangents = new Vector3[controls.Count];
        for (int i = 0; i < controls.Count; i++)
        {
            if (i == 0)
            {
                float len = FlatDistance(controls[0].p, controls[1].p);
                tangents[0] = startDir != Vector3.zero ? startDir * len : Flat(controls[1].p - controls[0].p) * len;
            }
            else if (i == controls.Count - 1)
            {
                float len = FlatDistance(controls[i - 1].p, controls[i].p);
                tangents[i] = hasEnd && endDir != Vector3.zero ? Flat(endDir) * len : Flat(controls[i].p - controls[i - 1].p) * len;
            }
            else
            {
                Vector3 t = controls[i + 1].p - controls[i - 1].p;
                t.y = 0f;
                tangents[i] = t * 0.5f * controls[i].curve;
            }
        }

        for (int i = 0; i < controls.Count - 1; i++)
        {
            var next = controls[i + 1];
            Vector3 from = curve[curve.Count - 1];

            if (!next.tower)
            {
                HermiteV(curve, from, tangents[i], next.p, tangents[i + 1]);
                SetVertex(nodeVertex, next.idIndex, curve.Count - 1);
                continue;
            }

            // Leaving the point before as its Curve says: a sharp one turns straight for the tower.
            Vector3 fromDir = Flat(tangents[i]);
            if (fromDir == Vector3.zero) fromDir = Flat(next.p - from);

            if (i + 2 < controls.Count)
            {
                // Round the ring and out toward the point after it.
                var     after = controls[i + 2];
                Vector3 outDir = tangents[i + 2] != Vector3.zero ? Flat(tangents[i + 2]) : Flat(after.p - next.p);
                int mid = PoolCrossing(curve, next.p, next.ring, from, fromDir, after.p, outDir);
                SetVertex(nodeVertex, next.idIndex, mid);
                SetVertex(nodeVertex, after.idIndex, curve.Count - 1);
                i++;   // the crossing came on to the point after the tower
            }
            else
            {
                SetVertex(nodeVertex, next.idIndex, TowerEnd(curve, next.p, next.ring, from, fromDir));
            }
        }
    }

    /// <summary>The route point of a tower id, from whichever route holds it.</summary>
    private static LevelSelectDesignerData.SoulRoutePoint TowerPoint(LevelSelectDesignerData data, string id)
    {
        if (data.soulRoutes == null) return null;
        foreach (var route in data.soulRoutes)
        {
            if (route?.points == null) continue;
            foreach (var point in route.points)
                if (point != null && point.nodeId == id) return point;
        }
        return null;
    }

    /// <summary>
    /// A route ending at a tower: in onto its ring, then a quarter of the way round it, so the
    /// line ends going round. Returns the index where it joins the ring.
    /// </summary>
    private static int TowerEnd(List<Vector3> curve, Vector3 c, float ring, Vector3 p0, Vector3 d0)
    {
        float y   = p0.y;
        float a0  = Mathf.Atan2(p0.z - c.z, p0.x - c.x);
        float dir = Vector3.Cross(Flat(p0 - c), d0).y <= 0f ? 1f : -1f;   // the way the line already turns
        float lead = Mathf.Min(Mathf.Max(FlatDistance(p0, c) - ring, 0.01f) / ring, Mathf.PI / 3f);
        float joinA = a0 + dir * lead;

        Hermite(curve, p0, d0, Ring(c, ring, joinA, y), RingTangent(joinA, dir));
        int join = curve.Count - 1;

        float arc   = 0.5f * Mathf.PI * ring;
        int   steps = Mathf.Max(1, Mathf.CeilToInt(arc / Step));
        for (int i = 1; i <= steps; i++)
            curve.Add(Ring(c, ring, joinA + dir * 0.5f * Mathf.PI * i / steps, y));

        return join;
    }

    private static void SetVertex(List<int> nodeVertex, int idIndex, int vertex)
    {
        if (nodeVertex != null && idIndex >= 0 && idIndex < nodeVertex.Count) nodeVertex[idIndex] = Mathf.Max(0, vertex);
    }

    /// <summary>
    /// A curve from <paramref name="p0"/> leaving with tangent <paramref name="m0"/> to
    /// <paramref name="p1"/> arriving with <paramref name="m1"/>, the tangents as given (a zero one
    /// leaves or arrives straight). The start is taken as already on the line. Height runs straight.
    /// </summary>
    private static void HermiteV(List<Vector3> curve, Vector3 p0, Vector3 m0, Vector3 p1, Vector3 m1)
    {
        float len = FlatDistance(p0, p1);
        int   n   = Mathf.Max(4, Mathf.CeilToInt(len * 1.3f / Step));
        m0.y = m1.y = 0f;

        for (int i = 1; i <= n; i++)
        {
            float t  = (float)i / n;
            float t2 = t * t, t3 = t2 * t;
            Vector3 p = (2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 +
                        (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * m1;
            p.y = Mathf.Lerp(p0.y, p1.y, t);
            curve.Add(p);
        }
    }

    // ─────────────────────────────────────────────
    // POOLS
    // ─────────────────────────────────────────────

    /// <summary>
    /// The pool's centre and channel ring as generated — off its <see cref="RiverPoolMesh"/> when
    /// one stands on the node, off the designer's pool shape otherwise.
    /// </summary>
    private static void PoolAt(LevelSelectDesignerData data, LevelSelectDesignerData.DesignerPool pool,
                               IList<RiverPoolMesh> pools, out Vector3 centre, out float ring)
    {
        centre = data.NodeWorldPosition(pool.nodeId);
        var shape = data.PoolShapeFor(pool);
        ring = RiverMeshBuilder.PoolChannelRadius(shape.poolRadius, shape.islandRadius);

        RiverPoolMesh best = null;
        float bestDist = shape.poolRadius;
        if (pools != null)
        {
            foreach (var p in pools)
            {
                if (p == null) continue;
                float d = FlatDistance(p.transform.position, centre);
                if (d < bestDist) { bestDist = d; best = p; }
            }
        }

        if (best != null)
        {
            centre = best.transform.position;
            ring   = best.ChannelRadius;
        }
    }

    /// <summary>
    /// The pools that are stop off points on <paramref name="route"/>, by node id — the ones its
    /// line comes into straight on.
    /// </summary>
    public static HashSet<string> StopPools(LevelSelectDesignerData data, LevelSelectDesignerData.SoulRoute route)
    {
        var set = new HashSet<string>();
        if (data == null || route?.points == null) return set;
        foreach (var point in route.points)
            if (point != null && point.stop && !string.IsNullOrEmpty(point.nodeId) && data.PoolAt(point.nodeId) != null)
                set.Add(point.nodeId);
        return set;
    }

    /// <summary>
    /// In through one mouth and out through the other. Round the channel ring when the pool has an
    /// island, the shorter way round (anticlockwise when both ways are equal); one smooth curve
    /// across when it is an open bowl. <paramref name="straightIn"/> (a stop off point): straight
    /// on from the mouth in the river's direction until it meets the ring, then round it from
    /// there. Returns the index of the middle of the crossing.
    /// </summary>
    private static int PoolCrossing(List<Vector3> curve, Vector3 c, float ring,
                                    Vector3 p0, Vector3 d0, Vector3 p1, Vector3 d1, bool straightIn = false)
    {
        if (straightIn && ring > 0.001f && RayMeetsRing(p0, d0, c, ring, out Vector3 hit))
            return StraightInCrossing(curve, c, ring, p0, hit, p1, d1);

        if (ring <= 0.001f)
        {
            int start = curve.Count;
            Hermite(curve, p0, d0, p1, d1);
            return Mathf.Clamp((start + curve.Count - 1) / 2, 0, curve.Count - 1);
        }

        float a0    = Mathf.Atan2(p0.z - c.z, p0.x - c.x);
        float a1    = Mathf.Atan2(p1.z - c.z, p1.x - c.x);
        float delta = Mathf.DeltaAngle(a0 * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        float dir   = delta >= 0f ? 1f : -1f;
        float span  = Mathf.Abs(delta);

        // How far round the ring the curve in (and out) takes to join it: about as far as the
        // mouth stands off the ring, so it bends on rather than turning a corner — never more
        // than a third of the way, so there is always some ring left in the middle.
        float gapIn  = Mathf.Max(FlatDistance(p0, c) - ring, 0.01f);
        float gapOut = Mathf.Max(FlatDistance(p1, c) - ring, 0.01f);
        float leadIn  = Mathf.Min(gapIn  / ring, span / 3f);
        float leadOut = Mathf.Min(gapOut / ring, span / 3f);

        // Leave off a0 + delta, never a1 itself: a1 comes off Atan2 in -π..π, so when the way
        // round crosses the back of that range (a pool crossed straight over, mouths at ±90° but a
        // hair off) the arc below would lerp the LONG way, against both bends — the V at each mouth.
        float y = p0.y;
        float joinA  = a0 + dir * leadIn;
        float leaveA = a0 + delta - dir * leadOut;

        Hermite(curve, p0, d0, Ring(c, ring, joinA, y), RingTangent(joinA, dir));

        float arc   = Mathf.Abs(leaveA - joinA) * ring;
        int   steps = Mathf.Max(1, Mathf.CeilToInt(arc / Step));
        int   mid   = curve.Count - 1 + steps / 2;
        for (int i = 1; i <= steps; i++)
            curve.Add(Ring(c, ring, Mathf.Lerp(joinA, leaveA, (float)i / steps), y));

        Hermite(curve, curve[curve.Count - 1], RingTangent(leaveA, dir), p1, d1);

        return Mathf.Clamp(mid, 0, curve.Count - 1);
    }

    // Straight from the mouth to where that line meets the ring, then round the ring the shorter
    // way to the way out, and out by the same bend as any pool.
    private static int StraightInCrossing(List<Vector3> curve, Vector3 c, float ring,
                                          Vector3 p0, Vector3 hit, Vector3 p1, Vector3 d1)
    {
        float y = p0.y;
        hit.y = y;

        float joinA = Mathf.Atan2(hit.z - c.z, hit.x - c.x);
        float a1    = Mathf.Atan2(p1.z - c.z, p1.x - c.x);
        float delta = Mathf.DeltaAngle(joinA * Mathf.Rad2Deg, a1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        float dir   = delta >= 0f ? 1f : -1f;

        float gapOut  = Mathf.Max(FlatDistance(p1, c) - ring, 0.01f);
        float leadOut = Mathf.Min(gapOut / ring, Mathf.Abs(delta) / 2f);
        float leaveA  = joinA + delta - dir * leadOut;

        int n = Mathf.Max(1, Mathf.CeilToInt(FlatDistance(p0, hit) / Step));
        for (int i = 1; i <= n; i++)
        {
            Vector3 p = Vector3.Lerp(p0, hit, (float)i / n);
            p.y = y;
            curve.Add(p);
        }

        float arc   = Mathf.Abs(leaveA - joinA) * ring;
        int   steps = Mathf.Max(1, Mathf.CeilToInt(arc / Step));
        int   mid   = curve.Count - 1 + steps / 2;
        for (int i = 1; i <= steps; i++)
            curve.Add(Ring(c, ring, Mathf.Lerp(joinA, leaveA, (float)i / steps), y));

        Hermite(curve, curve[curve.Count - 1], RingTangent(leaveA, dir), p1, d1);

        return Mathf.Clamp(mid, 0, curve.Count - 1);
    }

    // Where a line from p heading d (seen from above) first meets the ring ahead of it.
    private static bool RayMeetsRing(Vector3 p, Vector3 d, Vector3 c, float r, out Vector3 hit)
    {
        hit = p;
        d   = Flat(d);
        if (d == Vector3.zero) return false;

        float ox   = p.x - c.x, oz = p.z - c.z;
        float b    = ox * d.x + oz * d.z;
        float disc = b * b - (ox * ox + oz * oz - r * r);
        if (disc < 0f) return false;

        float root = Mathf.Sqrt(disc);
        float t    = -b - root;
        if (t <= 0f) t = -b + root;
        if (t <= 0f) return false;

        hit = new Vector3(p.x + d.x * t, p.y, p.z + d.z * t);
        return true;
    }

    /// <summary>
    /// Setting off from, or stopping in, a pool: from its ring straight out along the mouth's
    /// line (or its middle, for an open bowl), and the same in reverse. <paramref name="mouth"/> is
    /// the river end at the rim and <paramref name="along"/> the way the river runs there, INTO
    /// the pool.
    /// </summary>
    private static void PoolEnd(List<Vector3> curve, Vector3 c, float ring,
                                Vector3 mouth, Vector3 along, bool leaving)
    {
        Vector3 outward = Flat(mouth - c);
        if (outward == Vector3.zero) outward = -along;

        Vector3 inside = ring > 0.001f ? c + outward * ring : c;
        inside.y = mouth.y;

        if (leaving)
        {
            curve.Add(inside);
            Hermite(curve, inside, outward, mouth, -along);
        }
        else
        {
            Hermite(curve, mouth, along, inside, -outward);
        }
    }

    /// <summary>
    /// Sets the line off from <paramref name="from"/> instead of its own start: a curve out from
    /// there to where it began, joining it heading the same way. Used for a soul juice tank's
    /// route, which begins on the pool's ring — so it starts under the spout, where the pool fill
    /// spreads from, with no gap between the two. Returns how many points went in front.
    /// </summary>
    public static int StartFrom(List<Vector3> curve, Vector3 from)
    {
        if (curve == null || curve.Count == 0) return 0;

        Vector3 p1 = curve[0];
        from.y = p1.y;
        if (FlatDistance(from, p1) < Step) return 0;

        Vector3 d1   = curve.Count >= 2 ? Flat(curve[1] - p1) : Flat(p1 - from);
        var     lead = new List<Vector3> { from };
        Hermite(lead, from, Flat(p1 - from), p1, d1);
        lead.RemoveAt(lead.Count - 1);   // p1 itself is already the line's first point

        curve.InsertRange(0, lead);
        return lead.Count;
    }

    private static Vector3 Ring(Vector3 c, float r, float a, float y)
        => new Vector3(c.x + Mathf.Cos(a) * r, y, c.z + Mathf.Sin(a) * r);

    private static Vector3 RingTangent(float a, float dir)
        => new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a)) * dir;

    /// <summary>
    /// A curve from <paramref name="p0"/> heading <paramref name="d0"/> to <paramref name="p1"/>
    /// arriving heading <paramref name="d1"/>. The start is taken as already on the line.
    /// </summary>
    private static void Hermite(List<Vector3> curve, Vector3 p0, Vector3 d0, Vector3 p1, Vector3 d1)
    {
        float   len = Vector3.Distance(p0, p1);
        Vector3 m0  = Flat(d0) * len;
        Vector3 m1  = Flat(d1) * len;
        int     n   = Mathf.Max(4, Mathf.CeilToInt(len * 1.3f / Step));

        for (int i = 1; i <= n; i++)
        {
            float t  = (float)i / n;
            float t2 = t * t, t3 = t2 * t;
            curve.Add((2f * t3 - 3f * t2 + 1f) * p0 + (t3 - 2f * t2 + t) * m0 +
                      (-2f * t3 + 3f * t2) * p1 + (t3 - t2) * m1);
        }
    }

    // ─────────────────────────────────────────────
    // HELPERS
    // ─────────────────────────────────────────────

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 1e-10f ? v.normalized : Vector3.zero;
    }

    private static float FlatDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private static int Nearest(List<Vector3> points, Vector3 at)
    {
        int   best = 0;
        float bestD = float.MaxValue;
        for (int i = 0; i < points.Count; i++)
        {
            float d = FlatDistance(points[i], at);
            if (d < bestD) { bestD = d; best = i; }
        }
        return best;
    }
}
