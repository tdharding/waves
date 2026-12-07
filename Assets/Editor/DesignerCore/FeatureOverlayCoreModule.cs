#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// The Designer Overlay's feature lines: whatever is selected in a designer shows, in the Scene
/// view, where the features on it will go — worked out from its settings as they are now, so the
/// lines follow every edit, Generate Lock or not, before anything is built.
///
/// A selected wall node (or several picked) shows its own; a whole selected wall shows every
/// node's: archway, porthole and Destruction hole outlined on both faces, the column, the tower's
/// base where it will stand, the face's box and the carving's outline. A designer adds its own on
/// top (<see cref="AddOwnFeatureOverlay"/> — the Level Designer's river carvings).
///
/// Whatever is picked on a designer's map with the Select tool also gets a white line round its
/// generated object in the Scene view (each kind names its objects: <see cref="SelectKind.Objects"/>).
///
/// Goes on and off with the Gizmo Manager's Designer Overlay (<see cref="LevelSelectDesignerOverlay.Shown"/>)
/// and thins with its Opacity slider. View only: nothing here can be dragged.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // WHAT A DESIGNER ADDS
    // ─────────────────────────────────────────────

    /// <summary>The designer's own lines for what it has selected, in the world.</summary>
    protected virtual void AddOwnFeatureOverlay(List<Vector3[]> lines) { }

    /// <summary>Changes whenever the designer's own lines would — so the Scene view is redrawn after an edit.</summary>
    protected virtual void AddOwnFeatureOverlaySignature(StringBuilder sb) { }

    // ─────────────────────────────────────────────
    // HOOKED INTO THE SCENE VIEW
    // ─────────────────────────────────────────────

    private static DesignerCore[] s_overlayDesigners = new DesignerCore[0];
    private static double         s_overlayNextFind, s_overlayNextLook;
    private static string         s_overlaySignature;

    private const double OverlayLookEvery = 0.1;   // seconds between looks for an edit
    private const double OverlayFindEvery = 1.0;   // seconds between looks for designers opened or closed

    [InitializeOnLoadMethod]
    private static void HookFeatureOverlay()
    {
        SceneView.duringSceneGui += DrawFeatureOverlay;
        EditorApplication.update += WatchFeatureOverlay;
    }

    private static DesignerCore[] OverlayDesigners()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now >= s_overlayNextFind)
        {
            s_overlayDesigners = Resources.FindObjectsOfTypeAll<DesignerCore>();
            s_overlayNextFind  = now + OverlayFindEvery;
        }
        return s_overlayDesigners;
    }

    // The designers' panels are their own windows, so an edit there never redraws the Scene view:
    // look for one a few times a second and redraw when what would be drawn has changed.
    private static void WatchFeatureOverlay()
    {
        if (!LevelSelectDesignerOverlay.Shown) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < s_overlayNextLook) return;
        s_overlayNextLook = now + OverlayLookEvery;

        var sb = new StringBuilder();
        foreach (var designer in OverlayDesigners())
            if (designer != null) designer.FeatureOverlaySignature(sb);

        if (now >= s_outlineNextLook)
        {
            s_outlineNextLook = now + OutlineLookEvery;
            LookForPickedObjects();
        }

        string signature = sb.ToString();
        if (signature == s_overlaySignature) return;
        s_overlaySignature = signature;
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // THE WHITE LINE ROUND WHAT IS PICKED
    // ─────────────────────────────────────────────

    // Everything drawn under the scene objects of what is picked on a designer's map — looked for a
    // few times a second, not every repaint, so a rebuild or a new pick shows within a moment.
    private static Renderer[] s_outlined = new Renderer[0];
    private static readonly List<GameObject> s_pickedObjects   = new List<GameObject>();
    private static readonly List<Renderer>   s_pickedRenderers = new List<Renderer>();
    private static double s_outlineNextLook;
    private const double  OutlineLookEvery = 0.25;   // seconds

    private static void LookForPickedObjects()
    {
        s_pickedObjects.Clear();
        foreach (var designer in OverlayDesigners())
            if (designer != null && designer.DesignerWalls != null)   // a world open in it
                designer.CollectPickedObjects(s_pickedObjects);

        s_pickedRenderers.Clear();
        foreach (var go in s_pickedObjects)
            foreach (var r in go.GetComponentsInChildren<Renderer>())
                if (r != null && r.enabled && !s_pickedRenderers.Contains(r)) s_pickedRenderers.Add(r);

        bool same = s_pickedRenderers.Count == s_outlined.Length;
        for (int i = 0; same && i < s_outlined.Length; i++) same = s_pickedRenderers[i] == s_outlined[i];
        if (same) return;

        s_outlined = s_pickedRenderers.ToArray();
        SceneView.RepaintAll();
    }

    private static void DrawPickedOutline(float opacity)
    {
        if (s_outlined.Length == 0 || opacity <= 0f) return;

        // A piece rebuilt since the last look may have lost some — draw round those still there.
        foreach (var r in s_outlined)
            if (r == null)
            {
                s_pickedRenderers.Clear();
                foreach (var kept in s_outlined) if (kept != null) s_pickedRenderers.Add(kept);
                s_outlined = s_pickedRenderers.ToArray();
                break;
            }
        if (s_outlined.Length == 0) return;

        Handles.DrawOutline(s_outlined, new Color(1f, 1f, 1f, opacity), 0f);
    }

    private static readonly List<Vector3[]> s_overlayLines = new List<Vector3[]>();

    private static void DrawFeatureOverlay(SceneView view)
    {
        if (!LevelSelectDesignerOverlay.Shown || Event.current.type != EventType.Repaint) return;
        if (!CanDrawOverlayIn(view)) return;

        float opacity = GizmoManagerWindow.GizmoOpacity;
        DrawPickedOutline(opacity);

        s_overlayLines.Clear();
        foreach (var designer in OverlayDesigners())
            if (designer != null) designer.CollectFeatureOverlay(s_overlayLines);
        if (s_overlayLines.Count == 0) return;

        var   prevZ   = Handles.zTest;
        var   prevC   = Handles.color;

        // Faint where something stands in front, full where nothing does — so a hole on the far
        // face still shows, but reads as behind.
        Handles.zTest = CompareFunction.Greater;
        DrawOverlayStrokes(opacity * 0.3f);
        Handles.zTest = CompareFunction.LessEqual;
        DrawOverlayStrokes(opacity);

        Handles.zTest = prevZ;
        Handles.color = prevC;
    }

    // Past this far clip a Scene view's camera is zoomed out so far that every line drawn in it
    // logs "Screen position out of view frustum" (seen 2026-11-29 from a 159 px wide view,
    // depth 1.8e10) — nothing would show at that distance anyway.
    private const float OverlayMaxFarClip = 1e7f;

    private static bool CanDrawOverlayIn(SceneView view)
    {
        var cam = view != null ? view.camera : null;
        return cam != null && cam.pixelWidth > 0 && cam.pixelHeight > 0 &&
               float.IsFinite(cam.farClipPlane) && cam.farClipPlane < OverlayMaxFarClip &&
               float.IsFinite(view.size);
    }

    // Each line twice: a dark one under a white one, so it reads on the white fog and the black stone alike.
    private static void DrawOverlayStrokes(float alpha)
    {
        Handles.color = new Color(0f, 0f, 0f, 0.7f * alpha);
        foreach (var line in s_overlayLines) Handles.DrawAAPolyLine(6f, line);
        Handles.color = new Color(1f, 1f, 1f, alpha);
        foreach (var line in s_overlayLines) Handles.DrawAAPolyLine(3f, line);
    }

    // ─────────────────────────────────────────────
    // WHAT IS SELECTED
    // ─────────────────────────────────────────────

    // Every wall the panel shows, with the nodes on it shown — null for the whole wall.
    private Dictionary<string, HashSet<int>> OverlayWalls()
    {
        var walls = new Dictionary<string, HashSet<int>>();
        if (!WallPanelShown || DesignerWalls == null) return walls;

        void Add(string wallId, int node)
        {
            if (wallId == null) return;
            if (walls.TryGetValue(wallId, out var nodes))
            {
                if (node < 0) walls[wallId] = null;
                else nodes?.Add(node);
                return;
            }
            walls[wallId] = node < 0 ? null : new HashSet<int> { node };
        }

        if (_selectedWallId != null) Add(_selectedWallId, _selectedWallNode);
        foreach (string id in PickedIds(WallKind)) Add(id, -1);
        foreach (string nodeRef in PickedIds(WallNodeKind))
            if (ReadNodeRef(nodeRef, out string wallId, out int node)) Add(wallId, node);
        return walls;
    }

    private void FeatureOverlaySignature(StringBuilder sb)
    {
        if (DesignerWalls == null) return;   // no world open in it
        foreach (var pair in OverlayWalls())
        {
            var wall = WallById(pair.Key);
            if (wall == null) continue;
            sb.Append(pair.Key).Append('|');
            if (pair.Value != null) foreach (int i in pair.Value) sb.Append(i).Append(',');
            sb.Append(JsonUtility.ToJson(wall));
        }
        sb.Append(WallRimTopY).Append('|').Append(WallWaterY).Append('|').Append(WallBaseDepth).Append('|');
        AddOwnFeatureOverlaySignature(sb);
    }

    private void CollectFeatureOverlay(List<Vector3[]> lines)
    {
        if (DesignerWalls == null) return;   // no world open in it
        foreach (var pair in OverlayWalls())
        {
            var wall = WallById(pair.Key);
            if (wall?.nodes == null || wall.nodes.Count == 0) continue;
            AddWallFeatureOverlay(wall, pair.Value, lines);
        }
        AddOwnFeatureOverlay(lines);
    }

    // ─────────────────────────────────────────────
    // A WALL'S FEATURES
    // ─────────────────────────────────────────────

    private void AddWallFeatureOverlay(LevelSelectDesignerData.DesignerWall wall, HashSet<int> shown,
                                       List<Vector3[]> lines)
    {
        bool Shows(int i) => shown == null || shown.Contains(i);

        var     nodes = WallNodes(wall);
        Vector3 frame = new Vector3(0f, WallRimTopY, 0f);   // the wall's object stands here, unturned

        void AddInFrame(Vector3[] line)
        {
            for (int k = 0; k < line.Length; k++) line[k] += frame;
            lines.Add(line);
        }

        for (int i = 0; i < wall.nodes.Count; i++)
        {
            if (!Shows(i) || wall.nodes[i] == null) continue;
            var node = wall.nodes[i];

            // Archway, porthole, Destruction hole and column: the builder's own sums.
            foreach (var line in WallMesh.FeatureOutlines(nodes, wall.closed, i, wall.thickness, -WallBaseDepth))
                AddInFrame(line);

            // The tower's base, where it will stand: the column's top, else the lip's, else the wall's.
            bool tower = node.hasTower &&
                         (node.towerKind == LevelSelectDesignerData.TowerKind.Turret ? node.turret != null : node.tower != null);
            if (tower)
            {
                float radius = TowerBaseRadius(node.towerKind, node.tower, node.turret, node.towerScale);
                if (radius > 0f) AddInFrame(FlatRing(nodes[i].StandOn, radius, 48));
            }
        }

        // The faces: the box each will fill, its back on the wall's side.
        if (wall.nodes.Count >= 2)
        {
            var shape = WallFaceShape();
            float width  = shape != null ? shape.width  : 9f;
            float height = shape != null ? shape.height : 9f;
            float depth  = shape != null ? shape.depth  : 4f;
            foreach (var (node, centre, facing, scale) in WallFacePlacements(wall, nodes))
            {
                if (!Shows(node)) continue;
                Vector3 right = Vector3.Cross(Vector3.up, -facing).normalized * (width * scale * 0.5f);
                Vector3 up    = Vector3.up * (height * scale * 0.5f);
                Vector3 outward = facing * (depth * scale);
                foreach (var line in BoxLines(centre, right, up, outward)) AddInFrame(line);
            }
        }

        // The carvings: the picture's outline on the face, turned as it is. Already in the world.
        var library = CarvingCore.Library(make: false);
        foreach (var (node, placed) in WallCarvingPlacements(wall))
            if (Shows(node)) lines.Add(CarvingOutline(placed, library));
    }

    // ─────────────────────────────────────────────
    // SHAPES
    // ─────────────────────────────────────────────

    /// <summary>A flat ring round <paramref name="centre"/>, closed.</summary>
    protected static Vector3[] FlatRing(Vector3 centre, float radius, int sides)
    {
        var ring = new Vector3[sides + 1];
        for (int k = 0; k <= sides; k++)
        {
            float a = k * Mathf.PI * 2f / sides;
            ring[k] = centre + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
        }
        return ring;
    }

    /// <summary>A box's twelve edges: its back rectangle round <paramref name="back"/>, its front <paramref name="outward"/> on, and the four between.</summary>
    protected static List<Vector3[]> BoxLines(Vector3 back, Vector3 right, Vector3 up, Vector3 outward)
    {
        Vector3[] Rect(Vector3 c) => new[] { c - right - up, c + right - up, c + right + up, c - right + up, c - right - up };
        var lines = new List<Vector3[]> { Rect(back), Rect(back + outward) };
        foreach (var corner in new[] { -right - up, right - up, right + up, -right + up })
            lines.Add(new[] { back + corner, back + outward + corner });
        return lines;
    }

    /// <summary>
    /// A carving's outline where the stone shader draws it: its width across, its height from the
    /// picture's shape (square with no picture), turned by its Rotation — as <see cref="CarvingCore.BoundsOf"/> has it.
    /// </summary>
    protected static Vector3[] CarvingOutline(WallCarvings.Placed placed, WallCarvingLibrary library)
    {
        var     map    = library != null ? library.Find(placed.carvingName) : null;
        Vector3 facing = placed.facing.normalized;
        Vector3 right  = placed.right.normalized;
        float   height = map != null ? placed.width * map.height / Mathf.Max(1f, map.width) : placed.width;
        Vector3 half   = right * (placed.width * 0.5f);
        Vector3 up     = Vector3.Cross(right, facing).normalized * (height * 0.5f);
        Vector3 c      = placed.centre;
        return new[] { c - half - up, c + half - up, c + half + up, c - half + up, c - half - up };
    }
}

#endif
