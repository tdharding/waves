using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Tools > Save Current Layout: writes the window arrangement as it is now over the layout last
// picked from the Layout dropdown, with no name prompt. The menu item names that layout, e.g.
// "Save Current Layout (Overwrite 'Wide')", and renames itself when another layout is picked.
// Tools > Save Current Layout Over lists every saved layout, to save over any one of them instead.
// Unity keeps all of this on its internal WindowLayout and Menu classes, so it is reached by
// reflection, and the item is added at load rather than by a [MenuItem] attribute.
[InitializeOnLoad]
public static class SaveCurrentLayoutMenu
{
    const BindingFlags Flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string MenuRoot = "Tools/Save Current Layout";
    const int MenuPriority = 1;
    const string PathKey = "SaveCurrentLayoutMenu.MenuPath";
    const string PickListRoot = "Tools/Save Current Layout Over";
    const string PickListKey = "SaveCurrentLayoutMenu.PickList";

    static readonly Type WindowLayoutType = typeof(Editor).Assembly.GetType("UnityEditor.WindowLayout");

    static SaveCurrentLayoutMenu()
    {
        Subscribe(WindowLayoutType, "lastLoadedLayoutChanged", () => EditorApplication.delayCall += RefreshMenuItem);
        // A full menu rebuild drops script-added items, so put ours back if it went missing.
        Subscribe(typeof(Menu), "menuChanged", () => EditorApplication.delayCall += RestoreIfMissing);
        EditorApplication.delayCall += RefreshMenuItem;
        EditorApplication.delayCall += RefreshPickList;
    }

    static string LastLoadedLayoutName =>
        WindowLayoutType?.GetProperty("lastLoadedLayoutName", Flags)?.GetValue(null) as string;

    static string MenuPathFor(string layoutName) =>
        string.IsNullOrEmpty(layoutName) ? MenuRoot + " (Overwrite)" : $"{MenuRoot} (Overwrite '{layoutName}')";

    // Swaps the old item for one naming the layout it will now overwrite.
    static void RefreshMenuItem()
    {
        string newPath = MenuPathFor(LastLoadedLayoutName);
        string oldPath = SessionState.GetString(PathKey, "");
        if (oldPath == newPath && MenuItemExists(newPath)) return;

        MethodInfo add = typeof(Menu).GetMethod("AddMenuItem", Flags, null,
            new[] { typeof(string), typeof(string), typeof(bool), typeof(int), typeof(Action), typeof(Func<bool>) }, null);
        MethodInfo remove = typeof(Menu).GetMethod("RemoveMenuItem", Flags, null, new[] { typeof(string) }, null);
        if (add == null || remove == null)
        {
            Debug.LogError("[Save Current Layout] Menu.AddMenuItem/RemoveMenuItem not found in this Unity version.");
            return;
        }

        if (!string.IsNullOrEmpty(oldPath) && oldPath != newPath && MenuItemExists(oldPath))
            remove.Invoke(null, new object[] { oldPath });
        if (!MenuItemExists(newPath))
            add.Invoke(null, new object[] { newPath, "", false, MenuPriority, (Action)SaveCurrentLayout, null });
        SessionState.SetString(PathKey, newPath);
        typeof(EditorUtility).GetMethod("Internal_UpdateAllMenus", Flags, null, Type.EmptyTypes, null)?.Invoke(null, null);
    }

    static void RestoreIfMissing()
    {
        if (!MenuItemExists(MenuPathFor(LastLoadedLayoutName))) RefreshMenuItem();
        RefreshPickList();
    }

    // Tools > Save Current Layout Over > <layout>: one item per saved layout, so any of them can be
    // picked to save over. Rebuilt when Unity's menus change (a layout saved, deleted or renamed).
    static void RefreshPickList()
    {
        string[] names = SavedLayoutNames();
        string[] oldPaths = SessionState.GetString(PickListKey, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries);
        string[] newPaths = Array.ConvertAll(names, n => PickListRoot + "/" + n);
        if (string.Join("\n", oldPaths) == string.Join("\n", newPaths) && Array.TrueForAll(newPaths, MenuItemExists)) return;

        MethodInfo add = typeof(Menu).GetMethod("AddMenuItem", Flags, null,
            new[] { typeof(string), typeof(string), typeof(bool), typeof(int), typeof(Action), typeof(Func<bool>) }, null);
        MethodInfo remove = typeof(Menu).GetMethod("RemoveMenuItem", Flags, null, new[] { typeof(string) }, null);
        if (add == null || remove == null) return;

        foreach (string path in oldPaths)
            if (MenuItemExists(path)) remove.Invoke(null, new object[] { path });
        foreach (string name in names)
        {
            string layout = name;
            add.Invoke(null, new object[] { PickListRoot + "/" + layout, "", false, MenuPriority + 1, (Action)(() => SaveOver(layout)), null });
        }
        SessionState.SetString(PickListKey, string.Join("\n", newPaths));
        typeof(EditorUtility).GetMethod("Internal_UpdateAllMenus", Flags, null, Type.EmptyTypes, null)?.Invoke(null, null);
    }

    // Every saved layout (.wlt) in the layout folders, by name, alphabetical, no repeats.
    static string[] SavedLayoutNames()
    {
        var names = new System.Collections.Generic.SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (WindowLayoutType == null) return new string[0];
        foreach (string folderProperty in new[] { "layoutsModePreferencesPath", "layoutsPreferencesPath" })
        {
            if (!(WindowLayoutType.GetProperty(folderProperty, Flags)?.GetValue(null) is string folder) || !Directory.Exists(folder)) continue;
            foreach (string file in Directory.GetFiles(folder, "*.wlt"))
                names.Add(Path.GetFileNameWithoutExtension(file));
        }
        var result = new string[names.Count];
        names.CopyTo(result);
        return result;
    }

    static bool MenuItemExists(string path) =>
        typeof(Menu).GetMethod("MenuItemExists", Flags, null, new[] { typeof(string) }, null)
            ?.Invoke(null, new object[] { path }) is bool exists && exists;

    // Hooks an internal static Action event (its add method is not public).
    static void Subscribe(Type type, string eventName, Action handler)
    {
        EventInfo info = type?.GetEvent(eventName, Flags);
        if (info == null || info.EventHandlerType != typeof(Action)) return;
        info.GetAddMethod(true)?.Invoke(null, new object[] { handler });
    }

    public static void SaveCurrentLayout() => SaveOver(LastLoadedLayoutName);

    static void SaveOver(string name)
    {
        if (WindowLayoutType == null)
        {
            Debug.LogError("[Save Current Layout] UnityEditor.WindowLayout not found in this Unity version.");
            return;
        }

        string path = FindLayoutFile(WindowLayoutType, name);
        if (path == null)
        {
            // No saved layout to overwrite yet, so fall back to Unity's own prompt.
            Debug.LogWarning($"[Save Current Layout] No saved layout file for '{name}' — opening Save Layout instead.");
            EditorApplication.ExecuteMenuItem("Window/Layouts/Save Layout...");
            return;
        }

        MethodInfo save = WindowLayoutType.GetMethod("SaveWindowLayout", Flags, null,
                                                     new[] { typeof(string) }, null);
        if (save == null)
        {
            Debug.LogError("[Save Current Layout] WindowLayout.SaveWindowLayout(string) not found in this Unity version.");
            return;
        }

        save.Invoke(null, new object[] { path });
        Debug.Log($"[Save Current Layout] Saved over '{name}' ({path}).");
    }

    // Saved layouts live in the mode folder (Layouts/default); older versions used the folder above it.
    static string FindLayoutFile(Type windowLayout, string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        foreach (string folderProperty in new[] { "layoutsModePreferencesPath", "layoutsPreferencesPath" })
        {
            if (!(windowLayout.GetProperty(folderProperty, Flags)?.GetValue(null) is string folder)) continue;
            string path = Path.Combine(folder, name + ".wlt");
            if (File.Exists(path)) return path;
        }
        return null;
    }
}
