using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Rim Wall Presets, and what they carry onto a rim wall — on a river node or right round a pool:
/// its thickness, a material to draw it in, how it fades (Occlusion), and its portholes and
/// carvings. Linked like a Wall Preset: picking one puts its settings on the wall, Edit opens it
/// in the Preset Editor, and every rim wall wearing it changes with it. Side, Height and Run to
/// End of River stay with each node; Height with each pool.
///
/// Each stretch of rim wall on a river is a piece of its own under its run
/// (<c>RiverRimWall_…</c>), so it can wear its own material, fade on its own and carry its own
/// <see cref="WallCarvings.MaxPerChunk"/> carvings. A pool's was a piece of its own already.
///
/// Portholes are cut by the builder (<see cref="RiverMeshBuilder.RimWallLine"/>), the way a wall
/// node's are; carvings are handed to the piece's renderer as a wall chunk's are. Both are placed
/// from a node along the wall (on a pool, round it clockwise from its north point), and shown by
/// the Designer Overlay before anything is generated.
/// </summary>
public partial class LevelDesigner
{
    internal const string RimWallPresetFolder = "Assets/ScriptsData/DataScripts/RimWallPresets";

    // ─────────────────────────────────────────────
    // PRESET ROW
    // ─────────────────────────────────────────────

    /// <summary>A river node's Rim Wall Preset row. Picking one puts its settings on the node and rebuilds.</summary>
    private void DrawRimWallPresetRow(LevelSelectDesignerData.DesignerRimWall wall, Action rebuild)
    {
        var picked = DrawPresetRow(RimWallPresetLabel, wall.rimWallPreset, RimWallPresetFolder, "Rim Wall",
            () =>
            {
                var made = CreateInstance<RimWallPreset>();
                made.CopyFrom(RimWallSettings.Of(wall));
                return made;
            },
            made =>
            {
                if (_data == null) return;
                Undo.RecordObject(_data, "New Rim Wall Preset");
                wall.rimWallPreset = made;
                MarkDirty();
                Repaint();
            });

        if (picked == wall.rimWallPreset) return;
        Undo.RecordObject(_data, "Load Rim Wall Preset");
        wall.rimWallPreset = picked;
        if (picked != null) picked.Build().ApplyTo(wall);
        MarkDirty();
        GUI.FocusControl(null);
        rebuild?.Invoke();
    }

    /// <summary>A pool's Rim Wall Preset row. Picking one puts its settings on the pool's wall and rebuilds.</summary>
    private void DrawRimWallPresetRow(LevelSelectDesignerData.PoolRimWall wall, Action rebuild)
    {
        var picked = DrawPresetRow(RimWallPresetLabel, wall.rimWallPreset, RimWallPresetFolder, "Rim Wall",
            () =>
            {
                var made = CreateInstance<RimWallPreset>();
                made.CopyFrom(RimWallSettings.Of(wall));
                return made;
            },
            made =>
            {
                if (_data == null) return;
                Undo.RecordObject(_data, "New Rim Wall Preset");
                wall.rimWallPreset = made;
                MarkDirty();
                Repaint();
            });

        if (picked == wall.rimWallPreset) return;
        Undo.RecordObject(_data, "Load Rim Wall Preset");
        wall.rimWallPreset = picked;
        if (picked != null) picked.Build().ApplyTo(wall);
        MarkDirty();
        GUI.FocusControl(null);
        rebuild?.Invoke();
    }

    private static readonly GUIContent RimWallPresetLabel = new GUIContent("Rim Wall Preset",
        "The rim wall presets kept in " + RimWallPresetFolder + ". Picking one puts its thickness, material, " +
        "occlusion, portholes and carvings on this wall; Edit changes them for every rim wall using it.");

    // ─────────────────────────────────────────────
    // SETTINGS FIELDS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A rim wall's preset settings: Material Override, Thickness, Occlusion, then its Portholes and
    /// Carvings, each added and removed here. Hands back an edited copy, so the caller writes it
    /// only when GUI.changed says so. <paramref name="pool"/> words the placing for a pool's wall.
    /// Drawn by the designer and the Preset Editor alike.
    /// </summary>
    internal static RimWallSettings DrawRimWallSettingsFields(RimWallSettings settings, bool pool)
    {
        var s = (settings ?? new RimWallSettings()).Clone();

        s.materialOverride = (Material)EditorGUILayout.ObjectField(
            new GUIContent("Material Override", "The material the wall is drawn in. None: the river material" +
                                                (pool ? " (the pool's own)." : ".")),
            s.materialOverride, typeof(Material), false);
        s.thickness = EditorGUILayout.Slider(
            new GUIContent("Thickness", "How much of the rim's width it takes, in the middle of the rim — 1 is " +
                                        "the whole rim." + (pool ? " Each opening is cut along the same share of " +
                                                                   "the arriving river's rim." : "")),
            s.thickness, RiverMeshBuilder.RimWallMinThickness, 1f);
        OcclusionField(ref s.occlusion, ref s.occlusionStyle);

        string alongTip = pool
            ? "How far round the wall it is, clockwise seen from above, from the pool's north point."
            : "Moves it along the wall from its node — the way the path was drawn when positive, back when negative.";

        // Portholes.
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Portholes", EditorStyles.miniBoldLabel);
        int remove = -1;
        for (int i = 0; i < s.portholes.Count; i++)
        {
            var h = s.portholes[i];
            if (h == null) continue;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                h.enabled = EditorGUILayout.ToggleLeft(
                    new GUIContent($"Porthole {i + 1}", "Whether the porthole is on. Kept when off, so its settings come back."),
                    h.enabled);
                if (GUILayout.Button("Remove", GUILayout.Width(64))) { remove = i; GUI.changed = true; }
            }
            using (new EditorGUI.DisabledScope(!h.enabled))
            {
                h.radius = Mathf.Max(0f, EditorGUILayout.FloatField(
                    new GUIContent("Radius", "The porthole's radius, cut straight across the wall's thickness. Kept " +
                                             "small enough to fit between the rim and the wall's top."),
                    h.radius));
                h.height = EditorGUILayout.FloatField(
                    new GUIContent("Height", "How high the porthole's centre is above the rim top. Kept so the hole " +
                                             "stays in the wall."),
                    h.height);
                h.offsetAlong = EditorGUILayout.FloatField(new GUIContent("Offset Along", alongTip), h.offsetAlong);
            }
            EditorGUILayout.EndVertical();
        }
        if (remove >= 0) s.portholes.RemoveAt(remove);
        if (GUILayout.Button("Add Porthole"))
        {
            s.portholes.Add(new LevelSelectDesignerData.DesignerRimWallPorthole());
            GUI.changed = true;
        }

        // Carvings.
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("Carvings", EditorStyles.miniBoldLabel);
        var library = CarvingCore.Library(make: false);
        remove = -1;
        for (int i = 0; i < s.carvings.Count; i++)
        {
            var c = s.carvings[i];
            if (c == null) continue;
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            using (new EditorGUILayout.HorizontalScope())
            {
                c.enabled = EditorGUILayout.ToggleLeft(
                    new GUIContent($"Carving {i + 1}", "Whether the carving is on. Kept when off, so its settings come back."),
                    c.enabled);
                if (GUILayout.Button("Remove", GUILayout.Width(64))) { remove = i; GUI.changed = true; }
            }
            using (new EditorGUI.DisabledScope(!c.enabled))
            {
                var v = new CarvingCore.Rows
                {
                    name = c.carvingName, height = c.height, offsetAlong = c.offsetAlong,
                    scale = c.scale, rotation = c.rotation, strength = c.strength,
                };
                var face = c.face;
                CarvingCore.DrawRows(ref v, library,
                    () => face = (LevelSelectDesignerData.RimWallCarvingFace)EditorGUILayout.EnumPopup(
                        new GUIContent("Face", "Which face it is on: the one toward the " + (pool ? "pool" : "river") +
                                               ", or the one away from it (Back Face)."),
                        face),
                    "How high the carving's middle is above the rim top.", alongTip);
                c.carvingName = v.name ?? "";
                c.face        = face;
                c.height      = v.height;
                c.offsetAlong = v.offsetAlong;
                c.scale       = Mathf.Max(0.0001f, v.scale);
                c.rotation    = v.rotation;
                c.strength    = Mathf.Max(0f, v.strength);
            }
            EditorGUILayout.EndVertical();
        }
        if (remove >= 0) s.carvings.RemoveAt(remove);
        if (GUILayout.Button("Add Carving"))
        {
            CarvingCore.Library(make: true);
            s.carvings.Add(new LevelSelectDesignerData.DesignerRimWallCarving());
            GUI.changed = true;
        }
        EditorGUILayout.LabelField($"A stretch of wall draws {WallCarvings.MaxPerChunk} carvings at most.",
                                   EditorStyles.wordWrappedMiniLabel);

        return s;
    }

    // ─────────────────────────────────────────────
    // PRESET EDITS
    // ─────────────────────────────────────────────

    /// <summary>
    /// A Rim Wall Preset was just edited in the Preset Editor: every river node and pool wearing it
    /// takes its settings again and goes on <paramref name="rebuilds"/>. Inside the edit's Undo record.
    /// </summary>
    private void TakeRimWallPreset(RimWallPreset preset, Dictionary<object, Action> rebuilds)
    {
        if (preset == null) return;

        if (_data.rimWalls != null)
            foreach (var wall in _data.rimWalls)
            {
                if (wall == null || wall.rimWallPreset != preset) continue;
                preset.Build().ApplyTo(wall);
                var path = _data.paths.Find(p => p.nodeIds.Contains(wall.nodeId));
                if (path == null) continue;
                string pathId = path.pathId;
                rebuilds["Walkway:" + pathId] = () => RebuildWalkwaysOnPath(pathId, false);
            }

        foreach (var pool in _data.pools)
        {
            if (pool?.rimWall == null || pool.rimWall.rimWallPreset != preset) continue;
            preset.Build().ApplyTo(pool.rimWall);
            var p = pool;
            rebuilds["PoolRimWall:" + p.nodeId] = () => RebuildPoolRimWall(p);
        }
    }

    // ─────────────────────────────────────────────
    // A RUN'S PIECES
    // ─────────────────────────────────────────────

    /// <summary>One stretch of rim wall on a run, as it is built: the builder's wall, its piece's name, its settings and the nodes placing features on it.</summary>
    private struct RimWallPiece
    {
        public RiverMeshBuilder.RimWall wall;
        public string name;
        public LevelSelectDesignerData.DesignerRimWall settings;
        public List<(string nodeId, Vector3 node, LevelSelectDesignerData.DesignerRimWall own)> owners;
    }

    // Every rim wall piece under a run starts with this.
    private static string RimWallPiecePrefix(RiverRunMesh record) =>
        $"RiverRimWall_{record.meshAssetName.Replace("RiverRun_", string.Empty)}_";

    /// <summary>The stretches of rim wall along a run, each as its own piece — in the run's own space.</summary>
    private List<RimWallPiece> RimWallPiecesFor(RiverRunMesh record)
    {
        var pieces = new List<RimWallPiece>();
        if (record?.pathNodes == null || record.pathNodes.Count < 2 || string.IsNullOrEmpty(record.meshAssetName))
            return pieces;

        var ids = record.pathNodes.Select(n => n.nodeId).ToList();
        foreach (var s in RimWallStretches(ids))
        {
            var owners = new List<(string, Vector3, LevelSelectDesignerData.DesignerRimWall)>();
            var holes  = new List<RiverMeshBuilder.RimWallHole>();
            foreach (int i in s.owners ?? new List<int>())
            {
                var own = _data.RimWallAt(ids[i]);
                if (own == null) continue;
                Vector3 node = record.pathNodes[i].position;
                owners.Add((ids[i], node, own));
                if (own.portholes == null) continue;
                for (int h = 0; h < own.portholes.Count; h++)
                {
                    var hole = own.portholes[h];
                    if (hole == null || !hole.enabled || hole.radius <= 0f) continue;
                    holes.Add(new RiverMeshBuilder.RimWallHole
                    {
                        node = node, along = hole.offsetAlong, radius = hole.radius, height = hole.height, index = h,
                    });
                }
            }

            pieces.Add(new RimWallPiece
            {
                wall = new RiverMeshBuilder.RimWall
                {
                    from      = record.pathNodes[s.from].position,
                    to        = record.pathNodes[s.to].position,
                    side      = s.side,
                    height    = s.settings.height,
                    thickness = s.settings.thickness,
                    holes     = holes,
                },
                name     = RimWallPiecePrefix(record) + $"{SanitiseAssetName(ids[s.from])}_{(s.side > 0 ? "R" : "L")}",
                settings = s.settings,
                owners   = owners,
            });
        }
        return pieces;
    }

    /// <summary>
    /// Builds each stretch of rim wall along a run as a piece of its own under the run — in its
    /// own material, fading on its own, with its portholes cut and its carvings handed to it —
    /// and takes away any piece no stretch makes any more.
    /// </summary>
    private void RefreshRimWallPieces(RiverRunMesh record, RiverProfile profile, List<Vector3> centres,
                                      List<Vector3> forwards, List<RiverMeshBuilder.WalkwayFlat> flats,
                                      RiverMeshBuilder.RimWallPool poolAtStart, RiverMeshBuilder.RimWallPool poolAtEnd)
    {
        if (record == null || string.IsNullOrEmpty(record.meshAssetName)) return;

        string prefix = RimWallPiecePrefix(record);
        var    keep   = new HashSet<string>();

        foreach (var piece in RimWallPiecesFor(record))
        {
            var built = RiverMeshBuilder.BuildWalkways(profile, centres, forwards, null, flats, MeshEdge,
                StoneShadingForBuild, null, null, new[] { piece.wall }, poolAtStart, poolAtEnd);
            if (built == null || built.vertexCount == 0)
            {
                if (built != null) DestroyImmediate(built);
                continue;
            }

            // Its preset named for the Designer Overlay.
            var mesh = SaveGeneratedMesh(piece.name, built, piece.settings.rimWallPreset);
            if (mesh == null) continue;
            keep.Add(piece.name);
            _rimWallBuilds++;

            GameObject go;
            var existing = record.transform.Find(piece.name);
            if (existing != null)
            {
                go = existing.gameObject;
                var filter = go.GetComponent<MeshFilter>();
                if (filter == null) filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                EditorUtility.SetDirty(filter);
            }
            else
            {
                go = NewMeshChild(record.gameObject, piece.name, mesh);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null) renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = piece.settings.materialOverride != null ? piece.settings.materialOverride
                                                                              : _data.riverMaterial;
            EditorUtility.SetDirty(renderer);

            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale    = Vector3.one;

            ApplyOcclusion(go, piece.settings.occlusion, piece.settings.occlusionStyle);

            var line = RiverMeshBuilder.RunRimWallLine(profile, centres, forwards, MeshEdge, piece.wall,
                                                       poolAtStart, poolAtEnd);
            CarvingCore.HandOut(go, RimWallCarvingPlacements(line, record.transform,
                                    piece.owners.Select(o => (o.node, o.own.carvings)), false),
                                true, "Rim Wall Carvings", out int dropped);
            if (dropped > 0)
                _consoleStatusMsg = $"Rim wall '{piece.name}': {dropped} carving(s) left off — a stretch can draw " +
                                    $"{WallCarvings.MaxPerChunk} at most.";
        }

        for (int i = record.transform.childCount - 1; i >= 0; i--)
        {
            var child = record.transform.GetChild(i);
            if (!child.name.StartsWith(prefix) || keep.Contains(child.name)) continue;

            string asset = $"{GeneratedDir}/{child.name}.asset";
            Undo.DestroyObjectImmediate(child.gameObject);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(asset) != null) AssetDatabase.DeleteAsset(asset);
        }
    }

    // ─────────────────────────────────────────────
    // CARVINGS
    // ─────────────────────────────────────────────

    /// <summary>
    /// The carvings each node places on a rim wall, where they sit in the world: on the face toward
    /// the river (or pool) or the one away from it, up from the rim top. Read off the wall's own
    /// line, as built. <paramref name="onlyOnIt"/> leaves out any whose middle is not on this
    /// stretch — a pool's wall is cut into stretches by the rivers coming in.
    /// </summary>
    private static List<WallCarvings.Placed> RimWallCarvingPlacements(
        RiverMeshBuilder.RimWallLine line, Transform frame,
        IEnumerable<(Vector3 node, List<LevelSelectDesignerData.DesignerRimWallCarving> carvings)> owners,
        bool onlyOnIt)
    {
        var list = new List<WallCarvings.Placed>();
        if (line == null || frame == null || owners == null) return list;

        foreach (var (node, carvings) in owners)
        {
            if (carvings == null) continue;
            foreach (var c in carvings)
            {
                if (c == null || !c.enabled || string.IsNullOrEmpty(c.carvingName)) continue;

                float a = line.AlongOf(node, c.offsetAlong);
                if (onlyOnIt && (a < 0f || a > line.Length)) continue;

                line.Frame(a, out var inner, out var outer, out float rim, out var outward);
                bool    back   = c.face == LevelSelectDesignerData.RimWallCarvingFace.BackFace;
                Vector3 at     = back ? outer : inner;
                at.y           = rim + c.height;
                Vector3 facing = back ? outward : -outward;

                // Drawn in from the face no further than most of the wall's thickness, so the
                // other face — looking the other way — is left alone either way.
                Vector3 across = outer - inner;
                across.y = 0f;
                list.Add(CarvingCore.Place(c.carvingName, frame.TransformPoint(at), frame.TransformDirection(facing),
                                           c.scale, Mathf.Max(0.001f, across.magnitude * 0.9f), c.strength, c.rotation));
            }
        }
        return list;
    }

    // ─────────────────────────────────────────────
    // WHERE THEY ARE — Designer Overlay, Preset Editor handles
    // ─────────────────────────────────────────────

    // A run's centres and forwards as its walkways and rim walls are built off them.
    private bool RunCentresFor(RiverRunMesh record, out RiverProfile profile,
                               out List<Vector3> centres, out List<Vector3> forwards)
    {
        profile  = null;
        centres  = forwards = null;
        if (record?.pathNodes == null || record.knots == null || record.knots.Count < 2) return false;

        profile = RunProfileFor(record);
        if (!SampleRun(record.ToSpline(), MeshEdge, profile, ToNotches(record.mouths), out centres, out forwards))
            return false;
        FitRunToArena(centres, forwards, ArenaReachAt(record.arenaAtStart), ArenaReachAt(record.arenaAtEnd), MeshEdge);
        return true;
    }

    /// <summary>A placed rim wall: its frame, its line in that frame, and each node placing features on it (a pool's has one, unused).</summary>
    internal struct PlacedRimWall
    {
        public Transform                              frame;
        public RiverMeshBuilder.RimWallLine           line;
        public bool                                   pool;
        public List<(string nodeId, Vector3 node)>    nodes;
        public RimWallPreset                          preset;
    }

    /// <summary>
    /// Every rim wall stretch in the open scene — on a run's nodes or right round a pool — that
    /// <paramref name="keep"/> says to, worked out as built.
    /// </summary>
    private List<PlacedRimWall> PlacedRimWalls(Func<LevelSelectDesignerData.DesignerRimWall, bool> keepNode,
                                               Func<LevelSelectDesignerData.DesignerPool, bool> keepPool)
    {
        var placed = new List<PlacedRimWall>();
        if (_data == null) return placed;

        if (keepNode != null && _data.rimWalls != null && _data.rimWalls.Count > 0)
            foreach (var record in FindObjectsByType<RiverRunMesh>())
            {
                if (record == null) continue;
                var pieces = RimWallPiecesFor(record).Where(p => p.owners.Any(o => keepNode(o.own))).ToList();
                if (pieces.Count == 0 || !RunCentresFor(record, out var profile, out var centres, out var forwards))
                    continue;

                var poolAtStart = RimWallPoolAt(record, false);
                var poolAtEnd   = RimWallPoolAt(record, true);
                foreach (var piece in pieces)
                {
                    var line = RiverMeshBuilder.RunRimWallLine(profile, centres, forwards, MeshEdge, piece.wall,
                                                               poolAtStart, poolAtEnd);
                    if (line == null) continue;
                    placed.Add(new PlacedRimWall
                    {
                        frame  = record.transform,
                        line   = line,
                        nodes  = piece.owners.Where(o => keepNode(o.own)).Select(o => (o.nodeId, o.node)).ToList(),
                        preset = piece.settings.rimWallPreset,
                    });
                }
            }

        if (keepPool != null)
            foreach (var record in FindObjectsByType<RiverPoolMesh>())
            {
                var pool = record != null ? PoolForRecord(record) : null;
                var wall = pool?.rimWall;
                if (wall == null || !wall.enabled || !keepPool(pool)) continue;

                var lines = RiverMeshBuilder.PoolRimWallLines(RunProfileFor(PoolPath(pool), record.riverName),
                    record.poolRadius, ToPoolMouths(record.mouths, pool), wall.height, wall.thickness, MeshEdge,
                    PoolRimWallHoles(wall));
                foreach (var line in lines)
                    placed.Add(new PlacedRimWall
                    {
                        frame  = record.transform,
                        line   = line,
                        pool   = true,
                        nodes  = new List<(string, Vector3)> { (pool.nodeId, Vector3.zero) },
                        preset = wall.rimWallPreset,
                    });
            }
        return placed;
    }

    /// <summary>Every rim wall stretch wearing <paramref name="preset"/> in the open scene, for the Preset Editor's handles.</summary>
    internal static List<PlacedRimWall> PlacedRimWallsUsing(RimWallPreset preset)
    {
        var designer = Resources.FindObjectsOfTypeAll<LevelDesigner>().FirstOrDefault();
        if (designer == null || preset == null) return new List<PlacedRimWall>();
        return designer.PlacedRimWalls(w => w.rimWallPreset == preset, p => p.rimWall.rimWallPreset == preset);
    }

    /// <summary>A pool's portholes as the builder takes them.</summary>
    private static List<RiverMeshBuilder.RimWallHole> PoolRimWallHoles(LevelSelectDesignerData.PoolRimWall wall)
    {
        var holes = new List<RiverMeshBuilder.RimWallHole>();
        if (wall?.portholes == null) return holes;
        for (int h = 0; h < wall.portholes.Count; h++)
        {
            var hole = wall.portholes[h];
            if (hole == null || !hole.enabled || hole.radius <= 0f) continue;
            holes.Add(new RiverMeshBuilder.RimWallHole
            {
                along = hole.offsetAlong, radius = hole.radius, height = hole.height, index = h,
            });
        }
        return holes;
    }

    // The overlay's lines are worked out off the built runs — not every repaint, only when what
    // would be drawn changes (its signature).
    private string          _rimWallOverlayKey;
    private List<Vector3[]> _rimWallOverlayLines = new List<Vector3[]>();

    /// <summary>
    /// The Designer Overlay's lines for the selected river node's rim wall stretch — or the
    /// selected pool's wall: every porthole outlined on both faces, and every carving's outline.
    /// </summary>
    private void AddRimWallFeatureOverlay(List<Vector3[]> lines)
    {
        var sb = new StringBuilder();
        AddRimWallOverlaySignature(sb);
        string key = sb.ToString();
        if (key.Length == 0) return;

        if (key != _rimWallOverlayKey)
        {
            _rimWallOverlayKey = key;
            _rimWallOverlayLines = new List<Vector3[]>();

            var nodeIds = OverlayRimWallNodes();
            string poolId = _selectedPoolNodeId;
            var library = CarvingCore.Library(make: false);

            var placed = PlacedRimWalls(
                nodeIds.Count > 0 ? w => w != null && nodeIds.Contains(w.nodeId) : null,
                poolId != null ? p => p.nodeId == poolId : null);

            foreach (var wall in placed)
            {
                foreach (var hole in wall.line.Holes)
                    foreach (bool back in new[] { false, true })
                    {
                        var pts = wall.line.HoleOutline(hole, back);
                        for (int i = 0; i < pts.Length; i++) pts[i] = wall.frame.TransformPoint(pts[i]);
                        _rimWallOverlayLines.Add(pts);
                    }

                var owners = wall.nodes.Select(n => (n.node, OwnCarvings(wall.pool, n.nodeId)));
                foreach (var carving in RimWallCarvingPlacements(wall.line, wall.frame, owners, wall.pool))
                    _rimWallOverlayLines.Add(CarvingOutline(carving, library));
            }
        }
        lines.AddRange(_rimWallOverlayLines);
    }

    // A river node's own carvings, or a pool's wall's.
    private List<LevelSelectDesignerData.DesignerRimWallCarving> OwnCarvings(bool pool, string nodeId) =>
        pool ? _data.PoolAt(nodeId)?.rimWall?.carvings : _data.RimWallAt(nodeId)?.carvings;

    // The selected river nodes — the one the panel shows and any picked — with a rim wall on.
    private List<string> OverlayRimWallNodes()
    {
        var ids = new List<string>();
        if (_data?.rimWalls == null) return ids;
        void Add(string id)
        {
            var w = string.IsNullOrEmpty(id) ? null : _data.RimWallAt(id);
            if (w != null && w.enabled && !ids.Contains(id)) ids.Add(id);
        }
        Add(_selectedNodeId);
        foreach (string id in PickedIds(NodeKindName)) Add(id);
        return ids;
    }

    private void AddRimWallOverlaySignature(StringBuilder sb)
    {
        foreach (string id in OverlayRimWallNodes())
            sb.Append("rw|").Append(id).Append('|').Append(JsonUtility.ToJson(_data.RimWallAt(id))).Append('|');

        var pool = string.IsNullOrEmpty(_selectedPoolNodeId) ? null : _data?.PoolAt(_selectedPoolNodeId);
        if (pool?.rimWall != null && pool.rimWall.enabled)
            sb.Append("prw|").Append(pool.nodeId).Append('|').Append(JsonUtility.ToJson(pool.rimWall)).Append('|');

        // A rebuild moves what the lines are read off.
        if (sb.Length > 0) sb.Append(_rimWallBuilds);
    }

    // Counts rebuilds of rim walls, so the overlay reads the new ones.
    private int _rimWallBuilds;
}

#endif
