using UnityEditor;
using UnityEngine;

/// <summary>
/// The Distant Fade Planes section (once White Fade) of the Level Select Lighting window. The
/// lighting owns the fade outright: they are drawn from the window's working copy, which Apply Live
/// puts on the scene's <see cref="LevelSelectLight"/> with the rest of the light, and the window's
/// Load / Save keeps them in the lighting preset with everything else. No light in the scene, no fade.
/// </summary>
public static class DistantFadeTunerSection
{
    /// <summary>
    /// Draws <paramref name="target"/>'s distantFade (the window's working copy). True when an
    /// edit was made, so the window can put it on the light.
    /// </summary>
    public static bool Draw(Object target)
    {
        EditorGUILayout.LabelField(
            "Two fades out from the boat, each washing everything towards its own Gradient Map " +
            "(the object's brightness, with the plane's grain added, looked up on the gradient), " +
            "full by its Radius: Plane 1 near, Plane 2 far — where Plane 2 reaches it overrides " +
            "Plane 1. Each has its own grain and wavy distortion. Then, separately and after " +
            "both planes, the Height Fade: the Rising Picture added below Gradient Bottom, easing " +
            "out by world Y = 1. The sky takes Plane 2 with Fade Sky " +
            "ticked. Camera fog distance overrides move Plane 2's Radius. Kept in the lighting " +
            "preset with the light's other numbers.",
            EditorStyles.wordWrappedMiniLabel);

        var so = new SerializedObject(target);
        so.Update();

        EditorGUI.BeginChangeCheck();

        var settings = so.FindProperty("distantFade");

        EditorGUILayout.Space(4);
        DrawPlaneFoldOut(settings.FindPropertyRelative("plane1"), "Plane 1 (near)", Plane1OpenKey);

        EditorGUILayout.Space(2);
        DrawPlaneFoldOut(settings.FindPropertyRelative("plane2"), "Plane 2 (far)", Plane2OpenKey);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Height Fade (after the planes)", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("gradientBottom"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("risingRamp"), new GUIContent("Rising Picture"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("risingGrainSize"), new GUIContent("Grain Size"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("risingGrainAmount"), new GUIContent("Grain Amount"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("risingScrollSpeed"), new GUIContent("Scroll Speed"));

        EditorGUILayout.Space(4);
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("fadeSky"));
        EditorGUILayout.PropertyField(settings.FindPropertyRelative("horizonCatchUp"), new GUIContent("Horizon Catch Up"));

        if (!EditorGUI.EndChangeCheck()) return false;
        so.ApplyModifiedProperties();
        return true;
    }

    // Each plane's fold out remembers whether it was left open, for this editor session.
    private const string Plane1OpenKey = "DistantFadeTunerSection.Plane1Open";
    private const string Plane2OpenKey = "DistantFadeTunerSection.Plane2Open";
    private static GUIStyle _boldFoldout;

    private static void DrawPlaneFoldOut(SerializedProperty plane, string label, string openKey)
    {
        bool open = SessionState.GetBool(openKey, true);
        _boldFoldout ??= new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
        bool nowOpen = EditorGUILayout.Foldout(open, label, true, _boldFoldout);
        if (nowOpen != open) SessionState.SetBool(openKey, nowOpen);
        if (!nowOpen) return;

        EditorGUI.indentLevel++;
        DrawChildren(plane);
        EditorGUI.indentLevel--;
    }

    private static void DrawChildren(SerializedProperty settings)
    {
        if (settings == null) return;

        var end   = settings.GetEndProperty();
        var field = settings.Copy();
        field.NextVisible(true);
        while (!SerializedProperty.EqualContents(field, end))
        {
            EditorGUILayout.PropertyField(field, true);
            if (!field.NextVisible(false)) break;
        }
    }
}
