using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// A boat-centred fog simulation, authored per level as a weather feature. NOT a map of a level.
///
/// An authored RECIPE - which blobs, how many, how far apart - is distributed into an arrangement
/// that repeats outward from wherever the boat is, so open water is never empty, and the wind
/// carries it past you. Referenced from GridData beside sonarGridType, which is what leaves room
/// for triggers to swap or vary a map by location later.
///
/// Placing every mass by hand came first and was replaced. Hand-placing says where one particular
/// mass goes, when what a weather feature wants said is how thick the fog is and how far apart it
/// clumps. The map is STILL the only authority on where fog is; it now exercises that authority
/// through a distribution rather than through a list of points.
///
/// THIS IS THE ONLY THING THAT DECIDES WHERE FOG IS. Rocks, the boat and lit street lights push
/// fog aside; none of them place it.
///
/// What this deliberately gives up: fog does not belong to particular places on a level, and
/// cannot — once masses drift on a wind they cannot also stay where they were put. Weather, not
/// terrain.
///
/// Generated positions are normalised 0..1 across one repetition, so a map survives being
/// rescaled, and are deterministic from the seed - the same map always lays out the same way.
/// </summary>
/// <summary>
/// How detailed the fog's height map is, relative to the density field it sits beside. The height
/// map only feeds the lighting normals; the outline and the lip band come from the field.
/// </summary>
public enum FogHeightQuality
{
    Off,      // not painted; the sheet lights as if flat
    Low,      // half the field's width
    Medium,   // the field's width
    High,     // twice the field's width - the original
}

[CreateAssetMenu(fileName = "FogMap", menuName = "Waves/Fog Arena Map")]
public class FogMap : ScriptableObject
{
    // How many obstacles the fog pays for each frame. Both limits take the NEAREST first (by
    // distance to the obstacle's edge), so what is dropped is always what is furthest from the boat.
    [Header("Optimisation")]
    [Tooltip("How far from the boat an obstacle's centre may be and still count at all, in world " +
             "units. Outside it an obstacle neither pushes fog nor cuts the mask.")]
    public float obstacleRange = 18.8f;

    [Tooltip("The most obstacles that PUSH fog each frame, nearest first. Every one is tested " +
             "against every point of every mass, so this is the CPU cost.")]
    [Range(1, 256)] public int repelLimit = 64;

    [Tooltip("The most obstacles the MASK cuts each frame, nearest first. Every one is tested by " +
             "every fog pixel, so this is the GPU cost.")]
    [Range(0, FogFieldManager.FOG_OBSTACLE_SLOTS)] public int maskLimit = FogFieldManager.FOG_OBSTACLE_SLOTS;

    // The height window. Measured from the fog sheet the boat is under, so a repel point down in a
    // channel the fog plane passes over can be left out of both the push and the mask.
    [Tooltip("How far BELOW the fog plane a repel point may sit and still count, in world units. " +
             "One lower than this neither pushes fog nor cuts the mask.")]
    [Min(0f)] public float heightWindowBelow = 100f;

    [Tooltip("How far ABOVE the fog plane a repel point may sit and still count, in world units.")]
    [Min(0f)] public float heightWindowAbove = 100f;

    [Header("Blob")]
    [Tooltip("What every mass on this arena is made of. One set of properties, not a list: a " +
             "list bought variety that the per-mass jitter and the size range already provide, " +
             "at the cost of never being able to see what you were editing.")]
    public FogProperties properties = FogProperties.Default;

    [Header("Distribution")]
    [Tooltip("How many masses to keep alive around the boat. With Spacing this IS the density: " +
             "how many, and how close they may get. Capped by Blob Budget, which is the " +
             "performance ceiling rather than an artistic choice.")]
    [Range(1, 80)] public int blobCount = 12;

    [Tooltip("Closest two masses may be born to each other, IN WORLD UNITS. It used to be a " +
             "fraction of the tile and was measured between slots on a lattice rather than " +
             "between masses, which made it near enough inert. Now it is what it says: a mass is " +
             "not placed within this of a living one. Set it wider than the water can hold and " +
             "the count simply falls short.")]
    [Range(0.05f, 8f)] public float spacing = 1f;


    [Header("Scale")]
    [Tooltip("Shortest spine a mass is grown at, IN WORLD UNITS. This was a fraction of a tile " +
             "while an arrangement repeated across one; nothing tiles any more, so a mass is " +
             "simply the size it is. Read it against Spacing — sizes near the spacing give a " +
             "continuous bank, sizes well under it give separate puffs.")]
    [Range(0.05f, 20f)] public float blobScaleMin = 1.2f;

    [Tooltip("Longest spine a mass is grown at, in world units.")]
    [Range(0.05f, 20f)] public float blobScaleMax = 2f;

    public Vector2 blobScale
    {
        get => new Vector2(blobScaleMin, blobScaleMax);
        set { blobScaleMin = value.x; blobScaleMax = value.y; }
    }

    /// <summary>Spine length in world units, low and high, at this map's tile size.</summary>
    /// <summary>
    /// Spine length in world units, low to high. Straight through now: these ARE world units, and
    /// the tile they used to be fractions of no longer exists.
    /// </summary>
    public Vector2 WorldBlobScale => blobScale;

    [Tooltip("Overall opacity of the whole fog sheet. Separate from Interior Fill, which says " +
             "how solid a mass reads from its middle to its edge — this turns all of it up and " +
             "down together.")]
    [Range(0f, 1f)] public float fogOpacity = 1f;

    [Tooltip("Thins the fog in a soft circle round the boat on screen while the sheet stands " +
             "between the camera and the boat — the CameraOccluderFader's Screen Circle, sized by " +
             "its Circle Radius and Circle Feather.")]
    public bool screenCircleOcclusion = true;

    [Tooltip("The fog's Screen Circle with the camera zoomed all the way OUT (its Max Distance), as " +
             "a share of the screen's height. The fog's own: other Screen Circle pieces keep the " +
             "CameraOccluderFader's Circle Radius, and the fog keeps its Circle Feather.")]
    [Range(0f, 1f)] public float screenCircleRadiusMin = 0.2f;

    [Tooltip("The fog's Screen Circle with the camera zoomed all the way IN (its Min Distance, or " +
             "closer), as a share of the screen's height. In between, the circle follows the " +
             "camera's distance in a straight line from this to Min Radius.")]
    [Range(0f, 1f)] public float screenCircleRadiusMax = 0.2f;

    [Header("Boat Mask")]
    [Tooltip("How far from the boat fog is drawn at all. Beyond this a mass paints nothing, so a " +
             "map can allocate fog across open water and only the near ones cost anything.")]
    public float maskRadius = 24f;

    [Tooltip("Fraction of that radius a mass stays at full strength before thinning. 0.75 makes " +
             "the outer quarter a fade band, so fog thins away as you sail off rather than " +
             "vanishing at a line.")]
    [Range(0f, 1f)] public float maskFeather = 0.75f;




    [Header("Wind")]
    [Tooltip("Which way the fog travels, in degrees. 0 is +X, 90 is +Z. This is the wind for the " +
             "whole level: masses drift along it, and it is the direction new ones arrive from.")]
    [Range(0f, 360f)] public float windAngle = 20f;

    [Tooltip("How fast, in world units per second. Slow — a mass crossing the field in a couple of " +
             "minutes reads as weather; much faster reads as smoke.")]
    public float windSpeed = 0.4f;

    /// <summary>Wind as a world XZ vector, which is what the simulation actually drifts along.</summary>
    public Vector2 WindVector
    {
        get
        {
            float a = windAngle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * windSpeed;
        }
    }

    // ── Simulation ───────────────────────────────────────────────────────────
    // The rig's own numbers, authored here with everything else. They were manager-only, which
    // meant half the fog was a preset and half was whatever the scene's manager happened to be
    // set to — so two levels could not actually differ in how heavy or how fine their fog was.
    [Header("Simulation")]
    [Tooltip("How fine the fog is, in WORLD UNITS PER PIXEL of the painted texture. This is the " +
             "detail dial: lower is crisper and costs more. Resolution is derived from it, so " +
             "widening the Mask grows the texture instead of coarsening the fog inside it.")]
    [Range(0.005f, 0.3f)] public float unitsPerTexel = 0.053f;

    [Tooltip("Ceiling on the derived resolution, in pixels across. Detail stops improving once " +
             "this is reached — which is the honest failure, because the alternative is a mask " +
             "widened past what the machine can paint quietly costing you frames.")]
    public int maxGridResolution = 1024;

    [Tooltip("How detailed the height map is — the texture the fog's lighting normals come from, " +
             "painted and blurred every frame.\n" +
             "High: twice the field's width (four times its pixels) — the original.\n" +
             "Medium: the field's width. A quarter of the cost.\n" +
             "Low: half the field's width. A sixteenth of the cost; the lit rim may soften or facet.\n" +
             "Off: not painted. The lip band stays and still brightens under a light, but evenly " +
             "all round rather than catching on the side facing it, and fog away from lights reads flatter.")]
    public FogHeightQuality heightMapQuality = FogHeightQuality.High;

    [Tooltip("Frame-to-frame stickiness. High and the fog is thick and sluggish; low and it is " +
             "wispy and quick. Also does part of the smoothing, so a high value buys back blur.")]
    [Range(0f, 0.98f)] public float heaviness = 0.88f;

    [Tooltip("Blur width in WORLD UNITS. Wider fuses separate dots harder and rounds the outline " + "off. Independent of resolution, so nothing else can change it.")]
    [Range(0.002f, 1f)] public float blurRadius = 0.09f;

    [Tooltip("Blur width for the height map, in its own pixels. Not optional: an unblurred union " +
             "of domes shows every BaseDot as a bump, and a limb comes out corrugated however " +
             "clean its outline is.")]
    [Range(0.002f, 2f)] public float heightBlurRadius = 0.2f;

    [Tooltip("Where masses are BORN, in world units. That is all it does.")]
    public float spawnRadius = 4.2f;

    [Tooltip("Where masses are DELETED, in world units. That is all it does.")]
    public float cullRadius = 4.7f;

    // ── Pushing ──────────────────────────────────────────────────────────────
    // Two clearances per obstacle, deliberately independent.
    //
    //   Repel Radius   how far the SKELETON is pushed out. This shapes fog: it bends and flows
    //                  around the obstacle. It cannot hold an exact edge, because a point pinned
    //                  to a circle slides around it as a mass drifts past, which reads as the fog
    //                  accelerating.
    //
    //   Mask Radius    how far the FRAGMENT MASK cuts, with its own feather. This holds the edge,
    //                  exactly, at no cost in motion — so the push above is free to be gentle.
    //
    // They are separate numbers because they want different distances: a wide soft push with a
    // tight mask gives fog that leans away from a rock and is cut cleanly at it.
    [Header("Pushing")]
    [Tooltip("Global multiplier on every repeller's strength at once. Drop it to let fog crowd in " +
             "closer to everything without editing each obstacle. Per-obstacle strengths may " +
             "exceed 1 to make up for a low value here — the product is what is clamped.")]
    [FormerlySerializedAs("repelStrength")]
    [Range(0f, 1f)] public float globalRepelStrength = 1f;

    [Header("Rocks")]
    [Tooltip("Whether rocks push fog at all: spikes that throw rock rings in a level, and the " +
             "level select's spikes. Off, fog flows straight through them.")]
    public bool rocksRepel = true;

    [Tooltip("Clear water the SKELETON is pushed out of, beyond a rock's own waterline radius.")]
    [FormerlySerializedAs("rockClearRadius")]
    public float rockRepelRadius = 0.7f;

    [Tooltip("How hard rocks push. Above 1 is allowed and is how a rock reaches full push while " +
             "the global multiplier is held low. 1 pins the skeleton exactly on the repel radius.")]
    [FormerlySerializedAs("rockStrength")]
    [Range(0f, 4f)] public float rockRepelStrength = 1f;

    [Tooltip("Clear water the MASK cuts, beyond a rock's own radius. This is the hard edge — fog " +
             "is never drawn inside it however gently it is being pushed.")]
    public float rockMaskRadius = 0.7f;

    [Tooltip("How soft that cut is, in world units. 0 is a razor edge.")]
    public float rockMaskFeather = 0.15f;

    [Tooltip("Seconds between rescans for rocks. Levels spawn their spikes, so this cannot be a " +
             "one-off at startup, but it need not run often either.")]
    public float rockRescanInterval = 2f;

    [Header("Street Lights")]
    [Tooltip("Fraction of a lamp's light radius that fog is held out of. Keep it well under 1: " +
             "push fog out as far as the light reaches and it never enters the region it would " +
             "have been lit in, leaving a dark hole ringed by unlit fog.")]
    [Range(0.05f, 0.8f)] public float lampClearFraction = 0.35f;

    [Tooltip("Clear water the skeleton is pushed out of, on top of that fraction.")]
    [FormerlySerializedAs("lampClearRadius")]
    public float lampRepelRadius = 0.34f;

    [Tooltip("How hard a lit lamp pushes. Above 1 is allowed.")]
    [FormerlySerializedAs("lampStrength")]
    [Range(0f, 4f)] public float lampRepelStrength = 1f;

    [Tooltip("Clear water the mask cuts, on top of the light fraction.")]
    public float lampMaskRadius = 0.34f;

    [Tooltip("How soft that cut is, in world units.")]
    public float lampMaskFeather = 0.2f;

    [Header("River Runs")]
    [Tooltip("Whether the elevated river runs push fog about at all. Purely a look: the runs are " +
             "up above the fog like highways, and without this the fog slides straight through " +
             "the structures holding them up.")]
    public bool runsRepel = true;

    [Tooltip("Whether Landscape Natural River Runs are strung with fog repellers too. Off leaves " +
             "them out, so fog lies over them like the rest of the landscape; the structural runs " +
             "still repel. Pools on natural runs are left out too. Needs Runs Repel on (Pools " +
             "Repel for the pools).")]
    public bool naturalRunsRepel = true;

    [Tooltip("How far apart the circles are strung along a run, IN WORLD UNITS. This is the " +
             "amount on a chain — the whole budget control. Every circle is one obstacle, " +
             "counted against Repel Limit and Mask Limit alongside the rocks, so a run chained " +
             "tightly enough will crowd further obstacles out. Read it against Run " +
             "Repel Radius: spacing near the radius gives a smooth corridor, spacing well past " +
             "it gives a row of separate clearings.")]
    [Range(0.5f, 20f)] public float runChainSpacing = 2.04f;

    [Tooltip("Radius of each circle on the chain. Deliberately NOT the run's own half width — " +
             "the runs are 1.3 to 2.7 half wide, and fog standing off further than the structure " +
             "is wide reads better than fog hugging it. Wider circles also mean fewer of them.")]
    public float runRepelRadius = 2.91f;

    [Tooltip("How hard a run pushes. The mask holds the edge, so this only has to make fog react " +
             "as it passes — at full push the skeleton is pinned exactly on the circle, which is " +
             "firm but can read as a lurch on a mass drifting through. Above 1 is allowed and is " +
             "how a run reaches full push while Global Strength is held low for the rest; with " +
             "Global Strength at 1, anything at or above 1 here is already full push.")]
    [Range(0f, 4f)] public float runRepelStrength = 4f;

    [Tooltip("Clear air the MASK cuts, beyond each circle. This is the hard edge.")]
    public float runMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units. Keep it generous — it is also what hides " +
             "the scalloping between one circle on the chain and the next.")]
    public float runMaskFeather = 0.6f;

    [Header("Pools")]
    [Tooltip("Whether the generated pools push fog about at all. Purely a look. One circle per " +
             "pool, so each pool spends one of the mask's obstacle slots whatever its size.")]
    public bool poolsRepel = true;

    [Tooltip("Clear air the SKELETON is pushed out of, beyond the pool's own water radius.")]
    public float poolRepelRadius = 0.5f;

    [Tooltip("How hard a pool pushes. Above 1 is allowed and is how a pool reaches full push " +
             "while Global Strength is held low for the rest.")]
    [Range(0f, 4f)] public float poolRepelStrength = 4f;

    [Tooltip("Clear air the MASK cuts, beyond the pool's own water radius. This is the hard edge.")]
    public float poolMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units.")]
    public float poolMaskFeather = 0.6f;

    [Header("Arenas")]
    [Tooltip("Whether the level select arenas push fog about at all. Purely a look. One circle " +
             "per arena, so each arena spends one of the mask's obstacle slots whatever its size.")]
    public bool arenasRepel = true;

    [Tooltip("Clear air the SKELETON is pushed out of, beyond the arena wall's outer face.")]
    public float arenaRepelRadius = 0.5f;

    [Tooltip("How hard an arena pushes. Above 1 is allowed and is how an arena reaches full push " +
             "while Global Strength is held low for the rest.")]
    [Range(0f, 4f)] public float arenaRepelStrength = 4f;

    [Tooltip("Clear air the MASK cuts, beyond the arena wall's outer face. This is the hard edge.")]
    public float arenaMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units.")]
    public float arenaMaskFeather = 0.6f;

    [Header("Boat")]
    [Tooltip("Clear water the SKELETON is pushed out of, measured from the boat. One radius, not " +
             "two: a hull radius and a clearance on top of it were only ever added together, so " +
             "the pair said nothing the sum did not.")]
    public float boatRepelRadius = 1.55f;

    [Tooltip("How hard the hull pushes. Below 1 lets fog press in and recover, which is what " +
             "suits something moving. Above 1 is allowed.")]
    [Range(0f, 4f)] public float boatRepelStrength = 0.6f;

    [Tooltip("Clear water the mask cuts around the boat. Set it to 0 to let fog close over you " +
             "visually while the push still holds it off.")]
    [FormerlySerializedAs("boatRepelClearRadius")]
    public float boatMaskRadius = 1.2f;

    [Tooltip("How soft that cut is, in world units.")]
    public float boatMaskFeather = 0.4f;

    // ── Look ──────────────────────────────────────────────────────────────
    // Following SonarGridType, which carries its own plane material alongside its formation: the
    // preset that decides what appears also decides how it looks, so a level is one asset to open
    // rather than a hunt across a material, a manager and a wave preset.
    //
    // Pushed onto the material EVERY FRAME, like every other value on this map. They used to go
    // only at level start and on Refresh Preview, on the theory that the material was the live
    // surface while tuning — but that left the map and the material disagreeing until a button was
    // pressed, so dragging a value here appeared to do nothing. One live source is less confusing
    // than two, even if it means the material is no longer the place to tune.
    //
    // Use Pull From Material to bring numbers the other way once, when the material is ahead.

    [Header("Material")]
    [Tooltip("The fog sheet material for this level. Leave null to use whatever the sheet already " +
             "has, which is the right answer when several levels share one look.")]

    public Material fogMaterial;

    [Tooltip("Off leaves the material exactly as authored and ignores everything below — useful " +
             "while tuning the material directly.")]
    public bool overrideLook = false;

    [Header("Shape")]
    [Tooltip("How dense the field must be before fog appears. THIS is what creates the outline: " +
             "raise it and limbs are eaten from the tips inward. 0.20-0.30 keeps the blunt limb " +
             "tips the reference sketches have.")]
    [Range(0.05f, 0.9f)] public float threshold = 0.26f;

    [Tooltip("Hard ink outline versus a soft feathered fade.")]
    [Range(0.002f, 0.2f)] public float edgeSoftness = 0.03f;

    [Tooltip("How far the outline wanders off the smooth shape. Cheaper than adding limbs for the " +
             "fine waviness.")]
    [Range(0f, 0.4f)] public float undulationAmount = 0.10f;

    [Tooltip("Long slow waves versus tight ripples.")]
    [Range(0.05f, 6f)] public float undulationScale = 1.2f;

    [Header("Lip")]
    [Range(0.005f, 0.3f)] public float lipWidth = 0.05f;

    [Tooltip("How strongly the rim catches street lights.")]
    [Range(0f, 4f)] public float lipLighting = 1.6f;

    [Tooltip("Small reads as a dramatic domed lip, large as nearly flat.")]
    [Range(0.05f, 4f)] public float lipCurvature = 0.55f;

    [Tooltip("Exaggerates the relief without touching the height map itself.")]
    [Range(0.1f, 6f)] public float heightScale = 1f;

    [Header("Body")]
    public Color fogColour = new Color(0.42f, 0.50f, 0.62f, 1f);
    public Color litColour = new Color(0.88f, 0.92f, 1.00f, 1f);

    [Tooltip("Baseline shading with no lamp near. This game has no sun, so at 0 fog away from " +
             "every lit street light renders completely flat with no volume at all.")]
    [Range(0f, 1f)] public float ambient = 0.18f;

    [Range(0f, 1f)] public float interiorFill = 0.75f;

    [Tooltip("Width of the see-through band along the edge, as a fraction of the body. Small hugs the outline; large bleeds the softness inward. Not a curve over the whole mass.")]
    [Range(0.02f, 1.5f)] public float transparencyFalloff = 0.25f;

    [Header("Grain")]
    [Tooltip("One gradient-noise grain across the whole fog plane, drifting with the wind; the fog " +
             "shape masks it. How strongly the grain lightens and darkens the fog. Past 1 it starts cutting holes " +
             "rather than mottling, which is a look in itself — the shader floors it at black so " +
             "it never inverts.")]
    [Range(0f, 2f)] public float grainAmount = 0.18f;

    [Tooltip("Grain frequency, in WORLD units. This world is small, so the useful numbers are far " +
             "higher than they look — the same reason the wander scale wants a big value. Low " +
             "hundreds gives a fine tooth; under ten is broad cloudy blotching.")]
    [Range(0.5f, 400f)] public float grainScale = 12f;

    [Tooltip("The colour the grain's specks lean toward, and away from in between. Black is the " +
             "plain lighten-and-darken grain; white on dark fog gives light specks.")]
    public Color grainColour = Color.black;

    [Header("Edge Shadow")]
    [Tooltip("How far in from the fog's edge the shadow reaches. Small hugs the outline; large " +
             "spreads it into the body.")]
    [Range(0.01f, 1f)] public float edgeShadowWidth = 0.3f;

    [Tooltip("How dark the shadow is at the very edge. 0 turns it off. It sits UNDER the lighting, " +
             "so a lit rim and lamp glow still show over it. Above 1 the black spreads further in " +
             "and the body darkens more.")]
    [Range(0f, 4f)] public float edgeShadowStrength = 0.5f;

    [Header("Shadow")]
    [Tooltip("What the fog turns into in the Level Select Light's baked shadows: each pixel's " +
             "brightness is looked up along the gradient — dark tones at its left, light at its " +
             "right — and takes that colour, by as much as the light's Shadow Darkness. Solid " +
             "black is the plain shadow. Not on the material: pushed by the fog manager every " +
             "frame, whether or not Override Look is on.")]
    public Gradient shadowGradient = LevelSelectShadowGradients.Black();

    // Whether the Shadow Gradient has been set at all. Off on a map saved before there were
    // Shadow Gradients, which then gets the plain black one.
    [HideInInspector] public bool shadowGradientSet;

    [Header("Light")]
    [Tooltip("What the fog turns into out in the Level Select Light's light: each pixel's " +
             "brightness is looked up along the gradient — dark tones at its left, light at its " +
             "right — and takes that colour, in full wherever the light falls. Black to white " +
             "leaves a grey fog as it is. Not on the material: pushed by the fog manager every " +
             "frame, whether or not Override Look is on.")]
    public Gradient lightGradient = LevelSelectShadowGradients.BlackToWhite();

    // Whether the Light Gradient has been set at all. Off on a map saved before the fog had one,
    // which then gets black to white — the fog as it was.
    [HideInInspector] public bool lightGradientSet;

    /// <summary>A map saved before Shadow Gradients takes the plain black one — the plain shadow
    /// it always had — and one saved before Light Gradients takes black to white.</summary>
    public void EnsureShadowGradient()
    {
        if (!shadowGradientSet || shadowGradient == null)
        {
            shadowGradient    = LevelSelectShadowGradients.Black();
            shadowGradientSet = true;
        }
        if (!lightGradientSet || lightGradient == null)
        {
            lightGradient    = LevelSelectShadowGradients.BlackToWhite();
            lightGradientSet = true;
        }
    }

    /// <summary>
    /// The reverse of ApplyLook: read every Look value OFF the material and into this map.
    ///
    /// For when the material is ahead of the map — which is what happens after an evening of
    /// tuning the material directly, since that used to be the only live surface. One press makes
    /// the map agree with what is on screen instead of overwriting it on the next load.
    /// </summary>
    public void PullFromMaterial()
    {
        if (fogMaterial == null) return;

        threshold           = fogMaterial.GetFloat("_Threshold");
        edgeSoftness        = fogMaterial.GetFloat("_EdgeSoftness");
        undulationAmount    = fogMaterial.GetFloat("_UndulationAmount");
        undulationScale     = fogMaterial.GetFloat("_UndulationScale");
        lipWidth            = fogMaterial.GetFloat("_LipWidth");
        lipLighting         = fogMaterial.GetFloat("_LipLight");
        lipCurvature        = fogMaterial.GetFloat("_Curvature");
        heightScale         = fogMaterial.GetFloat("_HeightScale");
        ambient             = fogMaterial.GetFloat("_Ambient");
        interiorFill        = fogMaterial.GetFloat("_Opacity");
        transparencyFalloff = fogMaterial.GetFloat("_Transparency");
        grainAmount         = fogMaterial.GetFloat("_GrainAmount");
        grainScale          = fogMaterial.GetFloat("_GrainScale");
        edgeShadowWidth     = fogMaterial.GetFloat("_EdgeShadowWidth");
        edgeShadowStrength  = fogMaterial.GetFloat("_EdgeShadowStrength");
        fogColour           = fogMaterial.GetColor("_FogColor");
        litColour           = fogMaterial.GetColor("_LightColor");
        if (fogMaterial.HasProperty("_GrainColor"))
            grainColour     = fogMaterial.GetColor("_GrainColor");
    }

    public void ApplyLook()
    {
        if (!overrideLook || fogMaterial == null) return;

        fogMaterial.SetFloat("_Threshold", threshold);
        fogMaterial.SetFloat("_EdgeSoftness", edgeSoftness);
        fogMaterial.SetFloat("_UndulationAmount", undulationAmount);
        fogMaterial.SetFloat("_UndulationScale", undulationScale);
        fogMaterial.SetFloat("_LipWidth", lipWidth);
        fogMaterial.SetFloat("_LipLight", lipLighting);
        fogMaterial.SetFloat("_Curvature", lipCurvature);
        fogMaterial.SetFloat("_HeightScale", heightScale);
        fogMaterial.SetFloat("_Ambient", ambient);
        fogMaterial.SetFloat("_Opacity", interiorFill);
        fogMaterial.SetFloat("_Transparency", transparencyFalloff);
        fogMaterial.SetFloat("_GrainAmount", grainAmount);
        fogMaterial.SetFloat("_GrainScale", grainScale);
        fogMaterial.SetFloat("_EdgeShadowWidth", edgeShadowWidth);
        fogMaterial.SetFloat("_EdgeShadowStrength", edgeShadowStrength);
        fogMaterial.SetColor("_FogColor", fogColour);
        fogMaterial.SetColor("_LightColor", litColour);
        fogMaterial.SetColor("_GrainColor", grainColour);
    }

    void OnValidate()
    {
        // No conversion here any anymore. There used to be one for the world-units-to-fraction
        // move; it divided anything above 1 by the tile, which would now silently shrink every
        // legitimate world-unit size the moment the asset was touched.
        if (blobScaleMax < blobScaleMin) blobScaleMax = blobScaleMin;

        // Wind and fog scale live on the manager once a level is running, so an edit here has to
        // be pushed or it would appear to do nothing during play. Ignored unless this is the map
        // actually on the water.
        FogFieldManager.SyncFromMap(this);

    }
}
