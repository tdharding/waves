using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// Several things picked at once on a designer's map — the designers' shared way of picking more
/// than one. Shift+click adds a thing or takes it away again; a plain click on something already
/// picked keeps the group (so it can be dragged), on anything else starts again with it alone, and
/// on empty map lets go of them all.
///
/// The Level Select Designer's River Select, Pipe Select and Shift+click on river nodes are each one
/// of these, and so is the Interior Designer's Shift+click on its pieces.
/// </summary>
public class PickedGroup
{
    /// <summary>What is picked, in the order it was picked — the last is the one the panel shows.</summary>
    public readonly List<string> Ids = new List<string>();

    public int    Count => Ids.Count;
    public string Last  => Ids.Count > 0 ? Ids[Ids.Count - 1] : null;

    public bool Contains(string id) => id != null && Ids.Contains(id);

    public void Clear() => Ids.Clear();

    /// <summary>Shift+click: picks it, or lets go of it when it was picked. True when it is now picked.</summary>
    public bool Toggle(string id)
    {
        if (id == null) return false;
        if (Ids.Remove(id)) return false;
        Ids.Add(id);
        return true;
    }

    /// <summary>
    /// A plain click: on something already picked the group stays as it is; on anything else it
    /// starts again with that alone. Null — empty map — lets go of everything.
    /// </summary>
    public void Click(string id)
    {
        if (id == null) { Ids.Clear(); return; }
        if (Ids.Contains(id)) return;
        Ids.Clear();
        Ids.Add(id);
    }
}

/// <summary>
/// Dragging a group by one offset: where each thing started is noted when the drag begins, and
/// every move puts each back at its start plus how far the mouse has gone. The undo is recorded once,
/// on the first move, so a click that only picks records nothing.
///
/// <typeparamref name="T"/> is whatever a thing's start is — a point, or a whole row of points for
/// something with several nodes.
/// </summary>
public class GroupDrag<T>
{
    private readonly Dictionary<string, T> _starts = new Dictionary<string, T>();
    private Vector2 _from;
    private bool    _recorded;

    /// <summary>True between <see cref="Begin"/> (with anything to move) and <see cref="End"/>.</summary>
    public bool IsDragging { get; private set; }

    /// <summary>True once the drag has really moved anything.</summary>
    public bool Moved => _recorded;

    public IEnumerable<string> Keys => _starts.Keys;
    public int Count => _starts.Count;

    /// <summary>Starts a drag at the mouse (world X and Z). Note each thing's start with <see cref="Add"/>.</summary>
    public void Begin(Vector2 mouseXZ)
    {
        _starts.Clear();
        _from      = mouseXZ;
        _recorded  = false;
        IsDragging = true;
    }

    /// <summary>Notes where one thing starts. The first start noted for a key is the one kept.</summary>
    public void Add(string key, T start)
    {
        if (key != null && !_starts.ContainsKey(key)) _starts[key] = start;
    }

    public bool Has(string key) => key != null && _starts.ContainsKey(key);

    public bool TryGetStart(string key, out T start) => _starts.TryGetValue(key, out start);

    /// <summary>
    /// After the starts are noted: the drag only goes on when there is something to move.
    /// True when there is.
    /// </summary>
    public bool Ready()
    {
        IsDragging = _starts.Count > 0;
        return IsDragging;
    }

    /// <summary>
    /// How far the mouse (world X and Z) has gone since the drag began. The first call records
    /// <paramref name="undoTarget"/> for undo as <paramref name="undoName"/>.
    /// </summary>
    public Vector2 Offset(Vector2 mouseXZ, Object undoTarget, string undoName)
    {
        if (!_recorded)
        {
            if (undoTarget != null) Undo.RecordObject(undoTarget, undoName);
            _recorded = true;
        }
        return mouseXZ - _from;
    }

    public void End()
    {
        IsDragging = false;
        _starts.Clear();
    }
}

#endif
