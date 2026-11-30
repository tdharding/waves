using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// What this designer gives the shared Complexity section (DesignerCore/ComplexityCoreModule.cs):
/// its counts, the kinds of piece it builds, the Rivers and Landscape rows at the top, and how
/// each kind is rebuilt when its counts change. Every edit goes down the core's one route
/// (RebuildComplexityKinds → RebuildForComplexity below).
/// </summary>
public partial class LevelDesigner
{
    protected override GeneratedMeshComplexity Complexity => _data != null ? _data.complexity : null;

    protected override ComplexityKind ComplexityKinds =>
        ComplexityKind.Rivers         | ComplexityKind.Lakes           | ComplexityKind.LakeIslands     |
        ComplexityKind.Landscape      |
        ComplexityKind.Walls          | ComplexityKind.Pipes           | ComplexityKind.LollipopTowers |
        ComplexityKind.TurretTowers   | ComplexityKind.RoundStructures | ComplexityKind.Outposts       |
        ComplexityKind.NomKabarTrees  | ComplexityKind.BlobStructures  | ComplexityKind.ArenaWalls     |
        ComplexityKind.SoulFishBowls  | ComplexityKind.GatePuzzles;

    protected override void SaveOwnComplexity(ComplexityPreset preset)
    {
        preset.hasLevelSelectRows        = true;
        preset.edgeLength                = _data.splineInstantiateSpacing;
        preset.landscapeTileSubdivisions = _data.landscapeTileSubdivisions;
    }

    protected override ComplexityKind LoadOwnComplexity(ComplexityPreset preset)
    {
        if (!preset.hasLevelSelectRows) return ComplexityKind.None;
        var changed = ComplexityKind.None;
        float edge = Mathf.Max(0.01f, preset.edgeLength);
        if (!Mathf.Approximately(edge, _data.splineInstantiateSpacing))
        {
            Debug.Log($"[Level Select Designer] [ComplexityDbg] Preset '{preset.name}': Edge Length " +
                      $"{_data.splineInstantiateSpacing} → {edge}");
            _data.splineInstantiateSpacing = edge;
            changed |= ComplexityKind.Rivers;
        }
        if (preset.landscapeTileSubdivisions != _data.landscapeTileSubdivisions)
        {
            Debug.Log($"[Level Select Designer] [ComplexityDbg] Preset '{preset.name}': Tile Subdivisions " +
                      $"{_data.landscapeTileSubdivisions} → {preset.landscapeTileSubdivisions}");
            _data.landscapeTileSubdivisions = Mathf.Clamp(preset.landscapeTileSubdivisions, 1, 100);
            changed |= ComplexityKind.Landscape;
        }
        return changed;
    }

    /// <summary>
    /// The rivers' own counts. Edge Length is the old Detail (splineInstantiateSpacing): now only
    /// the size across, and what pools, lakes and the rest are cut to — the rings along a run have
    /// their own Ring Spacing. The water is a flat ribbon riding the run's rings, so its one
    /// number of its own is Smooth Step.
    /// </summary>
    protected override ComplexityKind DrawOwnComplexityRows()
    {
        var  c       = _data.complexity;
        bool changed = false;

        // ── Both kinds of run ──
        EditorGUILayout.LabelField("River Runs (structural + natural)", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float edge = EditorGUILayout.FloatField(
            new GUIContent("Edge Length (across)",
                "The target length of an edge across a run's section: its channel floor, walls, rim " +
                "and rim corners are each cut into as many pieces as fit. Pools and their water, " +
                "lakes, walkways, rim nodes, archways and doors are cut to it too. An edge length, " +
                "so SMALLER is finer and heavier."),
            _data.splineInstantiateSpacing);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Edge Length");
            _data.splineInstantiateSpacing = Mathf.Max(0.01f, edge);
            changed = true;
        } 

        changed |= DrawComplexityField(c, "riverFewestChannelColumns", "Fewest Channel Columns");
        changed |= DrawComplexityField(c, "riverRingBendAngle", "Ring Bend Angle (°)");

        // ── Structural (stone) runs: their own ring spacing ──
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Structural River Runs", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float ring = EditorGUILayout.FloatField(
            new GUIContent("Ring Spacing Min (along)",
                "Structural runs: how close the rings along a run stand in the tightest bends — the " +
                "stone, and the water riding on them. Follows Edge Length until it is changed here. " +
                "SMALLER is finer."),
            c.RiverRingSpacing(MeshEdge));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Ring Spacing");
            c.riverRingSpacing = Mathf.Max(0.01f, ring);
            changed = true;
        }
        EditorGUI.BeginChangeCheck();
        float ringMax = EditorGUILayout.FloatField(
            new GUIContent("Ring Spacing Max (along)",
                "Structural runs: how far apart the rings may spread on a straight. Bends pull them " +
                "back in towards Min (Ring Bend Angle). The same as Min until changed here."),
            c.RiverRingSpacingMax(MeshEdge));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Ring Spacing Max");
            c.riverRingSpacingMax = Mathf.Max(c.RiverRingSpacing(MeshEdge), ringMax);
            changed = true;
        }
        changed |= DrawDiversitySlider(c, false);

        // ── Natural runs: their own ring spacing and corners ──
        // Their shape (Rim Rounding, Outer Flare, Bank Noise) is per path, in Path Properties.
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Natural River Runs", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float naturalRing = EditorGUILayout.FloatField(
            new GUIContent("Ring Spacing Min (along)",
                "Natural runs: how close the rings along a run stand in the tightest bends — the " +
                "bank, and the water riding on them. Until changed here it is 1.25× the structural " +
                "Ring Spacing Min. SMALLER is finer."),
            c.RiverNaturalRingSpacing(MeshEdge));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Natural Ring Spacing");
            c.riverNaturalRingSpacing = Mathf.Max(0.01f, naturalRing);
            changed = true;
        }
        EditorGUI.BeginChangeCheck();
        float naturalRingMax = EditorGUILayout.FloatField(
            new GUIContent("Ring Spacing Max (along)",
                "Natural runs: how far apart the rings may spread on a straight. Bends pull them back " +
                "in towards Min (Ring Bend Angle). Until changed here it is 1.25× the structural " +
                "Ring Spacing Max."),
            c.RiverNaturalRingSpacingMax(MeshEdge));
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Natural Ring Spacing Max");
            c.riverNaturalRingSpacingMax = Mathf.Max(c.RiverNaturalRingSpacing(MeshEdge), naturalRingMax);
            changed = true;
        }
        changed |= DrawDiversitySlider(c, true);
        changed |= DrawComplexityField(c, "riverFewestRimCornerSteps", "Fewest Rim Corner Steps");

        // ── The water in them ──
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("River Water", EditorStyles.boldLabel);
        changed |= DrawComplexityField(c, "riverWaterSmoothStep", "Smooth Step (along)");

        // ── Pieces cut into or standing on the runs ──
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Portholes, Archways and Pools", EditorStyles.boldLabel);
        changed |= DrawComplexityField(c, "riverPortholeSteps",           "Porthole Steps");
        changed |= DrawComplexityField(c, "riverArchwaySteps",            "Archway Steps");
        changed |= DrawComplexityField(c, "riverArchwayCornerSteps",      "Archway Corner Steps");
        changed |= DrawComplexityField(c, "riverFewestPoolMiddleColumns", "Fewest Pool Middle Columns");

        var kinds = changed ? ComplexityKind.Rivers : ComplexityKind.None;
        if (DrawLandscapeComplexityRows()) kinds |= ComplexityKind.Landscape;
        if (DrawLakeComplexityRows())      kinds |= ComplexityKind.Lakes;
        return kinds;
    }

    /// <summary>
    /// The lakes' spacings, each showing the number in use (never 0): BIGGER is lighter. A row
    /// not yet edited shows what it follows from Edge Length; editing it writes the number.
    /// </summary>
    private bool DrawLakeComplexityRows()
    {
        var c = _data.complexity;
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Lakes", EditorStyles.boldLabel);

        bool changed = false;
        changed |= LakeSpacingRow("Shoreline Spacing", "lakeNaturalShorelineSpacing", c.LakeShorelineSpacing(MeshEdge),
            v => c.lakeNaturalShorelineSpacing = v);
        changed |= LakeSpacingRow("Bank Ring Spacing", "lakeBankRingSpacing", c.LakeBankRingSpacing(MeshEdge),
            v => c.lakeBankRingSpacing = v);
        changed |= LakeSpacingRow("Floor Point Spacing", "lakeFloorPointSpacing", c.LakeFloorPointSpacing(MeshEdge),
            v => c.lakeFloorPointSpacing = v);
        changed |= LakeSpacingRow("Water Cell Size", "lakeWaterCellSize", c.LakeWaterCellShown(MeshEdge),
            v => c.lakeWaterCellSize = v);
        return changed;
    }

    private bool LakeSpacingRow(string label, string field, float shown, System.Action<float> write)
    {
        var info = typeof(GeneratedMeshComplexity).GetField(field);
        var tip  = info?.GetCustomAttributes(typeof(TooltipAttribute), false);
        string tooltip = tip != null && tip.Length > 0 ? ((TooltipAttribute)tip[0]).tooltip : null;

        EditorGUI.BeginChangeCheck();
        float v = EditorGUILayout.FloatField(new GUIContent(label, tooltip), shown);
        if (!EditorGUI.EndChangeCheck()) return false;

        Undo.RecordObject(_data, "Edit " + label);
        write(Mathf.Max(0.01f, v));
        return true;
    }

    // Ring Spacing Diversity for one kind of run, 0 (even) to 0.9.
    private bool DrawDiversitySlider(GeneratedMeshComplexity c, bool natural)
    {
        EditorGUI.BeginChangeCheck();
        float v = EditorGUILayout.Slider(
            new GUIContent("Ring Spacing Diversity",
                (natural ? "Natural" : "Structural") + " runs: a small random nudge to every gap " +
                "between rings, everywhere along the run. 0 is off; 0.2 lets each gap be up to 20% " +
                "longer or shorter. Seeded per path, so regenerating gives the same rings."),
            natural ? c.RiverNaturalRingSpacingDiversity : c.RiverRingSpacingDiversity, 0f, 0.9f);
        if (!EditorGUI.EndChangeCheck()) return false;

        Undo.RecordObject(_data, "Edit Ring Spacing Diversity");
        if (natural) c.riverNaturalRingSpacingDiversity = v;
        else         c.riverRingSpacingDiversity        = v;
        return true;
    }

    /// <summary>
    /// The landscape tiles' counts: their Subdivisions (the same value as Landscape Tiles >
    /// Subdivisions) and the Edge Split the ground is cut to the rivers with. Both go onto every
    /// tile, which then re-bakes. True when either was edited.
    /// </summary>
    private bool DrawLandscapeComplexityRows()
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Landscape", EditorStyles.boldLabel);

        bool changed = false;
        EditorGUI.BeginChangeCheck();
        int subdivisions = EditorGUILayout.IntSlider(
            new GUIContent("Tile Subdivisions",
                "How many grid cells each landscape tile is cut into, each way. The same value as " +
                "Landscape Tiles > Subdivisions."),
            _data.landscapeTileSubdivisions, 1, 100);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(_data, "Edit Tile Subdivisions");
            _data.landscapeTileSubdivisions = subdivisions;
            changed = true;
        }

        changed |= DrawComplexityField(_data.complexity, "landscapeEdgeSplit", "Edge Split");
        return changed;
    }

    protected override bool RebuildForComplexity(ComplexityKind kind)
    {
        switch (kind)
        {
            case ComplexityKind.Rivers:
                RebuildRiversForComplexity();
                return true;

            case ComplexityKind.Lakes:
                // Water Cell Size, Natural Shoreline Spacing: each built lake again (its stone with it — one rebuild makes both).
                Debug.Log($"[Level Select Designer] [ComplexityDbg] Lake counts changed: rebuilding {_data.lakes.Count} lake(s), " +
                          $"water cell {_data.complexity.lakeWaterCellSize:F3} (0 = 2× Edge Length), natural shoreline spacing " +
                          $"{_data.complexity.lakeNaturalShorelineSpacing:F3} (0 = 3× Edge Length) (locked={GenerateLocked}).");
                foreach (var lake in _data.lakes.ToArray()) RebuildLake(lake);
                return true;

            case ComplexityKind.LakeIslands:
            {
                // Ground Cell Size, Shoreline Spacing, Lower Cell Size: each generated island again (its banks and
                // the pieces standing on it with it). One not generated yet takes them at GENERATE.
                int built = 0;
                foreach (var lake in _data.lakes.ToArray())
                {
                    if (lake?.islands == null || lake.outline.Count < 3) continue;
                    foreach (var island in lake.islands.ToArray())
                        if (IslandValid(island) && FindIslandObject(island) != null) { RebuildIsland(lake, island); built++; }
                }
                Debug.Log($"[Level Select Designer] [ComplexityDbg] Lake Island counts changed: rebuilt {built} island(s), " +
                          $"ground cell {_data.complexity.lakeIslandGroundCellSize:F3}, shoreline spacing " +
                          $"{_data.complexity.lakeIslandShorelineSpacing:F3} (0 = 2× Edge Length), lower cell " +
                          $"{_data.complexity.lakeIslandLowerCellSize:F3} (0 = Ground Cell Size) (locked={GenerateLocked}).");
                return true;
            }

            case ComplexityKind.Landscape:
                ApplyLandscapeSubdivisions();
                return true;

            case ComplexityKind.Walls:
                return true;   // the core's own

            case ComplexityKind.Pipes:
                // The tanks' hubs, tap, intake and flow are cut with the pipes' counts.
                RebuildPoolTowers();
                RebuildTankIntakes();
                return true;

            case ComplexityKind.SoulFishBowls:
                foreach (var pool in _data.pools.ToArray())
                    if (pool != null && pool.hasTower &&
                        pool.towerKind == LevelSelectDesignerData.TowerKind.SoulFishBowl)
                        RebuildPoolTower(pool);
                return true;

            case ComplexityKind.GatePuzzles:
                // The puzzles stand on rim node screens and are built with them.
                foreach (string nodeId in RimNodeIds(top => top == LevelSelectDesignerData.RimNodeTopper.Screen))
                    RebuildRimNodesAt(nodeId);
                return true;

            case ComplexityKind.RoundStructures:
                RebuildStructures();
                return true;

            case ComplexityKind.NomKabarTrees:
                RebuildNomKabarTrees();   // the freestanding ones
                // A tree can also be a pool's tower — those are built with the pool towers.
                foreach (var pool in _data.pools)
                    if (pool != null && pool.hasTower &&
                        pool.towerKind == LevelSelectDesignerData.TowerKind.NomKabarTree)
                        RebuildPoolTower(pool);
                return true;

            case ComplexityKind.BlobStructures:
                RebuildBlobStructures();
                return true;

            case ComplexityKind.ArenaWalls:
                RebuildArenaWallMeshes();
                RebuildArchwayMeshes();   // the arenas' archways and doors (Archway Fewest Crown Steps)
                return true;

            case ComplexityKind.LollipopTowers:
            case ComplexityKind.TurretTowers:
            case ComplexityKind.Outposts:
                RebuildTowerCarriers(kind);
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// Every piece built with the lollipop tower, turret or outpost counts, each through its own
    /// rebuild (so Lock Generate holds them one by one): outposts (each carries a lollipop, some
    /// turrets) and structures always; for towers and turrets also the pools, spheres, arena
    /// centre towers and rim nodes standing one.
    /// </summary>
    private void RebuildTowerCarriers(ComplexityKind kind)
    {
        Debug.Log($"[Level Select Designer] [ComplexityDbg] {kind} counts changed: rebuilding the pieces that carry them " +
                  $"(locked={GenerateLocked}).");
        foreach (var outpost in _data.outposts.ToArray())
            if (outpost != null && !string.IsNullOrEmpty(outpost.outpostId)) RebuildOutpost(outpost);
        RebuildStructures();
        if (kind == ComplexityKind.Outposts) return;

        RebuildPoolTowers();
        if (kind == ComplexityKind.LollipopTowers)
        {
            RebuildStructureSpheres();
            foreach (var arena in _data.arenas.ToArray())
                if (arena != null && arena.hasCentreTower) RebuildArenaCentreTower(arena);
        }

        foreach (string nodeId in RimNodeIds(StandsTower)) RebuildRimNodesAt(nodeId);
    }

    private static bool StandsTower(LevelSelectDesignerData.RimNodeTopper top)
        => top == LevelSelectDesignerData.RimNodeTopper.LollipopTower ||
           top == LevelSelectDesignerData.RimNodeTopper.TurretTower;

    /// <summary>Every rim node with <paramref name="stands"/> on either side, once each.</summary>
    private System.Collections.Generic.HashSet<string> RimNodeIds(
        System.Func<LevelSelectDesignerData.RimNodeTopper, bool> stands)
    {
        var ids = new System.Collections.Generic.HashSet<string>();
        foreach (var rim in _data.rimNodes)
            if (rim != null && !string.IsNullOrEmpty(rim.nodeId) &&
                (stands(rim.ToppingOn(1).OnTop) || stands(rim.ToppingOn(-1).OnTop)))
                ids.Add(rim.nodeId);
        return ids;
    }

    /// <summary>
    /// Everything cut to the rivers' counts (Edge Length, Ring Spacing and the rest): the runs —
    /// which take with them their water, rim nodes, walkways, archways, banks, carvings, and then
    /// the pools, their water, rim walls, towers and the landscape's river edges — and besides
    /// those the lakes, the arenas' archways and doors, and the outposts snapped to the runs' edges
    /// (whose portholes follow Porthole Steps).
    /// </summary>
    private void RebuildRiversForComplexity()
    {
        Debug.Log($"[Level Select Designer] [ComplexityDbg] River counts changed: rebuilding runs, pools, " +
                  $"{_data.lakes.Count} lake(s), arena archways and {_data.outposts.Count} outpost(s) (locked={GenerateLocked}).");
        RebuildRunMeshes();   // ends with every pool (RebuildPoolMeshes)
        foreach (var lake in _data.lakes.ToArray()) RebuildLake(lake);
        RebuildArchwayMeshes();
        foreach (var outpost in _data.outposts.ToArray())
            if (outpost != null && !string.IsNullOrEmpty(outpost.outpostId)) RebuildOutpost(outpost);
    }
}

#endif
