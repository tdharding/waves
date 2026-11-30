using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — group edits. When several things of one kind are picked (three
/// spikes, four wall nodes), a change made in the panel to the one it shows goes to every one of
/// that kind picked: the field that changed is set on them all, as one undo, and they rebuild.
/// Picked things of other kinds are left as they are.
///
///   only what changed goes ...... the other fields keep each one's own value
///   never ids or places ......... ids, positions and node rows stay each one's own
///   a button's job isn't copied . anything added to or taken out of the data in that same
///                                 change (a pool made, a record added) goes to the shown one only
///
/// A designer wraps the panel it draws for what's shown in <see cref="BeginGroupEdit"/> and
/// <see cref="EndGroupEdit"/>. Each <see cref="SelectKind"/> says what its panel edits
/// (<see cref="SelectKind.Data"/>) and what rebuilds after (<see cref="SelectKind.Edited"/>).
/// </summary>
public abstract partial class DesignerCore
{
    // The edit under way: what the shown one was before the panel drew.
    private SelectKind _groupKind;
    private string     _groupShownId;
    private object[]   _groupBefore;
    private long       _groupListSig;
    private bool       _groupOpen;

    // ─────────────────────────────────────────────
    // ROUND THE PANEL
    // ─────────────────────────────────────────────

    /// <summary>Before the panel draws what's shown: notes how it stands, if a group edit could follow.</summary>
    protected void BeginGroupEdit()
    {
        _groupOpen = false;
        var e = Event.current;
        if (e == null || e.type == EventType.Layout || e.type == EventType.Repaint) return;
        if (!GroupOfShown(out var kind, out string shownId, out _)) return;

        var parts = kind.Data(shownId);
        if (parts == null || parts.Length == 0) return;

        _groupBefore  = parts.Select(p => DeepCopy(p, 0)).ToArray();
        _groupKind    = kind;
        _groupShownId = shownId;
        _groupListSig = ListSignature();
        _groupOpen    = true;
    }

    /// <summary>After the panel drew: whatever changed on the shown one goes to the rest of its kind picked.</summary>
    protected void EndGroupEdit()
    {
        if (!_groupOpen) return;
        _groupOpen = false;

        var kind   = _groupKind;
        var parts  = kind.Data(_groupShownId);
        var before = _groupBefore;
        _groupBefore = null;
        if (parts == null || parts.Length != before.Length) return;

        // Something added or taken out — a button's job (a pool made, a record added), not a value's.
        if (ListSignature() != _groupListSig) return;

        var changes = new List<(int part, FieldInfo field)>();
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null || before[i] == null || parts[i].GetType() != before[i].GetType()) continue;
            foreach (var field in GroupFields(parts[i].GetType()))
                if (!DeepEquals(field.GetValue(parts[i]), field.GetValue(before[i]), 0)) changes.Add((i, field));
        }
        if (changes.Count == 0) return;

        var others = PickedIds(kind.Name).Where(id => id != _groupShownId).ToList();
        if (others.Count == 0) return;

        Undo.RecordObject(DesignData, $"Edit {others.Count + 1} {kind.Name}s");

        var edited = new List<string>();
        foreach (string other in others)
        {
            var theirs = kind.Data(other);
            if (theirs == null) continue;
            bool any = false;
            foreach (var (part, field) in changes)
            {
                object match = MatchingPart(parts, part, theirs);
                if (match == null) continue;
                field.SetValue(match, DeepCopy(field.GetValue(parts[part]), 0));
                any = true;
            }
            if (any) edited.Add(other);
        }
        if (edited.Count == 0) return;

        Debug.Log($"[GroupEdit] {kind.Name}: {string.Join(", ", changes.Select(c => c.field.Name).Distinct())} " +
                  $"→ {edited.Count} more ({string.Join(", ", edited)})");

        MarkDirty();
        if (kind.Edited != null)
            RebuildAfterEdit($"GroupEdit:{kind.Name}:{string.Join(",", edited)}", () => kind.Edited(edited));
        Repaint();
    }

    // ─────────────────────────────────────────────
    // MIXED VALUES
    // ─────────────────────────────────────────────

    /// <summary>
    /// True when the picked ones of the shown kind don't all have the same value for this field —
    /// for a panel field to show "—" (<see cref="EditorGUI.showMixedValue"/>).
    /// </summary>
    protected bool PickedFieldMixed(string fieldName)
    {
        if (!GroupOfShown(out var kind, out string shownId, out var ids)) return false;
        var parts = kind.Data(shownId);
        if (parts == null) return false;

        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            var field = GroupFields(parts[i].GetType()).FirstOrDefault(f => f.Name == fieldName);
            if (field == null) continue;
            object mine = field.GetValue(parts[i]);
            foreach (string other in ids)
            {
                if (other == shownId) continue;
                object match = MatchingPart(parts, i, kind.Data(other));
                if (match != null && !DeepEquals(mine, field.GetValue(match), 0)) return true;
            }
            return false;
        }
        return false;
    }

    /// <summary>The fields the picked ones of the shown kind don't agree on, as the panel would name them.</summary>
    protected List<string> PickedFieldsMixed()
    {
        var names = new List<string>();
        if (!GroupOfShown(out var kind, out string shownId, out var ids)) return names;
        var parts = kind.Data(shownId);
        if (parts == null) return names;

        var theirs = ids.Where(id => id != shownId).Select(id => kind.Data(id)).ToList();
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i] == null) continue;
            foreach (var field in GroupFields(parts[i].GetType()))
            {
                object mine = field.GetValue(parts[i]);
                foreach (var other in theirs)
                {
                    object match = MatchingPart(parts, i, other);
                    if (match == null || DeepEquals(mine, field.GetValue(match), 0)) continue;
                    string name = ObjectNames.NicifyVariableName(field.Name);
                    if (!names.Contains(name)) names.Add(name);
                    break;
                }
            }
        }
        return names;
    }

    // ─────────────────────────────────────────────
    // WHICH FIELDS
    // ─────────────────────────────────────────────

    // Never copied: what makes each one itself, and where it stands.
    private static readonly HashSet<string> GroupSkippedNames = new HashSet<string>
    {
        "id", "positionXZ", "worldPosition", "position",
        "nodes", "nodeIds", "pathIds", "supports", "leadIns", "secondaryEntrances",
        "removedSeams", "faceGroups",
        // A Round wall's or lake's circle is fitted to its own nodes, so it (and Shape — skipped by
        // its type below) stays on the one shown.
        "roundCentre", "roundRadius",
    };

    /// <summary>A designer's own fields that a group edit leaves alone, beyond ids and places.</summary>
    protected virtual bool GroupEditSkips(FieldInfo field) => false;

    private readonly Dictionary<Type, FieldInfo[]> _groupFields = new Dictionary<Type, FieldInfo[]>();

    private FieldInfo[] GroupFields(Type type)
    {
        if (_groupFields.TryGetValue(type, out var cached)) return cached;
        var list = new List<FieldInfo>();
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                bool serialized = f.IsPublic || f.IsDefined(typeof(SerializeField), true);
                if (!serialized || f.IsNotSerialized || f.IsInitOnly) continue;
                if (f.IsDefined(typeof(HideInInspector), true)) continue;
                if (GroupSkippedNames.Contains(f.Name)) continue;
                if (f.FieldType == typeof(LevelSelectDesignerData.OutlineShape)) continue;
                if (f.FieldType == typeof(string) && f.Name.EndsWith("Id", StringComparison.Ordinal)) continue;
                if (GroupEditSkips(f)) continue;
                list.Add(f);
            }
        }
        var fields = list.ToArray();
        _groupFields[type] = fields;
        return fields;
    }

    // ─────────────────────────────────────────────
    // HELPERS
    // ─────────────────────────────────────────────

    // The shown kind, when it can be group-edited and more than one of it is picked.
    private bool GroupOfShown(out SelectKind kind, out string shownId, out List<string> ids)
    {
        ids = null;
        kind = null; shownId = null;
        if (!PickedSeveral) return false;
        var tool = ActiveSelectTool ?? SelectVariants?.FirstOrDefault();
        if (!ShownPick(tool, out kind, out shownId) || kind.Data == null) return false;
        if (!IsPicked(kind.Name, shownId)) return false;
        ids = PickedIds(kind.Name);
        return ids.Count > 1;
    }

    // The part of another one that answers to the shown one's part: the same type, the same
    // place among parts of that type.
    private static object MatchingPart(object[] shown, int index, object[] theirs)
    {
        if (theirs == null || shown[index] == null) return null;
        var type = shown[index].GetType();
        int nth = 0;
        for (int i = 0; i < index; i++) if (shown[i] != null && shown[i].GetType() == type) nth++;
        foreach (var part in theirs)
        {
            if (part == null || part.GetType() != type) continue;
            if (nth-- == 0) return part;
        }
        return null;
    }

    // How many of each list the data holds — changes when a record is added or taken out.
    private long ListSignature()
    {
        var data = DesignData;
        if (data == null) return 0;
        long sig = 17;
        foreach (var f in data.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (!typeof(IList).IsAssignableFrom(f.FieldType)) continue;
            sig = sig * 31 + ((f.GetValue(data) as IList)?.Count ?? -1);
        }
        return sig;
    }

    private const int MaxDepth = 12;

    private static readonly Dictionary<Type, bool> _holdsNative = new Dictionary<Type, bool>();

    // A class wrapping native memory (an IntPtr of its own) — never cloned or walked field by field.
    private static bool HoldsNative(Type type)
    {
        if (_holdsNative.TryGetValue(type, out bool holds)) return holds;
        holds = false;
        for (var t = type; t != null && t != typeof(object) && !holds; t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (f.FieldType == typeof(IntPtr)) { holds = true; break; }
        _holdsNative[type] = holds;
        return holds;
    }

    // A copy that shares nothing that can change — assets are shared, being references.
    private static object DeepCopy(object value, int depth)
    {
        if (value == null || depth > MaxDepth) return value;
        var type = value.GetType();
        if (value is UnityEngine.Object || value is string || type.IsPrimitive || type.IsEnum) return value;
        if (type.IsValueType) return value;   // boxed, so a copy

        // Curves and gradients live in native memory — copied through their own API, never field by field.
        if (value is AnimationCurve curve)
            return new AnimationCurve(curve.keys) { preWrapMode = curve.preWrapMode, postWrapMode = curve.postWrapMode };
        if (value is Gradient gradient)
        {
            var copy = new Gradient { mode = gradient.mode };
            copy.SetKeys(gradient.colorKeys, gradient.alphaKeys);
            return copy;
        }
        if (HoldsNative(type)) return value;

        if (value is Array array)
        {
            var copy = Array.CreateInstance(type.GetElementType(), array.Length);
            for (int i = 0; i < array.Length; i++) copy.SetValue(DeepCopy(array.GetValue(i), depth + 1), i);
            return copy;
        }
        if (value is IList list)
        {
            var copy = (IList)Activator.CreateInstance(type);
            foreach (var item in list) copy.Add(DeepCopy(item, depth + 1));
            return copy;
        }
        if (value is IDictionary) return value;

        object clone;
        try { clone = FormatterServices.GetUninitializedObject(type); }
        catch { return value; }
        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                f.SetValue(clone, DeepCopy(f.GetValue(value), depth + 1));
        return clone;
    }

    private static bool DeepEquals(object a, object b, int depth)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null) return false;
        if (a is UnityEngine.Object ua) return ua == (b as UnityEngine.Object);
        var type = a.GetType();
        if (type != b.GetType()) return false;
        if (depth > MaxDepth || a is string || type.IsPrimitive || type.IsEnum || type.IsValueType) return a.Equals(b);
        if (a is AnimationCurve || a is Gradient) return a.Equals(b);   // compare their keys
        if (HoldsNative(type)) return a.Equals(b);

        if (a is IList la)
        {
            var lb = (IList)b;
            if (la.Count != lb.Count) return false;
            for (int i = 0; i < la.Count; i++) if (!DeepEquals(la[i], lb[i], depth + 1)) return false;
            return true;
        }
        if (a is IDictionary) return false;

        for (var t = type; t != null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                if (!DeepEquals(f.GetValue(a), f.GetValue(b), depth + 1)) return false;
        return true;
    }
}

#endif
