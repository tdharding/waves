using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The world's made-up light — the one the river runs, the landscape hills and the spikes are all
/// turned against. Where this object stands IS the light's position, and its Strength is the one
/// strength all three share, so there is nowhere else for them to disagree.
///
/// Spawned from the Level Select Lighting window, which edits this object and holds every bake.
/// Nothing here pushes: <see cref="LevelSelectDesignerData.ApplyAesthetics"/>
/// calls <see cref="Push"/> every frame, alongside the rest of the world's look.
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class LevelSelectLight : MonoBehaviour
{
    // The default is the landscape preset's strength when the two were merged, so a freshly
    // spawned light lights the hills exactly as they were.
    [Tooltip("How hard the river runs, the landscape and the spikes are turned against this " +
             "light, darkest on faces backing away from it. The lit result is multiplied by this: " +
             "below 1 darker and moodier (0 is black), past 1 up to 10x brighter. There is no " +
             "falloff with distance — where the object stands says which way the light comes " +
             "from, this says how much of it there is.")]
    [Range(0f, 10f)] public float strength = 2.02f;

    // The light the boat carries, added over this one round wherever the boat is — on the river
    // runs, the landscape hills and the river water (LevelSelectBoatLight.hlsl). Not the spikes
    // or the trees.
    [Header("Boat Light")]
    [Tooltip("How far the boat's light reaches at full brightness, in metres from the boat.")]
    [Min(0f)] public float boatLightRadius = 1f;

    [Tooltip("How many metres past the Radius the boat's light takes to fade to nothing.")]
    [Min(0f)] public float boatLightSoftness = 0.5f;

    [Tooltip("How much the boat's light brightens everything inside it. 0 leaves the pool of " +
             "light out.")]
    [Range(0f, 4f)] public float boatLightStrength = 0.3f;

    [Tooltip("How much more the faces turned towards the boat brighten, inside the same Radius. " +
             "Not on the river water, which faces straight up and so would face the boat the " +
             "same everywhere. 0 leaves it out.")]
    [Range(0f, 4f)] public float boatLightFacing = 0.3f;

    [Tooltip("The boat light's colour.")]
    public Color boatLightColour = Color.white;

    [Tooltip("How much brighter the river water's wave bands and edge ripples come out inside the " +
             "boat's light, fading back over its Softness. 0 leaves them as they are; 1 doubles " +
             "them at the middle.")]
    [Range(0f, 4f)] public float boatLightWaterLines = 0f;

    [Header("Shadows")]
    [Tooltip("How strongly the shadows show. 0 leaves them out; 1 lays each surface's Shadow " +
             "Gradient in full — black, unless a variant, stone type, the water or the fog has " +
             "its own.")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;

    [Tooltip("How soft the shadows' edges are, in texels of a 2048 shadow map — the same width " +
             "whatever Shadow Map Size is baked. 0 is a hard edge; " +
             "the edge widens the farther the shadow falls from the light.")]
    [Range(0f, 8f)] public float shadowEdgeSoftness = 1f;

    [Tooltip("Texels along each side of the baked shadow map. Bigger is sharper — and slower to " +
             "bake: 4096 is 64 MB, 8192 is 256 MB. Edge Softness stays the same width at any " +
             "size. Baked — press Bake Shadows after changing it.")]
    public int shadowMapSize = 2048;

    // Written by Bake Shadows in the Lighting window — the distance from the light to the
    // world in every direction, and where the light stood when it was baked. The shadows are cast
    // from there, so moving the light leaves them where they were until the next bake.
    [HideInInspector] public Texture2D shadowMap;
    [HideInInspector] public Vector3   shadowBakedFrom;

    // What the river water and the wave water reflect — baked by Bake Reflections in the Level
    // Select River Tuner (LevelSelectReflectionBaker), drawn by LevelSelectReflection.hlsl. How the
    // reflection LOOKS lives on the river water preset (RiverReflectionSettings); only the bake is here.
    [Header("Reflections")]
    [Tooltip("Texels along each side of the baked reflection maps, which cover the whole level. " +
             "Bigger is finer — and slower to bake: 4096 is about 190 MB. Baked — press Bake Reflections " +
             "in the Level Select River Tuner after changing it.")]
    public int reflectionMapSize = 2048;

    // Where the reflections' look lived before it moved to the river water preset. Nothing reads
    // these now but RiverReflectionSettings.TakeFromLight, which copies them onto a preset once.
    [HideInInspector] public float    reflectionStrength = 0.5f;
    [HideInInspector] public float    reflectionFadeDistance = 6f;
    [HideInInspector] public float    reflectionBlur = 1f;
    [HideInInspector] public float    reflectionWaveWobble = 1f;
    [HideInInspector] public int      reflectionSteps = 24;

    // Written by Bake Reflections — the world's height seen from above, its shade (r facing the
    // light, g reached by it), its colour (texture × colour × vertex colour), the square they
    // cover (x, z of its corner, its width in metres, texels along a side — width 0 is nothing
    // baked), and where the light stood.
    [HideInInspector] public Texture2D reflectionHeightMap;
    [HideInInspector] public Texture2D reflectionShadeMap;
    [HideInInspector] public Texture2D reflectionColourMap;
    [HideInInspector] public Vector4   reflectionRect;
    [HideInInspector] public Vector3   reflectionBakedFrom;

    /// <summary>
    /// A spot the light is meant to reach — a circle on the ground or the water. The Lit Areas
    /// section of the Lighting window traces lines from it to the light and says what stands in the way.
    /// </summary>
    [System.Serializable]
    public class LitArea
    {
        public string  name = "Lit Area";
        public Vector3 centre;
        [Min(0f)] public float radius = 0.1f;
        public bool    show = true;
    }

    // Kept by the Lit Areas section of the Lighting window, saved with the scene.
    [HideInInspector] public List<LitArea> litAreas = new List<LitArea>();

    [Header("River Glow")]
    [Tooltip("How brightly the river water lights the walls, rims, banks, hills and fog around " +
             "it. 0 leaves the glow out. Live — no need to bake again.")]
    [Range(0f, 10f)] public float glowStrength = 1f;

    [Tooltip("What the glow brightens things towards: 0 white, 1 their own colour at full " +
             "brightness, so green banks glow green. Live.")]
    [Range(0f, 1f)] public float glowKeepColour = 0f;

    [Tooltip("How much more the glow lights faces turned towards the water than faces turned " +
             "away. 0 lights every face the same. Live.")]
    [Range(0f, 1f)] public float glowFacing = 0.5f;

    [Tooltip("How far the river's glow reaches from the water, in metres. Baked — press Bake " +
             "River Glow after changing it.")]
    [Range(0.5f, 20f)] public float glowReach = 3f;

    [Tooltip("How many times closer together the river glow's baked points are than the usual " +
             "(1). 2 is twice the detail and eight times the points. Baked — press Bake River " +
             "Glow after changing it.")]
    [Range(1f, 2f)] public float riverGlowResolution = 1f;

    // Written by Bake River Glow in the Lighting window — the glow in bricks around the
    // water, the grid saying where each near brick is, that grid's corner (xyz) and its point
    // spacing (w), the same two for the far points (null / w 0 when the reach is short enough to
    // need none), and the Glow Reach and Resolution it was baked with.
    [HideInInspector] public Texture3D riverGlowAtlas;
    [HideInInspector] public Texture3D riverGlowBricks;
    [HideInInspector] public Vector4   riverGlowOrigin;
    [HideInInspector] public Texture3D riverGlowFarBricks;
    [HideInInspector] public Vector4   riverGlowFarOrigin;
    [HideInInspector] public float     riverGlowBakedReach;
    [HideInInspector] public float     riverGlowBakedResolution = 1f;

    [Header("Soul Path Glow")]
    [Tooltip("How many times closer together the soul path glow's baked points are than the " +
             "usual (1). 2 is twice the detail and eight times the points. Baked — press Bake " +
             "Soul Path Glow after changing it.")]
    [Range(1f, 2f)] public float soulGlowResolution = 1f;

    [Tooltip("How brightly each soul juice tank's pool fill lights what is around it, apart from " +
             "the routes' Glow Strength on the river water preset. 0 leaves the pools' glow out. " +
             "Live — no need to bake again.")]
    [Range(0f, 10f)] public float soulPoolGlowStrength = 1f;

    // Written by Bake Soul Path Glow in the Lighting window — the soul routes' glow in
    // bricks around their bands (xyz the way it comes from, w how much), beside it which route
    // lights each point and how far along that route the light comes from, the brick grid, its
    // corner (xyz) and point spacing (w), the reach and Resolution it was baked with, and the
    // routes by slot: the shader finds each route's band front at its slot. The routes' Strength
    // and Reveal Softness are live, on the river water preset; the pools' strength is above.
    [HideInInspector] public Texture3D    soulGlowAtlas;
    [HideInInspector] public Texture3D    soulGlowRoutes;
    [HideInInspector] public Texture3D    soulGlowBricks;
    [HideInInspector] public Vector4      soulGlowOrigin;
    [HideInInspector] public float        soulGlowBakedReach;
    [HideInInspector] public float        soulGlowBakedResolution = 1f;
    // Route ids, then each soul juice tank's pool fill (SoulPathGlow.FillSlotId), in slot order.
    [HideInInspector] public List<string> soulGlowRouteIds = new List<string>();

    // The two Distant Fade Planes (once the White Fade) — owned by the lighting, here and nowhere
    // else: tuned in the Lighting window's Distant Fade Planes section, kept in the lighting preset
    // with everything above. Live — pushed with the light every frame. A new light fades nothing.
    [Header("Distant Fade Planes")]
    public DistantFadeSettings distantFade = new DistantFadeSettings();

    private static readonly List<LevelSelectLight> Lights = new List<LevelSelectLight>();

    private static readonly int PositionId     = Shader.PropertyToID("_LevelSelectLightPosition");
    private static readonly int StrengthId     = Shader.PropertyToID("_LevelSelectLightStrength");
    private static readonly int BoatLightId    = Shader.PropertyToID("_LevelSelectBoatLight");
    private static readonly int BoatColourId   = Shader.PropertyToID("_LevelSelectBoatLightColour");
    private static readonly int BoatWaterLinesId = Shader.PropertyToID("_LevelSelectBoatLightWaterLines");
    private static readonly int ShadowMapId    = Shader.PropertyToID("_LevelSelectShadowMap");
    private static readonly int ShadowFromId   = Shader.PropertyToID("_LevelSelectShadowFrom");
    private static readonly int ShadowParamsId = Shader.PropertyToID("_LevelSelectShadowParams");
    private static readonly int GlowAtlasId    = Shader.PropertyToID("_RiverGlowAtlas");
    private static readonly int GlowBricksId   = Shader.PropertyToID("_RiverGlowBricks");
    private static readonly int GlowOriginId   = Shader.PropertyToID("_RiverGlowOrigin");
    private static readonly int GlowGridId     = Shader.PropertyToID("_RiverGlowGrid");
    private static readonly int GlowAtlasSizeId = Shader.PropertyToID("_RiverGlowAtlasSize");
    private static readonly int GlowFarBricksId = Shader.PropertyToID("_RiverGlowFarBricks");
    private static readonly int GlowFarOriginId = Shader.PropertyToID("_RiverGlowFarOrigin");
    private static readonly int GlowFarGridId   = Shader.PropertyToID("_RiverGlowFarGrid");
    private static readonly int GlowLookId      = Shader.PropertyToID("_RiverGlowLook");
    private static readonly int SoulAtlasId     = Shader.PropertyToID("_SoulGlowAtlas");
    private static readonly int SoulRoutesId    = Shader.PropertyToID("_SoulGlowRoutes");
    private static readonly int SoulBricksId    = Shader.PropertyToID("_SoulGlowBricks");
    private static readonly int SoulOriginId    = Shader.PropertyToID("_SoulGlowOrigin");
    private static readonly int SoulGridId      = Shader.PropertyToID("_SoulGlowGrid");
    private static readonly int SoulAtlasSizeId = Shader.PropertyToID("_SoulGlowAtlasSize");
    private static readonly int ReflectHeightId   = Shader.PropertyToID("_LevelSelectReflectionHeight");
    private static readonly int ReflectShadeId    = Shader.PropertyToID("_LevelSelectReflectionShade");
    private static readonly int ReflectColourId   = Shader.PropertyToID("_LevelSelectReflectionColour");
    private static readonly int ReflectRectId     = Shader.PropertyToID("_LevelSelectReflectionRect");

    // Bound while no glow is baked, so the shader always has a 3D texture to read.
    private static Texture3D _noGlow;

    // The light that has already said it has no shadows baked, so it is said once, not every frame.
    private static LevelSelectLight _warnedNoShadows;

    /// <summary>The light in the open scene, or null if none has been spawned.</summary>
    public static LevelSelectLight Current => Lights.Count > 0 ? Lights[0] : null;

    private void OnEnable()
    {
        if (!Lights.Contains(this)) Lights.Add(this);
        if (Lights.Count > 1)
            Debug.LogWarning($"[LevelSelectLight] More than one light in the scene — " +
                             $"'{Lights[0].name}' wins, '{name}' is ignored.", this);
    }

    private void OnDisable()
    {
        Lights.Remove(this);

        // Shader globals outlive the scene, and the fog sheets are drawn in the Grid Designer's
        // scenes too, where nothing pushes this light — so the last one going takes its light and
        // its shadows with it rather than leaving them on whatever scene loads next.
        if (Lights.Count == 0) Push();
    }

    /// <summary>
    /// Publishes the light. With no light in the scene the strength goes below 0 — everything flat
    /// and unlit — rather than falling back to some remembered position, so a missing light shows.
    /// </summary>
    public static void Push()
    {
        var light = Current;
        if (light == null)
        {
            Shader.SetGlobalFloat(StrengthId, -1f);   // below zero: the shaders draw flat and unlit
            Shader.SetGlobalVector(BoatLightId, Vector4.zero);
            Shader.SetGlobalFloat(BoatWaterLinesId, 0f);
            Shader.SetGlobalVector(ShadowFromId, Vector4.zero);
            PushNoGlow();
            PushNoSoulGlow();
            SoulPathGlow.PushFronts(null);
            PushReflections(null);
            DistantFadeSettings.Push(null);   // no light, no fade
            return;
        }

        Shader.SetGlobalVector(PositionId, light.transform.position);
        Shader.SetGlobalFloat(StrengthId, light.strength);
        Shader.SetGlobalVector(BoatLightId, new Vector4(light.boatLightRadius, light.boatLightSoftness,
                                                        light.boatLightStrength, light.boatLightFacing));
        Shader.SetGlobalColor(BoatColourId, light.boatLightColour);
        Shader.SetGlobalFloat(BoatWaterLinesId, light.boatLightWaterLines);
        PushShadows(light);
        PushGlow(light);
        PushSoulGlow(light);
        SoulPathGlow.PushFronts(light);
        PushReflections(light);
        DistantFadeSettings.Push(light.distantFade);
    }

    /// <summary>
    /// The baked reflection maps and the square they cover (z — its width — 0 means none baked, so
    /// the LevelSelectReflection subgraph leaves the water as it is). How they look is pushed from
    /// the river water preset, by <see cref="RiverReflectionSettings.Push"/>.
    /// </summary>
    private static void PushReflections(LevelSelectLight light)
    {
        bool baked = light != null && light.reflectionHeightMap != null && light.reflectionShadeMap != null &&
                     light.reflectionRect.z > 0f;
        if (!baked)
        {
            Shader.SetGlobalTexture(ReflectHeightId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(ReflectShadeId, Texture2D.blackTexture);
            Shader.SetGlobalTexture(ReflectColourId, Texture2D.whiteTexture);
            Shader.SetGlobalVector(ReflectRectId, Vector4.zero);
            return;
        }

        Shader.SetGlobalTexture(ReflectHeightId, light.reflectionHeightMap);
        Shader.SetGlobalTexture(ReflectShadeId, light.reflectionShadeMap);
        // A bake from before the Colour map reflects white, darkened by its shade, until baked again.
        Shader.SetGlobalTexture(ReflectColourId, light.reflectionColourMap != null
                                                     ? light.reflectionColourMap : Texture2D.whiteTexture);
        Shader.SetGlobalVector(ReflectRectId, light.reflectionRect);
    }

    /// <summary>
    /// The baked soul path glow, laid out like the river glow's near points: the bricks, which
    /// route lights each point and from how far along it, the grid saying where each brick is, the
    /// grid's corner and point spacing (w — 0 means none baked), its size with the Pool Glow
    /// Strength in w, and the atlas's size.
    /// </summary>
    private static void PushSoulGlow(LevelSelectLight light)
    {
        var atlas  = light.soulGlowAtlas;
        var routes = light.soulGlowRoutes;
        var bricks = light.soulGlowBricks;
        if (atlas == null || routes == null || bricks == null || light.soulGlowOrigin.w <= 0f)
        {
            PushNoSoulGlow();
            return;
        }

        Shader.SetGlobalTexture(SoulAtlasId, atlas);
        Shader.SetGlobalTexture(SoulRoutesId, routes);
        Shader.SetGlobalTexture(SoulBricksId, bricks);
        Shader.SetGlobalVector(SoulOriginId, light.soulGlowOrigin);
        Shader.SetGlobalVector(SoulGridId,
            new Vector4(bricks.width, bricks.height, bricks.depth, light.soulPoolGlowStrength));
        Shader.SetGlobalVector(SoulAtlasSizeId, new Vector4(atlas.width, atlas.height, atlas.depth, 0f));
    }

    private static void PushNoSoulGlow()
    {
        var none = NoGlowTexture();
        Shader.SetGlobalTexture(SoulAtlasId, none);
        Shader.SetGlobalTexture(SoulRoutesId, none);
        Shader.SetGlobalTexture(SoulBricksId, none);
        Shader.SetGlobalVector(SoulOriginId, Vector4.zero);
        Shader.SetGlobalVector(SoulGridId, Vector4.zero);
        Shader.SetGlobalVector(SoulAtlasSizeId, Vector4.one);
    }

    /// <summary>
    /// The baked river glow: the bricks and the grid saying where each one is, the grid's corner
    /// and point spacing (w — 0 means no glow, so the RiverGlow subgraph leaves everything as it
    /// is), the grid's size with the Glow Strength in w, and the atlas's size.
    /// </summary>
    private static void PushGlow(LevelSelectLight light)
    {
        var atlas  = light.riverGlowAtlas;
        var bricks = light.riverGlowBricks;
        if (atlas == null || bricks == null || light.riverGlowOrigin.w <= 0f)
        {
            PushNoGlow();
            return;
        }

        Shader.SetGlobalTexture(GlowAtlasId, atlas);
        Shader.SetGlobalTexture(GlowBricksId, bricks);
        Shader.SetGlobalVector(GlowOriginId, light.riverGlowOrigin);
        Shader.SetGlobalVector(GlowGridId,
            new Vector4(bricks.width, bricks.height, bricks.depth, light.glowStrength));
        Shader.SetGlobalVector(GlowAtlasSizeId, new Vector4(atlas.width, atlas.height, atlas.depth, 0f));
        Shader.SetGlobalVector(GlowLookId, new Vector4(light.glowKeepColour, light.glowFacing, 0f, 0f));

        // The far points, when the reach was long enough to need them.
        var far = light.riverGlowFarBricks;
        if (far != null && light.riverGlowFarOrigin.w > 0f)
        {
            Shader.SetGlobalTexture(GlowFarBricksId, far);
            Shader.SetGlobalVector(GlowFarOriginId, light.riverGlowFarOrigin);
            Shader.SetGlobalVector(GlowFarGridId, new Vector4(far.width, far.height, far.depth, 0f));
        }
        else
        {
            Shader.SetGlobalTexture(GlowFarBricksId, NoGlowTexture());
            Shader.SetGlobalVector(GlowFarOriginId, Vector4.zero);
            Shader.SetGlobalVector(GlowFarGridId, Vector4.zero);
        }
    }

    private static Texture3D NoGlowTexture()
    {
        if (_noGlow == null)
        {
            _noGlow = new Texture3D(1, 1, 1, TextureFormat.RGBA32, false)
                      { name = "NoRiverGlow", hideFlags = HideFlags.HideAndDontSave };
            _noGlow.SetPixels32(new[] { new Color32(0, 0, 0, 0) });
            _noGlow.Apply(false, true);
        }
        return _noGlow;
    }

    private static void PushNoGlow()
    {
        var none = NoGlowTexture();
        Shader.SetGlobalTexture(GlowAtlasId, none);
        Shader.SetGlobalTexture(GlowBricksId, none);
        Shader.SetGlobalTexture(GlowFarBricksId, none);
        Shader.SetGlobalVector(GlowOriginId, Vector4.zero);
        Shader.SetGlobalVector(GlowGridId, Vector4.zero);
        Shader.SetGlobalVector(GlowFarOriginId, Vector4.zero);
        Shader.SetGlobalVector(GlowFarGridId, Vector4.zero);
        Shader.SetGlobalVector(GlowAtlasSizeId, Vector4.one);
        Shader.SetGlobalVector(GlowLookId, new Vector4(0f, 0.5f, 0f, 0f));
    }

    /// <summary>
    /// The baked shadow map, where it was baked from and its size (w — 0 means no map, so the
    /// LevelSelectShadow subgraph leaves everything lit), and the Darkness and Edge Softness.
    /// </summary>
    private static void PushShadows(LevelSelectLight light)
    {
        var map = light.shadowMap;
        if (map == null)
        {
            if (_warnedNoShadows != light)
            {
                _warnedNoShadows = light;
                Debug.LogWarning($"[LevelSelectLight] '{light.name}' has no shadows baked, so there are " +
                                 "none — press Bake Shadows in the Lighting window.", light);
            }
            Shader.SetGlobalVector(ShadowFromId, Vector4.zero);
            Shader.SetGlobalTexture(ShadowMapId, Texture2D.whiteTexture);
        }
        else
        {
            Vector3 from = light.shadowBakedFrom;
            Shader.SetGlobalTexture(ShadowMapId, map);
            Shader.SetGlobalVector(ShadowFromId, new Vector4(from.x, from.y, from.z, map.width));
        }

        Shader.SetGlobalVector(ShadowParamsId,
            new Vector4(light.shadowDarkness, light.shadowEdgeSoftness, 0f, 0f));
    }
}

/// <summary>
/// The Shadow Gradients: in the baked shadows a pixel's brightness is looked up on a gradient —
/// dark tones at its left, light at its right — and the colour it lands on takes the pixel's
/// place, by as much as the light's Shadow Darkness. Each landscape variant, each stone type, the
/// river water and the fog has its own. Solid black, the default, is exactly the plain shadow.
///
/// The Light Gradients do the same out in the light, in full wherever the light falls: each
/// landscape variant, each stone type, the river water and the fog has one. Black to white, the
/// default, leaves a grey colour as it is.
///
/// Each owner draws its gradients onto a sheet here — a row each — and pushes it every frame with
/// the rest of its look. LevelSelectShadow.hlsl reads the eight sheets; the widths and row counts
/// must match the LSSHADOW_ constants there.
/// </summary>
public static class LevelSelectShadowGradients
{
    public const int Width         = 64;
    public const int LandscapeRows = 16;
    public const int StoneRows     = 16;

    public enum Sheet
    {
        Landscape = 0, Stone = 1, Water = 2, Fog = 3,
        LightLandscape = 4, LightStone = 5, LightWater = 6, LightFog = 7,
    }

    private const int FirstLightSheet = (int)Sheet.LightLandscape;

    private static readonly int[] SheetIds =
    {
        Shader.PropertyToID("_LandscapeShadowGradients"),
        Shader.PropertyToID("_RiverRunStoneShadowGradients"),
        Shader.PropertyToID("_RiverWaterShadowGradient"),
        Shader.PropertyToID("_FogShadowGradient"),
        Shader.PropertyToID("_LandscapeLightGradients"),
        Shader.PropertyToID("_RiverRunStoneLightGradients"),
        Shader.PropertyToID("_RiverWaterLightGradient"),
        Shader.PropertyToID("_FogLightGradient"),
    };
    private static readonly string[] SheetNames =
    {
        "LandscapeShadowGradients", "RiverRunStoneShadowGradients", "RiverWaterShadowGradient", "FogShadowGradient",
        "LandscapeLightGradients", "RiverRunStoneLightGradients", "RiverWaterLightGradient", "FogLightGradient",
    };

    private static readonly int OnId      = Shader.PropertyToID("_LevelSelectShadowGradientsOn");
    private static readonly int LightOnId = Shader.PropertyToID("_LevelSelectLightGradientsOn");

    private static readonly Texture2D[] Sheets = new Texture2D[8];
    private static readonly int[]       Hashes = new int[8];
    private static Vector4 _on, _lightOn;

    /// <summary>The default: solid black, which is the plain shadow.</summary>
    public static Gradient Black()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.black, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    /// <summary>The Light Gradients' default: black to white, which leaves a grey colour as it is.</summary>
    public static Gradient BlackToWhite()
    {
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(Color.black, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    /// <summary>A Light Gradient copied key by key; a missing one comes back black to white.</summary>
    public static Gradient CopyLight(Gradient from) => from == null ? BlackToWhite() : Copy(from);

    /// <summary>A gradient copied key by key — a Gradient is a reference, and sharing one would
    /// have a tuner's working copy edit the preset's underneath it.</summary>
    public static Gradient Copy(Gradient from)
    {
        if (from == null) return Black();
        var g = new Gradient { mode = from.mode };
        g.SetKeys(from.colorKeys, from.alphaKeys);
        return g;
    }

    /// <summary>
    /// Draws the rows onto the sheet and pushes it. A row past the end of the list, or a null
    /// one, is black — black to white on a Light sheet. Redrawn only when a gradient has changed; pushed every time, as the bare
    /// globals beside it are.
    /// </summary>
    public static void Push(Sheet sheet, IReadOnlyList<Gradient> rows, int rowCount)
    {
        int s = (int)sheet;

        int hash = 17 + rowCount;
        for (int i = 0; i < rowCount && rows != null && i < rows.Count; i++)
        {
            var g = rows[i];
            if (g == null) continue;
            hash = hash * 31 + i;
            hash = hash * 31 + (int)g.mode;
            foreach (var key in g.colorKeys)
                hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();
        }

        var tex = Sheets[s];
        if (tex == null || tex.height != rowCount)
        {
            if (tex != null) Object.DestroyImmediate(tex);
            tex = Sheets[s] = new Texture2D(Width, rowCount, TextureFormat.RGBA32, false, false)
            {
                name       = SheetNames[s],
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
            Hashes[s] = hash + 1;   // never matches: draw it
        }

        bool light = s >= FirstLightSheet;

        if (Hashes[s] != hash)
        {
            var pixels = new Color32[Width * rowCount];
            for (int row = 0; row < rowCount; row++)
            {
                var g = rows != null && row < rows.Count ? rows[row] : null;
                for (int x = 0; x < Width; x++)
                {
                    float t = x / (float)(Width - 1);
                    Color c = g != null ? g.Evaluate(t) : light ? new Color(t, t, t) : Color.black;
                    c.a = 1f;
                    pixels[row * Width + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            Hashes[s] = hash;
        }

        Shader.SetGlobalTexture(SheetIds[s], tex);
        if (light)
        {
            _lightOn[s - FirstLightSheet] = 1f;
            Shader.SetGlobalVector(LightOnId, _lightOn);
        }
        else
        {
            _on[s] = 1f;
            Shader.SetGlobalVector(OnId, _on);
        }
    }

    // One-row sheets (the water, the fog) reuse this list rather than making one a frame.
    private static readonly Gradient[] One = new Gradient[1];

    public static void Push(Sheet sheet, Gradient gradient)
    {
        One[0] = gradient;
        Push(sheet, One, 1);
        One[0] = null;
    }
}
