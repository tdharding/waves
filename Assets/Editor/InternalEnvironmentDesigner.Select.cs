using System;
using System.Collections.Generic;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Select and Pipe Select — the designers' shared Select tool (DesignerCore/SelectCoreModule.cs),
/// the same as the Level Select Designer's, with what the interior gives it to pick, top-most
/// first: wall nodes, pipe nodes, the boat's start, fish bowl towers, freestanding structures,
/// outposts, whirlpools, whole walls, whole pipes. Pipe Select picks only whole pipes.
///
/// The Boat Start tool and the Add tools pick and drag through it too, so a piece is moved the
/// same way whichever tool is on.
/// </summary>
public partial class InternalEnvironmentDesigner
{
    private const string StructureKindName = "Structure";
    private const string OutpostKindName   = "Outpost";
    private const string WhirlpoolKindName = "Whirlpool";
    private const string FishBowlKindName  = "Fish Bowl Tower";
    private const string BoatStartKindName = "Boat Start";
    private const string BoatStartId       = "boat";

    private const float PickPixels = 8f;
    private float PickReach => PickPixels / Mathf.Max(1e-4f, _zoom);

    private List<SelectVariant> _selectVariants;

    protected override IReadOnlyList<SelectVariant> SelectVariants => _selectVariants ??= new List<SelectVariant>
    {
        new SelectVariant
        {
            Label = "Select",
            Hint  = SelectHintText,
            Kinds = new[]
            {
                WallCentreSelectKind(),
                WallNodeSelectKind(),
                PipeNodeSelectKind(),
                BoatStartSelectKind(),
                PieceSelectKind(Piece.FishBowl, FishBowlKindName, () => _data.fishBowls, f => f.fishBowlId,
                                f => f.positionXZ, (f, p) => f.positionXZ = p,
                                (f, at) => Vector2.Distance(at, f.positionXZ) < Mathf.Max(PickReach, FishBowlRadius(f)),
                                DuplicateFishBowl),
                PieceSelectKind(Piece.Structure, StructureKindName, () => _data.structures, s => s.structureId,
                                s => s.positionXZ, (s, p) => s.positionXZ = p,
                                (s, at) => InsideStructure(s, at),
                                DuplicateStructure),
                PieceSelectKind(Piece.Outpost, OutpostKindName, () => _data.outposts, o => o.outpostId,
                                o => o.positionXZ, (o, p) => o.positionXZ = p,
                                (o, at) => InsideOutpost(o, at),
                                DuplicateOutpost),
                // A whirlpool is picked by its middle: its radius is the pull, wider than anything on it.
                PieceSelectKind(Piece.Whirlpool, WhirlpoolKindName, () => _data.whirlpools, w => w.whirlpoolId,
                                w => w.positionXZ, (w, p) => w.positionXZ = p,
                                (w, at) => Vector2.Distance(at, w.positionXZ) < Mathf.Max(PickReach * 2f, w.radius * 0.25f),
                                DuplicateWhirlpool),
                WallSelectKind(),
                PipeSelectKind(false),
            },
        },
        PipeSelectVariant(),
    };

    protected override int ActiveSelectVariant
        => _tool == Tool.Select ? 0 : _tool == Tool.PipeSelect ? 1 : -1;

    protected override void UseSelectVariant(int index) => SetTool(index == 1 ? Tool.PipeSelect : Tool.Select);

    protected override void LetGoOfSelection() => ShowPiece(Piece.None, null);

    /// <summary>The panel's Delete buttons: removes what the panel shows, as Delete does on the map.</summary>
    private void DeleteSelection()
    {
        if (_data == null) return;
        DeleteShownPick();
        _so?.Update();
    }

    // ─────────────────────────────────────────────
    // A PIECE AS THE SHARED SELECT TOOL HOLDS IT
    // ─────────────────────────────────────────────

    private static string KindOf(Piece piece, int node = -1) => piece switch
    {
        Piece.Wall      => node >= 0 ? WallNodeKind : WallKind,
        Piece.Pipe      => node >= 0 ? PipeNodeKind : PipeKind,
        Piece.Structure => StructureKindName,
        Piece.Outpost   => OutpostKindName,
        Piece.Whirlpool => WhirlpoolKindName,
        Piece.FishBowl  => FishBowlKindName,
        Piece.BoatStart => BoatStartKindName,
        _               => "",
    };

    private static string PickIdOf(Piece piece, string id, int node = -1) => piece switch
    {
        Piece.Wall or Piece.Pipe when node >= 0 => NodeRef(id, node),
        Piece.BoatStart                         => BoatStartId,
        _                                       => id,
    };

    // ─────────────────────────────────────────────
    // WHAT CAN BE PICKED
    // ─────────────────────────────────────────────

    /// <summary>
    /// A piece standing at one point in the water: dragged with everything picked (it's built on
    /// GENERATE, so nothing rebuilds), Delete takes it out, D copies it beside itself.
    /// </summary>
    private SelectKind PieceSelectKind<T>(Piece piece, string name, Func<List<T>> list, Func<T, string> idOf,
                                          Func<T, Vector2> at, Action<T, Vector2> place,
                                          Func<T, Vector2, bool> under, Func<T, string> duplicate) where T : class
    {
        T ById(string id) => list()?.Find(x => x != null && idOf(x) == id);

        // Every one under the mouse, in the list's order — the first is the one a click picks.
        IEnumerable<string> AllUnder(Vector2 m)
        {
            var items = list();
            if (items == null) yield break;
            Vector2 point = CanvasToWorld2D(m);
            foreach (var x in items)
                if (x != null && under(x, point)) yield return idOf(x);
        }

        return new SelectKind(name)
        {
            Find = m =>
            {
                foreach (string id in AllUnder(m)) return id;
                return null;
            },
            FindAll = AllUnder,
            All    = () => AllOf(list(), idOf),
            Shown  = () => _selPiece == piece ? _selId : null,
            Show   = id => ShowPiece(piece, id),
            Hold   = id => ById(id) is T x ? (object)at(x) : null,
            MoveBy = (id, start, offset) => { if (ById(id) is T x) place(x, (Vector2)start + offset); },
            // Several picked: a change in the panel goes to them all (built on GENERATE, so nothing rebuilds).
            Data   = id => ById(id) is T x ? new object[] { x } : null,
            Delete = id =>
            {
                if (ById(id) is T x)
                {
                    RecordData($"Delete {name}");
                    list().Remove(x);
                }
                ShowPiece(Piece.None, null);
            },
            Duplicate = id =>
            {
                if (!(ById(id) is T x)) return null;
                RecordData($"Duplicate {name}");
                return duplicate(x);
            },
        };
    }

    // Every one in a piece list — for a box dragged in Select.
    private static IEnumerable<string> AllOf<T>(List<T> items, Func<T, string> idOf) where T : class
    {
        if (items == null) yield break;
        foreach (var x in items)
            if (x != null) yield return idOf(x);
    }

    private SelectKind BoatStartSelectKind() => new SelectKind(BoatStartKindName)
    {
        Find   = m => Vector2.Distance(CanvasToWorld2D(m), _data.boatStart) < PickReach * 1.5f ? BoatStartId : null,
        All    = () => new[] { BoatStartId },
        Shown  = () => _selPiece == Piece.BoatStart ? BoatStartId : null,
        Show   = _ => ShowPiece(Piece.BoatStart, null),
        Hold   = _ => _data.boatStart,
        MoveBy = (_, start, offset) => _data.boatStart = (Vector2)start + offset,
    };

    // ── D: a copy of the piece, stood just beside it ──

    private string DuplicateStructure(InteriorStructure s)
    {
        var copy = CopyOf(s);
        copy.structureId = _data.NewId("Structure");
        copy.positionXZ += new Vector2((s.IsRound ? s.radius * 2f : s.width) * 1.2f, 0f);
        _data.structures.Insert(_data.structures.IndexOf(s) + 1, copy);
        return copy.structureId;
    }

    private string DuplicateOutpost(InteriorOutpost o)
    {
        var copy = CopyOf(o);
        copy.outpostId   = _data.NewId("Outpost");
        copy.positionXZ += new Vector2(OutpostSize(o).x * 1.2f, 0f);
        _data.outposts.Insert(_data.outposts.IndexOf(o) + 1, copy);
        return copy.outpostId;
    }

    private string DuplicateWhirlpool(InteriorWhirlpool w)
    {
        if (_data.whirlpools.Count >= InteriorDesignerData.MaxWhirlpools)
        {
            ShowNotification(new GUIContent($"The water shows {InteriorDesignerData.MaxWhirlpools} whirlpools at most."));
            return null;
        }
        var copy = CopyOf(w);
        copy.whirlpoolId = _data.NewId("Whirlpool");
        copy.positionXZ += new Vector2(w.radius * 0.6f, 0f);
        _data.whirlpools.Insert(_data.whirlpools.IndexOf(w) + 1, copy);
        return copy.whirlpoolId;
    }

    private string DuplicateFishBowl(InteriorFishBowl f)
    {
        var copy = CopyOf(f);
        copy.fishBowlId  = _data.NewId("FishBowl");
        copy.positionXZ += new Vector2(FishBowlRadius(f) * 2.4f, 0f);
        _data.fishBowls.Insert(_data.fishBowls.IndexOf(f) + 1, copy);
        return copy.fishBowlId;
    }
}

#endif
