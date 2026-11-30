using System;
using System.Collections.Generic;
using UnityEditor;

/// <summary>
/// Asks a tuner to save once its preset has held unsaved changes for ten minutes — and, given
/// the window, asks to save when the tuner is closed with changes the preset hasn't got.
///
/// Every few seconds it asks the tuner whether Save would change anything on the preset. The
/// clock starts on the first check that says yes and stops on any that says no, so changes that
/// get saved — or undone back to what is on disk — never ask. When the ten minutes are up the
/// tuner's own Save runs, with the reminder heading its usual overwrite warning; Cancel there
/// starts another ten minutes. It waits out play mode and compiles, then asks straight after.
/// The clock is kept in SessionState, so a script reload does not restart it.
///
/// The same check keeps the window's unsaved mark (Unity's hasUnsavedChanges) in step, so
/// closing the tuner — or quitting Unity — offers Save / Cancel / Discard with the list of
/// changes. An edit in the window brings the next check forward to a moment later.
/// </summary>
public sealed class TunerUnsavedReminder
{
    private const double Minutes      = 10;
    private const double CheckEvery   = 15;   // seconds between "would Save change anything?" checks
    private const double AfterEdit    = 0.25; // seconds from an edit to the check that marks it
    private const double WhileUnsaved = 2;   // seconds between checks while the window is marked unsaved

    private readonly string _key;
    private double          _nextCheck;

    /// <param name="tuner">The window's name, so each tuner keeps its own clock.</param>
    public TunerUnsavedReminder(string tuner) => _key = "TunerUnsavedReminder_" + tuner;

    /// <summary>The line put in front of the Save warning when the reminder opens it.</summary>
    public static string Message =>
        $"These changes have not been saved for {Minutes:0} minutes. " +
        $"Cancel asks again in another {Minutes:0}.\n\n";

    /// <summary>
    /// Call from EditorApplication.update. <paramref name="unsaved"/> is true while Save would
    /// change the preset (and the preset's values were loaded); <paramref name="save"/> is the
    /// tuner's Save, given <see cref="Message"/> to put in front of its warning.
    /// </summary>
    public void Tick(Func<bool> unsaved, Action<string> save)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        if (!Due()) return;

        Remind(EditedSinceOpen && unsaved(), save);
    }

    /// <summary>
    /// Call from EditorApplication.update. <paramref name="changes"/> lists what Save would change
    /// on <paramref name="preset"/> — null or empty while nothing would, or the preset's values
    /// were never loaded. Keeps <paramref name="window"/> marked unsaved while it lists anything,
    /// so closing it asks first (its SaveChanges should Save without asking again), and reminds as
    /// above. The mark is kept up in play mode too; only the reminder waits it out.
    /// <paramref name="mark"/> sets the window's hasUnsavedChanges and saveChangesMessage, which
    /// only the window itself may set.
    /// </summary>
    public void Tick(EditorWindow window, UnityEngine.Object preset, Func<List<string>> changes,
                     Action<bool, string> mark, Action<string> save)
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (!Due()) return;

        // Nothing counts as unsaved until something is edited after Unity opened — the values a
        // window carried over from the last session are never what it asks to save.
        var list = preset != null && EditedSinceOpen ? changes() : null;
        bool unsaved = list != null && list.Count > 0;

        if (unsaved)
            mark(true, $"Save the changes to '{preset.name}' before closing?\n\n" + TunerSaveChanges.Describe(list));
        else if (window.hasUnsavedChanges)
            mark(false, window.saveChangesMessage);
        // Marked, it looks again sooner — a preset picked from the dropdown clears it without an edit here.
        if (unsaved)
            _nextCheck = Math.Min(_nextCheck, EditorApplication.timeSinceStartup + WhileUnsaved);

        if (!EditorApplication.isPlayingOrWillChangePlaymode)
            Remind(unsaved, save);
    }

    /// <summary>Call when something in the tuner was edited: the next check comes a moment later.</summary>
    public void Edited()
    {
        SessionState.SetBool(_key + "_Edited", true);
        _nextCheck = Math.Min(_nextCheck, EditorApplication.timeSinceStartup + AfterEdit);
    }

    /// <summary>
    /// True once the tuner has been edited since Unity opened. Kept in SessionState, so a script
    /// reload keeps it and only a fresh open of Unity clears it.
    /// </summary>
    private bool EditedSinceOpen => SessionState.GetBool(_key + "_Edited", false);

    // ─────────────────────────────────────────────────────────────

    private bool Due()
    {
        double now = EditorApplication.timeSinceStartup;
        if (now < _nextCheck) return false;
        _nextCheck = now + CheckEvery;
        return true;
    }

    private void Remind(bool unsaved, Action<string> save)
    {
        if (!unsaved)
        {
            SessionState.EraseFloat(_key);
            return;
        }

        double now  = EditorApplication.timeSinceStartup;
        float since = SessionState.GetFloat(_key, -1f);
        if (since < 0f || since > now)
        {
            SessionState.SetFloat(_key, (float)now);
            return;
        }
        if (now - since < Minutes * 60) return;

        SessionState.EraseFloat(_key);
        save(Message);
    }
}
