using UnityEditor;
using UnityEngine;

/// <summary>
/// The Preset Editor's page for a Porthole Light Ray Preset: how the beam out of every porthole
/// wearing it looks. Each beam reads its preset every frame, so while Apply Live is on they are
/// pointed at this window's copy (<see cref="PortholeLightRayPreset.ShowLive"/>, in
/// ShowEffectsLive) until it is handed back.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    private void DrawPortholeLightRay(PortholeLightRayPreset p)
    {
        EditorGUILayout.LabelField("Every porthole wearing this preset under its Porthole Light Rays tick draws its " +
                                   "beam like this — a round beam the size of the hole, leading out of it away from " +
                                   "the Level Select Light. The tick itself stays with each porthole.",
                                   EditorStyles.wordWrappedMiniLabel);
        EditorGUILayout.Space(2);

        // Plain fields, not a SerializedObject: the copy is HideAndDontSave, whose NotEditable flag
        // greys every PropertyField out.
        var t = typeof(PortholeLightRayPreset);
        EditorGUI.BeginChangeCheck();
        float length     = Mathf.Max(0f, EditorGUILayout.FloatField(FieldLabel(t, nameof(p.length)), p.length));
        float brightness = Mathf.Max(0f, EditorGUILayout.FloatField(FieldLabel(t, nameof(p.brightness)), p.brightness));
        var   ramp       = EditorGUILayout.GradientField(
            FieldLabel(t, nameof(p.gradientRamp)), p.gradientRamp ?? PortholeLightRayPreset.Fade(), false);
        float opacity    = EditorGUILayout.Slider(FieldLabel(t, nameof(p.opacity)), p.opacity, 0f, 1f);
        if (EditorGUI.EndChangeCheck())
        {
            Commit("Edit Porthole Light Ray Preset", () =>
            {
                p.length       = length;
                p.brightness   = brightness;
                p.gradientRamp = CopyGradient(ramp);   // its own copy, never shared with the field's
                p.opacity      = opacity;
            });
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }
    }
}
