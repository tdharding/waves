using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A spot on one of a wall's seam lines that the Seam Clean Up Tool has removed, said in terms of
/// the wall rather than its mesh so it is found again after every rebuild: the node it is nearest,
/// how far along the wall from that node, how far across from the centre line, and how high —
/// measured down from the wall's top where it is nearer the top, up from the base otherwise, so a
/// line along the top stays found when the wall's height changes. <see cref="direction"/> is which
/// way the seam runs there, in the same terms: x along the wall, y up, z across.
///
/// A face group's spots are the same, on a face rather than a seam: <see cref="direction"/> is
/// then the way the face looks.
/// </summary>
[System.Serializable]
public class WallSeamSpot
{
    public int     node;
    public float   along;
    public float   across;
    public float   height;
    public bool    fromTop;
    public Vector3 direction;

    // The height measured the OTHER way — up from the base for a spot taken from the top, and the
    // other way round — looked at when the first finds nothing. Neither way is right for every
    // seam: a line along the top moves with the wall's height, while an opening's lines stay put
    // above the base, and an opening near the top was taken from the top. Spots made before this
    // carry only the one height.
    public bool    measuredBoth;
    public float   otherHeight;

    // The node's permanent id (LevelSelectDesignerData.WallNode.nodeId). The designer keeps
    // <see cref="node"/> pointing at that node's place as nodes are added and deleted.
    public string  nodeId;
}

/// <summary>
/// Surfaces of a wall treated as ONE surface by the stone shading — the Seam Clean Up Tool's face
/// groups. Each spot is a face somewhere on the wall; the whole surface it is on joins the group.
/// Every surface in the group takes the group's width, so its seam fades come out even across
/// all of them, whichever chunk each is in.
/// </summary>
[System.Serializable]
public class WallFaceGroup
{
    public List<WallSeamSpot> surfaces = new List<WallSeamSpot>();
}

/// <summary>
/// Sits on a generated wall and records what the Level Select Designer needs to find it again:
/// which wall it was built for, and the name of the mesh asset it writes to. The same job
/// <see cref="PipeMesh"/> does for a pipe.
///
/// Also builds the wall: a plain slab swept along its nodes as one mesh — never tiles. Seen from
/// above, each stretch between two nodes is either curved (a Catmull-Rom through the nodes either
/// side, the same curve the Grid Designer's spline walls use) or straight, or left out as a gap.
/// The top follows each node's height; the sides run down to the one Drop, with no underside.
/// The wall comes out in chunks, one per node, each its own mesh.
/// </summary>
public class WallMesh : MonoBehaviour
{
    [Tooltip("DesignerWall this wall was built for.")]
    public string wallId;

    [Tooltip("Name of the generated mesh asset this wall writes to.")]
    public string meshAssetName;

    /// <summary>How many pieces each curved stretch is cut into — Procedural Generation > Complexity (was fixed at 12).</summary>
    public static int CurveSteps => GeneratedMeshComplexity.Current.WallCurveSteps;

    /// <summary>One node as the builder takes it: where it stands, the wall top's height there, and the stretch on to the next.</summary>
    public struct Node
    {
        public Vector3 top;        // x, z on the map; y = the wall's top here
        public bool    curvedToNext;
        public bool    gapToNext;

        // A Round wall: the stretch on to the next node runs round the circle about circleCentre
        // (x, z), circleSweep radians (counter-clockwise positive). Curved/straight plays no part.
        public bool    onCircle;
        public Vector2 circleCentre;
        public float   circleSweep;

        public bool  archway;      // an archway cut through the wall here, centred on the node
        public float archWidth;    // across the opening, measured along the wall
        public float archHeight;   // from the wall's base up to the top of the round

        public bool  porthole;       // a round hole bored straight across the wall here, centred on the node
        public float portholeRadius;
        public float portholeHeight; // from the wall's base up to the hole's centre

        public bool  destruction;    // a hole broken down into the wall from its very top, through the lip too
        public float holeOffset;     // along the wall from the node to the hole's middle
        public float holeWidth;      // across the hole's top, along the wall
        public float holeHeight;     // down from the very top — the lip's, with a lip — to the hole's bottom
        public int   holeEdgeComplexity;
        public float holeEdgeDepth, holeEdgeUnevenness, holeEdgeRoundness;
        public float holeCornerCurve;      // how far each top corner curves away, 0..1
        public bool  holeGrid;                // square bars left in the wall, reaching out of the hole's edge
        public float holeGridSpacing;         // between the bars, along the wall and up it
        public float holeGridThickness;       // across each square bar
        public float holeGridReach;           // how far each bar reaches out of the edge into the hole
        public float holeGridReachUnevenness; // how much that differs bar to bar, 0..1

        public bool  column;     // a round column standing at the node, base to past the top
        public float columnRadius;
        public float columnHeight; // how far its top stands above the lip's top here — the wall's, with no lip

        public float lipHeight;   // the wall's lip, standing on its top — 0 with no lip

        /// <summary>Where anything standing on this node stands: the column's top, else the lip's, else the wall's.</summary>
        public Vector3 StandOn => top + Vector3.up * (Mathf.Max(0f, lipHeight) + (column ? Mathf.Max(0f, columnHeight) : 0f));
    }

    // These four, and CornerSteps and SpikeSteps below, are Procedural Generation > Complexity
    // (GeneratedMeshComplexity). They were fixed at 32, 12, 16 and 64.

    /// <summary>How many sides a node's column is built with.</summary>
    public static int ColumnSides => GeneratedMeshComplexity.Current.WallColumnSides;

    /// <summary>How many pieces an archway is cut into across its width (always even).</summary>
    public static int ArchSteps => GeneratedMeshComplexity.Current.WallArchSteps;

    /// <summary>How many pieces a porthole's circle is cut into along the wall, each half round (always even).</summary>
    public static int PortholeSteps => GeneratedMeshComplexity.Current.WallPortholeSteps;

    /// <summary>How many pieces a Destruction hole's edge is cut into, from one side of its top round to the other.</summary>
    public static int HoleSteps => GeneratedMeshComplexity.Current.WallHoleSteps;

    /// <summary>
    /// The wall's centre line along its top, as unbroken pieces — a gap ends one and starts the
    /// next. A closed wall with no gap comes back as one piece with <c>loop</c> set, its last
    /// point not repeating its first.
    /// </summary>
    public static List<(List<Vector3> points, bool loop)> CentreLines(IList<Node> nodes, bool closed)
    {
        var pieces = new List<(List<Vector3>, bool)>();
        foreach (var (points, _, loop) in CentreLinesWithNodes(nodes, closed)) pieces.Add((points, loop));
        return pieces;
    }

    /// <summary>
    /// <see cref="CentreLines"/>, each point also carrying the node it stands on (-1 for a point
    /// on the curve between two nodes) — so an archway can find where its node falls on a piece.
    /// </summary>
    static List<(List<Vector3> points, List<int> nodeAt, bool loop)> CentreLinesWithNodes(IList<Node> nodes, bool closed)
    {
        var pieces = new List<(List<Vector3>, List<int>, bool)>();
        int n = nodes?.Count ?? 0;
        if (n < 2) return pieces;

        int stretches = closed ? n : n - 1;

        // A closed wall with a gap starts just after its first gap, so no piece is cut in two
        // where the loop wraps round.
        int start = 0;
        bool anyGap = false;
        for (int s = 0; s < stretches; s++)
        {
            if (!nodes[s].gapToNext) continue;
            anyGap = true;
            start  = closed ? (s + 1) % n : 0;
            break;
        }

        List<Vector3> piece = null;
        List<int>     marks = null;
        for (int k = 0; k < stretches; k++)
        {
            int s = (start + k) % n;
            if (nodes[s].gapToNext) { piece = null; continue; }

            if (piece == null)
            {
                piece = new List<Vector3>();
                marks = new List<int>();
                pieces.Add((piece, marks, false));
            }

            int a = s, b = (s + 1) % n;
            if (nodes[s].onCircle)
            {
                // Round the circle, a curve's worth of pieces for each quarter turn.
                Vector2 c     = nodes[s].circleCentre;
                float   sweep = nodes[s].circleSweep;
                Vector2 from  = new Vector2(nodes[a].top.x, nodes[a].top.z);
                float   r     = Vector2.Distance(from, c);
                float   angle = Mathf.Atan2(from.y - c.y, from.x - c.x);
                int     steps = Mathf.Max(1, Mathf.CeilToInt(CurveSteps * Mathf.Abs(sweep) / (Mathf.PI * 0.5f)));
                for (int step = 0; step <= steps; step++)
                {
                    float   t  = step / (float)steps;
                    Vector3 xz = step == 0 ? nodes[a].top : step == steps ? nodes[b].top : Vector3.zero;
                    if (step > 0 && step < steps)
                    {
                        float ang = angle + sweep * t;
                        xz = new Vector3(c.x + Mathf.Cos(ang) * r, 0f, c.y + Mathf.Sin(ang) * r);
                    }
                    xz.y = Mathf.Lerp(nodes[a].top.y, nodes[b].top.y, t);
                    AddPoint(piece, marks, xz, step == 0 ? a : step == steps ? b : -1);
                }
            }
            else if (nodes[s].curvedToNext)
            {
                int before = closed ? (a - 1 + n) % n : Mathf.Max(a - 1, 0);
                int after  = closed ? (b + 1) % n     : Mathf.Min(b + 1, n - 1);
                for (int step = 0; step <= CurveSteps; step++)
                {
                    float   t  = step / (float)CurveSteps;
                    Vector3 xz = CatmullRom(nodes[before].top, nodes[a].top, nodes[b].top, nodes[after].top, t);
                    xz.y = Mathf.Lerp(nodes[a].top.y, nodes[b].top.y, t);
                    AddPoint(piece, marks, xz, step == 0 ? a : step == CurveSteps ? b : -1);
                }
            }
            else
            {
                AddPoint(piece, marks, nodes[a].top, a);
                AddPoint(piece, marks, nodes[b].top, b);
            }
        }

        // Closed all the way round: one loop, the point back at the start dropped.
        if (closed && !anyGap && pieces.Count == 1)
        {
            var (loop, loopMarks, _) = pieces[0];
            if (loop.Count > 2 && Flat(loop[loop.Count - 1] - loop[0]).sqrMagnitude < 1e-10f)
            {
                loop.RemoveAt(loop.Count - 1);
                loopMarks.RemoveAt(loopMarks.Count - 1);
            }
            pieces[0] = (loop, loopMarks, true);
        }

        return pieces;
    }

    /// <summary>
    /// Where on the wall's centre line a point <paramref name="offset"/> along from node
    /// <paramref name="node"/> falls — on toward the next node when positive, back when negative,
    /// round a loop, stopped at an open line's ends — and which way the line runs there, flat.
    /// False for a node standing alone between two gaps.
    /// </summary>
    public static bool PlaceAlong(IList<Node> nodes, bool closed, int node, float offset,
                                  out Vector3 point, out Vector3 along)
    {
        point = Vector3.zero; along = Vector3.forward;
        foreach (var (points, nodeAt, loop) in CentreLinesWithNodes(nodes, closed))
        {
            int at = nodeAt.IndexOf(node);
            if (at < 0 || points.Count < 2) continue;

            int   count = points.Count;
            int   step  = offset >= 0f ? 1 : -1;
            float left  = Mathf.Abs(offset);
            int   i     = at;
            bool  turned = false;
            point = points[i];
            while (true)
            {
                int j = i + step;
                if (loop) j = (j + count) % count;
                else if (j < 0 || j >= count) break;   // the line's end

                Vector3 leg    = Flat(points[j] - points[i]);
                float   length = leg.magnitude;
                if (length > 1e-6f) { along = leg / length * step; turned = true; }
                if (left <= length)
                {
                    point = Vector3.Lerp(points[i], points[j], length > 1e-6f ? left / length : 0f);
                    break;
                }
                left -= length;
                point = points[j];
                i     = j;
                if (loop && i == at) break;   // all the way round
            }

            // Standing on a node with nothing walked yet: face the way the line leaves it.
            if (!turned)
            {
                int next = loop ? (at + 1) % count : Mathf.Min(at + 1, count - 1);
                int prev = loop ? (at - 1 + count) % count : Mathf.Max(at - 1, 0);
                Vector3 leg = Flat(points[next] - points[prev]);
                if (leg.sqrMagnitude > 1e-12f) along = leg.normalized;
            }
            return true;
        }
        return false;
    }

    /// <summary>
    /// What node <paramref name="node"/> cuts into the wall — its archway, porthole and Destruction
    /// hole — and its column, as lines in the wall's own frame (y up from the rim top), for the
    /// Designer Overlay to draw before anything is built. Placed the way <see cref="BuildChunks"/>
    /// places them: each opening outlined on both faces of the wall, <paramref name="thickness"/>
    /// apart, kept between the wall's base (<paramref name="bottomY"/>) and its top; the column as
    /// a ring at its foot and one at its top, joined by four uprights. Only reads — builds nothing.
    /// </summary>
    public static List<Vector3[]> FeatureOutlines(IList<Node> nodes, bool closed, int node, float thickness,
                                                  float bottomY)
    {
        var lines = new List<Vector3[]>();
        if (nodes == null || node < 0 || node >= nodes.Count) return lines;
        var   n    = nodes[node];
        float half = Mathf.Max(0.0005f, thickness * 0.5f);

        // The column stands on the node whatever the line does: base up to past the top.
        if (n.column && n.columnRadius > 0f)
        {
            float footY = bottomY, headY = n.StandOn.y;
            int   sides = Mathf.Max(8, ColumnSides);
            foreach (float y in new[] { footY, headY })
            {
                var ring = new Vector3[sides + 1];
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    ring[k] = new Vector3(n.top.x + Mathf.Cos(a) * n.columnRadius, y, n.top.z + Mathf.Sin(a) * n.columnRadius);
                }
                lines.Add(ring);
            }
            for (int k = 0; k < 4; k++)
            {
                float   a   = k * Mathf.PI * 0.5f;
                Vector3 spoke = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * n.columnRadius;
                lines.Add(new[] { new Vector3(n.top.x, footY, n.top.z) + spoke, new Vector3(n.top.x, headY, n.top.z) + spoke });
            }
        }

        bool archway   = n.archway && n.archWidth * 0.5f > 1e-4f && n.archHeight > 0f;
        bool porthole  = n.porthole && n.portholeRadius > 1e-4f;
        bool damage    = n.destruction && n.holeWidth * 0.5f > 1e-4f && n.holeHeight > 0f;
        if (!archway && !porthole && !damage) return lines;

        foreach (var (points, nodeAt, loop) in CentreLinesWithNodes(nodes, closed))
        {
            int at = nodeAt.IndexOf(node);
            if (at < 0 || points.Count < 2) continue;
            var walk = new LineWalk(points, loop);
            float s0 = walk.along[at];

            foreach (int side in new[] { 1, -1 })
            {
                // An archway: straight sides up from the base, its round top — as Reach has it.
                if (archway)
                {
                    float halfW = n.archWidth * 0.5f, round = Mathf.Min(halfW, n.archHeight);
                    int   steps = Mathf.Max(8, ArchSteps * 2);
                    var   arch  = new List<Vector3> { walk.On(s0 - halfW, side, half, bottomY, out _) };
                    for (int k = 0; k <= steps; k++)
                    {
                        float d = Mathf.Lerp(-halfW, halfW, k / (float)steps);
                        float u = d / halfW;
                        float y = bottomY + n.archHeight - round + round * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));
                        Vector3 p = walk.On(s0 + d, side, half, y, out float topY);
                        if (y > topY) p.y = topY;   // past the top: the wall is open there
                        arch.Add(p);
                    }
                    arch.Add(walk.On(s0 + halfW, side, half, bottomY, out _));
                    lines.Add(arch.ToArray());
                }

                // A porthole: its circle round its centre, up from the base.
                if (porthole)
                {
                    float r = n.portholeRadius, c = bottomY + n.portholeHeight;
                    int   steps = Mathf.Max(16, PortholeSteps * 2);
                    var   circle = new Vector3[steps + 1];
                    for (int k = 0; k <= steps; k++)
                    {
                        float   a = k * Mathf.PI * 2f / steps;
                        float   y = Mathf.Max(bottomY, c + r * Mathf.Sin(a));
                        Vector3 p = walk.On(s0 + r * Mathf.Cos(a), side, half, y, out float topY);
                        if (y > topY) p.y = topY;
                        circle[k] = p;
                    }
                    lines.Add(circle);
                }

                // A Destruction hole: its edge exactly as HoleOf works it out, down from the very top.
                if (damage)
                {
                    var hole = HoleOf(n, s0);
                    var edge = new Vector3[hole.xs.Length];
                    for (int k = 0; k < hole.xs.Length; k++)
                    {
                        Vector3 p = walk.On(hole.middle + hole.xs[k], side, half, 0f, out float topY);
                        p.y = Mathf.Max(bottomY, topY + Mathf.Max(0f, n.lipHeight) - hole.depths[k]);
                        edge[k] = p;
                    }
                    lines.Add(edge);
                }
            }
            break;
        }
        return lines;
    }

    /// <summary>One piece of the centre line, walked by how far along it a point is — for <see cref="FeatureOutlines"/>.</summary>
    sealed class LineWalk
    {
        readonly List<Vector3> _points;
        readonly bool          _loop;
        public readonly float[] along;
        public readonly float   length;

        public LineWalk(List<Vector3> points, bool loop)
        {
            _points = points;
            _loop   = loop;
            int count = points.Count, legs = loop ? count : count - 1;
            along = new float[count + 1];
            for (int i = 0; i < legs; i++)
                along[i + 1] = along[i] + Flat(points[(i + 1) % count] - points[i]).magnitude;
            length = along[legs];
        }

        int Legs => _loop ? _points.Count : _points.Count - 1;

        // Left of leg i, looking along it, flat.
        Vector3 LeftOf(int i)
        {
            int count = _points.Count;
            Vector3 leg = Flat(_points[(i + 1) % count] - _points[i]);
            return leg.sqrMagnitude > 1e-12f ? Vector3.Cross(leg.normalized, Vector3.up) : Vector3.zero;
        }

        /// <summary>
        /// The point <paramref name="s"/> along the piece (round a loop, stopped at an open line's
        /// ends), out on the face to its left (<paramref name="side"/> 1) or right (-1) by
        /// <paramref name="half"/> — mitred where it lands on a corner — at height <paramref name="y"/>;
        /// and the wall's top there.
        /// </summary>
        public Vector3 On(float s, int side, float half, float y, out float topY)
        {
            int legs = Legs;
            s = _loop ? Mathf.Repeat(s, length) : Mathf.Clamp(s, 0f, length);
            int i = 0;
            while (i < legs - 1 && along[i + 1] < s) i++;
            float   span = along[i + 1] - along[i];
            float   t    = span > 1e-9f ? Mathf.Clamp01((s - along[i]) / span) : 0f;
            Vector3 p    = Vector3.Lerp(_points[i], _points[(i + 1) % _points.Count], t);
            topY = p.y;

            Vector3 left = LeftOf(i);
            int other = t <= 1e-4f ? i - 1 : t >= 1f - 1e-4f ? i + 1 : -2;
            if (_loop && other != -2) other = (other + legs) % legs;
            if (other >= 0 && other < legs)
            {
                Vector3 mitre = left + LeftOf(other);
                float   dot   = Vector3.Dot(mitre.normalized, left);
                if (mitre.sqrMagnitude > 1e-12f && dot > 0.2f) left = mitre.normalized / dot;
            }
            return new Vector3(p.x, y, p.z) + left * (side * half);
        }
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                       (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    static void AddPoint(List<Vector3> line, List<int> marks, Vector3 p, int node)
    {
        if (line.Count == 0 || Flat(line[line.Count - 1] - p).sqrMagnitude > 1e-10f)
        {
            line.Add(p);
            marks.Add(node);
        }
        else if (node >= 0)
        {
            marks[marks.Count - 1] = node;
        }
    }

    static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

    /// <summary>
    /// Builds a wall in its own frame, where y = 0 is the rim top the rivers are built from.
    /// <paramref name="bottomY"/> is how far down its sides go; <paramref name="thickness"/> is
    /// across. Tops take the rim colour, sides the outer.
    ///
    /// A node with an archway has an opening cut clean through the wall, centred on it: straight
    /// sides up from the base, a round top. An archway reaching past the top cuts the wall open.
    ///
    /// A node with a porthole has a round hole bored straight across the wall, centred on it, its
    /// centre measured up from the base. Wall stands under it and over it; a porthole reaching
    /// past the base or the top opens the wall there.
    ///
    /// A node with a column has a round column standing on it, from the drop up to its own
    /// height above the wall's top — sides outer, cap rim.
    ///
    /// Given a <paramref name="lip"/>, a square band stands on the wall's top all the way along,
    /// centred, its own thickness across: wider than the wall, it overhangs both sides with an
    /// underside; narrower, the wall's top shows either side of it. It goes round every column as
    /// a ring its Column Ring out from the column's side (none at 0), the lip's own top and underside cut
    /// back where the ring stands. Each node's <see cref="Node.lipHeight"/> should be the lip's
    /// height, so columns and toppers stand on it.
    ///
    /// Comes out in chunks, one mesh each: a chunk holds one node, and ends halfway to the next —
    /// or, where an archway or porthole reaches past halfway, halfway along the wall left standing
    /// between the two, so no opening is cut in two. Two openings running into each other share a
    /// chunk. A chunk holding an archway or porthole has its sides lined across, its whole length,
    /// at the heights of the opening's corners.
    ///
    /// Comes out carrying the river run stone shading — see <see cref="RiverMeshBuilder.ShadeAsStone"/>.
    /// Each part takes the stone type <paramref name="shading"/>'s Walls section gives it; Auto, or
    /// no shading, keeps tops rim and sides outer.
    /// </summary>
    /// <param name="removedSeams">Spots on seam lines to leave undrawn — the Seam Clean Up Tool's.
    /// Each removes the line it lies on, in every chunk that has one there.</param>
    /// <param name="report">When given, filled with every seam line and surface each chunk came
    /// out with, and which spots were found.</param>
    /// <param name="faceGroups">Surfaces treated as one — the Seam Clean Up Tool's face groups.
    /// Every surface in a group takes the group's width, so its seam fades come out even across
    /// all of them, whichever chunk each is in.</param>
    public static List<Mesh> BuildChunks(IList<Node> nodes, bool closed, float thickness, float bottomY,
                                         RiverRunShadingSettings shading = null,
                                         IList<WallSeamSpot> removedSeams = null, SeamReport report = null,
                                         IList<WallFaceGroup> faceGroups = null, WallLip lip = null)
    {
        var   chunks    = new List<Chunk>();
        int   nodeCount = nodes?.Count ?? 0;
        var   nodeChunk = new int[nodeCount];
        for (int i = 0; i < nodeCount; i++) nodeChunk[i] = -1;

        float half = Mathf.Max(0.0005f, thickness * 0.5f);

        StoneFaceKind Choice(System.Func<RiverRunShadingSettings, StoneFaceKind> pick, StoneFaceKind auto)
        {
            var kind = shading != null ? pick(shading) : StoneFaceKind.Auto;
            return kind == StoneFaceKind.Auto ? auto : kind;
        }

        var stone = new PartKinds
        {
            sides       = Choice(s => s.wallSides,       StoneFaceKind.A),
            top         = Choice(s => s.wallTop,         StoneFaceKind.B),
            ends        = Choice(s => s.wallEnds,        StoneFaceKind.A),
            openings    = Choice(s => s.wallOpenings,    StoneFaceKind.A),
            columnSides = Choice(s => s.wallColumnSides, StoneFaceKind.A),
            columnTop   = Choice(s => s.wallColumnTop,   StoneFaceKind.B),
        };
        stone.lipTop       = Choice(s => s.wallLipTop,       stone.top);
        stone.lipSides     = Choice(s => s.wallLipSides,     stone.sides);
        stone.lipUnderside = Choice(s => s.wallLipUnderside, stone.sides);
        stone.portholes          = Choice(s => s.wallPortholes,          stone.openings);
        stone.damageEdge         = Choice(s => s.wallDamageEdge,         stone.openings);
        stone.damageGrid         = Choice(s => s.wallDamageGrid,         StoneFaceKind.D);
        stone.columnLipTop       = Choice(s => s.wallColumnLipTop,       stone.lipTop);
        stone.columnLipSides     = Choice(s => s.wallColumnLipSides,     stone.lipSides);
        stone.columnLipUnderside = Choice(s => s.wallColumnLipUnderside, stone.lipUnderside);
        stone.columnSleeve       = Choice(s => s.wallColumnSleeve,       stone.columnLipSides);

        float lipH    = lip != null ? Mathf.Max(0f, lip.height) : 0f;
        float lipHalf = lip != null ? Mathf.Max(0.0005f, lip.thickness * 0.5f) : half;

        // With a lip, it goes round every column as a ring standing its Column Ring out from it.
        float ringOut = lip != null ? Mathf.Max(0f, lip.columnRing) : 0f;
        bool  hasRing = lipH > Eps && ringOut > Eps;
        bool  sleeve  = hasRing && lip.columnSleeve;
        var rings = new List<LipRing>();
        if (hasRing)
            for (int i = 0; i < nodeCount; i++)
                if (nodes[i].column) rings.Add(RingOf(nodes[i], lipH, ringOut));

        foreach (var (points, nodeAt, loop) in CentreLinesWithNodes(nodes, closed))
        {
            var line = Cuts(points, nodeAt, loop, nodes, bottomY, lipH, out var cutIn, out var cutOut, out var closeAt,
                            out var along, out var added, out var bounds, out var marks, out var holes, out float length);
            if (line.Count < 2) continue;

            // The chunks along this piece, and which one each leg of it falls in. A loop's last
            // chunk runs on round past its start to the first boundary.
            int first  = chunks.Count;
            int count  = loop ? Mathf.Max(1, bounds.Count) : bounds.Count + 1;
            for (int k = 0; k < count; k++) chunks.Add(new Chunk());

            int ChunkOf(float s)
            {
                int passed = 0;
                foreach (float b in bounds) if (b <= s + 2e-5f) passed++;
                if (loop) return first + (passed == 0 ? count - 1 : passed - 1);
                return first + passed;
            }

            int legs     = loop ? line.Count : line.Count - 1;
            var legChunk = new Chunk[legs];
            for (int i = 0; i < legs; i++) legChunk[i] = chunks[ChunkOf(along[i])];

            // Each node in the chunk it stands in, its opening's lines run along the whole chunk.
            foreach (var (node, at) in marks)
            {
                int k = ChunkOf(at);
                nodeChunk[node] = k;
                Rows(nodes[node], bottomY, chunks[k].rows);
            }

            AppendSlab(legChunk, stone, line, added, cutIn, cutOut, closeAt, loop, half, bottomY, lipH, lipHalf, rings);

            // Each hole's grid in the chunk its middle falls in — the chunks end clear of the holes.
            foreach (var hole in holes)
                if (hole.grid)
                    AppendHoleGrid(chunks[ChunkOf(loop ? Mathf.Repeat(hole.middle, length) : hole.middle)],
                                   stone, line, along, loop, length, hole, holes, lipH, bottomY);
        }

        for (int i = 0; i < nodeCount; i++)
        {
            if (!nodes[i].column) continue;
            if (nodeChunk[i] < 0) { nodeChunk[i] = chunks.Count; chunks.Add(new Chunk()); }   // a node standing alone between two gaps
            AppendColumn(chunks[nodeChunk[i]], stone, nodes[i], bottomY);
            if (hasRing) AppendLipRing(chunks[nodeChunk[i]], stone, nodes[i], lipH, ringOut, sleeve, bottomY);
        }

        // Where each removed spot is on the wall as it stands now, and which way its seam runs.
        int spotCount = removedSeams?.Count ?? 0;
        var spotAt    = new (bool ok, Vector3[] points, Vector3 dir)[spotCount];
        for (int i = 0; i < spotCount; i++)
            spotAt[i] = removedSeams[i] != null && Resolve(nodes, closed, bottomY, removedSeams[i], out Vector3[] p, out Vector3 d)
                      ? (true, p, d) : (false, null, Vector3.zero);
        if (report != null) report.found = new bool[spotCount];

        var meshes        = new List<Mesh>(chunks.Count);
        var chunkSurfaces = new List<RiverMeshBuilder.StoneSurfaces>(chunks.Count);
        foreach (var chunk in chunks)
        {
            if (chunk.tris.Count == 0) continue;

            var mesh = new Mesh { name = "Wall" };
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(chunk.verts);
            mesh.SetNormals(chunk.norms);
            mesh.SetTriangles(chunk.tris, 0);
            mesh.RecalculateBounds();

            // Which spots each line of this chunk was removed by, in the order the lines come.
            var removedBy = new List<List<int>>();
            RiverMeshBuilder.StoneSeamLines lines = null;
            if (spotCount > 0 || report != null)
            {
                lines = new RiverMeshBuilder.StoneSeamLines
                {
                    Remove = all =>
                    {
                        var off = new bool[all.Count];
                        for (int j = 0; j < all.Count; j++) removedBy.Add(new List<int>());
                        for (int i = 0; i < spotCount; i++)
                        {
                            if (!spotAt[i].ok) continue;
                            int line = -1;
                            foreach (Vector3 p in spotAt[i].points)
                                if ((line = NearestLine(all, p, spotAt[i].dir)) >= 0) break;
                            if (line < 0) continue;
                            off[line] = true;
                            removedBy[line].Add(i);
                            if (report != null) report.found[i] = true;
                        }
                        return off;
                    },
                };
            }

            // River run stone shading, the waterline placed off the rim top at y = 0.
            int index    = meshes.Count;
            var surfaces = new RiverMeshBuilder.StoneSurfaces();
            meshes.Add(RiverMeshBuilder.ShadeAsStone(mesh, 0f, null, chunk.kinds, chunk.parts, lines, surfaces,
                                                         StoneDesignation.Walls));
            chunkSurfaces.Add(surfaces);

            if (report != null && lines != null)
                for (int j = 0; j < lines.Lines.Count; j++)
                    report.lines.Add(new SeamLine
                    {
                        chunk     = index,
                        points    = lines.Lines[j],
                        removedBy = j < removedBy.Count ? removedBy[j] : new List<int>(),
                    });
        }

        GroupSurfaces(nodes, closed, bottomY, meshes, chunkSurfaces, faceGroups, report);
        EvenJoinFades(meshes, chunkSurfaces);
        return meshes;
    }

    /// <summary>How far apart a line and the one on the other side of a chunk join may lie and still be the same line.</summary>
    const float JoinReach = 0.001f;

    /// <summary>
    /// Makes the line where one chunk meets the next fade the same way to both sides of it. Every
    /// chunk is shaded alone, so each side of a join sizes its fade off its own surface's width,
    /// and a chunk with an opening in it is a narrower surface than the plain chunk beside it — on
    /// World2's long wall most joins faded twice as far one way as the other, some four times.
    ///
    /// Each side keeps every other seam exactly as it was: only its distances to the join line are
    /// scaled, so on the narrower side that one line reaches as far as it does on the wider side.
    /// Runs after the face groups, so it evens out the widths the chunks actually end up with.
    /// A join where the wall turns a corner is left alone — those are two surfaces, each drawing
    /// its own side of the line.
    /// </summary>
    static void EvenJoinFades(List<Mesh> meshes, List<RiverMeshBuilder.StoneSurfaces> chunkSurfaces)
    {
        int chunkCount = meshes.Count;
        if (chunkCount < 2) return;

        var verts = new Vector3[chunkCount][];
        var tris  = new int[chunkCount][];
        var uv2   = new List<Vector4>[chunkCount];
        var lo    = new Vector3[chunkCount];
        var hi    = new Vector3[chunkCount];

        // Every open side of every chunk: where it runs, its face's normal and its surface's
        // width as it stands now (UV2.y, face groups included).
        var sides = new List<(int chunk, int seam, int surface, Vector3 a, Vector3 b, Vector3 n, float width)>();
        var first = new int[chunkCount + 1];
        for (int k = 0; k < chunkCount; k++)
        {
            first[k] = sides.Count;
            var info = chunkSurfaces[k];
            if (info.Slots == null || info.SeamOpenFace == null || info.Surface == null) continue;

            verts[k] = meshes[k].vertices;
            tris[k]  = meshes[k].triangles;
            uv2[k]   = new List<Vector4>();
            meshes[k].GetUVs(2, uv2[k]);
            if (uv2[k].Count != verts[k].Length) continue;

            lo[k] = hi[k] = verts[k].Length > 0 ? verts[k][0] : Vector3.zero;
            foreach (Vector3 v in verts[k]) { lo[k] = Vector3.Min(lo[k], v); hi[k] = Vector3.Max(hi[k], v); }

            for (int s = 0; s < info.SeamOpenFace.Length; s++)
            {
                int f = info.SeamOpenFace[s];
                if (f < 0 || f * 3 + 2 >= tris[k].Length) continue;

                Vector3 p = verts[k][tris[k][f * 3]], q = verts[k][tris[k][f * 3 + 1]], r = verts[k][tris[k][f * 3 + 2]];
                Vector3 n = Vector3.Cross(q - p, r - q);
                if (n.sqrMagnitude < 1e-12f) continue;

                sides.Add((k, s, info.Surface[f], info.SeamFrom[s], info.SeamTo[s], n.normalized,
                           uv2[k][tris[k][f * 3]].y));
            }
        }
        first[chunkCount] = sides.Count;

        // Whether two open sides of different chunks are the one line — lying along each other,
        // overlapping, with the surface running on straight across the join.
        float cosRunsOn = Mathf.Cos(45f * Mathf.Deg2Rad);
        bool SameLine(int i, int j)
        {
            var o = sides[i];
            var p = sides[j];
            if (Vector3.Dot(o.n, p.n) < cosRunsOn) return false;

            Vector3 along = o.b - o.a;
            float   len   = along.magnitude;
            if (len < JoinReach) return false;
            along /= len;

            Vector3 da = p.a - o.a, db = p.b - o.a;
            if ((da - along * Vector3.Dot(da, along)).sqrMagnitude > JoinReach * JoinReach) return false;
            if ((db - along * Vector3.Dot(db, along)).sqrMagnitude > JoinReach * JoinReach) return false;

            float t0 = Vector3.Dot(da, along), t1 = Vector3.Dot(db, along);
            return Mathf.Min(len, Mathf.Max(t0, t1)) - Mathf.Max(0f, Mathf.Min(t0, t1)) > JoinReach;
        }

        // The width each side's join line takes: the wider of the two sides.
        var reach = new Dictionary<(int chunk, int seam), (int surface, float factor)>();
        for (int i = 0; i < sides.Count; i++)
        {
            var   o      = sides[i];
            float shared = o.width;
            for (int k = 0; k < chunkCount; k++)
            {
                if (k == o.chunk || first[k] == first[k + 1]) continue;
                if (!Overlaps(lo[k], hi[k], Vector3.Min(o.a, o.b), Vector3.Max(o.a, o.b), JoinReach)) continue;
                for (int j = first[k]; j < first[k + 1]; j++)
                    if (SameLine(i, j)) shared = Mathf.Max(shared, sides[j].width);
            }
            if (o.width > 0f && shared > o.width * 1.001f)
                reach[(o.chunk, o.seam)] = (o.surface, o.width / shared);
        }
        if (reach.Count == 0) return;

        // The narrower side's distances to its join line, scaled down so that line reaches as far
        // as the wider side's. Only the faces of the surface running up to the join — anything
        // else carrying the line keeps it as it was.
        var uv1 = new List<Vector4>();
        for (int k = 0; k < chunkCount; k++)
        {
            var info = chunkSurfaces[k];
            if (info.Slots == null || tris[k] == null) continue;

            bool changed = false;
            uv1.Clear();
            meshes[k].GetUVs(1, uv1);
            if (uv1.Count != verts[k].Length) continue;

            int faces = Mathf.Min(info.Surface.Length, tris[k].Length / 3);
            for (int f = 0; f < faces; f++)
            for (int slot = 0; slot < 3; slot++)
            {
                int seam = info.Slots[f * 3 + slot];
                if (seam < 0 || !reach.TryGetValue((k, seam), out var by) || info.Surface[f] != by.surface) continue;
                for (int e = 0; e < 3; e++)
                {
                    int     v = tris[k][f * 3 + e];
                    Vector4 d = uv1[v];
                    d[slot] *= by.factor;
                    uv1[v]   = d;
                }
                changed = true;
            }
            if (changed) meshes[k].SetUVs(1, uv1);
        }
    }

    /// <summary>Whether two boxes overlap, each grown by <paramref name="by"/>.</summary>
    static bool Overlaps(Vector3 loA, Vector3 hiA, Vector3 loB, Vector3 hiB, float by) =>
        loA.x - by <= hiB.x && loB.x - by <= hiA.x &&
        loA.y - by <= hiB.y && loB.y - by <= hiA.y &&
        loA.z - by <= hiB.z && loB.z - by <= hiA.z;

    /// <summary>
    /// Gives every surface in a face group the group's width — the widest of them, which is the
    /// width the group has as one surface, since a surface's width is twice the deepest any part
    /// of it lies from a seam — written over UV2.y, so the seam fades come out even across the
    /// lot. Also fills the report's surfaces, for the tool to draw and pick from.
    /// </summary>
    static void GroupSurfaces(IList<Node> nodes, bool closed, float bottomY, List<Mesh> meshes,
                              List<RiverMeshBuilder.StoneSurfaces> chunkSurfaces,
                              IList<WallFaceGroup> faceGroups, SeamReport report)
    {
        int groupCount = faceGroups?.Count ?? 0;
        if (report == null && groupCount == 0) return;

        var tris  = new int[meshes.Count][];
        var verts = new Vector3[meshes.Count][];
        for (int k = 0; k < meshes.Count; k++)
        {
            tris[k]  = meshes[k].triangles;
            verts[k] = meshes[k].vertices;
        }

        // Which group each surface of each chunk is in, and by which of the group's spots.
        var grouped = new Dictionary<(int chunk, int surface), (int group, int spot)>();
        if (report != null) report.groupFound = new bool[groupCount][];

        for (int g = 0; g < groupCount; g++)
        {
            var spots = faceGroups[g]?.surfaces;
            int count = spots?.Count ?? 0;
            if (report != null) report.groupFound[g] = new bool[count];

            for (int i = 0; i < count; i++)
            {
                if (spots[i] == null || !Resolve(nodes, closed, bottomY, spots[i], out Vector3[] at, out Vector3 n)) continue;
                int chunk = -1, face = -1;
                foreach (Vector3 p in at)
                    if (NearestFace(tris, verts, chunkSurfaces, p, n, out chunk, out face)) break;
                if (face < 0) continue;

                var key = (chunk, chunkSurfaces[chunk].Surface[face]);
                if (report != null) report.groupFound[g][i] = true;
                if (!grouped.ContainsKey(key)) grouped.Add(key, (g, i));   // the first group to claim it keeps it
            }
        }

        // Each group's width: the widest surface in it.
        var width = new float[groupCount];
        foreach (var pair in grouped)
        {
            var info = chunkSurfaces[pair.Key.chunk];
            int face = System.Array.IndexOf(info.Surface, pair.Key.surface);
            if (face >= 0) width[pair.Value.group] = Mathf.Max(width[pair.Value.group], info.Width[face]);
        }

        // Written over UV2.y of every face in a group.
        if (grouped.Count > 0)
        {
            var uv2 = new List<Vector4>();
            for (int k = 0; k < meshes.Count; k++)
            {
                var info = chunkSurfaces[k];
                if (info.Surface == null) continue;

                bool changed = false;
                meshes[k].GetUVs(2, uv2);
                if (uv2.Count == 0) continue;
                for (int f = 0; f < info.Surface.Length; f++)
                {
                    if (!grouped.TryGetValue((k, info.Surface[f]), out var by)) continue;
                    for (int e = 0; e < 3; e++)
                    {
                        int     v = tris[k][f * 3 + e];
                        Vector4 d = uv2[v];
                        d.y    = width[by.group];
                        uv2[v] = d;
                    }
                    changed = true;
                }
                if (changed) meshes[k].SetUVs(2, uv2);
            }

            GroupGradients(meshes, tris, verts, chunkSurfaces, grouped, groupCount);
        }

        if (report == null) return;
        report.groupWidth = width;

        // Every surface of every chunk, its faces' corners in the wall's own frame.
        for (int k = 0; k < meshes.Count; k++)
        {
            var info = chunkSurfaces[k];
            if (info.Surface == null) continue;

            var bySurface = new Dictionary<int, SurfacePatch>();
            for (int f = 0; f < info.Surface.Length; f++)
            {
                int s = info.Surface[f];
                if (!bySurface.TryGetValue(s, out var patch))
                {
                    bool inGroup = grouped.TryGetValue((k, s), out var by);
                    patch = new SurfacePatch
                    {
                        chunk   = k,
                        width   = info.Width[f],
                        corners = new List<Vector3>(),
                        group   = inGroup ? by.group : -1,
                        spot    = inGroup ? by.spot  : -1,
                    };
                    bySurface.Add(s, patch);
                    report.surfaces.Add(patch);
                }
                for (int e = 0; e < 3; e++) patch.corners.Add(verts[k][tris[k][f * 3 + e]]);
            }
        }
    }

    /// <summary>
    /// Gives every face in a group where it stands within the GROUP's bounds — x left to right, y
    /// bottom to top, the same two ways the stone gradients run — on UV3, so a gradient runs once
    /// across the whole group rather than across each chunk on its own. Faces in no group are left
    /// zero, and the shader goes on spreading their gradients over their own chunk.
    /// </summary>
    static void GroupGradients(List<Mesh> meshes, int[][] tris, Vector3[][] verts,
                               List<RiverMeshBuilder.StoneSurfaces> chunkSurfaces,
                               Dictionary<(int chunk, int surface), (int group, int spot)> grouped, int groupCount)
    {
        var lo = new Vector2[groupCount];
        var hi = new Vector2[groupCount];
        for (int g = 0; g < groupCount; g++)
        {
            lo[g] = new Vector2(float.MaxValue, float.MaxValue);
            hi[g] = new Vector2(float.MinValue, float.MinValue);
        }

        for (int k = 0; k < meshes.Count; k++)
        {
            var info = chunkSurfaces[k];
            if (info.Surface == null) continue;
            for (int f = 0; f < info.Surface.Length; f++)
            {
                if (!grouped.TryGetValue((k, info.Surface[f]), out var by)) continue;
                for (int e = 0; e < 3; e++)
                {
                    Vector3 v = verts[k][tris[k][f * 3 + e]];
                    lo[by.group] = Vector2.Min(lo[by.group], new Vector2(v.x, v.y));
                    hi[by.group] = Vector2.Max(hi[by.group], new Vector2(v.x, v.y));
                }
            }
        }

        // A group with no extent one way sits in the middle of the gradient that way.
        static float Along(float v, float min, float max) => max - min > 1e-5f ? (v - min) / (max - min) : 0.5f;

        for (int k = 0; k < meshes.Count; k++)
        {
            var info = chunkSurfaces[k];
            if (info.Surface == null) continue;

            List<Vector4> uv3 = null;
            for (int f = 0; f < info.Surface.Length; f++)
            {
                if (!grouped.TryGetValue((k, info.Surface[f]), out var by)) continue;
                if (uv3 == null)
                {
                    uv3 = new List<Vector4>(verts[k].Length);
                    for (int i = 0; i < verts[k].Length; i++) uv3.Add(Vector4.zero);
                }

                int g = by.group;
                for (int e = 0; e < 3; e++)
                {
                    int     i = tris[k][f * 3 + e];
                    Vector3 v = verts[k][i];
                    uv3[i] = new Vector4(Along(v.x, lo[g].x, hi[g].x), Along(v.y, lo[g].y, hi[g].y),
                                         RiverMeshBuilder.GroupGradientMarkZ, RiverMeshBuilder.GroupGradientMarkW);
                }
            }
            if (uv3 != null) meshes[k].SetUVs(3, uv3);
        }
    }

    /// <summary>
    /// The face a spot lies on, across every chunk: the nearest one facing the spot's way, within
    /// a few millimetres.
    /// </summary>
    static bool NearestFace(int[][] tris, Vector3[][] verts, List<RiverMeshBuilder.StoneSurfaces> chunkSurfaces,
                            Vector3 p, Vector3 normal, out int chunk, out int face)
    {
        chunk = face = -1;
        float best = SpotReach;
        for (int k = 0; k < tris.Length; k++)
        {
            if (chunkSurfaces[k].Surface == null) continue;
            for (int f = 0; f * 3 + 2 < tris[k].Length; f++)
            {
                Vector3 a = verts[k][tris[k][f * 3]], b = verts[k][tris[k][f * 3 + 1]], c = verts[k][tris[k][f * 3 + 2]];
                Vector3 n = Vector3.Cross(b - a, c - b);
                if (n.sqrMagnitude < 1e-12f || Vector3.Dot(n.normalized, normal) < SpotFacesSameWay) continue;

                float d = Vector3.Distance(p, ClosestOnTriangle(p, a, b, c));
                if (d >= best) continue;
                best  = d;
                chunk = k;
                face  = f;
            }
        }
        return face >= 0;
    }

    /// <summary>How nearly a face has to look the spot's way to be its face (cosine).</summary>
    const float SpotFacesSameWay = 0.9f;

    /// <summary>The point of triangle abc nearest p.</summary>
    public static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;

        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;

        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));

        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;

        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));

        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f)
            return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));

        float denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    // ─────────────────────────────────────────────
    // SEAM CLEAN UP
    // ─────────────────────────────────────────────
    //
    // A removed seam is remembered as a SPOT on it, said in terms of the wall rather than the
    // mesh — nearest node, how far along the wall from it, how far across, how high — because
    // the mesh is rebuilt from nothing every time, and a node moving drags its spots with it.
    // After a rebuild the spot removes whichever seam line runs through it the same way.

    /// <summary>
    /// Every seam line and surface a wall's chunks came out with, which removed spots and face
    /// group spots were found, and each face group's width.
    /// </summary>
    public class SeamReport
    {
        public readonly List<SeamLine>     lines    = new List<SeamLine>();
        public readonly List<SurfacePatch> surfaces = new List<SurfacePatch>();

        /// <summary>One entry per removed spot: whether it lay on a line in any chunk.</summary>
        public bool[] found = new bool[0];

        /// <summary>Per face group, per spot: whether it lay on a face.</summary>
        public bool[][] groupFound = new bool[0][];

        /// <summary>Per face group: the width every surface in it takes.</summary>
        public float[] groupWidth = new float[0];
    }

    /// <summary>One surface of one chunk: its faces' corners (three a face, wall frame) and the face group it is in.</summary>
    public class SurfacePatch
    {
        public int           chunk;
        public float         width;   // its own width, before any group's
        public List<Vector3> corners;
        public int           group;   // -1 in none
        public int           spot;    // which of the group's spots took it in
    }

    /// <summary>One seam line of one chunk, in the wall's own frame, and the removed spots lying on it.</summary>
    public struct SeamLine
    {
        public int       chunk;
        public Vector3[] points;
        public List<int> removedBy;   // empty while the line is drawn
    }

    /// <summary>How far a spot may lie off a seam line and still be on it — a few millimetres.</summary>
    const float SpotReach = 0.005f;

    /// <summary>How nearly a line has to run the spot's way there to be its seam (cosine).</summary>
    const float SpotRunsSameWay = 0.7f;

    /// <summary>The line nearest the spot that runs the same way through it, or -1 if none is within reach.</summary>
    static int NearestLine(IReadOnlyList<Vector3[]> lines, Vector3 point, Vector3 dir)
    {
        int   best     = -1;
        float bestDist = SpotReach;
        for (int j = 0; j < lines.Count; j++)
        {
            float d = DistanceToLine(lines[j], point, out Vector3 runs);
            if (d > bestDist || Mathf.Abs(Vector3.Dot(runs, dir)) < SpotRunsSameWay) continue;
            best     = j;
            bestDist = d;
        }
        return best;
    }

    /// <summary>How far <paramref name="p"/> lies from a line, and which way the line runs at its nearest point.</summary>
    public static float DistanceToLine(Vector3[] line, Vector3 p, out Vector3 runs)
    {
        float best = float.MaxValue;
        runs = Vector3.right;
        for (int i = 0; i + 1 < line.Length; i++)
        {
            Vector3 a = line[i], ab = line[i + 1] - a;
            float   len2 = ab.sqrMagnitude;
            if (len2 < 1e-12f) continue;
            float   t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
            float   d = Vector3.Distance(a + ab * t, p);
            if (d < best) { best = d; runs = ab.normalized; }
        }
        return best;
    }

    /// <summary>One piece of the wall's centre line, measured: how far along each point is, and where each node falls.</summary>
    class Measured
    {
        public List<Vector3> points;
        public List<int>     nodeAt;
        public bool          loop;
        public float[]       along;   // per point; a loop's extra last entry is its whole length
        public float         length;

        public int Legs => loop ? points.Count : points.Count - 1;
    }

    static List<Measured> MeasuredLines(IList<Node> nodes, bool closed)
    {
        var list = new List<Measured>();
        foreach (var (points, nodeAt, loop) in CentreLinesWithNodes(nodes, closed))
        {
            if (points.Count < 2) continue;
            var m = new Measured { points = points, nodeAt = nodeAt, loop = loop, along = new float[points.Count + 1] };
            for (int i = 0; i < m.Legs; i++)
                m.along[i + 1] = m.along[i] + Flat(points[(i + 1) % points.Count] - points[i]).magnitude;
            m.length = m.along[m.Legs];
            list.Add(m);
        }
        return list;
    }

    /// <summary>
    /// The centre line at <paramref name="s"/> along a piece: the point (y = the wall's top there)
    /// and which way it runs. Past either end of an open piece it carries straight on, so a spot
    /// on an end cap or a column standing out past the end is placed the same way both ways round.
    /// </summary>
    static void At(Measured m, float s, out Vector3 centre, out Vector3 runs)
    {
        if (m.loop && m.length > Eps) s = Mathf.Repeat(s, m.length);

        int leg = 0;
        while (leg < m.Legs - 1 && s > m.along[leg + 1]) leg++;

        Vector3 a   = m.points[leg], b = m.points[(leg + 1) % m.points.Count];
        float   len = m.along[leg + 1] - m.along[leg];
        float   t   = len > Eps ? (s - m.along[leg]) / len : 0f;
        if (m.loop) t = Mathf.Clamp01(t);

        centre = a + (b - a) * t;
        runs   = Flat(b - a);
        runs   = runs.sqrMagnitude > Eps ? runs.normalized : Vector3.right;
    }

    /// <summary>Where <paramref name="p"/> falls along a piece seen from above, carried on past an open piece's ends.</summary>
    static float Project(Measured m, Vector3 p, out float flatDistance)
    {
        flatDistance = float.MaxValue;
        float best = 0f;
        for (int leg = 0; leg < m.Legs; leg++)
        {
            Vector3 a = m.points[leg], ab = Flat(m.points[(leg + 1) % m.points.Count] - a);
            float   len2 = ab.sqrMagnitude;
            if (len2 < 1e-12f) continue;

            float t = Vector3.Dot(Flat(p - a), ab) / len2;
            float lo = !m.loop && leg == 0          ? float.MinValue : 0f;
            float hi = !m.loop && leg == m.Legs - 1 ? float.MaxValue : 1f;
            t = Mathf.Clamp(t, lo, hi);

            float d = Flat(p - (a + ab * t)).magnitude;
            if (d < flatDistance)
            {
                flatDistance = d;
                best         = m.along[leg] + Mathf.Sqrt(len2) * t;
            }
        }
        return best;
    }

    static Vector3 Across(Vector3 runs) => new Vector3(runs.z, 0f, -runs.x);

    /// <summary>
    /// The spot a point on a seam is, on this wall — the point and the way its seam runs in the
    /// wall's own frame (the frame <see cref="BuildChunks"/> builds in). Null for a wall with no
    /// line to measure along.
    /// </summary>
    public static WallSeamSpot SpotAt(IList<Node> nodes, bool closed, float bottomY, Vector3 point, Vector3 dir)
    {
        var lines = MeasuredLines(nodes, closed);

        // The piece the point stands beside, and how far along it.
        Measured on = null;
        float    s  = 0f, nearest = float.MaxValue;
        foreach (var m in lines)
        {
            float at = Project(m, point, out float d);
            if (d < nearest) { nearest = d; on = m; s = at; }
        }

        // A node standing on its own between two gaps — a column with no wall either side — is
        // measured from the node itself, along x.
        int   node   = -1;
        float nodeAt = 0f;
        for (int i = 0; i < (nodes?.Count ?? 0); i++)
        {
            if (!nodes[i].column || OnALine(lines, i)) continue;
            float d = Flat(point - nodes[i].top).magnitude;
            if (d < nearest) { nearest = d; on = null; node = i; }
        }

        Vector3 centre, runs;
        if (on != null)
        {
            // The node nearest along the piece.
            float bestGap = float.MaxValue;
            for (int i = 0; i < on.points.Count; i++)
            {
                if (on.nodeAt[i] < 0) continue;
                float gap = s - on.along[i];
                if (on.loop && on.length > Eps) gap = Mathf.Repeat(gap + on.length * 0.5f, on.length) - on.length * 0.5f;
                if (Mathf.Abs(gap) < Mathf.Abs(bestGap)) { bestGap = gap; node = on.nodeAt[i]; nodeAt = gap; }
            }
            if (node < 0) return null;
            At(on, s, out centre, out runs);
        }
        else if (node >= 0)
        {
            centre = nodes[node].top;
            runs   = Vector3.right;
            nodeAt = point.x - centre.x;
        }
        else return null;

        Vector3 across = Across(runs);
        float   top    = centre.y;
        bool    fromTop = top - point.y < point.y - bottomY;
        return new WallSeamSpot
        {
            node      = node,
            along     = nodeAt,
            across    = Vector3.Dot(point - centre, across),
            fromTop      = fromTop,
            height       = fromTop ? top - point.y : point.y - bottomY,
            measuredBoth = true,
            otherHeight  = fromTop ? point.y - bottomY : top - point.y,
            direction = new Vector3(Vector3.Dot(dir, runs), dir.y, Vector3.Dot(dir, across)).normalized,
        };
    }

    static bool OnALine(List<Measured> lines, int node)
    {
        foreach (var m in lines) if (m.nodeAt.Contains(node)) return true;
        return false;
    }

    /// <summary>
    /// Where a spot is on the wall as it stands now, and which way its seam runs. False if its
    /// node is gone. <paramref name="points"/> is where to look, in order: at its height measured
    /// the way it was taken, then — for a spot that carries both — measured the other way.
    /// </summary>
    public static bool Resolve(IList<Node> nodes, bool closed, float bottomY, WallSeamSpot spot,
                               out Vector3[] points, out Vector3 dir)
    {
        points = new Vector3[0];
        dir    = Vector3.zero;
        if (spot == null || nodes == null || spot.node < 0 || spot.node >= nodes.Count) return false;

        Vector3 centre, runs;
        Measured on = null;
        float    s  = 0f;
        foreach (var m in MeasuredLines(nodes, closed))
        {
            int i = m.nodeAt.IndexOf(spot.node);
            if (i < 0) continue;
            on = m;
            s  = m.along[i] + spot.along;
            break;
        }

        if (on != null)
        {
            At(on, s, out centre, out runs);
        }
        else
        {
            centre = nodes[spot.node].top + Vector3.right * spot.along;
            centre.y = nodes[spot.node].top.y;
            runs   = Vector3.right;
        }

        Vector3 across = Across(runs);
        Vector3 point  = centre + across * spot.across;
        point.y = spot.fromTop ? centre.y - spot.height : bottomY + spot.height;

        if (spot.measuredBoth)
        {
            Vector3 other = point;
            other.y = spot.fromTop ? bottomY + spot.otherHeight : centre.y - spot.otherHeight;
            points  = new[] { point, other };
        }
        else points = new[] { point };

        dir = (runs * spot.direction.x + Vector3.up * spot.direction.y + across * spot.direction.z).normalized;
        return true;
    }

    /// <summary>One chunk of the wall as it is built, and the heights its sides are lined across at.</summary>
    class Chunk
    {
        public readonly List<Vector3> verts = new List<Vector3>();
        public readonly List<Vector3> norms = new List<Vector3>();
        public readonly List<int>     tris  = new List<int>();
        public readonly List<float>   kinds = new List<float>();
        public readonly List<int>     parts = new List<int>();
        public readonly List<float>   rows  = new List<float>();   // low to high
    }

    /// <summary>
    /// Adds the heights of a node's openings' corners to <paramref name="rows"/>, kept low to
    /// high: across an archway's round top at every step, and round a porthole's circle.
    /// </summary>
    static void Rows(Node node, float bottomY, List<float> rows)
    {
        void Row(float y)
        {
            foreach (float r in rows) if (Mathf.Abs(r - y) < RowSnap) return;
            rows.Add(y);
        }

        if (node.archway && node.archWidth * 0.5f > 1e-4f && node.archHeight > 0f)
        {
            float halfW = node.archWidth * 0.5f;
            float round = Mathf.Min(halfW, node.archHeight);
            for (int step = 0; step <= ArchSteps / 2; step++)
            {
                float u = Mathf.Lerp(-1f, 1f, step / (float)ArchSteps);
                Row(bottomY + node.archHeight - round + round * Mathf.Sqrt(Mathf.Max(0f, 1f - u * u)));
            }
        }

        if (node.porthole && node.portholeRadius > 1e-4f)
        {
            float c = bottomY + node.portholeHeight;
            for (int step = 0; step <= PortholeSteps / 2; step++)
            {
                float h = node.portholeRadius * Mathf.Sin(Mathf.PI * step / PortholeSteps);
                Row(c - h);
                Row(c + h);
            }
        }

        rows.Sort();
    }

    /// <summary>The stone type each part of the wall is tagged with.</summary>
    struct PartKinds
    {
        public StoneFaceKind sides, top, ends, openings, columnSides, columnTop;
        public StoneFaceKind lipTop, lipSides, lipUnderside;
        public StoneFaceKind portholes;
        public StoneFaceKind damageEdge, damageGrid;
        public StoneFaceKind columnLipTop, columnLipSides, columnLipUnderside;
        public StoneFaceKind columnSleeve;
    }

    /// <summary>An archway or a porthole, placed along one piece of the wall — or every Destruction hole on it.</summary>
    struct Cut
    {
        public bool  porthole; // a round hole with wall under it; else an archway up from the base
        public bool  damage;   // the piece's Destruction holes, all as one cut — each reaches the top
        public float at;       // how far along the piece its node is
        public float halfW;    // half its width along the wall — a porthole's radius
        public float round;    // archway: how tall its round top is
        public float height;   // archway: base to the top of the round. porthole: base to its centre
        public float topY;     // the wall's top at its node
    }

    /// <summary>How far one cut reaches at one point: from <c>lo</c> up to <c>hi</c>, where <c>on</c>.</summary>
    struct Open
    {
        public bool  on;
        public float lo, hi;
        public bool  porthole;   // the cut reaching here is a porthole, not an archway
        public bool  damage;     // the Destruction holes' cut, which carries lo — the hole's edge — even where off
    }

    /// <summary>
    /// One Destruction hole along a piece: its edge from one side of its top to the other, as
    /// <c>xs</c> along the wall from its middle (always rising) and <c>depths</c> down from the very top.
    /// </summary>
    class Hole
    {
        public float   middle;   // how far along the piece the hole's middle is
        public float[] xs, depths;

        // Hole Grid: square bars reaching out of the edge into the hole.
        public bool  grid;
        public float gridSpacing, gridThickness, gridReach, gridUneven;
    }

    const float Eps = 1e-6f;

    /// <summary>
    /// How close a corner of a side has to be to a row to count as standing on it. The rows and
    /// the openings' outlines work the same heights out by different sums, so they disagree by a
    /// few hundredths of a millimetre; cutting across at the row then left a sliver beside the
    /// corner, which the stone shading's millimetre weld closed into a seam the size of a point.
    /// A millimetre, the same as that weld.
    /// </summary>
    const float RowSnap = 1e-3f;

    /// <summary>
    /// The piece's centre line with extra points wherever a cut needs them — an archway's two
    /// sides and across its round top, round a porthole's circle and where it crosses the base
    /// or the top — and how far each cut reaches at each point: once looking back along the line
    /// (<paramref name="cutIn"/>) and once looking on (<paramref name="cutOut"/>). The two differ
    /// only at an archway's straight side. Every point carries every cut, ordered low to high up
    /// the wall; <paramref name="closeAt"/> is the height each cut closes to where it doesn't reach.
    ///
    /// Every Destruction hole on the piece comes as one cut, last: it reaches past the top. Its
    /// edge is measured down from the very top — <paramref name="lipH"/> over the wall's — so it
    /// carries the edge's height at every point, even where the hole is only into the lip.
    ///
    /// Also hands back how far along the piece each point is (<paramref name="alongOut"/>), where
    /// one chunk ends and the next begins (<paramref name="bounds"/>, low to high, each with a
    /// point of its own on the line), and how far along each node stands (<paramref name="marks"/>).
    /// </summary>
    static List<Vector3> Cuts(List<Vector3> line, List<int> nodeAt, bool loop, IList<Node> nodes,
                              float bottomY, float lipH, out Open[][] cutIn, out Open[][] cutOut, out float[] closeAt,
                              out List<float> alongOut, out List<bool> addedOut, out List<float> bounds,
                              out List<(int node, float at)> marks, out List<Hole> holesOut, out float lengthOut)
    {
        int count = line.Count;

        // How far along the piece each point is — a loop's last entry is its whole length.
        var along = new float[count + 1];
        int legs  = loop ? count : count - 1;
        for (int i = 0; i < legs; i++)
            along[i + 1] = along[i] + Flat(line[(i + 1) % count] - line[i]).magnitude;
        float length = along[legs];

        var cuts  = new List<Cut>();
        var holes = new List<Hole>();
        holesOut  = holes;
        lengthOut = length;
        marks = new List<(int, float)>();
        var reach = new List<float>();   // how far each node's openings reach either side of it
        for (int i = 0; i < count; i++)
        {
            int k = nodeAt[i];
            if (k < 0) continue;
            var node = nodes[k];
            marks.Add((k, along[i]));
            float widest = 0f;

            if (node.archway)
            {
                float halfW  = node.archWidth * 0.5f;
                float height = node.archHeight;
                if (halfW > 1e-4f && height > 0f)
                {
                    cuts.Add(new Cut { at = along[i], halfW = halfW, round = Mathf.Min(halfW, height),
                                       height = height, topY = node.top.y });
                    widest = Mathf.Max(widest, halfW);
                }
            }

            if (node.porthole && node.portholeRadius > 1e-4f)
            {
                cuts.Add(new Cut { porthole = true, at = along[i], halfW = node.portholeRadius,
                                   height = node.portholeHeight, topY = node.top.y });
                widest = Mathf.Max(widest, node.portholeRadius);
            }

            if (node.destruction && node.holeWidth * 0.5f > 1e-4f && node.holeHeight > 0f)
            {
                var hole = HoleOf(node, along[i]);
                holes.Add(hole);
                widest = Mathf.Max(widest, Mathf.Abs(node.holeOffset) +
                                           Mathf.Max(-hole.xs[0], hole.xs[hole.xs.Length - 1]));
            }
            reach.Add(widest);
        }
        if (holes.Count > 0) cuts.Add(new Cut { damage = true });

        // Low to high: archways first (they stand on the base), portholes by their centres, the
        // Destruction holes last.
        cuts.Sort((x, y) => CloseAt(x, bottomY).CompareTo(CloseAt(y, bottomY)));
        closeAt = new float[cuts.Count];
        for (int k = 0; k < cuts.Count; k++) closeAt[k] = CloseAt(cuts[k], bottomY);

        // Where one chunk ends and the next begins: halfway along the wall left standing between
        // two nodes' openings — halfway between the nodes, where neither has one. None where the
        // openings run into each other.
        bounds = new List<float>();
        int pairs = loop ? marks.Count : marks.Count - 1;
        for (int m = 0; m < pairs && length > 0f; m++)
        {
            int   next = (m + 1) % marks.Count;
            float from = marks[m].at + reach[m];
            float to   = marks[next].at - reach[next];
            if (next <= m) to += length;   // round past a loop's start
            if (to - from <= 1e-4f) continue;
            float b = (from + to) * 0.5f;
            bounds.Add(loop ? Mathf.Repeat(b, length) : b);
        }
        bounds.Sort();

        if (length <= 0f)
        {
            cutIn = cutOut = new Open[count][];
            for (int i = 0; i < count; i++) cutIn[i] = new Open[cuts.Count];
            alongOut = new List<float>(along);
            addedOut = new List<bool>(new bool[count]);
            return line;
        }

        // Where the extra points go, and which are steps along a Destruction hole's edge.
        var extra = new List<(float s, bool hole)>();
        void Extra(float s, bool hole = false)
        {
            if (loop) s = Mathf.Repeat(s, length);
            else if (s < 0f || s > length) return;
            extra.Add((s, hole));
        }
        foreach (var cut in cuts)
        {
            if (cut.damage)
            {
                // Every step along each hole's edge.
                foreach (var hole in holes)
                    foreach (float x in hole.xs) Extra(hole.middle + x, true);
                continue;
            }

            if (!cut.porthole)
            {
                // The two sides, and evenly across the round.
                for (int step = 0; step <= ArchSteps; step++)
                    Extra(cut.at + Mathf.Lerp(-cut.halfW, cut.halfW, step / (float)ArchSteps));
                continue;
            }

            // Evenly round the circle, and where it crosses the base or the top — so no stretch
            // has wall standing over the hole at one end and none at the other.
            float r = cut.halfW, c = bottomY + cut.height;
            for (int step = 0; step <= PortholeSteps; step++)
                Extra(cut.at - r * Mathf.Cos(Mathf.PI * step / PortholeSteps));
            foreach (float y in new[] { bottomY, cut.topY })
            {
                float dy = Mathf.Abs(y - c);
                if (dy >= r) continue;
                float dx = Mathf.Sqrt(r * r - dy * dy);
                Extra(cut.at - dx);
                Extra(cut.at + dx);
            }
        }
        foreach (float b in bounds) Extra(b);   // every chunk ends on a point of its own
        extra.Sort((x, y) => x.s.CompareTo(y.s));

        // The original points and the extra ones, merged in order along the piece.
        var outLine  = new List<Vector3>(count + extra.Count);
        var outAlong = new List<float>(count + extra.Count);
        var outAdded = new List<bool>(count + extra.Count);   // whether each point is one of the extra ones
        var outHole  = new List<bool>(count + extra.Count);   // whether it is only a step along a hole's edge

        void Add(Vector3 p, float s, bool isExtra, bool isHole)
        {
            if (outAlong.Count > 0 && s - outAlong[outAlong.Count - 1] < 1e-5f)
            {
                // A point in the same place as one the wall needs keeps it: an original its
                // corner, an opening its side.
                if (!isExtra) outAdded[outAdded.Count - 1] = false;
                if (!isHole)  outHole[outHole.Count - 1]   = false;
                return;
            }
            outLine.Add(p);
            outAlong.Add(s);
            outAdded.Add(isExtra);
            outHole.Add(isHole);
        }

        int e = 0;
        for (int i = 0; i < count; i++)
        {
            Add(line[i], along[i], false, false);
            if (i >= legs) break;
            while (e < extra.Count && extra[e].s <= along[i]) e++;
            for (; e < extra.Count && extra[e].s < along[i + 1]; e++)
            {
                float t = (extra[e].s - along[i]) / Mathf.Max(along[i + 1] - along[i], 1e-9f);
                Add(Vector3.Lerp(line[i], line[(i + 1) % count], t), extra[e].s, true, extra[e].hole);
            }
        }

        // A loop's last point must not sit on top of its first.
        if (loop && outLine.Count > 2 && length - outAlong[outAlong.Count - 1] < 1e-5f)
        {
            outLine.RemoveAt(outLine.Count - 1);
            outAlong.RemoveAt(outAlong.Count - 1);
            outAdded.RemoveAt(outAdded.Count - 1);
            outHole.RemoveAt(outHole.Count - 1);
        }

        // How far down from the very top the holes reach at each point.
        List<float> depths = null;
        if (holes.Count > 0) depths = HolePoints(outLine, outAlong, outAdded, outHole, loop, length, holes, lipH, bottomY);

        int outCount = outLine.Count;
        cutIn  = new Open[outCount][];
        cutOut = new Open[outCount][];
        for (int i = 0; i < outCount; i++)
        {
            cutIn[i]  = new Open[cuts.Count];
            cutOut[i] = new Open[cuts.Count];
            for (int k = 0; k < cuts.Count; k++)
            {
                if (cuts[k].damage)
                {
                    cutIn[i][k] = cutOut[i][k] = Bite(depths[i], outLine[i].y, lipH);
                    continue;
                }
                cutIn[i][k]  = Reach(cuts[k], outAlong[i], -1, length, loop, bottomY);
                cutOut[i][k] = Reach(cuts[k], outAlong[i], +1, length, loop, bottomY);
            }
        }
        alongOut = outAlong;
        addedOut = outAdded;
        return outLine;
    }

    // Where a cut sits in the low-to-high order, and the height it closes to where it doesn't reach.
    // The Destruction holes close to past the top: where they don't reach, the wall stands to its top.
    static float CloseAt(Cut cut, float bottomY) =>
        cut.damage ? float.MaxValue : cut.porthole ? bottomY + cut.height : bottomY;

    /// <summary>
    /// A Destruction hole's edge, from one side of its top round to the other, centred on its
    /// node's place along the piece plus Hole Offset. A plain half round Hole Width across and
    /// Hole Height deep, its top corners curved away by Hole Corner Curve; then Hole Edge
    /// Complexity spikes of wall spaced evenly along that whole edge, corners included, each
    /// pointing out from the edge into the hole — tilted back toward straight up only as far as
    /// it needs so the wall is never left overhanging. Its steps stand at least
    /// <see cref="HoleMinStep"/> apart along the wall.
    /// </summary>
    static Hole HoleOf(Node node, float at)
    {
        float halfW = node.holeWidth * 0.5f;

        // The plain edge: half round from the left of the top to the right, x along the wall, y down.
        var plain = new List<Vector2>(HoleSteps + 1 + 2 * CornerSteps);
        for (int k = 0; k <= HoleSteps; k++)
        {
            float theta = Mathf.PI * (1f - k / (float)HoleSteps);
            float down  = k == 0 || k == HoleSteps ? 0f : Mathf.Max(0f, node.holeHeight * Mathf.Sin(theta));
            plain.Add(new Vector2(halfW * Mathf.Cos(theta), down));
        }

        // Hole Corner Curve: each top corner curved away, the left one by mirroring.
        float curve = Mathf.Clamp01(node.holeCornerCurve);
        if (curve > 0f && plain.Count > 2)
        {
            Corner(node, curve, plain);
            Mirror(plain);
            Corner(node, curve, plain);
            Mirror(plain);
        }

        var edge = Spikes(node, EvenlyAlong(plain, Mathf.Max(HoleSteps * 2, node.holeEdgeComplexity * SpikeSteps)));

        // Where a leaning spike's edge doubles back, the wall stands solid under its highest part:
        // read off at each of the edge's places along the wall, in order, each step clear of the
        // one before — the far side of the top always kept, standing in for a step too close to it.
        float start = edge[0].x, finish = edge[edge.Count - 1].x;
        var places = new List<float>(edge.Count);
        foreach (var p in edge) places.Add(Mathf.Clamp(p.x, start, finish));
        places.Sort();

        var xs     = new List<float>(edge.Count);
        var depths = new List<float>(edge.Count);
        for (int k = 0; k < places.Count; k++)
        {
            bool  last = k == places.Count - 1;
            float x    = places[k];
            if (xs.Count > 0 && x < xs[xs.Count - 1] + HoleMinStep)
            {
                if (!last) continue;
                if (xs.Count > 1) { xs.RemoveAt(xs.Count - 1); depths.RemoveAt(depths.Count - 1); }
                x = Mathf.Max(x, xs[xs.Count - 1] + HoleMinStep);
            }
            xs.Add(x);
            depths.Add(k == 0 || last ? 0f : Mathf.Max(0f, HighestAt(edge, x)));
        }

        return new Hole
        {
            middle = at + node.holeOffset, xs = xs.ToArray(), depths = depths.ToArray(),
            grid          = node.holeGrid && node.holeGridSpacing > 1e-4f && node.holeGridThickness > 1e-5f &&
                            node.holeGridReach > 0f,
            gridSpacing   = node.holeGridSpacing,
            gridThickness = node.holeGridThickness,
            gridReach     = node.holeGridReach,
            gridUneven    = Mathf.Clamp01(node.holeGridReachUnevenness),
        };
    }

    static int CornerSteps => GeneratedMeshComplexity.Current.WallHoleCornerSteps;   // was 32

    /// <summary>Points along a spike — enough that its two sides and tip keep their shape (was 16).</summary>
    static int SpikeSteps => GeneratedMeshComplexity.Current.WallHoleSpikeSteps;

    /// <summary>
    /// Curves the plain edge's right-hand top corner away: from where the edge is Hole Corner
    /// Curve of Hole Height down, round past the corner to Hole Corner Curve of Hole Width out
    /// along the top, meeting the top flat.
    /// </summary>
    static void Corner(Node node, float curve, List<Vector2> edge)
    {
        int last = edge.Count - 1;

        // Where the curve leaves the edge: the first point in from the corner that far down.
        float want = curve * node.holeHeight;
        int   from = -1, deepest = 0;
        for (int k = last - 1; k > 0 && from < 0; k--)
            if (edge[k].y >= want) from = k;
        for (int k = 1; k < last; k++) if (edge[k].y > edge[deepest].y) deepest = k;
        if (from < 0) from = deepest;

        Vector2 p0 = edge[from];
        Vector2 p1 = new Vector2(edge[last].x, 0f);
        Vector2 p2 = new Vector2(edge[last].x + curve * node.holeWidth, 0f);
        edge.RemoveRange(from + 1, last - from);
        for (int k = 1; k <= CornerSteps; k++)
        {
            Vector2 p = Bezier(p0, p1, p2, k / (float)CornerSteps);
            if (k == CornerSteps) p.y = 0f;
            edge.Add(p);
        }
    }

    // Flips the edge left for right, still running left to right.
    static void Mirror(List<Vector2> edge)
    {
        for (int k = 0; k < edge.Count; k++) edge[k] = new Vector2(-edge[k].x, edge[k].y);
        edge.Reverse();
    }

    /// <summary>The edge again as <paramref name="pieces"/> equal lengths along it, its two ends exactly kept.</summary>
    static List<Vector2> EvenlyAlong(List<Vector2> edge, int pieces)
    {
        var sum = new float[edge.Count];
        for (int k = 1; k < edge.Count; k++) sum[k] = sum[k - 1] + Vector2.Distance(edge[k - 1], edge[k]);
        float length = sum[edge.Count - 1];

        var even = new List<Vector2>(pieces + 1) { edge[0] };
        int seg = 0;
        for (int k = 1; k < pieces; k++)
        {
            float s = length * k / pieces;
            while (seg < edge.Count - 2 && sum[seg + 1] < s) seg++;
            float t = (s - sum[seg]) / Mathf.Max(sum[seg + 1] - sum[seg], 1e-9f);
            even.Add(Vector2.Lerp(edge[seg], edge[seg + 1], Mathf.Clamp01(t)));
        }
        even.Add(edge[edge.Count - 1]);
        return even;
    }

    /// <summary>
    /// Hole Edge Complexity spikes of wall along the evenly spaced edge, each pushed out from it
    /// into the hole: as tall as it is wide at full Hole Edge Depth, differing in spacing, tip
    /// and length by Hole Edge Unevenness, sharp points at Hole Edge Roundness 0 and smooth waves
    /// at 1. The wall stands solid under a spike leaning out over the hole, so it never overhangs.
    /// </summary>
    static List<Vector2> Spikes(Node node, List<Vector2> edge)
    {
        int   count  = Mathf.Max(0, node.holeEdgeComplexity);
        float depth  = Mathf.Clamp01(node.holeEdgeDepth);
        float uneven = Mathf.Clamp01(node.holeEdgeUnevenness);
        float round  = Mathf.Clamp01(node.holeEdgeRoundness);
        int   n      = edge.Count;
        if (count == 0 || depth <= 0f || n < 3) return edge;

        // Into the hole, square to the edge (y is down, so the hole lies on the edge's -y side at its bottom).
        var into = new Vector2[n];
        for (int k = 0; k < n; k++)
        {
            Vector2 t = edge[Mathf.Min(k + 1, n - 1)] - edge[Mathf.Max(k - 1, 0)];
            into[k] = new Vector2(t.y, -t.x).normalized;
        }

        // Each spike's share of the edge (by point index, the points being evenly spaced) and its tip.
        float spacing  = (n - 1) / (float)count;
        float perPoint = EdgeLength(edge) / (n - 1);
        var bounds = new float[count + 1];
        for (int i = 0; i <= count; i++)
            bounds[i] = i == 0 ? 0f : i == count ? n - 1 :
                        (i + (Hash(i, 1) - 0.5f) * 0.8f * uneven) * spacing;

        var spiked = new List<Vector2>(edge);
        for (int i = 0; i < count; i++)
        {
            float a = bounds[i], b = bounds[i + 1];
            if (b - a < 1f) continue;
            float tip    = a + (0.5f + (Hash(i, 2) - 0.5f) * 0.6f * uneven) * (b - a);
            float height = depth * (b - a) * perPoint * (1f - uneven * 0.75f * Hash(i, 3));

            int first = Mathf.CeilToInt(a), end = Mathf.Min(Mathf.FloorToInt(b), n - 1);
            for (int k = first; k <= end; k++)
            {
                // 0 at the spike's two ends, 1 at its tip: straight sides, or a smooth wave with Roundness.
                float u = k <= tip ? (k - a) / Mathf.Max(tip - a, 1e-6f) : (b - k) / Mathf.Max(b - tip, 1e-6f);
                u = Mathf.Clamp01(u);
                float shape = Mathf.Lerp(u, 0.5f - 0.5f * Mathf.Cos(Mathf.PI * u), round);
                spiked[k] = edge[k] + into[k] * (height * shape);
            }
        }
        return spiked;
    }

    // How far down the edge's highest crossing of place `x` along the wall is (y is down).
    static float HighestAt(List<Vector2> edge, float x)
    {
        float best = float.MaxValue;
        for (int k = 1; k < edge.Count; k++)
        {
            Vector2 a = edge[k - 1], b = edge[k];
            if (x < Mathf.Min(a.x, b.x) || x > Mathf.Max(a.x, b.x)) continue;
            float y = Mathf.Abs(b.x - a.x) < 1e-9f ? Mathf.Min(a.y, b.y)
                                                   : Mathf.Lerp(a.y, b.y, (x - a.x) / (b.x - a.x));
            best = Mathf.Min(best, y);
        }
        return best == float.MaxValue ? 0f : best;
    }

    static float EdgeLength(List<Vector2> edge)
    {
        float length = 0f;
        for (int k = 1; k < edge.Count; k++) length += Vector2.Distance(edge[k - 1], edge[k]);
        return length;
    }

    static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t) =>
        (1f - t) * (1f - t) * a + 2f * t * (1f - t) * b + t * t * c;

    // A fixed number in [0, 1) for shape `i` — the same every build, the same as the orb's.
    static float Hash(int i, int salt)
    {
        float x = Mathf.Sin(i * 12.9898f + salt * 78.233f) * 43758.5453f;
        return x - Mathf.Floor(x);
    }

    /// <summary>How far down from the very top the Destruction holes reach at <paramref name="s"/> — the deepest of them; 0 where none.</summary>
    static float HoleDepthAt(List<Hole> holes, float s, float length, bool loop)
    {
        float most = 0f;
        foreach (var hole in holes)
        {
            float d = s - hole.middle;
            if (loop) d = Mathf.Repeat(d + length * 0.5f, length) - length * 0.5f;
            var xs = hole.xs;
            if (d <= xs[0] || d >= xs[xs.Length - 1]) continue;

            int k = 0;
            while (k < xs.Length - 2 && xs[k + 1] <= d) k++;
            float t = (d - xs[k]) / Mathf.Max(xs[k + 1] - xs[k], 1e-9f);
            most = Mathf.Max(most, Mathf.Lerp(hole.depths[k], hole.depths[k + 1], t));
        }
        return most;
    }

    /// <summary>
    /// A hole's Hole Grid: square bars on the wall's centre line, Grid Spacing apart — columns out
    /// from the hole's middle along the wall, rows down from the very top over its middle. A column
    /// comes up out of the hole's edge, a row in from its side, each with a bar's thickness buried
    /// in the wall, and reaches Grid Reach into the hole, less by up to Grid Reach Unevenness bar
    /// to bar. A row whose two reaches meet runs right across. Low poly: four flat sides and a cap
    /// on the tip, none on the buried end. A row is straight from column to column, so it follows
    /// a curved wall at the grid's spacing.
    /// </summary>
    static void AppendHoleGrid(Chunk c, PartKinds stone, List<Vector3> line, List<float> along, bool loop,
                               float length, Hole hole, List<Hole> holes, float lipH, float bottomY)
    {
        int count = line.Count;
        if (length <= 0f || count < 2 || hole.xs.Length < 2) return;

        float spacing = hole.gridSpacing;
        float h       = hole.gridThickness * 0.5f;
        float bury    = hole.gridThickness;
        var   xs      = hole.xs;
        int   n       = xs.Length;

        // The centre line d along from the hole's middle — its top, and which way it runs there.
        Vector3 At(float d, out Vector3 runs)
        {
            float s = hole.middle + d;
            s = loop ? Mathf.Repeat(s, length) : Mathf.Clamp(s, 0f, along[count - 1]);
            int legs = loop ? count : count - 1;
            int i = 0;
            while (i < legs - 1 && along[i + 1] <= s) i++;
            int   j   = (i + 1) % count;
            float end = j == 0 ? length : along[j];
            float t   = Mathf.Clamp01((s - along[i]) / Mathf.Max(end - along[i], 1e-9f));
            runs = Flat(line[j] - line[i]).normalized;
            return Vector3.Lerp(line[i], line[j], t);
        }

        // The very top at d, and the edge under it: the deepest of the holes there, never under the base.
        float TopAt(float d)  => At(d, out _).y + lipH;
        float EdgeAt(float d) => Mathf.Max(bottomY, TopAt(d) - HoleDepthAt(holes, hole.middle + d, length, loop));
        float Reach(int bar, int salt) => hole.gridReach * (1f - hole.gridUneven * Hash(bar, salt));

        // The edge at every step of the hole: how low it gets, and where each row crosses it.
        var edges = new float[n];
        float lowest = float.MaxValue;
        for (int k = 0; k < n; k++) { edges[k] = EdgeAt(xs[k]); lowest = Mathf.Min(lowest, edges[k]); }
        float top = TopAt(0f);

        // No more than MaxGridBars: the spacing widens until a column across the hole's width and
        // a row in from each side down its height fit — and the bars stop there whatever happens.
        spacing  = Mathf.Max(spacing, ((xs[n - 1] - xs[0]) + 2f * Mathf.Max(0f, top - lowest)) / MaxGridBars);
        int bars = 0;

        // Rows, in from the sides — each one's stretch in the hole kept (x: height, y to z: along
        // the wall) for the columns to hang from.
        var spans = new List<Vector3>();

        // A row from d0 to d1 at height y, straight from column to column, capped where it ends in the hole.
        // A column's stop is only kept where the wall bends there — a straight wall's row is one bar.
        void Row(float d0, float d1, float y, bool cap0, bool cap1)
        {
            var stops = new List<float> { d0 };
            for (int k = Mathf.FloorToInt(d0 / spacing) + 1; k * spacing < d1 - h; k++)
                if (k * spacing > d0 + h) stops.Add(k * spacing);
            stops.Add(d1);

            for (int m = stops.Count - 2; m > 0; m--)
            {
                Vector3 p = Flat(At(stops[m], out _));
                Vector3 a = Flat(At(stops[m - 1], out _)), b = Flat(At(stops[m + 1], out _));
                Vector3 chord = b - a;
                float   off   = chord.sqrMagnitude > 1e-12f ? Vector3.Cross(chord.normalized, p - a).magnitude : 0f;
                if (off < h * 0.25f) stops.RemoveAt(m);
            }

            for (int m = 0; m + 1 < stops.Count; m++)
            {
                Vector3 a = At(stops[m], out _), b = At(stops[m + 1], out _);
                a.y = b.y = y;
                Vector3 dir = Flat(b - a);
                if (dir.sqrMagnitude < 1e-12f) continue;
                dir.Normalize();

                // Joins run past each other by half a bar, so a bend leaves no gap.
                bool first = m == 0, last = m + 2 == stops.Count;
                if (!first) a -= dir * h;
                if (!last)  b += dir * h;
                Bar(c, a, b, Vector3.up, Left(dir), h, first && cap0, last && cap1);
            }
        }

        for (int j = 1; bars < MaxGridBars; j++)
        {
            float y = top - j * spacing;
            if (y <= lowest || y <= bottomY + bury) break;

            // Each stretch of the row inside the hole, where the edge is under it.
            float from = edges[0] < y ? xs[0] : float.NaN;
            for (int k = 0; k + 1 < n; k++)
            {
                float fa = edges[k] - y, fb = edges[k + 1] - y;
                bool  inA = fa < 0f, inB = fb < 0f;
                if (inA == inB) continue;
                float x = Mathf.Lerp(xs[k], xs[k + 1], fa / (fa - fb));
                if (inB) { from = x; continue; }
                if (!float.IsNaN(from)) Stretch(from, x, j);
                from = float.NaN;
            }
            if (!float.IsNaN(from)) Stretch(from, xs[n - 1], j);

            void Stretch(float a, float b, int row)
            {
                if (b - a <= h * 2f || bars >= MaxGridBars) return;
                float rL = Reach(row * 2, 37), rR = Reach(row * 2 + 1, 37);
                if (rL + rR >= b - a)
                {
                    Row(a - bury, b + bury, y, false, false); bars++;
                    spans.Add(new Vector3(y, a, b));
                    return;
                }
                if (rL > h) { Row(a - bury, a + rL, y, false, true); bars++; spans.Add(new Vector3(y, a, a + rL)); }
                if (rR > h && bars < MaxGridBars) { Row(b - rR, b + bury, y, true, false); bars++; spans.Add(new Vector3(y, b - rR, b)); }
            }
        }

        // Columns: up out of the edge, and on down from every row crossing them — broken in places,
        // a short end left hanging under the row where one breaks, a longer one under the lowest.
        var crossing = new List<float>();
        int hung = 0;
        for (int k = Mathf.CeilToInt(xs[0] / spacing); k * spacing < xs[n - 1] && hung < MaxGridBars; k++)
        {
            float d = k * spacing;
            if (d <= xs[0]) continue;
            float edge = EdgeAt(d);

            // Up out of the edge — not where it's broken through to the base, nothing to come out of.
            float tip   = Mathf.Min(edge + Reach(k, 31), TopAt(d));
            bool  rises = edge > bottomY + Eps && tip - edge >= h;

            // The rows crossing here above that, top down.
            crossing.Clear();
            foreach (var span in spans)
                if (d >= span.y + h && d <= span.z - h && (!rises || span.x > tip)) crossing.Add(span.x);
            crossing.Sort();
            crossing.Reverse();

            Vector3 p = At(d, out Vector3 runs);
            void Piece(float lo, float hi, bool capLo, bool capHi)
            {
                if (hi - lo < h || hung >= MaxGridBars) return;
                Bar(c, new Vector3(p.x, lo, p.z), new Vector3(p.x, hi, p.z), runs, Left(runs), h, capLo, capHi);
                hung++;
            }

            float colTop = tip, runTop = float.NaN;
            bool  capTip = true;
            for (int i = 0; i < crossing.Count; i++)
            {
                float y = crossing[i];
                if (float.IsNaN(runTop)) runTop = y;

                // On to the next row down, or the column coming up under it, if it's that close.
                bool  lastRow = i + 1 == crossing.Count;
                float below   = !lastRow ? crossing[i + 1] : rises ? tip : float.NaN;
                bool  near    = !float.IsNaN(below) && y - below <= spacing * 1.5f;
                int   bit     = k * 97 + Mathf.RoundToInt((top - y) / spacing);
                if (near && Hash(bit, 41) >= GridBreaks)
                {
                    if (lastRow) { colTop = runTop; capTip = false; runTop = float.NaN; }
                    continue;
                }

                // Ends here, hanging a little under the row — kept off the edge below.
                float hang = near ? (Hash(bit, 43) < 0.5f ? spacing * Mathf.Lerp(0.2f, 0.6f, Hash(bit, 47)) : 0f)
                                  : spacing * Mathf.Lerp(0.3f, 0.8f, Hash(bit, 47));
                float lo   = Mathf.Min(y, Mathf.Max(y - hang, edge + h));
                Piece(lo, runTop, lo < y - Eps, false);
                runTop = float.NaN;
            }
            if (rises) Piece(edge - bury, colTop, false, capTip);
        }

        StoneFaces.Tag(c.kinds, c.tris, stone.damageGrid);
        PartLabels.Mark("Damage Grid", c.verts, c.tris);
        StoneFaces.Part(c.parts, c.tris, 8);
    }

    /// <summary>The most bars one hole's Hole Grid is built with — rows, and the columns' pieces apart.</summary>
    const int MaxGridBars = 50;

    /// <summary>How many of a Hole Grid column's stretches from one row to the next are broken.</summary>
    const float GridBreaks = 0.3f;

    // A square bar from one point to another, h either side of its middle along u and v (both
    // square to it) — four sides smoothed round, each corner shared, and a flat cap on each end asked for.
    static void Bar(Chunk c, Vector3 from, Vector3 to, Vector3 u, Vector3 v, float h, bool capFrom, bool capTo)
    {
        Vector3 axis = to - from;
        if (axis.sqrMagnitude < 1e-12f) return;
        axis.Normalize();

        var round = new[] { (u + v) * h, (v - u) * h, (-u - v) * h, (u - v) * h };
        int start = c.verts.Count;
        for (int q = 0; q < 4; q++)
        {
            Vector3 n = round[q].normalized;
            c.verts.Add(from + round[q]); c.norms.Add(n);
            c.verts.Add(to + round[q]);   c.norms.Add(n);
        }
        for (int q = 0; q < 4; q++)
        {
            int b0 = start + q * 2, t0 = b0 + 1, b1 = start + (q + 1) % 4 * 2, t1 = b1 + 1;
            Vector3 n = c.norms[b0] + c.norms[b1];
            AddTri(c.tris, c.verts, n, b0, t0, t1);
            AddTri(c.tris, c.verts, n, b0, t1, b1);
        }
        if (capTo)   Quad(c, to + round[0], to + round[1], to + round[2], to + round[3], axis);
        if (capFrom) Quad(c, from + round[0], from + round[1], from + round[2], from + round[3], -axis);
    }

    /// <summary>
    /// The Destruction holes' cut at a point whose top is <paramref name="topY"/>, the holes
    /// reaching <paramref name="depth"/> down from the very top there: their edge (<c>lo</c>),
    /// always carried — and on only where it is down into the wall itself, not just into the lip.
    /// Within <see cref="HoleSnap"/> of the wall's top, the edge is on it: the wall not cut, and
    /// no lip left standing.
    /// </summary>
    static Open Bite(float depth, float topY, float lipH)
    {
        float top = topY + lipH;
        return new Open { on = depth > lipH + HoleSnap, lo = top - depth, hi = top, damage = true };
    }

    /// <summary>
    /// How near a hole's edge has to come to the wall's top to count as on it. Where the edge
    /// drops steeply, the point found for that crossing sits a few hundredths of a millimetre
    /// off it, which would leave the lip's foot that far above the wall's cut — a crack.
    /// </summary>
    const float HoleSnap = 1e-4f;

    /// <summary>
    /// The closest a Destruction hole's points come to each other, or to any other point along
    /// the wall. The stone shading welds corners onto a millimetre grid, so two closer than that
    /// can land as one and leave a sliver whose open side draws as a dark seam spot.
    /// </summary>
    const float HoleMinStep = 2e-3f;

    /// <summary>
    /// Settles the points along a piece with Destruction holes, and hands back how far down from
    /// the very top the holes reach at each. A step along a hole's edge that falls within
    /// <see cref="HoleMinStep"/> of a point the wall needs for something else is dropped. Then,
    /// wherever the edge crosses the wall's top (under a lip) or its base between two points, a
    /// point goes there — or the nearest step along the edge moves onto it, when one is within
    /// HoleMinStep — so no stretch has the lip standing at one end and the wall cut open at the
    /// other, or wall at one end and none at the other. A point put on a crossing is given that
    /// crossing's depth exactly, so it lands right on the top or the base.
    /// </summary>
    static List<float> HolePoints(List<Vector3> line, List<float> along, List<bool> added, List<bool> hole,
                                  bool loop, float length, List<Hole> holes, float lipH, float bottomY)
    {
        // Edge steps crowding a point the wall needs.
        for (int i = line.Count - 1; i >= 0 && line.Count > 2; i--)
        {
            if (!hole[i]) continue;
            int  back = i - 1, on = i + 1;
            bool near = (back >= 0 && !hole[back] && along[i] - along[back] < HoleMinStep) ||
                        (on < line.Count && !hole[on] && along[on] - along[i] < HoleMinStep);
            if (!near) continue;
            line.RemoveAt(i); along.RemoveAt(i); added.RemoveAt(i); hole.RemoveAt(i);
        }

        var depths = new List<float>(line.Count + 8);
        foreach (float s in along) depths.Add(HoleDepthAt(holes, s, length, loop));

        // How far a point is above a level (+) or below it, counted as on it within HoleSnap.
        static float Off(float v) => Mathf.Abs(v) <= HoleSnap ? 0f : v;

        int looks = 0;
        for (int i = 0; i < (loop ? line.Count : line.Count - 1); i++)
        {
            if (++looks > 4 * line.Count + 16) break;   // never round for ever on a point that won't settle
            int   j  = (i + 1) % line.Count;
            float sA = along[i], sB = j == 0 ? length : along[j];
            float dA = depths[i], dB = depths[j];
            if (dA <= 0f && dB <= 0f) continue;

            // The first crossing along the stretch — of the wall's top under a lip, or of the
            // base — and the depth the edge has there.
            float t = 2f;
            bool  atBase = false;
            if (lipH > HoleSnap)
            {
                float fa = Off(lipH - dA), fb = Off(lipH - dB);
                if (fa * fb < 0f) t = fa / (fa - fb);
            }
            {
                float fa = Off(line[i].y + lipH - dA - bottomY), fb = Off(line[j].y + lipH - dB - bottomY);
                if (fa * fb < 0f && fa / (fa - fb) < t) { t = fa / (fa - fb); atBase = true; }
            }
            if (t > 1f) continue;

            float   s = Mathf.Lerp(sA, sB, t);
            Vector3 p = Vector3.Lerp(line[i], line[j], t);

            // The edge's depth on the crossing, for a point whose top is topY.
            float DepthOn(float topY) => atBase ? topY + lipH - bottomY : lipH;

            // Within HoleMinStep of a point, that point takes the crossing: a step along the edge
            // moves onto it, any other point stays where the wall needs it and takes its depth.
            bool nearA = s - sA < HoleMinStep, nearB = sB - s < HoleMinStep;
            if (nearA && (!nearB || s - sA <= sB - s))
            {
                if (hole[i] && (loop || i > 0)) { line[i] = p; along[i] = s; }
                depths[i] = DepthOn(line[i].y);
                i--;   // the rest of this stretch, on from the crossing, may cross again
            }
            else if (nearB)
            {
                if (hole[j] && j != 0) { line[j] = p; along[j] = s; }
                depths[j] = DepthOn(line[j].y);
            }
            else
            {
                line.Insert(i + 1, p); along.Insert(i + 1, s); depths.Insert(i + 1, DepthOn(p.y));
                added.Insert(i + 1, true); hole.Insert(i + 1, true);
            }
            // The stretch on from the crossing may cross again; it comes next.
        }
        return depths;
    }

    /// <summary>
    /// How far one cut reaches at a point <paramref name="s"/> along the piece. Right on an
    /// archway's side, <paramref name="side"/> says which way is looked at — back along the line
    /// (-1) or on (+1) — so the wall beside the arch and the arch itself each get their own reach.
    /// A porthole closes to a point at its sides, so it reaches the same both ways.
    /// </summary>
    static Open Reach(Cut cut, float s, int side, float length, bool loop, float bottomY)
    {
        const float tol = 1e-5f;
        float d = s - cut.at;
        if (loop) d = Mathf.Repeat(d + length * 0.5f, length) - length * 0.5f;

        float u     = Mathf.Clamp(d / cut.halfW, -1f, 1f);
        float round = Mathf.Sqrt(Mathf.Max(0f, 1f - u * u));

        if (cut.porthole)
        {
            if (Mathf.Abs(d) > cut.halfW + tol) return default;
            float c = bottomY + cut.height, h = cut.halfW * round;
            return new Open { on = true, lo = c - h, hi = c + h, porthole = true };
        }

        bool inside = side > 0 ? d >= -cut.halfW - tol && d < cut.halfW - tol
                               : d > -cut.halfW + tol && d <= cut.halfW + tol;
        if (!inside) return default;
        return new Open { on = true, lo = bottomY, hi = bottomY + cut.height - cut.round + cut.round * round };
    }

    /// <summary>
    /// The wall left standing at one point, low to high, around the cuts in <paramref name="use"/>
    /// (x = the band's foot, y = its head): a band under each cut and one over the last. A band
    /// can be nothing high — where a cut reaches the base or the top, or runs into the next — so
    /// both ends of a stretch, given the same cuts, always come out with the same bands to join.
    /// </summary>
    static void Bands(Open[] open, List<int> use, float[] closeAt, float bottomY, float topY,
                      List<Vector2> bands)
    {
        bands.Clear();
        float at = bottomY;
        foreach (int k in use)
        {
            float lo = open[k].on ? open[k].lo : closeAt[k];
            float hi = open[k].on ? open[k].hi : lo;
            lo = Mathf.Clamp(lo, bottomY, topY);
            hi = Mathf.Clamp(hi, bottomY, topY);
            bands.Add(new Vector2(at, Mathf.Max(at, lo)));
            at = Mathf.Max(at, hi);
        }
        bands.Add(new Vector2(at, topY));
    }

    // What the faces of cut k, reaching either of two points, are: a Destruction hole's edge, a
    // porthole, or an archway — the stone they take and what they're labelled.
    static (StoneFaceKind kind, string label) CutFace(Open[] a, Open[] b, int k, PartKinds stone) =>
        a[k].damage   || b[k].damage   ? (stone.damageEdge, "Damage Edge") :
        a[k].porthole || b[k].porthole ? (stone.portholes,  "Porthole")    : (stone.openings, "Archway");

    // The cuts reaching either of two points — the ones to band both round.
    static void Using(Open[] a, Open[] b, List<int> use)
    {
        use.Clear();
        for (int k = 0; k < a.Length; k++)
            if (a[k].on || b[k].on) use.Add(k);
    }

    // ── One unbroken piece: a side each way, the top, and a flat end at each open end ──
    // Each leg goes into its own chunk (legChunk), the piece worked out whole so they meet.
    // With a lip (lipH > 0), a square band lipHalf either side of the line stands on the top,
    // its top and underside cut back wherever a column's lip ring stands (rings), and cut down
    // to a Destruction hole's edge wherever one is broken into it.
    static void AppendSlab(Chunk[] legChunk, PartKinds stone,
                           List<Vector3> line, List<bool> added, Open[][] cutIn, Open[][] cutOut, float[] closeAt,
                           bool loop, float half, float bottomY, float lipH = 0f, float lipHalf = 0f,
                           IList<LipRing> rings = null)
    {
        bool  hasLip   = lipH > Eps;
        float lipScale = hasLip ? lipHalf / half : 1f;   // the lip's mitred offsets are the wall's, scaled

        int count = line.Count;
        if (count < 2) return;

        // How high the lip stands at point i: all of it, less wherever a Destruction hole is
        // broken down into it — the holes are the last cut, and carry their edge everywhere.
        int holesCut = closeAt.Length - 1;
        if (holesCut >= 0 && !cutIn[0][holesCut].damage) holesCut = -1;
        float LipAt(int i)
        {
            if (holesCut < 0) return lipH;
            float h = cutIn[i][holesCut].lo - line[i].y;
            return h <= HoleSnap ? 0f : Mathf.Min(h, lipH);
        }

        // Out to the left of the line at each point, mitred where two stretches meet so the
        // slab keeps its thickness round a corner. A very sharp corner is held back from
        // shooting its mitre off to nothing.
        var offsets = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            bool hasBack = loop || i > 0;
            bool hasFwd  = loop || i < count - 1;
            Vector3 back = hasBack ? Flat(line[i] - line[(i - 1 + count) % count]).normalized : Vector3.zero;
            Vector3 fwd  = hasFwd  ? Flat(line[(i + 1) % count] - line[i]).normalized         : Vector3.zero;

            Vector3 nBack = Left(back), nFwd = Left(fwd);
            Vector3 n     = nBack + nFwd;
            if (n.sqrMagnitude < 1e-8f) n = hasFwd ? nFwd : nBack;
            n.Normalize();

            Vector3 side = hasFwd ? nFwd : nBack;
            float   cos  = Mathf.Max(0.25f, Vector3.Dot(n, side));
            offsets[i]   = n * (half / cos);
        }
        InlineOffsets(line, added, offsets, loop);

        var use    = new List<int>(closeAt.Length);
        var bandsA = new List<Vector2>();
        var bandsB = new List<Vector2>();

        int legs = loop ? count : count - 1;
        for (int i = 0; i < legs; i++)
        {
            Chunk   c   = legChunk[i];
            int     j   = (i + 1) % count;
            Vector3 a   = line[i], b = line[j];
            Vector3 dir = Flat(b - a).normalized;
            Vector3 nL  = Left(dir);

            Vector3 aL = a + offsets[i], bL = b + offsets[j];
            Vector3 aR = a - offsets[i], bR = b - offsets[j];

            // The wall standing at each end, round the cuts reaching either.
            Using(cutOut[i], cutIn[j], use);
            Bands(cutOut[i], use, closeAt, bottomY, a.y, bandsA);
            Bands(cutIn[j],  use, closeAt, bottomY, b.y, bandsB);

            int last = bandsA.Count - 1;
            for (int m = 0; m <= last; m++)
            {
                Vector2 ba = bandsA[m], bb = bandsB[m];
                if (ba.y - ba.x <= Eps && bb.y - bb.x <= Eps) continue;   // nothing standing here

                // Left side, right side — lined across at the chunk's rows.
                Side(c, aL, bL, ba, bb, nL);
                Side(c, aR, bR, ba, bb, -nL);
                StoneFaces.Tag(c.kinds, c.tris, stone.sides);
                PartLabels.Mark("Wall", c.verts, c.tris);

                // The cut under this band: its roof, across, facing down into it. None on the drop.
                if (m > 0 && (ba.x - bandsA[m - 1].y > Eps || bb.x - bandsB[m - 1].y > Eps))
                {
                    Vector3 down = Vector3.Cross(Down(b, bb.x) - Down(a, ba.x), nL).normalized;
                    Quad(c, Down(aL, ba.x), Down(bL, bb.x), Down(bR, bb.x), Down(aR, ba.x), down);
                    var (kind, label) = CutFace(cutOut[i], cutIn[j], use[m - 1], stone);
                    StoneFaces.Tag(c.kinds, c.tris, kind);
                    PartLabels.Mark(label, c.verts, c.tris);
                }

                // The cut over this band: its floor, across, facing up into it.
                if (m < last && (bandsA[m + 1].x - ba.y > Eps || bandsB[m + 1].x - bb.y > Eps))
                {
                    Vector3 up = -Vector3.Cross(Down(b, bb.y) - Down(a, ba.y), nL).normalized;
                    Quad(c, Down(aL, ba.y), Down(bL, bb.y), Down(bR, bb.y), Down(aR, ba.y), up);
                    var (kind, label) = CutFace(cutOut[i], cutIn[j], use[m], stone);
                    StoneFaces.Tag(c.kinds, c.tris, kind);
                    PartLabels.Mark(label, c.verts, c.tris);
                }
            }

            // An archway's straight side, across, where the opening starts or ends at this point.
            if (loop || i > 0) Jambs(c, line, offsets, cutIn, cutOut, closeAt, i, count, bottomY);

            StoneFaces.Tag(c.kinds, c.tris, stone.openings);

            PartLabels.Mark("Archway", c.verts, c.tris);
            StoneFaces.Part(c.parts, c.tris, 0);

            // The top, across — unless a cut runs out through it the whole stretch. Under a lip,
            // only what shows either side of a lip narrower than the wall.
            Vector2 ta = bandsA[last], tb = bandsB[last];
            Vector3 aLL = a + offsets[i] * lipScale, bLL = b + offsets[j] * lipScale;
            Vector3 aLR = a - offsets[i] * lipScale, bLR = b - offsets[j] * lipScale;
            if (ta.y - ta.x > Eps || tb.y - tb.x > Eps)
            {
                if (!hasLip) Quad(c, aL, bL, bR, aR, Vector3.up);
                else if (lipHalf < half - Eps)
                {
                    Quad(c, aL, bL, bLL, aLL, Vector3.up);
                    Quad(c, aLR, bLR, bR, aR, Vector3.up);
                }
            }
            StoneFaces.Tag(c.kinds, c.tris, stone.top);
            PartLabels.Mark("Wall", c.verts, c.tris);
            StoneFaces.Part(c.parts, c.tris, 1);

            if (!hasLip) continue;

            // The lip — none where a Destruction hole is broken right down through it.
            float   hA = LipAt(i), hB = LipAt(j);
            if (hA <= Eps && hB <= Eps)
            {
                // Broken down to the wall's top and no further: the top shows where the lip stood.
                if (ta.y - ta.x > Eps || tb.y - tb.x > Eps)
                {
                    if (lipHalf < half - Eps) Quad(c, aLL, bLL, bLR, aLR, Vector3.up);
                    else                      Quad(c, aL, bL, bR, aR, Vector3.up);
                    StoneFaces.Tag(c.kinds, c.tris, stone.damageEdge);
                    PartLabels.Mark("Damage Edge", c.verts, c.tris);
                    StoneFaces.Part(c.parts, c.tris, 0);
                }
                continue;
            }
            Vector3 liftA = Vector3.up * hA, liftB = Vector3.up * hB;

            // Its two sides, its top, and its underside where it overhangs the wall.
            Quad(c, aLL, bLL, bLL + liftB, aLL + liftA, nL);
            Quad(c, aLR, bLR, bLR + liftB, aLR + liftA, -nL);
            StoneFaces.Tag(c.kinds, c.tris, stone.lipSides);
            PartLabels.Mark("Lip", c.verts, c.tris);
            StoneFaces.Part(c.parts, c.tris, 4);

            if (hA < lipH - Eps || hB < lipH - Eps)
            {
                // Down into a hole: its edge, across the lip, facing up into it.
                Vector3 up = -Vector3.Cross((b + liftB) - (a + liftA), nL).normalized;
                Quad(c, aLL + liftA, bLL + liftB, bLR + liftB, aLR + liftA, up);
                StoneFaces.Tag(c.kinds, c.tris, stone.damageEdge);
                PartLabels.Mark("Damage Edge", c.verts, c.tris);
                StoneFaces.Part(c.parts, c.tris, 0);
            }
            else
            {
                FlatLessRings(c, rings, aLL + liftA, bLL + liftB, bLR + liftB, aLR + liftA, Vector3.up);
                StoneFaces.Tag(c.kinds, c.tris, stone.lipTop);
                PartLabels.Mark("Lip", c.verts, c.tris);
                StoneFaces.Part(c.parts, c.tris, 5);
            }

            if (lipHalf > half + Eps)
            {
                FlatLessRings(c, rings, aL, bL, bLL, aLL, Vector3.down);
                FlatLessRings(c, rings, aR, bR, bLR, aLR, Vector3.down);
                StoneFaces.Tag(c.kinds, c.tris, stone.lipUnderside);
                PartLabels.Mark("Lip", c.verts, c.tris);
                StoneFaces.Part(c.parts, c.tris, 6);
            }
        }

        if (loop) return;

        // Flat ends, one face for each band of wall standing there.
        Vector3 startDir = Flat(line[1] - line[0]).normalized;
        Vector3 endDir   = Flat(line[count - 1] - line[count - 2]).normalized;
        Chunk   startC   = legChunk[0], endC = legChunk[legs - 1];
        EndFaces(startC, line[0], offsets[0], cutOut[0], closeAt, bottomY, -startDir);
        StoneFaces.Tag(startC.kinds, startC.tris, stone.ends);
        PartLabels.Mark("Wall", startC.verts, startC.tris);
        StoneFaces.Part(startC.parts, startC.tris, 0);
        EndFaces(endC, line[count - 1], offsets[count - 1], cutIn[count - 1], closeAt, bottomY, endDir);
        StoneFaces.Tag(endC.kinds, endC.tris, stone.ends);
        PartLabels.Mark("Wall", endC.verts, endC.tris);
        StoneFaces.Part(endC.parts, endC.tris, 0);

        if (!hasLip) return;

        // The lip's flat ends, over the wall's.
        Vector3 start = line[0], end = line[count - 1];
        Across(startC, start, offsets[0] * lipScale, start.y, start.y + LipAt(0), -startDir);
        StoneFaces.Tag(startC.kinds, startC.tris, stone.lipSides);
        PartLabels.Mark("Lip", startC.verts, startC.tris);
        StoneFaces.Part(startC.parts, startC.tris, 4);
        Across(endC, end, offsets[count - 1] * lipScale, end.y, end.y + LipAt(count - 1), endDir);
        StoneFaces.Tag(endC.kinds, endC.tris, stone.lipSides);
        PartLabels.Mark("Lip", endC.verts, endC.tris);
        StoneFaces.Part(endC.parts, endC.tris, 4);
    }

    /// <summary>
    /// A point added part way along a straight stretch — for an opening or a hole — takes its
    /// place on the line between the corners either side, mitred as they are. Its own square
    /// offset would stand it out past a corner's mitre on the inside of a bend, folding the side
    /// back over itself wherever it falls within a hair of the corner — as a hole's many points do.
    /// </summary>
    static void InlineOffsets(List<Vector3> line, List<bool> added, Vector3[] offsets, bool loop)
    {
        int count = line.Count;
        var corner = new bool[count];
        int corners = 0;
        for (int i = 0; i < count; i++)
        {
            corner[i] = !added[i] || (!loop && (i == 0 || i == count - 1));
            if (corner[i]) corners++;
        }
        if (corners < 2) return;

        for (int c0 = 0; c0 < count; c0++)
        {
            if (!corner[c0]) continue;
            int c1 = (c0 + 1) % count;
            while (!corner[c1]) c1 = (c1 + 1) % count;
            if (!loop && c1 < c0) break;

            float whole = Flat(line[c1] - line[c0]).magnitude;
            if (whole < 1e-9f) continue;
            for (int i = (c0 + 1) % count; i != c1; i = (i + 1) % count)
                offsets[i] = Vector3.Lerp(offsets[c0], offsets[c1], Flat(line[i] - line[c0]).magnitude / whole);
        }
    }

    /// <summary>
    /// One band of one side of a leg, from <paramref name="a"/> to <paramref name="b"/>: one face
    /// where the chunk has no rows crossing it, else cut across at each row — the slice between
    /// two rows taking whatever shape the band's slanted foot or head leaves it.
    /// </summary>
    static void Side(Chunk c, Vector3 a, Vector3 b, Vector2 ba, Vector2 bb, Vector3 n)
    {
        float lo = Mathf.Min(ba.x, bb.x), hi = Mathf.Max(ba.y, bb.y);

        bool crossed = false;
        foreach (float r in c.rows)
            if (r > lo + RowSnap && r < hi - RowSnap) { crossed = true; break; }
        if (!crossed)
        {
            Quad(c, Down(a, ba.x), Down(b, bb.x), Down(b, bb.y), Down(a, ba.y), n);
            return;
        }

        // The band flattened out: x = 0 at a to 1 at b, y = height.
        var shape = new List<Vector2> { new Vector2(0f, ba.x), new Vector2(1f, bb.x),
                                        new Vector2(1f, bb.y), new Vector2(0f, ba.y) };
        float from = lo;
        foreach (float r in c.rows)
        {
            if (r <= lo + RowSnap || r >= hi - RowSnap) continue;
            Slice(c, a, b, Clip(Clip(shape, from, true), r, false), n);
            from = r;
        }
        Slice(c, a, b, Clip(shape, from, true), n);
    }

    // What of a flat outline lies above (keepAbove) or below a height — the outline stays convex.
    // A corner within RowSnap of the height counts as on it: kept on both sides, with no second
    // point cut in beside it.
    static List<Vector2> Clip(List<Vector2> shape, float y, bool keepAbove)
    {
        // 1 = kept, 0 = on the height, -1 = cut away.
        int Where(Vector2 p) => Mathf.Abs(p.y - y) <= RowSnap ? 0 : (p.y > y) == keepAbove ? 1 : -1;

        var kept = new List<Vector2>(shape.Count + 2);
        for (int i = 0; i < shape.Count; i++)
        {
            Vector2 prev = shape[(i - 1 + shape.Count) % shape.Count], cur = shape[i];
            int wPrev = Where(prev), wCur = Where(cur);
            if (wPrev * wCur < 0) kept.Add(Vector2.Lerp(prev, cur, (y - prev.y) / (cur.y - prev.y)));
            if (wCur >= 0) kept.Add(cur);
        }
        return kept;
    }

    // One slice of a side, stood back up between a and b and fanned into triangles.
    static void Slice(Chunk c, Vector3 a, Vector3 b, List<Vector2> shape, Vector3 n)
    {
        if (shape.Count < 3) return;
        int v = c.verts.Count;
        foreach (var p in shape)
        {
            c.verts.Add(new Vector3(Mathf.Lerp(a.x, b.x, p.x), p.y, Mathf.Lerp(a.z, b.z, p.x)));
            c.norms.Add(n);
        }
        for (int k = 1; k < shape.Count - 1; k++) AddTri(c.tris, c.verts, n, v, v + k, v + k + 1);
    }

    static void EndFaces(Chunk c, Vector3 p, Vector3 offset, Open[] open, float[] closeAt, float bottomY, Vector3 facing)
    {
        var use   = new List<int>();
        var bands = new List<Vector2>();
        Using(open, open, use);
        Bands(open, use, closeAt, bottomY, p.y, bands);
        foreach (var band in bands)
            Across(c, p, offset, band.x, band.y, facing);
    }

    // The faces across the wall at point i wherever it stands on one side of the point and is
    // open on the other — an archway's straight side — each facing into the opening.
    static void Jambs(Chunk c, List<Vector3> line, Vector3[] offsets, Open[][] cutIn, Open[][] cutOut,
                      float[] closeAt, int i, int count, float bottomY)
    {
        Open[] oi = cutIn[i], oo = cutOut[i];
        bool differs = false;
        for (int k = 0; k < oi.Length && !differs; k++)
            differs = oi[k].on != oo[k].on || oi[k].lo != oo[k].lo || oi[k].hi != oo[k].hi;
        if (!differs) return;

        var use = new List<int>();
        var bandsIn  = new List<Vector2>();
        var bandsOut = new List<Vector2>();
        Using(oi, oo, use);
        Bands(oi, use, closeAt, bottomY, line[i].y, bandsIn);
        Bands(oo, use, closeAt, bottomY, line[i].y, bandsOut);

        Vector3 p    = line[i];
        Vector3 on   = Flat(line[(i + 1) % count] - p).normalized;
        Vector3 back = Flat(line[(i - 1 + count) % count] - p).normalized;
        Uncovered(c, p, offsets[i], bandsIn,  bandsOut, on);    // standing behind, open ahead
        Uncovered(c, p, offsets[i], bandsOut, bandsIn,  back);  // standing ahead, open behind
    }

    // A face across at p for every part of `standing` that `other` leaves open. Both are low to
    // high and never overlap themselves, so one walk up through `other` does each band.
    static void Uncovered(Chunk c, Vector3 p, Vector3 offset, List<Vector2> standing, List<Vector2> other, Vector3 facing)
    {
        foreach (var s in standing)
        {
            float lo = s.x;
            foreach (var o in other)
            {
                if (o.y - o.x <= Eps || o.y <= lo) continue;
                if (o.x >= s.y) break;
                if (o.x > lo) Across(c, p, offset, lo, o.x, facing);
                lo = Mathf.Max(lo, o.y);
            }
            Across(c, p, offset, lo, s.y, facing);
        }
    }

    // One face across the wall at p, from lo up to hi.
    static void Across(Chunk c, Vector3 p, Vector3 offset, float lo, float hi, Vector3 facing)
    {
        if (hi - lo <= Eps) return;
        Quad(c, Down(p + offset, lo), Down(p - offset, lo), Down(p - offset, hi), Down(p + offset, hi), facing);
    }

    // ── A node's column: smooth round sides from the drop up to its top, and a flat cap ──
    static void AppendColumn(Chunk c, PartKinds stone, Node node, float bottomY)
    {
        var verts = c.verts;
        var norms = c.norms;
        var tris  = c.tris;

        float   r      = Mathf.Max(0.001f, node.columnRadius);
        Vector3 centre = node.StandOn;

        int start = verts.Count;
        for (int i = 0; i <= ColumnSides; i++)
        {
            float   a = i * Mathf.PI * 2f / ColumnSides;
            Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            verts.Add(Down(centre + n * r, bottomY)); norms.Add(n);
            verts.Add(centre + n * r);                norms.Add(n);
        }
        for (int i = 0; i < ColumnSides; i++)
        {
            int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            Vector3 n = norms[b0] + norms[b1];
            AddTri(tris, verts, n, b0, t0, t1);
            AddTri(tris, verts, n, b0, t1, b1);
        }
        StoneFaces.Tag(c.kinds, tris, stone.columnSides);
        PartLabels.Mark("Column", c.verts, tris);
        StoneFaces.Part(c.parts, tris, 2);

        int mid = verts.Count;
        verts.Add(centre); norms.Add(Vector3.up);
        for (int i = 0; i <= ColumnSides; i++)
        {
            float a = i * Mathf.PI * 2f / ColumnSides;
            verts.Add(centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r); norms.Add(Vector3.up);
        }
        for (int i = 0; i < ColumnSides; i++)
            AddTri(tris, verts, Vector3.up, mid, mid + 1 + i, mid + 2 + i);
        StoneFaces.Tag(c.kinds, tris, stone.columnTop);
        PartLabels.Mark("Column", c.verts, tris);
        StoneFaces.Part(c.parts, tris, 3);
    }

    // ── The lip going round a column: a ring standing on the wall's top at the node, `thick` out
    // from the column's side — its outer side, top and underside; its inside is against the column.
    // With `sleeve`, the ring carries on down to the wall's base as a round sleeve its own size,
    // which leaves no underside to see ──
    static void AppendLipRing(Chunk c, PartKinds stone, Node node, float lipH, float thick,
                              bool sleeve, float bottomY)
    {
        float   r  = Mathf.Max(0.001f, node.columnRadius);
        float   rO = r + thick;
        Vector3 lo = node.top, hi = node.top + Vector3.up * lipH;

        RoundSide(c, lo, hi, rO);
        StoneFaces.Tag(c.kinds, c.tris, stone.columnLipSides);
        PartLabels.Mark("Column Ring", c.verts, c.tris);
        StoneFaces.Part(c.parts, c.tris, 4);

        FlatRing(c, hi, r, rO, Vector3.up);
        StoneFaces.Tag(c.kinds, c.tris, stone.columnLipTop);
        PartLabels.Mark("Column Ring", c.verts, c.tris);
        StoneFaces.Part(c.parts, c.tris, 5);

        if (sleeve)
        {
            RoundSide(c, Down(lo, bottomY), lo, rO);
            StoneFaces.Tag(c.kinds, c.tris, stone.columnSleeve);
            PartLabels.Mark("Sleeve", c.verts, c.tris);
            StoneFaces.Part(c.parts, c.tris, 7);
            return;
        }

        FlatRing(c, lo, r, rO, Vector3.down);
        StoneFaces.Tag(c.kinds, c.tris, stone.columnLipUnderside);
        PartLabels.Mark("Column Ring", c.verts, c.tris);
        StoneFaces.Part(c.parts, c.tris, 6);
    }

    // A smooth round side `radius` out from the line between lo and hi, facing out.
    static void RoundSide(Chunk c, Vector3 lo, Vector3 hi, float radius)
    {
        int start = c.verts.Count;
        for (int i = 0; i <= ColumnSides; i++)
        {
            Vector3 n = RoundDir(i);
            c.verts.Add(lo + n * radius); c.norms.Add(n);
            c.verts.Add(hi + n * radius); c.norms.Add(n);
        }
        for (int i = 0; i < ColumnSides; i++)
        {
            int b0 = start + i * 2, t0 = b0 + 1, b1 = b0 + 2, t1 = b0 + 3;
            Vector3 n = c.norms[b0] + c.norms[b1];
            AddTri(c.tris, c.verts, n, b0, t0, t1);
            AddTri(c.tris, c.verts, n, b0, t1, b1);
        }
    }

    static void FlatRing(Chunk c, Vector3 centre, float rIn, float rOut, Vector3 n)
    {
        for (int i = 0; i < ColumnSides; i++)
        {
            Vector3 d0 = RoundDir(i), d1 = RoundDir(i + 1);
            Quad(c, centre + d0 * rIn, centre + d0 * rOut, centre + d1 * rOut, centre + d1 * rIn, n);
        }
    }

    // Out from a column's centre towards its i-th side, the same steps round as AppendColumn takes.
    static Vector3 RoundDir(int i)
    {
        float a = i * Mathf.PI * 2f / ColumnSides;
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
    }

    /// <summary>A column's lip ring as the lip's own faces are cut back to it.</summary>
    struct LipRing
    {
        public List<Vector2> outline; // its outer edge on the map (x, z), anticlockwise
        public Vector2 centre;
        public float   radius;
        public float   lo, hi;        // the heights it stands between
    }

    static LipRing RingOf(Node node, float lipH, float thick)
    {
        float rO = Mathf.Max(0.001f, node.columnRadius) + thick;
        var   ring = new LipRing
        {
            outline = new List<Vector2>(ColumnSides),
            centre  = Plan(node.top),
            radius  = rO,
            lo      = node.top.y,
            hi      = node.top.y + lipH,
        };
        for (int i = 0; i < ColumnSides; i++) ring.outline.Add(Plan(node.top + RoundDir(i) * rO));
        return ring;
    }

    // A flat face like Quad, less wherever a column's lip ring stands at its height — so the
    // ring's top and underside are the only faces there, not two fighting over the same place.
    static void FlatLessRings(Chunk c, IList<LipRing> rings, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
    {
        List<LipRing> cutBy = null;
        if (rings != null)
        {
            float lo = Mathf.Min(Mathf.Min(p0.y, p1.y), Mathf.Min(p2.y, p3.y));
            float hi = Mathf.Max(Mathf.Max(p0.y, p1.y), Mathf.Max(p2.y, p3.y));
            Vector2 min = Vector2.Min(Vector2.Min(Plan(p0), Plan(p1)), Vector2.Min(Plan(p2), Plan(p3)));
            Vector2 max = Vector2.Max(Vector2.Max(Plan(p0), Plan(p1)), Vector2.Max(Plan(p2), Plan(p3)));
            foreach (var ring in rings)
            {
                // A face off the ring's height isn't fighting it — cut, it would leave a hole.
                if (lo < ring.lo - RowSnap || hi > ring.hi + RowSnap) continue;
                if (ring.centre.x + ring.radius < min.x || ring.centre.x - ring.radius > max.x ||
                    ring.centre.y + ring.radius < min.y || ring.centre.y - ring.radius > max.y) continue;
                (cutBy ??= new List<LipRing>()).Add(ring);
            }
        }
        if (cutBy == null) { Quad(c, p0, p1, p2, p3, n); return; }

        // Quad's own two triangles, so where a ring's edge crosses between them both cut it alike.
        TriangleLessRings(c, cutBy, p0, p1, p2, n);
        TriangleLessRings(c, cutBy, p0, p2, p3, n);
    }

    static void TriangleLessRings(Chunk c, List<LipRing> rings, Vector3 a, Vector3 b, Vector3 d, Vector3 n)
    {
        Vector2 a2 = Plan(a), b2 = Plan(b), d2 = Plan(d);
        float   area = Cross2(b2 - a2, d2 - a2);
        if (Mathf.Abs(area) < 1e-14f) return;

        var pieces = new List<List<Vector2>> { area > 0f ? new List<Vector2> { a2, b2, d2 }
                                                         : new List<Vector2> { a2, d2, b2 } };
        foreach (var ring in rings)
        {
            var next = new List<List<Vector2>>();
            foreach (var piece in pieces)
                next.AddRange(Subtract(piece, ring.outline) ?? new List<List<Vector2>> { piece });
            pieces = next;
        }

        // Every corner left takes its height off the triangle, so a sloping lip stays flat.
        foreach (var piece in pieces)
        {
            int v = c.verts.Count;
            foreach (var p in piece)
            {
                c.verts.Add(new Vector3(p.x, HeightOn(a, b, d, p), p.y));
                c.norms.Add(n);
            }
            var tris = EarClip(piece);
            for (int k = 0; k + 2 < tris.Count; k += 3)
                AddTri(c.tris, c.verts, n, v + tris[k], v + tris[k + 1], v + tris[k + 2]);
        }
    }

    static Vector2 Plan(Vector3 p) => new Vector2(p.x, p.z);

    static float Cross2(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    // The height over p (x, z) of the flat triangle a, b, d.
    static float HeightOn(Vector3 a, Vector3 b, Vector3 d, Vector2 p)
    {
        Vector2 ab = Plan(b) - Plan(a), ad = Plan(d) - Plan(a), ap = p - Plan(a);
        float   den = Cross2(ab, ad);
        float   wb  = Cross2(ap, ad) / den, wd = Cross2(ab, ap) / den;
        return a.y + wb * (b.y - a.y) + wd * (d.y - a.y);
    }

    /// <summary>
    /// What of the outline <paramref name="shape"/> lies outside <paramref name="hole"/> — both
    /// anticlockwise, the hole convex: the shape's sides outside the hole and the hole's sides
    /// inside the shape, chained back into outlines, anticlockwise. Where the two cross is worked
    /// out the same whichever way round the shape's side runs, so two faces sharing a side are cut
    /// at the same point on it. Null when they touch in a way that won't chain (a corner exactly
    /// on the other's side), for the caller to keep the shape whole.
    /// </summary>
    static List<List<Vector2>> Subtract(List<Vector2> shape, List<Vector2> hole)
    {
        int nS = shape.Count, nH = hole.Count;
        var pts = new List<Vector2>(shape);
        pts.AddRange(hole);

        var onShape = new List<(float t, int id)>[nS];
        var onHole  = new List<(float t, int id)>[nH];
        for (int i = 0; i < nS; i++) onShape[i] = new List<(float, int)>();
        for (int k = 0; k < nH; k++) onHole[k]  = new List<(float, int)>();

        for (int i = 0; i < nS; i++)
        {
            Vector2 a0 = shape[i], a1 = shape[(i + 1) % nS];
            bool    flip = a1.x < a0.x || (a1.x == a0.x && a1.y < a0.y);
            Vector2 s0 = flip ? a1 : a0, r = (flip ? a0 : a1) - s0;
            for (int k = 0; k < nH; k++)
            {
                Vector2 p = hole[k], s = hole[(k + 1) % nH] - p;
                float   den = Cross2(r, s);
                if (Mathf.Abs(den) < 1e-14f) continue;
                Vector2 sp = p - s0;
                float   t  = Cross2(sp, s) / den, u = Cross2(sp, r) / den;
                if (t <= 0f || t >= 1f || u < 0f || u >= 1f) continue;
                int id = pts.Count;
                pts.Add(p + s * u);
                onShape[i].Add((flip ? 1f - t : t, id));
                onHole[k].Add((u, id));
            }
        }

        // No crossings: the shape is wholly inside the hole, or wholly clear of it.
        if (pts.Count == nS + nH)
            return Inside(hole, shape[0]) ? new List<List<Vector2>>() : new List<List<Vector2>> { shape };

        var next = new Dictionary<int, int>();
        bool Walk(List<(float t, int id)> cuts, int from, int to, bool keepInside, List<Vector2> other, bool reverse)
        {
            cuts.Sort((x, y) => x.t.CompareTo(y.t));
            cuts.Add((1f, to));
            int prev = from;
            foreach (var (_, id) in cuts)
            {
                if (Inside(other, (pts[prev] + pts[id]) * 0.5f) == keepInside)
                {
                    int s = reverse ? id : prev, e = reverse ? prev : id;
                    if (next.ContainsKey(s)) return false;
                    next[s] = e;
                }
                prev = id;
            }
            return true;
        }
        for (int i = 0; i < nS; i++)
            if (!Walk(onShape[i], i, (i + 1) % nS, false, hole, false)) return null;
        for (int k = 0; k < nH; k++)
            if (!Walk(onHole[k], nS + k, nS + (k + 1) % nH, true, shape, true)) return null;

        var loops = new List<List<Vector2>>();
        var used  = new HashSet<int>();
        foreach (int start in new List<int>(next.Keys))
        {
            if (used.Contains(start)) continue;
            var loop = new List<Vector2>();
            int at   = start;
            do
            {
                if (!used.Add(at) || !next.TryGetValue(at, out int on)) return null;
                loop.Add(pts[at]);
                at = on;
            } while (at != start);
            if (loop.Count >= 3) loops.Add(loop);
        }
        return loops;
    }

    static bool Inside(List<Vector2> outline, Vector2 p)
    {
        bool inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
        {
            Vector2 a = outline[i], b = outline[j];
            if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                inside = !inside;
        }
        return inside;
    }

    // An anticlockwise outline cut into triangles, corner by corner — never across a corner
    // lying on a straight side, which would leave that corner hanging off a neighbouring face.
    static List<int> EarClip(List<Vector2> outline)
    {
        var left = new List<int>(outline.Count);
        for (int i = 0; i < outline.Count; i++) left.Add(i);
        var tris = new List<int>((outline.Count - 2) * 3);

        while (left.Count > 3)
        {
            int ear = -1;
            for (int k = 0; k < left.Count && ear < 0; k++)
            {
                int ia = left[(k - 1 + left.Count) % left.Count], ib = left[k], id = left[(k + 1) % left.Count];
                Vector2 a = outline[ia], b = outline[ib], d = outline[id];
                if (Cross2(b - a, d - b) <= 1e-6f * (b - a).magnitude * (d - b).magnitude) continue;   // reflex, or flat
                bool blocked = false;
                foreach (int o in left)
                {
                    if (o == ia || o == ib || o == id) continue;
                    Vector2 p = outline[o];
                    if (Cross2(b - a, p - a) >= 0f && Cross2(d - b, p - b) >= 0f && Cross2(a - d, p - d) >= 0f)
                    { blocked = true; break; }
                }
                if (!blocked) ear = k;
            }
            if (ear < 0) break;   // nothing clean left to cut — leave the rest open rather than tear it

            tris.Add(left[(ear - 1 + left.Count) % left.Count]);
            tris.Add(left[ear]);
            tris.Add(left[(ear + 1) % left.Count]);
            left.RemoveAt(ear);
        }
        if (left.Count == 3) { tris.Add(left[0]); tris.Add(left[1]); tris.Add(left[2]); }
        return tris;
    }

    static Vector3 Left(Vector3 dir) => new Vector3(-dir.z, 0f, dir.x);

    static Vector3 Down(Vector3 p, float bottomY) => new Vector3(p.x, bottomY, p.z);

    static void Quad(Chunk c, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
        => Quad(c.verts, c.norms, c.tris, p0, p1, p2, p3, n);

    static void Quad(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                     Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n)
    {
        int v = verts.Count;
        verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
        norms.Add(n);  norms.Add(n);  norms.Add(n);  norms.Add(n);
        AddTri(tris, verts, n, v, v + 1, v + 2);
        AddTri(tris, verts, n, v, v + 2, v + 3);
    }

    // One triangle, wound so its face points the way n does — the same test PipeMesh uses, so
    // the corner order above only has to go round.
    static void AddTri(List<int> tris, List<Vector3> verts, Vector3 n, int a, int b, int c)
    {
        Vector3 face = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        if (face.sqrMagnitude < 1e-14f) return;
        if (Vector3.Dot(face, n) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
        else                            { tris.Add(a); tris.Add(c); tris.Add(b); }
    }

    // ─────────────────────────────────────────────
    // FACES — a modelled face set on a wall's side
    // ─────────────────────────────────────────────

    /// <summary>
    /// A face model as Tools/Blender/export_wall_face.py writes it: points in the face's own frame,
    /// in Blender metres — x across (to the right standing in front of it), y up, z out towards you —
    /// centred across and up, z = 0 at its flat open back. Triangles wound for Unity.
    /// </summary>
    [System.Serializable]
    public class FaceShape
    {
        public string  source;
        public float   width, height, depth;
        public float[] positions;
        public int[]   triangles;

        // Where each point sits on the baked normal map (u, v per point) — written by the export
        // script since the bake was added. Missing on an older export, which then has no normal map.
        public float[] uvs;

        /// <summary>Whether every point has its place on the normal map.</summary>
        public bool HasUVs => uvs != null && positions != null && uvs.Length == positions.Length / 3 * 2;

        public static FaceShape FromJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            var shape = JsonUtility.FromJson<FaceShape>(json);
            return shape != null && shape.positions != null && shape.positions.Length >= 9 &&
                   shape.triangles != null && shape.triangles.Length >= 3 ? shape : null;
        }
    }

    /// <summary>
    /// A face set on the wall, built in the wall's own frame like its chunks: its back's middle at
    /// <paramref name="centre"/>, looking out along <paramref name="facing"/> (flat), upright,
    /// <paramref name="scale"/> times its modelled size. One part, its stone the Walls section's
    /// Face (Auto = D); shaded like the chunks, waterline off the rim top at y = 0.
    /// </summary>
    public static Mesh BuildFace(FaceShape shape, Vector3 centre, Vector3 facing, float scale,
                                 RiverRunShadingSettings shading = null)
    {
        if (shape == null) return null;

        Vector3 o = Flat(facing);
        if (o.sqrMagnitude < 1e-12f) return null;
        o.Normalize();
        Vector3 r = Vector3.Cross(Vector3.up, -o).normalized;   // the right hand of someone looking at it
        float   s = Mathf.Max(0.001f, scale);

        int count = shape.positions.Length / 3;
        var verts = new List<Vector3>(count);
        for (int i = 0; i < count; i++)
        {
            float x = shape.positions[i * 3], y = shape.positions[i * 3 + 1], z = shape.positions[i * 3 + 2];
            verts.Add(centre + (r * x + Vector3.up * y + o * z) * s);
        }

        var tris = new List<int>(shape.triangles.Length);
        for (int i = 0; i + 2 < shape.triangles.Length; i += 3)
        {
            int a = shape.triangles[i], b = shape.triangles[i + 1], c = shape.triangles[i + 2];
            if (a < 0 || b < 0 || c < 0 || a >= count || b >= count || c >= count) continue;
            tris.Add(a); tris.Add(b); tris.Add(c);
        }
        if (tris.Count == 0) return null;

        var kind = shading != null ? shading.wallFace : StoneFaceKind.D;
        if (kind == StoneFaceKind.Auto) kind = StoneFaceKind.D;

        var kinds = new List<float>();
        var parts = new List<int>();
        StoneFaces.Tag(kinds, tris, kind);
        PartLabels.Mark("Face", verts, tris);
        StoneFaces.Part(parts, tris, 0);

        // Its place on the baked normal map, and which way it looks, on UV3 — see
        // RiverMeshBuilder.WallFaceMarkZ. Always baked; the tuner's Face Normal Map tick turns the
        // map on and off live.
        List<Vector4> corners = null;
        if (shape.HasUVs)
        {
            float facingZ = RiverMeshBuilder.WallFaceMarkZ - (Mathf.Atan2(o.x, o.z) + Mathf.PI);
            corners = new List<Vector4>(count);
            for (int i = 0; i < count; i++)
                corners.Add(new Vector4(shape.uvs[i * 2], shape.uvs[i * 2 + 1], facingZ, RiverMeshBuilder.WallFaceMarkW));
        }

        // Face Seams off: every seam line left undrawn. The corners stay as hard as they were.
        RiverMeshBuilder.StoneSeamLines seamLines = null;
        if (shading != null && !shading.wallFaceSeams)
            seamLines = new RiverMeshBuilder.StoneSeamLines
            {
                Remove = lines => { var all = new bool[lines.Count]; System.Array.Fill(all, true); return all; }
            };

        var mesh = new Mesh { name = "WallFace" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return RiverMeshBuilder.ShadeAsStone(mesh, 0f, null, kinds, parts, seamLines,
                                             designation: StoneDesignation.Walls, cornerData: corners);
    }
}
