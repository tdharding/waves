using UnityEditor;
using UnityEngine;

/// <summary>
/// Draws a <see cref="TunerSectionAttribute"/> the way Unity draws a [Header] — unless a tuner
/// that turns these into fold outs is drawing, in which case it takes no room at all.
/// </summary>
[CustomPropertyDrawer(typeof(TunerSectionAttribute))]
public class TunerSectionDrawer : DecoratorDrawer
{
    /// <summary>Set by a tuner around its own drawing, so the fold out's title is the only one.</summary>
    public static bool Hidden;

    public override float GetHeight() =>
        Hidden ? 0f : EditorGUIUtility.singleLineHeight * 1.5f;

    public override void OnGUI(Rect position)
    {
        if (Hidden) return;
        position.yMin += EditorGUIUtility.singleLineHeight * 0.5f;
        position = EditorGUI.IndentedRect(position);
        GUI.Label(position, ((TunerSectionAttribute)attribute).title, EditorStyles.boldLabel);
    }
}
