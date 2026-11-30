using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — Complexity, under Procedural Generation: the side, ring and step
/// counts every generated piece is built with, the numbers each mesh builder used to have fixed
/// in its code (<see cref="GeneratedMeshComplexity"/>). Each designer keeps its own on its data
/// asset, in a field named <c>complexity</c>, and lists the kinds of piece it builds; only those
/// show.
///
/// ONE ROUTE for every kind:
///   edit a row (or Load a preset) → the kinds whose counts changed →
///   <see cref="RebuildAfterEdit"/> per kind (Rebuild Delay, Lock Generate) →
///   <see cref="RebuildComplexityKind"/> → the core's walls and pipes, then the designer's
///   <see cref="RebuildForComplexity"/> for everything else of that kind.
/// <see cref="ComplexityRows"/> is the one list of which count belongs to which kind. Rivers and
/// Landscape are drawn by the designer (their rows show values worked out from others), but
/// report their edits into the same route.
///
/// The builders read their counts from <see cref="GeneratedMeshComplexity.Current"/>, so the
/// designer hands its own over (<see cref="UseComplexity"/>) whenever it draws, generates or runs
/// a waiting rebuild.
///
/// Presets (<see cref="ComplexityPreset"/>) are kept only to come back to: the designer's counts
/// are never linked to one. The row is the tuners' Active Preset row: picking a preset (or Load)
/// copies its counts in; Save copies the counts out over it (only once it was Loaded, and after
/// asking); Save as New copies them to a new one. The row is remembered per world.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER GIVES
    // ─────────────────────────────────────────────

    /// <summary>The kinds of generated piece Complexity has counts for. Never reorder — the Changes list keeps them by name.</summary>
    [Flags]
    protected enum ComplexityKind
    {
        None            = 0,
        Walls           = 1 << 0,
        Pipes           = 1 << 1,
        LollipopTowers  = 1 << 2,
        TurretTowers    = 1 << 3,
        RoundStructures = 1 << 4,
        Outposts        = 1 << 5,
        NomKabarTrees   = 1 << 6,
        BlobStructures  = 1 << 7,
        ArenaWalls      = 1 << 8,
        Rivers          = 1 << 9,    // runs, pools, lakes, rim nodes, walkways, archways, portholes, water
        Landscape       = 1 << 10,
        SoulFishBowls   = 1 << 11,
        GatePuzzles     = 1 << 12,
        Lakes           = 1 << 13,   // the lake water's surface (the rest of a lake is cut to Rivers' Edge Length)
        LakeIslands     = 1 << 14,   // an island's ground grid and shoreline
    }

    /// <summary>The designer's counts — its data asset's <c>complexity</c> field. Null without data.</summary>
    protected abstract GeneratedMeshComplexity Complexity { get; }

    /// <summary>The kinds of piece this designer builds, whose counts Complexity shows.</summary>
    protected abstract ComplexityKind ComplexityKinds { get; }

    /// <summary>
    /// Rows of the designer's own drawn at the top of Complexity (Level Select's Rivers and
    /// Landscape). Returns the kinds whose counts were edited; the core rebuilds them like its own.
    /// </summary>
    protected virtual ComplexityKind DrawOwnComplexityRows() => ComplexityKind.None;

    /// <summary>
    /// Rebuilds the designer's pieces of <paramref name="kind"/> after its counts changed. True when
    /// that covers every piece built with them; false puts the kind on the Changes list for the full
    /// GENERATE. Walls and pipes are the core's own and rebuilt here first.
    /// </summary>
    protected virtual bool RebuildForComplexity(ComplexityKind kind)
        => kind == ComplexityKind.Walls || kind == ComplexityKind.Pipes;

    /// <summary>
    /// The designer's own values that Complexity shows but that live outside <c>complexity</c>
    /// (Level Select's Edge Length and Tile Subdivisions), into a preset being saved.
    /// </summary>
    protected virtual void SaveOwnComplexity(ComplexityPreset preset) { }

    /// <summary>The same values back out of a preset being loaded. Returns the kinds they changed.</summary>
    protected virtual ComplexityKind LoadOwnComplexity(ComplexityPreset preset) => ComplexityKind.None;

    // ─────────────────────────────────────────────
    // HANDING THE COUNTS TO THE BUILDERS
    // ─────────────────────────────────────────────

    private static readonly GeneratedMeshComplexity DefaultComplexity = new GeneratedMeshComplexity();

    /// <summary>Points the builders at this designer's counts (the defaults without data).</summary>
    protected void UseComplexity()
        => GeneratedMeshComplexity.Current = Complexity ?? DefaultComplexity;

    // ─────────────────────────────────────────────
    // THE CHANGES LIST
    // ─────────────────────────────────────────────

    /// <summary>A kind whose counts changed and that only the full GENERATE rebuilds. Its id is the kind's name.</summary>
    protected const string ComplexityHeldKind = "Complexity";

    private static string ComplexityKindLabel(string kind) => kind switch
    {
        nameof(ComplexityKind.LollipopTowers)  => "Lollipop Towers",
        nameof(ComplexityKind.TurretTowers)    => "Turret Towers",
        nameof(ComplexityKind.RoundStructures) => "Round Structures",
        nameof(ComplexityKind.NomKabarTrees)   => "NomKabar Trees",
        nameof(ComplexityKind.BlobStructures)  => "Blob Structures",
        nameof(ComplexityKind.ArenaWalls)      => "Arena Walls",
        nameof(ComplexityKind.SoulFishBowls)   => "Soul Fish Bowls",
        nameof(ComplexityKind.GatePuzzles)     => "Gate Puzzles",
        nameof(ComplexityKind.LakeIslands)     => "Lake Islands",
        _                                     => kind,
    };

    // ─────────────────────────────────────────────
    // WHICH COUNT BELONGS TO WHICH KIND
    // ─────────────────────────────────────────────

    // Every field of GeneratedMeshComplexity, under the kind it rebuilds. byDesigner: the designer
    // draws that kind's rows itself (DrawOwnComplexityRows); listed here so a preset Load still
    // knows which kinds it changed.
    private static readonly (ComplexityKind kind, bool byDesigner, (string field, string label)[] rows)[] ComplexityRows =
    {
        (ComplexityKind.Rivers, true, new[]
        {
            ("riverRingSpacing",                 "Ring Spacing Min"),
            ("riverRingSpacingMax",              "Ring Spacing Max"),
            ("riverRingSpacingDiversity",        "Ring Spacing Diversity"),
            ("riverNaturalRingSpacing",          "Natural Ring Spacing Min"),
            ("riverNaturalRingSpacingMax",       "Natural Ring Spacing Max"),
            ("riverNaturalRingSpacingDiversity", "Natural Ring Spacing Diversity"),
            ("riverRingBendAngle",               "Ring Bend Angle (°)"),
            ("riverFewestChannelColumns",        "Fewest Channel Columns"),
            ("riverFewestRimCornerSteps",        "Fewest Rim Corner Steps"),
            ("riverWaterSmoothStep",             "Smooth Step (along)"),
            ("riverPortholeSteps",               "Porthole Steps"),
            ("riverArchwaySteps",                "Archway Steps"),
            ("riverArchwayCornerSteps",          "Archway Corner Steps"),
            ("riverFewestPoolMiddleColumns",     "Fewest Pool Middle Columns"),
        }),
        (ComplexityKind.Landscape, true, new[]
        {
            ("landscapeEdgeSplit", "Edge Split"),
        }),
        (ComplexityKind.Lakes, true, new[]
        {
            ("lakeNaturalShorelineSpacing", "Shoreline Spacing"),
            ("lakeBankRingSpacing",         "Bank Ring Spacing"),
            ("lakeFloorPointSpacing",       "Floor Point Spacing"),
            ("lakeWaterCellSize",           "Water Cell Size"),
        }),
        (ComplexityKind.LakeIslands, false, new[]
        {
            ("lakeIslandGroundCellSize",   "Ground Cell Size"),
            ("lakeIslandShorelineSpacing", "Shoreline Spacing"),
            ("lakeIslandLowerCellSize",    "Lower Cell Size"),
        }),
        (ComplexityKind.Walls, false, new[]
        {
            ("wallCurveSteps",      "Curve Steps"),
            ("wallColumnSides",     "Column Sides"),
            ("wallArchSteps",       "Arch Steps"),
            ("wallPortholeSteps",   "Porthole Steps"),
            ("wallHoleSteps",       "Hole Steps"),
            ("wallHoleCornerSteps", "Hole Corner Steps"),
            ("wallHoleSpikeSteps",  "Hole Spike Steps"),
        }),
        (ComplexityKind.Pipes, false, new[]
        {
            ("pipeSides",      "Pipe Sides"),
            ("pipeStemSides",  "Stem Sides"),
            ("pipeBendSteps",  "Bend Steps"),
            ("pipeHubSides",   "Hub Sides"),
            ("pipeTaperSteps", "Taper Steps"),
            ("tankFlowSides",  "Tank Flow Sides"),
        }),
        (ComplexityKind.LollipopTowers, false, new[]
        {
            ("towerSides",             "Sides"),
            ("towerOrbRings",          "Orb Rings"),
            ("towerDoughnutSides",     "Doughnut Sides"),
            ("towerDoughnutTubeSides", "Doughnut Tube Sides"),
            ("towerBrokenOrbSides",    "Broken Orb Sides"),
            ("towerBrokenOrbRings",    "Broken Orb Rings"),
            ("towerHoleEdgeSteps",     "Hole Edge Steps"),
        }),
        (ComplexityKind.TurretTowers, false, new[]
        {
            ("turretNoseSides", "Nose Sides"),
        }),
        (ComplexityKind.RoundStructures, false, new[]
        {
            ("roundStructureSides", "Sides"),
        }),
        (ComplexityKind.Outposts, false, new[]
        {
            ("outpostColumnSides", "Column Sides"),
        }),
        (ComplexityKind.NomKabarTrees, false, new[]
        {
            ("treeSides",          "Sides"),
            ("treeArmSides",       "Arm Sides"),
            ("treeBellRings",      "Bell Rings"),
            ("treeHubRings",       "Hub Rings"),
            ("treeArmSteps",       "Arm Steps"),
            ("treeArmRingSpacing", "Arm Ring Spacing"),
            ("treeJoinRows",       "Join Rows"),
        }),
        (ComplexityKind.BlobStructures, false, new[]
        {
            ("blobCellScale",   "Cell Scale"),
            ("blobFewestCells", "Fewest Cells"),
            ("blobMostCells",   "Most Cells"),
        }),
        (ComplexityKind.SoulFishBowls, false, new[]
        {
            ("fishBowlSides",          "Sides"),
            ("fishBowlUndersideRings", "Underside Rings"),
            ("fishBowlBasinRings",     "Basin Rings"),
        }),
        (ComplexityKind.ArenaWalls, false, new[]
        {
            ("arenaWallSegments",            "Segments"),
            ("arenaArchwayFewestCrownSteps", "Archway Fewest Crown Steps"),
        }),
        (ComplexityKind.GatePuzzles, false, new[]
        {
            ("gatePuzzleCircleSides", "Circle Sides"),
            ("gatePuzzleRodSides",    "Rod Sides"),
        }),
    };

    // The order kinds rebuild in when several change at once: the rivers first, since outposts,
    // towers and the landscape stand on or are cut to them.
    private static readonly ComplexityKind[] ComplexityRebuildOrder =
    {
        ComplexityKind.Rivers, ComplexityKind.Lakes, ComplexityKind.LakeIslands, ComplexityKind.Landscape,
        ComplexityKind.Walls, ComplexityKind.Pipes,
        ComplexityKind.LollipopTowers, ComplexityKind.TurretTowers, ComplexityKind.RoundStructures,
        ComplexityKind.Outposts, ComplexityKind.NomKabarTrees, ComplexityKind.BlobStructures,
        ComplexityKind.SoulFishBowls, ComplexityKind.ArenaWalls, ComplexityKind.GatePuzzles,
    };

    private static FieldInfo ComplexityField(string field)
        => typeof(GeneratedMeshComplexity).GetField(field, BindingFlags.Public | BindingFlags.Instance);

    // ─────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────

    /// <summary>
    /// The Complexity section's contents — draw it in a fold out under Procedural Generation.
    ///
    /// Drawn as plain fields rather than through a SerializedObject: Level Select edits a
    /// HideAndDontSave workspace copy of its data, and a SerializedObject of that is read-only,
    /// so every field would show greyed out.
    /// </summary>
    protected void DrawComplexitySection()
    {
        var c = Complexity;
        if (DesignData == null || c == null) return;
        UseComplexity();

        var changed = DrawComplexityPresetRow(c);
        changed |= DrawOwnComplexityRows();

        var kinds = ComplexityKinds;
        foreach (var (kind, byDesigner, rows) in ComplexityRows)
        {
            if (byDesigner || (kinds & kind) == 0) continue;

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField(ComplexityKindLabel(kind.ToString()), EditorStyles.boldLabel);
            foreach (var (field, label) in rows)
                if (DrawComplexityField(c, field, label)) changed |= kind;
        }

        RebuildComplexityKinds(changed);
    }

    /// <summary>Sends every kind in <paramref name="changed"/> down the one route — after the Rebuild Delay, through Lock Generate.</summary>
    private void RebuildComplexityKinds(ComplexityKind changed)
    {
        changed &= ComplexityKinds;
        if (changed == ComplexityKind.None) return;

        MarkDirty();
        UseComplexity();
        foreach (var kind in ComplexityRebuildOrder)
        {
            if ((changed & kind) == 0) continue;
            var k = kind;
            RebuildAfterEdit("Complexity:" + k, () => RebuildComplexityKind(k));
        }
    }

    /// <summary>
    /// One count: its field on <see cref="GeneratedMeshComplexity"/>, with the tooltip and minimum
    /// written on it there. True when it was edited (recorded for undo and written).
    /// </summary>
    protected bool DrawComplexityField(GeneratedMeshComplexity c, string field, string label)
    {
        var info = ComplexityField(field);
        if (info == null) return false;

        var   tip     = info.GetCustomAttribute<TooltipAttribute>();
        var   min     = info.GetCustomAttribute<MinAttribute>();
        var   content = new GUIContent(label, tip != null ? tip.tooltip : null);
        float floor   = min != null ? min.min : 0f;

        EditorGUI.BeginChangeCheck();
        object value = info.FieldType == typeof(int)
            ? Mathf.Max((int)floor, EditorGUILayout.IntField(content, (int)info.GetValue(c)))
            : (object)Mathf.Max(floor, EditorGUILayout.FloatField(content, (float)info.GetValue(c)));
        if (!EditorGUI.EndChangeCheck()) return false;

        Undo.RecordObject(DesignData, "Edit Complexity");
        info.SetValue(c, value);
        return true;
    }

    /// <summary>Rebuilds every piece of a kind after its counts changed — or lists it for GENERATE.</summary>
    private void RebuildComplexityKind(ComplexityKind kind)
    {
        UseComplexity();

        if (kind == ComplexityKind.Walls && DesignerWalls != null)
            foreach (var wall in DesignerWalls.ToArray()) RebuildWall(wall);
        if (kind == ComplexityKind.Pipes && DesignerPipes != null)
            foreach (var pipe in DesignerPipes.ToArray()) RebuildPipe(pipe);

        if (!RebuildForComplexity(kind)) AddHeldChange(ComplexityHeldKind, kind.ToString());
        SceneView.RepaintAll();
    }

    // ─────────────────────────────────────────────
    // PRESETS — kept to come back to, never linked
    // ─────────────────────────────────────────────

    // The tuners' Active Preset row, from the same shared pieces: the folder's dropdown
    // (LevelSelectRiverPresetLibrary.DrawPicker), picking a preset Loads it, Load | Save | Save as
    // New, and the loaded-preset guard (TunerLoadedPreset: red row, Save held until the counts came
    // from the preset in the row). Which preset a world has in the row, and which one its counts
    // were last Loaded from, are kept in EditorPrefs against the data asset on disk — so the row
    // comes back as it was after a compile, reopening the designer or restarting Unity.

    internal const string ComplexityPresetFolder = "Assets/ScriptsData/DataScripts/ComplexityPresets";

    private const string ComplexityPresetPrefPrefix       = "DesignerCore_ComplexityPreset_";
    private const string ComplexityPresetLoadedPrefPrefix = "DesignerCore_ComplexityPresetLoaded_";

    // The preset in the row — which one Load reads and Save writes.
    [NonSerialized] private ComplexityPreset _complexityPresetPick;

    // The preset the counts were last Loaded from (or Saved / Saved as New to). Save is held until
    // it is the one in the row, so a preset picked but never loaded is not written over by mistake.
    [NonSerialized] private ComplexityPreset _complexityPresetLoaded;

    // The data asset (GUID) the two above were read back for; null = not read yet.
    [NonSerialized] private string _complexityPresetFor;

    private string ComplexityDataGuid
    {
        get
        {
            var asset = DesignDataAsset;
            return asset != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset)) : "";
        }
    }

    /// <summary>The Active Preset row: pick one (loads it), Load it again, Save to it, or Save as New. Returns the kinds a Load changed.</summary>
    private ComplexityKind DrawComplexityPresetRow(GeneratedMeshComplexity c)
    {
        RestoreComplexityPresetRow();
        var changed = ComplexityKind.None;

        var tint   = TunerLoadedPreset.TintRow(_complexityPresetPick, _complexityPresetLoaded);
        var picked = LevelSelectRiverPresetLibrary.DrawPicker(
            new GUIContent("Active Preset",
                "The Complexity presets kept in " + ComplexityPresetFolder + ". Picking one loads its " +
                "counts in and rebuilds what they change. Your counts stay your own — they are never " +
                "linked to the preset; Save writes them back to it."),
            _complexityPresetPick, ComplexityPresetFolder, GUILayout.MinWidth(0f));
        GUI.backgroundColor = tint;

        if (picked != _complexityPresetPick)
        {
            _complexityPresetPick = picked;
            if (picked != null) changed = LoadComplexityPreset(c, picked);
            else                RememberComplexityPresets();
        }

        using (var row = BeginPanelRow())
        {
            using (new EditorGUI.DisabledScope(_complexityPresetPick == null))
                if (row.Button(new GUIContent("Load", "Copies the preset's counts in again and rebuilds " +
                        "what they change."), EditorStyles.miniButton))
                    changed = LoadComplexityPreset(c, _complexityPresetPick);

            bool loaded = TunerLoadedPreset.IsLoaded(_complexityPresetPick, _complexityPresetLoaded);
            using (new EditorGUI.DisabledScope(!loaded))
                if (row.Button(new GUIContent("Save", loaded
                            ? "Writes the counts as they are now over the preset (asks first, listing every change)."
                            : "Load the preset first — Save only writes to the preset the counts came from."),
                        EditorStyles.miniButton))
                {
                    var preset = _complexityPresetPick;
                    EditorApplication.delayCall += () => { if (this != null) SaveComplexityPreset(Complexity, preset); };
                }

            // After this GUI pass, so the file panel never opens inside the section's layout.
            if (row.Button(new GUIContent("Save as New", "Saves the counts as they are now to a new preset."),
                    EditorStyles.miniButton))
                EditorApplication.delayCall += () => { if (this != null) SaveComplexityPresetAsNew(Complexity); };
        }

        TunerLoadedPreset.DrawNotLoaded(_complexityPresetPick, _complexityPresetLoaded);
        return changed;
    }

    // The row as this world left it — read back once per data asset (after a compile, reopening
    // the designer, restarting Unity, or switching data).
    private void RestoreComplexityPresetRow()
    {
        string guid = ComplexityDataGuid;
        if (guid == _complexityPresetFor) return;

        _complexityPresetFor    = guid;
        _complexityPresetPick   = ComplexityPresetFromPref(ComplexityPresetPrefPrefix, guid);
        _complexityPresetLoaded = ComplexityPresetFromPref(ComplexityPresetLoadedPrefPrefix, guid);
        var asset = DesignDataAsset;
        Debug.Log($"{DesignerLogTag} [ComplexityDbg] Complexity preset row read back for '{(asset != null ? asset.name : "no data")}': " +
                  $"preset {(_complexityPresetPick != null ? _complexityPresetPick.name : "none")}, loaded from " +
                  $"{(_complexityPresetLoaded != null ? _complexityPresetLoaded.name : "none")}.");
    }

    private static ComplexityPreset ComplexityPresetFromPref(string prefix, string dataGuid)
    {
        if (string.IsNullOrEmpty(dataGuid)) return null;
        string presetGuid = EditorPrefs.GetString(prefix + dataGuid, "");
        return string.IsNullOrEmpty(presetGuid)
            ? null
            : AssetDatabase.LoadAssetAtPath<ComplexityPreset>(AssetDatabase.GUIDToAssetPath(presetGuid));
    }

    // Keeps the row's preset and the one last loaded against the data asset on disk.
    private void RememberComplexityPresets()
    {
        string guid = ComplexityDataGuid;
        if (string.IsNullOrEmpty(guid)) return;
        _complexityPresetFor = guid;
        Remember(ComplexityPresetPrefPrefix + guid, _complexityPresetPick);
        Remember(ComplexityPresetLoadedPrefPrefix + guid, _complexityPresetLoaded);

        static void Remember(string key, ComplexityPreset preset)
        {
            string presetGuid = preset != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(preset)) : "";
            if (string.IsNullOrEmpty(presetGuid)) EditorPrefs.DeleteKey(key);
            else                                  EditorPrefs.SetString(key, presetGuid);
        }
    }

    private ComplexityKind LoadComplexityPreset(GeneratedMeshComplexity c, ComplexityPreset preset)
    {
        if (preset == null || preset.complexity == null) return ComplexityKind.None;
        Undo.RecordObject(DesignData, "Load Complexity Preset");

        // Which kinds it changes, from the one list of which count is whose.
        var changed = ComplexityKind.None;
        var lines   = new System.Text.StringBuilder();
        foreach (var (kind, _, rows) in ComplexityRows)
            foreach (var (field, _) in rows)
            {
                var info = ComplexityField(field);
                if (info == null) continue;
                object was = info.GetValue(c), now = info.GetValue(preset.complexity);
                if (Equals(was, now)) continue;
                changed |= kind;
                lines.Append($"\n  {kind}.{field}: {was} → {now}");
            }

        c.CopyFrom(preset.complexity);
        changed |= LoadOwnComplexity(preset);
        _complexityPresetPick   = preset;
        _complexityPresetLoaded = preset;
        RememberComplexityPresets();
        GUI.FocusControl(null);   // a count field being typed in shows the loaded value, not the typed one
        Debug.Log($"[Designer] [ComplexityDbg] Loaded Complexity preset '{preset.name}': rebuilding {changed}." +
                  (lines.Length > 0 ? lines.ToString() : "\n  (no counts differed)"));
        return changed;
    }

    /// <summary>
    /// Save: the counts as they are now written over <paramref name="preset"/> — the tuners' Save,
    /// asking first with every setting it will change ("on disk → designer").
    /// </summary>
    private void SaveComplexityPreset(GeneratedMeshComplexity c, ComplexityPreset preset)
    {
        if (preset == null || c == null) return;

        void Write(ComplexityPreset p)
        {
            p.complexity.CopyFrom(c);
            SaveOwnComplexity(p);
        }

        if (!EditorUtility.DisplayDialog("Save Complexity Preset",
                $"Overwrite '{preset.name}' with the designer's current Complexity counts?\n\n" +
                TunerSaveChanges.Describe(preset, Write),
                "Save", "Cancel"))
            return;

        Undo.RecordObject(preset, "Save Complexity Preset");
        Write(preset);
        EditorUtility.SetDirty(preset);
        AssetDatabase.SaveAssetIfDirty(preset);
        _complexityPresetLoaded = preset;
        RememberComplexityPresets();
        Debug.Log($"[Designer] Saved Complexity to '{preset.name}' ({AssetDatabase.GetAssetPath(preset)}).");
    }

    private void SaveComplexityPresetAsNew(GeneratedMeshComplexity c)
    {
        if (c == null) return;
        string path = EditorUtility.SaveFilePanelInProject("Save Complexity Preset", "Complexity", "asset",
                                                           "Save the Complexity counts to a new preset.",
                                                           LevelSelectRiverPresetLibrary.EnsureFolder(ComplexityPresetFolder));
        if (string.IsNullOrEmpty(path)) return;

        var preset = ScriptableObject.CreateInstance<ComplexityPreset>();
        preset.complexity.CopyFrom(c);
        SaveOwnComplexity(preset);
        AssetDatabase.CreateAsset(preset, path);
        AssetDatabase.SaveAssets();
        _complexityPresetPick   = preset;
        _complexityPresetLoaded = preset;
        RememberComplexityPresets();
        Repaint();
        Debug.Log($"[Designer] Saved Complexity preset at {path}");
    }
}

#endif
