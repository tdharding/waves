using UnityEditor;
using UnityEngine;

/// <summary>
/// Reflections: the world mirrored in the river water and the wave water. The maps are baked
/// (Bake Reflections — <see cref="LevelSelectReflectionBaker"/>); everything else here is live.
/// </summary>
public partial class LevelSelectLightingWindow
{
    private static readonly string[] ReflectionSizeNames =
        System.Array.ConvertAll(LevelSelectReflectionBaker.Sizes, s => $"{s} × {s}");

    private static void DrawReflections(LevelSelectLight light)
    {
        EditorGUILayout.LabelField(
            "The hills, walls and structures mirrored in the river water and the wave water, seen " +
            "from wherever the camera is. Baked from above, so the underside of a bridge or an arch " +
            "reflects solid and a wall's side takes its top's shade. The boat and the angel move, so " +
            "they are not in it. Everything but the map size is live.",
            EditorStyles.wordWrappedMiniLabel);

        var so = new SerializedObject(light);
        so.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(so.FindProperty("reflectionStrength"), new GUIContent("Reflection Strength"));
        EditorGUILayout.PropertyField(so.FindProperty("reflectionFadeDistance"), new GUIContent("Fade Distance"));
        EditorGUILayout.PropertyField(so.FindProperty("reflectionBlur"), new GUIContent("Blur"));
        EditorGUILayout.PropertyField(so.FindProperty("reflectionWaveWobble"), new GUIContent("Wave Wobble"));
        EditorGUILayout.PropertyField(so.FindProperty("reflectionSteps"), new GUIContent("Steps"));

        var sizeProp = so.FindProperty("reflectionMapSize");
        int index  = System.Array.IndexOf(LevelSelectReflectionBaker.Sizes, LevelSelectReflectionBaker.SizeOf(light));
        int picked = EditorGUILayout.Popup(new GUIContent("Bake Resolution", sizeProp.tooltip), index, ReflectionSizeNames);
        if (picked != index) sizeProp.intValue = LevelSelectReflectionBaker.Sizes[picked];
        if (EditorGUI.EndChangeCheck())
        {
            so.ApplyModifiedProperties();
            Refresh();
        }

        // Drawn from what the reflection really uses, so an unset gradient shows as the black to
        // white it is read as — and is only written onto the light once it is edited.
        EditorGUI.BeginChangeCheck();
        var gradient = EditorGUILayout.GradientField(
            new GUIContent("Gradient Map", so.FindProperty("reflectionGradient").tooltip),
            light.ReflectionGradient);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(light, "Reflection Gradient Map");
            light.reflectionGradient    = LevelSelectShadowGradients.Copy(gradient);
            light.reflectionGradientSet = true;
            EditorUtility.SetDirty(light);
            Refresh();
        }

        int size = LevelSelectReflectionBaker.SizeOf(light);
        if (light.reflectionHeightMap == null || light.reflectionShadeMap == null || light.reflectionRect.z <= 0f)
            EditorGUILayout.HelpBox("No reflections baked yet, so the water reflects nothing.", MessageType.Info);
        else if (Vector3.Distance(light.reflectionBakedFrom, light.transform.position) > 0.001f)
            EditorGUILayout.HelpBox("The light has moved since the reflections were baked — they are " +
                                    "still shaded from where it stood. Bake again to move it.",
                                    MessageType.Warning);
        else if (light.reflectionHeightMap.width != size)
            EditorGUILayout.HelpBox($"The baked maps are {light.reflectionHeightMap.width} × " +
                                    $"{light.reflectionHeightMap.height}. Bake again to make them {size} × {size}.",
                                    MessageType.Warning);
        else
            EditorGUILayout.LabelField("Reflections baked. Bake again after moving anything above the water.",
                                       EditorStyles.wordWrappedMiniLabel);

        if (GUILayout.Button("Bake Reflections")) LevelSelectReflectionBaker.Bake(light);
    }
}
