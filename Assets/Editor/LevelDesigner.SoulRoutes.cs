using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Souls mode — authoring and drawing the routes soul fish travel across the map.
///
/// A route is an ordered list of WAYPOINTS, in the order the fish take them: river nodes and the
/// arenas between them. Between two waypoints the band takes the shortest way along the rivers —
/// through junctions, pools and river joins — so it hugs the river instead of cutting across it.
/// Where no river joins them it draws a straight link, which is the honest reading of "these two
/// points connect but the river does not join them". Two ways round a loop of rivers? Add a
/// waypoint on the side wanted. Waypoints drag node to node on the canvas.
///
/// The drawing mirrors the Grid Designer's soul-zone display (GridDesignerWindow.DrawSoulZoneShape):
/// a filled band at the swim width, chevrons along it for the direction souls travel, and a solid
/// disc plus black dot at every point. Solid fills and dots throughout — no wire circles — so a
/// route reads as the same kind of object as the zones it connects.
/// </summary>
public partial class LevelDesigner
{
    private string _selectedRouteId;

    // The point new canvas clicks go in after, on _insertRouteId's route — set by a row's + and
    // moved on one with every click, so points go in in the order clicked. -1 = clicks append.
    private int    _insertAfterPoint = -1;
    private string _insertRouteId;

    // The route canvas clicks add destinations to — set by + Add Destination, a row's +, or a click
    // on the route's end; cleared by Done or Enter. Editor-session only.
    private string _addingRouteId;

    // The All Route Points dropdown under the destinations. Editor-session only.
    private bool _showAllRoutePoints;

    // The route whose band is being drawn out on the canvas as it will be in game, and when that
    // started. Null = no preview running.
    private string _previewRouteId;
    private double _previewStartTime;

    // ─────────────────────────────────────────────
    // PANEL
    // ─────────────────────────────────────────────

    private void DrawSoulRoutePanel()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Soul Routes", EditorStyles.boldLabel);

        if (GUILayout.Button("+ New Route", EditorStyles.miniButton, GUILayout.Height(20)))
        {
            var route = new LevelSelectDesignerData.SoulRoute
            {
                routeId     = System.Guid.NewGuid().ToString("N").Substring(0, 8),
                displayName = "Route " + (_data.soulRoutes.Count + 1)
            };
            _data.soulRoutes.Add(route);
            ClearSelectionForSouls();
            _selectedRouteId = route.routeId;
            MarkDirty();
        }

        for (int i = 0; i < _data.soulRoutes.Count; i++)
        {
            var  route    = _data.soulRoutes[i];
            bool selected = route.routeId == _selectedRouteId;

            // A Soul Fish Area pool's path is listed under its pool, below.
            if (_data.RouteStartsAtSoulFishArea(route)) continue;

            var row = BeginPanelRow();

            var bg = GUI.backgroundColor;
            if (selected) GUI.backgroundColor = route.editorColor;
            if (row.FillButton($"{route.displayName}  ({route.points.Count} points)",
                                 EditorStyles.miniButton, reserve: 24))
            {
                ClearSelectionForSouls();
                _selectedRouteId = selected ? null : route.routeId;
            }
            GUI.backgroundColor = bg;

            if (row.Button("x", EditorStyles.miniButton, width: 20))
            {
                if (_selectedRouteId == route.routeId) _selectedRouteId = null;
                _data.soulRoutes.RemoveAt(i);
                MarkDirty();
                row.Dispose();
                break;
            }

            row.Dispose();

            if (selected) DrawSelectedRouteProps(route);
        }

        DrawSoulFishPools();
    }

    /// <summary>
    /// Every pool ticked Soul Fish Area, found from the pools — none to add by hand. Each gets one
    /// path, drawn from the pool on to a soul juice path: once its gate is open and the soul juice
    /// has reached the join, its fish swim the path and carry on down the soul juice path.
    /// </summary>
    private void DrawSoulFishPools()
    {
        var pools = _data.pools.FindAll(p => p != null && p.soulFishArea);

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Soul Fish Pools", EditorStyles.boldLabel);

        if (pools.Count == 0)
        {
            EditorGUILayout.LabelField("None — tick Soul Fish Area on a pool.", EditorStyles.miniLabel);
            return;
        }

        foreach (var pool in pools)
        {
            var  path     = _data.SoulFishPathOf(pool.nodeId);
            bool selected = path != null && path.routeId == _selectedRouteId;

            string status = path == null
                ? "no path yet"
                : _data.SoulFishPathJoins(path, out _) is { } joins
                    ? $"joins {joins.displayName}"
                    : "⚠ not on a soul juice path yet";

            var row = BeginPanelRow();

            var bg = GUI.backgroundColor;
            if (selected) GUI.backgroundColor = path.editorColor;
            if (row.FillButton($"Pool at {NodeLabel(pool.nodeId)}  ({status})", EditorStyles.miniButton, reserve: 24))
            {
                ClearSelectionForSouls();
                if (path == null)
                {
                    path = NewSoulFishPath(pool);
                    _selectedRouteId  = path.routeId;
                    _addingRouteId    = path.routeId;
                    _insertAfterPoint = -1;
                    ShowNotification(new GUIContent("Click nodes on the canvas from the pool to a soul juice path"));
                }
                else
                {
                    _selectedRouteId = selected ? null : path.routeId;
                }
            }
            GUI.backgroundColor = bg;

            if (path != null && row.Button("x", EditorStyles.miniButton, width: 20))
            {
                Undo.RecordObject(_data, "Remove Soul Fish Pool Path");
                if (_selectedRouteId == path.routeId) _selectedRouteId = null;
                _data.soulRoutes.Remove(path);
                MarkDirty();
                row.Dispose();
                break;
            }

            row.Dispose();

            if (selected) DrawSelectedRouteProps(path);
        }
    }

    private LevelSelectDesignerData.SoulRoute NewSoulFishPath(LevelSelectDesignerData.DesignerPool pool)
    {
        Undo.RecordObject(_data, "New Soul Fish Pool Path");
        var path = new LevelSelectDesignerData.SoulRoute
        {
            routeId      = System.Guid.NewGuid().ToString("N").Substring(0, 8),
            displayName  = $"Pool at {NodeLabel(pool.nodeId)}",
            originNodeId = pool.nodeId,
        };
        _data.soulRoutes.Add(path);
        MarkDirty();
        return path;
    }

    private void DrawSelectedRouteProps(LevelSelectDesignerData.SoulRoute route)
    {
        EditorGUI.indentLevel++;

        bool fishPool = _data.RouteStartsAtSoulFishArea(route);

        route.displayName  = EditorGUILayout.TextField("Name", route.displayName);
        route.editorColor  = EditorGUILayout.ColorField("Colour", route.editorColor);

        if (fishPool)
            DrawSoulFishPathJoin(route);
        else
        {
            route.bandWidth = EditorGUILayout.Slider("Band Width", route.bandWidth, 0.05f, 5f);
            DrawRouteOriginTower(route);
        }

        // A tower's bowl is the pool now, so the old origin radius only means something while
        // the route has no tower to start from. The saved value is left alone either way.
        if (!fishPool && !_data.RouteStartsAtSoulJuiceTank(route))
            route.originRadius = EditorGUILayout.Slider("Origin Pool", route.originRadius, 0.25f, 10f);

        // A soul juice tank carries no fish, so its route has no souls to list. Any assigned before
        // the tank lost its fish can be handed back from here. A Soul Fish Area pool's fish are the
        // pool's own, set in its Soul Fish Area block.
        if (fishPool)
        {
            var pool = _data.PoolAt(route.originNodeId);
            int fish = 0;
            if (pool?.soulFishAreaSouls != null)
                foreach (var soul in pool.soulFishAreaSouls) if (soul != null) fish++;
            EditorGUILayout.LabelField($"Fish: the pool's {fish} soul(s) — set in its Soul Fish Area block.",
                                       EditorStyles.miniLabel);
        }
        else if (_data.RouteStartsAtSoulJuiceTank(route))
        {
            int assigned = CountAssigned(route);
            if (assigned > 0)
            {
                EditorGUILayout.HelpBox($"A soul juice tank carries no fish — {assigned} soul(s) are still " +
                                        "assigned to this route and won't appear.", MessageType.Info);
                if (GUILayout.Button("Release All", EditorStyles.miniButton))
                    ReleaseRouteSouls(route);
            }
        }
        else
        {
            DrawOriginPoolSouls(route);
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Destinations, in travel order", EditorStyles.miniBoldLabel);

        // Plays the band drawing out from the origin, at the water preset's Draw Speed, so the
        // route can be watched the way it opens in game.
        bool previewing = _previewRouteId == route.routeId;
        if (GUILayout.Button(previewing ? "■ Stop Preview" : "▶ Preview Path Drawing",
                             EditorStyles.miniButton, GUILayout.Height(20)))
        {
            _previewRouteId   = previewing ? null : route.routeId;
            _previewStartTime = EditorApplication.timeSinceStartup;
            Repaint();
        }

        // The origin pool heads the list so every pool the band touches has a row. It is set by the
        // Origin Tank field (or shift-click), so the row has no + or x of its own.
        if (!string.IsNullOrEmpty(route.originNodeId))
            EditorGUILayout.LabelField($"Start. POOL  {NodeLabel(route.originNodeId)}  " +
                                       (fishPool ? "(soul fish pool)" : "(soul juice tank)"),
                                       EditorStyles.miniLabel);

        if (route.points.Count == 0)
            EditorGUILayout.LabelField(fishPool
                    ? "None — press + Add Destination and click nodes on the canvas, ending on a soul juice path."
                    : "None — press + Add Destination and click nodes on the canvas; " +
                      "the route follows the rivers between them.", EditorStyles.miniLabel);

        for (int i = 0; i < route.points.Count; i++)
        {
            var point = route.points[i];

            var row = BeginPanelRow();

            row.Label(PointRowLabel(route, i), EditorStyles.miniLabel);

            // + : the next canvas clicks go in after this point. Done puts clicks back on the end.
            bool inserting = InsertingAfter(route) == i;
            if (row.Button(inserting ? "Done" : "+", EditorStyles.miniButton,
                                 inserting ? 40 : 20))
            {
                _insertAfterPoint = inserting ? -1 : i;
                _insertRouteId    = route.routeId;
                _addingRouteId    = inserting ? null : route.routeId;
            }

            if (row.Button("x", EditorStyles.miniButton, width: 20))
            {
                Undo.RecordObject(_data, "Remove Soul Route Point");
                route.points.RemoveAt(i);
                _insertAfterPoint = -1;
                MarkDirty();
                row.Dispose();
                break;
            }

            row.Dispose();

            EditorGUI.indentLevel++;
            if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Arena)
            {
                point.entranceIn  = EditorGUILayout.IntField("Door In",  point.entranceIn);
                point.entranceOut = EditorGUILayout.IntField("Door Out", point.entranceOut);
            }
            DrawFreeRoutePointFields(point);

            // Every destination: Needs / Triggers Event. A pool on a soul juice path can be a stop off point.
            DrawRoutePointEvents(route, point);
            EditorGUI.indentLevel--;
        }

        // + Add Destination: canvas clicks go on the end of the list until Done (or Enter).
        bool adding = _addingRouteId == route.routeId && InsertingAfter(route) < 0;
        var  addBg  = GUI.backgroundColor;
        if (adding) GUI.backgroundColor = route.editorColor;
        if (GUILayout.Button(adding ? "Done — click nodes on the canvas to add" : "+ Add Destination",
                             EditorStyles.miniButton, GUILayout.Height(20)))
        {
            _addingRouteId    = adding ? null : route.routeId;
            _insertAfterPoint = -1;
        }
        GUI.backgroundColor = addBg;

        DrawAllRoutePoints(route);

        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// Every node the route passes through, filled-in ones included, in a dropdown under the
    /// destinations — the walk the fish actually swim. Destinations are marked ◆.
    /// </summary>
    private void DrawAllRoutePoints(LevelSelectDesignerData.SoulRoute route)
    {
        var pointIds = new List<int>();
        var ids      = _data.BuildSoulRouteNodeIds(route, pointIds);

        _showAllRoutePoints = EditorGUILayout.Foldout(_showAllRoutePoints,
                                                      $"All Route Points ({ids.Count})", true);
        if (!_showAllRoutePoints) return;

        var destinations = new HashSet<int>(pointIds);
        bool hasOrigin   = !string.IsNullOrEmpty(route.originNodeId);

        EditorGUI.indentLevel++;
        for (int i = 0; i < ids.Count; i++)
        {
            string id   = ids[i];
            string mark = hasOrigin && i == 0 ? "Start" : destinations.Contains(i) ? "◆" : "·";

            string label = $"{mark}  {NodeLabel(id)}";
            if (_data.PoolAt(id) != null) label += "  (pool)";
            var node = _data.nodes.Find(n => n.id == id);
            if (node != null && node.type == LevelSelectDesignerData.NodeType.JunctionSplit)
                label += "  (junction)";

            EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>The point canvas clicks on this route go in after, or -1 when they go on the end.</summary>
    private int InsertingAfter(LevelSelectDesignerData.SoulRoute route)
        => route != null && route.routeId == _insertRouteId &&
           _insertAfterPoint >= 0 && _insertAfterPoint < route.points.Count
         ? _insertAfterPoint : -1;

    /// <summary>
    /// One row of the order list. Names the point, says whether it is an arena, a pool or a junction, and
    /// warns when the step into it has no river connecting it to the point before.
    /// </summary>
    private string PointRowLabel(LevelSelectDesignerData.SoulRoute route, int index)
    {
        var point = route.points[index];

        if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Arena)
            return $"{index + 1}. ARENA  {ArenaLabel(point.nodeId)}";

        if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake ||
            point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower)
        {
            string free = $"{index + 1}. {NodeLabel(point.nodeId)}";
            if (index > 0 && !PointsShareAPath(route.points[index - 1], point)) free += "  ⚠ no way in";
            return free;
        }

        string label = _data.PoolAt(point.nodeId) != null
            ? $"{index + 1}. POOL  {NodeLabel(point.nodeId)}"
            : $"{index + 1}. {NodeLabel(point.nodeId)}";

        var node = _data.nodes.Find(n => n.id == point.nodeId);
        if (node != null && node.type == LevelSelectDesignerData.NodeType.JunctionSplit)
            label += "  (junction)";

        // A step with no shared path is drawn as a straight link — usually a mis-click.
        if (index > 0 && !PointsShareAPath(route.points[index - 1], point))
            label += "  ⚠ no river";

        return label;
    }

    /// <summary>
    /// The route's origin: one of the pools standing a soul juice tank. A route begins nowhere
    /// else — its soul juice waits in that bowl until the tank is released. With no tank picked (or
    /// the tank since removed or changed kind) the route shows why it can't start; nothing is
    /// cleared, so putting the tank back puts the route back as it was.
    /// </summary>
    private void DrawRouteOriginTower(LevelSelectDesignerData.SoulRoute route)
    {
        var towers = _data.pools.FindAll(p => p != null && _data.SoulJuiceTankPoolAt(p.nodeId) != null);

        if (towers.Count == 0)
        {
            EditorGUILayout.HelpBox("Place a Soul Juice Tank on a pool first — a route has to begin at one.",
                                    MessageType.Warning);
            return;
        }

        var labels = new GUIContent[towers.Count + 1];
        labels[0] = new GUIContent("— none —");
        int current = 0;
        for (int i = 0; i < towers.Count; i++)
        {
            labels[i + 1] = new GUIContent($"Tank at {NodeLabel(towers[i].nodeId)}");
            if (towers[i].nodeId == route.originNodeId) current = i + 1;
        }

        int picked = EditorGUILayout.Popup(
            new GUIContent("Origin Tank", "The soul juice tank this route begins at. Its path draws out from " +
                                           "there when the tank is released."),
            current, labels);

        if (picked != current && picked > 0)
        {
            Undo.RecordObject(_data, "Set Soul Route Origin");
            route.originNodeId = towers[picked - 1].nodeId;
            MarkDirty();
        }

        if (!_data.RouteStartsAtSoulJuiceTank(route))
            EditorGUILayout.HelpBox(string.IsNullOrEmpty(route.originNodeId)
                    ? "No origin tank — this route can't start. Pick one above."
                    : $"The origin ({NodeLabel(route.originNodeId)}) has no Soul Juice Tank — this route " +
                      "can't start. Pick a tank above, or put one back on that pool.",
                MessageType.Warning);
        else if (route.points.Count > 0 &&
                 !_data.RouteStepConnects(route.originNodeId, route.points[0].nodeId))
            EditorGUILayout.LabelField("⚠ No river joins this pool to the first point.",
                                       EditorStyles.miniLabel);
    }

    /// <summary>
    /// Which soul juice path a Soul Fish Area pool's path joins — the one its last point is on. Its
    /// band is that path's, so it has no Band Width of its own.
    /// </summary>
    private void DrawSoulFishPathJoin(LevelSelectDesignerData.SoulRoute path)
    {
        var joins = _data.SoulFishPathJoins(path, out _);
        if (joins != null)
        {
            EditorGUILayout.LabelField($"Joins {joins.displayName} at {NodeLabel(path.points[path.points.Count - 1].nodeId)} " +
                                       "— same band as it.", EditorStyles.miniLabel);
            return;
        }

        EditorGUILayout.HelpBox(path.points.Count == 0
                ? "Draw the path from the pool on to a soul juice path: + Add Destination, then click nodes."
                : "The last point isn't on a soul juice path — its fish can't leave. End it on a node a " +
                  "soul juice tank's route passes through.",
            MessageType.Warning);
    }

    private string NodeLabel(string nodeId)
    {
        if (LevelSelectDesignerData.IsLakeRoutePointId(nodeId))
        {
            var lake = _data.LakeOfRouteId(nodeId);
            return $"LAKE  {(lake != null ? lake.name : "(no lake)")} point";
        }
        if (LevelSelectDesignerData.IsTowerRoutePointId(nodeId))
        {
            var tower = _data.TowerOfRoutePoint(nodeId);
            return tower != null ? $"TOWER  {StructureLabel(tower)}" : "TOWER  (structure gone)";
        }

        var arena = _data.arenas.Find(a => a.nodeId == nodeId);
        if (arena != null) return ArenaLabel(nodeId);

        var path = _data.paths.Find(p => p.nodeIds.Contains(nodeId));
        if (path != null)
        {
            string river = string.IsNullOrEmpty(path.riverName) ? path.pathId : path.riverName;
            return $"{river} node {path.nodeIds.IndexOf(nodeId)}";
        }

        return nodeId;
    }

    private string ArenaLabel(string arenaNodeId)
    {
        var arena = _data.arenas.Find(a => a.nodeId == arenaNodeId);
        if (arena == null) return arenaNodeId;
        return arena.gridData != null ? arena.gridData.name : arenaNodeId;
    }

    // ─────────────────────────────────────────────
    // ORIGIN POOL SOULS
    // Mirrors the Grid Designer's zone souls list: a fixed number of slots, each holding one
    // SoulData, filled by Auto-Assign from the unallocated pool or picked by hand. These are the
    // souls that BEGIN on this route.
    // ─────────────────────────────────────────────

    private SoulData[] _allSouls;
    private string[]   _soulLabels;

    // A slot-count change is applied on the next Layout event rather than the moment the field is
    // committed: growing or shrinking the list mid-pass changes how many controls IMGUI sees
    // between Layout and Repaint, which throws, drops the keystroke and leaves the count unchanged.
    private int    _pendingSlotCount = -1;
    private string _pendingSlotRouteId;

    private void DrawOriginPoolSouls(LevelSelectDesignerData.SoulRoute route)
    {
        if (route.souls == null) route.souls = new List<SoulData>();

        if (Event.current.type == EventType.Layout &&
            _pendingSlotCount >= 0 && _pendingSlotRouteId == route.routeId)
        {
            while (route.souls.Count < _pendingSlotCount) route.souls.Add(null);
            while (route.souls.Count > _pendingSlotCount)
            {
                // Hand the claim back before the slot goes, or the soul stays flagged as taken
                // with nothing holding it and the unallocated pile shrinks for good.
                ReleaseSoul(route.souls[route.souls.Count - 1]);
                route.souls.RemoveAt(route.souls.Count - 1);
            }
            _pendingSlotCount   = -1;
            _pendingSlotRouteId = null;
            _allSouls           = null;
            MarkDirty();
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField($"Souls in the origin pool ({CountAssigned(route)}/{route.souls.Count})",
                                   EditorStyles.miniBoldLabel);

        EditorGUILayout.BeginHorizontal();
        // Delayed, so the count is read once on commit rather than on every keystroke.
        int newCount = Mathf.Max(0, EditorGUILayout.DelayedIntField("Slots", route.souls.Count));
        EditorGUILayout.EndHorizontal();

        if (newCount != route.souls.Count)
        {
            _pendingSlotCount   = newCount;
            _pendingSlotRouteId = route.routeId;
            Repaint();
        }

        var row = BeginPanelRow();
        if (row.Button("Auto-Assign", EditorStyles.miniButton))
            AutoAssignRouteSouls(route);
        if (row.Button("Release All", EditorStyles.miniButton))
            ReleaseRouteSouls(route);
        row.Dispose();

        EnsureSoulCache();

        for (int i = 0; i < route.souls.Count; i++)
        {
            var picked = (SoulData)EditorGUILayout.ObjectField($"  {i + 1}", route.souls[i],
                                                               typeof(SoulData), false);
            if (picked != route.souls[i])
            {
                // Same swap the Grid Designer does on a zone slot: the soul leaving the slot is
                // freed and the one arriving is claimed, so the flags match what the slots hold.
                ReleaseSoul(route.souls[i]);
                ClaimSoul(picked, route);
                route.souls[i] = picked;
                MarkDirty();
                _allSouls = null;
            }
        }
    }

    private static int CountAssigned(LevelSelectDesignerData.SoulRoute route)
    {
        if (route.souls == null) return 0;
        int n = 0;
        foreach (var soul in route.souls) if (soul != null) n++;
        return n;
    }

    /// <summary>Marks a soul as taken by this route's origin pool.</summary>
    private static void ClaimSoul(SoulData soul, LevelSelectDesignerData.SoulRoute route)
    {
        if (soul == null) return;
        Undo.RecordObject(soul, "Allocate Soul To Origin Pool");
        soul.allocated          = true;
        soul.allocatedToLevelID = $"pool:{route.routeId}";
        EditorUtility.SetDirty(soul);
    }

    /// <summary>Hands a soul back to the unallocated pile.</summary>
    private static void ReleaseSoul(SoulData soul)
    {
        if (soul == null) return;
        Undo.RecordObject(soul, "Release Soul From Origin Pool");
        soul.allocated          = false;
        soul.allocatedToLevelID = "";
        EditorUtility.SetDirty(soul);
    }

    /// <summary>
    /// Fills empty slots from souls nothing has claimed yet, exactly as the Grid Designer does for
    /// a zone. The claim is marked on the SoulData with the same `allocated` flag both tools read,
    /// so a soul can never sit in a level and a pool at once — `allocatedToLevelID` names the route
    /// rather than a level, which is what the Grid Designer's "(→ …)" label then shows.
    /// </summary>
    private void AutoAssignRouteSouls(LevelSelectDesignerData.SoulRoute route)
    {
        if (route.souls == null) route.souls = new List<SoulData>();

        // Auto-Assign fills empty slots, so with no slots there is nothing for it to do. Say so
        // instead of returning silently, which read as the button being broken.
        int empty = route.souls.Count - CountAssigned(route);
        if (empty == 0)
        {
            EditorUtility.DisplayDialog("Auto-Assign Souls",
                route.souls.Count == 0
                    ? "This pool has no slots yet. Set 'Slots' to the number of souls that should "
                      + "begin on this route, then Auto-Assign fills them."
                    : "Every slot in this pool is already filled. Add slots, or Release All first.",
                "OK");
            return;
        }

        // Read the souls fresh: the Game Tester's cleanup (or anything else) may have changed them
        // since this window last looked.
        _allSouls = null;
        EnsureSoulCache();
        if (_allSouls == null || _allSouls.Length == 0)
        {
            EditorUtility.DisplayDialog("Auto-Assign Souls",
                "No SoulData assets found in the project.", "OK");
            return;
        }

        var free = new Queue<SoulData>();
        foreach (var soul in _allSouls)
            if (soul != null && !soul.allocated) free.Enqueue(soul);

        if (free.Count == 0)
        {
            LogSoulClaims();
            EditorUtility.DisplayDialog("Auto-Assign Souls",
                "No unallocated souls available. Free some with the Game Tester tool's soul cleanup.",
                "OK");
            return;
        }

        int assigned = 0;

        for (int i = 0; i < route.souls.Count && free.Count > 0; i++)
        {
            if (route.souls[i] != null) continue;

            SoulData soul = free.Dequeue();
            ClaimSoul(soul, route);
            route.souls[i] = soul;
            assigned++;
        }

        MarkDirty();
        // The claims live on the soul assets, not on the designer's working clone, so write them
        // out now — otherwise closing the window without saving loses the slots but keeps the
        // souls flagged as taken.
        AssetDatabase.SaveAssets();
        _allSouls = null;   // labels are stale now

        Debug.Log($"[LevelSelectDesigner] Assigned {assigned} soul(s) to '{route.displayName}' " +
                  $"origin pool. {free.Count} unallocated remaining.");

        if (assigned < empty)
            EditorUtility.DisplayDialog("Auto-Assign Souls",
                $"Filled {assigned} of {empty} empty slot(s) — the unallocated pile ran out.", "OK");
    }

    /// <summary>Empties the pool and hands its souls back to the unallocated pile.</summary>
    private void ReleaseRouteSouls(LevelSelectDesignerData.SoulRoute route)
    {
        if (route.souls == null) return;
        int released = 0;

        for (int i = 0; i < route.souls.Count; i++)
        {
            if (route.souls[i] == null) continue;

            ReleaseSoul(route.souls[i]);
            route.souls[i] = null;
            released++;
        }

        MarkDirty();
        AssetDatabase.SaveAssets();
        _allSouls = null;
        Debug.Log($"[LevelSelectDesigner] Released {released} soul(s) from '{route.displayName}'.");
    }

    /// <summary>Writes who holds every soul to the Console, for when Auto-Assign finds none free.</summary>
    private void LogSoulClaims()
    {
        var byHolder = new SortedDictionary<string, int>();
        foreach (var soul in _allSouls)
        {
            string key = soul == null ? "(missing asset)"
                       : !soul.allocated ? "(free)"
                       : string.IsNullOrEmpty(soul.allocatedToLevelID) ? "(taken, no holder)"
                       : soul.allocatedToLevelID;
            byHolder.TryGetValue(key, out int n);
            byHolder[key] = n + 1;
        }
        var sb = new System.Text.StringBuilder(
            $"[LevelSelectDesigner] Auto-Assign found no free souls among {_allSouls.Length}:");
        foreach (var kv in byHolder) sb.Append($"\n  {kv.Key}: {kv.Value}");
        Debug.Log(sb.ToString());
    }

    private void EnsureSoulCache()
    {
        // A soul asset that was reimported, regenerated or deleted since the list was built reads as
        // null here, and every null was skipped as "not free" — so a list gone stale this way said
        // no souls were unallocated when all of them were. Rebuild whenever one has gone.
        if (_allSouls != null && System.Array.TrueForAll(_allSouls, s => s != null)) return;

        var found = new List<SoulData>();
        foreach (string guid in AssetDatabase.FindAssets("t:SoulData"))
        {
            var soul = AssetDatabase.LoadAssetAtPath<SoulData>(AssetDatabase.GUIDToAssetPath(guid));
            if (soul != null) found.Add(soul);
        }
        found.Sort((a, b) => a.soulDataIdentity.CompareTo(b.soulDataIdentity));
        _allSouls = found.ToArray();

        _soulLabels = new string[_allSouls.Length];
        for (int i = 0; i < _allSouls.Length; i++)
            _soulLabels[i] = $"{_allSouls[i].soulDataIdentity}: {_allSouls[i].name}";
    }

    // ─────────────────────────────────────────────
    // INPUT
    // ─────────────────────────────────────────────

    // The waypoint being dragged on the selected route (-1 = none), and whether it has moved off
    // the node it was pressed on — a press that never moves is a click.
    private int  _routeDragPoint = -1;
    private bool _routeDragMoved;

    private void HandleSoulRouteMode(Event e)
    {
        var route = _data.soulRoutes.Find(r => r.routeId == _selectedRouteId);
        if (route == null) return;

        // Enter is Done: clicks add no more destinations until adding is turned back on.
        if (e.type == EventType.KeyDown &&
            (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
        {
            _addingRouteId    = null;
            _insertAfterPoint = -1;
            Repaint();
            e.Use();
            return;
        }

        if (HandleRouteWaypointDrag(e, route)) return;

        if (e.type != EventType.MouseDown || e.button != 0) return;

        string nodeId = FindNodeAtCanvas(e.mousePosition);
        if (!string.IsNullOrEmpty(nodeId))
        {
            AddRoutePointAt(route, nodeId, e.shift);
            e.Use();
            return;
        }

        // Off the nodes: a lollipop tower, or anywhere on a lake's water.
        if (e.shift) return;
        var free = FreeRoutePointAt(e.mousePosition);
        if (free == null) return;

        AddRoutePoint(route, free);
        e.Use();
    }

    /// <summary>
    /// A new point for a click off the nodes: round the lollipop tower under it, or on the lake
    /// water under it. Null when it is on neither.
    /// </summary>
    private LevelSelectDesignerData.SoulRoutePoint FreeRoutePointAt(Vector2 canvas)
    {
        foreach (string id in StructuresAtCanvas(canvas))
        {
            var s = _data.StructureById(id);
            if (LevelSelectDesignerData.IsLollipopTower(s)) return MakeTowerRoutePoint(s);
        }

        Vector3 world = CanvasToWorldPos(canvas);
        var     lake  = _data.LakeAt(world);
        return lake != null ? MakeLakeRoutePoint(world, lake) : null;
    }

    private static LevelSelectDesignerData.SoulRoutePoint MakeLakeRoutePoint(
        Vector3 world, LevelSelectDesignerData.DesignerLake lake)
        => new LevelSelectDesignerData.SoulRoutePoint
        {
            kind           = LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake,
            nodeId         = LevelSelectDesignerData.NewLakeRoutePointId(),
            lakePositionXZ = new Vector2(world.x, world.z),
            lakeId         = lake.id,
            curve          = 1f,
        };

    private static LevelSelectDesignerData.SoulRoutePoint MakeTowerRoutePoint(
        LevelSelectDesignerData.DesignerStructure s)
        => new LevelSelectDesignerData.SoulRoutePoint
        {
            kind        = LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower,
            nodeId      = LevelSelectDesignerData.TowerRoutePointId(s.structureId),
            structureId = s.structureId,
        };

    /// <summary>
    /// Under a lake or tower point: a lake point's Curve, a tower point's Ring Radius — the ring the
    /// soul juice goes round and the fish circle on.
    /// </summary>
    private void DrawFreeRoutePointFields(LevelSelectDesignerData.SoulRoutePoint point)
    {
        if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake)
        {
            EditorGUI.BeginChangeCheck();
            float curve = EditorGUILayout.Slider(
                new GUIContent("Curve", "How rounded the route runs through this point: 0 a sharp corner, " +
                                        "1 fully rounded."), point.curve, 0f, 1f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_data, "Lake Point Curve");
                point.curve = curve;
                MarkDirty();
            }
            if (_data.LakeOfRouteId(point.nodeId) == null)
                EditorGUILayout.HelpBox("This point isn't on a lake any more — drag it back onto the water.",
                                        MessageType.Warning);
        }
        else if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower)
        {
            EditorGUI.BeginChangeCheck();
            float ring = EditorGUILayout.DelayedFloatField(
                new GUIContent("Ring Radius", "The ring round the tower: the soul juice goes round it, and at a " +
                                              "stop off point the fish circle on it."), point.ringRadius);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_data, "Tower Ring Radius");
                point.ringRadius = Mathf.Max(0.1f, ring);
                MarkDirty();
            }

            var tower = _data.TowerOfRoutePoint(point.nodeId);
            if (tower == null)
                EditorGUILayout.HelpBox("Its structure is gone — remove this point.", MessageType.Warning);
            else if (!LevelSelectDesignerData.IsLollipopTower(tower))
                EditorGUILayout.HelpBox("Its structure no longer has a Lollipop top.", MessageType.Warning);
            else if (_data.LakeOfRouteId(point.nodeId) == null)
                EditorGUILayout.HelpBox("This tower doesn't stand in a lake — a route can only go round it on " +
                                        "a lake's water.", MessageType.Warning);
        }
    }

    /// <summary>
    /// Press on one of the selected route's waypoints and drag: it jumps node to node under the
    /// mouse and the route redraws along the rivers. A press that never leaves its node is a
    /// click — on the route's end waypoint that turns adding on from there, anywhere else it adds
    /// a destination while adding is on.
    /// </summary>
    private bool HandleRouteWaypointDrag(Event e, LevelSelectDesignerData.SoulRoute route)
    {
        if (e.type == EventType.MouseDown && e.button == 0 && !e.shift)
        {
            _routeDragPoint = -1;

            int index = RoutePointIndexAt(route, e.mousePosition);
            if (index < 0) return false;

            _routeDragPoint = index;
            _routeDragMoved = false;
            e.Use();
            return true;
        }

        if (_routeDragPoint < 0 || _routeDragPoint >= route.points.Count)
        {
            _routeDragPoint = -1;
            return false;
        }

        if (e.type == EventType.MouseDrag)
        {
            var point = route.points[_routeDragPoint];

            // A lake point slides over the water, held on its lake; a tower point stays on its tower.
            if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake)
            {
                Vector3 world = CanvasToWorldPos(e.mousePosition);
                var     lake  = _data.LakeAt(world);
                if (lake != null && (lake.id == point.lakeId || _data.LakeById(point.lakeId) == null))
                {
                    if (!_routeDragMoved) Undo.RecordObject(_data, "Move Soul Route Point");
                    _routeDragMoved      = true;
                    point.lakePositionXZ = new Vector2(world.x, world.z);
                    point.lakeId         = lake.id;
                    MarkDirty();
                    Repaint();
                }
                e.Use();
                return true;
            }
            if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower)
            {
                e.Use();
                return true;
            }

            string nodeId = FindNodeAtCanvas(e.mousePosition);
            if (!string.IsNullOrEmpty(nodeId) && nodeId != point.nodeId)
            {
                if (!_routeDragMoved) Undo.RecordObject(_data, "Move Soul Route Point");
                _routeDragMoved = true;
                route.points[_routeDragPoint] = MakeRoutePoint(nodeId);
                MarkDirty();
                Repaint();
            }
            e.Use();
            return true;
        }

        if (e.type == EventType.MouseUp)
        {
            int  index = _routeDragPoint;
            bool moved = _routeDragMoved;
            _routeDragPoint = -1;
            e.Use();
            if (moved) return true;

            if (index == route.points.Count - 1)
            {
                // The end clicked again while already adding would only repeat it.
                if (_addingRouteId == route.routeId && InsertingAfter(route) < 0) return true;

                _addingRouteId    = route.routeId;
                _insertAfterPoint = -1;
                ShowNotification(new GUIContent("Carrying on from the end — click the next destination"));
                Repaint();
            }
            else
            {
                var pressed = route.points[index];
                if (pressed.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake)
                {
                    // A new lake point here — a lake point is never taken twice.
                    Vector3 world = CanvasToWorldPos(e.mousePosition);
                    var     lake  = _data.LakeAt(world);
                    if (lake != null) AddRoutePoint(route, MakeLakeRoutePoint(world, lake));
                }
                else if (pressed.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower &&
                         _data.TowerOfRoutePoint(pressed.nodeId) is { } tower)
                    AddRoutePoint(route, MakeTowerRoutePoint(tower));
                else
                    AddRoutePointAt(route, pressed.nodeId, false);
            }
            return true;
        }

        return false;
    }

    /// <summary>
    /// The selected route's point under the cursor, last first: a lake point by its dot, a tower
    /// point by its tower, a node point by its node. -1 when none.
    /// </summary>
    private int RoutePointIndexAt(LevelSelectDesignerData.SoulRoute route, Vector2 canvas)
    {
        float reach = Mathf.Max(Mathf.Max(route.bandWidth * _zoom, 1f), 8f);
        for (int i = route.points.Count - 1; i >= 0; i--)
        {
            var point = route.points[i];
            if (point?.kind != LevelSelectDesignerData.SoulRoutePoint.PointKind.Lake) continue;
            if (Vector2.Distance(WorldToCanvas(WorldPosOfNode(point.nodeId)), canvas) <= reach) return i;
        }

        foreach (string id in StructuresAtCanvas(canvas))
        {
            string towerId = LevelSelectDesignerData.TowerRoutePointId(id);
            int    index   = route.points.FindLastIndex(p => p != null && p.nodeId == towerId);
            if (index >= 0) return index;
        }

        string nodeId = FindNodeAtCanvas(canvas);
        return string.IsNullOrEmpty(nodeId) ? -1 : route.points.FindLastIndex(p => p != null && p.nodeId == nodeId);
    }

    /// <summary>A waypoint on a node — an arena point when the node is an arena's, arriving by its door.</summary>
    private LevelSelectDesignerData.SoulRoutePoint MakeRoutePoint(string nodeId)
    {
        var arena = _data.arenas.Find(a => a.nodeId == nodeId);
        return new LevelSelectDesignerData.SoulRoutePoint
        {
            kind = arena != null
                ? LevelSelectDesignerData.SoulRoutePoint.PointKind.Arena
                : LevelSelectDesignerData.SoulRoutePoint.PointKind.Node,
            nodeId      = nodeId,
            entranceIn  = arena != null ? arena.entranceIndex : -1,
            entranceOut = -1
        };
    }

    private void AddRoutePointAt(LevelSelectDesignerData.SoulRoute route, string nodeId, bool shift)
    {
        if (!shift && _addingRouteId != route.routeId)
        {
            ShowNotification(new GUIContent("Press + Add Destination (or click the route's end) to add"));
            return;
        }

        // Shift-click sets the origin — only onto a soul juice tank, since a route begins nowhere
        // else; a plain click appends the next point on the journey.
        if (shift)
        {
            if (_data.RouteStartsAtSoulFishArea(route))
            {
                ShowNotification(new GUIContent("A soul fish pool's path always starts at its pool"));
                return;
            }
            if (_data.SoulJuiceTankPoolAt(nodeId) == null)
            {
                ShowNotification(new GUIContent("A route has to begin at a Soul Juice Tank"));
                return;
            }
            route.originNodeId = nodeId;
        }
        else
        {
            Undo.RecordObject(_data, "Add Soul Route Point");
            InsertRoutePoint(route, MakeRoutePoint(nodeId));
        }

        MarkDirty();
        Repaint();
    }

    /// <summary>A lake point or tower point clicked onto the route, where adding is on.</summary>
    private void AddRoutePoint(LevelSelectDesignerData.SoulRoute route, LevelSelectDesignerData.SoulRoutePoint point)
    {
        if (_addingRouteId != route.routeId)
        {
            ShowNotification(new GUIContent("Press + Add Destination (or click the route's end) to add"));
            return;
        }

        Undo.RecordObject(_data, "Add Soul Route Point");

        if (point.kind == LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower)
        {
            // A lollipop tower is there to be a stop off point on a soul juice path, its ring clear
            // of the tower and its band.
            point.stop = _data.RouteStartsAtSoulJuiceTank(route);
            var tower = _data.TowerOfRoutePoint(point.nodeId);
            if (tower != null)
            {
                float footprint = tower.shape == LevelSelectDesignerData.StructureShape.Block
                    ? 0.5f * Mathf.Sqrt(tower.width * tower.width + tower.depth * tower.depth)
                    : tower.radius;
                point.ringRadius = Mathf.Max(point.ringRadius, footprint + route.bandWidth + 0.2f);
            }
        }

        InsertRoutePoint(route, point);
        MarkDirty();
        Repaint();
    }

    // Into the route after the + row's point (moving that on), or on the end.
    private void InsertRoutePoint(LevelSelectDesignerData.SoulRoute route, LevelSelectDesignerData.SoulRoutePoint point)
    {
        int after = InsertingAfter(route);
        if (after >= 0)
        {
            route.points.Insert(after + 1, point);
            _insertAfterPoint = after + 1;
        }
        else
        {
            route.points.Add(point);
        }
    }

    // ─────────────────────────────────────────────
    // DRAWING
    // ─────────────────────────────────────────────

    private void DrawSoulRoutes()
    {
        if (Event.current.type != EventType.Repaint) return;
        if (_data.soulRoutes == null || _data.soulRoutes.Count == 0) return;
        if (!LevelSelectDesignerSettings.SoulShow) return;

        Color dotCol = Faded(LevelSelectDesignerSettings.SoulDotColour);
        float points = LevelSelectDesignerSettings.SoulPointsOpacity;

        foreach (var route in _data.soulRoutes)
        {
            bool selected = route.routeId == _selectedRouteId;

            // Unselected routes sit back so they don't fight the river for attention.
            Color band = LevelSelectDesignerSettings.SoulRouteColours ? route.editorColor : LevelSelectDesignerSettings.SoulRouteColour;
            band.a = selected ? LevelSelectDesignerSettings.SoulSelBandOpacity : LevelSelectDesignerSettings.SoulBandOpacity;
            band   = Faded(band);

            // A Soul Fish Area pool's path is as wide as the soul juice path it joins.
            bool  fishPool  = _data.RouteStartsAtSoulFishArea(route);
            var   joins     = fishPool ? _data.SoulFishPathJoins(route, out _) : null;
            var   pixelPath = BuildRoutePixelPath(route);
            float halfWidth = Mathf.Max((joins != null ? joins.bandWidth : route.bandWidth) * _zoom, 1f);

            if (route.routeId == _previewRouteId)
                pixelPath = PreviewDrawnPath(pixelPath);

            // Band — filled quads along the path, discs at the joints keep it gapless.
            Handles.color = band;
            for (int i = 0; i < pixelPath.Count - 1; i++)
            {
                Vector2 a = pixelPath[i];
                Vector2 b = pixelPath[i + 1];
                Vector2 d = b - a;
                if (d.sqrMagnitude < 0.0001f) continue;
                d.Normalize();

                Vector2 n = new Vector2(-d.y, d.x) * halfWidth;
                Handles.DrawAAConvexPolygon((Vector3)(a + n), (Vector3)(b + n),
                                            (Vector3)(b - n), (Vector3)(a - n));
                if (i > 0) Handles.DrawSolidDisc(a, Vector3.forward, halfWidth);
            }

            // Origin — where this route's souls begin. At a soul juice tank that is its orb; a
            // route without one keeps its old marker, drawn grey so it reads as not able to start.
            if (!string.IsNullOrEmpty(route.originNodeId))
            {
                Vector2 origin    = WorldToCanvas(WorldPosOfNode(route.originNodeId));
                var     towerPool = _data.SoulJuiceTankPoolAt(route.originNodeId);

                // A soul fish pool's path starts as a point, the pool itself already being there.
                float radius = towerPool != null
                    ? towerPool.soulJuiceTank.Scaled(towerPool.towerScale).orbRadius
                    : fishPool ? halfWidth / _zoom : route.originRadius;

                Color fill = band;
                if (towerPool == null && !fishPool) fill = new Color(0.5f, 0.5f, 0.5f, band.a);

                Handles.color = fill;
                Handles.DrawSolidDisc(origin, Vector3.forward, Mathf.Max(radius * _zoom, 4f));
                Handles.color = dotCol;
                Handles.DrawSolidDisc(origin, Vector3.forward, Mathf.Max(radius * _zoom * 0.35f, 2f));
            }

            // Solid disc + black dot at every authored point.
            float dotR = Mathf.Max(halfWidth * 0.45f, 3f);
            if (LevelSelectDesignerSettings.SoulPoints)
            {
                foreach (var point in route.points)
                {
                    Vector2 p = WorldToCanvas(WorldPosOfNode(point.nodeId));
                    Handles.color = new Color(band.r, band.g, band.b, band.a * points);
                    Handles.DrawSolidDisc(p, Vector3.forward, halfWidth);
                    Handles.color = new Color(dotCol.r, dotCol.g, dotCol.b, dotCol.a * points);
                    Handles.DrawSolidDisc(p, Vector3.forward, dotR);
                }
            }

            if (selected) DrawRouteTowerRings(route, band);

            if (LevelSelectDesignerSettings.SoulArrows && (selected || LevelSelectDesignerSettings.SoulArrowsAll))
                DrawRouteFlowArrows(pixelPath, halfWidth);
        }
    }

    /// <summary>
    /// The route as canvas points. The SHAPE comes from LevelSelectDesignerData.BuildSoulRouteNodeIds
    /// — the same walk the runtime swims — so what is drawn here cannot disagree with what the fish
    /// do. Only the id-to-position step is local, because the designer has corrected node positions
    /// the asset does not.
    /// </summary>
    private List<Vector2> BuildRoutePixelPath(LevelSelectDesignerData.SoulRoute route)
    {
        var ids  = _data.BuildSoulRouteNodeIds(route);
        var line = new List<Vector3>(ids.Count);

        for (int k = 0; k < ids.Count; k++)
        {
            line.Add(WorldPosOfNode(ids[k]));

            // Across a lake: the same free curve the fish swim (SoulRouteCurve.LakeCrossing), from
            // the mouth in to the mouth out.
            if (k < ids.Count - 1 && _data.IsLakeRouteStep(ids[k], ids[k + 1]))
            {
                int m = k + 1;
                while (m < ids.Count - 1 && _data.IsLakeRouteStep(ids[m], ids[m + 1])) m++;

                bool    riverOut = m < ids.Count - 1;
                Vector3 end      = riverOut ? WorldPosOfNode(ids[m]) : default;
                Vector3 endDir   = riverOut ? WorldPosOfNode(ids[m + 1]) - end : default;
                endDir.y = 0f;
                SoulRouteCurve.LakeCrossing(_data, ids, k, m, line, null, riverOut, end,
                                            endDir.sqrMagnitude > 1e-8f ? endDir.normalized : Vector3.zero);
                k = m;   // the crossing ends on that id
            }
        }

        var pts = new List<Vector2>(line.Count);
        foreach (var p in line) pts.Add(WorldToCanvas(p));
        return pts;
    }

    /// <summary>The ring round each tower point of a route, a thick line in the band's colour.</summary>
    private void DrawRouteTowerRings(LevelSelectDesignerData.SoulRoute route, Color band)
    {
        Handles.color = new Color(band.r, band.g, band.b, Mathf.Max(band.a, Faded(Color.white, 0.6f).a));
        foreach (var point in route.points)
        {
            if (point?.kind != LevelSelectDesignerData.SoulRoutePoint.PointKind.Tower) continue;
            Vector3 c = WorldPosOfNode(point.nodeId);
            float   r = Mathf.Max(0.1f, point.ringRadius);

            var ring = new Vector3[49];
            for (int i = 0; i < ring.Length; i++)
            {
                float a = 2f * Mathf.PI * i / (ring.Length - 1);
                ring[i] = WorldToCanvas(new Vector3(c.x + Mathf.Cos(a) * r, c.y, c.z + Mathf.Sin(a) * r));
            }
            Handles.DrawAAPolyLine(3f, ring);
        }
    }

    /// <summary>
    /// The part of the route drawn so far in a preview: as far from the origin as the scene's
    /// Travelling Soul Fish Controller's Zone Draw Speed has carried it since Preview was pressed.
    /// Keeps the window repainting until the band reaches the end, then ends the preview.
    /// </summary>
    private List<Vector2> PreviewDrawnPath(List<Vector2> pixelPath)
    {
        var   fish   = UnityEngine.Object.FindFirstObjectByType<TravellingSoulFishController>();
        float draw   = fish != null ? fish.ZoneDrawSpeed : 1.2f;
        float speed  = Mathf.Max(draw, 0.01f) * _zoom;   // world units/s → canvas pixels/s
        float length = (float)(EditorApplication.timeSinceStartup - _previewStartTime) * speed;

        var drawn = new List<Vector2>(pixelPath.Count);
        if (pixelPath.Count > 0) drawn.Add(pixelPath[0]);

        float travelled = 0f;
        for (int i = 0; i < pixelPath.Count - 1; i++)
        {
            float seg = Vector2.Distance(pixelPath[i], pixelPath[i + 1]);
            if (travelled + seg >= length)
            {
                float t = seg > 0.0001f ? (length - travelled) / seg : 1f;
                drawn.Add(Vector2.Lerp(pixelPath[i], pixelPath[i + 1], t));
                Repaint();
                return drawn;
            }
            travelled += seg;
            drawn.Add(pixelPath[i + 1]);
        }

        _previewRouteId = null;
        Repaint();
        return drawn;
    }

    private bool PointsShareAPath(LevelSelectDesignerData.SoulRoutePoint a,
                                  LevelSelectDesignerData.SoulRoutePoint b)
    {
        return _data.RouteStepConnects(a.nodeId, b.nodeId);
    }

    /// <summary>
    /// Chevrons spaced along the band pointing in point order — the direction souls travel.
    /// Same construction as the Grid Designer's zone arrows so the two read alike.
    /// </summary>
    private static void DrawRouteFlowArrows(List<Vector2> pixelPath, float halfWidth)
    {
        if (pixelPath == null || pixelPath.Count < 2) return;

        float scale   = LevelSelectDesignerSettings.SoulArrowScale;
        float spacing = Mathf.Max(halfWidth * 3f, 28f) * Mathf.Max(scale, 0.1f);
        float size    = Mathf.Clamp(halfWidth * 0.8f, 5f, 16f) * scale;
        Handles.color = Faded(LevelSelectDesignerSettings.SoulArrowColour, LevelSelectDesignerSettings.SoulArrowsOpacity);

        float next        = spacing * 0.5f;
        float accumulated = 0f;

        for (int i = 0; i < pixelPath.Count - 1; i++)
        {
            Vector2 a   = pixelPath[i];
            Vector2 b   = pixelPath[i + 1];
            float   len = Vector2.Distance(a, b);
            if (len < 0.0001f) continue;
            Vector2 dir = (b - a) / len;

            while (next <= accumulated + len)
            {
                Vector2 p     = a + dir * (next - accumulated);
                Vector2 perp  = new Vector2(-dir.y, dir.x);
                Vector2 tip   = p + dir * size;
                Vector2 backL = p - dir * size * 0.4f + perp * size * 0.7f;
                Vector2 backR = p - dir * size * 0.4f - perp * size * 0.7f;
                Handles.DrawAAConvexPolygon((Vector3)tip, (Vector3)backL, (Vector3)backR);
                next += spacing;
            }

            accumulated += len;
        }
    }
}

#endif
