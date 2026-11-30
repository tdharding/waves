using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — small things the shared pieces use: the Occlusion dropdown,
/// drawing on the map, the node list's order, full copies for Copy / Paste, and the □ and ◎
/// squares on a node's row.
///
/// Moved out of the Level Select Designer (its Occlusion, NodeCopy and NodePing partials and the
/// main file) with the same names, so its code goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // OCCLUSION
    // ─────────────────────────────────────────────

    private static readonly GUIContent OcclusionLabel = new GUIContent("Occlusion",
        "Fades it when it stands between the camera and the boat — even on the river the boat " +
        "is sailing. Whole Object fades all of it; Screen Circle fades only a soft circle round " +
        "the boat on screen, sized on the CameraOccluderFader.");

    private static readonly GUIContent[] OcclusionChoices =
    {
        new GUIContent("Off"), new GUIContent("Whole Object"), new GUIContent("Screen Circle"),
    };

    /// <summary>The Occlusion dropdown in a piece's panel. True when it was just changed.</summary>
    protected bool OcclusionToggle(ref bool occlusion, ref OcclusionStyle style)
    {
        bool          on = occlusion;
        OcclusionStyle s = style;
        OcclusionField(ref on, ref s);
        if (on == occlusion && s == style) return false;

        Undo.RecordObject(DesignData, "Change Occlusion");
        occlusion = on;
        style     = s;
        MarkDirty();
        return true;
    }

    /// <summary>
    /// The Occlusion dropdown — Off, Whole Object or Screen Circle — read from and written back
    /// into a piece's two fields. Off keeps the style, so turning it back on picks up where it was.
    /// </summary>
    protected static void OcclusionField(ref bool occlusion, ref OcclusionStyle style)
    {
        int was = !occlusion ? 0 : style == OcclusionStyle.ScreenCircle ? 2 : 1;
        int now = EditorGUILayout.Popup(OcclusionLabel, was, OcclusionChoices);
        if (now == was) return;

        occlusion = now != 0;
        if (now != 0) style = now == 2 ? OcclusionStyle.ScreenCircle : OcclusionStyle.WholeObject;
    }

    /// <summary>
    /// Writes a piece's Occlusion setting onto its object. Ticked, every mesh under it without a
    /// collider of its own is given one only the camera's ray finds — on Ignore Raycast, so
    /// default raycasts pass it by, and colliding with no layer, so nothing bumps into it.
    /// <paramref name="addColliders"/> is false for a piece whose colliders are already
    /// children of their own (a pipe's rods).
    /// </summary>
    protected static void ApplyOcclusion(GameObject go, bool on, OcclusionStyle style,
                                         bool addColliders = true)
    {
        if (go == null) return;

        // Camera-only colliders from the last build — laid again below when it is ticked.
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            if (t != null && t != go.transform && t.name == OcclusionFade.ColliderChild)
                Undo.DestroyObjectImmediate(t.gameObject);

        var setting = go.GetComponent<OcclusionFade>();
        if (setting == null) setting = Undo.AddComponent<OcclusionFade>(go);
        setting.fades = on;
        setting.style = style;
        EditorUtility.SetDirty(setting);

        if (!on || !addColliders) return;

        int layer = LayerMask.NameToLayer("Ignore Raycast");
        foreach (var filter in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.GetComponent<Renderer>() == null) continue;

            // Wall chunks collide as they are drawn — the camera finds them already.
            if (filter.GetComponent<Collider>() != null) continue;

            var child = new GameObject(OcclusionFade.ColliderChild);
            Undo.RegisterCreatedObjectUndo(child, "Occlusion Collider");
            child.transform.SetParent(filter.transform, false);
            child.layer = layer >= 0 ? layer : 2;

            var col = child.AddComponent<MeshCollider>();
            col.sharedMesh    = filter.sharedMesh;
            col.convex        = false;
            col.isTrigger     = false;
            col.excludeLayers = ~0;
            EditorUtility.SetDirty(col);
        }
    }

    // ─────────────────────────────────────────────
    // DRAWING ON THE MAP
    // ─────────────────────────────────────────────

    // Alpha the river structures draw at on the canvas; below 1 only while Level Select's
    // Landscape mode draws them.
    protected static float _structureFade = 1f;

    // The opacity of the gizmo layer being drawn: its slider in Level Select Settings > Gizmo
    // Visibility, set by DrawLayer. The canvas colours carry no alpha of their own.
    protected static float _layerOpacity = 1f;

    protected static Color Faded(Color c) { c.a *= _structureFade * _layerOpacity; return c; }

    // Faded at a further opacity: a part with its own Gizmo Visibility slider inside a layer, or a
    // part drawn fainter than the rest of its layer (a fill under its edge).
    protected static Color Faded(Color c, float opacity) { c.a *= opacity * _structureFade * _layerOpacity; return c; }

    /// <summary>
    /// Draws one gizmo layer at its Gizmo Visibility opacity: Handles colours through Faded, labels
    /// and textures through GUI.color. Ticked off, or at 0, nothing is drawn. Layers drawn inside
    /// another multiply with it.
    /// </summary>
    protected static void DrawLayer(bool show, float opacity, System.Action draw)
    {
        if (!show || opacity <= 0f) return;

        float prevLayer = _layerOpacity;
        Color prevGui   = GUI.color;
        _layerOpacity = prevLayer * opacity;
        GUI.color     = new Color(prevGui.r, prevGui.g, prevGui.b, prevGui.a * opacity);
        try     { draw(); }
        finally { _layerOpacity = prevLayer; GUI.color = prevGui; }
    }

    // A line drawn with Handles' built-in anti-alias texture, whose alpha fades across the line's
    // whole width — so thick lines come out blurry. A solid texture keeps the band filled edge to edge.
    protected static void DrawSolidLine(float width, params Vector3[] points)
        => Handles.DrawAAPolyLine(Texture2D.whiteTexture, width, points);

    private static readonly Vector3[] ThickCirclePoints = new Vector3[65];

    // A circle as a thick polyline in the current Handles.color — DrawWireDisc comes out hairline here.
    protected static void DrawThickCircle(Vector2 centre, float radius, float width)
    {
        int segs = ThickCirclePoints.Length - 1;
        for (int s = 0; s <= segs; s++)
        {
            float t = s * Mathf.PI * 2f / segs;
            ThickCirclePoints[s] = new Vector3(centre.x + Mathf.Cos(t) * radius, centre.y + Mathf.Sin(t) * radius, 0f);
        }
        DrawSolidLine(width, ThickCirclePoints);
    }

    // White text with a dark copy one pixel off underneath, so it reads on light ground and dark.
    protected static void DrawShadowedLabel(Rect rect, GUIContent text, GUIStyle style)
    {
        style.normal.textColor = Color.black;
        GUI.Label(new Rect(rect.x + 1f, rect.y + 1f, rect.width, rect.height), text, style);
        style.normal.textColor = Color.white;
        GUI.Label(rect, text, style);
    }

    // The node numbers' style beside the nodes on the map.
    protected GUIStyle _nodeNumberStyle;

    // A line offset sideways on the canvas, mitred at each bend so a band keeps its width — the
    // rivers' rims and fill, and a pipe that changes thickness. Right is Cross(up, forward), the
    // frame the runs are swept on.
    protected Vector3[] RimCanvasPoints(List<Vector3> points, float offset)
        => RimCanvasPoints(points, _ => offset);

    // The same, offset by its own amount at each point.
    protected Vector3[] RimCanvasPoints(List<Vector3> points, Func<int, float> offsetAt)
    {
        int count  = points.Count;
        var canvas = new Vector3[count];

        for (int i = 0; i < count; i++)
        {
            Vector3 right = Vector3.zero;
            if (i > 0)         right += SegmentRight(points[i - 1], points[i]);
            if (i < count - 1) right += SegmentRight(points[i], points[i + 1]);
            if (right.sqrMagnitude < 1e-8f) right = i > 0 ? SegmentRight(points[i - 1], points[i]) : Vector3.zero;
            right.Normalize();

            // Mitre: push the corner out so both neighbouring edges stay 'offset' away.
            float scale = 1f;
            if (i > 0)
            {
                float cos = Vector3.Dot(right, SegmentRight(points[i - 1], points[i]));
                scale = 1f / Mathf.Max(0.25f, cos);
            }

            canvas[i] = WorldToCanvas(points[i] + right * (offsetAt(i) * scale));
        }

        return canvas;
    }

    protected static Vector3 SegmentRight(Vector3 a, Vector3 b)
    {
        Vector3 forward = b - a;
        forward.y = 0f;
        if (forward.sqrMagnitude < 1e-8f) return Vector3.zero;
        return Vector3.Cross(Vector3.up, forward.normalized);
    }

    // ─────────────────────────────────────────────
    // NODE LISTS
    // ─────────────────────────────────────────────

    /// <summary>
    /// The order a node list draws in: the selected node first, as the open row, then every node
    /// in its own place — the selected one again there as a closed row. `atTop` is true only for
    /// that first copy.
    /// </summary>
    protected static IEnumerable<(int i, bool atTop)> SelectedFirst(int count, int selected)
    {
        if (selected >= 0 && selected < count) yield return (selected, true);
        for (int i = 0; i < count; i++) yield return (i, false);
    }

    /// <summary>A full copy — towers, perches and all — so the two nodes never share anything.</summary>
    protected static T CopyOf<T>(T source) where T : class
        => (T)DeepCopy(source);

    // Values, strings and assets (presets, clips) are carried as they are; lists and nested
    // settings are copied all the way down.
    protected static object DeepCopy(object source)
    {
        if (source == null) return null;
        var type = source.GetType();
        if (type.IsValueType || type == typeof(string) || source is UnityEngine.Object) return source;

        if (source is Array array)
        {
            var copiedArray = (Array)array.Clone();
            for (int i = 0; i < copiedArray.Length; i++) copiedArray.SetValue(DeepCopy(array.GetValue(i)), i);
            return copiedArray;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var list       = (System.Collections.IList)source;
            var copiedList = (System.Collections.IList)Activator.CreateInstance(type, list.Count);
            foreach (var item in list) copiedList.Add(DeepCopy(item));
            return copiedList;
        }

        // Engine types (a curve, a gradient) hold native memory a field copy would share — copy
        // only our own settings classes, and carry anything else as it is.
        string ns = type.Namespace ?? string.Empty;
        if (ns.StartsWith("Unity") || ns.StartsWith("System") || type.GetConstructor(Type.EmptyTypes) == null)
            return source;

        var copy = Activator.CreateInstance(type);
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(System.Reflection.BindingFlags.Instance |
                                              System.Reflection.BindingFlags.Public |
                                              System.Reflection.BindingFlags.NonPublic |
                                              System.Reflection.BindingFlags.DeclaredOnly))
                field.SetValue(copy, DeepCopy(field.GetValue(source)));
        return copy;
    }

    /// <summary>
    /// The small square: copies a line naming this node — its place, the first part of its id
    /// (found as it is in the data asset) and where it stands — to talk about it elsewhere.
    /// </summary>
    protected void DrawNodeReferenceButton(string label, string id, string position, PanelRow row = null)
    {
        row?.Fit(20);
        if (!GUILayout.Button(new GUIContent("□", "Copy a reference to this node, for talking about it."),
                              EditorStyles.miniButton, GUILayout.Width(20)))
            return;

        string reference = label;
        if (!string.IsNullOrEmpty(id)) reference += $" · ref {(id.Length > 8 ? id.Substring(0, 8) : id)}";
        if (position != null) reference += $" · at {position}";
        EditorGUIUtility.systemCopyBuffer = reference;
        _consoleStatusMsg = $"Copied: {reference}";
    }

    // ─────────────────────────────────────────────
    // NODE PING
    // ─────────────────────────────────────────────

    // The ◎ button on a node: turns the Scene view to look at the node — same angle and zoom,
    // centred on it — and flashes a marker there for a moment so it can be found.

    private const double NodePingSeconds = 1.5;

    private static Vector3 s_nodePingAt;
    private static double  s_nodePingUntil;
    private static bool    s_nodePingHooked;

    /// <summary>The ◎ square: shows the node at <paramref name="world"/> in the Scene view.</summary>
    protected void DrawNodePingButton(Vector3 world, PanelRow row = null)
    {
        row?.Fit(22);
        // A button press counts as a change; kept out so it never sets off a rebuild of what it sits in.
        bool wasChanged = GUI.changed;
        bool pressed = GUILayout.Button(new GUIContent("◎", "Show this node in the Scene view: centres the view on it " +
                                                            "and flashes a marker there."),
                                        EditorStyles.miniButton, GUILayout.Width(22));
        GUI.changed = wasChanged;
        if (pressed) PingNodeInScene(world);
    }

    protected void PingNodeInScene(Vector3 world)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            _consoleStatusMsg = "No Scene view open to show it in.";
            return;
        }

        sv.LookAt(world, sv.rotation, sv.size);   // keep the view's angle and zoom, centred on the node

        s_nodePingAt    = world;
        s_nodePingUntil = EditorApplication.timeSinceStartup + NodePingSeconds;
        if (!s_nodePingHooked)
        {
            SceneView.duringSceneGui += DrawNodePing;
            EditorApplication.update += RepaintWhilePinging;
            s_nodePingHooked = true;
        }
        SceneView.RepaintAll();
    }

    private static void RepaintWhilePinging()
    {
        SceneView.RepaintAll();
        if (EditorApplication.timeSinceStartup < s_nodePingUntil) return;

        SceneView.duringSceneGui -= DrawNodePing;
        EditorApplication.update -= RepaintWhilePinging;
        s_nodePingHooked = false;
    }

    // A thick ring that shrinks onto a dot, fading out — sized on screen, so it shows at any zoom.
    private static void DrawNodePing(SceneView sv)
    {
        if (Event.current.type != EventType.Repaint) return;
        double left = s_nodePingUntil - EditorApplication.timeSinceStartup;
        if (left <= 0) return;

        float t      = 1f - (float)(left / NodePingSeconds);   // 0 → 1 over the ping
        float size   = HandleUtility.GetHandleSize(s_nodePingAt);
        float radius = size * Mathf.Lerp(1.2f, 0.25f, Mathf.SmoothStep(0f, 1f, t));
        float alpha  = 1f - t * t;

        Vector3 normal = sv.camera != null ? -sv.camera.transform.forward : Vector3.up;
        Vector3 right  = Vector3.Cross(normal, Vector3.up);
        if (right.sqrMagnitude < 1e-4f) right = Vector3.Cross(normal, Vector3.forward);
        right.Normalize();
        Vector3 up = Vector3.Cross(right, normal);

        const int segments = 48;
        var ring = new Vector3[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float a = i * Mathf.PI * 2f / segments;
            ring[i] = s_nodePingAt + (right * Mathf.Cos(a) + up * Mathf.Sin(a)) * radius;
        }

        var prevZ = Handles.zTest;
        Handles.zTest = UnityEngine.Rendering.CompareFunction.Always;   // seen through walls and landscape

        Handles.color = new Color(0f, 0f, 0f, alpha * 0.6f);
        Handles.DrawAAPolyLine(9f, ring);
        Handles.color = new Color(1f, 1f, 1f, alpha);
        Handles.DrawAAPolyLine(5f, ring);
        Handles.DrawSolidDisc(s_nodePingAt, normal, size * 0.06f);

        Handles.zTest = prevZ;
    }
}

#endif
