using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Gizmo Manager's Camera Influence button: every Camera Influence box in the scene drawn in the
/// Scene view at once, read off each switched-on LevelSelectCameraInfluence — the same box the game
/// tests the boat against. Sliced along the river and shaded by the pull there (InfluenceStrengthInBox):
/// faint at the ends, deepest where the pull is all the way in; Cut is full throughout. The node
/// selected in the Level Designer (or the camera selected in the Hierarchy) is drawn
/// brighter, with its label. The choice lives in EditorPrefs; nothing is written to the scene.
/// </summary>
[InitializeOnLoad]
public static class SceneViewCameraInfluenceGizmos
{
    const string ShownKey = "FogTools.GizmoManager.CameraInfluenceBoxes";

    static readonly Color Colour = new Color(0.65f, 0.75f, 0.9f);
    static GUIStyle _labelStyle;

    /// <summary>The node selected in the Level Designer; written by the designer.</summary>
    public static string SelectedNodeId;

    static SceneViewCameraInfluenceGizmos()
    {
        SceneView.duringSceneGui += Draw;
    }

    public static bool Shown
    {
        get => EditorPrefs.GetBool(ShownKey, true);
        set
        {
            EditorPrefs.SetBool(ShownKey, value);
            SceneView.RepaintAll();
        }
    }

    static void Draw(SceneView view)
    {
        if (!Shown || Event.current.type != EventType.Repaint) return;

        var all = Object.FindObjectsByType<LevelSelectCameraInfluence>();
        LevelSelectCameraInfluence selected = null;
        foreach (var c in all)
        {
            if (c == null) continue;
            if (IsSelected(c)) { selected = c; continue; }
            DrawBox(c, false);
        }
        if (selected != null) DrawBox(selected, true);
    }

    static bool IsSelected(LevelSelectCameraInfluence c)
    {
        if (!string.IsNullOrEmpty(SelectedNodeId) && c.nodeId == SelectedNodeId) return true;
        var go = Selection.activeGameObject;
        return go != null && go == c.gameObject;
    }

    static bool DrawBox(LevelSelectCameraInfluence c, bool selected)
    {
        Vector3 size = c.boxSize;
        if (size.x <= 0f || size.y <= 0f || size.z <= 0f) return false;   // off every river

        Vector3    h      = size * 0.5f;
        Vector3    centre = c.boxCentre;
        Quaternion facing = c.boxRotation;
        Vector3 P(float x, float y, float z) => centre + facing * new Vector3(h.x * x, h.y * y, h.z * z);

        Color edge = Colour; edge.a = 1f;

        // The pull at a point along the box (-1 one end, 1 the other), as LevelSelectCameraInfluence.Weight has it.
        bool  cut   = c.mode == LevelSelectCameraInfluence.Mode.Cut;
        float fadeN = cut || c.fade <= 0f ? 0f : Mathf.Min(c.fade / h.z, 1f);
        float Strength(float z) => fadeN <= 0f ? 1f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - Mathf.Abs(z)) / fadeN));
        Color Shade(float strength) { Color s = Colour; s.a = Mathf.Lerp(0.02f, 0.24f, strength); return s; }

        // Slices: several across each end's ramp, one through the middle where the pull is all the way in.
        const int RampSlices = 12;
        var cuts = new List<float>();
        if (fadeN <= 0f) { cuts.Add(-1f); cuts.Add(1f); }
        else
        {
            for (int i = 0; i <= RampSlices; i++) cuts.Add(-1f + fadeN * i / RampSlices);
            for (int i = 0; i <= RampSlices; i++)
            {
                float z = 1f - fadeN + fadeN * i / RampSlices;
                if (z > cuts[cuts.Count - 1] + 1e-5f) cuts.Add(z);
            }
        }

        // DrawingScope is a struct: new DrawingScope() with no arguments skips its constructor, saves
        // nothing, and on Dispose sets Handles.matrix to all zeros — everything drawn after it in the
        // Scene view collapses to a point. Always hand it the colour so it saves and puts back.
        var prevColour = Handles.color;
        using (new Handles.DrawingScope(Handles.color))
        {
            for (int i = 0; i < cuts.Count - 1; i++)
            {
                float a = cuts[i], b = cuts[i + 1];
                Color s = Shade(Strength((a + b) * 0.5f));
                Handles.DrawSolidRectangleWithOutline(new[] { P(-1, -1, a), P(-1, -1, b), P( 1, -1, b), P( 1, -1, a) }, s, Color.clear);
                Handles.DrawSolidRectangleWithOutline(new[] { P(-1,  1, a), P(-1,  1, b), P( 1,  1, b), P( 1,  1, a) }, s, Color.clear);
                Handles.DrawSolidRectangleWithOutline(new[] { P(-1, -1, a), P(-1,  1, a), P(-1,  1, b), P(-1, -1, b) }, s, Color.clear);
                Handles.DrawSolidRectangleWithOutline(new[] { P( 1, -1, a), P( 1,  1, a), P( 1,  1, b), P( 1, -1, b) }, s, Color.clear);
            }

            Color endFill = Shade(Strength(1f));
            Handles.DrawSolidRectangleWithOutline(new[] { P(-1, -1, -1), P(-1,  1, -1), P(1,  1, -1), P(1, -1, -1) }, endFill, Color.clear);
            Handles.DrawSolidRectangleWithOutline(new[] { P(-1, -1,  1), P(-1,  1,  1), P(1,  1,  1), P(1, -1,  1) }, endFill, Color.clear);

            // The outline: solid lines round all twelve edges, thicker on the selected box.
            float width = selected ? 3f : 2f;
            Handles.color = edge;
            Handles.DrawAAPolyLine(width, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), P(-1, -1, -1));
            Handles.DrawAAPolyLine(width, P(-1,  1, -1), P(1,  1, -1), P(1,  1, 1), P(-1,  1, 1), P(-1,  1, -1));
            Handles.DrawAAPolyLine(width, P(-1, -1, -1), P(-1, 1, -1));
            Handles.DrawAAPolyLine(width, P( 1, -1, -1), P( 1, 1, -1));
            Handles.DrawAAPolyLine(width, P( 1, -1,  1), P( 1, 1,  1));
            Handles.DrawAAPolyLine(width, P(-1, -1,  1), P(-1, 1,  1));

            // Where InfluenceStrengthInBox is done and the pull is all the way in.
            if (!cut && c.fade > 0f && c.fade < h.z)
            {
                float z = 1f - c.fade / h.z;
                Color inner = Colour; inner.a = 0.35f;
                Handles.color = inner;
                foreach (float s in new[] { z, -z })
                    Handles.DrawAAPolyLine(2f, P(-1, -1, s), P(-1, 1, s), P(1, 1, s), P(1, -1, s), P(-1, -1, s));
            }

            if (selected)
            {
                _labelStyle ??= new GUIStyle(EditorStyles.miniLabel);
                _labelStyle.normal.textColor = Color.white;
                string label = cut
                    ? $"camera influence · cut  {size.z:0.##} u"
                    : $"camera influence  {size.z:0.##} u  InfluenceStrengthInBox {c.fade:0.##}";
                Handles.Label(P(-1, 1, 1), label, _labelStyle);
            }
        }
        Handles.color = prevColour;
        return true;
    }
}
