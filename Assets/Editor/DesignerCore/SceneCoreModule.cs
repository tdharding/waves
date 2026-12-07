using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared scene link: each designer's data is linked to the scene it builds into,
/// picked in the toolbar, with Open Scene beside it. A new design can be given a scene of its own,
/// copied from a template scene.
///
/// A designer only works on its scene while that scene is the open one. With the Level Select and
/// Interior Designers both open, whichever one's scene is open is the one that builds, and the
/// other waits — so the two never build into each other's scene.
///
/// Members keep the names they had in the Level Select Designer.
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>The scene this designer's data is linked to — what it builds into. Empty when none.</summary>
    protected abstract string LinkedScenePath { get; set; }

    protected bool HasLinkedScene => !string.IsNullOrEmpty(LinkedScenePath);

    /// <summary>True when the linked scene is the one open — the only time the designer builds.</summary>
    protected bool LinkedSceneIsOpen
        => HasLinkedScene && EditorSceneManager.GetActiveScene().path == LinkedScenePath;

    /// <summary>The linked scene's name, for messages.</summary>
    protected string LinkedSceneName
        => HasLinkedScene ? System.IO.Path.GetFileNameWithoutExtension(LinkedScenePath) : "";

    /// <summary>
    /// GENERATE builds only into the data's own linked scene — never another world's or an
    /// interior's. False, with a note on the window, while that scene isn't the open one.
    /// </summary>
    protected bool LinkedSceneReadyToGenerate()
    {
        if (LinkedSceneIsOpen) return true;
        ShowNotification(new GUIContent(HasLinkedScene ? $"Open {LinkedSceneName} to generate." : "Link a scene to generate."));
        return false;
    }

    /// <summary>The orange line over GENERATE while the linked scene isn't the open one.</summary>
    private void DrawLinkedSceneNotOpenLine()
    {
        var s = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, normal = { textColor = new Color(1f, 0.6f, 0.3f) } };
        EditorGUILayout.LabelField(HasLinkedScene
            ? $"{LinkedSceneName} isn't the open scene — Open Scene in the toolbar to generate."
            : "Link this data's scene in the toolbar to generate.", s);
    }

    /// <summary>
    /// In the toolbar: the linked scene's field — picking a scene links it and opens it — and
    /// Open Scene, which reads Scene Open while it already is.
    /// </summary>
    /// <paramref name="inPanel"/>: drawn in a side panel's row instead — the field stretches and
    /// Open Scene is a normal button.
    protected void DrawSceneLinkControls(bool inPanel = false)
    {
        var linked = HasLinkedScene ? AssetDatabase.LoadAssetAtPath<SceneAsset>(LinkedScenePath) : null;

        EditorGUI.BeginChangeCheck();
        var picked = (SceneAsset)EditorGUILayout.ObjectField(linked, typeof(SceneAsset), false,
            inPanel ? GUILayout.MinWidth(0f) : GUILayout.Width(160));
        if (EditorGUI.EndChangeCheck())
        {
            LinkedScenePath = picked != null ? AssetDatabase.GetAssetPath(picked) : "";
            if (picked != null) OpenLinkedScene();
        }

        if (!HasLinkedScene) return;

        bool isOpen = LinkedSceneIsOpen;
        GUI.enabled = !isOpen;
        if (GUILayout.Button(isOpen ? "Scene Open" : "Open Scene",
                inPanel ? GUI.skin.button : EditorStyles.toolbarButton, GUILayout.Width(80)))
            OpenLinkedScene();
        GUI.enabled = true;
    }

    /// <summary>Opens the linked scene, offering to save the one open first. Nothing happens when it's already open.</summary>
    protected void OpenLinkedScene()
    {
        if (!HasLinkedScene || !System.IO.File.Exists(LinkedScenePath)) return;
        if (LinkedSceneIsOpen) return;

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.OpenScene(LinkedScenePath);
    }

    /// <summary>
    /// A new scene for a design: <paramref name="templatePath"/> copied to
    /// <paramref name="destDir"/>/<paramref name="sceneName"/>.unity and added to Build Settings
    /// (switched off, to be switched on when ready). A scene already there is linked as it is.
    /// Returns the new scene's path, or empty when there was nothing to copy.
    /// </summary>
    protected static string CopySceneFromTemplate(string templatePath, string destDir, string sceneName, string logTag)
    {
        string destPath = $"{destDir}/{sceneName}.unity";

        if (System.IO.File.Exists(destPath))
        {
            Debug.Log($"[{logTag}] Scene already exists at {destPath} — linking without overwrite.");
            return destPath;
        }

        if (string.IsNullOrEmpty(templatePath) || !System.IO.File.Exists(templatePath))
        {
            Debug.LogWarning($"[{logTag}] No template scene found — scene not created.");
            return "";
        }

        // Ensure destination directory exists
        System.IO.Directory.CreateDirectory(destDir);

        if (!AssetDatabase.CopyAsset(templatePath, destPath))
        {
            Debug.LogWarning($"[{logTag}] Failed to copy template scene to {destPath}.");
            return "";
        }

        AssetDatabase.Refresh();
        AddSceneToBuildSettings(destPath);

        Debug.Log($"[{logTag}] Created scene '{sceneName}' at {destPath} (added to Build Settings, disabled — enable when ready).");
        return destPath;
    }

    /// <summary>A design's new scene goes into Build Settings switched off, to be switched on when ready.</summary>
    protected static void AddSceneToBuildSettings(string scenePath)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (scenes.Exists(s => s.path == scenePath)) return;
        scenes.Add(new EditorBuildSettingsScene(scenePath, false));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}

#endif
