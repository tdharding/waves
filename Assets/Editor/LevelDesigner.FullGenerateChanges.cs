using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The edits GENERATE has to show, put on the Changes list by what they changed — a river, an
/// arena or a lake — lock or no lock. Ticked, they are generated on their own (GenerateRivers.cs):
/// none of them needs the full GENERATE.
///
/// A river's curve is built once, at GENERATE, from its nodes and where they stand, its curve
/// settings, and the pools, junctions, splits, shops, arenas and lakes on its nodes (and the
/// obstacles on it). The run rebuilds after that only resample the curve GENERATE recorded. So
/// each river, arena and lake has a shape read off just those things, never what a live rebuild
/// already shows (a live edit would turn GENERATE amber for nothing). The shapes as GENERATE last
/// built them are kept, and a few times a second they are read again: a river, arena or lake whose
/// shape differs, or that is new, or gone, goes on the list. That catches every edit, wherever it
/// was made — node drags, heights, adding and deleting, splits, joins, pools, undo and redo.
///
/// A river's shape is kept node by node too, so generating it can tell which of its nodes changed
/// — and leave alone the rivers, pools, lakes, arenas and shops it meets where nothing changed.
///
/// The built shapes last through recompiles (SessionState). After a restart the first look takes
/// the data as it stands as built; edits made before that are on the list already, and are
/// generated as if every node of theirs had changed.
/// </summary>
public partial class LevelDesigner
{
    private const string GenerateRiverKind = "GenerateRiver";
    private const string GenerateArenaKind = "GenerateArena";
    private const string GenerateLakeKind  = "GenerateLake";

    // v2: rivers at a lake carry its edge. A new key, so shapes kept from before it aren't read
    // against the new ones (which would list every river at a lake for nothing).
    private const string BuiltShapesSessionKey = "LevelSelectDesigner.BuiltShapes.v2";

    /// <summary>One river's shape, node by node: what GENERATE builds its curve from.</summary>
    [System.Serializable]
    private class RiverShape
    {
        public string       pathId;
        public string       header;   // its curve settings, and what every river is trimmed by
        public string       tail;     // the obstacles on it
        public List<string> ids    = new();
        public List<string> tokens = new();   // per node: where it stands, and what stands on it

        public string Whole()
        {
            var sb = new StringBuilder(header);
            foreach (string t in tokens) sb.Append(t);
            return sb.Append(tail).ToString();
        }
    }

    [System.Serializable]
    private class BuiltShapesStore
    {
        public string           dataGuid;
        public List<string>     keys   = new();
        public List<string>     shapes = new();
        public List<RiverShape> rivers = new();
    }

    // "River|<pathId>", "Arena|<nodeId>", "Lake|<id>" → its shape as GENERATE last built it.
    // Null until the first look.
    private Dictionary<string, string>     _builtShapes;
    private Dictionary<string, RiverShape> _builtRivers;
    private UnityEngine.Object             _builtShapesOf;
    private double                         _shapesNextCheckAt;

    /// <summary>
    /// The end of GENERATE: the scene now shows every shape as it stands. Taken at the next look
    /// rather than here, so whatever the window settles straight after (lead-ins, In-Betweens)
    /// counts as built too, and can't leave GENERATE amber.
    /// </summary>
    private void RememberBuiltShapes()
    {
        _builtShapes       = null;
        _builtRivers       = null;
        _shapesNextCheckAt = 0;
        SessionState.EraseString(BuiltShapesSessionKey);
    }

    /// <summary>
    /// Puts every river, arena and lake whose shape changed since GENERATE on the Changes list.
    /// A few times a second, or straight away when <paramref name="now"/>.
    /// </summary>
    private void CheckFullGenerateShapes(bool now = false)
    {
        if (_data == null) return;
        double t = EditorApplication.timeSinceStartup;
        if (!now && t < _shapesNextCheckAt) return;
        _shapesNextCheckAt = t + 0.25;

        var shapes = ReadShapes(out var rivers);
        if (_builtShapes == null || _builtShapesOf != _data)
        {
            if (!LoadBuiltShapes())
            {
                // First look (or another world): the scene is taken as built from the data as it is.
                _builtShapes   = shapes;
                _builtRivers   = rivers;
                _builtShapesOf = _data;
                SaveBuiltShapes();
                return;
            }
        }

        foreach (var kv in shapes)
            if (!_builtShapes.TryGetValue(kv.Key, out string was) || was != kv.Value)
                HoldShapeChange(kv.Key, was, kv.Value);
        foreach (var key in _builtShapes.Keys)
            if (!shapes.ContainsKey(key))
                HoldShapeChange(key, _builtShapes[key], null);
    }

    private void HoldShapeChange(string key, string was, string now)
    {
        int    bar  = key.IndexOf('|');
        string what = key.Substring(0, bar);
        string id   = key.Substring(bar + 1);
        string kind = what == "River" ? GenerateRiverKind
                    : what == "Arena" ? GenerateArenaKind
                    :                   GenerateLakeKind;

        AddHeldChange(kind, id);
    }

    // ─────────────────────────────────────────────
    // KEPT THROUGH RECOMPILES
    // ─────────────────────────────────────────────

    // The data on disk — _data is the workspace copy, which has no file (and so no GUID) of its own.
    private string DataGuid => _sourceData != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(_sourceData)) : "";

    private void SaveBuiltShapes()
    {
        if (_builtShapes == null || _data == null) return;
        var store = new BuiltShapesStore { dataGuid = DataGuid };
        foreach (var kv in _builtShapes) { store.keys.Add(kv.Key); store.shapes.Add(kv.Value); }
        if (_builtRivers != null) store.rivers.AddRange(_builtRivers.Values);
        SessionState.SetString(BuiltShapesSessionKey, JsonUtility.ToJson(store));
    }

    // The built shapes as they stood before a recompile, if they are this world's.
    private bool LoadBuiltShapes()
    {
        string json = SessionState.GetString(BuiltShapesSessionKey, "");
        if (string.IsNullOrEmpty(json)) return false;
        BuiltShapesStore store;
        try { store = JsonUtility.FromJson<BuiltShapesStore>(json); }
        catch { return false; }
        if (store == null || store.dataGuid != DataGuid || store.keys.Count != store.shapes.Count) return false;

        _builtShapes = new Dictionary<string, string>();
        for (int i = 0; i < store.keys.Count; i++) _builtShapes[store.keys[i]] = store.shapes[i];
        _builtRivers = new Dictionary<string, RiverShape>();
        foreach (var r in store.rivers) if (r != null && !string.IsNullOrEmpty(r.pathId)) _builtRivers[r.pathId] = r;
        _builtShapesOf = _data;
        return true;
    }

    /// <summary>After generating some pieces: their shapes are now as built (gone ones forgotten).</summary>
    private void RememberBuilt(IEnumerable<string> keys)
    {
        if (_builtShapes == null) return;   // not looked at yet: the first look takes them as built
        var shapes = ReadShapes(out var rivers);
        foreach (string key in keys)
        {
            if (shapes.TryGetValue(key, out string shape)) _builtShapes[key] = shape;
            else                                           _builtShapes.Remove(key);

            if (!key.StartsWith("River|") || _builtRivers == null) continue;
            string id = key.Substring("River|".Length);
            if (rivers.TryGetValue(id, out var r)) _builtRivers[id] = r;
            else                                   _builtRivers.Remove(id);
        }
        SaveBuiltShapes();
    }

    // ─────────────────────────────────────────────
    // WHICH NODES CHANGED
    // ─────────────────────────────────────────────

    /// <summary>The nodes a river was last generated through (empty when it is not known).</summary>
    private List<string> BuiltNodesOf(string pathId)
        => _builtRivers != null && _builtRivers.TryGetValue(pathId, out var r) ? r.ids : new List<string>();

    /// <summary>
    /// The nodes of a river that changed since it was generated: moved, added or taken away
    /// (their neighbours count), or with something on them changed. Every node, when its curve
    /// settings changed, or when what it was built from isn't known.
    /// </summary>
    private HashSet<string> ChangedNodesOf(string pathId, Dictionary<string, RiverShape> now)
    {
        now.TryGetValue(pathId, out var cur);
        RiverShape was = null;
        _builtRivers?.TryGetValue(pathId, out was);

        var all = new HashSet<string>();
        if (cur != null) all.UnionWith(cur.ids);
        if (was != null) all.UnionWith(was.ids);

        if (cur == null || was == null || cur.header != was.header) return all;
        // Listed with nothing to show for it — built before the shapes were kept: take it all.
        if (cur.Whole() == was.Whole()) return all;

        var changed  = new HashSet<string>();
        var wasIndex = new Dictionary<string, int>();
        for (int i = 0; i < was.ids.Count; i++) wasIndex[was.ids[i]] = i;
        var curSet = new HashSet<string>(cur.ids);

        for (int i = 0; i < cur.ids.Count; i++)
        {
            string id = cur.ids[i];
            if (!wasIndex.TryGetValue(id, out int w) || was.tokens[w] != cur.tokens[i])
            {
                changed.Add(id);
                continue;
            }
            // The same node with a different one before it: something was added or taken away.
            string prevNow = i > 0 ? cur.ids[i - 1] : null;
            string prevWas = w > 0 ? was.ids[w - 1] : null;
            if (prevNow != prevWas)
            {
                changed.Add(id);
                if (prevNow != null) changed.Add(prevNow);
            }
        }
        // A node taken away: those either side of it.
        for (int w = 0; w < was.ids.Count; w++)
        {
            if (curSet.Contains(was.ids[w])) continue;
            if (w > 0)                   changed.Add(was.ids[w - 1]);
            if (w < was.ids.Count - 1)   changed.Add(was.ids[w + 1]);
        }
        changed.IntersectWith(all);
        return changed;
    }

    /// <summary>Whether the obstacles on a river changed since it was generated.</summary>
    private bool ObstaclesChangedOn(string pathId, Dictionary<string, RiverShape> now)
    {
        now.TryGetValue(pathId, out var cur);
        RiverShape was = null;
        _builtRivers?.TryGetValue(pathId, out was);
        return cur == null || was == null || cur.tail != was.tail;
    }

    // ─────────────────────────────────────────────
    // SHAPES
    // ─────────────────────────────────────────────

    private Dictionary<string, string> ReadShapes() => ReadShapes(out _);

    /// <summary>Each river's, arena's and lake's shape: only what GENERATE alone builds from.</summary>
    private Dictionary<string, string> ReadShapes(out Dictionary<string, RiverShape> rivers)
    {
        var shapes = new Dictionary<string, string>();
        rivers     = new Dictionary<string, RiverShape>();
        var nodes  = new Dictionary<string, LevelSelectDesignerData.DesignerNode>();
        foreach (var n in _data.nodes)
            if (n != null && !string.IsNullOrEmpty(n.id)) nodes[n.id] = n;

        // What every river is trimmed and turned by.
        // Complexity's river counts too: the collars, lead-ins and pool edges GENERATE lays come off
        // the section's columns and the rings, so a change there needs the rivers generated again.
        var    cx    = _data.complexity;
        string world = $"{MeshEdge:F4}|{cx.RiverRingSpacing(MeshEdge):F4}|{cx.RiverNaturalRingSpacing(MeshEdge):F4}|" +
                       $"{cx.RiverRingSpacingMax(MeshEdge):F4}|{cx.RiverNaturalRingSpacingMax(MeshEdge):F4}|" +
                       $"{cx.RiverRingSpacingDiversity:F4}|{cx.RiverNaturalRingSpacingDiversity:F4}|{cx.RiverRingBendAngle:F4}|" +
                       $"{cx.RiverFewestChannelColumns}|{cx.RiverFewestRimCornerSteps}|" +
                       $"{_data.arenaHeadOffset:F4}|{_data.shopHeadOffset:F4}";
        var    sb    = new StringBuilder();

        // A lake's outer edge as the rivers meeting it are trimmed clear of it (PrepareLakes /
        // LakeOuterEdge): its outline as drawn and the settings the edge is built from. The
        // lake's own edits rebuild it live, but only GENERATE trims its rivers again — so this
        // sits on every river node at the lake, putting those rivers on the list. Islands and
        // the floor's basin aren't in it: they don't move the edge.
        var lakeEdges = new Dictionary<string, string>();
        string LakeEdge(LevelSelectDesignerData.DesignerLake lake)
        {
            if (lakeEdges.TryGetValue(lake.id, out string edge)) return edge;
            var eb = new StringBuilder(" edge ");
            eb.Append(lake.rimWidth.ToString("F4")).Append(' ').Append(lake.shoreWidth.ToString("F4")).Append(' ')
              .Append(lake.floorDepth.ToString("F4")).Append(' ').Append(lake.rimRounding.ToString("F4")).Append(' ')
              .Append(LakeWallsOff(lake)).Append(' ').Append(_data.RunDepth.ToString("F4")).Append(' ')
              .Append(_data.waterLevel.ToString("F4"));
            if (lake.outline.Count >= 3)
                foreach (var p in _data.LakeOutlineXZ(lake, LakeOutlineSpacing(lake))) eb.Append(p.ToString("F3"));
            return lakeEdges[lake.id] = eb.ToString();
        }

        // A node: where it stands, and whatever on it a river is trimmed or turned at.
        string Node(string id)
        {
            var nb = new StringBuilder();
            nb.Append('[').Append(id);
            if (nodes.TryGetValue(id, out var n))
                nb.Append(' ').Append(n.worldPosition.ToString("F4")).Append(' ').Append(n.type).Append(n.inBetween ? " in-between" : "");

            var pool = _data.PoolAt(id);
            if (pool != null)
            {
                var shape = _data.PoolShapeFor(pool);
                nb.Append(" pool ").Append(shape.poolRadius.ToString("F4")).Append(' ')
                  .Append(shape.islandRadius.ToString("F4")).Append(' ').Append(shape.floorDepth.ToString("F4"));
            }
            if (_data.RiverJoinAt(id) != null) nb.Append(" split");
            if (_data.IsLakeNode(id))
            {
                nb.Append(" lake");
                var lake = _data.LakeOfNode(id);
                if (lake != null && !string.IsNullOrEmpty(lake.id)) nb.Append(LakeEdge(lake));
            }
            foreach (var j in _data.junctions) if (j != null && j.nodeId == id) nb.Append(" junction ").Append(JsonUtility.ToJson(j));
            foreach (var s in _data.shops)     if (s != null && s.nodeId == id) nb.Append(" shop ").Append(JsonUtility.ToJson(s));
            foreach (var a in _data.arenas)    if (a != null && a.nodeId == id) nb.Append(" arena");
            nb.Append(']');
            return nb.ToString();
        }

        // ── Rivers ──
        foreach (var path in _data.paths)
        {
            if (path == null || string.IsNullOrEmpty(path.pathId)) continue;
            var river = new RiverShape { pathId = path.pathId };
            sb.Clear().Append(world).Append('|')
              .Append(path.segmentType).Append(' ').Append(path.isLeftPath).Append(path.isRightPath)
              .Append(path.leadsToArena).Append(path.arenaIsAtEnd).Append(path.tJunctionBidirectional).Append('|')
              .Append(path.curveStrength.ToString("F4")).Append(' ').Append(path.curveSubdivisions).Append(' ')
              .Append(path.angularHeights.ToString("F4"));
            river.header = sb.ToString();
            foreach (string id in path.nodeIds) { river.ids.Add(id); river.tokens.Add(Node(id)); }

            sb.Clear();
            foreach (var o in _data.obstacles)
                if (o != null && o.pathId == path.pathId) sb.Append(" obstacle ").Append(JsonUtility.ToJson(o));
            river.tail = sb.ToString();

            rivers[path.pathId]              = river;
            shapes["River|" + path.pathId] = river.Whole();
        }

        // ── Arenas: archways on or off, the doors, and the entrances the rivers arrive at ──
        foreach (var arena in _data.arenas)
        {
            if (arena == null || string.IsNullOrEmpty(arena.nodeId)) continue;
            sb.Clear();
            sb.Append(Node(arena.nodeId));
            sb.Append('|').Append(arena.archwayOnEntrances).Append(' ').Append(arena.entranceIndex).Append(' ')
              .Append(arena.compassEntrances).Append(arena.compass).Append(' ')
              .Append(AssetDatabase.GetAssetPath(arena.arenaPrefabOverride)).Append(' ')
              .Append(AssetDatabase.GetAssetPath(arena.gridData)).Append('|')
              .Append(arena.overrideEntranceAlignment).Append(JsonUtility.ToJson(arena.entranceAlignment));

            // The other entrances are snapped onto the arena's wall at GENERATE.
            if (arena.secondaryEntrances.Count > 0)
                sb.Append(" radius ").Append((_data.ArenaWallShapeOf(arena)?.radius ?? 0f).ToString("F4"));
            foreach (var e in arena.secondaryEntrances)
            {
                if (e == null) continue;
                sb.Append(Node(e.nodeId));
                sb.Append(e.entranceIndex).Append(e.compass).Append(e.overrideAlignment).Append(JsonUtility.ToJson(e.alignment));
            }
            foreach (var l in arena.leadIns)
                if (l != null) sb.Append(" lead-in ").Append(l.nodeId).Append(' ').Append(l.entranceNodeId);
            shapes["Arena|" + arena.nodeId] = sb.ToString();
        }

        // ── Lakes: only whether there is one — its own edits rebuild it live ──
        if (_data.lakes != null)
            foreach (var lake in _data.lakes)
            {
                if (lake == null || string.IsNullOrEmpty(lake.id) || lake.outline.Count < 3) continue;
                if (_isDrawingLake && lake.id == _drawingLakeId) continue;   // not finished yet
                shapes["Lake|" + lake.id] = "";
            }

        return shapes;
    }

    /// <summary>What a river, arena or lake waiting for GENERATE reads as on the Changes list.</summary>
    private string FullGenerateChangeLabel(HeldChange c)
    {
        switch (c.kind)
        {
            case GenerateRiverKind:
                var path = _data.paths.Find(p => p != null && p.pathId == c.id);
                return path != null ? "River — " + PathDisplayName(path) : "River (deleted)";
            case GenerateArenaKind:
                var arena = _data.arenas.Find(a => a != null && a.nodeId == c.id);
                return arena != null ? "Arena — " + ArenaLabel(arena) : "Arena (deleted)";
            case GenerateLakeKind:
                var lake = _data.LakeById(c.id);
                return lake != null ? "Lake — " + lake.name : "Lake (deleted)";
        }
        return null;
    }
}

#endif
