using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

// Tools > Dock Floating Windows: moves every floating window (a torn-off window holding one tab or
// a whole arrangement of docked tabs) into the main Unity window as a new column on its right,
// keeping that window's own splits and tabs as they were. Unity only docks by dragging one tab at
// a time, and keeps its window/view classes internal, so they are reached by reflection.
// Sits under the Save Current Layout items (SaveCurrentLayoutMenu, priorities 1 and 2).
public static class DockFloatingWindowsMenu
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const float MaxShareOfMain = 0.4f; // a docked window takes at most this much of the main window
    const string Log = "[Dock Floating Windows]";

    static readonly Assembly EditorAssembly = typeof(Editor).Assembly;
    static readonly Type ContainerWindowType = EditorAssembly.GetType("UnityEditor.ContainerWindow");
    static readonly Type ViewType = EditorAssembly.GetType("UnityEditor.View");
    static readonly Type SplitViewType =EditorAssembly.GetType("UnityEditor.SplitView");
    static readonly Type DockAreaType = EditorAssembly.GetType("UnityEditor.DockArea");

    [MenuItem("Tools/Dock Floating Windows", false, 3)]
    static void DockFloatingWindows()
    {
        if (ContainerWindowType == null || ViewType == null || SplitViewType == null || DockAreaType == null)
        {
            Debug.LogError($"{Log} Unity's window classes were not found in this Unity version.");
            return;
        }

        object main = null;
        var floating = new List<object>();
        foreach (UnityEngine.Object window in Resources.FindObjectsOfTypeAll(ContainerWindowType))
        {
            string mode = Get(window, "showMode")?.ToString();
            if (mode == "MainWindow") main = window;
            else if (mode == "NormalWindow" && IsDockable(Get(window, "rootView"))) floating.Add(window);
        }

        object mainSplit = FindSplit(main != null ? Get(main, "rootView") : null);
        if (mainSplit == null)
        {
            Debug.LogError($"{Log} Could not find the main window's docking area.");
            return;
        }
        if (floating.Count == 0)
        {
            Debug.Log($"{Log} No floating windows to dock.");
            return;
        }

        int docked = 0;
        foreach (object window in floating)
        {
            try
            {
                DockIntoMain(window, mainSplit);
                docked++;
            }
            catch (Exception e)
            {
                Debug.LogError($"{Log} Could not dock a floating window: {(e.InnerException ?? e).Message}");
            }
        }

        Call(mainSplit, "Reflow");
        InternalEditorUtility.RepaintAllViews();
        Debug.Log($"{Log} Docked {docked} floating window(s) into the main window.");
    }

    static void DockIntoMain(object window, object mainSplit)
    {
        object root = Get(window, "rootView");
        Rect windowRect = (Rect)Get(window, "position");
        Rect slot = SlotInMain(mainSplit, windowRect);

        if (SplitViewType.IsInstanceOfType(root))
        {
            // An arrangement of several docked areas: rebuild its top split in the main window and
            // move each part across whole, so every inner split and tab stays as it was.
            var group = ScriptableObject.CreateInstance(SplitViewType);
            SplitViewType.GetField("vertical", Flags).SetValue(group, SplitViewType.GetField("vertical", Flags).GetValue(root));
            Set(group, "position", new Rect(0, 0, windowRect.width, windowRect.height));
            AddChild(mainSplit, group);
            foreach (object part in (Array)((Array)Get(root, "children")).Clone())
                AddChild(group, part); // View.AddChild takes it out of the floating window first
            Set(group, "position", slot);
        }
        else
        {
            // A single docked area: move its tabs into a new area, keeping the same tab selected.
            var area = ScriptableObject.CreateInstance(DockAreaType);
            Set(area, "position", slot);
            AddChild(mainSplit, area);
            int selected = (int)Get(root, "selected");
            var panes = new List<EditorWindow>((List<EditorWindow>)DockAreaType.GetField("m_Panes", Flags).GetValue(root));
            MethodInfo removeTab = DockAreaType.GetMethod("RemoveTab", Flags, null, new[] { typeof(EditorWindow), typeof(bool), typeof(bool) }, null);
            MethodInfo addTab = DockAreaType.GetMethod("AddTab", Flags, null, new[] { typeof(EditorWindow), typeof(bool) }, null);
            foreach (EditorWindow pane in panes)
            {
                removeTab.Invoke(root, new object[] { pane, false, true });
                addTab.Invoke(area, new object[] { pane, true });
            }
            Set(area, "selected", Mathf.Clamp(selected, 0, panes.Count - 1));
        }

        // The floating window is empty now.
        if ((UnityEngine.Object)window) Call(window, "Close");
    }

    // The new column's size: the floating window's width, but no more than MaxShareOfMain of the
    // main window. The main split shares space by each part's size, so it is scaled to land there.
    static Rect SlotInMain(object mainSplit, Rect windowRect)
    {
        bool vertical = (bool)SplitViewType.GetField("vertical", Flags).GetValue(mainSplit);
        Rect mainRect = (Rect)Get(mainSplit, "position");
        float mainSize = vertical ? mainRect.height : mainRect.width;
        float share = Mathf.Clamp(vertical ? windowRect.height / mainSize : windowRect.width / mainSize, 0.15f, MaxShareOfMain);
        float size = mainSize * share / (1f - share);
        return vertical ? new Rect(0, 0, mainRect.width, size) : new Rect(0, 0, size, mainRect.height);
    }

    static bool IsDockable(object root) =>
        root != null && (SplitViewType.IsInstanceOfType(root) || DockAreaType.IsInstanceOfType(root));

    // The main window's root holds the toolbar, the docking split and the status bar.
    static object FindSplit(object root)
    {
        if (root == null) return null;
        if (SplitViewType.IsInstanceOfType(root)) return root;
        if (Get(root, "children") is Array children)
            foreach (object child in children)
                if (SplitViewType.IsInstanceOfType(child)) return child;
        return null;
    }

    static void AddChild(object parent, object child)
    {
        int count = ((Array)Get(parent, "children")).Length;
        parent.GetType().GetMethod("AddChild", Flags, null, new[] { ViewType, typeof(int) }, null)
              .Invoke(parent, new[] { child, count });
    }

    static object Get(object target, string property) =>
        target.GetType().GetProperty(property, Flags)?.GetValue(target);

    static void Set(object target, string property, object value) =>
        target.GetType().GetProperty(property, Flags)?.SetValue(target, value);

    static void Call(object target, string method) =>
        target.GetType().GetMethod(method, Flags, null, Type.EmptyTypes, null)?.Invoke(target, null);
}
