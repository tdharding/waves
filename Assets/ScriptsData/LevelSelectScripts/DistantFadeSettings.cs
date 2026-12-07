using UnityEngine;

/// <summary>
/// One Distant Fade Plane: everything washed towards its own Gradient Map with distance from the
/// boat, true at the boat and full by Radius, at Opacity — Fade Sharpness sets how soft its edge
/// is — with its own grain added to the brightness before the map is read, and its own wavy distortion bending that grain.
/// </summary>
[System.Serializable]
public class DistantFadePlane
{
    [Header("From The Boat")]
    [Tooltip("Metres from the boat to where this plane's fade is full.")]
    [Min(0f)] public float radius = 105.15f;

    [Tooltip("How far this plane pulls towards its Gradient Map. 0 = no fade, 1 = all the way.")]
    [Range(0f, 1f)] public float opacity = 0f;

    [Tooltip("How sharp this plane's edge is. 0 = it eases in all the way from the boat out to " +
             "Radius; 1 = a hard edge at Radius, with the colour true inside it.")]
    [Range(0f, 1f)] public float fadeSharpness = 0f;

    [Tooltip("Saturation out by Radius, eased in over the same distance as the fade. 0 = grey, " +
             "1 = as it is, 2 = twice as rich. Not scaled by Opacity.")]
    [Range(0f, 2f)] public float saturation = 1f;

    [Header("Gradient Map")]
    [Tooltip("What this plane fades to: each distant object's own brightness looked up on this " +
             "gradient — dark objects take the left, light objects the right. Colour is what " +
             "the fade goes to; alpha how strongly it goes there. All white is a plain white fade.")]
    public Gradient gradientMap = White();

    [Header("Vertical Overlay")]
    [Tooltip("A gradient laid over this plane, read from the bottom of the screen (left) to the " +
             "top (right), as far as the plane reaches. Colour is what it lays on at that height; " +
             "alpha how strongly. White to clear by default.")]
    public Gradient overlay = WhiteToClear();

    [Tooltip("How strongly the Vertical Overlay is laid on, separate from the plane's own " +
             "Opacity — so it can be stronger than the plane. 0 = off, 1 = all the way.")]
    [Range(0f, 1f)] public float overlayOpacity = 0f;

    [Tooltip("How much the Vertical Overlay holds to the horizon rather than the screen. 0 = " +
             "fixed to the screen, so it rocks with the camera on the waves; 1 = read from a " +
             "steady camera that ignores the waves' bob and tilt and only drifts after deliberate " +
             "moves (looking up or down, zooming, a camera change).")]
    [Range(0f, 1f)] public float horizonLock = 0f;

    [Header("Grain")]
    [Tooltip("How big this plane's grain is, as a share of its Radius. The grain lies on a sphere " +
             "round the boat, the size of Radius: turning shows other sides of it, moving slides it past.")]
    [Min(0.001f)] public float grainSize = 0.05f;

    [Tooltip("How much the grain adds to each object's brightness before it is looked up on the " +
             "Gradient Map, so the grain shows in the map's colours, towards its light end. 1 = " +
             "a whole map's width. 0 = a clean map.")]
    [Min(0f)] public float grainAmount = 0.05f;

    [Tooltip("How fast the grain turns round its sphere, in shares of Radius a second. Minus goes left.")]
    public float scrollSpeed = 0.02f;

    [Header("Wavy Distortion")]
    [Tooltip("The length of one wave, as a share of Radius. The waves run up the sphere and " +
             "push the grain round it from side to side.")]
    [Min(0.001f)] public float waveSize = 0.2f;

    [Tooltip("How far the waves push the grain sideways, in shares of Radius. 0 = no distortion.")]
    [Min(0f)] public float waveStrength = 0f;

    [Tooltip("How fast the waves move up the sphere, in shares of Radius a second. Minus goes " +
             "down, 0 holds them still.")]
    public float waveSpeed = 0f;

    /// <summary>The default map: all white, full strength — a plain white fade.</summary>
    public static Gradient White()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    /// <summary>The default Vertical Overlay: white at the bottom of the screen, clear at the top.</summary>
    public static Gradient WhiteToClear()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        return g;
    }

    /// <summary>Takes every value off <paramref name="from"/> — its own copies of the gradients.</summary>
    public void CopyFrom(DistantFadePlane from)
    {
        if (from == null) return;
        radius        = from.radius;
        opacity       = from.opacity;
        fadeSharpness = from.fadeSharpness;
        saturation    = from.saturation;
        gradientMap   = CopyGradient(from.gradientMap);
        overlay       = from.overlay != null ? CopyGradient(from.overlay) : WhiteToClear();
        overlayOpacity = from.overlayOpacity;
        horizonLock   = from.horizonLock;
        grainSize     = from.grainSize;
        grainAmount   = from.grainAmount;
        scrollSpeed   = from.scrollSpeed;
        waveSize      = from.waveSize;
        waveStrength  = from.waveStrength;
        waveSpeed     = from.waveSpeed;
    }

    private static Gradient CopyGradient(Gradient from)
    {
        if (from == null) return White();
        var g = new Gradient { mode = from.mode, colorSpace = from.colorSpace };
        g.SetKeys(from.colorKeys, from.alphaKeys);
        return g;
    }

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>The shader ids of one plane's numbers.</summary>
    internal sealed class Ids
    {
        public readonly int Radius, Opacity, Sharpness, Saturation, Grain, Waves, OverlayOpacity, HorizonLock;

        public Ids(int n)
        {
            OverlayOpacity = Shader.PropertyToID("_DistantFadeOverlayOpacity" + n);
            HorizonLock    = Shader.PropertyToID("_DistantFadeHorizonLock"    + n);
            Radius     = Shader.PropertyToID("_DistantFadeRadius"          + n);
            Opacity    = Shader.PropertyToID("_DistantFadeOpacity"         + n);
            Sharpness  = Shader.PropertyToID("_DistantFadeSharpness"       + n);
            Saturation = Shader.PropertyToID("_DistantFadeSaturationShift" + n);
            Grain      = Shader.PropertyToID("_DistantFadeGrain"           + n);
            Waves      = Shader.PropertyToID("_DistantFadeWaves"           + n);
        }
    }

    internal void Apply(Ids ids, float pushedRadius)
    {
        Shader.SetGlobalFloat(ids.Radius,     pushedRadius);
        Shader.SetGlobalFloat(ids.Opacity,    opacity);
        Shader.SetGlobalFloat(ids.OverlayOpacity, overlayOpacity);
        Shader.SetGlobalFloat(ids.HorizonLock,    horizonLock);
        Shader.SetGlobalFloat(ids.Sharpness,  fadeSharpness);
        Shader.SetGlobalFloat(ids.Saturation, saturation - 1f);
        Shader.SetGlobalVector(ids.Grain, new Vector4(grainSize, grainAmount, scrollSpeed, 0f));
        Shader.SetGlobalVector(ids.Waves, new Vector4(waveSize, waveStrength, waveSpeed, 0f));
    }
}

/// <summary>
/// The level select's Distant Fade Planes (once the White Fade): two fades out from the boat —
/// Plane 1 near, Plane 2 far, laid on top — each with its own distance, grain and wavy
/// distortion; then a gradient rising from the bottom of the world, full below Gradient Bottom
/// and gone by world Y = 1. Each plane fades to its own Gradient Map; where Plane 2 reaches it
/// overrides Plane 1.
///
/// ONE set of numbers for the whole world. Everything that wears the DistantFadePlane subgraph —
/// river runs, landscape hills, spikes, and the rest — gets the same fades, so a graph only has to
/// wire its colour through the node.
///
/// Owned by the lighting: it lives on the scene's <see cref="LevelSelectLight"/>, is tuned in the
/// Distant Fade Planes section of the Level Select Lighting window, and is kept in a
/// <see cref="LevelSelectLightingPreset"/> with the light's other numbers (Load / Save). No light
/// in the scene, no fade. Bare $Globals read by DistantFadePlane.hlsl, so nothing on disk
/// remembers them: pushed every frame by <see cref="LevelSelectLight.Push"/>.
///
/// Camera fog distance overrides (Camera Sequence shots, camera influence boxes) move Plane 2's
/// Radius. Where the boat is comes separately, from LevelSelectBoatToShaders.
/// </summary>
[System.Serializable]
public class DistantFadeSettings
{
    [Tooltip("The near plane.")]
    public DistantFadePlane plane1 = new DistantFadePlane();

    [Tooltip("The far plane, laid on top of Plane 1. Camera fog distance overrides move its " +
             "Radius, and the sky takes it when Fade Sky is ticked.")]
    public DistantFadePlane plane2 = new DistantFadePlane();

    [Header("Rising From The Bottom")]
    [Tooltip("World Y the height fade is full at. It eases to nothing by world Y = 1, so the " +
             "further below 1 this sits, the taller and softer the fade. Separate from the " +
             "planes and added after them: it adds the Rising Picture below, with its grain.")]
    public float gradientBottom = -43.13f;

    [Tooltip("What the height fade adds, read from the bottom of the screen (left) to the top " +
             "(right). Colour is what it adds at that height on screen; alpha how strongly. All " +
             "white is a plain white fade.")]
    public Gradient risingRamp = DistantFadePlane.White();

    [Tooltip("How big the height fade's grain is, as a share of the screen's height.")]
    [Min(0.001f)] public float risingGrainSize = 0.05f;

    [Tooltip("How much white the height fade's grain adds to the Rising Picture at its " +
             "brightest. It only ever lightens. 0 = a clean ramp.")]
    [Min(0f)] public float risingGrainAmount = 0.05f;

    [Tooltip("How fast the height fade's grain scrolls sideways, in screen heights a second. " +
             "Minus goes left.")]
    public float risingScrollSpeed = 0.02f;

    [Header("Sky")]
    [Tooltip("Fade the skybox with Plane 2 too. The sky is endlessly far from the boat, so it " +
             "always takes Plane 2's full fade at its Opacity — its own brightness on Plane 2's " +
             "Gradient Map — the same as the far landscape. The gradient rising from the bottom " +
             "is not applied to it.")]
    public bool fadeSky = false;

    [Tooltip("Seconds the Vertical Overlays' Horizon Lock takes to follow deliberate camera moves (looking up or down, zooming). 0 = pinned to the horizon, never follows.")]
    [Min(0f)] public float horizonCatchUp = 1.5f;

    /// <summary>Takes every value off <paramref name="from"/>, planes and Gradient Maps copied.</summary>
    public void CopyFrom(DistantFadeSettings from)
    {
        if (from == null) return;
        (plane1 ??= new DistantFadePlane()).CopyFrom(from.plane1);
        (plane2 ??= new DistantFadePlane()).CopyFrom(from.plane2);
        gradientBottom    = from.gradientBottom;
        risingRamp        = CopyGradient(from.risingRamp);
        risingGrainSize   = from.risingGrainSize;
        risingGrainAmount = from.risingGrainAmount;
        risingScrollSpeed = from.risingScrollSpeed;
        fadeSky           = from.fadeSky;
        horizonCatchUp    = from.horizonCatchUp;
    }

    private static Gradient CopyGradient(Gradient from)
    {
        var g = new Gradient();
        if (from == null) return DistantFadePlane.White();
        g.mode = from.mode;
        g.SetKeys(from.colorKeys, from.alphaKeys);
        return g;
    }

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>What a scene with no light gets: no fade at all.</summary>
    private static readonly DistantFadeSettings None = new DistantFadeSettings
    {
        plane1 = new DistantFadePlane { opacity = 0f },
        plane2 = new DistantFadePlane { opacity = 0f },
        risingGrainAmount = 0f,
        risingScrollSpeed = 0f,
    };

    private static readonly DistantFadePlane.Ids Plane1Ids = new DistantFadePlane.Ids(1);
    private static readonly DistantFadePlane.Ids Plane2Ids = new DistantFadePlane.Ids(2);

    private static readonly int GradientBottomId = Shader.PropertyToID("_DistantFadeGradientBottom");
    private static readonly int SkyId            = Shader.PropertyToID("_DistantFadeSky");
    private static readonly int GradientMapsId   = Shader.PropertyToID("_DistantFadeGradientMaps");
    private static readonly int OverlaysId       = Shader.PropertyToID("_DistantFadeOverlays");
    private static readonly int RisingRampId     = Shader.PropertyToID("_DistantFadeRisingRamp");
    private static readonly int RisingGrainId    = Shader.PropertyToID("_DistantFadeRisingGrain");

    // The height fade's ramp as the shader reads it, rebuilt only when its gradient changes.
    private static Texture2D _risingTexture;
    private static int       _risingHash;

    /// <summary>How many steps along each Gradient Map row.</summary>
    private const int MapWidth = 256;

    // Both planes' Gradient Maps as the shader reads them — Plane 1 the bottom row, Plane 2 the
    // top — rebuilt only when a gradient changes. Made here rather than saved: it is nothing but
    // what the gradients already say.
    private static Texture2D _mapsTexture;
    private static int       _mapsHash;

    // Both planes' Vertical Overlays the same way, bottom of the screen at the left.
    private static Texture2D _overlaysTexture;
    private static int       _overlaysHash;

    /// <summary>
    /// Numbers that win over the world's while set. ApplyAesthetics pushes every frame, so an
    /// override goes in here rather than being written once and stomped on the next frame.
    /// </summary>
    public static DistantFadeSettings Override;

    /// <summary>
    /// A Radius for Plane 2 that wins over the pushed numbers' while set — a Camera Sequence shot's
    /// Fog Distance Override, or a camera influence box's, for as long as it lasts. Setting it (or
    /// clearing it) takes effect at once.
    /// </summary>
    public static float? RadiusOverride
    {
        get => _radiusOverride;
        set
        {
            _radiusOverride = value;
            Shader.SetGlobalFloat(Plane2Ids.Radius, value ?? _pushedRadius);
        }
    }
    private static float? _radiusOverride;

    // Plane 2's Radius last pushed, for clearing RadiusOverride without waiting for the next push.
    private static float _pushedRadius = None.plane2.radius;

    // A Lighting Zone's replacement Gradient Maps, each at how far it replaces the plane's own —
    // the zone's opacity × how far into the zone the boat is. Set by LevelSelectLightingZone
    // before every push (play only); 0 leaves the light's maps as they are.
    private static Gradient _zoneMap1, _zoneMap2;
    private static float    _zoneAmount1, _zoneAmount2;

    /// <summary>A Lighting Zone's Gradient Maps laid over both planes' own, each by its amount (0..1).</summary>
    public static void SetZoneMaps(Gradient map1, float amount1, Gradient map2, float amount2)
    {
        _zoneMap1    = map1;
        _zoneMap2    = map2;
        _zoneAmount1 = map1 != null ? Mathf.Clamp01(amount1) : 0f;
        _zoneAmount2 = map2 != null ? Mathf.Clamp01(amount2) : 0f;
    }

    /// <summary>No Lighting Zone: the planes show the light's own Gradient Maps.</summary>
    public static void ClearZoneMaps() => SetZoneMaps(null, 0f, null, 0f);

    // Statics outlive play with domain reload off: the last run's zone is let go of.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetZoneMaps() => ClearZoneMaps();

    /// <summary>The world's Plane 2 Radius as last pushed, whatever RadiusOverride says.</summary>
    public static float PushedRadius => _pushedRadius;

    /// <summary>The shader global holding Plane 2's Radius, for tools that read it back.</summary>
    public const string Plane2RadiusGlobal = "_DistantFadeRadius2";

    /// <summary>This world's numbers, or no fade without a preset — unless an override is set.</summary>
    public static void Push(DistantFadeSettings settings)
    {
        (Override ?? settings ?? None).Apply();
    }

    /// <summary>Push these numbers now, without waiting for the next ApplyAesthetics.</summary>
    public void PushNow() => Apply();

    private void Apply()
    {
        var p1 = plane1 ?? None.plane1;
        var p2 = plane2 ?? None.plane2;

        _pushedRadius = p2.radius;
        p1.Apply(Plane1Ids, p1.radius);
        p2.Apply(Plane2Ids, _radiusOverride ?? p2.radius);

        Shader.SetGlobalFloat(GradientBottomId, gradientBottom);
        Shader.SetGlobalFloat(SkyId,            fadeSky ? 1f : 0f);
        DistantFadeSteadyView.CatchUp = horizonCatchUp;
        Shader.SetGlobalTexture(GradientMapsId, MapsTexture(p1.gradientMap, p2.gradientMap,
                                                            _zoneMap1, _zoneAmount1, _zoneMap2, _zoneAmount2));
        Shader.SetGlobalTexture(OverlaysId,     OverlaysTexture(p1.overlay, p2.overlay));
        PushRising(risingRamp, risingGrainSize, risingGrainAmount, risingScrollSpeed);
    }

    private static void PushRising(Gradient ramp, float size, float amount, float scroll)
    {
        Shader.SetGlobalTexture(RisingRampId, RisingTexture(ramp));
        Shader.SetGlobalVector(RisingGrainId, new Vector4(size, amount, scroll, 0f));
    }

    /// <summary>The height fade's ramp, bottom of the screen at the left, sRGB, clamped.</summary>
    private static Texture2D RisingTexture(Gradient ramp)
    {
        ramp ??= DistantFadePlane.White();

        int hash = Hash(17, ramp);
        if (_risingTexture != null && hash == _risingHash) return _risingTexture;

        if (_risingTexture == null)
        {
            _risingTexture = new Texture2D(MapWidth, 1, TextureFormat.RGBA32, false, false)
            {
                name       = "DistantFadeRisingRamp",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
        }

        var pixels = new Color32[MapWidth];
        for (int x = 0; x < MapWidth; x++)
            pixels[x] = ramp.Evaluate(x / (float)(MapWidth - 1));

        _risingTexture.SetPixels32(pixels);
        _risingTexture.Apply(false, false);
        _risingHash = hash;
        return _risingTexture;
    }

    // The node is also worn outside the level select, where nothing calls ApplyAesthetics — give
    // it plain white maps from the start, so the rising gradient reads what it always did rather
    // than an unset texture.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    private static void PushDefault()
    {
        Shader.SetGlobalTexture(GradientMapsId, MapsTexture(None.plane1.gradientMap, None.plane2.gradientMap));
        Shader.SetGlobalTexture(OverlaysId,     OverlaysTexture(None.plane1.overlay, None.plane2.overlay));
        PushRising(None.risingRamp, None.risingGrainSize, None.risingGrainAmount, None.risingScrollSpeed);
    }

    /// <summary>
    /// Both maps, dark at the left. sRGB like the colours picked in them, clamped so neither end
    /// wraps round into the other, two rows so each plane reads only its own.
    /// </summary>
    private static Texture2D MapsTexture(Gradient map1, Gradient map2,
                                         Gradient zone1 = null, float zoneAmount1 = 0f,
                                         Gradient zone2 = null, float zoneAmount2 = 0f) =>
        TwoRows(ref _mapsTexture, ref _mapsHash, "DistantFadeGradientMaps",
                map1 ?? DistantFadePlane.White(), map2 ?? DistantFadePlane.White(),
                zone1, zoneAmount1, zone2, zoneAmount2);

    /// <summary>Both Vertical Overlays, bottom of the screen at the left, laid out as the maps are.</summary>
    private static Texture2D OverlaysTexture(Gradient overlay1, Gradient overlay2) =>
        TwoRows(ref _overlaysTexture, ref _overlaysHash, "DistantFadeOverlays",
                overlay1 ?? DistantFadePlane.WhiteToClear(), overlay2 ?? DistantFadePlane.WhiteToClear());

    /// <summary>
    /// Two gradients as a two-row texture — row 0 Plane 1, row 1 Plane 2 — rebuilt only when one
    /// changes. A row's <paramref name="over1"/>/<paramref name="over2"/> gradient, if given, replaces
    /// it by its amount (colour and alpha both slide across) — a Lighting Zone's maps.
    /// </summary>
    private static Texture2D TwoRows(ref Texture2D texture, ref int lastHash, string name,
                                     Gradient row1, Gradient row2,
                                     Gradient over1 = null, float amount1 = 0f,
                                     Gradient over2 = null, float amount2 = 0f)
    {
        if (over1 == null || amount1 <= 0f) { over1 = null; amount1 = 0f; }
        if (over2 == null || amount2 <= 0f) { over2 = null; amount2 = 0f; }

        int hash = Hash(Hash(17, row1), row2);
        if (over1 != null) hash = Hash(hash * 31 + amount1.GetHashCode(), over1);
        if (over2 != null) hash = Hash(hash * 37 + amount2.GetHashCode(), over2);
        if (texture != null && hash == lastHash) return texture;

        if (texture == null)
        {
            texture = new Texture2D(MapWidth, 2, TextureFormat.RGBA32, false, false)
            {
                name       = name,
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
        }

        var pixels = new Color32[MapWidth * 2];
        for (int x = 0; x < MapWidth; x++)
        {
            float t = x / (float)(MapWidth - 1);
            Color c1 = row1.Evaluate(t);
            Color c2 = row2.Evaluate(t);
            if (over1 != null) c1 = Color.Lerp(c1, over1.Evaluate(t), amount1);
            if (over2 != null) c2 = Color.Lerp(c2, over2.Evaluate(t), amount2);
            pixels[x]            = c1;
            pixels[MapWidth + x] = c2;
        }

        texture.SetPixels32(pixels);
        texture.Apply(false, false);
        lastHash = hash;
        return texture;
    }

    private static int Hash(int hash, Gradient g)
    {
        hash = hash * 31 + (int)g.mode;
        foreach (var key in g.colorKeys)
            hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();
        foreach (var key in g.alphaKeys)
            hash = hash * 31 + key.alpha.GetHashCode() * 7 + key.time.GetHashCode();
        return hash;
    }
}

/// <summary>
/// The steady camera the Vertical Overlays' Horizon Lock reads from: the game camera with its
/// height and up-or-down tilt eased slowly after the real one (SmoothDamp, CatchUp seconds), so
/// the waves' quick bob and tilt never reach it while deliberate moves still arrive. Sideways
/// position, turn and roll are the real camera's. A jump bigger than a cut's (SnapHeight /
/// SnapPitch in one frame) is taken at once rather than eased across.
///
/// Pushed as _DistantFadeSteadyViewProj in beginCameraRendering (the camera rig moves in
/// LateUpdate). Every other camera - Scene view, previews, edit mode - gets its own matrix, so
/// the lock changes nothing there.
/// </summary>
public static class DistantFadeSteadyView
{
    /// <summary>Seconds the steady camera takes to follow; 0 = pinned, never follows. Set by DistantFadeSettings.</summary>
    public static float CatchUp = 1.5f;
    private const float SnapHeight = 5f;
    private const float SnapPitch  = 20f;

    private static readonly int SteadyViewProjId = Shader.PropertyToID("_DistantFadeSteadyViewProj");

    private static bool  _started;
    private static int   _frame = -1;
    private static float _height, _heightVelocity;
    private static float _pitch,  _pitchVelocity;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    private static void Hook()
    {
        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += OnBeginCamera;
        _started = false;
    }

    private static void OnBeginCamera(UnityEngine.Rendering.ScriptableRenderContext context, Camera cam)
    {
        bool steady = Application.isPlaying && cam.cameraType == CameraType.Game && cam == Camera.main;
        if (!steady)
        {
            Shader.SetGlobalMatrix(SteadyViewProjId, cam.projectionMatrix * cam.worldToCameraMatrix);
            return;
        }

        Vector3 pos   = cam.transform.position;
        Vector3 euler = cam.transform.rotation.eulerAngles;
        float   pitch = Mathf.DeltaAngle(0f, euler.x);

        // Once a frame: stacked cameras fire this more than once.
        if (_frame != Time.frameCount)
        {
            _frame = Time.frameCount;
            if (!_started || Mathf.Abs(pos.y - _height) > SnapHeight ||
                Mathf.Abs(Mathf.DeltaAngle(_pitch, pitch)) > SnapPitch)
            {
                _height = pos.y;
                _pitch  = pitch;
                _heightVelocity = _pitchVelocity = 0f;
                _started = true;
            }
            else
            {
                if (CatchUp > 0f) {
                _height = Mathf.SmoothDamp(_height, pos.y, ref _heightVelocity, CatchUp);
                _pitch  = Mathf.SmoothDampAngle(_pitch, pitch, ref _pitchVelocity, CatchUp);
                }
            }
        }

        // Unity's view matrix: the camera's pose with z flipped, inverted.
        var pose = Matrix4x4.TRS(new Vector3(pos.x, _height, pos.z),
                                 Quaternion.Euler(_pitch, euler.y, euler.z),
                                 new Vector3(1f, 1f, -1f));
        Shader.SetGlobalMatrix(SteadyViewProjId, cam.projectionMatrix * pose.inverse);
    }
}
