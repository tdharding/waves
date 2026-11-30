using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The gate puzzle on a rim node screen, built as river run stone like every other generated
/// piece: a slab across the screen with the two pathways cut into it as grooves, the four nodes
/// as round cups at their ends and a hollow where they cross; and, apart from it, the sphere on
/// its rod — the handle the player drags along the grooves.
///
/// Built in the puzzle's own frame: x right and y up across the screen in metres, z into the
/// screen, so everything that faces the player faces -z. The slab's back is the screen at z = 0;
/// its face stands out in front of the deepest cut. Kept as low-poly as it will go: round shapes
/// are cut with <see cref="CircleSides"/> sides to the whole circle, and every arc only as finely
/// as that asks.
///
/// Both come out of <see cref="RiverMeshBuilder.ShadeAsStone"/> as the Gate Puzzles Designation.
/// The handle is shaded round — its seams left undrawn and its normals pointing straight out —
/// so the low-poly sphere and rod read smooth, as they did before.
/// </summary>
public static class GatePuzzleMesh
{
    // Round shapes are cut with this many sides to the whole circle — as few as still read round.
    private static int CircleSides => GeneratedMeshComplexity.Current.GatePuzzleCircleSides;   // was 10
    private static int RodSides    => GeneratedMeshComplexity.Current.GatePuzzleRodSides;      // was 6

    // How far the slab stands proud of its deepest cut, in metres, so the floors are never the screen.
    private const float Backing  = 0.002f;
    // How far the rod's foot is sunk behind the deepest floor, so no gap shows under it in a cup.
    private const float FootSink = 0.0005f;

    // Parts, so two of them always meet at a seam.
    private const int PartBackdrop = 1, PartGroove = 2, PartCup = 3, PartRod = 4, PartSphere = 5;

    // The arms in turn round the cross, anticlockwise: E, N, W, S.
    private static readonly Vector2[] Arms = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };

    /// <summary>What was built, and the sizes it was built to, which the puzzle plays by.</summary>
    public struct Built
    {
        /// <summary>The slab with its grooves and cups, in the puzzle's frame.</summary>
        public Mesh backdrop;

        /// <summary>The rod and sphere, about the point on the pathways the handle stands on.</summary>
        public Mesh handle;

        /// <summary>How far W/E and N/S are from the middle, in metres.</summary>
        public float armX, armY;

        public float nodeRadius, sphereRadius;

        /// <summary>The sphere's middle, in the puzzle's frame — in front of the slab, so below zero.</summary>
        public float sphereZ;
    }

    /// <summary>
    /// The puzzle for a screen <paramref name="width"/> by <paramref name="height"/> metres.
    /// <paramref name="rimTopY"/> is the rim top in the puzzle's frame, which the waterline is
    /// placed off; the handle is built resting in the middle.
    /// </summary>
    public static Built Build(GatePuzzlePreset settings, float width, float height,
                              RiverRunShadingSettings shading, float rimTopY)
    {
        StoneFaceKind Choice(System.Func<RiverRunShadingSettings, StoneFaceKind> pick) =>
            shading != null ? pick(shading) : StoneFaceKind.Auto;

        float size  = Mathf.Max(Mathf.Min(width, height), 0.01f);
        float halfW = width * 0.5f, halfH = height * 0.5f;
        float step  = Mathf.PI * 2f / CircleSides;

        // A cup is always wider than the groove running into it, or there is no cup to cut.
        float h     = 0.5f * size * settings.pathwayWidth;
        float r     = Mathf.Max(size * settings.nodeSize, h * 1.1f);
        float q     = Mathf.Sqrt(r * r - h * h);       // the cup's edge along the groove's sides
        float alpha = Mathf.Asin(h / r);

        // The hollow where the grooves cross is only a circle once it reaches past their corners.
        float centre = size * settings.centreSize;
        bool  disc   = centre > h * Mathf.Sqrt(2f) * 1.02f;
        float mouth  = disc ? Mathf.Sqrt(centre * centre - h * h) : h;

        // The arms are kept clear of the middle and of the screen's edge.
        float margin = 0.02f * size;
        float minArm = mouth + q + margin;
        float armX   = Mathf.Max(minArm, Mathf.Min(size * settings.armLength,      halfW - r - margin));
        float armY   = Mathf.Max(minArm, Mathf.Min(size * settings.VerticalLength, halfH - r - margin));

        // The face stands where the slab's thickness puts it, whatever is cut into it; the cuts go in
        // from it, stopping short of the screen behind.
        float thickness   = Mathf.Max(size * settings.slabThickness, Backing * 2f);
        float deepest     = thickness - Backing;
        float grooveDepth = Mathf.Min(size * settings.grooveDepth, deepest);
        float cupDepth    = Mathf.Min(size * settings.cupDepth,    deepest);
        float zFace   = -thickness;
        float zGroove = zFace + grooveDepth;
        float zCup    = zFace + cupDepth;
        bool  stepped = Mathf.Abs(grooveDepth - cupDepth) > 1e-5f;

        // ── The outline of everything cut into the face, anticlockwise ──
        var outline  = new List<Corner>();
        var grooveFloor = new List<Vector2>();
        var cups     = new List<Vector2>[4];
        var innerArc = new List<Vector2>[4];   // each cup's edge across its groove, I+ to I-
        var far      = new int[4];             // where on the outline each cup's far point is

        for (int k = 0; k < 4; k++)
        {
            Vector2 d    = Arms[k];
            Vector2 p    = new Vector2(-d.y, d.x);
            Vector2 node = d * (k % 2 == 0 ? armX : armY);
            Vector2 OnCup(float phi) => node + r * (Mathf.Cos(phi) * d + Mathf.Sin(phi) * p);

            Vector2 mouthIn  = d * mouth - p * h;
            Vector2 mouthOut = d * mouth + p * h;

            // Round the far side of the cup, from the groove's one side to its other — an even
            // number of steps, so its far point is one of them.
            float span  = 2f * (Mathf.PI - alpha);
            int   steps = 2 * Mathf.Max(1, Mathf.CeilToInt(span * 0.5f / step));
            var   outer = new List<Vector2>(steps + 1);
            for (int j = 0; j <= steps; j++) outer.Add(OnCup(-(Mathf.PI - alpha) + span * j / steps));

            // Across the groove's end, the near side of the cup, from I+ round to I-.
            int across = Mathf.Max(1, Mathf.CeilToInt(2f * alpha / step));
            innerArc[k] = new List<Vector2>();
            for (int j = 0; j <= across; j++) innerArc[k].Add(OnCup(Mathf.PI - alpha + 2f * alpha * j / across));
            innerArc[k][0]      = outer[steps];   // the very same points, so the faces weld
            innerArc[k][across] = outer[0];

            AddCorner(outline, new Corner(mouthIn, -1));
            for (int j = 0; j <= steps; j++)
            {
                if (j == steps / 2) far[k] = outline.Count;
                outline.Add(new Corner(outer[j], k, j == 0 || j == steps));
            }
            outline.Add(new Corner(mouthOut, -1));

            AddPoint(grooveFloor, mouthIn);
            for (int j = across; j >= 0; j--) grooveFloor.Add(innerArc[k][j]);
            grooveFloor.Add(mouthOut);

            cups[k] = new List<Vector2>(outer);
            for (int j = 1; j < across; j++) cups[k].Add(innerArc[k][j]);

            // The hollow's edge on to the next arm, when it is a circle.
            if (!disc) continue;
            float from = k * Mathf.PI * 0.5f + Mathf.Atan2(h, mouth);
            float to   = (k + 1) * Mathf.PI * 0.5f - Mathf.Atan2(h, mouth);
            int   arc  = Mathf.Max(1, Mathf.CeilToInt((to - from) / step));
            for (int j = 1; j < arc; j++)
            {
                float a  = Mathf.Lerp(from, to, (float)j / arc);
                var   at = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * centre;
                outline.Add(new Corner(at, -1));
                grooveFloor.Add(at);
            }
        }

        // Without the hollow, each arm's last corner is the next one's first.
        if (outline.Count > 1 && (outline[outline.Count - 1].at - outline[0].at).sqrMagnitude < 1e-12f)
            outline.RemoveAt(outline.Count - 1);
        if (grooveFloor.Count > 1 && (grooveFloor[grooveFloor.Count - 1] - grooveFloor[0]).sqrMagnitude < 1e-12f)
            grooveFloor.RemoveAt(grooveFloor.Count - 1);

        // ── The slab ──
        var slab = new Piece();
        Vector3 toPlayer = Vector3.back;

        slab.Use(Choice(s => s.gatePuzzleBackdrop), PartBackdrop, "Backdrop");

        // The face, in four pieces, one between each pair of arms, cut along the arms' lines from
        // each cup's far point out to the screen's edge.
        Vector2 Edge(int k)   => Arms[k] * (k % 2 == 0 ? halfW : halfH);
        Vector2 ScreenCorner(int k)
        {
            Vector2 both = Arms[k] + Arms[(k + 1) % 4];
            return new Vector2(Mathf.Sign(both.x) * halfW, Mathf.Sign(both.y) * halfH);
        }

        for (int k = 0; k < 4; k++)
        {
            int next    = (k + 1) % 4;
            var quarter = new List<Vector2>
            {
                outline[far[k]].at, Edge(k), ScreenCorner(k), Edge(next), outline[far[next]].at,
            };
            for (int i = Wrap(far[next] - 1, outline.Count); i != far[k]; i = Wrap(i - 1, outline.Count))
                quarter.Add(outline[i].at);
            slab.Polygon(quarter, zFace, toPlayer);
        }

        // The slab's edges, from its face back to the screen.
        for (int k = 0; k < 4; k++)
        {
            Vector3 outward = Arms[k];
            slab.Wall(ScreenCorner((k + 3) % 4), Edge(k), Span(zFace, 0f), Span(zFace, 0f), outward);
            slab.Wall(Edge(k), ScreenCorner(k), Span(zFace, 0f), Span(zFace, 0f), outward);
        }

        // The walls down into the cut, each to the floor beneath it. Where a groove meets a cup at
        // a different depth, the corner they share carries both depths, so their faces meet edge
        // to edge.
        for (int pass = 0; pass < 2; pass++)
        {
            bool cupWalls = pass == 1;
            if (cupWalls) slab.Use(Choice(s => s.gatePuzzleCups),    PartCup,    "Node Cups");
            else          slab.Use(Choice(s => s.gatePuzzleGrooves), PartGroove, "Grooves");

            for (int i = 0; i < outline.Count; i++)
            {
                Corner a = outline[i], b = outline[(i + 1) % outline.Count];
                bool onCup = a.cup >= 0 && a.cup == b.cup;
                if (onCup != cupWalls) continue;

                float floor = onCup ? zCup : zGroove;
                float other = onCup ? zGroove : zCup;
                Vector2 along = b.at - a.at;
                var     into  = new Vector3(-along.y, along.x, 0f);   // into the cut, its left
                slab.Wall(a.at, b.at, Span(zFace, floor, a.meets ? other : float.NaN),
                                      Span(zFace, floor, b.meets ? other : float.NaN), into);
            }
        }

        slab.Use(Choice(s => s.gatePuzzleGrooves), PartGroove, "Grooves");
        slab.Polygon(grooveFloor, zGroove, toPlayer);

        slab.Use(Choice(s => s.gatePuzzleCups), PartCup, "Node Cups");
        for (int k = 0; k < 4; k++)
        {
            slab.Polygon(cups[k], zCup, toPlayer);
            if (!stepped) continue;

            // The step between the groove's floor and the cup's, facing whichever is deeper.
            Vector2 node = Arms[k] * (k % 2 == 0 ? armX : armY);
            for (int j = 0; j + 1 < innerArc[k].Count; j++)
            {
                Vector2 a = innerArc[k][j], b = innerArc[k][j + 1];
                Vector2 toCup = node - (a + b) * 0.5f;
                Vector3 faces = zCup > zGroove ? (Vector3)toCup : (Vector3)(-toCup);
                float   top   = Mathf.Min(zGroove, zCup), bottom = Mathf.Max(zGroove, zCup);
                slab.Wall(a, b, Span(top, bottom), Span(top, bottom), faces);
            }
        }

        // ── The handle: the rod out of the grooves, the sphere on its end ──
        float sphereR = size * settings.sphereSize;
        float sphereZ = zFace - Mathf.Max(size * settings.rodLength, sphereR);
        float rodR    = 0.5f * size * settings.rodWidth;
        float footZ   = Mathf.Max(zGroove, zCup) + FootSink;
        var   handle  = new Piece();

        handle.Use(Choice(s => s.gatePuzzleRod), PartRod, "Rod");
        for (int j = 0; j < RodSides; j++)
        {
            float a0 = Mathf.PI * 2f * j / RodSides, a1 = Mathf.PI * 2f * (j + 1) / RodSides;
            var   n0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f);
            var   n1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f);
            var   out0 = (n0 + n1).normalized;
            Vector3 f0 = n0 * rodR + Vector3.forward * footZ,   f1 = n1 * rodR + Vector3.forward * footZ;
            Vector3 t0 = n0 * rodR + Vector3.forward * sphereZ, t1 = n1 * rodR + Vector3.forward * sphereZ;
            handle.Tri(f0, f1, t1, out0);
            handle.Tri(f0, t1, t0, out0);
        }

        handle.Use(Choice(s => s.gatePuzzleSphere), PartSphere, "Sphere");
        int sides = Mathf.Max(3, settings.sphereSides), rows = Mathf.Max(2, settings.sphereRows);
        var mid   = new Vector3(0f, 0f, sphereZ);
        Vector3 OnSphere(int row, int side)
        {
            float lat = Mathf.PI * row / rows, lon = Mathf.PI * 2f * side / sides;
            return mid + sphereR * new Vector3(Mathf.Sin(lat) * Mathf.Cos(lon), Mathf.Cos(lat),
                                               Mathf.Sin(lat) * Mathf.Sin(lon));
        }
        for (int row = 0; row < rows; row++)
        for (int side = 0; side < sides; side++)
        {
            Vector3 a = OnSphere(row, side),     b = OnSphere(row, side + 1);
            Vector3 c = OnSphere(row + 1, side + 1), e = OnSphere(row + 1, side);
            Vector3 outward = (a + b + c + e) * 0.25f - mid;
            handle.Tri(a, b, c, outward);
            handle.Tri(a, c, e, outward);
        }

        // Every seam on the handle left undrawn, so it reads round rather than cut.
        var noSeams = new RiverMeshBuilder.StoneSeamLines
        {
            Remove = lines =>
            {
                var all = new bool[lines.Count];
                for (int i = 0; i < all.Length; i++) all[i] = true;
                return all;
            },
        };

        var backdropMesh = RiverMeshBuilder.ShadeAsStone(slab.ToMesh("GatePuzzle"), rimTopY, null,
                                                         slab.kinds, slab.parts,
                                                         designation: StoneDesignation.GatePuzzles,
                                                         faceLabels: slab.labels);
        // Its pattern laid off its own position, so the decals go with it as it is dragged.
        var handleMesh = RiverMeshBuilder.ShadeAsStone(handle.ToMesh("GatePuzzleHandle"), rimTopY, null,
                                                       handle.kinds, handle.parts, noSeams,
                                                       designation: StoneDesignation.GatePuzzles,
                                                       faceLabels: handle.labels,
                                                       followsObject: true);
        SmoothHandle(handleMesh, mid, sphereR);

        return new Built
        {
            backdrop     = backdropMesh,
            handle       = handleMesh,
            armX         = armX,
            armY         = armY,
            nodeRadius   = r,
            sphereRadius = sphereR,
            sphereZ      = sphereZ,
        };
    }

    // The sphere's and the rod's normals pointing straight out of them, so their flats shade smooth.
    private static void SmoothHandle(Mesh mesh, Vector3 mid, float sphereR)
    {
        var verts   = mesh.vertices;
        var normals = new Vector3[verts.Length];
        for (int i = 0; i < verts.Length; i++)
        {
            Vector3 fromMid = verts[i] - mid;
            normals[i] = Mathf.Abs(fromMid.magnitude - sphereR) < sphereR * 0.02f
                       ? fromMid.normalized
                       : new Vector3(verts[i].x, verts[i].y, 0f).normalized;
        }
        mesh.normals = normals;
    }

    // ─────────────────────────────────────────────
    // PIECES
    // ─────────────────────────────────────────────

    // A corner of the cut's outline: which cup's rim it is on (-1 none), and whether it is where
    // that rim meets a groove's side.
    private readonly struct Corner
    {
        public readonly Vector2 at;
        public readonly int     cup;
        public readonly bool    meets;

        public Corner(Vector2 at, int cup, bool meets = false)
        {
            this.at    = at;
            this.cup   = cup;
            this.meets = meets;
        }
    }

    // Added unless it lands on the last one — the grooves' sides meeting with no hollow between them.
    private static void AddCorner(List<Corner> outline, Corner c)
    {
        if (outline.Count > 0 && (outline[outline.Count - 1].at - c.at).sqrMagnitude < 1e-12f) return;
        outline.Add(c);
    }

    private static void AddPoint(List<Vector2> loop, Vector2 p)
    {
        if (loop.Count > 0 && (loop[loop.Count - 1] - p).sqrMagnitude < 1e-12f) return;
        loop.Add(p);
    }

    private static int Wrap(int i, int count) => ((i % count) + count) % count;

    // A wall's depths from top to bottom, with a third between them where another face meets it.
    private static List<float> Span(float top, float bottom, float between = float.NaN)
    {
        var span = new List<float> { top };
        if (!float.IsNaN(between) && between > top + 1e-6f && between < bottom - 1e-6f) span.Add(between);
        span.Add(bottom);
        return span;
    }

    // Faces gathered with the stone each takes, its part, and the name the designer overlay shows.
    private sealed class Piece
    {
        public readonly List<float>  kinds  = new();
        public readonly List<int>    parts  = new();
        public readonly List<string> labels = new();

        private readonly List<Vector3> _verts = new();
        private readonly List<int>     _tris  = new();
        private float  _kind;
        private int    _part;
        private string _label;

        public void Use(StoneFaceKind kind, int part, string label)
        {
            _kind  = (float)kind;
            _part  = part;
            _label = label;
        }

        // Wound to face the way it is told, whichever way round it was given.
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 facing)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-18f) return;
            if (Vector3.Dot(n, facing) < 0f) (b, c) = (c, b);

            _tris.Add(_verts.Count); _verts.Add(a);
            _tris.Add(_verts.Count); _verts.Add(b);
            _tris.Add(_verts.Count); _verts.Add(c);
            kinds.Add(_kind);
            parts.Add(_part);
            labels.Add(_label);
        }

        // A flat shape at depth z.
        public void Polygon(List<Vector2> loop, float z, Vector3 facing)
        {
            var ids = EarClip(loop);
            for (int i = 0; i + 2 < ids.Count; i += 3)
                Tri(At(loop[ids[i]], z), At(loop[ids[i + 1]], z), At(loop[ids[i + 2]], z), facing);
        }

        // A wall standing from a to b, down through the depths each end carries — zipped between
        // the two ends, so a corner one end has and the other hasn't is still met edge to edge.
        public void Wall(Vector2 a, Vector2 b, List<float> atA, List<float> atB, Vector3 facing)
        {
            int i = 0, j = 0;
            while (i < atA.Count - 1 || j < atB.Count - 1)
            {
                if (i < atA.Count - 1 && (j == atB.Count - 1 || atA[i + 1] <= atB[j + 1]))
                {
                    Tri(At(a, atA[i]), At(a, atA[i + 1]), At(b, atB[j]), facing);
                    i++;
                }
                else
                {
                    Tri(At(a, atA[i]), At(b, atB[j + 1]), At(b, atB[j]), facing);
                    j++;
                }
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(_verts);
            mesh.SetTriangles(_tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 At(Vector2 p, float z) => new Vector3(p.x, p.y, z);
    }

    // A simple polygon cut into triangles, whichever way round it was given.
    private static List<int> EarClip(List<Vector2> loop)
    {
        var result = new List<int>();
        int n      = loop.Count;
        if (n < 3) return result;

        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector2 a = loop[i], b = loop[(i + 1) % n];
            area += a.x * b.y - b.x * a.y;
        }

        var left = new List<int>(n);
        for (int i = 0; i < n; i++) left.Add(area > 0f ? i : n - 1 - i);

        while (left.Count > 3)
        {
            bool clipped = false;
            for (int i = 0; i < left.Count && !clipped; i++)
            {
                int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                if (Turn(loop[a], loop[b], loop[c]) <= 0f) continue;

                bool blocked = false;
                foreach (int k in left)
                {
                    if (k == a || k == b || k == c) continue;
                    if (Inside(loop[k], loop[a], loop[b], loop[c])) { blocked = true; break; }
                }
                if (blocked) continue;

                result.Add(a); result.Add(b); result.Add(c);
                left.RemoveAt(i);
                clipped = true;
            }

            if (!clipped)
            {
                Debug.LogWarning("[GatePuzzleMesh] A shape could not be cut into triangles — part of the " +
                                 "puzzle is missing. Check the preset's sizes fit the screen.");
                return result;
            }
        }

        result.AddRange(left);
        return result;
    }

    private static float Turn(Vector2 a, Vector2 b, Vector2 c) =>
        (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);

    private static bool Inside(Vector2 p, Vector2 a, Vector2 b, Vector2 c) =>
        Turn(a, b, p) >= 0f && Turn(b, c, p) >= 0f && Turn(c, a, p) >= 0f;
}
