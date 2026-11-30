using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Freestanding Structure presets: a structure's shape, size, top (with the tower, turret or
/// outpost preset it wears), Occlusion and Fog Repeller, saved to put on other structures and
/// stood on lake islands by their placement points. Linked, as blobs are: a structure wearing one
/// takes it again whenever it is edited. Where a structure stands, its Turn, angel perch and
/// Texture Scale Override stay its own.
///
/// An island point stands its structure with every size of the preset multiplied by the point's
/// Scale (<see cref="LevelSelectDesignerData.DesignerStructure.islandPointScale"/>).
/// </summary>
public partial class LevelDesigner
{
    internal const string StructurePresetFolder        = "Assets/ScriptsData/DataScripts/FreestandingStructurePresets";
    private  const string DefaultStructurePresetName   = "Default FreestandingStructure";
    private  static string DefaultStructurePresetPath  => $"{StructurePresetFolder}/{DefaultStructurePresetName}.asset";

    /// <summary>
    /// The Default FreestandingStructure preset — what an island's Structure point with no preset
    /// stands. Made from the code's own defaults (a round column with a lollipop on top) the first
    /// time it is asked for with <paramref name="create"/>.
    /// </summary>
    internal static FreestandingStructurePreset DefaultFreestandingStructurePreset(bool create)
    {
        var preset = AssetDatabase.LoadAssetAtPath<FreestandingStructurePreset>(DefaultStructurePresetPath);
        if (preset != null || !create) return preset;

        LevelSelectRiverPresetLibrary.EnsureFolder(StructurePresetFolder);
        preset = CreateInstance<FreestandingStructurePreset>();
        preset.CopyFrom(new FreestandingStructureSettings());
        AssetDatabase.CreateAsset(preset, DefaultStructurePresetPath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[LevelSelectDesigner] Made {DefaultStructurePresetPath} — island Structure points with no preset stand it.");
        return preset;
    }

    /// <summary>The scale a structure wears its preset at: its island point's Scale, or 1 placed by hand.</summary>
    private static float StructurePresetScale(LevelSelectDesignerData.DesignerStructure s)
        => string.IsNullOrEmpty(s.islandId) ? 1f : Mathf.Max(0.01f, s.islandPointScale);

    /// <summary>
    /// Puts <paramref name="settings"/> on the structure, every size times <paramref name="scale"/>.
    /// The tower, turret and outpost are taken fresh from their own presets first, so an edit to
    /// one of those since this preset was saved still shows.
    /// </summary>
    private static void TakeStructureSettings(LevelSelectDesignerData.DesignerStructure s,
                                              FreestandingStructureSettings settings, float scale = 1f)
    {
        var st = (settings ?? new FreestandingStructureSettings()).Clone();
        if (st.towerPreset  != null) st.tower  = st.towerPreset.Build();
        if (st.turretPreset != null) st.turret = st.turretPreset.Build();
        if (st.outpost == null) st.outpost = new LevelSelectDesignerData.DesignerOutpost();
        if (st.outpost.preset != null) st.outpost.preset.ApplyTo(st.outpost);

        // The Outpost top's Power Warp tick is the structure's own, not the preset's: kept through the take.
        bool outpostWarp       = s.outpost != null && s.outpost.towerPowerWarpEffect;
        var  outpostWarpPreset = s.outpost?.towerPowerWarpPreset;
        st.Scaled(Mathf.Max(0.01f, scale)).ApplyTo(s);
        if (s.outpost != null)
        {
            s.outpost.towerPowerWarpEffect = outpostWarp;
            s.outpost.towerPowerWarpPreset = outpostWarpPreset;
        }
        SyncStructureOutpost(s);
    }

    /// <summary>
    /// The structure's preset row — the core preset row (pick, Edit, New). Picking one puts its
    /// settings on the structure. True when one was loaded.
    /// </summary>
    private bool DrawStructurePresetRow(LevelSelectDesignerData.DesignerStructure s)
        => DrawTowerPresetRow(s.structurePreset, FreestandingStructureSettings.Of(s),
                              p => s.structurePreset = p,
                              st => TakeStructureSettings(s, st, StructurePresetScale(s)),
                              StructurePresetFolder, "Structure Preset", "Freestanding Structure",
                              p => p.Build(), (p, st) => p.CopyFrom(st),
                              st => (st ?? new FreestandingStructureSettings()).Clone());

    /// <summary>
    /// A structure wearing a preset: only what stays with it — where it stands, its Turn, its
    /// perch and its Texture Scale Override. Everything else is the preset's, changed with Edit.
    /// </summary>
    private void DrawLinkedStructureFields(LevelSelectDesignerData.DesignerStructure s)
    {
        EditorGUILayout.LabelField($"Its settings come from {s.structurePreset.name} — Edit changes them, for every " +
                                   "structure using it.", EditorStyles.wordWrappedMiniLabel);

        EditorGUI.BeginChangeCheck();
        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where its centre stands on the map, in world X and Z."), s.positionXZ);
        float turn = EditorGUILayout.Slider(
            new GUIContent("Turn", "Which way it is turned, in degrees, clockwise seen from above."),
            s.turn, -180f, 180f);
        var perch = DrawPiecePerchBlock(s, s.perch);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Structure");
            s.positionXZ = at;
            s.turn       = turn;
            s.perch      = perch;
            MarkDirty();
            RebuildStructure(s);
        }

        // A lollipop's stone, kept with this structure — on its own top, or an outpost top's tower.
        bool outpost = HasOutpostTop(s);
        if (s.top == LevelSelectDesignerData.StructureTop.Lollipop ||
            (outpost && s.outpost.towerKind != LevelSelectDesignerData.TowerKind.Turret))
        {
            bool  texOn    = outpost ? s.outpost.towerTextureScaleOverride : s.towerTextureScaleOverride;
            float texScale = outpost ? s.outpost.towerTextureScale         : s.towerTextureScale;
            if (DrawTextureScaleOverrideField(ref texOn, ref texScale))
            {
                Undo.RecordObject(_data, "Edit Texture Scale Override");
                if (outpost) { s.outpost.towerTextureScaleOverride = texOn; s.outpost.towerTextureScale = texScale; }
                else         { s.towerTextureScaleOverride         = texOn; s.towerTextureScale         = texScale; }
                MarkDirty();
                ApplyTextureScaleOverrideLive(StructureObjectName(s.structureId), texOn, texScale);
            }
        }

        // The lollipop its preset puts on top: its Power Warp tick, kept with this structure.
        DrawPowerWarpList(s);
    }

    /// <summary>
    /// A Freestanding Structure preset's fields, for the Preset Editor: shape and size, Top and the
    /// preset that top wears (each the core preset row), Occlusion and Fog Repeller. Hands back an
    /// edited copy. <paramref name="key"/> names the preset being edited, so a New on one of its
    /// rows comes back to it.
    /// </summary>
    internal static FreestandingStructureSettings DrawFreestandingStructureSettingsFields(FreestandingStructureSettings source,
                                                                                          string key = "")
    {
        var s = (source ?? new FreestandingStructureSettings()).Clone();
        if (s.outpost == null) s.outpost = new LevelSelectDesignerData.DesignerOutpost();

        s.shape = (LevelSelectDesignerData.StructureShape)EditorGUILayout.Popup(
            new GUIContent("Shape", "A rectangular block, or a round column."), (int)s.shape, StructureShapeNames);
        if (s.shape == LevelSelectDesignerData.StructureShape.Block)
        {
            s.width = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("Width", "The block's size along its own x."), s.width));
            s.depth = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("Depth", "The block's size along its own z."), s.depth));
        }
        else
        {
            s.radius = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("Radius", "The round column's radius."), s.radius));
        }
        s.height = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Height", "How far its top stands above the ground under its centre."), s.height));

        EditorGUILayout.Space(2);
        s.top = (LevelSelectDesignerData.StructureTop)EditorGUILayout.Popup(
            new GUIContent("Top", "What stands on top: nothing, a lollipop tower, a turret, or an outpost — " +
                                  "walls round the top, with its columns and towers."),
            (int)s.top, StructureTopNames);

        if (s.top == LevelSelectDesignerData.StructureTop.Lollipop)
        {
            var tower  = s.tower;
            var picked = DrawPresetRow(
                new GUIContent("Tower Preset", "The lollipop tower on top. None: the tower saved with this preset."),
                s.towerPreset, LollipopPresetFolder, "Lollipop Tower",
                () => { var made = CreateInstance<LollipopTowerPreset>(); made.CopyFrom((tower ?? new LollipopTower()).Clone()); return made; },
                key: "StructureTop|tower|" + key);
            if (picked != s.towerPreset) { s.towerPreset = picked; if (picked != null) s.tower = picked.Build(); }
            s.towerScale = DrawLollipopScaleField(s.towerScale);
        }
        else if (s.top == LevelSelectDesignerData.StructureTop.Turret)
        {
            var turret = s.turret;
            var picked = DrawPresetRow(
                new GUIContent("Turret Preset", "The turret on top. None: the turret saved with this preset."),
                s.turretPreset, TurretPresetFolder, "Turret Tower",
                () => { var made = CreateInstance<TurretTowerPreset>(); made.CopyFrom((turret ?? new TurretTower()).Clone()); return made; },
                key: "StructureTop|turret|" + key);
            if (picked != s.turretPreset) { s.turretPreset = picked; if (picked != null) s.turret = picked.Build(); }
            s.towerScale = DrawLollipopScaleField(s.towerScale);
        }
        else if (s.top == LevelSelectDesignerData.StructureTop.Outpost)
        {
            var outpost = s.outpost;
            var picked  = DrawPresetRow(
                new GUIContent("Outpost Preset", "The outpost on top — its walls, columns and towers. Its size is " +
                                                 "always the structure's."),
                s.outpost.preset, OutpostPresetFolder, "Outpost",
                () => { var made = CreateInstance<InstallationOutpostPreset>(); made.CopyFrom(outpost); return made; },
                key: "StructureTop|outpost|" + key);
            if (picked != s.outpost.preset) { s.outpost.preset = picked; if (picked != null) picked.ApplyTo(s.outpost); }
            if (s.outpost.preset == null)
                EditorGUILayout.LabelField("No outpost preset — the outpost saved with this preset.",
                                           EditorStyles.wordWrappedMiniLabel);
        }

        EditorGUILayout.Space(2);
        OcclusionField(ref s.occlusion, ref s.occlusionStyle);

        s.fogRepel = FogRepelField(s.fogRepel);   // every placed piece's tick (DesignerCore)
        if (s.fogRepel)
        {
            EditorGUI.indentLevel++;
            s.fogRepelOverride = EditorGUILayout.Toggle(
                new GUIContent("Override Radius", "Push from the radius below instead of the structure's own size."),
                s.fogRepelOverride);
            using (new EditorGUI.DisabledScope(!s.fogRepelOverride))
                s.fogRepelRadius = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Radius", "The radius fog is held off from, around its centre."), s.fogRepelRadius));
            EditorGUI.indentLevel--;
        }
        return s;
    }

    /// <summary>A Freestanding Structure preset was just edited: every structure using it takes it again.</summary>
    private void TakeFreestandingStructurePreset(FreestandingStructurePreset preset,
                                                 Dictionary<object, System.Action> rebuilds)
    {
        if (preset == null || _data?.structures == null) return;

        foreach (var structure in _data.structures)
        {
            if (structure == null || structure.structurePreset != preset) continue;
            var s = structure;
            TakeStructureSettings(s, preset.Build(), StructurePresetScale(s));
            rebuilds[s] = () => RebuildStructure(s);
        }
    }
}

#endif
