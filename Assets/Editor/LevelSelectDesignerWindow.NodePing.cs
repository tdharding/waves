using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The ◎ button on a river, wall or pipe node: turns the Scene view to look at the node — same
/// angle and zoom, centred on it — and flashes a marker there for a moment so it can be found.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    private const double NodePingSeconds = 1.5;

    private static Vector3 s_nodePingAt;
    private static double  s_nodePingUntil;
    private static bool    s_nodePingHooked;

    /// <summary>The ◎ square: shows the node at <paramref name="world"/> in the Scene view.</summary>
    private void DrawNodePingButton(Vector3 world)
    {
        // A button press counts as a change; kept out so it never sets off a rebuild of what it sits in.
        bool wasChanged = GUI.changed;
        bool pressed = GUILayout.Button(new GUIContent("◎", "Show this node in the Scene view: centres the view on it " +
                                                            "and flashes a marker there."),
                                        EditorStyles.miniButton, GUILayout.Width(22));
        GUI.changed = wasChanged;
        if (pressed) PingNodeInScene(world);
    }

    private void PingNodeInScene(Vector3 world)
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null)
        {
            _consoleStatusMsg = "No Scene view open to show the node in.";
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

    // Where each kind of node stands in the world.
    private Vector3 WallNodeWorld(LevelSelectDesignerData.DesignerWall wall, int index)
    {
        var n = wall.nodes[index];
        return new Vector3(n.positionXZ.x, WallRimTopY - _data.WaterSurfaceDrop + wall.HeightAt(index), n.positionXZ.y);
    }

    private Vector3 PipeNodeWorld(LevelSelectDesignerData.DesignerPipe pipe, int index)
    {
        var n = pipe.nodes[index];
        return new Vector3(n.positionXZ.x, PipeRimTopY - _data.WaterSurfaceDrop + pipe.HeightAt(index), n.positionXZ.y);
    }
}

#endif
