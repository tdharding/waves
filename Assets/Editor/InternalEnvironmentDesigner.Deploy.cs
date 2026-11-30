using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Scene Deploy, first pass: what an interior's scene needs to play, put into it.
///
/// The Interior Data Controller — made on an INTERIOR_SCRIPTS object when the scene has none — the
/// Level Select Light the stone is lit from, the Interactor (Press E prompts, shared with the map), and
/// every prefab on the interior's Scene Prefabs list. Each row shows whether the scene has it, with
/// Deploy while it hasn't. Wire Controller References fills the controller's empty references from
/// what the scene holds (the boat, water, camera zoom, UI, sonar, fishing); the follow camera, map UI,
/// skip instruction and sonar grid parent are left for you, or for Copy References From Level Data
/// Controller.
///
/// Only into the interior's own scene, while it is the one open. Uses the designers' shared deploy
/// helpers (DesignerCore/DeployCoreModule.cs).
/// </summary>
public partial class InternalEnvironmentDesigner
{
    private const string ScriptsObjectName = "INTERIOR_SCRIPTS";

    private bool _foldDeploy;

    private void DrawSceneDeploy()
    {
        bool live = LinkedSceneIsOpen;
        if (!live)
            EditorGUILayout.HelpBox(HasLinkedScene ? $"Open {LinkedSceneName} to deploy into it."
                                                   : "Link this interior's scene in the toolbar first.", MessageType.None);

        using (new EditorGUI.DisabledScope(!live))
        {
            var controller = live ? Object.FindAnyObjectByType<InteriorDataController>(FindObjectsInactive.Include) : null;
            DrawPrefabDeployRow("Interior Data Controller", controller != null,
                                () => EditorApplication.delayCall += DeployController);

            if (controller != null &&
                GUILayout.Button(new GUIContent("Wire Controller References",
                    "Fill the controller's empty references from what the scene holds.")))
                EditorApplication.delayCall += () => WireController(controller);

            // The stone is lit from this, as on the map: no light = flat, unlit stone and no boat light.
            DrawPrefabDeployRow("Level Select Light",
                                live && Object.FindAnyObjectByType<LevelSelectLight>(FindObjectsInactive.Include) != null,
                                () => EditorApplication.delayCall += DeployLight);

            // The boat's side of interacting (shared with the map): no interactor = no prompts.
            DrawPrefabDeployRow("Interactor",
                                live && Object.FindAnyObjectByType<LevelSelectInteractor>(FindObjectsInactive.Include) != null,
                                () => EditorApplication.delayCall += DeployInteractor);
            if (live && Object.FindAnyObjectByType<LevelSelectInteractPromptUI>(FindObjectsInactive.Include) == null)
                EditorGUILayout.LabelField("No Interact Prompt UI in the scene — add the canvas that carries it " +
                                           "(and the poster overlay) to Scene Prefabs.", EditorStyles.wordWrappedMiniLabel);

            EditorGUILayout.Space(4f);
            bool anyMissing = false;
            foreach (var prefab in _data.scenePrefabs)
            {
                if (prefab == null) continue;
                bool present = live && FindPrefabInstance(prefab) != null;
                anyMissing |= !present;
                var p = prefab;
                DrawPrefabDeployRow(prefab.name, present, () => EditorApplication.delayCall += () => DeployPrefab(p));
            }

            using (new EditorGUI.DisabledScope(!anyMissing))
                if (GUILayout.Button("Deploy All Missing"))
                    EditorApplication.delayCall += DeployAllMissing;
        }

        EditorGUILayout.Space(4f);
        Field(_so, "scenePrefabs");
    }

    private void DeployAllMissing()
    {
        if (_data == null || !LinkedSceneIsOpen) return;
        foreach (var prefab in _data.scenePrefabs)
            if (prefab != null && FindPrefabInstance(prefab) == null) DeployPrefab(prefab);
    }

    /// <summary>An INTERIOR_SCRIPTS object carrying the Interior Data Controller, its references wired.</summary>
    private void DeployController()
    {
        if (!LinkedSceneIsOpen) return;
        if (Object.FindAnyObjectByType<InteriorDataController>(FindObjectsInactive.Include) != null) return;

        var go = GameObject.Find(ScriptsObjectName);
        if (go == null)
        {
            go = new GameObject(ScriptsObjectName);
            Undo.RegisterCreatedObjectUndo(go, "Deploy Interior Data Controller");
        }
        var controller = Undo.AddComponent<InteriorDataController>(go);
        WireController(controller);
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    /// <summary>
    /// A LevelSelectLight under INTERIOR_SCRIPTS, stood above the middle of the water (or the scene's
    /// origin before the first GENERATE). Move it to where the light should come from; its numbers are
    /// set in the Level Select Lighting window, as on the map.
    /// </summary>
    private void DeployLight()
    {
        if (!LinkedSceneIsOpen) return;
        if (Object.FindAnyObjectByType<LevelSelectLight>(FindObjectsInactive.Include) != null) return;

        var parent = GameObject.Find(ScriptsObjectName);
        if (parent == null)
        {
            parent = new GameObject(ScriptsObjectName);
            Undo.RegisterCreatedObjectUndo(parent, "Deploy Level Select Light");
        }

        var level = Object.FindAnyObjectByType<InteriorLevel>(FindObjectsInactive.Include);
        var go    = new GameObject("LevelSelectLight");
        Undo.RegisterCreatedObjectUndo(go, "Deploy Level Select Light");
        go.transform.SetParent(parent.transform, false);
        go.transform.position = level != null
            ? new Vector3(level.waterCentre.x, level.waterlineY + LightHeight, level.waterCentre.y)
            : Vector3.up * LightHeight;
        Undo.AddComponent<LevelSelectLight>(go);

        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    private const float LightHeight = 10f;

    /// <summary>A LevelSelectInteractor on INTERIOR_SCRIPTS — it finds the level's boat itself.</summary>
    private void DeployInteractor()
    {
        if (!LinkedSceneIsOpen) return;
        if (Object.FindAnyObjectByType<LevelSelectInteractor>(FindObjectsInactive.Include) != null) return;

        var go = GameObject.Find(ScriptsObjectName);
        if (go == null)
        {
            go = new GameObject(ScriptsObjectName);
            Undo.RegisterCreatedObjectUndo(go, "Deploy Interactor");
        }
        Undo.AddComponent<LevelSelectInteractor>(go);
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    /// <summary>The controller's own right-click wiring — one way of doing it, from either place.</summary>
    private static void WireController(InteriorDataController controller)
    {
        if (controller != null) controller.WireReferencesFromScene();
    }
}

#endif
