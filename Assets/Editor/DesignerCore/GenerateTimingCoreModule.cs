using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR

/// <summary>
/// [GenerateTimingDbg] temporary — how long each step of a GENERATE (and of Generate Ticked)
/// takes, so the work on needing fewer full GENERATEs starts from what is actually slow.
/// Logged as one line per GENERATE to Logs/Editor.log, plus the slowest rivers, the mesh asset
/// saves and how many log lines the GENERATE wrote. Remove once that work is decided.
/// </summary>
public abstract partial class DesignerCore
{
    protected sealed class GenerateTiming : System.IDisposable
    {
        private static GenerateTiming s_current;

        private readonly string         _what;
        private readonly GenerateTiming _outer;
        private readonly System.Diagnostics.Stopwatch _total = System.Diagnostics.Stopwatch.StartNew();
        private readonly System.Diagnostics.Stopwatch _step  = System.Diagnostics.Stopwatch.StartNew();
        private readonly List<(string name, double ms)> _steps = new();
        private readonly Dictionary<string, List<(string name, double ms)>> _pieces = new();
        private int    _logLines;
        private int    _meshSaves, _meshVerts;
        private double _meshSaveMs;

        public GenerateTiming(string what)
        {
            _what     = what;
            _outer    = s_current;
            s_current = this;
            Application.logMessageReceived += CountLogLine;        }

        private void CountLogLine(string condition, string stackTrace, LogType type) => _logLines++;

        /// <summary>Ends the step running since the last one (or the start), under this name.</summary>
        public void Step(string name)
        {
            _steps.Add((name, _step.Elapsed.TotalMilliseconds));            _step.Restart();
        }

        /// <summary>One piece inside a step (a river), listed with the slowest of its group.</summary>
        public void Piece(string group, string name, System.Diagnostics.Stopwatch watch)
        {
            if (!_pieces.TryGetValue(group, out var list)) _pieces[group] = list = new();
            list.Add((name, watch.Elapsed.TotalMilliseconds));        }

        internal static void NoteMeshSave(System.Diagnostics.Stopwatch watch, Mesh saved)
        {
            var t = s_current;
            if (t == null) return;
            t._meshSaves++;
            t._meshSaveMs += watch.Elapsed.TotalMilliseconds;
            if (saved != null) t._meshVerts += saved.vertexCount;
        }

        public void Dispose()
        {
            Application.logMessageReceived -= CountLogLine;
            if (s_current == this) s_current = _outer;

            double total = _total.Elapsed.TotalMilliseconds;
            double rest  = total - _steps.Sum(s => s.ms);
            string steps = string.Join(", ", _steps.Select(s => $"{s.name} {s.ms:F0}"));
            string top   = string.Join(", ", _steps.OrderByDescending(s => s.ms).Take(5).Select(s => $"{s.name} {s.ms:F0}"));

            Debug.Log($"[GenerateTimingDbg] {_what} took {total:F0} ms. Slowest: {top}. " +
                      $"Mesh asset saves: {_meshSaves} in {_meshSaveMs:F0} ms ({_meshVerts} vertices). " +
                      $"Log lines written: {_logLines}. Every step: {steps}, not in a step {rest:F0}.");

            foreach (var kv in _pieces)
            {
                var    list   = kv.Value;
                string slow   = string.Join(", ", list.OrderByDescending(p => p.ms).Take(8).Select(p => $"{p.name} {p.ms:F0}"));
                Debug.Log($"[GenerateTimingDbg] {_what} — {kv.Key}: {list.Count} in {list.Sum(p => p.ms):F0} ms. Slowest: {slow}.");
            }

            // What the editor still does after the GENERATE itself (the scene redraw, imports...).
            var    started = _total;
            string what    = _what;
            EditorApplication.delayCall += () =>
                Debug.Log($"[GenerateTimingDbg] {what}: editor free again {started.Elapsed.TotalMilliseconds:F0} ms after it started.");
        }
    }

    /// <summary>A mesh asset written during a timed GENERATE: counted with its time.</summary>
    protected static void NoteMeshSave(System.Diagnostics.Stopwatch watch, Mesh saved)
        => GenerateTiming.NoteMeshSave(watch, saved);
}

#endif
