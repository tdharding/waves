using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Rim walls: a wall standing straight up off a river's rim, or right round a pool's.
///
///                 wall
///                |‾‾‾‾|
///                |    |
///        ________|____|          run
///       |  rim   |          ____________
///       |________|         /  channel
///
/// On a run it goes from one designer node to the next, its foot on the rim — the whole rim by
/// default, or a thinner band in the middle of it — and its top a set height above the rim,
/// riding the rim as the river climbs. Where the run ends at a pool, a wall reaching that end
/// carries straight on across the collar onto the pool's rim, up to the pool's own wall.
///
/// On a pool it goes all the way round, open where each river comes in: the opening is cut
/// along the arriving river's own lines, where its wall would stand, so a river with a rim wall
/// of its own runs into the gap and closes it.
///
/// A piece of its own standing on the rim, never cut into it. Each stretch is a closed box.
/// </summary>
public static partial class RiverMeshBuilder
{
    /// <summary>
    /// One stretch of rim wall on one side of a run: the designer nodes it runs between, in the
    /// run's own local space, which side it is on, how high it stands above the rim, and how
    /// much of the rim's width it takes.
    /// </summary>
    public struct RimWall
    {
        public Vector3 from;
        public Vector3 to;
        public int     side;        // +1 the run's right, -1 its left
        public float   height;
        public float   thickness;   // share of the rim's width, 1 the whole rim

        /// <summary>Round holes cut straight across it, each placed from a node of its stretch. Null for none.</summary>
        public List<RimWallHole> holes;
    }

    /// <summary>
    /// A porthole asked for on a rim wall: a round hole cut straight across the wall's thickness,
    /// as a wall node's porthole is.
    /// </summary>
    public struct RimWallHole
    {
        /// <summary>On a run, the node it is placed from, in the run's own space. Unused on a pool.</summary>
        public Vector3 node;

        /// <summary>On a run, how far along the wall from its node; on a pool, how far round the
        /// wall clockwise (seen from above) from its north point.</summary>
        public float   along;

        public float   radius;

        /// <summary>Its centre, up from the rim top.</summary>
        public float   height;

        /// <summary>Which porthole of its list it is — the Designer Overlay numbers it so.</summary>
        public int     index;
    }

    /// <summary>A porthole where the wall keeps it: along the wall, its radius and its centre's height over the rim.</summary>
    public struct PlacedRimWallHole
    {
        public float along;
        public float radius;
        public float height;
        public int   index;
    }

    // Points round each porthole's half circle, as a wall's.
    private const int RimWallHoleSteps = 16;

    // How close to the wall's ends, foot, top or another porthole a porthole may come: this much,
    // or this share of the wall's height when more.
    private const float RimWallHoleMargin      = 0.004f;
    private const float RimWallHoleMarginShare = 0.02f;

    /// <summary>
    /// One stretch of rim wall as a line of cross lines, measured along the middle of its foot
    /// seen from above: where a porthole or carving on it goes, and what the builder cuts
    /// portholes into. The designer asks it where features sit (the Designer Overlay, carvings,
    /// the Preset Editor's handles), so they land exactly where the wall is built.
    /// </summary>
    public sealed class RimWallLine
    {
        internal readonly List<RimWallStation> st;
        internal readonly bool                 loop;
        internal readonly float                height;
        internal float[]                       along;     // at each station, and once more round a loop's closing span

        // A run's line keys its stations by arc along the run's centreline, so a node finds its
        // place on it; a pool's by angle times the middle radius, repeating every turn.
        internal System.Func<Vector3, float> keyOf;
        internal float period;
        internal float northKey;

        /// <summary>The portholes the wall keeps, in order along it.</summary>
        public List<PlacedRimWallHole> Holes = new List<PlacedRimWallHole>();

        public bool  Loop   => loop;
        public float Length { get; private set; }

        internal RimWallLine(List<RimWallStation> stations, bool loop, float height)
        {
            st          = stations;
            this.loop   = loop;
            this.height = height;
            Measure();
        }

        private static Vector3 Mid(RimWallStation s) => (s.inner + s.outer) * 0.5f;

        private static float Flat(Vector3 a, Vector3 c)
        {
            float x = c.x - a.x, z = c.z - a.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        private void Measure()
        {
            int n = st.Count;
            along = new float[n + 1];
            for (int k = 1; k < n; k++) along[k] = along[k - 1] + Flat(Mid(st[k - 1]), Mid(st[k]));
            along[n] = loop && n > 1 ? along[n - 1] + Flat(Mid(st[n - 1]), Mid(st[0])) : along[Mathf.Max(0, n - 1)];
            Length = along[n];
        }

        private int Spans => loop ? st.Count : st.Count - 1;

        private RimWallStation Next(int k) => st[(k + 1) % st.Count];

        private float NextKey(int k) => k + 1 < st.Count ? st[k + 1].key : st[0].key + period;

        /// <summary>How far along the wall a key is — past either end, carried straight on.</summary>
        internal float AlongAtKey(float key)
        {
            int n = st.Count;
            if (n == 0) return 0f;
            if (period > 0f) key = st[0].key + Mathf.Repeat(key - st[0].key, period);
            if (key <= st[0].key || n == 1) return along[0] + (key - st[0].key);

            for (int k = 0; k < Spans; k++)
            {
                float ka = st[k].key, kb = NextKey(k);
                if (key > kb) continue;
                float t = kb - ka > 1e-9f ? (key - ka) / (kb - ka) : 0f;
                return Mathf.Lerp(along[k], along[k + 1], t);
            }
            return Length + (key - NextKey(Spans - 1));
        }

        /// <summary>The key that far along the wall — the reverse of <see cref="AlongAtKey"/>.</summary>
        internal float KeyAtAlong(float a)
        {
            int n = st.Count;
            if (n == 0) return 0f;
            if (a <= 0f || n == 1) return st[0].key + a;
            for (int k = 0; k < Spans; k++)
            {
                if (a > along[k + 1]) continue;
                float span = along[k + 1] - along[k];
                float t    = span > 1e-9f ? (a - along[k]) / span : 0f;
                return Mathf.Lerp(st[k].key, NextKey(k), t);
            }
            return NextKey(Spans - 1) + (a - Length);
        }

        /// <summary>
        /// Where a feature placed from <paramref name="node"/> (a run's) at <paramref name="offsetAlong"/>
        /// is along the wall. On a pool the node is unused and the offset is round the wall
        /// clockwise from its north point.
        /// </summary>
        public float AlongOf(Vector3 node, float offsetAlong) =>
            keyOf != null ? AlongAtKey(keyOf(node)) + offsetAlong
                          : AlongAtKey(northKey - offsetAlong);

        /// <summary>The offset that puts a feature placed from <paramref name="node"/> at <paramref name="a"/> along the wall.</summary>
        public float OffsetOf(Vector3 node, float a) =>
            keyOf != null ? a - AlongAtKey(keyOf(node))
                          : Mathf.Repeat(northKey - KeyAtAlong(a), Mathf.Max(period, 1e-6f));

        /// <summary>The cross line that far along the wall, between the two either side of it.</summary>
        internal RimWallStation StationAtAlong(float a)
        {
            int n = st.Count;
            if (loop) a = Mathf.Repeat(a, Mathf.Max(Length, 1e-6f));
            else      a = Mathf.Clamp(a, 0f, Length);

            for (int k = 0; k < Spans; k++)
            {
                if (a > along[k + 1] && k < Spans - 1) continue;
                float span = along[k + 1] - along[k];
                float t    = span > 1e-9f ? Mathf.Clamp01((a - along[k]) / span) : 0f;
                var   p = st[k];
                var   q = Next(k);
                return new RimWallStation
                {
                    inner = Vector3.Lerp(p.inner, q.inner, t),
                    outer = Vector3.Lerp(p.outer, q.outer, t),
                    top   = Mathf.Lerp(p.top, q.top, t),
                    rim   = Mathf.Lerp(p.rim, q.rim, t),
                    key   = Mathf.Lerp(p.key, k + 1 < n ? q.key : q.key + period, t),
                };
            }
            return st[n - 1];
        }

        /// <summary>
        /// The wall that far along it: the foot of the face toward the river and of the face away
        /// from it (their heights are the rim's under them), the rim top's height there, and the
        /// way out, away from the river, flat.
        /// </summary>
        public void Frame(float a, out Vector3 inner, out Vector3 outer, out float rim, out Vector3 outward)
        {
            var s = StationAtAlong(a);
            inner = s.inner;
            outer = s.outer;
            rim   = s.rim;
            outward = outer - inner;
            outward.y = 0f;
            if (outward.sqrMagnitude < 1e-12f)
            {
                Vector3 run = Tangent(a);
                outward = new Vector3(run.z, 0f, -run.x);
            }
            outward.Normalize();
        }

        /// <summary>The way the wall runs that far along it, flat.</summary>
        public Vector3 Tangent(float a)
        {
            Vector3 p = Mid(StationAtAlong(a - 0.001f)), q = Mid(StationAtAlong(a + 0.001f));
            Vector3 d = q - p;
            d.y = 0f;
            return d.sqrMagnitude < 1e-12f ? Vector3.forward : d.normalized;
        }

        /// <summary>How far along the wall the point on its middle nearest <paramref name="p"/> is, seen from above.</summary>
        public float Nearest(Vector3 p)
        {
            float best = float.MaxValue, at = 0f;
            for (int k = 0; k < Spans; k++)
            {
                Vector3 a = Mid(st[k]), d = Mid(Next(k)) - a;
                float len2 = d.x * d.x + d.z * d.z;
                float t    = len2 < 1e-12f ? 0f : Mathf.Clamp01(((p.x - a.x) * d.x + (p.z - a.z) * d.z) / len2);
                float px = a.x + d.x * t - p.x, pz = a.z + d.z * t - p.z;
                float dd = px * px + pz * pz;
                if (dd >= best) continue;
                best = dd;
                at   = Mathf.Lerp(along[k], along[k + 1], t);
            }
            return at;
        }

        /// <summary>
        /// A porthole's outline on one face — toward the river, or the <paramref name="back"/>
        /// one — in the line's own space, closed.
        /// </summary>
        public Vector3[] HoleOutline(PlacedRimWallHole h, bool back, int steps = 32)
        {
            var pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float turn = Mathf.PI * 2f * i / steps;
                float a = h.along + Mathf.Cos(turn) * h.radius;
                Frame(a, out var inner, out var outer, out float rim, out _);
                Vector3 at = back ? outer : inner;
                at.y = rim + h.height + Mathf.Sin(turn) * h.radius;
                pts[i] = at;
            }
            return pts;
        }

        /// <summary>
        /// Puts the asked-for portholes where the wall can keep them: each within the wall's
        /// height and clear of its ends, any that would cut into one before it left out. A pool's
        /// stretch keeps only those whose middle falls on it (the rest are on another stretch, or
        /// in a river's mouth); a run's are slid in from past its ends.
        /// </summary>
        internal void Resolve(List<(float along, float radius, float height, int index)> asked, bool onlyOnIt)
        {
            Holes.Clear();
            if (asked == null || asked.Count == 0 || st.Count < 2) return;

            float h  = Mathf.Max(height, RimWallMinHeight);
            float mg = Mathf.Max(RimWallHoleMargin, h * RimWallHoleMarginShare);

            asked.Sort((p, q) => p.along.CompareTo(q.along));
            foreach (var (a0, r0, y0, index) in asked)
            {
                if (onlyOnIt && (a0 < 0f || a0 > Length)) continue;

                float r = Mathf.Min(r0, (h - 2f * mg) * 0.5f, (Length - 2f * mg) * 0.5f);
                if (r < 0.001f) continue;

                float y = Mathf.Clamp(y0, r + mg, h - r - mg);
                float a = Mathf.Clamp(a0, r + mg, Length - r - mg);
                if (Holes.Count > 0)
                {
                    var last = Holes[Holes.Count - 1];
                    if (a - r < last.along + last.radius + mg) continue;
                }
                Holes.Add(new PlacedRimWallHole { along = a, radius = r, height = y, index = index });
            }
        }

        /// <summary>
        /// The cross lines the builder lays the wall along: this line's own, and round each
        /// porthole's circle at even turns — any of the line's own a hair from one of those left
        /// out, so no face comes out a sliver. Each with how far along the wall it is.
        /// </summary>
        internal void WithHoles(out List<RimWallStation> stations, out List<float> at)
        {
            stations = new List<RimWallStation>();
            at       = new List<float>();
            if (Holes.Count == 0)
            {
                stations.AddRange(st);
                for (int k = 0; k < st.Count; k++) at.Add(along[k]);
                return;
            }

            var extra = new List<float>();
            foreach (var hole in Holes)
                for (int k = 0; k <= RimWallHoleSteps; k++)
                    extra.Add(hole.along - hole.radius * Mathf.Cos(Mathf.PI * k / RimWallHoleSteps));

            const float Merge = 0.002f;
            var list = new List<(float a, RimWallStation s)>();
            for (int k = 0; k < st.Count; k++)
            {
                bool near = false;
                foreach (float e in extra) near |= Mathf.Abs(e - along[k]) < Merge;
                if (!near) list.Add((along[k], st[k]));
            }
            foreach (float e in extra) list.Add((e, StationAtAlong(e)));
            list.Sort((p, q) => p.a.CompareTo(q.a));

            foreach (var (a, s) in list) { at.Add(a); stations.Add(s); }
        }
    }

    /// <summary>
    /// A pool one end of a run meets, in the run's own local space — so a rim wall reaching that
    /// end carries on across the collar onto the pool's rim.
    /// </summary>
    public struct RimWallPool
    {
        public bool    present;

        /// <summary>The pool's centre, at its rim height.</summary>
        public Vector3 centre;

        public float   poolRadius;
        public float   rimWidth;

        /// <summary>The pool's own rim wall's thickness — 0 when the pool has none.</summary>
        public float   wallThickness;

        /// <summary>The pool's Rim Height as it builds it (<see cref="PoolLift"/>) — the run's
        /// wall lands on the pool's rim, which may stand off the run's own.</summary>
        public float   rimLift;
    }

    /// <summary>Lowest a rim wall is built.</summary>
    public const float RimWallMinHeight = 0.01f;

    /// <summary>Thinnest a rim wall is built, as a share of the rim's width.</summary>
    public const float RimWallMinThickness = 0.05f;

    // Where a river's wall carries on into a pool that has a wall of its own, it stops this far
    // short of that wall's face — inside it, so the two faces never lie on top of each other.
    private const float RimWallTuck = 0.002f;

    // The top is one part; the faces that show another; the foot standing on the rim a third —
    // so the line the wall meets the rim along is a seam.
    private const int RimWallTopPart    = 0;
    private const int RimWallFacePart   = 1;
    private const int RimWallBuriedPart = 2;

    // The inside of a porthole — its own part, so it meets the wall's faces at a seam.
    private const int RimWallPortholePart = 4;

    // A cross line of a wall: its foot on the river's side and on the far side, each on the rim's
    // own surface, the height of its top and of the rim top under it, and where it is along the
    // line it was laid down by (arc on a run, angle round a pool) — see RimWallLine.
    internal struct RimWallStation
    {
        public Vector3 inner;
        public Vector3 outer;
        public float   top;
        public float   rim;
        public float   key;
    }

    // How far below the rim top the rim's surface is, this far out from the channel edge — 0
    // across a flat rim, falling into a rounded one's corners.
    private static float RimFall(RiverProfile profile, float fromInner) =>
        SectionCut(profile, profile.innerWidth * 0.5f + Mathf.Clamp(fromInner, 0f, profile.rimWidth));

    // ══════════════════════════════════════════════════════════════
    // ON A RUN
    // ══════════════════════════════════════════════════════════════

    private static void BuildRimWall(MeshBuild b, RunGrid grid, RimWall wall,
                                     RimWallPool poolAtStart, RimWallPool poolAtEnd,
                                     RiverRunShadingSettings shading)
    {
        var line = RunLine(grid, wall, poolAtStart, poolAtEnd);
        if (line == null) return;

        b.NextLabel = "Rim Wall";
        BuildRimWallBox(b, line, shading);
        b.NextLabel = null;
    }

    /// <summary>
    /// A run's stretch of rim wall as the builder lays it down, with its portholes placed — for
    /// the designer to find where its portholes and carvings are. Null where nothing is built.
    /// </summary>
    public static RimWallLine RunRimWallLine(RiverProfile profile, IList<Vector3> centres, IList<Vector3> forwards,
                                             float edge, RimWall wall, RimWallPool poolAtStart, RimWallPool poolAtEnd)
    {
        if (profile == null || centres == null || forwards == null || centres.Count < 2) return null;
        var grid = new RunGrid(profile, centres, forwards, Mathf.Max(edge, 0.005f));
        return grid.Rings < 2 ? null : RunLine(grid, wall, poolAtStart, poolAtEnd);
    }

    private static RimWallLine RunLine(RunGrid grid, RimWall wall, RimWallPool poolAtStart, RimWallPool poolAtEnd)
    {
        var   profile = grid.profile;
        float rim     = profile.rimWidth;
        if (rim <= 0.0001f) return null;

        int side = wall.side >= 0 ? 1 : -1;

        float s0 = ArcOnCentreline(grid, wall.from);
        float s1 = ArcOnCentreline(grid, wall.to);
        if (s0 > s1) (s0, s1) = (s1, s0);
        if (s1 - s0 < 1e-4f) return null;

        float thickness = Mathf.Clamp(wall.thickness, RimWallMinThickness, 1f);
        float height    = Mathf.Max(wall.height, RimWallMinHeight);
        float inset     = rim * (1f - thickness) * 0.5f;
        float fallIn    = RimFall(profile, inset);
        float fallOut   = RimFall(profile, rim - inset);

        var stations = new List<RimWallStation>();
        void Add(float s)
        {
            var     w     = StationAt(grid, s);
            Vector3 d     = w.r * side;
            float   rimY  = w.c.y;
            Vector3 inner = w.c + d * (w.halfOuter - rim + inset);
            Vector3 outer = w.c + d * (w.halfOuter - inset);
            inner.y = rimY - fallIn;
            outer.y = rimY - fallOut;
            stations.Add(new RimWallStation { inner = inner, outer = outer, top = rimY + height, rim = rimY, key = s });
        }

        Add(s0);
        for (int j = 0; j < grid.Rings; j++)
            if (grid.arc[j] > s0 + 1e-4f && grid.arc[j] < s1 - 1e-4f) Add(grid.arc[j]);
        Add(s1);

        // Carried on into a pool the run stops short of, when the wall reaches that end. Keyed
        // on past the run's end by how far it reaches, so a node's place on the line holds.
        float Reach(RimWallStation p, RimWallStation q)
        {
            Vector3 d = (p.inner + p.outer - q.inner - q.outer) * 0.5f;
            d.y = 0f;
            return d.magnitude;
        }

        int last = grid.Rings - 1;
        if (poolAtStart.present && s0 <= grid.arc[0] + 1e-4f &&
            IntoPool(grid, 0, -1, side, inset, height, fallIn, fallOut, thickness, poolAtStart, out var into))
        {
            into.key = s0 - Reach(into, stations[0]);
            stations.Insert(0, into);
        }
        if (poolAtEnd.present && s1 >= grid.arc[last] - 1e-4f &&
            IntoPool(grid, last, 1, side, inset, height, fallIn, fallOut, thickness, poolAtEnd, out into))
        {
            into.key = s1 + Reach(into, stations[stations.Count - 1]);
            stations.Add(into);
        }

        var line = new RimWallLine(stations, false, height) { keyOf = p => ArcOnCentreline(grid, p) };

        var asked = new List<(float, float, float, int)>();
        if (wall.holes != null)
            foreach (var hole in wall.holes)
                asked.Add((line.AlongOf(hole.node, hole.along), hole.radius, hole.height, hole.index));
        line.Resolve(asked, false);
        return line;
    }

    /// <summary>
    /// The wall's cross line where it reaches a pool from ring <paramref name="ring"/> — straight
    /// on from the run's end (<paramref name="way"/> +1 off its last ring, -1 back off its first),
    /// each edge of the wall stopping where it meets the circle the pool's wall stands inside: its
    /// foot band on the pool's rim, or tucked just inside the pool's own wall where it has one.
    /// </summary>
    private static bool IntoPool(RunGrid grid, int ring, int way, int side, float inset, float height,
                                 float fallIn, float fallOut, float thickness, RimWallPool pool,
                                 out RimWallStation station)
    {
        station = default;

        Vector3 c   = grid.centre[ring];
        Vector3 d   = grid.right[ring] * side;
        Vector3 fwd = Vector3.Cross(grid.right[ring], Vector3.up) * way;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 1e-8f) return false;
        fwd.Normalize();

        float half = grid.HalfInnerAt(ring);
        float rim  = grid.profile.rimWidth;

        // The band the pool's own wall stands in, or this wall's where the pool has none.
        float poolShare = pool.wallThickness > 0f ? Mathf.Clamp(pool.wallThickness, RimWallMinThickness, 1f)
                                                  : thickness;
        float reach = pool.poolRadius + pool.rimWidth * (1f - poolShare) * 0.5f
                    + (pool.wallThickness > 0f ? RimWallTuck : 0f);

        bool Hit(float across, out Vector3 at)
        {
            at = c + d * across;
            float ax = at.x - pool.centre.x, az = at.z - pool.centre.z;
            float along = ax * fwd.x + az * fwd.z;
            float far   = ax * ax + az * az - reach * reach;
            float disc  = along * along - far;
            if (far <= 0f || along >= 0f || disc < 0f) return false;   // already inside, or heading away

            float t = -along - Mathf.Sqrt(disc);
            at += fwd * t;
            return true;
        }

        if (!Hit(half + inset, out Vector3 inner) || !Hit(half + rim - inset, out Vector3 outer))
            return false;

        // The falls are off the run's own rim top; this station stands on the pool's, which takes
        // its Rim Height from the first river at it and may not be the run's.
        float step = pool.rimLift - grid.profile.RimLift;
        inner.y = pool.centre.y - fallIn + step;
        outer.y = pool.centre.y - fallOut + step;
        station = new RimWallStation { inner = inner, outer = outer, top = pool.centre.y + height,
                                       rim = pool.centre.y };
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // ON A POOL
    // ══════════════════════════════════════════════════════════════

    // Where a river comes in through a pool's wall: the gap's two ends round the circle, at the
    // wall's river-side face and at its far face. Angles are measured anticlockwise seen from
    // above, from +x towards +z.
    private struct RimWallGap
    {
        public float innerFrom, innerTo;
        public float outerFrom, outerTo;
    }

    /// <summary>
    /// The wall on a pool's rim, all the way round and open where each river comes in, in the
    /// pool's own local space (rim top at y = 0). <paramref name="thickness"/> is the share of
    /// the rim's width it takes, in the middle of the rim; each opening is cut along the same
    /// share of the arriving river's rim, where that river's own wall would stand.
    /// </summary>
    /// <param name="doorways">One per mouth, in the same order: true where that mouth is closed
    /// by a doorway — the wall carried across it with <paramref name="door"/>'s keyhole cut
    /// through. Null for none.</param>
    /// <param name="holes">Its portholes, each placed round the wall clockwise from its north
    /// point. Null for none.</param>
    public static Mesh BuildPoolRimWall(RiverProfile profile, float poolRadius, IList<PoolMouth> mouths,
                                        float height, float thickness, float edge,
                                        RiverRunShadingSettings shading = null,
                                        IList<bool> doorways = null, PoolDoorway door = default,
                                        IList<RimWallHole> holes = null)
    {
        var b = new MeshBuild { NextDesignation = StoneDesignation.RimWalls };
        if (profile == null || profile.rimWidth <= 0.0001f) return b.ToMesh("PoolRimWall");

        edge       = Mathf.Max(edge, 0.005f);
        poolRadius = Mathf.Max(poolRadius, 0.01f);
        thickness  = Mathf.Clamp(thickness, RimWallMinThickness, 1f);
        height     = Mathf.Max(height, RimWallMinHeight);

        float rim     = profile.rimWidth;
        float inset   = rim * (1f - thickness) * 0.5f;
        float rIn     = poolRadius + inset;
        float rOut    = poolRadius + rim - inset;
        float fallIn  = RimFall(profile, inset);
        float fallOut = RimFall(profile, rim - inset);

        var doors = new List<PoolMouth>();
        var lines = PoolLines(profile, poolRadius, mouths, height, thickness, edge, holes, doorways, doors);

        b.NextLabel = "Rim Wall";
        foreach (var line in lines) BuildRimWallBox(b, line, shading);

        foreach (var mouth in doors)
            BuildPoolDoorway(b, mouth, thickness, rIn, rOut, fallIn, fallOut, height, door, edge, shading);

        b.NextLabel       = null;
        b.NextKind        = 0f;
        b.NextPart        = 0;
        b.NextDesignation = StoneDesignation.None;

        // Built with the rim top flat at y = 0, as the pool is.
        b.ShadeSeams(null, 0f);
        return b.ToMesh("PoolRimWall");
    }

    /// <summary>
    /// A pool's rim wall as the builder lays it down — one line right round, or one per stretch
    /// between the rivers' mouths — with its portholes placed, in the pool's own space. For the
    /// designer to find where its portholes and carvings are.
    /// </summary>
    public static List<RimWallLine> PoolRimWallLines(RiverProfile profile, float poolRadius, IList<PoolMouth> mouths,
                                                     float height, float thickness, float edge,
                                                     IList<RimWallHole> holes = null)
    {
        if (profile == null || profile.rimWidth <= 0.0001f) return new List<RimWallLine>();
        return PoolLines(profile, Mathf.Max(poolRadius, 0.01f), mouths, Mathf.Max(height, RimWallMinHeight),
                         Mathf.Clamp(thickness, RimWallMinThickness, 1f), Mathf.Max(edge, 0.005f), holes, null, null);
    }

    private static List<RimWallLine> PoolLines(RiverProfile profile, float poolRadius, IList<PoolMouth> mouths,
                                               float height, float thickness, float edge,
                                               IList<RimWallHole> holes, IList<bool> doorways, List<PoolMouth> doors)
    {
        float rim     = profile.rimWidth;
        float inset   = rim * (1f - thickness) * 0.5f;
        float rIn     = poolRadius + inset;
        float rOut    = poolRadius + rim - inset;
        float rMid    = (rIn + rOut) * 0.5f;
        float fallIn  = RimFall(profile, inset);
        float fallOut = RimFall(profile, rim - inset);

        var gaps = new List<RimWallGap>();
        if (mouths != null)
            for (int m = 0; m < mouths.Count; m++)
            {
                if (!PoolWallGap(mouths[m], thickness, rIn, rOut, out var gap)) continue;
                gaps.Add(gap);
                if (doors != null && doorways != null && m < doorways.Count && doorways[m]) doors.Add(mouths[m]);
            }
        gaps.Sort((p, q) => p.innerFrom.CompareTo(q.innerFrom));

        RimWallStation At(float innerAngle, float outerAngle) => new RimWallStation
        {
            inner = new Vector3(Mathf.Cos(innerAngle) * rIn,  -fallIn,  Mathf.Sin(innerAngle) * rIn),
            outer = new Vector3(Mathf.Cos(outerAngle) * rOut, -fallOut, Mathf.Sin(outerAngle) * rOut),
            top   = height,
            rim   = 0f,
            key   = (innerAngle + outerAngle) * 0.5f * rMid,
        };

        // Angles run anticlockwise seen from above from +x; north (+z) is a quarter turn round.
        // A porthole's place is round the wall clockwise from north.
        float period   = TwoPi * rMid;
        float northKey = Mathf.PI * 0.5f * rMid;

        RimWallLine Line(List<RimWallStation> stations, bool loop)
        {
            var line = new RimWallLine(stations, loop, height) { period = period, northKey = northKey };
            var asked = new List<(float, float, float, int)>();
            if (holes != null)
                foreach (var hole in holes)
                    asked.Add((line.AlongOf(Vector3.zero, hole.along), hole.radius, hole.height, hole.index));
            line.Resolve(asked, true);
            return line;
        }

        var lines = new List<RimWallLine>();
        if (gaps.Count == 0)
        {
            // Right round. It starts opposite the first porthole, so none sits across where it
            // closes on itself.
            float start = 0f;
            if (holes != null && holes.Count > 0)
                start = (northKey - holes[0].along) / rMid + Mathf.PI;

            int n = Mathf.Max(12, Mathf.CeilToInt(TwoPi * rOut / edge));
            var ring = new List<RimWallStation>(n);
            for (int k = 0; k < n; k++)
            {
                float a = start + TwoPi * k / n;
                ring.Add(At(a, a));
            }
            lines.Add(Line(ring, true));
        }
        else
        {
            // A stretch of wall from the end of each gap to the start of the next, round the circle.
            for (int g = 0; g < gaps.Count; g++)
            {
                var from = gaps[g];
                var to   = gaps[(g + 1) % gaps.Count];
                float wrap = g + 1 < gaps.Count ? 0f : TwoPi;

                // With one gap, from and to are the same one: the wall runs right round from its
                // far end back to its near end.
                float innerA = from.innerTo, innerZ = to.innerFrom + wrap;
                float outerA = from.outerTo, outerZ = to.outerFrom + wrap;
                if (innerZ - innerA < 1e-4f || outerZ - outerA < 1e-4f) continue;   // two gaps meet

                float longest = Mathf.Max((innerZ - innerA) * rIn, (outerZ - outerA) * rOut);
                int   steps   = Mathf.Max(1, Mathf.CeilToInt(longest / edge));

                var stretch = new List<RimWallStation>(steps + 1);
                for (int k = 0; k <= steps; k++)
                {
                    float t = (float)k / steps;
                    stretch.Add(At(Mathf.Lerp(innerA, innerZ, t), Mathf.Lerp(outerA, outerZ, t)));
                }
                lines.Add(Line(stretch, false));
            }
        }
        return lines;
    }

    /// <summary>
    /// Where one river comes in through the pool's wall: between the two lines its own wall
    /// would stand along — the arriving river's rim, the same share of it the pool's wall takes —
    /// out to the far side of that band. False when the river is too wide to cut the circle.
    /// </summary>
    private static bool PoolWallGap(PoolMouth mouth, float thickness, float rIn, float rOut,
                                    out RimWallGap gap)
    {
        gap = default;

        Vector3 dir = mouth.direction;
        dir.y = 0f;
        if (mouth.profile == null || dir.sqrMagnitude < 1e-8f) return false;
        dir.Normalize();

        var   p     = mouth.profile;
        float reach = p.innerWidth * 0.5f + p.rimWidth - p.rimWidth * (1f - thickness) * 0.5f;

        // Across the mouth, its lines are where the run's cross axis reaches ±reach.
        Vector3 right  = Vector3.Cross(Vector3.up, dir);
        float   offset = mouth.centre.x * right.x + mouth.centre.z * right.z;

        bool Angle(float across, float radius, out float angle)
        {
            angle = 0f;
            float k = across + offset;
            if (Mathf.Abs(k) >= radius) return false;

            Vector3 at = right * k + dir * Mathf.Sqrt(radius * radius - k * k);
            angle = Mathf.Atan2(at.z, at.x);
            return true;
        }

        // Anticlockwise the right-hand line comes first: right is clockwise of the way out.
        if (!Angle( reach, rIn,  out float inFrom)  || !Angle(-reach, rIn,  out float inTo) ||
            !Angle( reach, rOut, out float outFrom) || !Angle(-reach, rOut, out float outTo))
            return false;

        inFrom = Mathf.Repeat(inFrom, TwoPi);
        while (inTo   < inFrom) inTo   += TwoPi;
        while (outFrom < inFrom - Mathf.PI) outFrom += TwoPi;
        while (outFrom > inFrom + Mathf.PI) outFrom -= TwoPi;
        while (outTo  < outFrom) outTo += TwoPi;

        gap = new RimWallGap { innerFrom = inFrom, innerTo = inTo, outerFrom = outFrom, outerTo = outTo };
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // DOORWAYS
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The keyhole cut through the wall where a doorway closes a pool's mouth — the arena door's
    /// silhouette, its foot as wide as the arriving river's channel. Heights are up from the rim top.
    /// </summary>
    public struct PoolDoorway
    {
        public float headRadius;
        public float headHeight;          // the head's centre, up from the rim top; the body follows it
        public float neckWidth;
        public float shoulderWidth;       // 0, or no wider than the neck: no shoulders
        public float smoothness;          // 0 to ArenaDoorMesh.MaxSmoothness: shoulder sweep, and neck length above 1
    }

    // The keyhole a doorway is cut to, its foot <paramref name="half"/> either side of the middle:
    // the head where the doorway puts it, the waist a neck's rise under it (longer the smoother),
    // the top a radius above.
    private static List<Vector2> DoorwayKeyhole(float half, PoolDoorway door, float edge)
    {
        float radius = Mathf.Max(0.001f, door.headRadius);
        float centre = Mathf.Max(0f, door.headHeight);
        return ArenaDoorMesh.KeyholeOutline(half,
                                            Mathf.Max(0.001f, door.neckWidth * 0.5f),
                                            ArenaDoorMesh.KeyholeWaistUnderHead(centre, radius, door.smoothness),
                                            radius, centre + radius, edge,
                                            Mathf.Max(0f, door.shoulderWidth * 0.5f),
                                            door.smoothness);
    }

    // The inside of the keyhole — its own part, so it meets the wall's faces at a seam.
    private const int RimWallDoorPart = 3;

    // One edge bounding the wall's solid in a strip: the foot, the top, or a keyhole edge.
    private enum DoorwayBound { Foot, Top, Keyhole }

    private struct DoorwayLine
    {
        public DoorwayBound bound;
        public float        ya, yb;   // its height at the strip's two sides
        public float Mid => (ya + yb) * 0.5f;
    }

    /// <summary>
    /// The wall carried across a pool's mouth with a keyhole cut through it. Seen along the
    /// river it is the gap the wall leaves — the arriving river's wall lines either side, the
    /// foot to the wall's top — less the keyhole standing on the channel. Its two faces lie on
    /// the wall's own two circles, so it reads as the wall closing over the mouth, and its sides
    /// land exactly on the ends of the wall either side.
    ///
    /// Built as upright strips across the mouth: at every station where anything changes — a
    /// keyhole corner, a crossing of the wall's top — and at least every <paramref name="edge"/>,
    /// so the faces bend round the circle the way the wall's own do. Within a strip no edge
    /// starts or stops, so the solid there is a stack of plain four-sided pieces.
    /// </summary>
    private static void BuildPoolDoorway(MeshBuild b, PoolMouth mouth, float thickness, float rIn, float rOut,
                                         float fallIn, float fallOut, float height, PoolDoorway door,
                                         float edge, RiverRunShadingSettings shading)
    {
        Vector3 dir = mouth.direction;
        dir.y = 0f;
        if (mouth.profile == null || dir.sqrMagnitude < 1e-8f) return;
        dir.Normalize();

        var   p      = mouth.profile;
        float reach  = p.innerWidth * 0.5f + p.rimWidth - p.rimWidth * (1f - thickness) * 0.5f;
        float half   = p.innerWidth * 0.5f;
        Vector3 right  = Vector3.Cross(Vector3.up, dir);
        float   offset = mouth.centre.x * right.x + mouth.centre.z * right.z;
        if (Mathf.Abs(offset) + reach >= rIn || half <= 0.0001f) return;

        // The keyhole, closed along the rim top under it.
        var hole = DoorwayKeyhole(half, door, edge);
        if (hole.Count < 3) return;

        // Corners and crossings closer than a millimetre are one: anything finer builds faces
        // too small for MeshBuild to keep, and leaves a hole where they should be.
        const float Merge = 0.001f;

        // Corners closer together than twice that are one — where a flat shoulder runs into the
        // neck, say. Twice, because two corners a station apart are then far enough apart up it
        // that the faces between them keep. The two feet stay exactly where they are.
        const float Apart = 2f * Merge;
        {
            Vector2 lastFoot = hole[hole.Count - 1];
            var kept = new List<Vector2>(hole.Count) { hole[0] };
            for (int i = 1; i < hole.Count - 1; i++)
                if ((hole[i] - kept[kept.Count - 1]).sqrMagnitude >= Apart * Apart) kept.Add(hole[i]);
            if (kept.Count > 1 && (lastFoot - kept[kept.Count - 1]).sqrMagnitude < Apart * Apart)
                kept.RemoveAt(kept.Count - 1);
            kept.Add(lastFoot);
            hole = kept;
            if (hole.Count < 3) return;
        }

        // A corner that close to the wall's top, or to the rim top it stands on, is on it. Where
        // the outline crosses the top becomes a corner of its own, exactly at the top, so within
        // a strip no edge crosses it.
        for (int i = 0; i < hole.Count; i++)
        {
            if (Mathf.Abs(hole[i].y - height) < Apart) hole[i] = new Vector2(hole[i].x, height);
            else if (hole[i].y < Apart)              hole[i] = new Vector2(hole[i].x, 0f);
        }
        var cut = new List<Vector2>(hole.Count + 4);
        for (int i = 0; i < hole.Count; i++)
        {
            Vector2 a = hole[i], c = hole[(i + 1) % hole.Count];
            cut.Add(a);
            if ((a.y - height) * (c.y - height) < 0f)
                cut.Add(new Vector2(Mathf.Lerp(a.x, c.x, (height - a.y) / (c.y - a.y)), height));
        }
        hole = cut;
        int nh = hole.Count;

        // Every station across the mouth: where anything changes, and then enough more between
        // them for the faces to bend round the circle — kept clear of the others, so no strip
        // comes out a sliver.
        var xs = new List<float> { -reach, reach };
        foreach (var a in hole)
            if (a.x > -reach && a.x < reach) xs.Add(a.x);
        xs.Sort();
        var stations = new List<float>();
        foreach (float x in xs)
            if (stations.Count == 0 || x - stations[stations.Count - 1] > Merge) stations.Add(x);
        if (stations.Count < 2) return;
        if (reach - stations[stations.Count - 1] > 0f) stations[stations.Count - 1] = reach;   // the end stays put

        // A keyhole corner merged into a station sits on it exactly.
        for (int i = 0; i < nh; i++)
        {
            float best = float.MaxValue, at = hole[i].x;
            foreach (float x in stations)
                if (Mathf.Abs(hole[i].x - x) < best) { best = Mathf.Abs(hole[i].x - x); at = x; }
            if (best <= Merge * 1.0001f) hole[i] = new Vector2(at, hole[i].y);
        }

        var fill = new List<float>();
        for (int i = 0; i + 1 < stations.Count; i++)
        {
            float x0 = stations[i], x1 = stations[i + 1];
            int   n  = Mathf.CeilToInt((x1 - x0) / edge - 0.25f);
            for (int k = 1; k < n; k++) fill.Add(Mathf.Lerp(x0, x1, (float)k / n));
        }
        stations.AddRange(fill);
        stations.Sort();

        // Exactly the corner's own height at its own station, so neighbouring strips share it.
        float EdgeY(Vector2 a, Vector2 c, float x)
        {
            if (x == a.x) return a.y;
            if (x == c.x) return c.y;
            return Mathf.Lerp(a.y, c.y, (x - a.x) / (c.x - a.x));
        }

        // On the wall's river-side circle (front) or its far one; the foot sits on the rim's surface.
        Vector3 At(float x, float y, bool front)
        {
            float r  = front ? rIn : rOut;
            float k  = x + offset;
            Vector3 at = right * k + dir * Mathf.Sqrt(Mathf.Max(0f, r * r - k * k));
            at.y = y <= 1e-6f ? -(front ? fallIn : fallOut) : y;
            return at;
        }

        float Kind(System.Func<RiverRunShadingSettings, StoneFaceKind> pick) =>
            shading != null ? (float)pick(shading) : 0f;

        void Style(DoorwayBound bound)
        {
            b.NextDesignation = bound == DoorwayBound.Keyhole ? StoneDesignation.PoolDoorways
                                                              : StoneDesignation.RimWalls;
            b.NextLabel = bound == DoorwayBound.Foot    ? null
                        : bound == DoorwayBound.Keyhole ? "Doorway" : "Rim Wall";
            b.NextPart  = bound == DoorwayBound.Foot    ? RimWallBuriedPart
                        : bound == DoorwayBound.Keyhole ? RimWallDoorPart : RimWallTopPart;
            b.NextKind  = bound == DoorwayBound.Foot    ? 0f
                        : bound == DoorwayBound.Keyhole ? Kind(s => s.poolDoorway)
                                                        : Kind(s => s.rimWallTop);
        }

        // The solid in each strip, as stacked pieces between a lower and an upper line.
        int strips = stations.Count - 1;
        var solid  = new List<(DoorwayLine lo, DoorwayLine hi)>[strips];
        for (int s = 0; s < strips; s++)
        {
            float xa = stations[s], xb = stations[s + 1];

            var crossing = new List<DoorwayLine>();
            for (int i = 0; i < nh; i++)
            {
                Vector2 a = hole[i], c = hole[(i + 1) % nh];
                if (Mathf.Abs(c.x - a.x) < 1e-9f) continue;
                if (Mathf.Min(a.x, c.x) > xa + 1e-7f || Mathf.Max(a.x, c.x) < xb - 1e-7f) continue;
                crossing.Add(new DoorwayLine { bound = DoorwayBound.Keyhole,
                                               ya = EdgeY(a, c, xa), yb = EdgeY(a, c, xb) });
            }
            crossing.Sort((u, v) => u.Mid.CompareTo(v.Mid));

            var pieces = new List<(DoorwayLine lo, DoorwayLine hi)>
            {
                (new DoorwayLine { bound = DoorwayBound.Foot, ya = 0f,     yb = 0f },
                 new DoorwayLine { bound = DoorwayBound.Top,  ya = height, yb = height }),
            };

            // Inside the keyhole between each pair of its edges, taken out of the wall.
            for (int i = 0; i + 1 < crossing.Count; i += 2)
            {
                var hl = crossing[i];
                var hh = crossing[i + 1];
                var kept = new List<(DoorwayLine lo, DoorwayLine hi)>();
                foreach (var (lo, hi) in pieces)
                {
                    if (hh.Mid <= lo.Mid || hl.Mid >= hi.Mid) { kept.Add((lo, hi)); continue; }
                    if (hl.Mid > lo.Mid) kept.Add((lo, hl));
                    if (hh.Mid < hi.Mid) kept.Add((hh, hi));
                }
                pieces = kept;
            }

            // A wedge thinner than this at both sides — where the head just crosses the wall's
            // top — is left out: MeshBuild would drop its faces anyway, and the upright faces at
            // the stations close over it, being worked out from what is kept.
            pieces.RemoveAll(q => q.hi.ya - q.lo.ya < 2f * Merge && q.hi.yb - q.lo.yb < 2f * Merge);
            solid[s] = pieces;
        }

        // Where the strip beside has a corner partway up this one's side, this one's face takes
        // that corner too, so the two meet edge to edge rather than at a T.
        List<float> Between(List<(DoorwayLine lo, DoorwayLine hi)> beside, bool theirEnd, float y0, float y1)
        {
            var ys = new List<float>();
            if (beside == null) return ys;
            foreach (var (lo, hi) in beside)
                foreach (float y in new[] { theirEnd ? lo.yb : lo.ya, theirEnd ? hi.yb : hi.ya })
                    if (y > y0 + 1e-6f && y < y1 - 1e-6f && !ys.Contains(y)) ys.Add(y);
            ys.Sort();
            return ys;
        }

        for (int s = 0; s < strips; s++)
        {
            float xa = stations[s], xb = stations[s + 1];

            Vector3 radial = At((xa + xb) * 0.5f, 1f, true);
            radial.y = 0f;
            radial.Normalize();

            foreach (var (lo, hi) in solid[s])
            {
                // The two faces, on the wall's two circles, with every corner either side has.
                var up   = Between(s + 1 < strips ? solid[s + 1] : null, false, lo.yb, hi.yb);
                var down = Between(s > 0 ? solid[s - 1] : null, true, lo.ya, hi.ya);

                foreach (bool front in new[] { true, false })
                {
                    var leftSide  = new List<float> { lo.ya };
                    leftSide.AddRange(down);
                    leftSide.Add(hi.ya);
                    var rightSide = new List<float> { lo.yb };
                    rightSide.AddRange(up);
                    rightSide.Add(hi.yb);

                    b.NextDesignation = StoneDesignation.RimWalls;
                    b.NextLabel = "Rim Wall";
                    b.NextPart  = RimWallFacePart;
                    b.NextKind  = front ? Kind(s2 => s2.rimWallRiverFace) : Kind(s2 => s2.rimWallOuterFace);
                    DoorwayStripFace(b, leftSide.ConvertAll(y => At(xa, y, front)),
                                        rightSide.ConvertAll(y => At(xb, y, front)),
                                        front ? -radial : radial);
                }

                // Under it and over it, through the wall's thickness.
                float dx = xb - xa;
                Style(lo.bound);
                DoorwayFace(b, At(xa, lo.ya, true), At(xb, lo.yb, true),
                               At(xb, lo.yb, false), At(xa, lo.ya, false),
                               right * (lo.yb - lo.ya) - Vector3.up * dx);
                Style(hi.bound);
                DoorwayFace(b, At(xa, hi.ya, true), At(xb, hi.yb, true),
                               At(xb, hi.yb, false), At(xa, hi.ya, false),
                               -right * (hi.yb - hi.ya) + Vector3.up * dx);
            }
        }

        // Upright faces at the stations, wherever the solid on one side does not carry on to the
        // other — the two ends, landing on the wall's own ends, and any upright keyhole edge.
        for (int i = 0; i < stations.Count; i++)
        {
            float x = stations[i];
            var left  = i > 0      ? solid[i - 1] : null;
            var rightS = i < strips ? solid[i]     : null;

            var ys = new List<float>();
            if (left  != null) foreach (var (lo, hi) in left)   { ys.Add(lo.yb); ys.Add(hi.yb); }
            if (rightS != null) foreach (var (lo, hi) in rightS) { ys.Add(lo.ya); ys.Add(hi.ya); }
            ys.Sort();

            bool In(List<(DoorwayLine lo, DoorwayLine hi)> pieces, float y, bool atEnd)
            {
                if (pieces == null) return false;
                foreach (var (lo, hi) in pieces)
                {
                    float y0 = atEnd ? lo.yb : lo.ya, y1 = atEnd ? hi.yb : hi.ya;
                    if (y > y0 && y < y1) return true;
                }
                return false;
            }

            bool end = i == 0 || i == strips;
            for (int k = 0; k + 1 < ys.Count; k++)
            {
                float u = ys[k], v = ys[k + 1];
                if (v - u < 1e-6f) continue;
                float m = (u + v) * 0.5f;
                bool inL = In(left, m, true), inR = In(rightS, m, false);
                if (inL == inR) continue;

                if (end)
                {
                    b.NextDesignation = StoneDesignation.RimWalls;
                    b.NextLabel = "Rim Wall";
                    b.NextPart  = RimWallFacePart;
                    b.NextKind  = Kind(s => s.rimWallEnds);
                }
                else Style(DoorwayBound.Keyhole);

                DoorwayFace(b, At(x, u, true), At(x, v, true), At(x, v, false), At(x, u, false),
                            inL ? right : -right);
            }
        }

        b.NextDesignation = StoneDesignation.RimWalls;
        b.NextLabel = "Rim Wall";
        b.NextPart  = 0;
        b.NextKind  = 0f;
    }

    // A four-cornered face of a doorway, any two corners of which may meet — the strips narrow to
    // a point where a keyhole edge touches another line.
    private static void DoorwayFace(MeshBuild b, Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 facing)
        => DoorwayFace(b, new List<Vector3> { a, c, d, e }, facing);

    // The same for a face with corners partway along its sides, which lie on those sides' lines.
    private static void DoorwayFace(MeshBuild b, List<Vector3> corners, Vector3 facing)
    {
        var poly = new List<Vector3>(corners.Count);
        foreach (var q in corners)
            if (poly.Count == 0 || (poly[poly.Count - 1] - q).sqrMagnitude > 1e-12f) poly.Add(q);
        if (poly.Count > 1 && (poly[0] - poly[poly.Count - 1]).sqrMagnitude <= 1e-12f)
            poly.RemoveAt(poly.Count - 1);
        if (poly.Count >= 3) EmitFacingConvex(b, poly, facing);
    }

    // A strip's face between its two upright sides, each walked foot to top with every corner
    // on it — zipped up from the bottom, always stepping the side whose next corner is lower, so
    // corners partway up either side are met edge to edge and no triangle lies flat along a side.
    private static void DoorwayStripFace(MeshBuild b, List<Vector3> left, List<Vector3> right, Vector3 facing)
    {
        void Tri(Vector3 p, Vector3 q, Vector3 r)
        {
            if (Vector3.Cross(q - p, r - p).sqrMagnitude > 1e-14f) FacingTri(b, p, q, r, facing);
        }

        int i = 0, j = 0;
        while (i < left.Count - 1 || j < right.Count - 1)
        {
            bool stepLeft = j >= right.Count - 1 ||
                            (i < left.Count - 1 && left[i + 1].y <= right[j + 1].y);
            if (stepLeft) { Tri(left[i], left[i + 1], right[j]);  i++; }
            else          { Tri(left[i], right[j + 1], right[j]); j++; }
        }
    }

    // ══════════════════════════════════════════════════════════════
    // SOUL FISH GATES
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The gate filling each doorway of a Soul Fish Area pool: the keyhole the doorway cuts,
    /// filled in, standing in the middle of the wall's thickness and held to the wall's top. One
    /// mesh for all of a pool's doorways, in the pool's own local space as the wall is. UVs are
    /// in world units — across the mouth and up from the rim top — so a grid drawn on it keeps
    /// its size whatever the doorway's.
    ///
    /// <paramref name="drop"/> is how far under the rim top the gate's foot goes — down past the
    /// water, so nothing swims under it. The keyhole's sides carry on straight down to it.
    /// </summary>
    public static Mesh BuildPoolDoorwayGates(RiverProfile profile, float poolRadius, IList<PoolMouth> mouths,
                                             float height, float thickness, float edge,
                                             IList<bool> doorways, PoolDoorway door, float drop = 0f)
    {
        var mesh = new Mesh { name = "PoolDoorwayGates" };
        if (profile == null || profile.rimWidth <= 0.0001f || mouths == null || doorways == null) return mesh;

        edge       = Mathf.Max(edge, 0.005f);
        poolRadius = Mathf.Max(poolRadius, 0.01f);
        thickness  = Mathf.Clamp(thickness, RimWallMinThickness, 1f);
        height     = Mathf.Max(height, RimWallMinHeight);

        float rim   = profile.rimWidth;
        float inset = rim * (1f - thickness) * 0.5f;
        float rMid  = poolRadius + rim * 0.5f;
        float fall  = RimFall(profile, rim * 0.5f);
        float rIn   = poolRadius + inset;
        float foot  = Mathf.Max(fall, drop);

        var verts = new List<Vector3>();
        var uvs   = new List<Vector2>();
        var norms = new List<Vector3>();
        var tris  = new List<int>();

        for (int m = 0; m < mouths.Count && m < doorways.Count; m++)
        {
            if (!doorways[m]) continue;
            var mouth = mouths[m];

            Vector3 dir = mouth.direction;
            dir.y = 0f;
            if (mouth.profile == null || dir.sqrMagnitude < 1e-8f) continue;
            dir.Normalize();

            var   p      = mouth.profile;
            float reach  = p.innerWidth * 0.5f + p.rimWidth - p.rimWidth * (1f - thickness) * 0.5f;
            float half   = p.innerWidth * 0.5f;
            Vector3 right  = Vector3.Cross(Vector3.up, dir);
            float   offset = mouth.centre.x * right.x + mouth.centre.z * right.z;
            if (Mathf.Abs(offset) + reach >= rIn || half <= 0.0001f) continue;   // as the doorway itself

            var hole = DoorwayKeyhole(half, door, edge);
            hole = ClipBelow(hole, height);
            if (hole.Count < 3) continue;

            int first = verts.Count;
            foreach (var a in hole)
            {
                float   k  = a.x + offset;
                Vector3 at = right * k + dir * Mathf.Sqrt(Mathf.Max(0f, rMid * rMid - k * k));
                Vector3 radial = new Vector3(at.x, 0f, at.z).normalized;
                at.y = a.y <= 1e-6f ? -foot : a.y;
                verts.Add(at);
                uvs.Add(new Vector2(a.x, at.y));
                norms.Add(radial);
            }
            foreach (int i in EarClip(hole)) tris.Add(first + i);
        }

        mesh.SetVertices(verts);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(norms);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // The part of a closed outline at or under y = top — the keyhole's head cut off where it
    // rises past the wall, as the doorway leaves it open there.
    private static List<Vector2> ClipBelow(List<Vector2> outline, float top)
    {
        var kept = new List<Vector2>(outline.Count + 2);
        for (int i = 0; i < outline.Count; i++)
        {
            Vector2 a = outline[i], c = outline[(i + 1) % outline.Count];
            bool aIn = a.y <= top, cIn = c.y <= top;
            if (aIn) kept.Add(a);
            if (aIn != cIn) kept.Add(new Vector2(Mathf.Lerp(a.x, c.x, (top - a.y) / (c.y - a.y)), top));
        }

        // Corners closer than a tenth of a millimetre are one, or the clipping below finds no ear.
        var clean = new List<Vector2>(kept.Count);
        foreach (var q in kept)
            if (clean.Count == 0 || (clean[clean.Count - 1] - q).sqrMagnitude > 1e-8f) clean.Add(q);
        if (clean.Count > 1 && (clean[0] - clean[clean.Count - 1]).sqrMagnitude <= 1e-8f) clean.RemoveAt(clean.Count - 1);
        return clean;
    }

    // Triangles filling a plain closed outline, either way round, by cutting off one ear at a time.
    private static List<int> EarClip(List<Vector2> poly)
    {
        var tris = new List<int>();
        int n = poly.Count;
        if (n < 3) return tris;

        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = poly[i], c = poly[(i + 1) % n];
            area += a.x * c.y - c.x * a.y;
        }
        float turn = area >= 0f ? 1f : -1f;

        float Cross(Vector2 o, Vector2 a, Vector2 c) => (a.x - o.x) * (c.y - o.y) - (a.y - o.y) * (c.x - o.x);

        var left = new List<int>(n);
        for (int i = 0; i < n; i++) left.Add(i);

        int guard = n * n;
        while (left.Count > 3 && guard-- > 0)
        {
            bool cut = false;
            for (int i = 0; i < left.Count; i++)
            {
                int ia = left[(i + left.Count - 1) % left.Count], ib = left[i], ic = left[(i + 1) % left.Count];
                Vector2 a = poly[ia], b = poly[ib], c = poly[ic];

                float corner = Cross(a, b, c) * turn;
                if (corner < 0f) continue;                 // a dent, not an ear
                if (corner < 1e-12f) { left.RemoveAt(i); cut = true; break; }   // a straight run: drop the corner

                bool inside = false;
                foreach (int j in left)
                {
                    if (j == ia || j == ib || j == ic) continue;
                    Vector2 q = poly[j];
                    if (Cross(a, b, q) * turn >= 0f && Cross(b, c, q) * turn >= 0f && Cross(c, a, q) * turn >= 0f)
                    { inside = true; break; }
                }
                if (inside) continue;

                tris.Add(ia); tris.Add(ib); tris.Add(ic);
                left.RemoveAt(i);
                cut = true;
                break;
            }
            if (!cut) break;
        }
        if (left.Count == 3) { tris.Add(left[0]); tris.Add(left[1]); tris.Add(left[2]); }
        return tris;
    }

    // ══════════════════════════════════════════════════════════════
    // THE BOX
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// One closed wall along its cross lines: the top, the face on the river's side, the face
    /// away from it, the foot standing on the rim and — unless it goes right round in a
    /// <paramref name="loop"/> — its two ends.
    /// </summary>
    ///
    /// Portholes are cut the way a wall's are: every cross line carries each porthole's two
    /// heights — its lower and upper edge where the circle crosses that line, both at its centre
    /// where it doesn't — so the faces come up in bands, low to high, the same number on every
    /// cross line, and the band inside a porthole is left open with its floor and roof laid
    /// across the wall's thickness. Bands with no height outside a porthole lie flat and are
    /// dropped, so no edge ends partway along another.
    private static void BuildRimWallBox(MeshBuild b, RimWallLine line, RiverRunShadingSettings shading)
    {
        line.WithHoles(out var st, out var at);
        bool loop = line.loop;
        int  n    = st.Count;
        if (n < 2) return;

        string label = b.NextLabel;   // the foot is named nothing, so the name sits on what shows

        float Kind(System.Func<RiverRunShadingSettings, StoneFaceKind> pick) =>
            shading != null ? (float)pick(shading) : 0f;

        var iT = new Vector3[n]; var oT = new Vector3[n];
        var iF = new Vector3[n]; var oF = new Vector3[n];
        for (int k = 0; k < n; k++)
        {
            iF[k] = st[k].inner;
            oF[k] = st[k].outer;
            iT[k] = new Vector3(iF[k].x, st[k].top, iF[k].z);
            oT[k] = new Vector3(oF[k].x, st[k].top, oF[k].z);
        }

        // Each porthole's lower and upper edge at each cross line, the portholes taken low to
        // high. Where a porthole is not, both sit at its centre — or, inside another porthole
        // there, at that one's nearer edge, so the heights never cross.
        var holes = line.Holes;
        int m     = holes.Count;
        var order = new List<int>();
        for (int j = 0; j < m; j++) order.Add(j);
        order.Sort((p, q) => holes[p].height.CompareTo(holes[q].height));
        var rank = new int[m];   // each porthole's place low to high — ties kept apart by it
        for (int r = 0; r < m; r++) rank[order[r]] = r;

        var lo   = new float[n, m];
        var hi   = new float[n, m];
        var open = new bool[n, m];
        for (int k = 0; k < n; k++)
        {
            for (int j = 0; j < m; j++)
            {
                float du = at[k] - holes[j].along, r = holes[j].radius;
                if (Mathf.Abs(du) > r + 1e-5f) continue;
                float hh = Mathf.Sqrt(Mathf.Max(0f, r * r - du * du));
                float y  = st[k].rim + holes[j].height;
                lo[k, j] = y - hh;
                hi[k, j] = y + hh;
                open[k, j] = true;
            }
            for (int j = 0; j < m; j++)
            {
                if (open[k, j]) continue;
                float y = st[k].rim + holes[j].height;
                for (int i = 0; i < m; i++)
                    if (open[k, i])
                        // A hair off the edge is on it, so no sliver band is left.
                        y = rank[j] < rank[i] ? (y > lo[k, i] - 1e-3f ? lo[k, i] : y)
                                              : (y < hi[k, i] + 1e-3f ? hi[k, i] : y);
                lo[k, j] = hi[k, j] = y;
            }
        }

        Vector3 Up(Vector3 foot, float y) => new Vector3(foot.x, y, foot.z);

        int spans = loop ? n : n - 1;
        for (int k = 0; k < spans; k++)
        {
            int k2 = (k + 1) % n;

            Vector3 out3 = (oF[k] + oF[k2]) - (iF[k] + iF[k2]);
            out3.y = 0f;
            out3 = out3.sqrMagnitude < 1e-10f ? Vector3.right : out3.normalized;

            b.NextLabel = label;
            b.NextPart  = RimWallTopPart;
            b.NextKind  = Kind(s => s.rimWallTop);
            FacingQuad(b, iT[k], oT[k], oT[k2], iT[k2], Vector3.up);

            // The two faces, band by band from the foot up, each porthole's band left open.
            foreach (bool river in new[] { true, false })
            {
                Vector3[] foot = river ? iF : oF;
                Vector3[] top  = river ? iT : oT;
                Vector3   face = river ? -out3 : out3;

                b.NextLabel = label;
                b.NextPart  = RimWallFacePart;
                b.NextKind  = river ? Kind(s => s.rimWallRiverFace) : Kind(s => s.rimWallOuterFace);

                Vector3 fromA = foot[k], fromB = foot[k2];
                foreach (int j in order)
                {
                    Vector3 toA = Up(foot[k], lo[k, j]), toB = Up(foot[k2], lo[k2, j]);
                    FacingQuad(b, fromA, fromB, toB, toA, face);
                    fromA = Up(foot[k], hi[k, j]);
                    fromB = Up(foot[k2], hi[k2, j]);
                }
                FacingQuad(b, fromA, fromB, top[k2], top[k], face);
            }

            // The floor and roof of each porthole through this span, across the wall.
            b.NextLabel = "Porthole";
            b.NextPart  = RimWallPortholePart;
            b.NextKind  = Kind(s => s.rimWallPortholes);
            for (int j = 0; j < m; j++)
            {
                // Open at either end: where it is shut, floor and roof meet in one line.
                if (!open[k, j] && !open[k2, j]) continue;
                FacingQuad(b, Up(iF[k], lo[k, j]), Up(oF[k], lo[k, j]),
                              Up(oF[k2], lo[k2, j]), Up(iF[k2], lo[k2, j]), Vector3.up);
                FacingQuad(b, Up(iF[k], hi[k, j]), Up(oF[k], hi[k, j]),
                              Up(oF[k2], hi[k2, j]), Up(iF[k2], hi[k2, j]), Vector3.down);
            }

            b.NextPart  = RimWallBuriedPart;
            b.NextKind  = 0f;
            b.NextLabel = null;
            FacingQuad(b, iF[k], oF[k], oF[k2], iF[k2], Vector3.down);
        }

        if (!loop)
        {
            b.NextLabel = label;
            b.NextPart  = RimWallFacePart;
            b.NextKind  = Kind(s => s.rimWallEnds);
            foreach (int k in new[] { 0, n - 1 })
            {
                int     next  = k == 0 ? 1 : n - 2;
                Vector3 along = (iF[k] + oF[k]) - (iF[next] + oF[next]);
                along.y = 0f;
                if (m == 0)
                {
                    EmitFacingConvex(b, new List<Vector3> { iT[k], oT[k], oF[k], iF[k] }, along);
                    continue;
                }

                // With the faces' band heights along both its sides, so it meets them edge to edge.
                var left  = new List<Vector3> { iF[k] };
                var right = new List<Vector3> { oF[k] };
                foreach (int j in order)
                {
                    left.Add(Up(iF[k], lo[k, j]));  left.Add(Up(iF[k], hi[k, j]));
                    right.Add(Up(oF[k], lo[k, j])); right.Add(Up(oF[k], hi[k, j]));
                }
                left.Add(iT[k]);
                right.Add(oT[k]);
                DoorwayStripFace(b, left, right, along);
            }
        }

        b.NextLabel = label;
        b.NextPart  = 0;
        b.NextKind  = 0f;
    }
}
