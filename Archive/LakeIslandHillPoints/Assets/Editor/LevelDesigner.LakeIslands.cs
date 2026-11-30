using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Lake islands — banked ground inside a lake. An island on the map is one point: where its middle
/// stands, its Scale and its Turn. Its shape (a ring of shoreline nodes, each with its own Curve),
/// its Height (its top above the lake's rim top), its Bank Noise and its hills all come from its
/// Island Preset — linked — or are its own with none. Scale grows the shape and the hills' spread
/// and reach; heights stay as set.
///
/// While an Island Preset is open in the Preset Editor, its shape nodes and hills are handles on
/// the map, on every island using it: dragging one edits the preset's copy there, and every island
/// using it follows while Apply Live is on.
///
/// Pieces — trees, blobs, spikes, towers, spheres — are put on an island with their own tools and
/// stand on its ground. Whatever stands inside an island when it is dragged moves with it, and
/// when an island rebuilds, whatever stands on it is stood on its new ground. An island is held
/// inside its lake: a move, Scale or Turn that would take its edge out of the lake stops short.
///
/// Islands build apart from the lake, through GENERATE at the top: each is its own object under
/// LAKES with its own boat banks. A new island goes on the Changes list; a built one rebuilds live
/// (held by the Generate Lock) and is on the Regenerate ▾ panel. The lake's water still reads the
/// islands for its rings, when the lake itself is next built. The Select tool picks islands too.
///
/// Lake mode: Add Island (or Add ▾ > Island), then click in a lake to drop one. Drag inside an
/// island to move it.
/// </summary>
public partial class LevelDesigner
{
    internal const string LakeIslandPresetFolder = "Assets/ScriptsData/DataScripts/LakeIslandPresets";
    private  const string DefaultLakeIslandName  = "Default LakeIsland";
    private  static string DefaultLakeIslandPath => $"{LakeIslandPresetFolder}/{DefaultLakeIslandName}.asset";

    private string _selectedIslandId;

    private bool   _addingIsland;

    private bool    _dragWholeIsland;
    private Vector2 _islandDragLast;

    // What stood inside the island when its whole-island drag began — it moves with the island.
    private readonly List<IIslandPiece> _islandPassengers = new();

    // A preset handle being dragged on the map: on which island, a shape node or a hill, and which.
    private string _presetDragIslandId;
    private PresetHandle _presetDragWhat;
    private int    _presetDragIndex = -1;

    // What each generated island was last built from, so an edit rebuilds it once settled.
    private readonly Dictionary<string, string> _islandBuiltFrom = new();
    private double _islandRebuildDueAt, _islandNextCheckAt;

    // Pieces moved with an island, stood on the ground again once nothing is being dragged.
    private readonly HashSet<IIslandPiece> _islandPiecesToPlace = new();

    // How far inside the lake's shoreline an island's edge is held.
    private const float IslandLakeMargin = 0.05f;

    private bool IsDraggingIsland => _dragWholeIsland || _presetDragIslandId != null;

    private LevelSelectDesignerData.DesignerLakeIsland SelectedIsland
        => SelectedLake?.islands?.Find(i => i != null && i.id == _selectedIslandId);

    // A lake's Ripple Area (RippleAreas.cs) is let go of with its islands: everywhere an island
    // is let go of, so is it.
    private void ClearIslandSelection()
    {
        _selectedIslandId     = null;
        _selectedRippleAreaId = null;
        _lakeCentrePicked     = false;   // a Round lake's centre (Lakes.cs)
    }

    private static LakeIsland IslandSettings(LevelSelectDesignerData.DesignerLakeIsland island)
        => island.settings ??= LakeIsland.CodeDefault();

    // ══════════════════════════════════════════════════════════════
    // THE DEFAULT
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// The Default LakeIsland preset — what every new island starts as. Made from the code's own
    /// defaults the first time it is asked for with <paramref name="create"/>.
    /// </summary>
    internal static LakeIslandPreset DefaultLakeIslandPreset(bool create)
    {
        var preset = AssetDatabase.LoadAssetAtPath<LakeIslandPreset>(DefaultLakeIslandPath);
        if (preset != null || !create) return preset;

        LevelSelectRiverPresetLibrary.EnsureFolder(LakeIslandPresetFolder);
        preset = CreateInstance<LakeIslandPreset>();
        preset.CopyFrom(LakeIsland.CodeDefault());
        AssetDatabase.CreateAsset(preset, DefaultLakeIslandPath);
        AssetDatabase.SaveAssets();
        Debug.Log($"[LevelSelectDesigner] Made {DefaultLakeIslandPath} — every new island starts as it.");
        return preset;
    }

    /// <summary>A fresh copy of the Default LakeIsland, if it is there (the code's defaults if not).</summary>
    private static LakeIsland DefaultLakeIsland()
    {
        var preset = DefaultLakeIslandPreset(create: false);
        var island = preset != null ? preset.Build() : LakeIsland.CodeDefault();
        island.EnsureShape();
        return island;
    }

    // ══════════════════════════════════════════════════════════════
    // SHAPE
    // ══════════════════════════════════════════════════════════════

    // How far apart the island's shoreline is sampled when it is built — Complexity > Lake Islands >
    // Shoreline Spacing (0 = twice Edge Length, as it always was).
    private float IslandOutlineSpacing => _data.complexity != null
        ? _data.complexity.LakeIslandShorelineSpacing(MeshEdge)
        : MeshEdge * 2f;

    /// <summary>The island's own origin: its middle, on the lake's rim top.</summary>
    private static Vector3 IslandOrigin(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
        => new Vector3(island.positionXZ.x, lake.height, island.positionXZ.y);

    private static bool IslandValid(LevelSelectDesignerData.DesignerLakeIsland island)
        => island?.settings?.shape != null && island.settings.shape.Count(n => n != null) >= 3;

    /// <summary>One island, in the space round <paramref name="origin"/>, ready to be built or asked about.</summary>
    private LakeShape.Island IslandShape(LevelSelectDesignerData.DesignerLake lake,
                                         LevelSelectDesignerData.DesignerLakeIsland island,
                                         Vector3 origin, float spacing)
    {
        Vector2 o     = XZ(origin);
        var     s     = IslandSettings(island);
        float   whole = island.Overall;   // Overall Scale: everything, heights too
        float   scale = Mathf.Max(0.05f, island.scale) * whole;

        // Its hills, as the landscape's hill points, laid in world X/Z where they fall on the
        // placed island — so they and their rocky noise go with it when it moves.
        var hills = new List<LevelSelectDesignerData.LandscapeHillPoint>();
        if (s.hills != null)
            foreach (var h in s.hills)
            {
                if (h == null || Mathf.Abs(h.height) < 1e-5f) continue;
                hills.Add(new LevelSelectDesignerData.LandscapeHillPoint
                {
                    positionXZ = island.ToWorld(h.offset), height = h.height * whole,
                    scale      = Mathf.Max(0.05f, h.scale) * scale,
                    smoothness = h.smoothness, noise = h.noise,
                });
            }

        return new LakeShape.Island
        {
            outline         = LevelSelectDesignerData.IslandOutlineXZ(island, spacing).Select(p => p - o).ToArray(),
            hills           = hills.Count > 0
                            ? LandscapeHillHeight.BuildSurface(hills, 1f, _data.landscapeNoiseScale / whole, null, null, null)
                            : null,
            hillOffset      = o,
            top             = s.height * whole,
            bankNoise       = Mathf.Max(0f, s.bankNoise) * whole,
            bankNoiseLength = Mathf.Max(0.1f, s.bankNoiseLength) * whole,
            seed            = LakeShape.Seed(island.id),
            bank            = Mathf.Max(0.05f, lake.shoreWidth) * whole,
            floorDepth      = Mathf.Max(0.01f, lake.floorDepth),
            basinDepth      = lake.basinRings > 0 ? Mathf.Max(0f, lake.basinDepth) : 0f,
        };
    }

    /// <summary>The lake's islands, in its own space — what its water reads for its rings.</summary>
    private List<LakeShape.Island> LakeIslands(LevelSelectDesignerData.DesignerLake lake, Vector3 origin)
    {
        var list = new List<LakeShape.Island>();
        if (lake?.islands == null) return list;
        foreach (var isl in lake.islands)
            if (IslandValid(isl))
                list.Add(IslandShape(lake, isl, origin, IslandOutlineSpacing));
        return list;
    }

    /// <summary>
    /// The ground of an island at a point on the map, in world height — what spikes, trees and
    /// structures stand on there. False when no island's ground stands above the water there.
    /// </summary>
    private bool LakeIslandGroundY(Vector2 xz, out float y)
    {
        y = float.MinValue;
        bool found = false;
        if (_data?.lakes == null) return false;
        foreach (var lake in _data.lakes)
        {
            if (lake?.islands == null) continue;
            foreach (var isl in lake.islands)
            {
                if (!IslandValid(isl)) continue;
                var     origin = IslandOrigin(lake, isl);
                var     shape  = IslandShape(lake, isl, origin, IslandOutlineSpacing);
                Vector2 p      = xz - XZ(origin);
                if (!shape.Bounds().Contains(p)) continue;
                float h = shape.Height(p);
                if (h < -_data.waterLevel) continue;
                y = Mathf.Max(y, origin.y + h);
                found = true;
            }
        }
        return found;
    }

    /// <summary>True when the island's whole shoreline, as it would stand, is inside its lake.</summary>
    private bool IslandFitsLake(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        var shore = lake.outline.Count >= 3 ? _data.LakeOutlineXZ(lake, CanvasLakeSpacing) : null;
        if (shore == null || shore.Count < 3) return true;
        var outline = LevelSelectDesignerData.IslandOutlineXZ(island, CanvasLakeSpacing);
        foreach (var p in outline)
            if (LakeShape.DepthInside(shore, p) < IslandLakeMargin) return false;
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // KEEPING THINGS IN STEP — every Layout, from SyncLakes
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// Old islands are carried over to the one-point island. Pieces moved with an island are stood
    /// on the ground again. Then, once nothing is being dragged, any generated island whose shape
    /// changed is rebuilt (one not generated goes on the Changes list).
    /// </summary>
    private void SyncIslands()
    {
        if (_data?.lakes == null) return;

        foreach (var lake in _data.lakes)
        {
            if (lake == null) continue;
            lake.islands ??= new List<LevelSelectDesignerData.DesignerLakeIsland>();
            lake.islands.RemoveAll(i => i == null);
            foreach (var island in lake.islands)
            {
                CarryOverOldIsland(island);
                IslandSettings(island).EnsureShape();
            }
        }

        bool dragging = IsDraggingIsland || _isDraggingLakePoint || IsSelectDragging || GUIUtility.hotControl != 0;
        if (!dragging && _islandPiecesToPlace.Count > 0)
        {
            foreach (var piece in _islandPiecesToPlace) PlaceIslandPiece(piece);
            _islandPiecesToPlace.Clear();
        }

        if (dragging) return;
        double now = EditorApplication.timeSinceStartup;
        if (now < _islandRebuildDueAt || now < _islandNextCheckAt) return;
        _islandNextCheckAt = now + 0.4;

        SyncIslandPoints();   // the pieces on each island's placement points (IslandPoints.cs)

        foreach (var lake in _data.lakes)
        {
            if (lake?.islands == null || lake.outline.Count < 3) continue;
            foreach (var island in lake.islands)
            {
                string sig  = IslandSignature(lake, island);
                bool   seen = _islandBuiltFrom.TryGetValue(island.id, out var was);
                if (seen && was == sig) continue;
                _islandBuiltFrom[island.id] = sig;
                if (!seen) continue;   // first look since the window opened: as it was generated

                // Built: rebuilt live, as a lake is. Not built yet: on the Changes list, for GENERATE.
                if (FindIslandObject(island) != null) RebuildIsland(lake, island);
                else if (IslandValid(island))         AddHeldChange("RebuildIsland", island.id);
            }
        }
    }

    /// <summary>
    /// An island drawn as a ring of nodes, before its shape moved into its settings: its middle
    /// becomes its point (Scale 1, no Turn) and its ring its shape — into its preset too, when that
    /// preset was made before presets kept a shape. Then the old ring is emptied.
    /// </summary>
    private void CarryOverOldIsland(LevelSelectDesignerData.DesignerLakeIsland island)
    {
        if (island.ring == null || island.ring.Count == 0) return;
        var nodes = island.ring.Where(r => r != null).ToList();
        island.ring.Clear();
        MarkDirty();
        if (nodes.Count < 3) return;

        Vector2 middle = Vector2.zero;
        foreach (var r in nodes) middle += r.positionXZ;
        middle /= nodes.Count;

        var shape = nodes.Select(r => new LakeIsland.ShapeNode { offset = r.positionXZ - middle, curve = r.curve }).ToList();
        island.positionXZ = middle;
        island.scale      = 1f;
        island.turn       = 0f;
        IslandSettings(island).shape = shape;

        // A preset made before presets kept a shape was made from an island like this one: it takes
        // this shape, so the island keeps its look when the preset is next edited.
        if (island.islandPreset != null)
        {
            island.islandPreset.island ??= LakeIsland.CodeDefault();
            island.islandPreset.island.shape = shape.Select(n => n.Clone()).ToList();
            EditorUtility.SetDirty(island.islandPreset);
        }
        Debug.Log($"[LevelSelectDesigner] Island {island.id.Substring(0, Mathf.Min(8, island.id.Length))}: carried over " +
                  $"its {nodes.Count} drawn nodes as its shape, its middle at {middle}.");
    }

    // An island edit rebuilds it this long after the last change, as a lake's does.
    private void IslandEdited() => _islandRebuildDueAt = EditorApplication.timeSinceStartup +
                                                         Mathf.Max(0.05f, LevelSelectDesignerSettings.RebuildDelay);

    private string IslandSignature(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        // The Texture map is left out: painting changes only what the ground wears, handed to it by
        // its LakeIslandTextureMap — never the island's mesh.
        var settings = island.settings;
        var paint    = settings?.textureMap;
        if (settings != null) settings.textureMap = null;
        string json;
        try     { json = JsonUtility.ToJson(island); }
        finally { if (settings != null) settings.textureMap = paint; }

        var sb = new System.Text.StringBuilder(json);
        sb.Append(lake.height.ToString("F4")).Append(lake.shoreWidth.ToString("F4"))
          .Append(lake.floorDepth.ToString("F4")).Append(lake.basinDepth.ToString("F4"))
          .Append(lake.basinRings).Append(lake.runType)
          .Append(MeshEdge.ToString("F4")).Append(_data.waterLevel.ToString("F4"))
          .Append(_data.waterFilled).Append(_data.landscapeNoiseScale.ToString("F4"));
        return sb.ToString();
    }

    // ── Pieces standing on islands ──

    private IEnumerable<IIslandPiece> AllIslandPieces()
    {
        IEnumerable<IIslandPiece> Of<T>(List<T> list) where T : IIslandPiece
            => list != null ? list.Where(x => x != null).Cast<IIslandPiece>() : Enumerable.Empty<IIslandPiece>();
        return Of(_data.nomKabarTrees).Concat(Of(_data.blobStructures)).Concat(Of(_data.spikes))
              .Concat(Of(_data.structures)).Concat(Of(_data.structureSpheres));
    }

    /// <summary>The pieces standing inside an island's shoreline now — what moves when it is dragged.</summary>
    private List<IIslandPiece> PiecesInside(LevelSelectDesignerData.DesignerLakeIsland island)
    {
        var outline = LevelSelectDesignerData.IslandOutlineXZ(island, CanvasLakeSpacing);
        if (outline.Count < 3) return new List<IIslandPiece>();
        return AllIslandPieces().Where(p => LakeShape.Contains(outline, p.PositionXZ)).ToList();
    }

    // Stands a piece's object where its data now says — moved only, not rebuilt.
    private void PlaceIslandPiece(IIslandPiece piece)
    {
        switch (piece)
        {
            case LevelSelectDesignerData.DesignerSpike s:           PlaceSpikeObject(s, recordUndo: false); break;
            case LevelSelectDesignerData.DesignerNomKabarTree t:    PlaceNomKabarTreeObject(t, recordUndo: false); break;
            case LevelSelectDesignerData.DesignerBlobStructure b:   PlaceBlobStructureObject(b, recordUndo: false); break;
            case LevelSelectDesignerData.DesignerStructureSphere s: PlaceStructureSphereObject(s, recordUndo: false); break;
            case LevelSelectDesignerData.DesignerStructure s:       PlaceStructureObject(s, recordUndo: false); break;
        }
    }

    /// <summary>
    /// Moves an island's middle by <paramref name="delta"/>, with what stood inside it, unless its
    /// edge would leave the lake. True when it moved.
    /// </summary>
    private bool MoveIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island,
                            Vector2 to, IEnumerable<(IIslandPiece piece, Vector2 at)> pieces, Vector2 offset)
    {
        Vector2 was = island.positionXZ;
        island.positionXZ = to;
        if (!IslandFitsLake(lake, island)) { island.positionXZ = was; return false; }
        foreach (var (piece, at) in pieces)
        {
            piece.PositionXZ = at + offset;
            _islandPiecesToPlace.Add(piece);   // stood on the ground once let go
        }
        return true;
    }

    // ══════════════════════════════════════════════════════════════
    // THE MAP
    // ══════════════════════════════════════════════════════════════

    /// <summary>Lake mode's island handling, before the lake's own. True when the event was the island's.</summary>
    private bool HandleIslandMouse(Event e)
    {
        if (HandleIslandPresetHandles(e)) return true;

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            Vector2 at = XZ(CanvasToWorldPos(e.mousePosition));

            // Armed (the lake panel's Add Island, or Add ▾ > Island): the island goes in the lake clicked.
            if (_addingIsland)
            {
                var into = _data.LakeAt(CanvasToWorldPos(e.mousePosition), CanvasLakeSpacing) ?? SelectedLake;
                if (into != null) AddIslandAt(into, at);
                else _consoleStatusMsg = "An island goes inside a lake — click in one.";
                Repaint(); e.Use(); return true;
            }

            // Inside an island (and not on a lake node): pick it, and drag it whole with what stands on it.
            if (FindNodeAtCanvas(e.mousePosition) == null && FindIslandAt(at, out var inLake, out var inIsland))
            {
                SelectIsland(inLake, inIsland);
                Undo.RecordObject(_data, "Move Island");
                _dragWholeIsland = true;
                _islandDragLast  = at;
                _islandPassengers.Clear();
                _islandPassengers.AddRange(PiecesInside(inIsland));
                Repaint(); e.Use(); return true;
            }
            return false;
        }

        if (e.type == EventType.MouseDrag && e.button == 0 && _dragWholeIsland)
        {
            Vector2 at = XZ(CanvasToWorldPos(e.mousePosition));
            Vector2 delta = at - _islandDragLast;
            var lake = SelectedLake; var island = SelectedIsland;
            if (lake != null && island != null && delta.sqrMagnitude > 1e-12f &&
                MoveIsland(lake, island, island.positionXZ + delta,
                           _islandPassengers.Select(p => (p, p.PositionXZ)), delta))
                _islandDragLast = at;
            IslandEdited(); MarkDirty(); Repaint(); e.Use(); return true;
        }

        if (e.type == EventType.MouseUp && e.button == 0 && _dragWholeIsland)
        {
            _dragWholeIsland = false;
            _islandPassengers.Clear();
            IslandEdited(); Repaint(); e.Use(); return true;
        }

        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape && _addingIsland)
        {
            _addingIsland = false;
            Repaint(); e.Use(); return true;
        }
        return false;
    }

    /// <summary>
    /// A new island dropped at a point in the lake: the Default LakeIsland, made smaller if it would
    /// not fit there whole.
    /// </summary>
    private void AddIslandAt(LevelSelectDesignerData.DesignerLake lake, Vector2 at)
    {
        var shore = _data.LakeOutlineXZ(lake, CanvasLakeSpacing);
        if (shore.Count < 3 || LakeShape.DepthInside(shore, at) < IslandLakeMargin)
        {
            _consoleStatusMsg = "An island goes inside the lake.";
            return;
        }

        Undo.RecordObject(_data, "Add Island");
        var island = new LevelSelectDesignerData.DesignerLakeIsland
        {
            id         = System.Guid.NewGuid().ToString(),
            positionXZ = at,
            settings   = DefaultLakeIsland(),
        };
        for (int i = 0; i < 40 && island.scale > 0.05f && !IslandFitsLake(lake, island); i++)
            island.scale = Mathf.Max(0.05f, island.scale * 0.85f);

        lake.islands.Add(island);
        SelectIsland(lake, island);
        _addingIsland = false;
        AddHeldChange("RebuildIsland", island.id);
        _consoleStatusMsg = island.scale < 0.999f
            ? $"Island added at Scale {island.scale:0.##} so it fits — GENERATE builds it."
            : "Island added — GENERATE builds it.";
        MarkDirty();
        // The Default LakeIsland is made the first time (outside this GUI pass), so it is there to pick and edit.
        EditorApplication.delayCall += () => DefaultLakeIslandPreset(create: true);
    }

    private void SelectIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        _selectedLakeId       = lake.id;
        _selectedIslandId     = island.id;
        _selectedRippleAreaId = null;
        _selectedNodeId       = null;
    }

    private bool FindIslandAt(Vector2 at, out LevelSelectDesignerData.DesignerLake lake,
                              out LevelSelectDesignerData.DesignerLakeIsland island)
    {
        lake = null; island = null;
        foreach (var l in _data.lakes)
        {
            if (l?.islands == null) continue;
            foreach (var i in l.islands)
            {
                var outline = LevelSelectDesignerData.IslandOutlineXZ(i, CanvasLakeSpacing);
                if (outline.Count >= 3 && LakeShape.Contains(outline, at)) { lake = l; island = i; return true; }
            }
        }
        return false;
    }

    // An island goes, with its generated object. What stood on it stays where it is.
    private void RemoveIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        lake.islands.Remove(island);
        var go = FindIslandObject(island);
        if (go != null) Undo.DestroyObjectImmediate(go);
        _islandBuiltFrom.Remove(island.id);
        ForgetHeldChange("RebuildIsland", island.id);
        if (_selectedIslandId == island.id) ClearIslandSelection();
        MarkDirty();
    }

    /// <summary>
    /// Select's D on an island: a copy set down just beside it in the same lake — same shape, Scale,
    /// Turn and settings, still linked to the same preset, with a new id so its placement points make
    /// their own pieces (hand-placed pieces aren't copied, as with a lake's copy). Tried right, left,
    /// along Z each way, then the diagonals, a step further out each round, until it fits inside the
    /// lake. Like a new island, GENERATE builds it. Hands back the copy's id, or null when there's
    /// no room for it.
    /// </summary>
    private string DuplicateIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        if (lake == null || island == null) return null;
        var outline = LevelSelectDesignerData.IslandOutlineXZ(island, CanvasLakeSpacing);
        if (outline.Count < 3) return null;

        float width = outline.Max(p => p.x) - outline.Min(p => p.x);
        float depth = outline.Max(p => p.y) - outline.Min(p => p.y);
        float gap   = Mathf.Max(width, depth) * 0.1f;

        var copy = JsonUtility.FromJson<LevelSelectDesignerData.DesignerLakeIsland>(JsonUtility.ToJson(island));
        copy.id           = System.Guid.NewGuid().ToString();
        copy.islandPreset = island.islandPreset;   // still linked to the same preset

        Vector2[] steps =
        {
            new( 1f, 0f), new(-1f, 0f), new(0f,  1f), new( 0f, -1f),
            new( 1f, 1f), new(-1f, 1f), new(1f, -1f), new(-1f, -1f),
        };
        bool placed = false;
        for (int round = 1; round <= 3 && !placed; round++)
        {
            foreach (var s in steps)
            {
                copy.positionXZ = island.positionXZ + new Vector2(s.x * (width + gap), s.y * (depth + gap)) * round;
                if (IslandFitsLake(lake, copy)) { placed = true; break; }
            }
        }
        if (!placed)
        {
            _consoleStatusMsg = "No room in the lake beside this island for a copy.";
            Repaint();
            return null;
        }

        Undo.RecordObject(_data, "Duplicate Island");
        lake.islands.Insert(lake.islands.IndexOf(island) + 1, copy);
        if (IslandValid(copy)) AddHeldChange("RebuildIsland", copy.id);
        _consoleStatusMsg = "Island copied — GENERATE builds it.";
        MarkDirty();
        Repaint();
        return copy.id;
    }

    // ── An Island Preset open in the Preset Editor: its handles on the map ──

    // The copy being edited of the island's preset, while a Preset Editor window has it open.
    private static LakeIsland EditedPresetOf(LevelSelectDesignerData.DesignerLakeIsland island)
        => island?.islandPreset != null ? LevelSelectPresetEditorWindow.EditedIslandPreset(island.islandPreset) : null;

    /// <summary>
    /// The shape nodes and hills of an Island Preset being edited, as handles on every island
    /// using it: pressed and dragged, the edit goes into the preset's copy in its window. In Lake
    /// mode and Select alike. True when the event was a handle's.
    /// </summary>
    private bool HandleIslandPresetHandles(Event e)
    {
        if (_data?.lakes == null) return false;

        if (e.type == EventType.MouseDown && e.button == 0)
        {
            float reach = Mathf.Max(NODE_RADIUS, LevelSelectDesignerSettings.NodeDotSize) + 4f;
            foreach (var lake in _data.lakes)
            {
                if (lake?.islands == null) continue;
                foreach (var island in lake.islands)
                {
                    var working = EditedPresetOf(island);
                    if (working == null) continue;
                    Vector2 C(Vector2 offset)
                    {
                        Vector2 w = island.ToWorld(offset);
                        return WorldToCanvas(new Vector3(w.x, lake.height, w.y));
                    }

                    for (int i = 0; working.points != null && i < working.points.Count; i++)
                        if (working.points[i] != null && Vector2.Distance(C(working.points[i].offset), e.mousePosition) <= reach)
                            return BeginPresetHandleDrag(lake, island, PresetHandle.Point, i, e);
                    for (int i = 0; working.hills != null && i < working.hills.Count; i++)
                        if (working.hills[i] != null && Vector2.Distance(C(working.hills[i].offset), e.mousePosition) <= reach)
                            return BeginPresetHandleDrag(lake, island, PresetHandle.Hill, i, e);
                    for (int i = 0; working.shape != null && i < working.shape.Count; i++)
                        if (working.shape[i] != null && Vector2.Distance(C(working.shape[i].offset), e.mousePosition) <= reach)
                            return BeginPresetHandleDrag(lake, island, PresetHandle.ShapeNode, i, e);
                }
            }
            return false;
        }

        if (_presetDragIslandId == null) return false;

        if (e.type == EventType.MouseDrag && e.button == 0)
        {
            var (lake, island) = IslandById(_presetDragIslandId);
            if (island?.islandPreset != null)
            {
                Vector2 local = island.ToLocal(XZ(CanvasToWorldPos(e.mousePosition)));
                var     what  = _presetDragWhat;
                int     index = _presetDragIndex;
                LevelSelectPresetEditorWindow.EditIslandPresetFromMap(island.islandPreset, MoveHandleUndoName(what),
                                                                      w => SetHandleOffset(w, what, index, local));
            }
            Repaint(); e.Use(); return true;
        }

        if (e.type == EventType.MouseUp && e.button == 0)
        {
            _presetDragIslandId = null;
            _presetDragIndex    = -1;
            Repaint(); e.Use(); return true;
        }
        return false;
    }

    private bool BeginPresetHandleDrag(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island,
                                       PresetHandle what, int index, Event e)
    {
        SelectIsland(lake, island);
        _presetDragIslandId = island.id;
        _presetDragWhat     = what;
        _presetDragIndex    = index;
        Repaint(); e.Use();
        return true;
    }

    /// <summary>What an Island Preset handle moves — on the map or in the Scene view.</summary>
    internal enum PresetHandle { ShapeNode, Hill, Point }

    internal static string MoveHandleUndoName(PresetHandle what) => what switch
    {
        PresetHandle.ShapeNode => "Move Island Shape Node",
        PresetHandle.Hill      => "Move Island Hill",
        _                      => "Move Island Placement Point",
    };

    /// <summary>Moves one shape node, hill or placement point of an island's settings to a new offset.</summary>
    internal static void SetHandleOffset(LakeIsland s, PresetHandle what, int index, Vector2 offset)
    {
        switch (what)
        {
            case PresetHandle.ShapeNode: if (s.shape  != null && index < s.shape.Count  && s.shape[index]  != null) s.shape[index].offset  = offset; break;
            case PresetHandle.Hill:      if (s.hills  != null && index < s.hills.Count  && s.hills[index]  != null) s.hills[index].offset  = offset; break;
            case PresetHandle.Point:     if (s.points != null && index < s.points.Count && s.points[index] != null) s.points[index].offset = offset; break;
        }
    }

    private void DrawIslands(LevelSelectDesignerData.DesignerLake lake)
    {
        if (lake.islands == null) return;
        var green = new Color(0.55f, 0.85f, 0.45f);
        var amber = new Color(1f, 0.8f, 0.4f);

        foreach (var island in lake.islands)
        {
            if (island == null) continue;
            bool  picked  = island.id == _selectedIslandId;
            Color col     = Faded(new Color(green.r, green.g, green.b, picked ? 1f : 0.7f));
            var   working = EditedPresetOf(island);   // its preset open: drawn as being edited
            Vector2 C(Vector2 offset)
            {
                Vector2 w = island.ToWorld(offset);
                return WorldToCanvas(new Vector3(w.x, lake.height, w.y));
            }

            var outline = LevelSelectDesignerData.IslandOutlineXZ(island, CanvasLakeSpacing, working);
            if (outline.Count >= 3)
            {
                DrawLakeLoop(outline, 0f, col, picked ? 2.5f : 1.5f);
                DrawLakeLoop(outline, -Mathf.Max(0.05f, lake.shoreWidth), new Color(col.r, col.g, col.b, col.a * 0.35f), 1f);
            }

            // Its point: where it is dragged from.
            Vector2 middle = WorldToCanvas(IslandOrigin(lake, island));
            Handles.color = picked ? Color.white : col;
            Handles.DrawSolidDisc(middle, Vector3.forward, NODE_RADIUS * 0.35f);

            var s = working ?? IslandSettings(island);
            if (working != null && s.shape != null)
                for (int i = 0; i < s.shape.Count; i++)
                {
                    if (s.shape[i] == null) continue;
                    bool on = _presetDragIslandId == island.id && _presetDragWhat == PresetHandle.ShapeNode && _presetDragIndex == i;
                    Handles.color = on ? Color.white : col;
                    DrawThickCircle(C(s.shape[i].offset), NODE_RADIUS * 0.6f, 3f);
                }

            // Its hills: a point marker each — handles too while its preset is open.
            if (s.hills == null) continue;
            for (int i = 0; i < s.hills.Count; i++)
            {
                var h = s.hills[i];
                if (h == null || (working == null && Mathf.Abs(h.height) < 1e-4f)) continue;
                Vector2 c  = C(h.offset);
                bool    on = _presetDragIslandId == island.id && _presetDragWhat == PresetHandle.Hill && _presetDragIndex == i;
                Handles.color = on ? Color.white : Faded(new Color(amber.r, amber.g, amber.b, picked || working != null ? 1f : 0.6f));
                DrawThickCircle(c, NODE_RADIUS * 0.5f, 3f);
                Handles.DrawSolidDisc(c, Vector3.forward, NODE_RADIUS * 0.2f);
                if (picked || working != null)
                    GUI.Label(new Rect(c.x + 6f, c.y - 7f, 80f, 14f),
                              (working != null ? $"Hill {i + 1} " : "") + $"↑{h.height:0.##}", EditorStyles.miniLabel);
            }

            // Its placement points: handles while its preset is open (the pieces themselves are drawn by their own tools).
            if (working?.points == null) continue;
            var blue = new Color(0.55f, 0.75f, 1f);
            for (int i = 0; i < working.points.Count; i++)
            {
                var p = working.points[i];
                if (p == null) continue;
                Vector2 c  = C(p.offset);
                bool    on = _presetDragIslandId == island.id && _presetDragWhat == PresetHandle.Point && _presetDragIndex == i;
                Handles.color = on ? Color.white : Faded(blue);
                DrawThickCircle(c, NODE_RADIUS * 0.55f, 3f);
                Handles.DrawSolidDisc(c, Vector3.forward, NODE_RADIUS * 0.2f);
                GUI.Label(new Rect(c.x + 6f, c.y - 7f, 120f, 14f), $"Point {i + 1} {p.kind}", EditorStyles.miniLabel);
            }
        }
    }

    // ══════════════════════════════════════════════════════════════
    // THE LEFT PANEL
    // ══════════════════════════════════════════════════════════════

    private void DrawLakeIslands(LevelSelectDesignerData.DesignerLake lake)
    {
        EditorGUI.indentLevel++;

        var prev = GUI.backgroundColor;
        if (_addingIsland) GUI.backgroundColor = new Color(0.55f, 0.85f, 0.45f);
        bool arm = GUILayout.Toggle(_addingIsland, new GUIContent("Add Island", "Then click in the lake to drop one there."),
                                    GUI.skin.button);
        if (arm != _addingIsland)
        {
            if (arm && _mode != DesignerMode.Lake) SetMode(DesignerMode.Lake);   // lets go of any arming
            _addingIsland = arm;
            if (arm) _addingRippleArea = false;
        }
        GUI.backgroundColor = prev;
        if (_addingIsland)
            EditorGUILayout.HelpBox("Click in the lake where the island goes. Esc cancels.", MessageType.Info);

        // A row picks its island, which then shows alone in the panel.
        LevelSelectDesignerData.DesignerLakeIsland remove = null;
        for (int k = 0; k < lake.islands.Count; k++)
        {
            var island = lake.islands[k];
            var row = BeginPanelRow();
            if (row.FillButton($"Island {k + 1}", EditorStyles.miniButton, reserve: 26)) SelectIsland(lake, island);
            if (row.Button("✕", EditorStyles.miniButton, width: 22)) remove = island;
            row.Dispose();
        }

        if (remove != null)
        {
            Undo.RecordObject(_data, "Delete Island");
            RemoveIsland(lake, remove);
        }
        EditorGUI.indentLevel--;
    }

    /// <summary>
    /// A picked island, alone in the left panel (Lake mode, or picked with Select): where it stands,
    /// its Scale and Turn, its preset, and its own settings while it has none. It builds through
    /// GENERATE at the top.
    /// </summary>
    private void DrawIslandPanel(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        EditorGUILayout.Space(6);
        SelectionHeading($"Island {lake.islands.IndexOf(island) + 1}");
        EditorGUILayout.LabelField($"In {lake.name}", EditorStyles.miniLabel);

        bool groupEdit = _mode == DesignerMode.Select;   // several islands picked: a change goes to them all
        if (groupEdit) DrawPickedNote();
        if (groupEdit) BeginGroupEdit();
        Undo.RecordObject(_data, "Edit Island");
        DrawIslandFields(lake, island);
        if (groupEdit) EndGroupEdit();

        DrawIslandPerches(island);   // this island's own, never a group edit (IslandPoints.cs)
        DrawPowerWarpList(island);   // its Structure points' lollipops, ticked for this island only

        if (FindIslandObject(island) == null)
            EditorGUILayout.HelpBox("Not built yet — GENERATE builds it.", MessageType.None);
    }

    private void DrawIslandFields(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        EditorGUI.BeginChangeCheck();

        // ── Where it stands, its Scale and Turn — held so its edge stays in the lake ──
        EditorGUI.BeginChangeCheck();
        Vector2 at = EditorGUILayout.Vector2Field(
            new GUIContent("Position", "Where the island's middle stands on the map, in world X and Z."), island.positionXZ);
        float scale = Mathf.Max(0.05f, EditorGUILayout.FloatField(
            new GUIContent("Scale", "How big the island is: its shape, and its hills' spread and reach, grow with it. " +
                                    "Heights stay as set."), island.scale));
        float overall = Mathf.Max(0.05f, EditorGUILayout.FloatField(
            new GUIContent("Overall Scale", "The whole island's size, on top of Scale: its shape, Height, bank, Bank Noise, " +
                                            "hills (heights too) and the pieces on its placement points all shrink or grow " +
                                            "together."), island.Overall));
        float turn = EditorGUILayout.Slider(
            new GUIContent("Turn", "How far the island is turned about its middle, in degrees."), island.turn, 0f, 360f);
        if (EditorGUI.EndChangeCheck())
        {
            var (wasAt, wasScale, wasOverall, wasTurn) = (island.positionXZ, island.scale, island.overallScale, island.turn);
            var pieces = PiecesInside(island).Select(p => (p, p.PositionXZ)).ToList();
            island.scale        = scale;
            island.overallScale = overall;
            island.turn         = turn;
            if (!MoveIsland(lake, island, at, pieces, at - wasAt))
            {
                (island.positionXZ, island.scale, island.overallScale, island.turn) = (wasAt, wasScale, wasOverall, wasTurn);
                _consoleStatusMsg = "That would take the island's edge out of the lake.";
            }
        }

        // Every placed piece's tick (DesignerCore) — the island's own, not its preset's.
        island.fogRepel = FogRepelField(island.fogRepel);

        // ── Its preset, or its own settings ──
        DrawTowerPresetRow(island.islandPreset, IslandSettings(island),
                           p => island.islandPreset = p, s => island.settings = s,
                           LakeIslandPresetFolder, "Island Preset", "Lake Island",
                           p => p.Build(), (p, s) => p.CopyFrom(s),
                           s => (s ?? LakeIsland.CodeDefault()).Clone());
        if (island.islandPreset == null)
        {
            EditorGUI.BeginChangeCheck();
            var edited = DrawLakeIslandSettingsFields(IslandSettings(island), "Island:" + island.id);
            if (EditorGUI.EndChangeCheck()) island.settings = edited;
        }
        else
            EditorGUILayout.LabelField($"Its shape, Height, Bank Noise and hills come from {island.islandPreset.name} — " +
                                       "Edit opens it, and while it is open its shape nodes and hills are handles on the " +
                                       "map, on every island using it.", EditorStyles.wordWrappedMiniLabel);

        if (EditorGUI.EndChangeCheck()) { IslandEdited(); MarkDirty(); }
    }

    /// <summary>
    /// An island's shape, Height, Bank Noise and hills — shared by the island panel (no preset) and
    /// the Preset Editor. <paramref name="context"/> keeps one island's open dropdowns from
    /// another's. Hands back an edited copy, so the caller writes it only inside its own change check.
    /// </summary>
    internal static LakeIsland DrawLakeIslandSettingsFields(LakeIsland settings, string context)
    {
        var s = (settings ?? LakeIsland.CodeDefault()).Clone();
        s.EnsureShape();

        s.height = EditorGUILayout.FloatField(
            new GUIContent("Height", "How far the island's top stands above the lake's rim top (negative sinks it). " +
                                     "Its hills stand on top of it."), s.height);
        s.bankNoise = Mathf.Max(0f, EditorGUILayout.FloatField(
            new GUIContent("Bank Noise Amount", "How far, in world units, the island's shore wobbles in and out."), s.bankNoise));
        using (new EditorGUI.DisabledScope(s.bankNoise <= 0f))
            s.bankNoiseLength = Mathf.Max(0.1f, EditorGUILayout.FloatField(
                new GUIContent("Bank Noise Length", "How far round the shore one wobble runs."), s.bankNoiseLength));

        // ── Shape ──
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Shape Nodes ({s.shape.Count})", EditorStyles.miniBoldLabel);
        int removeNode = -1, addAfter = -1;
        for (int i = 0; i < s.shape.Count; i++)
        {
            var n = s.shape[i];
            if (!DrawIslandDropdown(context + "#node" + i, $"Node {i + 1}", s.shape.Count > 3, out bool removed))
            {
                if (removed) removeNode = i;
                continue;
            }
            if (removed) removeNode = i;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            n.offset = EditorGUILayout.Vector2Field(
                new GUIContent("Offset", "Where the node stands, in world X and Z from the island's middle, at Scale 1 and no Turn."),
                n.offset);
            n.curve = EditorGUILayout.Slider(
                new GUIContent("Curve", "How rounded the island's shore is through this node: 0 a sharp corner, 1 fully rounded."),
                n.curve, 0f, 1f);
            if (GUILayout.Button(new GUIContent("Add Node After", "A node halfway to the next one."), EditorStyles.miniButton))
                addAfter = i;
            EditorGUILayout.EndVertical();
        }
        if (removeNode >= 0 && s.shape.Count > 3) { s.shape.RemoveAt(removeNode); GUI.changed = true; }
        else if (addAfter >= 0)
        {
            var a = s.shape[addAfter];
            var b = s.shape[(addAfter + 1) % s.shape.Count];
            s.shape.Insert(addAfter + 1, new LakeIsland.ShapeNode { offset = (a.offset + b.offset) * 0.5f, curve = 1f });
            s_openIslandDropdowns.Add(context + "#node" + (addAfter + 1));
            GUI.changed = true;
        }

        // ── Hills ──
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Hills ({s.hills.Count})", EditorStyles.miniBoldLabel);
        int removeHill = -1;
        for (int i = 0; i < s.hills.Count; i++)
        {
            var h = s.hills[i] ??= new LakeIsland.Hill();
            bool open = DrawIslandDropdown(context + "#hill" + i, $"Hill {i + 1}   ↑{h.height:0.##}", true, out bool removed);
            if (removed) removeHill = i;
            if (!open) continue;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            h.offset = EditorGUILayout.Vector2Field(
                new GUIContent("Offset", "Where the hill stands, in world X and Z from the island's middle, at Scale 1 and no Turn."),
                h.offset);
            h.height = EditorGUILayout.FloatField(
                new GUIContent("Height", "How high the hill rises on top of the island's Height."), h.height);
            h.scale = Mathf.Max(0.05f, EditorGUILayout.FloatField(
                new GUIContent("Scale", "How far the hill reaches out from its middle, at the island's Scale 1."), h.scale));
            h.smoothness = EditorGUILayout.Slider(
                new GUIContent("Smoothness", "1 = smooth rounded hill. Lower flattens the top and steepens the sides; 0 is a plateau."),
                h.smoothness, 0f, 1f);
            h.noise = EditorGUILayout.Slider(new GUIContent("Rocky Noise", "Rocky noise across this hill's shape. 0 = none."),
                                             h.noise, 0f, 1f);
            EditorGUILayout.EndVertical();
        }
        if (removeHill >= 0) { s.hills.RemoveAt(removeHill); GUI.changed = true; }

        if (GUILayout.Button(new GUIContent("Add Hill", "A hill at the island's middle — move it with its Offset, or its " +
                                                        "handle on the map while the preset is open.")))
        {
            s.hills.Add(new LakeIsland.Hill());
            s_openIslandDropdowns.Add(context + "#hill" + (s.hills.Count - 1));
            GUI.changed = true;
        }

        // ── Placement points ──
        s.points ??= new List<LakeIsland.Point>();
        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField($"Placement Points ({s.points.Count})", EditorStyles.miniBoldLabel);
        int removePoint = -1;
        for (int i = 0; i < s.points.Count; i++)
        {
            var p = s.points[i] ??= new LakeIsland.Point();
            if (string.IsNullOrEmpty(p.id)) p.id = System.Guid.NewGuid().ToString();
            // A point saved as a Tower may still hold a lollipop preset: it stands the default.
            string name = p.preset != null && PointPresetType(p.kind).IsInstanceOfType(p.preset) ? p.preset.name : "default";
            bool open = DrawIslandDropdown(context + "#point" + i, $"Point {i + 1}   {p.kind} — {name}", true, out bool removed);
            if (removed) removePoint = i;
            if (!open) continue;

            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var kind = (LakeIsland.PieceKind)EditorGUILayout.EnumPopup(
                new GUIContent("Piece", "What stands here: a NomKabar tree, a blob structure, a spike, a freestanding " +
                                        "structure (from a Freestanding Structure preset) or a structure sphere."), p.kind);
            if (kind != p.kind)
            {
                p.kind = kind;
                if (p.preset != null && !PointPresetType(kind).IsInstanceOfType(p.preset)) p.preset = null;
            }
            p.preset = p.kind == LakeIsland.PieceKind.Structure
                ? DrawPointStructurePresetRow(context + "#point" + i, p.preset)
                : DrawPointPresetDropdown(p.kind, p.preset, context + "#point" + i);
            p.offset = EditorGUILayout.Vector2Field(
                new GUIContent("Offset", "Where the piece stands, in world X and Z from the island's middle, at Scale 1 and no Turn."),
                p.offset);
            using (new EditorGUI.DisabledScope(p.kind == LakeIsland.PieceKind.Spike))
                p.turn = EditorGUILayout.Slider(
                    new GUIContent("Turn", p.kind == LakeIsland.PieceKind.Spike
                        ? "Spikes stand as their shape has them — they don't turn."
                        : "How far the piece is turned, in degrees, on top of the island's Turn."), p.turn, 0f, 360f);
            p.scale = Mathf.Max(0.01f, EditorGUILayout.FloatField(new GUIContent("Scale", "The piece's size."), p.scale));
            EditorGUILayout.EndVertical();
        }
        if (removePoint >= 0) { s.points.RemoveAt(removePoint); GUI.changed = true; }

        if (GUILayout.Button(new GUIContent("Add Placement Point", "A piece at the island's middle — move it with its " +
                                                                   "Offset, or its handle on the map or in the Scene view " +
                                                                   "while the preset is open.")))
        {
            s.points.Add(new LakeIsland.Point());
            s_openIslandDropdowns.Add(context + "#point" + (s.points.Count - 1));
            GUI.changed = true;
        }
        return s;
    }

    /// <summary>
    /// A Structure point's preset — the core preset row: Edit opens it in the Preset Editor, New
    /// saves its settings (or the Default FreestandingStructure's, with none) as a new preset, puts
    /// it on the point and opens it. None: the Default FreestandingStructure. <paramref name="key"/>
    /// is the point's dropdown key (island or preset context + point number): New saves after the
    /// GUI pass, when the settings being drawn are a copy already handed back, so the point takes
    /// it on the next pass instead.
    /// </summary>
    private static ScriptableObject DrawPointStructurePresetRow(string key, ScriptableObject current)
    {
        var linked = current as FreestandingStructurePreset;
        return DrawPresetRow(
            new GUIContent("Preset", "The structure's Freestanding Structure preset, from " + StructurePresetFolder +
                                     ". None: the Default FreestandingStructure. Edit changes it on every structure using it."),
            linked, StructurePresetFolder, "Freestanding Structure",
            () =>
            {
                var from = linked != null ? linked : DefaultFreestandingStructurePreset(create: false);
                var preset = CreateInstance<FreestandingStructurePreset>();
                preset.CopyFrom(from != null ? from.Build() : new FreestandingStructureSettings());
                return preset;
            },
            key: "IslandPoint|" + key);
    }

    /// <summary>
    /// A placement point's preset — the core preset row over its kind's preset folder. None = its
    /// default, which New copies when there is no preset. <paramref name="key"/> as for
    /// <see cref="DrawPointStructurePresetRow"/>.
    /// </summary>
    private static ScriptableObject DrawPointPresetDropdown(LakeIsland.PieceKind kind, ScriptableObject current,
                                                            string key = "")
    {
        var label = new GUIContent("Preset", "The piece's own preset, from its kind's preset folder. None: its default.");
        key = "IslandPoint|" + key;
        switch (kind)
        {
            case LakeIsland.PieceKind.Tree:
            {
                var held = current as NomKabarTreePreset;
                return DrawPresetRow(label, held, NomKabarTreePresetFolder, "NomKabar Tree",
                    () => CopyOfPreset(held != null ? held : DefaultNomKabarTreePreset(create: false)), key: key);
            }
            case LakeIsland.PieceKind.Blob:
            {
                var held = current as BlobStructurePreset;
                return DrawPresetRow(label, held, BlobStructurePresetFolder, "Blob Structure",
                    () => CopyOfPreset(held != null ? held : DefaultBlobStructurePreset(create: false)), key: key);
            }
            case LakeIsland.PieceKind.Spike:
            {
                var held = current as SpikeShapePreset;
                return DrawPresetRow(label, held, SpikeShapePreset.AssetFolder, "Spike Shape",
                    () => CopyOfPreset(held != null ? held : SpikePresets().FirstOrDefault()), key: key);
            }
            case LakeIsland.PieceKind.Structure:
                return DrawPointStructurePresetRow(key, current);
            default:
            {
                var held = current as LollipopTowerPreset;
                return DrawPresetRow(label, held, LollipopPresetFolder, "Lollipop Tower",
                    () => CopyOfPreset(held), key: key);
            }
        }
    }

    // One fold out heading with its × — true when open. Opening one is not an edit.
    private static bool DrawIslandDropdown(string key, string label, bool canRemove, out bool removed)
    {
        removed = false;
        bool open = s_openIslandDropdowns.Contains(key);
        bool now;
        using (new EditorGUILayout.HorizontalScope())
        {
            bool changed = GUI.changed;
            now = EditorGUILayout.Foldout(open, label, true);
            GUI.changed = changed;
            using (new EditorGUI.DisabledScope(!canRemove))
                if (GUILayout.Button(new GUIContent("×", "Remove it."), EditorStyles.miniButton, GUILayout.Width(22f)))
                    removed = true;
        }
        if (now != open)
        {
            if (now) s_openIslandDropdowns.Add(key); else s_openIslandDropdowns.Remove(key);
        }
        return now;
    }

    // Which node and hill dropdowns are open, by the island or preset they belong to.
    private static readonly HashSet<string> s_openIslandDropdowns = new();

    // ══════════════════════════════════════════════════════════════
    // THE PRESET — linked
    // ══════════════════════════════════════════════════════════════

    /// <summary>
    /// A Lake Island preset was just edited: every island using it takes its settings again, and
    /// the generated ones rebuild through the core's preset route (<see cref="RunPresetRebuilds"/>)
    /// like every other preset — on the editor's own tick, past the designer's lock, whether or
    /// not the designer window repaints. Then the placement points' pieces are put right. One not
    /// generated yet goes on the Changes list, for GENERATE.
    /// </summary>
    private void TakeLakeIslandPreset(LakeIslandPreset preset, Dictionary<object, System.Action> rebuilds)
    {
        if (preset == null || _data?.lakes == null) return;
        bool any = false, rebuiltAny = false;
        foreach (var lake in _data.lakes)
        {
            if (lake?.islands == null) continue;
            foreach (var island in lake.islands)
            {
                if (island == null || island.islandPreset != preset) continue;
                island.settings = preset.Build();
                any = true;

                // Taken here: the island poll must not see this as an edit of its own and build it again.
                string now  = IslandSignature(lake, island);
                bool   same = _islandBuiltFrom.TryGetValue(island.id, out var builtFrom) && builtFrom == now;
                _islandBuiltFrom[island.id] = now;
                if (!IslandValid(island)) continue;

                var go = FindIslandObject(island);
                // Built from these settings already — only its Texture map changed (or nothing): the
                // ground takes the map as it stands, no rebuild.
                if (go != null && same)
                {
                    PutIslandTextureMap(go, lake, island);
                    continue;
                }
                rebuiltAny = true;
                var (l, i) = (lake, island);
                if (go != null) rebuilds["Island:" + island.id] = () => BuildIsland(l, i);
                else            AddHeldChange("RebuildIsland", island.id);
            }
        }
        Repaint();   // its handles on the map
        if (!any) return;
        MarkDirty();
        if (!rebuiltAny) return;
        rebuilds["IslandPoints"] = SyncIslandPoints;   // after the islands: their pieces stand on the new ground
    }

    // ══════════════════════════════════════════════════════════════
    // GENERATE — each island on its own
    // ══════════════════════════════════════════════════════════════

    private static string IslandObjectName(LevelSelectDesignerData.DesignerLakeIsland island)
        => $"LakeIsland_{SanitiseAssetName(island.id)}";

    private static GameObject FindIslandObject(LevelSelectDesignerData.DesignerLakeIsland island)
    {
        var parent = GameObject.Find(LakesParent);
        var child  = parent != null ? parent.transform.Find(IslandObjectName(island)) : null;
        return child != null ? child.gameObject : null;
    }

    // ── The island's Texture map (Island Preset Paint mode) ──

    /// <summary>
    /// Hands a built Natural-lake island's ground its Texture map and where it stands — on the
    /// island object's <see cref="LakeIslandTextureMap"/>, added if missing.
    /// </summary>
    private static void PutIslandTextureMap(GameObject go, LevelSelectDesignerData.DesignerLake lake,
                                            LevelSelectDesignerData.DesignerLakeIsland island,
                                            LandscapeMaps textureMap = null)
    {
        if (go == null || island == null) return;
        if (!go.TryGetComponent<LakeIslandTextureMap>(out var map))
        {
            if (!IsNaturalLake(lake)) return;   // stone: never painted
            map = Undo.AddComponent<LakeIslandTextureMap>(go);
        }
        map.Set(textureMap ?? IslandSettings(island).textureMap,
                island.positionXZ, island.turn, Mathf.Max(0.05f, island.scale) * island.Overall);
        EditorUtility.SetDirty(map);
    }

    /// <summary>
    /// Every built island wearing <paramref name="preset"/> on a Landscape Natural lake, in any open
    /// designer, with its ground — what the Preset Editor's Paint mode paints on.
    /// </summary>
    internal static List<(LevelSelectDesignerData.DesignerLakeIsland island, GameObject ground)> PaintableIslands(LakeIslandPreset preset)
    {
        var list = new List<(LevelSelectDesignerData.DesignerLakeIsland, GameObject)>();
        if (preset == null) return list;
        foreach (var designer in Resources.FindObjectsOfTypeAll<LevelDesigner>())
        {
            if (designer._data?.lakes == null) continue;
            foreach (var lake in designer._data.lakes)
            {
                if (lake?.islands == null || !IsNaturalLake(lake)) continue;
                foreach (var island in lake.islands)
                {
                    if (island == null || island.islandPreset != preset) continue;
                    var go = FindIslandObject(island);
                    if (go != null) list.Add((island, go));
                }
            }
        }
        return list;
    }

    /// <summary>
    /// Shows <paramref name="textureMap"/> on every built island wearing <paramref name="preset"/>,
    /// in any open designer, straight away — the Preset Editor's Paint mode, stroke by stroke. The
    /// islands' own settings take it when the stroke is handed over (Apply Live). An island built
    /// before islands had a Texture map is given one here.
    /// </summary>
    internal static void ShowIslandTextureMap(LakeIslandPreset preset, LandscapeMaps textureMap)
    {
        if (preset == null) return;
        foreach (var designer in Resources.FindObjectsOfTypeAll<LevelDesigner>())
        {
            if (designer._data?.lakes == null) continue;
            foreach (var lake in designer._data.lakes)
            {
                if (lake?.islands == null || !IsNaturalLake(lake)) continue;
                foreach (var island in lake.islands)
                    if (island != null && island.islandPreset == preset)
                        PutIslandTextureMap(FindIslandObject(island), lake, island, textureMap);
            }
        }
    }

    /// <summary>Every island, on GENERATE — and any island object whose island has gone, removed.</summary>
    private void GenerateIslands(GameObject parent)
    {
        var keep = new HashSet<string>();
        foreach (var lake in _data.lakes)
        {
            if (lake?.islands == null || lake.outline.Count < 3) continue;
            foreach (var island in lake.islands)
            {
                if (!IslandValid(island)) continue;
                keep.Add(IslandObjectName(island));
                BuildIsland(lake, island);
            }
        }
        foreach (Transform child in parent.transform.Cast<Transform>().ToList())
            if (child.name.StartsWith("LakeIsland_") && !keep.Contains(child.name))
                Undo.DestroyObjectImmediate(child.gameObject);
    }

    /// <summary>A live rebuild of a generated island, unless the Generate Lock holds it.</summary>
    private void RebuildIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        if (lake == null || island == null) return;
        if (HeldByGenerateLock("RebuildIsland", island.id)) return;
        BuildIsland(lake, island);
    }

    /// <summary>The lake and island an island id belongs to — for the Generate Lock's replay.</summary>
    private (LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island) IslandById(string id)
    {
        foreach (var lake in _data.lakes)
        {
            var island = lake?.islands?.Find(i => i != null && i.id == id);
            if (island != null) return (lake, island);
        }
        return (null, null);
    }

    /// <summary>
    /// Builds one island, new or in place: its ground (and collider), and its banks for the boat,
    /// as its own object under LAKES — then stands whatever is on it on the new ground.
    /// </summary>
    private void BuildIsland(LevelSelectDesignerData.DesignerLake lake, LevelSelectDesignerData.DesignerLakeIsland island)
    {
        if (!IslandValid(island)) return;
        UseComplexity();   // the ground grid's Ground Cell Size, whichever tick this runs from
        var parent = FindOrCreateParent(LakesParent);
        var origin = IslandOrigin(lake, island);
        var shape  = IslandShape(lake, island, origin, IslandOutlineSpacing);
        bool natural = IsNaturalLake(lake);
        string name  = IslandObjectName(island);

        var ground = RiverMeshBuilder.BuildLakeIsland(shape, MeshEdge);
        var banks  = _data.waterFilled ? RiverMeshBuilder.BuildLakeIslandBanks(shape, ground, _data.waterLevel) : null;
        var toWorld = Matrix4x4.Translate(origin);
        if (natural) ShadeAsLake(ground, toWorld, LandscapeShadingSettings.LakeIslandMark);
        else         ground = RiverMeshBuilder.ShadeLakeIsland(ground, StoneShadingForBuild);

        // SaveGeneratedMesh destroys `ground` when it refills a mesh already saved — only `mesh` from here on.
        var mesh = SaveGeneratedMesh(name, ground, island.islandPreset);
        ground   = null;
        var go   = ChildMesh(parent, name, mesh);
        Undo.RecordObject(go.transform, "Generate Island");
        go.transform.position = origin;
        go.transform.rotation = Quaternion.identity;
        go.GetComponent<MeshRenderer>().sharedMaterial = LakeMaterial(lake);
        // Not ?? — in the editor a missing component comes back as Unity's fake null.
        if (!go.TryGetComponent<MeshCollider>(out var col)) col = go.AddComponent<MeshCollider>();
        col.sharedMesh = null;
        col.sharedMesh = mesh;

        string banksName = name.Replace("LakeIsland_", "LakeIslandBanks_");
        var    oldBanks  = go.transform.Find(banksName);
        if (banks != null) EnsureCollisionChild(go.transform, banksName, SaveGeneratedMesh(banksName, banks), oldBanks);
        else if (oldBanks != null) Undo.DestroyObjectImmediate(oldBanks.gameObject);

        // Fog held off the island's ground, seen from above (DesignerCore) — what stands out of the
        // water, its shoreline, not the bank running on down under it. Its pieces carry their own.
        ApplyFogRepel(go, island.fogRepel,
                      aboveY: _data.waterFilled ? origin.y - _data.waterLevel : (float?)null);

        // Its Texture map, painted from its Island Preset — a Natural lake's islands only (a
        // Structural lake's are stone).
        if (natural) PutIslandTextureMap(go, lake, island);
        else if (go.TryGetComponent<LakeIslandTextureMap>(out var map)) Undo.DestroyObjectImmediate(map);

        _islandBuiltFrom[island.id] = IslandSignature(lake, island);
        ForgetHeldChange("RebuildIsland", island.id);

        // Whatever stands on it — bank included — onto the new ground.
        Rect box   = shape.Bounds();
        int  stood = 0;
        foreach (var piece in AllIslandPieces())
            if (box.Contains(piece.PositionXZ - XZ(origin))) { PlaceIslandPiece(piece); stood++; }

        var s = IslandSettings(island);
        Debug.Log($"[LevelSelectDesigner] Island {island.id.Substring(0, Mathf.Min(8, island.id.Length))} on lake '{lake.name}': " +
                  $"shape={s.shape.Count} scale={island.scale:0.###} overall={island.Overall:0.###} turn={island.turn:0.#} outline={shape.outline.Length} " +
                  $"hills={s.hills?.Count ?? 0} height={s.height:0.###} preset={(island.islandPreset != null ? island.islandPreset.name : "none")} " +
                  $"pieces={stood} tris={(mesh != null ? mesh.triangles.Length / 3 : 0)} natural={natural}");
    }
}

#endif
