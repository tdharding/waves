using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// What is keeping the editor busy, and the switches to stop it.
///
/// Open Shader Graph windows animate their previews all the time, and while any are open the Scene
/// and Game views redraw about thirty times a second — that is what ran the laptop hot. The tuners
/// push their numbers every editor tick while Apply Live is on. This window counts both and turns
/// them off without having to hunt through the docked tabs.
/// </summary>
public class EditorLoadMonitor : EditorWindow
{
    [MenuItem("Tools/Testing/Editor Load Monitor", false, 920)]
    public static void Open() => GetWindow<EditorLoadMonitor>("Load Monitor");

    const string ShaderGraphWindowType = "MaterialGraphEditWindow";

    Vector2 _scroll;
    string  _lastState;

    // Polled ten times a second, but the window only redraws when something it shows has changed.
    // A monitor that repainted constantly would be part of the problem it is watching for.
    void OnInspectorUpdate()
    {
        string state = DescribeState();
        if (state == _lastState) return;
        _lastState = state;
        Repaint();
    }

    void OnFocus() => Repaint();

    // ─────────────────────────────────────────────────────────────
    // The tuners it lists
    // ─────────────────────────────────────────────────────────────

    /// <summary>One kind of tuner window: its name and its Apply Live switch.</summary>
    sealed class TunerKind
    {
        public string                               Name;
        public Func<EditorWindow[], EditorWindow[]> Open;      // picks this kind out of all open windows
        public Func<EditorWindow, bool>             GetLive;
        public Action<EditorWindow, bool>           SetLive;
        public Func<EditorWindow, string>           Note;      // shown after the name, or null
    }

    static TunerKind Kind<T>(string name, Func<T, bool> get, Action<T, bool> set,
                             Func<T, string> note = null) where T : EditorWindow => new TunerKind
    {
        Name    = name,
        Open    = all => all.Where(w => w is T).ToArray(),
        GetLive = w => get((T)w),
        SetLive = (w, on) => set((T)w, on),
        Note    = note == null ? (Func<EditorWindow, string>)(_ => null) : w => note((T)w),
    };

    // Listed in the order of the Tools menu: Tuners, then Level Design, Rendering, Characters.
    static readonly TunerKind[] Tuners =
    {
        Kind<LevelSelectRiverTuner>("Level Select River Tuner",        t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<NomKabarStructureMaterialTuner>("NomKabar Structure Material", t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<LevelSelectLandscapeTuner>("Level Select Landscape",      t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<LandscapeMapsTuner>("Landscape Maps Tuner",               t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<LevelSelectLightingWindow>("Level Select Lighting",       t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<WaveEffectsLiveTuner>("Wave Effects Tuner",               t => t.ApplyLive, (t, on) => t.ApplyLive = on,
                                   t => t.TunerActive ? null : "inactive until Load"),
        Kind<SkyboxGeneratorWindow>("Skybox Generator",                t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<GatePuzzleTuner>("Gate Puzzle Tuner",                     t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<DoorwayTuner>("Doorway Tuner",                            t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<MapTuner>("Map Tuner",                                    t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<LevelSelectBoatControlTuner>("Boat Control Tuner",        t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<LevelSelectSonarTuner>("Sonar Tuner",                     t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<RendererTuner>("Renderer Tuner",                          t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<AngelBehaviourTuner>("Angel Behaviour Tuner",             t => t.ApplyLive, (t, on) => t.ApplyLive = on),
        Kind<AngelCameraTuner>("Angel Camera Tuner",                   t => t.ApplyLive, (t, on) => t.ApplyLive = on),
    };

    // One search of the open windows per poll, shared by the graph count and every tuner kind.
    static EditorWindow[] AllWindows() =>
        Resources.FindObjectsOfTypeAll<EditorWindow>().Where(w => w != null).ToArray();

    static List<EditorWindow> ShaderGraphWindows(EditorWindow[] all) =>
        all.Where(w => w.GetType().Name == ShaderGraphWindowType).ToList();

    static string DescribeState()
    {
        var all = AllWindows();
        return string.Join("|",
            ShaderGraphWindows(all).Select(w => w.titleContent.text + w.hasUnsavedChanges)
            .Concat(Tuners.SelectMany(k => k.Open(all).Select(w => k.Name + k.GetLive(w) + k.Note(w)))));
    }

    void OnGUI()
    {
        var all = AllWindows();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        DrawShaderGraphs(all);
        EditorGUILayout.Space(12);
        DrawTuners(all);
        EditorGUILayout.EndScrollView();
    }

    // ─────────────────────────────────────────────────────────────
    // Shader Graph windows
    // ─────────────────────────────────────────────────────────────

    void DrawShaderGraphs(EditorWindow[] all)
    {
        var graphs = ShaderGraphWindows(all);

        EditorGUILayout.LabelField($"Shader Graph windows open: {graphs.Count}", EditorStyles.boldLabel);

        if (graphs.Count == 0)
        {
            EditorGUILayout.HelpBox("None open.", MessageType.None);
            return;
        }

        EditorGUILayout.HelpBox(
            "While any Shader Graph window is open, the Scene and Game views keep redrawing. " +
            "Close them when you are not editing a graph.", MessageType.Warning);

        foreach (var w in graphs)
        {
            string name = w.titleContent.text.TrimEnd('*').Trim();
            EditorGUILayout.LabelField("•  " + name + (w.hasUnsavedChanges ? "   (unsaved changes)" : ""));
        }

        int unsaved = graphs.Count(w => w.hasUnsavedChanges);
        if (GUILayout.Button($"Close all ({graphs.Count})", GUILayout.Height(24)))
            // After this draw, not during it: closing windows mid-layout breaks the layout pass.
            EditorApplication.delayCall += () => CloseGraphs(graphs);

        if (unsaved > 0)
        {
            string it = unsaved == 1 ? "it" : "them";
            EditorGUILayout.HelpBox(
                $"{unsaved} with unsaved changes will be left open by Close all. " +
                $"Save or close {it} in the graph window itself.", MessageType.Info);
        }
    }

    static void CloseGraphs(List<EditorWindow> graphs)
    {
        // A graph with unsaved changes is never closed from here. Closing it by code bypasses the
        // window's own Save / Discard prompt, and an edit lost at the press of a tidy-up button is
        // a far worse outcome than a window left open.
        foreach (var w in graphs)
            if (w != null && !w.hasUnsavedChanges) w.Close();
    }

    // ─────────────────────────────────────────────────────────────
    // Tuners
    // ─────────────────────────────────────────────────────────────

    void DrawTuners(EditorWindow[] all)
    {
        var open = Tuners.Select(k => (kind: k, windows: k.Open(all))).Where(o => o.windows.Length > 0).ToList();

        int count = open.Sum(o => o.windows.Length);
        int live  = open.Sum(o => o.windows.Count(o.kind.GetLive));

        EditorGUILayout.LabelField($"Tuners open: {count}   Applying live: {live}", EditorStyles.boldLabel);

        if (count == 0)
        {
            EditorGUILayout.HelpBox("No tuners open.", MessageType.None);
            return;
        }

        foreach (var (kind, windows) in open)
            foreach (var w in windows)
            {
                bool was = kind.GetLive(w);
                bool on  = TunerRow(kind.Name, was, kind.Note(w));
                if (on != was) kind.SetLive(w, on);
            }

        EditorGUILayout.Space(4);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("All Apply Live On",  GUILayout.Height(24))) SetAll(true);
            if (GUILayout.Button("All Apply Live Off", GUILayout.Height(24))) SetAll(false);
        }
    }

    static bool TunerRow(string name, bool applyLive, string note)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField(name + (note != null ? $"   ({note})" : ""));
            return GUILayout.Toggle(applyLive, "Apply Live", EditorStyles.miniButton, GUILayout.Width(80));
        }
    }

    static void SetAll(bool on)
    {
        var all = AllWindows();
        foreach (var kind in Tuners)
            foreach (var w in kind.Open(all))
                if (kind.GetLive(w) != on) kind.SetLive(w, on);
    }
}
