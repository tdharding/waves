using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — the Select tool. The same in every designer, so a change to how
/// picking works reaches them all:
///
///   click ............ picks what's under the mouse, alone — on something already picked, what's
///                      picked stays picked, so it can all be dragged together
///   Shift+click ...... adds it to what's picked, or takes it away again
///   click empty map .. lets go of everything
///   drag ............. moves everything picked by one offset, as one undo, and rebuilds what
///                      moved once it's let go
///   Alt+drag ......... slides a lone river or wall node along its river or wall
///   Delete ........... removes the one the panel shows (the last picked)
///   D ................ copies the one the panel shows, stood beside it, and picks the copy
///
/// The Select button has an arrow for a designer's other Select tools (River Select, Pipe Select),
/// each picking only its own kind of thing in the same way.
///
/// What each designer gives: what can be picked, top-most first — each kind saying how it's found
/// under the mouse, shown in the panel, moved, rebuilt once let go, deleted and copied. Walls and
/// pipes are the core's own, so they're picked the same way in every designer.
/// </summary>
public abstract partial class DesignerWindow
{
    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER GIVES
    // ─────────────────────────────────────────────

    /// <summary>One kind of thing the Select tool picks — a spike, a wall node, a whole river.</summary>
    protected sealed class SelectKind
    {
        public readonly string Name;
        public SelectKind(string name) { Name = name; }

        /// <summary>The one of this kind under the mouse (map position), or null.</summary>
        public Func<Vector2, string> Find;

        /// <summary>The one of this kind the panel shows now, or null.</summary>
        public Func<string> Shown;

        /// <summary>Shows it in the panel — it alone of everything the designer can show.</summary>
        public Action<string> Show;

        /// <summary>Where it stands when a drag starts — a point, a row of points, whatever it needs. Null: a drag leaves it where it is.</summary>
        public Func<string, object> Hold;

        /// <summary>Puts it where <see cref="Hold"/> found it, moved by the offset (world X and Z).</summary>
        public Action<string, object, Vector2> MoveBy;

        /// <summary>After each step of a drag that moved any of this kind.</summary>
        public Action Moving;

        /// <summary>Once a drag that moved them is let go — rebuild them.</summary>
        public Action<List<string>> Moved;

        /// <summary>
        /// Picked alone and pressed on: its own drag instead of the plain move (a node sliding along
        /// its river). Hands back what carries the drag on — called with each drag and let-go until
        /// it says false — or null to move it the plain way.
        /// </summary>
        public Func<Event, string, Func<Event, bool>> OwnDrag;

        /// <summary>Delete, while the panel shows it.</summary>
        public Action<string> Delete;

        /// <summary>D, while the panel shows it: copies it beside itself and hands back the copy's id.</summary>
        public Func<string, string> Duplicate;

        /// <summary>
        /// What its panel edits — its own record first, then any that hang off it (a node's bridge,
        /// rim node...). With several of this kind picked, a change in the panel goes to them all
        /// (DesignerWindow.GroupEdit.cs). Null: an edit stays on the shown one.
        /// </summary>
        public Func<string, object[]> Data;

        /// <summary>After a panel edit was copied to others of this kind — rebuild those. Null: nothing to rebuild.</summary>
        public Action<List<string>> Edited;
    }

    /// <summary>One tool under the Select button: what it picks, top-most first.</summary>
    protected sealed class SelectVariant
    {
        public string       Label;
        public string       Tooltip;   // finishes "Choose the Select tool: <Label> to ..."
        public string       Hint;      // the line at the foot of the map while it's on
        public SelectKind[] Kinds;

        private Dictionary<string, SelectKind> _byName;
        public SelectKind KindNamed(string name)
        {
            _byName ??= Kinds.Where(k => k != null).GroupBy(k => k.Name).ToDictionary(g => g.Key, g => g.First());
            return name != null && _byName.TryGetValue(name, out var kind) ? kind : null;
        }
    }

    /// <summary>The Select tools under the Select button — the first is plain Select.</summary>
    protected abstract IReadOnlyList<SelectVariant> SelectVariants { get; }

    /// <summary>Which of <see cref="SelectVariants"/> is on, or -1 while another tool is.</summary>
    protected abstract int ActiveSelectVariant { get; }

    /// <summary>Switches to one of <see cref="SelectVariants"/> (always inside OnGUI).</summary>
    protected abstract void UseSelectVariant(int index);

    /// <summary>A click on empty map: the panel lets go of whatever it shows.</summary>
    protected abstract void LetGoOfSelection();

    /// <summary>The plain Select tool's map line, the same in every designer.</summary>
    protected const string SelectHintText =
        "Click to pick — Shift+click to add or take away — drag to move what's picked — " +
        "Alt+drag slides a node — D duplicates — Delete removes";

    // ─────────────────────────────────────────────
    // STATE
    // ─────────────────────────────────────────────

    private const char PickSep = '|';

    // What's picked, as "Kind|id", in the order picked — the designers' shared group picking.
    private readonly PickedGroup       _picked     = new PickedGroup();
    private readonly GroupDrag<object> _pickedDrag = new GroupDrag<object>();
    private Func<Event, bool>          _pickedOwnDrag;

    private int _pendingSelectVariant = -1;
    private int _lastSelectVariant;

    /// <summary>For <see cref="SelectKind.OwnDrag"/>: picked, and no drag at all (Alt on a node that can't slide).</summary>
    protected static readonly Func<Event, bool> NoDrag = _ => false;

    protected static string PickKey(string kind, string id) => kind + PickSep + id;

    /// <summary>A node of a wall or pipe as one id: "wallId#3".</summary>
    protected static string NodeRef(string ownerId, int node) => $"{ownerId}#{node}";

    protected static bool ReadNodeRef(string nodeRef, out string ownerId, out int node)
    {
        ownerId = null; node = -1;
        int at = nodeRef != null ? nodeRef.LastIndexOf('#') : -1;
        if (at <= 0 || !int.TryParse(nodeRef.Substring(at + 1), out node)) return false;
        ownerId = nodeRef.Substring(0, at);
        return true;
    }

    // ─────────────────────────────────────────────
    // WHAT'S PICKED — for the designers' drawing and panels
    // ─────────────────────────────────────────────

    /// <summary>True while a drag started by the Select tool is under way.</summary>
    protected bool IsSelectDragging => _pickedDrag.IsDragging || _pickedOwnDrag != null;

    /// <summary>
    /// True when it's picked. What's picked only counts while one of it is what the panel shows —
    /// anything that shows something else (a list, another tool) lets go of it all.
    /// </summary>
    protected bool IsPicked(string kind, string id)
        => _picked.Count > 0 && id != null && _picked.Contains(PickKey(kind, id)) && PickedStillShown();

    /// <summary>How many things are picked.</summary>
    protected int PickedCount => _picked.Count > 0 && PickedStillShown() ? _picked.Count : 0;

    /// <summary>True when more than one thing is picked.</summary>
    protected bool PickedSeveral => PickedCount > 1;

    /// <summary>The picked ones of one kind, in the order picked.</summary>
    protected List<string> PickedIds(string kind)
    {
        var ids = new List<string>();
        if (_picked.Count == 0 || !PickedStillShown()) return ids;
        string prefix = kind + PickSep;
        foreach (string key in _picked.Ids)
            if (key.StartsWith(prefix, StringComparison.Ordinal)) ids.Add(key.Substring(prefix.Length));
        return ids;
    }

    /// <summary>Picks it alone (the panel isn't told — show it as well).</summary>
    protected void PickAlone(string kind, string id)
    {
        _picked.Clear();
        if (id != null) _picked.Ids.Add(PickKey(kind, id));
    }

    /// <summary>Picks these alone, in this order.</summary>
    protected void SetPicked(string kind, IEnumerable<string> ids)
    {
        _picked.Clear();
        foreach (string id in ids) AddPicked(kind, id);
    }

    protected void AddPicked(string kind, string id)
    {
        if (id == null) return;
        string key = PickKey(kind, id);
        if (!_picked.Contains(key)) _picked.Ids.Add(key);
    }

    protected void Unpick(string kind, string id) => _picked.Ids.Remove(PickKey(kind, id));

    /// <summary>Lets go of everything picked and any drag — on switching tool.</summary>
    protected void ClearPicked()
    {
        _picked.Clear();
        _pickedDrag.End();
        _pickedOwnDrag = null;
    }

    /// <summary>The panel's note while several are picked.</summary>
    protected void DrawPickedNote()
    {
        int count = PickedCount;
        if (count < 2) return;

        string note = $"{count} picked — Shift+click to add or take away, drag any one to move " +
                      "them all. Below is the one picked last.";
        if (GroupOfShown(out var kind, out _, out var ids))
        {
            note += $" A change to it goes to all {ids.Count} {kind.Name}s picked.";
            var mixed = PickedFieldsMixed();
            if (mixed.Count > 0) note += "\nNot the same on them all: " + string.Join(", ", mixed) + ".";
        }
        EditorGUILayout.HelpBox(note, MessageType.None);
    }

    /// <summary>The Select tool on now, or null.</summary>
    protected SelectVariant ActiveSelectTool
    {
        get
        {
            var variants = SelectVariants;
            int v = ActiveSelectVariant;
            return variants != null && v >= 0 && v < variants.Count ? variants[v] : null;
        }
    }

    private SelectKind KindNamed(string name)
    {
        var active = ActiveSelectTool;
        var kind   = active?.KindNamed(name);
        if (kind != null) return kind;
        var variants = SelectVariants;
        if (variants == null) return null;
        foreach (var v in variants)
            if ((kind = v.KindNamed(name)) != null) return kind;
        return null;
    }

    private bool SplitPickKey(string key, out SelectKind kind, out string id)
    {
        kind = null; id = null;
        int at = key != null ? key.IndexOf(PickSep) : -1;
        if (at < 0) return false;
        kind = KindNamed(key.Substring(0, at));
        id   = key.Substring(at + 1);
        return kind != null;
    }

    private bool IsShownKey(string key)
        => SplitPickKey(key, out var kind, out string id) && kind.Shown != null && kind.Shown() == id;

    private bool PickedStillShown()
    {
        for (int i = _picked.Ids.Count - 1; i >= 0; i--)
            if (IsShownKey(_picked.Ids[i])) return true;
        return false;
    }

    private void DropStalePicks()
    {
        if (_picked.Count > 0 && !PickedStillShown()) _picked.Clear();
    }

    // The first kind (top-most) with something shown in the panel, and what.
    private bool ShownPick(SelectVariant tool, out SelectKind kind, out string id)
    {
        kind = null; id = null;
        if (tool == null) return false;
        foreach (var k in tool.Kinds)
        {
            string s = k?.Shown?.Invoke();
            if (s == null) continue;
            kind = k; id = s;
            return true;
        }
        return false;
    }

    // ─────────────────────────────────────────────
    // THE SELECT BUTTON
    // ─────────────────────────────────────────────

    /// <summary>
    /// The Select button, with an arrow beside it for the designer's other Select tools. The button
    /// gives whichever was picked last.
    /// </summary>
    protected void DrawSelectButton()
    {
        var variants = SelectVariants;
        if (variants == null || variants.Count == 0) return;

        if (_pendingSelectVariant >= 0 && Event.current.type == EventType.Layout)
        {
            int pending = _pendingSelectVariant;
            _pendingSelectVariant = -1;
            if (pending < variants.Count) UseSelectVariant(pending);
        }

        int active = ActiveSelectVariant;
        if (active >= 0 && active < variants.Count) _lastSelectVariant = active;
        int shown = Mathf.Clamp(_lastSelectVariant, 0, variants.Count - 1);

        bool on = active >= 0;
        if (GUILayout.Toggle(on, variants[shown].Label, EditorStyles.toolbarButton,
                             GUILayout.Width(shown == 0 ? 54f : 76f), GUILayout.Height(18)) && !on)
            UseSelectVariant(shown);

        if (variants.Count < 2) return;

        string choose = "Choose the Select tool: " + string.Join(", ",
            variants.Select((v, i) => i == 0 ? v.Label : $"{v.Label} to {v.Tooltip}")) + ".";
        var  arrow = new GUIContent("", choose);
        Rect rect  = GUILayoutUtility.GetRect(arrow, EditorStyles.toolbarDropDown, GUILayout.Width(18f));
        if (!EditorGUI.DropdownButton(rect, arrow, FocusType.Passive, EditorStyles.toolbarDropDown)) return;

        var menu = new GenericMenu();
        for (int i = 0; i < variants.Count; i++)
        {
            int index = i;
            menu.AddItem(new GUIContent(variants[i].Label), active == i,
                         () => { _pendingSelectVariant = index; Repaint(); });
        }
        menu.DropDown(rect);
    }

    // ─────────────────────────────────────────────
    // THE MAP
    // ─────────────────────────────────────────────

    /// <summary>The Select tool on the map: picking, dragging, Delete and D.</summary>
    protected void HandleSelectTool(Event e)
    {
        var tool = ActiveSelectTool;
        if (tool == null) return;
        if (HandleSelectDrags(e)) return;
        DropStalePicks();

        if (e.type == EventType.KeyDown && GUIUtility.keyboardControl == 0)
        {
            if (e.keyCode == KeyCode.Delete || e.keyCode == KeyCode.Backspace)
            {
                if (DeleteShownPick(tool)) e.Use();
                return;
            }
            if (e.keyCode == KeyCode.D)
            {
                if (DuplicateShownPick(tool)) e.Use();
                return;
            }
        }

        if (e.type != EventType.MouseDown || e.button != 0) return;

        // What's under the mouse, top-most first.
        SelectKind hit = null;
        string     id  = null;
        foreach (var kind in tool.Kinds)
        {
            if (kind?.Find == null) continue;
            id = kind.Find(e.mousePosition);
            if (id == null) continue;
            hit = kind;
            break;
        }

        if (e.shift)
        {
            if (hit == null) { e.Use(); return; }
            string key = PickKey(hit.Name, id);

            // Something shown on its own (picked in a list, or before this tool) starts the group.
            if (_picked.Count == 0 && ShownPick(tool, out var shownKind, out string shownId))
            {
                string shownKey = PickKey(shownKind.Name, shownId);
                if (shownKey != key) _picked.Ids.Add(shownKey);
            }

            if (!_picked.Toggle(key))
            {
                // Taken away: the panel shows the one picked before it, or nothing.
                if (SplitPickKey(_picked.Last, out var lastKind, out string lastId)) lastKind.Show?.Invoke(lastId);
                else { _picked.Clear(); LetGoOfSelection(); }
                Repaint();
                e.Use();
                return;
            }

            hit.Show?.Invoke(id);
            BeginPickedDrag(e.mousePosition);
            Repaint();
            e.Use();
            return;
        }

        if (hit == null)
        {
            _picked.Clear();
            LetGoOfSelection();
            Repaint();
            e.Use();
            return;
        }

        _picked.Click(PickKey(hit.Name, id));
        hit.Show?.Invoke(id);

        // Alone: it may carry its own drag (sliding along its river, or along its wall).
        if (_picked.Count == 1 && hit.OwnDrag != null)
        {
            var carry = hit.OwnDrag(e, id);
            if (carry != null)
            {
                // It switched tool (a pipe node drops into the Pipes tool) — that tool carries the drag.
                _pickedOwnDrag = ActiveSelectVariant >= 0 ? carry : null;
                Repaint();
                e.Use();
                return;
            }
        }

        BeginPickedDrag(e.mousePosition);
        Repaint();
        e.Use();
    }

    /// <summary>
    /// A drag the Select tool started, carried on and let go. True when it took the event. A
    /// designer whose other tools pick and drag through the core (the Interior Designer's) calls
    /// this ahead of them too.
    /// </summary>
    protected bool HandleSelectDrags(Event e)
    {
        if (_pickedOwnDrag != null)
        {
            if (e.type == EventType.MouseDrag || e.type == EventType.MouseUp)
            {
                bool goingOn = _pickedOwnDrag(e);
                if (!goingOn || e.type == EventType.MouseUp) _pickedOwnDrag = null;
                return true;
            }
            if (e.type == EventType.MouseDown) _pickedOwnDrag = null;   // let go where we never heard it
            else return true;
        }

        if (!_pickedDrag.IsDragging) return false;

        switch (e.type)
        {
            case EventType.MouseDrag:
                DragPicked(e.mousePosition);
                e.Use();
                return true;
            case EventType.MouseUp:
                EndPickedDrag();
                e.Use();
                return true;
            case EventType.MouseDown:
                EndPickedDrag();
                return false;
            default:
                return true;
        }
    }

    /// <summary>Notes where everything picked starts, so a drag moves it all by one offset.</summary>
    protected void BeginPickedDrag(Vector2 mouse)
    {
        _pickedDrag.Begin(CanvasToWorld2D(mouse));
        foreach (string key in _picked.Ids)
        {
            if (!SplitPickKey(key, out var kind, out string id) || kind.Hold == null || kind.MoveBy == null) continue;
            object start = kind.Hold(id);
            if (start != null) _pickedDrag.Add(key, start);
        }
        _pickedDrag.Ready();
    }

    private void DragPicked(Vector2 mouse)
    {
        Vector2 offset  = _pickedDrag.Offset(CanvasToWorld2D(mouse), DesignData, PickedUndoName());
        var     touched = new List<SelectKind>();
        foreach (string key in _pickedDrag.Keys.ToList())
        {
            if (!_pickedDrag.TryGetStart(key, out object start) || !SplitPickKey(key, out var kind, out string id)) continue;
            kind.MoveBy(id, start, offset);
            if (!touched.Contains(kind)) touched.Add(kind);
        }
        foreach (var kind in touched) kind.Moving?.Invoke();
        MarkDirty();
        Repaint();
    }

    private void EndPickedDrag()
    {
        var moved = _pickedDrag.Moved ? _pickedDrag.Keys.ToList() : null;
        _pickedDrag.End();
        if (moved == null) return;

        var byKind = new Dictionary<SelectKind, List<string>>();
        foreach (string key in moved)
        {
            if (!SplitPickKey(key, out var kind, out string id) || kind.Moved == null) continue;
            if (!byKind.TryGetValue(kind, out var ids)) byKind[kind] = ids = new List<string>();
            ids.Add(id);
        }
        foreach (var pair in byKind)
        {
            try { pair.Key.Moved(pair.Value); }
            catch (Exception ex) { Debug.LogException(ex); }
        }
        Repaint();
    }

    private string PickedUndoName()
    {
        string first = null;
        foreach (string key in _pickedDrag.Keys)
        {
            string name = key.Substring(0, Mathf.Max(0, key.IndexOf(PickSep)));
            if (first == null) first = name;
            else if (name != first) return "Move Selection";
        }
        return _pickedDrag.Count > 1 ? $"Move {first}s" : $"Move {first}";
    }

    /// <summary>
    /// Delete: removes the one the panel shows — the top-most kind with something shown decides,
    /// and nothing happens when that kind can't be deleted. True when something went. Plain
    /// Select's kinds when <paramref name="tool"/> is null (for a designer's other tools).
    /// </summary>
    protected bool DeleteShownPick(SelectVariant tool = null)
    {
        tool ??= SelectVariants?.FirstOrDefault();
        if (!ShownPick(tool, out var kind, out string id) || kind.Delete == null) return false;
        Unpick(kind.Name, id);
        kind.Delete(id);
        Repaint();
        return true;
    }

    /// <summary>D: copies the one the panel shows, beside itself, and picks the copy. True when it did.</summary>
    protected bool DuplicateShownPick(SelectVariant tool = null)
    {
        tool ??= SelectVariants?.FirstOrDefault();
        if (!ShownPick(tool, out var kind, out string id) || kind.Duplicate == null) return false;
        string copy = kind.Duplicate(id);
        if (copy == null) return false;
        kind.Show?.Invoke(copy);
        PickAlone(kind.Name, copy);
        Repaint();
        return true;
    }

    // ─────────────────────────────────────────────
    // THE CORE'S OWN KINDS — walls and pipes, the same in every designer
    // ─────────────────────────────────────────────

    protected const string WallNodeKind = "Wall Node";
    protected const string WallKind     = "Wall";
    protected const string PipeNodeKind = "Pipe Node";
    protected const string PipeKind     = "Pipe";

    /// <summary>
    /// A wall's node: drags with everything picked, or alone as the wall tool drags it (Alt+drag
    /// slides it along the wall). Delete removes the node. <paramref name="letGoOfOthers"/> drops
    /// whatever else of the designer's the panel could be showing.
    /// </summary>
    protected SelectKind WallNodeSelectKind(Action letGoOfOthers = null) => new SelectKind(WallNodeKind)
    {
        Find  = m => FindWallNodeAtCanvas(m, out string w, out int n) ? NodeRef(w, n) : null,
        Shown = () => _selectedWallId != null && _selectedWallNode >= 0 ? NodeRef(_selectedWallId, _selectedWallNode) : null,
        Show  = id =>
        {
            if (!ReadNodeRef(id, out string w, out int n)) return;
            letGoOfOthers?.Invoke();
            SelectPipe(null, -1, -1);
            SelectWall(w, n);
        },
        Hold   = id => WallNodeOf(id) is { } node ? (object)node.positionXZ : null,
        MoveBy = (id, start, offset) => { if (WallNodeOf(id) is { } node) node.positionXZ = (Vector2)start + offset; },
        Moved  = ids =>
        {
            foreach (string wallId in ids.Select(i => ReadNodeRef(i, out string w, out _) ? w : null).Distinct())
                if (wallId != null) RebuildWall(WallById(wallId));
        },
        Data   = id => WallNodeOf(id) is { } node ? new object[] { node } : null,
        Edited = ids =>
        {
            foreach (string wallId in ids.Select(i => ReadNodeRef(i, out string w, out _) ? w : null).Distinct())
                if (wallId != null) RebuildWall(WallById(wallId));
        },
        OwnDrag = (e, id) =>
        {
            var wall = SelectedWall;
            if (wall == null || _selectedWallNode < 0 || _selectedWallNode >= wall.nodes.Count) return null;
            _wallDragOffset = e.mousePosition - WorldToCanvas(WallNodeWorldFlat(wall.nodes[_selectedWallNode]));
            BeginWallNodeSlide(e, wall, _selectedWallNode);   // Alt+drag slides it along the wall
            _isDraggingWall = true;
            _wallNodeMoved  = false;
            return ev => { HandleWallNodeDrag(ev); return _isDraggingWall; };
        },
        Delete = id =>
        {
            DeleteSelectedWallPart();
            SelectWall(SelectedWall != null ? _selectedWallId : null, -1);
        },
    };

    /// <summary>A whole wall, picked by its line. Shows its panel; Delete removes it.</summary>
    protected SelectKind WallSelectKind(Action letGoOfOthers = null) => new SelectKind(WallKind)
    {
        Find  = m => FindWallAtCanvas(m, out string w) ? w : null,
        Shown = () => _selectedWallId != null && _selectedWallNode < 0 ? _selectedWallId : null,
        Show  = id =>
        {
            letGoOfOthers?.Invoke();
            SelectPipe(null, -1, -1);
            SelectWall(id, -1);
        },
        Data   = id => WallById(id) is { } wall ? new object[] { wall } : null,
        Edited = ids => { foreach (string id in ids) RebuildWall(WallById(id)); },
        Delete = id =>
        {
            DeleteSelectedWallPart();
            SelectWall(null, -1);
        },
    };

    /// <summary>
    /// A pipe's node: drags with everything picked; picked alone it drops into the Pipes tool, so
    /// its tools (supports, drawing) are to hand, and the drag carries on there. Delete removes it.
    /// </summary>
    protected SelectKind PipeNodeSelectKind(Action letGoOfOthers = null) => new SelectKind(PipeNodeKind)
    {
        Find  = m => FindPipeNodeAtCanvas(m, out string p, out int n) ? NodeRef(p, n) : null,
        Shown = () => _selectedPipeId != null && _selectedPipeNode >= 0 && _selectedPipeSupport < 0
                    ? NodeRef(_selectedPipeId, _selectedPipeNode) : null,
        Show  = id =>
        {
            if (!ReadNodeRef(id, out string p, out int n)) return;
            letGoOfOthers?.Invoke();
            SelectWall(null, -1);
            SelectPipe(p, n, -1);
        },
        Hold   = id => PipeNodeOf(id) is { } node ? (object)node.positionXZ : null,
        MoveBy = (id, start, offset) => { if (PipeNodeOf(id) is { } node) node.positionXZ = (Vector2)start + offset; },
        Moved  = ids =>
        {
            foreach (string pipeId in ids.Select(i => ReadNodeRef(i, out string p, out _) ? p : null).Distinct())
                if (pipeId != null) RebuildPipe(PipeById(pipeId));
        },
        Data   = id => PipeNodeOf(id) is { } node ? new object[] { node } : null,
        Edited = ids =>
        {
            foreach (string pipeId in ids.Select(i => ReadNodeRef(i, out string p, out _) ? p : null).Distinct())
                if (pipeId != null) RebuildPipe(PipeById(pipeId));
        },
        OwnDrag = (e, id) =>
        {
            UsePipeTool();
            var pipe = SelectedPipe;
            if (pipe == null || _selectedPipeNode < 0 || _selectedPipeNode >= pipe.nodes.Count) return NoDrag;
            _pipeDragOffset = e.mousePosition - WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[_selectedPipeNode]));
            _isDraggingPipe = true;
            _pipeNodeMoved  = false;
            return NoDrag;   // the Pipes tool carries it on
        },
        Delete = id =>
        {
            DeleteSelectedPipePart();
            SelectPipe(SelectedPipe != null ? _selectedPipeId : null, -1, -1);
        },
    };

    /// <summary>
    /// A whole pipe, picked by its line or a node. <paramref name="movable"/>: a drag moves it by all
    /// its nodes (Pipe Select); otherwise it's only shown (plain Select). Delete removes it.
    /// </summary>
    protected SelectKind PipeSelectKind(bool movable, Action letGoOfOthers = null) => new SelectKind(PipeKind)
    {
        Find = m => FindPipeAtCanvas(m, out string p, out _, out _) ? p
                  : FindPipeNodeAtCanvas(m, out p, out _)            ? p : null,
        Shown = () => _selectedPipeId != null && _selectedPipeNode < 0 && _selectedPipeSupport < 0 ? _selectedPipeId : null,
        Show  = id =>
        {
            letGoOfOthers?.Invoke();
            SelectWall(null, -1);
            SelectPipe(id, -1, -1);
        },
        Hold = !movable ? null : (Func<string, object>)(id =>
        {
            var pipe = PipeById(id);
            return pipe?.nodes.Select(n => n.positionXZ).ToArray();
        }),
        MoveBy = !movable ? null : (Action<string, object, Vector2>)((id, start, offset) =>
        {
            var pipe = PipeById(id);
            var from = (Vector2[])start;
            if (pipe == null) return;
            for (int i = 0; i < pipe.nodes.Count && i < from.Length; i++) pipe.nodes[i].positionXZ = from[i] + offset;
        }),
        Moved = !movable ? null : (Action<List<string>>)(ids => { foreach (string id in ids) RebuildPipe(PipeById(id)); }),
        Data   = id => PipeById(id) is { } pipe ? new object[] { pipe } : null,
        Edited = ids => { foreach (string id in ids) RebuildPipe(PipeById(id)); },
        Delete = id =>
        {
            DeleteSelectedPipePart();
            SelectPipe(null, -1, -1);
        },
    };

    /// <summary>Pipe Select — the same in every designer that has pipes.</summary>
    protected SelectVariant PipeSelectVariant(Action letGoOfOthers = null) => new SelectVariant
    {
        Label   = "Pipe Select",
        Tooltip = "pick and move whole pipes",
        Hint    = "Click a pipe to select it — Shift+click to add or remove pipes — drag to move the selected pipes together — Delete removes",
        Kinds   = new[] { PipeSelectKind(true, letGoOfOthers) },
    };

    /// <summary>The left panel while Pipe Select is on — just the picked pipes.</summary>
    protected void DrawPipeSelectList()
    {
        var picked = PickedIds(PipeKind);
        var pipes  = DesignerPipes;

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField($"Selected Pipes ({picked.Count})", EditorStyles.boldLabel);

        if (picked.Count == 0 || pipes == null)
        {
            EditorGUILayout.LabelField("None — click a pipe on the canvas.", EditorStyles.miniLabel);
            return;
        }

        foreach (string pipeId in picked)
        {
            int index = pipes.FindIndex(p => p != null && p.pipeId == pipeId);
            if (index < 0) continue;
            var pipe = pipes[index];
            EditorGUILayout.LabelField($"Pipe {index + 1}  —  {pipe.nodes.Count} nodes, {pipe.supports.Count} supports");
        }
    }

    private LevelSelectDesignerData.WallNode WallNodeOf(string nodeRef)
    {
        if (!ReadNodeRef(nodeRef, out string w, out int n)) return null;
        var wall = WallById(w);
        return wall != null && n >= 0 && n < wall.nodes.Count ? wall.nodes[n] : null;
    }

    private LevelSelectDesignerData.PipeNode PipeNodeOf(string nodeRef)
    {
        if (!ReadNodeRef(nodeRef, out string p, out int n)) return null;
        var pipe = PipeById(p);
        return pipe != null && n >= 0 && n < pipe.nodes.Count ? pipe.nodes[n] : null;
    }
}

#endif
