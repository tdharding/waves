using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Cinemachine;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Copy / Paste of whole rivers in River Select.
///
/// Copy takes the picked rivers as they are at that moment: every setting of each river, every
/// node, and everything standing on those nodes — In-Between, shop, pool (its soul slots come
/// empty), river width, rim node, walkways, rim wall, bridge, archway, porthole, Audio, Cinematic,
/// Camera Influence and its camera — plus the outposts and obstacles along them. Rivers copied
/// together stay joined to each other (their junctions and river joins come too); a node shared
/// with a river that wasn't picked becomes the copy's own. Arenas don't come: a river that led to
/// one just ends there.
///
/// Paste drops the copy beside the original. Paste River Here (right-click a free node on another
/// river, not its first) stands the copy's start on that node — a junction when the node is in
/// the river's middle, a river join when it is the river's end. Either way the copy keeps the direction it was
/// copied in and its heights from its start, and it becomes the picked rivers, ready to drag.
/// </summary>
public partial class LevelSelectDesignerWindow
{
    // ─────────────────────────────────────────────
    // WHAT IS HELD
    // ─────────────────────────────────────────────

    private class RiverCopy
    {
        public string label;
        public string anchorNodeId;        // the node Paste River Here stands on the clicked node
        public string anchorLeadInId;      // the branch lead-in beside it, when it left a junction
        public List<LevelSelectDesignerData.DesignerPath> paths = new();
        public List<LevelSelectDesignerData.DesignerNode> nodes = new();
        public List<object> entries = new();   // everything standing on the nodes and along the rivers
        public HashSet<object> secondWalkways = new();   // the entries taken from River Walkway 2
        public Dictionary<string, (Vector3 position, Quaternion rotation, LensSettings? lens)> cameras = new();
    }

    private static RiverCopy s_riverCopy;

    // Set by the Paste button, carried out once the Selected Rivers list has finished drawing.
    private bool _pendingRiverPaste;

    // ─────────────────────────────────────────────
    // BUTTONS AND MENU
    // ─────────────────────────────────────────────

    /// <summary>Copy and Paste under Selected Rivers.</summary>
    private void DrawRiverCopyButtons()
    {
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(_riverSelectIds.Count == 0))
            if (GUILayout.Button(new GUIContent("Copy", "Copy the picked rivers — every setting, node and what stands on " +
                                                        "them — to paste beside them, or onto a free node of another " +
                                                        "river (right-click it). Ctrl+C does the same."),
                                 EditorStyles.miniButtonLeft, GUILayout.Width(48)))
                CopyPickedRivers();

        using (new EditorGUI.DisabledScope(s_riverCopy == null))
            if (GUILayout.Button(new GUIContent("Paste", s_riverCopy == null
                                                    ? "Copy a river first."
                                                    : $"Paste {s_riverCopy.label} beside where it was copied from. " +
                                                      "Ctrl+V does the same."),
                                 EditorStyles.miniButtonRight, GUILayout.Width(48)))
                _pendingRiverPaste = true;
        GUILayout.FlexibleSpace();
        EditorGUILayout.EndHorizontal();
    }

    private void ApplyPendingRiverPaste()
    {
        if (!_pendingRiverPaste) return;
        _pendingRiverPaste = false;
        PasteRivers(null);
    }

    /// <summary>Ctrl+C / Ctrl+V on the canvas while River Select is on.</summary>
    private bool HandleRiverCopyCommands(Event e)
    {
        if (e.type != EventType.ValidateCommand && e.type != EventType.ExecuteCommand) return false;
        bool copy  = e.commandName == "Copy"  && _riverSelectIds.Count > 0;
        bool paste = e.commandName == "Paste" && s_riverCopy != null;
        if (!copy && !paste) return false;

        if (e.type == EventType.ExecuteCommand)
        {
            if (copy) CopyPickedRivers();
            else      PasteRivers(null);
            Repaint();
        }
        e.Use();
        return true;
    }

    /// <summary>Right-click a node in River Select: Paste River Here.</summary>
    private bool HandleRiverPasteMenu(Event e)
    {
        if (e.type != EventType.MouseDown || e.button != 1) return false;
        string nodeId = FindNodeAtCanvas(e.mousePosition);
        if (nodeId == null) return false;

        var menu = new GenericMenu();
        string why = WhyCannotPasteRiverAt(nodeId);
        if (why == null)
            menu.AddItem(new GUIContent($"Paste River Here — {s_riverCopy.label}".Replace('/', '∕')), false,
                         () => { PasteRivers(nodeId); Repaint(); });
        else
            menu.AddDisabledItem(new GUIContent($"Paste River Here ({why})".Replace('/', '∕')));
        menu.ShowAsContext();
        e.Use();
        return true;
    }

    /// <summary>Why a copied river can't be stood on this node, or null when it can.</summary>
    private string WhyCannotPasteRiverAt(string nodeId)
    {
        if (s_riverCopy == null) return "copy a river first";
        var node = _data.nodes.Find(n => n.id == nodeId);
        if (node == null) return "missing node";

        var rivers = RiversMeetingAt(nodeId);
        if (rivers.Count == 0) return "not on a river";
        if (rivers.Count > 1)  return "rivers already meet here";
        // The copy starts here too, and two rivers both starting on a node is neither a junction
        // nor a join.
        if (HowRiverMeets(rivers[0], nodeId) == RiverAtNode.Starts) return "the river starts here";
        if (_data.junctions.Exists(j => j != null && j.nodeId == nodeId)) return "junction";
        if (_data.RiverJoinAt(nodeId) != null)                            return "river join";
        if (_data.PoolAt(nodeId) != null)                                 return "pool";
        if (node.type == LevelSelectDesignerData.NodeType.ArenaEnd ||
            _data.arenas.Exists(a => a.nodeId == nodeId) ||
            FindArenaForSecondaryNode(nodeId) != null)                    return "arena";
        if (node.type == LevelSelectDesignerData.NodeType.ShopEnd)        return "shop";
        if (IsLockedNode(nodeId))                                         return "lead-in";
        if (node.inBetween)                                               return "In-Between";
        return null;
    }

    // ─────────────────────────────────────────────
    // COPY
    // ─────────────────────────────────────────────

    private void CopyPickedRivers()
    {
        var paths = _riverSelectIds.Select(id => _data.paths.Find(p => p.pathId == id))
                                   .Where(p => p != null).ToList();
        if (paths.Count == 0) return;

        var pathIds = new HashSet<string>(paths.Select(p => p.pathId));
        var nodeIds = new HashSet<string>(paths.SelectMany(p => p.nodeIds));
        int PathsHolding(string nodeId) => paths.Count(p => p.nodeIds.Contains(nodeId));

        var copy = new RiverCopy
        {
            label = paths.Count == 1 ? $"'{PathDisplayName(paths[0])}'" : $"{paths.Count} rivers",
        };

        // Joins with each other come; anything meeting a river that wasn't picked doesn't.
        var junctions = _data.junctions.Where(j => j != null && nodeIds.Contains(j.nodeId) &&
                                                   j.pathIds.Count > 0 && j.pathIds.All(pathIds.Contains)).ToList();
        var pools     = _data.pools.Where(p => p != null && nodeIds.Contains(p.nodeId)).ToList();

        foreach (var path in paths)
        {
            var p = CopyOf(path);
            p.leadsToArena = false;   // arenas aren't carried
            copy.paths.Add(p);
        }

        foreach (string nodeId in nodeIds)
        {
            var node = _data.nodes.Find(n => n.id == nodeId);
            if (node == null) continue;
            var n = CopyOf(node);
            if ((n.type == LevelSelectDesignerData.NodeType.JunctionSplit && !junctions.Exists(j => j.nodeId == nodeId)) ||
                (n.type == LevelSelectDesignerData.NodeType.ShopEnd && !_data.shops.Exists(s => s != null && s.nodeId == nodeId)) ||
                 n.type == LevelSelectDesignerData.NodeType.ArenaEnd)
                n.type = LevelSelectDesignerData.NodeType.Waypoint;
            copy.nodes.Add(n);

            var influence = FindInfluenceCamera(nodeId);
            if (influence != null)
            {
                var cam = influence.GetComponent<CinemachineCamera>();
                copy.cameras[nodeId] = (influence.transform.position, influence.transform.rotation,
                                        cam != null ? cam.Lens : (LensSettings?)null);
            }
        }

        foreach (var j in junctions) copy.entries.Add(CopyOf(j));
        foreach (var j in _data.riverJoins ?? new List<LevelSelectDesignerData.DesignerRiverJoin>())
            if (j != null && PathsHolding(j.nodeId) >= 2) copy.entries.Add(CopyOf(j));

        foreach (var pool in pools)
        {
            var p = CopyOf(pool);
            // Only the lead-ins on copied rivers; the rest belong to rivers left behind.
            p.leadIns?.RemoveAll(l => l == null || !nodeIds.Contains(l.nodeId));
            p.soulFishAreaSouls = Enumerable.Repeat<SoulData>(null, pool.soulFishAreaSouls?.Count ?? 0).ToList();
            p.towerCinematicPinCameras = false;
            p.tankHubId = null;
            copy.entries.Add(p);
        }

        foreach (var shop in _data.shops.Where(s => s != null && nodeIds.Contains(s.nodeId)))
        {
            var s = CopyOf(shop);
            if (!pathIds.Contains(s.pathId)) { s.pathId = null; s.pathT = 0f; }
            copy.entries.Add(s);
        }

        void OnNodes<T>(List<T> list, Func<T, string> nodeOf) where T : class
        {
            if (list == null) return;
            foreach (var e in list)
                if (e != null && nodeIds.Contains(nodeOf(e))) copy.entries.Add(CopyOf(e));
        }
        OnNodes(_data.rimNodes,       r => r.nodeId);
        OnNodes(_data.walkways,       w => w.nodeId);
        OnNodes(_data.bridges,        b => b.nodeId);
        OnNodes(_data.riverPortholes, p => p.nodeId);
        OnNodes(_data.riverWidths,    w => w.nodeId);
        OnNodes(_data.rimWalls,       w => w.nodeId);
        // Walkways and Walkways 2 share a type, so each copy remembers which list it came from.
        foreach (var w in _data.walkways2 ?? new List<LevelSelectDesignerData.DesignerWalkway>())
            if (w != null && nodeIds.Contains(w.nodeId))
            {
                var second = CopyOf(w);
                copy.entries.Add(second);
                copy.secondWalkways.Add(second);
            }

        foreach (var a in _data.archways ?? new List<LevelSelectDesignerData.DesignerArchway>())
            if (a != null && nodeIds.Contains(a.nodeId) && pathIds.Contains(a.pathId)) copy.entries.Add(CopyOf(a));
        foreach (var o in _data.outposts.Where(o => o != null && pathIds.Contains(o.pathId)))
            copy.entries.Add(CopyOf(o));
        foreach (var o in _data.obstacles.Where(o => o != null && pathIds.Contains(o.pathId)))
            copy.entries.Add(CopyOf(o));

        // The start Paste River Here stands on the clicked node: a copied river's start where it
        // met a river that wasn't picked, or else the first picked river's start.
        var anchorPath = paths.FirstOrDefault(p => p.nodeIds.Count >= 2 &&
                                                   _data.paths.Exists(o => o != null && !pathIds.Contains(o.pathId) &&
                                                                           o.nodeIds.Contains(p.nodeIds[0])))
                       ?? paths.First(p => p.nodeIds.Count > 0);
        copy.anchorNodeId = anchorPath.nodeIds[0];

        // When that start was a junction left behind, the branch lead-in beside it goes on
        // being the branch lead-in of the junction it's pasted onto.
        if (anchorPath.nodeIds.Count >= 2 && !junctions.Exists(j => j.nodeId == copy.anchorNodeId) &&
            _data.JunctionOfLeadIn(anchorPath.nodeIds[1])?.nodeId == copy.anchorNodeId)
            copy.anchorLeadInId = anchorPath.nodeIds[1];

        s_riverCopy       = copy;
        _consoleStatusMsg = $"Copied {copy.label}.";
    }

    // ─────────────────────────────────────────────
    // PASTE
    // ─────────────────────────────────────────────

    /// <summary>
    /// Puts down a fresh copy — new ids throughout — beside where it was copied from, or with its
    /// start on <paramref name="targetNodeId"/> when one is given.
    /// </summary>
    private void PasteRivers(string targetNodeId)
    {
        var src = s_riverCopy;
        if (src == null || src.nodes.Count == 0) return;
        if (targetNodeId != null && WhyCannotPasteRiverAt(targetNodeId) != null) return;

        Undo.RecordObject(_data, targetNodeId != null ? "Paste River Here" : "Paste River");

        // Where it goes: the copy's start onto the node, or the whole copy to one side of itself.
        Vector3 offset;
        var target = targetNodeId != null ? _data.nodes.Find(n => n.id == targetNodeId) : null;
        if (target != null)
        {
            offset = target.worldPosition - src.nodes.Find(n => n.id == src.anchorNodeId).worldPosition;
        }
        else
        {
            float minX = src.nodes.Min(n => n.worldPosition.x), maxX = src.nodes.Max(n => n.worldPosition.x);
            float width = maxX - minX;
            offset = new Vector3(width + Mathf.Max(2f, width * 0.15f), 0f, 0f);
        }

        // Fresh ids for every node and river; the start becomes the clicked node itself.
        var map = new Dictionary<string, string>();
        foreach (var n in src.nodes) map[n.id]     = Guid.NewGuid().ToString();
        foreach (var p in src.paths) map[p.pathId] = Guid.NewGuid().ToString();
        if (target != null) map[src.anchorNodeId] = target.id;

        bool OnAnchor(string nodeId) => target != null && nodeId == src.anchorNodeId;

        var newPaths = new List<LevelSelectDesignerData.DesignerPath>();
        foreach (var p in src.paths)
        {
            var path = CopyOf(p);
            RemapIds(path, map);
            path.segmentId = NextSegmentId("Segment");
            if (!string.IsNullOrWhiteSpace(path.loreName)) path.loreName += " (copy)";
            _data.paths.Add(path);
            newPaths.Add(path);
        }

        foreach (var n in src.nodes)
        {
            if (OnAnchor(n.id)) continue;   // the clicked node keeps what it has
            var node = CopyOf(n);
            RemapIds(node, map);
            node.worldPosition          += offset;
            node.cinematicPinCameras     = false;
            node.cinematicPinnedAt       = node.worldPosition;
            node.cameraInfluencePinnedAt = node.worldPosition;
            _data.nodes.Add(node);
        }

        _data.riverJoins     ??= new List<LevelSelectDesignerData.DesignerRiverJoin>();
        _data.shops          ??= new List<LevelSelectDesignerData.DesignerShop>();
        _data.rimNodes       ??= new List<LevelSelectDesignerData.DesignerRimNode>();
        _data.walkways       ??= new List<LevelSelectDesignerData.DesignerWalkway>();
        _data.walkways2      ??= new List<LevelSelectDesignerData.DesignerWalkway>();
        _data.bridges        ??= new List<LevelSelectDesignerData.DesignerBridge>();
        _data.riverPortholes ??= new List<LevelSelectDesignerData.DesignerRiverPorthole>();
        _data.riverWidths    ??= new List<LevelSelectDesignerData.DesignerRiverWidth>();
        _data.rimWalls       ??= new List<LevelSelectDesignerData.DesignerRimWall>();
        _data.archways       ??= new List<LevelSelectDesignerData.DesignerArchway>();

        var newJunctions = new List<LevelSelectDesignerData.DesignerJunction>();
        var newPools     = new List<LevelSelectDesignerData.DesignerPool>();
        foreach (var entry in src.entries)
        {
            switch (entry)
            {
                case LevelSelectDesignerData.DesignerJunction j when !OnAnchor(j.nodeId):
                    var junc = CopyOf(j);
                    RemapIds(junc, map);
                    junc.junctionId = Guid.NewGuid().ToString();
                    _data.junctions.Add(junc);
                    newJunctions.Add(junc);
                    break;
                case LevelSelectDesignerData.DesignerRiverJoin j when !OnAnchor(j.nodeId):
                    _data.riverJoins.Add(Remapped(j, map));
                    break;
                case LevelSelectDesignerData.DesignerPool p when !OnAnchor(p.nodeId):
                    var pool = Remapped(p, map);
                    pool.towerCinematicPinnedAt = _data.NodeWorldPosition(pool.nodeId);
                    _data.pools.Add(pool);
                    newPools.Add(pool);
                    break;
                case LevelSelectDesignerData.DesignerShop s when !OnAnchor(s.nodeId):
                    _data.shops.Add(Remapped(s, map));
                    break;
                case LevelSelectDesignerData.DesignerRimNode r when !OnAnchor(r.nodeId):
                    _data.rimNodes.Add(Remapped(r, map));
                    break;
                case LevelSelectDesignerData.DesignerWalkway w when !OnAnchor(w.nodeId):
                    (src.secondWalkways.Contains(entry) ? _data.walkways2 : _data.walkways).Add(Remapped(w, map));
                    break;
                case LevelSelectDesignerData.DesignerBridge b when !OnAnchor(b.nodeId):
                    _data.bridges.Add(Remapped(b, map));
                    break;
                case LevelSelectDesignerData.DesignerRiverPorthole p when !OnAnchor(p.nodeId):
                    _data.riverPortholes.Add(Remapped(p, map));
                    break;
                case LevelSelectDesignerData.DesignerRiverWidth w when !OnAnchor(w.nodeId):
                    _data.riverWidths.Add(Remapped(w, map));
                    break;
                case LevelSelectDesignerData.DesignerRimWall w when !OnAnchor(w.nodeId):
                    _data.rimWalls.Add(Remapped(w, map));
                    break;
                case LevelSelectDesignerData.DesignerArchway a when !OnAnchor(a.nodeId):
                    _data.archways.Add(Remapped(a, map));
                    break;
                case LevelSelectDesignerData.DesignerOutpost o:
                    var outpost = Remapped(o, map);
                    outpost.outpostId = Guid.NewGuid().ToString();
                    _data.outposts.Add(outpost);
                    break;
                case LevelSelectDesignerData.DesignerObstacle o:
                    var obstacle = Remapped(o, map);
                    obstacle.obstacleId = Guid.NewGuid().ToString();
                    _data.obstacles.Add(obstacle);
                    break;
            }
        }

        // Lead-ins put back where their pools and junctions want them.
        foreach (var pool in newPools)  RefreshPoolLeadIns(pool);
        foreach (var junc in newJunctions) RefreshJunctionLeadIns(junc);

        // Camera Influence cameras, stood the same way to the copied nodes as before.
        foreach (var held in src.cameras)
        {
            if (OnAnchor(held.Key)) continue;
            var pose = held.Value;
            var node = _data.nodes.Find(n => n.id == map[held.Key]);
            if (node == null) continue;

            float length = node.cameraInfluenceLength, fade = node.cameraInfluenceFade;
            float boxHeight = node.cameraInfluenceBoxHeight, boxWidth = node.cameraInfluenceBoxWidth;
            var influence = SpawnInfluenceCamera(node);   // seeds Length / Fade / Box Height / Box Width — put back below
            node.cameraInfluenceLength    = length;
            node.cameraInfluenceFade      = fade;
            node.cameraInfluenceBoxHeight = boxHeight;
            node.cameraInfluenceBoxWidth  = boxWidth;
            if (influence == null) continue;

            influence.transform.SetPositionAndRotation(pose.position + offset, pose.rotation);
            influence.gameObject.SetActive(node.cameraInfluence);
            var cam = influence.GetComponent<CinemachineCamera>();
            if (cam != null && pose.lens.HasValue) cam.Lens = pose.lens.Value;
        }

        // What the copy meets at the clicked node: a junction in a river's middle, a join at its end.
        string met = null;
        if (target != null)
        {
            if (WhyCannotMakeJunctionAt(target.id) == null)
            {
                string leadIn = src.anchorLeadInId != null && map.TryGetValue(src.anchorLeadInId, out string l) ? l : null;
                MakeJunctionAt(target.id, leadIn);
                met = "as a junction";
            }
            else if (WhyCannotJoinRiversAt(target.id) == null)
            {
                JoinRiversAt(target.id);
                met = "as a river join";
            }
            else met = $"not joined ({WhyCannotJoinRiversAt(target.id)}) — Generate will guess";
        }

        SyncInBetweenNodes();

        // The copy becomes the picked rivers, ready to drag.
        _riverSelectIds.Clear();
        _riverSelectIds.AddRange(newPaths.Select(p => p.pathId));
        _selectedPathId = newPaths[0].pathId;
        _selectedNodeId = null;

        MarkDirty();
        _consoleStatusMsg = (target != null ? $"Pasted {src.label} onto the node, {met}." : $"Pasted {src.label}.") +
                            " Generate to build it.";
        Repaint();
    }

    private T Remapped<T>(T source, Dictionary<string, string> map) where T : class
    {
        var copy = CopyOf(source);
        RemapIds(copy, map);
        return copy;
    }

    /// <summary>
    /// Swaps every id the map names — in any text field or list of text, all the way down —
    /// for its new one, and takes every perch off starting the map (only one perch may).
    /// </summary>
    private static void RemapIds(object target, Dictionary<string, string> map)
    {
        if (target == null) return;
        var type = target.GetType();
        if (type.IsValueType || type == typeof(string) || target is UnityEngine.Object) return;

        if (target is LevelSelectDesignerData.DesignerPerch perch) perch.startPerch = false;

        if (target is System.Collections.IList list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is string s) { if (map.TryGetValue(s, out string to)) list[i] = to; }
                else RemapIds(list[i], map);
            }
            return;
        }

        string ns = type.Namespace ?? string.Empty;
        if (ns.StartsWith("Unity") || ns.StartsWith("System")) return;

        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var field in t.GetFields(System.Reflection.BindingFlags.Instance |
                                              System.Reflection.BindingFlags.Public |
                                              System.Reflection.BindingFlags.NonPublic |
                                              System.Reflection.BindingFlags.DeclaredOnly))
            {
                if (field.FieldType == typeof(string))
                {
                    if (field.GetValue(target) is string s && map.TryGetValue(s, out string to)) field.SetValue(target, to);
                }
                else if (!field.FieldType.IsValueType)
                {
                    RemapIds(field.GetValue(target), map);
                }
            }
    }
}

#endif
