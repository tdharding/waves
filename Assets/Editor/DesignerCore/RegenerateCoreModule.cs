using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// The designers' shared core — Regenerate, the ▾ beside GENERATE. It opens a panel listing every
/// piece the designer can build on its own, changed or not, grouped by kind (Rivers, Walls...):
/// each group folds out to a tick per piece, with a tick on the heading for all of them.
/// Regenerate Ticked builds the ticked pieces the same way Generate Ticked builds a Changes list
/// entry (ground first, one undo step), and takes any entry for those pieces off the Changes list.
/// The ticks start clear each time the panel opens.
///
/// What each designer gives: its pieces, in order, each under its group and as the rebuild that
/// builds it (a Changes list entry). The walls and pipes are the core's own (AddCoreRegeneratePieces).
/// </summary>
public abstract partial class DesignerCore
{
    /// <summary>One piece on the Regenerate panel: its group, and the rebuild that builds it.</summary>
    protected readonly struct RegeneratePiece
    {
        public readonly string     group;
        public readonly HeldChange change;
        public RegeneratePiece(string group, string kind, string id, string extra = "")
        {
            this.group  = group;
            this.change = new HeldChange(kind, id, extra);
        }
    }

    /// <summary>
    /// Every piece the designer can build again on its own, in the order the panel lists them
    /// (groups show in the order they first come up). Call AddCoreRegeneratePieces where the walls
    /// and pipes go.
    /// </summary>
    protected abstract void AddRegeneratePieces(List<RegeneratePiece> pieces);

    protected const float REGENERATE_BUTTON_W = 24f;

    /// <summary>The core's walls and pipes, for the Regenerate panel.</summary>
    protected void AddCoreRegeneratePieces(List<RegeneratePiece> pieces)
    {
        var walls = DesignerWalls;
        if (walls != null)
            foreach (var w in walls)
                if (w != null && !string.IsNullOrEmpty(w.wallId)) pieces.Add(new RegeneratePiece("Walls", "RebuildWall", w.wallId));
        var pipes = DesignerPipes;
        if (pipes != null)
            foreach (var p in pipes)
                if (p != null && !string.IsNullOrEmpty(p.pipeId)) pieces.Add(new RegeneratePiece("Pipes", "RebuildPipe", p.pipeId));
    }

    /// <summary>
    /// Regenerate Ticked: builds these pieces as they stand, whether or not anything changed, and
    /// takes the Changes list's entries for them off it.
    /// </summary>
    private void RegeneratePicked(List<HeldChange> picked)
    {
        if (DesignData == null || picked.Count == 0) return;
        if (!LinkedSceneReadyToGenerate()) return;   // the list stays as it is
        RunHeldChanges(picked, "Regenerate Ticked", "Regenerate");

        // The same piece's entry, whatever setting it was held with.
        var built = new HashSet<string>(picked.Select(c => c.kind + "|" + c.id));
        int before = HeldChanges.Count;
        _heldChanges.RemoveAll(k => { var c = HeldChange.Parse(k); return built.Contains(c.kind + "|" + c.id); });
        if (_heldChanges.Count != before) SaveHeldChanges();

        Debug.Log($"{DesignerLogTag} Regenerated {picked.Count} piece(s); {_heldChanges.Count} change(s) still waiting.");
        Repaint();
    }

    /// <summary>Opens the Regenerate panel under the ▾ beside GENERATE.</summary>
    protected void ShowRegeneratePopup(Rect buttonRect)
    {
        var pieces = new List<RegeneratePiece>();
        if (DesignData != null) AddRegeneratePieces(pieces);
        PopupWindow.Show(buttonRect, new RegeneratePopup(this, pieces));
    }

    private class RegeneratePopup : PopupWindowContent
    {
        private readonly DesignerCore    _window;
        private readonly List<string>    _groups = new();
        private readonly Dictionary<string, List<HeldChange>> _byGroup = new();
        private readonly Dictionary<string, string>           _labels  = new();
        private readonly HashSet<string> _ticked = new();
        private readonly HashSet<string> _open   = new();
        private Vector2 _scroll;

        public RegeneratePopup(DesignerCore window, List<RegeneratePiece> pieces)
        {
            _window = window;
            foreach (var p in pieces)
            {
                string key = p.change.Key;
                if (_labels.ContainsKey(key)) continue;
                if (!_byGroup.TryGetValue(p.group, out var items))
                {
                    _byGroup[p.group] = items = new List<HeldChange>();
                    _groups.Add(p.group);
                }
                items.Add(p.change);
                _labels[key] = window.AnyHeldChangeLabel(p.change);
            }
        }

        public override Vector2 GetWindowSize()
        {
            int rows = 3 + _groups.Count;
            foreach (var g in _open) rows += _byGroup[g].Count;
            return new Vector2(340, Mathf.Min(560, rows * 21 + 30));
        }

        public override void OnGUI(Rect rect)
        {
            if (_window == null || _window.DesignData == null) { editorWindow.Close(); return; }

            EditorGUILayout.LabelField("Regenerate", EditorStyles.boldLabel);
            if (_groups.Count == 0) EditorGUILayout.LabelField("Nothing to build yet.", EditorStyles.miniLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            foreach (string group in _groups)
            {
                var items = _byGroup[group];

                EditorGUILayout.BeginHorizontal();
                bool all  = items.TrueForAll(c => _ticked.Contains(c.Key));
                bool some = items.Exists(c => _ticked.Contains(c.Key));
                EditorGUI.showMixedValue = some && !all;
                bool tick = EditorGUILayout.Toggle(all, GUILayout.Width(16));
                EditorGUI.showMixedValue = false;
                if (tick != all)
                    foreach (var c in items) { if (tick) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }

                bool open    = _open.Contains(group);
                bool nowOpen = EditorGUILayout.Foldout(open, $"{group} ({items.Count})", true);
                if (nowOpen != open) { if (nowOpen) _open.Add(group); else _open.Remove(group); }
                EditorGUILayout.EndHorizontal();

                if (!nowOpen) continue;
                foreach (var c in items)
                {
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(20);
                    bool on    = _ticked.Contains(c.Key);
                    bool nowOn = EditorGUILayout.ToggleLeft(_labels[c.Key], on);
                    if (nowOn != on) { if (nowOn) _ticked.Add(c.Key); else _ticked.Remove(c.Key); }
                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();

            GUILayout.FlexibleSpace();
            GUI.enabled = _ticked.Count > 0;
            var prev = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.4f, 1f, 0.5f);
            if (GUILayout.Button($"Regenerate Ticked ({_ticked.Count})", GUILayout.Height(24)))
            {
                // In the panel's order, which Generate's run order then sorts ground first.
                var picked = _groups.SelectMany(g => _byGroup[g]).Where(c => _ticked.Contains(c.Key)).ToList();
                var window = _window;
                editorWindow.Close();
                EditorApplication.delayCall += () => { if (window != null) window.RegeneratePicked(picked); };
            }
            GUI.backgroundColor = prev;
            GUI.enabled = true;

            if (Event.current.type == EventType.MouseMove || Event.current.type == EventType.MouseDown)
                editorWindow.Repaint();
        }
    }
}

#endif
