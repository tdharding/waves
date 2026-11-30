using UnityEditor;
using UnityEngine;

/// <summary>
/// The Lock beside a tuner's Apply Live — the tuners' own version of the designers' Lock Generate.
///
/// While locked, edits still go into the tuner's copy (and anything that follows without a
/// rebuild still moves), but the geometry rebuild waits. Generate, beside the lock, turns amber
/// while edits are waiting and rebuilds once with all of them. Lifting the lock doesn't generate.
/// Save, Load and Apply Live off still rebuild straight away (run them inside <see cref="Bypass"/>),
/// since they hand the saved preset back to the placed pieces.
///
/// Each window keeps its own lock in EditorPrefs. Hold one as a [SerializeField] field so the
/// waiting edits survive a recompile, and name the window with <see cref="ForWindow"/> in OnEnable.
/// </summary>
[System.Serializable]
public class TunerGenerateLock
{
    private static readonly Color Amber      = new Color(1f, 0.7f, 0.2f);
    private static readonly Color LockedTint = new Color(1f, 0.75f, 0.3f);

    [SerializeField] private bool _waiting;
    [System.NonSerialized] private string _windowKey;
    [System.NonSerialized] private bool   _bypass;

    /// <summary>Which window's lock this is — the EditorPrefs key it's remembered under. Call in OnEnable.</summary>
    public void ForWindow(string windowKey) => _windowKey = windowKey;

    private string PrefKey => "TunerGenerateLock." + _windowKey;

    /// <summary>On: rebuilds wait for Generate. Remembered per window across restarts.</summary>
    public bool Locked
    {
        get => EditorPrefs.GetBool(PrefKey, false);
        set => EditorPrefs.SetBool(PrefKey, value);
    }

    /// <summary>Edits made under the lock that the placed pieces haven't been rebuilt with.</summary>
    public bool Waiting => _waiting;

    /// <summary>
    /// Call where the rebuild would run: true means hold it (it's noted as waiting, so return);
    /// false means rebuild now.
    /// </summary>
    public bool Hold()
    {
        if (!Locked || _bypass) return false;
        _waiting = true;
        return true;
    }

    /// <summary>The placed pieces now show what the tuner has — nothing is waiting.</summary>
    public void Clear() => _waiting = false;

    /// <summary>Runs <paramref name="rebuild"/> past the lock (Generate, Save, Load, Apply Live off).</summary>
    public void Bypass(System.Action rebuild)
    {
        bool was = _bypass;
        _bypass = true;
        try     { rebuild?.Invoke(); }
        finally { _bypass = was; }
    }

    /// <summary>
    /// Generate (while locked) and the Lock toggle, drawn in the tuner's toolbar just before Apply
    /// Live. <paramref name="canGenerate"/> is false while Apply Live is off — there's nothing to show.
    /// </summary>
    public void DrawToolbar(bool canGenerate, System.Action generate)
    {
        bool locked = Locked;
        var  prev   = GUI.backgroundColor;

        if (locked)
        {
            using (new EditorGUI.DisabledScope(!canGenerate))
            {
                if (_waiting && canGenerate) GUI.backgroundColor = Amber;
                if (GUILayout.Button(new GUIContent("Generate",
                        _waiting ? "Edits made while locked are waiting. Rebuild the placed pieces with them."
                                 : "Rebuild the placed pieces with the values in this window."),
                        EditorStyles.toolbarButton, GUILayout.Width(70)))
                {
                    Bypass(generate);
                    _waiting = false;
                }
                GUI.backgroundColor = prev;
            }
        }

        var icon    = EditorGUIUtility.IconContent(locked ? "IN LockButton on" : "IN LockButton").image;
        var content = new GUIContent(locked ? " Locked" : " Lock", icon,
            locked ? "Generate is locked: edits wait for Generate instead of rebuilding the placed pieces. Click to lift the lock."
                   : "Lock Generate: hold the live rebuild while you adjust several settings, then Generate once.");
        if (locked) GUI.backgroundColor = LockedTint;
        if (GUILayout.Button(content, EditorStyles.toolbarButton, GUILayout.Width(70)))
            Locked = !locked;
        GUI.backgroundColor = prev;
    }
}
