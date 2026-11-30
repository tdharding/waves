using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Level Select designer overlay: with it on, selecting a generated piece writes the name of
/// each of its bits — Base, Upper Ramp, Stem, Orb — on that bit in the Scene view, named as the
/// designer's shape controls name them. Switched from the Gizmo Manager's top bar. The Lighting
/// window's Lit Areas (circles and their lines to the light) go on and off with it too, and so do
/// the designers' feature lines — where the features on what is selected will go (DesignerCore's
/// FeatureOverlayCoreModule.cs).
///
/// The names are worked out when the piece is generated and kept inside its mesh asset (see
/// <see cref="PartLabels"/>), so a piece generated before the overlay existed shows nothing until
/// it is generated again. The choice lives in EditorPrefs; nothing is written to the scene.
/// </summary>
[InitializeOnLoad]
public static class LevelSelectDesignerOverlay
{
    const string ShownKey = "FogTools.GizmoManager.LevelSelectDesignerOverlay";

    // Each mesh's labels, read out of its asset once — null kept for a mesh that has none.
    static readonly Dictionary<Mesh, List<PartLabel>> _labels = new Dictionary<Mesh, List<PartLabel>>();

    // Each mesh's Designation note ("Designation: Lollipop Towers"), read off its UV2 once — null
    // kept for a mesh with no Designation baked (not stone, or built before Designations).
    static readonly Dictionary<Mesh, string> _designations = new Dictionary<Mesh, string>();
    static readonly List<Vector4> _uv2 = new List<Vector4>();

    // Each mesh's Preset note ("Preset: LollyPopTowerPreset1"), read out of its asset once — null
    // kept for a mesh not built from a preset (or generated before the overlay noted presets).
    static readonly Dictionary<Mesh, string> _presets = new Dictionary<Mesh, string>();

    // The mesh filters under the selection, found once per selection rather than every repaint.
    static readonly List<MeshFilter> _selected = new List<MeshFilter>();
    static bool _selectionRead;

    static GUIStyle _style;

    static LevelSelectDesignerOverlay()
    {
        SceneView.duringSceneGui  += Draw;
        Selection.selectionChanged += () => _selectionRead = false;
    }

    public static bool Shown
    {
        get => EditorPrefs.GetBool(ShownKey, true);
        set
        {
            EditorPrefs.SetBool(ShownKey, value);
            SceneView.RepaintAll();
        }
    }

    /// <summary>Drops what was read for <paramref name="mesh"/>, after it has been generated again.</summary>
    public static void Forget(Mesh mesh)
    {
        if (mesh != null)
        {
            _labels.Remove(mesh);
            _designations.Remove(mesh);
            _presets.Remove(mesh);
        }
        SceneView.RepaintAll();
    }

    /// <summary>
    /// Keeps the names of the presets <paramref name="asset"/> was built from inside its asset, for
    /// the "Preset:" line — written every time it is generated, so a preset taken off goes too.
    /// Nulls are skipped; the same preset twice is named once.
    /// </summary>
    public static void NotePresets(Mesh asset, IEnumerable<Object> presets)
    {
        if (asset == null) return;
        string path = AssetDatabase.GetAssetPath(asset);
        if (string.IsNullOrEmpty(path)) return;

        var names  = new List<string>();
        var assets = new List<ScriptableObject>();   // the presets themselves, for the Scene view's Edit Preset
        if (presets != null)
            foreach (var p in presets)
            {
                if (p == null || names.Contains(p.name)) continue;
                names.Add(p.name);
                if (p is ScriptableObject so && !assets.Contains(so)) assets.Add(so);
            }

        GeneratedPartLabelSet set = null;
        foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is GeneratedPartLabelSet found) { set = found; break; }

        if (set == null)
        {
            if (names.Count == 0) return;
            set = ScriptableObject.CreateInstance<GeneratedPartLabelSet>();
            set.name = asset.name + " Labels";
            AssetDatabase.AddObjectToAsset(set, asset);
        }
        if (set.presets == null) set.presets = new List<string>();
        if (set.presetAssets == null) set.presetAssets = new List<ScriptableObject>();
        if (set.presets.Count == 0 && set.presetAssets.Count == 0 && names.Count == 0) return;

        set.presets      = names;
        set.presetAssets = assets;
        EditorUtility.SetDirty(set);
        _presets.Remove(asset);
        SceneView.RepaintAll();
    }

    static void Draw(SceneView view)
    {
        if (!Shown || Event.current.type != EventType.Repaint) return;

        if (!_selectionRead)
        {
            _selected.Clear();
            foreach (var go in Selection.gameObjects)
                if (go != null) _selected.AddRange(go.GetComponentsInChildren<MeshFilter>());
            _selectionRead = true;
        }
        if (_selected.Count == 0) return;

        var style = Style();
        foreach (var filter in _selected)
        {
            if (filter == null) continue;

            // The piece's Designation and the preset(s) it was built from, written just above the top of it.
            string note   = DesignationOf(filter.sharedMesh);
            string preset = PresetsOf(filter.sharedMesh);
            if (preset != null) note = note != null ? note + "\n" + preset : preset;
            var shown = filter.GetComponent<Renderer>();
            if (note != null && shown != null)
            {
                Bounds b = shown.bounds;
                Handles.Label(b.center + Vector3.up * b.extents.y, note, style);
            }

            var labels = LabelsOf(filter.sharedMesh);
            if (labels == null) continue;

            Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
            foreach (var label in labels)
                Handles.Label(toWorld.MultiplyPoint3x4(label.position), label.name, style);
        }
    }

    static List<PartLabel> LabelsOf(Mesh mesh)
    {
        if (mesh == null) return null;
        if (_labels.TryGetValue(mesh, out var held)) return held;

        List<PartLabel> found = null;
        string path = AssetDatabase.GetAssetPath(mesh);
        if (!string.IsNullOrEmpty(path))
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is GeneratedPartLabelSet set && set.labels != null && set.labels.Count > 0)
                {
                    found = set.labels;
                    break;
                }

        _labels[mesh] = found;
        return found;
    }

    static string PresetsOf(Mesh mesh)
    {
        if (mesh == null) return null;
        if (_presets.TryGetValue(mesh, out var held)) return held;

        string found = null;
        string path  = AssetDatabase.GetAssetPath(mesh);
        if (!string.IsNullOrEmpty(path))
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is GeneratedPartLabelSet set && set.presets != null && set.presets.Count > 0)
                {
                    found = "Preset: " + string.Join(" · ", set.presets);
                    break;
                }

        _presets[mesh] = found;
        return found;
    }

    // Stone faces carry 1 + their StoneDesignation in UV2.w (RiverMeshBuilder's FaceMark). A mesh
    // made of several (an outpost with towers on it) lists each, in the order the enum has them.
    static string DesignationOf(Mesh mesh)
    {
        if (mesh == null) return null;
        if (_designations.TryGetValue(mesh, out var held)) return held;

        string found = null;
        if (mesh.isReadable)
        {
            _uv2.Clear();
            mesh.GetUVs(2, _uv2);
            var seen = new SortedSet<int>();
            foreach (var uv in _uv2)
            {
                int d = Mathf.RoundToInt(uv.w) - 1;
                if (d <= 0 || Mathf.Abs(uv.w - (d + 1)) > 0.01f) continue;
                if (!System.Enum.IsDefined(typeof(StoneDesignation), d)) continue;
                seen.Add(d);
            }

            var names = new List<string>();
            foreach (int d in seen)
            {
                string name = NomKabarStructureMaterialTuner.DesignationLabel((StoneDesignation)d);
                if (name != null) names.Add(name);
            }
            if (names.Count > 0) found = "Designation: " + string.Join(" · ", names);
        }

        _designations[mesh] = found;
        return found;
    }

    static GUIStyle Style()
    {
        if (_style != null && _style.normal.background != null) return _style;

        var back = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
        back.SetPixel(0, 0, new Color(0f, 0f, 0f, 0.7f));
        back.Apply();

        _style = new GUIStyle(EditorStyles.boldLabel)
        {
            fontSize  = 11,
            alignment = TextAnchor.MiddleCenter,
            padding   = new RectOffset(4, 4, 1, 2),
        };
        _style.normal.background = back;
        _style.normal.textColor  = Color.white;
        return _style;
    }
}
