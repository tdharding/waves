using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — GENERATE and Lock Generate, the lock beside it. While the lock is
/// on, edits only change the designer's data: moving wall nodes, value fields and every other
/// live rebuild of a piece leave the scene as it is.
///
/// Every rebuild held back goes on the Changes list, one entry per piece, and turns GENERATE
/// amber. Clicking amber GENERATE opens the list grouped by kind (Walls, Pipes...): tick what to
/// build and Generate Ticked runs only those rebuilds — the same ones live editing would have run
/// — or Generate Everything runs the full GENERATE. The list is kept per data asset through
/// lifting the lock, recompiles and restarts, until its entries are generated. The lock itself is
/// remembered across restarts, each designer its own.
///
/// What each designer gives: where it keeps the lock and the list, the kinds of rebuild it holds
/// (its group and order on the list, its label, how to run it again), and its full GENERATE.
/// Rebuilds of the core's own pieces (walls) are listed and run here, for every designer.
///
/// A live rebuild is held with <c>if (HeldByGenerateLock("Kind", piece?.id)) return;</c> at its top.
/// </summary>
public abstract partial class DesignerCore
{
    // ─────────────────────────────────────────────
    // WHAT EACH DESIGNER GIVES
    // ─────────────────────────────────────────────

    /// <summary>The EditorPrefs key the lock is kept under.</summary>
    protected abstract string GenerateLockedPrefKey { get; }

    /// <summary>The EditorPrefs key the Changes list is kept under, before the data asset's GUID.</summary>
    protected abstract string GenerateChangesPrefPrefix { get; }

    /// <summary>A kind of held rebuild's group on the Changes list and the order Generate Ticked runs it in. False when it isn't one of the designer's.</summary>
    protected abstract bool TryGetHeldChangeKind(string kind, out string group, out int order);

    /// <summary>The Changes list's groups, top to bottom. Must include "Walls" for the core's walls.</summary>
    protected abstract IReadOnlyList<string> HeldChangeGroups { get; }

    /// <summary>What a held rebuild of the designer's own reads as on the Changes list.</summary>
    protected abstract string HeldChangeLabel(HeldChange c);

    /// <summary>Runs one held rebuild of the designer's own against the data as it stands now. A deleted piece is skipped.</summary>
    protected abstract void RunHeldChange(HeldChange c);

    /// <summary>The designer's full GENERATE — Generate Everything, and a ticked "Needs full GENERATE".</summary>
    protected abstract void GenerateEverything();

    /// <summary>
    /// Whether ticking this entry has to run the full GENERATE instead of its own rebuild:
    /// everything in "Needs full GENERATE", and whatever else the designer says.
    /// </summary>
    protected virtual bool NeedsFullGenerate(HeldChange c) => HeldChangeGroup(c) == FullGenerateGroup;

    /// <summary>
    /// Run after Generate Ticked has run every ticked entry, inside the same undo step, for
    /// rebuilds the designer gathers up and does in one go (Level Select's rivers).
    /// </summary>
    protected virtual void GenerateHeldBatch() { }

    /// <summary>What the designer's log lines start with.</summary>
    protected virtual string DesignerLogTag => "[Designer]";

    // ─────────────────────────────────────────────
    // THE LOCK
    // ─────────────────────────────────────────────

    protected bool GenerateLocked
    {
        get => EditorPrefs.GetBool(GenerateLockedPrefKey, false);
        set => EditorPrefs.SetBool(GenerateLockedPrefKey, value);
    }

    // Set while Generate (or Generate Ticked) runs, so the rebuilds it calls go through.
    private bool _generateLockBypass;

    protected readonly struct GenerateLockBypassScope : System.IDisposable
    {
        private readonly DesignerCore _window;
        private readonly bool _was;
        public GenerateLockBypassScope(DesignerCore window)
        {
            _window = window;
            _was    = window._generateLockBypass;
            window._generateLockBypass = true;
        }
        public void Dispose() => _window._generateLockBypass = _was;
    }

    // ─────────────────────────────────────────────
    // THE CHANGES LIST
    // ─────────────────────────────────────────────

    // One held rebuild: the rebuild's name, the piece it was for ("" = all of them), and any
    // setting it was called with. Stored as "kind|id|extra" lines in EditorPrefs.
    protected readonly struct HeldChange
    {
        public readonly string kind, id, extra;
        public HeldChange(string kind, string id, string extra) { this.kind = kind; this.id = id ?? ""; this.extra = extra ?? ""; }
        public string Key => kind + "|" + id + "|" + extra;
        public static HeldChange Parse(string key)
        {
            var p = key.Split('|');
            return new HeldChange(p[0], p.Length > 1 ? p[1] : "", p.Length > 2 ? p[2] : "");
        }
    }

    // The core's own pieces' rebuilds, for every designer: their group and run order.
    private static readonly Dictionary<string, (string group, int order)> CoreHeldChangeKinds = new()
    {
        { "RebuildWall", ("Walls", 8) },
        { "RebuildPipe", ("Pipes", 8) },
        { WallTowersKind, ("Towers", 8) },            // WallCoreModule.cs — a wall's towers on their own
        { ComplexityHeldKind, ("Complexity", 10) },   // ComplexityCoreModule.cs — rebuilt on its own, no full GENERATE
    };

    // Changes only a full GENERATE brings in. Ticking any entry in this group runs the full
    // GENERATE. (Level Select's rivers, arenas, lakes and node heights no longer go here: they
    // are generated on their own.)
    protected const string FullGenerateKind  = "FullGenerate";
    protected const string FullGenerateGroup = "Needs full GENERATE";

    private List<string> _heldChanges;
    private string       _heldChangesKey;

    // Kept per data asset, so another world's held-back edits don't turn this one amber.
    private string HeldChangesPrefKey
    {
        get
        {
            var    data = DesignDataAsset;   // not DesignData: Level Select's is a workspace copy with no file
            string guid = data != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(data)) : null;
            return string.IsNullOrEmpty(guid) ? null : GenerateChangesPrefPrefix + guid;
        }
    }

    protected List<string> HeldChanges
    {
        get
        {
            string key = HeldChangesPrefKey;
            if (_heldChanges == null || key != _heldChangesKey)
            {
                _heldChangesKey = key;
                string saved = key != null ? EditorPrefs.GetString(key, "") : "";
                _heldChanges = saved.Split('\n').Where(s => s.Length > 0).ToList();
            }
            return _heldChanges;
        }
    }

    private void SaveHeldChanges()
    {
        if (_heldChangesKey == null) return;
        if (_heldChanges.Count == 0) EditorPrefs.DeleteKey(_heldChangesKey);
        else EditorPrefs.SetString(_heldChangesKey, string.Join("\n", _heldChanges));
    }

    /// <summary>True while edits held back by the lock are waiting: GENERATE shows amber.</summary>
    protected bool GenerateOutOfDate => HeldChanges.Count > 0;

    /// <summary>
    /// True when a live rebuild must wait for GENERATE: the lock is on and this isn't a Generate.
    /// Puts the rebuild on the Changes list — <paramref name="kind"/> is the rebuild, <paramref name="id"/>
    /// the piece ("" for all of them; null when there is no piece, so nothing to list). Put at the
    /// top of a rebuild, before it touches the scene.
    /// </summary>
    protected bool HeldByGenerateLock(string kind, string id = "", string extra = "")
    {
        if (!GenerateLocked || _generateLockBypass) return false;
        if (id != null) AddHeldChange(kind, id, extra);
        return true;
    }

    /// <summary>Puts a rebuild on the Changes list (once), lock or no lock.</summary>
    protected void AddHeldChange(string kind, string id = "", string extra = "")
    {
        string key = new HeldChange(kind, id, extra).Key;
        var list = HeldChanges;
        if (list.Contains(key)) return;
        list.Add(key);
        SaveHeldChanges();
        Repaint();
    }

    /// <summary>Takes one entry off the Changes list: what it waited for has been built.</summary>
    protected void ForgetHeldChange(string kind, string id = "", string extra = "")
    {
        if (!HeldChanges.Remove(new HeldChange(kind, id, extra).Key)) return;
        SaveHeldChanges();
        Repaint();
    }

    /// <summary>Called at the end of a full Generate: everything is up to date.</summary>
    protected void ClearHeldChanges()
    {
        if (HeldChanges.Count == 0) return;
        _heldChanges.Clear();
        SaveHeldChanges();
    }

    // ─────────────────────────────────────────────
    // LABELS AND REPLAY
    // ─────────────────────────────────────────────

    private string HeldChangeGroup(HeldChange c)
    {
        if (TryGetHeldChangeKind(c.kind, out string group, out _)) return group;
        return CoreHeldChangeKinds.TryGetValue(c.kind, out var k) ? k.group : FullGenerateGroup;
    }

    private int HeldChangeOrder(HeldChange c)
    {
        if (TryGetHeldChangeKind(c.kind, out _, out int order)) return order;
        return CoreHeldChangeKinds.TryGetValue(c.kind, out var k) ? k.order : 10;
    }

    private string AnyHeldChangeLabel(HeldChange c)
    {
        if (c.kind == "RebuildWall")
        {
            int i = DesignerWalls.FindIndex(w => w != null && w.wallId == c.id);
            return i >= 0 ? $"Wall {i + 1}" : "Wall (deleted)";
        }
        if (c.kind == WallTowersKind)
        {
            int i = DesignerWalls.FindIndex(w => w != null && w.wallId == c.id);
            return i >= 0 ? $"Wall towers — Wall {i + 1}" : "Wall towers (deleted)";
        }
        if (c.kind == "RebuildPipe")
        {
            int i = DesignerPipes != null ? DesignerPipes.FindIndex(p => p != null && p.pipeId == c.id) : -1;
            return i >= 0 ? $"Pipe {i + 1}" : "Pipe (deleted)";
        }
        if (c.kind == ComplexityHeldKind) return "Complexity — " + ComplexityKindLabel(c.id);
        return HeldChangeLabel(c);
    }

    private void RunAnyHeldChange(HeldChange c)
    {
        switch (c.kind)
        {
            case "RebuildWall": RebuildWall(WallById(c.id)); return;
            case "RebuildPipe": RebuildPipe(PipeById(c.id)); return;
            case WallTowersKind: RebuildWallTowers(WallById(c.id)); return;
            case ComplexityHeldKind:
                if (System.Enum.TryParse(c.id, out ComplexityKind kind)) RebuildComplexityKind(kind);
                return;
        }
        RunHeldChange(c);
    }

    /// <summary>
    /// Generate Ticked: runs the ticked rebuilds, ground first (in each kind's order), as one undo
    /// step, and takes them off the list. A ticked "Needs full GENERATE" entry runs the full
    /// Generate instead, which covers everything.
    /// </summary>
    protected void GenerateHeldChanges(HashSet<string> ticked)
    {
        if (DesignData == null || ticked.Count == 0) return;
        if (!LinkedSceneReadyToGenerate()) return;   // the list stays as it is
        var picked = HeldChanges.Where(ticked.Contains).Select(HeldChange.Parse).ToList();
        if (picked.Exists(NeedsFullGenerate))
        {
            GenerateEverything();
            Repaint();
            return;
        }

        RunHeldChanges(picked, "Generate Ticked", "Generate Changes");
        _heldChanges.RemoveAll(ticked.Contains);
        SaveHeldChanges();
        Debug.Log($"{DesignerLogTag} Generated {picked.Count} change(s); {_heldChanges.Count} still waiting.");
        Repaint();
    }

    /// <summary>
    /// Runs these rebuilds, ground first (in each kind's order), then the designer's batch, as one
    /// undo step, and saves the meshes they wrote. Leaves the Changes list as it is.
    /// </summary>
    private void RunHeldChanges(List<HeldChange> picked, string timingName, string undoName)
    {
        UseComplexity();
        using var genTiming = new GenerateTiming(timingName);   // [GenerateTimingDbg]
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(undoName);
        using (new GenerateLockBypassScope(this))
        {
            foreach (var c in picked.OrderBy(HeldChangeOrder))   // stable: in the order made within a step
            {
                try { RunAnyHeldChange(c); }
                catch (System.Exception ex) { Debug.LogException(ex); }
                genTiming.Step(AnyHeldChangeLabel(c));
            }
            try { GenerateHeldBatch(); }
            catch (System.Exception ex) { Debug.LogException(ex); }
            genTiming.Step("Batch");
        }
        Undo.CollapseUndoOperations(undoGroup);
        genTiming.Step("Undo collapse");

        AssetDatabase.SaveAssets();   // the meshes the rebuilds wrote, as Generate does
        genTiming.Step("Save assets");
    }

    // ─────────────────────────────────────────────
    // GUI
    // ─────────────────────────────────────────────

    /// <summary>
    /// The GENERATE row: the button — amber "GENERATE LIST ▾" while changes are waiting, which opens
    /// the Changes list — and the lock beside it. <paramref name="generateAll"/> is the designer's
    /// own GENERATE, run when nothing is waiting. Greyed, with a line saying why, while the data's
    /// linked scene isn't the open one. Returns whether GENERATE could run, for the buttons under it.
    /// </summary>
    protected bool DrawGenerateRow(bool canGenerate, string label, string tooltip, System.Action generateAll)
    {
        if (!LinkedSceneIsOpen)
        {
            DrawLinkedSceneNotOpenLine();
            canGenerate = false;
        }

        // Amber: changes are waiting (held by Lock Generate, or needing a full GENERATE) — clicking opens the Changes list.
        bool outOfDate = GenerateOutOfDate;
        var prevColor = GUI.backgroundColor;
        using (var row = BeginPanelRow())
        {
            GUI.enabled = canGenerate;
            GUI.backgroundColor = !canGenerate ? Color.gray
                                : outOfDate    ? new Color(1f, 0.7f, 0.2f)
                                :                new Color(0.4f, 1f, 0.5f);
            if (row.Button(new GUIContent(outOfDate ? "GENERATE LIST ▾" : label,
                    outOfDate ? "Edits made while Generate was locked are waiting. Click to pick which to generate." : tooltip),
                    height: 30))
            {
                if (outOfDate) ShowGenerateChangesPopup(GUILayoutUtility.GetLastRect());
                else           generateAll?.Invoke();
            }
            GUI.backgroundColor = prevColor;
            row.Fit(REGENERATE_BUTTON_W);
            if (GUILayout.Button(new GUIContent("▾", "Regenerate: tick pieces to build again, changed or not."),
                    GUILayout.Width(REGENERATE_BUTTON_W), GUILayout.Height(30)))
                ShowRegeneratePopup(GUILayoutUtility.GetLastRect());
            GUI.enabled = true;
            row.Fit(GENERATE_LOCK_W);
            DrawGenerateLockButton();
        }
        return canGenerate;
    }

    protected const float GENERATE_LOCK_W = 78f;

    /// <summary>The lock toggle drawn beside GENERATE.</summary>
    protected void DrawGenerateLockButton()
    {
        bool locked = GenerateLocked;
        var icon    = EditorGUIUtility.IconContent(locked ? "IN LockButton on" : "IN LockButton").image;
        var content = new GUIContent(locked ? " Locked" : " Lock", icon,
            locked ? "Generate is locked: edits change the data only and go on the Changes list. GENERATE still works. Click to lift the lock."
                   : "Lock Generate: hold every live rebuild (moving walls, pipes, value edits...) until GENERATE.");

        var prev = GUI.backgroundColor;
        if (locked) GUI.backgroundColor = new Color(1f, 0.75f, 0.3f);
        if (GUILayout.Button(content, GUILayout.Width(GENERATE_LOCK_W), GUILayout.Height(30)))
            GenerateLocked = !locked;
        GUI.backgroundColor = prev;
    }

    /// <summary>Opens the Changes list under amber GENERATE.</summary>
    protected void ShowGenerateChangesPopup(Rect buttonRect)
        => PopupWindow.Show(buttonRect, new GenerateChangesPopup(this));

    private class GenerateChangesPopup : PopupWindowContent
    {
        private readonly DesignerCore  _window;
        private readonly HashSet<string> _ticked;
        private readonly HashSet<string> _open = new();
        private Vector2 _scroll;

        public GenerateChangesPopup(DesignerCore window)
        {
            _window = window;
            _ticked = new HashSet<string>(window.HeldChanges);   // everything ticked to start with
        }

        public override Vector2 GetWindowSize()
        {
            int rows = 4 + _window.HeldChanges.Select(k => _window.HeldChangeGroup(HeldChange.Parse(k))).Distinct().Count();
            foreach (var g in _open) rows += _window.HeldChanges.Count(k => _window.HeldChangeGroup(HeldChange.Parse(k)) == g);
            return new Vector2(340, Mathf.Min(520, rows * 21 + 30));
        }

        public override void OnGUI(Rect rect)
        {
            var changes = _window.HeldChanges;
            if (changes.Count == 0 || _window.DesignData == null) { editorWindow.Close(); return; }

            EditorGUILayout.LabelField("Changes waiting", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            var byGroup = changes.Select(HeldChange.Parse).GroupBy(_window.HeldChangeGroup).ToDictionary(g => g.Key, g => g.ToList());
            var groups  = _window.HeldChangeGroups.ToList();
            foreach (string extra in byGroup.Keys)   // a group the designer forgot still shows, last
                if (!groups.Contains(extra)) groups.Add(extra);

            foreach (string group in groups)
            {
                if (!byGroup.TryGetValue(group, out var items)) continue;

                EditorGUILayout.BeginHorizontal();
                bool all  = items.TrueForAll(c => _ticked.Contains(c.Key));
                bool some = items.Exists(c => _ticked.Contains(c.Key));
                EditorGUI.showMixedValue = some && !all;
                bool tick = EditorGUILayout.Toggle(all, GUILayout.Width(16));
                EditorGUI.showMixedValue = false;
                if (tick != all)
                    foreach (var c in items) { if (tick) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }

                bool open = _open.Contains(group);
                bool nowOpen = EditorGUILayout.Foldout(open, $"{group} ({items.Count})", true);
                if (nowOpen != open) { if (nowOpen) _open.Add(group); else _open.Remove(group); }
                EditorGUILayout.EndHorizontal();

                if (!nowOpen) continue;
                foreach (var c in items)
                {
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(20);
                    bool on    = _ticked.Contains(c.Key);
                    bool nowOn = EditorGUILayout.ToggleLeft(_window.AnyHeldChangeLabel(c), on);
                    if (nowOn != on) { if (nowOn) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();

            GUILayout.FlexibleSpace();
            EditorGUILayout.BeginHorizontal();
            GUI.enabled = _ticked.Count > 0;
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(1f, 0.7f, 0.2f);
            if (GUILayout.Button($"Generate Ticked ({_ticked.Count})", GUILayout.Height(24)))
            {
                var ticked = new HashSet<string>(_ticked);
                var window = _window;
                editorWindow.Close();
                EditorApplication.delayCall += () => { if (window != null) window.GenerateHeldChanges(ticked); };
            }
            GUI.enabled = true;
            GUI.backgroundColor = new Color(0.4f, 1f, 0.5f);
            if (GUILayout.Button("Generate Everything", GUILayout.Height(24)))
            {
                var window = _window;
                editorWindow.Close();
                EditorApplication.delayCall += () =>
                {
                    if (window == null || window.DesignData == null) return;
                    if (!window.LinkedSceneReadyToGenerate()) return;
                    window.GenerateEverything();
                    window.Repaint();
                };
            }
            GUI.backgroundColor = prev;
            EditorGUILayout.EndHorizontal();

            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseDown)
                editorWindow.Repaint();
        }
    }
}

#endif
