using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — the Fog Repeller tick every placed piece carries, on by default:
/// spikes, freestanding structures, NomKabar trees, blob structures, structure spheres and lake
/// islands on the Level Select; structures, outposts and fish bowl towers in an interior.
///
/// Ticked, the piece pushes fog away as a spike does, with the FogMap's Rock numbers. Spikes and
/// the Level Select's structures keep the repellers they already had (a spike's base radius, a
/// structure's own size or Override Radius); every other piece gets a <see cref="PlacedFogRepeller"/>
/// whose circles are measured here off its own meshes (<see cref="ApplyFogRepel"/>).
///
///   seen from above ........ every mesh under the piece is laid flat on a grid, and the grid's
///                            filled cells are covered by a few circles, biggest first
///   only what's worth it ... a circle that would cover less than a small share of the piece
///                            (a thin arm, a corner) is left out, and there are never many
///   its whole height ....... each circle stands from the piece's lowest point to its highest,
///                            for the Fog Map's height window
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // THE TICK
    // ─────────────────────────────────────────────

    protected static readonly GUIContent FogRepelLabel = new GUIContent("Fog Repeller",
        "Pushes fog away from it, as a spike does — the FogMap's Rock numbers.");

    /// <summary>The Fog Repeller tick on its own, for a panel that writes the value back itself.</summary>
    protected static bool FogRepelField(bool on) => EditorGUILayout.Toggle(FogRepelLabel, on);

    /// <summary>The Fog Repeller tick in a piece's panel, written into the piece. True when it was just changed.</summary>
    protected bool FogRepelToggle(ref bool fogRepel)
    {
        bool on = FogRepelField(fogRepel);
        if (on == fogRepel) return false;

        Undo.RecordObject(DesignData, "Change Fog Repeller");
        fogRepel = on;
        MarkDirty();
        return true;
    }

    // ─────────────────────────────────────────────
    // ONTO THE PIECE'S OBJECT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Writes a piece's Fog Repeller onto its object, once its meshes are built: ticked, a
    /// <see cref="PlacedFogRepeller"/> measured off them; unticked, none.
    /// <paramref name="recordUndo"/> is false for an object just made that its own creation's undo
    /// already takes away. <paramref name="aboveY"/>, when given, is a world height only what stands
    /// above is measured from — the water, for a piece whose ground runs on down under it.
    /// </summary>
    protected static void ApplyFogRepel(GameObject go, bool on, bool recordUndo = true, float? aboveY = null)
    {
        if (go == null) return;

        var fog = go.GetComponent<PlacedFogRepeller>();
        if (!on)
        {
            if (fog == null) return;
            if (recordUndo) Undo.DestroyObjectImmediate(fog);
            else            Object.DestroyImmediate(fog);
            return;
        }

        var circles = MeasureFogFootprint(go, out float top, aboveY);

        if (fog == null)    fog = recordUndo ? Undo.AddComponent<PlacedFogRepeller>(go) : go.AddComponent<PlacedFogRepeller>();
        else if (recordUndo) Undo.RecordObject(fog, "Fog Repeller");
        fog.Configure(circles, top);
        EditorUtility.SetDirty(fog);
    }

    // ─────────────────────────────────────────────
    // MEASURING THE PIECE
    // ─────────────────────────────────────────────

    private const int   FogFootprintCells      = 24;     // grid cells across the piece's longer side
    private const int   FogFootprintMaxCircles = 8;      // each one counts against the Repel and Mask Limits
    private const float FogFootprintMinShare   = 0.03f;  // the least of the piece a circle after the first must cover

    /// <summary>
    /// The circles covering a piece seen from above, in its own frame, and how far its top stands
    /// above its lowest point. Measured in world units round the piece's position and turn, so a
    /// scale on its object doesn't stretch them. <paramref name="aboveY"/>: see <see cref="ApplyFogRepel"/>.
    /// </summary>
    protected static List<PlacedFogRepeller.Circle> MeasureFogFootprint(GameObject go, out float top,
                                                                        float? aboveY = null)
    {
        var circles = new List<PlacedFogRepeller.Circle>();
        top = 0f;
        if (go == null) return circles;

        var root    = go.transform;
        var frame   = Matrix4x4.TRS(root.position, root.rotation, Vector3.one);
        var toFrame = frame.inverse;
        float cut   = aboveY.HasValue
                    ? toFrame.MultiplyPoint3x4(new Vector3(root.position.x, aboveY.Value, root.position.z)).y
                    : float.MinValue;

        // ── Every visible mesh's triangles, laid in the piece's frame, three corners each ──
        var corners = new List<Vector3>();
        var clipped = new List<Vector3>(4);
        foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
        {
            var mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable || filter.GetComponent<Renderer>() == null) continue;

            var toPiece = toFrame * filter.transform.localToWorldMatrix;
            var verts   = mesh.vertices;
            var tri     = mesh.triangles;
            for (int t = 0; t + 2 < tri.Length; t += 3)
            {
                Vector3 a = toPiece.MultiplyPoint3x4(verts[tri[t]]);
                Vector3 b = toPiece.MultiplyPoint3x4(verts[tri[t + 1]]);
                Vector3 c = toPiece.MultiplyPoint3x4(verts[tri[t + 2]]);
                if (a.y >= cut && b.y >= cut && c.y >= cut) { corners.Add(a); corners.Add(b); corners.Add(c); continue; }

                // Part above the cut: what's left of the triangle, fanned back into triangles.
                ClipAbove(a, b, c, cut, clipped);
                for (int k = 1; k + 1 < clipped.Count; k++)
                {
                    corners.Add(clipped[0]); corners.Add(clipped[k]); corners.Add(clipped[k + 1]);
                }
            }
        }
        if (corners.Count < 3) return circles;

        float   minY = float.MaxValue, maxY = float.MinValue;
        Vector2 lo   = new Vector2(float.MaxValue, float.MaxValue), hi = new Vector2(float.MinValue, float.MinValue);
        foreach (var p in corners)
        {
            minY = Mathf.Min(minY, p.y);  maxY = Mathf.Max(maxY, p.y);
            lo   = Vector2.Min(lo, new Vector2(p.x, p.z));
            hi   = Vector2.Max(hi, new Vector2(p.x, p.z));
        }
        Vector2 size = hi - lo;
        float   span = Mathf.Max(size.x, size.y);
        if (span < 1e-5f) return circles;
        top = maxY - minY;

        // ── The grid: a cell is filled where any triangle covers it ──
        float cell = span / FogFootprintCells;
        int   nx   = Mathf.Max(1, Mathf.CeilToInt(size.x / cell));
        int   nz   = Mathf.Max(1, Mathf.CeilToInt(size.y / cell));
        var   full = new bool[nx * nz];

        void Mark(Vector2 p)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt((p.x - lo.x) / cell), 0, nx - 1);
            int j = Mathf.Clamp(Mathf.FloorToInt((p.y - lo.y) / cell), 0, nz - 1);
            full[j * nx + i] = true;
        }

        void MarkEdge(Vector2 p, Vector2 q)
        {
            int steps = Mathf.CeilToInt(Vector2.Distance(p, q) / (cell * 0.5f));
            for (int s = 1; s < steps; s++) Mark(Vector2.Lerp(p, q, (float)s / steps));
        }

        float flat = cell * cell * 1e-6f;
        for (int t = 0; t + 2 < corners.Count; t += 3)
        {
            Vector3 a3 = corners[t], b3 = corners[t + 1], c3 = corners[t + 2];
            Vector2 a = new Vector2(a3.x, a3.z), b = new Vector2(b3.x, b3.z), c = new Vector2(c3.x, c3.z);

            // Corners and edges, so a triangle thinner than a cell still fills the cells it crosses.
            Mark(a); Mark(b); Mark(c);
            MarkEdge(a, b); MarkEdge(b, c); MarkEdge(c, a);

            // The cells whose middles it covers — none for one seen edge on (a wall's side).
            if (Mathf.Abs(Cross(b - a, c - a)) < flat) continue;
            Vector2 tMin = Vector2.Min(a, Vector2.Min(b, c)), tMax = Vector2.Max(a, Vector2.Max(b, c));
            int i0 = Mathf.Clamp(Mathf.FloorToInt((tMin.x - lo.x) / cell), 0, nx - 1);
            int i1 = Mathf.Clamp(Mathf.FloorToInt((tMax.x - lo.x) / cell), 0, nx - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt((tMin.y - lo.y) / cell), 0, nz - 1);
            int j1 = Mathf.Clamp(Mathf.FloorToInt((tMax.y - lo.y) / cell), 0, nz - 1);
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                if (full[j * nx + i]) continue;
                var mid = new Vector2(lo.x + (i + 0.5f) * cell, lo.y + (j + 0.5f) * cell);
                if (InTriangle(mid, a, b, c)) full[j * nx + i] = true;
            }
        }

        // ── How deep inside each filled cell sits: cells to the nearest empty one (outside the grid counts) ──
        var filled = new List<int>();
        var empty  = new List<int>();
        for (int k = 0; k < full.Length; k++) (full[k] ? filled : empty).Add(k);
        if (filled.Count == 0) return circles;

        var depth = new float[full.Length];
        foreach (int k in filled)
        {
            int   i = k % nx, j = k / nx;
            float d = Mathf.Min(Mathf.Min(i + 1, nx - i), Mathf.Min(j + 1, nz - j));
            foreach (int e in empty)
            {
                int di = e % nx - i, dj = e / nx - j;
                float de = Mathf.Sqrt(di * di + dj * dj);
                if (de < d) d = de;
            }
            depth[k] = d;
        }

        // ── Biggest circle first, at the deepest cell not yet covered ──
        var covered = new bool[full.Length];
        int least   = Mathf.CeilToInt(filled.Count * FogFootprintMinShare);
        while (circles.Count < FogFootprintMaxCircles)
        {
            int   best = -1;
            float bestDepth = 0f;
            foreach (int k in filled)
                if (!covered[k] && depth[k] > bestDepth) { best = k; bestDepth = depth[k]; }
            if (best < 0) break;

            // Its edge half a cell short of the empty cell: where the piece's own edge lies.
            float r  = Mathf.Max(0.5f, bestDepth - 0.5f);
            int   bi = best % nx, bj = best / nx;
            int   gained = 0;
            foreach (int k in filled)
            {
                if (covered[k]) continue;
                int di = k % nx - bi, dj = k / nx - bj;
                if (Mathf.Sqrt(di * di + dj * dj) > r + 0.5f) continue;
                covered[k] = true;
                gained++;
            }

            // Too little of the piece for a circle of its own — set aside, so the next is looked for.
            if (circles.Count > 0 && gained < least) continue;

            var centre = frame.MultiplyPoint3x4(new Vector3(lo.x + (bi + 0.5f) * cell, minY, lo.y + (bj + 0.5f) * cell));
            circles.Add(new PlacedFogRepeller.Circle
            {
                localCentre = root.InverseTransformPoint(centre),
                radius      = r * cell,
            });
        }

        return circles;
    }

    /// <summary>The part of a triangle at or above a height, as its corners in order (none when all of it is below).</summary>
    private static void ClipAbove(Vector3 a, Vector3 b, Vector3 c, float cut, List<Vector3> into)
    {
        into.Clear();
        Vector3 p = c;
        foreach (var q in new[] { a, b, c })
        {
            bool pIn = p.y >= cut, qIn = q.y >= cut;
            if (pIn != qIn) into.Add(Vector3.Lerp(p, q, (cut - p.y) / (q.y - p.y)));
            if (qIn) into.Add(q);
            p = q;
        }
    }

    private static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Cross(b - a, p - a), d2 = Cross(c - b, p - b), d3 = Cross(a - c, p - c);
        bool  neg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool  pos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(neg && pos);
    }

    private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;
}

#endif
