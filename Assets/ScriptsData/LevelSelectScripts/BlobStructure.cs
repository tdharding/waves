using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// One hole through a BlobStructure, straight through from front to back: an oval placed and shaped
/// by hand on the structure's face.
/// </summary>
[Serializable]
public class BlobHole
{
    [Tooltip("Where the hole's centre is on the face: X across from the structure's centre, Y up from " +
             "its base. Low enough to be under the ground, the ground cuts it into an arch.")]
    public Vector2 offset;

    [Tooltip("How wide the hole is when it is round. A stretched hole keeps the same area.")]
    [Min(0.005f)] public float size = 0.22f;

    [Tooltip("1 is round, 2 twice as wide as it is tall, 0.5 twice as tall as it is wide.")]
    [Min(0.05f)] public float stretch = 1f;

    [Tooltip("How far the hole is turned round in the structure's face, in degrees.")]
    [Range(-90f, 90f)] public float rotation;

    public BlobHole Clone() => (BlobHole)MemberwiseClone();
}

/// <summary>
/// One spherical blob on a BlobStructure — the opposite of a hole: a ball centred halfway through
/// the slab, merged smoothly into it and bulging out of its front and back.
/// </summary>
[Serializable]
public class SphericalBlob
{
    [Tooltip("Where the ball's centre is on the face: X across from the structure's centre, Y up from " +
             "its base. Past the hill's edge it bulges out of the outline too.")]
    public Vector2 position;

    [Tooltip("The ball's radius. Under half the Thickness, it is hidden inside the slab.")]
    [Min(0.005f)] public float radius = 0.25f;

    [Tooltip("Stretches the ball across: 2 is twice as wide as its Radius. Front to back it stays the Radius.")]
    [Min(0.05f)] public float stretchHorizontal = 1f;

    [Tooltip("Stretches the ball upward: 2 is twice as tall as its Radius. Front to back it stays the Radius.")]
    [Min(0.05f)] public float stretchVertical = 1f;

    public SphericalBlob Clone() => (SphericalBlob)MemberwiseClone();
}

/// <summary>
/// A BlobStructure — a natural piece of the landscape: a rounded slab, shaped like a hill seen side
/// on, with holes straight through it from front to back, each placed by hand.
///
///            ____
///          /  __ \           <- the hill: Structure Hill Height × Structure Hill Width,
///         /  (__) \             its top pointed or domed by Structure Hill Smoothness
///        /  _    __ \
///       /  ( )  (__) \       <- the Holes: each its own Offset, Size, Stretch and Rotation
///   ~~~~|~~~~~~~~~~~~~|~~~~  <- the ground: sunk by Vertical Offset, it hides the base and
///       |_____________|         cuts the lowest holes into arches
///
/// Seen from above it is a slab Thickness thick. Every edge — round the hill and round each hole —
/// rounds off over half the Thickness, so a wide part is a flat-faced slab and a trunk narrower than
/// the Thickness comes out round, the way the drawn trunks are. Holes that overlap open into one;
/// a hole reaching past the hill's edge opens out of it. Spherical Blobs are the opposite: balls
/// centred halfway through the slab, swelling smoothly out of both faces (and out past the hill's
/// edge, where they reach it); holes cut through them too. Last of all, Undulation makes the whole
/// surface lumpy.
///
/// Built standing at the origin, its base on y = 0 and its faces looking along ±Z, in the
/// landscape's material — the designer writes the landscape's noise into UV1 where it stands.
/// Below its base it carries straight on down a little way (the skirt), so it never stands proud
/// of a slope.
/// </summary>
[Serializable]
public class BlobStructure
{
    [Header("Hill")]
    [Tooltip("StructureHillHeight — how tall the hill is, from its base to its top.")]
    [Min(0.01f)] public float structureHillHeight = 0.8f;

    [Tooltip("StructureHillWidth — how wide the hill is across its base.")]
    [Min(0.01f)] public float structureHillWidth = 1.2f;

    [Tooltip("StructureHillSmoothness — the shape of the hill's top. 0 is a pointed peak with straight " +
             "sides, 0.5 a round dome, 1 a full dome with square shoulders.")]
    [Range(0f, 1f)] public float structureHillSmoothness = 0.5f;

    [Tooltip("Stretch Horizontal — the whole structure stretched across: hill, holes and spherical " +
             "blobs together. 1 is as built; the Thickness is not changed.")]
    [Min(0.05f)] public float stretchHorizontal = 1f;

    [Tooltip("Stretch Vertical — the whole structure stretched upward: hill, holes and spherical blobs " +
             "together. 1 is as built; the Thickness is not changed.")]
    [Min(0.05f)] public float stretchVertical = 1f;

    [Tooltip("Thickness — how thick the slab is, front to back. Every edge rounds off over half of it, " +
             "so a trunk narrower than this comes out round and thinner.")]
    [Min(0.005f)] public float thickness = 0.24f;

    [Tooltip("VerticalOffset — how far the structure is raised off the landscape surface; below 0 it " +
             "is sunk into it. Sunk, the ground hides the base and cuts the lowest holes into arches.")]
    public float verticalOffset = -0.1f;

    [Tooltip("The holes through it, each placed and shaped by hand.")]
    public List<BlobHole> holes = DefaultHoles();

    [Tooltip("The spherical blobs — balls merged into it, bulging out of its faces — each placed and " +
             "shaped by hand. Holes cut through them too.")]
    public List<SphericalBlob> sphericalBlobs = new List<SphericalBlob>();

    [Header("Undulation")]
    [Tooltip("UndulationAmount — a last pass making the whole surface lumpy: how far it is pushed in or " +
             "out, at most. 0 = smooth.")]
    [Min(0f)] public float undulationAmount = 0f;

    [Tooltip("UndulationScale — how big each lump is, across. Small gives many little lumps, large a " +
             "few broad swells.")]
    [Min(0.01f)] public float undulationScale = 0.3f;

    // Three holes for a structure with nothing to start from: a low wide one the ground turns into an
    // arch, one lying a little tilted in the middle, and a tall one up to the right.
    static List<BlobHole> DefaultHoles() => new List<BlobHole>
    {
        new BlobHole { offset = new Vector2(-0.28f, 0.12f), size = 0.30f, stretch = 1.6f },
        new BlobHole { offset = new Vector2( 0.05f, 0.42f), size = 0.22f, stretch = 1.8f, rotation = 10f },
        new BlobHole { offset = new Vector2( 0.36f, 0.30f), size = 0.18f, stretch = 0.6f },
    };

    /// <summary>The structure as it comes with nothing to start from.</summary>
    public static BlobStructure CodeDefault() => new BlobStructure();

    public BlobStructure Clone()
    {
        var copy = (BlobStructure)MemberwiseClone();
        copy.holes = new List<BlobHole>();
        if (holes != null)
            foreach (var hole in holes) copy.holes.Add(hole?.Clone() ?? new BlobHole());
        copy.sphericalBlobs = new List<SphericalBlob>();
        if (sphericalBlobs != null)
            foreach (var ball in sphericalBlobs) copy.sphericalBlobs.Add(ball?.Clone() ?? new SphericalBlob());
        return copy;
    }

    /// <summary>
    /// A copy with every size multiplied by <paramref name="scale"/> — the placement's own scale,
    /// never saved into a preset. Stretches and rotations stay as they are. 0 or below counts as 1.
    /// </summary>
    public BlobStructure Scaled(float scale)
    {
        var copy = Clone();
        if (scale <= 0f || Mathf.Approximately(scale, 1f)) return copy;

        copy.structureHillHeight *= scale;
        copy.structureHillWidth  *= scale;
        copy.thickness           *= scale;
        copy.verticalOffset      *= scale;
        copy.undulationAmount    *= scale;
        copy.undulationScale     *= scale;
        foreach (var hole in copy.holes)
        {
            hole.offset *= scale;
            hole.size   *= scale;
        }
        foreach (var ball in copy.sphericalBlobs)
        {
            ball.position *= scale;
            ball.radius   *= scale;
        }
        return copy;
    }

    // ── The outline, seen from the front ──

    float HalfWidth  => Mathf.Max(0.005f, structureHillWidth * 0.5f);
    float Height     => Mathf.Max(0.01f, structureHillHeight);
    float EdgeRadius => Mathf.Max(0.0025f, thickness * 0.5f);

    /// <summary>How far the slab carries on straight down below its base.</summary>
    float SkirtDepth => Height * 0.25f;

    // The hill's top is a superellipse |x/halfW|^p + (y/H)^p = 1: p = 1 is a straight-sided peak,
    // 2 a half ellipse, 3 a dome with square shoulders.
    float HillPower => Mathf.Lerp(1f, 3f, Mathf.Clamp01(structureHillSmoothness));

    /// <summary>How far it reaches out from its centre, seen from above.</summary>
    public float FootprintRadius => Mathf.Max(HalfWidth * Stretch.x, EdgeRadius);

    /// <summary>Stretch Horizontal and Stretch Vertical, never below 0.05.</summary>
    public Vector2 Stretch => new Vector2(Mathf.Max(0.05f, stretchHorizontal), Mathf.Max(0.05f, stretchVertical));

    /// <summary>The top of the hill above <paramref name="x"/>; 0 past its feet.</summary>
    float TopY(float x)
    {
        float t = Mathf.Abs(x) / HalfWidth;
        if (t >= 1f) return 0f;
        float p = HillPower;
        return Height * Mathf.Pow(1f - Mathf.Pow(t, p), 1f / p);
    }

    // Inside the hill and its skirt.
    bool InsideOutline(Vector2 q) =>
        Mathf.Abs(q.x) <= HalfWidth && q.y <= TopY(q.x) && q.y >= -SkirtDepth;

    // ─────────────────────────────────────────────
    // HOLES
    // ─────────────────────────────────────────────

    // One hole: an ellipse, `a` across and `b` up before it is tilted.
    readonly struct Hole
    {
        public readonly Vector2 centre;
        public readonly float   a, b;
        readonly float cos, sin;

        public Hole(Vector2 centre, float a, float b, float tiltDegrees)
        {
            this.centre = centre;
            this.a = Mathf.Max(1e-4f, a);
            this.b = Mathf.Max(1e-4f, b);
            cos = Mathf.Cos(tiltDegrees * Mathf.Deg2Rad);
            sin = Mathf.Sin(tiltDegrees * Mathf.Deg2Rad);
        }

        public bool Inside(Vector2 q)
        {
            Vector2 d = q - centre;
            float u = ( d.x * cos + d.y * sin) / a;
            float v = (-d.x * sin + d.y * cos) / b;
            return u * u + v * v < 1f;
        }

        public Vector2 Point(float turn)
        {
            float t = turn * Mathf.PI * 2f;
            float u = Mathf.Cos(t) * a, v = Mathf.Sin(t) * b;
            return centre + new Vector2(u * cos - v * sin, u * sin + v * cos);
        }

        // Ramanujan's perimeter.
        public float Perimeter => Mathf.PI * (3f * (a + b) - Mathf.Sqrt((3f * a + b) * (a + 3f * b)));

        /// <summary>Its edge as a closed loop of points about <paramref name="step"/> apart.</summary>
        public List<Vector2> Loop(float step)
        {
            int n = Mathf.Clamp(Mathf.CeilToInt(Perimeter / Mathf.Max(1e-5f, step)), 24, 512);
            var loop = new List<Vector2>(n + 1);
            for (int i = 0; i <= n; i++) loop.Add(Point(i / (float)n));
            return loop;
        }
    }

    /// <summary>
    /// The holes as authored: each an oval Size across when round, stretched by Stretch with its
    /// area kept, turned by Rotation, centred on its Offset.
    /// </summary>
    List<Hole> BuildHoles()
    {
        var built = new List<Hole>();
        if (holes == null) return built;

        foreach (var hole in holes)
        {
            if (hole == null) continue;
            float r = Mathf.Max(0.005f, hole.size) * 0.5f;
            float s = Mathf.Sqrt(Mathf.Max(0.05f, hole.stretch));
            built.Add(new Hole(hole.offset, r * s, r / s, hole.rotation));
        }
        return built;
    }

    // ─────────────────────────────────────────────
    // SPHERICAL BLOBS
    // ─────────────────────────────────────────────

    // One spherical blob: a ball centred on the slab's middle.
    readonly struct Ball
    {
        public readonly Vector2 centre;
        public readonly float   radius;
        public readonly Vector2 stretch;   // across and up; front to back it stays the Radius

        public Ball(Vector2 centre, float radius, Vector2 stretch)
        {
            this.centre  = centre;
            this.radius  = Mathf.Max(1e-4f, radius);
            this.stretch = new Vector2(Mathf.Max(0.05f, stretch.x), Mathf.Max(0.05f, stretch.y));
        }

        /// <summary>How far it reaches across and up from its centre.</summary>
        public Vector2 Reach => stretch * radius;

        public bool Inside(Vector2 q)
        {
            float u = (q.x - centre.x) / Reach.x, v = (q.y - centre.y) / Reach.y;
            return u * u + v * v < 1f;
        }

        /// <summary>Its edge on the face as a closed loop of points about <paramref name="step"/> apart.</summary>
        public List<Vector2> Loop(float step)
        {
            float a = Reach.x, b = Reach.y;
            float perimeter = Mathf.PI * (3f * (a + b) - Mathf.Sqrt((3f * a + b) * (a + 3f * b)));
            int n = Mathf.Clamp(Mathf.CeilToInt(perimeter / Mathf.Max(1e-5f, step)), 24, 512);
            var loop = new List<Vector2>(n + 1);
            for (int i = 0; i <= n; i++)
            {
                float t = i * Mathf.PI * 2f / n;
                loop.Add(centre + new Vector2(Mathf.Cos(t) * a, Mathf.Sin(t) * b));
            }
            return loop;
        }
    }

    List<Ball> BuildBalls()
    {
        var built = new List<Ball>();
        if (sphericalBlobs == null) return built;

        foreach (var ball in sphericalBlobs)
            if (ball != null)
                built.Add(new Ball(ball.position, Mathf.Max(0.005f, ball.radius),
                                   new Vector2(ball.stretchHorizontal, ball.stretchVertical)));
        return built;
    }

    // How broad the fillet is where a ball meets the face under it, × the edge radius (in height).
    const double FilletWidth = 0.75;

    /// <summary>
    /// Raises the front at <paramref name="q"/> to take in the balls over it, one by one, each
    /// merged into the surface so far — the slab's face (<paramref name="lift"/>) or a ball already
    /// taken — with a fillet round its foot, so it swells out with no crease.
    ///
    /// Below its foot a ball plunges straight down to its rim, far steeper than the grid can show:
    /// any blending that reached it would turn within one cell and come out as a jagged ring. So
    /// past its foot the ball is carried on at the slope it meets the surface with instead, and
    /// the fillet only ever sees that.
    ///
    /// Round a hole the balls round over onto it within <paramref name="edgeRadius"/>, the way the
    /// slab does, so the hole goes cleanly through. <paramref name="facing"/> is the front's normal
    /// there, bent to match.
    /// </summary>
    static void Swell(Vector2 q, List<Ball> balls, List<Hole> ovals, List<List<Vector2>> holeLoops,
                      float edgeRadius, ref float lift, ref Vector3 facing)
    {
        // The surface so far: its height, and its slope from the normal (nx, ny, nz) = (−slope, 1).
        double top = lift;
        double nz  = System.Math.Max(1e-6, facing.z);
        double tx  = -facing.x / nz, ty = -facing.y / nz;
        double slab = top, slabX = tx, slabY = ty;

        // Near a hole what the balls add is drawn down onto it: by `lip` (1 clear of it, 0 on its
        // edge), a quarter circle within the edge radius, rising at `lipX, lipY`.
        double lip = 1.0, lipX = 0.0, lipY = 0.0;
        if (ovals.Count > 0)
        {
            double best = double.MaxValue;
            Vector2 near = q;
            for (int o = 0; o < ovals.Count; o++)
            {
                if ((q - ovals[o].centre).magnitude - Mathf.Max(ovals[o].a, ovals[o].b) > edgeRadius) continue;
                var loop = holeLoops[o];
                for (int i = 1; i < loop.Count; i++)
                {
                    Vector2 a = loop[i - 1], ab = loop[i] - a;
                    float   l2 = ab.sqrMagnitude;
                    float   t  = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2) : 0f;
                    Vector2 p  = a + ab * t;
                    double  d  = (q - p).magnitude;
                    if (d < best) { best = d; near = p; }
                }
            }

            if (best < edgeRadius)
            {
                double dist = System.Math.Max(1e-7, best);
                double c    = 1.0 - dist / edgeRadius;
                lip = System.Math.Max(1e-6, System.Math.Sqrt(1.0 - c * c));
                double rise = c / (lip * edgeRadius);
                lipX = rise * (q.x - near.x) / dist;   // away from the hole
                lipY = rise * (q.y - near.y) / dist;
            }
        }

        bool touched = false;
        foreach (var ball in balls)
        {
            // Worked out with the ball's stretch taken out, where it is a true sphere of its
            // Radius: across and up divided by the stretch, slopes the other way.
            double R  = ball.radius;
            double sh = ball.stretch.x, sv = ball.stretch.y;
            double dx = (q.x - ball.centre.x) / sh, dy = (q.y - ball.centre.y) / sv;
            double d  = System.Math.Sqrt(dx * dx + dy * dy);
            double ux = d > 1e-9 ? dx / d : 0.0, uy = d > 1e-9 ? dy / d : 0.0;
            double sx = tx * sh, sy = ty * sv;   // the surface's slope, stretch taken out

            // The ball here, carried on past its foot: g and its slope (gx, gy).
            double g, gx, gy;
            double foot = top < R ? System.Math.Sqrt(R * R - top * top) : 0.0;   // where it meets the surface
            if (d <= foot || (foot <= 1e-9 && d < R))
            {
                g  = System.Math.Sqrt(System.Math.Max(0.0, R * R - d * d));
                double hg = System.Math.Max(1e-6, g);
                gx = -dx / hg;
                gy = -dy / hg;
            }
            else if (foot > 1e-9 && top > 1e-9)
            {
                // Carried on down from the foot at the ball's slope and curve there, so it keeps
                // falling away even where the ball only just shows. It moves with the surface's
                // height, so its slope takes that in too.
                double m     = foot / top;
                double bend  = R * R / (2.0 * top * top * top);
                double run   = d - foot;
                g = top - m * run - bend * run * run;
                double fall  = m + 2.0 * bend * run;
                double byTop = 1.5 * R * R * run * run / (top * top * top * top);
                gx = -fall * ux + byTop * sx;
                gy = -fall * uy + byTop * sy;
            }
            else continue;   // buried in the surface, and past its rim

            // Slopes back into the stretched face.
            gx /= sh;
            gy /= sv;

            // The higher of the two, filleted where they cross. The fillet narrows to nothing as
            // the surface does at its edges, so the front still meets the back there.
            double k   = System.Math.Min(FilletWidth * edgeRadius, top);
            double gap = g - top;
            double h   = k > 1e-9 ? System.Math.Max(k - System.Math.Abs(gap), 0.0) / k : 0.0;
            if (h <= 0.0 && gap <= 0.0) continue;

            double w = k > 1e-9 ? System.Math.Min(1.0, System.Math.Max(0.0, 0.5 + 0.5 * gap / k)) : 1.0;
            top = System.Math.Max(top, g) + h * h * k * 0.25;
            tx  = (1.0 - w) * tx + w * gx;
            ty  = (1.0 - w) * ty + w * gy;
            touched = true;
        }
        if (!touched) return;

        // Drawn down round a hole: only what the balls add — the slab rounds onto it already.
        if (lip < 1.0)
        {
            double add = top - slab;
            tx  = slabX + lip * (tx - slabX) + add * lipX;
            ty  = slabY + lip * (ty - slabY) + add * lipY;
            top = slab + lip * add;
        }

        lift   = (float)top;
        facing = new Vector3((float)-tx, (float)-ty, 1f).normalized;
    }

    // ─────────────────────────────────────────────
    // EDGES
    // ─────────────────────────────────────────────

    readonly struct Seg
    {
        public readonly Vector2 a, b;
        public Seg(Vector2 a, Vector2 b) { this.a = a; this.b = b; }
        public Vector2 Mid => (a + b) * 0.5f;

        public float Distance(Vector2 q)
        {
            Vector2 ab = b - a;
            float   l2 = ab.sqrMagnitude;
            float   t  = l2 > 1e-12f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2) : 0f;
            return Vector2.Distance(q, a + ab * t);
        }
    }

    static void AddPolyline(List<Seg> segs, List<Vector2> points)
    {
        for (int i = 1; i < points.Count; i++) segs.Add(new Seg(points[i - 1], points[i]));
    }

    // Only the pieces whose middle `keep` passes.
    static void AddPolyline(List<Seg> segs, List<Vector2> points, Func<Vector2, bool> keep)
    {
        for (int i = 1; i < points.Count; i++)
        {
            var seg = new Seg(points[i - 1], points[i]);
            if (keep(seg.Mid)) segs.Add(seg);
        }
    }

    static List<Vector2> Line(Vector2 a, Vector2 b, float step)
    {
        int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / Mathf.Max(1e-5f, step)));
        var line = new List<Vector2>(n + 1);
        for (int i = 0; i <= n; i++) line.Add(Vector2.Lerp(a, b, i / (float)n));
        return line;
    }

    /// <summary>Over the hill's top, from its right foot to its left, points about <paramref name="step"/> apart.</summary>
    List<Vector2> HillTop(float step)
    {
        const int Dense = 1024;
        float e = 2f / HillPower;
        var dense = new List<Vector2>(Dense + 1);
        for (int i = 0; i <= Dense; i++)
        {
            float th = Mathf.PI * i / Dense;
            float c = Mathf.Cos(th), s = Mathf.Sin(th);
            dense.Add(new Vector2(HalfWidth * Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e),
                                  Height * Mathf.Pow(Mathf.Abs(s), e)));
        }
        return Resample(dense, step);
    }

    // Even spacing down a polyline.
    static List<Vector2> Resample(List<Vector2> line, float step)
    {
        float total = 0f;
        for (int i = 1; i < line.Count; i++) total += Vector2.Distance(line[i - 1], line[i]);
        if (total <= 1e-6f) return line;

        int count = Mathf.Clamp(Mathf.CeilToInt(total / Mathf.Max(1e-5f, step)), 2, 4096);
        var result = new List<Vector2>(count + 1) { line[0] };

        int   seg      = 1;
        float segStart = 0f;
        float segLen   = Vector2.Distance(line[0], line[1]);
        for (int i = 1; i < count; i++)
        {
            float d = total * i / count;
            while (seg < line.Count - 1 && segStart + segLen < d)
            {
                segStart += segLen;
                seg++;
                segLen = Vector2.Distance(line[seg - 1], line[seg]);
            }
            float t = segLen > 1e-7f ? (d - segStart) / segLen : 0f;
            result.Add(Vector2.Lerp(line[seg - 1], line[seg], Mathf.Clamp01(t)));
        }
        result.Add(line[line.Count - 1]);
        return result;
    }

    // ─────────────────────────────────────────────
    // MESH
    // ─────────────────────────────────────────────

    /// <summary>
    /// The whole structure as one mesh, base on y = 0. Worked out on a grid laid over its front: at
    /// every point, how far it is in from the nearest edge — the hill's or a hole's. Within half the
    /// Thickness of an edge (or a trunk's own half-width, when that is less) the faces curve round
    /// onto it as a quarter circle, so the front and back meet along every edge with no seam and a
    /// narrow trunk is round; further in they are flat. The edges themselves are traced
    /// where that distance crosses 0, between grid points, so they run smooth rather than stepped.
    /// </summary>
    public Mesh Build()
    {
        float r     = EdgeRadius;
        float halfW = HalfWidth, H = Height, skirt = SkirtDepth;

        var ovals = BuildHoles();
        var balls = BuildBalls();

        // What the grid covers: the hill, and every ball reaching out past it.
        float minX = -halfW, maxX = halfW, minY = -skirt, maxY = H;
        foreach (var ball in balls)
        {
            minX = Mathf.Min(minX, ball.centre.x - ball.Reach.x);
            maxX = Mathf.Max(maxX, ball.centre.x + ball.Reach.x);
            minY = Mathf.Min(minY, ball.centre.y - ball.Reach.y);
            maxY = Mathf.Max(maxY, ball.centre.y + ball.Reach.y);
        }
        float span = Mathf.Max(maxX - minX, maxY - minY);
        // 45% of the triangles of a quarter-radius grid: each side √(1 / 0.45) longer.
        // Cell Scale, Fewest and Most Cells are Procedural Generation > Complexity
        // (GeneratedMeshComplexity) — were fixed at 1.4907, 32 and 148.
        var   cx   = GeneratedMeshComplexity.Current;
        float cell = Mathf.Clamp(r / 4f * cx.BlobCellScale, span / cx.BlobMostCells, span / cx.BlobFewestCells);

        // Inside a spherical blob, leaving out the one numbered `skip`.
        bool InBall(Vector2 q, int skip)
        {
            for (int k = 0; k < balls.Count; k++)
                if (k != skip && balls[k].Inside(q)) return true;
            return false;
        }

        // ── Every edge of the front, in short pieces ──
        // The hill's edge where no ball covers it, and each ball's edge where neither the hill nor
        // another ball does: the outline of them all together.
        float step = cell * 0.5f;
        var segs = new List<Seg>();
        AddPolyline(segs, HillTop(step), q => !InBall(q, -1));
        AddPolyline(segs, Line(new Vector2(-halfW, 0f),     new Vector2(-halfW, -skirt), step), q => !InBall(q, -1));
        AddPolyline(segs, Line(new Vector2(-halfW, -skirt), new Vector2( halfW, -skirt), step), q => !InBall(q, -1));
        AddPolyline(segs, Line(new Vector2( halfW, -skirt), new Vector2( halfW, 0f),     step), q => !InBall(q, -1));
        for (int k = 0; k < balls.Count; k++)
        {
            int self = k;
            AddPolyline(segs, balls[k].Loop(step), q => !InsideOutline(q) && !InBall(q, self));
        }
        var holeLoops = new List<List<Vector2>>(ovals.Count);
        foreach (var oval in ovals)
        {
            var loop = oval.Loop(step);
            holeLoops.Add(loop);
            AddPolyline(segs, loop);
        }

        // ── The grid ──
        float margin = cell * 2f;
        float x0 = minX - margin, y0 = minY - margin;
        int   nx = Mathf.CeilToInt((maxX - minX + 2f * margin) / cell) + 1;
        int   ny = Mathf.CeilToInt((maxY - minY + 2f * margin) / cell) + 1;

        // Edge pieces sorted into buckets as wide as the farthest distance that matters, so each
        // grid point only looks at the pieces in the buckets round its own.
        float bucket = r + cell;
        int   bx = Mathf.CeilToInt(nx * cell / bucket) + 1, by = Mathf.CeilToInt(ny * cell / bucket) + 1;
        var   buckets = new List<int>[bx, by];
        for (int i = 0; i < segs.Count; i++)
        {
            Vector2 m = segs[i].Mid;
            int ci = Mathf.Clamp((int)((m.x - x0) / bucket), 0, bx - 1);
            int cj = Mathf.Clamp((int)((m.y - y0) / bucket), 0, by - 1);
            (buckets[ci, cj] ??= new List<int>()).Add(i);
        }

        // In from the nearest edge, + inside and − outside, held to ± the edge radius.
        var dist = new float[nx, ny];
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                var   q  = new Vector2(x0 + i * cell, y0 + j * cell);
                int   ci = Mathf.Clamp((int)((q.x - x0) / bucket), 0, bx - 1);
                int   cj = Mathf.Clamp((int)((q.y - y0) / bucket), 0, by - 1);
                float best = r;
                for (int di = -1; di <= 1; di++)
                    for (int dj = -1; dj <= 1; dj++)
                    {
                        int bi = ci + di, bj = cj + dj;
                        if (bi < 0 || bj < 0 || bi >= bx || bj >= by || buckets[bi, bj] == null) continue;
                        foreach (int s in buckets[bi, bj]) best = Mathf.Min(best, segs[s].Distance(q));
                    }

                bool inside = InsideOutline(q) || InBall(q, -1);
                for (int k = 0; inside && k < ovals.Count; k++) inside = !ovals[k].Inside(q);

                // A point sitting right on an edge (a straight side can run through a row of
                // them) counts as just outside, so the edge isn't traced through it twice over.
                if (best < cell * 1e-3f) { inside = false; best = cell * 1e-3f; }
                dist[i, j] = inside ? best : -best;
            }

        // Which way is in, at every grid point.
        var grad = new Vector2[nx, ny];
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                int il = Mathf.Max(0, i - 1), ir = Mathf.Min(nx - 1, i + 1);
                int jd = Mathf.Max(0, j - 1), ju = Mathf.Min(ny - 1, j + 1);
                grad[i, j] = new Vector2((dist[ir, j] - dist[il, j]) / ((ir - il) * cell),
                                         (dist[i, ju] - dist[i, jd]) / ((ju - jd) * cell));
            }

        // How far in the middle of the rock here is: walked uphill from each point until the
        // distance stops rising — the ridge down a trunk, or half the Thickness on a wide part. A
        // trunk then rounds off over its own half-width, so it comes out round all the way across
        // with no crease down its middle, and a wide part is a flat slab with rounded edges.
        float Sample(Vector2 q)
        {
            float fx = Mathf.Clamp((q.x - x0) / cell, 0f, nx - 1.001f);
            float fy = Mathf.Clamp((q.y - y0) / cell, 0f, ny - 1.001f);
            int   ix = (int)fx, iy = (int)fy;
            float tx = fx - ix, ty = fy - iy;
            return Mathf.Lerp(Mathf.Lerp(dist[ix, iy],     dist[ix + 1, iy],     tx),
                              Mathf.Lerp(dist[ix, iy + 1], dist[ix + 1, iy + 1], tx), ty);
        }

        var middle = new float[nx, ny];
        float walk = cell * 0.5f;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++)
            {
                float d = dist[i, j];
                if (d <= 0f) continue;

                var q = new Vector2(x0 + i * cell, y0 + j * cell);
                for (int k = 0; k < 64 && d < r; k++)
                {
                    float fx = (q.x - x0) / cell, fy = (q.y - y0) / cell;
                    int   ix = Mathf.Clamp(Mathf.RoundToInt(fx), 0, nx - 1), iy = Mathf.Clamp(Mathf.RoundToInt(fy), 0, ny - 1);
                    Vector2 g = grad[ix, iy];
                    if (g.sqrMagnitude < 1e-10f) break;
                    var   next = q + g.normalized * walk;
                    float dn   = Sample(next);
                    if (dn <= d) break;
                    q = next; d = dn;
                }
                middle[i, j] = Mathf.Clamp(d, Mathf.Max(dist[i, j], cell * 0.25f), r);
            }

        // Evened out between neighbours, so where a trunk meets a wider part it swells smoothly.
        for (int pass = 0; pass < 3; pass++)
        {
            var even = (float[,])middle.Clone();
            for (int i = 1; i < nx - 1; i++)
                for (int j = 1; j < ny - 1; j++)
                {
                    if (dist[i, j] <= 0f) continue;
                    float sum = 0f, weight = 0f;
                    for (int di = -1; di <= 1; di++)
                        for (int dj = -1; dj <= 1; dj++)
                        {
                            if (dist[i + di, j + dj] <= 0f) continue;
                            float w = (di == 0 ? 2f : 1f) * (dj == 0 ? 2f : 1f);
                            sum += middle[i + di, j + dj] * w; weight += w;
                        }
                    even[i, j] = Mathf.Max(dist[i, j], sum / weight);
                }
            middle = even;
        }

        // ── The front, traced cell by cell ──
        var pos  = new List<Vector2>();   // on the front
        var inD  = new List<float>();     // in from the edge there
        var inG  = new List<Vector2>();   // which way is in
        var inM  = new List<float>();     // how far in the middle of the rock is
        var flat = new List<int>();       // three to a triangle, wound anticlockwise seen from the front

        var nodeVert = new int[nx, ny];
        var acrossV  = new int[nx, ny];   // on the line from (i, j) to (i + 1, j)
        var upV      = new int[nx, ny];   // on the line from (i, j) to (i, j + 1)
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < ny; j++) nodeVert[i, j] = acrossV[i, j] = upV[i, j] = -1;

        int Node(int i, int j)
        {
            if (nodeVert[i, j] >= 0) return nodeVert[i, j];
            pos.Add(new Vector2(x0 + i * cell, y0 + j * cell));
            inD.Add(dist[i, j]);
            inG.Add(grad[i, j]);
            inM.Add(middle[i, j]);
            return nodeVert[i, j] = pos.Count - 1;
        }

        // Where the edge crosses between two neighbouring grid points.
        int Crossing(int[,] cache, int i, int j, int i2, int j2)
        {
            if (cache[i, j] >= 0) return cache[i, j];
            float da = dist[i, j], db = dist[i2, j2];
            float t  = Mathf.Clamp01(da / (da - db));
            pos.Add(Vector2.Lerp(new Vector2(x0 + i * cell, y0 + j * cell),
                                 new Vector2(x0 + i2 * cell, y0 + j2 * cell), t));
            inD.Add(0f);
            inG.Add(Vector2.Lerp(grad[i, j], grad[i2, j2], t));
            inM.Add(r);   // on the edge itself every profile starts the same: upright, at nothing
            return cache[i, j] = pos.Count - 1;
        }

        var poly = new List<int>(8);
        for (int i = 0; i < nx - 1; i++)
            for (int j = 0; j < ny - 1; j++)
            {
                // Corners anticlockwise from the bottom left.
                bool in0 = dist[i, j] > 0f,     in1 = dist[i + 1, j] > 0f;
                bool in2 = dist[i + 1, j + 1] > 0f, in3 = dist[i, j + 1] > 0f;
                if (!in0 && !in1 && !in2 && !in3) continue;

                poly.Clear();
                if (in0) poly.Add(Node(i, j));
                if (in0 != in1) poly.Add(Crossing(acrossV, i, j, i + 1, j));
                if (in1) poly.Add(Node(i + 1, j));
                if (in1 != in2) poly.Add(Crossing(upV, i + 1, j, i + 1, j + 1));
                if (in2) poly.Add(Node(i + 1, j + 1));
                if (in2 != in3) poly.Add(Crossing(acrossV, i, j + 1, i + 1, j + 1));
                if (in3) poly.Add(Node(i, j + 1));
                if (in3 != in0) poly.Add(Crossing(upV, i, j, i, j + 1));

                // Two opposite corners in and the middle out: two separate corners, not a bridge.
                bool saddle = (in0 && in2 && !in1 && !in3) || (in1 && in3 && !in0 && !in2);
                float centre = dist[i, j] + dist[i + 1, j] + dist[i + 1, j + 1] + dist[i, j + 1];
                if (saddle && centre <= 0f)
                {
                    // The hexagon walked above is each in corner between its two crossings — it
                    // starts on corner 0 when that is in, on a crossing when it is not.
                    if (in0)
                    {
                        AddFront(flat, pos, poly[5], poly[0], poly[1]);
                        AddFront(flat, pos, poly[2], poly[3], poly[4]);
                    }
                    else
                    {
                        AddFront(flat, pos, poly[0], poly[1], poly[2]);
                        AddFront(flat, pos, poly[3], poly[4], poly[5]);
                    }
                    continue;
                }

                // Every point lies on the square's edge in order, so the polygon is convex: a fan.
                for (int k = 1; k < poly.Count - 1; k++) AddFront(flat, pos, poly[0], poly[k], poly[k + 1]);
            }

        // ── Lifted off the front: the near face, and the far face mirrored behind it ──
        int count = pos.Count;
        var verts = new List<Vector3>(count * 2);
        var norms = new List<Vector3>(count * 2);
        var uvs   = new List<Vector2>(count * 2);
        var lift   = new float[count];     // how far the front stands off the middle
        var facing = new Vector3[count];   // the front's normal
        for (int k = 0; k < count; k++)
        {
            // A quarter circle in from the edge, as wide as the rock's middle is in from it
            // (half the Thickness at most): c and s are how far round it is — c 1 on the edge,
            // 0 once flat or on a trunk's ridge.
            float m = Mathf.Max(1e-5f, inM[k]);
            float c = Mathf.Clamp01(1f - Mathf.Max(0f, inD[k]) / m);
            float s = Mathf.Sqrt(1f - c * c);
            Vector2 outward = inG[k].sqrMagnitude > 1e-10f ? -inG[k].normalized : Vector2.zero;

            lift[k]   = m * s;
            facing[k] = new Vector3(outward.x * c, outward.y * c, s);

            // On the edge itself the front and back meet, balls or not.
            if (inD[k] > 0f) Swell(pos[k], balls, ovals, holeLoops, r, ref lift[k], ref facing[k]);
        }

        // Stretched across and up as a whole — the normals the inverse way, so they stay square to
        // the stretched surface. The Thickness is left alone.
        Vector2 stretch = Stretch;
        for (int side = 0; side < 2; side++)
        {
            float z = side == 0 ? 1f : -1f;
            for (int k = 0; k < count; k++)
            {
                var at = new Vector2(pos[k].x * stretch.x, pos[k].y * stretch.y);
                verts.Add(new Vector3(at.x, at.y, z * lift[k]));
                var n = new Vector3(facing[k].x / stretch.x, facing[k].y / stretch.y, z * facing[k].z);
                norms.Add(n.sqrMagnitude > 1e-8f ? n.normalized : new Vector3(0f, 0f, z));
                uvs.Add(at);
            }
        }

        // After the stretch, so the lumps stay round.
        Undulate(verts, norms);

        var tris = new List<int>(flat.Count * 2);
        for (int t = 0; t < flat.Count; t += 3)
        {
            int a = flat[t], b = flat[t + 1], c = flat[t + 2];
            // Wound so its face looks out along +Z at the front, −Z at the back.
            tris.Add(a);         tris.Add(b);         tris.Add(c);
            tris.Add(a + count); tris.Add(c + count); tris.Add(b + count);
        }

        var mesh = new Mesh { name = "BlobStructure" };
        if (verts.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);

        // UV2.x says "a Blob Structure" to LandscapeShading.hlsl: it wears the Landscape Tuner's
        // Blob Structures variant. The tiles carry no UV2 and read 0.
        var tag = new List<Vector2>(verts.Count);
        for (int i = 0; i < verts.Count; i++) tag.Add(new Vector2(LandscapeShadingSettings.BlobStructureMark, 0f));
        mesh.SetUVs(2, tag);

        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    // ─────────────────────────────────────────────
    // UNDULATION
    // ─────────────────────────────────────────────

    /// <summary>
    /// The last pass: every point pushed in or out along its normal by a smooth noise laid through
    /// the structure's own space — the same lumps wherever it stands — up to Undulation Amount, the
    /// lumps Undulation Scale across. Each normal is tilted by the slope of the noise along the
    /// surface, so the lumps are lit. Along every edge the front and the back share their points and
    /// normals, so they move together and stay joined.
    /// </summary>
    void Undulate(List<Vector3> verts, List<Vector3> norms)
    {
        float amount = Mathf.Max(0f, undulationAmount);
        if (amount <= 0f) return;

        float inv = 1f / Mathf.Max(0.01f, undulationScale);
        const float Step = 0.02f;   // in noise cells, for the slope

        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 p = verts[i] * inv, n = norms[i];
            float   v = Noise(p);
            var slope = new Vector3(Noise(p + new Vector3(Step, 0f, 0f)) - v,
                                    Noise(p + new Vector3(0f, Step, 0f)) - v,
                                    Noise(p + new Vector3(0f, 0f, Step)) - v) * (inv / Step);

            verts[i] = verts[i] + n * (v * amount);
            Vector3 along = slope - Vector3.Dot(slope, n) * n;
            Vector3 bent  = n - along * amount;
            norms[i] = bent.sqrMagnitude > 1e-10f ? bent.normalized : n;
        }
    }

    // Gradient noise in 3D, about −1 to 1, one lump to a cell.
    static float Noise(Vector3 p)
    {
        int   xi = Mathf.FloorToInt(p.x), yi = Mathf.FloorToInt(p.y), zi = Mathf.FloorToInt(p.z);
        float x = p.x - xi, y = p.y - yi, z = p.z - zi;
        float u = Fade(x), v = Fade(y), w = Fade(z);

        float x00 = Mathf.Lerp(Grad(Hash(xi, yi,     zi    ), x, y,     z    ), Grad(Hash(xi + 1, yi,     zi    ), x - 1f, y,     z    ), u);
        float x10 = Mathf.Lerp(Grad(Hash(xi, yi + 1, zi    ), x, y - 1, z    ), Grad(Hash(xi + 1, yi + 1, zi    ), x - 1f, y - 1, z    ), u);
        float x01 = Mathf.Lerp(Grad(Hash(xi, yi,     zi + 1), x, y,     z - 1), Grad(Hash(xi + 1, yi,     zi + 1), x - 1f, y,     z - 1), u);
        float x11 = Mathf.Lerp(Grad(Hash(xi, yi + 1, zi + 1), x, y - 1, z - 1), Grad(Hash(xi + 1, yi + 1, zi + 1), x - 1f, y - 1, z - 1), u);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, v), Mathf.Lerp(x01, x11, v), w);
    }

    static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

    static int Hash(int x, int y, int z)
    {
        unchecked
        {
            int h = x * 374761393 + y * 668265263 + z * 1274126177;
            h = (h ^ (h >> 13)) * 1274126177;
            return h ^ (h >> 16);
        }
    }

    // One of the twelve edge directions of a cube, picked by the hash, dotted with the offset.
    static float Grad(int hash, float x, float y, float z)
    {
        int   h = hash & 15;
        float a = h < 8 ? x : y;
        float b = h < 4 ? y : (h == 12 || h == 14 ? x : z);
        return ((h & 1) == 0 ? a : -a) + ((h & 2) == 0 ? b : -b);
    }

    // One triangle of the front, wound anticlockwise seen from +Z — Unity's front face for a face
    // looking along +Z. Slivers too thin to see are dropped.
    static void AddFront(List<int> flat, List<Vector2> pos, int a, int b, int c)
    {
        Vector2 ab = pos[b] - pos[a], ac = pos[c] - pos[a];
        float   cross = ab.x * ac.y - ab.y * ac.x;
        if (Mathf.Abs(cross) < 1e-12f) return;
        if (cross > 0f) { flat.Add(a); flat.Add(b); flat.Add(c); }
        else            { flat.Add(a); flat.Add(c); flat.Add(b); }
    }
}
