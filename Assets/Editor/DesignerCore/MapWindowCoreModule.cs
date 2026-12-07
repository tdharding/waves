using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Undocking the map — the canvas between the designer's two panels.
///
/// Undock Map lifts the map out into its own window (DesignerMapWindow): an ordinary Unity window,
/// so it can be docked anywhere in the editor's layout, apart from the designer and its panels.
/// The designer keeps its bars and both panels. Dock Map — or the map window's ✕ — puts the map
/// back. Each designer remembers which it was, and an undocked map comes back in its own window
/// when the designer opens again.
///
/// It is the same map either way: the same view, tools, clicks and keys, drawn by the map window
/// instead of the designer. A designer opts in with <see cref="CanFloatMap"/> and draws
/// <see cref="DrawMapDockButton"/> on one of its bars.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>True for a designer whose map can be undocked into its own window.</summary>
    protected virtual bool CanFloatMap => false;

    string MapFloatingKey => GetType().Name + "_MapFloating";

    bool _mapFloating;
    bool _mapFloatingLoaded;
    bool _drawingFloatingMap;   // the map is being drawn in its own window right now
    bool _openingFloatingMap;   // the window is on its way (opened after this GUI pass)
    DesignerMapWindow _floatingMap;

    /// <summary>True while the map is undocked into its own window.</summary>
    protected bool MapFloating
    {
        get
        {
            if (!CanFloatMap) return false;
            if (!_mapFloatingLoaded)
            {
                _mapFloating       = EditorPrefs.GetBool(MapFloatingKey, false);
                _mapFloatingLoaded = true;
            }
            return _mapFloating;
        }
        set
        {
            _mapFloating       = value;
            _mapFloatingLoaded = true;
            EditorPrefs.SetBool(MapFloatingKey, value);
        }
    }

    /// <summary>True while this GUI pass is the map window's, not the designer's.</summary>
    protected bool DrawingFloatingMap => _drawingFloatingMap;

    /// <summary>Run in the map window before the map, as the designer's own GUI runs before its frame.</summary>
    protected virtual void BeforeFloatingMap() { }

    /// <summary>Run in the map window after the map, as the designer's own GUI runs after its frame.</summary>
    protected virtual void AfterFloatingMap() { }

    /// <summary>Something on the undocked map changed this pass (DrawFrame's change check, for the map window).</summary>
    protected virtual void FloatingMapChanged() { }

    /// <summary>The map, drawn by its own window.</summary>
    internal void DrawFloatingMap()
    {
        _drawingFloatingMap = true;
        try
        {
            UseComplexity();
            BeforeFloatingMap();
            EditorGUI.BeginChangeCheck();
            DrawCanvas();
            if (EditorGUI.EndChangeCheck()) FloatingMapChanged();
            AfterFloatingMap();
        }
        finally { _drawingFloatingMap = false; }
    }

    /// <summary>The map window's size while the map is undocked; null while it is in the designer.</summary>
    protected Vector2? FloatingMapSize()
    {
        if (!MapFloating) return null;
        var map = FloatingMap();
        return map != null ? map.position.size : (Vector2?)null;
    }

    /// <summary>Puts the map back in the designer.</summary>
    internal void DockMap()
    {
        MapFloating  = false;
        _floatingMap = null;
        Repaint();
    }

    /// <summary>Undock Map while the map is in the designer, Dock Map while it has its own window.</summary>
    protected void DrawMapDockButton()
    {
        if (!CanFloatMap) return;

        bool floating = MapFloating;
        var  content  = floating
            ? new GUIContent("Dock Map",   "Put the map back in the designer, between the panels (closing the map window does the same).")
            : new GUIContent("Undock Map", "Move the map into its own window, which docks anywhere in Unity apart from the panels.");
        if (!GUILayout.Button(content, EditorStyles.toolbarButton, GUILayout.Width(76f))) return;

        if (floating)
        {
            var map = FloatingMap();
            DockMap();
            if (map != null) EditorApplication.delayCall += () => { if (map != null) map.CloseQuietly(); };
        }
        else
        {
            MapFloating    = true;
            _canvasFocused = false;
            OpenFloatingMap();
            Repaint();
        }
        GUIUtility.ExitGUI();   // the frame's layout just changed under this pass
    }

    // While undocked, from DrawFrame where the map would be: the window is open and shows what the
    // designer shows, and the space between the panels stays empty.
    void DrawMapAway()
    {
        var map = FloatingMap();
        if (map == null) OpenFloatingMap();
        else if (Event.current.type == EventType.Repaint) map.Repaint();

        Rect away = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(away, PanelBack);
    }

    // A click anywhere in the designer is a click off the map, as it is with the map docked.
    void LetGoOfFloatingMapFocus()
    {
        if (!MapFloating || !_canvasFocused || Event.current.type != EventType.MouseDown) return;
        _canvasFocused = false;
        FloatingMap()?.Repaint();
    }

    // This designer's map window, if one is open (found again after a reload or a restart).
    DesignerMapWindow FloatingMap()
    {
        if (_floatingMap != null) return _floatingMap;
        string type = GetType().Name;
        _floatingMap = Resources.FindObjectsOfTypeAll<DesignerMapWindow>()
            .FirstOrDefault(w => w != null && (w.Designer == this || (w.Designer == null && w.DesignerType == type)));
        if (_floatingMap != null) _floatingMap.Bind(this);
        return _floatingMap;
    }

    // Opened after this GUI pass — a window shown mid-pass can upset the layout.
    void OpenFloatingMap()
    {
        if (_openingFloatingMap) return;
        _openingFloatingMap = true;
        EditorApplication.delayCall += () =>
        {
            if (this == null) return;
            _openingFloatingMap = false;
            if (!MapFloating || FloatingMap() != null) return;
            _floatingMap = DesignerMapWindow.Open(this);
            Repaint();
        };
    }
}

#endif
