using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The level select boat, built by script rather than dropped in from a prefab — so every system
/// that reads it (the boat control, the wake, the shaders, the Slope Lean) finds it the same way,
/// with no layers of scale or turn hidden between the body and the hull.
///
///   PlayerBoat
///     LevelSelectBoat   Rigidbody, Sphere Collider, LevelSelectBoatToShaders,
///                       BoatWakeBandsController, LevelSelectInteractor,
///                       LevelSelectSonar   (tag BoatPrefab)
///       Lean            tipped by LevelSelectBoatControl's Slope Lean, nothing else
///         BoatDesign    BoatDesignModel, built from Setup › Boat Design Preset
///
/// The body's origin is where the boat meets the water and what the Lean turns about. The hull's
/// size and how far it sits down come from the Boat Design Preset (Overall Scale, Height Offset);
/// the wake's numbers from the river water preset's Boat Trail. Nothing tuned lives on the boat.
///
/// A boat built from the old LevelSelectBoat prefab is rebuilt IN PLACE when its Scene Deploy row's
/// Deploy is pressed: the LevelSelectBoat object stays (everything in the scene that points at it
/// keeps pointing), and so do its components and their values. The prefab's own layers under it go —
/// Boat ×1.5 (turned 90°), TheBoat1v3 ×1.2, the old hulls — and its Boat Design Model is moved up
/// under the Lean. The prefab is kept in Archive/LevelSelectBoatPrefab.
/// </summary>
public partial class LevelDesigner
{
    private const string PlayerBoatParentName = "PlayerBoat";
    private const string PlayerBoatName       = "LevelSelectBoat";
    private const string BoatDesignName       = "BoatDesign";

    // A brand-new boat's collider — the old prefab's. A rebuilt boat keeps its own.
    private const float NewBoatColliderRadius = 0.22f;

    /// <summary>The scene's boat: LevelSelectBoat under PlayerBoat, or wherever it stands.</summary>
    private static GameObject FindPlayerBoat()
    {
        var parent = FindParent(PlayerBoatParentName);
        if (parent != null)
        {
            var t = parent.transform.Find(PlayerBoatName);
            if (t != null) return t.gameObject;
        }
        return GameObject.Find(PlayerBoatName);
    }

    /// <summary>
    /// True when the boat stands as <see cref="DeployPlayerBoat"/> builds it: not a prefab, its
    /// sonar on it, one child — the Lean — and the Boat Design Model straight under that. A boat
    /// built before the sonar shows red, and its row's Deploy adds it.
    /// </summary>
    private static bool PlayerBoatBuilt()
    {
        var boat = FindPlayerBoat();
        if (boat == null || PrefabUtility.IsPartOfPrefabInstance(boat)) return false;
        if (boat.GetComponent<LevelSelectSonar>() == null) return false;

        var lean = boat.transform.Find(LevelSelectBoatControl.LeanName);
        if (lean == null || boat.transform.childCount != 1) return false;

        var model = lean.GetComponentInChildren<BoatDesignModel>(true);
        return model != null && model.transform.parent == lean;
    }

    /// <summary>
    /// Builds the boat, or rebuilds an old prefab-built one in place. A boat already built this
    /// way is left alone. <paramref name="rebuildOld"/> is the Scene Deploy row's Deploy; the
    /// deploy-everything pass only ever makes a boat where there is none.
    /// </summary>
    private void DeployPlayerBoat(bool rebuildOld)
    {
        var boat = FindPlayerBoat();
        if (boat != null && (PlayerBoatBuilt() || !rebuildOld)) return;
        if (ScriptsLocked(boat == null ? "deploying the Player Boat" : "rebuilding the Player Boat")) return;

        Undo.SetCurrentGroupName("Build Player Boat");
        int undoGroup = Undo.GetCurrentGroup();

        if (boat == null)
        {
            var parent = FindOrCreateParent(PlayerBoatParentName);
            boat = new GameObject(PlayerBoatName);
            Undo.RegisterCreatedObjectUndo(boat, "Build Player Boat");
            boat.transform.SetParent(parent.transform, false);
        }
        else if (PrefabUtility.IsPartOfPrefabInstance(boat))
        {
            // Off the prefab for good — the scene's boat is its own from here on.
            PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(boat),
                                               PrefabUnpackMode.Completely, InteractionMode.UserAction);
        }

        // ── The body ─────────────────────────────────────────────
        if (!boat.CompareTag("BoatPrefab"))
        {
            Undo.RecordObject(boat, "Build Player Boat");
            boat.tag = "BoatPrefab";   // what every trigger on the map checks for
        }

        var body = boat.GetComponent<Rigidbody>();
        if (body == null) body = Undo.AddComponent<Rigidbody>(boat);   // set up at runtime by PrepareBody

        if (boat.GetComponent<SphereCollider>() == null)
            Undo.AddComponent<SphereCollider>(boat).radius = NewBoatColliderRadius;

        var control    = _data.boatControl != null ? _data.boatControl
                                                   : UnityEngine.Object.FindObjectOfType<LevelSelectBoatControl>();
        // Not ?? — in the editor a missing component comes back as a stand-in that only == null sees.
        var toShaders  = OnBoat<LevelSelectBoatToShaders>(boat);
        var wake       = OnBoat<BoatWakeBandsController>(boat);
        var interactor = OnBoat<LevelSelectInteractor>(boat);
        var sonar      = OnBoat<LevelSelectSonar>(boat);

        // Filled only where empty — a rebuilt boat keeps whatever it was wired to.
        FillIfEmpty(sonar,      "preset",          _data.sonarPreset);
        FillIfEmpty(toShaders,  "boatControl",     control);
        FillIfEmpty(interactor, "boatControl",     control);
        FillIfEmpty(wake,       "waterMaterial",   _data.waterMaterial);
        FillIfEmpty(wake,       "boat",            boat.transform);
        FillIfEmpty(wake,       "levelSelectBoat", control);

        // ── The Lean ─────────────────────────────────────────────
        Transform lean = boat.transform.Find(LevelSelectBoatControl.LeanName);
        if (lean == null)
        {
            var go = new GameObject(LevelSelectBoatControl.LeanName);
            Undo.RegisterCreatedObjectUndo(go, "Build Player Boat");
            go.layer = boat.layer;
            lean = go.transform;
            lean.SetParent(boat.transform, false);
        }
        ResetLocal(lean);

        // ── The hull ─────────────────────────────────────────────
        // The boat's own Boat Design Model is kept — its tag and anything added to it go with it —
        // and moved up out of the old layers.
        var model = boat.GetComponentInChildren<BoatDesignModel>(true);
        if (model == null)
        {
            var go = new GameObject(BoatDesignName);
            Undo.RegisterCreatedObjectUndo(go, "Build Player Boat");
            go.layer = boat.layer;
            go.tag   = "Boat";
            go.transform.SetParent(lean, false);
            model = Undo.AddComponent<BoatDesignModel>(go);
        }
        else if (model.transform.parent != lean)
        {
            Undo.SetTransformParent(model.transform, lean, "Build Player Boat");
        }
        if (!model.gameObject.activeSelf)
        {
            Undo.RecordObject(model.gameObject, "Build Player Boat");
            model.gameObject.SetActive(true);
        }
        ResetLocal(model.transform);

        if (model.material == null && _data.riverMaterial != null)
        {
            Undo.RecordObject(model, "Build Player Boat");
            model.material = _data.riverMaterial;
        }

        // ── Everything else goes ─────────────────────────────────
        ClearAllBut(boat.transform, lean);
        ClearAllBut(lean, model.transform);

        // ── The boat control ─────────────────────────────────────
        if (control != null)
        {
            var so = new SerializedObject(control);
            so.Update();
            var t = so.FindProperty("_boatTransform");
            if (t.objectReferenceValue == null) t.objectReferenceValue = boat.transform;
            var b = so.FindProperty("_boatBody");
            if (b.objectReferenceValue == null) b.objectReferenceValue = body;
            so.FindProperty("_meshTransform").objectReferenceValue = lean;   // the old one was TheBoat1v3
            so.ApplyModifiedProperties();
        }

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(boat.scene);
        MarkDirty();

        PutBoatDesignOnBoat();
        Debug.Log("[LevelSelectDesigner] Player Boat built: LevelSelectBoat › Lean › BoatDesign.", boat);
    }

    private static T OnBoat<T>(GameObject boat) where T : Component
    {
        var c = boat.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(boat);
    }

    private static void ResetLocal(Transform t)
    {
        if (t.localPosition == Vector3.zero && t.localRotation == Quaternion.identity && t.localScale == Vector3.one)
            return;
        Undo.RecordObject(t, "Build Player Boat");
        t.localPosition = Vector3.zero;
        t.localRotation = Quaternion.identity;
        t.localScale    = Vector3.one;
    }

    // Every child of <paramref name="parent"/> but <paramref name="keep"/> is removed. Any Camera
    // Sequence Link on them is named in the Console first, so its id can be put back by hand.
    private static void ClearAllBut(Transform parent, Transform keep)
    {
        for (int i = parent.childCount - 1; i >= 0; i--)
        {
            var child = parent.GetChild(i);
            if (child == keep) continue;

            foreach (var link in child.GetComponentsInChildren<CameraSequenceLink>(true))
                Debug.LogWarning($"[LevelSelectDesigner] Removed '{link.name}' with its Camera Sequence " +
                                 $"Link (id {link.id}) while building the Player Boat — re-add it where " +
                                 "you want camera shots to aim.");

            Undo.DestroyObjectImmediate(child.gameObject);
        }
    }

    private static void FillIfEmpty(Object target, string field, Object value)
    {
        if (target == null || value == null) return;
        var so   = new SerializedObject(target);
        var prop = so.FindProperty(field);
        if (prop == null || prop.objectReferenceValue != null) return;
        prop.objectReferenceValue = value;
        so.ApplyModifiedProperties();
    }
}

#endif
