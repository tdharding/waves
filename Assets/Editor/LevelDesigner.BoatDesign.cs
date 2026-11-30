using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The boat's design: which Boat Design Preset the boat is built from, under Setup beside the
/// boat's start. Picking one puts it on the scene's boat (its <see cref="BoatDesignModel"/>) and
/// builds it there and then; Edit opens the preset in the Preset Editor with the boat shown on
/// its own; an edit there rebuilds the scene's boat while Apply Live is on. GENERATE puts this
/// world's preset back on the boat too, so the scene always matches what the designer holds.
/// </summary>
public partial class LevelDesigner
{
    private void DrawBoatDesignSection()
    {
        var picked = DrawPresetRow(
            new GUIContent("Boat Design Preset",
                           "The boat's design — hull, rim, points and mast — built by the Boat Design Model " +
                           "on the boat. Edit opens it with the boat shown on its own."),
            _data.boatDesignPreset, BoatDesignPreset.AssetFolder, "Boat Design",
            () => CopyOfPreset(_data.boatDesignPreset), key: "World|boatDesignPreset");

        if (picked != _data.boatDesignPreset)
        {
            Undo.RecordObject(_data, "Set Boat Design Preset");
            _data.boatDesignPreset = picked;
            MarkDirty();
            PutBoatDesignOnBoat();
        }

        if (_data.boatDesignPreset != null && SceneBoatDesigns().Count == 0)
            EditorGUILayout.HelpBox("Nothing in the scene builds the boat yet — Deploy the Player Boat " +
                                    "(Scene Deploy › Player Boat GO).", MessageType.Info);
    }

    /// <summary>
    /// Puts this world's Boat Design Preset on the scene's boat and builds it. No preset, and the
    /// boat is left as it is.
    /// </summary>
    private void PutBoatDesignOnBoat()
    {
        var preset = _data != null ? _data.boatDesignPreset : null;
        if (preset == null) return;

        // The soul fish takes its stone from this world's structure material preset.
        var structure = _data.structurePreset;
        foreach (var model in SceneBoatDesigns())
        {
            if (model.preset != preset || model.structurePreset != structure)
            {
                Undo.RecordObject(model, "Set Boat Design Preset");
                model.preset          = preset;
                model.structurePreset = structure;
                PrefabUtility.RecordPrefabInstancePropertyModifications(model);
                EditorSceneManager.MarkSceneDirty(model.gameObject.scene);
            }
            model.Rebuild();
            Debug.Log($"[BoatDesign] '{model.name}' built from '{preset.name}'.");
        }
        SceneView.RepaintAll();
    }

    /// <summary>
    /// A Boat Design Preset was edited in the Preset Editor: every boat in the scene wearing it
    /// is built again. True when <paramref name="preset"/> was one — nothing else uses it.
    /// </summary>
    private bool OnBoatDesignPresetEdited(ScriptableObject preset)
    {
        if (preset is not BoatDesignPreset boat) return false;
        foreach (var model in SceneBoatDesigns())
            if (model.preset == boat) model.Rebuild();
        SceneView.RepaintAll();
        return true;
    }

    // The boats in the open scenes — never one shown on its own in the Preset Editor's stage.
    private static List<BoatDesignModel> SceneBoatDesigns()
    {
        var models = new List<BoatDesignModel>();
        foreach (var model in FindObjectsByType<BoatDesignModel>(FindObjectsInactive.Include))
        {
            if (model == null || EditorUtility.IsPersistent(model)) continue;
            if (EditorSceneManager.IsPreviewScene(model.gameObject.scene)) continue;
            models.Add(model);
        }
        return models;
    }
}

#endif
