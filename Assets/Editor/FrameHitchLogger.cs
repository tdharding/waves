using System.Collections.Generic;
using System.Linq;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;

/// <summary>
/// DEBUG (temporary): finds the stagger — the picture running smoothly, then skipping forward.
/// In play mode, every frame that takes over <see cref="HitchMs"/>, or that comes a long gap after
/// the one before, is written to Editor.log as "[Hitch]" with what took the time in that frame.
/// Every 10 s a "[Hitch] summary" line. Remove once the stagger is found.
/// </summary>
[InitializeOnLoad]
static class FrameHitchLogger
{
    const double HitchMs    = 45.0;
    const int    MaxLogged  = 60;     // per play session
    const double SummaryGap = 10.0;

    static readonly (string label, string marker)[] Engine =
    {
        ("PlayerLoop",          "PlayerLoop"),
        ("Editor",              "EditorLoop"),
        ("Scripts Update",      "Update.ScriptRunBehaviourUpdate"),
        ("Scripts LateUpdate",  "PreLateUpdate.ScriptRunBehaviourLateUpdate"),
        ("Scripts FixedUpdate", "FixedUpdate.ScriptRunBehaviourFixedUpdate"),
        ("Physics",             "FixedUpdate.PhysicsFixedUpdate"),
        ("Rendering",           "PostLateUpdate.FinishFrameRendering"),
        ("Waiting on GPU",      "Gfx.WaitForPresentOnGfxThread"),
        ("Waiting on render thread", "Gfx.WaitForRenderThread"),
        ("GC.Collect",          "GC.Collect"),
        ("Shader compile",      "Shader.CreateGPUProgram"),
        ("Shader compile (warm)", "CreateGPUProgram"),
        ("Asset loading",       "Loading.ReadObject"),
        ("Resources unload",    "UnloadUnusedAssetsImmediate"),
        ("Editor repaint",      "EditorLoop.RepaintAll"),
        ("Inspector update",    "Inspector.Update"),
        ("GUIView repaint",     "GUIView.RepaintImmediately"),
    };

    // Markers taken by name, for what the editor does outside the game loop.
    static readonly string[] EditorKeywords =
    {
        "Editor", "GUI", "Repaint", "Paint", "Inspector", "SceneView", "Scene", "Gizmo", "Handles",
        "Gfx.", "Present", "Camera.Render", "RenderView", "PlayModeView", "GameView", "Window",
        "FinishFrameRendering", "Render Camera", "RenderSingleCamera",
    };

    struct Rec { public string Label; public ProfilerRecorder R; public bool Parent; }

    static readonly List<Rec> s_recs = new List<Rec>();
    static ProfilerRecorder s_main, s_gcBytes;
    static int    s_lastFrame = -1;
    static double s_lastFrameTime;
    static double s_playStart, s_nextSummary, s_nextRescan;
    static int    s_logged, s_frames, s_hitches, s_warpFrames, s_warpHitches;
    static double s_sumMs, s_worstMs, s_warpSumMs;

    // GPU: the whole frame (FrameTimingManager) and the warp's own passes (their samplers).
    static readonly FrameTiming[] s_ft = new FrameTiming[1];
    static double s_gpuOnSum, s_gpuOffSum, s_warpGpuSum;
    static int    s_gpuOnN, s_gpuOffN, s_warpGpuN;

    static double GpuFrameMs()
    {
        FrameTimingManager.CaptureFrameTimings();
        return FrameTimingManager.GetLatestTimings(1, s_ft) > 0 ? s_ft[0].gpuFrameTime : -1;
    }

    static float WarpGpuMs(out float mask, out float grow, out float warp)
    {
        mask = RendererPresetPowerWarpPass.MaskSampler.gpuElapsedTime;
        grow = RendererPresetPowerWarpPass.GrowSampler.gpuElapsedTime;
        warp = RendererPresetPowerWarpPass.WarpSampler.gpuElapsedTime;
        return mask + grow + warp;
    }
    static readonly List<string> s_hitchTimes = new List<string>();

    static FrameHitchLogger()
    {
        EditorApplication.playModeStateChanged += OnPlayMode;
        if (EditorApplication.isPlaying) Begin();   // a domain reload in play
    }

    static void OnPlayMode(PlayModeStateChange s)
    {
        if (s == PlayModeStateChange.EnteredPlayMode) Begin();
        else if (s == PlayModeStateChange.ExitingPlayMode) End();
    }

    static void Begin()
    {
        End();
        s_main    = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 4);
        s_gcBytes = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 4);
        Scan();
        s_lastFrame = -1;
        s_playStart = EditorApplication.timeSinceStartup;
        s_nextSummary = s_playStart + SummaryGap;
        s_nextRescan  = s_playStart + 3.0;   // scripts only register their markers once they have run
        s_logged = 0;
        ResetSummary();
        EditorApplication.update += Tick;
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
            "[Hitch] logger on — {0} recorders; logs frames over {1} ms; GPU recorder supported {2}, " +
            "graphics {3} ({4}), screen {5}x{6}, vSync {7}, target frame rate {8}",
            s_recs.Count, HitchMs, SystemInfo.supportsGpuRecorder, SystemInfo.graphicsDeviceName,
            SystemInfo.graphicsDeviceType, Screen.width, Screen.height, QualitySettings.vSyncCount,
            Application.targetFrameRate);
        LogOpenWindows();
    }

    // Every editor window open, and whether it is the tab showing in its dock (only those draw).
    static void LogOpenWindows()
    {
        var sb = new StringBuilder("[Hitch] open editor windows (* = the tab showing):");
        var parentField = typeof(EditorWindow).GetField("m_Parent",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        foreach (var w in Resources.FindObjectsOfTypeAll<EditorWindow>())
        {
            if (w == null) continue;
            bool showing = false;
            var parent = parentField?.GetValue(w);
            var actual = parent?.GetType().GetProperty("actualView",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic)?.GetValue(parent);
            if (actual == (object)w) showing = true;
            sb.AppendFormat("\n    {0}{1} ({2})", showing ? "* " : "  ", w.titleContent.text, w.GetType().Name);
        }
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", sb.ToString());
    }

    static void End()
    {
        EditorApplication.update -= Tick;
        foreach (var r in s_recs) r.R.Dispose();
        s_recs.Clear();
        if (s_main.Valid) s_main.Dispose();
        if (s_gcBytes.Valid) s_gcBytes.Dispose();
    }

    static void Scan()
    {
        var have = new HashSet<string>(s_recs.Select(r => r.Label));
        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var byName = new Dictionary<string, ProfilerRecorderHandle>();
        var timed  = new HashSet<string>();   // markers measured in time, not counters
        foreach (var h in handles)
        {
            var d = ProfilerRecorderHandle.GetDescription(h);
            if (byName.ContainsKey(d.Name)) continue;
            byName[d.Name] = h;
            if (d.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds) timed.Add(d.Name);
        }

        void Add(string label, ProfilerRecorderHandle h, bool parent)
        {
            if (have.Contains(label)) return;
            have.Add(label);
            var r = new ProfilerRecorder(h, 4);
            r.Start();
            s_recs.Add(new Rec { Label = label, R = r, Parent = parent });
        }

        foreach (var (label, marker) in Engine)
            if (byName.TryGetValue(marker, out var h))
                Add(label, h, label == "PlayerLoop" || label == "Editor" || label == "Rendering");

        foreach (var kv in byName)
        {
            string n = kv.Key;
            if (n.EndsWith("() [Invoke]"))
                Add(n.Replace(" [Invoke]", ""), kv.Value, false);
            else if (timed.Contains(n) && s_recs.Count < 700 && EditorKeywords.Any(k => n.Contains(k)))
                Add(n, kv.Value, false);   // the editor's own drawing — where the stalls are
            else if (n.StartsWith("Fog.") || n.Contains("PowerWarp") || n.Contains("Power Warp"))
                Add(n, kv.Value, false);
        }
    }

    static void ResetSummary()
    {
        s_frames = 0; s_hitches = 0; s_sumMs = 0; s_worstMs = 0;
        s_warpFrames = 0; s_warpHitches = 0; s_warpSumMs = 0;
        s_gpuOnSum = s_gpuOffSum = s_warpGpuSum = 0;
        s_gpuOnN = s_gpuOffN = s_warpGpuN = 0;
        s_hitchTimes.Clear();
    }

    static void Tick()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) return;

        int frame = Time.frameCount;
        double now = EditorApplication.timeSinceStartup;
        if (frame == s_lastFrame) return;

        bool first = s_lastFrame < 0;
        double gapMs = (now - s_lastFrameTime) * 1000.0;
        s_lastFrame = frame;
        s_lastFrameTime = now;
        if (first) return;

        if (now > s_nextRescan) { Scan(); s_nextRescan = double.MaxValue; }

        double mainMs = s_main.Valid ? s_main.LastValue / 1e6 : 0;
        double frameMs = System.Math.Max(mainMs, gapMs);
        bool warp = frame - PowerWarp.LastOnScreenFrame <= 1;
        double gpuMs = GpuFrameMs();
        if (gpuMs > 0)
        {
            if (warp) { s_gpuOnSum += gpuMs; s_gpuOnN++; }
            else      { s_gpuOffSum += gpuMs; s_gpuOffN++; }
        }
        float warpGpu = WarpGpuMs(out _, out _, out _);
        if (warp && warpGpu > 0) { s_warpGpuSum += warpGpu; s_warpGpuN++; }
        s_frames++;
        s_sumMs += frameMs;
        if (warp) { s_warpFrames++; s_warpSumMs += frameMs; }
        if (frameMs > s_worstMs) s_worstMs = frameMs;

        if (frameMs > HitchMs)
        {
            s_hitches++;
            if (warp) s_warpHitches++;
            double t = now - s_playStart;
            s_hitchTimes.Add(t.ToString("0.00") + (warp ? "w" : ""));
            if (s_logged < MaxLogged && t > 6.0)   // past the start-up loading
            {
                s_logged++;
                LogHitch(frame, t, mainMs, gapMs, warp, gpuMs);
            }
        }

        if (now >= s_nextSummary)
        {
            s_nextSummary = now + SummaryGap;
            int plain = s_frames - s_warpFrames;
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null,
                "[Hitch] summary {0:0}s: {1} frames, avg {2:0.0} ms, worst {3:0} ms, {4} hitches | " +
                "warp on screen: {5} frames avg {6:0.0} ms, {7} hitches | warp off: {8} frames avg {9:0.0} ms | " +
                "GPU frame: warp on {11} ms, warp off {12} ms; warp passes' own GPU avg {13} ms | " +
                "hitches at t={10} (w = warp on screen)",
                now - s_playStart, s_frames, s_frames > 0 ? s_sumMs / s_frames : 0, s_worstMs, s_hitches,
                s_warpFrames, s_warpFrames > 0 ? s_warpSumMs / s_warpFrames : 0, s_warpHitches,
                plain, plain > 0 ? (s_sumMs - s_warpSumMs) / plain : 0,
                string.Join(", ", s_hitchTimes),
                s_gpuOnN  > 0 ? (s_gpuOnSum  / s_gpuOnN ).ToString("0.0") : "n/a",
                s_gpuOffN > 0 ? (s_gpuOffSum / s_gpuOffN).ToString("0.0") : "n/a",
                s_warpGpuN > 0 ? (s_warpGpuSum / s_warpGpuN).ToString("0.00") : "n/a");
            ResetSummary();
        }
    }

    static void LogHitch(int frame, double t, double mainMs, double gapMs, bool warp, double gpuMs)
    {
        var sb = new StringBuilder();
        sb.AppendFormat("[Hitch] t={0:0.00}s frame {1}: main thread {2:0.0} ms, gap since last frame {3:0.0} ms, " +
                        "Time.unscaledDeltaTime {4:0.0} ms, GC alloc {5:0.0} KB, timeScale {6}, warp on screen {7}, " +
                        "GPU frame {8} ms",
                        t, frame, mainMs, gapMs, Time.unscaledDeltaTime * 1000f,
                        s_gcBytes.Valid ? s_gcBytes.LastValue / 1024.0 : -1, Time.timeScale, warp,
                        gpuMs > 0 ? gpuMs.ToString("0.0") : "n/a");

        if (warp)
        {
            WarpGpuMs(out float mask, out float grow, out float pass);
            sb.AppendFormat("\n    warp GPU: mask {0:0.00} ms, grow {1:0.00} ms, warp {2:0.00} ms", mask, grow, pass);
            sb.AppendFormat("\n    warp cameras: {0}", PowerWarp.DebugCameras);
        }

        // The Game view is drawn from the editor's loop, not the game's: what the main thread
        // spent beyond PlayerLoop is mostly drawing (and waiting on the GPU).
        var loop = s_recs.FirstOrDefault(r => r.Label == "PlayerLoop");
        if (loop.R.Valid)
            sb.AppendFormat("\n    outside the game loop (drawing the Game view, editor): {0:0.0} ms",
                            mainMs - loop.R.LastValue / 1e6);

        var vals = s_recs.Where(r => r.R.Valid)
                         .Select(r => (r.Label, r.Parent, ms: r.R.LastValue / 1e6))
                         .Where(v => v.ms > 0.5)
                         .ToList();

        foreach (var v in vals.Where(v => v.Parent).OrderByDescending(v => v.ms))
            sb.AppendFormat("\n    {0}: {1:0.0} ms", v.Label, v.ms);
        foreach (var v in vals.Where(v => !v.Parent).OrderByDescending(v => v.ms).Take(25))
            sb.AppendFormat("\n    {0}: {1:0.0} ms", v.Label, v.ms);

        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", sb.ToString());
    }
}
