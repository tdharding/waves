using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Lit Areas: whether the light reaches a circle on the ground or the water, and if not, what is
/// in the way. A line goes from the light to the circle's middle and to points round its edge,
/// and each line is tested against the same drawn meshes the shadow bake casts from
/// (<see cref="LevelSelectShadowBaker.CasterParents"/>), so what blocks a line here is what puts
/// the circle in shadow once the shadows are baked again.
///
/// The thing in the way is named as the piece the designer builds it as — a wall, a river run,
/// or anything else under the world's containers — with its crossing points.
///
/// The lines are tested triangle by triangle against the meshes in the open scene, not against
/// colliders: a handful of lines is quick enough, and a mesh with no collider still blocks.
/// </summary>
public static class LevelSelectLitAreas
{
    /// <summary>How many lines go to the circle's edge, besides the one to its middle.</summary>
    public const int EdgeLines = 16;

    public enum PieceKind { Wall, Run, Other }

    /// <summary>One thing standing between the light and a circle, and where the lines cross it.</summary>
    public class Blocker
    {
        public PieceKind    kind;
        public GameObject   piece;     // the wall's or the run's object, or the thing itself
        public string       label;
        public WallMesh     wall;
        public RiverRunMesh run;
        public int          linesBlocked;               // lines it is the first thing on
        public List<Vector3> crossings = new List<Vector3>(); // every point a line meets it
    }

    /// <summary>One line from the light to a point on the circle.</summary>
    public struct Line
    {
        public Vector3 target;
        public bool    blocked;
        public Vector3 firstHit;   // where the light first meets something, when blocked
    }

    public class Result
    {
        public List<Line>    lines = new List<Line>();
        public List<Blocker> blockers = new List<Blocker>();   // the most lines first
        public Vector3       lightFrom;

        public int  Blocked { get { int n = 0; foreach (var l in lines) if (l.blocked) n++; return n; } }
        public bool Lit => Blocked == 0;
        public Blocker First => blockers.Count > 0 ? blockers[0] : null;
    }

    // ─────────────────────────────────────────────
    // THE WORLD'S MESHES
    // ─────────────────────────────────────────────

    private class Drawn
    {
        public Renderer  renderer;
        public Bounds    bounds;
        public Matrix4x4 toLocal;
        public Mesh      mesh;
        public bool      water;
    }

    private static List<Drawn> _drawn;
    private static Scene       _drawnScene;
    private static readonly Dictionary<Mesh, (Vector3[] verts, int[] tris)> MeshData =
        new Dictionary<Mesh, (Vector3[], int[])>();

    /// <summary>Forgets the meshes read so far — the next check reads the world afresh.</summary>
    public static void Forget()
    {
        _drawn = null;
        MeshData.Clear();
    }

    private static List<Drawn> World(Scene scene)
    {
        if (_drawn != null && _drawnScene == scene) return _drawn;

        _drawn      = new List<Drawn>();
        _drawnScene = scene;
        int water   = LayerMask.NameToLayer("Water");

        foreach (var root in scene.GetRootGameObjects())
        {
            if (System.Array.IndexOf(LevelSelectShadowBaker.CasterParents, root.name) < 0) continue;
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled) continue;
                if (!r.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null) continue;
                _drawn.Add(new Drawn
                {
                    renderer = r,
                    bounds   = r.bounds,
                    toLocal  = r.worldToLocalMatrix,
                    mesh     = mf.sharedMesh,
                    water    = water >= 0 && r.gameObject.layer == water,
                });
            }
        }
        return _drawn;
    }

    private static (Vector3[] verts, int[] tris) DataOf(Mesh mesh)
    {
        if (MeshData.TryGetValue(mesh, out var data)) return data;

        var tris = new List<int>();
        for (int s = 0; s < mesh.subMeshCount; s++)
            if (mesh.GetTopology(s) == MeshTopology.Triangles)
                tris.AddRange(mesh.GetTriangles(s));
        data = (mesh.vertices, tris.ToArray());
        MeshData[mesh] = data;
        return data;
    }

    // ─────────────────────────────────────────────
    // LINES
    // ─────────────────────────────────────────────

    private struct Crossing
    {
        public float    along;   // 0 at the line's start, 1 at its end
        public Vector3  point;
        public Renderer renderer;
    }

    /// <summary>Every point the line from a to b meets a drawn mesh, nearest a first.</summary>
    private static List<Crossing> Cross(List<Drawn> world, Vector3 a, Vector3 b, bool withWater)
    {
        var found = new List<Crossing>();
        Vector3 d = b - a;
        float length = d.magnitude;
        if (length < 1e-6f) return found;
        var ray = new Ray(a, d / length);

        foreach (var w in world)
        {
            if (w.water && !withWater) continue;
            if (!w.bounds.IntersectRay(ray, out float enter) || enter > length) continue;

            // In the mesh's own space, the line kept un-normalised so "along" stays 0..1.
            Vector3 o   = w.toLocal.MultiplyPoint3x4(a);
            Vector3 dir = w.toLocal.MultiplyPoint3x4(b) - o;
            var (verts, tris) = DataOf(w.mesh);
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                if (!Meets(o, dir, verts[tris[t]], verts[tris[t + 1]], verts[tris[t + 2]], out float along))
                    continue;
                if (along > 1f) continue;
                found.Add(new Crossing { along = along, point = a + d * along, renderer = w.renderer });
            }
        }

        found.Sort((x, y) => x.along.CompareTo(y.along));
        return found;
    }

    // Möller–Trumbore, both sides — a wall's back face blocks the light as well as its front.
    private static bool Meets(Vector3 o, Vector3 dir, Vector3 a, Vector3 b, Vector3 c, out float along)
    {
        along = 0f;
        Vector3 e1 = b - a, e2 = c - a;
        Vector3 p = Vector3.Cross(dir, e2);
        float det = Vector3.Dot(e1, p);
        if (Mathf.Abs(det) < 1e-14f) return false;
        float inv = 1f / det;
        Vector3 s = o - a;
        float u = Vector3.Dot(s, p) * inv;
        if (u < 0f || u > 1f) return false;
        Vector3 q = Vector3.Cross(s, e1);
        float v = Vector3.Dot(dir, q) * inv;
        if (v < 0f || u + v > 1f) return false;
        along = Vector3.Dot(e2, q) * inv;
        return along > 0f;
    }

    /// <summary>Where a click in the scene view lands on the drawn world, water included.</summary>
    public static bool Pick(Scene scene, Ray ray, out Vector3 point)
    {
        point = default;
        var hits = Cross(World(scene), ray.origin, ray.origin + ray.direction * 100000f, true);
        if (hits.Count == 0) return false;
        point = hits[0].point;
        return true;
    }

    // The ground or water under a point of the circle's edge — the surface nearest the circle's
    // own height, so a wall standing over the edge doesn't lift the point onto its top.
    private static Vector3 OnSurface(List<Drawn> world, Vector3 p, float reach)
    {
        var hits = Cross(world, p + Vector3.up * reach, p - Vector3.up * reach, true);
        if (hits.Count == 0) return p;
        Vector3 best = hits[0].point;
        foreach (var h in hits)
            if (Mathf.Abs(h.point.y - p.y) < Mathf.Abs(best.y - p.y)) best = h.point;
        return best;
    }

    /// <summary>The circle's middle and its edge points, set down on the ground or water.</summary>
    public static List<Vector3> Targets(Scene scene, LevelSelectLight.LitArea area)
    {
        var world = World(scene);
        var list  = new List<Vector3> { area.centre };
        if (area.radius <= 1e-5f) return list;
        for (int i = 0; i < EdgeLines; i++)
        {
            float a = i * Mathf.PI * 2f / EdgeLines;
            var edge = area.centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * area.radius;
            list.Add(OnSurface(world, edge, Mathf.Max(area.radius, 0.05f)));
        }
        return list;
    }

    /// <summary>Traces every line of a circle against the world and names what is in the way.</summary>
    public static Result Check(LevelSelectLight light, LevelSelectLight.LitArea area)
    {
        var scene  = light.gameObject.scene;
        var world  = World(scene);
        var result = new Result { lightFrom = light.transform.position };
        var byPiece = new Dictionary<GameObject, Blocker>();

        foreach (var target in Targets(scene, area))
        {
            Vector3 from  = result.lightFrom;
            float   reach = Vector3.Distance(from, target);
            // Stop just short of the target, so the ground it stands on doesn't count.
            float   shy   = Mathf.Max(1e-4f, reach * 1e-5f);
            var     hits  = Cross(world, from, Vector3.MoveTowards(target, from, shy), false);

            var line = new Line { target = target, blocked = hits.Count > 0 };
            if (line.blocked) line.firstHit = hits[0].point;
            result.lines.Add(line);

            bool first = true;
            foreach (var h in hits)
            {
                var piece = PieceOf(h.renderer, out var kind, out var wall, out var run);
                if (!byPiece.TryGetValue(piece, out var b))
                {
                    b = new Blocker { kind = kind, piece = piece, wall = wall, run = run, label = LabelOf(piece, kind) };
                    byPiece[piece] = b;
                }
                b.crossings.Add(h.point);
                if (first) b.linesBlocked++;
                first = false;
            }
        }

        result.blockers.AddRange(byPiece.Values);
        // The thing blocking the most lines first; on a tie, the one the light meets first.
        result.blockers.Sort((x, y) => y.linesBlocked != x.linesBlocked
            ? y.linesBlocked.CompareTo(x.linesBlocked)
            : Nearest(x, result.lightFrom).CompareTo(Nearest(y, result.lightFrom)));
        return result;
    }

    private static float Nearest(Blocker b, Vector3 from)
    {
        float best = float.MaxValue;
        foreach (var p in b.crossings) best = Mathf.Min(best, Vector3.Distance(from, p));
        return best;
    }

    // ─────────────────────────────────────────────
    // WHAT IT IS
    // ─────────────────────────────────────────────

    // A wall's chunks belong to the wall — its towers don't, they are something else to open.
    // A run's walkways and rim nodes are children of the run, so they count as the run.
    private static GameObject PieceOf(Renderer r, out PieceKind kind, out WallMesh wall, out RiverRunMesh run)
    {
        wall = r.GetComponentInParent<WallMesh>();
        run  = null;
        if (wall != null)
        {
            var towers = wall.transform.Find("Towers");
            if (towers == null || !r.transform.IsChildOf(towers))
            {
                kind = PieceKind.Wall;
                return wall.gameObject;
            }
            wall = null;
        }

        run = r.GetComponentInParent<RiverRunMesh>();
        if (run != null)
        {
            kind = PieceKind.Run;
            return run.gameObject;
        }

        // Anything else: the object standing straight under its container.
        kind = PieceKind.Other;
        var t = r.transform;
        while (t.parent != null && t.parent.parent != null) t = t.parent;
        return t.gameObject;
    }

    private static string LabelOf(GameObject piece, PieceKind kind)
    {
        switch (kind)
        {
            case PieceKind.Wall: return $"wall {piece.name}";
            case PieceKind.Run:  return $"river run {piece.name}";
            default:
                var root = piece.transform.root;
                return root != piece.transform ? $"{piece.name} ({root.name})" : piece.name;
        }
    }
}
