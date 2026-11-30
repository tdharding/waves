using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// GENERATE: bakes the interior into the open scene, under one INTERIOR root carrying the
/// <see cref="InteriorLevel"/> the game reads at the start of play. Everything under the root is
/// cleared and built afresh each time; the meshes are saved as assets in the interior's own folder
/// and refilled in place, so the scene keeps pointing at the same ones.
///
/// The pieces are built by Level Select's builders and shaded by its stone: walls by the wall
/// builder, freestanding structures and outposts by the outpost and round-structure builders,
/// towers by the lollipop builder, fish bowl towers by the soul fish bowl builder. Each stands on
/// the water and goes down the Depth Below Water.
///
/// Walls, structures, outposts and fish bowl towers collide as they are drawn, so the boat
/// stops at them.
/// </summary>
public partial class InternalEnvironmentDesigner
{
    private const string RootName        = "INTERIOR";
    private const string WallsChild      = "WALLS";
    private const string PipesChild      = "PIPES";
    private const string StructuresChild = "STRUCTURES";
    private const string OutpostsChild   = "OUTPOSTS";
    private const string WhirlpoolsChild = "WHIRLPOOLS";
    private const string FishBowlsChild  = "FISHBOWLTOWERS";

    private const string GeneratedRoot = "Assets/Prefab/InteriorPrefabs/Generated";

    private HashSet<string> _meshesThisGenerate;

    private string MeshFolder => $"{GeneratedRoot}/{Sanitise(_data.name)}";

    // The stone the pieces are built with — the shared core's (the NomKabar Structure Material Tuner's while it drives).
    private RiverRunShadingSettings StoneShading => StoneShadingForBuild;

    // ─────────────────────────────────────────────
    // FOR THE SHARED CORE — meshes and Lock Generate
    // ─────────────────────────────────────────────

    protected override string GeneratedMeshPath(string name) => $"{MeshFolder}/{Sanitise(name)}.asset";

    // Live rebuilds (walls) save their meshes between GENERATEs too, so the folder is made first.
    protected override Mesh SaveGeneratedMesh(string name, Mesh mesh)
    {
        if (mesh == null || _data == null) return null;
        EnsureFolder(MeshFolder);
        var saveWatch = System.Diagnostics.Stopwatch.StartNew();   // [GenerateTimingDbg]
        var saved     = SaveMesh(name, mesh);
        NoteMeshSave(saveWatch, saved);
        return saved;
    }

    protected override string GenerateLockedPrefKey     => "InteriorDesigner.GenerateLocked";
    protected override string GenerateChangesPrefPrefix => "InteriorDesigner.GenerateChanges.";
    protected override string DesignerLogTag            => "[Interior Designer]";

    // The shared core's live rebuilds (walls, pipes), and the interior's own pieces and level
    // settings (InternalEnvironmentDesigner.LiveRebuild.cs).
    private static readonly string[] HeldChangeGroupOrder =
        { "Walls", "Pipes", "Structures", "Outposts", "Whirlpools", "Fish Bowl Towers", "Level", FullGenerateGroup };
    protected override IReadOnlyList<string> HeldChangeGroups => HeldChangeGroupOrder;

    protected override bool TryGetHeldChangeKind(string kind, out string group, out int order)
    {
        bool known = LiveHeldKinds.TryGetValue(kind, out var k);
        group = known ? k.group : null;
        order = known ? k.order : 0;
        return known;
    }

    protected override string HeldChangeLabel(HeldChange c) => LiveHeldLabel(c.kind, c.id);
    protected override void   RunHeldChange(HeldChange c)  => RebuildPiece(c.kind, c.id);
    protected override void   GenerateEverything()         => Generate();

    /// <summary>The Regenerate panel's pieces, in its order. Built only once INTERIOR is generated.</summary>
    protected override void AddRegeneratePieces(List<RegeneratePiece> pieces)
    {
        AddCoreRegeneratePieces(pieces);
        foreach (var s in _data.structures)
            if (s != null && !string.IsNullOrEmpty(s.structureId)) pieces.Add(new RegeneratePiece("Structures", StructureKind, s.structureId));
        foreach (var o in _data.outposts)
            if (o != null && !string.IsNullOrEmpty(o.outpostId)) pieces.Add(new RegeneratePiece("Outposts", OutpostKind, o.outpostId));
        foreach (var w in _data.whirlpools)
            if (w != null && !string.IsNullOrEmpty(w.whirlpoolId)) pieces.Add(new RegeneratePiece("Whirlpools", WhirlpoolKind, w.whirlpoolId));
        foreach (var f in _data.fishBowls)
            if (f != null && !string.IsNullOrEmpty(f.fishBowlId)) pieces.Add(new RegeneratePiece("Fish Bowl Towers", FishBowlKind, f.fishBowlId));
        pieces.Add(new RegeneratePiece("Level", LevelKind, ""));
    }

    // ─────────────────────────────────────────────
    // GENERATE
    // ─────────────────────────────────────────────

    private void Generate()
    {
        if (_data == null) return;

        if (!LinkedSceneReadyToGenerate()) return;   // only into the interior's own scene (core)

        if (_isDrawingWall) FinishDrawingWall();
        if (_isDrawingPipe) FinishDrawingPipe();
        _so?.ApplyModifiedProperties();
        UseComplexity();   // built with this interior's Procedural Generation > Complexity counts

        if (_data.stoneMaterial == null)
            Debug.LogWarning("[Interior Designer] No Stone Material set (Level) — the pieces will be built without one.", _data);

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Generate Interior");

        // GENERATE builds everything, Lock Generate or not.
        using var lockBypass = new GenerateLockBypassScope(this);
        using var genTiming  = new GenerateTiming("Interior GENERATE");   // [GenerateTimingDbg]

        var root = GameObject.Find(RootName);
        if (root == null)
        {
            root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Generate Interior");
        }
        Undo.RecordObject(root.transform, "Generate Interior");
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        root.transform.localScale = Vector3.one;

        foreach (var name in new[] { WallsChild, PipesChild, StructuresChild, OutpostsChild, WhirlpoolsChild, FishBowlsChild })
        {
            var old = root.transform.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }

        EnsureFolder(MeshFolder);
        _meshesThisGenerate = new HashSet<string>();
        genTiming.Step("Clear scene");

        GenerateWalls(Child(root, WallsChild));   // the shared wall tool's building
        genTiming.Step("Walls");
        GeneratePipes(Child(root, PipesChild));   // the shared pipe tool's building
        genTiming.Step("Pipes");
        GenerateStructures(Child(root, StructuresChild));
        genTiming.Step("Structures");
        GenerateOutposts(Child(root, OutpostsChild));
        genTiming.Step("Outposts");
        var whirlpools = Child(root, WhirlpoolsChild);
        GenerateWhirlpools(whirlpools);
        genTiming.Step("Whirlpools");
        GenerateFishBowls(Child(root, FishBowlsChild));
        genTiming.Step("Fish bowls");

        RemoveStaleMeshes();
        genTiming.Step("Remove stale meshes");

        var level = root.GetComponent<InteriorLevel>();
        if (level == null) level = Undo.AddComponent<InteriorLevel>(root);
        Undo.RecordObject(level, "Generate Interior");
        FillLevel(level, whirlpools.transform);
        EditorUtility.SetDirty(level);

        var wavePlane = FindWavePlane();
        if (wavePlane != null)
        {
            Undo.RecordObject(wavePlane.transform, "Generate Interior");
            level.ApplyWater(wavePlane);
        }
        else Debug.LogWarning("[Interior Designer] No wave plane found in the scene — the water was not laid out. " +
                              "Add an InteriorDataController with its Wave Plane Object set.");

        if (FindAnyObjectByType<InteriorDataController>() == null)
            Debug.LogWarning("[Interior Designer] The open scene has no InteriorDataController, so it will not start as an interior.");

        genTiming.Step("Level + water");
        AssetDatabase.SaveAssets();
        genTiming.Step("Save assets");
        EditorSceneManager.MarkSceneDirty(root.scene);
        Undo.CollapseUndoOperations(group);
        genTiming.Step("Undo collapse");
        ClearHeldChanges();   // everything is up to date
        RememberLiveBuilt();  // and every piece is as built
        ShowNotification(new GUIContent("Generated"));
    }

    private void Playtest()
    {
        if (EditorApplication.isPlaying) return;
        Generate();
        EditorApplication.delayCall += EditorApplication.EnterPlaymode;   // once this GUI pass is done
    }

    /// <summary>What the game reads at the start of play — baked, so play never reads the designer's data.</summary>
    private void FillLevel(InteriorLevel level, Transform whirlpools)
    {
        level.designerData    = _data;
        level.waterlineY      = _data.waterlineY;
        level.wavePreset      = _data.wavePreset;
        level.structurePreset = _data.structurePreset;
        level.cameraProfile   = _data.cameraProfile;
        level.boatStart       = _data.boatStart;
        level.boatHeading     = _data.boatHeading;
        level.whirlpools      = whirlpools;
        level.whirlpoolDepth  = _data.whirlpoolDepth;
        level.whirlpoolSwirl  = _data.whirlpoolSwirl;

        if (WaterFromOuterWall(out var centre, out float width, out float radius))
        {
            level.waterCentre = centre;
            level.waterWidth  = width;
            level.waterRadius = radius;
        }
        else Debug.LogWarning("[Interior Designer] No Outer Wall ticked — the water keeps its last size.", _data);
    }

    private GameObject FindWavePlane()
    {
        var controller = FindAnyObjectByType<InteriorDataController>();
        if (controller != null)
        {
            var plane = new SerializedObject(controller).FindProperty("wavePlaneObject")?.objectReferenceValue as GameObject;
            if (plane != null) return plane;
        }
        var gen = FindAnyObjectByType<WaveMeshGenerator>();
        return gen != null ? gen.gameObject : null;
    }

    // ─────────────────────────────────────────────
    // FREESTANDING STRUCTURES
    // ─────────────────────────────────────────────

    private void GenerateStructures(GameObject parent)
    {
        foreach (var s in _data.structures)
            if (s != null) BuildStructure(s, parent);
    }

    private static string StructureName(InteriorStructure s) => $"Structure_{Sanitise(s.structureId)}";

    /// <summary>One freestanding structure under <paramref name="parent"/> (also the live rebuild's).</summary>
    private void BuildStructure(InteriorStructure s, GameObject parent)
    {
        // The freestanding structures' own parts in the NomKabar Structure Material Tuner.
        var shading = RiverRunShadingSettings.ForStructure(StoneShading);

        var lollipop = s.top == InteriorStructureTop.LollipopTower && s.towerPreset != null
                     ? s.towerPreset.Build().Scaled(s.towerScale) : null;

        // A block is built with z running from 0 to its depth, so its centre is half a depth in;
        // a round column is built round its centre.
        var     rot    = Quaternion.Euler(0f, s.turn, 0f);
        Vector3 centre = s.IsRound ? Vector3.zero : new Vector3(0f, 0f, s.depth * 0.5f);
        Vector3 at     = new Vector3(s.positionXZ.x, _data.waterlineY, s.positionXZ.y) - rot * centre;

        var built = s.IsRound
            ? RoundStructureMesh.Build(s.radius, s.height, _data.depthBelowWater, 0f, 0f, lollipop, Vector2.zero, shading)
            : InstallationOutpostMesh.Build(s.width, s.depth, s.height, _data.depthBelowWater, 0f, 0f, lollipop, Vector2.zero, shading);

        string name = StructureName(s);
        var    mesh = SaveMesh(name, built);
        if (mesh == null) return;

        var go = NewChild(parent, name, at, rot);
        SetMesh(go, mesh, _data.stoneMaterial, collide: true);
        ApplyFogRepel(go, s.fogRepel, recordUndo: false, aboveY: _data.waterlineY);   // DesignerCore

        // Its lollipop's Pipe Connector sockets, where the mesh stood it (DesignerCore).
        if (lollipop != null)
            MarkPipeSockets(go, name, lollipop, s.IsRound
                ? RoundStructureMesh.TowerBases(s.radius, s.height, 0f, 0f, Vector2.zero, default, 0.2f)
                : InstallationOutpostMesh.TowerBases(s.width, s.depth, s.height, 0f, 0f, Vector2.zero, default, 0.2f));
    }

    // ─────────────────────────────────────────────
    // OUTPOSTS
    // ─────────────────────────────────────────────

    private void GenerateOutposts(GameObject parent)
    {
        foreach (var o in _data.outposts)
            if (o != null) BuildOutpost(o, parent);
    }

    private static string OutpostName(InteriorOutpost o) => $"Outpost_{Sanitise(o.outpostId)}";

    /// <summary>One outpost under <paramref name="parent"/> (also the live rebuild's). No preset, nothing built.</summary>
    private void BuildOutpost(InteriorOutpost o, GameObject parent)
    {
        var shading  = StoneShading;
        var material = _data.outpostMaterial != null ? _data.outpostMaterial : _data.stoneMaterial;

        var p = o.preset;
        if (p == null) return;
        float k = o.scale;

        if (p.towerKind == LevelSelectDesignerData.TowerKind.Turret)
            Debug.LogWarning($"[Interior Designer] Outpost {o.outpostId}: its preset has a turret — " +
                             "turrets aren't built in interiors yet, so it stands without one.", p);

        LollipopTower lollipop = null;
        if (p.towerKind == LevelSelectDesignerData.TowerKind.Lollipop)
        {
            var tower = p.towerPreset != null ? p.towerPreset.Build() : p.tower;
            lollipop = tower?.Scaled(k * p.towerScale);   // the preset's Placement Scale, then the outpost's own
        }

        var columns = new InstallationOutpostMesh.Columns
        {
            plusX         = p.columnDownstream,
            minusX        = p.columnUpstream,
            towerOnPlusX  = p.towerOnDownstream,
            towerOnMinusX = p.towerOnUpstream,
        };

        var built = InstallationOutpostMesh.Build(
            p.width * k, p.depth * k, p.height * k, _data.depthBelowWater,
            p.wallThickness * k, p.wallHeight * k,
            lollipop, p.towerOffset * k, shading,
            columns, p.columnRadius * k, p.columnHeight * k);

        string name = OutpostName(o);
        var    mesh = SaveMesh(name, built);
        if (mesh == null) return;

        // Built with z running from 0 to its depth: its centre is half a depth in.
        var     rot = Quaternion.Euler(0f, o.turn, 0f);
        Vector3 at  = new Vector3(o.positionXZ.x, _data.waterlineY, o.positionXZ.y)
                    - rot * new Vector3(0f, 0f, p.depth * k * 0.5f);

        var go = NewChild(parent, name, at, rot);
        SetMesh(go, mesh, material, collide: true);
        ApplyFogRepel(go, o.fogRepel, recordUndo: false, aboveY: _data.waterlineY);   // DesignerCore

        // Its lollipop's Pipe Connector sockets, where the mesh stood it (DesignerCore).
        if (lollipop != null)
            MarkPipeSockets(go, name, lollipop, InstallationOutpostMesh.TowerBases(
                p.width * k, p.depth * k, p.height * k, p.wallThickness * k, p.wallHeight * k,
                p.towerOffset * k, columns, p.columnHeight * k));
    }

    // ─────────────────────────────────────────────
    // WHIRLPOOLS
    // ─────────────────────────────────────────────

    /// <summary>
    /// One child per whirlpool, as the grid levels lay them for the whirlpool manager: on the water,
    /// scaled to its radius, with the whirlpool's trigger.
    /// </summary>
    private void GenerateWhirlpools(GameObject parent)
    {
        int count = Mathf.Min(_data.whirlpools.Count, InteriorDesignerData.MaxWhirlpools);
        for (int i = 0; i < count; i++)
            if (_data.whirlpools[i] != null) BuildWhirlpool(_data.whirlpools[i], parent);
    }

    private static string WhirlpoolName(InteriorWhirlpool w) => $"Whirlpool_{Sanitise(w.whirlpoolId)}";

    /// <summary>One whirlpool under <paramref name="parent"/> (also the live rebuild's).</summary>
    private void BuildWhirlpool(InteriorWhirlpool w, GameObject parent)
    {
        var go = NewChild(parent, WhirlpoolName(w),
                          new Vector3(w.positionXZ.x, _data.waterlineY, w.positionXZ.y), Quaternion.identity);
        go.transform.localScale = Vector3.one * w.radius;
        var trigger = go.AddComponent<WhirlpoolExitTrigger>();
        trigger.triggerRadius = w.radius;
    }

    // ─────────────────────────────────────────────
    // FISH BOWL TOWERS
    // ─────────────────────────────────────────────

    /// <summary>The soul fish bowl's body (base tiers and column) on the root, its bowl on a "Bowl" child.</summary>
    private void GenerateFishBowls(GameObject parent)
    {
        foreach (var f in _data.fishBowls)
            if (f != null) BuildFishBowl(f, parent);
    }

    private static string FishBowlName(InteriorFishBowl f) => $"FishBowlTower_{Sanitise(f.fishBowlId)}";

    /// <summary>One fish bowl tower under <paramref name="parent"/> (also the live rebuild's). No preset, nothing built.</summary>
    private void BuildFishBowl(InteriorFishBowl f, GameObject parent)
    {
        if (f.preset == null) return;
        var shading = StoneShading;

        var    placed = f.preset.Build().Scaled(f.scale);
        string name   = FishBowlName(f);
        var    body   = SaveMesh(name,           placed.BuildBody(shading, _data.depthBelowWater));
        var    bowl   = SaveMesh(name + "_Bowl", placed.BuildBowl(0f, shading));
        if (body == null || bowl == null) return;

        var go = NewChild(parent, name, new Vector3(f.positionXZ.x, _data.waterlineY, f.positionXZ.y), Quaternion.identity);
        SetMesh(go, body, _data.stoneMaterial, collide: true);
        MeshPiece(go, "Bowl", bowl, _data.stoneMaterial);
        ApplyFogRepel(go, f.fogRepel, recordUndo: false, aboveY: _data.waterlineY);   // DesignerCore
    }

    // ─────────────────────────────────────────────
    // SCENE AND MESH HELPERS
    // ─────────────────────────────────────────────

    // True while a live rebuild builds (InternalEnvironmentDesigner.LiveRebuild.cs): the scene just
    // follows the data then, so nothing goes on the undo list — an undo of the edit rebuilds it back.
    private bool _buildingLive;

    private GameObject Child(GameObject parent, string name)
        => NewChild(parent, name, parent.transform.position, Quaternion.identity);

    private GameObject NewChild(GameObject parent, string name, Vector3 position, Quaternion rotation)
    {
        var go = new GameObject(name);
        if (!_buildingLive) Undo.RegisterCreatedObjectUndo(go, "Generate Interior");
        go.transform.SetParent(parent.transform, false);
        go.transform.SetPositionAndRotation(position, rotation);
        return go;
    }

    private GameObject MeshPiece(GameObject parent, string name, Mesh mesh, Material material)
    {
        var go = new GameObject(name);
        if (!_buildingLive) Undo.RegisterCreatedObjectUndo(go, "Generate Interior");
        go.transform.SetParent(parent.transform, false);
        SetMesh(go, mesh, material, collide: false);
        return go;
    }

    private static void SetMesh(GameObject go, Mesh mesh, Material material, bool collide)
    {
        go.AddComponent<MeshFilter>().sharedMesh       = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = material;
        if (collide) go.AddComponent<MeshCollider>().sharedMesh = mesh;
    }

    /// <summary>
    /// Saves a built mesh in the interior's folder. An asset already there is refilled in place,
    /// channel by channel — every UV channel the builders fill, read back whole — so the scene keeps
    /// pointing at it and nothing the stone shading carries is dropped.
    /// </summary>
    private Mesh SaveMesh(string name, Mesh mesh)
    {
        if (mesh == null) return null;

        string path = $"{MeshFolder}/{Sanitise(name)}.asset";
        _meshesThisGenerate?.Add(path);

        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            mesh.name = name;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        var carried = new List<Vector4>();
        existing.Clear();
        existing.indexFormat = mesh.indexFormat;
        existing.SetVertices(mesh.vertices);
        existing.SetNormals(mesh.normals);
        existing.SetUVs(0, mesh.uv);
        for (int channel = 1; channel <= 3; channel++)
        {
            mesh.GetUVs(channel, carried);
            if (carried.Count > 0) existing.SetUVs(channel, carried);
        }
        existing.SetTriangles(mesh.triangles, 0);
        existing.RecalculateBounds();
        existing.name = name;
        EditorUtility.SetDirty(existing);
        DestroyImmediate(mesh);
        return existing;
    }

    /// <summary>Meshes in the interior's folder that nothing was built from this time — a piece deleted since.</summary>
    private void RemoveStaleMeshes()
    {
        if (_meshesThisGenerate == null || !AssetDatabase.IsValidFolder(MeshFolder)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:Mesh", new[] { MeshFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!_meshesThisGenerate.Contains(path)) AssetDatabase.DeleteAsset(path);
        }
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = System.IO.Path.GetDirectoryName(path)?.Replace('\\', '/');
        if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
    }

    private static string Sanitise(string raw)
    {
        if (string.IsNullOrEmpty(raw)) return "Unnamed";
        var sb = new System.Text.StringBuilder(raw.Length);
        foreach (char c in raw) sb.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
        return sb.ToString();
    }
}

#endif
