using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// The boat on its own while its Boat Design Preset is edited: an empty scene of its own, opened
// in the Scene view the way Prefab Mode opens a prefab (as Spike Studio opens its rock and the
// Model Texturing Tool its model). Just the boat, built from the Preset Editor's copy as it is
// edited, and a breadcrumb back to your scene.
//
// The boat stands where the scene's boat stands, turned and sized as it is, so everything the
// look measures from the world — the Level Select light, the white fade round the boat — falls
// on it just as it does out on the water.
public class BoatDesignStage : PreviewSceneStage
{
    // The first view: from the front and to the right, a little above, as the boat is drawn.
    static readonly Quaternion FirstView = Quaternion.Euler(30f, 225f, 0f);

    [SerializeField] BoatDesignPreset _shows;      // the preset whose copy is shown (for the window that opened it)
    [SerializeField] BoatDesignPreset _design;     // the copy the boat is built from
    [SerializeField] Material   _material;
    [SerializeField] Vector3    _standAt;
    [SerializeField] Quaternion _facing = Quaternion.identity;
    [SerializeField] Vector3    _scale  = Vector3.one;
    [SerializeField] GameObject _boat;

    /// <summary>The boat stage open in the Scene view, or null when it isn't.</summary>
    public static BoatDesignStage Current => StageUtility.GetCurrentStage() as BoatDesignStage;

    /// <summary>True while the stage open is showing <paramref name="preset"/>.</summary>
    public static bool IsShowing(BoatDesignPreset preset) => preset != null && Current != null && Current._shows == preset;

    /// <summary>
    /// Opens the stage — or re-dresses the one already open — showing <paramref name="design"/>
    /// (the Preset Editor's copy of <paramref name="preset"/>). It stands where the scene's boat
    /// wearing the preset stands, and wears its material. Null if the stage could not open.
    /// </summary>
    public static BoatDesignStage Open(BoatDesignPreset preset, BoatDesignPreset design)
    {
        // Looked for before the stage opens: the scene's boat is out of reach once it has.
        var model    = SceneBoatWearing(preset);
        var material = model != null ? model.material : null;
        var at       = model != null ? model.transform.position   : Vector3.zero;
        var facing   = model != null ? model.transform.rotation   : Quaternion.identity;
        var scale    = model != null ? model.transform.lossyScale : Vector3.one;

        var stage = Current;
        if (stage == null)
        {
            stage = CreateInstance<BoatDesignStage>();
            stage.Dress(preset, design, material, at, facing, scale);
            StageUtility.GoToStage(stage, true);
            if (Current != stage) return null;   // refused (Prefab Mode asking to save, say)
            // Framed every time: Unity only calls OnFirstTimeOpenStageInSceneView once, then
            // puts the Scene view back where it last was on this stage — away from the boat.
            stage.Frame();
            stage.DebugReport("Open (framed after opening)");
        }
        else
        {
            stage.Dress(preset, design, material, at, facing, scale);
            stage.DressBoat();
            stage.Frame();
            stage.DebugReport("Open (stage already open)");
        }
        return stage;
    }

    /// <summary>Back to the scene you came from — when the stage open is showing <paramref name="preset"/>.</summary>
    public static void Close(BoatDesignPreset preset)
    {
        if (IsShowing(preset)) StageUtility.GoToMainStage();
    }

    /// <summary>Builds the boat again from the copy — after each edit in the Preset Editor.</summary>
    public static void Refresh(BoatDesignPreset preset)
    {
        if (!IsShowing(preset)) return;
        var stage = Current;
        if (stage._boat != null) stage._boat.GetComponent<BoatDesignModel>().Rebuild();
        SceneView.RepaintAll();
    }

    // The boat in your scene wearing this preset — or any boat, when none is.
    static BoatDesignModel SceneBoatWearing(BoatDesignPreset preset)
    {
        BoatDesignModel any = null;
        foreach (var model in Object.FindObjectsByType<BoatDesignModel>(FindObjectsInactive.Include))
        {
            if (model == null || EditorUtility.IsPersistent(model)) continue;
            if (EditorSceneManager.IsPreviewScene(model.gameObject.scene)) continue;
            if (model.preset == preset) return model;
            any ??= model;
        }
        return any;
    }

    void Dress(BoatDesignPreset preset, BoatDesignPreset design, Material material,
               Vector3 at, Quaternion facing, Vector3 scale)
    {
        _shows    = preset;
        _design   = design;
        _material = material;
        _standAt  = at;
        _facing   = facing;
        _scale    = scale;
    }

    // ─────────────────────────────────────────────
    // STAGE
    // ─────────────────────────────────────────────

    protected override GUIContent CreateHeaderContent()
        => new GUIContent(_shows != null ? $"Boat Design — {_shows.name}" : "Boat Design");

    protected override bool OnOpenStage()
    {
        if (!base.OnOpenStage()) return false;

        // Into this scene before the model wakes, so its parts are made here too.
        _boat = new GameObject("Boat Design");
        EditorSceneManager.MoveGameObjectToScene(_boat, scene);
        _boat.AddComponent<BoatDesignModel>();
        DressBoat();
        DebugReport("OnOpenStage");
        return true;
    }

    protected override void OnCloseStage()
    {
        _boat = null;   // the scene and everything in it go with the stage
        base.OnCloseStage();
    }

    protected override void OnFirstTimeOpenStageInSceneView(SceneView sceneView)
    {
        Frame(sceneView);
        DebugReport("OnFirstTimeOpenStageInSceneView");
    }

    void DressBoat()
    {
        if (_boat == null) { DebugReport("DressBoat with no boat"); return; }
        _boat.transform.SetPositionAndRotation(_standAt, _facing);
        _boat.transform.localScale = _scale;
        var model = _boat.GetComponent<BoatDesignModel>();
        model.material = _material;
        model.preset   = _design;   // so it builds from the copy again after a script reload too
        var world      = TunerMaterialLinks.WorldData();
        model.structurePreset = world != null ? world.structurePreset : null;   // the soul fish's stone
        model.Rebuild();
        SceneView.RepaintAll();
    }

    /// <summary>Frames the whole boat, in every Scene view.</summary>
    public void Frame()
    {
        foreach (SceneView sv in SceneView.sceneViews) Frame(sv);
    }

    void Frame(SceneView sv)
    {
        if (sv == null || _boat == null) return;
        bool   found  = false;
        Bounds bounds = new Bounds(_boat.transform.position, Vector3.zero);
        foreach (var r in _boat.GetComponentsInChildren<MeshRenderer>())
        {
            var filter = r.GetComponent<MeshFilter>();
            if (filter == null || filter.sharedMesh == null) continue;
            if (!found) { bounds = r.bounds; found = true; }
            else          bounds.Encapsulate(r.bounds);
        }
        float size = Mathf.Max(bounds.extents.magnitude, 0.01f);
        sv.LookAt(bounds.center, _facing * FirstView, size, false, true);
    }

    // TEMP [BoatStage] debug — what the stage holds when the boat doesn't show. Remove when fixed.
    void DebugReport(string when)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"[BoatStage] {when}: scene valid={scene.IsValid()} name='{scene.name}' roots={(scene.IsValid() ? scene.rootCount : -1)}");
        sb.Append($" | shows={(_shows != null ? _shows.name : "null")} design={(_design != null ? _design.name : "null")}");
        sb.Append($" designData={(_design != null && _design.design != null)}");
        sb.Append($" material={(_material != null ? _material.name + " / " + (_material.shader != null ? _material.shader.name : "no shader") : "null")}");
        sb.Append($" standAt={_standAt} facing={_facing.eulerAngles} scale={_scale}");
        if (_boat == null) sb.Append(" | boat=NULL");
        else
        {
            var model = _boat.GetComponent<BoatDesignModel>();
            sb.Append($" | boat scene='{_boat.scene.name}' sameScene={_boat.scene == scene} active={_boat.activeInHierarchy} layer={_boat.layer}");
            sb.Append($" pos={_boat.transform.position} lossyScale={_boat.transform.lossyScale}");
            sb.Append($" model={model != null} modelEnabled={model != null && model.isActiveAndEnabled}");
            sb.Append($" modelPreset={(model != null && model.preset != null ? model.preset.name : "null")}");
            foreach (var r in _boat.GetComponentsInChildren<MeshRenderer>(true))
            {
                var f = r.GetComponent<MeshFilter>();
                var m = f != null ? f.sharedMesh : null;
                sb.Append($"\n   {r.name}: scene='{r.gameObject.scene.name}' on={r.enabled} mesh={(m != null ? m.vertexCount + "v" : "NULL")}");
                sb.Append($" mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "NULL")} bounds c={r.bounds.center} size={r.bounds.size}");
            }
        }
        foreach (SceneView sv in SceneView.sceneViews)
            if (sv != null && sv.camera != null)
                sb.Append($"\n   SceneView cam pos={sv.camera.transform.position} pivot={sv.pivot} size={sv.size}" +
                          $" camScene='{sv.camera.scene.name}' isThis={sv.camera.scene == scene} cullingMask={sv.camera.cullingMask}");
        Debug.Log(sb.ToString());
    }
}
