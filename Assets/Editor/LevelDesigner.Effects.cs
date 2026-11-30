using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// ScenePresets › Effects Preset: the world's screen effects, the settings that hold for every one
/// of them (so far the Power Warps' Draw Distance). The core preset row — Edit opens it in the
/// Preset Editor. How each warp bends is the Power Warp Preset under its own tick, not here.
/// (The old per-tower list that lived here is in Archive/PowerWarpEffectsList.)
/// </summary>
public partial class LevelDesigner
{
    private void DrawEffectsPresetSection()
    {
        var effects = DrawPresetRow(
            new GUIContent("Effects Preset",
                           "This world's screen effects — what holds for every one of them, so far the Power " +
                           "Warps' Draw Distance. How each warp bends is the Power Warp Preset under its " +
                           "tower's Power Warp Effect tick. None = no Draw Distance."),
            _data.effectsPreset, LevelSelectRiverPresetLibrary.EffectsFolder, "Effects",
            () => CopyOfPreset(_data.effectsPreset), key: "World|effectsPreset");

        if (effects == _data.effectsPreset) return;

        Undo.RecordObject(_data, "Set Effects Preset");
        _data.effectsPreset = effects;
        MarkDirty();

        _data.ApplyAesthetics();
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
    }
}

#endif
