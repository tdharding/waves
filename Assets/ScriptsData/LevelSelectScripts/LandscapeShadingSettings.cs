using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// Which of the landscape's stone variants a designation wears. Only A–D are named; one added
/// after them (E, F …) is its number cast to this — LandscapeVariantDrawer lists them all.
/// </summary>
public enum LandscapeVariant
{
    // Wear what the ground underneath wears — the unpainted Landscape's variant, or the painted
    // colour's. Only offered where a field has FollowLandscapeOption.
    FollowLandscape = -1,
    A = 0,
    B = 1,
    C = 2,
    D = 3,
}

/// <summary>
/// On a <see cref="LandscapeVariant"/> field: its dropdown offers Landscape — follow the ground
/// underneath — before the variants.
/// </summary>
public class FollowLandscapeOptionAttribute : PropertyAttribute { }

/// <summary>
/// One of the landscape's stone variants — the landscape's stone type: a colour with its own
/// grain. The decal and normal map groups it ticks are kept on the groups.
/// </summary>
[System.Serializable]
public class LandscapeVariantSettings
{
    [Tooltip("The variant's colour. Its alpha is how much it covers the Base Colour.")]
    public Color colour = new Color(0.786f, 0.786f, 0.786f, 1f);
    [Tooltip("How wide one cell of the grain is, in metres. 0 turns it off.")]
    [Min(0f)] public float grainSize = 0.2f;
    [Tooltip("How far the grain pulls either side of the colour. 0 leaves it clean.")]
    [Range(0f, 1f)] public float grainStrength = 0.3f;

    [Tooltip("What this variant turns into in the Level Select Light's baked shadows: each " +
             "pixel's brightness is looked up along the gradient — dark tones at its left, light " +
             "at its right — and takes that colour, by as much as the light's Shadow Darkness. " +
             "Solid black is the plain shadow.")]
    public Gradient shadowGradient = LevelSelectShadowGradients.Black();

    // Whether the Shadow Gradient has been set on this variant at all. Off on a variant saved
    // before there were Shadow Gradients, which EnsureVariants then gives the plain black one.
    [HideInInspector] public bool shadowGradientSet;

    [Tooltip("What this variant turns into out in the Level Select Light, wherever the baked " +
             "shadows leave it lit: each pixel's brightness is looked up along the gradient — dark " +
             "tones at its left, light at its right — and takes that colour. Black to white leaves " +
             "it as it is.")]
    public Gradient lightGradient = LevelSelectShadowGradients.BlackToWhite();

    // Whether the Light Gradient has been set on this variant at all. Off on a variant saved
    // before there were Light Gradients, which EnsureVariants then gives black to white.
    [HideInInspector] public bool lightGradientSet;

    public void CopyFrom(LandscapeVariantSettings other)
    {
        if (other == null) return;
        colour            = other.colour;
        grainSize         = other.grainSize;
        grainStrength     = other.grainStrength;
        shadowGradient    = LevelSelectShadowGradients.Copy(other.shadowGradient);
        shadowGradientSet = other.shadowGradientSet;
        lightGradient     = LevelSelectShadowGradients.CopyLight(other.lightGradient);
        lightGradientSet  = other.lightGradientSet;
    }
}

/// <summary>
/// How the level select's landscape hills are shaded: stone variants (A–D always, more added in
/// the tuner), each a colour with its own grain, and the designations — the unpainted Landscape, the painted Red, Blue and Yellow, and
/// the Spikes — each wearing one. Nothing is judged by height, steepness or the rocky noise.
///
/// The same arrangement as <see cref="RiverRunShadingSettings"/> and entirely separate from it.
/// Bare $Globals read by LandscapeShading.hlsl, so nothing on disk remembers them: they are pushed
/// every frame by <see cref="LevelSelectDesignerData.ApplyAesthetics"/>, held on a
/// <see cref="LevelSelectLandscapePreset"/>, and tuned in Tools > Waves > Level Select Landscape
/// Tuner. Unlike the runs' part colours nothing here is baked — every change is live.
///
/// The light is not here at all: it is the scene's <see cref="LevelSelectLight"/>, position and
/// strength both, shared with the river runs.
/// </summary>
[System.Serializable]
public class LandscapeShadingSettings
{
    [Header("Base")]
    [Tooltip("What the landscape starts as, under every variant. A variant's colour alpha is how " +
             "much of it covers this: 1 hides it completely, 0 lets it show through untouched. " +
             "The base takes no grain of its own.")]
    public Color baseColour = new Color(0.5f, 0.5f, 0.5f, 1f);

    // The variants, A–D always and up to MaxVariants. Drawn by the tuner's own Variants section.
    // Lazily filled from the legacy fields below by EnsureVariants — call it before reading.
    [HideInInspector] public List<LandscapeVariantSettings> variants = new List<LandscapeVariantSettings>();

    /// <summary>The most variants the landscape can hold — the length of the shader's arrays.</summary>
    public const int MaxVariants = 16;

    /// <summary>The variants that are always there and cannot be removed: A, B, C and D.</summary>
    public const int FixedVariants = 4;

    /// <summary>The letter a variant goes by, from its place in the list: 0 A, 1 B …</summary>
    public static string VariantLetter(int index) => ((char)('A' + index)).ToString();

    // The four fixed variants as they were held before the list — read once by EnsureVariants,
    // nothing else.
    [HideInInspector] public Color colourA = new Color(0.786f, 0.786f, 0.786f, 1f);
    [HideInInspector] public float grainSizeA = 0.2f;
    [HideInInspector] public float grainStrengthA = 0.3f;
    [HideInInspector] public Color colourB = new Color(0.6f, 0.6f, 0.6f, 1f);
    [HideInInspector] public float grainSizeB = 0.2f;
    [HideInInspector] public float grainStrengthB = 0.3f;
    [HideInInspector] public Color colourC = new Color(0.3f, 0.3f, 0.3f, 1f);
    [HideInInspector] public float grainSizeC = 0.2f;
    [HideInInspector] public float grainStrengthC = 0.3f;
    [HideInInspector] public Color colourD = new Color(0.45f, 0.45f, 0.45f, 1f);
    [HideInInspector] public float grainSizeD = 0.2f;
    [HideInInspector] public float grainStrengthD = 0.3f;

    /// <summary>
    /// The list, filled: a preset from before it takes A–D from the old fields, and there are
    /// never fewer than A–D. Lazy, so call it before reading the list.
    /// </summary>
    public void EnsureVariants()
    {
        if (variants == null) variants = new List<LandscapeVariantSettings>();

        if (variants.Count == 0)
        {
            variants.Add(new LandscapeVariantSettings { colour = colourA, grainSize = grainSizeA, grainStrength = grainStrengthA });
            variants.Add(new LandscapeVariantSettings { colour = colourB, grainSize = grainSizeB, grainStrength = grainStrengthB });
            variants.Add(new LandscapeVariantSettings { colour = colourC, grainSize = grainSizeC, grainStrength = grainStrengthC });
            variants.Add(new LandscapeVariantSettings { colour = colourD, grainSize = grainSizeD, grainStrength = grainStrengthD });
        }

        while (variants.Count < FixedVariants) variants.Add(new LandscapeVariantSettings());
        for (int i = 0; i < variants.Count; i++)
        {
            if (variants[i] == null) variants[i] = new LandscapeVariantSettings();

            // A variant from before Shadow Gradients: the plain shadow, as it always had.
            if (!variants[i].shadowGradientSet || variants[i].shadowGradient == null)
            {
                variants[i].shadowGradient    = LevelSelectShadowGradients.Black();
                variants[i].shadowGradientSet = true;
            }

            // A variant from before Light Gradients: left as it was in the light.
            if (!variants[i].lightGradientSet || variants[i].lightGradient == null)
            {
                variants[i].lightGradient    = LevelSelectShadowGradients.BlackToWhite();
                variants[i].lightGradientSet = true;
            }
        }
    }

    /// <summary>
    /// The variant a designation's field names, as the shader takes it: one that has since been
    /// removed draws as A.
    /// </summary>
    public int VariantIndex(LandscapeVariant variant)
    {
        int v = (int)variant;
        return v >= 0 && variants != null && v < variants.Count ? v : 0;
    }

    // How soft the painted areas' edges are is not here: it is painted, with Blend on the
    // designer's Texture tab (LandscapeMaps.paintRed/Blue/Yellow hold how much of each cell each
    // colour is), and pushed by LandscapeTool.

    // The designations, each wearing one variant: Landscape is the unpainted ground; Red, Blue and
    // Yellow are the ground painted those colours on the Texture tab of the designer's Landscape
    // Maps, each starting as a copy of Landscape (paintDesignationsSeeded); then the Spikes. Each
    // ground designation takes over the variant its old NoiseDown part wore — the side flat ground
    // sat on. The tuner shows one designation at a time, picked in its Designation dropdown.

    [Tooltip("Which variant the unpainted ground wears — its colour and its grain.")]
    [FormerlySerializedAs("noiseDown")]
    public LandscapeVariant landscapeVariant = LandscapeVariant.B;
    [Tooltip("Which variant the ground painted Red wears — its colour and its grain.")]
    [FormerlySerializedAs("redNoiseDown")]
    public LandscapeVariant redVariant = LandscapeVariant.B;
    [Tooltip("Which variant the ground painted Blue wears — its colour and its grain.")]
    [FormerlySerializedAs("blueNoiseDown")]
    public LandscapeVariant blueVariant = LandscapeVariant.B;
    [Tooltip("Which variant the ground painted Yellow wears — its colour and its grain.")]
    [FormerlySerializedAs("yellowNoiseDown")]
    public LandscapeVariant yellowVariant = LandscapeVariant.B;

    // Set once Red, Blue and Yellow have been given the Landscape variant and every decal group's
    // Landscape tick, so a preset made before they existed looks the same until they are changed.
    [HideInInspector] public bool paintDesignationsSeeded;

    // Set once every decal and normal map group's designation ticks have been turned into ticks on
    // the variants those designations wear (SeedVariantTicks).
    [HideInInspector] public bool variantTicksSeeded;

    [Tooltip("Which variant the level select's procedural spikes wear — its colour and its grain.")]
    public LandscapeVariant spikes = LandscapeVariant.A;
    [Tooltip("How wide the dark band along each spiral groove is. 0 hugs the groove itself; 1 " +
             "spreads most of the way to the next one.")]
    [Range(0f, 1f)] public float spikeGrooveSoftness = 0.5f;
    [Tooltip("How dark the spiral grooves go. 1 = no change, 0 = black.")]
    [Range(0f, 1f)] public float spikeGrooveDarkness = 0.35f;
    [Tooltip("Texels across, as if the groove shading were painted into a sheet this size and " +
             "wrapped on. 0 = smooth.")]
    [Min(0f)] public float spikeGrooveResolution = 256f;

    [Tooltip("Which variant the Landscape Natural River Runs wear — their pools and pool rim walls " +
             "too. Landscape follows the ground underneath: the unpainted Landscape's variant, or " +
             "the Red, Blue or Yellow painted there.")]
    [FollowLandscapeOption]
    public LandscapeVariant naturalRunVariant = LandscapeVariant.FollowLandscape;

    [Tooltip("Which variant the natural runs' and pools' outer faces wear — the outer walls, the " +
             "outer flare, the outer half of a rounded rim, the underside and the ends: everything " +
             "turned to the world rather than to the water. Never basin. Landscape follows the " +
             "ground underneath.")]
    [FollowLandscapeOption]
    public LandscapeVariant naturalRunOuterFacesVariant = LandscapeVariant.FollowLandscape;

    // Set once the outer faces have been given the Natural Runs variant, so a preset made before
    // them looks the same until they are changed.
    [HideInInspector] public bool naturalRunOuterFacesSeeded;

    [Tooltip("Which variant the basin wears: the natural runs and pools under the water and up the " +
             "bank to Basin Reach. Landscape follows the ground underneath. Above Basin Reach + " +
             "Basin Fade they wear the Natural Runs variant.")]
    [FollowLandscapeOption]
    public LandscapeVariant basinVariant = LandscapeVariant.FollowLandscape;
    [Tooltip("How far above the water the basin climbs the bank, in metres. 0 = the water's edge.")]
    [Min(0f)] public float basinReach = 0f;
    [Tooltip("How far above Basin Reach the basin fades into the Natural Runs variant, in metres. " +
             "0 = a hard line.")]
    [Min(0f)] public float basinFade = 0f;

    // Set once the basin has been given the Natural Runs variant, so a preset made before it looks
    // the same until it is changed.
    [HideInInspector] public bool basinDesignationSeeded;

    [Tooltip("Which variant the NomKabar trees wear — its colour, its grain and its groups. They are " +
             "never painted.")]
    public LandscapeVariant treeVariant = LandscapeVariant.B;

    [Tooltip("Which variant the Blob Structures wear — its colour, its grain and its groups. They are " +
             "never painted.")]
    public LandscapeVariant blobStructureVariant = LandscapeVariant.B;

    [Tooltip("Which variant the Landscape Natural lakes wear — rim, shore and floor, and their outer " +
             "faces. They are never painted.")]
    public LandscapeVariant lakeVariant = LandscapeVariant.B;

    [Tooltip("Which variant the lakes' basin wears: under the water and up the bank to Basin Reach, as " +
             "the Natural Runs' Basin does. Above Basin Reach + Basin Fade they wear the Lakes variant. " +
             "Never the outer faces.")]
    public LandscapeVariant lakeBasinVariant = LandscapeVariant.B;
    [Tooltip("How far above the water the lakes' basin climbs the bank, in metres. 0 = the water's edge.")]
    [Min(0f)] public float lakeBasinReach = 0f;
    [Tooltip("How far above Basin Reach the lakes' basin fades into the Lakes variant, in metres. " +
             "0 = a hard line.")]
    [Min(0f)] public float lakeBasinFade = 0f;

    [Tooltip("Which variant the islands in Landscape Natural lakes wear. They are never painted.")]
    public LandscapeVariant lakeIslandVariant = LandscapeVariant.B;

    [Tooltip("Which variant the islands' basin wears: under the water and up the bank to Basin Reach, " +
             "as the Natural Runs' Basin does. Above Basin Reach + Basin Fade they wear the Lake " +
             "Islands variant.")]
    public LandscapeVariant lakeIslandBasinVariant = LandscapeVariant.B;
    [Tooltip("How far above the water the islands' basin climbs the bank, in metres. 0 = the water's edge.")]
    [Min(0f)] public float lakeIslandBasinReach = 0f;
    [Tooltip("How far above Basin Reach the islands' basin fades into the Lake Islands variant, in " +
             "metres. 0 = a hard line.")]
    [Min(0f)] public float lakeIslandBasinFade = 0f;

    // Set once the lakes' and the islands' basins have been given their own designation's variant,
    // so a preset made before them looks the same until they are changed.
    [HideInInspector] public bool lakeBasinsSeeded;

    // Set once the trees and the blobs have been given the Landscape variant, which they wore before
    // they had designations of their own — so a preset looks the same until they are changed.
    [HideInInspector] public bool treeBlobDesignationsSeeded;

    /// <summary>
    /// UV2.x on a mesh in the landscape material that is not a tile, saying what it is to
    /// LandscapeShading.hlsl: a NomKabar tree, a Landscape Natural River Run (its pools and pool
    /// rim walls too), or a Blob Structure. A tile carries no UV2 and reads 0.
    /// </summary>
    public const float TreeMark = 1f, NaturalRunMark = 2f, BlobStructureMark = 3f,
                       LakeMark = 4f, LakeIslandMark = 5f;

    /// <summary>
    /// UV2.z on a natural run, pool, lake or island: 1 says UV2.y holds the vertex's height above
    /// that water, in metres, so its designation's Basin can find it. A pool rim wall, or a piece
    /// built before the basin, reads 0 and is never basin.
    /// </summary>
    public const float BasinHeightKnown = 1f;

    /// <summary>
    /// UV2.z on a natural run's, pool's or lake's outer face — outer wall, outer flare, the outer
    /// half of a rounded rim, underside, end: never basin. A run or pool wears the Natural Runs Outer
    /// Faces variant there; a lake its own Lakes variant.
    /// </summary>
    public const float NaturalOuterFace = 2f;

    // The light — where it stands and how strong it is — is not here: it is the scene's
    // LevelSelectLight, shared with the river runs, so the two can never be lit differently.

    // ─────────────────────────────────────────────────────────────
    // DECALS
    //
    // Hand-drawn marks stamped over the landscape, the spikes and the trees: a simpler copy of the
    // river runs' decal groups, entirely separate from them. The drawings live in
    // LandscapeDecalLibrary's folder and are gathered onto one sheet; each group picks some of
    // them, scatters or tiles them, and ticks which of the three designations it draws on.
    //
    // Hidden from the tuner's field-by-field list — it draws them in a section of their own.
    // ─────────────────────────────────────────────────────────────

    // The sheet every drawing in the folder is gathered onto, and how it is laid out — written by
    // the tuner's Rebuild Sheet, read by the shader. Columns and rows of equal cells, how many
    // hold a drawing, and how many pixels one cell is.
    [HideInInspector] public Texture2D decalSheet;
    [HideInInspector] public int       decalSheetColumns;
    [HideInInspector] public int       decalSheetRows;
    [HideInInspector] public int       decalSheetHeld;
    [HideInInspector] public int       decalSheetCellPixels;

    // The asset GUID of the drawing in each cell of the sheet, in cell order — how a group's
    // ticked drawings are found on it. Written with the sheet.
    [HideInInspector] public List<string> decalSheetDrawings = new List<string>();

    /// <summary>The most decal groups the landscape can hold — the length of the shader's arrays.</summary>
    public const int MaxDecalGroups = 8;

    /// <summary>
    /// The most cells all the groups together can list — each group's ticked drawings, one after
    /// another. Must match LANDSCAPE_DECAL_PICKS in LandscapeShading.hlsl.
    /// </summary>
    public const int MaxDecalPicks = 64;

    // The decal groups, the later in the list on top. Drawn by the tuner's Decals section.
    [HideInInspector] public List<LandscapeDecalGroup> decalGroups = new List<LandscapeDecalGroup>();

    /// <summary>
    /// A new group, with a seed no other group has, so it does not stand its decals exactly on
    /// top of another group's with the same spacing.
    /// </summary>
    public LandscapeDecalGroup NewDecalGroup(string name)
    {
        int seed = 1;
        while (decalGroups.Exists(g => g != null && g.seed == seed)) seed++;
        return new LandscapeDecalGroup { name = name, seed = seed };
    }

    // ─────────────────────────────────────────────────────────────
    // THE NORMAL MAP DECALS
    //
    // Real normal maps, kept in LandscapeDecalLibrary's NormalMaps folder and gathered onto a sheet
    // of their own — a LINEAR one, because a normal map is directions rather than colour. The
    // landscape's copy of the river runs' normal map decal groups, kept apart from them. Always
    // tiled, laid on the world's three planes like the decals, and painting no colour: they bend
    // the normal the light, the boat's light and the River Glow are worked out from. Each group
    // ticks which of the three designations it bends.
    // ─────────────────────────────────────────────────────────────

    [HideInInspector] public Texture2D normalDecalSheet;
    [HideInInspector] public int       normalDecalSheetColumns;
    [HideInInspector] public int       normalDecalSheetRows;
    [HideInInspector] public int       normalDecalSheetHeld;
    [HideInInspector] public int       normalDecalSheetCellPixels;

    // The asset GUID of the normal map in each cell of that sheet, in cell order.
    [HideInInspector] public List<string> normalDecalSheetDrawings = new List<string>();

    /// <summary>The most normal map groups the landscape can hold — the length of the shader's arrays.</summary>
    public const int MaxNormalDecalGroups = 8;

    /// <summary>
    /// The most cells all the normal map groups together can list. Must match
    /// LANDSCAPE_NORMAL_DECAL_PICKS in LandscapeShading.hlsl.
    /// </summary>
    public const int MaxNormalDecalPicks = 64;

    // The normal map groups. Drawn by the tuner under the decal groups.
    [HideInInspector] public List<LandscapeNormalDecalGroup> normalDecalGroups = new List<LandscapeNormalDecalGroup>();

    /// <summary>A new normal map group, with a seed no other normal map group has.</summary>
    public LandscapeNormalDecalGroup NewNormalDecalGroup(string name)
    {
        if (normalDecalGroups == null) normalDecalGroups = new List<LandscapeNormalDecalGroup>();

        int seed = 1;
        while (normalDecalGroups.Exists(g => g != null && g.seed == seed)) seed++;
        return new LandscapeNormalDecalGroup { name = name, seed = seed };
    }

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving — set by the Level Select Landscape Tuner with Apply Live on.
    /// Wins over the world's preset, which the aesthetics pump re-pushes every editor tick.
    /// </summary>
    public static LandscapeShadingSettings Live;

    /// <summary>What a world with no landscape preset gets: plain ungrained, unlit stone.</summary>
    private static readonly LandscapeShadingSettings None =
        new LandscapeShadingSettings
        {
            grainStrengthA = 0f, grainStrengthB = 0f, grainStrengthC = 0f, grainStrengthD = 0f,
            landscapeVariant = LandscapeVariant.A,
        };

    private static readonly int BaseColourId     = Shader.PropertyToID("_LandscapeBaseColour");
    private static readonly int VariantColoursId = Shader.PropertyToID("_LandscapeVariantColours");
    private static readonly int VariantGrainsId  = Shader.PropertyToID("_LandscapeVariantGrains");
    private static readonly int DesignationsId   = Shader.PropertyToID("_LandscapeDesignationVariants");

    // Sent at full length every push: a global array is sized by the first push to reach it.
    private static readonly Vector4[] VariantColours = new Vector4[MaxVariants];
    private static readonly Vector4[] VariantGrains  = new Vector4[MaxVariants];
    private static readonly Gradient[] ShadowGradientRows = new Gradient[MaxVariants];
    private static readonly Gradient[] LightGradientRows  = new Gradient[MaxVariants];
    private static readonly int SpikeVariantId   = Shader.PropertyToID("_LandscapeSpikeVariant");
    private static readonly int NaturalRunId     = Shader.PropertyToID("_LandscapeNaturalRunVariant");
    private static readonly int TreeVariantId    = Shader.PropertyToID("_LandscapeTreeVariant");
    private static readonly int BlobVariantId    = Shader.PropertyToID("_LandscapeBlobStructureVariant");
    private static readonly int LakeVariantId    = Shader.PropertyToID("_LandscapeLakeVariant");
    private static readonly int LakeIslandId     = Shader.PropertyToID("_LandscapeLakeIslandVariant");
    private static readonly int SpikeGrooveId    = Shader.PropertyToID("_LandscapeSpikeGroove");
    private static readonly int BasinVariantId   = Shader.PropertyToID("_LandscapeBasinVariant");
    private static readonly int BasinId          = Shader.PropertyToID("_LandscapeBasin");
    private static readonly int NaturalOuterId   = Shader.PropertyToID("_LandscapeNaturalOuterVariant");
    private static readonly int LakeBasinVariantId       = Shader.PropertyToID("_LandscapeLakeBasinVariant");
    private static readonly int LakeBasinId              = Shader.PropertyToID("_LandscapeLakeBasin");
    private static readonly int LakeIslandBasinVariantId = Shader.PropertyToID("_LandscapeLakeIslandBasinVariant");
    private static readonly int LakeIslandBasinId        = Shader.PropertyToID("_LandscapeLakeIslandBasin");

    /// <summary>The tuner's numbers if it is driving, this world's otherwise, none without a preset.</summary>
    public static void Push(LandscapeShadingSettings settings)
    {
        (Live ?? settings ?? None).Apply();
    }

    /// <summary>
    /// Once only: Red, Blue and Yellow take the Landscape variant, and every decal and normal map
    /// group ticks them as it ticks Landscape — so painting a colour changes nothing until its
    /// designation is tuned. Left for a Save to keep.
    /// </summary>
    public void SeedPaintDesignations()
    {
        if (paintDesignationsSeeded) return;
        paintDesignationsSeeded = true;

        redVariant = blueVariant = yellowVariant = landscapeVariant;

        if (decalGroups != null)
            foreach (var g in decalGroups)
                if (g != null) g.onRed = g.onBlue = g.onYellow = g.onLandscape;
        if (normalDecalGroups != null)
            foreach (var g in normalDecalGroups)
                if (g != null) g.onRed = g.onBlue = g.onYellow = g.onLandscape;
    }

    /// <summary>
    /// Once only, after the paint seeding: the groups' ticks move from the designations onto the
    /// variants. A variant takes a group if any designation wearing it ticked the group — so a
    /// preset looks the same, except where two designations sharing a variant ticked differently
    /// (both now take it). The Trees tick is dropped: a tree wears the Landscape variant, and so
    /// takes its groups. Left for a Save to keep.
    /// </summary>
    public void SeedVariantTicks()
    {
        // Ticks made while they were four separate A–D ticks join the one per-variant set.
        if (decalGroups != null)
            foreach (var g in decalGroups) g?.FoldFourTicks();
        if (normalDecalGroups != null)
            foreach (var g in normalDecalGroups) g?.FoldFourTicks();

        if (variantTicksSeeded) return;
        variantTicksSeeded = true;

        if (decalGroups != null)
            foreach (var g in decalGroups)
            {
                if (g == null) continue;
                for (int v = 0; v < FixedVariants; v++)
                    g.SetVariant(v, WasTicked(v, g.onLandscape, g.onRed, g.onBlue, g.onYellow, g.onSpikes));
            }
        if (normalDecalGroups != null)
            foreach (var g in normalDecalGroups)
            {
                if (g == null) continue;
                for (int v = 0; v < FixedVariants; v++)
                    g.SetVariant(v, WasTicked(v, g.onLandscape, g.onRed, g.onBlue, g.onYellow, g.onSpikes));
            }
    }

    /// <summary>
    /// Once only: the NomKabar Trees and Blob Structures designations take the Landscape variant —
    /// what both wore before they had their own. Left for a Save to keep.
    /// </summary>
    public void SeedTreeBlobDesignations()
    {
        if (treeBlobDesignationsSeeded) return;
        treeBlobDesignationsSeeded = true;
        treeVariant = blobStructureVariant = landscapeVariant;
    }

    /// <summary>
    /// Once only: the Natural River Basin takes the Natural Runs variant, so the basin changes
    /// nothing until it is tuned. Left for a Save to keep.
    /// </summary>
    public void SeedBasinDesignation()
    {
        if (basinDesignationSeeded) return;
        basinDesignationSeeded = true;
        basinVariant = naturalRunVariant;
    }

    /// <summary>
    /// Once only: the natural runs' outer faces take the Natural Runs variant, so they change
    /// nothing until they are tuned. Left for a Save to keep.
    /// </summary>
    public void SeedNaturalRunOuterFaces()
    {
        if (naturalRunOuterFacesSeeded) return;
        naturalRunOuterFacesSeeded = true;
        naturalRunOuterFacesVariant = naturalRunVariant;
    }

    /// <summary>
    /// Once only: the lakes' and the islands' basins take their own designation's variant, so the
    /// basin changes nothing until it is tuned. Left for a Save to keep.
    /// </summary>
    public void SeedLakeBasins()
    {
        if (lakeBasinsSeeded) return;
        lakeBasinsSeeded = true;
        lakeBasinVariant       = lakeVariant;
        lakeIslandBasinVariant = lakeIslandVariant;
    }

    // Whether any designation wearing variant v ticked the group.
    private bool WasTicked(int v, bool landscape, bool red, bool blue, bool yellow, bool spike)
    {
        return (landscape && (int)landscapeVariant == v) || (red    && (int)redVariant    == v)
            || (blue      && (int)blueVariant      == v) || (yellow && (int)yellowVariant == v)
            || (spike     && (int)spikes           == v);
    }

    /// <summary>
    /// The variant a designation wears, by its place in the tuner's dropdown: Landscape, Red, Blue,
    /// Yellow, Spikes, Natural Runs, NomKabar Trees, Blob Structures. Natural Runs may be
    /// FollowLandscape — no one variant. Its basin and outer faces are read off their own fields.
    /// </summary>
    public LandscapeVariant DesignationVariant(int designation) => designation switch
    {
        0 => landscapeVariant,
        1 => redVariant,
        2 => blueVariant,
        3 => yellowVariant,
        4 => spikes,
        5 => naturalRunVariant,
        6 => treeVariant,
        7 => blobStructureVariant,
        8 => lakeVariant,
        _ => lakeIslandVariant,
    };

    private void Apply()
    {
        EnsureVariants();
        SeedPaintDesignations();
        SeedVariantTicks();
        SeedTreeBlobDesignations();
        SeedBasinDesignation();
        SeedNaturalRunOuterFaces();
        SeedLakeBasins();

        Shader.SetGlobalColor(BaseColourId, baseColour);

        // Colour — made linear in a linear project, as SetGlobalColor would — and x grain size,
        // y grain strength.
        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
        for (int v = 0; v < MaxVariants; v++)
        {
            var variant = v < variants.Count ? variants[v] : null;
            VariantColours[v] = variant != null ? (Vector4)(linear ? variant.colour.linear : variant.colour) : Vector4.zero;
            VariantGrains[v]  = variant != null ? new Vector4(variant.grainSize, variant.grainStrength, 0f, 0f) : Vector4.zero;
        }
        Shader.SetGlobalVectorArray(VariantColoursId, VariantColours);
        Shader.SetGlobalVectorArray(VariantGrainsId,  VariantGrains);

        // Each variant's Shadow Gradient, a row each in list order. A designation still on a
        // removed variant is pushed as A (VariantIndex), so it takes A's row as it takes A's colour.
        for (int v = 0; v < MaxVariants; v++)
            ShadowGradientRows[v] = v < variants.Count && variants[v] != null ? variants[v].shadowGradient : null;
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.Landscape,
                                        ShadowGradientRows, LevelSelectShadowGradients.LandscapeRows);

        // And its Light Gradient, the same way.
        for (int v = 0; v < MaxVariants; v++)
            LightGradientRows[v] = v < variants.Count && variants[v] != null ? variants[v].lightGradient : null;
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.LightLandscape,
                                        LightGradientRows, LevelSelectShadowGradients.LandscapeRows);

        // Which variant each designation wears: x Landscape, y Red, z Blue, w Yellow. The painted
        // map itself is the scene's — LandscapeTool pushes it.
        Shader.SetGlobalVector(DesignationsId,
            new Vector4(VariantIndex(landscapeVariant), VariantIndex(redVariant),
                        VariantIndex(blueVariant), VariantIndex(yellowVariant)));

        Shader.SetGlobalFloat(SpikeVariantId, VariantIndex(spikes));
        // Below zero: the natural runs follow the ground underneath.
        Shader.SetGlobalFloat(NaturalRunId,
            naturalRunVariant == LandscapeVariant.FollowLandscape ? -1f : VariantIndex(naturalRunVariant));
        Shader.SetGlobalFloat(TreeVariantId, VariantIndex(treeVariant));
        Shader.SetGlobalFloat(BlobVariantId, VariantIndex(blobStructureVariant));
        Shader.SetGlobalFloat(LakeVariantId, VariantIndex(lakeVariant));
        Shader.SetGlobalFloat(LakeIslandId,  VariantIndex(lakeIslandVariant));
        // Below zero: the basin follows the ground underneath. x Reach, y Fade, in metres.
        Shader.SetGlobalFloat(BasinVariantId,
            basinVariant == LandscapeVariant.FollowLandscape ? -1f : VariantIndex(basinVariant));
        Shader.SetGlobalVector(BasinId, new Vector4(basinReach, basinFade, 0f, 0f));
        Shader.SetGlobalFloat(NaturalOuterId,
            naturalRunOuterFacesVariant == LandscapeVariant.FollowLandscape
                ? -1f : VariantIndex(naturalRunOuterFacesVariant));
        // The lakes' and the islands' own Basin: the variant, and x Reach, y Fade in metres.
        Shader.SetGlobalFloat(LakeBasinVariantId, VariantIndex(lakeBasinVariant));
        Shader.SetGlobalVector(LakeBasinId, new Vector4(lakeBasinReach, lakeBasinFade, 0f, 0f));
        Shader.SetGlobalFloat(LakeIslandBasinVariantId, VariantIndex(lakeIslandBasinVariant));
        Shader.SetGlobalVector(LakeIslandBasinId, new Vector4(lakeIslandBasinReach, lakeIslandBasinFade, 0f, 0f));
        // x Softness, y Darkness, z Resolution.
        Shader.SetGlobalVector(SpikeGrooveId,
            new Vector4(spikeGrooveSoftness, spikeGrooveDarkness, spikeGrooveResolution, 0f));

        ApplyDecals();
        ApplyNormalDecals();
    }

    private static readonly int DecalSheetId       = Shader.PropertyToID("_LandscapeDecalSheet");
    private static readonly int DecalLayoutId       = Shader.PropertyToID("_LandscapeDecalLayout");
    private static readonly int DecalGroupScatterId = Shader.PropertyToID("_LandscapeDecalGroupScatter");
    private static readonly int DecalGroupLookId    = Shader.PropertyToID("_LandscapeDecalGroupLook");
    private static readonly int DecalGroupTilingId  = Shader.PropertyToID("_LandscapeDecalGroupTiling");
    private static readonly int DecalGroupBlendId   = Shader.PropertyToID("_LandscapeDecalGroupBlend");
    private static readonly int DecalVariantsId     = Shader.PropertyToID("_LandscapeDecalVariantMasks");
    private static readonly float[] DecalVariantMasks = new float[MaxVariants];
    private static readonly int DecalPicksId        = Shader.PropertyToID("_LandscapeDecalPicks");

    // Sent at full length every push: a global array is sized by the first push to reach it, so a
    // shorter one later would leave the tail holding whatever went before.
    private static readonly Vector4[] DecalGroupScatter = new Vector4[MaxDecalGroups];
    private static readonly Vector4[] DecalGroupLook    = new Vector4[MaxDecalGroups];
    private static readonly Vector4[] DecalGroupTiling  = new Vector4[MaxDecalGroups];
    private static readonly float[]   DecalGroupBlend   = new float[MaxDecalGroups];
    private static readonly float[]   DecalPicks       = new float[MaxDecalPicks];

    /// <summary>
    /// The sheet and every group. A sheet holding nothing pushes a count of nothing, which the
    /// shader reads before it ever samples — there is no transparent default texture for an
    /// unbound sampler to fall back on, so the count is the only guard.
    /// </summary>
    private void ApplyDecals()
    {
        bool ready = decalSheet != null && decalSheetHeld > 0
                  && decalSheetColumns > 0 && decalSheetRows > 0 && decalSheetCellPixels > 0;

        Shader.SetGlobalTexture(DecalSheetId, ready ? decalSheet : Texture2D.blackTexture);
        Shader.SetGlobalVector(DecalLayoutId, ready
            ? new Vector4(decalSheetColumns, decalSheetRows, decalSheetHeld, decalSheetCellPixels)
            : Vector4.zero);

        // Which groups each variant takes, one bit per group.
        System.Array.Clear(DecalVariantMasks, 0, MaxVariants);

        int picks = 0;
        for (int g = 0; g < MaxDecalGroups; g++)
        {
            var group = decalGroups != null && g < decalGroups.Count ? decalGroups[g] : null;
            int first = picks;

            // The group's ticked drawings, as the sheet cells they landed in.
            if (group != null && ready)
            {
                for (int cell = 0; cell < decalSheetHeld && picks < MaxDecalPicks; cell++)
                {
                    if (cell < decalSheetDrawings.Count && group.drawings != null &&
                        group.drawings.Contains(decalSheetDrawings[cell]))
                        DecalPicks[picks++] = cell;
                }
            }

            // x spacing, y smallest scale, z largest, w amount.
            DecalGroupScatter[g] = group != null
                ? new Vector4(group.spacing, group.scaleMin, group.scaleMax, group.amount)
                : Vector4.zero;

            // x opacity, y the share given a quarter turn (0 with the rotation off), z the first
            // of its picks, w how many — none drawn at 0.
            DecalGroupLook[g] = group != null
                ? new Vector4(group.opacity, group.rotate ? group.rotateAmount : 0f,
                              first, picks - first)
                : Vector4.zero;

            // x 1 tiles the group edge to edge. y the Blend Tiles noise scale in metres, 0 off —
            // which is what a group without Tiled gets. z its softness. w the seed.
            bool blend = group != null && group.tiled && group.blendTiles && group.blendNoiseScale > 0f;
            DecalGroupTiling[g] = group != null
                ? new Vector4(group.tiled ? 1f : 0f,
                              blend ? group.blendNoiseScale    : 0f,
                              blend ? group.blendNoiseSoftness : 0f,
                              group.seed)
                : Vector4.zero;

            // The Blend Mode by its number, which LandscapeShading.hlsl's LANDSCAPE_DECAL_BLEND_
            // defines must match.
            DecalGroupBlend[g] = group != null ? (float)group.blendMode : 0f;

            if (group != null)
                for (int v = 0; v < MaxVariants; v++)
                    if (group.OnVariant(v)) DecalVariantMasks[v] += 1 << g;
        }

        Shader.SetGlobalVectorArray(DecalGroupScatterId, DecalGroupScatter);
        Shader.SetGlobalVectorArray(DecalGroupLookId,    DecalGroupLook);
        Shader.SetGlobalVectorArray(DecalGroupTilingId,  DecalGroupTiling);
        Shader.SetGlobalFloatArray(DecalGroupBlendId,    DecalGroupBlend);
        Shader.SetGlobalFloatArray(DecalPicksId,         DecalPicks);

        // One mask per variant, by its place in the list.
        Shader.SetGlobalFloatArray(DecalVariantsId, DecalVariantMasks);
    }

    private static readonly int NormalDecalSheetId        = Shader.PropertyToID("_LandscapeNormalDecalSheet");
    private static readonly int NormalDecalLayoutId       = Shader.PropertyToID("_LandscapeNormalDecalLayout");
    private static readonly int NormalDecalGroupTilesId   = Shader.PropertyToID("_LandscapeNormalDecalGroupTiles");
    private static readonly int NormalDecalGroupBlendId   = Shader.PropertyToID("_LandscapeNormalDecalGroupBlend");
    private static readonly int NormalDecalPicksId        = Shader.PropertyToID("_LandscapeNormalDecalPicks");
    private static readonly int NormalDecalVariantsId     = Shader.PropertyToID("_LandscapeNormalDecalVariantMasks");
    private static readonly float[] NormalDecalVariantMasks = new float[MaxVariants];

    // Sent at full length every push, like the decal groups' arrays.
    private static readonly Vector4[] NormalDecalGroupTiles = new Vector4[MaxNormalDecalGroups];
    private static readonly Vector4[] NormalDecalGroupBlend = new Vector4[MaxNormalDecalGroups];
    private static readonly float[]   NormalDecalPicks      = new float[MaxNormalDecalPicks];

    /// <summary>
    /// The normal map sheet and the tiles it is laid in. The same guard as the decals: the sheet's
    /// held count is what keeps an unpushed texture global from bending the ground.
    /// </summary>
    private void ApplyNormalDecals()
    {
        bool ready = normalDecalSheet != null && normalDecalSheetHeld > 0 && normalDecalSheetColumns > 0
                  && normalDecalSheetRows > 0 && normalDecalSheetCellPixels > 0;

        Shader.SetGlobalTexture(NormalDecalSheetId, ready ? normalDecalSheet : Texture2D.blackTexture);
        Shader.SetGlobalVector(NormalDecalLayoutId, ready
            ? new Vector4(normalDecalSheetColumns, normalDecalSheetRows, normalDecalSheetHeld,
                          normalDecalSheetCellPixels)
            : Vector4.zero);

        // Which groups each variant takes, one bit per group.
        System.Array.Clear(NormalDecalVariantMasks, 0, MaxVariants);

        int picks = 0;
        for (int g = 0; g < MaxNormalDecalGroups; g++)
        {
            var group = normalDecalGroups != null && g < normalDecalGroups.Count ? normalDecalGroups[g] : null;
            int first = picks;

            if (group != null && ready && group.drawings != null)
            {
                for (int cell = 0; cell < normalDecalSheetHeld && picks < MaxNormalDecalPicks; cell++)
                {
                    if (cell < normalDecalSheetDrawings.Count &&
                        group.drawings.Contains(normalDecalSheetDrawings[cell]))
                        NormalDecalPicks[picks++] = cell;
                }
            }

            // x spacing, y strength, z the first of its picks, w how many — none drawn at 0.
            NormalDecalGroupTiles[g] = group != null
                ? new Vector4(group.spacing, group.strength, first, picks - first)
                : Vector4.zero;

            // x the Blend Tiles noise scale in metres, 0 off; y its softness; z the seed.
            bool blend = group != null && group.blendTiles && group.blendNoiseScale > 0f;
            NormalDecalGroupBlend[g] = group != null
                ? new Vector4(blend ? group.blendNoiseScale : 0f, group.blendNoiseSoftness, group.seed, 0f)
                : Vector4.zero;

            if (group != null)
                for (int v = 0; v < MaxVariants; v++)
                    if (group.OnVariant(v)) NormalDecalVariantMasks[v] += 1 << g;
        }

        Shader.SetGlobalVectorArray(NormalDecalGroupTilesId, NormalDecalGroupTiles);
        Shader.SetGlobalVectorArray(NormalDecalGroupBlendId, NormalDecalGroupBlend);
        Shader.SetGlobalFloatArray(NormalDecalPicksId,       NormalDecalPicks);

        // One mask per variant, by its place in the list.
        Shader.SetGlobalFloatArray(NormalDecalVariantsId, NormalDecalVariantMasks);
    }

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(LandscapeShadingSettings other)
    {
        if (other == null) return;

        baseColour = other.baseColour;
        colourA = other.colourA; grainSizeA = other.grainSizeA; grainStrengthA = other.grainStrengthA;
        colourB = other.colourB; grainSizeB = other.grainSizeB; grainStrengthB = other.grainStrengthB;
        colourC = other.colourC; grainSizeC = other.grainSizeC; grainStrengthC = other.grainStrengthC;
        colourD = other.colourD; grainSizeD = other.grainSizeD; grainStrengthD = other.grainStrengthD;

        // Copied one by one, so the tuner's working copy never edits the preset's underneath it.
        variants = new List<LandscapeVariantSettings>();
        if (other.variants != null)
        {
            foreach (var variant in other.variants)
            {
                var copy = new LandscapeVariantSettings();
                copy.CopyFrom(variant);
                variants.Add(copy);
            }
        }


        landscapeVariant = other.landscapeVariant;
        redVariant       = other.redVariant;
        blueVariant      = other.blueVariant;
        yellowVariant    = other.yellowVariant;
        paintDesignationsSeeded = other.paintDesignationsSeeded;
        variantTicksSeeded      = other.variantTicksSeeded;

        spikes                = other.spikes;
        spikeGrooveSoftness   = other.spikeGrooveSoftness;
        spikeGrooveDarkness   = other.spikeGrooveDarkness;
        spikeGrooveResolution = other.spikeGrooveResolution;
        naturalRunVariant     = other.naturalRunVariant;
        treeVariant           = other.treeVariant;
        blobStructureVariant  = other.blobStructureVariant;
        lakeVariant           = other.lakeVariant;
        lakeIslandVariant     = other.lakeIslandVariant;
        lakeBasinVariant       = other.lakeBasinVariant;
        lakeBasinReach         = other.lakeBasinReach;
        lakeBasinFade          = other.lakeBasinFade;
        lakeIslandBasinVariant = other.lakeIslandBasinVariant;
        lakeIslandBasinReach   = other.lakeIslandBasinReach;
        lakeIslandBasinFade    = other.lakeIslandBasinFade;
        lakeBasinsSeeded       = other.lakeBasinsSeeded;
        treeBlobDesignationsSeeded = other.treeBlobDesignationsSeeded;
        basinVariant           = other.basinVariant;
        basinReach             = other.basinReach;
        basinFade              = other.basinFade;
        basinDesignationSeeded = other.basinDesignationSeeded;
        naturalRunOuterFacesVariant = other.naturalRunOuterFacesVariant;
        naturalRunOuterFacesSeeded  = other.naturalRunOuterFacesSeeded;

        decalSheet           = other.decalSheet;
        decalSheetColumns    = other.decalSheetColumns;
        decalSheetRows       = other.decalSheetRows;
        decalSheetHeld       = other.decalSheetHeld;
        decalSheetCellPixels = other.decalSheetCellPixels;
        decalSheetDrawings   = other.decalSheetDrawings != null
                             ? new List<string>(other.decalSheetDrawings) : new List<string>();

        // Copied group by group, so the tuner's working copy never edits the preset's underneath it.
        decalGroups = new List<LandscapeDecalGroup>();
        if (other.decalGroups != null)
        {
            foreach (var group in other.decalGroups)
            {
                if (group == null) continue;
                var copy = new LandscapeDecalGroup();
                copy.CopyFrom(group);
                decalGroups.Add(copy);
            }
        }

        normalDecalSheet           = other.normalDecalSheet;
        normalDecalSheetColumns    = other.normalDecalSheetColumns;
        normalDecalSheetRows       = other.normalDecalSheetRows;
        normalDecalSheetHeld       = other.normalDecalSheetHeld;
        normalDecalSheetCellPixels = other.normalDecalSheetCellPixels;
        normalDecalSheetDrawings   = other.normalDecalSheetDrawings != null
                                   ? new List<string>(other.normalDecalSheetDrawings) : new List<string>();

        normalDecalGroups = new List<LandscapeNormalDecalGroup>();
        if (other.normalDecalGroups != null)
        {
            foreach (var group in other.normalDecalGroups)
            {
                if (group == null) continue;
                var copy = new LandscapeNormalDecalGroup();
                copy.CopyFrom(group);
                normalDecalGroups.Add(copy);
            }
        }
    }
}

/// <summary>
/// One of the landscape's normal map decal groups: a selection of the normal maps in the landscape
/// NormalMaps folder, tiled edge to edge, and which designations — the landscape, the spikes, the
/// trees — it bends. It paints no colour: it bends which way the ground faces, so the light, the
/// boat's light and the River Glow fall across the drawn relief. The landscape's copy of the river
/// runs' <see cref="NormalDecalGroup"/>, kept apart from it.
/// </summary>
[System.Serializable]
public class LandscapeNormalDecalGroup
{
    [Tooltip("What the group is called in the tuner.")]
    public string name = "Normal Map Group";

    // Which variants this group bends, ticked under each variant in the tuner — whatever wears
    // that variant is bent.
    // One bit per variant, by its place in the list: bit 0 A, bit 1 B …
    [HideInInspector] public int variantTicks;

    // The A–D ticks as they were held for a while, one bool each — folded into variantTicks by
    // FoldFourTicks, nothing else.
    [HideInInspector] public bool onVariantA, onVariantB, onVariantC, onVariantD;

    // The designation ticks the group had before the ticks moved onto the variants — read once by
    // SeedVariantTicks, nothing else.
    [HideInInspector] public bool onLandscape = true;
    [HideInInspector] public bool onSpikes;
    [HideInInspector] public bool onTrees;
    [HideInInspector] public bool onRed = true;
    [HideInInspector] public bool onBlue = true;
    [HideInInspector] public bool onYellow = true;

    /// <summary>Whether the variant at this place in the list (0 A, 1 B …) bends with this group.</summary>
    public bool OnVariant(int v) => v >= 0 && v < 31 && (variantTicks & (1 << v)) != 0;

    public void SetVariant(int v, bool on)
    {
        if (v < 0 || v >= 31) return;
        variantTicks = on ? variantTicks | (1 << v) : variantTicks & ~(1 << v);
    }

    /// <summary>Joins the old four A–D ticks into variantTicks and clears them, so it happens once.</summary>
    public void FoldFourTicks()
    {
        if (onVariantA) SetVariant(0, true);
        if (onVariantB) SetVariant(1, true);
        if (onVariantC) SetVariant(2, true);
        if (onVariantD) SetVariant(3, true);
        onVariantA = onVariantB = onVariantC = onVariantD = false;
    }

    [Tooltip("How hard the normal map bends the light. 0 is flat ground, 1 the relief as drawn, " +
             "past 1 deeper than drawn.")]
    [Min(0f)] public float strength = 1f;

    [Tooltip("How wide one tile is, in metres. A colour decal group Tiled at the same Spacing " +
             "and Seed lines up with these tiles.")]
    [Min(0f)] public float spacing = 0.15f;

    [Tooltip("Blend each tile into the next along a wandering gradient noise line, rather than " +
             "meeting at the straight cell edge. Near a join the tile next door is read past its " +
             "own edge, so the normal maps need to tile.")]
    public bool blendTiles;

    [Tooltip("How big the gradient noise's wobbles are, in metres across one wobble. Bigger is " +
             "broader, lazier borders between the tiles.")]
    [Min(0f)] public float blendNoiseScale = 0.15f;

    [Tooltip("How soft the fade from one tile into the next is, 0 to 1. 0 is a hard wandering " +
             "line; 1 fades across the whole tile.")]
    [Range(0f, 1f)] public float blendNoiseSoftness = 0.5f;

    [Tooltip("Which normal map each tile takes, when more than one is ticked, and where the Blend " +
             "Tiles noise wanders. The same Seed as a colour decal group picks the same tiles.")]
    public int seed;

    // The normal maps ticked into this group, by the asset GUID of each. Ticked in the tuner,
    // against the NormalMaps folder's thumbnails.
    [HideInInspector] public List<string> drawings = new List<string>();

    public void CopyFrom(LandscapeNormalDecalGroup other)
    {
        if (other == null) return;

        name               = other.name;
        variantTicks       = other.variantTicks;
        onVariantA         = other.onVariantA;
        onVariantB         = other.onVariantB;
        onVariantC         = other.onVariantC;
        onVariantD         = other.onVariantD;
        onLandscape        = other.onLandscape;
        onSpikes           = other.onSpikes;
        onTrees            = other.onTrees;
        onRed              = other.onRed;
        onBlue             = other.onBlue;
        onYellow           = other.onYellow;
        strength           = other.strength;
        spacing            = other.spacing;
        blendTiles         = other.blendTiles;
        blendNoiseScale    = other.blendNoiseScale;
        blendNoiseSoftness = other.blendNoiseSoftness;
        seed               = other.seed;
        drawings           = other.drawings != null ? new List<string>(other.drawings)
                                                    : new List<string>();
    }
}

/// <summary>
/// One of the landscape's decal groups: a selection of the drawings in the landscape decal folder,
/// the scatter or tiling they are stamped with, and which designations — the landscape, the
/// spikes, the trees — it draws on. A simpler copy of the river runs' <see cref="DecalGroup"/>,
/// kept apart from it.
/// </summary>
[System.Serializable]
public class LandscapeDecalGroup
{
    [Tooltip("What the group is called in the tuner.")]
    public string name = "Decal Group";

    // Which variants this group draws on, ticked under each variant in the tuner — whatever wears
    // that variant takes the group.
    // One bit per variant, by its place in the list: bit 0 A, bit 1 B …
    [HideInInspector] public int variantTicks;

    // The A–D ticks as they were held for a while, one bool each — folded into variantTicks by
    // FoldFourTicks, nothing else.
    [HideInInspector] public bool onVariantA, onVariantB, onVariantC, onVariantD;

    // The designation ticks the group had before the ticks moved onto the variants — read once by
    // SeedVariantTicks, nothing else.
    [HideInInspector] public bool onLandscape = true;
    [HideInInspector] public bool onSpikes;
    [HideInInspector] public bool onTrees;
    [HideInInspector] public bool onRed = true;
    [HideInInspector] public bool onBlue = true;
    [HideInInspector] public bool onYellow = true;

    /// <summary>Whether the variant at this place in the list (0 A, 1 B …) takes this group.</summary>
    public bool OnVariant(int v) => v >= 0 && v < 31 && (variantTicks & (1 << v)) != 0;

    public void SetVariant(int v, bool on)
    {
        if (v < 0 || v >= 31) return;
        variantTicks = on ? variantTicks | (1 << v) : variantTicks & ~(1 << v);
    }

    /// <summary>Joins the old four A–D ticks into variantTicks and clears them, so it happens once.</summary>
    public void FoldFourTicks()
    {
        if (onVariantA) SetVariant(0, true);
        if (onVariantB) SetVariant(1, true);
        if (onVariantC) SetVariant(2, true);
        if (onVariantD) SetVariant(3, true);
        onVariantA = onVariantB = onVariantC = onVariantD = false;
    }

    [Tooltip("How many of the scatter's places actually hold a decal, 0 to 1. It thins the " +
             "scatter out without moving what is left. 0 draws none.")]
    [Range(0f, 1f)] public float amount;

    [Tooltip("How much of the ground each decal hides, 0 to 1. 0 draws none.")]
    [Range(0f, 1f)] public float opacity = 1f;

    [Tooltip("How far apart the places a decal can stand are, in metres.")]
    [Min(0f)] public float spacing = 0.15f;

    [Tooltip("Tile the decals edge to edge: every place holds one, each exactly Spacing across, " +
             "so a tileable drawing repeats without gaps or seams. Amount and Scale are not " +
             "read. Tiles are square, so a drawing that is not square leaves gaps.")]
    public bool tiled;

    [Tooltip("Blend each tile into the next along a wandering gradient noise line, rather than " +
             "meeting at the straight cell edge. Each drawing still sits square on its grid; only " +
             "which tile shows wanders. Near a join the tile next door is read past its own edge, " +
             "so the drawings need to tile. Only read while Tiled is on.")]
    public bool blendTiles;

    [Tooltip("How big the gradient noise's wobbles are, in metres across one wobble. Bigger is " +
             "broader, lazier borders between the tiles.")]
    [Min(0f)] public float blendNoiseScale = 0.15f;

    [Tooltip("How soft the fade from one tile into the next is, 0 to 1. 0 is a hard wandering " +
             "line; 1 fades across the whole tile.")]
    [Range(0f, 1f)] public float blendNoiseSoftness = 0.5f;

    [Tooltip("The smallest a decal is drawn, in metres across its longest side.")]
    [Min(0f)] public float scaleMin = 0.04f;

    [Tooltip("The largest a decal is drawn, in metres across its longest side. Past about six " +
             "times the spacing the biggest decals start being cut off square.")]
    [Min(0f)] public float scaleMax = 0.09f;

    [Tooltip("Turn some of the decals by a random quarter turn — 90, 180 or 270 degrees, never " +
             "mirrored.")]
    public bool rotate;

    [Tooltip("How many of the decals are turned, 0 to 1. The rest stand as drawn. Only read " +
             "while Random 90° Rotation is on.")]
    [Range(0f, 1f)] public float rotateAmount = 0.5f;

    [Tooltip("How the group's decals mix with what is under them: the ground and any group above " +
             "this one in the list. Normal lays them on as drawn.")]
    public DecalBlendMode blendMode = DecalBlendMode.Normal;

    // The drawings ticked into this group, by the asset GUID of each — so renaming or redrawing
    // one keeps it in the group. Ticked in the tuner, against the folder's thumbnails.
    [HideInInspector] public List<string> drawings = new List<string>();

    // Moves the whole scatter, so two groups with the same spacing stand their decals in
    // different places rather than one exactly over the other.
    [HideInInspector] public int seed;

    public void CopyFrom(LandscapeDecalGroup other)
    {
        if (other == null) return;

        name               = other.name;
        variantTicks       = other.variantTicks;
        onVariantA         = other.onVariantA;
        onVariantB         = other.onVariantB;
        onVariantC         = other.onVariantC;
        onVariantD         = other.onVariantD;
        onLandscape        = other.onLandscape;
        onSpikes           = other.onSpikes;
        onTrees            = other.onTrees;
        onRed              = other.onRed;
        onBlue             = other.onBlue;
        onYellow           = other.onYellow;
        amount             = other.amount;
        opacity            = other.opacity;
        spacing            = other.spacing;
        tiled              = other.tiled;
        blendTiles         = other.blendTiles;
        blendNoiseScale    = other.blendNoiseScale;
        blendNoiseSoftness = other.blendNoiseSoftness;
        scaleMin           = other.scaleMin;
        scaleMax           = other.scaleMax;
        rotate             = other.rotate;
        rotateAmount       = other.rotateAmount;
        blendMode          = other.blendMode;
        drawings          = other.drawings != null ? new List<string>(other.drawings)
                                                    : new List<string>();
        seed               = other.seed;
    }
}
