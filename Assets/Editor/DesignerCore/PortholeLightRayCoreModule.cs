using UnityEditor;
using UnityEngine;

/// <summary>
/// Porthole Light Rays, shared by every designer: the tick under a porthole (river or wall) and,
/// under it, its Light Rays Preset row; and the beam objects (<see cref="PortholeLightRay"/>) a
/// river run or a wall hangs under a "PortholeLightRays" child at each ticked porthole when built.
///
/// The tick builds or takes away the beam, so it rebuilds what the porthole is in. The preset
/// alone is handed straight to the built beams (<see cref="ApplyPortholeLightRaysLive"/>): they
/// read it every frame, and turn away from the Level Select Light themselves.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>Where Porthole Light Ray Presets are kept — the folder their preset rows pick from.</summary>
    internal const string PortholeLightRayPresetFolder = "Assets/ScriptsData/DataScripts/PortholeLightRayPresets";

    /// <summary>The child of a run or a wall the beams hang under, cleared and built afresh with it.</summary>
    protected const string PortholeLightRaysChild = "PortholeLightRays";

    const string PortholeLightRayShaderPath   = "Assets/ScriptsData/PortholeLightRays/PortholeLightRay.shader";
    const string PortholeLightRayMaterialPath = "Assets/ScriptsData/PortholeLightRays/PortholeLightRay.mat";

    /// <summary>
    /// Porthole Light Rays, under a porthole's own rows: ticked, a round beam the size of the hole
    /// leads out of it away from the Level Select Light, and under the tick its Light Rays Preset
    /// row (pick, Edit in the Preset Editor, New) says how it looks. Its own business — it never
    /// sets off the change check of the porthole rows round it. True when the tick or the preset
    /// changed; the caller writes both. <paramref name="key"/> is what the built beam is found by.
    /// </summary>
    protected bool DrawPortholeLightRaysTick(string key, ref bool on, ref PortholeLightRayPreset preset)
    {
        if (DrawingPresetPage) return false;

        bool outer = GUI.changed;
        EditorGUI.BeginChangeCheck();
        bool editedOn = EditorGUILayout.Toggle(
            new GUIContent("Porthole Light Rays",
                           "Ticked, a round beam the size of the hole leads out of it away from the Level Select " +
                           "Light, turning with the light when it moves. How it looks is its Light Rays Preset, " +
                           "just under."),
            on);

        var editedPreset = preset;
        if (editedOn)
        {
            var current = preset;
            EditorGUI.indentLevel++;
            editedPreset = DrawPresetRow(
                new GUIContent("Light Rays Preset",
                               "How this porthole's beam looks — length, Brightness, Gradient Ramp, Opacity. " +
                               "Shared: every porthole wearing it changes with it. None = no beam drawn. Kept " +
                               "with this porthole."),
                current, PortholeLightRayPresetFolder, "Porthole Light Ray",
                () => CopyOfPreset(current),
                key: "PortholeLightRays|" + key);
            EditorGUI.indentLevel--;
        }
        EditorGUI.EndChangeCheck();
        GUI.changed = outer;
        if (editedOn == on && editedPreset == preset) return false;

        on     = editedOn;
        preset = editedPreset;
        return true;
    }

    /// <summary>Hands a porthole's Light Rays Preset straight to its built beam, found by <paramref name="key"/>, without a rebuild.</summary>
    protected static void ApplyPortholeLightRaysLive(string key, PortholeLightRayPreset preset)
    {
        if (string.IsNullOrEmpty(key)) return;
        foreach (var ray in FindObjectsByType<PortholeLightRay>(FindObjectsInactive.Include))
        {
            if (ray == null || ray.key != key || EditorUtility.IsPersistent(ray)) continue;
            Undo.RecordObject(ray, "Edit Light Rays Preset");
            ray.preset = preset;
            EditorUtility.SetDirty(ray);
        }
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }

    /// <summary>Takes away the beams hung under <paramref name="owner"/> (a run or a wall) last time it was built.</summary>
    protected static void ClearPortholeLightRays(GameObject owner)
    {
        if (owner == null) return;
        var old = owner.transform.Find(PortholeLightRaysChild);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
    }

    /// <summary>
    /// Hangs one beam under <paramref name="owner"/>'s "PortholeLightRays" child (made the first
    /// time), standing at <paramref name="localCentre"/> — the middle of the hole, in
    /// <paramref name="owner"/>'s own space. It turns itself away from the light.
    /// </summary>
    protected static void PlacePortholeLightRay(GameObject owner, string name, string key, Vector3 localCentre,
                                                float radius, PortholeLightRayPreset preset)
    {
        if (owner == null) return;

        var container = owner.transform.Find(PortholeLightRaysChild);
        if (container == null)
        {
            var made = new GameObject(PortholeLightRaysChild);
            Undo.RegisterCreatedObjectUndo(made, "Generate Porthole Light Rays");
            made.transform.SetParent(owner.transform, false);
            container = made.transform;
        }

        var go = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(go, "Generate Porthole Light Rays");
        go.transform.SetParent(container, false);
        go.transform.localPosition = localCentre;

        go.AddComponent<MeshFilter>();
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = PortholeLightRayMaterial();

        var ray = go.AddComponent<PortholeLightRay>();
        ray.key    = key;
        ray.radius = Mathf.Max(0f, radius);
        ray.preset = preset;
    }

    // The one material every beam draws with — made from the shader the first time it is wanted.
    static Material PortholeLightRayMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(PortholeLightRayMaterialPath);
        if (mat != null) return mat;

        var shader = AssetDatabase.LoadAssetAtPath<Shader>(PortholeLightRayShaderPath) ??
                     Shader.Find("Waves/Porthole Light Ray");
        if (shader == null)
        {
            Debug.LogWarning("[PortholeLightRays] No shader at " + PortholeLightRayShaderPath +
                             " — the light rays are built without a material.");
            return null;
        }

        mat = new Material(shader) { name = "PortholeLightRay" };
        AssetDatabase.CreateAsset(mat, PortholeLightRayMaterialPath);
        return mat;
    }
}
