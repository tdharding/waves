using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// THE preset row — the one route every preset slot takes, in both designers and in the Preset
/// Editor's own fields:
///
///   [ Label ▾ dropdown of the kind's folder ] [Edit] [New]
///
/// • The dropdown picks which preset the slot wears; the caller loads it.
/// • Edit opens the preset wherever its kind is edited (<see cref="PresetEditing"/> — the Preset
///   Editor, or the kind's own tuner). Every place wearing it changes with it.
/// • New makes a preset from what the slot shows now (the caller's snapshot: a placement's
///   settings, or a copy of the preset in the slot), saves it in the kind's folder, puts it in the
///   slot and opens it where it is edited.
///
/// Every edit window it opens follows the tuner conventions — a working copy, Apply Live, Load /
/// Save / Save as New, the save reminder and the close prompt — so the path is the same end to end
/// whichever window it is.
/// </summary>
public abstract partial class DesignerCore
{
    // Presets New made for a row with no onCreated, handed back as that row's pick on a later pass.
    static readonly Dictionary<string, ScriptableObject> s_presetRowMade = new Dictionary<string, ScriptableObject>();

    /// <summary>
    /// True while this designer is drawing a preset's page for the Preset Editor (a Rim Node
    /// preset): the fields are drawn onto the Preset Editor's copy, so the rows leave the map's
    /// data alone — no Undo on it, no MarkDirty, nothing put on what is built — and leave out what
    /// stays with each placed one (posters, the gate a puzzle opens).
    /// </summary>
    protected bool DrawingPresetPage { get; set; }

    /// <summary>
    /// Draws the preset row and returns whichever preset the dropdown now shows (the caller loads
    /// it when it differs from <paramref name="current"/>).
    /// <para><paramref name="makeFromCurrent"/> is called on the New click, so it captures the
    /// settings as they are; the file panel opens after this GUI pass.</para>
    /// <para><paramref name="onCreated"/> puts the new preset in the slot. Leave it null and pass a
    /// <paramref name="key"/> unique to this row instead, and the new preset comes back from this
    /// call on a later pass as if it had been picked from the dropdown — for rows drawn where the
    /// slot can't be written from outside the GUI pass.</para>
    /// <para><paramref name="edit"/> opens it somewhere particular (a spike's own stage); null goes
    /// through <see cref="PresetEditing.Open"/>.</para>
    /// </summary>
    public static T DrawPresetRow<T>(GUIContent label, T current, string folder, string what,
                                     Func<T> makeFromCurrent, Action<T> onCreated = null,
                                     Action<T> edit = null, string key = null)
        where T : ScriptableObject
    {
        // A New this row asked for last time: it comes back as the pick (the row is still drawn, so
        // this pass lays out the same as the next).
        T arrived = null;
        if (onCreated == null && key != null && s_presetRowMade.TryGetValue(key, out var waiting))
        {
            s_presetRowMade.Remove(key);
            arrived = waiting as T;
        }

        T picked;
        using (new EditorGUILayout.HorizontalScope())
        {
            picked = LevelSelectRiverPresetLibrary.DrawPicker(label, current, folder, GUILayout.MinWidth(0f));

            using (new EditorGUI.DisabledScope(current == null || (edit == null && !PresetEditing.CanEdit(current))))
                if (GUILayout.Button(new GUIContent("Edit", $"Open this {what.ToLowerInvariant()} preset {PresetEditing.WhereEdited(typeof(T))} — " +
                                                            "every place using it changes with it."),
                                     EditorStyles.miniButtonLeft, GUILayout.Width(38f)))
                {
                    var open = current;
                    // After this GUI pass: a tuner may ask about unsaved changes first.
                    EditorApplication.delayCall += () =>
                    {
                        if (open == null) return;
                        if (edit != null) edit(open);
                        else              PresetEditing.Open(open);
                    };
                }

            if (GUILayout.Button(new GUIContent("New", $"Save what this shows now as a new {what.ToLowerInvariant()} " +
                                                       "preset, use it here, and open it to edit."),
                                 EditorStyles.miniButtonRight, GUILayout.Width(38f)))
            {
                var made = makeFromCurrent != null ? makeFromCurrent() : ScriptableObject.CreateInstance<T>();
                if (made != null)
                {
                    made.hideFlags = HideFlags.None;
                    // Opened after this GUI pass, so the file panel never lands inside a change check.
                    EditorApplication.delayCall += () => SaveNewPreset(made, folder, what, onCreated, edit, key);
                }
            }
        }

        if (arrived != null)
        {
            GUI.changed = true;
            return arrived;
        }
        return picked;
    }

    // New's second half: the file panel, the asset, the slot, and the window it is edited in.
    static void SaveNewPreset<T>(T made, string folder, string what, Action<T> onCreated, Action<T> edit, string key)
        where T : ScriptableObject
    {
        string assetPath = EditorUtility.SaveFilePanelInProject(
            $"New {what} Preset", $"New{what.Replace(" ", "")}Preset", "asset", "Choose save location",
            LevelSelectRiverPresetLibrary.EnsureFolder(folder));
        if (string.IsNullOrEmpty(assetPath))
        {
            UnityEngine.Object.DestroyImmediate(made);
            return;
        }

        made.name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        AssetDatabase.CreateAsset(made, assetPath);
        PresetEditing.MadeAsNew(made);
        AssetDatabase.SaveAssets();
        Debug.Log($"[PresetRow] New {what} preset at {assetPath}");

        if (onCreated != null) onCreated(made);
        else if (key != null)
        {
            s_presetRowMade[key] = made;
            UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        }

        if (edit != null) edit(made);
        else              PresetEditing.Open(made);
    }

    /// <summary>
    /// A New snapshot that is simply a copy of the preset in the slot — or a fresh one of the kind
    /// when the slot is empty. For kinds whose slot holds nothing but the preset.
    /// </summary>
    public static T CopyOfPreset<T>(T current) where T : ScriptableObject
    {
        if (current == null) return ScriptableObject.CreateInstance<T>();
        var copy = UnityEngine.Object.Instantiate(current);
        copy.hideFlags = HideFlags.None;
        return copy;
    }
}

/// <summary>
/// Where each kind of preset is edited — the one list the preset row's Edit (and New's opening)
/// goes through. A kind with its own tuner opens that tuner on the preset; every other kind opens
/// in the Preset Editor. A new kind of preset gets a line here, or a page in the Preset Editor.
/// </summary>
public static class PresetEditing
{
    // The kinds with a window of their own, each opened on the preset (loading it, and asking
    // first if the window holds unsaved changes to another).
    static readonly Dictionary<Type, (string where, Action<ScriptableObject> open)> s_tuners =
        new Dictionary<Type, (string, Action<ScriptableObject>)>
        {
            [typeof(LevelSelectRiverWaterPreset)]     = ("in the Level Select River Tuner",
                                                         p => LevelSelectRiverTuner.Open((LevelSelectRiverWaterPreset)p)),
            [typeof(LevelSelectRiverStructurePreset)] = ("in the NomKabar Structure Material Tuner",
                                                         p => NomKabarStructureMaterialTuner.Open((LevelSelectRiverStructurePreset)p)),
            [typeof(LevelSelectLandscapePreset)]      = ("in the Level Select Landscape Tuner",
                                                         p => LevelSelectLandscapeTuner.Open((LevelSelectLandscapePreset)p)),
            [typeof(LandscapeMapsPreset)]             = ("in the Landscape Maps Tuner",
                                                         p => LandscapeMapsTuner.Open((LandscapeMapsPreset)p)),
            [typeof(SkyboxPreset)]                    = ("in the Skybox Generator",
                                                         p => SkyboxGeneratorWindow.Open((SkyboxPreset)p)),
            [typeof(LevelSelectLightingPreset)]       = ("in the Level Select Lighting tuner",
                                                         p => LevelSelectLightingWindow.Open((LevelSelectLightingPreset)p)),
            [typeof(WavePreset)]                      = ("in the Wave Effects Tuner",
                                                         p => WaveEffectsLiveTuner.Open((WavePreset)p)),
            [typeof(DoorwayPreset)]                   = ("in the Doorway Tuner",
                                                         p => DoorwayTuner.Open((DoorwayPreset)p)),
            [typeof(GatePuzzlePreset)]                = ("in the Gate Puzzle Tuner",
                                                         p => GatePuzzleTuner.Open((GatePuzzlePreset)p)),
            // Never in play: loading a preset there puts its cameras back in the scene.
            [typeof(CameraSequencePreset)]            = ("in the Camera Sequence storyboard",
                                                         p =>
                                                         {
                                                             if (Application.isPlaying)
                                                                 Debug.Log("[PresetRow] Camera Sequence presets open out of play only.");
                                                             else
                                                                 CameraSequenceWindow.OpenPresetFromDesigner((CameraSequencePreset)p);
                                                         }),
            [typeof(SpikeShapePreset)]                = ("in the Spike Studio",
                                                         p => SpikeStudio.OpenPreset((SpikeShapePreset)p)),
            [typeof(AngelCameraPreset)]               = ("in the Angel Camera Tuner",
                                                         p => AngelCameraTuner.Open((AngelCameraPreset)p)),
            [typeof(RendererPreset)]                  = ("in the Renderer Tuner",
                                                         p => RendererTuner.Open((RendererPreset)p)),
            [typeof(LevelSelectBoatControlPreset)]    = ("in the Boat Control Tuner",
                                                         p => LevelSelectBoatControlTuner.Open((LevelSelectBoatControlPreset)p)),
            [typeof(LevelSelectSonarPreset)]          = ("in the Sonar Tuner",
                                                         p => LevelSelectSonarTuner.Open((LevelSelectSonarPreset)p)),
            [typeof(FogMap)]                          = ("in the Fog Map window",
                                                         p => FogMapWindow.Open((FogMap)p)),
            [typeof(SoulFishPreset)]                  = ("in the Soul Fish Material Tuner",
                                                         p => SoulFishMaterialTuner.Open((SoulFishPreset)p)),
            [typeof(BoatMaterialPreset)]              = ("in the Boat Material Tuner",
                                                         p => BoatMaterialTuner.Open((BoatMaterialPreset)p)),
        };

    /// <summary>True when some window edits presets of this kind.</summary>
    public static bool CanEdit(ScriptableObject preset)
        => preset != null && (s_tuners.ContainsKey(preset.GetType()) || LevelSelectPresetEditorWindow.Edits(preset));

    /// <summary>"in the Doorway Tuner", "in the Preset Editor" — for tooltips.</summary>
    public static string WhereEdited(Type kind)
        => kind != null && s_tuners.TryGetValue(kind, out var t) ? t.where : "in the Preset Editor";

    /// <summary>Opens <paramref name="preset"/> wherever its kind is edited.</summary>
    public static void Open(ScriptableObject preset)
    {
        if (preset == null) return;
        if (s_tuners.TryGetValue(preset.GetType(), out var t)) t.open(preset);
        else if (LevelSelectPresetEditorWindow.Edits(preset)) LevelSelectPresetEditorWindow.Open(preset);
        else Debug.LogWarning($"[PresetRow] Nothing edits a {preset.GetType().Name} yet — '{preset.name}' not opened.");
    }

    /// <summary>
    /// Before a window is switched onto another preset from outside: when it holds unsaved changes
    /// to the one it has, Save / Cancel / Don't Save. True when it may switch. Reads the unsaved
    /// mark every tuner keeps through its <see cref="TunerUnsavedReminder"/>; Save is the window's
    /// own close-prompt Save.
    /// </summary>
    public static bool ConfirmLeave(EditorWindow window)
    {
        if (window == null || !window.hasUnsavedChanges) return true;

        int pick = EditorUtility.DisplayDialogComplex(window.titleContent.text,
            window.saveChangesMessage + "\n\nIt is being opened on another preset.",
            "Save", "Cancel", "Don't Save");
        if (pick == 1) return false;
        if (pick == 0) window.SaveChanges();
        return true;
    }

    /// <summary>
    /// A preset New just wrote to disk as a copy of another: anything it carries that must be its
    /// own (the sky's material) is made fresh, so editing the copy never reaches the original.
    /// </summary>
    internal static void MadeAsNew(ScriptableObject made)
    {
        if (made is SkyboxPreset sky)
        {
            // The copy pointed at the original's sub-assets; the builder makes and keeps its own.
            sky.material         = null;
            sky.gradientTexture  = null;
            sky.cloudDataTexture = null;
            sky.cloudAtlas       = null;
            sky.cloudAtlasKey    = null;
            SkyboxPresetBuilder.Save(sky);
        }
    }
}

#endif
