using System;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The ✕ beside anything added onto a piece — a river node's pool, archway, bridge, shop,
/// arena or outpost — that takes it off again, without going back to the Add ▾ menu.
///
/// Every designer draws its additions' headings through <see cref="AdditionHeading"/>, so the
/// ✕ looks and behaves the same everywhere. New additions use it too.
/// </summary>
public abstract partial class DesignerCore
{
    private static readonly Color RemoveTint = new Color(1f, 0.4f, 0.4f);

    /// <summary>
    /// A bold heading for an addition with a ✕ at its right. Clicking the ✕ runs
    /// <paramref name="remove"/> once the panel has finished drawing, so the panel never changes
    /// half way down; <paramref name="remove"/> does its own Undo and rebuild.
    /// </summary>
    protected void AdditionHeading(string title, string removeTip, Action remove)
    {
        using (var row = BeginPanelRow())
        {
            row.FillLabel(title, EditorStyles.boldLabel, reserve: 24f);
            if (RemoveButton(removeTip, row)) QueueRemoval(remove);
        }
        MarkSelectionHeading(title);   // pins at the panel's top when it is what's selected (SelectionHeadingCoreModule)
    }

    /// <summary>
    /// The ✕ on its own, for a row that is already a line of buttons (a list of additions).
    /// True on the click — pass the removal to <see cref="QueueRemoval"/>.
    /// </summary>
    protected static bool RemoveButton(string removeTip, PanelRow row = null)
    {
        row?.Fit(20f);
        var prev = GUI.backgroundColor;
        GUI.backgroundColor = RemoveTint;
        bool clicked = GUILayout.Button(new GUIContent("✕", removeTip), EditorStyles.miniButton,
                                        GUILayout.Width(20f));
        GUI.backgroundColor = prev;
        return clicked;
    }

    /// Runs a removal after this draw, then repaints.
    protected void QueueRemoval(Action remove)
    {
        if (remove == null) return;
        GUI.FocusControl(null);
        EditorApplication.delayCall += () =>
        {
            if (this == null || DesignData == null) return;
            remove();
            Repaint();
        };
    }
}

#endif
