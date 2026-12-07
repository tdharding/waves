using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Debug = UnityEngine.Debug;

/// <summary>
/// A timed play mode performance test that cues each step on screen and logs what every frame
/// cost, tagged with the step it belongs to.
///
/// Press Start, enter play mode, follow the cues over the Game view. Writes three files to Logs/:
///   PlayTest_[stamp].csv          one line a second - frame rate, where the frame time went, renders
///   PlayTest_[stamp]_gpu.csv      one line a second - Unity's CPU and graphics chip use, from Windows
///   PlayTest_[stamp]_summary.txt  averages per step, and the slowest scripts per step
///
/// Entering play mode reloads the domain, so the run state lives in SessionState and the driver is
/// static; the window is only the buttons.
/// </summary>
[InitializeOnLoad]
static class PlayTestRunner
{
    // ── The steps ────────────────────────────────────────────────────────────
    struct Step { public string Name, Cue; public int Seconds; public Type Disable; public Action Off, On; }

    static readonly Step[] StandardSteps =
    {
        new Step { Name = "1 Sailing, Scene view visible", Seconds = 60,
                   Cue  = "Step 1 of 3 - Sail around. Leave the Scene view visible." },
        new Step { Name = "2 Sailing, Scene view hidden",  Seconds = 60,
                   Cue  = "Step 2 of 3 - Hide the Scene view (click the Game tab, or Shift+Space over Game). Keep sailing." },
        new Step { Name = "3 Sitting still",               Seconds = 30,
                   Cue  = "Step 3 of 3 - Stop the boat. Hands off." },
    };

    // The steps this run is using: the fixed list above, or the hunt's, built once play has settled.
    static List<Step> Steps = new();

    const int TransitionSeconds = 5;   // warning before each step; logged, but left out of the summary
    const int HuntSeconds       = 15;

    /// <summary>
    /// LateUpdate hunt: sit still while each script with a LateUpdate is switched off in turn, so
    /// the one whose absence takes the LateUpdate time away names itself. Switched off in play
    /// mode only, and switched back on after its step — exiting play mode would revert it anyway.
    /// </summary>
    public static bool HuntMode => Mode == 1;

    /// <summary>
    /// Graphics hunt: sit still while each water part (reflections, Ripple Areas, bands, grain), the
    /// water itself, post-processing and each renderer feature is switched off in turn, so the frame
    /// rate each one costs shows. Water parts are switched off by overriding their shader globals
    /// just before each camera draws; everything is put back after its step.
    /// </summary>
    public static bool GraphicsHunt => Mode == 2;

    /// <summary>0 standard test, 1 LateUpdate hunt, 2 graphics hunt.</summary>
    public static int Mode
    {
        get => SessionState.GetInt("PlayTest.Mode", SessionState.GetBool("PlayTest.Hunt", false) ? 1 : 0);
        set => SessionState.SetInt("PlayTest.Mode", Mathf.Clamp(value, 0, 2));
    }

    static bool AnyHunt => Mode != 0;

    // The graphics hunt runs uncapped: at a 60 fps cap every cheap enough step reads the same.
    static int _savedVSync = -1, _savedTargetFps;
    const int GraphicsSeconds = 10;
    static Action _restoreStep;    // puts back what the current graphics step switched off
    static Action _everyCamera;    // re-applies its shader global overrides before each camera draws

    static readonly Dictionary<Type, List<Behaviour>> _huntTargets = new();
    static readonly List<Behaviour> _disabled = new();
    static int _appliedStep = -1;
    const string KeyArmed  = "PlayTest.Armed";
    const string KeySettle = "PlayTest.Settle";

    public static int SettleSeconds
    {
        get => SessionState.GetInt(KeySettle, 10);
        set => SessionState.SetInt(KeySettle, Mathf.Clamp(value, 3, 120));
    }

    public static bool Armed   => SessionState.GetBool(KeyArmed, false);
    public static bool Running => _running;
    public static string CurrentCue { get; private set; } = "";

    // Kept in SessionState: leaving play mode reloads the domain straight after the summary is written.
    public static string LastSummaryPath
    {
        get => SessionState.GetString("PlayTest.LastSummary", "");
        private set => SessionState.SetString("PlayTest.LastSummary", value);
    }

    // ── Run state (rebuilt after the play mode domain reload) ───────────────
    static bool _running, _recordersStarted;
    static double _runStart, _nextSample;
    static int _lastFrameCount;
    static string _stamp, _csvPath, _gpuPath;
    static Process _gpuProcess;

    struct Rec { public string Label; public ProfilerRecorder R; public bool Script, Fog; }
    static readonly List<Rec> _recs = new();

    static readonly Dictionary<string, int> _renders = new();
    static readonly Dictionary<string, int> _stepOfTime = new();

    class StepTotals
    {
        public int Seconds, Frames;
        public double FrameMs;
        public long FogNear, FogDots, FogBlobs;                            // summed over seconds
        public readonly Dictionary<string, double> Ms = new();       // label -> summed ms over frames
        public readonly Dictionary<string, double> Renders = new();  // camera kind -> renders summed over seconds
    }
    static readonly Dictionary<int, StepTotals> _totals = new();

    static readonly (string label, string marker)[] EngineMarkers =
    {
        ("PlayerLoop",        "PlayerLoop"),
        ("Scripts Update",    "Update.ScriptRunBehaviourUpdate"),
        ("Scripts LateUpdate","PreLateUpdate.ScriptRunBehaviourLateUpdate"),
        ("Scripts FixedUpdate","FixedUpdate.ScriptRunBehaviourFixedUpdate"),
        ("Physics",           "FixedUpdate.PhysicsFixedUpdate"),
        ("Rendering",         "PostLateUpdate.FinishFrameRendering"),
        ("Waiting on GPU",    "Gfx.WaitForPresentOnGfxThread"),
        ("Editor",            "EditorLoop"),
    };

    // A renderer feature is an asset, so a run cut short (a recompile mid-step) would leave it off.
    // Its name is kept here while it is off, and switched back on after the reload.
    const string KeyFeatureOff = "PlayTest.FeatureOff";

    static void PutBackFeatureLeftOff()
    {
        string name = SessionState.GetString(KeyFeatureOff, "");
        if (name.Length == 0) return;
        foreach (var f in AllRendererFeatures())
            if (f.name == name && !f.isActive)
            {
                f.SetActive(true);
                Debug.Log($"[PlayTest] {name} was left off by a cut-short graphics hunt - switched back on.");
            }
        SessionState.EraseString(KeyFeatureOff);
    }

    static PlayTestRunner()
    {
        EditorApplication.delayCall += PutBackFeatureLeftOff;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
    }

    // ── Buttons ──────────────────────────────────────────────────────────────
    public static void Arm()
    {
        SessionState.SetBool(KeyArmed, true);
        CurrentCue = "Armed - enter play mode.";
        Cue(CurrentCue);
    }

    public static void Abort()
    {
        SessionState.SetBool(KeyArmed, false);
        if (_running) Finish("aborted");
        CurrentCue = "";
    }

    static void OnPlayModeChanged(PlayModeStateChange change)
    {
        if (change == PlayModeStateChange.ExitingPlayMode && _running)
            Finish("play mode exited");
    }

    // ── Driver ───────────────────────────────────────────────────────────────
    static void Tick()
    {
        if (!Armed) return;

        if (!EditorApplication.isPlaying)
        {
            if (!_running) CurrentCue = "Armed - enter play mode.";
            return;
        }

        if (!_running) Begin();

        double now = EditorApplication.timeSinceStartup;
        if (now < _nextSample) return;
        _nextSample = now + 1.0;

        double t = now - _runStart;
        if (AnyHunt && Steps.Count == 0 && t >= SettleSeconds) { if (GraphicsHunt) BuildGraphicsSteps(); else BuildHuntSteps(); }

        int step = StepAt(t, out int remaining, out bool transition, out bool done);

        if (done) { Finish("complete"); return; }

        // A step's switch-off happens at the start of its warning, so the frame has settled by the
        // time its own seconds are measured.
        if (t >= SettleSeconds && step != _appliedStep) ApplyStep(step);

        // Started when step 1 does, not on entering play mode: a script's timing marker only exists
        // once it has run, and the intro may not have spawned half of them yet.
        if (t >= SettleSeconds && !_recordersStarted)
        {
            StartRecorders();
            _recordersStarted = true;
        }

        if (t < SettleSeconds)
            CurrentCue = GraphicsHunt
                ? $"Get ready - the hunt starts in {remaining}s. Sit the boat ON the ripple waves, hide the Scene view, hands off."
                : HuntMode
                ? $"Get ready - the hunt starts in {remaining}s. Stop the boat and keep your hands off for the whole test."
                : $"Get ready - the test starts in {remaining}s. Get the boat on the water.";
        else if (transition)
            CurrentCue = $"Next in {remaining}s: {Steps[step].Cue}";
        else
            CurrentCue = $"{Steps[step].Cue}   {remaining}s";
        Cue(CurrentCue);

        Sample(t < SettleSeconds ? -1 : step, transition || t < SettleSeconds);
    }

    /// <summary>Which step a moment of the run falls in, and how long is left of that part.</summary>
    static int StepAt(double t, out int remaining, out bool transition, out bool done)
    {
        done = false; transition = false;
        double at = SettleSeconds;
        if (t < at) { remaining = Mathf.CeilToInt((float)(at - t)); return 0; }

        for (int i = 0; i < Steps.Count; i++)
        {
            if (i > 0)
            {
                if (t < at + TransitionSeconds)
                {
                    transition = true;
                    remaining = Mathf.CeilToInt((float)(at + TransitionSeconds - t));
                    return i;
                }
                at += TransitionSeconds;
            }
            if (t < at + Steps[i].Seconds)
            {
                remaining = Mathf.CeilToInt((float)(at + Steps[i].Seconds - t));
                return i;
            }
            at += Steps[i].Seconds;
        }
        done = true; remaining = 0;
        return Steps.Count - 1;
    }

    static void BuildHuntSteps()
    {
        _huntTargets.Clear();
        foreach (var mb in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (mb == null || !mb.isActiveAndEnabled || !HasLateUpdate(mb.GetType())) continue;
            if (!_huntTargets.TryGetValue(mb.GetType(), out var list)) _huntTargets[mb.GetType()] = list = new List<Behaviour>();
            list.Add(mb);
        }

        Steps.Add(new Step { Name = "Baseline, everything on", Seconds = HuntSeconds,
                             Cue = "Hunt - hands off. Baseline, everything on." });
        foreach (var type in _huntTargets.Keys.OrderBy(k => k.Name))
            Steps.Add(new Step { Name = $"{type.Name} off ({_huntTargets[type].Count})", Seconds = HuntSeconds, Disable = type,
                                 Cue = $"Hunt - hands off. {type.Name} switched off." });
        Steps.Add(new Step { Name = "Baseline again, everything on", Seconds = HuntSeconds,
                             Cue = "Hunt - hands off. Baseline again, everything back on." });
    }

    static bool HasLateUpdate(Type type)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            if (t.GetMethod("LateUpdate", flags, null, Type.EmptyTypes, null) != null) return true;
        return false;
    }

    static void ApplyStep(int step)
    {
        RestoreDisabled();
        _appliedStep = step;
        if (step >= 0 && step < Steps.Count && Steps[step].Off != null)
        {
            Steps[step].Off();
            _restoreStep = Steps[step].On;
            return;
        }
        if (step < 0 || step >= Steps.Count || Steps[step].Disable == null) return;
        if (!_huntTargets.TryGetValue(Steps[step].Disable, out var list)) return;
        foreach (var b in list)
            if (b != null && b.enabled) { b.enabled = false; _disabled.Add(b); }
    }

    static void RestoreDisabled()
    {
        foreach (var b in _disabled) if (b != null) b.enabled = true;
        _disabled.Clear();
        var restore = _restoreStep;
        _restoreStep = null;
        _everyCamera = null;
        try { restore?.Invoke(); }
        catch (Exception e) { Debug.LogWarning($"[PlayTest] Putting a graphics step back failed: {e.Message}"); }
    }

    // ── Graphics hunt ────────────────────────────────────────────────────────

    /// <summary>
    /// Shader globals held at "off" while a step runs. The water's settings push their globals every
    /// frame, so the hold is re-applied just before each camera draws; the values found when the step
    /// began are written back after it, in case something only pushes now and then.
    /// </summary>
    sealed class GlobalHold
    {
        readonly List<(int id, float v)> _floats = new();
        readonly List<(int id, int c, float v)> _vectors = new();
        readonly List<(int id, int c, float v)> _arrays = new();
        readonly List<(int id, int c, float k)> _scales = new();
        readonly Dictionary<int, float> _savedF = new();
        readonly Dictionary<int, Vector4> _savedV = new();
        readonly Dictionary<int, Vector4[]> _savedA = new();

        public GlobalHold Float(string name, float v) { _floats.Add((Shader.PropertyToID(name), v)); return this; }
        public GlobalHold Vector(string name, int c, float v) { _vectors.Add((Shader.PropertyToID(name), c, v)); return this; }
        /// <summary>Component <paramref name="c"/> of every entry of a global vector array.</summary>
        public GlobalHold Array(string name, int c, float v) { _arrays.Add((Shader.PropertyToID(name), c, v)); return this; }
        /// <summary>Component <paramref name="c"/> of a global vector times <paramref name="k"/>, from its value when the step began.</summary>
        public GlobalHold Scale(string name, int c, float k) { _scales.Add((Shader.PropertyToID(name), c, k)); return this; }
        public GlobalHold And(GlobalHold o)
        {
            _floats.AddRange(o._floats); _vectors.AddRange(o._vectors); _arrays.AddRange(o._arrays); _scales.AddRange(o._scales);
            return this;
        }

        public void Save()
        {
            foreach (var (id, _) in _floats) _savedF[id] = Shader.GetGlobalFloat(id);
            foreach (var (id, _, _) in _vectors) _savedV[id] = Shader.GetGlobalVector(id);
            foreach (var (id, _, _) in _scales) _savedV[id] = Shader.GetGlobalVector(id);
            foreach (var (id, _, _) in _arrays)
            {
                var a = Shader.GetGlobalVectorArray(id);
                if (a != null) _savedA[id] = (Vector4[])a.Clone();
            }
        }

        public void Apply()
        {
            foreach (var (id, v) in _floats) Shader.SetGlobalFloat(id, v);
            foreach (var (id, c, v) in _vectors)
            {
                var x = Shader.GetGlobalVector(id);
                x[c] = v;
                Shader.SetGlobalVector(id, x);
            }
            foreach (var (id, c, k) in _scales)
            {
                var x = Shader.GetGlobalVector(id);
                x[c] = _savedV[id][c] * k;
                Shader.SetGlobalVector(id, x);
            }
            foreach (var (id, c, v) in _arrays)
            {
                var a = Shader.GetGlobalVectorArray(id);
                if (a == null) continue;
                for (int i = 0; i < a.Length; i++) { var x = a[i]; x[c] = v; a[i] = x; }
                Shader.SetGlobalVectorArray(id, a);   // same length as pushed: the length locks on first publish
            }
        }

        public void Restore()
        {
            foreach (var kv in _savedF) Shader.SetGlobalFloat(kv.Key, kv.Value);
            foreach (var kv in _savedV) Shader.SetGlobalVector(kv.Key, kv.Value);
            foreach (var kv in _savedA) Shader.SetGlobalVectorArray(kv.Key, kv.Value);
        }
    }

    static GlobalHold Reflections()   => new GlobalHold().Vector("_LevelSelectReflectionParams", 0, 0f)   // Strength
                                                         .Vector("_LevelSelectReflectionSky", 0, 0f);     // Sky amount
    static GlobalHold RippleSoftness() => new GlobalHold().Array("_RiverRippleAreaB", 3, 0f);           // Normal Softness
    static GlobalHold RippleAreas()   => new GlobalHold().Float("_RiverRippleAreaCount", 0f);
    static GlobalHold RippleMovement() => new GlobalHold().Float("_RiverEdgeRippleGrainRippleRock", 0f)
                                                          .Float("_RiverEdgeRippleGrainRippleCarry", 0f)
                                                          .Float("_RiverWaveBandRippleRock", 0f)
                                                          .Float("_RiverWaveBandRippleCarry", 0f);
    static GlobalHold WaveBands()     => new GlobalHold().Float("_RiverWaveBandStrength", 0f);
    static GlobalHold WaterGrain()    => new GlobalHold().Float("_RiverEdgeRippleGrainStrength", 0f);

    static Step HoldStep(string name, GlobalHold hold) => new Step
    {
        Name = name, Seconds = HuntSeconds, Cue = $"Graphics hunt - hands off. {name}.",
        Off = () => { hold.Save(); hold.Apply(); _everyCamera = hold.Apply; },
        On  = hold.Restore,
    };

    static readonly string[] WaterShaderNames = { "BranchWaterShader", "Circular Wave Displacement" };

    /// <summary>
    /// The off steps, each between two baselines: anything that drifts over the run (the card's clock
    /// rising, the camera settling) then shows in the baselines instead of in a step's saving.
    /// </summary>
    static void BuildGraphicsSteps()
    {
        var offSteps = new List<Step>();
        AddGraphicsOffSteps(offSteps);
        Step Baseline() => new Step { Name = "Baseline", Seconds = GraphicsSeconds,
                                      Cue = "Graphics hunt - hands off. Baseline, everything on." };
        Steps.Add(Baseline());
        foreach (var off in offSteps)
        {
            var o = off;
            o.Seconds = GraphicsSeconds;
            Steps.Add(o);
            Steps.Add(Baseline());
        }
    }

    /// <summary>Graphics hunt over the reflection's own parts only.</summary>
    public static bool ReflectionsOnly
    {
        get => SessionState.GetBool("PlayTest.ReflOnly", false);
        set => SessionState.SetBool("PlayTest.ReflOnly", value);
    }

    static void AddReflectionOffSteps(List<Step> Steps)
    {
        Steps.Add(HoldStep("Reflections + reflected sky off", Reflections()));
        Steps.Add(HoldStep("Reflected sky off", new GlobalHold().Vector("_LevelSelectReflectionSky", 0, 0f)));
        Steps.Add(HoldStep("Edge Softness off", new GlobalHold().Vector("_LevelSelectReflectionMarch", 2, 0f)));
        Steps.Add(HoldStep("Side pictures off", new GlobalHold().Vector("_LevelSelectReflectionSideParams", 3, 0f)));
        Steps.Add(HoldStep("Wave Band Cover/Bend/Grain off", new GlobalHold()
            .Vector("_LevelSelectReflectionWaveBands", 0, 0f).Vector("_LevelSelectReflectionWaveBands", 1, 0f)
            .Vector("_LevelSelectReflectionWaveBands", 2, 0f).Vector("_LevelSelectReflectionBend", 1, 0f)));
        Steps.Add(HoldStep("Fade Distance halved", new GlobalHold().Scale("_LevelSelectReflectionParams", 1, 0.5f)));
        Steps.Add(HoldStep("Fade Distance quartered", new GlobalHold().Scale("_LevelSelectReflectionParams", 1, 0.25f)));
    }

    static void AddGraphicsOffSteps(List<Step> Steps)
    {
        if (ReflectionsOnly) { AddReflectionOffSteps(Steps); return; }

        Steps.Add(HoldStep("Reflections + reflected sky off", Reflections()));
        Steps.Add(HoldStep("Ripple Areas Normal Softness off", RippleSoftness()));
        Steps.Add(HoldStep("Ripple Areas off", RippleAreas()));
        Steps.Add(HoldStep("Ripple Movement off", RippleMovement()));
        Steps.Add(HoldStep("Wave Bands off", WaveBands()));
        Steps.Add(HoldStep("Water grain off", WaterGrain()));
        Steps.Add(HoldStep("All of the above off", Reflections().And(RippleAreas()).And(RippleMovement())
                                                                .And(WaveBands()).And(WaterGrain())));

        // The water itself: every renderer drawn with a water shader.
        var water = new List<Renderer>();
        Steps.Add(new Step
        {
            Name = "Water hidden", Seconds = HuntSeconds, Cue = "Graphics hunt - hands off. Water hidden.",
            Off = () =>
            {
                water.Clear();
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    if (r.enabled && r.sharedMaterials.Any(m => m != null && m.shader != null &&
                                                                WaterShaderNames.Any(n => m.shader.name.Contains(n))))
                    { r.enabled = false; water.Add(r); }
                Debug.Log($"[PlayTest] Water hidden: {water.Count} renderers");
            },
            On = () => { foreach (var r in water) if (r != null) r.enabled = true; water.Clear(); },
        });

        // Post-processing on the main camera (depth of field, bloom, colour grading...).
        Steps.Add(new Step
        {
            Name = "Post-processing off (main camera)", Seconds = HuntSeconds,
            Cue = "Graphics hunt - hands off. Post-processing off.",
            Off = () => { var d = MainCameraData(); if (d != null) d.renderPostProcessing = false; },
            On  = () => { var d = MainCameraData(); if (d != null) d.renderPostProcessing = true; },
        });

        // Each renderer feature that is on, on every renderer the pipeline asset lists.
        foreach (var f in ActiveRendererFeatures())
        {
            var feature = f;
            Steps.Add(new Step
            {
                Name = $"Renderer feature off: {feature.name}", Seconds = HuntSeconds,
                Cue = $"Graphics hunt - hands off. {feature.name} off.",
                Off = () => { SessionState.SetString(KeyFeatureOff, feature.name); feature.SetActive(false); },
                On  = () => { feature.SetActive(true); SessionState.EraseString(KeyFeatureOff); },
            });
        }

    }

    static UniversalAdditionalCameraData MainCameraData()
    {
        var cam = Camera.main;
        return cam != null ? cam.GetComponent<UniversalAdditionalCameraData>() : null;
    }

    static List<ScriptableRendererFeature> ActiveRendererFeatures() => AllRendererFeatures().Where(f => f.isActive).ToList();

    static List<ScriptableRendererFeature> AllRendererFeatures()
    {
        var result = new List<ScriptableRendererFeature>();
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset urp) return result;
        var field = typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field?.GetValue(urp) is not ScriptableRendererData[] list) return result;
        foreach (var data in list)
            if (data != null)
                foreach (var f in data.rendererFeatures)
                    if (f != null && !result.Contains(f)) result.Add(f);
        return result;
    }

    static int TotalSeconds =>SettleSeconds + Steps.Sum(s => s.Seconds) + TransitionSeconds * (Steps.Count - 1);

    static void Begin()
    {
        _running = true;
        _runStart = EditorApplication.timeSinceStartup;
        _nextSample = _runStart + 1.0;
        _lastFrameCount = Time.frameCount;
        _stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");

        string logs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
        Directory.CreateDirectory(logs);
        _csvPath = Path.Combine(logs, $"PlayTest_{_stamp}.csv");
        _gpuPath = Path.Combine(logs, $"PlayTest_{_stamp}_gpu.csv");

        _totals.Clear(); _renders.Clear(); _stepOfTime.Clear();
        DisposeRecorders();
        _recordersStarted = false;
        Steps = AnyHunt ? new List<Step>() : StandardSteps.ToList();
        _huntTargets.Clear(); _disabled.Clear(); _appliedStep = -1;
        _restoreStep = null; _everyCamera = null;

        File.WriteAllText(_csvPath,
            "time,step,fps,frameMs," + string.Join(",", EngineMarkers.Select(m => m.label)) +
            ",sceneRenders,gameRenders,previewRenders,otherRenders\n");

        RenderPipelineManager.beginCameraRendering += OnCamera;
        if (GraphicsHunt)
        {
            _savedVSync = QualitySettings.vSyncCount;
            _savedTargetFps = Application.targetFrameRate;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
        }
        // The hunt's length is not known until its scripts are found; the logger is stopped at Finish.
        StartGpuLogger(AnyHunt ? 900 : TotalSeconds + 15);
    }

    static void StartRecorders()
    {
        DisposeRecorders();

        var handles = new List<ProfilerRecorderHandle>();
        ProfilerRecorderHandle.GetAvailable(handles);
        var byName = new Dictionary<string, ProfilerRecorderHandle>();
        foreach (var h in handles)
        {
            var d = ProfilerRecorderHandle.GetDescription(h);
            if (!byName.ContainsKey(d.Name)) byName[d.Name] = h;
        }

        if (byName.TryGetValue("Main Thread", out var main))
            _recs.Add(new Rec { Label = "Main Thread", R = new ProfilerRecorder(main, 300) });

        foreach (var (label, marker) in EngineMarkers)
            if (byName.TryGetValue(marker, out var h))
                _recs.Add(new Rec { Label = label, R = new ProfilerRecorder(h, 300) });

        // Individual scripts: the editor names each callback "Type.Method() [Invoke]". Taken from
        // whatever is registered now, so it only finds scripts that have already run once.
        foreach (var kv in byName.Where(k => k.Key.EndsWith("() [Invoke]")).Take(80))
            _recs.Add(new Rec { Label = kv.Key.Replace(" [Invoke]", ""), R = new ProfilerRecorder(kv.Value, 300), Script = true });

        // The fog's own section markers (FogFieldManager), when that script is in the scene.
        foreach (var kv in byName.Where(k => k.Key.StartsWith("Fog.")))
            _recs.Add(new Rec { Label = kv.Key, R = new ProfilerRecorder(kv.Value, 300), Fog = true });

        foreach (var r in _recs) r.R.Start();
    }

    static void DisposeRecorders()
    {
        foreach (var r in _recs) r.R.Dispose();
        _recs.Clear();
    }

    static void OnCamera(ScriptableRenderContext ctx, Camera cam)
    {
        string kind = cam.cameraType switch
        {
            CameraType.SceneView => "scene",
            CameraType.Game      => "game",
            CameraType.Preview   => "preview",
            _                    => "other",
        };
        _renders.TryGetValue(kind, out int n);
        _renders[kind] = n + 1;
        _everyCamera?.Invoke();
    }

    static double SumMs(ProfilerRecorder r, out int count)
    {
        count = r.Count;
        long sum = 0;
        for (int i = 0; i < count; i++) sum += r.GetSample(i).Value;
        return sum / 1e6;
    }

    static void Sample(int step, bool excluded)
    {
        int frames = Mathf.Max(Time.frameCount - _lastFrameCount, 1);
        _lastFrameCount = Time.frameCount;

        var ms = new Dictionary<string, double>();
        double frameMs = 0;
        foreach (var rec in _recs)
        {
            double sum = SumMs(rec.R, out int count);
            if (rec.Label == "Main Thread") frameMs = count > 0 ? sum / count : 0;
            else ms[rec.Label] = sum;
            // Reset also STOPS a recorder, so it has to be started again. The first run lost every
            // timing to this: one second of samples, then zeros for the rest of the test.
            rec.R.Reset();
            rec.R.Start();
        }

        string time = DateTime.Now.ToString("HH:mm:ss");
        // No commas: the name is a column of the CSV.
        string stepName = step < 0 ? "settle" : excluded ? "transition" : Steps[step].Name.Replace(',', ';');
        _stepOfTime[time] = excluded || step < 0 ? -1 : step;

        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.Append(time).Append(',').Append(stepName).Append(',')
          .Append(frames.ToString(inv)).Append(',').Append(frameMs.ToString("0.00", inv));
        foreach (var (label, _) in EngineMarkers)
            sb.Append(',').Append(ms.TryGetValue(label, out var v) ? (v / frames).ToString("0.00", inv) : "n/a");
        foreach (var kind in new[] { "scene", "game", "preview", "other" })
            sb.Append(',').Append(_renders.TryGetValue(kind, out int n) ? n : 0);
        sb.Append('\n');
        File.AppendAllText(_csvPath, sb.ToString());

        if (!excluded && step >= 0)
        {
            if (!_totals.TryGetValue(step, out var tot)) _totals[step] = tot = new StepTotals();
            tot.Seconds++;
            tot.Frames += frames;
            tot.FrameMs += frameMs * frames;
            tot.FogNear  += FogFieldManager.NearRepellerCount;
            tot.FogDots  += FogFieldManager.DotTotal;
            tot.FogBlobs += FogFieldManager.BlobCount;
            foreach (var kv in ms)
                tot.Ms[kv.Key] = (tot.Ms.TryGetValue(kv.Key, out var a) ? a : 0) + kv.Value;
            foreach (var kv in _renders)
                tot.Renders[kv.Key] = (tot.Renders.TryGetValue(kv.Key, out var a) ? a : 0) + kv.Value;
        }
        _renders.Clear();
    }

    // ── Graphics chip, from Windows ─────────────────────────────────────────
    const string GpuScript = @"param($unityPid, $out, $seconds)
$cores = [Environment]::ProcessorCount
'time,cpuPct,gpuPct,gpuMHz,gpuWatts,gpuC' | Out-File $out -Encoding ascii
$smi = (Get-Command nvidia-smi -ErrorAction SilentlyContinue)
$end = (Get-Date).AddSeconds([int]$seconds)
while ((Get-Date) -lt $end) {
  $p = Get-Process -Id $unityPid -ErrorAction SilentlyContinue
  if (-not $p) { break }
  $t0 = $p.TotalProcessorTime.TotalMilliseconds; $w0 = Get-Date
  $s = (Get-Counter ""\GPU Engine(pid_$($unityPid)*engtype_3D)\Utilization Percentage"" -SampleInterval 1 -MaxSamples 1 -ErrorAction SilentlyContinue).CounterSamples
  $p.Refresh()
  $cpu = ($p.TotalProcessorTime.TotalMilliseconds - $t0) / ((Get-Date) - $w0).TotalMilliseconds / $cores * 100
  $g = 0; foreach ($x in $s) { $g += $x.CookedValue }
  $mhz = -1; $watts = -1; $temp = -1
  if ($smi) {
    $q = (& nvidia-smi --query-gpu=clocks.gr,power.draw,temperature.gpu --format=csv,noheader,nounits 2>$null | Select-Object -First 1)
    if ($q) { $v = $q.Split(','); [double]::TryParse($v[0].Trim(), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$mhz) | Out-Null
              if ($v.Length -gt 1) { [double]::TryParse($v[1].Trim(), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$watts) | Out-Null }
              if ($v.Length -gt 2) { [double]::TryParse($v[2].Trim(), [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$temp) | Out-Null } }
  }
  [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0},{1:0.0},{2:0.0},{3:0},{4:0.0},{5:0}', (Get-Date -Format 'HH:mm:ss'), $cpu, $g, $mhz, $watts, $temp) | Out-File $out -Append -Encoding ascii
}";

    static void StartGpuLogger(int seconds)
    {
        try
        {
            string ps1 = Path.Combine(Path.GetDirectoryName(_gpuPath), "PlayTest_gpu_logger.ps1");
            File.WriteAllText(ps1, GpuScript);
            var info = new ProcessStartInfo("powershell.exe",
                $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ps1}\" " +
                $"-unityPid {Process.GetCurrentProcess().Id} -out \"{_gpuPath}\" -seconds {seconds}")
            { CreateNoWindow = true, UseShellExecute = false };
            _gpuProcess = Process.Start(info);
        }
        catch (Exception e)
        {
            Debug.LogWarning($"[PlayTest] Graphics chip logger did not start: {e.Message}. Frame timings still log.");
        }
    }

    static Dictionary<int, (double cpu, double gpu, int n)> ReadGpuPerStep()
    {
        var result = new Dictionary<int, (double, double, int)>();
        if (!File.Exists(_gpuPath)) return result;
        foreach (var line in File.ReadAllLines(_gpuPath).Skip(1))
        {
            var parts = line.Trim().Split(',');
            if (parts.Length < 3 || !_stepOfTime.TryGetValue(parts[0], out int step) || step < 0) continue;
            if (!double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double cpu)) continue;
            if (!double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double gpu)) continue;
            result.TryGetValue(step, out var acc);
            result[step] = (acc.Item1 + cpu, acc.Item2 + gpu, acc.Item3 + 1);
        }
        return result;
    }

    /// <summary>The graphics card's clock (MHz) and power (W) per step, from nvidia-smi; none when it isn't there.</summary>
    static Dictionary<int, (double mhz, double watts, double temp, int n)> ReadClockPerStep()
    {
        var result = new Dictionary<int, (double, double, double, int)>();
        if (!File.Exists(_gpuPath)) return result;
        foreach (var line in File.ReadAllLines(_gpuPath).Skip(1))
        {
            var parts = line.Trim().Split(',');
            if (parts.Length < 5 || !_stepOfTime.TryGetValue(parts[0], out int step) || step < 0) continue;
            if (!double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out double mhz) || mhz < 0) continue;
            double.TryParse(parts[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double watts);
            double temp = 0;
            if (parts.Length > 5) double.TryParse(parts[5], NumberStyles.Float, CultureInfo.InvariantCulture, out temp);
            result.TryGetValue(step, out var acc);
            result[step] = (acc.Item1 + mhz, acc.Item2 + watts, acc.Item3 + temp, acc.Item4 + 1);
        }
        return result;
    }

    // ── Finish ───────────────────────────────────────────────────────────────
    static void Finish(string how)
    {
        _running = false;
        SessionState.SetBool(KeyArmed, false);
        RenderPipelineManager.beginCameraRendering -= OnCamera;
        RestoreDisabled();
        if (_savedVSync >= 0)
        {
            QualitySettings.vSyncCount = _savedVSync;
            Application.targetFrameRate = _savedTargetFps;
            _savedVSync = -1;
        }

        try { if (_gpuProcess != null && !_gpuProcess.HasExited) _gpuProcess.Kill(); } catch { }
        _gpuProcess = null;

        var gpu = ReadGpuPerStep();
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine($"PLAY MODE TEST  {_stamp}  ({how})");
        sb.AppendLine($"per-second log: {Path.GetFileName(_csvPath)}   graphics chip: {Path.GetFileName(_gpuPath)}");
        sb.AppendLine($"game view {Screen.width}x{Screen.height}   graphics: {SystemInfo.graphicsDeviceName}");
        int scriptRecs = _recs.Count(r => r.Script);
        sb.AppendLine(scriptRecs > 0
            ? $"individual scripts watched: {scriptRecs}"
            : "individual scripts: none found - Unity did not expose per-script timings; use the Profiler for that");
        sb.AppendLine();

        if (HuntMode) AppendHuntTable(sb, gpu);
        if (GraphicsHunt) AppendGraphicsTable(sb, gpu, ReadClockPerStep());

        for (int i = 0; i < Steps.Count; i++)
        {
            sb.AppendLine($"== {Steps[i].Name} ==");
            if (!_totals.TryGetValue(i, out var t) || t.Frames == 0) { sb.AppendLine("  not reached"); sb.AppendLine(); continue; }

            sb.AppendLine($"  {t.Seconds}s   fps {(double)t.Frames / t.Seconds:0.0}   frame {t.FrameMs / t.Frames:0.00} ms");
            if (gpu.TryGetValue(i, out var g) && g.n > 0)
                sb.AppendLine($"  Unity CPU {g.cpu / g.n:0.0}%   graphics chip {g.gpu / g.n:0.0}%");
            else
                sb.AppendLine("  graphics chip: no samples");

            sb.AppendLine("  where the frame went (ms per frame):");
            foreach (var (label, _) in EngineMarkers)
                sb.AppendLine(t.Ms.TryGetValue(label, out var v)
                    ? $"    {label,-20} {(v / t.Frames).ToString("0.00", inv),7}"
                    : $"    {label,-20}     n/a");

            sb.Append("  renders per second:");
            foreach (var kind in new[] { "game", "scene", "preview", "other" })
                sb.Append($"  {kind} {(t.Renders.TryGetValue(kind, out var r) ? r / t.Seconds : 0):0.0}");
            sb.AppendLine();

            var fogRecs = _recs.Where(r => r.Fog).OrderBy(r => r.Label).ToList();
            if (fogRecs.Count > 0)
            {
                sb.AppendLine($"  fog: {(double)t.FogBlobs / t.Seconds:0} masses   {(double)t.FogDots / t.Seconds:0} dots   " +
                              $"{(double)t.FogNear / t.Seconds:0} nearby repellers");
                sb.AppendLine("  fog breakdown (ms per frame):");
                foreach (var fr in fogRecs)
                    sb.AppendLine($"    {fr.Label,-40} {(t.Ms.TryGetValue(fr.Label, out var fv) ? fv / t.Frames : 0).ToString("0.00", inv),7}");
            }

            var top = _recs.Where(r => r.Script)
                           .Select(r => (r.Label, ms: t.Ms.TryGetValue(r.Label, out var v) ? v / t.Frames : 0))
                           .Where(x => x.ms > 0.005)
                           .OrderByDescending(x => x.ms).Take(10).ToList();
            if (top.Count > 0)
            {
                sb.AppendLine("  slowest scripts (ms per frame):");
                foreach (var (label, ms) in top) sb.AppendLine($"    {label,-55} {ms.ToString("0.000", inv),7}");
            }
            sb.AppendLine();
        }

        DisposeRecorders();

        LastSummaryPath = Path.Combine(Path.GetDirectoryName(_csvPath), $"PlayTest_{_stamp}_summary.txt");
        File.WriteAllText(LastSummaryPath, sb.ToString());
        CurrentCue = how == "complete" ? "Done - exit play mode. Summary written to Logs." : $"Stopped ({how}). Summary written to Logs.";
        Cue(CurrentCue);
        Debug.Log($"[PlayTest] {how}. Summary: {LastSummaryPath}\n\n{sb}");
    }

    /// <summary>
    /// One line per hunt step: the LateUpdate time with that script off, and how far it fell from
    /// the two baselines. The script whose line drops furthest is the one doing the work.
    /// </summary>
    static void AppendHuntTable(StringBuilder sb, Dictionary<int, (double cpu, double gpu, int n)> gpu)
    {
        double Late(int i) => _totals.TryGetValue(i, out var t) && t.Frames > 0 && t.Ms.TryGetValue("Scripts LateUpdate", out var v)
            ? v / t.Frames : double.NaN;

        var baselines = Enumerable.Range(0, Steps.Count)
                                  .Where(i => Steps[i].Disable == null && !double.IsNaN(Late(i)))
                                  .Select(Late).ToList();
        double baseline = baselines.Count > 0 ? baselines.Average() : double.NaN;

        sb.AppendLine("LATEUPDATE HUNT  (sitting still; Scripts LateUpdate ms per frame)");
        sb.AppendLine($"  baseline {baseline:0.00} ms");
        sb.AppendLine($"  {"step",-52} {"late ms",8} {"saved",8} {"fps",6} {"chip %",7}");
        for (int i = 0; i < Steps.Count; i++)
        {
            double late = Late(i);
            if (double.IsNaN(late)) { sb.AppendLine($"  {Steps[i].Name,-52} not reached"); continue; }
            var t = _totals[i];
            string saved = Steps[i].Disable == null ? "" : (baseline - late).ToString("0.00", CultureInfo.InvariantCulture);
            string chip  = gpu.TryGetValue(i, out var g) && g.n > 0 ? (g.gpu / g.n).ToString("0.0", CultureInfo.InvariantCulture) : "-";
            sb.AppendLine($"  {Steps[i].Name,-52} {late.ToString("0.00", CultureInfo.InvariantCulture),8} {saved,8} " +
                          $"{((double)t.Frames / t.Seconds).ToString("0.0", CultureInfo.InvariantCulture),6} {chip,7}");
        }
        sb.AppendLine();
    }

    /// <summary>
    /// One line per graphics step: frame rate, frame time, and how many ms per frame switching that
    /// part off saved against the two baselines. When the graphics chip is the limit, frame time is
    /// the chip's time, so "saved" is what that part costs on the chip.
    /// </summary>
    static void AppendGraphicsTable(StringBuilder sb, Dictionary<int, (double cpu, double gpu, int n)> gpu,
                                    Dictionary<int, (double mhz, double watts, double temp, int n)> clock)
    {
        var inv = CultureInfo.InvariantCulture;
        double Ms(int i) => i >= 0 && i < Steps.Count && _totals.TryGetValue(i, out var t) && t.Frames > 0
            ? 1000.0 * t.Seconds / t.Frames : double.NaN;

        sb.AppendLine("GRAPHICS HUNT  (sitting still, uncapped; frame time from the frame rate)");
        sb.AppendLine("  saved = the two baselines either side, averaged, minus the step");
        sb.AppendLine($"  {"step",-52} {"fps",6} {"ms",7} {"saved",7} {"chip %",7} {"MHz",6} {"W",6} {"°C",4}");
        for (int i = 0; i < Steps.Count; i++)
        {
            double ms = Ms(i);
            if (double.IsNaN(ms)) { sb.AppendLine($"  {Steps[i].Name,-52} not reached"); continue; }
            var t = _totals[i];
            string saved = "";
            if (Steps[i].Off != null)
            {
                var near = new[] { Ms(i - 1), Ms(i + 1) }.Where(x => !double.IsNaN(x)).ToList();
                if (near.Count > 0) saved = (near.Average() - ms).ToString("0.0", inv);
            }
            string chip = gpu.TryGetValue(i, out var g) && g.n > 0 ? (g.gpu / g.n).ToString("0", inv) : "-";
            string mhz  = clock.TryGetValue(i, out var c) && c.n > 0 ? (c.mhz / c.n).ToString("0", inv) : "-";
            string w    = clock.TryGetValue(i, out var c2) && c2.n > 0 ? (c2.watts / c2.n).ToString("0.0", inv) : "-";
            string temp = clock.TryGetValue(i, out var c3) && c3.n > 0 ? (c3.temp / c3.n).ToString("0", inv) : "-";
            string name = Steps[i].Off == null ? "  baseline" : Steps[i].Name;
            sb.AppendLine($"  {name,-52} {((double)t.Frames / t.Seconds).ToString("0.0", inv),6} " +
                          $"{ms.ToString("0.0", inv),7} {saved,7} {chip,7} {mhz,6} {w,6} {temp,4}");
        }
        sb.AppendLine();
    }

    // ── Cues ─────────────────────────────────────────────────────────────────
    static void Cue(string text)
    {
        var gameViewType = Type.GetType("UnityEditor.GameView,UnityEditor");
        var target = gameViewType != null
            ? Resources.FindObjectsOfTypeAll(gameViewType).OfType<EditorWindow>().FirstOrDefault()
            : null;
        if (target == null) target = EditorWindow.focusedWindow;
        if (target != null) target.ShowNotification(new GUIContent(text), 1.5);

        foreach (var w in Resources.FindObjectsOfTypeAll<PlayTestWindow>()) w.Repaint();
    }
}

public class PlayTestWindow : EditorWindow
{
    [MenuItem("Tools/Testing/Play Test", false, 900)]
    public static void Open() => GetWindow<PlayTestWindow>("Play Test");

    void OnGUI()
    {
        EditorGUILayout.LabelField("Play mode performance test", EditorStyles.boldLabel);
        using (new EditorGUI.DisabledScope(PlayTestRunner.Armed))
            PlayTestRunner.Mode = GUILayout.Toolbar(PlayTestRunner.Mode,
                                                    new[] { "Standard test", "LateUpdate hunt", "Graphics hunt" });
        if (PlayTestRunner.GraphicsHunt)
            using (new EditorGUI.DisabledScope(PlayTestRunner.Armed))
                PlayTestRunner.ReflectionsOnly = EditorGUILayout.ToggleLeft(
                    new GUIContent("Reflections only", "Sky, Edge Softness, side pictures, Wave Band Cover/Bend and a shorter Fade Distance, each in turn."),
                    PlayTestRunner.ReflectionsOnly);

        EditorGUILayout.HelpBox(PlayTestRunner.GraphicsHunt
            ? "Press Start, enter play mode, sit the boat on the ripple waves, hide the Scene view and " +
              "keep your hands off. Reflections, Ripple Areas, Wave Bands, grain, the whole water, " +
              "post-processing and each renderer feature are switched off for 10s in turn, each between " +
              "two baselines, with the frame rate uncapped; the summary shows how many ms each one " +
              "costs and the card's clock. Everything is put back after its step."
            : PlayTestRunner.HuntMode
            ? "Press Start, then enter play mode, stop the boat and keep your hands off. Every script " +
              "with a LateUpdate is switched off for 15s in turn, between two baselines, and the " +
              "summary names which one takes the LateUpdate time away. Switched back on after each " +
              "step; nothing in the scene is changed."
            : "Press Start, then enter play mode. Cues appear over the Game view: sail with the Scene " +
              "view visible (60s), sail with it hidden (60s), sit still (30s).",
            MessageType.Info);
        EditorGUILayout.HelpBox("Close Shader Graph windows and turn Apply Live off first, so they are not measured too.",
                                MessageType.None);

        using (new EditorGUI.DisabledScope(PlayTestRunner.Armed))
            PlayTestRunner.SettleSeconds = EditorGUILayout.IntField(
                new GUIContent("Seconds before step 1", "Time after entering play mode to get past the intro and onto the water."),
                PlayTestRunner.SettleSeconds);

        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(PlayTestRunner.Armed))
                if (GUILayout.Button("Start", GUILayout.Height(28))) PlayTestRunner.Arm();
            using (new EditorGUI.DisabledScope(!PlayTestRunner.Armed && !PlayTestRunner.Running))
                if (GUILayout.Button("Abort", GUILayout.Height(28))) PlayTestRunner.Abort();
        }

        if (!string.IsNullOrEmpty(PlayTestRunner.CurrentCue))
        {
            EditorGUILayout.Space();
            var style = new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = 16, fontStyle = FontStyle.Bold };
            EditorGUILayout.LabelField(PlayTestRunner.CurrentCue, style);
        }

        if (!string.IsNullOrEmpty(PlayTestRunner.LastSummaryPath))
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Last summary:", EditorStyles.miniBoldLabel);
            EditorGUILayout.SelectableLabel(PlayTestRunner.LastSummaryPath, EditorStyles.miniLabel);
            if (GUILayout.Button("Show in Explorer")) EditorUtility.RevealInFinder(PlayTestRunner.LastSummaryPath);
        }
    }
}
