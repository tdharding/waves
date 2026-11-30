using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — editing: the data asset every edit is recorded on, marking it
/// changed, the pinned feedback line, and the Rebuild Delay every live-rebuilding value field
/// waits out before it rebuilds.
///
/// Moved out of the Level Select Designer (its Towers partial) with the same names, so its code
/// goes on calling them as before.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // THE DATA
    // ─────────────────────────────────────────────

    /// <summary>The asset this designer edits — what undo records.</summary>
    protected abstract Object DesignData { get; }

    /// <summary>
    /// The data as it is on disk — what per-world things kept outside it (the Changes list, the
    /// Complexity preset row) are remembered against. The same as <see cref="DesignData"/> unless
    /// the designer edits a workspace copy (Level Select).
    /// </summary>
    protected virtual Object DesignDataAsset => DesignData;

    /// <summary>After an edit to the data: marks it changed, with whatever the designer keeps in step with it.</summary>
    protected abstract void MarkDirty();

    /// <summary>The pinned feedback line (copied, pasted, saved...).</summary>
    protected string _consoleStatusMsg;

    // ─────────────────────────────────────────────
    // DELAYED REBUILD
    // ─────────────────────────────────────────────

    // How long a rebuild waits after the last value-field edit — the Rebuild Delay in the
    // designers' Settings > Editing — so dragging or scrolling a value rebuilds once when it
    // pauses rather than on every step.
    protected static double TowerRebuildDelay => LevelSelectDesignerSettings.RebuildDelay;

    // Set by the tower field blocks when one of their own fields was edited this pass; taken by
    // the change check round them, which then rebuilds after the delay instead of at once.
    // Internal so the preset editor window can take back the flag its fields set.
    internal static bool s_towerFieldsEdited;

    private readonly Dictionary<object, System.Action> _pendingTowerRebuilds = new();
    private double _towerRebuildDueAt;
    private int    _towerRebuildUndoGroup;
    // Set when the waiting edit was typed: the rebuild holds until the field is finished with
    // (Enter, clicking away, or leaving the window), not just until the delay runs out.
    private bool   _towerRebuildWaitsForTyping;

    /// <summary>
    /// True when the change being handled came from a value field — a drag on a number or
    /// slider, typing, or the scroll wheel — rather than a toggle, dropdown, object picker or
    /// button, which change on a click's release or a menu's command. Read off the raw event,
    /// since the field has used the event by the time its change check ends.
    /// </summary>
    protected static bool IsValueFieldEdit()
    {
        var e = Event.current;
        if (e == null) return false;
        switch (e.rawType)
        {
            case EventType.MouseDown:
            case EventType.MouseDrag:
            case EventType.KeyDown:
            case EventType.ScrollWheel:
                return true;
        }
        return false;
    }

    /// <summary>
    /// Rebuilds what a change check covers: after the Rebuild Delay when the edit came from a
    /// value field (or tower settings), otherwise at once. <paramref name="key"/> names what is
    /// rebuilt, so edits to the same thing in a row wait for one rebuild. Call after the data
    /// is written.
    /// </summary>
    protected void RebuildAfterEdit(object key, System.Action rebuild)
    {
        bool delayed = s_towerFieldsEdited || IsValueFieldEdit();
        s_towerFieldsEdited = false;

        if (!delayed || TowerRebuildDelay <= 0.0)
        {
            _pendingTowerRebuilds.Remove(key);
            rebuild();
            return;
        }

        _pendingTowerRebuilds[key] = rebuild;
        _towerRebuildDueAt     = EditorApplication.timeSinceStartup + TowerRebuildDelay;
        _towerRebuildUndoGroup = Undo.GetCurrentGroup();
        var e = Event.current;
        if (e != null && e.rawType == EventType.KeyDown && EditorGUIUtility.editingTextField)
            _towerRebuildWaitsForTyping = true;
        EditorApplication.update -= TowerRebuildTick;
        EditorApplication.update += TowerRebuildTick;
    }

    /// <summary>The tower name for <see cref="RebuildAfterEdit"/>, kept for the callers that use it.</summary>
    protected void RebuildAfterTowerEdit(object key, System.Action rebuild) => RebuildAfterEdit(key, rebuild);

    private void TowerRebuildTick()
    {
        if (EditorApplication.timeSinceStartup < _towerRebuildDueAt) return;
        // A typed value waits until it is finished with, so half-typed numbers never rebuild.
        if (_towerRebuildWaitsForTyping && EditorGUIUtility.editingTextField && focusedWindow == this)
            return;
        FlushTowerRebuilds();
    }

    /// <summary>Runs every waiting rebuild now, folded into the edit's own undo step.</summary>
    protected void FlushTowerRebuilds()
    {
        EditorApplication.update -= TowerRebuildTick;
        _towerRebuildWaitsForTyping = false;
        if (_pendingTowerRebuilds.Count == 0) return;

        var due = new List<System.Action>(_pendingTowerRebuilds.Values);
        _pendingTowerRebuilds.Clear();
        if (DesignData == null) return;

        UseComplexity();   // the builders build with this designer's counts (ComplexityCoreModule.cs)
        foreach (var rebuild in due) rebuild();
        Undo.CollapseUndoOperations(_towerRebuildUndoGroup);
        SceneView.RepaintAll();
        Repaint();
    }

    /// <summary>
    /// Drops waiting rebuilds — after an undo or redo the scene already matches the data it
    /// put back.
    /// </summary>
    protected void DropTowerRebuilds()
    {
        EditorApplication.update -= TowerRebuildTick;
        _pendingTowerRebuilds.Clear();
        s_towerFieldsEdited = false;
        _towerRebuildWaitsForTyping = false;
    }

    /// <summary>
    /// A preset's edits, gathered by the pieces that use it: each rebuilds after the usual tower
    /// pause, in the preset edit's own undo step. Nothing to rebuild leaves the data alone.
    /// </summary>
    protected void RunPresetRebuilds(Dictionary<object, System.Action> rebuilds)
    {
        if (rebuilds.Count == 0) return;

        MarkDirty();
        foreach (var pair in rebuilds) RebuildForTuner(pair.Key, pair.Value);
        Repaint();
    }

    /// <summary>
    /// A rebuild a tuner (Preset Editor, Doorway, Gate Puzzle) hands over, after the usual tower
    /// pause. It goes past the designer's Lock Generate and stays off its Changes list: each
    /// tuner has its own Generate and Lock beside Apply Live, which already decided it runs now.
    /// </summary>
    protected void RebuildForTuner(object key, System.Action rebuild)
    {
        s_towerFieldsEdited = true;   // always the paused rebuild — the tuner's fields are dragged
        RebuildAfterTowerEdit(key, () => { using (new GenerateLockBypassScope(this)) rebuild(); });
    }
}

#endif
