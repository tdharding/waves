using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// A designer's tools bar, undocked: the same bar (Draw, Select, … Add, Settings) floating in its
/// own small window, kept in front of the Unity windows like the preset windows (KeepInFront).
///
/// Dock — or closing this window — puts the bar back in the designer. Closing the designer takes
/// this window with it, and it comes back floating when the designer opens again.
/// The undocking itself is DesignerCore's (DesignerCore/ToolsBarCoreModule.cs).
/// </summary>
public class DesignerToolsBarWindow : EditorWindow
{
    [SerializeField] private DesignerCore _designer;
    [SerializeField] private string       _designerType;   // finds its designer again if the link is lost

    private bool _closingQuietly;   // Dock, or the designer went: not a "put it back" close
    private static bool _quitting;  // Unity closing: the bar stays undocked for next time

    private const float BarHeight = 21f;   // one toolbar row

    internal DesignerCore Designer     => _designer;
    internal string       DesignerType => _designerType;

    internal static DesignerToolsBarWindow Open(DesignerCore designer)
    {
        var window = CreateInstance<DesignerToolsBarWindow>();
        window.Bind(designer);
        window.titleContent = new GUIContent(designer.titleContent.text + " Tools");
        window.minSize = new Vector2(200f, BarHeight);
        window.maxSize = new Vector2(4000f, BarHeight);

        // Where it was last left, else across the top of the designer's map.
        string key = PositionKey(designer);
        Rect   at  = designer.position;
        float  x   = EditorPrefs.GetFloat(key + "_X", at.x + 40f);
        float  y   = EditorPrefs.GetFloat(key + "_Y", at.y + 60f);
        float  w   = EditorPrefs.GetFloat(key + "_W", 820f);

        window.ShowUtility();   // stays in front of the main window; KeepInFront does the floating one
        window.position = new Rect(x, y, Mathf.Max(200f, w), BarHeight);
        return window;
    }

    internal void Bind(DesignerCore designer)
    {
        _designer     = designer;
        _designerType = designer != null ? designer.GetType().Name : _designerType;
    }

    /// <summary>Closes without putting the bar back (Dock has already done that).</summary>
    internal void CloseQuietly()
    {
        _closingQuietly = true;
        Close();
    }

    private static string PositionKey(DesignerCore designer) => designer.GetType().Name + "_ToolsBarWindow";

    private void OnEnable()
    {
        EditorApplication.quitting -= OnQuitting;
        EditorApplication.quitting += OnQuitting;
        EditorApplication.update   -= WatchDesigner;
        EditorApplication.update   += WatchDesigner;
        KeepInFront.Track(this);   // stays above the floating Unity window you click
    }

    private void OnDisable()
    {
        EditorApplication.update -= WatchDesigner;
        KeepInFront.Untrack(this);
        RememberPosition();
    }

    private void OnDestroy()
    {
        // The window's ✕: the bar goes back into the designer.
        if (!_closingQuietly && !_quitting && _designer != null)
            _designer.DockToolsBar();
    }

    private static void OnQuitting() => _quitting = true;

    private void RememberPosition()
    {
        if (_designer == null || docked) return;
        string key = PositionKey(_designer);
        Rect   at  = position;
        EditorPrefs.SetFloat(key + "_X", at.x);
        EditorPrefs.SetFloat(key + "_Y", at.y);
        EditorPrefs.SetFloat(key + "_W", at.width);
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
        _designer.DrawFloatingToolsBar();

        // A click here changes the designer's tool: its map and panels redraw for it.
        if (type != EventType.Layout && type != EventType.Repaint)
            _designer.Repaint();
    }
}

#endif
