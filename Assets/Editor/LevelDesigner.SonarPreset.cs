using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// ScenePresets › Sonar Preset: this world's sonar — its key and the see-through circle it opens on
/// the river water round the boat. The core preset row — Edit opens it in the Sonar Tuner. Picking
/// one (and Load All Presets) puts it in the Preset slot of the boat's <see cref="LevelSelectSonar"/>,
/// which the Player Boat Deploy puts on the boat; the scene carries it from there.
/// </summary>
public partial class LevelDesigner
{
    private void DrawSonarPresetRow()
    {
        var picked = DrawPresetRow(
            new GUIContent("Sonar Preset",
                           "This world's sonar — its key and the see-through circle it opens on the river " +
                           "water round the boat — authored in the Sonar Tuner. Picking one puts it on the " +
                           "boat's sonar. None leaves the sonar as it is."),
            _data.sonarPreset, LevelSelectSonarTuner.Folder, "Sonar",
            () => CopyOfPreset(_data.sonarPreset), key: "World|sonarPreset");

        if (picked == _data.sonarPreset) return;

        Undo.RecordObject(_data, "Set Sonar Preset");
        _data.sonarPreset = picked;
        MarkDirty();

        HandSonarPresetToScene();
        // An open Sonar Tuner takes it now (asking first if it holds unsaved changes).
        TunerFreshLoad.FollowLevel(_data);
    }

    /// <summary>
    /// Puts the level's Sonar Preset in the Preset slot of the boat's sonar. Nothing when the level
    /// names none; a warning when the boat has no sonar yet (the Player Boat row's Deploy adds it).
    /// </summary>
    private void HandSonarPresetToScene()
    {
        if (_data == null || _data.sonarPreset == null || Application.isPlaying) return;

        var boat  = FindPlayerBoat();
        var sonar = boat != null ? boat.GetComponent<LevelSelectSonar>() : null;
        if (sonar == null)
        {
            Debug.LogWarning($"[LevelSelectDesigner] Sonar Preset '{_data.sonarPreset.name}': the boat has no " +
                             "sonar yet — press Deploy on the Scene Deploy › Player Boat GO row to add it.");
            return;
        }

        if (sonar.Preset == _data.sonarPreset) return;

        var so   = new SerializedObject(sonar);
        var prop = so.FindProperty("preset");
        if (prop == null) return;

        prop.objectReferenceValue = _data.sonarPreset;
        so.ApplyModifiedProperties();   // records the Undo and marks the scene dirty
        EditorSceneManager.MarkSceneDirty(sonar.gameObject.scene);

        Debug.Log($"[LevelSelectDesigner] Boat sonar '{sonar.name}' now wears '{_data.sonarPreset.name}'.");
    }
}

#endif
