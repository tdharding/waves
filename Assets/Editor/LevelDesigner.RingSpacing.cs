using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Where the rings along a run stand (Procedural Generation > Complexity > River Runs).
///
/// Ring Spacing Min is how close they come in the tightest bends, Ring Spacing Max how far apart
/// they spread on a straight. Bend Angle decides between the two: each gap is as long as it can
/// be, up to Max, while the river turns no more than Bend Angle along it — never shorter than Min.
/// Ring Spacing Diversity then nudges every gap a little longer or shorter, seeded per path.
///
/// What still needs rings close together keeps them at Min: a stretch where the width eases
/// between two nodes, and a run with Bank Noise (its gaps held to a quarter of a wobble). Portholes
/// and junction mouths lay their own rings on top, in BuildRingStops, as before.
///
/// With Max at Min and no Diversity the rings stand evenly, exactly as they always did.
/// </summary>
public partial class LevelDesigner
{
    private static List<float> RingSpacingStops(
        RiverProfile profile, Vector3[] walk, float[] dist, float length,
        float min, float max, float diversity)
    {
        var stops = new List<float>();
        min = Mathf.Max(0.0001f, min);

        // Even, as it always was.
        if (max <= min * 1.0001f && diversity <= 0f)
        {
            int rings = Mathf.Max(2, Mathf.CeilToInt(length / min) + 1);
            for (int r = 0; r < rings; r++) stops.Add(length * r / (rings - 1));
            return stops;
        }

        int last = walk.Length - 1;

        // How far the river has turned, in degrees, from its start to each sample — up and down too.
        var     turn = new float[walk.Length];
        Vector3 prev = walk[1] - walk[0];
        for (int i = 1; i < last; i++)
        {
            Vector3 d = walk[i + 1] - walk[i];
            if (d.sqrMagnitude < 1e-12f) { turn[i] = turn[i - 1]; continue; }
            turn[i] = turn[i - 1] + (prev.sqrMagnitude < 1e-12f ? 0f : Vector3.Angle(prev, d));
            prev = d;
        }
        turn[last] = turn[last - 1];

        // Bank Noise wobbles along the run: keep enough rings to draw it.
        float cap = max;
        if (profile != null && profile.bankNoise > 0f)
            cap = Mathf.Min(cap, Mathf.Max(min, profile.bankNoiseLength * 0.25f));

        var   held = WidthEaseStretches(profile, walk, dist);
        float bend = GeneratedMeshComplexity.Current.RiverRingBendAngle;
        var   rng  = new System.Random(unchecked((profile != null ? profile.bankNoiseSeed : 0) * 31 + 7919));

        stops.Add(0f);
        float s = 0f;
        while (s < length - 0.0005f)
        {
            // As far as the river turns no more than Bend Angle, between Min and the cap.
            float gap = Mathf.Clamp(ArcAtTurn(turn, dist, TurnAt(turn, dist, s) + bend) - s, min, cap);

            // A stretch where the width eases between nodes keeps its rings at Min.
            foreach (var h in held)
                if (h.y > s && h.x < s + gap)
                    gap = h.x > s ? Mathf.Max(min, h.x - s) : min;

            if (diversity > 0f)
                gap *= 1f + diversity * (float)(rng.NextDouble() * 2.0 - 1.0);

            s += Mathf.Max(0.0005f, gap);
            stops.Add(s);
        }

        // Drawn in a touch so the last ring lands on the run's end — every gap only ever shrinks.
        float fit = length / stops[stops.Count - 1];
        for (int i = 1; i < stops.Count; i++) stops[i] *= fit;
        stops[stops.Count - 1] = length;
        return stops;
    }

    // The run's turn at an arc length, read between samples.
    private static float TurnAt(float[] turn, float[] dist, float s)
    {
        int i = System.Array.BinarySearch(dist, s);
        if (i >= 0) return turn[i];
        i = ~i;
        if (i <= 0) return turn[0];
        if (i >= dist.Length) return turn[turn.Length - 1];
        float span = Mathf.Max(0.000001f, dist[i] - dist[i - 1]);
        return Mathf.Lerp(turn[i - 1], turn[i], (s - dist[i - 1]) / span);
    }

    // The first arc length the run's turn reaches a value — past the end if it never does.
    private static float ArcAtTurn(float[] turn, float[] dist, float value)
    {
        int lo = 0, hi = turn.Length - 1;
        if (turn[hi] < value) return float.MaxValue;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (turn[mid] < value) lo = mid + 1; else hi = mid;
        }
        if (lo == 0) return dist[0];
        float rise = turn[lo] - turn[lo - 1];
        float k    = rise > 1e-6f ? (value - turn[lo - 1]) / rise : 1f;
        return Mathf.Lerp(dist[lo - 1], dist[lo], k);
    }

    // The stretches (x from, y to, arc length) where the width eases from one node's to the next's.
    // A straight-line change (Angular Widths 1) needs no rings in between, so is left free.
    private static List<Vector2> WidthEaseStretches(RiverProfile profile, Vector3[] walk, float[] dist)
    {
        var held = new List<Vector2>();
        var keys = profile?.widthKeys;
        if (keys == null || keys.Length < 2 || profile.angularWidths >= 0.999f) return held;

        float ArcOf(Vector3 p)
        {
            int   best = 0;
            float bd   = float.MaxValue;
            for (int i = 0; i < walk.Length; i++)
            {
                float d = (walk[i] - p).sqrMagnitude;
                if (d < bd) { bd = d; best = i; }
            }
            return dist[best];
        }

        for (int i = 0; i + 1 < keys.Length; i++)
        {
            if (Mathf.Abs(keys[i].innerWidth - keys[i + 1].innerWidth) < 0.0001f) continue;
            float a = ArcOf(keys[i].at), b = ArcOf(keys[i + 1].at);
            held.Add(new Vector2(Mathf.Min(a, b), Mathf.Max(a, b)));
        }
        return held;
    }
}

#endif
