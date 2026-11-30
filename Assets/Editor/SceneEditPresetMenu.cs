using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// "Edit Preset…" in the Scene view's own right-click menu: opens the preset the selected
/// generated piece was built from, in whichever window edits it (the Preset Editor, Spike Studio…)
/// — the same route as the designer's Edit button (<see cref="PresetEditing.Open"/>).
///
/// The presets are the ones the piece's mesh asset notes for the Designer Overlay's "Preset:" line
/// (<see cref="GeneratedPartLabelSet"/>). A piece built from one preset opens it straight away;
/// one built from several (a lollipop and its Top Lollipop) drops a list of them at the mouse.
/// A piece generated before the presets themselves were noted is matched by the preset's name.
/// </summary>
[InitializeOnLoad]
public static class SceneEditPresetMenu
{
    // Where the Scene view was last right-clicked, so a list of presets drops down there.
    static SceneView _clickedView;
    static Vector2   _clickedAt;

    // A list waiting to drop down on the Scene view's next GUI pass (a menu item can't show one itself).
    static List<ScriptableObject> _pending;

    static SceneEditPresetMenu()
    {
        SceneView.duringSceneGui += OnSceneGUI;
    }

    static void OnSceneGUI(SceneView view)
    {
        var e = Event.current;
        if (e.type == EventType.MouseDown && e.button == 1 || e.type == EventType.ContextClick)
        {
            _clickedView = view;
            _clickedAt   = e.mousePosition;
        }

        if (_pending == null || view != _clickedView || e.type != EventType.Layout) return;

        var presets = _pending;
        _pending = null;
        var menu = new GenericMenu();
        foreach (var preset in presets)
        {
            var p = preset;
            menu.AddItem(new GUIContent(p.name), false, () => PresetEditing.Open(p));
        }
        menu.DropDown(new Rect(_clickedAt, Vector2.zero));
    }

    [MenuItem("CONTEXT/GameObjectToolContext/Edit Preset…")]
    static void EditPreset()
    {
        var presets = PresetsOfSelection();
        if (presets.Count == 0) return;
        if (presets.Count == 1)
        {
            PresetEditing.Open(presets[0]);
            return;
        }

        _pending = presets;
        if (_clickedView == null) _clickedView = SceneView.lastActiveSceneView;
        if (_clickedView != null) _clickedView.Repaint();
    }

    [MenuItem("CONTEXT/GameObjectToolContext/Edit Preset…", true)]
    static bool EditPresetValid() => PresetsOfSelection().Count > 0;

    // Every editable preset the selected pieces (and the pieces under them) were built from, once each.
    static List<ScriptableObject> PresetsOfSelection()
    {
        var found = new List<ScriptableObject>();
        var seenMeshes = new HashSet<Mesh>();
        foreach (var go in Selection.gameObjects)
        {
            if (go == null) continue;
            foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                if (mesh == null || !seenMeshes.Add(mesh)) continue;
                foreach (var preset in PresetsOf(mesh))
                    if (!found.Contains(preset)) found.Add(preset);
            }
        }
        return found;
    }

    static IEnumerable<ScriptableObject> PresetsOf(Mesh mesh)
    {
        string path = AssetDatabase.GetAssetPath(mesh);
        if (string.IsNullOrEmpty(path)) yield break;

        GeneratedPartLabelSet set = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is GeneratedPartLabelSet s) { set = s; break; }
        if (set == null) yield break;

        if (set.presetAssets != null && set.presetAssets.Count > 0)
        {
            foreach (var preset in set.presetAssets)
                if (preset != null && PresetEditing.CanEdit(preset)) yield return preset;
            yield break;
        }

        // Generated before the presets themselves were noted: the one editable preset of that name.
        if (set.presets == null) yield break;
        foreach (var name in set.presets)
        {
            var byName = PresetNamed(name);
            if (byName != null) yield return byName;
        }
    }

    static readonly Dictionary<string, ScriptableObject> _byName = new Dictionary<string, ScriptableObject>();

    static ScriptableObject PresetNamed(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (_byName.TryGetValue(name, out var held) && held != null) return held;

        ScriptableObject only = null;
        foreach (var guid in AssetDatabase.FindAssets(name + " t:ScriptableObject"))
        {
            var asset = AssetDatabase.LoadAssetAtPath<ScriptableObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (asset == null || asset.name != name || !PresetEditing.CanEdit(asset)) continue;
            if (only != null) return null;   // two presets share the name: can't tell which
            only = asset;
        }
        if (only != null) _byName[name] = only;
        return only;
    }
}
