using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Outpost portholes: round holes bored straight into the solid block under its floor, from the
/// face toward the river or from the back face, as deep as each one's bore depth — right through
/// and out of the other face when that reaches it. A bore stopping short ends in a flat round end.
///
///        river face                     back face
///          ____________________________
///         |                            |
///         |  ( )=========              |   a bore stopping short
///         |  ( )===========================( )   one right through
///         |____________________________|
///
/// The settings are a river porthole's (radius, height, offset along — see
/// <see cref="RiverMeshBuilder.RiverPortholeSteps"/> for how finely it is rounded), with which
/// face and how deep added. A face with a hole in it is built as one piece round the hole, so
/// every edge it shares with the faces beside it is the same edge it was without one.
/// </summary>
public partial class InstallationOutpostMesh
{
    /// <summary>How many points go round each porthole's circle — the river porthole's rings across, both halves.</summary>
    public static int PortholeSides => RiverMeshBuilder.RiverPortholeSteps * 2;

    /// <summary>
    /// One porthole as the block is built with it, in the block's frame: x along the river
    /// (already turned for the bank), y up from the rim top.
    /// </summary>
    public struct Porthole
    {
        public bool  back;       // bored in from the back face, else from the face toward the river
        public float centre;     // along x
        public float height;     // its centre, up from the rim top
        public float radius;
        public float boreDepth;  // in from its face
    }

    // A porthole placed on the block: its circle on the face, and the stretch of z it is bored along.
    private struct PlacedPorthole
    {
        public float cx, cy, r;
        public float z0, z1;           // z0 < z1
        public bool  onFront, onBack;  // which faces it opens out of
        public bool  back;             // bored in from the back
        public int   index;            // its place in the list it came from
    }

    /// <summary>
    /// The portholes kept to the solid block between the drop and the floor, and clear of its
    /// ends, with a little left round each. One overlapping a porthole already placed — on the
    /// same face, or one coming the other way that it would meet inside — is left out.
    /// </summary>
    private static List<PlacedPorthole> PlacePortholes(IList<Porthole> portholes, float hw, float d,
                                                       float yB, float yF)
    {
        var placed = new List<PlacedPorthole>();
        if (portholes == null) return placed;

        float room   = yF - yB;
        // A little round each — off the face's narrower side, so a block reaching far down the run
        // (drop of 80) doesn't push every hole metres in from the ends and the floor.
        float margin = Mathf.Max(0.002f, Mathf.Min(room, hw * 2f) * 0.02f);

        for (int i = 0; i < portholes.Count; i++)
        {
            var   p = portholes[i];
            float r = Mathf.Min(Mathf.Max(0f, p.radius), room * 0.5f - margin, hw - margin);
            if (r <= 1e-4f) continue;

            float cy    = Mathf.Clamp(p.height, yB + r + margin, yF - r - margin);
            float cx    = Mathf.Clamp(p.centre, -hw + r + margin, hw - r - margin);
            float bore  = Mathf.Max(0.001f, p.boreDepth);
            bool  right = bore >= d - 1e-4f;   // right through

            var hole = new PlacedPorthole
            {
                cx = cx, cy = cy, r = r, back = p.back, index = i,
                z0 = p.back ? (right ? 0f : d - bore) : 0f,
                z1 = p.back ? d : (right ? d : bore),
            };
            hole.onFront = hole.z0 <= 0f;
            hole.onBack  = hole.z1 >= d;

            bool clear = true;
            foreach (var other in placed)
            {
                float gap = new Vector2(hole.cx - other.cx, hole.cy - other.cy).magnitude;
                if (gap < hole.r + other.r + margin && hole.z0 < other.z1 && other.z0 < hole.z1)
                    clear = false;
            }
            if (clear) placed.Add(hole);
        }
        return placed;
    }

    /// <summary>
    /// Where each porthole is actually bored once the block has kept it in (the same sizes as
    /// <see cref="Build"/> takes): its index in <paramref name="portholes"/>, its circle on its
    /// face (x, y in the block's frame, radius) and whether that face is the back. One left out
    /// for overlapping, or too small to fit, is not in the list.
    /// </summary>
    public static List<(int index, Vector2 centre, float radius, bool back)> PortholeCircles(
        IList<Porthole> portholes, float width, float depth, float height, float drop)
    {
        float hw = Mathf.Max(0.005f, width) * 0.5f;
        float d  = Mathf.Max(0.01f, depth);
        float yB = -Mathf.Max(0f, drop);
        float yF = Mathf.Max(0f, height);

        var circles = new List<(int, Vector2, float, bool)>();
        foreach (var h in PlacePortholes(portholes, hw, d, yB, yF))
            circles.Add((h.index, new Vector2(h.cx, h.cy), h.r, h.back));
        return circles;
    }

    // A point round a porthole's circle, k of PortholeSides, on the plane z.
    private static Vector3 Round(PlacedPorthole hole, int k, float z)
    {
        float a = k * Mathf.PI * 2f / PortholeSides;
        return new Vector3(hole.cx + hole.r * Mathf.Cos(a), hole.cy + hole.r * Mathf.Sin(a), z);
    }

    /// <summary>
    /// One flat upright face on the plane z, its outline <paramref name="outline"/> (x, y — any
    /// order round), facing <paramref name="n"/>, with every porthole opening out of it cut out.
    /// </summary>
    private static void HoledFace(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris,
                                  Vector3 n, float z, List<Vector2> outline, List<PlacedPorthole> holes,
                                  bool front, System.Func<Vector3, Vector2> uv)
    {
        var rings = new List<List<Vector2>>();
        foreach (var hole in holes)
        {
            if (front ? !hole.onFront : !hole.onBack) continue;
            var ring = new List<Vector2>(PortholeSides);
            for (int k = 0; k < PortholeSides; k++)
            {
                Vector3 p = Round(hole, k, z);
                ring.Add(new Vector2(p.x, p.y));
            }
            rings.Add(ring);
        }

        foreach (var (a, b, c) in PolygonWithHoles.Triangulate(outline, rings))
            Tri(verts, norms, uvs, tris, n,
                new Vector3(a.x, a.y, z), new Vector3(b.x, b.y, z), new Vector3(c.x, c.y, z), uv);
    }

    /// <summary>
    /// Each porthole's round sides from face to face — or from its face to a flat round end where
    /// it stops short — facing in toward its middle.
    /// </summary>
    private static void AppendPortholeBores(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs,
                                            List<int> tris, List<PlacedPorthole> holes)
    {
        foreach (var hole in holes)
        {
            // The sides, smooth, one column of vertices doubled at the seam so u runs round unbroken.
            int start = verts.Count;
            for (int k = 0; k <= PortholeSides; k++)
            {
                Vector3 p0 = Round(hole, k % PortholeSides, hole.z0);
                Vector3 p1 = Round(hole, k % PortholeSides, hole.z1);
                Vector3 inward = new Vector3(hole.cx - p0.x, hole.cy - p0.y, 0f).normalized;
                float   u = k * Mathf.PI * 2f / PortholeSides * hole.r;

                verts.Add(p0); norms.Add(inward); uvs.Add(new Vector2(u, hole.z0));
                verts.Add(p1); norms.Add(inward); uvs.Add(new Vector2(u, hole.z1));
            }
            for (int k = 0; k < PortholeSides; k++)
            {
                int a0 = start + k * 2, a1 = a0 + 1, b0 = a0 + 2, b1 = a0 + 3;
                AddTri(tris, verts, norms, a0, a1, b1);
                AddTri(tris, verts, norms, a0, b1, b0);
            }

            // The round end of a bore stopping short, facing back out of it.
            if (hole.onFront && hole.onBack) continue;
            float   zEnd = hole.onFront ? hole.z1 : hole.z0;
            Vector3 n    = hole.onFront ? Vector3.back : Vector3.forward;

            int centre = verts.Count;
            verts.Add(new Vector3(hole.cx, hole.cy, zEnd)); norms.Add(n); uvs.Add(new Vector2(hole.cx, hole.cy));
            for (int k = 0; k <= PortholeSides; k++)
            {
                Vector3 p = Round(hole, k % PortholeSides, zEnd);
                verts.Add(p); norms.Add(n); uvs.Add(new Vector2(p.x, p.y));
            }
            for (int k = 0; k < PortholeSides; k++)
                AddTri(tris, verts, norms, centre, centre + 1 + k, centre + 2 + k);
        }
    }
}

/// <summary>
/// Cuts a flat outline with holes in it into triangles using only the outline's and the holes'
/// own points — so every edge of the outline stays one edge, meeting the faces beside it exactly.
/// Each hole is joined to the outline by a cut to a point it can see, then the whole is cut by
/// clipping ears. For a few round holes in a face; not built for thousands of points.
/// </summary>
public static class PolygonWithHoles
{
    public static List<(Vector2, Vector2, Vector2)> Triangulate(List<Vector2> outline, List<List<Vector2>> holes)
    {
        var result = new List<(Vector2, Vector2, Vector2)>();
        if (outline == null || outline.Count < 3) return result;

        ClipEars(Joined(outline, holes), result);
        return result;
    }

    /// <summary>The outline with every hole joined into it by a cut — one counter-clockwise loop
    /// (each cut's two ends appear twice), for a caller that clips its own ears.</summary>
    public static List<Vector2> Joined(List<Vector2> outline, List<List<Vector2>> holes)
    {
        var poly = new List<Vector2>(outline);
        if (Area(poly) < 0f) poly.Reverse();

        // Rightmost holes first, so each one's cut reaches the outline or a hole already joined.
        var ordered = new List<List<Vector2>>();
        if (holes != null)
            foreach (var h in holes)
                if (h != null && h.Count >= 3)
                {
                    var ring = new List<Vector2>(h);
                    if (Area(ring) > 0f) ring.Reverse();
                    ordered.Add(ring);
                }
        ordered.Sort((a, b) => MaxX(b).CompareTo(MaxX(a)));

        foreach (var ring in ordered) Join(poly, ring);
        return poly;
    }

    private static float Area(List<Vector2> p)
    {
        float a = 0f;
        for (int i = 0; i < p.Count; i++)
        {
            Vector2 u = p[i], v = p[(i + 1) % p.Count];
            a += u.x * v.y - v.x * u.y;
        }
        return a * 0.5f;
    }

    private static float MaxX(List<Vector2> p)
    {
        float m = float.MinValue;
        foreach (var v in p) m = Mathf.Max(m, v.x);
        return m;
    }

    private static float Cross(Vector2 o, Vector2 a, Vector2 b)
        => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

    // Joins a hole (going the other way round) into the outline by a cut from its rightmost
    // point straight out along +x to a point of the outline it can see, and back.
    private static void Join(List<Vector2> poly, List<Vector2> hole)
    {
        int mi = 0;
        for (int i = 1; i < hole.Count; i++)
            if (hole[i].x > hole[mi].x || (hole[i].x == hole[mi].x && hole[i].y > hole[mi].y)) mi = i;
        Vector2 m = hole[mi];

        // The nearest edge the ray along +x meets.
        float best = float.MaxValue;
        int   pi   = -1;
        Vector2 hit = m;
        for (int i = 0; i < poly.Count; i++)
        {
            Vector2 a = poly[i], b = poly[(i + 1) % poly.Count];
            if ((a.y > m.y) == (b.y > m.y) || Mathf.Abs(b.y - a.y) < 1e-9f) continue;
            float x = a.x + (m.y - a.y) * (b.x - a.x) / (b.y - a.y);
            if (x < m.x || x >= best) continue;
            best = x;
            hit  = new Vector2(x, m.y);
            pi   = a.x > b.x ? i : (i + 1) % poly.Count;
        }
        if (pi < 0) return;   // not inside the outline — left solid

        // A point of the outline inside the triangle the ray makes with that edge's end would
        // block the view; the one nearest the ray's line is taken instead.
        Vector2 p = poly[pi];
        if ((p - hit).sqrMagnitude > 1e-12f)
        {
            float bestAngle = float.MaxValue;
            int   chosen    = pi;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 v = poly[i];
                if (i == pi || v.x < m.x) continue;
                if (!InTriangle(v, m, hit, p) && !InTriangle(v, m, p, hit)) continue;
                Vector2 prev = poly[(i - 1 + poly.Count) % poly.Count], next = poly[(i + 1) % poly.Count];
                if (Cross(prev, v, next) > 0f) continue;   // only a point turning inward can block
                float angle = Mathf.Abs(Mathf.Atan2(v.y - m.y, v.x - m.x));
                if (angle < bestAngle) { bestAngle = angle; chosen = i; }
            }
            pi = chosen;
        }

        // A point an earlier cut already runs to is in the outline twice; the cut must leave from
        // the copy whose corner opens toward the hole, or it crosses the earlier one.
        for (int i = 0; i < poly.Count; i++)
        {
            if (i == pi || !Same(poly[i], poly[pi])) continue;
            if (OpensToward(poly, i, m)) { pi = i; break; }
        }

        var joined = new List<Vector2>(poly.Count + hole.Count + 2);
        for (int i = 0; i <= pi; i++) joined.Add(poly[i]);
        for (int k = 0; k <= hole.Count; k++) joined.Add(hole[(mi + k) % hole.Count]);
        joined.Add(poly[pi]);
        for (int i = pi + 1; i < poly.Count; i++) joined.Add(poly[i]);

        poly.Clear();
        poly.AddRange(joined);
    }

    // Whether the inside of the outline's corner at point i opens toward q.
    private static bool OpensToward(List<Vector2> poly, int i, Vector2 q)
    {
        Vector2 a = poly[(i - 1 + poly.Count) % poly.Count], v = poly[i], b = poly[(i + 1) % poly.Count];
        bool leftOfIn  = Cross(a, v, q) > 0f;
        bool leftOfOut = Cross(v, b, q) > 0f;
        return Cross(a, v, b) >= 0f ? leftOfIn && leftOfOut : leftOfIn || leftOfOut;
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(a, b, p), d2 = Cross(b, c, p), d3 = Cross(c, a, p);
        bool neg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    private static bool Same(Vector2 a, Vector2 b) => (a - b).sqrMagnitude < 1e-14f;

    // Cuts off one ear at a time: a corner turning outward with no other point inside or on it.
    private static void ClipEars(List<Vector2> poly, List<(Vector2, Vector2, Vector2)> result)
    {
        var idx = new List<int>(poly.Count);
        for (int i = 0; i < poly.Count; i++) idx.Add(i);

        int guard = poly.Count * poly.Count + 16;
        int at    = 0;
        int miss  = 0;
        while (idx.Count > 3 && guard-- > 0)
        {
            int n = idx.Count;
            int i0 = idx[(at - 1 + n) % n], i1 = idx[at % n], i2 = idx[(at + 1) % n];
            Vector2 a = poly[i0], b = poly[i1], c = poly[i2];

            bool ear = Cross(a, b, c) > 1e-12f;
            for (int k = 0; ear && k < n; k++)
            {
                Vector2 v = poly[idx[k]];
                if (Same(v, a) || Same(v, b) || Same(v, c)) continue;
                if (InTriangle(v, a, b, c)) ear = false;
            }

            // Nothing left that passes — take the corner as it is rather than loop for ever.
            if (!ear && miss > n) ear = Cross(a, b, c) >= 0f || miss > 2 * n;

            if (ear)
            {
                if (Cross(a, b, c) > 1e-12f) result.Add((a, b, c));
                idx.RemoveAt(at % n);
                miss = 0;
                if (at >= idx.Count) at = 0;
            }
            else
            {
                at = (at + 1) % n;
                miss++;
            }
        }
        if (idx.Count == 3)
        {
            Vector2 a = poly[idx[0]], b = poly[idx[1]], c = poly[idx[2]];
            if (Mathf.Abs(Cross(a, b, c)) > 1e-12f) result.Add((a, b, c));
        }
    }
}
