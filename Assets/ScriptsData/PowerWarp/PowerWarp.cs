using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The Power Warp: a pinch or bulge of the whole screen round each ticked lollipop's orb, the
/// tower itself, the boat and the angel left unbent on top.
///
/// How each warp bends is the Power Warp Preset on its tower's tick (<see cref="PowerWarpSource.preset"/>).
/// <see cref="Push"/> is handed the world's Effects Preset every frame (from
/// LevelSelectDesignerData.ApplyAesthetics) — its Draw Distance holds for every warp — which is
/// also where each warp's fade moves on. <see cref="RendererPresetPowerWarpPass"/> (a Power Warp
/// entry in the RendererPreset) asks <see cref="Gather"/> for what to draw.
///
/// An orb with something between it and the camera (a wall, a hill, another tower) has its warp
/// shrink away over its preset's Fade Time, and grow back once it is seen again — one ray per orb,
/// as the street lights' glow points do. Its own tower, the boat and the angel never hide it.
///
/// Game code switches a warp off (its radius shrinks to nothing over its preset's Fade Time,
/// then it is off) or back on with <see cref="SetOn(string, bool)"/>.
/// </summary>
public static class PowerWarp
{
    /// <summary>Most warps on screen at once — the shader's array length.</summary>
    public const int Max = 16;

    static EffectsPreset s_effects;

    // Per tower key: how far grown the warp is (0 = off, 1 = full radius), and what game code
    // asked for, which wins over the preset's On tick until play stops.
    static readonly Dictionary<string, float> s_fade     = new Dictionary<string, float>();
    static readonly Dictionary<string, bool>  s_override = new Dictionary<string, bool>();

    // Per tower key, per orb: how far grown it is while seen (1) or hidden behind something (0).
    static readonly Dictionary<string, List<float>> s_seen = new Dictionary<string, List<float>>();
    static int s_lastTickFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetForPlay()
    {
        s_fade.Clear();
        s_override.Clear();
        s_seen.Clear();
        s_lastTickFrame = -1;
        s_boat = null;
        s_angel = null;
        s_nextSearch = 0f;
    }

    /// <summary>
    /// The world's Effects Preset (null = none: no Draw Distance) — called every frame. Moves each
    /// warp's fade on: towards on when it is switched on and, in play, within Draw Distance of the
    /// camera; towards off otherwise.
    /// </summary>
    public static void Push(EffectsPreset effects)
    {
        s_effects = effects;

        // Called more than once a frame (the designer pushes on every edit too) — moved once.
        bool playing = Application.isPlaying;
        if (playing && Time.frameCount == s_lastTickFrame) return;
        s_lastTickFrame = Time.frameCount;

        var cam = playing ? Camera.main : null;
        if (playing) FindBoatAndAngel();
        foreach (var source in PowerWarpSource.All)
        {
            if (source == null || string.IsNullOrEmpty(source.key)) continue;
            var p = PowerWarpPreset.Showing(source.preset);

            // Out of play the camera is looked at as each one draws (Gather), not here.
            bool  wanted = WantsOn(source, p) && (!playing || InReach(source, cam));
            float target = wanted ? 1f : 0f;
            if (!playing || !s_fade.TryGetValue(source.key, out float fade))
            {
                // Out of play there is nothing to watch it fade, so it is simply where it is going.
                s_fade[source.key] = target;
                if (playing && wanted) MoveSeen(source, cam, 1f);
                continue;
            }

            float step = p != null && p.fadeTime > 0f ? Time.deltaTime / p.fadeTime : 1f;
            s_fade[source.key] = Mathf.MoveTowards(fade, target, step);

            // Each orb's ray only while the warp is wanted — an off one has nothing to hide.
            if (wanted) MoveSeen(source, cam, step);
        }
    }

    /// <summary>
    /// Moves each of <paramref name="source"/>'s orbs towards seen (nothing between it and
    /// <paramref name="cam"/>) or hidden by <paramref name="step"/>. 1 lands it straight there.
    /// </summary>
    static void MoveSeen(PowerWarpSource source, Camera cam, float step)
    {
        if (!s_seen.TryGetValue(source.key, out var seen))
            s_seen[source.key] = seen = new List<float>();

        int orbs = source.orbCentres.Count;
        while (seen.Count < orbs) seen.Add(1f);
        if (seen.Count > orbs) seen.RemoveRange(orbs, seen.Count - orbs);

        for (int i = 0; i < orbs; i++)
        {
            float target = IsSeen(source, source.transform.TransformPoint(source.orbCentres[i]), cam) ? 1f : 0f;
            seen[i] = Mathf.MoveTowards(seen[i], target, step);
        }
    }

    // How far grown orb `index` is for being seen: in play its fade; out of play a straight cut, for
    // this camera.
    static float SeenAt(PowerWarpSource source, int index, Vector3 world, Camera cam, bool playing)
    {
        if (!playing) return IsSeen(source, world, cam) ? 1f : 0f;
        return s_seen.TryGetValue(source.key, out var seen) && index < seen.Count
             ? Mathf.SmoothStep(0f, 1f, seen[index])
             : 1f;
    }

    // Colliders with this tag are seen through, as they are for the street lights' glow: the arena
    // walls are left out of the picture by their shader but keep their colliders.
    const string SeenThroughTag = "OuterWalls";

    static readonly RaycastHit[] s_hits = new RaycastHit[16];

    /// <summary>
    /// Whether nothing stands between the orb centre <paramref name="world"/> and
    /// <paramref name="cam"/>. Cast from the orb out to the camera, so the orb's own collider —
    /// which the ray starts inside — is never what it hits. The tower itself, the boat, the angel
    /// and triggers are seen through. True with no camera.
    /// </summary>
    static bool IsSeen(PowerWarpSource source, Vector3 world, Camera cam)
    {
        if (cam == null) return true;

        Vector3 delta = cam.transform.position - world;
        float   dist  = delta.magnitude - cam.nearClipPlane;
        if (dist <= 0.01f) return true;

        int hits = Physics.RaycastNonAlloc(world, delta.normalized, s_hits, dist, ~0, QueryTriggerInteraction.Ignore);
        hits = Mathf.Min(hits, s_hits.Length);
        for (int i = 0; i < hits; i++)
        {
            var col = s_hits[i].collider;
            if (col == null || col.CompareTag(SeenThroughTag)) continue;

            var t = col.transform;
            if (t.IsChildOf(source.transform)) continue;
            if (s_boat != null && (t.IsChildOf(s_boat.transform) ||
                                   (s_boat.BoatTransform != null && t.IsChildOf(s_boat.BoatTransform)) ||
                                   (s_boat.MeshTransform != null && t.IsChildOf(s_boat.MeshTransform)))) continue;
            if (s_angel != null && t.IsChildOf(s_angel.transform)) continue;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Whether any of <paramref name="source"/>'s orbs is within the Effects Preset's Draw Distance
    /// of <paramref name="cam"/>. True with no limit set, no Effects Preset, or no camera.
    /// </summary>
    static bool InReach(PowerWarpSource source, Camera cam)
    {
        var effects = EffectsPreset.Showing(s_effects);
        if (effects == null || effects.drawDistance <= 0f || cam == null) return true;

        float   reachSq = effects.drawDistance * effects.drawDistance;
        Vector3 eye     = cam.transform.position;
        foreach (var local in source.orbCentres)
            if ((source.transform.TransformPoint(local) - eye).sqrMagnitude <= reachSq) return true;
        return false;
    }

    /// <summary>
    /// Switches the warp on the tower built as <paramref name="towerKey"/> off (its radius shrinks
    /// to nothing over its preset's Fade Time, then it is off) or back on (grows back the same way).
    /// Holds until play stops, over the preset's own On tick.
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
        if (string.IsNullOrEmpty(towerKey)) return false;
        foreach (var source in PowerWarpSource.All)
            if (source != null && source.key == towerKey)
                return WantsOn(source, PowerWarpPreset.Showing(source.preset));
        return false;
    }

    /// <summary>
    /// How far grown the warp on <paramref name="source"/> is: 0 = off, 1 = full — what its orbs'
    /// light points are scaled by. Before anything has moved it on, simply on or off.
    /// </summary>
    public static float Grown(PowerWarpSource source)
    {
        if (source == null || string.IsNullOrEmpty(source.key)) return 0f;
        if (s_fade.TryGetValue(source.key, out float fade)) return Mathf.SmoothStep(0f, 1f, fade);
        return WantsOn(source, PowerWarpPreset.Showing(source.preset)) ? 1f : 0f;
    }

    // Ticked, wearing a preset, and switched on — by game code if it has said, else by the preset.
    static bool WantsOn(PowerWarpSource source, PowerWarpPreset p)
        => source.ticked && p != null &&
           (s_override.TryGetValue(source.key, out bool on) ? on : p.on);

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
    /// pinch; its brightness in .y; its row of <see cref="GradientTexture"/> in .z. The masked
    /// towers, boat and angel go into the two mask lists. Returns how many.
    /// </summary>
    public static int Gather(Camera cam, Vector4[] shape, Vector4[] bend,
                             List<Renderer> maskRenderers, List<MaskMesh> maskMeshes)
    {
        using var _ = s_gatherMarker.Auto();   // DEBUG: for FrameHitchLogger
        maskRenderers.Clear();
        maskMeshes.Clear();
        if (cam == null) return 0;
        bool playing = Application.isPlaying;

        int   count  = 0;
        float aspect = cam.aspect;
        var   up     = cam.transform.up;
        if (!playing) FindBoatAndAngel();

        foreach (var source in PowerWarpSource.All)
        {
            if (source == null || !source.ticked || !source.isActiveAndEnabled) continue;

            var e = PowerWarpPreset.Showing(source.preset);
            if (e == null) continue;

            // Out of play nothing fades, so Draw Distance is a straight cut, for this camera.
            if (!playing && !InReach(source, cam)) continue;

            float fade = s_fade.TryGetValue(source.key, out float f) ? f : (WantsOn(source, e) ? 1f : 0f);
            float worldRadius = e.radius * Mathf.SmoothStep(0f, 1f, fade) * Mathf.Abs(source.transform.lossyScale.y);
            if (worldRadius <= 1e-6f || (e.strength <= 0f && e.brightness <= 0f)) continue;

            bool any = false;
            for (int o = 0; o < source.orbCentres.Count; o++)
            {
                if (count >= Max) break;

                Vector3 world = source.transform.TransformPoint(source.orbCentres[o]);
                Vector3 vp    = cam.WorldToViewportPoint(world);
                if (vp.z <= 0f) continue;   // behind the camera

                // Hidden behind something: shrunk away (or, out of play, simply not drawn).
                float orbRadius = worldRadius * SeenAt(source, o, world, cam, playing);
                if (orbRadius <= 1e-6f) continue;

                Vector3 edge = cam.WorldToViewportPoint(world + up * orbRadius);
                float   dx   = (edge.x - vp.x) * aspect;
                float   dy   = edge.y - vp.y;
                float   r    = Mathf.Sqrt(dx * dx + dy * dy);
                if (r <= 1e-5f) continue;

                // Off the screen altogether.
                if (vp.x + r / aspect < 0f || vp.x - r / aspect > 1f || vp.y + r < 0f || vp.y - r > 1f) continue;

                shape[count] = new Vector4(vp.x, vp.y, r, Mathf.Clamp01(e.feather));
                bend[count]  = new Vector4(e.kind == PowerWarpPreset.Kind.Bulge ? e.strength : -e.strength,
                                           Mathf.Clamp01(e.brightness), (count + 0.5f) / Max, 0f);
                s_slotGradients[count] = e.brightnessGradient;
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
        BuildGradients(count);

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

    // ─────────────────────────────────────────────
    // BRIGHTNESS GRADIENT MAPS
    // ─────────────────────────────────────────────

    /// <summary>How many steps along each Brightness Gradient Map row.</summary>
    const int GradientWidth = 64;

    static readonly Gradient[] s_slotGradients = new Gradient[Max];
    static Texture2D s_gradients;
    static int       s_gradientsHash;

    /// <summary>
    /// Each warp's Brightness Gradient Map as the shader reads it: one row per warp, in the order
    /// <see cref="Gather"/> handed them out (its bend.z says which), dark at the left. sRGB like the
    /// colours picked in them, rebuilt only when one changes.
    /// </summary>
    public static Texture2D GradientTexture
    {
        get { if (s_gradients == null) BuildGradients(0); return s_gradients; }
    }

    static void BuildGradients(int count)
    {
        int hash = 17;
        for (int k = 0; k < count; k++) hash = Hash(hash, s_slotGradients[k]);
        if (s_gradients != null && hash == s_gradientsHash) return;

        if (s_gradients == null)
        {
            s_gradients = new Texture2D(GradientWidth, Max, TextureFormat.RGBA32, false, false)
            {
                name       = "PowerWarpGradients",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
        }

        var pixels = new Color32[GradientWidth * Max];
        for (int k = 0; k < Max; k++)
        {
            // Rows past the warps in use are never read; white is the plain lift.
            var g = k < count ? s_slotGradients[k] : null;
            for (int x = 0; x < GradientWidth; x++)
                pixels[k * GradientWidth + x] = g != null ? (Color32)g.Evaluate(x / (float)(GradientWidth - 1))
                                                          : new Color32(255, 255, 255, 255);
        }

        s_gradients.SetPixels32(pixels);
        s_gradients.Apply(false, false);
        s_gradientsHash = hash;
    }

    static int Hash(int hash, Gradient g)
    {
        if (g == null) return hash * 31;
        hash = hash * 31 + (int)g.mode;
        foreach (var key in g.colorKeys)
            hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();
        foreach (var key in g.alphaKeys)
            hash = hash * 31 + key.alpha.GetHashCode() * 7 + key.time.GetHashCode();
        return hash;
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
