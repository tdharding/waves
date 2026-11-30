using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// A tuner whose values are loaded fresh from its preset when Unity first opens.
/// <paramref name="designer"/> is the Level Designer's data (null when there is
/// none): a tuner it names a preset for loads that one — the designer wins over the tuner's own
/// Active Preset row — and any other loads the preset in its row.
/// </summary>
public interface ITunerFreshLoad
{
    void FreshLoad(LevelSelectDesignerData designer);
}

/// <summary>
/// A main tuner that follows the level picked in the Level Designer: switching level (the Levels
/// drop down, Load, New) loads that level's preset into it — through <see cref="ITunerFreshLoad.FreshLoad"/>,
/// the same load Unity opening does.
/// </summary>
public interface ITunerFollowsLevel : ITunerFreshLoad
{
    /// <summary>The preset this tuner wears for <paramref name="level"/>. Null when the level names
    /// none (or, for the lighting, when its scene isn't the open one) — the tuner is then left as it is.</summary>
    Object PresetFor(LevelSelectDesignerData level);

    /// <summary>The preset the tuner's values were last loaded from.</summary>
    Object LoadedPreset { get; }
}

/// <summary>
/// Once per Unity launch, every open tuner throws away the values its window carried over from
/// the last session and loads them again from the preset on disk.
///
/// A tuner window keeps its working values, and the preset they came from, across a restart —
/// so its "Loaded" mark could hold over values that no longer match the preset, and Save (or the
/// ten-minute reminder) would write them back over it. Not on a script reload: SessionState keeps
/// the "done" mark until Unity closes.
/// </summary>
[InitializeOnLoad]
public static class TunerFreshLoad
{
    private const string DoneKey     = "TunerFreshLoad_Done";
    private const string DesignerKey = "LSD_DataPath";   // LevelDesigner's K_DataPath
    private const double LaunchWindow = 300;             // seconds after Unity starts that still count as opening

    static TunerFreshLoad()
    {
        // A level's scene opening: the tuners that only follow while it is open (the lighting) catch up.
        EditorSceneManager.sceneOpened += OnSceneOpened;

        if (SessionState.GetBool(DoneKey, false)) return;

        // A script reload long after Unity opened (the first compile of this file, say) is not an
        // open: the windows' values are this session's, possibly with edits not saved yet.
        if (EditorApplication.timeSinceStartup > LaunchWindow)
        {
            SessionState.SetBool(DoneKey, true);
            return;
        }

        EditorApplication.update += WaitThenLoad;
    }

    // The windows are put back after the first domain load; wait for them, and for any import.
    private static void WaitThenLoad()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EditorApplication.update -= WaitThenLoad;
        SessionState.SetBool(DoneKey, true);

        var designer = DesignerData();
        var tuners   = Resources.FindObjectsOfTypeAll<EditorWindow>().OfType<ITunerFreshLoad>().ToList();

        Debug.Log($"[TunerFreshLoad] Unity opened: {tuners.Count} open tuner(s) load fresh; designer data " +
                  $"'{(designer != null ? designer.name : "none")}'.");

        foreach (var tuner in tuners)
        {
            try { tuner.FreshLoad(designer); }
            catch (System.Exception e) { Debug.LogException(e); }
        }
    }

    /// <summary>
    /// The level picked in the Level Designer changed: every open main tuner whose preset for it
    /// differs from what it has loaded loads it — after Save / Cancel / Don't Save when it holds
    /// unsaved changes (Cancel keeps it as it is). A tuner already on the level's preset is left
    /// alone, so nothing is reloaded under you for no reason.
    /// </summary>
    /// <param name="reloadSame">Load Scene Presets: a tuner already on the level's preset loads it
    /// again too, throwing away its working values for the ones on disk.</param>
    public static int FollowLevel(LevelSelectDesignerData level, bool reloadSame = false)
    {
        if (level == null || EditorApplication.isPlayingOrWillChangePlaymode) return 0;

        int loaded = 0;
        foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
        {
            if (!(window is ITunerFollowsLevel tuner)) continue;

            var want = tuner.PresetFor(level);
            if (want == null || (!reloadSame && want == tuner.LoadedPreset)) continue;

            if (!PresetEditing.ConfirmLeave(window))
            {
                Debug.Log($"[TunerFreshLoad] {window.GetType().Name}: kept its own preset (Cancel) — " +
                          $"not switched to '{want.name}' for {level.name}.");
                continue;
            }

            Debug.Log($"[TunerFreshLoad] {window.GetType().Name}: following level {level.name} → '{want.name}'.");
            try { tuner.FreshLoad(level); loaded++; }
            catch (System.Exception e) { Debug.LogException(e); }
        }
        return loaded;
    }

    private static void OnSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
    {
        if (mode != OpenSceneMode.Single) return;
        var level = DesignerData();
        if (level == null || level.targetScenePath != scene.path) return;
        // After the open has settled, so a Save / Don't Save dialog never lands inside it.
        EditorApplication.delayCall += () => FollowLevel(level);
    }

    private static LevelSelectDesignerData DesignerData()
    {
        string path = EditorPrefs.GetString(DesignerKey, "");
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<LevelSelectDesignerData>(path);
    }

    /// <summary>The designer's preset when it names one, otherwise the tuner's own.</summary>
    public static T Pick<T>(T fromDesigner, T own) where T : Object => fromDesigner != null ? fromDesigner : own;

    /// <summary>One log line per tuner, so Editor.log shows what each loaded.</summary>
    public static void Logged(string tuner, Object preset, bool fromDesigner) =>
        Debug.Log($"[TunerFreshLoad] {tuner}: " + (preset == null
            ? "no preset — nothing loaded."
            : $"loaded '{preset.name}'{(fromDesigner ? " (the designer's)" : " (its Active Preset row)")}."));
}

#endif
