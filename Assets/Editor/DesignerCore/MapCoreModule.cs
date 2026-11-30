using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared map view: looking down on the world, panning, zooming, the grid, the
/// scrollbars along two edges, and the map taking keyboard focus when clicked.
///
/// The map is seen from above with world X running right to left and Z running down the window —
/// the way the Level Select Designer has always shown it. Middle-drag or Space+drag pans (the Invert
/// Pan settings turn either way round), the scroll wheel zooms about the mouse.
///
/// Members keep the names they had in the Level Select Designer.
/// </summary>
public abstract partial class DesignerCore
{
    protected const float SCROLLBAR_W = 14f;

    protected static readonly Color MapBackground = new Color(0.15f, 0.15f, 0.15f);

    protected Vector2 _viewCenter = Vector2.zero;   // world X and Z at the middle of the map
    protected float   _zoom       = 20f;            // pixels per world unit
    protected bool    _isPanning;
    protected bool    _spaceHeld;
    protected Vector2 _panStart;
    protected Vector2 _viewCenterAtPanStart;
    protected Rect    _canvasRect;
    protected bool    _canvasFocused;

    // ─────────────────────────────────────────────
    // WHERE THE VIEW IS KEPT
    // ─────────────────────────────────────────────

    protected abstract string ViewCenterXKey { get; }
    protected abstract string ViewCenterZKey { get; }
    protected abstract string ZoomKey        { get; }

    /// <summary>Picks the view up from where it was last left.</summary>
    protected void LoadViewPrefs(float defaultZoom)
    {
        _viewCenter = new Vector2(EditorPrefs.GetFloat(ViewCenterXKey, 0f), EditorPrefs.GetFloat(ViewCenterZKey, 0f));
        _zoom       = EditorPrefs.GetFloat(ZoomKey, defaultZoom);
    }

    /// <summary>Keeps the view and the panel widths for next time.</summary>
    protected void SaveViewPrefs()
    {
        EditorPrefs.SetFloat(ViewCenterXKey, _viewCenter.x);
        EditorPrefs.SetFloat(ViewCenterZKey, _viewCenter.y);
        EditorPrefs.SetFloat(ZoomKey,        _zoom);
        SavePanelWidths();
    }

    /// <summary>The world rect (X and Z) covering everything worth scrolling to, with a margin.</summary>
    protected abstract Rect CanvasContentBounds();

    // ─────────────────────────────────────────────
    // WORLD AND MAP
    // ─────────────────────────────────────────────

    /// <summary>A world point (its X and Z) on the map.</summary>
    protected Vector2 WorldToCanvas(Vector3 world)
    {
        Vector2 center = _canvasRect.center;
        return new Vector2(
            center.x - (world.x - _viewCenter.x) * _zoom,
            center.y + (world.z - _viewCenter.y) * _zoom);
    }

    /// <summary>A point on the map as world X and Z.</summary>
    protected Vector2 CanvasToWorld2D(Vector2 canvas)
    {
        Vector2 center = _canvasRect.center;
        return new Vector2(
            -(canvas.x - center.x) / _zoom + _viewCenter.x,
             (canvas.y - center.y) / _zoom + _viewCenter.y);
    }

    // ─────────────────────────────────────────────
    // LAYING THE MAP OUT
    // ─────────────────────────────────────────────

    /// <summary>
    /// Takes the space the panels leave for the map, keeping strips along the bottom and right for
    /// the scrollbars. True when there is room for them.
    /// </summary>
    protected bool LayoutCanvas(out Rect fullRect)
    {
        fullRect = GUILayoutUtility.GetRect(0, 0, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

        bool  showBars = fullRect.width > SCROLLBAR_W * 4f && fullRect.height > SCROLLBAR_W * 4f;
        float barW     = showBars ? SCROLLBAR_W : 0f;
        _canvasRect = new Rect(fullRect.x, fullRect.y, fullRect.width - barW, fullRect.height - barW);
        return showBars;
    }

    /// <summary>The map's background, edged in blue while it has keyboard focus.</summary>
    protected void DrawCanvasBackground()
    {
        if (Event.current.type != EventType.Repaint) return;

        EditorGUI.DrawRect(_canvasRect, MapBackground);
        if (!_canvasFocused) return;

        const float B = 2f;
        var col = new Color(0.3f, 0.7f, 1f, 0.9f);
        EditorGUI.DrawRect(new Rect(_canvasRect.x, _canvasRect.y, _canvasRect.width, B), col);
        EditorGUI.DrawRect(new Rect(_canvasRect.x, _canvasRect.yMax - B, _canvasRect.width, B), col);
        EditorGUI.DrawRect(new Rect(_canvasRect.x, _canvasRect.y, B, _canvasRect.height), col);
        EditorGUI.DrawRect(new Rect(_canvasRect.xMax - B, _canvasRect.y, B, _canvasRect.height), col);
    }

    /// <summary>
    /// Clips drawing to the map so nothing bleeds over the panels, and takes the map's own corner as
    /// the origin while drawing — <see cref="WorldToCanvas"/> then gives points inside the clip.
    /// Hand the result to <see cref="EndCanvasClip"/>.
    /// </summary>
    protected Rect BeginCanvasClip()
    {
        var absolute = _canvasRect;
        _canvasRect = new Rect(Vector2.zero, _canvasRect.size);
        GUI.BeginClip(absolute);
        return absolute;
    }

    protected void EndCanvasClip(Rect absolute)
    {
        GUI.EndClip();
        _canvasRect = absolute;
    }

    // ─────────────────────────────────────────────
    // FOCUS, PANNING AND ZOOMING
    // ─────────────────────────────────────────────

    /// <summary>A click on the map gives it keyboard focus (and takes it from any text field); a click off it lets go.</summary>
    protected void HandleCanvasFocus(Event e, bool inCanvas)
    {
        if (e.type != EventType.MouseDown) return;
        if (inCanvas)
        {
            _canvasFocused = true;
            GUIUtility.keyboardControl = 0;
        }
        else _canvasFocused = false;
        Repaint();
    }

    /// <summary>Space held over the map, for Space+drag panning — used, so it doesn't trigger Unity shortcuts.</summary>
    protected void HandleSpaceKey(Event e, bool inCanvas)
    {
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Space && inCanvas)
        {
            _spaceHeld = true;
            Repaint();
            e.Use();
        }
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Space && !inCanvas)
            _spaceHeld = false;   // safety: lost focus

        if (e.type == EventType.KeyUp && e.keyCode == KeyCode.Space)
        {
            _spaceHeld = false;
            Repaint();
            e.Use();
        }
    }

    /// <summary>Space + left-drag or middle-drag pans; the scroll wheel zooms about the mouse.</summary>
    protected void HandlePanAndZoom(Event e, bool inCanvas)
    {
        bool startSpacePan  = _spaceHeld && e.type == EventType.MouseDown && e.button == 0 && inCanvas;
        bool startMiddlePan = e.type == EventType.MouseDown && e.button == 2 && inCanvas;

        if (startSpacePan || startMiddlePan)
        {
            _isPanning            = true;
            _panStart             = e.mousePosition;
            _viewCenterAtPanStart = _viewCenter;
            e.Use();
        }
        if (e.type == EventType.MouseDrag && _isPanning)
        {
            Vector2 panDelta = (e.mousePosition - _panStart) / _zoom;
            if (LevelSelectDesignerSettings.InvertPanX) panDelta.x = -panDelta.x;
            if (LevelSelectDesignerSettings.InvertPanY) panDelta.y = -panDelta.y;
            _viewCenter = _viewCenterAtPanStart + panDelta;
            SaveViewPrefs();
            Repaint();
            e.Use();
        }
        if (e.type == EventType.MouseUp && _isPanning)
        {
            _isPanning = false;
            e.Use();
        }

        if (e.type == EventType.ScrollWheel && inCanvas)
        {
            Vector2 worldBefore = CanvasToWorld2D(e.mousePosition);
            _zoom *= 1f - e.delta.y * 0.05f;
            _zoom  = Mathf.Clamp(_zoom, 0.5f, 400f);
            Vector2 worldAfter = CanvasToWorld2D(e.mousePosition);
            _viewCenter += worldBefore - worldAfter;
            SaveViewPrefs();
            Repaint();
            e.Use();
        }
    }

    /// <summary>The hand cursor while Space is held over the map.</summary>
    protected void ShowPanCursor(bool inCanvas)
    {
        if (_spaceHeld && inCanvas)
            EditorGUIUtility.AddCursorRect(_canvasRect, _isPanning ? MouseCursor.Pan : MouseCursor.Link);
    }

    // ─────────────────────────────────────────────
    // GRID AND SCROLLBARS
    // ─────────────────────────────────────────────

    protected void DrawCanvasGrid()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_zoom < 3f) return;

        float   worldStep = ChooseGridStep();
        Vector2 topLeft   = CanvasToWorld2D(_canvasRect.min);
        Vector2 botRight  = CanvasToWorld2D(_canvasRect.max);

        Handles.BeginGUI();

        Handles.color = new Color(1f, 1f, 1f, 0.05f);
        float startX = Mathf.Floor(topLeft.x / worldStep) * worldStep;
        float startZ = Mathf.Floor(topLeft.y / worldStep) * worldStep;

        for (float x = startX; x <= botRight.x + worldStep; x += worldStep)
            Handles.DrawLine(WorldToCanvas(new Vector3(x, 0, topLeft.y)), WorldToCanvas(new Vector3(x, 0, botRight.y)));
        for (float z = startZ; z <= botRight.y + worldStep; z += worldStep)
            Handles.DrawLine(WorldToCanvas(new Vector3(topLeft.x, 0, z)), WorldToCanvas(new Vector3(botRight.x, 0, z)));

        // Origin axes
        Handles.color = new Color(1f, 1f, 1f, 0.18f);
        Handles.DrawLine(WorldToCanvas(new Vector3(0, 0, topLeft.y)),  WorldToCanvas(new Vector3(0, 0, botRight.y)));
        Handles.DrawLine(WorldToCanvas(new Vector3(topLeft.x, 0, 0)),  WorldToCanvas(new Vector3(botRight.x, 0, 0)));

        Handles.EndGUI();
    }

    protected float ChooseGridStep()
    {
        float raw = 80f / _zoom;
        float mag = Mathf.Pow(10, Mathf.Floor(Mathf.Log10(raw)));
        float n   = raw / mag;
        return n < 2f ? mag : n < 5f ? 2f * mag : 5f * mag;
    }

    // The horizontal bar works in map X, which is world X negated (see WorldToCanvas), so dragging
    // right moves the view right.
    protected void DrawCanvasScrollbars(Rect fullRect)
    {
        Rect  content = CanvasContentBounds();
        float visW    = _canvasRect.width  / _zoom;
        float visH    = _canvasRect.height / _zoom;

        // Horizontal ─ range in negated-X space, always big enough to hold the current view
        float hVal = -_viewCenter.x - visW * 0.5f;
        float hMin = Mathf.Min(-content.xMax, hVal);
        float hMax = Mathf.Max(-content.xMin, hVal + visW);

        Rect hRect = new Rect(fullRect.x, fullRect.yMax - SCROLLBAR_W, fullRect.width - SCROLLBAR_W, SCROLLBAR_W);
        EditorGUI.BeginChangeCheck();
        float newH = GUI.HorizontalScrollbar(hRect, hVal, visW, hMin, hMax);
        if (EditorGUI.EndChangeCheck())
        {
            _viewCenter.x = -(newH + visW * 0.5f);
            SaveViewPrefs();
            Repaint();
        }

        // Vertical ─ straight world Z
        float vVal = _viewCenter.y - visH * 0.5f;
        float vMin = Mathf.Min(content.yMin, vVal);
        float vMax = Mathf.Max(content.yMax, vVal + visH);

        Rect vRect = new Rect(fullRect.xMax - SCROLLBAR_W, fullRect.y, SCROLLBAR_W, fullRect.height - SCROLLBAR_W);
        EditorGUI.BeginChangeCheck();
        float newV = GUI.VerticalScrollbar(vRect, vVal, visH, vMin, vMax);
        if (EditorGUI.EndChangeCheck())
        {
            _viewCenter.y = newV + visH * 0.5f;
            SaveViewPrefs();
            Repaint();
        }

        // Corner filler
        if (Event.current.type == EventType.Repaint)
            EditorGUI.DrawRect(new Rect(fullRect.xMax - SCROLLBAR_W, fullRect.yMax - SCROLLBAR_W, SCROLLBAR_W, SCROLLBAR_W),
                               PanelBack);
    }
}

#endif
