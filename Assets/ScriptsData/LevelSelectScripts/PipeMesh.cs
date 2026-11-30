using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sits on a generated pipe and records what the Level Select Designer needs to find it again:
/// which pipe it was built for, and the name of the mesh asset it writes to. The same job
/// <see cref="InstallationOutpostMesh"/> does for an outpost.
///
/// Also builds the pipe. Seen from the side:
///
///        ___                  ___
///   ====|   |================|   |====   <- the pipe (hollow, open at both ends), rounded at bends
///   ====|___|================|___|====   <- a ring round the pipe at every support
///         |                    |
///         |                    |         <- support stems, down to the one Drop
///
/// A ring stands out from the pipe by the ring overhang and is as long as the stem is thick.
/// </summary>
public class PipeMesh : MonoBehaviour
{
    [Tooltip("DesignerPipe this pipe was built for.")]
    public string pipeId;

    [Tooltip("Name of the generated mesh asset this pipe writes to.")]
    public string meshAssetName;

    // Procedural Generation > Complexity (GeneratedMeshComplexity) — were fixed at 16 and 12.
    static int PipeSides => GeneratedMeshComplexity.Current.PipeSides;
    static int StemSides => GeneratedMeshComplexity.Current.PipeStemSides;

    /// <summary>How many pieces each rounded bend is cut into (was fixed at 4).</summary>
    public static int BendSteps => GeneratedMeshComplexity.Current.PipeBendSteps;

    /// <summary>One support: which leg of the pipe it is on (node i to node i + 1), and how far along it.</summary>
    public struct Support
    {
        public int   leg;
        public float along;
    }

    /// <summary>Round the hub's ring, and round a soul juice tank's hubs, tap and intake (was fixed at 12).</summary>
    public static int HubSides => GeneratedMeshComplexity.Current.PipeHubSides;

    /// <summary>
    /// A hub on the pipe, in the pipe's frame: a sleeve round the pipe at <see cref="centre"/>, and
    /// a ring standing out of it at a right angle along <see cref="ringDir"/>, which a soul juice
    /// tank's intake goes into.
    /// </summary>
    public struct Hub
    {
        public Vector3 centre;
        public Vector3 axis;      // the way the pipe runs through the hub
        public Vector3 ringDir;   // the way the ring stands out, square to the axis
        public float   sleeveRadius;
        public float   sleeveThickness;
        public float   ringRadius;
        public float   ringThickness;

        /// <summary>The middle of the ring's flat face.</summary>
        public Vector3 RingFace => centre + ringDir * (Mathf.Max(0.001f, sleeveRadius) + Mathf.Max(0f, ringThickness));
    }

    /// <summary>
    /// The way the pipe runs through node <paramref name="i"/>: from the node before it to the
    /// node after it, or along the one leg at an end.
    /// </summary>
    public static Vector3 AxisAt(IList<Vector3> nodes, int i)
    {
        if (nodes == null || nodes.Count < 2) return Vector3.right;
        Vector3 a = nodes[Mathf.Max(0, i - 1)], b = nodes[Mathf.Min(nodes.Count - 1, i + 1)];
        Vector3 d = b - a;
        return d.sqrMagnitude > 1e-10f ? d.normalized : Vector3.right;
    }

    /// <summary>
    /// The nodes with a lead-in put either side of each node in <paramref name="leadIns"/>, by
    /// <paramref name="distances"/>, along <see cref="AxisAt"/> — so the pipe runs straight
    /// through those nodes and bends at the lead-ins instead. An end node gets only the one on
    /// the pipe's side.
    /// </summary>
    public static List<Vector3> WithLeadIns(IList<Vector3> nodes, IList<int> leadIns, IList<float> distances)
    {
        var line = new List<Vector3>(nodes.Count + 2 * (leadIns?.Count ?? 0));
        for (int i = 0; i < nodes.Count; i++)
        {
            int at = leadIns != null ? leadIns.IndexOf(i) : -1;
            if (at < 0) { line.Add(nodes[i]); continue; }

            Vector3 axis = AxisAt(nodes, i);
            float   d    = Mathf.Max(0f, distances[at]);
            if (i > 0)               line.Add(nodes[i] - axis * d);
            line.Add(nodes[i]);
            if (i < nodes.Count - 1) line.Add(nodes[i] + axis * d);
        }
        return line;
    }

    /// <summary>
    /// The centre line of a pipe through <paramref name="nodes"/>, rounded at every node between
    /// its two ends. Each bend is cut into <see cref="BendSteps"/> pieces. Its radius is
    /// <paramref name="bendRadius"/>, eased tighter where the legs either side are too short to
    /// hold it, so two bends never overlap.
    /// </summary>
    public static List<Vector3> CentreLine(IList<Vector3> nodes, float bendRadius)
        => CentreLine(nodes, bendRadius, null, null);

    /// <summary>How many pieces a straight leg is cut into when its two ends are different thicknesses (was fixed at 8).</summary>
    public static int TaperSteps => GeneratedMeshComplexity.Current.PipeTaperSteps;

    /// <summary>
    /// The same centre line for a pipe that can be a different thickness at every node:
    /// <paramref name="thicknesses"/> is the thickness at each of <paramref name="nodes"/>, and
    /// each bend is rounded to its own node's. <paramref name="lineThicknesses"/> comes back
    /// with the thickness at every point of the line — eased from one node's to the next, level
    /// at each node, the way a river's width override eases.
    /// </summary>
    public static List<Vector3> CentreLine(IList<Vector3> nodes, IList<float> thicknesses,
                                           out List<float> lineThicknesses)
    {
        lineThicknesses = new List<float>();
        return CentreLine(nodes, 0f, thicknesses, lineThicknesses);
    }

    static List<Vector3> CentreLine(IList<Vector3> nodes, float bendRadius,
                                    IList<float> thick, List<float> lineThick)
    {
        var line = new List<Vector3>();
        if (nodes == null || nodes.Count == 0) return line;

        bool  tapered = thick != null && lineThick != null && thick.Count == nodes.Count;
        float Bend(int i)       => tapered ? thick[i] : bendRadius;
        float On(int leg, float t) =>
            tapered ? Mathf.Lerp(thick[leg], thick[leg + 1], Mathf.SmoothStep(0f, 1f, t)) : 0f;

        // Extra points down a straight leg whose two ends differ, so the taper follows the ease.
        void Taper(int leg, float from, float to)
        {
            if (!tapered || Mathf.Abs(thick[leg] - thick[leg + 1]) < 1e-5f) return;
            for (int j = 1; j < TaperSteps; j++)
            {
                float t = Mathf.Lerp(from, to, j / (float)TaperSteps);
                AddPoint(line, lineThick, Vector3.Lerp(nodes[leg], nodes[leg + 1], t), On(leg, t));
            }
        }

        AddPoint(line, lineThick, nodes[0], tapered ? thick[0] : 0f);
        float legStart = 0f;   // how far along the leg just begun the line has already reached
        for (int i = 1; i < nodes.Count - 1; i++)
        {
            Vector3 p  = nodes[i];
            float   tp = tapered ? thick[i] : 0f;
            Vector3 a  = p - nodes[i - 1];
            Vector3 b  = nodes[i + 1] - p;
            float   la = a.magnitude, lb = b.magnitude;
            if (la < 1e-5f || lb < 1e-5f) { Taper(i - 1, legStart, 1f); AddPoint(line, lineThick, p, tp); legStart = 0f; continue; }

            Vector3 da = a / la, db = b / lb;
            float   turn = Mathf.Acos(Mathf.Clamp(Vector3.Dot(da, db), -1f, 1f));
            if (turn < 0.01f) { Taper(i - 1, legStart, 1f); AddPoint(line, lineThick, p, tp); legStart = 0f; continue; }

            // How far back up each leg the bend starts, for a round bend of this radius.
            float d = Mathf.Max(0f, Bend(i)) * Mathf.Tan(Mathf.Min(turn, 3.0f) * 0.5f);
            d = Mathf.Min(d, la * 0.5f, lb * 0.5f);
            if (d < 1e-4f) { Taper(i - 1, legStart, 1f); AddPoint(line, lineThick, p, tp); legStart = 0f; continue; }

            float tFrom = 1f - d / la, tTo = d / lb;
            Taper(i - 1, legStart, tFrom);

            Vector3 from = p - da * d, to = p + db * d;
            float   thFrom = On(i - 1, tFrom), thTo = On(i, tTo);
            for (int k = 0; k <= BendSteps; k++)
            {
                float t = k / (float)BendSteps, s = 1f - t;
                AddPoint(line, lineThick, s * s * from + 2f * s * t * p + t * t * to,
                         s * s * thFrom + 2f * s * t * tp + t * t * thTo);
            }
            legStart = tTo;
        }
        if (nodes.Count >= 2) Taper(nodes.Count - 2, legStart, 1f);
        AddPoint(line, lineThick, nodes[nodes.Count - 1], tapered ? thick[nodes.Count - 1] : 0f);
        return line;
    }

    static void AddPoint(List<Vector3> line, List<float> lineThick, Vector3 p, float thickness)
    {
        if (line.Count > 0 && (line[line.Count - 1] - p).sqrMagnitude <= 1e-10f) return;
        line.Add(p);
        lineThick?.Add(thickness);
    }

    /// <summary>
    /// The thicknesses to go with <see cref="WithLeadIns"/>'s points: each lead-in takes its
    /// hub node's thickness, so the pipe is one thickness all the way through the hub.
    /// </summary>
    public static List<float> ThicknessesWithLeadIns(IList<float> thicknesses, int nodeCount, IList<int> leadIns)
    {
        var line = new List<float>(nodeCount + 2 * (leadIns?.Count ?? 0));
        for (int i = 0; i < nodeCount; i++)
        {
            bool lead = leadIns != null && leadIns.Contains(i);
            if (lead && i > 0)             line.Add(thicknesses[i]);
            line.Add(thicknesses[i]);
            if (lead && i < nodeCount - 1) line.Add(thicknesses[i]);
        }
        return line;
    }

    /// <summary>
    /// Where a support stands on the rounded centre line, and the way the pipe runs there. The
    /// support is placed on its straight leg first and then carried onto the nearest point of
    /// the centre line, so one sitting in a bend lands on the bend.
    /// </summary>
    public static void SupportOnLine(IList<Vector3> nodes, List<Vector3> line, Support support,
                                     out Vector3 position, out Vector3 tangent)
    {
        int     leg      = Mathf.Clamp(support.leg, 0, nodes.Count - 2);
        Vector3 straight = Vector3.Lerp(nodes[leg], nodes[leg + 1], Mathf.Clamp01(support.along));

        position = straight;
        tangent  = (nodes[leg + 1] - nodes[leg]).normalized;
        if (NearestOnLine(line, straight, out Vector3 q, out Vector3 t, out _, out _))
        {
            position = q;
            tangent  = t;
        }
    }

    /// <summary>
    /// <see cref="SupportOnLine"/>, also handing back the pipe's thickness where the support
    /// stands, off <paramref name="lineThicknesses"/> (one per point of the line).
    /// </summary>
    public static void SupportOnLine(IList<Vector3> nodes, List<Vector3> line, IList<float> lineThicknesses,
                                     Support support, out Vector3 position, out Vector3 tangent,
                                     out float thickness)
    {
        SupportOnLine(nodes, line, support, out position, out tangent);
        thickness = ThicknessNear(line, lineThicknesses, position);
    }

    /// <summary>The pipe's thickness on the centre line nearest <paramref name="point"/>.</summary>
    public static float ThicknessNear(List<Vector3> line, IList<float> lineThicknesses, Vector3 point)
    {
        if (lineThicknesses == null || lineThicknesses.Count == 0) return 0f;
        if (!NearestOnLine(line, point, out _, out _, out int seg, out float t)) return lineThicknesses[0];
        return Mathf.Lerp(lineThicknesses[seg], lineThicknesses[seg + 1], t);
    }

    // The nearest point of the centre line, the way the line runs there, and which piece of it
    // (from point seg to seg + 1) and how far along that piece it is.
    static bool NearestOnLine(List<Vector3> line, Vector3 point,
                              out Vector3 position, out Vector3 tangent, out int seg, out float along)
    {
        position = point; tangent = Vector3.right; seg = -1; along = 0f;

        float best = float.MaxValue;
        for (int i = 0; i < line.Count - 1; i++)
        {
            Vector3 a = line[i], ab = line[i + 1] - a;
            float   len2 = ab.sqrMagnitude;
            if (len2 < 1e-10f) continue;

            float   t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / len2);
            Vector3 q = a + ab * t;
            float   dist = (q - point).sqrMagnitude;
            if (dist >= best) continue;

            best     = dist;
            position = q;
            tangent  = ab / Mathf.Sqrt(len2);
            seg      = i;
            along    = t;
        }
        return seg >= 0;
    }

    /// <summary>
    /// Builds a pipe in its own frame, where y = 0 is the rim top the rivers are built from.
    /// <paramref name="nodes"/> are the pipe's centre-line points; <paramref name="stemsBottomY"/> is
    /// how far down the support stems go — or, with <paramref name="supportBottoms"/>, each
    /// support's own foot (the ground under it). Thicknesses are across: the pipe's outside, its wall,
    /// and the stem. The bend radius follows the pipe's thickness.
    ///
    /// Comes out carrying the river run stone shading — see <see cref="RiverMeshBuilder.ShadeAsStone"/>.
    ///
    /// <paramref name="lineNodes"/>, when given, is what the centre line is drawn through instead
    /// of the nodes — the nodes with each hub's lead-ins put in. Supports still stand on the
    /// nodes' own legs. <paramref name="hubs"/> are built on the pipe as they come.
    ///
    /// <paramref name="lineThicknesses"/>, when given, is the pipe's thickness at each point the
    /// centre line is drawn through (one per <paramref name="lineNodes"/>, or per node), in place
    /// of <paramref name="pipeThickness"/> everywhere; the pipe eases between them, its wall
    /// staying the one thickness.
    /// </summary>
    public static Mesh Build(IList<Vector3> nodes, IList<Support> supports,
                             float pipeThickness, float wallThickness,
                             float supportThickness, float ringOverhang, float stemsBottomY,
                             RiverRunShadingSettings shading = null,
                             IList<Vector3> lineNodes = null, IList<Hub> hubs = null,
                             IList<float> lineThicknesses = null, bool soulJuicePipe = false,
                             IList<float> supportBottoms = null)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris  = new List<int>();
        var parts = new List<int>();

        // The stone each part takes, as the NomKabar Structure Material Tuner's Pipes section says —
        // or its Soul Juice Pipes section, for a Soul Juice Pipe.
        var kinds = new List<float>();
        StoneFaceKind Choice(System.Func<RiverRunShadingSettings, StoneFaceKind> pipe,
                             System.Func<RiverRunShadingSettings, StoneFaceKind> soulJuice) =>
            shading == null ? StoneFaceKind.Auto : soulJuicePipe ? soulJuice(shading) : pipe(shading);

        float wall  = Mathf.Max(0f, wallThickness);
        float stemR = Mathf.Max(0.0025f, supportThickness * 0.5f);

        // The pipe's outside radius at each point of the centre line.
        var   through = lineNodes ?? nodes;
        bool  tapered = lineThicknesses != null && lineThicknesses.Count == through.Count;
        List<Vector3> line;
        var outers = new List<float>();
        if (tapered)
        {
            line = CentreLine(through, lineThicknesses, out var thick);
            foreach (float t in thick) outers.Add(Mathf.Max(0.005f, t * 0.5f));
        }
        else
        {
            float r = Mathf.Max(0.005f, pipeThickness * 0.5f);
            line = CentreLine(through, r * 2f);
            foreach (var _ in line) outers.Add(r);
        }
        var inners = new List<float>(outers.Count);
        foreach (float o in outers) inners.Add(Mathf.Max(0f, o - wall));
        float OuterAt(Vector3 p) => tapered ? Mathf.Max(0.005f, ThicknessNear(line, outers, p))
                                            : outers.Count > 0 ? outers[0] : 0.005f;

        if (line.Count >= 2)
        {
            AppendTube(verts, norms, tris, line, outers, inners,
                       kinds, Choice(s => s.pipeOutside, s => s.soulJuicePipeOutside),
                       Choice(s => s.pipeInside, s => s.soulJuicePipeInside));
            StoneFaces.Part(parts, tris, 0);
            PartLabels.Mark("Pipe", verts, tris);

            if (hubs != null)
            {
                foreach (var hub in hubs)
                {
                    Vector3 axis = hub.axis.sqrMagnitude > 1e-8f ? hub.axis.normalized : Vector3.right;
                    float   sr   = Mathf.Max(0.001f, hub.sleeveRadius);

                    AppendRing(verts, norms, tris, hub.centre, axis, OuterAt(hub.centre), sr, Mathf.Max(0.0005f, hub.sleeveThickness * 0.5f));
                    StoneFaces.Tag(kinds, tris, Choice(s => s.pipeHubSleeve, s => s.soulJuicePipeHubSleeve));
                    StoneFaces.Part(parts, tris, 3);
                    PartLabels.Mark("Hub Sleeve", verts, tris);

                    // Out of the sleeve at a right angle, from just under the sleeve's surface at
                    // the ring's edge, so no gap shows round its foot.
                    float rr   = Mathf.Max(0.001f, hub.ringRadius);
                    float foot = Mathf.Sqrt(Mathf.Max(0f, sr * sr - rr * rr)) * 0.95f;
                    var   ring = new List<Vector3> { hub.centre + hub.ringDir * foot, hub.RingFace };
                    AppendTube(verts, norms, tris, ring, rr, 0f,
                               kinds, Choice(s => s.pipeHubRing, s => s.soulJuicePipeHubRing),
                               Choice(s => s.pipeHubRing, s => s.soulJuicePipeHubRing), HubSides);
                    StoneFaces.Part(parts, tris, 4);
                    PartLabels.Mark("Hub Ring", verts, tris);
                }
            }

            if (supports != null)
            {
                for (int k = 0; k < supports.Count; k++)
                {
                    var   support = supports[k];
                    float bottomY = SupportBottom(supportBottoms, k, stemsBottomY);
                    SupportOnLine(nodes, line, support, out Vector3 at, out Vector3 along);
                    float outer = OuterAt(at);

                    if (ringOverhang > 0.0001f)
                    {
                        AppendRing(verts, norms, tris, at, along, outer, outer + ringOverhang, stemR);
                        StoneFaces.Tag(kinds, tris, Choice(s => s.pipeRings, s => s.soulJuicePipeRings));
                        StoneFaces.Part(parts, tris, 1);
                        PartLabels.Mark("Ring", verts, tris);
                    }

                    // Up to the underside of the pipe; the ring covers the join. A pipe on a slope
                    // is deeper measured straight down, so the stem reaches further to meet it.
                    float level = Mathf.Max(0.2f, new Vector2(along.x, along.z).magnitude);
                    float top   = at.y - outer / level;
                    if (top > bottomY)
                    {
                        AppendStem(verts, norms, tris, new Vector3(at.x, bottomY, at.z), top - bottomY, stemR);
                        StoneFaces.Tag(kinds, tris, Choice(s => s.pipeStems, s => s.soulJuicePipeStems));
                        StoneFaces.Part(parts, tris, 2);
                        PartLabels.Mark("Support", verts, tris);
                    }
                }
            }
        }

        var mesh = new Mesh { name = "Pipe" };
        mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();

        // River run stone shading, the waterline placed off the rim top at y = 0.
        return RiverMeshBuilder.ShadeAsStone(mesh, 0f, 0f, kinds, parts,
                                             designation: soulJuicePipe ? StoneDesignation.SoulJuicePipes
                                                           : StoneDesignation.Pipes);
    }

    /// <summary>
    /// One straight piece of a pipe's collision: a capsule of this radius running from
    /// <see cref="from"/> to <see cref="to"/>, in the same frame the mesh is built in.
    /// </summary>
    public struct Rod
    {
        public Vector3 from;
        public Vector3 to;
        public float   radius;
    }

    // Support k's foot: its own when given, else the one for every stem.
    static float SupportBottom(IList<float> supportBottoms, int k, float all)
        => supportBottoms != null && k < supportBottoms.Count ? supportBottoms[k] : all;

    /// <summary>
    /// The pipe as a handful of capsules rather than its mesh: one down each leg, one down
    /// each support stem. Takes the same arguments <see cref="Build"/> does, so a pipe and
    /// its collision always come out of the same numbers.
    ///
    /// The legs are taken straight from the nodes, not from the rounded centre line, so a
    /// bend is covered by the two capsules meeting at the node rather than cut into pieces.
    /// It reaches a little past the outside of a sharp bend, which is what wanting few
    /// capsules costs.
    ///
    /// <paramref name="nodeThicknesses"/>, when given, is the pipe's thickness at each node; a
    /// leg's capsule is as thick as the thicker of its two ends.
    /// </summary>
    public static List<Rod> CollisionRods(IList<Vector3> nodes, IList<Support> supports,
                                          float pipeThickness, float supportThickness,
                                          float stemsBottomY, IList<float> nodeThicknesses = null,
                                          IList<float> supportBottoms = null)
    {
        var rods = new List<Rod>();
        if (nodes == null || nodes.Count < 2) return rods;

        bool  tapered = nodeThicknesses != null && nodeThicknesses.Count == nodes.Count;
        float outerAll = Mathf.Max(0.005f, pipeThickness * 0.5f);
        float stemR = Mathf.Max(0.0025f, supportThickness * 0.5f);
        float OuterOf(float thickness) => Mathf.Max(0.005f, thickness * 0.5f);

        for (int i = 0; i < nodes.Count - 1; i++)
        {
            if ((nodes[i + 1] - nodes[i]).sqrMagnitude < 1e-8f) continue;
            float r = tapered ? OuterOf(Mathf.Max(nodeThicknesses[i], nodeThicknesses[i + 1])) : outerAll;
            rods.Add(new Rod { from = nodes[i], to = nodes[i + 1], radius = r });
        }

        if (supports == null) return rods;

        List<float> lineThick = null;
        var line = tapered ? CentreLine(nodes, nodeThicknesses, out lineThick) : CentreLine(nodes, outerAll * 2f);
        if (line.Count < 2) return rods;

        for (int k = 0; k < supports.Count; k++)
        {
            var   support = supports[k];
            float bottomY = SupportBottom(supportBottoms, k, stemsBottomY);
            SupportOnLine(nodes, line, support, out Vector3 at, out Vector3 along);
            float outer = tapered ? OuterOf(ThicknessNear(line, lineThick, at)) : outerAll;

            // The same reach up to the pipe's underside the stem itself is built with.
            float level = Mathf.Max(0.2f, new Vector2(along.x, along.z).magnitude);
            float top   = at.y - outer / level;
            if (top <= bottomY) continue;

            rods.Add(new Rod
            {
                from   = new Vector3(at.x, bottomY, at.z),
                to     = new Vector3(at.x, top,     at.z),
                radius = stemR,
            });
        }

        return rods;
    }

    // ── The pipe: an outside, an inside, and a flat ring closing each open end ──
    internal static void AppendTube(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                           List<Vector3> line, float outer, float inner,
                           List<float> kinds, StoneFaceKind outsideKind, StoneFaceKind insideKind,
                           int sides = 0)   // 0 = PipeSides
    {
        var outers = new float[line.Count];
        var inners = new float[line.Count];
        for (int i = 0; i < line.Count; i++) { outers[i] = outer; inners[i] = inner; }
        AppendTube(verts, norms, tris, line, outers, inners, kinds, outsideKind, insideKind, sides);
    }

    // The same, its outside and inside radius set at each point of the line.
    internal static void AppendTube(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                           List<Vector3> line, IList<float> outers, IList<float> inners,
                           List<float> kinds, StoneFaceKind outsideKind, StoneFaceKind insideKind,
                           int sides = 0)   // 0 = PipeSides
    {
        if (sides <= 0) sides = PipeSides;
        int count = line.Count;

        // The way the pipe runs at each point: along the leg at the two ends, halfway between
        // the pieces either side everywhere else.
        var tangents = new Vector3[count];
        for (int i = 0; i < count; i++)
        {
            Vector3 back = i > 0         ? (line[i] - line[i - 1]).normalized : Vector3.zero;
            Vector3 fwd  = i < count - 1 ? (line[i + 1] - line[i]).normalized : Vector3.zero;
            Vector3 t    = back + fwd;
            tangents[i]  = t.sqrMagnitude > 1e-8f ? t.normalized : (fwd.sqrMagnitude > 0f ? fwd : back);
        }

        // A frame carried along the pipe without twisting, starting from straight up.
        var ups = new Vector3[count];
        ups[0] = StartUp(tangents[0]);
        for (int i = 1; i < count; i++)
        {
            Vector3 u = Quaternion.FromToRotation(tangents[i - 1], tangents[i]) * ups[i - 1];
            ups[i]    = Vector3.ProjectOnPlane(u, tangents[i]).normalized;
        }

        bool hollow = false;
        for (int i = 0; i < count; i++) hollow |= inners[i] > 0.001f;

        // The outside all the way along, then the inside, so each can take its own stone.
        for (int i = 0; i < count - 1; i++)
        {
            float o0 = outers[i], o1 = outers[i + 1];
            for (int k = 0; k < sides; k++)
            {
                Vector3 n0a = Around(tangents[i],     ups[i],     k, sides), n0b = Around(tangents[i],     ups[i],     k + 1, sides);
                Vector3 n1a = Around(tangents[i + 1], ups[i + 1], k, sides), n1b = Around(tangents[i + 1], ups[i + 1], k + 1, sides);

                Quad(verts, norms, tris,
                     line[i] + n0a * o0, line[i] + n0b * o0,
                     line[i + 1] + n1b * o1, line[i + 1] + n1a * o1,
                     n0a, n0b, n1b, n1a);
            }
        }
        StoneFaces.Tag(kinds, tris, outsideKind);

        if (hollow)
        {
            for (int i = 0; i < count - 1; i++)
            {
                float i0 = inners[i], i1 = inners[i + 1];
                for (int k = 0; k < sides; k++)
                {
                    Vector3 n0a = Around(tangents[i],     ups[i],     k, sides), n0b = Around(tangents[i],     ups[i],     k + 1, sides);
                    Vector3 n1a = Around(tangents[i + 1], ups[i + 1], k, sides), n1b = Around(tangents[i + 1], ups[i + 1], k + 1, sides);

                    Quad(verts, norms, tris,
                         line[i] + n0a * i0, line[i] + n0b * i0,
                         line[i + 1] + n1b * i1, line[i + 1] + n1a * i1,
                         -n0a, -n0b, -n1b, -n1a);
                }
            }
            StoneFaces.Tag(kinds, tris, insideKind);
        }

        // The flat ends take the outside's stone.
        EndFace(verts, norms, tris, line[0],         -tangents[0],         tangents[0],         ups[0],         outers[0],         inners[0],         sides);
        EndFace(verts, norms, tris, line[count - 1],  tangents[count - 1], tangents[count - 1], ups[count - 1], outers[count - 1], inners[count - 1], sides);
        StoneFaces.Tag(kinds, tris, outsideKind);
    }

    // The flat end of the pipe: a ring between the outside and inside, or a disc when solid.
    static void EndFace(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                        Vector3 centre, Vector3 facing, Vector3 tangent, Vector3 up,
                        float outer, float inner, int sides)
    {
        for (int k = 0; k < sides; k++)
        {
            Vector3 a = Around(tangent, up, k, sides), b = Around(tangent, up, k + 1, sides);
            if (inner > 0.001f)
                Quad(verts, norms, tris,
                     centre + a * inner, centre + b * inner, centre + b * outer, centre + a * outer,
                     facing, facing, facing, facing);
            else
                Tri(verts, norms, tris, centre, centre + a * outer, centre + b * outer, facing);
        }
    }

    // ── A ring round the pipe: its outside, and a flat face at each end down onto the pipe ──
    static void AppendRing(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                           Vector3 centre, Vector3 along, float pipeOuter, float ringOuter, float halfLength)
    {
        Vector3 up = StartUp(along);
        Vector3 a0 = centre - along * halfLength, a1 = centre + along * halfLength;

        // The ends tuck just under the pipe's flats, so no slit shows between them.
        float tuck = pipeOuter * Mathf.Cos(Mathf.PI / PipeSides) * 0.98f;

        for (int k = 0; k < PipeSides; k++)
        {
            Vector3 na = Around(along, up, k), nb = Around(along, up, k + 1);
            Quad(verts, norms, tris,
                 a0 + na * ringOuter, a0 + nb * ringOuter, a1 + nb * ringOuter, a1 + na * ringOuter,
                 na, nb, nb, na);
            Quad(verts, norms, tris,
                 a0 + na * tuck, a0 + nb * tuck, a0 + nb * ringOuter, a0 + na * ringOuter,
                 -along, -along, -along, -along);
            Quad(verts, norms, tris,
                 a1 + na * tuck, a1 + nb * tuck, a1 + nb * ringOuter, a1 + na * ringOuter,
                 along, along, along, along);
        }
    }

    // ── A support stem: an upright cylinder, open at both ends (the bottom is lost below, the
    //    top inside the ring) ──
    static void AppendStem(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                           Vector3 basePos, float height, float radius)
    {
        Vector3 top = basePos + Vector3.up * height;
        for (int k = 0; k < StemSides; k++)
        {
            float   a0 = k * Mathf.PI * 2f / StemSides, a1 = (k + 1) * Mathf.PI * 2f / StemSides;
            Vector3 n0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
            Vector3 n1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
            Quad(verts, norms, tris,
                 basePos + n0 * radius, basePos + n1 * radius, top + n1 * radius, top + n0 * radius,
                 n0, n1, n1, n0);
        }
    }

    // Straight up, flattened onto the plane across the pipe — or across the world when the pipe
    // itself runs straight up.
    static Vector3 StartUp(Vector3 tangent)
    {
        Vector3 up = Vector3.ProjectOnPlane(Vector3.up, tangent);
        if (up.sqrMagnitude < 1e-6f) up = Vector3.ProjectOnPlane(Vector3.forward, tangent);
        return up.normalized;
    }

    // The direction out from the centre to corner k of the pipe's cross-section. The corners
    // start at straight up, so no flat of a level pipe faces straight up — a dead-flat face
    // would read to the stone shading as a rim and draw a seam down the pipe.
    static Vector3 Around(Vector3 tangent, Vector3 up, int k, int sides = 0)   // 0 = PipeSides
    {
        if (sides <= 0) sides = PipeSides;
        float   a    = k * Mathf.PI * 2f / sides;
        Vector3 side = Vector3.Cross(tangent, up);
        return up * Mathf.Cos(a) + side * Mathf.Sin(a);
    }

    static void Quad(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                     Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3,
                     Vector3 n0, Vector3 n1, Vector3 n2, Vector3 n3)
    {
        int v = verts.Count;
        verts.Add(p0); verts.Add(p1); verts.Add(p2); verts.Add(p3);
        norms.Add(n0); norms.Add(n1); norms.Add(n2); norms.Add(n3);
        AddTri(tris, verts, norms, v, v + 1, v + 2);
        AddTri(tris, verts, norms, v, v + 2, v + 3);
    }

    static void Tri(List<Vector3> verts, List<Vector3> norms, List<int> tris,
                    Vector3 p0, Vector3 p1, Vector3 p2, Vector3 n)
    {
        int v = verts.Count;
        verts.Add(p0); verts.Add(p1); verts.Add(p2);
        norms.Add(n);  norms.Add(n);  norms.Add(n);
        AddTri(tris, verts, norms, v, v + 1, v + 2);
    }

    // One triangle, wound so its face points the way its vertices' normals do — the same test
    // LollipopTower uses, so the corner order above only has to go round.
    static void AddTri(List<int> tris, List<Vector3> verts, List<Vector3> norms, int a, int b, int c)
    {
        Vector3 face = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
        if (face.sqrMagnitude < 1e-14f) return;
        Vector3 n = norms[a] + norms[b] + norms[c];
        if (Vector3.Dot(face, n) >= 0f) { tris.Add(a); tris.Add(b); tris.Add(c); }
        else                            { tris.Add(a); tris.Add(c); tris.Add(b); }
    }
}
