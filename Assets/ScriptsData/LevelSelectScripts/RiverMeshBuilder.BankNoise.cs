using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Bank Noise: a natural run's banks wobbling in and out along the river.
///
/// Nothing new is built. Each ring's points are moved across, in plan only, by a shift that is
/// whole at the waterline and eases to nothing at the channel's centreline and at the top of the
/// bank (where the inner corner comes level, or the outer edge on a fully rounded walls-off rim).
/// Heights are untouched, so the water's flat surface cuts the moved bank on a wobbling line by
/// itself; the water ribbon, its waterlines and the boat's bank walls are moved by the same shift
/// so they stay buried in, and standing on, the bank they were built for.
///
/// Each bank has its own noise, keyed by distance along the run's own centres (bankLine), so
/// anything swept along a different set of centres — the water, refilled and lead in — reads the
/// same shift at the same place. It eases out over one wobble at both ends of the run, round every
/// junction mouth cut into it, and round the path's nodes that build something from the section.
/// </summary>
public static partial class RiverMeshBuilder
{
    // The most a bank may move, as a share of the room the shift eases over: past this the
    // stretched points would pass their neighbours and fold the bank over itself.
    private const float BankFoldShare = 0.6f;

    // How much further in under a pool's bank its water's edge is carried, as a share of the
    // bank's move there — see PoolBankWarp.ApplyWater.
    private const float WaterBury = 0.15f;

    /// <summary>
    /// Records the centres a run was sampled at on its profile copy — the line its bank noise is
    /// measured along — and holds the noise still round each junction mouth cut into it.
    /// Leaves the copy without noise when its path has none.
    /// </summary>
    public static void StampBankLine(RiverProfile p, IList<Vector3> centres, IList<RiverNotch> notches)
    {
        if (p == null) return;
        p.bankLine   = null;
        p.bankMouths = null;
        if (p.bankNoise <= 0f || centres == null || centres.Count < 2) return;

        p.bankLine = new Vector3[centres.Count];
        for (int i = 0; i < centres.Count; i++) p.bankLine[i] = centres[i];

        if (notches == null || notches.Count == 0) return;

        var mouths = new List<Vector4>(notches.Count);
        foreach (var n in notches)
        {
            // The river's heading where the branch leaves it, for how long a stretch it opens.
            int     k   = NearestCentre(centres, n.centre);
            Vector3 fwd = centres[Mathf.Min(k + 1, centres.Count - 1)] - centres[Mathf.Max(k - 1, 0)];
            fwd.y = 0f;
            Vector3 dir = n.direction;
            dir.y = 0f;
            float angle = fwd.sqrMagnitude > 1e-10f && dir.sqrMagnitude > 1e-10f
                        ? Vector3.Angle(fwd, dir) * Mathf.Deg2Rad
                        : HalfPi;

            var   branch = n.profile ?? p;
            float reach  = JunctionSpan(p, branch, angle) + FlareReach(branch) + p.OuterWidth * 0.5f;
            mouths.Add(new Vector4(n.centre.x, n.centre.y, n.centre.z, reach));
        }
        p.bankMouths = mouths.ToArray();
    }

    private static bool HasBankNoise(RiverProfile p)
        => p != null && p.bankNoise > 0f && p.bankLine != null && p.bankLine.Length >= 2;

    /// <summary>
    /// How far each bank is moved out at each of <paramref name="centres"/>: x the right bank, y
    /// the left, positive outward. Not yet held to what the section has room for — see
    /// <see cref="BankOutward"/>. Null when the run has no bank noise, so everything is built
    /// exactly as before.
    /// </summary>
    private static Vector2[] BankShiftsAlong(RiverProfile p, IList<Vector3> centres)
    {
        if (!HasBankNoise(p) || centres == null || centres.Count == 0) return null;

        var line = p.bankLine;
        var arc  = new float[line.Length];
        for (int i = 1; i < line.Length; i++) arc[i] = arc[i - 1] + Vector3.Distance(line[i - 1], line[i]);
        float total = arc[line.Length - 1];

        float wobble = Mathf.Max(0.05f, p.bankNoiseLength);

        // Each held point as a stretch along the line.
        var quiet = new List<Vector2>();
        void Hold(Vector4[] points)
        {
            if (points == null) return;
            foreach (var q in points)
                quiet.Add(new Vector2(ArcNearest(line, arc, new Vector3(q.x, q.y, q.z)), q.w));
        }
        Hold(p.bankQuiet);
        Hold(p.bankMouths);

        int seedR = p.bankNoiseSeed * 2;
        int seedL = p.bankNoiseSeed * 2 + 1;

        var shifts = new Vector2[centres.Count];
        for (int j = 0; j < centres.Count; j++)
        {
            float s = ArcNearest(line, arc, centres[j]);

            // Nothing at either end, eased in over one wobble.
            float fade = Ease01(Mathf.Min(s, total - s) / wobble);
            foreach (var q in quiet)
                fade *= Ease01((Mathf.Abs(s - q.x) - q.y) / wobble);

            if (fade <= 0f) continue;

            float t = s / wobble;
            shifts[j] = new Vector2(BankNoise1D(t, seedR), BankNoise1D(t, seedL)) * (p.bankNoise * fade);
        }
        return shifts;
    }

    /// <summary>Where across the section the shift is whole, and where it has eased out.</summary>
    private struct BankRamp
    {
        public float shore;   // the waterline: the shift is whole here
        public float top;     // the top of the bank: nothing from here out
        public float limit;   // the most a bank may move before it folds
    }

    private static BankRamp BankRampOf(RiverProfile p)
    {
        var   r         = new BankRamp();
        float halfInner = p.innerWidth * 0.5f;
        var   c         = CornersOf(p);

        r.top   = halfInner + c.innerX;
        r.shore = Mathf.Clamp(WaterHalfWidth(p, p.bankWaterLevel), 0f, r.top);
        if (r.shore <= 0.0001f) r.shore = Mathf.Min(halfInner * 0.5f, r.top);

        r.limit = BankFoldShare * Mathf.Max(0f, Mathf.Min(r.shore, r.top - r.shore));
        return r;
    }

    /// <summary>
    /// How far out a point <paramref name="a"/> from the centreline (the profile's own section,
    /// either side) is moved by a bank shifted out by <paramref name="shift"/>. Whole on the
    /// waterline, easing to nothing at the centreline and the bank top. <paramref name="squeeze"/>
    /// is how much a width override has narrowed the channel at this ring (1 for none), which
    /// leaves the bank that much less room.
    /// </summary>
    private static float BankOutward(BankRamp r, float a, float shift, float squeeze)
    {
        if (a <= 0f || a >= r.top || shift == 0f) return 0f;

        float lim = r.limit * Mathf.Clamp01(squeeze);
        float s   = Mathf.Clamp(shift, -lim, lim);

        float w = a <= r.shore
                ? Ease01(a / Mathf.Max(r.shore, 1e-6f))
                : 1f - Ease01((a - r.shore) / Mathf.Max(r.top - r.shore, 1e-6f));
        return w * s;
    }

    /// <summary>The move across for a point <paramref name="x"/> across the section — signed, as
    /// x is: the right bank (x &gt; 0) reads <c>shift.x</c>, the left <c>shift.y</c>.</summary>
    private static float BankAcross(BankRamp r, float x, Vector2 shift, float squeeze)
        => x >= 0f ?  BankOutward(r,  x, shift.x, squeeze)
                   : -BankOutward(r, -x, shift.y, squeeze);

    private static float Ease01(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// Smooth noise along a line, -1 to 1 at the lattice and a whisker past it between: a random
    /// height at every whole <paramref name="t"/>, passed through on a Catmull-Rom curve so the
    /// bank never kinks or sits flat at a lattice point.
    /// </summary>
    /// <paramref name="period"/> above 0 repeats the noise every that many lattice steps, so a
    /// bank that goes all the way round a pool meets itself.
    private static float BankNoise1D(float t, int seed, int period = 0)
    {
        int   i = Mathf.FloorToInt(t);
        float f = t - i;

        int Wrap(int k) => period > 0 ? ((k % period) + period) % period : k;

        float p0 = BankHash(Wrap(i - 1), seed), p1 = BankHash(Wrap(i), seed);
        float p2 = BankHash(Wrap(i + 1), seed), p3 = BankHash(Wrap(i + 2), seed);

        float f2 = f * f, f3 = f2 * f;
        return 0.5f * (2f * p1 + (p2 - p0) * f
                     + (2f * p0 - 5f * p1 + 4f * p2 - p3) * f2
                     + (3f * p1 - p0 - 3f * p2 + p3) * f3);
    }

    private static float BankHash(int i, int seed)
    {
        unchecked
        {
            uint h = (uint)i * 0x9E3779B1u ^ (uint)seed * 0x85EBCA77u;
            h ^= h >> 15; h *= 0x2C1B3C6Du;
            h ^= h >> 12; h *= 0x297A2D39u;
            h ^= h >> 15;
            return (h & 0xFFFFFF) / (float)0xFFFFFF * 2f - 1f;
        }
    }

    // ══════════════════════════════════════════════════════════════
    // POOLS
    // ══════════════════════════════════════════════════════════════

    // One bank of a pool: the outer one, or the island's edge. Measured across from the
    // channel's deepest ring, outward for the outer bank and inward for the island.
    private struct PoolBank
    {
        public bool     on;
        public BankRamp ramp;
        public int      period;   // wobbles round the circle — whole, so the noise meets itself
        public int      seed;
    }

    /// <summary>
    /// A natural pool's Bank Noise, read off the river the pool is assigned to: the bank wobbles
    /// in and out round the circle, as a run's does along the river. Every vertex the pool's
    /// stone, its water and its boat walls are built from goes through <see cref="Apply"/>, a
    /// move in plan only, out from the pool's middle — so all three move together and stay
    /// joined wherever they met. Whole at the waterline, easing to nothing at the channel's
    /// deepest ring and at the top of the bank, where the rim and the ground stay put.
    ///
    /// Held still across each river's mouth and eased in over one wobble either side, so the
    /// river's own section, water and banks carry on into the pool exactly as they did.
    /// </summary>
    private sealed class PoolBankWarp
    {
        public float    amount;
        public float    wobble;
        public float    mid;          // the channel's deepest ring
        public float    shoreRadius;  // the outer waterline, where the mouths are measured
        public PoolBank outer;
        public PoolBank island;

        // Each mouth, as a heading and how far round either side of it the river opens.
        public readonly List<Vector2> mouths = new List<Vector2>();

        public Vector3 Apply(Vector3 p) => Move(p, 0f);

        /// <summary>
        /// The same move for the pool's water, carried that bit further in under the bank. The
        /// bank between two of its vertices is a straight edge across a curve the noise has
        /// bent, so it no longer runs exactly where the water's edge was moved to — and the
        /// water's edge was only ever a few millimetres under it. Out on the flat water nothing
        /// shows the difference; at its buried edge it keeps the bank from opening a crack.
        /// </summary>
        public Vector3 ApplyWater(Vector3 p) => Move(p, WaterBury);

        private Vector3 Move(Vector3 p, float bury)
        {
            float r = Mathf.Sqrt(p.x * p.x + p.z * p.z);
            if (r < 1e-6f) return p;

            float    a       = r - mid;
            bool     outward = a >= 0f;
            PoolBank bank    = outward ? outer : island;
            float    across  = Mathf.Abs(a);
            if (!bank.on || across <= 0f || across >= bank.ramp.top) return p;

            float angle = Mathf.Atan2(p.x, p.z);

            // Only the outer bank has mouths in it; the rivers reach in no further than the
            // channel's deepest ring, which is where the island's bank begins.
            float fade = 1f;
            if (outward)
                foreach (var m in mouths)
                {
                    float off = Mathf.Max(0f, Mathf.Abs(DeltaRad(m.x, angle)) - m.y);
                    fade *= Ease01(off * shoreRadius / wobble);
                    if (fade <= 0f) return p;
                }

            float t     = Mathf.Repeat(angle / TwoPi, 1f) * bank.period;
            float shift = BankNoise1D(t, bank.seed, bank.period) * amount * fade;
            float move  = BankOutward(bank.ramp, across, shift, 1f);
            if (move == 0f) return p;

            // Always into the bank, whichever way the bank itself moved.
            if (bury > 0f) move += bury * Mathf.Abs(BankOutward(bank.ramp, across, Mathf.Abs(shift), 1f));

            float k = (r + (outward ? move : -move)) / r;
            return new Vector3(p.x * k, p.y, p.z * k);
        }
    }

    /// <summary>
    /// The Bank Noise a pool built from <paramref name="p"/> carries, or null for none — so a
    /// pool without it is built exactly as before. The water level is the one stamped on the
    /// profile for its runs, so the stone and the water read the same waterline.
    /// </summary>
    private static PoolBankWarp PoolBankWarpOf(
        RiverProfile p, float poolRadius, float islandRadius, float floorDepth,
        IList<PoolMouth> mouths)
    {
        if (p == null || p.bankNoise <= 0f) return null;

        poolRadius   = Mathf.Max(poolRadius, 0.01f);
        islandRadius = Mathf.Clamp(islandRadius, 0f, poolRadius - 0.01f);
        if (floorDepth <= 0f) floorDepth = p.riverDepth;

        var pc = PoolCornersOf(p, poolRadius, islandRadius, floorDepth);
        PoolWaterEdges(p, poolRadius, islandRadius, floorDepth, p.bankWaterLevel,
                       out float outerShore, out float innerShore, out _, out _);

        float mid = PoolChannelRadius(poolRadius, islandRadius);
        var   w   = new PoolBankWarp
        {
            amount      = p.bankNoise,
            wobble      = Mathf.Max(0.05f, p.bankNoiseLength),
            mid         = mid,
            shoreRadius = Mathf.Max(outerShore, 0.01f),
        };

        unchecked
        {
            int seed = p.bankNoiseSeed;
            w.outer = PoolBankOf(outerShore - mid, poolRadius + pc.rim.innerX - mid,
                                 poolRadius - mid, outerShore, w.wobble, seed ^ 0x5F3759DF);
            if (islandRadius > 0f && innerShore > 0f)
                w.island = PoolBankOf(mid - innerShore, mid - (islandRadius - pc.islandX),
                                      mid - islandRadius, innerShore, w.wobble, seed ^ 0x2545F491);
        }

        if (!w.outer.on && !w.island.on) return null;

        // How far round each mouth opens the bank, from the waterline out to the top of the
        // bank — everywhere the river's own section, water and boat walls come into the pool.
        // Its full outer width, so the corners its banks meet the pool's at are well inside.
        if (mouths != null)
            foreach (var m in mouths)
            {
                if (m.profile == null) continue;

                Vector3 dir = new Vector3(m.direction.x, 0f, m.direction.z);
                if (dir.sqrMagnitude < 1e-8f) continue;
                dir.Normalize();

                Vector3 right = Vector3.Cross(Vector3.up, dir);
                float   axis  = Mathf.Atan2(dir.x, dir.z);
                float   off   = Vector3.Dot(new Vector3(m.centre.x, 0f, m.centre.z), right);
                float   half  = m.profile.OuterWidth * 0.5f;

                float lo = float.MaxValue, hi = float.MinValue;
                float top = poolRadius + pc.rim.innerX;
                for (int i = 0; i <= 4; i++)
                {
                    float rho = Mathf.Max(0.01f, Mathf.Lerp(Mathf.Min(outerShore, top), top, i / 4f));
                    lo = Mathf.Min(lo, axis + Mathf.Asin(Mathf.Clamp((off - half) / rho, -1f, 1f)));
                    hi = Mathf.Max(hi, axis + Mathf.Asin(Mathf.Clamp((off + half) / rho, -1f, 1f)));
                }
                w.mouths.Add(new Vector2((lo + hi) * 0.5f, (hi - lo) * 0.5f));
            }

        return w;
    }

    /// <summary>One pool bank's ramp, laid out as <see cref="BankRampOf"/> lays a run's.</summary>
    private static PoolBank PoolBankOf(
        float shore, float top, float channelHalf, float shoreRadius, float wobble, int seed)
    {
        var b = new PoolBank();
        if (top <= 0.0001f) return b;

        b.ramp.top   = top;
        b.ramp.shore = Mathf.Clamp(shore, 0f, top);
        if (b.ramp.shore <= 0.0001f) b.ramp.shore = Mathf.Min(channelHalf * 0.5f, top);

        b.ramp.limit = BankFoldShare * Mathf.Max(0f, Mathf.Min(b.ramp.shore, top - b.ramp.shore));
        b.period     = Mathf.Max(3, Mathf.RoundToInt(TwoPi * Mathf.Max(shoreRadius, 0.01f) / wobble));
        b.seed       = seed;
        b.on         = b.ramp.limit > 0f;
        return b;
    }

    private static int NearestCentre(IList<Vector3> centres, Vector3 at)
    {
        int   best = 0;
        float d    = float.MaxValue;
        for (int i = 0; i < centres.Count; i++)
        {
            float dx = centres[i].x - at.x, dz = centres[i].z - at.z;
            float dd = dx * dx + dz * dz;
            if (dd < d) { d = dd; best = i; }
        }
        return best;
    }
}
