using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Undocking the tools bar — the row of tools over the map (Draw, Select, … Add, Settings).
///
/// Undock lifts the bar out into its own small floating window (DesignerToolsBarWindow), kept in
/// front like the preset windows, and the map takes the bar's row. Dock on that window — or its ✕ —
/// puts the bar back. Each designer remembers which it was, and an undocked bar comes back
/// floating when the designer opens again.
///
/// A designer opts in with <see cref="CanFloatToolsBar"/> and draws
/// <see cref="DrawToolsBarDockButton"/> on its bar.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>True for a designer whose tools bar can be undocked into its own window.</summary>
    protected virtual bool CanFloatToolsBar => false;

    string ToolsBarFloatingKey => GetType().Name + "_ToolsBarFloating";

    bool _toolsBarFloating;
    bool _toolsBarFloatingLoaded;
    bool _drawingFloatingBar;    // the bar is being drawn in its floating window right now
    bool _openingFloatingBar;    // the window is on its way (opened after this GUI pass)
    DesignerToolsBarWindow _floatingBar;

    /// <summary>True while the tools bar is undocked into its own window.</summary>
    protected bool ToolsBarFloating
    {
        get
        {
            if (!CanFloatToolsBar) return false;
            if (!_toolsBarFloatingLoaded)
            {
                _toolsBarFloating       = EditorPrefs.GetBool(ToolsBarFloatingKey, false);
                _toolsBarFloatingLoaded = true;
            }
            return _toolsBarFloating;
        }
        set
        {
            _toolsBarFloating       = value;
            _toolsBarFloatingLoaded = true;
            EditorPrefs.SetBool(ToolsBarFloatingKey, value);
        }
    }

    /// <summary>
    /// A pick made from one of the bar's drop down menus, switched to in the designer's own GUI pass
    /// — so it lands even while the bar is floating in its own window.
    /// </summary>
    protected virtual void ApplyPendingTool() { }

    void ApplyBarPicks()
    {
        ApplyPendingSelectVariant();
        ApplyPendingTool();
    }

    /// <summary>The bar, drawn by its floating window.</summary>
    internal void DrawFloatingToolsBar()
    {
        _drawingFloatingBar = true;
        try     { DrawModeBar(); }
        finally { _drawingFloatingBar = false; }
    }

    /// <summary>Puts the bar back in the designer.</summary>
    internal void DockToolsBar()
    {
        ToolsBarFloating = false;
        _floatingBar     = null;
        Repaint();
    }

    /// <summary>
    /// Undock on the designer's bar, Dock on the floating one. Draw it on the bar, by Settings.
    /// </summary>
    protected void DrawToolsBarDockButton()
    {
        if (!CanFloatToolsBar) return;

        bool floating = _drawingFloatingBar;
        var  content  = floating
            ? new GUIContent("Dock",   "Put the tools bar back in the designer (closing this window does the same).")
            : new GUIContent("Undock", "Float the tools bar in its own window, kept in front like the preset windows.");
        if (!GUILayout.Button(content, EditorStyles.toolbarButton, GUILayout.Width(54f))) return;

        if (floating)
        {
            var bar = _floatingBar;
            DockToolsBar();
            if (bar != null) EditorApplication.delayCall += () => { if (bar != null) bar.CloseQuietly(); };
        }
        else
        {
            ToolsBarFloating = true;
            OpenFloatingToolsBar();
            Repaint();
        }
    }

    // While undocked, from DrawFrame: the window is open, and shows what the designer shows.
    void KeepFloatingToolsBar()
    {
        var bar = FloatingToolsBar();
        if (bar == null) { OpenFloatingToolsBar(); return; }
        if (Event.current.type == EventType.Repaint) bar.Repaint();
    }

    // This designer's floating bar, if one is open (found again after a reload or a restart).
    DesignerToolsBarWindow FloatingToolsBar()
    {
        if (_floatingBar != null) return _floatingBar;
        string type = GetType().Name;
        _floatingBar = Resources.FindObjectsOfTypeAll<DesignerToolsBarWindow>()
            .FirstOrDefault(w => w != null && (w.Designer == this || (w.Designer == null && w.DesignerType == type)));
        if (_floatingBar != null) _floatingBar.Bind(this);
        return _floatingBar;
    }

    // Opened after this GUI pass — a window shown mid-pass can upset the layout.
    void OpenFloatingToolsBar()
    {
        if (_openingFloatingBar) return;
        _openingFloatingBar = true;
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            _openingFloatingBar = false;
            if (!ToolsBarFloating || FloatingToolsBar() != null) return;
            _floatingBar = DesignerToolsBarWindow.Open(this);
            Repaint();
        };
    }
}

#endif
