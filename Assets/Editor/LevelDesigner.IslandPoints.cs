using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Placement points on lake islands. An island's settings (its Island Preset's, while it has one)
/// hold a list of points, each a piece — tree, blob, spike, structure or sphere — with its own preset,
/// Turn and Scale, at an offset from the island's middle. Every island stands each of its points'
/// pieces as an ordinary piece in the designer's lists, marked with the island's id and the
/// point's, so it builds, stands on the ground and wears its preset as one placed by hand does.
///
///   where it stands ... the point's offset, placed with the island (Scale spreads it, Turn turns it)
///   its Turn .......... the island's Turn plus the point's
///   its size .......... the point's Scale (the island's Scale spreads the points, not the pieces);
///                       a structure's every size, body and top, is its preset's times the Scale
///
/// Kept in step a few times a second: a point added makes its piece, one taken away (or its
/// island gone) removes it, and a changed point puts its piece right — moved when only its place
/// changed, rebuilt otherwise. A piece of a point moved or deleted by hand goes back to its point.
/// </summary>
public partial class LevelDesigner
{
    /// <summary>Every island's pieces made, put right or removed to match its placement points.</summary>
    private void SyncIslandPoints()
    {
        if (_data?.lakes == null) return;

        // Every point that should stand, by island and point id.
        var wanted = new Dictionary<(string island, string point), (LevelSelectDesignerData.DesignerLakeIsland island,
                                                                     LakeIsland.Point point)>();
        foreach (var lake in _data.lakes)
            if (lake?.islands != null)
                foreach (var island in lake.islands)
                {
                    if (!IslandValid(island) || IslandSettings(island).points == null) continue;
                    foreach (var p in IslandSettings(island).points)
                        if (p != null && !string.IsNullOrEmpty(p.id)) wanted[(island.id, p.id)] = (island, p);
                }

        bool recorded = false;
        void Record()
        {
            if (recorded) return;
            Undo.RecordObject(_data, "Island Points");
            recorded = true;
        }

        // Pieces already stood by points: put right, or removed when their point (or kind) has gone.
        var standing = new HashSet<(string, string)>();
        foreach (var piece in AllIslandPieces().ToList())
        {
            if (string.IsNullOrEmpty(piece.IslandId)) continue;
            var key = (piece.IslandId, piece.IslandPointId ?? "");
            if (!wanted.TryGetValue(key, out var w) || KindOf(piece) != w.point.kind || standing.Contains(key))
            {
                Record();
                RemoveIslandPointPiece(piece);
                continue;
            }
            standing.Add(key);
            AdoptPiecePerch(piece, w.island, w.point.id, Record);
            if (PutRight(piece, w.island, w.point, Record)) MarkDirty();
        }

        // Points with no piece yet: made.
        foreach (var (key, w) in wanted)
        {
            if (standing.Contains(key)) continue;
            Record();
            MakeIslandPointPiece(w.island, w.point);
            MarkDirty();
        }
    }

    private static LakeIsland.PieceKind? KindOf(IIslandPiece piece) => piece switch
    {
        LevelSelectDesignerData.DesignerNomKabarTree    => LakeIsland.PieceKind.Tree,
        LevelSelectDesignerData.DesignerBlobStructure   => LakeIsland.PieceKind.Blob,
        LevelSelectDesignerData.DesignerSpike           => LakeIsland.PieceKind.Spike,
        LevelSelectDesignerData.DesignerStructure       => LakeIsland.PieceKind.Structure,
        LevelSelectDesignerData.DesignerStructureSphere => LakeIsland.PieceKind.Sphere,
        _                                               => null,
    };

    // The turn a point's piece wears: the island's and the point's.
    private static float PointTurn(LevelSelectDesignerData.DesignerLakeIsland island, LakeIsland.Point p)
        => Mathf.Repeat(island.turn + p.turn, 360f);

    // The size a point's piece wears: the point's Scale, times the island's Overall Scale.
    private static float PointScale(LevelSelectDesignerData.DesignerLakeIsland island, LakeIsland.Point p)
        => Mathf.Max(0.01f, p.scale) * island.Overall;

    /// <summary>
    /// Puts a point's piece where its point says, wearing what it says. Moved when only its place
    /// changed; rebuilt when its turn, size or preset did. True when anything changed.
    /// </summary>
    private bool PutRight(IIslandPiece piece, LevelSelectDesignerData.DesignerLakeIsland island, LakeIsland.Point p,
                          System.Action record)
    {
        Vector2 at    = island.ToWorld(p.offset);
        float   turn  = PointTurn(island, p);
        float   scale = PointScale(island, p);
        bool    moved = (piece.PositionXZ - at).sqrMagnitude > 1e-10f;
        bool    rebuild = false;

        switch (piece)
        {
            case LevelSelectDesignerData.DesignerNomKabarTree t:
            {
                var preset = p.preset as NomKabarTreePreset;
                if (!Mathf.Approximately(t.turn, turn) || !Mathf.Approximately(t.scale, scale) || t.treePreset != preset)
                {
                    record();
                    t.turn = turn; t.scale = scale;
                    if (t.treePreset != preset) { t.treePreset = preset; t.tree = preset != null ? preset.Build() : DefaultNomKabarTree(); }
                    rebuild = true;
                }
                break;
            }
            case LevelSelectDesignerData.DesignerBlobStructure b:
            {
                var preset = p.preset as BlobStructurePreset;
                if (!Mathf.Approximately(b.turn, turn) || !Mathf.Approximately(b.scale, scale) || b.blobPreset != preset)
                {
                    record();
                    b.turn = turn; b.scale = scale;
                    if (b.blobPreset != preset) { b.blobPreset = preset; b.blob = preset != null ? preset.Build() : DefaultBlobStructure(); }
                    rebuild = true;
                }
                break;
            }
            case LevelSelectDesignerData.DesignerSpike s:
            {
                var preset = PointSpikeShape(p);
                if (!Mathf.Approximately(s.scale, scale) || s.preset != preset)
                {
                    record();
                    s.scale = scale; s.preset = preset;
                    rebuild = true;
                }
                break;
            }
            case LevelSelectDesignerData.DesignerStructure s:
            {
                // Its preset's own edits reach it through TakeFreestandingStructurePreset, at its Scale.
                var preset = PointStructurePreset(p);
                if (!Mathf.Approximately(s.turn, turn) || !Mathf.Approximately(s.islandPointScale, scale) ||
                    s.structurePreset != preset)
                {
                    record();
                    s.turn = turn; s.islandPointScale = scale; s.structurePreset = preset;
                    TakeStructureSettings(s, preset != null ? preset.Build() : null, scale);
                    rebuild = true;
                }
                break;
            }
            case LevelSelectDesignerData.DesignerStructureSphere s:
            {
                var preset = p.preset as LollipopTowerPreset;
                if (!Mathf.Approximately(s.turn, turn) || !Mathf.Approximately(s.scale, scale) || s.towerPreset != preset)
                {
                    record();
                    s.turn = turn; s.scale = scale;
                    if (s.towerPreset != preset) { s.towerPreset = preset; s.tower = preset != null ? preset.Build() : new LollipopTower(); }
                    rebuild = true;
                }
                break;
            }
        }

        if (TakeIslandPerch(piece, island, p.id, record)) rebuild = true;

        if (moved) { record(); piece.PositionXZ = at; }
        if (rebuild)     RebuildIslandPointPiece(piece);
        else if (moved)  _islandPiecesToPlace.Add(piece);
        return moved || rebuild;
    }

    // A spike point's shape: its preset, or the first spike shape there is.
    private static SpikeShapePreset PointSpikeShape(LakeIsland.Point p)
        => p.preset as SpikeShapePreset ?? SpikePresets().FirstOrDefault();

    // A structure point's preset: its own, or the Default FreestandingStructure — a point saved
    // as a Tower still holding a lollipop preset stands the default.
    private static FreestandingStructurePreset PointStructurePreset(LakeIsland.Point p)
        => p.preset as FreestandingStructurePreset ?? DefaultFreestandingStructurePreset(create: true);

    /// <summary>A point's piece, made as its own tool makes one, standing on the point.</summary>
    private void MakeIslandPointPiece(LevelSelectDesignerData.DesignerLakeIsland island, LakeIsland.Point p)
    {
        string  id    = System.Guid.NewGuid().ToString();
        Vector2 at    = island.ToWorld(p.offset);
        float   turn  = PointTurn(island, p);
        float   scale = PointScale(island, p);
        IIslandPiece piece;

        switch (p.kind)
        {
            case LakeIsland.PieceKind.Tree:
            {
                var preset = p.preset as NomKabarTreePreset;
                var t = new LevelSelectDesignerData.DesignerNomKabarTree
                {
                    treeId = id, positionXZ = at, turn = turn, scale = scale, treePreset = preset,
                    tree   = preset != null ? preset.Build() : DefaultNomKabarTree(),
                };
                _data.nomKabarTrees.Add(t);
                piece = t;
                break;
            }
            case LakeIsland.PieceKind.Blob:
            {
                var preset = p.preset as BlobStructurePreset;
                var b = new LevelSelectDesignerData.DesignerBlobStructure
                {
                    blobId = id, positionXZ = at, turn = turn, scale = scale, blobPreset = preset,
                    blob   = preset != null ? preset.Build() : DefaultBlobStructure(),
                };
                _data.blobStructures.Add(b);
                piece = b;
                break;
            }
            case LakeIsland.PieceKind.Spike:
            {
                var s = new LevelSelectDesignerData.DesignerSpike
                    { spikeId = id, positionXZ = at, scale = scale, preset = PointSpikeShape(p) };
                _data.spikes.Add(s);
                piece = s;
                break;
            }
            case LakeIsland.PieceKind.Structure:
            {
                var preset = PointStructurePreset(p);
                var s = new LevelSelectDesignerData.DesignerStructure
                {
                    structureId = id, positionXZ = at, turn = turn, islandPointScale = scale, structurePreset = preset,
                };
                TakeStructureSettings(s, preset != null ? preset.Build() : null, scale);
                _data.structures.Add(s);
                piece = s;
                break;
            }
            default:
            {
                var preset = p.preset as LollipopTowerPreset;
                var s = new LevelSelectDesignerData.DesignerStructureSphere
                {
                    sphereId = id, positionXZ = at, turn = turn, scale = scale, towerPreset = preset,
                    tower    = preset != null ? preset.Build() : new LollipopTower(),
                };
                _data.structureSpheres.Add(s);
                piece = s;
                break;
            }
        }

        piece.IslandId      = island.id;
        piece.IslandPointId = p.id;
        SetPiecePerch(piece, island.PerchFor(p.id)?.Clone() ?? new LevelSelectDesignerData.DesignerPerch());
        RebuildIslandPointPiece(piece);
    }

    // ── Angel perches: set on the island (its Angel Perches list), worn by its points' pieces ──

    /// <summary>Whether a point of this kind stands something she can land on — blobs and spheres have no tip.</summary>
    internal static bool PointCanPerch(LakeIsland.PieceKind kind)
        => kind is LakeIsland.PieceKind.Tree or LakeIsland.PieceKind.Spike or LakeIsland.PieceKind.Structure;

    // The perch a piece carries, or null for a kind with none.
    private static LevelSelectDesignerData.DesignerPerch PiecePerch(IIslandPiece piece) => piece switch
    {
        LevelSelectDesignerData.DesignerNomKabarTree t => t.perch ??= new LevelSelectDesignerData.DesignerPerch(),
        LevelSelectDesignerData.DesignerSpike s        => s.perch ??= new LevelSelectDesignerData.DesignerPerch(),
        LevelSelectDesignerData.DesignerStructure s    => s.perch ??= new LevelSelectDesignerData.DesignerPerch(),
        _                                              => null,
    };

    private static void SetPiecePerch(IIslandPiece piece, LevelSelectDesignerData.DesignerPerch perch)
    {
        switch (piece)
        {
            case LevelSelectDesignerData.DesignerNomKabarTree t: t.perch = perch; break;
            case LevelSelectDesignerData.DesignerSpike s:        s.perch = perch; break;
            case LevelSelectDesignerData.DesignerStructure s:    s.perch = perch; break;
        }
    }

    // Off on both = the same: an off perch builds nothing, whatever its other values.
    private static bool SamePerch(LevelSelectDesignerData.DesignerPerch a, LevelSelectDesignerData.DesignerPerch b)
        => (!a.enabled && !b.enabled) || JsonUtility.ToJson(a) == JsonUtility.ToJson(b);

    /// <summary>
    /// The island's perch for a point put onto the point's piece (none on the island = no perch).
    /// True when it changed, so the piece is rebuilt to carry it.
    /// </summary>
    private static bool TakeIslandPerch(IIslandPiece piece, LevelSelectDesignerData.DesignerLakeIsland island,
                                        string pointId, System.Action record)
    {
        var has = PiecePerch(piece);
        if (has == null) return false;
        var want = island.PerchFor(pointId) ?? new LevelSelectDesignerData.DesignerPerch();
        if (SamePerch(has, want)) return false;
        record();
        SetPiecePerch(piece, want.Clone());
        return true;
    }

    /// <summary>
    /// A point's piece given a perch in its own panel, before islands held them: the island takes
    /// it on, once, so the perch isn't lost.
    /// </summary>
    private static void AdoptPiecePerch(IIslandPiece piece, LevelSelectDesignerData.DesignerLakeIsland island,
                                        string pointId, System.Action record)
    {
        var has = PiecePerch(piece);
        if (has == null || !has.enabled || island.PerchFor(pointId) != null) return;
        record();
        island.perches ??= new List<LevelSelectDesignerData.DesignerIslandPerch>();
        island.perches.Add(new LevelSelectDesignerData.DesignerIslandPerch { pointId = pointId, perch = has.Clone() });
    }

    /// <summary>The piece an island's placement point stands now, or null.</summary>
    private IIslandPiece PointPiece(LevelSelectDesignerData.DesignerLakeIsland island, string pointId)
        => AllIslandPieces().FirstOrDefault(p => p.IslandId == island.id && p.IslandPointId == pointId);

    private static void SetIslandPerch(LevelSelectDesignerData.DesignerLakeIsland island, string pointId,
                                       LevelSelectDesignerData.DesignerPerch perch)
    {
        island.perches ??= new List<LevelSelectDesignerData.DesignerIslandPerch>();
        var entry = island.perches.Find(e => e != null && e.pointId == pointId);
        if (entry == null) island.perches.Add(new LevelSelectDesignerData.DesignerIslandPerch { pointId = pointId, perch = perch });
        else entry.perch = perch;
    }

    /// <summary>
    /// The picked island's Angel Perches: one row per placement point of its preset standing a tree,
    /// spike or structure, named as the point is in the preset, each with the usual perch block.
    /// Kept on this island alone — others sharing the preset perch as they're set.
    /// </summary>
    private void DrawIslandPerches(LevelSelectDesignerData.DesignerLakeIsland island)
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Angel Perches", EditorStyles.boldLabel);

        var points    = IslandSettings(island).points;
        var perchable = new List<(int number, LakeIsland.Point point)>();
        if (points != null)
            for (int i = 0; i < points.Count; i++)
                if (points[i] != null && !string.IsNullOrEmpty(points[i].id) && PointCanPerch(points[i].kind))
                    perchable.Add((i + 1, points[i]));

        if (perchable.Count == 0)
        {
            EditorGUILayout.LabelField("Its preset puts no tree, spike or structure here for her to land on.",
                                       EditorStyles.wordWrappedMiniLabel);
            return;
        }
        EditorGUILayout.LabelField("Which pieces its preset puts here she can land on — set for this island only.",
                                   EditorStyles.wordWrappedMiniLabel);

        foreach (var (number, p) in perchable)
        {
            // Named as in the preset's Placement Points list.
            string name = p.preset != null && PointPresetType(p.kind).IsInstanceOfType(p.preset) ? p.preset.name : "default";
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField($"Point {number}   {p.kind} — {name}", EditorStyles.miniBoldLabel);

            EditorGUI.BeginChangeCheck();
            var edited = DrawPerchBlock(island.PerchFor(p.id));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_data, "Edit Island Perch");
                SetIslandPerch(island, p.id, edited);
                MarkDirty();
                var piece = PointPiece(island, p.id);
                if (piece != null && TakeIslandPerch(piece, island, p.id, () => { }))
                    RebuildAfterEdit(piece, () => RebuildIslandPointPiece(piece));
            }
            EditorGUILayout.EndVertical();
        }
    }

    /// <summary>
    /// The perch block in a piece's own panel — or, for a piece stood by an island's placement point,
    /// a note that its perch is set on the island (the island hands it over, so an edit here wouldn't hold).
    /// </summary>
    private LevelSelectDesignerData.DesignerPerch DrawPiecePerchBlock(IIslandPiece piece,
                                                                       LevelSelectDesignerData.DesignerPerch perch)
    {
        if (string.IsNullOrEmpty(piece.IslandId)) return DrawPerchBlock(perch);
        EditorGUILayout.LabelField("Angel Perch — set on its island, under Angel Perches.", EditorStyles.wordWrappedMiniLabel);
        return perch;
    }

    private void RebuildIslandPointPiece(IIslandPiece piece)
    {
        switch (piece)
        {
            case LevelSelectDesignerData.DesignerNomKabarTree t:    RebuildNomKabarTree(t);    break;
            case LevelSelectDesignerData.DesignerBlobStructure b:   RebuildBlobStructure(b);   break;
            case LevelSelectDesignerData.DesignerSpike s:           RebuildSpike(s);           break;
            case LevelSelectDesignerData.DesignerStructure s:       RebuildStructure(s);       break;
            case LevelSelectDesignerData.DesignerStructureSphere s: RebuildStructureSphere(s); break;
        }
    }

    // A point's piece goes, with its scene object.
    private void RemoveIslandPointPiece(IIslandPiece piece)
    {
        switch (piece)
        {
            case LevelSelectDesignerData.DesignerNomKabarTree t:
                _data.nomKabarTrees.Remove(t); RemoveNomKabarTreeObject(t.treeId);
                if (_selectedNomKabarTreeId == t.treeId) _selectedNomKabarTreeId = null;
                break;
            case LevelSelectDesignerData.DesignerBlobStructure b:
                _data.blobStructures.Remove(b); RemoveBlobStructureObject(b.blobId);
                if (_selectedBlobStructureId == b.blobId) _selectedBlobStructureId = null;
                break;
            case LevelSelectDesignerData.DesignerSpike s:
                _data.spikes.Remove(s); RemoveSpikeObject(s.spikeId);
                if (_selectedSpikeId == s.spikeId) _selectedSpikeId = null;
                break;
            case LevelSelectDesignerData.DesignerStructure s:
                _data.structures.Remove(s); RemoveStructureObject(s.structureId);
                if (_selectedStructureId == s.structureId) _selectedStructureId = null;
                break;
            case LevelSelectDesignerData.DesignerStructureSphere s:
                _data.structureSpheres.Remove(s); RemoveStructureSphereObject(s.sphereId);
                if (_selectedStructureSphereId == s.sphereId) _selectedStructureSphereId = null;
                break;
        }
        _islandPiecesToPlace.Remove(piece);
        MarkDirty();
    }

    // ── For the Preset Editor's Scene-view handles ──

    /// <summary>
    /// Every island wearing <paramref name="preset"/>, in any open designer, with the height of its
    /// top (its lake's rim top plus <paramref name="height"/>) — where the Preset Editor draws its
    /// Scene-view handles.
    /// </summary>
    internal static List<(LevelSelectDesignerData.DesignerLakeIsland island, float rimTop)> IslandsUsing(LakeIslandPreset preset)
    {
        var list = new List<(LevelSelectDesignerData.DesignerLakeIsland, float)>();
        if (preset == null) return list;
        foreach (var designer in Resources.FindObjectsOfTypeAll<LevelDesigner>())
        {
            if (designer._data?.lakes == null) continue;
            foreach (var lake in designer._data.lakes)
                if (lake?.islands != null)
                    foreach (var island in lake.islands)
                        if (island != null && island.islandPreset == preset) list.Add((island, lake.height));
        }
        return list;
    }

    /// <summary>The preset type a point of this kind wears.</summary>
    internal static System.Type PointPresetType(LakeIsland.PieceKind kind) => kind switch
    {
        LakeIsland.PieceKind.Tree  => typeof(NomKabarTreePreset),
        LakeIsland.PieceKind.Blob  => typeof(BlobStructurePreset),
        LakeIsland.PieceKind.Spike     => typeof(SpikeShapePreset),
        LakeIsland.PieceKind.Structure => typeof(FreestandingStructurePreset),
        _                              => typeof(LollipopTowerPreset),
    };
}

#endif
