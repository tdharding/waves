using UnityEngine;

/// <summary>
/// How a soul fish looks on SoulFishShader — its colour, normal map, crease glow and face. Tuned in
/// Tools > Tuners > Soul Fish Material Tuner, and given to a fish through the Boat Design preset's
/// Soul Fish Preset row.
///
/// The fish's renderer wears these through a property block (<see cref="ApplyTo"/>), so any number
/// of fish can share the one material and each wear its own preset. The same arrangement as the
/// other tuners' presets: while the tuner's Apply Live is on, its working copy stands in for the
/// preset it was loaded from (<see cref="Resolve"/>), and nothing reaches the asset until Save.
/// </summary>
[CreateAssetMenu(menuName = "Waves/Level Select/Soul Fish Preset", fileName = "SoulFishPreset")]
public class SoulFishPreset : ScriptableObject
{
    public const string AssetFolder = "Assets/ScriptsData/DataScripts/SoulFishPresets";

    [Tooltip("The fish's colour, before the light, the shadow and the glow.")]
    public Color bodyColour = Color.white;

    [Tooltip("How much the baked shadow darkens the fish, times the Lighting's Shadow Darkness. " +
             "1 = as dark as the stone goes; 0 = the fish ignores the shadow.")]
    [Range(0f, 1f)] public float shadowStrength = 1f;

    [Tooltip("In the baked shadow, each pixel's brightness is looked up on this gradient — dark tones " +
             "at its left, light at its right — as on the stone. Solid black = the plain shadow.")]
    public Gradient shadowGradient = LevelSelectShadowGradients.Black();

    [Tooltip("Where the light falls, each pixel's brightness is looked up on this gradient, as on the " +
             "stone. Black to white leaves the colour as it is.")]
    public Gradient lightGradient = LevelSelectShadowGradients.BlackToWhite();

    [Tooltip("Bends the surface the light falls on. Import it as Unity's \"Normal map\" texture type. " +
             "Laid on from three sides in the fish's own space, so it rides with the fish.")]
    public Texture2D normalMap;

    [Tooltip("How many times the Normal Map (and the Crease Map) repeats across a metre.")]
    [Min(0f)] public float normalTiling = 30f;

    [Tooltip("How far the Normal Map bends the surface. 0 = flat.")]
    [Min(0f)] public float normalStrength = 1f;

    [Tooltip("Where the creases are. Black = deepest crease, white = ridge top. Same tiling as the " +
             "normal map.")]
    public Texture2D creaseMap;

    [Tooltip("The colour the creases lighten towards — added on top, so it glows.")]
    public Color creaseColour = Color.white;

    [Tooltip("How much the creases lighten. 0 = no glow.")]
    [Min(0f)] public float creaseStrength = 0.5f;

    [Tooltip("How far up from black the glow reaches, on the Crease Map: 0 = only pure black, " +
             "1 = everything but white.")]
    [Range(0f, 1f)] public float creaseDepth = 0.3f;

    [Tooltip("How gently the glow fades out above the Crease Depth.")]
    [Range(0f, 1f)] public float creaseSoftness = 0.2f;

    [Tooltip("How much the baked shadow dims the crease glow, times the Lighting's Shadow Darkness. " +
             "0 = the creases glow straight through the shadow; 1 = they darken as the body does.")]
    [Range(0f, 1f)] public float creaseShadowStrength = 0f;

    [Tooltip("The round patch of colour on the front of the head, under the decal.")]
    public Color faceColour = Color.white;

    [Tooltip("How far across the front of the head the Face Colour reaches — 1 = the whole front " +
             "at Face Scale 1.")]
    [Range(0f, 2f)] public float faceRadius = 0.5f;

    [Tooltip("The face, drawn over the Face Colour exactly as it is — its own colours, its alpha the " +
             "outline. No normal map or crease glow on it; Face Light says how much light reaches it.")]
    public Texture2D faceDecal;

    [Tooltip("Sizes the face — the Face Colour patch and the decal together. At 1 the decal spans " +
             "the whole front of the head.")]
    [Min(0.01f)] public float faceScale = 1f;

    [Tooltip("Slides the face — patch and decal together — across the front of the head: X left/right, " +
             "Y up/down. 1 = the head's edge.")]
    public Vector2 faceOffset = Vector2.zero;

    [Tooltip("Softens the edge of the Face Colour patch. 0 = crisp. (The decal's edge is its own alpha.)")]
    [Range(0f, 1f)] public float faceEdgeSoftness = 0.1f;

    [Tooltip("How much the light and the baked shadow reach the face — the Face Colour patch and the decal. " +
             "0 = always its full colours; 1 = lit and shadowed like the body.")]
    [Range(0f, 1f)] public float faceLight = 1f;

    public void CopySettingsFrom(SoulFishPreset other)
    {
        if (other == null) return;

        bodyColour           = other.bodyColour;
        shadowStrength       = other.shadowStrength;
        shadowGradient       = LevelSelectShadowGradients.Copy(other.shadowGradient);
        lightGradient        = LevelSelectShadowGradients.CopyLight(other.lightGradient);
        normalMap            = other.normalMap;
        normalTiling         = other.normalTiling;
        normalStrength       = other.normalStrength;
        creaseMap            = other.creaseMap;
        creaseColour         = other.creaseColour;
        creaseStrength       = other.creaseStrength;
        creaseDepth          = other.creaseDepth;
        creaseSoftness       = other.creaseSoftness;
        creaseShadowStrength = other.creaseShadowStrength;
        faceColour           = other.faceColour;
        faceRadius           = other.faceRadius;
        faceDecal            = other.faceDecal;
        faceScale            = other.faceScale;
        faceOffset           = other.faceOffset;
        faceEdgeSoftness     = other.faceEdgeSoftness;
        faceLight            = other.faceLight;
    }

    // ── On the fish ──

    static readonly int BodyColourId           = Shader.PropertyToID("_BodyColour");
    static readonly int GradientsId            = Shader.PropertyToID("_SoulFishGradients");
    static readonly int GradientsOnId          = Shader.PropertyToID("_SoulFishGradientsOn");
    static readonly int ShadowStrengthId       = Shader.PropertyToID("_ShadowStrength");
    static readonly int NormalMapId            = Shader.PropertyToID("_NormalMap");
    static readonly int NormalTilingId         = Shader.PropertyToID("_NormalTiling");
    static readonly int NormalStrengthId       = Shader.PropertyToID("_NormalStrength");
    static readonly int CreaseMapId            = Shader.PropertyToID("_CreaseMap");
    static readonly int CreaseColourId         = Shader.PropertyToID("_CreaseColour");
    static readonly int CreaseStrengthId       = Shader.PropertyToID("_CreaseStrength");
    static readonly int CreaseDepthId          = Shader.PropertyToID("_CreaseDepth");
    static readonly int CreaseSoftnessId       = Shader.PropertyToID("_CreaseSoftness");
    static readonly int CreaseShadowStrengthId = Shader.PropertyToID("_CreaseShadowStrength");
    static readonly int FaceHeadId             = Shader.PropertyToID("_FaceHead");
    static readonly int FaceColourId           = Shader.PropertyToID("_FaceColour");
    static readonly int FaceDecalId            = Shader.PropertyToID("_FaceDecal");
    static readonly int FaceRadiusId           = Shader.PropertyToID("_FaceRadius");
    static readonly int FaceScaleId            = Shader.PropertyToID("_FaceScale");
    static readonly int FaceOffsetId           = Shader.PropertyToID("_FaceOffset");
    static readonly int FaceEdgeSoftnessId     = Shader.PropertyToID("_FaceEdgeSoftness");
    static readonly int FaceLightId            = Shader.PropertyToID("_FaceLight");

    /// <summary>
    /// Writes every setting into <paramref name="block"/>, for a renderer wearing SoulFishShader.
    /// <paramref name="head"/> is where the head is in the fish's own space: xyz its middle, w its
    /// radius — 0 for a fish with no head to put a face on.
    /// </summary>
    public void ApplyTo(MaterialPropertyBlock block, Vector4 head)
    {
        block.SetColor(BodyColourId, bodyColour);
        block.SetTexture(GradientsId, GradientSheet());
        block.SetFloat(GradientsOnId, 1f);
        block.SetFloat(ShadowStrengthId, shadowStrength);

        block.SetTexture(NormalMapId, normalMap != null ? normalMap : Texture2D.normalTexture);
        block.SetFloat(NormalTilingId, normalTiling);
        block.SetFloat(NormalStrengthId, normalStrength);

        block.SetTexture(CreaseMapId, creaseMap != null ? creaseMap : Texture2D.whiteTexture);
        block.SetColor(CreaseColourId, creaseColour);
        block.SetFloat(CreaseStrengthId, creaseStrength);
        block.SetFloat(CreaseDepthId, creaseDepth);
        block.SetFloat(CreaseSoftnessId, creaseSoftness);
        block.SetFloat(CreaseShadowStrengthId, creaseShadowStrength);

        block.SetVector(FaceHeadId, head);
        block.SetColor(FaceColourId, faceColour);
        block.SetTexture(FaceDecalId, faceDecal != null ? faceDecal : Texture2D.blackTexture);
        block.SetFloat(FaceRadiusId, faceRadius);
        block.SetFloat(FaceScaleId, faceScale);
        block.SetVector(FaceOffsetId, faceOffset);
        block.SetFloat(FaceEdgeSoftnessId, faceEdgeSoftness);
        block.SetFloat(FaceLightId, faceLight);
    }

    // ── The two gradients, as one small sheet ──
    // Row 0 the Shadow Gradient, row 1 the Light Gradient, each LevelSelectShadowGradients.Width
    // wide — the same width and sRGB colours as the stone's sheets. Redrawn only when one changes.

    [System.NonSerialized] Texture2D _sheet;
    [System.NonSerialized] int       _sheetHash;

    Texture2D GradientSheet()
    {
        int hash = 17;
        hash = Hash(hash, shadowGradient);
        hash = Hash(hash, lightGradient);

        const int w = LevelSelectShadowGradients.Width;
        if (_sheet == null)
        {
            _sheet = new Texture2D(w, 2, TextureFormat.RGBA32, false, false)
            {
                name       = name + " Gradients",
                wrapMode   = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags  = HideFlags.HideAndDontSave,
            };
            _sheetHash = hash + 1;   // never matches: draw it
        }

        if (_sheetHash != hash)
        {
            var pixels = new Color32[w * 2];
            for (int x = 0; x < w; x++)
            {
                float t = x / (float)(w - 1);
                Color s = shadowGradient != null ? shadowGradient.Evaluate(t) : Color.black;
                Color l = lightGradient  != null ? lightGradient.Evaluate(t)  : new Color(t, t, t);
                s.a = l.a = 1f;
                pixels[x]     = s;
                pixels[w + x] = l;
            }
            _sheet.SetPixels32(pixels);
            _sheet.Apply(false, false);
            _sheetHash = hash;
        }
        return _sheet;
    }

    static int Hash(int hash, Gradient g)
    {
        if (g == null) return hash * 31 + 1;
        hash = hash * 31 + (int)g.mode;
        foreach (var key in g.colorKeys)
            hash = hash * 31 + key.color.GetHashCode() * 7 + key.time.GetHashCode();
        return hash;
    }

    void OnDisable()
    {
        if (_sheet == null) return;
        if (Application.isPlaying) Destroy(_sheet);
        else                       DestroyImmediate(_sheet);
        _sheet = null;
    }

    // ── Live (the Soul Fish Material Tuner's working copy) ──

    static SoulFishPreset _liveFor, _liveValues;
    static SoulFishPreset _default;

    /// <summary>The tuner's working copy stands in for <paramref name="preset"/> until <see cref="EndLive"/>.</summary>
    public static void SetLive(SoulFishPreset preset, SoulFishPreset values)
    {
        _liveFor    = preset;
        _liveValues = values;
    }

    public static void EndLive()
    {
        _liveFor    = null;
        _liveValues = null;
    }

    /// <summary>
    /// The values a fish wearing <paramref name="preset"/> uses: the tuner's working copy while it is
    /// live for that preset, else the preset, else the defaults.
    /// </summary>
    public static SoulFishPreset Resolve(SoulFishPreset preset)
    {
        if (preset != null && preset == _liveFor && _liveValues != null) return _liveValues;
        if (preset != null) return preset;

        if (_default == null)
        {
            _default = CreateInstance<SoulFishPreset>();
            _default.hideFlags = HideFlags.HideAndDontSave;
        }
        return _default;
    }
}
