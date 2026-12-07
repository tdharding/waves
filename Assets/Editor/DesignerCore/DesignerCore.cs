using System;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core: what the Level Select Designer and the Interior Designer have in
/// common, written once so a change to how a designer works reaches both.
///
/// This first part is the frame every designer sits in:
///
///   ┌ toolbar ─────────────────────────────────────────────────────┐
///   │            │ tool row (lined up over the map)               │
///   ├ left panel ┼─┬ map ───────────────────────────────┬─┬ right ┤
///   │            │↔│                                     │↔│ panel │
///   └────────────┴─┴─────────────────────────────────────┴─┴───────┘
///
/// The two handles drag the panels wider or narrower, and each designer keeps its own widths.
/// A thin strip before the right panel's handle hides the whole right panel (▸) and brings it back (◂).
/// What goes inside the panels, on the map and on the two bars is each designer's own.
///
/// Members keep the names they had in the Level Select Designer, so its code — and anything
/// written against it in the meantime — goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore : EditorWindow
{
    // ─────────────────────────────────────────────
    // PANELS
    // ─────────────────────────────────────────────

    protected const float HANDLE_W    = 5f;
    protected const float PANEL_MIN_W = 120f;
    protected const float PANEL_MAX_W = 600f;

    protected static readonly Color PanelBack = new Color(0.22f, 0.22f, 0.22f, 1f);

    protected float _leftPanelWidth  = 210f;
    protected float _rightPanelWidth = 175f;
    protected bool  _isResizingLeft;
    protected bool  _isResizingRight;

    /// <summary>Where this designer keeps its left panel's width between sessions.</summary>
    protected abstract string LeftPanelWidthKey  { get; }

    /// <summary>Where this designer keeps its right panel's width between sessions.</summary>
    protected abstract string RightPanelWidthKey { get; }

    /// <summary>Picks the panel widths up from where they were last left.</summary>
    protected void LoadPanelWidths(float defaultLeft, float defaultRight)
    {
        _leftPanelWidth  = EditorPrefs.GetFloat(LeftPanelWidthKey,  defaultLeft);
        _rightPanelWidth = EditorPrefs.GetFloat(RightPanelWidthKey, defaultRight);
    }

    protected void SavePanelWidths()
    {
        EditorPrefs.SetFloat(LeftPanelWidthKey,  _leftPanelWidth);
        EditorPrefs.SetFloat(RightPanelWidthKey, _rightPanelWidth);
    }

    // ── Hiding the right panel ────────────────────
    // A thin strip sits between the map and the right panel with a ▸ at its top: click it and the
    // whole right panel goes, leaving just the strip (now ◂) at the window's edge to bring it back.
    // Each designer remembers whether its panel was hidden, beside its width.

    protected const float PANEL_STRIP_W = 16f;

    static GUIStyle _stripButtonStyle;

    bool _rightPanelHidden;
    bool _rightPanelHiddenLoaded;

    string RightPanelHiddenKey => RightPanelWidthKey + "_Hidden";

    /// <summary>True while the right panel is hidden away.</summary>
    protected bool RightPanelHidden
    {
        get
        {
            if (!_rightPanelHiddenLoaded)
            {
                _rightPanelHidden       = EditorPrefs.GetBool(RightPanelHiddenKey, false);
                _rightPanelHiddenLoaded = true;
            }
            return _rightPanelHidden;
        }
        set
        {
            _rightPanelHidden       = value;
            _rightPanelHiddenLoaded = true;
            EditorPrefs.SetBool(RightPanelHiddenKey, value);
        }
    }

    /// <summary>How much of the window's width the right panel takes as things stand (0 when hidden).</summary>
    protected float RightPanelShownWidth => RightPanelHidden ? 0f : _rightPanelWidth;

    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER DRAWS
    // ─────────────────────────────────────────────

    /// <summary>The top bar, across the whole window.</summary>
    protected abstract void DrawToolbar();

    /// <summary>The tool row under it — start it with <see cref="BeginModeBar"/> so it lines up over the map.</summary>
    protected abstract void DrawModeBar();

    /// <summary>The left panel — start it with <see cref="BeginPanel"/>.</summary>
    protected abstract void DrawLeftPanel();

    /// <summary>The map, filling whatever the panels leave.</summary>
    protected abstract void DrawCanvas();

    /// <summary>The right panel — start it with <see cref="BeginPanel"/>.</summary>
    protected abstract void DrawRightPanel();

    // ─────────────────────────────────────────────
    // THE FRAME
    // ─────────────────────────────────────────────

    /// <summary>
    /// Draws the whole frame: both bars, then the left panel, the map and the right panel with a
    /// handle between each. True when anything in the panels or on the map changed this pass.
    ///
    /// <paramref name="afterPart"/>, when given, is told as each part finishes — "bars", "left",
    /// "canvas", "right" — for a designer timing its own passes.
    /// </summary>
    protected bool DrawFrame(Action<string> afterPart = null)
    {
        SelectUndoDbgTick();   // [SelectUndoDbg] temporary


        // Whatever this pass builds, it builds with this designer's Complexity counts.
        UseComplexity();

        // With the map undocked, a click in the designer lets go of its keyboard focus.
        LetGoOfFloatingMapFocus();

        DrawToolbar();
        // Picks from the tools bar's drop downs land here, wherever the bar is (ToolsBarCoreModule.cs).
        if (Event.current.type == EventType.Layout) ApplyBarPicks();
        // An undocked tools bar floats in its own window, and the map takes its row.
        if (ToolsBarFloating) KeepFloatingToolsBar();
        else                  DrawModeBar();
        afterPart?.Invoke("bars");

        EditorGUI.BeginChangeCheck();
        ResetPanelRows();
        EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));

        // The left panel's field labels narrow with it, so values keep their room (PanelRowCoreModule.cs).
        float labelWidth = EditorGUIUtility.labelWidth;
        EditorGUIUtility.labelWidth = PanelLabelWidth(_leftPanelWidth);
        try     { DrawLeftPanel(); }
        finally { EditorGUIUtility.labelWidth = labelWidth; }
        afterPart?.Invoke("left");
        DrawPanelHandle(ref _isResizingLeft,  ref _leftPanelWidth,  +1f);
        // An undocked map is in its own window, and its space here stays empty (MapWindowCoreModule.cs).
        if (MapFloating) DrawMapAway();
        else             DrawCanvas();
        afterPart?.Invoke("canvas");
        DrawRightPanelStrip();
        if (!RightPanelHidden)
        {
            DrawPanelHandle(ref _isResizingRight, ref _rightPanelWidth, -1f);
            DrawRightPanel();
        }
        afterPart?.Invoke("right");
        EditorGUILayout.EndHorizontal();
        return EditorGUI.EndChangeCheck();
    }

    /// <summary>
    /// Starts the tool row: a toolbar, with a space as wide as the left panel and its handle so the
    /// tools sit over the map. End it with <c>EditorGUILayout.EndHorizontal()</c>.
    /// </summary>
    protected void BeginModeBar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (!_drawingFloatingBar)   // floating in its own window, there's no map to line up over
            GUILayout.Space(_leftPanelWidth + HANDLE_W);
    }

    /// <summary>
    /// Starts a panel of the given width, its background drawn. End it with
    /// <c>EditorGUILayout.EndVertical()</c>.
    /// </summary>
    protected Rect BeginPanel(float width)
    {
        SetPanelWidthNow(width);
        Rect rect = EditorGUILayout.BeginVertical(GUILayout.Width(width), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(rect, PanelBack);
        return rect;
    }

    /// <summary>The strip beside the right panel: ▸ at its top hides the panel, ◂ brings it back.</summary>
    void DrawRightPanelStrip()
    {
        Rect strip = GUILayoutUtility.GetRect(PANEL_STRIP_W, PANEL_STRIP_W,
            GUILayout.Width(PANEL_STRIP_W), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(strip, PanelBack);

        // The mini button's own side padding is wider than the strip and clipped the arrow away,
        // leaving a blank sliver that read as part of the map's scrollbar — so no padding here.
        if (_stripButtonStyle == null)
            _stripButtonStyle = new GUIStyle(EditorStyles.miniButton)
            {
                padding   = new RectOffset(0, 0, 0, 0),
                margin    = new RectOffset(0, 0, 0, 0),
                alignment = TextAnchor.MiddleCenter,
                fontSize  = 12,
            };

        bool hidden = RightPanelHidden;
        var button  = new Rect(strip.x + 1f, strip.y + 2f, strip.width - 2f, 24f);
        var content = new GUIContent(hidden ? "◂" : "▸", hidden ? "Show the right panel" : "Hide the right panel");
        if (GUI.Button(button, content, _stripButtonStyle))
        {
            RightPanelHidden = !hidden;
            _isResizingRight = false;
            GUI.FocusControl(null);
            Repaint();
        }
    }

    // sign: +1 = left handle (dragging right widens the left panel), -1 = right handle (dragging right narrows the right panel)
    protected void DrawPanelHandle(ref bool resizing, ref float panelWidth, float sign)
    {
        Rect r = GUILayoutUtility.GetRect(HANDLE_W, HANDLE_W,
            GUILayout.Width(HANDLE_W), GUILayout.ExpandHeight(true));

        bool hovered = r.Contains(Event.current.mousePosition);
        EditorGUI.DrawRect(r,
            resizing ? new Color(0.4f, 0.7f, 1f, 0.9f) :
            hovered  ? new Color(0.6f, 0.6f, 0.6f, 0.6f) :
                       new Color(0.2f, 0.2f, 0.2f, 0.5f));
        EditorGUIUtility.AddCursorRect(r, MouseCursor.ResizeHorizontal);

        Event e = Event.current;
        switch (e.type)
        {
            case EventType.MouseDown:
                if (r.Contains(e.mousePosition))
                {
                    resizing = true;
                    e.Use();
                }
                break;
            case EventType.MouseDrag:
                if (resizing)
                {
                    panelWidth = Mathf.Clamp(panelWidth + e.delta.x * sign, PANEL_MIN_W, PANEL_MAX_W);
                    EditorPrefs.SetFloat(sign > 0 ? LeftPanelWidthKey : RightPanelWidthKey, panelWidth);
                    Repaint();
                    e.Use();
                }
                break;
            case EventType.MouseUp:
                if (resizing)
                {
                    resizing = false;
                    e.Use();
                }
                break;
        }
    }

    // ─────────────────────────────────────────────
    // SECTIONS
    // ─────────────────────────────────────────────

    /// <summary>A boxed fold-out section inside a panel, the same look in every designer.</summary>
    protected static void DrawSetupSubFoldout(ref bool state, string label, Action drawContent)
    {
        var prevBg = GUI.backgroundColor;
        GUI.backgroundColor = new Color(0.28f, 0.28f, 0.28f, 1f);
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        GUI.backgroundColor = prevBg;

        state = EditorGUILayout.Foldout(state, label, true, EditorStyles.foldoutHeader);
        if (state)
        {
            EditorGUILayout.Space(2);
            drawContent();
            EditorGUILayout.Space(2);
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space(1);
    }
}

#endif
