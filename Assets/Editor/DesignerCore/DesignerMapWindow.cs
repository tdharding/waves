using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// A designer's map, undocked: the same map in its own ordinary Unity window, so it can be docked
/// anywhere in the editor's layout apart from the designer's panels.
///
/// Dock Map on the designer — or this window's ✕ — puts the map back between the panels. Closing
/// the designer takes this window with it, and it comes back when the designer opens again.
/// The undocking itself is DesignerCore's (DesignerCore/MapWindowCoreModule.cs).
/// </summary>
public class DesignerMapWindow : EditorWindow
{
    [SerializeField] private DesignerCore _designer;
    [SerializeField] private string       _designerType;   // finds its designer again if the link is lost

    private bool _closingQuietly;   // Dock Map, or the designer went: not a "put it back" close
    private static bool _quitting;  // Unity closing: the map stays undocked for next time

    internal DesignerCore Designer     => _designer;
    internal string       DesignerType => _designerType;

    internal static DesignerMapWindow Open(DesignerCore designer)
    {
        var window = CreateInstance<DesignerMapWindow>();
        window.Bind(designer);
        window.titleContent = new GUIContent(designer.titleContent.text + " Map");
        window.minSize = new Vector2(200f, 150f);

        // Where it was last left floating, else over the designer.
        string key = PositionKey(designer);
        Rect   at  = designer.position;
        float  x   = EditorPrefs.GetFloat(key + "_X", at.x + 60f);
        float  y   = EditorPrefs.GetFloat(key + "_Y", at.y + 60f);
        float  w   = EditorPrefs.GetFloat(key + "_W", 800f);
        float  h   = EditorPrefs.GetFloat(key + "_H", 600f);

        window.Show();   // an ordinary window: drag its tab to dock it anywhere
        window.position = new Rect(x, y, Mathf.Max(200f, w), Mathf.Max(150f, h));
        return window;
    }

    internal void Bind(DesignerCore designer)
    {
        _designer     = designer;
        _designerType = designer != null ? designer.GetType().Name : _designerType;
        if (designer != null) wantsMouseMove = designer.wantsMouseMove;
    }

    /// <summary>Closes without putting the map back (Dock Map has already done that).</summary>
    internal void CloseQuietly()
    {
        _closingQuietly = true;
        Close();
    }

    private static string PositionKey(DesignerCore designer) => designer.GetType().Name + "_MapWindow";

    private void OnEnable()
    {
        EditorApplication.quitting -= OnQuitting;
        EditorApplication.quitting += OnQuitting;
        EditorApplication.update   -= WatchDesigner;
        EditorApplication.update   += WatchDesigner;
    }

    private void OnDisable()
    {
        EditorApplication.update -= WatchDesigner;
        RememberPosition();
    }

    private void OnDestroy()
    {
        // The window's ✕: the map goes back into the designer.
        if (!_closingQuietly && !_quitting && _designer != null)
            _designer.DockMap();
    }

    private static void OnQuitting() => _quitting = true;

    // Only a floating spot is kept: docked, Unity's own layout holds where it is.
    private void RememberPosition()
    {
        if (_designer == null || docked) return;
        string key = PositionKey(_designer);
        Rect   at  = position;
        EditorPrefs.SetFloat(key + "_X", at.x);
        EditorPrefs.SetFloat(key + "_Y", at.y);
        EditorPrefs.SetFloat(key + "_W", at.width);
        EditorPrefs.SetFloat(key + "_H", at.height);
    }

    // Lost its designer (a reload): find it again; it closed: this goes too, still undocked.
    private void WatchDesigner()
    {
        if (_designer != null) return;
        var found = Resources.FindObjectsOfTypeAll<DesignerCore>()
                             .FirstOrDefault(d => d != null && d.GetType().Name == _designerType);
        if (found != null) { Bind(found); Repaint(); return; }
        EditorApplication.update -= WatchDesigner;
        _closingQuietly = true;
        EditorApplication.delayCall += () => { if (this != null) Close(); };
    }

    private void OnGUI()
    {
        if (_designer == null) return;

        EventType type = Event.current.type;
        _designer.DrawFloatingMap();

        // A click or key here changes what the designer's panels show: they redraw for it, and so
        // does the map, whether or not the designer's own redraw reaches it.
        if (type != EventType.Layout && type != EventType.Repaint)
        {
            _designer.Repaint();
            Repaint();
        }
    }
}

#endif
