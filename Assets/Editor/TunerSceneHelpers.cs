using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Scene-view helpers a tuner window draws — hole handles, carving boxes, porthole rings, Lit
/// Area lines, seam marks and the like — drawn only while that window is open in front: closed, or
/// tabbed behind another window in its dock, its helpers go from the Scene view (and take no
/// clicks). The one place every tuner window hands its Scene drawing to, in place of each hooking
/// <see cref="SceneView.duringSceneGui"/> itself.
///
/// Call <see cref="Show"/> in the window's OnEnable and <see cref="Hide"/> in its OnDisable. The
/// Scene view is repainted whenever a window comes to the front or goes behind, so its helpers
/// appear and go straight away.
/// </summary>
[InitializeOnLoad]
public static class TunerSceneHelpers
{
    private class Entry
    {
        public EditorWindow      owner;
        public Action<SceneView> draw;
        public bool              wasOpen;
    }

    private static readonly List<Entry> Entries = new List<Entry>();

    // EditorWindow.m_Parent is the dock (HostView) holding the window; HostView.actualView is the
    // tab showing in it. Both internal, unchanged for many Unity versions — if either is missing
    // every window counts as open, as before this existed.
    private static readonly FieldInfo    ParentField =
        typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);
    private static PropertyInfo _actualView;

    static TunerSceneHelpers()
    {
        SceneView.duringSceneGui += Draw;
        EditorApplication.update += WatchFront;
    }

    /// <summary>Draws <paramref name="draw"/> in the Scene view while <paramref name="owner"/> is open in front.</summary>
    public static void Show(EditorWindow owner, Action<SceneView> draw)
    {
        if (owner == null || draw == null) return;
        Hide(owner, repaint: false);
        Entries.Add(new Entry { owner = owner, draw = draw, wasOpen = IsOpen(owner) });
        Debug.Log($"[TunerSceneHelpers] {Name(owner)}: helpers handed in (open in front: {IsOpen(owner)})");
        SceneView.RepaintAll();
    }

    /// <summary>Stops drawing <paramref name="owner"/>'s helpers.</summary>
    public static void Hide(EditorWindow owner) => Hide(owner, repaint: true);

    private static void Hide(EditorWindow owner, bool repaint)
    {
        int removed = Entries.RemoveAll(e => e.owner == owner || e.owner == null);
        if (removed > 0 && repaint)
        {
            Debug.Log($"[TunerSceneHelpers] {Name(owner)}: helpers taken away (window closed)");
            SceneView.RepaintAll();
        }
    }

    /// <summary>
    /// True while <paramref name="window"/> is open and showing — not closed, and not a tab behind
    /// another one in its dock.
    /// </summary>
    public static bool IsOpen(EditorWindow window)
    {
        if (window == null) return false;
        if (ParentField == null) return true;

        object host = ParentField.GetValue(window);
        if (host == null) return false;

        _actualView ??= host.GetType().GetProperty("actualView",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (_actualView == null) return true;

        return ReferenceEquals(_actualView.GetValue(host), window);
    }

    private static void Draw(SceneView view)
    {
        if (Entries.Count == 0) return;
        // A copy: a helper may close its own window (and so Hide) partway through.
        foreach (var e in Entries.ToArray())
        {
            if (e.owner == null || !IsOpen(e.owner)) continue;
            e.draw(view);
        }
    }

    // A tab brought to the front or sent behind doesn't repaint the Scene view by itself.
    private static void WatchFront()
    {
        bool changed = false;
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            var e = Entries[i];
            if (e.owner == null) { Entries.RemoveAt(i); changed = true; continue; }
            bool open = IsOpen(e.owner);
            if (open == e.wasOpen) continue;
            e.wasOpen = open;
            changed   = true;
            Debug.Log($"[TunerSceneHelpers] {Name(e.owner)}: helpers {(open ? "shown (window in front)" : "hidden (window tabbed behind)")}");
        }
        if (changed) SceneView.RepaintAll();
    }

    private static string Name(EditorWindow w) =>
        w == null ? "(gone)" : $"{w.GetType().Name} '{w.titleContent?.text}'";
}
