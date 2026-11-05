using UnityEditor;
using UnityEngine;

/// <summary>
/// The White Fade foldout, drawn in the Level Select Lighting window (it used to sit in both the
/// Run Shading Tuner and the Landscape Tuner).
///
/// Unlike the rest of that window it has no Load / Save of its own: it edits the world's
/// <see cref="LevelSelectWhiteFadePreset"/> directly. The fade is one set of numbers shared by the
/// runs, the hills and the spikes, so a copy anywhere would let it disagree about which one the
/// world is wearing. The
/// aesthetics pump re-pushes the preset every tick, so an edit here is live at once, in or out of
/// play mode.
/// </summary>
public static class WhiteFadeTunerSection
{
    private const string PrefOpen = "WhiteFadeTunerSection_Open";

    private static LevelSelectDataController _controller;

    public static void Draw()
    {
        bool open = EditorGUILayout.Foldout(EditorPrefs.GetBool(PrefOpen, true),
                                            "White Fade (shared)", true, EditorStyles.foldoutHeader);
        EditorPrefs.SetBool(PrefOpen, open);
        if (!open) return;

        EditorGUILayout.LabelField(
            "Everything washed towards the Screen Picture out from the boat, full by Radius — " +
            "Fade Sharpness sets how soft its edge is — and a gradient rising from below " +
            "Gradient Bottom to world Y = 1. One set of numbers for the river " +
            "runs, the landscape and the spikes — and the sky, with Fade Sky ticked: this " +
            "foldout edits the preset the Level Select " +
            "Designer holds. " +
            "Edits land on it straight away — there is nothing to save.",
            EditorStyles.wordWrappedMiniLabel);

        var data = WorldData();
        if (data == null)
        {
            EditorGUILayout.HelpBox(
                "No Level Select Designer data found — open the Level Select Designer, or a " +
                "scene with a LevelSelectDataController in it.",
                MessageType.Info);
            return;
        }

        var preset = data.whiteFadePreset;
        if (preset == null)
        {
            EditorGUILayout.HelpBox(
                "This world holds no White Fade Preset, so nothing fades. Pick one under " +
                "Aesthetics in the Level Select Designer.",
                MessageType.Warning);
            return;
        }

        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField("Preset", preset, typeof(LevelSelectWhiteFadePreset), false);

        var so = new SerializedObject(preset);
        so.Update();

        EditorGUI.BeginChangeCheck();

        DrawChildren(so.FindProperty("whiteFade"));

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Screen Picture", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(
            "What the fade goes to: the ramp read from the bottom of the screen (left) to the " +
            "top (right), colour what it fades to and alpha how strongly, with white added by a " +
            "grain that scrolls sideways. All white with no grain is the old plain white fade.",
            EditorStyles.wordWrappedMiniLabel);
        DrawChildren(so.FindProperty("screenPicture"));

        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            WhiteFadeSettings.Push(preset.whiteFade);
            WhiteFadeScreenPicture.Push(preset.screenPicture);
            SceneView.RepaintAll();
        }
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

    /// <summary>
    /// The world the fade belongs to: the Level Select Designer's workspace while it is open,
    /// otherwise the scene's. The preset itself is an asset, so both hold the same one.
    /// </summary>
    private static LevelSelectDesignerData WorldData()
    {
        if (LevelSelectAestheticsPump.Preview != null) return LevelSelectAestheticsPump.Preview;

        if (_controller == null)
            _controller = Object.FindFirstObjectByType<LevelSelectDataController>();

        return _controller != null ? _controller.DesignerData : null;
    }
}
