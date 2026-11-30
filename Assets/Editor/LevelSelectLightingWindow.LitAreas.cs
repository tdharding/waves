using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Lit Areas: circles on the ground or the water that the light is meant to reach, kept on the
/// scene's light. Pick Lit Area, click in the scene view, and drag the circle's edge out to how
/// big a lit area you are aiming for. A line runs from the circle to the light — white while the
/// light reaches it, red once something is in the way — and the row says what that is, so the
/// opening can be made by hand. The lines are checked again whenever the world is rebuilt, the
/// light moves or the shadows are baked, so a spot something new has come to block shows ⚠.
/// </summary>
public partial class LevelSelectLightingWindow
{
    private class LitAreaCheck
    {
        public LevelSelectLitAreas.Result result;
    }

    private static readonly Dictionary<LevelSelectLight.LitArea, LitAreaCheck> LitChecks =
        new Dictionary<LevelSelectLight.LitArea, LitAreaCheck>();

    private static bool   _pickingLitArea;
    private static bool   _litWorldChanged = true;
    private static double _litWorldChangedAt;

    // Long enough that a run of rebuilds is checked once, after them.
    private const double LitRecheckDelay = 0.5;

    private void OnEnableLitAreas()
    {
        TunerSceneHelpers.Show(this, DrawLitAreasInScene);
        EditorApplication.hierarchyChanged += LitWorldChanged;
        LitWorldChanged();
    }

    private void OnDisableLitAreas()
    {
        TunerSceneHelpers.Hide(this);
        EditorApplication.hierarchyChanged -= LitWorldChanged;
        _pickingLitArea = false;
        SceneView.RepaintAll();
    }

    private static void LitWorldChanged()
    {
        _litWorldChanged   = true;
        _litWorldChangedAt = EditorApplication.timeSinceStartup;
    }

    /// <summary>Checks again what needs it: everything after the world changed, a light that moved, a new circle.</summary>
    private void TickLitAreas()
    {
        var light = LevelSelectLight.Current;
        if (light == null || light.litAreas == null) return;

        bool all = _litWorldChanged &&
                   EditorApplication.timeSinceStartup - _litWorldChangedAt > LitRecheckDelay;
        bool any = false;
        foreach (var area in light.litAreas)
        {
            if (area == null) continue;
            bool stale = all || !LitChecks.TryGetValue(area, out var c) || c.result == null ||
                         Vector3.Distance(c.result.lightFrom, light.transform.position) > 1e-5f;
            if (!stale) continue;
            if (all && !any) LevelSelectLitAreas.Forget();
            CheckLitArea(light, area);
            any = true;
        }
        if (all) _litWorldChanged = false;

        if (any) { Repaint(); SceneView.RepaintAll(); }
    }

    private static void CheckLitArea(LevelSelectLight light, LevelSelectLight.LitArea area)
    {
        LitChecks[area] = new LitAreaCheck { result = LevelSelectLitAreas.Check(light, area) };
    }

    /// <summary>Every circle checked afresh, the world's meshes read again — after a bake, or on the button.</summary>
    private static void CheckAllLitAreas(LevelSelectLight light)
    {
        if (light == null || light.litAreas == null) return;
        LevelSelectLitAreas.Forget();
        LitChecks.Clear();
        foreach (var area in light.litAreas)
            if (area != null) CheckLitArea(light, area);
        _litWorldChanged = false;
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // SECTION
    // ─────────────────────────────────────────────

    private void DrawLitAreas(LevelSelectLight light)
    {
        EditorGUILayout.LabelField(
            "Spots the light is meant to reach. Pick Lit Area, click the ground or water in the " +
            "scene view, then drag the circle's edge out to how big a lit area you want. The row " +
            "says what is in the way. Checked from where the light stands now — bake the shadows again to see it.",
            EditorStyles.wordWrappedMiniLabel);

        light.litAreas ??= new List<LevelSelectLight.LitArea>();

        using (new EditorGUILayout.HorizontalScope())
        {
            bool picking = GUILayout.Toggle(_pickingLitArea, _pickingLitArea ? "Click in the Scene View…" : "Pick Lit Area",
                                            "Button");
            if (picking != _pickingLitArea)
            {
                _pickingLitArea = picking;
                if (picking) SceneView.lastActiveSceneView?.Focus();
                SceneView.RepaintAll();
            }
            using (new EditorGUI.DisabledScope(light.litAreas.Count == 0))
                if (GUILayout.Button("Check Lit Areas")) CheckAllLitAreas(light);
        }

        for (int i = 0; i < light.litAreas.Count; i++)
        {
            var area = light.litAreas[i];
            if (area == null) continue;
            LitChecks.TryGetValue(area, out var check);

            EditorGUILayout.Space(4);
            bool remove = false;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                bool   show   = EditorGUILayout.Toggle(area.show, GUILayout.Width(16f));
                string name   = EditorGUILayout.TextField(area.name);
                float  radius = EditorGUILayout.FloatField(
                    new GUIContent("Radius", "How big a lit area you are aiming for, round the spot."),
                    area.radius, GUILayout.MinWidth(120f));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(light, "Edit Lit Area");
                    area.show   = show;
                    area.name   = name;
                    area.radius = Mathf.Max(0f, radius);
                    MarkLight(light);
                    LitChecks.Remove(area);
                }

                if (GUILayout.Button("Frame", GUILayout.Width(50f)))
                    SceneView.lastActiveSceneView?.Frame(new Bounds(area.centre, Vector3.one * Mathf.Max(area.radius * 4f, 0.2f)), false);
                remove = GUILayout.Button("✕", GUILayout.Width(22f));
            }

            if (remove)
            {
                Undo.RecordObject(light, "Remove Lit Area");
                light.litAreas.RemoveAt(i);
                LitChecks.Remove(area);
                MarkLight(light);
                SceneView.RepaintAll();
                GUIUtility.ExitGUI();
            }

            DrawLitAreaStatus(check);
        }
    }

    private static void DrawLitAreaStatus(LitAreaCheck check)
    {
        var result = check?.result;
        if (result == null)
        {
            EditorGUILayout.LabelField("Not checked yet.", EditorStyles.miniLabel);
            return;
        }

        int blocked = result.Blocked, total = result.lines.Count;
        if (blocked == 0)
        {
            EditorGUILayout.LabelField("Lit — the light reaches all of it.", EditorStyles.miniLabel);
            return;
        }

        var first = result.First;
        string by = first != null ? first.label : "something";
        EditorGUILayout.HelpBox(blocked == total
                ? $"⚠ In shadow — blocked by {by}."
                : $"⚠ Partly lit — {blocked} of {total} lines blocked, the most by {by}.",
            MessageType.Warning);
    }

    private static void MarkLight(LevelSelectLight light)
    {
        EditorUtility.SetDirty(light);
        if (!Application.isPlaying) EditorSceneManager.MarkSceneDirty(light.gameObject.scene);
    }

    // ─────────────────────────────────────────────
    // SCENE VIEW
    // ─────────────────────────────────────────────

    private static readonly Color LitColour     = new Color(1f, 1f, 1f, 0.9f);
    private static readonly Color BlockedColour = new Color(1f, 0.25f, 0.2f, 0.9f);
    private const float LitLineWidth = 4f;

    private void DrawLitAreasInScene(SceneView view)
    {
        var light = LevelSelectLight.Current;
        if (light == null) return;
        light.litAreas ??= new List<LevelSelectLight.LitArea>();

        if (_pickingLitArea) PickInScene(light);

        // The circles and their lines to the light go with the Gizmo Manager's Designer Overlay.
        if (!LevelSelectDesignerOverlay.Shown) return;

        foreach (var area in light.litAreas)
        {
            if (area == null || !area.show) continue;
            LitChecks.TryGetValue(area, out var check);
            var result = check?.result;

            // The circle, set down on the ground or water as its lines were.
            if (result != null && result.lines.Count > 1)
            {
                var ring = new Vector3[result.lines.Count];
                for (int k = 1; k < result.lines.Count; k++) ring[k - 1] = result.lines[k].target;
                ring[ring.Length - 1] = ring[0];
                Handles.color = result.Lit ? LitColour : BlockedColour;
                Handles.DrawAAPolyLine(Texture2D.whiteTexture, LitLineWidth, ring);
            }

            // The line from its middle to the light, and where each blocked line meets the first thing.
            bool middleBlocked = result != null && result.lines.Count > 0 && result.lines[0].blocked;
            Handles.color = middleBlocked ? BlockedColour : LitColour;
            Handles.DrawAAPolyLine(Texture2D.whiteTexture, LitLineWidth, area.centre, light.transform.position);
            if (result != null)
            {
                Handles.color = BlockedColour;
                foreach (var line in result.lines)
                    if (line.blocked)
                        Handles.DotHandleCap(0, line.firstHit, Quaternion.identity,
                                             HandleUtility.GetHandleSize(line.firstHit) * 0.03f, EventType.Repaint);
            }

            Handles.color = LitColour;
            Handles.Label(area.centre, area.name);

            // Drag the edge to size it.
            Vector3 edge = area.centre + Vector3.right * area.radius;
            EditorGUI.BeginChangeCheck();
            Vector3 moved = Handles.Slider(edge, Vector3.right, HandleUtility.GetHandleSize(edge) * 0.06f,
                                           Handles.DotHandleCap, 0f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(light, "Size Lit Area");
                area.radius = Mathf.Max(0f, moved.x - area.centre.x);
                MarkLight(light);
                CheckLitArea(light, area);
                Repaint();
            }
        }
    }

    private void PickInScene(LevelSelectLight light)
    {
        var e = Event.current;
        HandleUtility.AddDefaultControl(GUIUtility.GetControlID(FocusType.Passive));

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
        {
            _pickingLitArea = false;
            e.Use();
            Repaint();
            return;
        }
        if (e.type != EventType.MouseDown || e.button != 0 || e.alt) return;

        var ray = HandleUtility.GUIPointToWorldRay(e.mousePosition);
        if (!LevelSelectLitAreas.Pick(light.gameObject.scene, ray, out Vector3 point)) return;

        Undo.RecordObject(light, "Add Lit Area");
        var area = new LevelSelectLight.LitArea
        {
            name   = $"Lit Area {light.litAreas.Count + 1}",
            centre = point,
            radius = HandleUtility.GetHandleSize(point) * 0.5f,
        };
        light.litAreas.Add(area);
        MarkLight(light);
        CheckLitArea(light, area);

        _pickingLitArea = false;
        e.Use();
        Repaint();
    }
}
