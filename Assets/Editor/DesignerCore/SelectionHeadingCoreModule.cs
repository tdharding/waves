using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The heading of whatever is selected — "Structure 3 — Block, Turret", "Pipe", "Selected Node"…
/// stays pinned at the top of the left panel once it has scrolled up out of sight, so it's always
/// clear what kind of thing the settings below belong to.
///
/// A designer opens its left panel's scroll with <see cref="BeginSelectionScroll"/> and closes it
/// with <see cref="EndSelectionScroll"/>. Each selection panel draws its heading with
/// <see cref="SelectionHeading"/> (or calls <see cref="MarkSelectionHeading"/> straight after a
/// heading of its own, such as a foldout or an <see cref="AdditionHeading"/>). The first heading
/// marked in the panel is the one that pins, so a heading drawn further down — a pool under a
/// river's node row — never takes the place of the selection's own.
/// </summary>
public abstract partial class DesignerCore
{
    private string _selectionHeadingTitle;   // the first heading marked in this repaint
    private float  _selectionHeadingY;       // its top, in the scroll's content
    private Rect   _pinnedHeadingRect;       // where the pinned heading was drawn last repaint (zero = not shown)

    /// <summary>The left panel's scroll view, with the selection's heading pinned over its top.</summary>
    protected Vector2 BeginSelectionScroll(Vector2 scroll)
    {
        _selectionHeadingTitle = null;

        // A click on the pinned heading stops there, not on the field hidden under it.
        var e = Event.current;
        if (e.type == EventType.MouseDown && _pinnedHeadingRect.width > 0f &&
            _pinnedHeadingRect.Contains(e.mousePosition))
            e.Use();

        return EditorGUILayout.BeginScrollView(scroll);
    }

    /// <summary>Closes <see cref="BeginSelectionScroll"/>; pass the same scroll position.</summary>
    protected void EndSelectionScroll(Vector2 scroll)
    {
        EditorGUILayout.EndScrollView();
        if (Event.current.type != EventType.Repaint) return;

        _pinnedHeadingRect = Rect.zero;
        if (_selectionHeadingTitle == null || scroll.y <= _selectionHeadingY) return;   // still in view

        Rect view = GUILayoutUtility.GetLastRect();
        float h   = EditorGUIUtility.singleLineHeight + 4f;
        var bar   = new Rect(view.x, view.y, view.width - GUI.skin.verticalScrollbar.fixedWidth, h);

        EditorGUI.DrawRect(bar, EditorGUIUtility.isProSkin ? new Color(0.22f, 0.22f, 0.22f, 1f)
                                                           : new Color(0.76f, 0.76f, 0.76f, 1f));
        EditorGUI.DrawRect(new Rect(bar.x, bar.yMax - 1f, bar.width, 1f), new Color(0.12f, 0.12f, 0.12f, 1f));
        GUI.Label(new Rect(bar.x + 4f, bar.y + 2f, bar.width - 8f, h - 4f), _selectionHeadingTitle,
                  EditorStyles.boldLabel);
        _pinnedHeadingRect = bar;
    }

    /// <summary>A selection panel's bold heading, the one that pins when scrolled out of sight.</summary>
    protected void SelectionHeading(string title)
    {
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        MarkSelectionHeading(title);
    }

    /// <summary>Marks the control just drawn as the selection's heading, shown pinned as <paramref name="title"/>.</summary>
    protected void MarkSelectionHeading(string title)
    {
        if (_selectionHeadingTitle != null || Event.current.type != EventType.Repaint) return;
        _selectionHeadingTitle = title;
        _selectionHeadingY     = GUILayoutUtility.GetLastRect().y;
    }
}

#endif
