using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// ScenePresets › Boat Control Preset: how this world's boat drives, turns, sits on the water and
/// leans. The core preset row — Edit opens it in the Boat Control Tuner. Picking one (and Load All
/// Presets) puts it in the scene's <see cref="LevelSelectBoatControl"/> Preset slot, which is what
/// the boat reads in play; the scene carries it from there.
/// </summary>
public partial class LevelDesigner
{
    private void DrawBoatControlPresetRow()
    {
        var picked = DrawPresetRow(
            new GUIContent("Boat Control Preset",
                           "How this world's boat drives, turns, sits on the water and leans — authored in " +
                           "the Boat Control Tuner. Picking one puts it in the scene's boat control Preset " +
                           "slot. None leaves the boat control as it is."),
            _data.boatControlPreset, LevelSelectBoatControlTuner.Folder, "Boat Control",
            () => CopyOfPreset(_data.boatControlPreset), key: "World|boatControlPreset");

        if (picked == _data.boatControlPreset) return;

        Undo.RecordObject(_data, "Set Boat Control Preset");
        _data.boatControlPreset = picked;
        MarkDirty();

        HandBoatControlPresetToScene();
        // An open Boat Control Tuner takes it now (asking first if it holds unsaved changes).
        TunerFreshLoad.FollowLevel(_data);
    }

    /// <summary>
    /// Puts the level's Boat Control Preset in the scene's boat control Preset slot. Nothing when
    /// the level names none, or the scene has no boat control.
    /// </summary>
    private void HandBoatControlPresetToScene()
    {
        if (_data == null || _data.boatControlPreset == null || Application.isPlaying) return;

        var control = _data.boatControl != null ? _data.boatControl
                                                : FindAnyObjectByType<LevelSelectBoatControl>();
        if (control == null)
        {
            Debug.LogWarning($"[LevelSelectDesigner] Boat Control Preset '{_data.boatControlPreset.name}': " +
                             "no LevelSelectBoatControl in the scene to put it on.");
            return;
        }

        if (control.Preset == _data.boatControlPreset) return;

        var so   = new SerializedObject(control);
        var prop = so.FindProperty("preset");
        if (prop == null) return;

        prop.objectReferenceValue = _data.boatControlPreset;
        so.ApplyModifiedProperties();   // records the Undo and marks the scene dirty
        EditorSceneManager.MarkSceneDirty(control.gameObject.scene);

        Debug.Log($"[LevelSelectDesigner] Boat control '{control.name}' now wears '{_data.boatControlPreset.name}'.");
    }
}

#endif
