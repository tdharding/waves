using UnityEditor;
using UnityEngine;

/// <summary>
/// Draws a <see cref="LandscapeVariant"/> as a dropdown of the variants the settings beside it
/// actually hold — A, B, C, D and any added after — rather than as the enum, which only names the
/// first four. One still pointing at a variant that has since been removed says so, and draws as
/// A until it is given another. The landscape's copy of StoneFaceKindDrawer. With
/// <see cref="FollowLandscapeOptionAttribute"/> it offers Landscape — follow the ground — first.
/// </summary>
[CustomPropertyDrawer(typeof(LandscapeVariant))]
[CustomPropertyDrawer(typeof(FollowLandscapeOptionAttribute))]
public class LandscapeVariantDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        bool follow = fieldInfo != null &&
                      fieldInfo.IsDefined(typeof(FollowLandscapeOptionAttribute), false);

        int count = VariantCount(property);
        int value = property.intValue;
        int first = follow ? 1 : 0;

        // Landscape first where it is offered, one option per variant, plus the value itself on
        // the end when it names a variant that is no longer there.
        bool missing = (value < 0 && !follow) || (value != -1 && value < 0) || value >= count;
        var  labels  = new GUIContent[first + count + (missing ? 1 : 0)];
        var  values  = new int[labels.Length];

        if (follow)
        {
            values[0] = (int)LandscapeVariant.FollowLandscape;
            labels[0] = new GUIContent("Landscape (follows the ground)");
        }

        for (int v = 0; v < count; v++)
        {
            values[first + v] = v;
            labels[first + v] = new GUIContent("Variant " + LandscapeShadingSettings.VariantLetter(v));
        }

        if (missing)
        {
            values[labels.Length - 1] = value;
            labels[labels.Length - 1] = new GUIContent(value < 0
                ? "(none — draws as A)"
                : "Variant " + LandscapeShadingSettings.VariantLetter(value) + " (removed — draws as A)");
        }

        int index = System.Array.IndexOf(values, value);

        label = EditorGUI.BeginProperty(position, label, property);
        EditorGUI.BeginChangeCheck();
        int picked = EditorGUI.Popup(position, label, index, labels);
        if (EditorGUI.EndChangeCheck() && picked >= 0) property.intValue = values[picked];
        EditorGUI.EndProperty();
    }

    /// <summary>
    /// How many variants the settings this field belongs to hold — read off the list beside it,
    /// so the dropdown follows the tuner's Add and Remove as they happen.
    /// </summary>
    private static int VariantCount(SerializedProperty property)
    {
        string path   = property.propertyPath;
        int    dot    = path.LastIndexOf('.');
        string parent = dot >= 0 ? path.Substring(0, dot) + "." : string.Empty;

        var list = property.serializedObject.FindProperty(
            parent + nameof(LandscapeShadingSettings.variants));

        int held = list != null && list.isArray ? list.arraySize : 0;
        return Mathf.Max(held, LandscapeShadingSettings.FixedVariants);
    }
}
