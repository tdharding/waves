using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Keeps free (floating) windows in front of whichever Unity window you click.
///
/// A utility window only stays above Unity's MAIN window. A floating (undocked) Unity window
/// belongs to the main window just as the utility windows do, so they sit level and clicking the
/// floating one buries them. This watches which window is in front: when it becomes one of this
/// Unity's work windows — the main window or a floating one, not a utility window, menu, drop
/// down or dialog (those are all popup-style windows) — the tracked windows are lifted back above
/// it without taking focus. Switching to another app leaves them behind with Unity.
///
/// Windows only; elsewhere Track/Untrack do nothing.
/// </summary>
public static class KeepInFront
{
    private static readonly List<EditorWindow> Tracked = new();

    public static void Track(EditorWindow window)
    {
        if (window == null || Tracked.Contains(window)) return;
        Tracked.Add(window);
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        _lastFront = IntPtr.Zero;
    }

    public static void Untrack(EditorWindow window)
    {
        Tracked.Remove(window);
        if (Tracked.Count == 0) EditorApplication.update -= Tick;
    }

#if UNITY_EDITOR_WIN
    private static IntPtr _lastFront;
    private static uint   _unityProcess;

    private static void Tick()
    {
        Tracked.RemoveAll(w => w == null);
        if (Tracked.Count == 0) { EditorApplication.update -= Tick; return; }

        IntPtr front = GetForegroundWindow();
        if (front == _lastFront) return;
        _lastFront = front;

        if (!IsWorkWindow(front)) return;

        List<IntPtr> ours = FindTrackedWindows();   // top first
        if (ours.Count == 0 || ours.Contains(front)) return;

        // Bottom one first, so they keep their order among themselves.
        for (int i = ours.Count - 1; i >= 0; i--)
            SetWindowPos(ours[i], HWND_TOP, 0, 0, 0, 0,
                         SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);

        Debug.Log($"[KeepInFront] lifted {ours.Count} window(s) above '{TitleOf(front)}'");   // TEMP: remove once confirmed
    }

    // One of this Unity's own work windows: the main window or a floating one. A floating window
    // is owned by the main window just as a utility window is, so ownership can't tell them apart;
    // the popup style can — utility windows, drop downs, menus and dialogs all have it.
    private static bool IsWorkWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) return false;
        GetWindowThreadProcessId(hwnd, out uint process);
        if (process != UnityProcess) return false;
        if (((uint)GetWindowLong(hwnd, GWL_STYLE) & WS_POPUP) != 0) return false;
        return ClassOf(hwnd) == UnityWindowClass;
    }

    // The native windows whose caption is a tracked window's title, top first. A tracked window
    // docked in with others is part of that work window, so it's left alone. Unity adds "*" to a
    // caption while the window has unsaved changes, so that's ignored when matching.
    private static List<IntPtr> FindTrackedWindows()
    {
        var titles = new HashSet<string>();
        foreach (EditorWindow w in Tracked)
            if (w != null && !w.docked && w.titleContent != null && !string.IsNullOrEmpty(w.titleContent.text))
                titles.Add(WithoutUnsavedMark(w.titleContent.text));

        var found = new List<IntPtr>();
        if (titles.Count == 0) return found;
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out uint process);
            if (process == UnityProcess && titles.Contains(WithoutUnsavedMark(TitleOf(hwnd)))) found.Add(hwnd);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private static string WithoutUnsavedMark(string title) =>
        title.EndsWith("*") ? title.Substring(0, title.Length - 1) : title;

    private static uint UnityProcess
    {
        get
        {
            if (_unityProcess == 0) _unityProcess = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;
            return _unityProcess;
        }
    }

    private static string TitleOf(IntPtr hwnd)
    {
        int length = GetWindowTextLength(hwnd);
        if (length <= 0) return string.Empty;
        var text = new StringBuilder(length + 1);
        GetWindowText(hwnd, text, text.Capacity);
        return text.ToString();
    }

    private static string ClassOf(IntPtr hwnd)
    {
        var name = new StringBuilder(256);
        return GetClassName(hwnd, name, name.Capacity) > 0 ? name.ToString() : string.Empty;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    private const string UnityWindowClass = "UnityContainerWndClass";   // main, floating and utility windows alike
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    private const int  GWL_STYLE         = -16;
    private const uint WS_POPUP          = 0x80000000;
    private const uint SWP_NOSIZE        = 0x0001;
    private const uint SWP_NOMOVE        = 0x0002;
    private const uint SWP_NOACTIVATE    = 0x0010;
    private const uint SWP_NOOWNERZORDER = 0x0200;

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool   IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int    GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern uint   GetWindowThreadProcessId(IntPtr hwnd, out uint processId);
    [DllImport("user32.dll")] private static extern bool   EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextLength(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);
    [DllImport("user32.dll")] private static extern bool   SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
#else
    private static IntPtr _lastFront;
    private static void Tick() { }
#endif
}
