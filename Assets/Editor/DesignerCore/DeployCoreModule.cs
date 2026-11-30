using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared Scene Deploy: putting the prefabs a scene needs into it — once each, never
/// twice — and showing which are there.
///
/// A prefab counts as there when the open scene holds an instance of it (its outermost prefab
/// instance, wherever it sits). Deploying puts a fresh instance at the top of the scene, with undo.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>The open scene's instance of <paramref name="prefab"/>, or null when it has none.</summary>
    protected static GameObject FindPrefabInstance(GameObject prefab)
    {
        if (prefab == null) return null;
        var scene = EditorSceneManager.GetActiveScene();
        if (!scene.IsValid()) return null;

        var stack = new Stack<Transform>();
        foreach (var root in scene.GetRootGameObjects()) stack.Push(root.transform);
        while (stack.Count > 0)
        {
            var t = stack.Pop();
            if (PrefabUtility.IsOutermostPrefabInstanceRoot(t.gameObject) &&
                PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject) == prefab)
                return t.gameObject;
            for (int i = 0; i < t.childCount; i++) stack.Push(t.GetChild(i));
        }
        return null;
    }

    /// <summary>Puts an instance of <paramref name="prefab"/> at the top of the open scene, with undo.</summary>
    protected static GameObject DeployPrefab(GameObject prefab)
    {
        if (prefab == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, EditorSceneManager.GetActiveScene());
        if (go == null) return null;
        Undo.RegisterCreatedObjectUndo(go, $"Deploy {prefab.name}");
        EditorSceneManager.MarkSceneDirty(go.scene);
        return go;
    }

    /// <summary>
    /// One row of a Scene Deploy list: what it is, a tick or a cross for whether the scene has it,
    /// and a Deploy button while it hasn't.
    /// </summary>
    protected static void DrawPrefabDeployRow(string label, bool present, Action deploy)
    {
        EditorGUILayout.BeginHorizontal();
        var prev = GUI.color;
        GUI.color = present ? new Color(0.55f, 1f, 0.6f) : new Color(1f, 0.6f, 0.45f);
        GUILayout.Label(present ? "✓" : "✗", GUILayout.Width(14f));
        GUI.color = prev;
        EditorGUILayout.LabelField(label);
        using (new EditorGUI.DisabledScope(present))
            if (GUILayout.Button("Deploy", EditorStyles.miniButton, GUILayout.Width(56f))) deploy?.Invoke();
        EditorGUILayout.EndHorizontal();
    }
}

#endif
