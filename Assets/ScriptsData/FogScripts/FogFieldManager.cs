using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Rendering;
using System.Collections.Generic;
using Unity.Profiling;

/// <summary>
/// Runs the whole fog field: fills the masses a level's FogMap allocates, moves their
/// BaseDots, paints them onto the grid, blurs it, and hands the result to the fog sheet.
///
/// THE FOG MAP IS THE ONLY AUTHORITY ON WHERE FOG IS. There is no scatter, no spawning around
/// the boat or the lamps, and no fallback of any kind: no map means no fog. Rocks, the boat and
/// lit street lights only ever PUSH fog away; nothing gathers it. Anything that put fog on the
/// water without a designer placing it has been removed, and should not come back without being
/// asked for.
///
/// Built on the same bones as RockRingManager and InstancedLightManager — statics cleared at
/// play start regardless of the domain-reload setting, a lazy self-creating instance so no scene
/// setup is needed, and globals re-pushed every frame so a shader reimport self-heals.
///
/// THE PAINTED TEXTURE COVERS THE ARENA AND DOES NOT MOVE. Only the MASK is boat-centred — it
/// fades masses by their distance from you, which is boat-centred without anything having to
/// travel. Making the texture follow the boat as well was a design mistake: a moving window is
/// what forced texel snapping and history reprojection, and when the previous frame was blended
/// back at the same UV it dragged the fog along with the boat. A window that never moves has none
/// of those problems to solve.
///
/// IT IS NOT SCREEN RESOLUTION. Cost is flat in screen size and in how many masses exist; it
/// scales only with the arena, so a much larger arena wants a higher resolution to hold detail.
///
/// Two textures, not one, and deliberately at different resolutions:
///
///   _FogField  (derived from detail) R = density, makes the outline
///                                  G = blob id premultiplied by density, recovered as G/R, so
///                                      undulation and grain can be sampled in the blob's own
///                                      space rather than in world space where the wobble would
///                                      appear to crawl across a blob as it drifted past
///
///   _FogHeight (double the grid)    R = sphere-cap height, makes the shading
///
/// The height map wants roughly double the grid's resolution. Normals amplify whatever roughness
/// is in their source, so sharing one texture would give facetted shading at whatever resolution
/// the outline happened to need.
/// </summary>
[ExecuteAlways]
[DefaultExecutionOrder(50)]
public class FogFieldManager : MonoBehaviour
{
    // ── Field ────────────────────────────────────────────────────────────────
    [Header("Field")]
    // Coverage is the ARENA, because the texture covers the arena and stays put. Cull is still a
    // consequence of the mask: a mass must survive past where it stops drawing or it vanishes
    // part-way through fading.
    [Tooltip("Arena width in world units. Taken from the level's ArenaProfile when there is one, " +
             "so this is the fallback for a scene without a level — the Fog Studio scene.")]
    [SerializeField] float arenaWidth = 40f;


    // ── Cull ─────────────────────────────────────────────────────────────────
    // How many obstacles the fog pays for. Seeded from the map, like everything else here.
    [Header("Optimisation")]
    [Tooltip("How far from the boat an obstacle's centre may be and still count at all.")]
    [SerializeField] float obstacleRange = 18.8f;

    [Tooltip("The most obstacles that push fog each frame, nearest first.")]
    [Range(1, 256)] [SerializeField] int repelLimit = 64;

    [Tooltip("The most obstacles the mask cuts each frame, nearest first.")]
    [Range(0, FOG_OBSTACLE_SLOTS)] [SerializeField] int maskLimit = FOG_OBSTACLE_SLOTS;

    [Tooltip("How far below the fog plane a repel point may sit and still count.")]
    [Min(0f)] [SerializeField] float heightWindowBelow = 100f;

    [Tooltip("How far above the fog plane a repel point may sit and still count.")]
    [Min(0f)] [SerializeField] float heightWindowAbove = 100f;

    // HOW MUCH WATER IS SIMULATED, and the only thing that decides it.
    [Header("Cull")]
    [Tooltip("Where masses are BORN, in world units. That is all it does.")]
    [SerializeField] float spawnRadius = 4.2f;

    [Tooltip("Where masses are DELETED, in world units. That is all it does.")]
    [SerializeField] float cullRadius = 4.7f;

    // ── Boat mask ────────────────────────────────────────────────────────────
    // A MATERIAL PROPERTY AND NOTHING ELSE. It is pushed to the shader as a global and read by
    // nothing on this side — not the cull, not the texture, not where masses are born. Every time
    // it has been allowed to infer something, that inference has been the bug.
    [Tooltip("Overall opacity of the whole fog sheet. Seeded from the map on level load, live " +
             "from then on.")]
    [Range(0f, 1f)] [SerializeField] float fogOpacity = 1f;

    [Tooltip("Thins the fog in a soft circle round the boat on screen while a sheet stands between " +
             "the camera and the boat. Seeded from the map on level load, live from then on.")]
    [SerializeField] bool screenCircleOcclusion = true;

    /// <summary>Whether fog sheets fade in the Screen Circle when they block the view of the boat.</summary>
    public static bool ScreenCircleOcclusion => _instance != null && _instance.screenCircleOcclusion;

    [Tooltip("The fog's Screen Circle radius with the camera zoomed all the way out, as a share of " +
             "the screen's height. Seeded from the map.")]
    [Range(0f, 1f)] [SerializeField] float screenCircleRadiusMin = 0.2f;

    [Tooltip("The fog's Screen Circle radius with the camera zoomed all the way in. In between it " +
             "follows the camera's distance. Seeded from the map.")]
    [Range(0f, 1f)] [SerializeField] float screenCircleRadiusMax = 0.2f;

    // Where the boat camera sits between its Min Distance (0) and Max Distance (1), reported by
    // the camera every frame. 1 (Min Radius) until a camera says otherwise.
    float _cameraZoomOut = 1f;

    /// <summary>
    /// The boat camera's distance from the boat and the limits its zoom works between. Closest
    /// (or closer, like the low-angle zoom) gives the fog's Screen Circle its Max Radius, furthest
    /// its Min Radius.
    /// </summary>
    public static void SetCameraDistance(float distance, float closest, float furthest)
    {
        if (_instance == null) return;
        _instance._cameraZoomOut = furthest > closest ? Mathf.InverseLerp(closest, furthest, distance) : 1f;
    }

    /// <summary>The fog's Screen Circle radius right now, as a share of the screen's height.</summary>
    public static float ScreenCircleRadius => _instance == null ? 0.2f
        : Mathf.Lerp(_instance.screenCircleRadiusMax, _instance.screenCircleRadiusMin, _instance._cameraZoomOut);

    [Header("Boat Mask")]
    [Tooltip("How far from the boat fog is DRAWN, in world units. A fade on the material. It has " +
             "no effect on the simulation whatsoever — set it beyond the cull radius and you " +
             "simply see all the fog there is, with clear water past it.")]
    [SerializeField] float maskRadius = 3.14f;

    [Tooltip("How much of the mask is fade rather than hard edge, as a fraction of the radius.")]
    [Range(0f, 1f)] [SerializeField] float maskFeather = 0.75f;

    // No map means no fog, so there is no mask to speak of. Returning a made-up radius invented a
    // number that appeared nowhere in any asset and showed up in the designer as if it were real.
    float MaskRadius => fogMap != null ? maskRadius : 0f;

    /// <summary>
    /// The cull margin a map runs at. Exposed so the designer can draw the cull ring from the map
    /// it is editing rather than from whatever manager happens to be in the open scene.
    /// </summary>
    public static float CullMarginOf(FogMap map) => 1f;   // extent is authored now, not derived

    // How much wider than the cull circle the painted window is. Fog is CLIPPED at the window
    // edge rather than faded, so the window has to finish beyond the last place a mass can exist
    // or that clip becomes a straight line across the water. Masses are already fully melted out
    // by the time they reach cull, so this only has to cover their reach.
    const float FIELD_MARGIN = 1.45f;

    /// <summary>
    /// World units the painted texture spans. THE FOG'S OWN EXTENT, NOT THE ARENA.
    ///
    /// This was briefly the arena width, and that was the mistake behind the invisible fog. The
    /// simulation only ever keeps masses within cull of the boat, so an arena-wide texture spent
    /// its resolution on empty water: at 40 units across a 512 grid, one texel is 0.078 units
    /// while a BaseDot is 0.005 to 0.13. Most dots came out smaller than a single texel, missed
    /// every pixel centre, and rasterised to nothing at all.
    ///
    /// Sizing the window to the fog instead puts a texel back at roughly 0.017 units, so the
    /// smallest dots are several texels across and actually paint.
    /// </summary>
    float coverage => Mathf.Max(cullRadius * 2f * FIELD_MARGIN, 0.01f);

    /// <summary>
    /// How wide the fog SHEET is: the arena. The sheet is geometry the boat moves over, and
    /// moving it is what broke movement sync, so it is static and covers everything. The painted
    /// window inside it is a separate, much smaller thing that does follow the boat.
    /// </summary>
    public float SheetSize => Mathf.Max(arenaWidth, 0.01f);

    /// <summary>Distance at which a mass is retired and its slot freed. Derived from the mask.</summary>
    /// <summary>The map on the water, so a tool can tell whether the one it edits is deployed.</summary>
    public FogMap ActiveMap => fogMap;

    /// <summary>How wide the painted window is. Not the sheet size — see SheetSize.</summary>
    public float Coverage => coverage;

    /// <summary>Where the painted window is centred. The boat, snapped to whole texels.</summary>
    public Vector2 FieldCentre => _fieldCentre;

    /// <summary>What the mask and cull measure from.</summary>
    public Vector2 BoatCentre => _boatCentre;


    // ── Detail ───────────────────────────────────────────────────────────────
    // RESOLUTION IS DERIVED, NOT AUTHORED, AND THIS IS A BUG FIX.
    //
    // The painted window is sized from the mask (mask -> cull -> coverage). With an absolute pixel
    // count, widening the mask spread those same pixels over more water, so every texel got bigger
    // in world terms. The blur is measured in texels and BaseDots are measured in world units, so
    // the fog itself visibly changed: blurrier, and at the extreme dots fell under a texel and
    // stopped painting at all. Mask Radius is meant to say how much water is simulated, not how
    // the fog looks — the two were tangled through the texture size.
    //
    // Holding world-units-per-texel fixed and deriving the pixel count breaks that link. Widening
    // the mask now allocates a bigger texture at the same fineness, and the fog is identical.
    [Tooltip("How fine the fog is, in WORLD UNITS PER PIXEL. Lower is crisper and costs more. " +
             "Resolution follows from this and the mask, so widening the mask no longer changes " +
             "how the fog looks.")]
    [Range(0.005f, 0.3f)] [SerializeField] float unitsPerTexel = 0.053f;

    [Tooltip("Ceiling on the derived resolution, in pixels across.")]
    [SerializeField] int maxGridResolution = 1024;

    /// <summary>Pixels across the painted field, from the detail figure and how much water it covers.</summary>
    // NOT rounded to a power of two. Rounding made the texel size jump by up to 2x as the cull
    // radius crossed a threshold, and since the blur used to be measured in texels, nudging cull
    // visibly resized every blob. Render textures have no power-of-two requirement; taking the
    // exact count means units-per-texel is what you authored at any cull radius.
    int GridResolution => Mathf.Clamp(
        Mathf.CeilToInt(coverage / Mathf.Max(unitsPerTexel, 0.001f)),
        32, Mathf.Clamp(maxGridResolution, 32, 2048));

    /// <summary>
    /// The height map, at double the grid. Normals amplify whatever roughness is in their source,
    /// so a coarse height map gives facetted shading even when the outline is perfect.
    /// </summary>
    int HeightResolution => heightMapQuality switch
    {
        FogHeightQuality.Low    => Mathf.Clamp(GridResolution / 2, 32, 4096),
        FogHeightQuality.Medium => Mathf.Clamp(GridResolution,     32, 4096),
        _                       => Mathf.Clamp(GridResolution * 2, 32, 4096),
    };

    [Tooltip("How detailed the height map the lighting normals come from is. Lower is cheaper; " +
             "Off skips its paint and both blurs and the sheet lights as if flat. The map " +
             "overwrites this on load.")]
    [SerializeField] FogHeightQuality heightMapQuality = FogHeightQuality.High;

    bool HeightMapOn => heightMapQuality != FogHeightQuality.Off;

    [Tooltip("Frame-to-frame stickiness. High and the fog is thick and sluggish; low and it is " +
             "wispy and quick. Also does part of the smoothing, so a high value buys back blur.")]
    [Range(0f, 0.98f)] [SerializeField] float heaviness = 0.88f;

    [Tooltip("Blur width in pixels. Wider fuses separate dots harder and rounds the outline off.")]
    [Range(0.002f, 1f)] [SerializeField] float blurRadius = 0.09f;

    [Tooltip("Blur width for the height map, in its own pixels. This one is not optional: an " +
             "unblurred union of domes shows every single BaseDot as a bump, and a limb comes out " +
             "looking like a corrugated sausage no matter how clean its outline is.")]
    [Range(0.002f, 2f)] [SerializeField] float heightBlurRadius = 0.2f;

    // ── Population ───────────────────────────────────────────────────────────
    [Header("Population")]
    [Tooltip("Off means no new masses form. Existing ones dissolve rather than blinking away. " +
             "GridData.fogEnabled is the authority at runtime and overwrites this on level load; " +
             "the value here is only what a scene with no level loaded runs at, such as the " +
             "Fog Studio scene.")]
    [SerializeField] bool fogEnabled = true;

    // ── Population ───────────────────────────────────────────────────────────
    // The live copy, same arrangement as wind, fog scale and the mask.
    //
    // Count and spacing between them ARE the density: how many masses, and how close they may
    // get. There is no third dial, and no stored arrangement behind them any more — positions are
    // thrown as masses are needed rather than looked up in a lattice.
    [Header("Population")]
    [Tooltip("How many masses to keep alive around the boat. Seeded from the map on level load " +
             "and live from then on. Capped by Blob Budget, which is the performance ceiling.")]
    [Range(1, 80)] [SerializeField] int blobCount = 12;

    [Tooltip("Closest two masses may be born to each other, IN WORLD UNITS — measured between " +
             "the masses themselves, not between points on a lattice. Widen it past what the " +
             "water can hold and the count quietly falls short.")]
    [Range(0.05f, 8f)] [SerializeField] float spacing = 1f;

    // The fog zone whose sheet is the plane this frame, and the sheet it was found for, so the
    // parent lookup only runs when the plane changes.
    FogSheetMesh _countPlane;
    FogZone      _countZone;

    /// <summary>
    /// The Blob Count the fog is keeping right now: the zone's own while the boat is under a fog
    /// zone sheet that sets one, otherwise the Fog Map's.
    /// </summary>
    int ActiveBlobCount
    {
        get
        {
            int zone = ZoneCount();
            return zone > 0 ? zone : blobCount;
        }
    }

    int ZoneCount()
    {
        if (!_hasPlane || _plane == null) return 0;
        if (_countPlane != _plane)
        {
            _countPlane = _plane;
            _countZone  = _plane.GetComponentInParent<FogZone>();
        }
        return _countZone != null ? _countZone.BlobCount : 0;
    }

    /// <summary>
    /// The fog zone's Blob Count in charge of the fog this frame, or 0 when the Fog Map's is — for
    /// the Fog Map window to say its own count is being overridden.
    /// </summary>
    public static int ZoneBlobCount => _instance != null ? _instance.ZoneCount() : 0;


    // No melt controls. A mass is born beyond the mask, where it paints nothing, and the mask
    // FEATHER is the whole of its appearance and disappearance. Nothing needs to fade itself in
    // when the thing that decides visibility is already a gradient.




    // ── Settings ─────────────────────────────────────────────────────────────
    [Header("Fog Map")]
    [Tooltip("Where masses sit, and the only thing that decides it. Taken from the level's " +
             "GridData at runtime, so this is the starting value and what the Fog Studio scene " +
             "uses. Null means NO FOG — there is no fallback.")]
    [SerializeField] FogMap fogMap;

    // ── Wind ─────────────────────────────────────────────────────────────────
    // The live copy. The map authors the starting values and hands them over on level load; after
    // that these are what the fog actually reads, so they can be dragged mid-flight. Editing the
    // MAP while playing pushes into these too, through FogMap.OnValidate — so either end works
    // and neither silently loses to the other.
    [Header("Wind")]
    [Tooltip("Which way the fog travels, in degrees. Seeded from the map on level load and live " +
             "from then on. Wind is the only motion fog has now: it carries each mass bodily and " +
             "creeps the whole tiled arrangement along with it, so the pattern travels rather " +
             "than emptying out behind itself.")]
    [Range(0f, 360f)] [SerializeField] float windAngle = 20f;

    [Tooltip("How fast, in world units a second. Small numbers go a long way at this world scale.")]
    [SerializeField] float windSpeed = 0.4f;

    /// <summary>Which way and how fast fog travels. The live value, not the map's.</summary>
    public Vector2 WindVector
    {
        get
        {
            float r = windAngle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(r), Mathf.Sin(r)) * windSpeed;
        }
    }

    // ── Fog scale ────────────────────────────────────────────────────────────
    // The live copy, same arrangement as the wind above: the map authors the starting values, and
    // from level load these are what the fog reads.
    //
    // Still a FRACTION OF THE TILE rather than world units, because tile size is the collective
    // scale — keeping these relative means Tile Size resizes the whole pattern proportionally
    // instead of spreading masses apart while leaving them the same size. Tile size itself stays
    // on the map: it decides where masses are placed, not just how big they are, so moving it
    // live would relay the arrangement rather than resize it.
    [Header("Fog Scale")]
    [Tooltip("Shortest spine a mass is grown at, in world units. Seeded from the map on level " +
             "load and live from then on.")]
    [Range(0.05f, 20f)] [SerializeField] float blobScaleMin = 1.2f;

    [Tooltip("Longest spine a mass is grown at, in world units.")]
    [Range(0.05f, 20f)] [SerializeField] float blobScaleMax = 2f;

    /// <summary>
    /// Spine length in world units, low to high. Straight through: these ARE world units now.
    /// They used to be fractions of a tile size, which existed because an arrangement repeated
    /// across one. Nothing repeats any more, so a mass is simply the size it is.
    /// </summary>
    public Vector2 WorldBlobScale =>
        new Vector2(Mathf.Min(blobScaleMin, blobScaleMax), Mathf.Max(blobScaleMin, blobScaleMax));

    /// <summary>
    /// Copy a map's authored starting values into the live ones. Called when a map arrives, and
    /// again from the map's own OnValidate so editing it during play reaches the fog immediately.
    ///
    /// Only ever applies to the map actually on the water — editing some other asset in the
    /// project should not reach into a running level.
    /// </summary>
    public static void SyncFromMap(FogMap from)
    {
        if (_instance == null || from == null) return;
        if (_instance.fogMap != from) return;

        _instance.obstacleRange = from.obstacleRange;
        _instance.repelLimit    = from.repelLimit;
        _instance.maskLimit     = from.maskLimit;
        _instance.heightWindowBelow = from.heightWindowBelow;
        _instance.heightWindowAbove = from.heightWindowAbove;

        _instance.windAngle = from.windAngle;
        _instance.windSpeed = from.windSpeed;

        _instance.blobScaleMin = from.blobScaleMin;
        _instance.blobScaleMax = from.blobScaleMax;

        _instance.fogOpacity  = from.fogOpacity;
        _instance.screenCircleOcclusion = from.screenCircleOcclusion;
        _instance.screenCircleRadiusMin = from.screenCircleRadiusMin;
        _instance.screenCircleRadiusMax = from.screenCircleRadiusMax;
        _instance.maskRadius  = from.maskRadius;
        _instance.maskFeather = from.maskFeather;

        _instance.blobCount = from.blobCount;
        _instance.spacing   = from.spacing;

        _instance.unitsPerTexel     = from.unitsPerTexel;
        _instance.maxGridResolution = from.maxGridResolution;
        _instance.heightMapQuality  = from.heightMapQuality;
        _instance.heaviness        = from.heaviness;
        _instance.blurRadius       = from.blurRadius;
        _instance.heightBlurRadius = from.heightBlurRadius;
        _instance.spawnRadius = from.spawnRadius;
        _instance.cullRadius  = from.cullRadius;

        _instance.settings.RepelStrength = from.globalRepelStrength;

        _instance.adoptRocks         = from.rocksRepel;
        _instance.rockRepelRadius    = from.rockRepelRadius;
        _instance.rockRepelStrength  = from.rockRepelStrength;
        _instance.rockMaskRadius     = from.rockMaskRadius;
        _instance.rockMaskFeather    = from.rockMaskFeather;
        _instance.rockRescanInterval = from.rockRescanInterval;

        _instance.lampClearFraction = from.lampClearFraction;
        _instance.lampRepelRadius   = from.lampRepelRadius;
        _instance.lampRepelStrength = from.lampRepelStrength;
        _instance.lampMaskRadius    = from.lampMaskRadius;
        _instance.lampMaskFeather   = from.lampMaskFeather;

        _instance.runsRepel        = from.runsRepel;
        _instance.naturalRunsRepel = from.naturalRunsRepel;
        _instance.runChainSpacing  = from.runChainSpacing;
        _instance.runRepelRadius   = from.runRepelRadius;
        _instance.runRepelStrength = from.runRepelStrength;
        _instance.runMaskRadius    = from.runMaskRadius;
        _instance.runMaskFeather   = from.runMaskFeather;

        _instance.poolsRepel        = from.poolsRepel;
        _instance.poolRepelRadius   = from.poolRepelRadius;
        _instance.poolRepelStrength = from.poolRepelStrength;
        _instance.poolMaskRadius    = from.poolMaskRadius;
        _instance.poolMaskFeather   = from.poolMaskFeather;

        _instance.arenasRepel        = from.arenasRepel;
        _instance.arenaRepelRadius   = from.arenaRepelRadius;
        _instance.arenaRepelStrength = from.arenaRepelStrength;
        _instance.arenaMaskRadius    = from.arenaMaskRadius;
        _instance.arenaMaskFeather   = from.arenaMaskFeather;
    }

    [Header("Weather")]
    [SerializeField] FogFieldSettings settings = FogFieldSettings.Default;

    // ── References ───────────────────────────────────────────────────────────
    [Header("References")]
    [Tooltip("Paints BaseDots into the grid. Assign FogPaint.")]
    [SerializeField] Material paintMaterial;

    [Tooltip("Blurs the grid and blends it with last frame. Assign FogBlur.")]
    [SerializeField] Material blurMaterial;

    [Tooltip("Where the field centres. Falls back to _BoatWorldCenter, which every other " +
             "boat-centred effect already agrees with.")]
    [SerializeField] Transform boat;

    [Header("Boat Light")]
    [Tooltip("The boat as one more instanced light point on the fog, lighting its rim and body " +
             "like a street light (same intensity and falloff, from InstancedLightManager). " +
             "Fog only — the object graphs already light from the boat on their own. 0 turns it " +
             "off. For reference, BoatLightController's light pool is 6.55.")]
    [Min(0f)] [SerializeField] float boatLightRadius = 6.55f;

    [Header("Rocks")]
    [Tooltip("Adopt anything already throwing rock rings, so a level's spikes push fog without " +
             "being touched. Also switches level select spikes. Copied from the Fog Map's Rocks " +
             "Repel whenever a map is applied.")]
    [SerializeField] bool adoptRocks = true;

    [Tooltip("Clear water the SKELETON is pushed out of, beyond a rock's own waterline radius.")]
    [FormerlySerializedAs("rockClearRadius")] [SerializeField] float rockRepelRadius = 0.7f;

    [Tooltip("How hard rocks push. Above 1 makes up for a low global multiplier.")]
    [FormerlySerializedAs("rockStrength")] [Range(0f, 4f)] [SerializeField] float rockRepelStrength = 1f;

    [Tooltip("Clear water the MASK cuts, beyond a rock's own radius. The hard edge.")]
    [SerializeField] float rockMaskRadius = 0.7f;

    [Tooltip("How soft that cut is, in world units.")]
    [SerializeField] float rockMaskFeather = 0.15f;

    [Tooltip("Seconds between rescans for rocks.")]
    [SerializeField] float rockRescanInterval = 2f;

    // Read by SpikeFogRepeller, so a level select spike pushes fog with the same numbers as a
    // rock adopted in a level.
    public static bool  AdoptRocks        => _instance != null && _instance.adoptRocks;
    public static float RockRepelRadius   => _instance != null ? _instance.rockRepelRadius   : 0.7f;
    public static float RockRepelStrength => _instance != null ? _instance.rockRepelStrength : 1f;
    public static float RockMaskRadius    => _instance != null ? _instance.rockMaskRadius    : 0.7f;
    public static float RockMaskFeather   => _instance != null ? _instance.rockMaskFeather   : 0.15f;

    [Header("Street Lights")]
    [Tooltip("Fraction of a lamp's light radius that fog is held out of.")]
    [Range(0.05f, 0.8f)] [SerializeField] float lampClearFraction = 0.35f;

    [Tooltip("Clear water the skeleton is pushed out of, on top of that fraction.")]
    [FormerlySerializedAs("lampClearRadius")] [SerializeField] float lampRepelRadius = 0.34f;

    [Tooltip("How hard a lit lamp pushes. Above 1 is allowed.")]
    [FormerlySerializedAs("lampStrength")] [Range(0f, 4f)] [SerializeField] float lampRepelStrength = 1f;

    [Tooltip("Clear water the mask cuts, on top of the light fraction.")]
    [SerializeField] float lampMaskRadius = 0.34f;

    [Tooltip("How soft that cut is, in world units.")]
    [SerializeField] float lampMaskFeather = 0.2f;

    // Read by StreetLightController, which owns no fog numbers of its own.
    public static float LampClearFraction => _instance != null ? _instance.lampClearFraction : 0.35f;
    public static float LampClearRadius   => _instance != null ? _instance.lampRepelRadius   : 0.34f;
    public static float LampStrength      => _instance != null ? _instance.lampRepelStrength : 1f;
    public static float LampMaskRadius    => _instance != null ? _instance.lampMaskRadius     : 0.34f;
    public static float LampMaskFeather   => _instance != null ? _instance.lampMaskFeather    : 0.2f;

    [Header("River Runs")]
    [Tooltip("Whether the elevated river runs push fog about at all.")]
    [SerializeField] bool runsRepel = true;

    [Tooltip("Whether Landscape Natural River Runs, and the pools on them, repel too. Off leaves " +
             "them out of the fog.")]
    [SerializeField] bool naturalRunsRepel = true;

    [Tooltip("How far apart the circles are strung along a run, in world units. The amount on " +
             "a chain, and the whole budget control — every circle is one obstacle slot.")]
    [Range(0.5f, 20f)] [SerializeField] float runChainSpacing = 2.04f;

    [Tooltip("Radius of each circle on the chain.")]
    [SerializeField] float runRepelRadius = 2.91f;

    [Tooltip("How hard a run pushes. The mask holds the edge; above 1 is full push.")]
    [Range(0f, 4f)] [SerializeField] float runRepelStrength = 4f;

    [Tooltip("Clear air the mask cuts, beyond each circle.")]
    [SerializeField] float runMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units.")]
    [SerializeField] float runMaskFeather = 0.6f;

    // Read by RiverRunFogRepellers, which owns no fog numbers of its own — same deal as the
    // lamps above. Spacing is read every rescan so restringing a chain is a slider drag.
    public static bool  RunsRepel        => _instance != null && _instance.runsRepel;
    public static bool  NaturalRunsRepel => _instance == null || _instance.naturalRunsRepel;
    public static float RunChainSpacing  => _instance != null ? _instance.runChainSpacing  : 2.04f;
    public static float RunRepelRadius   => _instance != null ? _instance.runRepelRadius   : 2.91f;
    public static float RunRepelStrength => _instance != null ? _instance.runRepelStrength : 4f;
    public static float RunMaskRadius    => _instance != null ? _instance.runMaskRadius    : 0.5f;
    public static float RunMaskFeather   => _instance != null ? _instance.runMaskFeather   : 0.6f;

    [Header("Pools")]
    [Tooltip("Whether the generated pools push fog about at all.")]
    [SerializeField] bool poolsRepel = true;

    [Tooltip("Clear air the skeleton is pushed out of, beyond the pool's own water radius.")]
    [SerializeField] float poolRepelRadius = 0.5f;

    [Tooltip("How hard a pool pushes. Above 1 is allowed.")]
    [Range(0f, 4f)] [SerializeField] float poolRepelStrength = 4f;

    [Tooltip("Clear air the mask cuts, beyond the pool's own water radius.")]
    [SerializeField] float poolMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units.")]
    [SerializeField] float poolMaskFeather = 0.6f;

    // Read by RiverPoolFogRepeller, which owns no fog numbers of its own.
    public static bool  PoolsRepel        => _instance != null && _instance.poolsRepel;
    public static float PoolRepelRadius   => _instance != null ? _instance.poolRepelRadius   : 0.5f;
    public static float PoolRepelStrength => _instance != null ? _instance.poolRepelStrength : 4f;
    public static float PoolMaskRadius    => _instance != null ? _instance.poolMaskRadius    : 0.5f;
    public static float PoolMaskFeather   => _instance != null ? _instance.poolMaskFeather   : 0.6f;

    [Header("Arenas")]
    [Tooltip("Whether the level select arenas push fog about at all.")]
    [SerializeField] bool arenasRepel = true;

    [Tooltip("Clear air the skeleton is pushed out of, beyond the arena wall's outer face.")]
    [SerializeField] float arenaRepelRadius = 0.5f;

    [Tooltip("How hard an arena pushes. Above 1 is allowed.")]
    [Range(0f, 4f)] [SerializeField] float arenaRepelStrength = 4f;

    [Tooltip("Clear air the mask cuts, beyond the arena wall's outer face.")]
    [SerializeField] float arenaMaskRadius = 0.5f;

    [Tooltip("How soft that cut is, in world units.")]
    [SerializeField] float arenaMaskFeather = 0.6f;

    // Read by LevelSelectArenaFogRepeller, which owns no fog numbers of its own.
    public static bool  ArenasRepel        => _instance != null && _instance.arenasRepel;
    public static float ArenaRepelRadius   => _instance != null ? _instance.arenaRepelRadius   : 0.5f;
    public static float ArenaRepelStrength => _instance != null ? _instance.arenaRepelStrength : 4f;
    public static float ArenaMaskRadius    => _instance != null ? _instance.arenaMaskRadius    : 0.5f;
    public static float ArenaMaskFeather   => _instance != null ? _instance.arenaMaskFeather   : 0.6f;

    // ── Shader ids ───────────────────────────────────────────────────────────
    static readonly int FieldTexId    = Shader.PropertyToID("_FogField");
    static readonly int HeightTexId   = Shader.PropertyToID("_FogHeight");
    static readonly int OriginId      = Shader.PropertyToID("_FogFieldOrigin");   // xz world min, zw = 1/size
    static readonly int TexelId       = Shader.PropertyToID("_FogFieldTexel");
    static readonly int DotBufferId   = Shader.PropertyToID("_FogDots");
    static readonly int DotCountId    = Shader.PropertyToID("_FogDotCount");
    static readonly int BlurStepId    = Shader.PropertyToID("_FogBlurStep");
    static readonly int HeavinessId   = Shader.PropertyToID("_FogHeaviness");
    static readonly int HistoryShiftId = Shader.PropertyToID("_FogHistoryShift");
    static readonly int MaskRadiusId  = Shader.PropertyToID("_FogMaskRadius");
    static readonly int MaskFeatherId = Shader.PropertyToID("_FogMaskFeather");
    static readonly int OpacityId     = Shader.PropertyToID("_FogOpacity");
    static readonly int ObstaclesId    = Shader.PropertyToID("_FogObstacles");
    static readonly int ObstacleCountId = Shader.PropertyToID("_FogObstacleCount");

    // Must match FOG_OBSTACLE_SLOTS in FogMask.hlsl. A global array locks its size on the first
    // set, so the whole array goes out every frame even when three obstacles are near.
    // A change here only lands after an editor restart, for the same reason.
    public const int FOG_OBSTACLE_SLOTS = 128;
    static readonly Vector4[] _obstacleBuf = new Vector4[FOG_OBSTACLE_SLOTS];

    // The wrap on blob ids. It used to size a centres array the grain was sampled around; the
    // grain is world-space now (see FogGrain.hlsl), so the id only offsets the undulation.
    public const int FOG_BLOB_SLOTS = 64;

    // How far the wind has carried the grain, world XZ. Accumulated here rather than Time * wind in
    // the shader, so a change of wind turns the drift instead of jumping the whole pattern.
    static readonly int GrainDriftId = Shader.PropertyToID("_FogGrainDrift");
    Vector2 _grainDrift;
    static readonly int BoatCentreId  = Shader.PropertyToID("_BoatWorldCenter");
    static readonly int BoatLightId   = Shader.PropertyToID("_FogBoatLight");

    // ── Registration ─────────────────────────────────────────────────────────
    static readonly List<IFogRepeller> _repellers = new List<IFogRepeller>();
    static FogFieldManager _instance;

    public static int RepellerCount => _repellers.Count;
    /// <summary>
    /// The mask, for drawing only — the designer shows the fade the game actually uses rather
    /// than a number typed into the tool separately. Nothing in the simulation reads these.
    /// </summary>
    public float LodRadius  => MaskRadius;
    public float LodFeather => fogMap != null ? maskFeather : 0.75f;

    /// <summary>Where a mass is retired. Authored, and independent of the mask.</summary>
    public float CullRadius => cullRadius;

    public static int BlobCount     { get; private set; }
    public static int DotTotal      { get; private set; }

    /// <summary>
    /// Masses alive but faded to nothing by the LOD this frame. Without this the inspector cannot
    /// tell "the preset lays no dots" from "every mass is outside the mask", which look identical
    /// from a dot count of zero and have completely different fixes.
    /// </summary>
    public static int FadedCount { get; private set; }

    /// <summary>Obstacles close enough to the boat to push fog this frame — every one is tested against every chain point.</summary>
    public static int NearRepellerCount { get; private set; }

    /// <summary>Obstacles that actually pushed fog this frame, after Repel Limit.</summary>
    public static int PushingCount { get; private set; }

    /// <summary>Obstacles the mask actually cut this frame, after Mask Limit.</summary>
    public static int MaskedCount { get; private set; }

    // Timing markers for each part of the frame's fog work. Named "Fog.*" so the Play Test tool
    // picks them up on its own; free when nothing is recording them.
    static readonly ProfilerMarker s_MarkerTextures   = new ProfilerMarker("Fog.EnsureTextures");
    static readonly ProfilerMarker s_MarkerRocks      = new ProfilerMarker("Fog.RescanRocks");
    static readonly ProfilerMarker s_MarkerRepellers  = new ProfilerMarker("Fog.GatherRepellers");
    static readonly ProfilerMarker s_MarkerPopulate   = new ProfilerMarker("Fog.Populate");
    static readonly ProfilerMarker s_MarkerSimulate   = new ProfilerMarker("Fog.SimulateBlobs");
    static readonly ProfilerMarker s_MarkerSnapshot   = new ProfilerMarker("Fog.SimulateBlobs.SnapshotRepellers");
    static readonly ProfilerMarker s_MarkerDeform     = new ProfilerMarker("Fog.SimulateBlobs.DeformAndDots");
    static readonly ProfilerMarker s_MarkerUpload     = new ProfilerMarker("Fog.SimulateBlobs.UploadDots");
    static readonly ProfilerMarker s_MarkerPaint      = new ProfilerMarker("Fog.Paint");
    static readonly ProfilerMarker s_MarkerExecute    = new ProfilerMarker("Fog.Paint.ExecuteCommandBuffer");
    static readonly ProfilerMarker s_MarkerGlobals    = new ProfilerMarker("Fog.PushGlobals");

    // ── Runtime state ────────────────────────────────────────────────────────
    readonly List<FogBlob> _blobs = new List<FogBlob>();
    readonly List<IFogRepeller> _near = new List<IFogRepeller>();
    readonly List<FogRockRepeller> _rocks = new List<FogRockRepeller>();

    // Which arena-map allocations currently hold a live mass, so two never stack on one spot and a
    // slot comes free the moment its mass dissolves.
    float _rockRescanClock;

    // One GPU-side dot. Must match FogDotGPU in FogPaint.hlsl — the two are a matched pair and
    // changing one without the other silently corrupts every dot.
    struct FogDotGPU
    {
        public Vector2 pos;
        public Vector2 axis;
        public float radius;
        public float stretch;
        public float height;
        public float strength;
        public float blobId;
    }
    const int DOT_STRIDE = 9 * 4;

    FogDotGPU[]    _dotCpu;
    GraphicsBuffer _dotGpu;

    RenderTexture _field, _fieldHistory, _scratch, _height, _heightScratch;
    CommandBuffer _cmd;
    // THREE things move together, and keeping them straight is the whole design.
    //
    //   the SHEET      geometry, static, arena-wide. Moving it desynced boat movement, so it
    //                  never moves. This is the one that must stay put.
    //   _fieldCentre   the painted window. Follows the boat, snapped to whole texels, and only a
    //                  few units across — it only has to cover where masses can exist.
    //   _boatCentre    what the mask fades from, what cull measures, and what decides which map
    //                  slots are near enough to fill.
    //
    // Making the SHEET static was right. Making the WINDOW static as well was the error: it cost
    // five times the world size for the same texture and put every BaseDot under a texel.
    Vector2 _fieldCentre;
    Vector2 _fieldCentrePrev;
    Vector2 _boatCentre;

    // Where last frame's fog sits in this frame's UV. The window moves in whole texels, so this
    // offset lands exactly on texel centres and the heaviness blend stays a memory rather than
    // becoming a smear. Not reprojecting this is what made the moving window look broken before.
    Vector2 _historyShift;
    int _nextId;

    // ────────────────────────────────────────────────────────────────────────
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        _repellers.Clear();
        _instance = null;
        BlobCount = 0;
        DotTotal = 0;
    }

    public static void Register(IFogRepeller r)
    {
        if (r == null || _repellers.Contains(r)) return;
        _repellers.Add(r);
        EnsureInstance();
    }

    public static void Unregister(IFogRepeller r) => _repellers.Remove(r);

    /// <summary>
    /// Size the painted field to this level's arena. Called on level load: the texture covers the
    /// arena and never moves, so it has to be told how wide the arena actually is or it falls back
    /// to a guess that is right only for one level.
    /// </summary>
    public static void SetArenaWidth(float width)
    {
        if (_instance == null || width <= 0.01f) return;
        _instance.arenaWidth = width;
    }

    /// <summary>
    /// Say what the field centres on, for a scene where nothing pushes _BoatWorldCenter.
    ///
    /// Inside a level BoatToWaterMaterial pushes that global every frame, so the fallback in
    /// ResolveBoat is enough and nothing has to be wired. The level select world has no such
    /// component on its boat, so without this the field would centre on world zero and paint its
    /// window in a corner of the map — silently, because a window with no boat in it looks
    /// exactly like fog that is switched off.
    /// </summary>
    public static void SetBoat(Transform t)
    {
        if (_instance == null || t == null) return;
        _instance.boat = t;
    }

    /// <summary>
    /// Turn the whole field on or off for this level. Off retires what is out there rather than
    /// deleting it, so a level transition dissolves the last level's fog instead of blinking it
    /// away mid-shot.
    /// </summary>
    public static void SetEnabled(bool on)
    {
        if (_instance == null) return;
        _instance.fogEnabled = on;
        // Dropped outright rather than wound down. With no melt there is nothing to wind down,
        // and this fires on level load behind a transition, so the cut is not seen.
        if (!on)
            for (int i = 0; i < _instance._blobs.Count; i++) _instance._blobs[i].Kill();
    }

    /// <summary>
    /// Hand this level's arena map to the field. Called when a level spawns, the same way the
    /// sonar grid is applied — the map is level geography, so it arrives with the level rather
    /// than with the weather.
    /// </summary>
    public static void ApplyArenaMap(FogMap map)
    {
        if (_instance == null) return;
        _instance._mapHandedOver = true;
        _instance.fogMap = map;
        map?.ApplyLook();

        // The map says how thick this arena's fog starts. After this the manager's own control is
        // free to move, which is the point of having both: authored starting point, live dial.
        SyncFromMap(map);                // the map's wind and scale become the live ones

        // Fill what is already around the boat before the first frame is drawn. Without this the
        // edge-only rule below means a level opens in clear water and stays that way until you
        // have sailed a cull radius, because masses drift far too slowly to arrive on their own.
        _instance._primePending = true;
        // Existing masses were placed under the old map, so they go rather than hang on
        // allocations that no longer exist. Dropped outright: with no melt there is nothing to
        // wind down, and a map swap is a cut, not a transition.
        for (int i = 0; i < _instance._blobs.Count; i++) _instance._blobs[i].Kill();
    }


    static void EnsureInstance()
    {
        if (_instance != null) return;
        _instance = FindAnyObjectByType<FogFieldManager>();
        // Unlike the ring manager this does NOT create itself: it needs two materials assigned,
        // and a self-made one would silently do nothing while looking present in the hierarchy.
    }

    void Awake() => _instance = this;
    void OnEnable() { _instance = this; }

    /// <summary>
    /// Set once something hands a map over, so the fallback below knows whether this scene has an
    /// owner for its fog or is running on its own.
    /// </summary>
    bool _mapHandedOver;

    /// <summary>
    /// Start on the map the scene was deployed with, when nothing has handed one over.
    ///
    /// A level always has an owner for its fog — LevelDataController reads it off the GridData and
    /// calls ApplyArenaMap on load, at execution order 0 against this manager's 50, so by the time
    /// this runs the hand-over has happened and this does nothing. A level select world has one
    /// too, but only while its designer data is wired; wired or not, the rig sitting in the scene
    /// already holds a map and a switch, and pressing Deploy in the designer is what made fog
    /// appear in editor testing. This is that same push, in the build, on load.
    ///
    /// Deliberately NOT a fallback that invents anything: no map or the switch off is still no
    /// fog. It only starts what the scene was authored with.
    /// </summary>
    void Start()
    {
        if (_mapHandedOver) return;
        if (!fogEnabled || fogMap == null) return;

        fogMap.ApplyLook();
        SyncFromMap(fogMap);
        _primePending = true;
    }
    void OnDisable() { ReleaseTextures(); if (_instance == this) _instance = null; }
    void OnDestroy() { ReleaseTextures(); if (_instance == this) _instance = null; }

    // ────────────────────────────────────────────────────────────────────────
    // LateUpdate so the boat, the rocks and the street lights have all finished moving.
    void LateUpdate()
    {
        if (paintMaterial == null || blurMaterial == null) return;

        float dt = Application.isPlaying ? Time.deltaTime : 1f / 60f;
        float time = Application.isPlaying ? Time.time : (float)UnityEditor_Time();

        using (s_MarkerTextures.Auto()) EnsureTextures();
        CentreField();

        using (s_MarkerRocks.Auto())     RescanRocks(dt);
        using (s_MarkerRepellers.Auto()) GatherRepellers();
        NearRepellerCount = _near.Count;
        using (s_MarkerPopulate.Auto())  Populate(dt);
        using (s_MarkerSimulate.Auto())  SimulateBlobs(dt, time);
        _grainDrift += WindVector * dt;
        using (s_MarkerPaint.Auto())     Paint();
        using (s_MarkerGlobals.Auto())   PushGlobals();

        if (_snapFramesLeft > 0) CaptureFrame();

        // Cleared every frame, not only while capturing. They used to accumulate from play start,
        // so the first captured frame reported 437 births — the whole session, read as one frame.
        _bornThisFrame = _diedThisFrame = _throwFailures = 0;
    }

    // ── Diagnostic snapshot ──────────────────────────────────────────────────
    // Three frames of everything that decides what reaches the screen, written to a file. Reading
    // fog by eye is guesswork: a mass can be alive, drifting, and laying dots, and still paint
    // nothing because its dots are smaller than a texel or the mask has already faded it out.
    // Those are different failures with the same appearance, and only the numbers separate them.
    int _snapFramesLeft;
    System.Text.StringBuilder _snap;

    // Counted per frame by Populate, so the report can say whether masses are churning.
    int _bornThisFrame, _diedThisFrame, _throwFailures;

    // ── Distribution report ──────────────────────────────────────────────────
    // Not serialised: this is a readout, and writing it into the scene file would dirty the scene
    // every time the button was pressed.
    [System.NonSerialized] public string DistributionReport = "";

    // The last few birth angles, measured against the inflow direction at the moment of birth.
    // Kept so the report can say whether the bias toward oncoming water is actually landing.
    const int BIRTH_LOG = 48;
    readonly float[] _birthOffsets = new float[BIRTH_LOG];
    int _birthWrite, _birthCount;

    void LogBirthAngle(Vector2 pos)
    {
        Vector2 fromBoat = pos - _boatCentre;
        if (fromBoat.sqrMagnitude < 1e-6f) return;

        Vector2 flow = FlowRelativeToBoat;
        float birth = Mathf.Atan2(fromBoat.y, fromBoat.x) * Mathf.Rad2Deg;

        // Zero means born straight into the oncoming water; 180 means born directly behind.
        float offset = birth;
        if (flow.sqrMagnitude > 1e-6f)
        {
            float incoming = Mathf.Atan2(-flow.y, -flow.x) * Mathf.Rad2Deg;
            offset = Mathf.DeltaAngle(incoming, birth);
        }

        _birthOffsets[_birthWrite] = Mathf.Abs(offset);
        _birthWrite = (_birthWrite + 1) % BIRTH_LOG;
        _birthCount = Mathf.Min(_birthCount + 1, BIRTH_LOG);
    }

    /// <summary>
    /// Where the masses actually are, right now. Distance alone cannot show clustering — every
    /// mass at the same radius reads identically whether they ring you evenly or sit in one heap
    /// — so this reports angle, radial bands, nearest-neighbour spacing and where births land.
    /// </summary>
    public void CaptureDistribution()
    {
        var sb = new System.Text.StringBuilder();

        sb.AppendLine("FOG DISTRIBUTION");
        sb.AppendLine($"masses {_blobs.Count} of {ActiveBlobCount} asked for" +
                      (ZoneCount() > 0 ? " (fog zone's)" : ""));
        sb.AppendLine($"spawn {spawnRadius:0.##}   cull {cullRadius:0.##}   mask {MaskRadius:0.##}");
        sb.AppendLine($"spacing {spacing:0.##} world units");

        Vector2 flow = FlowRelativeToBoat;
        float incomingDeg = flow.sqrMagnitude > 1e-6f
            ? Mathf.Atan2(-flow.y, -flow.x) * Mathf.Rad2Deg : 0f;
        sb.AppendLine($"wind {windAngle:0}deg {windSpeed:0.###} u/s   boat {_boatVelocity.magnitude:0.###} u/s");
        sb.AppendLine(flow.sqrMagnitude > 1e-6f
            ? $"water arrives from {incomingDeg:0}deg at {flow.magnitude:0.###} u/s"
            : "no flow past the boat - births are even all round");
        sb.AppendLine();

        if (_blobs.Count == 0) { sb.AppendLine("no masses alive"); DistributionReport = sb.ToString(); return; }

        // ── per mass ─────────────────────────────────────────────────────────
        sb.AppendLine("  #    dist   angle   nearest   dots");
        float nnMin = float.MaxValue, nnSum = 0f; int nnCount = 0, tooClose = 0;

        for (int i = 0; i < _blobs.Count; i++)
        {
            Vector2 rel = _blobs[i].Centre - _boatCentre;
            float d = rel.magnitude;
            float ang = Mathf.Repeat(Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg, 360f);

            float nn = float.MaxValue;
            for (int j = 0; j < _blobs.Count; j++)
            {
                if (j == i) continue;
                nn = Mathf.Min(nn, (_blobs[j].Centre - _blobs[i].Centre).magnitude);
            }
            if (nn < float.MaxValue)
            {
                nnMin = Mathf.Min(nnMin, nn); nnSum += nn; nnCount++;
                if (nn < spacing - 0.001f) tooClose++;
            }

            sb.AppendLine($"  [{i,2}] {d,6:0.##}  {ang,6:0}  {(nn < float.MaxValue ? nn.ToString("0.##") : "-"),8}  {_blobs[i].DotCount,5}");
        }
        sb.AppendLine();

        // ── radial bands, by area ────────────────────────────────────────────
        // Counts alone mislead: an outer band holds more water than an inner one of the same
        // thickness, so an even field puts MORE masses in the outer bands. Density is the honest
        // number, and a flat density column is what an even distribution looks like.
        sb.AppendLine("radial bands (even distribution = flat density)");
        const int BANDS = 5;
        for (int b = 0; b < BANDS; b++)
        {
            float r0 = cullRadius * b / BANDS, r1 = cullRadius * (b + 1) / BANDS;
            int n = 0;
            for (int i = 0; i < _blobs.Count; i++)
            {
                float d = (_blobs[i].Centre - _boatCentre).magnitude;
                if (d >= r0 && d < r1) n++;
            }
            float area = Mathf.PI * (r1 * r1 - r0 * r0);
            sb.AppendLine($"  {r0,5:0.##} to {r1,5:0.##}  {n,3} masses   density {n / Mathf.Max(area, 0.001f):0.###}");
        }
        sb.AppendLine();

        // ── angular sectors ──────────────────────────────────────────────────
        sb.AppendLine("angular sectors (even distribution = equal counts)");
        const int SECTORS = 8;
        var sec = new int[SECTORS];
        for (int i = 0; i < _blobs.Count; i++)
        {
            Vector2 rel = _blobs[i].Centre - _boatCentre;
            float ang = Mathf.Repeat(Mathf.Atan2(rel.y, rel.x) * Mathf.Rad2Deg, 360f);
            sec[Mathf.Clamp((int)(ang / (360f / SECTORS)), 0, SECTORS - 1)]++;
        }
        for (int s = 0; s < SECTORS; s++)
        {
            float from = s * 360f / SECTORS;
            sb.AppendLine($"  {from,3:0} to {from + 360f / SECTORS,3:0}  {sec[s],3}  {new string('#', Mathf.Min(sec[s], 40))}");
        }
        sb.AppendLine();

        // ── spacing ──────────────────────────────────────────────────────────
        if (nnCount > 0)
        {
            sb.AppendLine($"nearest neighbour: min {nnMin:0.###}  mean {nnSum / nnCount:0.###}  " +
                          $"spacing asks for {spacing:0.###}");
            if (tooClose > 0)
                sb.AppendLine($"  {tooClose} pairs are CLOSER than spacing - they drifted together after birth");
        }
        sb.AppendLine();

        // ── births ───────────────────────────────────────────────────────────
        if (_birthCount > 0)
        {
            float sum = 0f; int front = 0;
            for (int i = 0; i < _birthCount; i++)
            {
                sum += _birthOffsets[i];
                if (_birthOffsets[i] < 90f) front++;
            }
            sb.AppendLine($"last {_birthCount} births: mean {sum / _birthCount:0} deg off the oncoming side");
            sb.AppendLine($"  {front} of {_birthCount} were on the oncoming half " +
                          "(50% means no bias, 100% means all into the flow)");
        }
        else sb.AppendLine("no births recorded yet");

        DistributionReport = sb.ToString();
        Debug.Log("[Fog] Distribution captured - see the field on the component.", this);
    }

    /// <summary>Start a three-frame capture. Called from the inspector button.</summary>
    public void CaptureSnapshot()
    {
        _snap = new System.Text.StringBuilder();
        _snapFramesLeft = 3;

        // Announced on the spot, before anything else can go wrong. The capture itself needs
        // LateUpdate to run three times, and if that is not happening the useful information is
        // precisely that — silence would otherwise look identical to a button that did nothing.
        Debug.Log("[Fog] Snapshot armed - capturing 3 frames.", this);

        if (paintMaterial == null || blurMaterial == null)
        {
            Debug.LogError("[Fog] Snapshot will NOT complete: paintMaterial or blurMaterial is " +
                           "unassigned, so LateUpdate returns before the fog runs at all. Assign " +
                           "FogPaint.mat and FogBlur.mat on this component.", this);
            _snapFramesLeft = 0;
        }

        _snap.AppendLine("FOG SNAPSHOT");
        _snap.AppendLine($"map            {(fogMap != null ? fogMap.name : "NONE - no fog")}");
        _snap.AppendLine($"fogEnabled     {fogEnabled}");
        _snap.AppendLine($"playing        {Application.isPlaying}");
        _snap.AppendLine();

        _snap.AppendLine("-- extent and detail ------------------------------------------");
        _snap.AppendLine($"spawnRadius       {spawnRadius:0.###}   (masses are BORN here)");
        _snap.AppendLine($"cullRadius        {cullRadius:0.###}   (masses are DELETED here)");
        _snap.AppendLine($"maskRadius        {MaskRadius:0.###}   (fog DRAWS inside this)");
        _snap.AppendLine($"maskFeather       {LodFeather:0.###}   -> fade runs {MaskRadius * (1f - LodFeather):0.###} to {MaskRadius:0.###}");
        _snap.AppendLine($"coverage          {coverage:0.###}  world units of painted texture");
        _snap.AppendLine($"gridResolution    {GridResolution} px    -> {coverage / GridResolution:0.#####} u/texel");
        _snap.AppendLine($"unitsPerTexel     {unitsPerTexel:0.#####}  asked for");
        _snap.AppendLine($"heightResolution  {HeightResolution} px");
        _snap.AppendLine($"blur              {blurRadius:0.###} world units (resolution-independent)");
        _snap.AppendLine($"heaviness         {heaviness:0.###}");
        _snap.AppendLine();

        _snap.AppendLine("-- population -------------------------------------------------");
        _snap.AppendLine($"blobCount {blobCount}   zone {ZoneCount()}   (masses kept alive around the boat)");
        _snap.AppendLine($"spacing   {spacing:0.###} world units between masses");
        _snap.AppendLine($"blobScale {WorldBlobScale.x:0.###} to {WorldBlobScale.y:0.###} world units (spine length)");
        _snap.AppendLine($"wind      {windAngle:0}deg at {windSpeed:0.###} u/s");
        _snap.AppendLine($"boatVel   {_boatVelocity.magnitude:0.###} u/s   " +
                         $"flow past boat {FlowRelativeToBoat.magnitude:0.###} u/s   " +
                         $"births biased {(FlowRelativeToBoat.sqrMagnitude > 1e-6f ? "toward the inflow" : "evenly (no flow)")}");
        _snap.AppendLine($"birth band {spawnRadius * BIRTH_BAND:0.##} to {spawnRadius:0.##}");
        var fp = fogMap.properties;
        _snap.AppendLine($"blob: limbification {fp.limbification:0.##}  limbCount {fp.limbCount} -> " +
                         $"{fp.EffectiveLimbCount} effective  limbLength {fp.limbLength:0.##}  " +
                         $"spine {fp.spineThicknessRoot:0.###}/{fp.spineThicknessTip:0.###}  " +
                         $"limb {fp.limbThicknessRoot:0.###}/{fp.limbThicknessTip:0.###}  " +
                         $"stretch {fp.ellipseStretch:0.#}");
        _snap.AppendLine();
        _snap.AppendLine($"repellers near {_near.Count}   rocks adopted {_rocks.Count}" +
                         (_near.Count > 30 ? "   <-- every one of these deforms every dot" : ""));
        _snap.AppendLine();

        // Written now as well as at the end. If the frames never arrive, this file still holds
        // every setting, which is most of what a diagnosis needs.
        WriteSnapshotFile("(header only - frames did not run)");
    }

    static string SnapshotPath => System.IO.Path.Combine(
        System.IO.Directory.GetParent(Application.dataPath).FullName, "FogSnapshot.txt");

    void WriteSnapshotFile(string note)
    {
        try { System.IO.File.WriteAllText(SnapshotPath, _snap.ToString() + note); }
        catch (System.Exception e) { Debug.LogError($"[Fog] Could not write snapshot: {e.Message}"); }
    }

    void CaptureFrame()
    {
        int frame = 4 - _snapFramesLeft;
        float texel = coverage / Mathf.Max(GridResolution, 1);

        _snap.AppendLine($"=== FRAME {frame} ============================================");
        _snap.AppendLine($"boat {_boatCentre.x:0.##},{_boatCentre.y:0.##}   " +
                         $"masses {_blobs.Count}   dots {DotTotal}   " +
                         $"born {_bornThisFrame}  died {_diedThisFrame}  throwFailures {_throwFailures}");

        int visible = 0, faded = 0, skipped = 0;
        float dotMin = float.MaxValue, dotMax = 0f;
        int subTexelDots = 0, totalDots = 0;

        for (int i = 0; i < _blobs.Count; i++)
        {
            var b = _blobs[i];
            float d = (b.Centre - _boatCentre).magnitude;

            // What the MATERIAL will do with it: 1 fully drawn, 0 invisible.
            // Normalise FIRST. Mathf.SmoothStep is not HLSL's smoothstep — it interpolates
            // between its first two arguments by the third, so feeding it a raw world distance
            // returns a distance, not a 0..1 blend. This line reported mask=-2.09 for every mass
            // until it was fixed. The same mistake once inverted the rock rings.
            float inner  = MaskRadius * (1f - LodFeather);
            float span   = Mathf.Max(MaskRadius - inner, 1e-4f);
            float maskAt = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((d - inner) / span));
            if (maskAt > 0.99f) visible++;
            else if (maskAt > 0.001f) faded++;
            else skipped++;

            for (int k = 0; k < b.DotCount; k++)
            {
                float r = b.Dots[k].Radius;
                dotMin = Mathf.Min(dotMin, r); dotMax = Mathf.Max(dotMax, r);
                if (r < texel) subTexelDots++;
                totalDots++;
            }

            _snap.AppendLine($"  [{i,2}] d={d,6:0.##}  scale={b.Scale,5:0.##}  dots={b.DotCount,3}  " +
                             $"mask={maskAt:0.00}  {(b.DotCount == 0 ? "NOT SIMULATED" : "")}");
        }

        _snap.AppendLine($"  fully drawn {visible}   partly faded {faded}   invisible {skipped}");
        if (totalDots > 0)
        {
            _snap.AppendLine($"  dot radius {dotMin:0.####} to {dotMax:0.####} world units " +
                             $"= {dotMin / texel:0.##} to {dotMax / texel:0.##} TEXELS");
            _snap.AppendLine($"  dots under one texel: {subTexelDots} of {totalDots}" +
                             (subTexelDots > 0 ? "   <-- these paint NOTHING" : ""));
        }
        else _snap.AppendLine("  no dots laid at all this frame");
        _snap.AppendLine();

        if (--_snapFramesLeft == 0) WriteSnapshot();
    }

    void WriteSnapshot()
    {
        string path = System.IO.Path.Combine(
            System.IO.Directory.GetParent(Application.dataPath).FullName, "FogSnapshot.txt");
        System.IO.File.WriteAllText(path, _snap.ToString());
        Debug.Log($"[Fog] Snapshot written to {path}\n\n{_snap}");
#if UNITY_EDITOR
        UnityEditor.EditorGUIUtility.systemCopyBuffer = _snap.ToString();
#endif
        _snap = null;
    }

    static double UnityEditor_Time()
    {
#if UNITY_EDITOR
        return UnityEditor.EditorApplication.timeSinceStartup;
#else
        return Time.timeAsDouble;
#endif
    }

    // ────────────────────────────────────────────────────────────────────────
    void EnsureTextures()
    {
        // Clamped into LOCALS, never written back into the serialised fields. Writing back ran
        // every frame, so a typed value was snapped to the nearest power of two and put straight
        // back in the inspector before the field lost focus — which read exactly like the
        // resolution being locked and refusing to take anything you entered.
        int gridPx   = GridResolution;
        int heightPx = HeightResolution;

        if (_field == null || _field.width != gridPx)
        {
            ReleaseTextures();
            _field        = NewRT(gridPx, "FogField");
            _fieldHistory = NewRT(gridPx, "FogFieldHistory");
            _scratch      = NewRT(gridPx, "FogFieldScratch");
        }

        if (!HeightMapOn)
        {
            // Switched off: the two largest textures in the fog are given back, not just left idle.
            ReleaseHeightTextures();
        }
        else if (_height == null || _height.width != heightPx)
        {
            ReleaseHeightTextures();
            _height = NewRT(heightPx, "FogHeight");
            _heightScratch = NewRT(heightPx, "FogHeightScratch");
        }

        _cmd ??= new CommandBuffer { name = "Fog Field" };
    }

    void ReleaseHeightTextures()
    {
        if (_height != null)        { _height.Release();        _height = null; }
        if (_heightScratch != null) { _heightScratch.Release(); _heightScratch = null; }
    }

    static RenderTexture NewRT(int size, string name)
    {
        // Half-float: density sums well past 1 where dots overlap, and clamping that at 1 would
        // flatten exactly the difference the threshold reads.
        var rt = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear)
        {
            name = name,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            useMipMap = false,
            autoGenerateMips = false,
        };
        rt.Create();
        return rt;
    }

    void ReleaseTextures()
    {
        if (_field != null)        { _field.Release();        _field = null; }
        if (_fieldHistory != null) { _fieldHistory.Release(); _fieldHistory = null; }
        if (_scratch != null)      { _scratch.Release();      _scratch = null; }
        ReleaseHeightTextures();
        _dotGpu?.Release();
        _dotGpu = null;
        _dotCpu = null;   // released together, or the pair disagree about whether they exist
        _cmd?.Release();
        _cmd = null;
    }

    // ────────────────────────────────────────────────────────────────────────
    /// <summary>
    /// Centre the painted window on the boat, SNAPPED TO WHOLE TEXELS, and work out where last
    /// frame's fog has ended up relative to it.
    ///
    /// The snapping and the reprojection are one mechanism, and having only the first half of it
    /// is why a moving window looked broken before. Snapping means the window never lands
    /// half-way across a texel, so last frame's texels line up exactly with this frame's rather
    /// than being resampled slightly off every frame. The shift is what tells the heaviness pass
    /// WHERE they line up — without it the blend reads last frame at the same UV, which is a
    /// different piece of water once the window has moved, and drags the fog along behind you.
    /// </summary>
    void CentreField()
    {
        Vector3 b = ResolveBoat();
        Vector2 wasAt = _boatCentre;
        _boatCentre = new Vector2(b.x, b.z);

        // Smoothed, because a single frame's delta is noisy enough to swing the inflow direction
        // around and undo the whole point of biasing births toward it.
        if (Application.isPlaying && Time.deltaTime > 1e-5f)
            _boatVelocity = Vector2.Lerp(_boatVelocity,
                                         (_boatCentre - wasAt) / Time.deltaTime, 0.15f);

        _fieldCentrePrev = _fieldCentre;

        float texel = coverage / Mathf.Max(_field != null ? _field.width : GridResolution, 1);
        _fieldCentre = new Vector2(Mathf.Round(_boatCentre.x / texel) * texel,
                                   Mathf.Round(_boatCentre.y / texel) * texel);

        // World the window moved, expressed in UV. Sampling last frame at uv + this reads the
        // same piece of water it was painted on.
        _historyShift = (_fieldCentre - _fieldCentrePrev) / coverage;
    }

    Vector3 ResolveBoat()
    {
        if (boat != null) return boat.position;
        Vector4 g = Shader.GetGlobalVector(BoatCentreId);
        if (g.sqrMagnitude > 1e-8f) return new Vector3(g.x, g.y, g.z);
        return Vector3.zero;
    }

    /// <summary>
    /// Find rocks that already publish their waterline through IRockRing and wrap them as
    /// repellers. Levels spawn their spikes, so this cannot be a one-off at startup — but it is a
    /// scan of the scene, so it runs on an interval rather than every frame.
    /// </summary>
    void RescanRocks(float dt)
    {
        if (!adoptRocks) { _rocks.Clear(); return; }

        _rockRescanClock -= dt;
        if (_rockRescanClock > 0f && _rocks.Count > 0) return;
        _rockRescanClock = Mathf.Max(rockRescanInterval, 0.25f);

        _rocks.Clear();
        var all = FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Exclude);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] is IRockRing rock)
                _rocks.Add(new FogRockRepeller(rock, rockRepelRadius, rockRepelStrength,
                                               rockMaskRadius, rockMaskFeather));
        }
    }

    // The boat as an obstacle. Owned here and fed from the map every frame, so an arena decides
    // how fog behaves around the hull without anything being authored on the boat prefab.
    readonly FogBoatRepeller _boatRepel = new FogBoatRepeller();

    void GatherRepellers()
    {
        // Only what is within Obstacle Range of the boat. A level carrying forty rocks pays for
        // the handful near it.
        _near.Clear();
        float limit = Mathf.Max(obstacleRange, 0f);
        float limitSq = limit * limit;

        // Refreshed from the map rather than cached, so editing the numbers moves the fog while
        // you watch it rather than on the next level load.
        _boatRepel.Centre   = new Vector3(_boatCentre.x, 0f, _boatCentre.y);
        _boatRepel.Radius      = 0f;   // one radius now; the clearance IS the whole distance
        _boatRepel.ClearRadius = fogMap != null ? Mathf.Max(fogMap.boatRepelRadius, 0f) : 0f;
        _boatRepel.Strength    = fogMap != null ? Mathf.Max(fogMap.boatRepelStrength, 0f) : 0f;
        _boatRepel.MaskClear   = fogMap != null ? Mathf.Max(fogMap.boatMaskRadius, 0f) : 0f;
        _boatRepel.Feather     = fogMap != null ? Mathf.Max(fogMap.boatMaskFeather, 0f) : 0.2f;
        // The boat is never height-tested: it is what the fog is drawn around.
        _hasPlane = false;
        Consider(_boatRepel, limitSq);

        _hasPlane = TryFogPlane(out _plane);
        _forced.Clear();
        for (int i = 0; i < _repellers.Count; i++) Consider(_repellers[i], limitSq);
        for (int i = 0; i < _rocks.Count; i++)     Consider(_rocks[i], limitSq);

        SortNearestFirst();
    }

    // ── Fixed camera view ────────────────────────────────────────────────────
    // While the view is on a Camera Influence Cut camera, every repeller inside that camera's view
    // is forced on: Obstacle Range, the height window and a run's rim test are all skipped for it,
    // and it goes to the front of the list so Repel Limit and Mask Limit never drop it. Switched-off
    // repellers (a lamp put out) stay off. Written by LevelSelectCameraController each frame.
    // A camera sequence's view counts the same way, in its own slot so the two never clear each other.
    static readonly Plane[] s_fixedViewPlanes    = new Plane[6];
    static readonly Plane[] s_sequenceViewPlanes = new Plane[6];
    static bool s_fixedViewActive;
    static bool s_sequenceViewActive;
    readonly HashSet<IFogRepeller> _forced = new HashSet<IFogRepeller>();

    /// <summary>A camera sequence has the view through this camera; repellers it sees are forced on.</summary>
    public static void SetSequenceView(Camera camera)
    {
        if (camera == null) { s_sequenceViewActive = false; return; }
        GeometryUtility.CalculateFrustumPlanes(camera, s_sequenceViewPlanes);
        s_sequenceViewActive = true;
    }

    /// <summary>The camera sequence has handed the view back.</summary>
    public static void ClearSequenceView() => s_sequenceViewActive = false;

    /// <summary>The view is on a fixed camera at this pose and lens; repellers it sees are forced on.</summary>
    public static void SetFixedView(Vector3 position, Quaternion rotation, float fieldOfView,
                                    float aspect, float near, float far)
    {
        Matrix4x4 view = Matrix4x4.TRS(position, rotation, new Vector3(1f, 1f, -1f)).inverse;
        Matrix4x4 proj = Matrix4x4.Perspective(fieldOfView, Mathf.Max(aspect, 0.01f),
                                               Mathf.Max(near, 0.01f), Mathf.Max(far, near + 0.1f));
        GeometryUtility.CalculateFrustumPlanes(proj * view, s_fixedViewPlanes);
        s_fixedViewActive = true;
    }

    /// <summary>The view is off any fixed camera; repellers go back to the ordinary tests.</summary>
    public static void ClearFixedView() => s_fixedViewActive = false;

    static bool InFixedView(IFogRepeller r)
    {
        Vector3 c = r.RepelCentre;
        float reach = r.RepelRadius + Mathf.Max(r.RepelClearRadius, r.MaskClearRadius);
        return (s_fixedViewActive    && InPlanes(s_fixedViewPlanes,    c, reach)) ||
               (s_sequenceViewActive && InPlanes(s_sequenceViewPlanes, c, reach));
    }

    static bool InPlanes(Plane[] planes, Vector3 c, float reach)
    {
        for (int i = 0; i < 6; i++)
            if (planes[i].GetDistanceToPoint(c) < -reach) return false;
        return true;
    }

    bool         _hasPlane;
    FogSheetMesh _plane;

    /// <summary>
    /// The fog plane the boat is under: the shown sheet whose footprint holds the boat, or failing
    /// that the nearest shown sheet. With a zone per height, that is the zone the boat is in. No
    /// sheet at all and there is no plane, so nothing is height-tested.
    /// </summary>
    bool TryFogPlane(out FogSheetMesh plane)
    {
        plane = null;
        var sheets = FogSheetMesh.All;
        float bestSq = float.MaxValue;
        bool found = false, inside = false;

        for (int i = 0; i < sheets.Count; i++)
        {
            var s = sheets[i];
            if (s == null || !s.Shown) continue;

            Bounds b = s.WorldBounds;
            bool holds = _boatCentre.x >= b.min.x && _boatCentre.x <= b.max.x &&
                         _boatCentre.y >= b.min.z && _boatCentre.y <= b.max.z;
            if (inside && !holds) continue;

            Vector3 p = s.transform.position;
            float dx = p.x - _boatCentre.x, dz = p.z - _boatCentre.y;
            float dSq = dx * dx + dz * dz;
            if (holds && !inside) { inside = true; bestSq = float.MaxValue; }
            if (dSq >= bestSq) continue;

            bestSq = dSq;
            plane = s;
            found = true;
        }
        return found;
    }

    IFogRepeller[] _nearSorted = new IFogRepeller[64];
    float[] _nearKey = new float[64];

    /// <summary>
    /// Nearest first, by distance to the obstacle's EDGE rather than its centre, so a pool or an
    /// arena the boat is right beside is not ranked behind a small rock that happens to sit
    /// nearer its middle. Both limits take from the front of this list, so what they drop is
    /// always what is furthest from the boat — never whatever happened to register last.
    /// </summary>
    void SortNearestFirst()
    {
        int n = _near.Count;
        if (n < 2) return;
        if (_nearSorted.Length < n)
        {
            _nearSorted = new IFogRepeller[Mathf.NextPowerOfTwo(n)];
            _nearKey    = new float[_nearSorted.Length];
        }

        for (int i = 0; i < n; i++)
        {
            var r = _near[i];
            Vector3 c = r.RepelCentre;
            float dx = c.x - _boatCentre.x, dz = c.z - _boatCentre.y;
            float reach = Mathf.Max(r.RepelRadius + r.RepelClearRadius, r.RepelRadius + r.MaskClearRadius);
            _nearSorted[i] = r;
            _nearKey[i]    = Mathf.Sqrt(dx * dx + dz * dz) - reach;
            // Seen by a fixed camera: ahead of everything else, so the limits never drop it.
            if (_forced.Contains(r)) _nearKey[i] -= 1e7f;
        }

        System.Array.Sort(_nearKey, _nearSorted, 0, n);

        _near.Clear();
        for (int i = 0; i < n; i++) { _near.Add(_nearSorted[i]); _nearSorted[i] = null; }
    }

    void Consider(IFogRepeller r, float limitSq)
    {
        if (r == null || !r.RepelActive) return;

        // A FogRepellerSource left on the boat would push alongside the map-driven one above, so
        // fog would be shouldered aside twice by the same hull. The boat's numbers live on the map
        // now; a component still sitting on it is leftover, and ignoring it means finding one does
        // not have to be a bug you chase.
        if (boat != null && r is FogRepellerSource src && src != null &&
            (src.transform == boat || src.transform.IsChildOf(boat))) return;

        // In a fixed camera's view: on, whatever the range and height tests below would say.
        if ((s_fixedViewActive || s_sequenceViewActive) && r != _boatRepel && InFixedView(r))
        {
            _forced.Add(r);
            _near.Add(r);
            return;
        }

        Vector3 c = r.RepelCentre;
        float dx = c.x - _boatCentre.x, dz = c.z - _boatCentre.y;
        if (dx * dx + dz * dz > limitSq) return;

        // Outside the height window of the fog plane, it neither pushes nor masks. Measured from
        // the sheet's height right over the point, so a sheet bent by Landscape Influence counts
        // a repeller up a hill against the fog that has risen with it, not the zone's flat height.
        // One that stands up from a base to a top counts when any part of that height is inside.
        if (_hasPlane)
        {
            float surface = _plane.SurfaceY(new Vector2(c.x, c.z));
            if (r is IFogRepellerRim rim)
            {
                // A river run: held back only while the fog is below its rim. The height window
                // does not apply to it — the rim is the whole test.
                if (surface >= rim.RimTopY) return;
            }
            else if (r is IFogRepellerSpan span)
            {
                if (span.RepelTopY - surface < -heightWindowBelow ||
                    span.RepelBottomY - surface > heightWindowAbove) return;
            }
            else
            {
                float dy = c.y - surface;
                if (dy < -heightWindowBelow || dy > heightWindowAbove) return;
            }
        }
        _near.Add(r);
    }

    // ────────────────────────────────────────────────────────────────────────
    void Populate(float dt)
    {
        // Retire anything that has wandered out of range. Its slot comes back round to wherever
        // the boat is now, which is what makes the cost flat regardless of level size.
        float cullSq = cullRadius * cullRadius;
        for (int i = _blobs.Count - 1; i >= 0; i--)
        {
            var b = _blobs[i];
            if (!b.Alive) { _blobs.RemoveAt(i); _diedThisFrame++; continue; }

            float dx = b.Centre.x - _boatCentre.x, dz = b.Centre.y - _boatCentre.y;
            // Dropped the moment it is clear of the radius. It has been invisible since it
            // crossed the mask, so there is nothing to fade and nothing to see go.
            if (dx * dx + dz * dz > cullSq) b.Kill();
        }

        // No map, no fog. Deliberately not a soft failure with a scatter behind it: fog appearing
        // where nobody placed it is worse than fog not appearing at all, because it looks like the
        // map is working when it is not.
        if (!fogEnabled) return;
        if (fogMap == null) return;
        // One number. There used to be a budget alongside this, which only ever meant that the
        // count you typed was not the count you got.
        // A lower count — sailing into a zone with fewer masses — kills nothing: the extra masses
        // drift off and are culled like any other, so none vanish in view.
        int count = ActiveBlobCount;
        if (_blobs.Count >= count) return;

        // The first fill: masses thrown across the WHOLE disc rather than only the birth ring, so
        // a level opens at the state the system holds rather than filling in from the edge over
        // several minutes. Same throw, same spacing rule — only the inner radius differs.
        if (_primePending)
        {
            _primePending = false;
            int want = count;
            for (int i = _blobs.Count; i < want; i++)
            {
                int before = _blobs.Count;
                SpawnFromMap(anywhereInRange: true);
                if (_blobs.Count == before) break;   // no room left at this spacing
            }
            return;
        }

        // Fill in one go rather than one a frame. Births are invisible — they happen beyond the
        // mask — so there is nothing to stagger, and a single birth per frame cannot keep up with
        // a population being emptied by drift and cull at speed.
        int target = count;
        for (int i = _blobs.Count; i < target; i++)
        {
            int before = _blobs.Count;
            SpawnFromMap(anywhereInRange: false);
            if (_blobs.Count == before) break;   // no room at this spacing; do not spin
        }
    }

    // Set when a map arrives, cleared by the burst above.
    bool _primePending;

    /// <summary>
    /// Put one mass on the water, ALWAYS OUT OF SIGHT.
    ///
    /// A mass may only be born between the mask and the cull radius — past where fog draws, short
    /// of where it is dropped. Fog therefore never materialises in front of you: it forms in the
    /// blind ring and comes into view by moving, yours or its own. The mask is the inner edge
    /// rather than a tuned number, so this holds at any mask setting.
    ///
    /// POSITIONS ARE THROWN, NOT LOOKED UP. This used to search a lattice of stored arrangement
    /// slots across several tile repetitions and take the nearest free one — machinery inherited
    /// from hand-placed clouds, back when the map really did say where each mass went. It brought
    /// its own problems: spacing was measured between lattice points rather than between masses
    /// and so did nothing, slot keys could detach from the water when the tile drift wrapped, and
    /// "nearest free slot" is why the first fill balled up around the boat.
    ///
    /// Now a candidate point is thrown into the ring and kept if no living mass is within Spacing
    /// of it. Even coverage falls out of that on its own, and Spacing finally means the thing its
    /// name claims.
    /// </summary>
    void SpawnFromMap(bool anywhereInRange)
    {
        // On the spawn radius. Cull has nothing to do with where a mass starts — it only says
        // where one ends. The band gives the ring a little thickness so masses do not all appear
        // on one exact circle.
        float outer = Mathf.Max(spawnRadius, 0.01f);
        float inner = anywhereInRange ? 0f : outer * BIRTH_BAND;

        Vector2 pos;
        if (!ThrowPoint(inner, outer, out pos)) { _throwFailures++; return; }
        SpawnAt(pos);
    }

    // How many darts before giving up. Failing means the water is genuinely full at this spacing,
    // which is a legitimate answer — the count falling short is how too-wide spacing shows itself.
    const int SPAWN_ATTEMPTS = 24;

    // How thick the birth ring is, as a fraction of the spawn radius. Masses appear in the outer
    // tenth of it rather than on one exact circle.
    const float BIRTH_BAND = 0.9f;

    // How far the boat is travelling, smoothed. Only used to work out which way water is streaming
    // past it, which is the direction new masses should arrive from.
    Vector2 _boatVelocity;

    /// <summary>
    /// Which way masses travel RELATIVE TO THE BOAT: the wind carries them, and the boat's own
    /// motion carries the boat through them. Masses therefore stream past in this direction, and
    /// arrive from the opposite one.
    /// </summary>
    Vector2 FlowRelativeToBoat => WindVector - _boatVelocity;

    /// <summary>
    /// A free point in the ring between two radii of the boat, or false when there is no room.
    ///
    /// The radius is drawn from the square root of a uniform number, not uniformly. Uniform radius
    /// crowds points toward the middle, because a thin ring far out holds far more water than the
    /// same thickness near the centre; the square root weights by area and spreads them properly.
    /// </summary>
    bool ThrowPoint(float inner, float outer, out Vector2 point)
    {
        point = _boatCentre;
        if (outer <= 0.001f) return false;

        float innerSq = inner * inner, outerSq = outer * outer;
        float gapSq   = Mathf.Max(spacing, 0f) * Mathf.Max(spacing, 0f);

        // Which way new water is arriving from. Births are biased toward it, because a mass born
        // on the far side is already leaving: it is thrown into the outer band, which sits right
        // against the cull radius, and the very next thing it does is cross it. That produced a
        // constant churn of masses appearing and vanishing around the edge while the middle sat
        // still — half of every birth was on the outbound side and died almost immediately.
        //
        // Biased rather than restricted, so with no wind and a stationary boat this falls back to
        // an even ring instead of piling every mass on one arbitrary side.
        Vector2 flow = FlowRelativeToBoat;
        bool    directional = flow.sqrMagnitude > 1e-6f;
        Vector2 incoming = directional ? -flow.normalized : Vector2.zero;

        for (int attempt = 0; attempt < SPAWN_ATTEMPTS; attempt++)
        {
            float ang = Random.value * Mathf.PI * 2f;
            Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));

            // Accept with a probability that falls off toward the outbound side. Never zero, so a
            // mass can still appear behind you — just far less often than ahead.
            if (directional)
            {
                float facing = 0.5f + 0.5f * Vector2.Dot(dir, incoming);
                if (Random.value > facing * facing) continue;
            }

            // Area-weighted radius: a uniform one crowds points toward the inner edge, because a
            // ring of the same thickness holds more water the further out it sits.
            float r = Mathf.Sqrt(Mathf.Lerp(innerSq, outerSq, Random.value));
            Vector2 p = _boatCentre + dir * r;

            bool clear = true;
            for (int i = 0; i < _blobs.Count; i++)
            {
                Vector2 d = _blobs[i].Centre - p;
                if (d.sqrMagnitude < gapSq) { clear = false; break; }
            }
            if (!clear) continue;

            point = p;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Grow a mass at a point. The only place a FogBlob is made, so the first fill and every later
    /// birth build identical masses and can differ only in where they are put.
    /// </summary>
    void SpawnAt(Vector2 pos)
    {
        var blob = new FogBlob();
        blob.Spawn(fogMap.properties, pos,
                   Random.Range(WorldBlobScale.x, WorldBlobScale.y),
                   Random.value * Mathf.PI * 2f,
                   (_nextId++ % 64) / 64f,
                   Random.Range(int.MinValue, int.MaxValue));

        _blobs.Add(blob);
        _bornThisFrame++;
        LogBirthAngle(pos);
    }






    FogBlob.RepelDisc[] _repelDiscs = new FogBlob.RepelDisc[64];
    int _repelDiscCount;

    /// <summary>
    /// The nearby obstacles as the push needs them, in the same order and passing the same tests
    /// the push used to apply to each one itself: active, some keep distance, some strength.
    /// </summary>
    void BuildRepelDiscs()
    {
        if (_repelDiscs.Length < _near.Count)
            _repelDiscs = new FogBlob.RepelDisc[Mathf.NextPowerOfTwo(_near.Count)];

        // Repel Limit: _near is nearest first, so stopping early drops the furthest.
        int cap = Mathf.Max(repelLimit, 1);

        _repelDiscCount = 0;
#if UNITY_EDITOR
        _gizmoPushing.Clear();
#endif
        for (int i = 0; i < _near.Count && _repelDiscCount < cap; i++)
        {
            var rep = _near[i];
            if (rep == null || !rep.RepelActive) continue;

            Vector3 c3 = rep.RepelCentre;

            // The obstacle's own radius plus the clearance it asks for. There used to be a third
            // global term on top, meant to compensate for dots having width — but dot radii vary
            // several-fold along a body, so one number could not do that job, and it was only ever
            // a second dial onto this same sum.
            float keep = rep.RepelRadius + rep.RepelClearRadius;
            if (keep <= 0f) continue;

            // The PRODUCT is clamped, not the repeller's own value. Clamping that first meant a
            // per-obstacle strength could never make up for a low global multiplier, so raising
            // it past 1 did nothing at all.
            float strength = Mathf.Clamp01(rep.RepelStrength * settings.RepelStrength);
            if (strength <= 0f) continue;

            _repelDiscs[_repelDiscCount++] = new FogBlob.RepelDisc
            {
                Centre   = new Vector2(c3.x, c3.z),
                Keep     = keep,
                KeepSq   = keep * keep,
                Strength = strength,
            };
#if UNITY_EDITOR
            _gizmoPushing.Add(rep);
#endif
        }
    }

    // ────────────────────────────────────────────────────────────────────────
    void SimulateBlobs(float dt, float time)
    {
        // One wind for the whole system, off the map. Masses drift on it and so does the tiled
        // arrangement, so the pattern and its contents travel together instead of shearing apart.
        Vector2 wind = WindVector;

        // Everything inside cull is simulated. There used to be a skip for masses the mask had
        // hidden, which meant the mask silently decided which masses had bodies at all — and a
        // mass with no dots is a mass that cannot come into view when you sail toward it. Cull is
        // the budget; the mask is a fade.
        // Read every nearby obstacle once, here, after GatherRepellers has put the boat's repeller
        // where the boat is THIS frame. Nothing moves between this and the masses simulating, so
        // a moving repeller pushes from exactly where it is — nothing is carried between frames.
        using (s_MarkerSnapshot.Auto()) BuildRepelDiscs();
        PushingCount = _repelDiscCount;

        int total = 0, faded = 0;
        using (s_MarkerDeform.Auto())
        {
            for (int i = 0; i < _blobs.Count; i++)
            {
                var b = _blobs[i];

                // Full strength. What reaches the screen is decided in the shader, from one radius and
                // one feather, which is what a mask should be.
                b.LodFade = 1f;

                b.Simulate(dt, wind, _repelDiscs, _repelDiscCount);
                total += b.DotCount;
            }
        }
        BlobCount = _blobs.Count;
        DotTotal = total;
        FadedCount = faded;

        // Room for every mass alive, not just the count: after a zone lowers it, the extra masses
        // are still drifting off and would otherwise lose their dots — vanish — before being culled.
        // It grows at once and shrinks only once they have gone, rather than reallocating for each
        // one that leaves.
        int active   = ActiveBlobCount;
        int capacity = Mathf.Max(Mathf.Max(active, _blobs.Count) * FogBlob.MAX_DOTS, 1);
        // _dotGpu is tested too, not just the CPU array. ReleaseTextures drops the GPU buffer
        // and leaves _dotCpu alone, so after a release the length still matched, this branch was
        // skipped, and SetData below ran on a null buffer. Latent until resolution started
        // deriving from the mask — then every frame of a mask drag released and threw.
        if (_dotCpu == null || _dotGpu == null || _dotCpu.Length < capacity ||
            (_dotCpu.Length != capacity && _blobs.Count <= active))
        {
            _dotCpu = new FogDotGPU[capacity];
            _dotGpu?.Release();
            _dotGpu = new GraphicsBuffer(GraphicsBuffer.Target.Structured, capacity, DOT_STRIDE);
        }
        capacity = _dotCpu.Length;

        using (s_MarkerUpload.Auto())
        {
            int w = 0;
            for (int i = 0; i < _blobs.Count && w < capacity; i++)
            {
                var b = _blobs[i];
                for (int d = 0; d < b.DotCount && w < capacity; d++)
                {
                    var s = b.Dots[d];
                    _dotCpu[w++] = new FogDotGPU
                    {
                        pos = s.Position, axis = s.Axis, radius = s.Radius,
                        stretch = s.Stretch, height = s.Height,
                        strength = s.Strength, blobId = s.BlobId,
                    };
                }
            }
            DotTotal = w;
            if (w > 0) _dotGpu.SetData(_dotCpu, 0, 0, w);
        }
    }

    // ────────────────────────────────────────────────────────────────────────
    /// <summary>
    /// Paint, blur, blend. Every pass here draws into a small offscreen texture — none of it is
    /// ever drawn to the screen. What the player sees is the fog sheet, a real plane in the scene
    /// carrying a material that reads these textures, so it depth-sorts against rocks like any
    /// other geometry.
    /// </summary>
    void Paint()
    {
        _cmd.Clear();

        float size = coverage;
        Vector4 origin = new Vector4(_fieldCentre.x - size * 0.5f,
                                     _fieldCentre.y - size * 0.5f,
                                     1f / size, size);

        _cmd.SetGlobalVector(OriginId, origin);
        _cmd.SetGlobalFloat(DotCountId, DotTotal);

        // ── density + blob id ────────────────────────────────────────────────
        _cmd.SetRenderTarget(_scratch);
        _cmd.ClearRenderTarget(false, true, Color.clear);
        if (DotTotal > 0)
        {
            _cmd.SetGlobalBuffer(DotBufferId, _dotGpu);
            // Six verts a dot, one instance a dot. No mesh, no per-dot object.
            _cmd.DrawProcedural(Matrix4x4.identity, paintMaterial, 0, MeshTopology.Triangles, 6, DotTotal);
        }

        // ── height ───────────────────────────────────────────────────────────
        // Skipped outright when the map's Height Map Quality is Off: no paint, no blur.
        if (HeightMapOn && _height != null)
        {
            _cmd.SetRenderTarget(_height);
            _cmd.ClearRenderTarget(false, true, Color.clear);
            if (DotTotal > 0)
            {
                _cmd.SetGlobalBuffer(DotBufferId, _dotGpu);
                _cmd.DrawProcedural(Matrix4x4.identity, paintMaterial, 1, MeshTopology.Triangles, 6, DotTotal);
            }

            // ── blur the height map ──────────────────────────────────────────
            // Not optional. A raw union of domes reads as a corrugated sausage with every dot
            // visible along it, however clean the outline over the top of it is.
            // WORLD units, converted to UV here. Measured in texels it changed width whenever the
            // texture was resized, so the cull radius silently resized every blob.
            float hStep = heightBlurRadius / Mathf.Max(coverage, 0.001f);
            _cmd.SetGlobalVector(BlurStepId, new Vector4(hStep, 0f, 0f, 0f));
            _cmd.Blit(_height, _heightScratch, blurMaterial, 0);
            _cmd.SetGlobalVector(BlurStepId, new Vector4(0f, hStep, 0f, 0f));
            _cmd.Blit(_heightScratch, _height, blurMaterial, 0);
        }

        // ── separable blur ───────────────────────────────────────────────────
        float texel = 1f / Mathf.Max(_field != null ? _field.width : GridResolution, 1);
        _cmd.SetGlobalFloat(TexelId, texel);

        float bStep = blurRadius / Mathf.Max(coverage, 0.001f);
        _cmd.SetGlobalVector(BlurStepId, new Vector4(bStep, 0f, 0f, 0f));
        _cmd.Blit(_scratch, _field, blurMaterial, 0);

        _cmd.SetGlobalVector(BlurStepId, new Vector4(0f, bStep, 0f, 0f));
        _cmd.Blit(_field, _scratch, blurMaterial, 0);

        // ── heaviness: blend with last frame ─────────────────────────────────
        // Does part of the smoothing on its own, which is why the blur above can stay narrow,
        // and turns any residual jitter into the slow creep that reads as heavy fog.
        _cmd.SetGlobalFloat(HeavinessId, Application.isPlaying ? heaviness : 0f);
        _cmd.SetGlobalVector(HistoryShiftId, new Vector4(_historyShift.x, _historyShift.y, 0f, 0f));
        _cmd.SetGlobalTexture("_FogHistory", _fieldHistory);
        _cmd.Blit(_scratch, _field, blurMaterial, 1);
        _cmd.CopyTexture(_field, _fieldHistory);

        using (s_MarkerExecute.Auto()) Graphics.ExecuteCommandBuffer(_cmd);
    }

    void PushGlobals()
    {
        // Both the texture and its world mapping, every frame. A shader reimport that wipes these
        // self-heals on the next frame, same reasoning as the soul-fish masks.
        // The grain's wind drift. Masses move on the same wind, so the grain keeps pace with them.
        Shader.SetGlobalVector(GrainDriftId, new Vector4(_grainDrift.x, _grainDrift.y, 0f, 0f));

        // The fog's own Shadow Gradient, for the Level Select Light's baked shadows on it — off
        // the map on the water, the plain black shadow with none.
        if (fogMap != null) fogMap.EnsureShadowGradient();
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.Fog,
                                        fogMap != null ? fogMap.shadowGradient : null);
        // And its Light Gradient, out in the light — black to white (the fog as it is) with none.
        LevelSelectShadowGradients.Push(LevelSelectShadowGradients.Sheet.LightFog,
                                        fogMap != null ? fogMap.lightGradient : null);

        // The mask, straight to the material. Every frame, like everything else here, so a
        // shader reimport that wipes the globals self-heals on the next frame.
        Shader.SetGlobalFloat(MaskRadiusId,  MaskRadius);
        Shader.SetGlobalFloat(MaskFeatherId, LodFeather);
        Shader.SetGlobalFloat(OpacityId,     Mathf.Clamp01(fogOpacity));

        // The boat as a light point for FogLights.hlsl — the same boat the field centres on, so
        // the lit rim and the cleared water around the hull never disagree.
        // Its intensity and falloff are InstancedLightManager's, which otherwise only exists once
        // a street light registers.
        if (boatLightRadius > 0f) InstancedLightManager.EnsureExists();
        Vector3 boatPos = ResolveBoat();
        Shader.SetGlobalVector(BoatLightId, new Vector4(boatPos.x, boatPos.y, boatPos.z,
                                                        Mathf.Max(boatLightRadius, 0f)));

        // Obstacle circles for the fragment mask. The same repellers that push the skeleton, but
        // here they cut fog exactly — which is what lets the push be gentle enough not to lurch.
        // Mask Limit, nearest first like the push.
        int maskCap = Mathf.Clamp(maskLimit, 0, FOG_OBSTACLE_SLOTS);
        int obstacles = 0;
#if UNITY_EDITOR
        _gizmoMasked.Clear();
#endif
        for (int i = 0; i < _near.Count && obstacles < maskCap; i++)
        {
            var r = _near[i];
            if (r == null || !r.RepelActive) continue;

            Vector3 c = r.RepelCentre;

            // The MASK radius, not the repel one. They are separate distances on purpose — see
            // IFogRepeller — and publishing the repel radius here would tie the hard edge back to
            // the soft push, which is the coupling the split exists to remove.
            float keep = r.RepelRadius + r.MaskClearRadius;
            if (keep <= 0f) continue;

            _obstacleBuf[obstacles++] = new Vector4(c.x, c.z, keep, Mathf.Max(r.MaskFeather, 0.001f));
#if UNITY_EDITOR
            _gizmoMasked.Add(r);
#endif
        }
        for (int i = obstacles; i < FOG_OBSTACLE_SLOTS; i++) _obstacleBuf[i] = Vector4.zero;

        Shader.SetGlobalVectorArray(ObstaclesId, _obstacleBuf);
        Shader.SetGlobalFloat(ObstacleCountId, obstacles);
        MaskedCount = obstacles;

        // The look, every frame. See FogMap's Look header for why this is no longer once-only.
        fogMap?.ApplyLook();

        Shader.SetGlobalTexture(FieldTexId, _field);
        // Black when the height map is Off: zero everywhere, so the normals come out pointing
        // straight up and the sheet lights flat instead of reading a released texture.
        Shader.SetGlobalTexture(HeightTexId, HeightMapOn && _height != null ? _height : Texture2D.blackTexture);
        Shader.SetGlobalVector(OriginId, new Vector4(_fieldCentre.x - coverage * 0.5f,
                                                     _fieldCentre.y - coverage * 0.5f,
                                                     1f / coverage, coverage));
    }

#if UNITY_EDITOR
    // For the Fog Map's Gizmos section: every repeller and what it did this frame. Filled where
    // the push and the mask make their picks, so what is drawn is exactly what they chose.
    readonly List<IFogRepeller> _gizmoPushing = new List<IFogRepeller>();
    readonly List<IFogRepeller> _gizmoMasked  = new List<IFogRepeller>();

    public static FogFieldManager Instance => _instance;
    public static IReadOnlyList<IFogRepeller> RegisteredRepellers => _repellers;
    public IReadOnlyList<FogRockRepeller> AdoptedRocks     => _rocks;
    public IFogRepeller                   BoatRepeller     => _boatRepel;
    public IReadOnlyList<IFogRepeller>    NearRepellers    => _near;
    public IReadOnlyList<IFogRepeller>    PushingRepellers => _gizmoPushing;
    public IReadOnlyList<IFogRepeller>    MaskedRepellers  => _gizmoMasked;
    public Vector2 BoatCentreXZ   => _boatCentre;
    public float   ObstacleRange  => obstacleRange;
    public float   GlobalRepelStrength => settings.RepelStrength;
    public float   GizmoY         => GizmoHeight();
    public float   HeightWindowBelow => heightWindowBelow;
    public float   HeightWindowAbove => heightWindowAbove;

    public IReadOnlyList<FogBlob> LiveBlobs => _blobs;
    public float   GizmoMaskRadius   => MaskRadius;
    public float   GizmoSpawnRadius  => spawnRadius;
    public float   GizmoCoverage     => coverage;
    public int     GizmoFieldPx      => _field != null ? _field.width : GridResolution;
    public float   GizmoWindAngle    => windAngle;
    public float   GizmoWindSpeed    => windSpeed;

    /// <summary>
    /// Where the debug rings are drawn. The fog sheet, if there is one, so the rings sit ON the
    /// fog rather than hovering above it — comparing a ring against a mass is the whole point of
    /// drawing them, and a height difference makes that a guess from any angle but straight down.
    /// </summary>
    float GizmoHeight()
    {
        var sheet = FindAnyObjectByType<FogSheetMesh>();
        if (sheet != null) return sheet.transform.position.y + 0.001f;
        return 0.02f;
    }

    void OnDrawGizmosSelected()
    {
        float y = GizmoHeight();
        Vector3 c = new Vector3(_boatCentre.x, y, _boatCentre.y);
        float mask = MaskRadius;

        // Coverage: the painted texture's world window. Fog is CLIPPED at this edge, not faded,
        // so a mass reaching it shows a hard line on screen.
        UnityEditor.Handles.color = Fade(new Color(0.65f, 0.75f, 0.9f, 0.06f));
        Vector3 fc = new Vector3(_fieldCentre.x, y, _fieldCentre.y);
        UnityEditor.Handles.DrawSolidRectangleWithOutline(new Vector3[]
        {
            fc + new Vector3(-coverage * 0.5f, 0f, -coverage * 0.5f),
            fc + new Vector3(-coverage * 0.5f, 0f,  coverage * 0.5f),
            fc + new Vector3( coverage * 0.5f, 0f,  coverage * 0.5f),
            fc + new Vector3( coverage * 0.5f, 0f, -coverage * 0.5f),
        }, Fade(new Color(0.65f, 0.75f, 0.9f, 0.04f)),
           Fade(new Color(0.65f, 0.75f, 0.9f, 0.30f)));

        // The figure that decides whether fog can exist at all. A BaseDot smaller than a texel
        // falls between pixel centres and paints NOTHING, however alive it looks in these
        // gizmos, so this wants to stay well under the smallest dot radius the map produces.
        int fieldPx = _field != null ? _field.width : GridResolution;
        UnityEditor.Handles.Label(fc + new Vector3(-coverage * 0.5f, 0f, coverage * 0.5f),
            $"grid window {coverage:0.#} u  @ {coverage / Mathf.Max(fieldPx, 1):0.####} u/texel");

        // Wire rings, not filled discs, so four nested ranges stay readable at once. The blob
        // discs below stay solid — those are areas, these are boundaries.
        // The painted grid's edge is a HARD CLIP in the shader, not a fade, so a mass reaching it
        // shows a straight line across the fog. Labelled because that line is indistinguishable
        // by eye from the fog sheet's own edge, and the two have different fixes.
        UnityEditor.Handles.Label(fc + new Vector3(-coverage * 0.5f, 0f, coverage * 0.5f),
            $"arena field {coverage:0.#} u  (static, hard clip at its edge)");

        Ring(c, cullRadius,           new Color(0.95f, 0.55f, 0.35f, 0.75f));   // retired here
        Ring(c, mask,                 new Color(0.35f, 0.72f, 1f,    0.95f));   // stops drawing
        // (1 - feather), matching FogMask.hlsl. It read mask * feather, which put the ring in the
        // wrong place at every value except 0.5.
        Ring(c, mask * (1f - LodFeather), new Color(0.35f, 0.72f, 1f, 0.45f));   // fade begins

        UnityEditor.Handles.Label(c + new Vector3(mask, 0f, 0f),
            $"mask {mask:0.##}");
        UnityEditor.Handles.Label(c + new Vector3(cullRadius, 0f, 0f),
            $"cull {cullRadius:0.##}");

        // Repellers are drawn by the Gizmo Manager's Fog button (SceneViewFogGizmos), not here.

        // Live masses. Solid, because a mass is an area you are comparing against those rings.
        for (int i = 0; i < _blobs.Count; i++)
        {
            var b = _blobs[i];
            if (!b.Alive) continue;

            // Faded masses drawn hollow: alive, drifting, holding a slot, painting nothing. That
            // distinction is invisible on screen and it is exactly what goes wrong most often.
            bool painting = b.LodFade > 0.001f;
            Vector3 bc = new Vector3(b.Centre.x, y, b.Centre.y);
            float rad = Mathf.Max(b.ReachRadius, 0.1f);

            if (painting)
            {
                UnityEditor.Handles.color = Fade(new Color(1f, 0.95f, 0.75f, 0.10f + 0.25f * b.LodFade));
                UnityEditor.Handles.DrawSolidDisc(bc, Vector3.up, rad);
            }
            Ring(bc, rad, painting ? new Color(1f, 0.95f, 0.75f, 0.7f)
                                   : new Color(0.6f, 0.6f, 0.62f, 0.5f));
        }

        // Which way everything travels. Drawn from the boat so it can be read against the wind
        // arrow in the map designer without mentally rotating anything.
        if (fogMap != null)
        {
            Vector2 w = WindVector;
            if (w.sqrMagnitude > 1e-6f)
            {
                Vector3 dir = new Vector3(w.x, 0f, w.y).normalized;
                UnityEditor.Handles.color = Fade(new Color(0.7f, 0.9f, 1f, 0.8f));
                UnityEditor.Handles.DrawLine(c, c + dir * mask);
                UnityEditor.Handles.Label(c + dir * mask,
                    $"wind {windAngle:0}\u00B0  {windSpeed:0.##} u/s");
            }
        }
    }

    // Every fog gizmo goes through these two, so the Gizmo Manager's opacity slider thins the
    // whole set at once. Fog draws a lot of overlapping area and at full strength it buries the
    // thing it is meant to help you look at.
    static Color Fade(Color c)
    {
        // The pref is read directly rather than through GizmoManagerWindow: that lives in the
        // editor assembly and runtime code cannot see it. The key is the contract between them.
        c.a *= Mathf.Clamp01(UnityEditor.EditorPrefs.GetFloat("FogTools.GizmoManager.Opacity", 1f));
        return c;
    }

    static void Ring(Vector3 centre, float radius, Color colour)
    {
        if (radius <= 0.001f) return;
        UnityEditor.Handles.color = Fade(colour);
        UnityEditor.Handles.DrawWireDisc(centre, Vector3.up, radius);
    }
#endif
}
