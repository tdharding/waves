using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The Preset Editor's Boat Design page: every size of the procedural boat and how finely it is
/// built, with the boat shown on its own (<see cref="BoatDesignStage"/>) while the preset is open.
/// The boat on its own always shows the copy edited here; the scene's boat takes it while Apply
/// Live is on, as every placed thing does.
/// </summary>
public partial class LevelSelectPresetEditorWindow
{
    static FieldInfo[] s_boatDesignFields;

    private void DrawBoatDesign(BoatDesignPreset p)
    {
        p.design ??= new BoatDesign();

        EditorGUILayout.LabelField("The boat is built from these. The boat on its own shows every edit straight away; " +
                                   "the boat in your scene takes them while Apply Live is on.",
                                   EditorStyles.wordWrappedMiniLabel);
        if (!BoatDesignStage.IsShowing(_preset as BoatDesignPreset)
            && GUILayout.Button(new GUIContent("Show Boat Alone",
                   "Open the boat on its own in the Scene view, built from the values here. " +
                   "The breadcrumb at the top of the Scene view goes back to your scene.")))
            EditorApplication.delayCall += ShowBoatAlone;
        EditorGUILayout.Space(2);

        // Plain fields, not a SerializedObject: the copy is HideAndDontSave, whose NotEditable flag
        // greys every PropertyField out. Headers, tooltips and the least each takes come off the
        // fields themselves.
        s_boatDesignFields ??= typeof(BoatDesign).GetFields(BindingFlags.Public | BindingFlags.Instance);
        foreach (var field in s_boatDesignFields)
        {
            if (field.FieldType != typeof(float) && field.FieldType != typeof(int) &&
                field.FieldType != typeof(StoneFaceKind) && field.FieldType != typeof(BoatTop) &&
                field.FieldType != typeof(Material) && field.FieldType != typeof(SoulFishPreset) &&
                field.FieldType != typeof(BoatMaterialPreset) &&
                field.FieldType != typeof(SoulData)) continue;
            if (Attribute.IsDefined(field, typeof(HideInInspector))) continue;

            var header = (HeaderAttribute)Attribute.GetCustomAttribute(field, typeof(HeaderAttribute));
            var tip    = (TooltipAttribute)Attribute.GetCustomAttribute(field, typeof(TooltipAttribute));
            var least  = (MinAttribute)Attribute.GetCustomAttribute(field, typeof(MinAttribute));
            if (header != null)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField(header.header, EditorStyles.boldLabel);
            }

            var label = new GUIContent(ObjectNames.NicifyVariableName(field.Name), tip?.tooltip);
            EditorGUI.BeginChangeCheck();
            object value;
            if (field.FieldType == typeof(StoneFaceKind))
            {
                value = BoatStonePopup(label, (StoneFaceKind)field.GetValue(p.design));
            }
            else if (field.FieldType == typeof(BoatTop))
            {
                value = EditorGUILayout.EnumPopup(label, (BoatTop)field.GetValue(p.design));
            }
            else if (field.FieldType == typeof(SoulFishPreset))
            {
                // The core preset row: Edit opens the Soul Fish Material Tuner on it, New copies it.
                var current = (SoulFishPreset)field.GetValue(p.design);
                value = DesignerCore.DrawPresetRow(label, current, SoulFishPreset.AssetFolder, "Soul Fish",
                                                   () => DesignerCore.CopyOfPreset(current),
                                                   key: "BoatDesign|" + field.Name);
            }
            else if (field.FieldType == typeof(BoatMaterialPreset))
            {
                // The core preset row: Edit opens the Boat Material Tuner on it. New copies it — or, with
                // none in the slot yet, starts from the stone type the boat wears now (its Boat Stone Type).
                var current = (BoatMaterialPreset)field.GetValue(p.design);
                var design  = p.design;
                value = DesignerCore.DrawPresetRow(label, current, BoatMaterialPreset.AssetFolder, "Boat Material",
                                                   () => NewBoatMaterial(current, design),
                                                   key: "BoatDesign|" + field.Name);
            }
            else if (field.FieldType == typeof(SoulData))
            {
                // Claimed in this preset's name the moment it is picked, as a pool's slot does.
                value = SoulClaim.Slot(new GUIContent("Soul", tip?.tooltip), (SoulData)field.GetValue(p.design),
                                       "boatdesign:" + (_preset != null ? _preset.name : p.name));
            }
            else if (field.FieldType == typeof(Material))
            {
                value = EditorGUILayout.ObjectField(label, (Material)field.GetValue(p.design), typeof(Material), false);
            }
            else if (field.FieldType == typeof(float))
            {
                float v = EditorGUILayout.FloatField(label, (float)field.GetValue(p.design));
                value = least != null ? Mathf.Max(least.min, v) : v;
            }
            else
            {
                int v = EditorGUILayout.IntField(label, (int)field.GetValue(p.design));
                value = least != null ? Mathf.Max(Mathf.CeilToInt(least.min), v) : v;
            }
            if (EditorGUI.EndChangeCheck())
            {
                var design = p.design;
                var edited = field;
                Commit("Edit Boat Design Preset", () => edited.SetValue(design, value));
            }
        }
    }

    // A dropdown of the stone types this world's NomKabar structure preset holds — Stone A, B, C,
    // D and any added after. A stone since removed says so, and draws as A until another is picked.
    private static StoneFaceKind BoatStonePopup(GUIContent label, StoneFaceKind current)
    {
        var world    = TunerMaterialLinks.WorldData();
        var settings = world != null && world.structurePreset != null ? world.structurePreset.runShading : null;
        settings?.EnsureStoneTypes();
        int count = Mathf.Max(settings != null ? settings.stoneTypes.Count : 0, RiverRunShadingSettings.FixedStoneTypes);

        int  value   = (int)current;
        bool missing = value < 1 || value > count;
        var  labels  = new GUIContent[count + (missing ? 1 : 0)];
        for (int i = 0; i < count; i++)
            labels[i] = new GUIContent("Stone " + RiverRunShadingSettings.StoneLetter(i));
        if (missing)
            labels[count] = new GUIContent(value < 1
                ? "Auto (not allowed here)"
                : "Stone " + RiverRunShadingSettings.StoneLetter(value - 1) + " (removed — draws as A)");

        int index  = missing ? count : value - 1;
        int picked = EditorGUILayout.Popup(label, index, labels);
        return picked == index ? current : (StoneFaceKind)(picked + 1);
    }

    // New on the Boat Material Preset row: a copy of the one in the slot, or a fresh one whose stone
    // starts as the boat's Boat Stone Type in the world's NomKabar structure preset.
    private static BoatMaterialPreset NewBoatMaterial(BoatMaterialPreset current, BoatDesign design)
    {
        if (current != null) return DesignerCore.CopyOfPreset(current);

        var made  = ScriptableObject.CreateInstance<BoatMaterialPreset>();
        var world = TunerMaterialLinks.WorldData();
        made.TakeStoneFrom(design, world != null && world.structurePreset != null ? world.structurePreset.runShading : null);
        return made;
    }

    // Opens the boat on its own, built from the copy edited here.
    private void ShowBoatAlone()
    {
        if (_closed || _preset is not BoatDesignPreset preset || !EnsureWorking()) return;
        if (BoatDesignStage.Open(preset, _working as BoatDesignPreset) == null)
            Debug.Log($"[PresetEditor] The boat for '{preset.name}' couldn't be shown on its own — the Scene view " +
                      "didn't leave the stage it is on.");
    }

    // The boat on its own takes the copy as it now is.
    private void RefreshBoatAlone()
    {
        if (_preset is BoatDesignPreset preset) BoatDesignStage.Refresh(preset);
    }
}
