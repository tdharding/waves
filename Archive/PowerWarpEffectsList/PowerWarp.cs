using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Power Warp: a pinch or bulge of the whole screen round each ticked lollipop's orb, the
/// tower itself, the boat and the angel left unbent on top.
///
/// <see cref="Push"/> is handed the world's Effects Preset every frame (from
/// LevelSelectDesignerData.ApplyAesthetics), which is also where each warp's fade moves on.
/// <see cref="RendererPresetPowerWarpPass"/> (a Power Warp entry in the RendererPreset) asks <see cref="Gather"/> for what to draw.
///
/// Game code switches a warp off (its radius shrinks to nothing over the entry's Fade Time,
/// then it is off) or back on with <see cref="SetOn(string, bool)"/>.
/// </summary>
public static class PowerWarp
{
    /// <summary>Most warps on screen at once — the shader's array length.</summary>
    public const int Max = 16;

    static EffectsPreset s_preset;

    // Per tower key: how far grown the warp is (0 = off, 1 = full radius), and what game code
    // asked for, which wins over the entry's On tick until play stops.
    static readonly Dictionary<string, float> s_fade     = new Dictionary<string, float>();
    static readonly Dictionary<string, bool>  s_override = new Dictionary<string, bool>();
    static int s_lastTickFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetForPlay()
    {
        s_fade.Clear();
        s_override.Clear();
        s_lastTickFrame = -1;
        s_boat = null;
        s_angel = null;
        s_nextSearch = 0f;
    }

    /// <summary>The world's Effects Preset — called every frame. Moves each warp's fade on.</summary>
    public static void Push(EffectsPreset preset)
    {
        s_preset = preset;
        if (preset == null || preset.powerWarps == null) return;

        // Called more than once a frame (the designer pushes on every edit too) — moved once.
        bool playing = Application.isPlaying;
        if (playing && Time.frameCount == s_lastTickFrame) return;
        s_lastTickFrame = Time.frameCount;

        foreach (var e in preset.powerWarps)
        {
            if (e == null || string.IsNullOrEmpty(e.towerKey)) continue;

            float target = WantsOn(e) ? 1f : 0f;
            if (!playing || !s_fade.TryGetValue(e.towerKey, out float fade))
            {
                // Out of play there is nothing to watch it fade, so it is simply where it is going.
                s_fade[e.towerKey] = target;
                continue;
            }

            float step = e.fadeTime > 0f ? Time.deltaTime / e.fadeTime : 1f;
            s_fade[e.towerKey] = Mathf.MoveTowards(fade, target, step);
        }
    }

    /// <summary>
    /// Switches the warp on the tower built as <paramref name="towerKey"/> off (its radius shrinks
    /// to nothing over the entry's Fade Time, then it is off) or back on (grows back the same way).
    /// Holds until play stops, over the entry's own On tick.
    /// </summary>
    public static void SetOn(string towerKey, bool on)
    {
        if (string.IsNullOrEmpty(towerKey)) return;
        s_override[towerKey] = on;
    }

    /// <summary>The same, for a tower's GameObject (or anything under it).</summary>
    public static void SetOn(GameObject tower, bool on)
    {
        var source = tower != null ? tower.GetComponentInParent<PowerWarpSource>() : null;
        if (source != null) SetOn(source.key, on);
    }

    /// <summary>Whether the warp on <paramref name="towerKey"/> is switched on (it may still be growing).</summary>
    public static bool IsOn(string towerKey)
    {
        var e = s_preset != null ? s_preset.PowerWarpFor(towerKey) : null;
        return e != null && WantsOn(e);
    }

    static bool WantsOn(PowerWarpEntry e)
        => !e.deleted && (s_override.TryGetValue(e.towerKey, out bool on) ? on : e.on);

    // ─────────────────────────────────────────────
    // FOR THE RENDERER FEATURE
    // ─────────────────────────────────────────────

    /// <summary>A mesh drawn into the mask on its own, where.</summary>
    public struct MaskMesh
    {
        public Mesh mesh;
        public Matrix4x4 matrix;
    }

    /// <summary>
    /// What <paramref name="cam"/> sees of the warps this frame. For each: its centre in screen
    /// uv (xy), its radius as a share of the screen's height (z) and its feather (w) in
    /// <paramref name="shape"/>; its bend in <paramref name="bend"/>.x — above 0 a bulge, below a
    /// pinch. The masked towers, boat and angel go into the two mask lists. Returns how many.
    /// </summary>
    public static int Gather(Camera cam, Vector4[] shape, Vector4[] bend,
                             List<Renderer> maskRenderers, List<MaskMesh> maskMeshes)
    {
        using var _ = s_gatherMarker.Auto();   // DEBUG: for FrameHitchLogger
        maskRenderers.Clear();
        maskMeshes.Clear();
        if (cam == null || s_preset == null || s_preset.powerWarps == null) return 0;

        int   count  = 0;
        float aspect = cam.aspect;
        var   up     = cam.transform.up;

        foreach (var source in PowerWarpSource.All)
        {
            if (source == null || !source.ticked || !source.isActiveAndEnabled) continue;

            var e = s_preset.PowerWarpFor(source.key);
            if (e == null || e.deleted) continue;

            float fade = s_fade.TryGetValue(e.towerKey, out float f) ? f : (WantsOn(e) ? 1f : 0f);
            float worldRadius = e.radius * Mathf.SmoothStep(0f, 1f, fade) * Mathf.Abs(source.transform.lossyScale.y);
            if (worldRadius <= 1e-6f || (e.strength <= 0f && e.brightness <= 0f)) continue;

            bool any = false;
            foreach (var local in source.orbCentres)
            {
                if (count >= Max) break;

                Vector3 world = source.transform.TransformPoint(local);
                Vector3 vp    = cam.WorldToViewportPoint(world);
                if (vp.z <= 0f) continue;   // behind the camera

                Vector3 edge = cam.WorldToViewportPoint(world + up * worldRadius);
                float   dx   = (edge.x - vp.x) * aspect;
                float   dy   = edge.y - vp.y;
                float   r    = Mathf.Sqrt(dx * dx + dy * dy);
                if (r <= 1e-5f) continue;

                // Off the screen altogether.
                if (vp.x + r / aspect < 0f || vp.x - r / aspect > 1f || vp.y + r < 0f || vp.y - r > 1f) continue;

                shape[count] = new Vector4(vp.x, vp.y, r, Mathf.Clamp01(e.feather));
                bend[count]  = new Vector4(e.kind == PowerWarpEntry.Kind.Bulge ? e.strength : -e.strength,
                                           Mathf.Clamp01(e.brightness), 0f, 0f);
                count++;
                any = true;
            }

            if (!any) continue;
            if (source.maskMesh != null)
                maskMeshes.Add(new MaskMesh { mesh = source.maskMesh, matrix = source.transform.localToWorldMatrix });
            else
                AddRenderers(source.Renderers, maskRenderers);
        }

        if (count == 0) return 0;

        // The boat and the angel are never bent.
        FindBoatAndAngel();
        int before = maskRenderers.Count;
        if (s_boat != null)
        {
            // The controller points at the boat rather than sitting on it, so its boat and mesh
            // transforms are where the boat's renderers are — and its own object, in case.
            AddRenderersUnder(s_boat.transform, maskRenderers);
            AddRenderersUnder(s_boat.BoatTransform, maskRenderers);
            AddRenderersUnder(s_boat.MeshTransform, maskRenderers);
        }
        int boatCount = maskRenderers.Count - before;
        if (s_angel != null) AddRenderersUnder(s_angel.transform, maskRenderers);
        int angelCount = maskRenderers.Count - before - boatCount;
        LogMasked(boatCount, angelCount);

        // The array length is locked on first send, so the rest is always sent empty.
        for (int i = count; i < Max; i++) { shape[i] = Vector4.zero; bend[i] = Vector4.zero; }
        // DEBUG: for FrameHitchLogger — which cameras drew a warp this frame, at what size.
        if (LastOnScreenFrame != Time.frameCount) s_debugCameras.Clear();
        LastOnScreenFrame = Time.frameCount;
        s_debugCameras.Add($"{cam.name} {cam.pixelWidth}x{cam.pixelHeight} ({count} warp{(count == 1 ? "" : "s")}, " +
                           $"{maskRenderers.Count} mask renderers, {maskMeshes.Count} mask meshes)");
        return count;
    }

    /// <summary>DEBUG: the last frame a warp was on screen, for FrameHitchLogger.</summary>
    public static int LastOnScreenFrame = -100;

    static readonly List<string> s_debugCameras = new List<string>();

    /// <summary>DEBUG: the cameras that drew a warp on <see cref="LastOnScreenFrame"/>.</summary>
    public static string DebugCameras => string.Join(" | ", s_debugCameras);

    static readonly Unity.Profiling.ProfilerMarker s_gatherMarker =
        new Unity.Profiling.ProfilerMarker("PowerWarp.Gather");

    static void AddRenderers(IList<Renderer> from, List<Renderer> into)
    {
        foreach (var r in from)
        {
            // Solid things only: a particle or a trail would mask a smear round itself.
            if (r == null || !r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            into.Add(r);
        }
    }

    static readonly List<Renderer> s_found = new List<Renderer>();

    // Every solid renderer under `root` not already in the list.
    static void AddRenderersUnder(Transform root, List<Renderer> into)
    {
        if (root == null) return;
        s_found.Clear();
        root.GetComponentsInChildren(false, s_found);
        foreach (var r in s_found)
        {
            if (r == null || !r.enabled || !(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
            if (!into.Contains(r)) into.Add(r);
        }
    }

    static int s_loggedBoat = -1, s_loggedAngel = -1;

    // Debug: says what the boat and angel masks found, once each time the numbers change.
    static void LogMasked(int boat, int angel)
    {
        if (boat == s_loggedBoat && angel == s_loggedAngel) return;
        s_loggedBoat  = boat;
        s_loggedAngel = angel;
        Debug.Log($"[PowerWarp] Masking boat: {boat} renderer(s) " +
                  $"(control {(s_boat != null ? s_boat.name : "NOT FOUND")}, boat transform " +
                  $"{(s_boat != null && s_boat.BoatTransform != null ? s_boat.BoatTransform.name : "none")}, mesh transform " +
                  $"{(s_boat != null && s_boat.MeshTransform != null ? s_boat.MeshTransform.name : "none")}); " +
                  $"angel: {angel} renderer(s) ({(s_angel != null ? s_angel.name : "NOT FOUND")})");
    }

    static LevelSelectBoatControl s_boat;
    static AngelCompanion         s_angel;
    static float                  s_nextSearch;

    // Cached, and looked for again only once a second while either is missing.
    static void FindBoatAndAngel()
    {
        if (s_boat != null && s_angel != null) return;

        float now = Time.realtimeSinceStartup;
        if (now < s_nextSearch) return;
        s_nextSearch = now + 1f;

        if (s_boat  == null) s_boat  = Object.FindAnyObjectByType<LevelSelectBoatControl>();
        if (s_angel == null) s_angel = Object.FindAnyObjectByType<AngelCompanion>();
    }
}
