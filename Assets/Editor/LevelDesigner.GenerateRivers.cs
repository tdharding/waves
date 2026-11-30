using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Generate Changes: the river, arena and lake entries on the Changes list generated without a
/// full GENERATE. Ticked in amber GENERATE's list, they build just what changed — nothing on the
/// list ever needs the full GENERATE.
///
/// A river is rebuilt with what its changed nodes reach, and nothing else: a river it meets at a
/// junction or a split only when the nodes there (or either side) changed, the pool, lake, arena
/// or shop at a node only when that node or the ones just before it changed, its obstacles when
/// it changed at all. An arena on the list is rebuilt with the rivers reaching its entrances. A
/// lake on the list is built (new) or taken away (deleted).
///
/// GENERATE works the rivers out in one pass, in order, because each one leaves something for
/// the next: a river with a junction files where its branch has to start, a river reaching a
/// pool files where it arrived for the pool's mouth. So this runs the same setup pass and the
/// same river pass over every river. Working a river's curve out is cheap; its meshes are what
/// take the time, and those are built only for the rivers being generated.
/// </summary>
public partial class LevelDesigner
{
    // Entries ticked in Generate Ticked, generated together once every entry has run.
    private readonly HashSet<string> _heldRiversToGenerate = new();
    private readonly HashSet<string> _heldArenasToGenerate = new();
    private readonly HashSet<string> _heldLakesToGenerate  = new();
    // Of those rivers, the ones picked on the Regenerate panel: built even when nothing changed.
    private readonly HashSet<string> _regeneratedRivers    = new();

    // How many nodes either side of a changed one a river's curve still moves at: its ends (the
    // trims against pools, lakes and arenas) and where it meets another river.
    private const int EndReach  = 2;
    private const int MeetReach = 1;

    protected override bool NeedsFullGenerate(HeldChange c)
        => c.kind != GenerateRiverKind && c.kind != GenerateArenaKind && c.kind != GenerateLakeKind
        && base.NeedsFullGenerate(c);

    protected override void GenerateHeldBatch()
    {
        _runMeshesReplayed.Clear();   // this Generate Ticked's run rebuilds are done with (GenerateLock.cs)
        if (_heldRiversToGenerate.Count == 0 && _heldArenasToGenerate.Count == 0 && _heldLakesToGenerate.Count == 0)
            return;
        var rivers = _heldRiversToGenerate.ToList();
        var arenas = _heldArenasToGenerate.ToList();
        var lakes  = _heldLakesToGenerate.ToList();
        var regen  = new HashSet<string>(_regeneratedRivers);
        _heldRiversToGenerate.Clear();
        _heldArenasToGenerate.Clear();
        _heldLakesToGenerate.Clear();
        _regeneratedRivers.Clear();
        GenerateChanges(rivers, arenas, lakes, regen);
    }

    /// <summary>Whether a river stands as it was last generated (its shape known, and the same).</summary>
    private bool RiverAsBuilt(string pathId, Dictionary<string, RiverShape> now)
    {
        if (!now.TryGetValue(pathId, out var cur) || _builtRivers == null ||
            !_builtRivers.TryGetValue(pathId, out var was)) return false;
        return cur.header == was.header && cur.Whole() == was.Whole();
    }

    // ─────────────────────────────────────────────
    // WHAT TO BUILD
    // ─────────────────────────────────────────────

    private class ChangePlan
    {
        public readonly HashSet<string> rivers        = new();   // runs built
        public readonly HashSet<string> goneRivers    = new();
        public readonly HashSet<LevelSelectDesignerData.DesignerPool> pools = new();
        public readonly HashSet<string> lakes         = new();   // lake ids
        public readonly HashSet<string> arenas        = new();   // arena node ids
        public readonly HashSet<LevelSelectDesignerData.DesignerShop> shops = new();
        public readonly HashSet<string> obstaclePaths = new();
        public readonly List<string>    why           = new();   // [GenerateChangesDbg]
    }

    /// <summary>Works out everything the picked rivers, arenas and lakes reach.</summary>
    private ChangePlan PlanChanges(IEnumerable<string> pickedRivers, IEnumerable<string> pickedArenas,
                                   IEnumerable<string> pickedLakes, HashSet<string> regenerated = null)
    {
        var plan = new ChangePlan();
        ReadShapes(out var riversNow);

        foreach (string id in pickedRivers)
        {
            var path = _data.paths.Find(p => p != null && p.pathId == id);
            if (path == null) plan.goneRivers.Add(id);
            else              plan.rivers.Add(id);

            // Picked on the Regenerate panel with nothing on it changed: the river, the pools and
            // shops on it and its obstacles, built as they stand. The rivers it meets, and the
            // arenas and lakes at its ends, stay as they are (they have their own ticks).
            if (path != null && regenerated != null && regenerated.Contains(id) && RiverAsBuilt(id, riversNow))
            {
                plan.why.Add($"{PathDisplayName(path)}: regenerated as it stands");
                foreach (string n in path.nodeIds)
                {
                    var pool = _data.PoolAt(n);
                    if (pool != null && plan.pools.Add(pool)) plan.why.Add($"  pool at {NodeLabel(n)}");
                }
                foreach (var shop in _data.shops)
                    if (shop != null && (shop.pathId == id || path.nodeIds.Contains(shop.nodeId)) && plan.shops.Add(shop))
                        plan.why.Add($"  shop on {PathDisplayName(path)}");
                plan.obstaclePaths.Add(id);
                continue;
            }

            var    changed = ChangedNodesOf(id, riversNow);
            var    ids     = path != null ? path.nodeIds : BuiltNodesOf(id);
            string name    = path != null ? PathDisplayName(path) : id + " (deleted)";
            plan.why.Add($"{name}: {changed.Count} of {ids.Count} node(s) changed");

            bool Near(int i, int reach)
            {
                for (int k = Mathf.Max(0, i - reach); k <= Mathf.Min(ids.Count - 1, i + reach); k++)
                    if (changed.Contains(ids[k])) return true;
                return false;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                string n    = ids[i];
                bool   here = changed.Contains(n);
                var    pool = _data.PoolAt(n);
                var    lake = _data.LakeOfNode(n);

                if (pool != null || lake != null)
                {
                    if (!Near(i, EndReach)) continue;
                    if (pool != null && plan.pools.Add(pool)) plan.why.Add($"  pool at {NodeLabel(n)}");
                    if (lake != null && plan.lakes.Add(lake.id)) plan.why.Add($"  lake {lake.name} (its arrival moved)");
                    // The other rivers there are trimmed against the pool where it stands.
                    if (here) PullInRiversAt(plan, n, id, "the pool or lake there moved");
                    continue;
                }

                if (Near(i, MeetReach)) PullInRiversAt(plan, n, id, "they meet where it changed");

                if (!Near(i, EndReach)) continue;
                var arena = _data.ArenaAtEntrance(n);
                if (arena != null && plan.arenas.Add(arena.nodeId)) plan.why.Add($"  arena at {NodeLabel(arena.nodeId)}");
                foreach (var shop in _data.shops)
                    if (shop != null && shop.nodeId == n && plan.shops.Add(shop)) plan.why.Add($"  shop at {NodeLabel(n)}");
            }

            if (path == null) continue;
            if (changed.Count > 0 || ObstaclesChangedOn(id, riversNow)) plan.obstaclePaths.Add(id);
            if (changed.Count > 0)
                foreach (var shop in _data.shops)
                    if (shop != null && shop.pathId == id && plan.shops.Add(shop)) plan.why.Add($"  shop on {name}");
        }

        foreach (string arenaId in pickedArenas)
        {
            plan.arenas.Add(arenaId);
            var arena = _data.arenas.Find(a => a != null && a.nodeId == arenaId);
            if (arena == null) { plan.why.Add($"arena at {arenaId} (deleted)"); continue; }
            plan.why.Add($"arena at {NodeLabel(arenaId)}");

            // The runs reaching it stop on its wall, wherever that is now.
            var entrances = new HashSet<string> { arena.nodeId };
            foreach (var e in arena.secondaryEntrances) if (e != null) entrances.Add(e.nodeId);
            foreach (var p in _data.paths)
                if (p != null && p.nodeIds.Count > 0 &&
                    (entrances.Contains(p.nodeIds[0]) || entrances.Contains(p.nodeIds[p.nodeIds.Count - 1])) &&
                    plan.rivers.Add(p.pathId))
                    plan.why.Add($"  {PathDisplayName(p)}: reaches the arena");
        }

        foreach (string lakeId in pickedLakes)
            if (plan.lakes.Add(lakeId)) plan.why.Add($"lake {_data.LakeById(lakeId)?.name ?? lakeId + " (deleted)"}");

        return plan;
    }

    // Every other river through this node, so its run takes the new mouth or end.
    private void PullInRiversAt(ChangePlan plan, string nodeId, string except, string reason)
    {
        foreach (var other in _data.paths)
            if (other != null && other.pathId != except && other.nodeIds.Contains(nodeId) &&
                plan.rivers.Add(other.pathId))
                plan.why.Add($"  {PathDisplayName(other)}: {reason} ({NodeLabel(nodeId)})");
    }

    // ─────────────────────────────────────────────
    // GENERATE CHANGES
    // ─────────────────────────────────────────────

    /// <summary>
    /// Generates just these rivers, arenas and lakes and what they reach, against everything else
    /// as it stands.
    /// </summary>
    private void GenerateChanges(IEnumerable<string> pickedRivers, IEnumerable<string> pickedArenas,
                                 IEnumerable<string> pickedLakes, HashSet<string> regenerated = null)
    {
        if (_data == null) return;

        using var lockBypass = new GenerateLockBypassScope(this);
        using var genTiming  = new GenerateTiming("Generate Changes");   // [GenerateTimingDbg]

        SyncPoolLeadIns();
        SyncArenaLeadIns();
        SyncJunctionLeadIns();
        SyncInBetweenNodes();
        genTiming.Step("Lead-ins + In-Betweens");

        var plan = PlanChanges(pickedRivers, pickedArenas, pickedLakes, regenerated);
        Debug.Log("[GenerateChangesDbg] Plan:\n" + string.Join("\n", plan.why));
        genTiming.Step("Plan");

        var mainVisuals = FindOrCreateParent("MAINRIVERVISUALS");
        var branches    = FindOrCreateParent("RIVERBRANCHES");
        var poolsGO     = FindOrCreateParent("RIVERPOOLS");
        var lakesGO     = FindOrCreateParent(LakesParent);
        var arenasGO    = FindOrCreateParent("ARENAS");

        // Out first, so nothing built below finds the old ones.
        ClearRiverObjects(new HashSet<string>(plan.rivers.Concat(plan.goneRivers)), mainVisuals, branches);
        foreach (var pool in plan.pools) ClearPoolObject(pool, poolsGO);
        RemoveLeftoverPools();
        RemoveLeftoverArenas();
        RemoveLeftoverLakes();
        genTiming.Step("Clear");

        var effectiveJunctions = PrepareRiverTables();
        genTiming.Step("Pre-pass (junctions, pools, lakes, arenas, shops, splits)");

        int runs = BuildRiverRuns(effectiveJunctions, mainVisuals, branches, plan.rivers, genTiming);
        genTiming.Step("River runs");

        foreach (var pool in plan.pools) GeneratePool(pool, poolsGO);
        genTiming.Step("Pools");
        foreach (string lakeId in plan.lakes)
        {
            var lake = _data.LakeById(lakeId);
            if (lake != null && lake.outline.Count >= 3) RegenerateLake(lake, lakesGO);
        }
        genTiming.Step("Lakes");
        RefreshWaterMouths();
        genTiming.Step("Water mouths");
        foreach (var pool in plan.pools) RebuildPoolTower(pool);
        genTiming.Step("Pool towers");
        foreach (string id in plan.rivers) RebuildOutpostsOnPath(id);
        genTiming.Step("Outposts");

        if (plan.obstaclePaths.Count > 0 || plan.goneRivers.Count > 0)
            GenerateObstacles(FindOrCreateParent("RIVERGATEsobstacles"), plan.obstaclePaths);
        genTiming.Step("Obstacles");

        var arenas = plan.arenas.Where(id => _data.arenas.Exists(a => a != null && a.nodeId == id)).ToList();
        if (arenas.Count > 0)
        {
            GenerateArenaWalls(arenasGO, arenas);
            genTiming.Step("Arena walls");
            GenerateArenaArchways(arenasGO, arenas);
            genTiming.Step("Archways");
            GenerateArenas(arenas);
            genTiming.Step("Arenas");
        }
        GenerateShops(plan.shops);
        genTiming.Step("Shops");

        // Sized off the rivers, and quick: all of them, as GENERATE does.
        RebuildPerchMarkers();
        RebuildMusicTriggers();
        SyncPinnedCinematicCameras();
        SyncCameraClamps();
        RebuildCinematicTriggers();
        SyncCameraInfluences(spawnMissing: true);
        SyncScreenCameras();
        SyncGateCameras();
        genTiming.Step("Perches, triggers + cameras");

        WireAllSceneObjects();
        genTiming.Step("Wire scene objects");

        RefreshLandscapeInfluence(placeSpikes: false);   // the hill sync below places them
        SyncHillPointsToScene();
        genTiming.Step("River influence on the landscape + hill points");

        PlaceBoatAtStart();
        PlaceAngelOnStartPerch();
        genTiming.Step("Boat + angel");

        AssetDatabase.SaveAssets();   // the meshes written during this pass
        genTiming.Step("Save assets");

        // These are now as built: off the list, and their shapes remembered as built.
        var keys = new List<string>();
        foreach (string id in plan.rivers.Concat(plan.goneRivers)) { keys.Add("River|" + id); ForgetHeldChange(GenerateRiverKind, id); }
        foreach (string id in plan.arenas)                         { keys.Add("Arena|" + id); ForgetHeldChange(GenerateArenaKind, id); }
        foreach (string id in plan.lakes)                          { keys.Add("Lake|"  + id); ForgetHeldChange(GenerateLakeKind,  id); }
        RememberBuilt(keys);

        Debug.Log($"[LevelSelectDesigner] Generated changes: {plan.rivers.Count} river(s) ({runs} run(s)), " +
                  $"{plan.pools.Count} pool(s), {plan.lakes.Count} lake(s), {arenas.Count} arena(s), " +
                  $"{plan.shops.Count} shop(s); {plan.goneRivers.Count} river(s) taken away.");
    }

    /// <summary>
    /// GENERATE's river pass: every river's curve worked out in order, each leaving its junctions'
    /// and pools' trims for the rivers after it. Meshes are built for every river when
    /// <paramref name="buildOnly"/> is null, otherwise only for the rivers in it. Returns the
    /// number of runs built.
    /// </summary>
    private int BuildRiverRuns(List<LevelSelectDesignerData.DesignerJunction> effectiveJunctions,
                               GameObject mainVisuals, GameObject branches,
                               HashSet<string> buildOnly, GenerateTiming genTiming)
    {
        int built = 0;
        foreach (var drawn in _data.paths)
        {
            if (drawn.nodeIds.Count < 2) continue;
            bool build      = buildOnly == null || buildOnly.Contains(drawn.pathId);
            var  riverWatch = System.Diagnostics.Stopwatch.StartNew();   // [GenerateTimingDbg]
            bool isMain     = drawn.segmentType == LevelSelectDesignerData.SegmentType.MainRiver;
            var  parent     = isMain ? mainVisuals : branches;

            // Split where the river is drawn through a pool, so each leg meets it at an end.
            // Legs are made as each path comes up, not all up front: an earlier river's
            // junction writes its branch's side flags, and a copy made before that would miss it.
            foreach (var path in PoolLegs(drawn))
            {
                // Collect ALL mid-path junctions for this path, sorted by node index
                var pathJunctions = effectiveJunctions
                    .Where(j => { int idx = path.nodeIds.IndexOf(j.nodeId);
                                  return idx > 0 && idx < path.nodeIds.Count - 1; })
                    .OrderBy(j => path.nodeIds.IndexOf(j.nodeId))
                    .ToList();

                if (pathJunctions.Count > 0)
                    GenerateJunctionSplit(path, pathJunctions, parent, build);
                else
                    GenerateSimpleSegment(path, parent, build);
                if (build) built++;
            }

            // The square hub at each crossroads this river runs through, between its legs.
            if (build) BuildCrossroadsHubsOn(drawn, parent);

            if (build) genTiming?.Piece("Rivers", PathDisplayName(drawn), riverWatch);
        }
        return built;
    }

    /// <summary>
    /// The object a river segment is built on. When it isn't being built this time, a stand-in
    /// left out of the scene and the undo history, standing where the real one would, so its
    /// curve is worked out in the very same space; the caller destroys it.
    /// </summary>
    private static GameObject NewSegmentObject(string name, GameObject parent, bool build)
    {
        if (build)
        {
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Generate Segment");
            go.transform.SetParent(parent.transform, false);
            return go;
        }

        var standIn = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        standIn.transform.SetPositionAndRotation(parent.transform.position, parent.transform.rotation);
        standIn.transform.localScale = parent.transform.lossyScale;
        return standIn;
    }

    // ─────────────────────────────────────────────
    // CLEARING
    // ─────────────────────────────────────────────

    // Each river's segments (a river drawn through a pool has one per leg), found by the run
    // records they carry, and by name for any left without one.
    private void ClearRiverObjects(HashSet<string> rivers, GameObject mainVisuals, GameObject branches)
    {
        var doomed = new HashSet<GameObject>();
        bool UnderRivers(Transform t) => t != null && (t.parent == mainVisuals.transform || t.parent == branches.transform);

        foreach (var record in FindObjectsByType<RiverRunMesh>(FindObjectsSortMode.None))
        {
            if (string.IsNullOrEmpty(record.pathId)) continue;
            string drawn = record.pathId.Split('#')[0];   // a leg's ID is "<pathId>#pool<k>"
            if (!rivers.Contains(drawn)) continue;
            var seg = record.transform.parent;
            doomed.Add(UnderRivers(seg) ? seg.gameObject : record.gameObject);
        }

        var names = _data.paths.Where(p => p != null && rivers.Contains(p.pathId) && !string.IsNullOrEmpty(p.segmentId))
                               .Select(p => p.segmentId).ToList();
        foreach (var root in new[] { mainVisuals.transform, branches.transform })
            foreach (Transform child in root)
                if (child.GetComponentInChildren<RiverRunMesh>(true) == null &&
                    names.Exists(n => child.name == n || child.name.StartsWith(n + "_Pool")))
                    doomed.Add(child.gameObject);

        foreach (var go in doomed)
            if (go != null) Undo.DestroyObjectImmediate(go);
    }

    // One pool's object, and the tower on it (the tower is rebuilt after the pool).
    private void ClearPoolObject(LevelSelectDesignerData.DesignerPool pool, GameObject poolsGO)
    {
        string poolName = PoolMeshName(pool);
        var    record   = FindObjectsByType<RiverPoolMesh>(FindObjectsSortMode.None).FirstOrDefault(r => r.meshAssetName == poolName);
        GameObject root = null;
        if (record != null)
            root = record.transform.parent != null && record.transform.parent.parent == poolsGO.transform
                 ? record.transform.parent.gameObject : record.gameObject;
        else
        {
            var named = poolsGO.transform.Find(poolName);
            if (named != null) root = named.gameObject;
        }
        if (root != null) Undo.DestroyObjectImmediate(root);
    }

    // Pools whose pool is gone from the data.
    private void RemoveLeftoverPools()
    {
        var poolsGO = FindParent("RIVERPOOLS");
        if (poolsGO == null) return;
        var wanted = new HashSet<string>(_data.pools.Where(p => p != null && !string.IsNullOrEmpty(p.nodeId)).Select(PoolMeshName));
        foreach (var record in FindObjectsByType<RiverPoolMesh>(FindObjectsSortMode.None))
        {
            if (record == null || string.IsNullOrEmpty(record.meshAssetName) || wanted.Contains(record.meshAssetName)) continue;
            if (!record.meshAssetName.StartsWith("RiverPool_")) continue;
            Transform root = record.transform.parent == poolsGO.transform ? record.transform
                           : record.transform.parent != null && record.transform.parent.parent == poolsGO.transform
                           ? record.transform.parent : null;
            if (root != null) Undo.DestroyObjectImmediate(root.gameObject);   // only what GENERATE put under RIVERPOOLS
        }
    }

    // The head, wall and archways of arenas gone from the data.
    private void RemoveLeftoverArenas()
    {
        bool Gone(string nodeId) => !_data.arenas.Exists(a => a != null && a.nodeId == nodeId);
        var doomed = new HashSet<GameObject>();
        foreach (var t in FindObjectsByType<LevelSelectDesignerArenaTag>(FindObjectsSortMode.None))   if (Gone(t.nodeId)) doomed.Add(t.gameObject);
        foreach (var w in FindObjectsByType<LevelSelectArenaWallMesh>(FindObjectsSortMode.None))      if (Gone(w.nodeId)) doomed.Add(w.gameObject);
        foreach (var a in FindObjectsByType<LevelSelectArenaArchwayMesh>(FindObjectsSortMode.None))   if (Gone(a.nodeId)) doomed.Add(a.gameObject);
        foreach (var go in doomed) if (go != null) Undo.DestroyObjectImmediate(go);
    }

    // Lakes gone from the data.
    private void RemoveLeftoverLakes()
    {
        foreach (var record in FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None))
            if (record != null && _data.LakeById(record.lakeId) == null)
                Undo.DestroyObjectImmediate(record.gameObject);
    }

    // ─────────────────────────────────────────────
    // ONE LAKE
    // ─────────────────────────────────────────────

    /// <summary>
    /// Builds one lake against the rivers as they now arrive at it: a new one from scratch, an
    /// existing one in place.
    /// </summary>
    private void RegenerateLake(LevelSelectDesignerData.DesignerLake lake, GameObject lakesGO)
    {
        var record = FindObjectsByType<RiverLakeMesh>(FindObjectsSortMode.None).FirstOrDefault(r => r.lakeId == lake.id);
        if (record == null) { GenerateLake(lake, lakesGO); return; }

        var origin = LakeOrigin(lake);
        Undo.RecordObject(record.transform, "Generate Lake");
        record.transform.position = origin;
        Undo.RecordObject(record, "Generate Lake");
        record.arrivals = LakeArrivals(lake, origin);
        EditorUtility.SetDirty(record);

        BuildLakeObjects(lake, record);
        _lakeBuiltFrom[lake.id] = LakeSignature(lake);
    }
}

#endif
