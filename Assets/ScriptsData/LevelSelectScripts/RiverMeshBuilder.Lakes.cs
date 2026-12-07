using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// LAKES — a pool's section carried round a drawn shoreline instead of a circle.
///
/// The lake's section is the river's own, read across a channel twice the Shore Width wide with
/// the lake's Floor Depth: rim at the top (y = 0), a bank going down from the shoreline, flat floor
/// at the bottom. It is laid round the shoreline as RINGS — one ring per line of the section, each
/// the shoreline offset in (or out, for the rim) by that line's distance. Inside the last ring
/// the floor is a basin: the foot of the bank shrunk in evenly, ring by ring, each a little deeper
/// (see BuildLakeBasin).
///
/// Where a river arrives it is carried in as a CORRIDOR: a straight band the river's outer width
/// wide, from the run's last ring (which stands clear of the lake's outer edge) in along the way
/// the river was heading until the whole band is out on the floor. The rings give up everything
/// inside the band, cut exactly along its two side lines; the corridor is built on those very
/// cuts, so the two meet vertex for vertex. Inside the corridor the surface is the lower of the
/// lake's and the river's — the river's channel cut down through the lake's rim and bank until
/// the lake is deeper than it — which mitres the two rims together wherever they cross.
///
/// The water is a grid laid over the lake's waterline and each corridor, snapped to its edge,
/// butting each river's own water on the run's last ring as a pool's does.
/// </summary>
public static partial class RiverMeshBuilder
{
    /// <summary>One river arriving at a lake, in the lake's own space.</summary>
    public struct LakeMouth
    {
        /// <summary>The middle of the arriving run's last ring — where its water ends too.</summary>
        public Vector3 centre;

        /// <summary>Flat and unit, pointing INTO the lake along the river.</summary>
        public Vector3 direction;

        /// <summary>The river's section as it arrives.</summary>
        public RiverProfile profile;

        public string riverName;
    }

    /// <summary>Everything a lake is built from. Outline and mouths are in the lake's own space,
    /// whose origin is on the rim top.</summary>
    public class LakeSettings
    {
        public List<Vector2> outline = new List<Vector2>();   // x, z — counter-clockwise
        public float rimWidth   = 0.1f;
        public float shoreWidth = 0.8f;
        public float floorDepth = 0.3f;
        public float basinDepth;            // how much deeper the middle is than the foot of the bank
        public int   basinRings = 6;        // rings stepping in from the foot of the bank to the middle; 0 a flat floor
        public float depth      = 1f;
        public float rimRounding;
        public bool  wallsOff;
        public float bankNoise;
        public float bankNoiseLength = 4f;
        public int   seed;
        public float waterLevel;
        public float edge = 0.1f;
        public List<LakeMouth> mouths = new List<LakeMouth>();
        public RiverRunShadingSettings shading;
    }

    // ══════════════════════════════════════════════════════════════
    // THE LAKE'S FRAME — shared by the stone and the water
    // ══════════════════════════════════════════════════════════════

    private class LakeMouthGeo
    {
        public LakeMouth  m;
        public Vector2    c, d, r;     // last ring's middle, into the lake, across (right)
        public float      w;           // half the river's outer width
        public float      reach;       // how far along the corridor runs, with a margin
        public bool       valid;
        public List<LakeSidePoint>[] sides;   // [0] the -w side, [1] the +w side
    }

    private struct LakeSidePoint
    {
        public Vector3 p;
        public float   along;
        public float   kappa;     // NaN unless the point is where a ring crosses
        public int     footSeg;   // the foot ring segment it lies on, or -1
        public float   footT;
        public int     ringSeg;   // for a ring crossing: the segment of that ring it lies on
    }

    private class LakeFrame
    {
        public int         N, K;
        public Vector2[]   P, n;
        public float[]     arc;
        public float       perimeter;
        public RiverProfile lp;          // the lake's own section, as a river's
        public float[]     os, hs, hsq;  // per ring: offset in from the shoreline, height, height with a square outer corner
        public float[]     sIn, sOut;    // per column: how much of the shore and rim fit there
        public float[]     shift;        // per column: the Bank Noise, signed (out into the land)
        public float       oWater;       // the waterline's offset in from the shoreline
        public float       innerX;
        public Vector3[,]  V;            // V[i, k]
        public Vector2[]   water;        // per column: the waterline, as the bank was moved
        public List<LakeMouthGeo> mouths = new List<LakeMouthGeo>();
        public string      problems = "";
    }

    private static Vector2 Flat2(Vector3 v) => new Vector2(v.x, v.z);

    private static LakeFrame BuildLakeFrame(LakeSettings s)
    {
        var f = new LakeFrame();
        if (s == null || s.outline == null || s.outline.Count < 3) return null;

        float edge  = Mathf.Max(0.005f, s.edge);
        float shore = Mathf.Max(0.05f, s.shoreWidth);

        // The deepest river arriving sets how shallow the floor may be — its channel has to run
        // out onto the floor rather than on across the lake as a trench.
        float floor = Mathf.Max(0.01f, s.floorDepth);
        foreach (var m in s.mouths)
            if (m.profile != null) floor = Mathf.Max(floor, m.profile.riverDepth);

        f.lp = new RiverProfile
        {
            innerWidth  = shore * 2f,
            rimWidth    = Mathf.Max(0f, s.rimWidth),
            riverDepth  = floor,
            depth       = Mathf.Max(s.depth, floor + 0.01f),
            rimRounding = s.rimRounding,
            wallsOff    = s.wallsOff,
        };
        f.innerX = CornersOf(f.lp).innerX;

        // The rings: every line of the section from the outer edge in to the middle of the
        // channel, which is where the lake's floor goes flat. Stepped at Complexity > Lakes > Bank
        // Ring Spacing (twice the mesh edge until set) — a lake's long shore doesn't need a river's section detail.
        var xs = new List<float>();
        foreach (float x in TopColumns(f.lp, GeneratedMeshComplexity.Current.LakeBankRingSpacing(edge)))
            if (x > 1e-5f && (xs.Count == 0 || xs[xs.Count - 1] - x > 1e-5f)) xs.Add(x);
        xs.Add(0f);
        f.K   = xs.Count;
        f.os  = new float[f.K];
        f.hs  = new float[f.K];
        f.hsq = new float[f.K];
        for (int k = 0; k < f.K; k++)
        {
            f.os[k]  = shore - xs[k];
            f.hs[k]  = -SectionCut(f.lp, xs[k]);
            f.hsq[k] = -SectionCut(f.lp, xs[k], false);
        }

        float xw = WaterHalfWidth(f.lp, s.waterLevel);
        f.oWater = Mathf.Clamp(shore - xw, -f.innerX, shore * 0.98f);

        // The shoreline, and its inward normal (the outline runs counter-clockwise).
        f.N = s.outline.Count;
        f.P = s.outline.ToArray();
        f.n = new Vector2[f.N];
        f.arc = new float[f.N];
        for (int i = 0; i < f.N; i++)
        {
            Vector2 t = f.P[(i + 1) % f.N] - f.P[(i + f.N - 1) % f.N];
            if (t.sqrMagnitude < 1e-12f) t = Vector2.right;
            t.Normalize();
            f.n[i] = new Vector2(-t.y, t.x);
            if (i > 0) f.arc[i] = f.arc[i - 1] + Vector2.Distance(f.P[i - 1], f.P[i]);
        }
        f.perimeter = f.arc[f.N - 1] + Vector2.Distance(f.P[f.N - 1], f.P[0]);

        FitReach(f, shore);

        // First without any Bank Noise, to find where each river's corridor lies — the noise is
        // held still across each corridor, so it doesn't move what this finds.
        f.shift = new float[f.N];
        PlaceRings(f, shore);
        foreach (var m in s.mouths) f.mouths.Add(ResolveLakeMouth(f, m, edge));

        if (s.bankNoise > 0f)
        {
            float wobble = Mathf.Max(0.1f, s.bankNoiseLength);
            int   period = Mathf.Max(3, Mathf.RoundToInt(f.perimeter / wobble));
            for (int i = 0; i < f.N; i++)
            {
                float fade = 1f;
                foreach (var g in f.mouths)
                {
                    float along  = Vector2.Dot(f.P[i] - g.c, g.d);
                    float across = Mathf.Abs(Vector2.Dot(f.P[i] - g.c, g.r));
                    if (along > g.reach + wobble) continue;
                    fade *= Ease01(Mathf.Max(0f, across - g.w) / wobble);
                }
                float t = f.arc[i] / Mathf.Max(f.perimeter, 1e-5f) * period;
                f.shift[i] = BankNoise1D(t, s.seed, period) * s.bankNoise * fade;
            }
            PlaceRings(f, shore);
            for (int g = 0; g < f.mouths.Count; g++) f.mouths[g] = ResolveLakeMouth(f, f.mouths[g].m, edge);
        }

        foreach (var g in f.mouths) if (g.valid) BuildSideLists(f, g, edge);
        return f;
    }

    /// <summary>
    /// How far in (and out) the rings can reach at each column before the normals either side
    /// cross — the shore narrows round a tight bend rather than folding over itself — eased along
    /// the shoreline so it never narrows all at once.
    /// </summary>
    private static void FitReach(LakeFrame f, float shore)
    {
        int N = f.N;
        var limIn  = new float[N];
        var limOut = new float[N];
        for (int i = 0; i < N; i++) limIn[i] = limOut[i] = float.MaxValue;

        for (int i = 0; i < N; i++)
        {
            int     j  = (i + 1) % N;
            float   den = Cross(f.n[i], f.n[j]);
            if (Mathf.Abs(den) < 1e-6f) continue;
            float   t  = Cross(f.P[j] - f.P[i], f.n[j]) / den;
            if (t > 0f) { limIn[i]  = Mathf.Min(limIn[i],  t); limIn[j]  = Mathf.Min(limIn[j],  t); }
            else        { limOut[i] = Mathf.Min(limOut[i], -t); limOut[j] = Mathf.Min(limOut[j], -t); }
        }

        Envelope(f, limIn);
        Envelope(f, limOut);

        float rim = f.lp.rimWidth;
        f.sIn  = new float[N];
        f.sOut = new float[N];
        for (int i = 0; i < N; i++)
        {
            f.sIn[i]  = Mathf.Clamp(0.85f * limIn[i] / shore, 0.03f, 1f);
            f.sOut[i] = rim > 1e-5f ? Mathf.Clamp(0.85f * limOut[i] / rim, 0.03f, 1f) : 1f;
        }
    }

    // Each column's limit no more than its neighbours' plus the distance to them — twice round
    // each way so it carries right round the loop.
    private static void Envelope(LakeFrame f, float[] lim)
    {
        int N = f.N;
        for (int pass = 0; pass < 2; pass++)
        {
            for (int s = 1; s <= N; s++)
            {
                int i = s % N, p = s - 1;
                lim[i] = Mathf.Min(lim[i], lim[p] + Vector2.Distance(f.P[i], f.P[p]));
            }
            for (int s = N - 2; s >= -1; s--)
            {
                int i = (s + N) % N, q = (s + 1) % N;
                lim[i] = Mathf.Min(lim[i], lim[q] + Vector2.Distance(f.P[i], f.P[q]));
            }
        }
    }

    // How much of the Bank Noise a ring takes: whole at the waterline, nothing at the top of the
    // bank (the rim's inner corner) or at the floor.
    private static float LakeRamp(LakeFrame f, float o)
    {
        float top = -f.innerX, shore = f.os[f.K - 1], w = f.oWater;
        if (o <= top || o >= shore) return 0f;
        return o <= w ? Ease01((o - top) / Mathf.Max(w - top, 1e-5f))
                      : 1f - Ease01((o - w) / Mathf.Max(shore - w, 1e-5f));
    }

    private static float ScaledOffset(LakeFrame f, int i, float o) => o * (o > 0f ? f.sIn[i] : f.sOut[i]);

    private static void PlaceRings(LakeFrame f, float shore)
    {
        f.V     = new Vector3[f.N, f.K];
        f.water = new Vector2[f.N];
        for (int i = 0; i < f.N; i++)
        {
            float top = ScaledOffset(f, i, -f.innerX);
            float w   = ScaledOffset(f, i, f.oWater);
            float lim = 0.6f * Mathf.Max(0f, Mathf.Min(w - top, shore * f.sIn[i] - w));
            float sh  = Mathf.Clamp(f.shift[i], -lim, lim);

            for (int k = 0; k < f.K; k++)
            {
                float   o  = ScaledOffset(f, i, f.os[k]) - LakeRamp(f, f.os[k]) * sh;
                Vector2 at = f.P[i] + f.n[i] * o;
                f.V[i, k]  = new Vector3(at.x, f.hs[k], at.y);
            }
            f.water[i] = f.P[i] + f.n[i] * (w - sh);
        }
    }

    private static LakeMouthGeo ResolveLakeMouth(LakeFrame f, LakeMouth m, float edge)
    {
        var g = new LakeMouthGeo { m = m };
        Vector3 dir = new Vector3(m.direction.x, 0f, m.direction.z);
        if (m.profile == null || dir.sqrMagnitude < 1e-8f) return g;
        dir.Normalize();

        g.c = Flat2(m.centre);
        g.d = new Vector2(dir.x, dir.z);
        g.r = new Vector2(dir.z, -dir.x);     // Cross(up, direction), as a run's right
        g.w = m.profile.OuterWidth * 0.5f;

        // Where each side line first reaches the foot of the bank.
        int   foot = f.K - 1;
        float aMin = float.MaxValue, aMax = float.MinValue;
        for (int side = -1; side <= 1; side += 2)
        {
            float line = side * g.w, best = float.MaxValue;
            for (int i = 0; i < f.N; i++)
            {
                Vector2 a = Flat2(f.V[i, foot]), b = Flat2(f.V[(i + 1) % f.N, foot]);
                float fa = Vector2.Dot(a - g.c, g.r) - line, fb = Vector2.Dot(b - g.c, g.r) - line;
                if ((fa >= 0f) == (fb >= 0f)) continue;
                Vector2 x = a + (b - a) * (fa / (fa - fb));
                float along = Vector2.Dot(x - g.c, g.d);
                if (along > 0f && along < best) best = along;
            }
            if (best == float.MaxValue)
            {
                f.problems += $"River '{m.riverName}' never reaches the lake's floor along the way it " +
                              "arrives — its mouth is left out. ";
                return g;
            }
            aMin = Mathf.Min(aMin, best);
            aMax = Mathf.Max(aMax, best);
        }

        // The run must stop clear of the lake: nothing of the rim may lie behind its last ring.
        for (int i = 0; i < f.N; i++)
        {
            Vector2 p = Flat2(f.V[i, 0]);
            if (Mathf.Abs(Vector2.Dot(p - g.c, g.r)) < g.w && Vector2.Dot(p - g.c, g.d) < 0f &&
                Vector2.Dot(p - g.c, g.d) > -g.w * 2f)
            {
                f.problems += $"River '{m.riverName}' stops inside the lake's rim — its mouth is left out. ";
                return g;
            }
        }

        g.reach = aMax + 2f * edge;
        g.valid = true;
        return g;
    }

    // The point where a straight edge of the rings crosses a corridor's side line — worked the
    // same way whichever face asks, so every face sharing the edge gets the very same point.
    private static Vector3 SideCross(Vector3 a, Vector3 b, LakeMouthGeo g, float line)
    {
        if (b.x < a.x || (b.x == a.x && (b.z < a.z || (b.z == a.z && b.y < a.y))))
        {
            var t = a; a = b; b = t;
        }
        float fa = Vector2.Dot(Flat2(a) - g.c, g.r) - line;
        float fb = Vector2.Dot(Flat2(b) - g.c, g.r) - line;
        float s  = Mathf.Abs(fa - fb) > 1e-12f ? fa / (fa - fb) : 0f;
        return a + (b - a) * s;
    }

    private static float Across(LakeMouthGeo g, Vector3 p) => Vector2.Dot(Flat2(p) - g.c, g.r);
    private static float Along(LakeMouthGeo g, Vector3 p)  => Vector2.Dot(Flat2(p) - g.c, g.d);

    // Whether a face of the rings is anywhere near a corridor — the near shore, not the far one.
    private static bool NearMouth(LakeMouthGeo g, Vector3 a, Vector3 b, Vector3 c)
        => g.valid && Mathf.Min(Along(g, a), Mathf.Min(Along(g, b), Along(g, c))) <= g.reach;

    /// <summary>
    /// Every point where a corridor's two side lines cross an edge of the rings, in order along
    /// the river — the points the cut rings and the corridor share.
    /// </summary>
    private static void BuildSideLists(LakeFrame f, LakeMouthGeo g, float edge)
    {
        g.sides = new[] { new List<LakeSidePoint>(), new List<LakeSidePoint>() };
        int N = f.N, K = f.K;

        for (int si = 0; si < 2; si++)
        {
            float line = (si == 0 ? -1f : 1f) * g.w;
            var   list = g.sides[si];

            void Try(Vector3 a, Vector3 b, float kappa, int footSeg, int ringSeg = -1)
            {
                if (Mathf.Min(Along(g, a), Along(g, b)) > g.reach) return;
                bool sa = Across(g, a) - line >= 0f, sb = Across(g, b) - line >= 0f;
                if (sa == sb) return;
                Vector3 x = SideCross(a, b, g, line);
                float   t = 0f;
                if (footSeg >= 0)
                {
                    Vector2 fa = Flat2(f.V[footSeg, K - 1]), fb = Flat2(f.V[(footSeg + 1) % N, K - 1]);
                    float len2 = (fb - fa).sqrMagnitude;
                    t = len2 > 1e-12f ? Vector2.Dot(Flat2(x) - fa, fb - fa) / len2 : 0f;
                }
                list.Add(new LakeSidePoint { p = x, along = Along(g, x), kappa = kappa,
                                             footSeg = footSeg, footT = t, ringSeg = ringSeg });
            }

            for (int i = 0; i < N; i++)
            {
                int i1 = (i + 1) % N;
                for (int k = 0; k < K; k++)
                {
                    Try(f.V[i, k], f.V[i1, k], k, k == K - 1 ? i : -1, i);
                    if (k < K - 1)
                    {
                        Try(f.V[i, k], f.V[i, k + 1], float.NaN, -1);
                        Try(f.V[i, k], f.V[i1, k + 1], float.NaN, -1);
                    }
                }
            }

            list.Sort((p, q) => p.along.CompareTo(q.along));

            // A line straight through a corner crosses every edge meeting there at that corner.
            for (int k = list.Count - 1; k > 0; k--)
                if ((list[k].p - list[k - 1].p).sqrMagnitude < 1e-14f)
                {
                    var keep = list[k - 1];
                    if (float.IsNaN(keep.kappa)) keep.kappa = list[k].kappa;
                    if (keep.footSeg < 0) { keep.footSeg = list[k].footSeg; keep.footT = list[k].footT; }
                    if (keep.ringSeg < 0) keep.ringSeg = list[k].ringSeg;
                    list[k - 1] = keep;
                    list.RemoveAt(k);
                }

            // Past the foot of the bank this side is the floor's, not the corridor's.
            int end = list.FindIndex(p => p.footSeg >= 0);
            if (end < 0) { g.valid = false; f.problems += $"River '{g.m.riverName}': a side never reaches the floor. "; return; }
            list.RemoveRange(end + 1, list.Count - end - 1);
        }
    }

    // ══════════════════════════════════════════════════════════════
    // STONE
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The lake's stone: rim, bank and floor, its outer walls and underside, and a corridor carrying
    /// each river in. <paramref name="report"/> says what went wrong, if anything did.
    /// </summary>
    public static Mesh BuildLake(LakeSettings s, out string report)
        => LakeStone(s, out report).ToMesh("Lake");

    private static MeshBuild LakeStone(LakeSettings s, out string report)
    {
        report = "";
        var b = new MeshBuild { NextDesignation = StoneDesignation.Lakes };
        var f = BuildLakeFrame(s);
        if (f == null) { report = "fewer than three outline points"; return b; }

        var sh = s.shading;
        float KindOf(StoneFaceKind k) => (float)k;
        float rimKind   = sh != null ? KindOf(sh.lakeRim)       : 0f;
        float shoreKind = sh != null ? KindOf(sh.lakeShore)     : 0f;
        float floorKind = sh != null ? KindOf(sh.lakeFloor)     : 0f;
        float wallKind  = sh != null ? KindOf(sh.lakeOuterWall) : 0f;

        float edge = Mathf.Max(0.005f, s.edge);
        int   N = f.N, K = f.K;
        var   mouths = f.mouths.FindAll(g => g.valid);

        // ── The rings, cut away inside each corridor ──
        for (int i = 0; i < N; i++)
        {
            int i1 = (i + 1) % N;
            for (int k = 0; k < K - 1; k++)
            {
                bool rimBand = f.os[k + 1] <= 1e-5f;
                b.NextLabel = rimBand ? "Rim" : "Shore";
                b.NextKind  = rimBand ? rimKind : shoreKind;
                b.NextPart  = rimBand ? 1 : 2;

                LakeFace(b, mouths, f.V[i, k], f.V[i1, k], f.V[i1, k + 1]);
                LakeFace(b, mouths, f.V[i, k], f.V[i1, k + 1], f.V[i, k + 1]);
            }
        }

        // ── Each corridor ──
        var footExtra = new List<(int seg, float t, Vector3 p)>();
        foreach (var g in mouths) BuildLakeCorridor(b, f, g, edge, rimKind, shoreKind, footExtra);

        // ── The floor: the basin, stepping in from the foot of the bank to the middle ──
        b.NextLabel = "Floor";
        b.NextKind  = floorKind;
        b.NextPart  = 3;
        var floorPts = new List<Vector3>();
        for (int i = 0; i < N; i++)
        {
            floorPts.Add(f.V[i, K - 1]);
            var on = footExtra.FindAll(e => e.seg == i);
            foreach (var g in mouths)
                foreach (var side in g.sides)
                {
                    var last = side[side.Count - 1];
                    if (last.footSeg == i) on.Add((i, last.footT, last.p));
                }
            on.Sort((x, y) => x.t.CompareTo(y.t));
            foreach (var e in on)
                if (e.t > 1e-6f && e.t < 1f - 1e-6f &&
                    (floorPts[floorPts.Count - 1] - e.p).sqrMagnitude > 1e-14f)
                    floorPts.Add(e.p);
        }
        float basinDepth = BuildLakeBasin(b, f, s, floorPts);

        // ── Outer walls and underside ──
        b.NextLabel = "Outer Wall";
        b.NextKind  = wallKind;
        b.NextPart  = 4;
        float bottom = Mathf.Min(-f.lp.depth, f.hs[K - 1] - basinDepth - 0.01f);   // always under the basin
        if (!s.wallsOff)
        {
            for (int i = 0; i < N; i++)
            {
                int     i1  = (i + 1) % N;
                Vector2 out2 = -(f.n[i] + f.n[i1]).normalized;
                foreach (var piece in OutsideCorridors(mouths, f.V[i, 0], f.V[i1, 0]))
                    LakeWall(b, piece.a, piece.b, bottom, new Vector3(out2.x, 0f, out2.y));
            }

            // The corridor's own walls, from the run's last ring to the lake's outer edge.
            foreach (var g in mouths)
                for (int si = 0; si < 2; si++)
                {
                    var collar = CollarPoints(f, g, si, edge);
                    Vector3 o  = new Vector3(g.r.x, 0f, g.r.y) * (si == 0 ? -1f : 1f);
                    for (int j = 0; j + 1 < collar.Count; j++)
                        LakeWall(b, collar[j], collar[j + 1], bottom, o);
                }
        }

        b.NextLabel = "Underside";
        Vector3 Low(Vector3 p) => new Vector3(p.x, bottom, p.z);

        // Where each corridor's side lines cross the outer edge — the walls stop there, so the
        // underside's outline turns there too.
        var cuts = new List<(int seg, float t, Vector3 p)>();
        foreach (var g in mouths)
            foreach (var side in g.sides)
                if (side.Count > 0 && side[0].ringSeg >= 0)
                {
                    Vector3 a = f.V[side[0].ringSeg, 0], c = f.V[(side[0].ringSeg + 1) % N, 0];
                    float len2 = (Flat2(c) - Flat2(a)).sqrMagnitude;
                    float t = len2 > 1e-12f ? Vector2.Dot(Flat2(side[0].p) - Flat2(a), Flat2(c) - Flat2(a)) / len2 : 0f;
                    cuts.Add((side[0].ringSeg, t, side[0].p));
                }

        var under = new List<Vector3>();
        for (int i = 0; i < N; i++)
        {
            under.Add(Low(f.V[i, 0]));
            var on = cuts.FindAll(c => c.seg == i);
            on.Sort((x, y) => x.t.CompareTo(y.t));
            foreach (var c in on) under.Add(Low(c.p));
        }
        FillFlat(b, under, up: false);

        foreach (var g in mouths)
        {
            if (g.sides[0].Count == 0 || g.sides[1].Count == 0) continue;
            int s0 = g.sides[0][0].ringSeg, s1 = g.sides[1][0].ringSeg;
            if (s0 < 0 || s1 < 0) continue;

            // Round the outer edge from one side's cut to the other's, the way that stays in the corridor.
            var arc  = new List<Vector3>();
            int step = Mathf.Abs(Across(g, f.V[(s0 + 1) % N, 0])) < g.w ? 1 : -1;
            int i    = step > 0 ? (s0 + 1) % N : s0;
            for (int guard = 0; guard < N; guard++)
            {
                if (Mathf.Abs(Across(g, f.V[i, 0])) >= g.w) break;
                arc.Add(Low(f.V[i, 0]));
                i = (i + step + N) % N;
            }

            var poly = new List<Vector3>();
            foreach (var p in CollarPoints(f, g, 0, edge)) poly.Add(Low(p));      // L0 out to the -w cut
            poly.AddRange(arc);
            var other = CollarPoints(f, g, 1, edge);
            for (int k = other.Count - 1; k >= 0; k--) poly.Add(Low(other[k])); // the +w cut back to L0
            FillFlat(b, poly, up: false);
        }

        b.NextLabel = null;
        b.NextKind  = 0f;
        b.NextPart  = 0;
        b.RoundedRim = CornersOf(f.lp).Any;
        b.ShadeSeams(0f, null);

        report = f.problems;
        return b;
    }

    /// <summary>
    /// The lake's banks for the boat: a wall wherever its stone comes
    /// up through the water, traced off the faces themselves as a pool's are, each looking out
    /// over the water it holds in. Open across each river's mouth, where that river's own banks
    /// carry on, with the small step between the two closed.
    /// </summary>
    public static Mesh BuildLakeBanks(LakeSettings s)
    {
        var walls = new MeshBuild();
        var stone = LakeStone(s, out _);

        float botY = -Mathf.Max(0.01f, s.floorDepth) - 0.05f;
        foreach (var m in s.mouths) if (m.profile != null) botY = Mathf.Min(botY, -m.profile.riverDepth);
        float topY = 0.05f;

        // Found from the deepest point of the stone, not the outline's middle: a bent lake's
        // middle can sit out on the rim's rounded outer edge, and the walls were then traced round
        // the outside of the rim — open at each river's corners.
        var shore = stone.Shoreline(-s.waterLevel, stone.DeepestWater());
        foreach (var piece in shore)
            Wall(walls, piece.a, piece.c, botY, topY, piece.water);

        // The step where each river's banks end against the corridor's shore, closed as a pool's
        // is. The pool's mouth points back out up the river; the lake's points in.
        foreach (var m in s.mouths)
            RiverBankStep(walls, shore,
                          new PoolMouth { centre = m.centre, direction = -m.direction, profile = m.profile },
                          s.waterLevel, botY, topY);

        return walls.ToMesh("LakeBanks");
    }

    /// <summary>
    /// The lake's outer edge, flat, in its own space — what an arriving river's run is trimmed
    /// clear of. Empty for a lake too small to build.
    /// </summary>
    public static List<Vector2> LakeOuterEdge(LakeSettings s)
    {
        var edgeLine = new List<Vector2>();
        var bare = new LakeSettings
        {
            outline = s.outline, rimWidth = s.rimWidth, shoreWidth = s.shoreWidth,
            floorDepth = s.floorDepth, depth = s.depth, rimRounding = s.rimRounding,
            wallsOff = s.wallsOff, waterLevel = s.waterLevel, edge = s.edge,
        };
        var f = BuildLakeFrame(bare);
        if (f == null) return edgeLine;
        for (int i = 0; i < f.N; i++) edgeLine.Add(Flat2(f.V[i, 0]));
        return edgeLine;
    }

    // ══════════════════════════════════════════════════════════════
    // BASIN
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The lake's floor inside the foot of the bank: Basin Rings rings, each the foot of the bank
    /// shrunk in EVENLY — every point of it moved in the same distance — and a little deeper.
    /// They are traced off a map of how far each spot is from the foot, so a long lake's rings stay
    /// long, a narrow arm closes up after fewer rings (and so stays shallower), and a ring can part
    /// in two where the lake pinches. The rings step in by an even share of the widest place's
    /// reach; the deepest, at Basin Depth, closes flat. Each ring carries points about a step apart,
    /// so the middle stays light. No rings is the old flat floor. Returns how far below the foot
    /// the deepest ring went.
    /// </summary>
    private static float BuildLakeBasin(MeshBuild b, LakeFrame f, LakeSettings s, List<Vector3> foot)
    {
        int n     = foot.Count;
        int rings = Mathf.Max(0, s.basinRings);
        if (rings == 0 || n < 3) { FillFlat(b, foot, up: true); return 0f; }

        float depth = Mathf.Max(0f, s.basinDepth);
        float top   = f.hs[f.K - 1];

        var loop = new List<Vector2>(n);
        foreach (var p in foot) loop.Add(Flat2(p));

        var map = BasinMap.Of(loop, Mathf.Max(0.005f, s.edge));
        if (map == null || map.reach < 1e-4f) { FillFlat(b, foot, up: true); return 0f; }

        float step    = map.reach / (rings + 1);
        float spacing = Mathf.Max(step, GeneratedMeshComplexity.Current.LakeFloorPointSpacing(Mathf.Max(0.005f, s.edge)));   // Complexity > Lakes > Floor Point Spacing

        // Deepest at the last ring, levelling off there: a bowl.
        float DepthAt(int j) { float t = (float)j / rings; return top - depth * (1f - (1f - t) * (1f - t)); }

        // Every ring's loops, outermost (the foot itself) first.
        var levels = new List<List<List<Vector3>>> { new List<List<Vector3>> { foot } };
        for (int j = 1; j <= rings; j++)
        {
            float y    = DepthAt(j);
            var   here = new List<List<Vector3>>();
            foreach (var traced in map.Trace(j * step))
            {
                var even = Resample(traced, spacing);
                if (even == null) continue;
                var pts = new List<Vector3>(even.Count);
                foreach (var q in even) pts.Add(new Vector3(q.x, y, q.y));
                here.Add(pts);
            }
            if (here.Count == 0) break;
            levels.Add(here);
        }

        // Each loop laced to the loops of the next ring in inside it; the innermost filled flat.
        bool rough = false;
        for (int j = 0; j < levels.Count; j++)
        {
            var inner = j + 1 < levels.Count ? levels[j + 1] : new List<List<Vector3>>();
            var taken = new bool[inner.Count];
            foreach (var outer in levels[j])
            {
                var outer2 = Flat2List(outer);
                var holes  = new List<List<Vector3>>();
                for (int h = 0; h < inner.Count; h++)
                    if (!taken[h] && LakeShape.Contains(outer2, Flat2(inner[h][0]))) { taken[h] = true; holes.Add(inner[h]); }
                rough |= !FillBetween(b, outer, holes);
            }
            // A loop of the next ring that sits in none of these is left out — and so is all it holds.
            if (j + 1 < levels.Count)
                for (int h = inner.Count - 1; h >= 0; h--)
                    if (!taken[h]) { inner.RemoveAt(h); rough = true; }
        }
        if (rough)
            f.problems += "The lake's basin rings could not all be laced cleanly — try fewer Basin Rings. ";

        return depth;
    }

    private static List<Vector2> Flat2List(List<Vector3> pts)
    {
        var l = new List<Vector2>(pts.Count);
        foreach (var p in pts) l.Add(Flat2(p));
        return l;
    }

    // A closed line with points an even distance apart, about `spacing`; null when it is too
    // small to carry four.
    private static List<Vector2> Resample(List<Vector2> line, float spacing)
    {
        int n = line.Count;
        if (n < 3) return null;
        float total = 0f;
        for (int i = 0; i < n; i++) total += Vector2.Distance(line[i], line[(i + 1) % n]);
        int m = Mathf.RoundToInt(total / spacing);
        if (m < 4) return null;

        var   outp = new List<Vector2>(m);
        float gap  = total / m, want = 0f, walked = 0f;
        for (int i = 0; i < n && outp.Count < m; i++)
        {
            Vector2 a = line[i], c = line[(i + 1) % n];
            float   len = Vector2.Distance(a, c);
            while (outp.Count < m && want <= walked + len)
            {
                outp.Add(len > 1e-9f ? Vector2.Lerp(a, c, (want - walked) / len) : a);
                want += gap;
            }
            walked += len;
        }
        return outp.Count >= 4 ? outp : null;
    }

    // Fills between a ring's loop and the loops of the next ring in it (none: filled flat), each
    // point at its own height. False when the cut had to give up on a clean ear somewhere.
    private static bool FillBetween(MeshBuild b, List<Vector3> outer, List<List<Vector3>> holes)
    {
        var at = new Dictionary<Vector2, Vector3>();
        foreach (var p in outer) at[Flat2(p)] = p;
        var holes2 = new List<List<Vector2>>(holes.Count);
        foreach (var h in holes)
        {
            foreach (var p in h) at[Flat2(p)] = p;
            holes2.Add(Flat2List(h));
        }

        var poly  = PolygonWithHoles.Joined(Flat2List(outer), holes2);
        bool clean = ClipBestEars(poly, out var tris);
        tris = FlipToEven(poly, tris);
        foreach (var (i0, i1, i2) in tris)
            if (at.TryGetValue(poly[i0], out var a) && at.TryGetValue(poly[i1], out var c) && at.TryGetValue(poly[i2], out var d))
                Up(b, a, c, d);
        return clean;
    }

    // Cuts a counter-clockwise outline (holes already joined in) into triangles, always taking
    // the best-shaped ear left — so a band between two rings is laced straight across it, and a
    // thin loop zigzags along its length, rather than fanning out from one corner. False when it
    // had to take a corner that wasn't a clean ear.
    private static bool ClipBestEars(List<Vector2> poly, out List<(int, int, int)> tris)
    {
        int n = poly.Count;
        tris = new List<(int, int, int)>(Mathf.Max(0, n - 2));
        if (n < 3) return true;

        var prev  = new int[n];
        var next  = new int[n];
        var score = new float[n];
        for (int i = 0; i < n; i++) { prev[i] = (i - 1 + n) % n; next[i] = (i + 1) % n; }

        float Turn(Vector2 o, Vector2 a, Vector2 c) => (a.x - o.x) * (c.y - o.y) - (a.y - o.y) * (c.x - o.x);
        bool Same(Vector2 a, Vector2 c) => (a - c).sqrMagnitude < 1e-14f;

        // How far from even-sided the ear at i is (1 for even); infinite when it is no ear.
        float Score(int i)
        {
            Vector2 a = poly[prev[i]], v = poly[i], c = poly[next[i]];
            float twice = Turn(a, v, c);
            if (twice <= 1e-12f) return float.PositiveInfinity;
            for (int k = next[next[i]]; k != prev[i]; k = next[k])
            {
                Vector2 p = poly[k];
                if (Same(p, a) || Same(p, v) || Same(p, c)) continue;
                if (Turn(a, v, p) >= 0f && Turn(v, c, p) >= 0f && Turn(c, a, p) >= 0f) return float.PositiveInfinity;
            }
            return ((a - v).sqrMagnitude + (v - c).sqrMagnitude + (c - a).sqrMagnitude) / (2f * Mathf.Sqrt(3f) * twice);
        }

        for (int i = 0; i < n; i++) score[i] = Score(i);

        bool clean = true;
        int  left  = n, start = 0;
        while (left > 3)
        {
            int best = -1;
            float bestScore = float.PositiveInfinity;
            int k = start;
            for (int c = 0; c < left; c++, k = next[k])
                if (score[k] < bestScore) { bestScore = score[k]; best = k; }

            if (best < 0)
            {
                // Nothing clean left: take the most outward-turning corner and carry on.
                clean = false;
                float most = float.NegativeInfinity;
                k = start;
                for (int c = 0; c < left; c++, k = next[k])
                {
                    float t = Turn(poly[prev[k]], poly[k], poly[next[k]]);
                    if (t > most) { most = t; best = k; }
                }
                if (most <= 0f) break;
            }

            int pa = prev[best], nb = next[best];
            tris.Add((pa, best, nb));
            next[pa] = nb; prev[nb] = pa;
            left--;
            start = pa;
            score[pa] = Score(pa);
            score[nb] = Score(nb);
        }
        if (left == 3 && Turn(poly[prev[start]], poly[start], poly[next[start]]) > 1e-12f)
            tris.Add((prev[start], start, next[start]));
        return clean;
    }

    // Ear clipping can only start from three points in a row, so where a dense line (the foot)
    // faces a sparse one (the first ring) it leaves long slivers. This turns every shared edge
    // whose two triangles would be fatter the other way round (the Delaunay test), until none
    // would — the band ends up laced straight across. The loops' own edges are never turned, so
    // the outline stays exactly as it came in.
    private static List<(int, int, int)> FlipToEven(List<Vector2> poly, List<(int, int, int)> tris)
    {
        // One id per spot: the cuts joining holes in carry a point twice.
        var idOf = new Dictionary<Vector2, int>();
        var at   = new List<int>();   // id -> a poly index there
        int Id(int i)
        {
            if (!idOf.TryGetValue(poly[i], out int id)) { id = at.Count; idOf[poly[i]] = id; at.Add(i); }
            return id;
        }

        var t = new List<int[]>(tris.Count);
        foreach (var (a, c, d) in tris) t.Add(new[] { Id(a), Id(c), Id(d) });

        long Key(int u, int w) => ((long)u << 32) | (uint)w;
        var side = new Dictionary<long, int>();   // directed edge -> the triangle it runs round
        for (int k = 0; k < t.Count; k++)
            for (int e = 0; e < 3; e++) side[Key(t[k][e], t[k][(e + 1) % 3])] = k;

        Vector2 P(int id) => poly[at[id]];
        double Turn(int o, int a, int c)
        {
            Vector2 po = P(o), pa = P(a), pc = P(c);
            return ((double)pa.x - po.x) * ((double)pc.y - po.y) - ((double)pa.y - po.y) * ((double)pc.x - po.x);
        }
        // Whether d lies inside the circle through a, b, c (counter-clockwise).
        bool InCircle(int a, int b2, int c, int d)
        {
            Vector2 pa = P(a), pb = P(b2), pc = P(c), pd = P(d);
            double ax = pa.x - pd.x, ay = pa.y - pd.y, bx = pb.x - pd.x, by = pb.y - pd.y, cx = pc.x - pd.x, cy = pc.y - pd.y;
            double det = (ax * ax + ay * ay) * (bx * cy - cx * by)
                       - (bx * bx + by * by) * (ax * cy - cx * ay)
                       + (cx * cx + cy * cy) * (ax * by - bx * ay);
            return det > 1e-12;
        }

        var stack = new Stack<long>(side.Keys);
        int guard = 20 * t.Count + 100;
        while (stack.Count > 0 && guard-- > 0)
        {
            long key = stack.Pop();
            int  u   = (int)(key >> 32), w = (int)(uint)key;
            if (!side.TryGetValue(Key(u, w), out int k1) || !side.TryGetValue(Key(w, u), out int k2)) continue;

            // k1 = (u, w, c) and k2 = (w, u, d), both counter-clockwise.
            int c = -1, d = -1;
            for (int e = 0; e < 3; e++) { if (t[k1][e] != u && t[k1][e] != w) c = t[k1][e]; if (t[k2][e] != u && t[k2][e] != w) d = t[k2][e]; }
            if (c < 0 || d < 0 || c == d) continue;
            if (!InCircle(u, w, c, d)) continue;
            if (Turn(c, d, w) <= 0.0 || Turn(d, c, u) <= 0.0) continue;   // turning would fold over

            for (int e = 0; e < 3; e++) { side.Remove(Key(t[k1][e], t[k1][(e + 1) % 3])); side.Remove(Key(t[k2][e], t[k2][(e + 1) % 3])); }
            t[k1] = new[] { u, d, c };
            t[k2] = new[] { d, w, c };
            foreach (var k in new[] { k1, k2 })
                for (int e = 0; e < 3; e++) side[Key(t[k][e], t[k][(e + 1) % 3])] = k;

            stack.Push(Key(u, d)); stack.Push(Key(d, w)); stack.Push(Key(w, c)); stack.Push(Key(c, u));
        }

        var outp = new List<(int, int, int)>(t.Count);
        foreach (var tri in t) outp.Add((at[tri[0]], at[tri[1]], at[tri[2]]));
        return outp;
    }

    /// <summary>
    /// How far each spot inside the foot of the bank lies from it, on a grid laid over it, and the
    /// lines at any one distance traced off that grid (marching squares) — the foot shrunk evenly.
    /// </summary>
    private class BasinMap
    {
        public float reach;   // the furthest any spot lies from the foot: half the widest place

        private int     nx, nz;
        private float   cell;
        private Vector2 lo;
        private float[] v;    // distance from the foot inside, 0 outside

        private const int MaxCells = 40000;

        public static BasinMap Of(List<Vector2> loop, float edge)
        {
            Vector2 lo = loop[0], hi = loop[0];
            foreach (var p in loop) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
            Vector2 size = hi - lo;
            if (size.x < 1e-5f || size.y < 1e-5f) return null;

            var m = new BasinMap();
            m.cell = Mathf.Max(Mathf.Sqrt(size.x * size.y / MaxCells), 0.25f * edge);
            m.lo   = lo - Vector2.one * m.cell;
            m.nx   = Mathf.CeilToInt(size.x / m.cell) + 3;
            m.nz   = Mathf.CeilToInt(size.y / m.cell) + 3;
            m.v    = new float[m.nx * m.nz];

            int n = loop.Count;
            var crossings = new List<float>();
            for (int j = 0; j < m.nz; j++)
            {
                float z = m.lo.y + j * m.cell;

                // Where this row crosses the foot, left to right: inside between odd and even.
                crossings.Clear();
                for (int i = 0, h = n - 1; i < n; h = i++)
                {
                    Vector2 a = loop[i], c = loop[h];
                    if ((a.y > z) != (c.y > z)) crossings.Add(a.x + (z - a.y) * (c.x - a.x) / (c.y - a.y));
                }
                crossings.Sort();

                int passed = 0;
                for (int i = 0; i < m.nx; i++)
                {
                    float x = m.lo.x + i * m.cell;
                    while (passed < crossings.Count && crossings[passed] <= x) passed++;
                    if ((passed & 1) == 0) continue;

                    var   p    = new Vector2(x, z);
                    float best = float.MaxValue;
                    for (int s = 0; s < n; s++)
                    {
                        Vector2 a = loop[s], ab = loop[(s + 1) % n] - a;
                        float   t = ab.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                        best = Mathf.Min(best, (a + ab * t - p).sqrMagnitude);
                    }
                    float d = Mathf.Sqrt(best);
                    m.v[j * m.nx + i] = d;
                    if (d > m.reach) m.reach = d;
                }
            }
            return m;
        }

        private Vector2 Node(int i, int j) => lo + new Vector2(i * cell, j * cell);

        /// <summary>Every closed line at distance r in from the foot.</summary>
        public List<List<Vector2>> Trace(float r)
        {
            var point = new Dictionary<int, Vector2>();
            var onTo  = new Dictionary<int, int>();
            var keys  = new int[4];
            var exits = new bool[4];
            var ci    = new int[4];
            var cx    = new int[4];
            var cz    = new int[4];

            for (int j = 0; j + 1 < nz; j++)
                for (int i = 0; i + 1 < nx; i++)
                {
                    // Corners counter-clockwise from the bottom left, and the edges between them.
                    cx[0] = i;     cz[0] = j;
                    cx[1] = i + 1; cz[1] = j;
                    cx[2] = i + 1; cz[2] = j + 1;
                    cx[3] = i;     cz[3] = j + 1;
                    int mask = 0;
                    for (int k = 0; k < 4; k++) { ci[k] = cz[k] * nx + cx[k]; if (v[ci[k]] >= r) mask |= 1 << k; }
                    if (mask == 0 || mask == 15) continue;

                    int count = 0;
                    for (int k = 0; k < 4; k++)
                    {
                        int  k1 = (k + 1) & 3;
                        bool a  = (mask & (1 << k)) != 0, c = (mask & (1 << k1)) != 0;
                        if (a == c) continue;

                        // Edge key: bottom/top edges are row edges, left/right column edges.
                        int key = k == 0 ? (j * nx + i) * 2
                                : k == 1 ? (j * nx + i + 1) * 2 + 1
                                : k == 2 ? ((j + 1) * nx + i) * 2
                                :          (j * nx + i) * 2 + 1;
                        if (!point.ContainsKey(key))
                        {
                            float va = v[ci[k]], vc = v[ci[k1]];
                            float t  = Mathf.Abs(vc - va) > 1e-9f ? Mathf.Clamp01((r - va) / (vc - va)) : 0.5f;
                            point[key] = Vector2.Lerp(Node(cx[k], cz[k]), Node(cx[k1], cz[k1]), t);
                        }
                        keys[count]  = key;
                        exits[count] = a;   // leaving the inside going round
                        count++;
                    }

                    // Each exit runs to an entry: the next one round when the middle is inside
                    // (the inside joins up across the cell), else the one before.
                    bool middleIn = (v[ci[0]] + v[ci[1]] + v[ci[2]] + v[ci[3]]) * 0.25f >= r;
                    for (int k = 0; k < count; k++)
                        if (exits[k])
                            onTo[keys[k]] = keys[middleIn ? (k + 1) % count : (k - 1 + count) % count];
                }

            var lines = new List<List<Vector2>>();
            var used  = new HashSet<int>();
            foreach (var startKey in onTo.Keys)
            {
                if (used.Contains(startKey)) continue;
                var line = new List<Vector2>();
                int key  = startKey;
                while (used.Add(key) && onTo.TryGetValue(key, out int to))
                {
                    line.Add(point[key]);
                    key = to;
                }
                if (key == startKey && line.Count >= 3) lines.Add(line);
            }
            return lines;
        }
    }

    // A face of the rings, less whatever of it any corridor takes. Cut by each corridor's two
    // side lines, keeping only what lies outside them.
    private static void LakeFace(MeshBuild b, List<LakeMouthGeo> mouths, Vector3 a, Vector3 c, Vector3 d)
    {
        var pieces = new List<List<Vector3>> { new List<Vector3> { a, c, d } };
        foreach (var g in mouths)
        {
            var next = new List<List<Vector3>>();
            foreach (var poly in pieces)
            {
                if (poly.Count < 3) continue;
                bool  near = false;
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in poly)
                {
                    if (Along(g, p) <= g.reach) near = true;
                    float ac = Across(g, p);
                    lo = Mathf.Min(lo, ac); hi = Mathf.Max(hi, ac);
                }
                bool inside = lo < g.w && hi > -g.w;   // reaches in between the two side lines
                if (!near || !inside) { next.Add(poly); continue; }

                // Outside on either side; whatever lies between the two lines goes.
                var left  = ClipHalf(poly, g, -g.w, -1f);
                var right = ClipHalf(poly, g,  g.w,  1f);
                if (left.Count  >= 3) next.Add(left);
                if (right.Count >= 3) next.Add(right);
            }
            pieces = next;
        }
        foreach (var poly in pieces) EmitUp(b, poly);
    }

    // Sutherland-Hodgman against one side line: keeps what lies past it, on the side sign says.
    private static List<Vector3> ClipHalf(List<Vector3> poly, LakeMouthGeo g, float line, float sign)
    {
        var outp = new List<Vector3>();
        int n = poly.Count;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = poly[i], q = poly[(i + 1) % n];
            bool pin = sign * (Across(g, p) - line) >= 0f;
            bool qin = sign * (Across(g, q) - line) >= 0f;
            if (pin) outp.Add(p);
            if (pin != qin) outp.Add(SideCross(p, q, g, line));
        }
        return outp;
    }

    // A convex outline laid as faces looking up.
    private static void EmitUp(MeshBuild b, List<Vector3> poly)
    {
        if (poly.Count < 3) return;
        var  dedup = new List<Vector3>();
        foreach (var p in poly)
            if (dedup.Count == 0 || (dedup[dedup.Count - 1] - p).sqrMagnitude > 1e-14f) dedup.Add(p);
        if (dedup.Count > 1 && (dedup[0] - dedup[dedup.Count - 1]).sqrMagnitude <= 1e-14f) dedup.RemoveAt(dedup.Count - 1);
        if (dedup.Count < 3) return;

        Vector3 nrm = Vector3.zero;
        for (int i = 1; i + 1 < dedup.Count; i++)
            nrm += Vector3.Cross(dedup[i] - dedup[0], dedup[i + 1] - dedup[i]);
        if (nrm.y < 0f) dedup.Reverse();
        EmitConvex(b, dedup);
    }

    private static void Up(MeshBuild b, Vector3 a, Vector3 c, Vector3 d)
    {
        if (Vector3.Cross(c - a, d - c).y >= 0f) b.Tri(a, c, d);
        else                                     b.Tri(a, d, c);
    }

    private static void Down(MeshBuild b, Vector3 a, Vector3 c, Vector3 d)
    {
        if (Vector3.Cross(c - a, d - c).y <= 0f) b.Tri(a, c, d);
        else                                     b.Tri(a, d, c);
    }

    private static void LakeWall(MeshBuild b, Vector3 top0, Vector3 top1, float bottom, Vector3 outward)
    {
        Vector3 b0 = new Vector3(top0.x, bottom, top0.z), b1 = new Vector3(top1.x, bottom, top1.z);
        Vector3 nrm = Vector3.Cross(top1 - top0, b1 - top1);
        if (Vector3.Dot(nrm, outward) >= 0f) b.Quad(top0, top1, b1, b0);
        else                                 b.Quad(top1, top0, b0, b1);
    }

    // A flat outline filled — the floor looking up, the underside looking down.
    private static void FillFlat(MeshBuild b, List<Vector3> outline, bool up)
    {
        if (outline.Count < 3) return;
        var loop = new List<Vector2>(outline.Count);
        foreach (var p in outline) loop.Add(Flat2(p));
        var tris = Triangulate(loop);
        for (int i = 0; i + 2 < tris.Count; i += 3)
        {
            if (up) Up(b,   outline[tris[i]], outline[tris[i + 1]], outline[tris[i + 2]]);
            else    Down(b, outline[tris[i]], outline[tris[i + 1]], outline[tris[i + 2]]);
        }
    }

    // The stretches of the rings' outer edge from a to c that no corridor takes.
    private static List<(Vector3 a, Vector3 b)> OutsideCorridors(List<LakeMouthGeo> mouths, Vector3 a, Vector3 c)
    {
        var pieces = new List<(Vector3 a, Vector3 b)> { (a, c) };
        foreach (var g in mouths)
        {
            var next = new List<(Vector3 a, Vector3 b)>();
            foreach (var seg in pieces)
            {
                bool near = Mathf.Min(Along(g, seg.a), Along(g, seg.b)) <= g.reach;
                if (!near) { next.Add(seg); continue; }
                var poly  = new List<Vector3> { seg.a, seg.b };
                foreach (float side in new[] { -1f, 1f })
                {
                    float line = side * g.w;
                    bool  pin  = side * (Across(g, seg.a) - line) >= 0f;
                    bool  qin  = side * (Across(g, seg.b) - line) >= 0f;
                    if (pin && qin) next.Add(seg);
                    else if (pin)   next.Add((seg.a, SideCross(seg.a, seg.b, g, line)));
                    else if (qin)   next.Add((SideCross(seg.a, seg.b, g, line), seg.b));
                }
            }
            pieces = next;
        }
        return pieces;
    }

    private static Vector3 Corner3(LakeMouthGeo g, float across, float along, float y)
    {
        Vector2 p = g.c + g.r * across + g.d * along;
        return new Vector3(p.x, y, p.y);
    }

    // The side line of a corridor from the run's last ring to where it reaches the lake's
    // outer edge: the river's own outer edge, stepped, then that crossing.
    private static List<Vector3> CollarPoints(LakeFrame f, LakeMouthGeo g, int si, float edge)
    {
        float   side  = si == 0 ? -1f : 1f;
        var     pts   = new List<Vector3>();
        var     prof  = g.m.profile;
        float   y     = -SectionCut(prof, g.w) - prof.jointGroove;
        float   reach = g.sides[si].Count > 0 ? g.sides[si][0].along : 0f;
        int     steps = Mathf.Max(1, Mathf.CeilToInt(reach / edge));
        for (int s = 0; s < steps; s++)
            pts.Add(Corner3(g, side * g.w, reach * s / steps, s == 0 ? y : -SectionCut(prof, g.w)));
        if (g.sides[si].Count > 0) pts.Add(g.sides[si][0].p);
        return pts;
    }

    // One column of a corridor: its points from the run's last ring in to the floor, each with
    // where it sits between the rings (kappa: -1 on the last ring, 0 on the outer edge, K-1 on the floor).
    private class CorridorColumn
    {
        public float across;
        public List<Vector3> pts   = new List<Vector3>();
        public List<float>   kappa = new List<float>();
        public int   footSeg = -1;
        public float footT;
        public bool  snapped;
    }

    private static void BuildLakeCorridor(
        MeshBuild b, LakeFrame f, LakeMouthGeo g, float edge, float rimKind, float shoreKind,
        List<(int seg, float t, Vector3 p)> footExtra)
    {
        var prof = g.m.profile;
        int N = f.N, K = f.K;

        // The river's own section lines across — exactly its outer edge either side — and a
        // line through every foot-of-bank point inside the corridor, so the corridor's last row
        // runs along the foot exactly as the floor's edge does.
        var across = new List<(float x, int footVertex)>();
        foreach (float x in TopColumns(prof, edge))
            if (Mathf.Abs(x) < g.w - 1e-5f) across.Add((x, -1));
        across.Add((g.w, -1));
        across.Add((-g.w, -1));
        for (int i = 0; i < N; i++)
        {
            Vector3 p = f.V[i, K - 1];
            float   a = Across(g, p);
            if (Mathf.Abs(a) >= g.w - 1e-5f || Along(g, p) <= 0f || Along(g, p) > g.reach) continue;

            // A river line already through it ends on it; otherwise it gets a line of its own.
            int on = across.FindIndex(c => c.footVertex < 0 && Mathf.Abs(Mathf.Abs(c.x) - g.w) > 1e-6f &&
                                           Mathf.Abs(c.x - a) < 1e-4f);
            if (on >= 0) across[on] = (across[on].x, i);
            else         across.Add((a, i));
        }
        across.Sort((p, q) => q.x.CompareTo(p.x));   // +w first

        var cols = new List<CorridorColumn>();
        foreach (var (x, fv) in across)
        {
            CorridorColumn col;
            if      (Mathf.Abs(x - g.w) < 1e-6f)  col = SideColumn(f, g, 1, edge);
            else if (Mathf.Abs(x + g.w) < 1e-6f)  col = SideColumn(f, g, 0, edge);
            else                                   col = InnerColumn(f, g, x, fv, edge);
            if (col == null) continue;
            cols.Add(col);
            if (col.footSeg >= 0 && !col.snapped && Mathf.Abs(Mathf.Abs(x) - g.w) > 1e-6f)
                footExtra.Add((col.footSeg, col.footT, col.pts[col.pts.Count - 1]));
        }

        for (int c = 0; c + 1 < cols.Count; c++)
        {
            var A = cols[c]; var B = cols[c + 1];
            int ia = 0, ib = 0;
            while (ia < A.pts.Count - 1 || ib < B.pts.Count - 1)
            {
                bool takeA = ib >= B.pts.Count - 1 ||
                             (ia < A.pts.Count - 1 && A.kappa[ia + 1] <= B.kappa[ib + 1]);
                Vector3 p0 = A.pts[ia], p1 = B.pts[ib], p2 = takeA ? A.pts[ia + 1] : B.pts[ib + 1];

                bool rim = p0.y >= -RimWhisker && p1.y >= -RimWhisker && p2.y >= -RimWhisker;
                b.NextLabel = rim ? "Rim" : "Shore";
                b.NextKind  = rim ? rimKind : shoreKind;
                b.NextPart  = rim ? 1 : 2;
                Up(b, p0, p1, p2);

                if (takeA) ia++; else ib++;
            }
        }
    }

    // A side line of the corridor: the river's last ring, the collar, then every point the rings
    // were cut at, in to the floor.
    private static CorridorColumn SideColumn(LakeFrame f, LakeMouthGeo g, int si, float edge)
    {
        var col  = new CorridorColumn { across = (si == 0 ? -1f : 1f) * g.w };
        var side = g.sides[si];
        if (side.Count == 0) return null;

        var   collar = CollarPoints(f, g, si, edge);
        float first  = side[0].along;
        for (int j = 0; j < collar.Count - 1; j++)
        {
            col.pts.Add(collar[j]);
            col.kappa.Add(-1f + Along(g, collar[j]) / Mathf.Max(first, 1e-5f));
        }

        // Ring crossings carry their ring; the rest are read between them by how far along.
        var known = new List<(float along, float kappa)>();
        foreach (var sp in side) if (!float.IsNaN(sp.kappa)) known.Add((sp.along, sp.kappa));
        float KappaAt(float along)
        {
            if (known.Count == 0) return 0f;
            if (along <= known[0].along) return known[0].kappa;
            for (int j = 1; j < known.Count; j++)
                if (along <= known[j].along)
                {
                    float t = (along - known[j - 1].along) / Mathf.Max(known[j].along - known[j - 1].along, 1e-7f);
                    return Mathf.Lerp(known[j - 1].kappa, known[j].kappa, t);
                }
            return known[known.Count - 1].kappa;
        }

        float run = -1f;
        foreach (var sp in side)
        {
            float k = float.IsNaN(sp.kappa) ? KappaAt(sp.along) : sp.kappa;
            run = Mathf.Max(run, k);
            col.pts.Add(sp.p);
            col.kappa.Add(run);
        }
        var last = side[side.Count - 1];
        col.footSeg = last.footSeg;
        col.footT   = last.footT;
        col.kappa[col.kappa.Count - 1] = f.K - 1;
        return col;
    }

    // A line of the corridor inside it: the river's section line, cut down to the lake's surface
    // wherever the lake is the deeper of the two.
    private static CorridorColumn InnerColumn(LakeFrame f, LakeMouthGeo g, float x, int footVertex, float edge)
    {
        var   col  = new CorridorColumn { across = x };
        var   prof = g.m.profile;
        int   N = f.N, K = f.K;
        float rcOuter = -SectionCut(prof, x, true);
        float rcIn    = -SectionCut(prof, x, false);

        // Where this line crosses each ring — the first time, coming in from the river.
        var hits = new List<(float along, Vector3 p, int k, int seg, float t)>();
        float prev = 0f;
        for (int k = 0; k < K; k++)
        {
            float best = float.MaxValue; Vector2 at = default; int seg = -1; float segT = 0f;
            for (int i = 0; i < N; i++)
            {
                Vector2 a = Flat2(f.V[i, k]), c = Flat2(f.V[(i + 1) % N, k]);
                float fa = Vector2.Dot(a - g.c, g.r) - x, fc = Vector2.Dot(c - g.c, g.r) - x;
                if ((fa >= 0f) == (fc >= 0f)) continue;
                float   t = fa / (fa - fc);
                Vector2 p = a + (c - a) * t;
                float   al = Vector2.Dot(p - g.c, g.d);
                if (al > 0f && al < best) { best = al; at = p; seg = i; segT = t; }
            }
            if (best == float.MaxValue || best < prev) { if (k == K - 1) return null; continue; }
            prev = best;
            hits.Add((best, new Vector3(at.x, 0f, at.y), k, seg, segT));
        }
        if (hits.Count == 0 || hits[hits.Count - 1].k != K - 1) return null;

        // Foot of the bank: snapped onto the foot point this line was made for, if one.
        var footHit = hits[hits.Count - 1];
        if (footVertex >= 0)
        {
            Vector3 fp = f.V[footVertex, K - 1];
            hits[hits.Count - 1] = (Along(g, fp), fp, K - 1, -1, 0f);
            col.snapped = true;
        }
        else
        {
            col.footSeg = footHit.seg;
            col.footT   = footHit.t;
        }

        // The run's last ring, then the collar out to the lake's edge.
        Vector3 l0 = Corner3(g, x, 0f, rcOuter - prof.jointGroove);
        col.pts.Add(l0); col.kappa.Add(-1f);
        float first = hits[0].along;
        int   cs    = Mathf.Max(1, Mathf.CeilToInt(first / edge));
        for (int s = 1; s < cs; s++)
        {
            float al = first * s / cs;
            col.pts.Add(Corner3(g, x, al, rcOuter));
            col.kappa.Add(-1f + al / first);
        }

        for (int h = 0; h < hits.Count; h++)
        {
            var  hit = hits[h];
            bool foot = h == hits.Count - 1;
            float y  = foot ? f.hs[K - 1] : Mathf.Min(f.hsq[hit.k], rcIn);
            col.pts.Add(foot && footVertex >= 0 ? hit.p : new Vector3(hit.p.x, y, hit.p.z));
            col.kappa.Add(hit.k);

            if (foot) break;

            // Between this ring and the next, stepped no longer than the target edge.
            var nx  = hits[h + 1];
            int st  = Mathf.Max(1, Mathf.CeilToInt((nx.along - hit.along) / edge));
            for (int s = 1; s < st; s++)
            {
                float t  = (float)s / st;
                float al = Mathf.Lerp(hit.along, nx.along, t);
                float hy = Mathf.Lerp(f.hsq[hit.k], f.hsq[nx.k], t);
                col.pts.Add(Corner3(g, x, al, Mathf.Min(hy, rcIn)));
                col.kappa.Add(Mathf.Lerp(hit.k, nx.k, t));
            }
        }
        return col;
    }

    // ══════════════════════════════════════════════════════════════
    // WATER
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The lake's water: a grid over the waterline and each river's corridor, its edge snapped
    /// onto that outline and buried a little under the bank, butting each river's own water on
    /// the run's last ring. Its rings are drawn off how far each point is from the nearest shore —
    /// the lake's, a river's banks coming in, an island's, or — with <paramref name="landAbove"/>
    /// (Cut Landscape off) — the landscape's, wherever it stands up through the water.
    /// <paramref name="landAbove"/> takes a point in the lake's space and gives how far the
    /// landscape's ground there is above the lake's water (negative under it).
    /// </summary>
    public static Mesh BuildLakeWater(LakeSettings s, IList<LakeShape.Island> islands,
                                      System.Func<Vector2, float> landAbove = null)
    {
        var b = new MeshBuild();
        var f = BuildLakeFrame(s);
        if (f == null) return b.ToMesh("LakeWater");

        float edge = Mathf.Max(0.005f, s.edge);
        float y    = -s.waterLevel;
        int   N    = f.N;
        var   mouths = f.mouths.FindAll(g => g.valid);

        // The waterline as the bank was moved, pushed a little further under the bank.
        var shoreLine = new Vector2[N];
        var buried    = new Vector2[N];
        for (int i = 0; i < N; i++)
        {
            shoreLine[i] = f.water[i];
            float room = Vector2.Distance(f.water[i], Flat2(f.V[i, 0]));
            buried[i]  = f.water[i] - f.n[i] * Mathf.Min(edge * 0.5f, room * 0.5f);
        }

        var bands = new List<(LakeMouthGeo g, float half, float shore)>();
        foreach (var g in mouths)
        {
            float shore = WaterHalfWidth(g.m.profile, s.waterLevel);
            float half  = Mathf.Min(g.w, WaterRibbonHalfWidth(g.m.profile, s.waterLevel) + edge * 0.25f);
            bands.Add((g, half, shore));
        }

        bool InBand(Vector2 p, out int which)
        {
            which = -1;
            for (int m = 0; m < bands.Count; m++)
            {
                var (g, half, _) = bands[m];
                float al = Vector2.Dot(p - g.c, g.d), ac = Vector2.Dot(p - g.c, g.r);
                if (al >= 0f && al <= g.reach && Mathf.Abs(ac) <= half) { which = m; return true; }
            }
            return false;
        }
        bool Inside(Vector2 p) => LakeShape.Contains(buried, p) || InBand(p, out _);

        // Nearest point on the outline of all that, for a grid point left outside it.
        Vector2 Snap(Vector2 p)
        {
            float   best = float.MaxValue;
            Vector2 at   = p;
            for (int i = 0; i < N; i++)
            {
                Vector2 a = buried[i], c = buried[(i + 1) % N];
                Vector2 q = ClosestOnSegment(p, a, c);
                if (InBand(q, out _)) continue;
                float d = (q - p).sqrMagnitude;
                if (d < best) { best = d; at = q; }
            }
            foreach (var (g, half, _) in bands)
            {
                Vector2 l0 = g.c - g.r * half, l1 = g.c + g.r * half;
                Vector2 e0 = l0 + g.d * g.reach, e1 = l1 + g.d * g.reach;
                foreach (var (a, c) in new[] { (l0, l1), (l0, e0), (l1, e1) })
                {
                    Vector2 q = ClosestOnSegment(p, a, c);
                    if (LakeShape.Contains(buried, q) && !(a == l0 && c == l1)) continue;
                    float d = (q - p).sqrMagnitude;
                    if (d < best) { best = d; at = q; }
                }
            }
            return at;
        }

        // A river's own water running on into the lake: its corridor, square across within the
        // river's waterlines, from the line its water butts on. Open water, not a shore. A hair
        // behind that line counts too — the grid's corners snapped onto it land either side of it.
        bool InRiverWater(Vector2 p)
        {
            foreach (var (g, _, shore) in bands)
            {
                float al = Vector2.Dot(p - g.c, g.d), ac = Vector2.Dot(p - g.c, g.r);
                if (al >= -1e-3f && al <= g.reach && Mathf.Abs(ac) < shore) return true;
            }
            return false;
        }

        // Each corridor's two waterlines, from the line the river's water butts on to where they
        // run out onto the lake's own waterline. Past there the bank they lie along is under the
        // lake, and the lake's waterline either side of the corridor is the shore.
        var riverBanks = new List<(Vector2 a, Vector2 c)>();
        foreach (var (g, _, shore) in bands)
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 a   = g.c + g.r * (side * shore);
                float   end = g.reach;
                if (LakeShape.Contains(shoreLine, a)) end = 0f;
                else
                    for (int i = 0; i < N; i++)
                    {
                        Vector2 u = shoreLine[i], v = shoreLine[(i + 1) % N];
                        float fu = Vector2.Dot(u - a, g.r), fv = Vector2.Dot(v - a, g.r);
                        if ((fu >= 0f) == (fv >= 0f)) continue;
                        float al = Vector2.Dot(u + (v - u) * (fu / (fu - fv)) - a, g.d);
                        if (al > 0f && al < end) end = al;
                    }
                riverBanks.Add((a, a + g.d * end));
            }

        // The grid's reach: the waterline and each corridor.
        Vector2 lo = buried[0], hi = buried[0];
        foreach (var p in buried) { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
        foreach (var (g, half, _) in bands)
            foreach (var p in new[] { g.c - g.r * half, g.c + g.r * half })
            { lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
        lo -= Vector2.one * edge; hi += Vector2.one * edge;
        float size = Mathf.Max(hi.x - lo.x, hi.y - lo.y);

        // Landscape left whole through the lake (Cut Landscape off): where its ground comes up
        // through the water is a shore too, traced off the ground over the lake.
        var land = landAbove != null ? LandWaterline.Trace(landAbove, lo, hi, Mathf.Max(edge * 0.5f, size / 200f)) : null;

        // How far a point is from the nearest real shore: the lake's waterline, broken where a
        // river's water runs in, and each river's own waterlines up to it. Measured to the river's
        // waterlines wherever the point is — a corner buried under a corridor's bank is that far
        // from it, not from the lake's waterline beyond.
        float ShoreDistance(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < N; i++)
            {
                Vector2 a = shoreLine[i], c = shoreLine[(i + 1) % N];
                Vector2 q = ClosestOnSegment(p, a, c);
                if (InRiverWater(q)) continue;   // open water toward the river, not a shore
                best = Mathf.Min(best, (q - p).magnitude);
            }
            foreach (var (a, c) in riverBanks)
                best = Mathf.Min(best, (ClosestOnSegment(p, a, c) - p).magnitude);
            if (islands != null)
                foreach (var isl in islands)
                {
                    if (isl == null) continue;
                    // Where its bank, from its top down to the floor, crosses the water.
                    float t  = Mathf.Clamp01((isl.top + s.waterLevel) / Mathf.Max(isl.top + isl.floorDepth, 1e-4f));
                    float dw = -isl.bank * SmootherInverse(t);
                    best = Mathf.Min(best, Mathf.Abs(isl.Inside(p) - dw));
                }
            if (land != null) best = Mathf.Min(best, land.Distance(p, best));
            return best == float.MaxValue ? 0f : best;
        }

        // The grid.
        float cell = GeneratedMeshComplexity.Current.LakeWaterCell(edge, size);   // Complexity > Lakes > Water Cell Size
        int   nx   = Mathf.Max(1, Mathf.CeilToInt((hi.x - lo.x) / cell));
        int   nz   = Mathf.Max(1, Mathf.CeilToInt((hi.y - lo.y) / cell));

        var inside = new bool[nx + 1, nz + 1];
        var point  = new Vector2[nx + 1, nz + 1];
        for (int ix = 0; ix <= nx; ix++)
            for (int iz = 0; iz <= nz; iz++)
            {
                var p = lo + new Vector2(ix * cell, iz * cell);
                point[ix, iz]  = p;
                inside[ix, iz] = Inside(p);
            }

        var snapped = new Dictionary<int, Vector2>();
        Vector2 At(int ix, int iz)
        {
            if (inside[ix, iz]) return point[ix, iz];
            int key = ix * (nz + 1) + iz;
            if (!snapped.TryGetValue(key, out var q)) snapped[key] = q = Snap(point[ix, iz]);
            return q;
        }

        // Every corner's distance from the shore, for the rings, and the deepest point to draw
        // them round.
        var corners = new List<(Vector2 a, Vector2 c, Vector2 d, Vector2 e)>();
        for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                if (!(inside[ix, iz] || inside[ix + 1, iz] || inside[ix + 1, iz + 1] || inside[ix, iz + 1])) continue;
                corners.Add((At(ix, iz), At(ix + 1, iz), At(ix + 1, iz + 1), At(ix, iz + 1)));
            }

        var distCache = new Dictionary<Vector2, float>();
        float Dist(Vector2 p)
        {
            if (!distCache.TryGetValue(p, out float d)) distCache[p] = d = ShoreDistance(p);
            return d;
        }

        float   R    = 0f;
        Vector2 pole = LakeShape.Centre(shoreLine);
        foreach (var q in corners)
            foreach (var p in new[] { q.a, q.c, q.d, q.e })
            {
                if (land != null && land.Dry(p)) continue;   // under the landscape: not open water
                float d = Dist(p);
                if (d > R) { R = d; pole = p; }
            }
        R = Mathf.Max(R, 0.01f);

        // Lake kind: UV1 = (metres to the shore at this corner, R, the deepest point x, z) — the
        // shader draws the rings straight off the baked shore distance, so they follow the
        // outline, the rivers' banks and the islands rather than a circle round the origin.
        // Signed: a corner buried out under the bank reads negative, so the distance passes
        // through 0 on the shore itself rather than bouncing back up past it.
        Vector4 Edge(Vector2 p)
        {
            float d = Dist(p);
            if ((!LakeShape.Contains(shoreLine, p) && !InRiverWater(p)) || (land != null && land.Dry(p))) d = -d;
            return new Vector4(d, R, pole.x, pole.y);
        }
        Vector4 Flow(Vector2 p) => new Vector4(0f, 0f, 1f, LakeKind);

        void WaterTri(Vector2 p, Vector2 q, Vector2 r)
        {
            if (Cross(q - p, r - q) > 0f) { var t = q; q = r; r = t; }   // look up
            if (Mathf.Abs(Cross(q - p, r - q)) < 1e-10f) return;
            b.Tri(new Vector3(p.x, y, p.y), new Vector3(q.x, y, q.y), new Vector3(r.x, y, r.y),
                  Edge(p), Edge(q), Edge(r), Flow(p), Flow(q), Flow(r));
        }

        // A grid cell turns counter-clockwise seen from above (x right, z up). Snapping onto the
        // outline can fold a corner cell over; a folded face lies under the bank and is left out.
        foreach (var q in corners)
        {
            if (Cross(q.c - q.a, q.d - q.c) > 0f) WaterTri(q.a, q.c, q.d);
            if (Cross(q.d - q.a, q.e - q.d) > 0f) WaterTri(q.a, q.d, q.e);
        }

        return b.ToMesh("LakeWater");
    }

    /// <summary>
    /// Where the landscape comes up through a lake's water: its ground sampled on a grid over the
    /// lake, the waterline traced through it (marching squares), the pieces kept in buckets so a
    /// point finds the nearest quickly.
    /// </summary>
    private sealed class LandWaterline
    {
        private Vector2 _lo;
        private float   _cell, _bucket;
        private int     _nx, _nz, _bx, _bz;
        private float[,] _h;
        private List<(Vector2 a, Vector2 c)>[,] _buckets;
        public int Pieces { get; private set; }

        public static LandWaterline Trace(System.Func<Vector2, float> above, Vector2 lo, Vector2 hi, float cell)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var w  = new LandWaterline { _lo = lo, _cell = cell };
            w._nx = Mathf.Max(1, Mathf.CeilToInt((hi.x - lo.x) / cell));
            w._nz = Mathf.Max(1, Mathf.CeilToInt((hi.y - lo.y) / cell));
            w._h  = new float[w._nx + 1, w._nz + 1];
            bool anyDry = false;
            for (int i = 0; i <= w._nx; i++)
                for (int j = 0; j <= w._nz; j++)
                {
                    float v = above(lo + new Vector2(i * cell, j * cell));
                    if (v == 0f) v = -1e-6f;   // on the line exactly: count it as wet
                    w._h[i, j] = v;
                    anyDry |= v > 0f;
                }

            w._bucket  = cell * 4f;
            w._bx      = Mathf.Max(1, Mathf.CeilToInt(w._nx / 4f));
            w._bz      = Mathf.Max(1, Mathf.CeilToInt(w._nz / 4f));
            w._buckets = new List<(Vector2, Vector2)>[w._bx, w._bz];

            if (anyDry)
                for (int i = 0; i < w._nx; i++)
                    for (int j = 0; j < w._nz; j++)
                        w.TraceCell(i, j);

            Debug.Log($"[LakeLand] landscape waterline: {w.Pieces} pieces, grid {w._nx + 1}x{w._nz + 1} at {cell:0.###} m, {sw.ElapsedMilliseconds} ms");
            return w.Pieces > 0 ? w : null;
        }

        private Vector2 Corner(int i, int j) => _lo + new Vector2(i * _cell, j * _cell);

        private void TraceCell(int i, int j)
        {
            // Corners counter-clockwise from bottom left; positive = landscape above the water.
            float v0 = _h[i, j], v1 = _h[i + 1, j], v2 = _h[i + 1, j + 1], v3 = _h[i, j + 1];
            int code = (v0 > 0f ? 1 : 0) | (v1 > 0f ? 2 : 0) | (v2 > 0f ? 4 : 0) | (v3 > 0f ? 8 : 0);
            if (code == 0 || code == 15) return;

            Vector2 c0 = Corner(i, j), c1 = Corner(i + 1, j), c2 = Corner(i + 1, j + 1), c3 = Corner(i, j + 1);
            Vector2 X(Vector2 a, float va, Vector2 b, float vb) => a + (b - a) * (va / (va - vb));
            Vector2 bottom = (v0 > 0f) != (v1 > 0f) ? X(c0, v0, c1, v1) : default;
            Vector2 right  = (v1 > 0f) != (v2 > 0f) ? X(c1, v1, c2, v2) : default;
            Vector2 top    = (v2 > 0f) != (v3 > 0f) ? X(c2, v2, c3, v3) : default;
            Vector2 left   = (v3 > 0f) != (v0 > 0f) ? X(c3, v3, c0, v0) : default;

            switch (code)
            {
                case 1: case 14: Add(left, bottom);  break;
                case 2: case 13: Add(bottom, right); break;
                case 4: case 11: Add(right, top);    break;
                case 8: case 7:  Add(top, left);     break;
                case 3: case 12: Add(left, right);   break;
                case 6: case 9:  Add(bottom, top);   break;
                case 5: case 10:
                {
                    // A saddle: the middle decides which corners join.
                    bool midDry = (v0 + v1 + v2 + v3) > 0f;
                    bool c0Dry  = v0 > 0f;
                    if (midDry == c0Dry) { Add(bottom, right); Add(top, left); }
                    else                 { Add(left, bottom);  Add(right, top); }
                    break;
                }
            }
        }

        private void Add(Vector2 a, Vector2 c)
        {
            Pieces++;
            int i0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, c.x) - _lo.x) / _bucket), 0, _bx - 1);
            int i1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, c.x) - _lo.x) / _bucket), 0, _bx - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.y, c.y) - _lo.y) / _bucket), 0, _bz - 1);
            int j1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.y, c.y) - _lo.y) / _bucket), 0, _bz - 1);
            for (int i = i0; i <= i1; i++)
                for (int j = j0; j <= j1; j++)
                    (_buckets[i, j] ??= new List<(Vector2, Vector2)>()).Add((a, c));
        }

        /// <summary>Metres to the nearest piece of the waterline, or <paramref name="cap"/> if none is nearer.</summary>
        public float Distance(Vector2 p, float cap)
        {
            float best = cap;
            int pi = Mathf.FloorToInt((p.x - _lo.x) / _bucket);
            int pj = Mathf.FloorToInt((p.y - _lo.y) / _bucket);
            int rMax = Mathf.Max(Mathf.Max(Mathf.Abs(pi), Mathf.Abs(pi - _bx)), Mathf.Max(Mathf.Abs(pj), Mathf.Abs(pj - _bz))) + 1;
            for (int r = 0; r <= rMax; r++)
            {
                // Everything past ring r - 1 is at least (r - 1) buckets away.
                if ((r - 1) * _bucket > best) break;
                for (int i = pi - r; i <= pi + r; i++)
                    for (int j = pj - r; j <= pj + r; j++)
                    {
                        if (Mathf.Max(Mathf.Abs(i - pi), Mathf.Abs(j - pj)) != r) continue;
                        if (i < 0 || j < 0 || i >= _bx || j >= _bz) continue;
                        var list = _buckets[i, j];
                        if (list == null) continue;
                        foreach (var (a, c) in list)
                            best = Mathf.Min(best, (ClosestOnSegment(p, a, c) - p).magnitude);
                    }
            }
            return best;
        }

        /// <summary>Whether the landscape stands above the water here (the sampled ground, read between samples).</summary>
        public bool Dry(Vector2 p)
        {
            float fx = (p.x - _lo.x) / _cell, fz = (p.y - _lo.y) / _cell;
            if (fx < 0f || fz < 0f || fx > _nx || fz > _nz) return false;
            int   i  = Mathf.Min(Mathf.FloorToInt(fx), _nx - 1), j = Mathf.Min(Mathf.FloorToInt(fz), _nz - 1);
            float tx = fx - i, tz = fz - j;
            float h  = Mathf.Lerp(Mathf.Lerp(_h[i, j], _h[i + 1, j], tx), Mathf.Lerp(_h[i, j + 1], _h[i + 1, j + 1], tx), tz);
            return h > 0f;
        }
    }

    private static Vector2 ClosestOnSegment(Vector2 p, Vector2 a, Vector2 c)
    {
        Vector2 ac = c - a;
        float   t  = ac.sqrMagnitude > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ac) / ac.sqrMagnitude) : 0f;
        return a + ac * t;
    }

    // Where the smootherstep curve reaches t — the island's bank read backward.
    private static float SmootherInverse(float t)
    {
        float lo = 0f, hi = 1f;
        for (int i = 0; i < 24; i++)
        {
            float m = (lo + hi) * 0.5f;
            float v = m * m * m * (m * (m * 6f - 15f) + 10f);
            if (v < t) lo = m; else hi = m;
        }
        return (lo + hi) * 0.5f;
    }

    // ══════════════════════════════════════════════════════════════
    // ISLANDS
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// An island's ground: a grid over everything it reaches, at its height, kept wherever it
    /// stands above the lake's floor — its edge is down under the floor, out of sight. Built with
    /// shared corners so its normals come out smooth, as a hill's.
    /// </summary>
    public static Mesh BuildLakeIsland(LakeShape.Island island, float edge)
    {
        var mesh = new Mesh { name = "LakeIsland" };
        if (island == null || !island.Valid) return mesh;

        LakeIslandGround(island, edge, out var used, out var tris);

        if (used.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(used);
        mesh.SetTriangles(tris, 0);
        var uv = new List<Vector2>(used.Count);
        foreach (var v in used) uv.Add(new Vector2(v.x, v.z));
        mesh.SetUVs(0, uv);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    /// <summary>
    /// The island's ground as corners and faces (the mesh's, before it is made one). A grid of
    /// Ground Cell Size squares; where a whole block of them lies under the lake floor — past the
    /// foot of the bank, where the ground fans out down into the basin — the block is cut as one
    /// Lower Cell Size square. A block beside ground squares is fanned from its middle through
    /// every corner along that side, so the two meet with no gap; corners stay shared, so the
    /// normals stay smooth across.
    /// </summary>
    internal static void LakeIslandGround(LakeShape.Island island, float edge,
                                          out List<Vector3> used, out List<int> tris)
    {
        Rect  box  = island.Bounds();
        float size = Mathf.Max(box.width, box.height);
        var   cx   = GeneratedMeshComplexity.Current;
        float cell = cx.LakeIslandGroundCell(edge, size);   // Complexity > Lake Islands > Ground Cell Size
        int   k    = cx.LakeIslandLowerBlock(cell);         // Complexity > Lake Islands > Lower Cell Size, in ground squares
        int   nx   = Mathf.Max(2, Mathf.CeilToInt(box.width  / cell));
        int   nz   = Mathf.Max(2, Mathf.CeilToInt(box.height / cell));

        float foot  = -Mathf.Max(0.01f, island.bank);   // the foot of the bank: the lake floor
        var   verts = new List<Vector3>((nx + 1) * (nz + 1));
        var   lower = new bool[(nx + 1) * (nz + 1)];
        for (int iz = 0; iz <= nz; iz++)
            for (int ix = 0; ix <= nx; ix++)
            {
                var p = new Vector2(box.xMin + ix * cell, box.yMin + iz * cell);
                verts.Add(new Vector3(p.x, island.Height(p, out float d), p.y));
                lower[verts.Count - 1] = d <= foot;
            }

        float floor = -island.floorDepth - island.basinDepth - 0.01f;
        int   I(int ix, int iz) => iz * (nx + 1) + ix;

        // The blocks wholly under the lake floor. Squares past the last whole block stay ground squares.
        int bx = k > 1 ? nx / k : 0, bz = k > 1 ? nz / k : 0;
        var coarse = new bool[Mathf.Max(1, bx), Mathf.Max(1, bz)];
        for (int jz = 0; jz < bz; jz++)
            for (int jx = 0; jx < bx; jx++)
            {
                bool all = true;
                for (int iz = jz * k; iz <= (jz + 1) * k && all; iz++)
                    for (int ix = jx * k; ix <= (jx + 1) * k && all; ix++)
                        all = lower[I(ix, iz)];
                coarse[jx, jz] = all;
            }
        bool Coarse(int jx, int jz) => jx >= 0 && jz >= 0 && jx < bx && jz < bz && coarse[jx, jz];

        tris = new List<int>();

        // Ground squares.
        for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                if (k > 1 && Coarse(ix / k, iz / k)) continue;
                int a = I(ix, iz), c = I(ix + 1, iz), d = I(ix + 1, iz + 1), e = I(ix, iz + 1);
                float top = Mathf.Max(Mathf.Max(verts[a].y, verts[c].y), Mathf.Max(verts[d].y, verts[e].y));
                if (top < floor) continue;
                // Looking up: (a, e, d) and (a, d, c) wind clockwise seen from above.
                tris.Add(a); tris.Add(e); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(c);
            }

        // Lower squares.
        var ring = new List<int>();
        for (int jz = 0; jz < bz; jz++)
            for (int jx = 0; jx < bx; jx++)
            {
                if (!coarse[jx, jz]) continue;
                int x0 = jx * k, z0 = jz * k, x1 = x0 + k, z1 = z0 + k;

                // Kept, as a ground square is, while any of it stands above what is cut away.
                float top = float.MinValue;
                for (int iz = z0; iz <= z1; iz++)
                    for (int ix = x0; ix <= x1; ix++)
                        top = Mathf.Max(top, verts[I(ix, iz)].y);
                if (top < floor) continue;

                // A side beside ground squares takes every one of their corners along it.
                bool left = !Coarse(jx - 1, jz), right = !Coarse(jx + 1, jz);
                bool down = !Coarse(jx, jz - 1), up    = !Coarse(jx, jz + 1);
                if (!(left || right || down || up))
                {
                    int a = I(x0, z0), c = I(x1, z0), d = I(x1, z1), e = I(x0, z1);
                    tris.Add(a); tris.Add(e); tris.Add(d);
                    tris.Add(a); tris.Add(d); tris.Add(c);
                    continue;
                }

                // Round its edge clockwise seen from above (as a, e, d, c), then fanned from its middle.
                ring.Clear();
                for (int iz = z0; iz < z1; iz += left  ? 1 : k) ring.Add(I(x0, iz));   // up the left side
                for (int ix = x0; ix < x1; ix += up    ? 1 : k) ring.Add(I(ix, z1));   // along the top
                for (int iz = z1; iz > z0; iz -= right ? 1 : k) ring.Add(I(x1, iz));   // down the right side
                for (int ix = x1; ix > x0; ix -= down  ? 1 : k) ring.Add(I(ix, z0));   // back along the bottom

                var mid = new Vector2(box.xMin + (x0 + k * 0.5f) * cell, box.yMin + (z0 + k * 0.5f) * cell);
                int m   = verts.Count;
                verts.Add(new Vector3(mid.x, island.Height(mid), mid.y));
                for (int r = 0; r < ring.Count; r++)
                {
                    tris.Add(m); tris.Add(ring[r]); tris.Add(ring[(r + 1) % ring.Count]);
                }
            }

        // Only what is used.
        var remap = new Dictionary<int, int>();
        used = new List<Vector3>();
        for (int t = 0; t < tris.Count; t++)
        {
            if (!remap.TryGetValue(tris[t], out int r)) { r = used.Count; remap[tris[t]] = r; used.Add(verts[tris[t]]); }
            tris[t] = r;
        }
    }

    /// <summary>
    /// An island's banks for the boat: a wall wherever its ground comes up through the water,
    /// traced off its own faces, looking out over the water round it. Built with the island, not
    /// the lake — the island generates on its own.
    /// </summary>
    public static Mesh BuildLakeIslandBanks(LakeShape.Island island, Mesh ground, float waterLevel)
    {
        var walls = new MeshBuild();
        if (island == null || !island.Valid || ground == null) return walls.ToMesh("LakeIslandBanks");

        float botY = -Mathf.Max(0.01f, island.floorDepth) - 0.05f;
        float topY = 0.05f;

        var built = new MeshBuild();
        var v = ground.vertices; var t = ground.triangles;
        for (int i = 0; i + 2 < t.Length; i += 3) built.Tri(v[t[i]], v[t[i + 1]], v[t[i + 2]]);
        Rect box = island.Bounds();
        foreach (var piece in built.Shoreline(-waterLevel, new Vector3(box.xMin, 0f, box.yMin)))
            Wall(walls, piece.a, piece.c, botY, topY, piece.water);
        return walls.ToMesh("LakeIslandBanks");
    }

    /// <summary>
    /// An island as river run stone, for a Structural lake: every face its Island Bank stone.
    /// </summary>
    public static Mesh ShadeLakeIsland(Mesh island, RiverRunShadingSettings shading)
    {
        if (island == null) return null;
        int faces = island.triangles.Length / 3;
        var kinds = new List<float>(faces);
        float kind = shading != null ? (float)shading.lakeIslandBank : 0f;
        for (int i = 0; i < faces; i++) kinds.Add(kind);
        var labels = new List<string>(faces);
        for (int i = 0; i < faces; i++) labels.Add("Island Bank");
        return ShadeAsStone(island, 0f, null, kinds, null, designation: StoneDesignation.Lakes,
                            faceLabels: labels);
    }
}
