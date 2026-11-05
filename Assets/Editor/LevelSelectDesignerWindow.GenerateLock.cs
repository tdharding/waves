using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lock Generate — the lock beside GENERATE. While it is on, edits only change the designer's
/// data: moving wall or pipe nodes, value fields, the height ⟳ and every other live rebuild of a
/// piece (runs, pools, towers, spikes, outposts, walls, pipes, landscape...) leave the scene as
/// it is.
///
/// Every rebuild held back goes on the Changes list, one entry per piece, and turns GENERATE
/// amber. Clicking amber GENERATE opens the list grouped by kind (Pipes, Walls...): tick what to
/// build and Generate Ticked runs only those rebuilds — the same ones live editing would have run
/// — or Generate Everything runs the full GENERATE. The list is kept per data asset through
/// lifting the lock, recompiles and restarts, until its entries are generated. The lock itself is
/// remembered across restarts.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    private const string GenerateLockedPref    = "LevelSelectDesigner.GenerateLocked";
    private const string GenerateChangesPref   = "LevelSelectDesigner.GenerateChanges.";

    private static bool GenerateLocked
    {
        get => EditorPrefs.GetBool(GenerateLockedPref, false);
        set => EditorPrefs.SetBool(GenerateLockedPref, value);
    }

    // Set while Generate (or Generate Ticked) runs, so the rebuilds it calls go through.
    private bool _generateLockBypass;

    private readonly struct GenerateLockBypassScope : System.IDisposable
    {
        private readonly LevelSelectDesignerWindow _window;
        private readonly bool _was;
        public GenerateLockBypassScope(LevelSelectDesignerWindow window)
        {
            _window = window;
            _was    = window._generateLockBypass;
            window._generateLockBypass = true;
        }
        public void Dispose() => _window._generateLockBypass = _was;
    }

    // ─────────────────────────────────────────────
    // THE CHANGES LIST
    // ─────────────────────────────────────────────

    // One held rebuild: the rebuild's name, the piece it was for ("" = all of them), and any
    // setting it was called with. Stored as "kind|id|extra" lines in EditorPrefs.
    private readonly struct HeldChange
    {
        public readonly string kind, id, extra;
        public HeldChange(string kind, string id, string extra) { this.kind = kind; this.id = id ?? ""; this.extra = extra ?? ""; }
        public string Key => kind + "|" + id + "|" + extra;
        public static HeldChange Parse(string key)
        {
            var p = key.Split('|');
            return new HeldChange(p[0], p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "");
        }
    }

    // What group each rebuild shows under, and the order Generate Ticked runs them in — the
    // ground first, then the runs, what stands on them, the pieces, and last the landscape
    // traced round all of it.
    private static readonly Dictionary<string, (string group, int order)> HeldChangeKinds = new()
    {
        { "ApplyLandscapeHeight",       ("Landscape",       0) },
        { "ApplyLandscapeSubdivisions", ("Landscape",       0) },
        { "ApplyRunType",               ("Rivers",          1) },
        { "RebuildRunMeshes",           ("Rivers",          2) },
        { "RebuildPoolMeshes",          ("Rivers",          3) },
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
        { "RebuildWall",                ("Walls",           8) },
        { "RebuildPipe",                ("Pipes",           8) },
        { "RebuildSpikes",              ("Spikes",          8) },
        { "RebuildSpike",               ("Spikes",          8) },
        { "RebuildNomKabarTrees",       ("Trees",           8) },
        { "RebuildNomKabarTree",        ("Trees",           8) },
        { "RebuildBlobStructures",      ("Blob Structures", 8) },
        { "RebuildBlobStructure",       ("Blob Structures", 8) },
        { "RebuildStructureSpheres",    ("Structure Spheres", 8) },
        { "RebuildStructureSphere",     ("Structure Spheres", 8) },
        { "RebuildStructures",          ("Structures",      8) },
        { "RebuildStructure",           ("Structures",      8) },
        { "RebuildFogZones",            ("Fog Zones",       8) },
        { "RebuildFogZone",             ("Fog Zones",       8) },
        { "RefreshLandscapeInfluence",  ("Landscape",       9) },
        { FullGenerateKind,             (FullGenerateGroup, 10) },
    };

    // Node heights only reach the scene through a full GENERATE (see QueueLiveRegenerate).
    private const string FullGenerateKind  = "FullGenerate";
    private const string FullGenerateGroup = "Needs full GENERATE";

    private static readonly string[] HeldChangeGroupOrder =
    {
        "Rivers", "Arenas", "Outposts", "Towers", "Walls", "Pipes", "Spikes", "Trees",
        "Blob Structures", "Structures", "Fog Zones", "Landscape", FullGenerateGroup,
    };

    private List<string> _heldChanges;
    private string       _heldChangesKey;

    // Kept per data asset, so another world's held-back edits don't turn this one amber.
    private string HeldChangesPrefKey
    {
        get
        {
            string guid = _data != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_data)) : null;
            return string.IsNullOrEmpty(guid) ? null : GenerateChangesPref + guid;
        }
    }

    private List<string> HeldChanges
    {
        get
        {
            string key = HeldChangesPrefKey;
            if (_heldChanges == null || key != _heldChangesKey)
            {
                _heldChangesKey = key;
                string saved = key != null ? EditorPrefs.GetString(key, "") : "";
                _heldChanges = saved.Split('\n').Where(s => s.Length > 0).ToList();
            }
            return _heldChanges;
        }
    }

    private void SaveHeldChanges()
    {
        if (_heldChangesKey == null) return;
        if (_heldChanges.Count == 0) EditorPrefs.DeleteKey(_heldChangesKey);
        else EditorPrefs.SetString(_heldChangesKey, string.Join("\n", _heldChanges));
    }

    /// <summary>True while edits held back by the lock are waiting: GENERATE shows amber.</summary>
    private bool GenerateOutOfDate => HeldChanges.Count > 0;

    /// <summary>
    /// True when a live rebuild must wait for GENERATE: the lock is on and this isn't a Generate.
    /// Puts the rebuild on the Changes list — <paramref name="kind"/> is the rebuild, <paramref name="id"/>
    /// the piece ("" for all of them; null when there is no piece, so nothing to list). Put at the
    /// top of a rebuild, before it touches the scene.
    /// </summary>
    private bool HeldByGenerateLock(string kind, string id = "", string extra = "")
    {
        if (!GenerateLocked || _generateLockBypass) return false;
        if (id != null) AddHeldChange(kind, id, extra);
        return true;
    }

    /// <summary>Puts a rebuild on the Changes list (once), lock or no lock.</summary>
    private void AddHeldChange(string kind, string id = "", string extra = "")
    {
        string key = new HeldChange(kind, id, extra).Key;
        var list = HeldChanges;
        if (list.Contains(key)) return;
        list.Add(key);
        SaveHeldChanges();
        Repaint();
    }

    /// <summary>Called at the end of a full Generate: everything is up to date.</summary>
    private void ClearHeldChanges()
    {
        if (HeldChanges.Count == 0) return;
        _heldChanges.Clear();
        SaveHeldChanges();
    }

    // ─────────────────────────────────────────────
    // LABELS AND REPLAY
    // ─────────────────────────────────────────────

    private static string HeldChangeGroup(HeldChange c)
        => HeldChangeKinds.TryGetValue(c.kind, out var k) ? k.group : FullGenerateGroup;

    private static int HeldChangeOrder(HeldChange c)
        => HeldChangeKinds.TryGetValue(c.kind, out var k) ? k.order : 10;

    private string HeldChangeLabel(HeldChange c)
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
            case "ApplyLandscapeHeight":       return "Landscape height";
            case "ApplyLandscapeSubdivisions": return "Landscape subdivisions";
            case "RefreshLandscapeInfluence":  return "River influence on the landscape";
            case "ApplyRunType":               return "Run type — " + Path(c.id);
            case "RebuildRunMeshes":           return "Run meshes — " + River(c.id);
            case "RebuildPoolMeshes":          return "Pool meshes — " + River(c.id);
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
            case "RebuildWall":                return Of(_data.walls, w => w.wallId == c.id, "Wall");
            case "RebuildPipe":                return Of(_data.pipes, p => p.pipeId == c.id, "Pipe");
            case "RebuildSpikes":              return "Every spike";
            case "RebuildSpike":               return Of(_data.spikes, s => s.spikeId == c.id, "Spike");
            case "RebuildNomKabarTrees":       return "Every tree";
            case "RebuildNomKabarTree":        return Of(_data.nomKabarTrees, t => t.treeId == c.id, "Tree");
            case "RebuildBlobStructures":      return "Every blob structure";
            case "RebuildBlobStructure":       return Of(_data.blobStructures, b => b.blobId == c.id, "Blob");
            case "RebuildStructureSpheres":    return "Every structure sphere";
            case "RebuildStructureSphere":     return Of(_data.structureSpheres, s => s.sphereId == c.id, "Sphere");
            case "RebuildStructures":          return "Every structure";
            case "RebuildStructure":           return Of(_data.structures, s => s.structureId == c.id, "Structure");
            case "RebuildFogZones":            return "Every fog zone";
            case "RebuildFogZone":             return Of(_data.fogZones, z => z.zoneId == c.id, "Fog Zone");
            case FullGenerateKind:             return "Node heights";
        }
        return c.kind;
    }

    /// <summary>Runs one held rebuild against the data as it stands now. A deleted piece is skipped.</summary>
    private void RunHeldChange(HeldChange c)
    {
        string id = c.id;
        string orNull = id.Length == 0 ? null : id;
        var pool  = _data.pools.Find(p => p.nodeId == id);
        switch (c.kind)
        {
            case "ApplyLandscapeHeight":       ApplyLandscapeHeight(); break;
            case "ApplyLandscapeSubdivisions": ApplyLandscapeSubdivisions(); break;
            case "RefreshLandscapeInfluence":  RefreshLandscapeInfluence(c.extra != "False"); break;
            case "ApplyRunType":               ApplyRunType(_data.paths.Find(p => p.pathId == id)); break;
            case "RebuildRunMeshes":           RebuildRunMeshes(orNull); break;
            case "RebuildPoolMeshes":          RebuildPoolMeshes(orNull); break;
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
            case "RebuildWall":                RebuildWall(_data.walls.Find(w => w.wallId == id)); break;
            case "RebuildPipe":                RebuildPipe(_data.pipes.Find(p => p.pipeId == id)); break;
            case "RebuildSpikes":              RebuildSpikes(); break;
            case "RebuildSpike":               RebuildSpike(_data.spikes.Find(s => s.spikeId == id)); break;
            case "RebuildNomKabarTrees":       RebuildNomKabarTrees(); break;
            case "RebuildNomKabarTree":        RebuildNomKabarTree(_data.nomKabarTrees.Find(t => t.treeId == id)); break;
            case "RebuildBlobStructures":      RebuildBlobStructures(); break;
            case "RebuildBlobStructure":       RebuildBlobStructure(_data.blobStructures.Find(b => b.blobId == id)); break;
            case "RebuildStructureSpheres":    RebuildStructureSpheres(); break;
            case "RebuildStructureSphere":     RebuildStructureSphere(_data.structureSpheres.Find(s => s.sphereId == id)); break;
            case "RebuildStructures":          RebuildStructures(); break;
            case "RebuildStructure":           RebuildStructure(_data.structures.Find(s => s.structureId == id)); break;
            case "RebuildFogZones":            RebuildFogZones(); break;
            case "RebuildFogZone":             RebuildFogZone(_data.fogZones.Find(z => z.zoneId == id)); break;
        }
    }

    /// <summary>
    /// Generate Ticked: runs the ticked rebuilds, ground first (see <see cref="HeldChangeKinds"/>),
    /// as one undo step, and takes them off the list. A ticked Node heights entry runs the full
    /// Generate instead, which covers everything.
    /// </summary>
    private void GenerateHeldChanges(HashSet<string> ticked)
    {
        if (_data == null || ticked.Count == 0) return;
        var picked = HeldChanges.Where(ticked.Contains).Select(HeldChange.Parse).ToList();
        if (picked.Exists(c => c.kind == FullGenerateKind))
        {
            PruneLooseNodes();
            Generate();
            Repaint();
            return;
        }

        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Generate Changes");
        using (new GenerateLockBypassScope(this))
        {
            foreach (var c in picked.OrderBy(HeldChangeOrder))   // stable: in the order made within a step
            {
                try { RunHeldChange(c); }
                catch (System.Exception ex) { Debug.LogException(ex); }
            }
        }
        Undo.CollapseUndoOperations(undoGroup);

        _heldChanges.RemoveAll(ticked.Contains);
        SaveHeldChanges();
        AssetDatabase.SaveAssets();   // the meshes the rebuilds wrote, as Generate does
        Debug.Log($"[LevelSelectDesigner] Generated {picked.Count} change(s); {_heldChanges.Count} still waiting.");
        Repaint();
    }

    // ─────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────

    /// <summary>The lock toggle drawn beside GENERATE.</summary>
    private void DrawGenerateLockButton()
    {
        bool locked = GenerateLocked;
        var icon    = EditorGUIUtility.IconContent(locked ? "IN LockButton on" : "IN LockButton").image;
        var content = new GUIContent(locked ? " Locked" : " Lock", icon,
            locked ? "Generate is locked: edits change the data only and go on the Changes list. GENERATE still works. Click to lift the lock."
                   : "Lock Generate: hold every live rebuild (moving walls, pipes, value edits...) until GENERATE.");

        var prev = GUI.backgroundColor;
        if (locked) GUI.backgroundColor = new Color(1f, 0.75f, 0.3f);
        if (GUILayout.Button(content, GUILayout.Width(78), GUILayout.Height(30)))
            GenerateLocked = !locked;
        GUI.backgroundColor = prev;
    }

    /// <summary>Opens the Changes list under amber GENERATE.</summary>
    private void ShowGenerateChangesPopup(Rect buttonRect)
        => PopupWindow.Show(buttonRect, new GenerateChangesPopup(this));

    private class GenerateChangesPopup : PopupWindowContent
    {
        private readonly LevelSelectDesignerWindow _window;
        private readonly HashSet<string> _ticked;
        private readonly HashSet<string> _open = new();
        private Vector2 _scroll;

        public GenerateChangesPopup(LevelSelectDesignerWindow window)
        {
            _window = window;
            _ticked = new HashSet<string>(window.HeldChanges);   // everything ticked to start with
        }

        public override Vector2 GetWindowSize()
        {
            int rows = 4 + _window.HeldChanges.Select(k => HeldChangeGroup(HeldChange.Parse(k))).Distinct().Count();
            foreach (var g in _open) rows += _window.HeldChanges.Count(k => HeldChangeGroup(HeldChange.Parse(k)) == g);
            return new Vector2(340, Mathf.Min(520, rows * 21 + 30));
        }

        public override void OnGUI(Rect rect)
        {
            var changes = _window.HeldChanges;
            if (changes.Count == 0 || _window._data == null) { editorWindow.Close(); return; }

            EditorGUILayout.LabelField("Changes waiting", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            var byGroup = changes.Select(HeldChange.Parse).GroupBy(HeldChangeGroup).ToDictionary(g => g.Key, g => g.ToList());
            foreach (string group in HeldChangeGroupOrder)
            {
                if (!byGroup.TryGetValue(group, out var items)) continue;

                EditorGUILayout.BeginHorizontal();
                bool all  = items.TrueForAll(c => _ticked.Contains(c.Key));
                bool some = items.Exists(c => _ticked.Contains(c.Key));
                EditorGUI.showMixedValue = some && !all;
                bool tick = EditorGUILayout.Toggle(all, GUILayout.Width(16));
                EditorGUI.showMixedValue = false;
                if (tick != all)
                    foreach (var c in items) { if (tick) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }

                bool open = _open.Contains(group);
                bool nowOpen = EditorGUILayout.Foldout(open, $"{group} ({items.Count})", true);
                if (nowOpen != open) { if (nowOpen) _open.Add(group); else _open.Remove(group); }
                EditorGUILayout.EndHorizontal();

                if (!nowOpen) continue;
                foreach (var c in items)
                {
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(20);
                    bool on    = _ticked.Contains(c.Key);
                    bool nowOn = EditorGUILayout.ToggleLeft(_window.HeldChangeLabel(c), on);
                    if (nowOn != on) { if (nowOn) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();

            GUILayout.FlexibleSpace();
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _ticked.Count > 0;
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.7f, 0.2f);
            if (GUILayout.Button($"Generate Ticked ({_ticked.Count})", GUILayout.Height(24)))
            {
                var ticked = new HashSet<string>(_ticked);
                var window = _window;
                editorWindow.Close();
                EditorApplication.delayCall += () => { if (window != null) window.GenerateHeldChanges(ticked); };
            }
            GUI.enabled = true;
            GUI.backgroundColor = new Color(0.4f, 1f, 0.5f);
            if (GUILayout.Button("Generate Everything", GUILayout.Height(24)))
            {
                var window = _window;
                editorWindow.Close();
                EditorApplication.delayCall += () =>
                {
                    if (window == null || window._data == null) return;
                    window.PruneLooseNodes();
                    window.Generate();
                    window.Repaint();
                };
            }
            GUI.backgroundColor = prev;
            EditorGUILayout.EndHorizontal();

            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseDown)
                editorWindow.Repaint();
        }
    }
}

#endif
