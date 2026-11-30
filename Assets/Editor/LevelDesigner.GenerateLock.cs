using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lock Generate — the lock beside GENERATE. While it is on, edits only change the designer's
/// data: moving wall or pipe nodes, value fields and every other live rebuild of a
/// piece (runs, pools, towers, spikes, outposts, walls, pipes, landscape...) leave the scene as
/// it is.
///
/// Every rebuild held back goes on the Changes list, one entry per piece, and turns GENERATE
/// amber. Clicking amber GENERATE opens the list grouped by kind (Pipes, Walls...): tick what to
/// build and Generate Ticked runs only those rebuilds — the same ones live editing would have run
/// — or Generate Everything runs the full GENERATE. The list is kept per data asset through
/// lifting the lock, recompiles and restarts, until its entries are generated. The lock itself is
/// remembered across restarts.
///
/// The lock, the list, the popup and the GENERATE row are the designers' shared core's
/// (DesignerCore/GenerateLockCoreModule.cs), as are the walls' entries. This file is Level
/// Select's own rebuilds: their group and order, label, and how each is run again.
/// </summary>
public partial class LevelDesigner
{
    protected override string GenerateLockedPrefKey     => "LevelSelectDesigner.GenerateLocked";
    protected override string GenerateChangesPrefPrefix => "LevelSelectDesigner.GenerateChanges.";
    protected override string DesignerLogTag            => "[LevelSelectDesigner]";

    // Rivers whose run meshes Generate Ticked rebuilt this pass ("" = every river), whose pool
    // entries are then already done. Cleared at the end of the pass (GenerateHeldBatch).
    private readonly HashSet<string> _runMeshesReplayed = new();

    // The landscape tiles laid out again (Tile Size, Tiles X/Z, Offset, tile prefab).
    private const string LandscapeTilesKind = "RebuildLandscapeTiles";

    // The Regenerate panel's Towers entries for towers standing on something else: each builds
    // what they stand on again (the rim nodes at a node, the outpost, the structure).
    private const string RimNodeTowersKind  = "RebuildRimNodeTowers";
    private const string OutpostTowersKind  = "RebuildOutpostTowers";
    private const string StructureTowerHeldKind = "RebuildStructureTower";

    private static bool IsTowerTopper(LevelSelectDesignerData.RimNodeTopping t)
        => t != null && (t.OnTop == LevelSelectDesignerData.RimNodeTopper.LollipopTower ||
                         t.OnTop == LevelSelectDesignerData.RimNodeTopper.TurretTower);

    /// <summary>Whether a tower stands on the rim node — on either platform when it is on both banks.</summary>
    private static bool RimNodeHasTower(LevelSelectDesignerData.DesignerRimNode r)
        => r != null && (IsTowerTopper(r.ToppingOn(+1)) ||
                         (r.side == LevelSelectDesignerData.RimNodeSide.Both && IsTowerTopper(r.ToppingOn(-1))));


    // What group each rebuild shows under, and the order Generate Ticked runs them in — the
    // ground first, then the runs, what stands on them, the pieces, and last the landscape
    // traced round all of it.
    private static readonly Dictionary<string, (string group, int order)> HeldChangeKinds = new()
    {
        { LandscapeTilesKind,           ("Landscape",       0) },
        { "ApplyLandscapeHeight",       ("Landscape",       0) },
        { "ApplyLandscapeSubdivisions", ("Landscape",       0) },
        { "ApplyRunType",               ("Rivers",          1) },
        { "RebuildRunMeshes",           ("Rivers",          2) },
        { "RebuildPoolMeshes",          ("Rivers",          3) },
        { "RebuildLake",                ("Rivers",          3) },
        { "RebuildIsland",              ("Rivers",          3) },
        { "RebuildPoolRimWall",         ("Rivers",          4) },
        { "RebuildRimNodesAt",          ("Rivers",          4) },
        { "RebuildWalkwaysOnPath",      ("Rivers",          4) },
        { "RebuildArenaWallMeshes",     ("Arenas",          5) },
        { "RebuildArchwayMeshes",       ("Arenas",          5) },
        { "RebuildDoorsFromShapes",     ("Arenas",          5) },
        { "RebuildOutpostsOnPath",      ("Outposts",        6) },
        { "RebuildOutpost",             ("Outposts",        6) },
        { "RebuildPoolTowers",          ("Towers",          7) },
        { "RebuildPoolTower",           ("Towers",          7) },
        { "RebuildArenaCentreTower",    ("Towers",          7) },
        { "RebuildTankIntakes",         ("Towers",          7) },
        { "RebuildTankIntake",          ("Towers",          7) },
        { RimNodeTowersKind,            ("Towers",          7) },
        { OutpostTowersKind,            ("Towers",          7) },
        { StructureTowerHeldKind,       ("Towers",          8) },
        // RebuildPipe (Pipes) and RebuildWall (Walls) are the shared core's own kinds.
        { "RebuildSpikes",              ("Spikes",          8) },
        { "RebuildSpike",               ("Spikes",          8) },
        { "RebuildNomKabarTrees",       ("Trees",           8) },
        { "RebuildNomKabarTree",        ("Trees",           8) },
        { "RebuildBlobStructures",      ("Blob Structures", 8) },
        { "RebuildBlobStructure",       ("Blob Structures", 8) },
        { "RebuildStructureSpheres",    ("Structure Spheres", 8) },
        { "RebuildStructureSphere",     ("Structure Spheres", 8) },
        { "RebuildOrbsOfOmalon",        ("Orbs of Omalon",  8) },
        { "RebuildStructures",          ("Structures",      8) },
        { "RebuildStructure",           ("Structures",      8) },
        { "RebuildFogZones",            ("Fog Zones",       8) },
        { "RebuildFogZone",             ("Fog Zones",       8) },
        { "RefreshLandscapeInfluence",  ("Landscape",       9) },
        // Last, once everything they stand on is built (LiveStarts.cs) — the script objects first.
        { DeployScriptsKind,            ("Script Objects", -1) },
        { PlaceBoatKind,                ("Boat + Angel",   10) },
        { PlaceAngelKind,               ("Boat + Angel",   10) },
        { FullGenerateKind,             (FullGenerateGroup, 10) },
        // A river, arena or lake changed where only GENERATE shows it (FullGenerateChanges.cs),
        // generated on its own with what it reaches (GenerateRivers.cs).
        { GenerateRiverKind,            ("Rivers",          1) },
        { GenerateArenaKind,            ("Arenas",          5) },
        { GenerateLakeKind,             ("Rivers",          3) },
    };

    private static readonly string[] HeldChangeGroupOrder =
    {
        "Rivers", "Arenas", "Outposts", "Towers", "Walls", "Pipes", "Spikes", "Trees",
        "Blob Structures", "Structures", "Fog Zones", "Landscape", "Script Objects", "Boat + Angel", FullGenerateGroup,
    };

    protected override bool TryGetHeldChangeKind(string kind, out string group, out int order)
    {
        bool known = HeldChangeKinds.TryGetValue(kind, out var k);
        group = known ? k.group : null;
        order = known ? k.order : 0;
        return known;
    }

    protected override IReadOnlyList<string> HeldChangeGroups => HeldChangeGroupOrder;

    protected override void GenerateEverything()
    {
        PruneLooseNodes();
        Generate();
    }

    protected override string HeldChangeLabel(HeldChange c)
    {
        string Path(string id)  { var p = _data.paths.Find(x => x.pathId == id); return p != null ? PathDisplayName(p) : "(missing path)"; }
        string Node(string id)  => _data.nodes.Exists(n => n.id == id) ? NodeLabel(id) : "(missing node)";
        string River(string n)  => string.IsNullOrEmpty(n) ? "every river" : n;
        string Of<T>(List<T> list, System.Predicate<T> match, string name)
        {
            int i = list.FindIndex(match);
            return i >= 0 ? $"{name} {i + 1}" : $"{name} (deleted)";
        }

        switch (c.kind)
        {
            case LandscapeTilesKind:           return "Landscape tiles (size, count, offset, prefab)";
            case "ApplyLandscapeHeight":       return "Landscape height";
            case "ApplyLandscapeSubdivisions": return "Landscape subdivisions";
            case "RefreshLandscapeInfluence":  return "River influence on the landscape";
            case "ApplyRunType":               return "Run type — " + Path(c.id);
            case "RebuildRunMeshes":           return "Run meshes — " + River(c.id);
            case "RebuildPoolMeshes":          return "Pool meshes — " + River(c.id);
            case "RebuildLake":                return "Lake — " + (_data.LakeById(c.id)?.name ?? "(deleted)");
            case "RebuildIsland":
            {
                var (lake, island) = IslandById(c.id);
                return lake == null ? "Island (deleted)" : $"Island {lake.islands.IndexOf(island) + 1} — {lake.name}";
            }
            case "RebuildPoolRimWall":         return "Pool rim wall — " + Node(c.id);
            case "RebuildRimNodesAt":          return "Rim nodes — " + Node(c.id);
            case "RebuildWalkwaysOnPath":      return "Walkways — " + Path(c.id);
            case "RebuildArenaWallMeshes":     return "Arena walls — " + (c.id.Length == 0 ? "every arena" : Node(c.id));
            case "RebuildArchwayMeshes":       return "Archways — " + (c.id.Length == 0 ? "every arena" : Node(c.id));
            case "RebuildDoorsFromShapes":     return "Archway doors";
            case "RebuildOutpostsOnPath":      return "Outposts — " + Path(c.id);
            case "RebuildOutpost":             return Of(_data.outposts, o => o.outpostId == c.id, "Outpost");
            case "RebuildPoolTowers":          return "Every pool tower";
            case "RebuildPoolTower":           return "Pool tower — " + Node(c.id);
            case "RebuildArenaCentreTower":    return "Arena centre tower — " + Node(c.id);
            case "RebuildTankIntakes":         return "Every tank intake";
            case "RebuildTankIntake":          return "Tank intake — " + Node(c.id);
            case RimNodeTowersKind:            return "Rim node towers — " + Node(c.id);
            case OutpostTowersKind:            return Of(_data.outposts, o => o.outpostId == c.id, "Outpost") + " towers";
            case StructureTowerHeldKind:       return Of(_data.structures, s => s.structureId == c.id, "Structure") + " tower";
            case "RebuildSpikes":              return "Every spike";
            case "RebuildSpike":               return Of(_data.spikes, s => s.spikeId == c.id, "Spike");
            case "RebuildNomKabarTrees":       return "Every tree";
            case "RebuildNomKabarTree":        return Of(_data.nomKabarTrees, t => t.treeId == c.id, "Tree");
            case "RebuildBlobStructures":      return "Every blob structure";
            case "RebuildBlobStructure":       return Of(_data.blobStructures, b => b.blobId == c.id, "Blob");
            case "RebuildStructureSpheres":    return "Every structure sphere";
            case "RebuildStructureSphere":     return Of(_data.structureSpheres, s => s.sphereId == c.id, "Sphere");
            case "RebuildOrbsOfOmalon":        return "Every Orb of Omalon";
            case "RebuildStructures":          return "Every structure";
            case "RebuildStructure":           return Of(_data.structures, s => s.structureId == c.id, "Structure");
            case "RebuildFogZones":            return "Every fog zone";
            case "RebuildFogZone":             return Of(_data.fogZones, z => z.zoneId == c.id, "Fog Zone");
            case DeployScriptsKind:            return "Deploy and wire script objects";
            case PlaceBoatKind:                return "Boat at its start";
            case PlaceAngelKind:               return "Angel on her start perch";
            case FullGenerateKind:             return "Node heights";
        }
        return FullGenerateChangeLabel(c) ?? c.kind;
    }

    // A river picked on the Regenerate panel: built even when nothing on it changed (GenerateRivers.cs).
    private const string RegenerateRiverExtra = "Regenerate";

    /// <summary>The Regenerate panel's pieces, in its order.</summary>
    protected override void AddRegeneratePieces(List<RegeneratePiece> pieces)
    {
        foreach (var p in _data.paths)
            if (p != null && !string.IsNullOrEmpty(p.pathId) && p.nodeIds.Count >= 2)
                pieces.Add(new RegeneratePiece("Rivers", GenerateRiverKind, p.pathId, RegenerateRiverExtra));
        foreach (var a in _data.arenas)
            if (a != null && !string.IsNullOrEmpty(a.nodeId)) pieces.Add(new RegeneratePiece("Arenas", GenerateArenaKind, a.nodeId));
        if (_data.lakes != null)
            foreach (var l in _data.lakes)
                if (l != null && !string.IsNullOrEmpty(l.id) && l.outline.Count >= 3)
                {
                    pieces.Add(new RegeneratePiece("Lakes", GenerateLakeKind, l.id));
                    foreach (var island in l.islands ?? new List<LevelSelectDesignerData.DesignerLakeIsland>())
                        if (IslandValid(island))
                            pieces.Add(new RegeneratePiece("Lakes", "RebuildIsland", island.id));
                }
        foreach (var o in _data.outposts)
            if (o != null && !string.IsNullOrEmpty(o.outpostId)) pieces.Add(new RegeneratePiece("Outposts", "RebuildOutpost", o.outpostId));
        foreach (var pool in _data.pools)
            if (pool != null && pool.hasTower && !string.IsNullOrEmpty(pool.nodeId))
                pieces.Add(new RegeneratePiece("Towers", "RebuildPoolTower", pool.nodeId));
        foreach (var a in _data.arenas)
            if (a != null && a.hasCentreTower && !string.IsNullOrEmpty(a.nodeId))
                pieces.Add(new RegeneratePiece("Towers", "RebuildArenaCentreTower", a.nodeId));
        foreach (var w in _data.walls)
            if (WallHasTowers(w) && !string.IsNullOrEmpty(w.wallId))
                pieces.Add(new RegeneratePiece("Towers", WallTowersKind, w.wallId));
        foreach (var r in _data.rimNodes)
            if (RimNodeHasTower(r) && !string.IsNullOrEmpty(r.nodeId))
                pieces.Add(new RegeneratePiece("Towers", RimNodeTowersKind, r.nodeId));
        foreach (var o in _data.outposts)                    // every outpost carries its tower
            if (o != null && !string.IsNullOrEmpty(o.outpostId))
                pieces.Add(new RegeneratePiece("Towers", OutpostTowersKind, o.outpostId));
        foreach (var s in _data.structures)
            if (s != null && StructureTowerKind(s) != null && !string.IsNullOrEmpty(s.structureId))
                pieces.Add(new RegeneratePiece("Towers", StructureTowerHeldKind, s.structureId));
        AddCoreRegeneratePieces(pieces);
        foreach (var s in _data.spikes)
            if (s != null && !string.IsNullOrEmpty(s.spikeId)) pieces.Add(new RegeneratePiece("Spikes", "RebuildSpike", s.spikeId));
        foreach (var t in _data.nomKabarTrees)
            if (t != null && !string.IsNullOrEmpty(t.treeId)) pieces.Add(new RegeneratePiece("Trees", "RebuildNomKabarTree", t.treeId));
        foreach (var b in _data.blobStructures)
            if (b != null && !string.IsNullOrEmpty(b.blobId)) pieces.Add(new RegeneratePiece("Blob Structures", "RebuildBlobStructure", b.blobId));
        foreach (var s in _data.structureSpheres)
            if (s != null && !string.IsNullOrEmpty(s.sphereId)) pieces.Add(new RegeneratePiece("Structure Spheres", "RebuildStructureSphere", s.sphereId));
        if (_data.orbsOfOmalon.Count > 0)
            pieces.Add(new RegeneratePiece("Orbs of Omalon", "RebuildOrbsOfOmalon", ""));
        foreach (var s in _data.structures)
            if (s != null && !string.IsNullOrEmpty(s.structureId)) pieces.Add(new RegeneratePiece("Structures", "RebuildStructure", s.structureId));
        foreach (var z in _data.fogZones)
            if (z != null && !string.IsNullOrEmpty(z.zoneId)) pieces.Add(new RegeneratePiece("Fog Zones", "RebuildFogZone", z.zoneId));
        pieces.Add(new RegeneratePiece("Landscape", LandscapeTilesKind, ""));
        pieces.Add(new RegeneratePiece("Landscape", "RefreshLandscapeInfluence", ""));
    }

    /// <summary>Runs one held rebuild against the data as it stands now. A deleted piece is skipped.</summary>
    protected override void RunHeldChange(HeldChange c)
    {
        string id = c.id;
        string orNull = id.Length == 0 ? null : id;
        var pool  = _data.pools.Find(p => p.nodeId == id);
        switch (c.kind)
        {
            case GenerateRiverKind:                                                    // generated together after
                _heldRiversToGenerate.Add(id);
                if (c.extra == RegenerateRiverExtra) _regeneratedRivers.Add(id);
                break;
            case GenerateArenaKind:            _heldArenasToGenerate.Add(id); break;
            case GenerateLakeKind:             _heldLakesToGenerate.Add(id);  break;
            case LandscapeTilesKind:           RebuildLandscapeTiles(firstLay: true); break;
            case "ApplyLandscapeHeight":       ApplyLandscapeHeight(); break;
            case "ApplyLandscapeSubdivisions": ApplyLandscapeSubdivisions(); break;
            case "RefreshLandscapeInfluence":  RefreshLandscapeInfluence(c.extra != "False"); break;
            case "ApplyRunType":               ApplyRunType(_data.paths.Find(p => p.pathId == id)); break;
            case "RebuildRunMeshes":           RebuildRunMeshes(orNull); _runMeshesReplayed.Add(id); break;
            case "RebuildPoolMeshes":
                // A run rebuild already took these pools with it (runs are replayed first).
                if (_runMeshesReplayed.Contains("") || _runMeshesReplayed.Contains(id)) break;
                RebuildPoolMeshes(orNull);
                break;
            case "RebuildLake":                RebuildLake(_data.LakeById(id)); break;
            case "RebuildIsland":
            {
                var (lake, island) = IslandById(id);
                if (lake != null && island != null) BuildIsland(lake, island);
                break;
            }
            case "RebuildPoolRimWall":         RebuildPoolRimWall(pool); break;
            case "RebuildRimNodesAt":          RebuildRimNodesAt(id); break;
            case "RebuildWalkwaysOnPath":      RebuildWalkwaysOnPath(id, c.extra == "True"); break;
            case "RebuildArenaWallMeshes":     RebuildArenaWallMeshes(orNull); break;
            case "RebuildArchwayMeshes":       RebuildArchwayMeshes(orNull); break;
            case "RebuildDoorsFromShapes":     RebuildDoorsFromShapes(); break;
            case "RebuildOutpostsOnPath":      RebuildOutpostsOnPath(id); break;
            case "RebuildOutpost":             RebuildOutpost(_data.outposts.Find(o => o.outpostId == id)); break;
            case "RebuildPoolTowers":          RebuildPoolTowers(); break;
            case "RebuildPoolTower":           RebuildPoolTower(pool); break;
            case "RebuildArenaCentreTower":    RebuildArenaCentreTower(_data.arenas.Find(a => a.nodeId == id)); break;
            case "RebuildTankIntakes":         RebuildTankIntakes(); break;
            case "RebuildTankIntake":          RebuildTankIntake(pool); break;
            case RimNodeTowersKind:            RebuildRimNodesAt(id); break;
            case OutpostTowersKind:            RebuildOutpost(_data.outposts.Find(o => o.outpostId == id)); break;
            case StructureTowerHeldKind:       RebuildStructure(_data.structures.Find(s => s.structureId == id)); break;
            case "RebuildSpikes":              RebuildSpikes(); break;
            case "RebuildSpike":               RebuildSpike(_data.spikes.Find(s => s.spikeId == id)); break;
            case "RebuildNomKabarTrees":       RebuildNomKabarTrees(); break;
            case "RebuildNomKabarTree":        RebuildNomKabarTree(_data.nomKabarTrees.Find(t => t.treeId == id)); break;
            case "RebuildBlobStructures":      RebuildBlobStructures(); break;
            case "RebuildBlobStructure":       RebuildBlobStructure(_data.blobStructures.Find(b => b.blobId == id)); break;
            case "RebuildStructureSpheres":    RebuildStructureSpheres(); break;
            case "RebuildStructureSphere":     RebuildStructureSphere(_data.structureSpheres.Find(s => s.sphereId == id)); break;
            case "RebuildOrbsOfOmalon":        RebuildOrbsOfOmalon(); break;
            case "RebuildStructures":          RebuildStructures(); break;
            case "RebuildStructure":           RebuildStructure(_data.structures.Find(s => s.structureId == id)); break;
            case "RebuildFogZones":            RebuildFogZones(); break;
            case "RebuildFogZone":             RebuildFogZone(_data.fogZones.Find(z => z.zoneId == id)); break;
            case DeployScriptsKind:            DeploySceneObjectsLive(); break;
            case PlaceBoatKind:                PlaceBoatLive(); break;
            case PlaceAngelKind:               PlaceAngelOnStartPerch(); _angelPlacedFrom = StartPerchSignature(); break;
        }
    }
}

#endif
