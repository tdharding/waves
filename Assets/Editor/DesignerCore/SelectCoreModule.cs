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
///   drag empty map ... a box: let go, every node and piece inside it is picked (whole walls, pipes
///                      and rivers aren't — their nodes are). Shift+drag adds them to what's picked
///   click again ...... in the same place, with one thing picked: picks the next node or piece
///                      under it, round and round through the pile (a whole wall, pipe or river
///                      is passed over — its own nodes lie on it). Pressing and dragging there
///                      moves the one picked, as before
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
public abstract partial class DesignerCore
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

        /// <summary>
        /// Every one of this kind under the mouse, top-most first (the first is the one
        /// <see cref="Find"/> gives) — so clicking again in place steps through a pile of them.
        /// Null: only <see cref="Find"/>'s one.
        /// </summary>
        public Func<Vector2, IEnumerable<string>> FindAll;

        /// <summary>
        /// Every one of this kind there is — for a box dragged on empty map, which picks those whose
        /// spot (<see cref="At"/>, else <see cref="Hold"/>) lands inside it. Only one a drag moves is
        /// boxed (a lead-in, whose Hold is null, stays with its owner). Null: a box never picks it.
        /// </summary>
        public Func<IEnumerable<string>> All;

        /// <summary>
        /// A whole wall, pipe or river, picked by its line. Clicking through a pile passes over it:
        /// its own nodes lie on it, so it would sit under every one of them.
        /// </summary>
        public bool ByLine;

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

        /// <summary>
        /// How far (map pixels) the mouse must go from where it was pressed before a drag moves it —
        /// so a click picks it without nudging it. 0: it follows the mouse straight away.
        /// </summary>
        public float DragDeadZone;

        /// <summary>Delete, while the panel shows it.</summary>
        public Action<string> Delete;

        /// <summary>D, while the panel shows it: copies it beside itself and hands back the copy's id.</summary>
        public Func<string, string> Duplicate;

        /// <summary>
        /// What its panel edits — its own record first, then any that hang off it (a node's bridge,
        /// rim node...). With several of this kind picked, a change in the panel goes to them all
        /// (GroupEditCoreModule.cs). Null: an edit stays on the shown one.
        /// </summary>
        public Func<string, object[]> Data;

        /// <summary>After a panel edit was copied to others of this kind — rebuild those. Null: nothing to rebuild.</summary>
        public Action<List<string>> Edited;

        /// <summary>
        /// Where it is in the world, for the map's ◎ Show in Scene button. Null: worked out from
        /// <see cref="Hold"/> when that is a point (or a row of points), at the water's height.
        /// </summary>
        public Func<string, Vector3?> At;

        /// <summary>
        /// Its generated objects in the scene, for the Designer Overlay's white line round what is
        /// picked (FeatureOverlayCoreModule.cs). Null, or nothing found (not generated yet): no line.
        /// </summary>
        public Func<string, IEnumerable<GameObject>> Objects;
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
        "Click to pick — click again in place for the one beneath — Shift+click to add or take away — " +
        "drag on empty map to box-pick (Shift adds) — drag to move what's picked — " +
        "Alt+drag slides a node — D duplicates — Delete removes — Esc lets go";

    // ─────────────────────────────────────────────
    // STATE
    // ─────────────────────────────────────────────

    private const char PickSep = '|';

    // What's picked, as "Kind|id", in the order picked — the designers' shared group picking.
    private readonly PickedGroup       _picked     = new PickedGroup();
    private readonly GroupDrag<object> _pickedDrag = new GroupDrag<object>();
    private Func<Event, bool>          _pickedOwnDrag;

    // The press that started the drag, held until the mouse passes the pressed kind's DragDeadZone.
    private Vector2 _pressAt;
    private float   _pressDeadZone;
    private bool    _pressHeld;

    private void NotePress(SelectKind kind, Vector2 mouse)
    {
        _pressAt       = mouse;
        _pressDeadZone = kind?.DragDeadZone ?? 0f;
        _pressHeld     = _pressDeadZone > 0f;
    }

    // ── Clicking through a pile ──
    // How far (map pixels) a click may land from the last one and still be in the same place.
    private const float ClickThroughPixels = 5f;
    private Vector2? _lastClickAt;   // where the last plain click on something landed

    // A click again in place on the one picked, held until it's let go (the next in the pile is
    // picked) or dragged (the one picked moves, as any press on it would).
    private bool       _throughHeld;
    private Vector2    _throughAt;
    private SelectKind _throughKind;
    private string     _throughId;

    // The pile, in the order it was first met — kept while clicks stay in place, so each click
    // steps on to the next round the same ring (no favouring the nearest, the top or a kind).
    // Null once a click lands elsewhere, a drag moves something, or what's picked is let go.
    private List<(SelectKind kind, string id)> _throughPile;

    // ── A box dragged on empty map ──
    // How far (map pixels) the mouse must go from the press before it's a box, not a click.
    private const float BoxStartPixels = 4f;
    private bool    _boxHeld;   // pressed on empty map: a box once dragged, a plain click if not
    private bool    _boxAdds;   // Shift was held at the press: the box adds to what's picked
    private Vector2 _boxFrom;
    private Vector2 _boxTo;

    private bool BoxDragged => Mathf.Abs(_boxTo.x - _boxFrom.x) > BoxStartPixels ||
                               Mathf.Abs(_boxTo.y - _boxFrom.y) > BoxStartPixels;

    private Rect BoxRect => Rect.MinMaxRect(Mathf.Min(_boxFrom.x, _boxTo.x), Mathf.Min(_boxFrom.y, _boxTo.y),
                                            Mathf.Max(_boxFrom.x, _boxTo.x), Mathf.Max(_boxFrom.y, _boxTo.y));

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
    protected bool IsSelectDragging => _pickedDrag.IsDragging || _pickedOwnDrag != null || _boxHeld;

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

    /// <summary>
    /// While a Select drag is under way: where each one of this kind it moves started (its Hold) — so
    /// a designer's own following (a pin, a clamp) can leave those alone. Empty when nothing is dragged.
    /// </summary>
    protected IEnumerable<object> SelectDragStarts(string kind)
    {
        if (!_pickedDrag.IsDragging) yield break;
        string prefix = kind + PickSep;
        foreach (string key in _pickedDrag.Keys)
            if (key.StartsWith(prefix, StringComparison.Ordinal) && _pickedDrag.TryGetStart(key, out object start))
                yield return start;
    }

    /// <summary>
    /// The scene objects of everything picked and of the one the panel shows (the active Select
    /// tool's kinds, else plain Select's) — for the Designer Overlay's white line.
    /// </summary>
    private void CollectPickedObjects(List<GameObject> into)
    {
        var variants = SelectVariants;
        var tool     = ActiveSelectTool ?? (variants != null && variants.Count > 0 ? variants[0] : null);

        var keys = new List<string>();
        if (_picked.Count > 0 && PickedStillShown()) keys.AddRange(_picked.Ids);
        if (ShownPick(tool, out var shownKind, out string shownId)) keys.Add(PickKey(shownKind.Name, shownId));

        foreach (string key in keys)
        {
            if (!SplitPickKey(key, out var kind, out string id) || kind.Objects == null) continue;
            var found = kind.Objects(id);
            if (found == null) continue;
            foreach (var go in found)
                if (go != null && !into.Contains(go)) into.Add(go);
        }
    }

    // A wall's or a pipe's generated object, for the white line round it.
    private static IEnumerable<GameObject> WallObjects(string wallId)
    {
        foreach (var record in FindObjectsByType<WallMesh>())
            if (record != null && record.wallId == wallId) yield return record.gameObject;
    }

    private static IEnumerable<GameObject> PipeObjects(string pipeId)
    {
        foreach (var record in FindObjectsByType<PipeMesh>())
            if (record != null && record.pipeId == pipeId) yield return record.gameObject;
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
        if (_picked.Count > 0) SelectUndoDbgNote("ClearPicked");
        _picked.Clear();
        _pickedDrag.End();
        _pickedOwnDrag = null;
        _lastClickAt   = null;
        _throughHeld   = false;
        _throughPile   = null;
        _boxHeld       = false;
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
        if (_picked.Count > 0 && !PickedStillShown()) { SelectUndoDbgNote("DropStalePicks"); _picked.Clear(); }
    }

    // ── [SelectUndoDbg] TEMPORARY: what lets go of the selection around an Undo. Remove once found. ──
    private string _selDbgLast = "";
    private double _selDbgUndoAt = -1;

    private bool SelectUndoDbgWindow
    {
        get
        {
            var ev = Event.current;
            bool keyish = ev != null && (ev.type == EventType.KeyDown || ev.type == EventType.ValidateCommand ||
                                         ev.type == EventType.ExecuteCommand);
            return keyish || (_selDbgUndoAt >= 0 && EditorApplication.timeSinceStartup - _selDbgUndoAt < 3.0);
        }
    }

    private string SelectUndoDbgSignature()
    {
        var parts = new List<string>();
        try
        {
            var tool = SelectVariants != null && SelectVariants.Count > 0 ? SelectVariants[0] : null;
            if (tool != null)
                foreach (var k in tool.Kinds)
                {
                    string id = k?.Shown?.Invoke();
                    if (id != null) parts.Add(k.Name + "=" + id);
                }
        }
        catch (Exception ex) { parts.Add("(shown threw " + ex.GetType().Name + ")"); }
        parts.Add("picked[" + string.Join(",", _picked.Ids) + "]");
        return string.Join(" ", parts);
    }

    /// <summary>[SelectUndoDbg] Once per GUI pass: logs a selection change near an Undo, and Ctrl/Cmd keys reaching the window.</summary>
    protected void SelectUndoDbgTick()
    {
        var ev = Event.current;
        if (ev != null && (ev.type == EventType.KeyDown && (ev.control || ev.command) ||
                           ev.type == EventType.ValidateCommand || ev.type == EventType.ExecuteCommand))
            Debug.Log($"[SelectUndoDbg] {GetType().Name}: event {ev.type} key {ev.keyCode} command '{ev.commandName}' " +
                      $"keyboardControl {GUIUtility.keyboardControl} — selection '{SelectUndoDbgSignature()}'");

        string now = SelectUndoDbgSignature();
        if (now == _selDbgLast) return;
        if (SelectUndoDbgWindow)
            Debug.Log($"[SelectUndoDbg] {GetType().Name}: selection changed " +
                      $"{(EditorApplication.timeSinceStartup - _selDbgUndoAt) * 1000:0} ms after undo, event {ev?.type}: " +
                      $"'{_selDbgLast}' → '{now}'");
        _selDbgLast = now;
    }

    /// <summary>[SelectUndoDbg] From each designer's undo/redo callback.</summary>
    protected void SelectUndoDbgOnUndo()
    {
        _selDbgUndoAt = EditorApplication.timeSinceStartup;
        Debug.Log($"[SelectUndoDbg] {GetType().Name}: undo/redo performed — last GUI pass: '{_selDbgLast}', " +
                  $"right now: '{SelectUndoDbgSignature()}'\n{Environment.StackTrace}");
    }

    /// <summary>[SelectUndoDbg] Something is letting go of the selection: logged with who, near an Undo or on a key.</summary>
    protected void SelectUndoDbgNote(string what)
    {
        if (!SelectUndoDbgWindow) return;
        Debug.Log($"[SelectUndoDbg] {GetType().Name}: {what} — selection '{SelectUndoDbgSignature()}'\n{Environment.StackTrace}");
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

        // A pick from the ▾ menu is switched to in DrawFrame (ApplyPendingSelectVariant), in the
        // designer's own pass, so it lands while the bar floats in its own window too.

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

    /// <summary>The Select tool picked from the ▾ menu, switched to on a Layout pass (DrawFrame).</summary>
    void ApplyPendingSelectVariant()
    {
        if (_pendingSelectVariant < 0) return;
        int pending = _pendingSelectVariant;
        _pendingSelectVariant = -1;
        var variants = SelectVariants;
        if (variants != null && pending < variants.Count) UseSelectVariant(pending);
    }

    // ─────────────────────────────────────────────
    // THE MAP
    // ─────────────────────────────────────────────

    /// <summary>The Select tool on the map: picking, dragging, Delete and D.</summary>
    protected void HandleSelectTool(Event e)
    {
        var tool = ActiveSelectTool;
        if (tool == null) return;
        if (_throughHeld && HandleClickThrough(e, tool)) return;
        if (_boxHeld && HandleSelectBox(e, tool)) return;
        if (HandleSelectDrags(e)) return;
        DropStalePicks();

        // Right-click any node path: its menu (NodeMenuCoreModule.cs).
        if (HandleNodeMenu(e, NodeMenuPaths.All)) return;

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
            // Esc lets go of everything picked, the same as a click on empty map.
            if (e.keyCode == KeyCode.Escape)
            {
                if (_picked.Count > 0 || ShownPick(tool, out _, out _))
                {
                    SelectUndoDbgNote("Esc");
                    ClearPicked();
                    LetGoOfSelection();
                    Repaint();
                    e.Use();
                }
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

        // Pressed on empty map: a box if it's dragged (Shift: adding to what's picked), a plain click if not.
        if (hit == null && CanBox(tool))
        {
            _lastClickAt = null;
            _boxHeld     = true;
            _boxAdds     = e.shift;
            _boxFrom     = _boxTo = e.mousePosition;
            e.Use();
            return;
        }

        if (e.shift)
        {
            _lastClickAt = null;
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
            NotePress(hit, e.mousePosition);
            BeginPickedDrag(e.mousePosition);
            Repaint();
            e.Use();
            return;
        }

        if (hit == null)
        {
            _lastClickAt = null;
            _picked.Clear();
            LetGoOfSelection();
            Repaint();
            e.Use();
            return;
        }

        // Clicked again in place with one thing picked, and more under it: the press is held —
        // let go, the next node or piece in the pile is picked; dragged, the one picked moves.
        bool inPlace = _lastClickAt.HasValue &&
                       (e.mousePosition - _lastClickAt.Value).sqrMagnitude <= ClickThroughPixels * ClickThroughPixels;
        _lastClickAt = e.mousePosition;
        if (!inPlace) _throughPile = null;
        if (inPlace && PickedCount == 1 && SplitPickKey(_picked.Last, out var pickedKind, out string pickedId))
        {
            var pile = PileUnder(tool, e.mousePosition);
            if (pile.Count > 1 && pile.Exists(p => p.kind == pickedKind && p.id == pickedId))
            {
                _throughHeld = true;
                _throughAt   = e.mousePosition;
                _throughKind = pickedKind;
                _throughId   = pickedId;
                e.Use();
                return;
            }
        }

        PressOn(e, hit, id);
    }

    // A plain press on something: picks it (what's picked stays picked when it's one of them),
    // shows it, and starts its drag.
    private void PressOn(Event e, SelectKind hit, string id)
    {
        _picked.Click(PickKey(hit.Name, id));
        hit.Show?.Invoke(id);
        NotePress(hit, e.mousePosition);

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

    // The held click again in place. Let go: the next in the pile is picked, round to the first
    // after the last — the pile's order is the one it had at the first click in place, so every
    // one gets its turn. Dragged: the one picked is pressed on where the click was, and moves. What
    // is under the mouse is looked at afresh each time, so nothing deleted or undone meanwhile is
    // picked, and anything new under it joins the end of the ring.
    private bool HandleClickThrough(Event e, SelectVariant tool)
    {
        switch (e.type)
        {
            case EventType.MouseUp when e.button == 0:
            {
                _throughHeld = false;
                var under = PileUnder(tool, _throughAt);
                var pile  = _throughPile == null
                    ? under
                    : _throughPile.Where(p => under.Contains(p))
                                  .Concat(under.Where(p => !_throughPile.Contains(p)))
                                  .ToList();
                _throughPile = pile;
                int at   = pile.FindIndex(p => p.kind == _throughKind && p.id == _throughId);
                if (at >= 0 && pile.Count > 1)
                {
                    var (kind, id) = pile[(at + 1) % pile.Count];
                    PickAlone(kind.Name, id);
                    kind.Show?.Invoke(id);
                    Repaint();
                }
                e.Use();
                return true;
            }
            case EventType.MouseDrag when e.button == 0:
            {
                if ((e.mousePosition - _throughAt).sqrMagnitude <= ClickThroughPixels * ClickThroughPixels)
                {
                    e.Use();
                    return true;
                }
                _throughHeld = false;
                _throughPile = null;   // it moves: the pile under the next click is a new one
                if (PileUnder(tool, _throughAt).Exists(p => p.kind == _throughKind && p.id == _throughId))
                {
                    var press = new Event(e) { type = EventType.MouseDown, mousePosition = _throughAt };
                    PressOn(press, _throughKind, _throughId);
                    HandleSelectDrags(e);   // and this step of the drag, as if it had been pressed then
                }
                if (e.type != EventType.Used) e.Use();
                return true;
            }
            case EventType.MouseDown:
                _throughHeld = false;   // let go where we never heard it
                return false;
            default:
                return false;
        }
    }

    // ── The box ──

    // A kind a box picks: one a drag moves, and not a whole wall, pipe or river (its nodes are boxed).
    private static bool Boxable(SelectKind kind)
        => kind != null && !kind.ByLine && kind.All != null && kind.Hold != null && kind.MoveBy != null;

    private static bool CanBox(SelectVariant tool) => tool.Kinds.Any(Boxable);

    // The press on empty map, held. Dragged: the box follows the mouse. Let go: a box picks what's
    // inside it; a press that never became one is a plain click on empty map.
    private bool HandleSelectBox(Event e, SelectVariant tool)
    {
        switch (e.type)
        {
            case EventType.MouseDrag when e.button == 0:
                _boxTo = e.mousePosition;
                Repaint();
                e.Use();
                return true;
            case EventType.MouseUp when e.button == 0:
            {
                _boxHeld = false;
                _boxTo   = e.mousePosition;
                if (BoxDragged) PickInBox(tool, BoxRect, _boxAdds);
                else if (!_boxAdds)
                {
                    // A plain click on empty map lets go of everything; Shift+click there does nothing.
                    _picked.Clear();
                    LetGoOfSelection();
                }
                Repaint();
                e.Use();
                return true;
            }
            case EventType.KeyDown when e.keyCode == KeyCode.Escape:
                _boxHeld = false;   // Esc drops the box, picking nothing
                Repaint();
                e.Use();
                return true;
            case EventType.MouseDown:
                _boxHeld = false;   // let go where we never heard it
                return false;
            default:
                return false;
        }
    }

    // Picks every node and piece whose spot is inside the box (map coordinates) — alone, or added to
    // what's picked. The panel keeps showing what it showed when that's still picked; otherwise it
    // shows the last one boxed, so the group counts.
    private void PickInBox(SelectVariant tool, Rect box, bool adds)
    {
        var inBox = new List<(SelectKind kind, string id)>();
        foreach (var kind in tool.Kinds)
        {
            if (!Boxable(kind)) continue;
            List<string> ids;
            try { ids = kind.All()?.ToList(); }
            catch (Exception ex) { Debug.LogException(ex); continue; }
            if (ids == null) continue;

            foreach (string id in ids)
            {
                if (id == null || kind.Hold(id) == null) continue;   // placed by its owner — it goes with it
                Vector3? at = kind.At != null ? kind.At(id) : AtFromHold(kind, id);
                if (at.HasValue && box.Contains(WorldToCanvas(at.Value))) inBox.Add((kind, id));
            }
        }

        if (!adds)
        {
            _picked.Clear();
            if (inBox.Count == 0) { LetGoOfSelection(); return; }
        }
        else if (_picked.Count == 0 && ShownPick(tool, out var shownKind, out string shownId))
            _picked.Ids.Add(PickKey(shownKind.Name, shownId));   // something shown on its own starts the group

        foreach (var (kind, id) in inBox) AddPicked(kind.Name, id);

        if (!PickedStillShown() && inBox.Count > 0)
        {
            var (lastKind, lastId) = inBox[inBox.Count - 1];
            lastKind.Show?.Invoke(lastId);
        }

        Debug.Log($"[SelectBox] {GetType().Name}: {(adds ? "added" : "picked")} {inBox.Count} — " +
                  string.Join(", ", inBox.GroupBy(p => p.kind.Name).Select(g => $"{g.Count()} {g.Key}")) +
                  $" — {_picked.Count} picked now");
    }

    /// <summary>The box being dragged on empty map — call after the map is drawn, as the ◎ is.</summary>
    protected void DrawSelectBox()
    {
        if (!_boxHeld || !BoxDragged || Event.current.type != EventType.Repaint) return;

        Rect box = BoxRect;
        box = Rect.MinMaxRect(Mathf.Max(box.xMin, _canvasRect.xMin), Mathf.Max(box.yMin, _canvasRect.yMin),
                              Mathf.Min(box.xMax, _canvasRect.xMax), Mathf.Min(box.yMax, _canvasRect.yMax));
        if (box.width <= 0f || box.height <= 0f) return;

        var fill = new Color(1f, 1f, 1f, 0.08f);
        var edge = new Color(1f, 1f, 1f, 0.75f);
        EditorGUI.DrawRect(box, fill);
        EditorGUI.DrawRect(new Rect(box.xMin,        box.yMin,        box.width, 1f), edge);
        EditorGUI.DrawRect(new Rect(box.xMin,        box.yMax - 1f,   box.width, 1f), edge);
        EditorGUI.DrawRect(new Rect(box.xMin,        box.yMin,        1f, box.height), edge);
        EditorGUI.DrawRect(new Rect(box.xMax - 1f,   box.yMin,        1f, box.height), edge);
    }

    // Every node and piece under the mouse, top-most first — what clicking again in place steps
    // through. Whole walls, pipes and rivers aren't in it: their own nodes lie on them.
    private List<(SelectKind kind, string id)> PileUnder(SelectVariant tool, Vector2 mouse)
    {
        var pile = new List<(SelectKind kind, string id)>();
        foreach (var kind in tool.Kinds)
        {
            if (kind == null || kind.ByLine) continue;
            IEnumerable<string> ids = kind.FindAll != null ? kind.FindAll(mouse)
                                    : kind.Find    != null ? new[] { kind.Find(mouse) } : null;
            if (ids == null) continue;
            foreach (string id in ids)
                if (id != null && !pile.Exists(p => p.kind == kind && p.id == id)) pile.Add((kind, id));
        }
        return pile;
    }

    /// <summary>
    /// For a kind's <see cref="SelectKind.FindAll"/>: ids by how near they are, nearest first. On a
    /// tie the one met first comes first — or the one met last, with <paramref name="lastOnTie"/>.
    /// </summary>
    protected static List<string> NearestFirst(List<(float distance, string id)> hits, bool lastOnTie = false)
    {
        IEnumerable<(float distance, string id)> order = lastOnTie ? Enumerable.Reverse(hits) : hits;
        return order.OrderBy(h => h.distance).Select(h => h.id).ToList();   // OrderBy keeps ties in order
    }

    /// <summary>
    /// A drag the Select tool started, carried on and let go. True when it took the event. A
    /// designer whose other tools pick and drag through the core (the Interior Designer's) calls
    /// this ahead of them too.
    /// </summary>
    protected bool HandleSelectDrags(Event e)
    {
        // A press on something with a dead zone: small wobbles while clicking don't move it.
        if (_pressHeld && e.type == EventType.MouseDrag && (_pickedOwnDrag != null || _pickedDrag.IsDragging))
        {
            if ((e.mousePosition - _pressAt).sqrMagnitude < _pressDeadZone * _pressDeadZone)
            {
                e.Use();
                return true;
            }
            _pressHeld = false;
        }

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
    // SHOW IN SCENE — the ◎ in the map's top-left corner
    // ─────────────────────────────────────────────

    // While the panel shows something picked, a ◎ in the map's corner turns the Scene view to look
    // at it — the same as a river node's own ◎ (HelpersCoreModule.cs). Each designer calls
    // HandleShowInSceneButton before its map reads the mouse, and DrawShowInSceneButton once the
    // map is drawn, so the button sits on top and its click never reaches the map.

    private Rect ShowInSceneRect => new Rect(_canvasRect.x + 6f, _canvasRect.y + 6f, 26f, 22f);

    // What the panel shows, and where it is in the world. Plain Select's kinds while another tool
    // is on, so a piece picked in its own tool shows the button too.
    private bool ShownInWorld(out SelectKind kind, out Vector3 world)
    {
        world = default;
        var tool = ActiveSelectTool ?? SelectVariants?.FirstOrDefault();
        if (!ShownPick(tool, out kind, out string id)) return false;

        Vector3? at = null;
        try { at = kind.At != null ? kind.At(id) : AtFromHold(kind, id); }
        catch (Exception ex) { Debug.LogException(ex); }
        if (!at.HasValue) return false;
        world = at.Value;
        return true;
    }

    private Vector3? AtFromHold(SelectKind kind, string id)
    {
        switch (kind.Hold?.Invoke(id))
        {
            case Vector3 point: return point;
            case Vector2 xz:    return new Vector3(xz.x, WallWaterY, xz.y);
            case Vector2[] row when row.Length > 0:
                Vector2 middle = Vector2.zero;
                foreach (var p in row) middle += p;
                middle /= row.Length;
                return new Vector3(middle.x, WallWaterY, middle.y);
            default: return null;
        }
    }

    /// <summary>The middle of some world points, or null when there are none.</summary>
    protected static Vector3? MiddleOf(IEnumerable<Vector3> points)
    {
        Vector3 sum = Vector3.zero;
        int     count = 0;
        foreach (var p in points) { sum += p; count++; }
        return count > 0 ? sum / count : (Vector3?)null;
    }

    /// <summary>A press on the ◎ — call before the map reads the mouse. True when it took the click.</summary>
    protected bool HandleShowInSceneButton(Event e)
    {
        if (e.type != EventType.MouseDown || e.button != 0 || !ShowInSceneRect.Contains(e.mousePosition)) return false;
        if (!ShownInWorld(out _, out Vector3 world)) return false;
        PingNodeInScene(world);
        e.Use();
        return true;
    }

    /// <summary>The ◎ in the map's top-left corner while something is picked — call after the map is drawn.</summary>
    protected void DrawShowInSceneButton()
    {
        if (!ShownInWorld(out var kind, out _)) return;

        var rect    = ShowInSceneRect;
        var content = new GUIContent("◎", $"Show the picked {kind.Name.ToLowerInvariant()} in the Scene view: " +
                                          "centres the view on it and flashes a marker there.");
        if (Event.current.type == EventType.Repaint)
            EditorStyles.miniButton.Draw(rect, content, rect.Contains(Event.current.mousePosition), false, false, false);
        GUI.Label(rect, new GUIContent("", content.tooltip));   // its tooltip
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
        Find    = m => FindWallNodeAtCanvas(m, out string w, out int n) ? NodeRef(w, n) : null,
        FindAll = m => WallNodesAtCanvas(m).Select(h => NodeRef(h.wallId, h.node)),
        All     = () => (DesignerWalls ?? new List<LevelSelectDesignerData.DesignerWall>())
                        .Where(w => w?.nodes != null)
                        .SelectMany(w => Enumerable.Range(0, w.nodes.Count).Select(n => NodeRef(w.wallId, n))),
        Shown = () => _selectedWallId != null && _selectedWallNode >= 0 ? NodeRef(_selectedWallId, _selectedWallNode) : null,
        Show  = id =>
        {
            if (!ReadNodeRef(id, out string w, out int n)) return;
            letGoOfOthers?.Invoke();
            SelectPipe(null, -1, -1);
            SelectWall(w, n);
        },
        At     = id => ReadNodeRef(id, out string w, out int n) && WallById(w) is { } wall && n >= 0 && n < wall.nodes.Count
                       ? WallNodeWorld(wall, n) : (Vector3?)null,
        Hold   = id => WallNodeOf(id) is { } node ? (object)node.positionXZ : null,
        MoveBy = (id, start, offset) =>
        {
            if (WallNodeOf(id) is not { } node) return;
            Vector2 to = (Vector2)start + offset;
            // A Round wall's node slides round its circle.
            if (ReadNodeRef(id, out string w, out int n) && WallById(w) is { } wall && WallIsRound(wall))
                to = RoundWallNodeTo(wall, n, to);
            node.positionXZ = to;
        },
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

    protected const string WallCentreKind = "Wall Centre";

    /// <summary>
    /// A Round wall's centre marker: dragging it moves the whole circle, nodes and all. Shows the
    /// wall's panel; Delete removes the wall, as with the wall picked by its line.
    /// </summary>
    protected SelectKind WallCentreSelectKind(Action letGoOfOthers = null) => new SelectKind(WallCentreKind)
    {
        Find    = m => FindWallCentreAtCanvas(m, out string w) ? w : null,
        Objects = WallObjects,
        Shown = () => _wallCentrePicked && _selectedWallId != null && _selectedWallNode < 0 ? _selectedWallId : null,
        Show  = id =>
        {
            letGoOfOthers?.Invoke();
            SelectPipe(null, -1, -1);
            SelectWall(id, -1);
            _wallCentrePicked = true;
        },
        At     = id => WallById(id) is { } wall && WallIsRound(wall)
                       ? new Vector3(wall.roundCentre.x, WallRimTopY + WallWaterY + wall.height, wall.roundCentre.y)
                       : (Vector3?)null,
        Hold   = id => WallById(id) is { } wall && WallIsRound(wall)
                       ? (object)(wall.roundCentre, wall.nodes.Select(n => n.positionXZ).ToArray())
                       : null,
        MoveBy = (id, start, offset) =>
        {
            if (WallById(id) is not { } wall || start is not ValueTuple<Vector2, Vector2[]> held) return;
            MoveWallCentre(wall, held.Item1 + offset, held.Item1, held.Item2);
        },
        Moved  = ids => { foreach (string id in ids) RebuildWall(WallById(id)); },
        Data   = id => WallById(id) is { } wall ? new object[] { wall } : null,
        Edited = ids => { foreach (string id in ids) RebuildWall(WallById(id)); },
        Delete = id =>
        {
            DeleteSelectedWallPart();
            SelectWall(null, -1);
        },
    };

    /// <summary>A whole wall, picked by its line. Shows its panel; Delete removes it.</summary>
    protected SelectKind WallSelectKind(Action letGoOfOthers = null) => new SelectKind(WallKind)
    {
        Find    = m => FindWallAtCanvas(m, out string w) ? w : null,
        ByLine  = true,
        Objects = WallObjects,
        Shown = () => _selectedWallId != null && _selectedWallNode < 0 ? _selectedWallId : null,
        Show  = id =>
        {
            letGoOfOthers?.Invoke();
            SelectPipe(null, -1, -1);
            SelectWall(id, -1);
        },
        At     = id => WallById(id) is { } wall ? MiddleOf(wall.nodes.Select((_, i) => WallNodeWorld(wall, i))) : null,
        Data   = id => WallById(id) is { } wall ? new object[] { wall } : null,
        Edited = ids => { foreach (string id in ids) RebuildWall(WallById(id)); },
        Delete = id =>
        {
            DeleteSelectedWallPart();
            SelectWall(null, -1);
        },
    };

    /// <summary>
    /// A pipe's node: drags with everything picked; picked alone it drags (Alt slides) without
    /// leaving Select. Delete removes it.
    /// </summary>
    protected SelectKind PipeNodeSelectKind(Action letGoOfOthers = null) => new SelectKind(PipeNodeKind)
    {
        Find    = m => FindPipeNodeAtCanvas(m, out string p, out int n) ? NodeRef(p, n) : null,
        FindAll = m => PipeNodesAtCanvas(m).Select(h => NodeRef(h.pipeId, h.node)),
        All     = () => (DesignerPipes ?? new List<LevelSelectDesignerData.DesignerPipe>())
                        .Where(p => p?.nodes != null)
                        .SelectMany(p => Enumerable.Range(0, p.nodes.Count).Select(n => NodeRef(p.pipeId, n))),
        Shown = () => _selectedPipeId != null && _selectedPipeNode >= 0 && _selectedPipeSupport < 0
                    ? NodeRef(_selectedPipeId, _selectedPipeNode) : null,
        Show  = id =>
        {
            if (!ReadNodeRef(id, out string p, out int n)) return;
            letGoOfOthers?.Invoke();
            SelectWall(null, -1);
            SelectPipe(p, n, -1);
        },
        At     = id => ReadNodeRef(id, out string p, out int n) && PipeById(p) is { } pipe && n >= 0 && n < pipe.nodes.Count
                       ? PipeNodeWorld(pipe, n) : (Vector3?)null,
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
            // Stays in Select (as a wall node does) — dropping into the Pipes tool meant the next
            // click on empty map started a new pipe.
            var pipe = SelectedPipe;
            if (pipe == null || _selectedPipeNode < 0 || _selectedPipeNode >= pipe.nodes.Count) return null;
            _pipeDragOffset = e.mousePosition - WorldToCanvas(PipeNodeWorldFlat(pipe.nodes[_selectedPipeNode]));
            BeginPipeNodeSlide(e, pipe, _selectedPipeNode);   // Alt+drag slides it along the pipe
            _isDraggingPipe = true;
            _pipeNodeMoved  = false;
            return ev => { HandlePipeDrag(ev); return _isDraggingPipe; };
        },
        Delete = id =>
        {
            DeleteSelectedPipePart();
            SelectPipe(SelectedPipe != null ? _selectedPipeId : null, -1, -1);
        },
    };

    /// <summary>
    /// A whole pipe, picked by its line (between its nodes) — a node itself picks that node. A drag
    /// moves the pipe by all its nodes, with anything else picked; Delete removes it; D copies it.
    /// </summary>
    protected SelectKind PipeSelectKind(Action letGoOfOthers = null) => new SelectKind(PipeKind)
    {
        Find = m => FindPipeAtCanvas(m, out string p, out _, out _) ? p
                  : FindPipeNodeAtCanvas(m, out p, out _)            ? p : null,
        ByLine  = true,
        Objects = PipeObjects,
        Shown = () => _selectedPipeId != null && _selectedPipeNode < 0 && _selectedPipeSupport < 0 ? _selectedPipeId : null,
        Show  = id =>
        {
            letGoOfOthers?.Invoke();
            SelectWall(null, -1);
            SelectPipe(id, -1, -1);
        },
        At   = id => PipeById(id) is { } pipe ? MiddleOf(pipe.nodes.Select((_, i) => PipeNodeWorld(pipe, i))) : null,
        Hold = id => PipeById(id)?.nodes.Select(n => n.positionXZ).ToArray(),
        MoveBy = (id, start, offset) =>
        {
            var pipe = PipeById(id);
            var from = (Vector2[])start;
            if (pipe == null) return;
            for (int i = 0; i < pipe.nodes.Count && i < from.Length; i++) pipe.nodes[i].positionXZ = from[i] + offset;
        },
        Moved  = ids => { foreach (string id in ids) RebuildPipe(PipeById(id)); },
        // A click picks it; it only moves once the mouse has really been dragged.
        DragDeadZone = PipeDragDeadZone,
        Data   = id => PipeById(id) is { } pipe ? new object[] { pipe } : null,
        Edited = ids => { foreach (string id in ids) RebuildPipe(PipeById(id)); },
        Delete = id =>
        {
            DeleteSelectedPipePart();
            SelectPipe(null, -1, -1);
        },
        // D: a copy beside it (PipeCoreModule.cs), which the Select tool then picks.
        Duplicate = id => DuplicatePipe(PipeById(id)),
    };

    /// Map pixels the mouse must travel from a press on a pipe's line before the pipe moves.
    private const float PipeDragDeadZone = 8f;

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
