using System;
using UnityEngine;

/// <summary>
/// How the baked reflections look on the river water and the wave water — everything about them
/// that can change after the bake. Carried on the river water preset, authored in the Level Select
/// River Tuner's Reflections section, and pushed by <see cref="LevelSelectDesignerData.ApplyAesthetics"/>.
///
/// The baked maps themselves, and the Bake Resolution they are baked at, stay on the scene's
/// <see cref="LevelSelectLight"/>: they are made from that scene's world and saved with it.
/// Drawn by LevelSelectReflection.hlsl. What is reflected is the colour baked into the Colour map,
/// darkened by its shade (the old Gradient Map went, 2026-11-29 — Archive/ReflectionGradient).
///
/// The defaults are what the reflections looked like when these lived on the light, so the five
/// that came with the move (Shadow Darkness aside) start out doing nothing.
/// </summary>
[Serializable]
public class RiverReflectionSettings
{
    [Tooltip("How much the reflection shows over the water. 0 leaves it out; 1 is the reflection " +
             "alone where it is nearest.")]
    [Range(0f, 1f)] public float strength = 0.5f;

    [Tooltip("How far from the water, in metres along the reflected line of sight, a thing can " +
             "stand and still be reflected — fading out towards it.")]
    [Range(0.1f, 250f)] public float fadeDistance = 6f;

    [Tooltip("How the reflection fades towards the Fade Distance. 1 fades evenly; below 1 it holds " +
             "on and drops away near the end; above 1 it fades quickly close to the water.")]
    [Range(0.25f, 4f)] public float fadeCurve = 1f;

    [Tooltip("How soft the reflection is. 0 is sharp; each 1 halves the detail.")]
    [Range(0f, 6f)] public float blur = 1f;

    [Tooltip("How soft the reflection's edges are, in metres. Where the reflected line of sight only " +
             "clips the edge of a thing — runs inside it for less than this before coming out again — " +
             "the reflection fades away, so outlines fade into the water instead of breaking into " +
             "jagged steps. Things thinner than this go faint. 0 leaves the edges hard.")]
    [Range(0f, 3f)] public float edgeSoftness = 0f;

    [Tooltip("How much the reflected things are shaded by which way they face the light. 1 is " +
             "full shading — faces turned away go dark; 0 reflects every face as if it faced the " +
             "light square on, so only the shadows are left.")]
    [Range(0f, 1f)] public float lightFacing = 1f;

    [Tooltip("How dark the light's baked shadows are in the reflection. 0 leaves them out; 1 is " +
             "the darkest. The reflection's own — the light's Shadow Darkness is left alone.")]
    [Range(0f, 1f)] public float shadowDarkness = 0.5f;

    [Tooltip("How much stronger the reflected colours are — pushed away from grey, so tints show " +
             "more in the water. 0 leaves them as baked; 1 doubles how far each colour is from grey.")]
    [Range(0f, 3f)] public float colourBoost = 0f;

    [Tooltip("How much of the sky shows in the water where the reflected line of sight meets nothing " +
             "— the level's own skybox, gradient and clouds, as it looks overhead. Mirrored things " +
             "fade out into it. Weaker looking down and under the Wave Bands lines, as the rest of " +
             "the reflection is. Needs a Skybox Generator sky on the level. 0 leaves the sky out.")]
    [Range(0f, 1f)] public float sky = 0f;

    [Tooltip("How much weaker the reflection is where the camera looks down on the water rather " +
             "than across it, as real water does. 0 is the same from any angle; 1 leaves no " +
             "reflection at all looking straight down.")]
    [Range(0f, 1f)] public float angleFade = 0f;

    [Tooltip("How many metres along the reflected line of sight the reflection takes to come in " +
             "from where a bank meets the water — softening the hard line at the water's edge. " +
             "0 leaves the line hard.")]
    [Range(0f, 5f)] public float shoreFade = 0f;

    [Tooltip("How much the river water's Wave Bands lines hide the reflection ON the lines (inner). " +
             "0 not at all; 1 the reflection shows only in the gaps between the lines. River water only.")]
    [Range(0f, 1f)] public float waveBandCover = 0f;

    [Tooltip("The reverse of Wave Band Cover: how much the reflection is hidden in the GAPS between " +
             "the Wave Bands lines (outer). 0 not at all; 1 the reflection shows only on the lines. " +
             "River water only.")]
    [Range(0f, 1f)] public float waveBandCoverOuter = 0f;

    [Tooltip("How far the river water's Wave Bands bend the reflection, each band tilting it as a " +
             "ridge of the Wave Band Bend Shape curve would — so it breaks into slices along the " +
             "bands. 0 no bending. River water only.")]
    [Range(0f, 2f)] public float waveBandBend = 0f;

    [Tooltip("The ridge Wave Band Bend tilts the reflection by, across one band, drawn as a curve — " +
             "its own, apart from the boat light's Bump Shape. Left of the graph is the band's back " +
             "edge, right its front; up is higher. Steep parts of the curve bend the reflection hard, " +
             "flat parts not at all, and the slope's direction says which way. The water between " +
             "bands stays flat. The default rises smoothly to the band's middle and back down.")]
    public AnimationCurve waveBandBendShape = RiverEdgeRippleSettings.DefaultBumpShape();

    [Tooltip("The most Wave Band Bend may tilt the reflection — 1 is a 45° tilt of the mirror. " +
             "Steeper parts of the Bend Shape curve stop there instead of throwing the reflection " +
             "further. 0 is no limit.")]
    [Range(0f, 2f)] public float waveBandBendLimit = 0f;

    [Tooltip("How much the bands' grain roughens the bend, so each slice of the reflection looks " +
             "worn — specks of it tilted a little this way and that. On the Wave Bands lines only, " +
             "at the bands' own Grain Size (Water Lines > Wave Bands). Held by Bend Limit like the " +
             "rest of the bend. 0 none.")]
    [Range(0f, 1f)] public float waveBandBendGrain = 0f;

    // Set once these numbers have been taken off the scene's light, where they lived before the
    // move — so a preset takes them only once, and a copy of one never takes them again.
    [HideInInspector] public bool takenFromLight;

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — wins over the world's preset, as
    /// <see cref="RiverDepthSettings.Live"/> does.
    /// </summary>
    public static RiverReflectionSettings Live;

    /// <summary>What a world with no preset gets — the defaults.</summary>
    private static readonly RiverReflectionSettings Default = new RiverReflectionSettings();

    private static readonly int ParamsId   = Shader.PropertyToID("_LevelSelectReflectionParams");
    private static readonly int MarchId    = Shader.PropertyToID("_LevelSelectReflectionMarch");
    private static readonly int LookId     = Shader.PropertyToID("_LevelSelectReflectionLook");
    private static readonly int WaveBandsId = Shader.PropertyToID("_LevelSelectReflectionWaveBands");
    private static readonly int BendId      = Shader.PropertyToID("_LevelSelectReflectionBend");
    private static readonly int BendShapeId = Shader.PropertyToID("_LevelSelectReflectionBendShape");

    /// <summary>
    /// How many points of the Wave Band Bend Shape curve go to the shader, evenly across one band.
    /// Must match LSREFLECT_BEND_SHAPE_SAMPLES in LevelSelectReflectionRiver.hlsl — a global array's
    /// length is fixed by its first push, so it is always sent at exactly this length.
    /// </summary>
    public const int BendShapeSamples = 128;

    // Refilled on every push rather than allocated, since the push runs every frame.
    private static readonly float[] BendShapeBuffer = new float[BendShapeSamples];

    // TEMP — Show Side Pictures (River Tuner > Reflections): the reflection shows which side picture
    // each pixel took. Never saved. Remove once the stretch marks are gone.
    public static bool ShowSidePictures;
    private static readonly int DebugId = Shader.PropertyToID("_LevelSelectReflectionDebug");

    // TEMP — Show Why Faint (River Tuner > Reflections, 2026-12-06): each water pixel painted by what
    // weakens its reflection. Never saved. Remove once the dark-area reflections are explained.
    public static bool ShowWhyFaint;

    // TEMP — Show Fill (Gizmo Manager toolbar, 2026-12-06): the water painted by the boat light's
    // Reflection Fill — red where it is laid on, blue the pool it would fill. Plus a [ReflFill] log
    // from LevelSelectLight.Push while on. Never saved. Remove once Reflection Fill shows.
    public static bool ShowFill;

    public static void PushDebug() =>
        Shader.SetGlobalVector(DebugId, new Vector4(ShowSidePictures ? 1f : 0f, ShowWhyFaint ? 1f : 0f,
                                                    ShowFill ? 1f : 0f, 0f));

    /// <summary>The numbers in force: the tuner's while it drives, this world's otherwise.</summary>
    public static RiverReflectionSettings Resolve(RiverReflectionSettings settings) => Live ?? settings ?? Default;

    /// <summary>
    /// Publishes the look to the shaders. Every frame, not once — bare globals are emptied by the
    /// next shader reimport and nothing brings them back but the next push. The maps and the square
    /// they cover are pushed by <see cref="LevelSelectLight.Push"/>.
    /// </summary>
    public static void Push(RiverReflectionSettings settings) => Resolve(settings).Apply();

    private void Apply()
    {
        Shader.SetGlobalVector(ParamsId, new Vector4(strength, fadeDistance, blur, 0f));
        Shader.SetGlobalVector(MarchId,  new Vector4(0f, shadowDarkness, edgeSoftness, colourBoost));
        Shader.SetGlobalVector(LookId,   new Vector4(lightFacing, fadeCurve, angleFade, shoreFade));
        Shader.SetGlobalVector(WaveBandsId, new Vector4(waveBandCover, waveBandBend, waveBandCoverOuter, 0f));
        Shader.SetGlobalVector(BendId, new Vector4(waveBandBendLimit, waveBandBendGrain, 0f, 0f));
        // The curve as evenly spaced heights across one band, first point on the back edge, last on
        // the front. No curve reads as flat — no bend — rather than a stand-in shape.
        for (int i = 0; i < BendShapeSamples; i++)
            BendShapeBuffer[i] = waveBandBendShape != null
                ? waveBandBendShape.Evaluate(i / (float)(BendShapeSamples - 1))
                : 0f;
        Shader.SetGlobalFloatArray(BendShapeId, BendShapeBuffer);
        PushSky(sky);
        PushDebug();
    }

    private const string SkyShaderName = "Waves/Skybox/Gradient Clouds";

    private static Material _skyMat;
    private static Shader   _skyShader;
    private static bool     _skyIsOurs;

    private static readonly int SkyId           = Shader.PropertyToID("_LevelSelectReflectionSky");
    private static readonly int SkyMoreId       = Shader.PropertyToID("_LevelSelectReflectionSkyMore");
    private static readonly int SkyGradientId   = Shader.PropertyToID("_LevelSelectReflectionSkyGradient");
    private static readonly int SkyCloudsId     = Shader.PropertyToID("_LevelSelectReflectionSkyClouds");
    private static readonly int SkyCloudDataId  = Shader.PropertyToID("_LevelSelectReflectionSkyCloudData");

    private static readonly int GradientTexId = Shader.PropertyToID("_GradientTex");
    private static readonly int CloudAtlasId  = Shader.PropertyToID("_CloudAtlas");
    private static readonly int CloudDataId   = Shader.PropertyToID("_CloudData");
    private static readonly int CloudCountId  = Shader.PropertyToID("_CloudCount");
    private static readonly int AtlasGridId   = Shader.PropertyToID("_AtlasGrid");
    private static readonly int AtlasPadId    = Shader.PropertyToID("_AtlasPad");
    private static readonly int PanSpeedId    = Shader.PropertyToID("_PanSpeed");
    private static readonly int OpacityId     = Shader.PropertyToID("_CloudOpacity");

    /// <summary>
    /// The level's skybox, for Sky: its gradient, clouds and their spots, read straight off the
    /// skybox material every push — so the Skybox Generator's live changes show in the water too.
    /// No sky where the skybox is not a Skybox Generator sky.
    /// </summary>
    private static void PushSky(float amount)
    {
        var mat = RenderSettings.skybox;
        // The shader's name only when the skybox or its shader changes — it is pushed every frame.
        var shader = mat != null ? mat.shader : null;
        if (mat != _skyMat || shader != _skyShader)
        {
            _skyMat    = mat;
            _skyShader = shader;
            _skyIsOurs = shader != null && shader.name == SkyShaderName;
        }

        Texture gradient = null, clouds = null, cloudData = null;
        if (mat != null && _skyIsOurs)
        {
            gradient  = mat.GetTexture(GradientTexId);
            clouds    = mat.GetTexture(CloudAtlasId);
            cloudData = mat.GetTexture(CloudDataId);
        }

        if (gradient == null)
        {
            Shader.SetGlobalVector(SkyMoreId, Vector4.zero);
            Shader.SetGlobalVector(SkyId, new Vector4(amount, 0f, 1f, 0f));
            Shader.SetGlobalTexture(SkyGradientId,  Texture2D.blackTexture);
            Shader.SetGlobalTexture(SkyCloudsId,    Texture2D.blackTexture);
            Shader.SetGlobalTexture(SkyCloudDataId, Texture2D.blackTexture);
            return;
        }

        // No atlas or no data: the gradient alone.
        float count = clouds != null && cloudData != null ? mat.GetFloat(CloudCountId) : 0f;
        Shader.SetGlobalVector(SkyId, new Vector4(amount, count, mat.GetFloat(AtlasGridId), mat.GetFloat(AtlasPadId)));
        Shader.SetGlobalVector(SkyMoreId, new Vector4(mat.GetFloat(PanSpeedId), mat.GetFloat(OpacityId), 1f, 0f));
        Shader.SetGlobalTexture(SkyGradientId,  gradient);
        Shader.SetGlobalTexture(SkyCloudsId,    clouds    != null ? clouds    : Texture2D.blackTexture);
        Shader.SetGlobalTexture(SkyCloudDataId, cloudData != null ? cloudData : Texture2D.blackTexture);
    }

    /// <summary>
    /// Takes the numbers the reflections had while they lived on the light, once. The new ones
    /// keep their do-nothing defaults; Shadow Darkness takes the light's, which it borrowed then.
    /// </summary>
    public void TakeFromLight(LevelSelectLight light)
    {
        if (light == null) return;

        strength       = light.reflectionStrength;
        fadeDistance   = light.reflectionFadeDistance;
        blur           = light.reflectionBlur;
        shadowDarkness = light.shadowDarkness;
        takenFromLight = true;
    }

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(RiverReflectionSettings other)
    {
        if (other == null) return;

        strength       = other.strength;
        fadeDistance   = other.fadeDistance;
        fadeCurve      = other.fadeCurve;
        blur           = other.blur;
        edgeSoftness   = other.edgeSoftness;
        lightFacing    = other.lightFacing;
        shadowDarkness = other.shadowDarkness;
        colourBoost    = other.colourBoost;
        sky            = other.sky;
        angleFade     = other.angleFade;
        shoreFade      = other.shoreFade;
        waveBandCover  = other.waveBandCover;
        waveBandCoverOuter = other.waveBandCoverOuter;
        waveBandBend   = other.waveBandBend;
        waveBandBendShape = other.waveBandBendShape == null ? null
            : new AnimationCurve(other.waveBandBendShape.keys)
            {
                preWrapMode  = other.waveBandBendShape.preWrapMode,
                postWrapMode = other.waveBandBendShape.postWrapMode,
            };
        waveBandBendLimit = other.waveBandBendLimit;
        waveBandBendGrain = other.waveBandBendGrain;
        takenFromLight = other.takenFromLight;
    }
}
