using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// What the water is drawn as while the debug view is on: the frame the lines were generated in,
/// rather than the lines themselves. There to answer one question — which way is this surface's
/// frame lying — so a river whose lines came out along the wrong axis can be seen rather than
/// guessed at.
///
/// Nothing shows until the subgraph's Debug and DebugMix outputs are wired into the water graph
/// (Lerp BaseColor towards Debug by DebugMix). Off for anything but tuning.
/// </summary>
public enum RiverRippleDebugView
{
    /// <summary>The water as it really looks.</summary>
    Off = 0,

    /// <summary>The coordinate the lines are cut across — stripes down a river's banks, rings
    /// round a pool.</summary>
    Bands = 1,

    /// <summary>The coordinate the lines run along, which is the way the distortion travels.
    /// Its stripes cross the bands at a right angle.</summary>
    Along = 2,

    /// <summary>How much of the surface is really there: white in the body, dark where one water
    /// laps over another and fades out.</summary>
    Fade = 3,

    /// <summary>Both coordinates at once, as a check — the squares should sit square to the
    /// river, or turn with a pool.</summary>
    Both = 4,
}

/// <summary>How the Low Resolution setting coarsens the water's effect.</summary>
public enum RiverRippleLowResStyle
{
    /// <summary>Square blocks — a mosaic.</summary>
    Blocks = 0,

    /// <summary>Each pixel reads from a random point nearby — a sandy grain.</summary>
    Scatter = 1,
}

/// <summary>
/// One set of edge ripple numbers, and the only place they are written into the shaders.
///
/// Both the tuner and the designer push through <see cref="Push"/>, so there is exactly one route
/// into the globals and no second copy of the property IDs to fall out of step.
/// </summary>
[System.Serializable]
public class RiverEdgeRippleSettings : ISerializationCallbackReceiver
{
    [Tooltip("Scales every softness on the water at once — the lines' and rings' Softness and the " +
             "Wave Bands' Softness — so the whole look can be softened or sharpened from one place " +
             "without losing how they sit against each other. 1 leaves each exactly as set; 0 " +
             "makes everything hard-edged. The Wave Bands stop softening once they reach 1.")]
    [Range(0f, 5f)] public float overallSoftness = 1f;

    [TunerSection("Lines")]

    [Tooltip("How white a line gets at its brightest, on rivers and pools alike — the one thing " +
             "about a line the two waters still share, so they cannot drift apart in brightness. " +
             "0 turns the effect off entirely and gives the water back exactly as it was. Above " +
             "1 is real overbright, for bloom to find.")]
    [Min(0f)] public float strength = 0.6f;

    [Tooltip("How much of its cycle a RIVER line fills. The line is a window rather than a sine, " +
             "so widening one lights more of the cycle without also brightening it. A pool's " +
             "rings have their own, below.")]
    [Range(0.01f, 0.98f)] public float width = 0.35f;

    [Tooltip("0 gives a hard-edged line; 1 has it fall away from its middle. Past 1 the lines " +
             "blur — rounding into a smooth swell, then by 10 flattening to an even glow. Shared " +
             "by the river lines and the pool rings alike.")]
    [Range(0f, 10f)] public float softness = 0.6f;

    [TunerSection("Rivers")]

    [Tooltip("Metres between one river line and the next.")]
    [Min(0.001f)] public float spacing = 0.09f;

    [Tooltip("How fast a river's LINES THEMSELVES travel inward from its banks, in metres per " +
             "second. Leave at 0 to hold them still and let Distortion Speed be the only movement.")]
    public float speed = 0f;

    [Tooltip("How far in from the bank the ripples carry, as a percentage of the river's width " +
             "at that spot — so a wide river's lines carry further in than a narrow branch's, each " +
             "in proportion to itself. 50 has the two banks meeting in the middle. Past this " +
             "there are none.")]
    [Range(0f, 100f)] public float reachPercent = 38f;

    [Tooltip("How the ripples end. 0 eases them away so you cannot see where they stop; 1 holds " +
             "them most of the way in and then stops them on a visible crease.")]
    [Range(0f, 1f)] public float bevel = 0f;

    [Tooltip("How far the noise pushes a line back and forth, in line-widths: 0.1 shifts a line " +
             "by a tenth of the spacing.")]
    public float distortStrength = 0.35f;

    [Tooltip("How fine the distortion's noise is. Small numbers are long slow wanders.")]
    public float distortScale = 1.5f;

    [Tooltip("How fast the distortion travels down a river's channel, in metres per second, " +
             "while the lines themselves stand still. Negative runs it upstream.")]
    [FormerlySerializedAs("flow")] public float distortionSpeed = 0.12f;

    [Tooltip("Sample the distortion in the line's OWN frame, so it travels exactly along the " +
             "lines and follows a channel round its bends. Off pins it to the world instead.")]
    public bool driftAlongLines = true;

    [TunerSection("Rivers — second distortion")]

    [Tooltip("A SECOND wander, laid over everything above: the lines are already spaced, already " +
             "pushed about by the first noise, and this pushes what is left of them again. Its " +
             "own field, offset from the first, so the two never line up and repeat. In " +
             "line-widths, like the first. 0 leaves the water exactly as the sliders above " +
             "left it.")]
    public float secondDistortStrength = 0f;

    [Tooltip("How fine the second wander's noise is. Set it well away from the first Distort " +
             "Scale — much coarser for a slow drift under the first, much finer for a chop on " +
             "top of it.")]
    public float secondDistortScale = 6f;

    [Tooltip("How fast the second wander travels down a river's channel, in metres per second. " +
             "Negative runs it upstream — against the first, the two beat against each other " +
             "instead of travelling together.")]
    public float secondDistortionSpeed = 0f;

    [TunerSection("Pools")]

    [Tooltip("Metres between one pool ring and the next.")]
    [Min(0.001f)] public float poolSpacing = 0.09f;

    [Tooltip("How much of its cycle a pool RING fills — the rings' own, separate from the river " +
             "lines' Width, so a pool can carry fatter or thinner lines than the rivers running " +
             "out of it.")]
    [Range(0.01f, 0.98f)] public float poolWidth = 0.35f;

    [Tooltip("How far in from the pool's waterline (and its island's) the rings carry, in " +
             "metres. Past this there are none. Set it past the pool's radius to fill the pool.")]
    [Min(0f)] public float poolReach = 100f;

    [Tooltip("How fast a pool's rings travel outward from its middle, in metres per second. " +
             "Negative draws them in. 0 holds them still.")]
    public float poolSpeed = 0f;

    [Tooltip("How far the noise pushes a ring in and out, in ring-widths. The field is fixed in " +
             "the world, like the rock rings' distortion.")]
    public float poolDistortStrength = 0.35f;

    [Tooltip("How fine the pool distortion's noise is, in world space. Small numbers are long " +
             "slow wanders.")]
    public float poolDistortScale = 1.5f;

    [Tooltip("How fast a pool's distortion spins round the pool's centre, in turns per second, " +
             "while the rings themselves stand still. Negative spins it the other way.")]
    public float poolDistortionSpeed = 0.02f;

    [Tooltip("A SECOND wander on the rings, laid over the one above: the rings are already " +
             "spaced and already pushed about, and this pushes what is left of them again. Its " +
             "own field, offset from the first, so the two never line up and repeat. In " +
             "ring-widths, like the first. 0 leaves the pools exactly as the sliders above " +
             "left them.")]
    public float poolSecondDistortStrength = 0f;

    [Tooltip("How fine the second wander's noise is, in world space. Set it well away from Pool " +
             "Distort Scale — much coarser for a slow drift under the first, much finer for a " +
             "chop on top of it.")]
    public float poolSecondDistortScale = 6f;

    [Tooltip("How fast the second wander spins round the pool's centre, in turns per second. " +
             "Negative spins it the other way — against the first, the two beat against each " +
             "other instead of turning together.")]
    public float poolSecondDistortionSpeed = 0f;

    [TunerSection("Joins")]

    [Tooltip("How far, in metres, one water's lines carry on over the next where two meet before " +
             "they have handed over. A pool's rings run this far down each river and fade into the " +
             "river's lines; a branch's lines run this far back into the river it leaves and take " +
             "it over. Drawn, not built — the water itself butts — so it retunes without a " +
             "Rebuild Runs. 0 hands over on the join line itself.")]
    [Min(0f)] public float joinOverlap = 1f;

    [TunerSection("Grain")]

    [Tooltip("How far the grain pushes the water's colour lighter and darker. 0 is no grain. Full " +
             "on black water, fading to none on white, so it sits in the darks.")]
    [Min(0f)] public float grainStrength = 0f;

    [Tooltip("Metres across one grain. Pinned to the world, so it runs straight across rivers, " +
             "pools and the joins between them, and it does not move.")]
    [Min(0.0001f)] public float grainSize = 0.01f;

    [Tooltip("How far the same grain thins the water's alpha where it runs dark — OUT past the " +
             "boat's Grain Alpha Radius, below. 0 leaves the alpha alone; 1 takes the " +
             "darkest of the grain fully clear. Separate from Grain Strength, so the alpha can " +
             "take the grain with or without the colour. Like the Strength, full on black water " +
             "and none on white.")]
    [Range(0f, 1f)] public float grainAlpha = 0f;

    [Tooltip("Grain Alpha at the boat. It eases smoothly from this at the boat out to Grain Alpha " +
             "at Grain Alpha Radius. Set it the same as Grain Alpha for no difference round the boat.")]
    [Range(0f, 1f)] public float grainAlphaInner = 0f;

    [Tooltip("How far from the boat Grain Alpha Inner reaches, in metres, before the water is back " +
             "to Grain Alpha. The world is small — the boat is about 0.4 across.")]
    [Min(0f)] public float grainAlphaRadius = 0.55f;

    // Presets saved before Grain Alpha Inner existed: it starts as their Grain Alpha, so the water
    // looks exactly as it did until it is moved. Set once, on the first load that finds it missing.
    [SerializeField, HideInInspector] private bool grainAlphaInnerSet;

    public void OnBeforeSerialize() { grainAlphaInnerSet = true; }

    public void OnAfterDeserialize()
    {
        if (grainAlphaInnerSet) return;
        grainAlphaInner    = grainAlpha;
        grainAlphaInnerSet = true;
    }

    [TunerSection("Grain — Ripple Movement")]

    [Tooltip("How far, in metres, the lake's Ripple Areas rock the grain: pushed forward on a crest " +
             "and back in a trough, the way each area's waves travel — out from the middle on a " +
             "Radial area, along its Angle on a Linear one, turned round where its Speed is " +
             "negative. It stays where it was overall. 0 = off.")]
    public float grainRippleRock = 0f;

    [Tooltip("How fast, in metres per second, the Ripple Areas carry the grain along the way their " +
             "waves travel, full inside an area's Fade Radius and easing off to nothing at its " +
             "Radius. Negative carries it against them. 0 = off.")]
    public float grainRippleCarry = 0f;

    [Tooltip("Seconds before the carried grain starts over. It can't travel for ever without " +
             "stretching, so two copies take turns, each fading in and out as the other starts " +
             "over. Shorter shows less of the two copies at once but starts over more often.")]
    [Min(0.05f)] public float grainRippleCarryCycle = 1f;

    [TunerSection("Wave Bands")]

    [Tooltip("How white a band gets at its brightest. The bands are the interior water's Wave " +
             "Bands — one family of lines running right across the map — without the rocks. " +
             "They sit UNDER the edge lines and pool rings. 0 turns them off.")]
    [Min(0f)] public float waveBandStrength = 0.058f;

    [Tooltip("Which way the bands run across the map, in degrees. One direction for every river " +
             "and pool, so they run straight across the joins.")]
    public float waveBandAngle = 44.5f;

    [Tooltip("Bands per world unit. Higher packs them closer together.")]
    [Min(0f)] public float waveBandFrequency = 3.42f;

    [Tooltip("How fast the bands travel, in the Wave Effects Tuner's units, so its numbers carry " +
             "over. Negative runs them the other way; 0 holds them still.")]
    public float waveBandSpeed = 1.174f;

    [Tooltip("How much of its cycle a band fills.")]
    [Range(0.01f, 0.98f)] public float waveBandWidth = 0.89f;

    [Tooltip("0 gives a hard-edged band; 1 has it fall away from its middle.")]
    [Range(0f, 1f)] public float waveBandSoftness = 1f;

    [Tooltip("How far a band swings side to side, in band-widths — the steady swing every band " +
             "shares.")]
    public float waveBandWaviness = 2.57f;

    [Tooltip("How often that swing repeats along a band's length.")]
    public float waveBandWavinessScale = 0.12f;

    [Tooltip("An irregular drift on top of the swing, in band-widths, so the bands never look " +
             "stamped.")]
    public float waveBandMeanderStrength = 4f;

    [Tooltip("How fine that drift's noise is, in world space. Small numbers are long slow wanders.")]
    public float waveBandMeanderScale = 0.4f;

    [Tooltip("How hard the bands' own grain bites, as the interior water's: it speckles white in " +
             "the gaps between bands and eats into the bands themselves. 0 = no grain. It can wear " +
             "a band away to nothing but never darken the water under it.")]
    [Min(0f)] public float waveBandGrainStrength = 0.1f;

    [Tooltip("World size of one speck of the bands' grain. Its own, separate from the water's " +
             "Grain Size above, so the two grains sit at different sizes. Small = fine, large = coarse.")]
    [Min(0.0001f)] public float waveBandGrainSize = 0.004f;

    [TunerSection("Wave Bands — Boat Disturbance")]

    [Tooltip("How much the bands wobble at the boat, in band-widths — the interior's Wave Band " +
             "Disruption. The bands don't part round the boat; they wobble as they pass it and " +
             "settle again behind. 0 turns it off.")]
    public float waveBandBoatDistort = 3.87f;

    [Tooltip("How far back the wobble reaches, in metres — the length of the triangle behind the " +
             "boat, from its point to its open end. The world is small — the boat is about 0.4 " +
             "across — so keep this small too.")]
    [Min(0f)] public float waveBandBoatReach = 0.55f;

    [Tooltip("How wide the triangle behind the boat opens, in degrees, from one side to the other.")]
    [Range(1f, 179f)] public float waveBandBoatSpread = 40f;

    [Tooltip("How far ahead of the boat's middle the triangle's point sits, in metres. About 0.2 " +
             "puts it on the bow; 0 on the middle of the boat.")]
    public float waveBandBoatAhead = 0.25f;

    [Tooltip("0 = the wobble eases away so you can't see where it stops; 1 = it holds most of the " +
             "way out, then stops on a visible crease.")]
    [Range(0f, 1f)] public float waveBandBoatBevel = 1f;

    [Tooltip("How fine the boat's wobble is. Its own, separate from Wave Band Meander Scale.")]
    public float waveBandBoatScale = 3.29f;

    [TunerSection("Wave Bands — Overall Disturbance")]

    [Tooltip("The boat's wobble, but over all the water instead of round the boat: the bands wobble " +
             "as they run, without parting. In band-widths. Adds to the boat's where they overlap. " +
             "0 turns it off.")]
    public float waveBandDisturbStrength = 0f;

    [Tooltip("How fine the overall wobble is. Its own, separate from the boat's and from Wave Band " +
             "Meander Scale. The world is small, so this wants larger numbers than you'd expect.")]
    public float waveBandDisturbScale = 3.29f;

    [TunerSection("Wave Bands — Ripple Movement")]

    [Tooltip("How far, in metres, the lake's Ripple Areas rock the bands (and the bands' grain): " +
             "pushed forward on a crest and back in a trough, the way each area's waves travel — " +
             "out from the middle on a Radial area, along its Angle on a Linear one, turned round " +
             "where its Speed is negative. They stay where they were overall. 0 = off.")]
    public float waveBandRippleRock = 0f;

    [Tooltip("How fast, in metres per second, the Ripple Areas carry the bands along the way their " +
             "waves travel, full inside an area's Fade Radius and easing off to nothing at its " +
             "Radius. Negative carries them against them. 0 = off.")]
    public float waveBandRippleCarry = 0f;

    [Tooltip("Seconds before the carried bands start over. They can't travel for ever without " +
             "stretching, so two copies take turns, each fading in and out as the other starts " +
             "over. Shorter shows less of the two copies at once but starts over more often.")]
    [Min(0.05f)] public float waveBandRippleCarryCycle = 1f;

    // Wave Bands — Boat Light Bump: MOVED to the Lighting window's Boat Light (LevelSelectLight
    // .boatLightBumpStrength / boatLightBumpShape) on 2026-12-06. Kept, hidden, only so a light
    // from before then can take them once (LevelSelectLight.TakeBumpFromWaterOnce); nothing pushes
    // them from here.
    [HideInInspector] [Min(0f)] public float waveBandBumpStrength = 0.1f;
    [HideInInspector] public AnimationCurve waveBandBumpShape = DefaultBumpShape();

    // How the lakes' Ripple Areas move is on each area's own RippleAreaPreset, picked in the
    // Level Designer. How they're lit — below — is here, the same for every area
    // whatever preset it wears. RippleAreas.Push reads both.

    [TunerSection("Lake Ripple Areas")]

    [Tooltip("How much lighter the water goes on the crest of a Ripple Area's waves (the up " +
             "waves). Every Ripple Area, whatever its preset. 0 = no lightening.")]
    [Min(0f)] public float rippleAreaUpBrightness = 0.06f;

    [Tooltip("How much darker the water goes in the trough of a Ripple Area's waves (the down " +
             "waves). Every Ripple Area, whatever its preset. 0 = no darkening.")]
    [Min(0f)] public float rippleAreaDownBrightness = 0.06f;

    [Tooltip("How far a Ripple Area's waves tilt the water's normal, lit by the Level Select Light: " +
             "the side of a wave facing the light comes out lighter, the side away darker, and in " +
             "the baked shadows it fades as everything does. As a height in wave spacings, so the " +
             "same number tilts the same however far apart an area's waves are. Separate from each " +
             "preset's Wave Height. 0 = no normal.")]
    public float rippleAreaNormalStrength = 0.05f;

    [Tooltip("How blurred that normal is. A strong Normal Strength turns the light over to the dark " +
             "almost at once on each crest and trough, drawing a hard line there; this blurs the lit " +
             "normal along the waves so the light and dark fade into each other. 1 blurs across half " +
             "a wave. 0 = no blur.")]
    [Range(0f, 1f)] public float rippleAreaNormalSoftness = 0f;

    // ── Shine (PROTOTYPE, RiverWaterShine.hlsl) ──
    // Sparkles on the Ripple Areas' crests: two masks tiled over the water from above, black =
    // shine, shown only on a crest and only out in the Level Select Light (none in the baked
    // shadows). They stand still; the crests move through them.

    [Tooltip("Shine Layer 1: black sparkles on white, tiled over the lakes from above. Shows only " +
             "on a Ripple Area's crests, and not in the baked shadows. Empty = no Layer 1.")]
    public Texture2D rippleAreaShineMask1;

    [Tooltip("Metres one tile of Shine Layer 1 spans.")]
    [Min(0.01f)] public float rippleAreaShineSize1 = 2f;

    [Tooltip("Shine Layer 2, tiled at its own size and offset from Layer 1, so the two sometimes " +
             "show together and sometimes alone. Empty = no Layer 2.")]
    public Texture2D rippleAreaShineMask2;

    [Tooltip("Metres one tile of Shine Layer 2 spans.")]
    [Min(0.01f)] public float rippleAreaShineSize2 = 3f;

    [Tooltip("How white the shine is. 0 = no shine; 1 = pure white at the top of a crest.")]
    [Range(0f, 1f)] public float rippleAreaShineStrength = 1f;

    [Tooltip("How far down a wave from its top the shine reaches, fading as it goes. Small keeps " +
             "it to a thin line along each crest; 1 reaches down into the troughs.")]
    [Range(0f, 1f)] public float rippleAreaShineCrestWidth = 0.3f;

    [TunerSection("Distance From Boat")]

    [Tooltip("How much the grain (the water's Grain, colour and alpha, and the Wave Bands' own " +
             "grain) and the Wave Bands themselves are lessened out past Soften Radius. 0 leaves " +
             "them as they are everywhere; 1 takes them away entirely in the distance. The river " +
             "lines and pool rings are not touched.")]
    [Range(0f, 1f)] public float distanceSoftenAmount = 0f;

    [Tooltip("How far from the boat, in metres, the grain and Wave Bands stay at full before they " +
             "start to soften. The world is small — the boat is about 0.4 across.")]
    [Min(0f)] public float distanceSoftenRadius = 2f;

    [Tooltip("How many metres past Soften Radius the softening takes to come in fully. 0 is a " +
             "hard edge.")]
    [Min(0f)] public float distanceSoftenFeather = 1f;

    [TunerSection("Low Resolution")]

    [Tooltip("Blocks draws the effect in squares, a mosaic. Scatter has every pixel read the " +
             "effect from a random point nearby instead, so edges dissolve into a sandy grain.")]
    public RiverRippleLowResStyle lowResStyle = RiverRippleLowResStyle.Blocks;

    [Tooltip("Blocks: how big one square is. Scatter: how far a pixel may read from, the " +
             "radius. In metres, or in screen pixels with Blocks On Screen on. 0 is full " +
             "resolution — the effect exactly as it was.")]
    [Min(0f)] public float blockSize = 0f;

    [Tooltip("Scatter only: how fine the grain doing the scattering is — each grain of this size " +
             "reads from its own random point. Tiny gives a fine sand; nearer the radius, clumps. " +
             "Same units as Block Size.")]
    [Min(0.0001f)] public float scatterGrain = 0.002f;

    [Tooltip("On: blocks are screen pixels, the same size wherever the water is — a low-res " +
             "render look. Off: blocks are metres pinned to the world, so they stay stuck to the " +
             "water as the camera moves and line up across every join.")]
    public bool blocksOnScreen = false;

    // ─────────────────────────────────────────────────────────────
    // PUSHING
    // ─────────────────────────────────────────────────────────────

    /// <summary>
    /// The tuner, while it is driving. Set by the Level Select River Tuner with Apply Live on,
    /// and cleared when it closes or the toggle goes off.
    ///
    /// It has to win over the designer's preset rather than sit alongside it: the aesthetics pump
    /// re-pushes that preset every editor tick, so without this a dragged slider would be dragged
    /// straight back to the saved number before the next repaint.
    /// </summary>
    public static RiverEdgeRippleSettings Live;

    /// <summary>No ripples and no bands — what a world with no preset assigned gets.</summary>
    private static readonly RiverEdgeRippleSettings None =
        new RiverEdgeRippleSettings
        {
            strength = 0f, waveBandStrength = 0f,
        };

    private static readonly int SpacingId             = Shader.PropertyToID("_RiverEdgeRippleSpacing");
    private static readonly int StrengthId            = Shader.PropertyToID("_RiverEdgeRippleStrength");
    private static readonly int SpeedId               = Shader.PropertyToID("_RiverEdgeRippleSpeed");
    private static readonly int WidthId               = Shader.PropertyToID("_RiverEdgeRippleWidth");
    private static readonly int SoftnessId            = Shader.PropertyToID("_RiverEdgeRippleSoftness");
    private static readonly int ReachId               = Shader.PropertyToID("_RiverEdgeRippleReach");
    private static readonly int BevelId               = Shader.PropertyToID("_RiverEdgeRippleBevel");
    private static readonly int DistortStrengthId     = Shader.PropertyToID("_RiverEdgeRippleDistortStrength");
    private static readonly int DistortScaleId        = Shader.PropertyToID("_RiverEdgeRippleDistortScale");
    private static readonly int DistortSpeedId        = Shader.PropertyToID("_RiverEdgeRippleDistortSpeed");
    private static readonly int FlowSpaceId           = Shader.PropertyToID("_RiverEdgeRippleFlowSpace");
    private static readonly int SecondDistortStrengthId = Shader.PropertyToID("_RiverEdgeRippleSecondDistortStrength");
    private static readonly int SecondDistortScaleId    = Shader.PropertyToID("_RiverEdgeRippleSecondDistortScale");
    private static readonly int SecondDistortSpeedId    = Shader.PropertyToID("_RiverEdgeRippleSecondDistortSpeed");
    private static readonly int PoolSpacingId         = Shader.PropertyToID("_RiverEdgeRipplePoolSpacing");
    private static readonly int PoolReachId           = Shader.PropertyToID("_RiverEdgeRipplePoolReach");
    private static readonly int PoolSpeedId           = Shader.PropertyToID("_RiverEdgeRipplePoolSpeed");
    private static readonly int PoolDistortStrengthId = Shader.PropertyToID("_RiverEdgeRipplePoolDistortStrength");
    private static readonly int PoolDistortScaleId    = Shader.PropertyToID("_RiverEdgeRipplePoolDistortScale");
    private static readonly int PoolDistortSpeedId    = Shader.PropertyToID("_RiverEdgeRipplePoolDistortSpeed");
    private static readonly int PoolWidthId           = Shader.PropertyToID("_RiverEdgeRipplePoolWidth");
    private static readonly int PoolSecondDistortStrengthId = Shader.PropertyToID("_RiverEdgeRipplePoolSecondDistortStrength");
    private static readonly int PoolSecondDistortScaleId    = Shader.PropertyToID("_RiverEdgeRipplePoolSecondDistortScale");
    private static readonly int PoolSecondDistortSpeedId    = Shader.PropertyToID("_RiverEdgeRipplePoolSecondDistortSpeed");
    private static readonly int JoinOverlapId         = Shader.PropertyToID("_RiverEdgeRippleJoinOverlap");
    private static readonly int GrainStrengthId       = Shader.PropertyToID("_RiverEdgeRippleGrainStrength");
    private static readonly int GrainSizeId           = Shader.PropertyToID("_RiverEdgeRippleGrainSize");
    private static readonly int GrainAlphaId          = Shader.PropertyToID("_RiverEdgeRippleGrainAlpha");
    private static readonly int GrainAlphaInnerId     = Shader.PropertyToID("_RiverEdgeRippleGrainAlphaInner");
    private static readonly int GrainAlphaRadiusId    = Shader.PropertyToID("_RiverEdgeRippleGrainAlphaRadius");
    private static readonly int WaveBandStrengthId    = Shader.PropertyToID("_RiverWaveBandStrength");
    private static readonly int WaveBandAngleId       = Shader.PropertyToID("_RiverWaveBandAngle");
    private static readonly int WaveBandFrequencyId   = Shader.PropertyToID("_RiverWaveBandFrequency");
    private static readonly int WaveBandSpeedId       = Shader.PropertyToID("_RiverWaveBandSpeed");
    private static readonly int WaveBandWidthId       = Shader.PropertyToID("_RiverWaveBandWidth");
    private static readonly int WaveBandSoftnessId    = Shader.PropertyToID("_RiverWaveBandSoftness");
    private static readonly int WaveBandWavinessId    = Shader.PropertyToID("_RiverWaveBandWaviness");
    private static readonly int WaveBandWavinessScaleId   = Shader.PropertyToID("_RiverWaveBandWavinessScale");
    private static readonly int WaveBandMeanderStrengthId = Shader.PropertyToID("_RiverWaveBandMeanderStrength");
    private static readonly int WaveBandMeanderScaleId    = Shader.PropertyToID("_RiverWaveBandMeanderScale");
    private static readonly int WaveBandGrainStrengthId   = Shader.PropertyToID("_RiverWaveBandGrainStrength");
    private static readonly int WaveBandGrainSizeId       = Shader.PropertyToID("_RiverWaveBandGrainSize");
    private static readonly int WaveBandBoatDistortId     = Shader.PropertyToID("_RiverWaveBandBoatDistort");
    private static readonly int WaveBandBoatReachId       = Shader.PropertyToID("_RiverWaveBandBoatReach");
    private static readonly int WaveBandBoatBevelId       = Shader.PropertyToID("_RiverWaveBandBoatBevel");
    private static readonly int WaveBandBoatScaleId       = Shader.PropertyToID("_RiverWaveBandBoatScale");
    private static readonly int WaveBandBoatSpreadId      = Shader.PropertyToID("_RiverWaveBandBoatSpread");
    private static readonly int WaveBandBoatAheadId       = Shader.PropertyToID("_RiverWaveBandBoatAhead");
    private static readonly int WaveBandDisturbStrengthId = Shader.PropertyToID("_RiverWaveBandDisturbStrength");
    private static readonly int WaveBandDisturbScaleId    = Shader.PropertyToID("_RiverWaveBandDisturbScale");
    private static readonly int GrainRippleRockId         = Shader.PropertyToID("_RiverEdgeRippleGrainRippleRock");
    private static readonly int GrainRippleCarryId        = Shader.PropertyToID("_RiverEdgeRippleGrainRippleCarry");
    private static readonly int GrainRippleCarryCycleId   = Shader.PropertyToID("_RiverEdgeRippleGrainRippleCarryCycle");
    private static readonly int WaveBandRippleRockId      = Shader.PropertyToID("_RiverWaveBandRippleRock");
    private static readonly int WaveBandRippleCarryId     = Shader.PropertyToID("_RiverWaveBandRippleCarry");
    private static readonly int WaveBandRippleCarryCycleId = Shader.PropertyToID("_RiverWaveBandRippleCarryCycle");

    /// <summary>
    /// How many points of the Bump Shape curve go to the shader, evenly across one band. Must match
    /// RIVER_WAVE_BAND_BUMP_SHAPE_SAMPLES in RiverEdgeRipples.hlsl — a global array's length is
    /// fixed by its first push, so it is always sent at exactly this length. Pushed by
    /// LevelSelectLight since the bump moved there.
    /// </summary>
    public const int BumpShapeSamples = 128;

    /// <summary>
    /// A smooth rise to the band's middle and back down. Flat tangents on all three keys make
    /// each half exactly a smoothstep, which is the shape Bump Softness 1 drew before the curve.
    /// </summary>
    public static AnimationCurve DefaultBumpShape() => new AnimationCurve(
        new Keyframe(0f,   0f, 0f, 0f),
        new Keyframe(0.5f, 1f, 0f, 0f),
        new Keyframe(1f,   0f, 0f, 0f));

    private static AnimationCurve CopyCurve(AnimationCurve curve) =>
        curve == null ? null : new AnimationCurve(curve.keys)
        {
            preWrapMode  = curve.preWrapMode,
            postWrapMode = curve.postWrapMode,
        };
    private static readonly int DistanceSoftenAmountId  = Shader.PropertyToID("_RiverDistanceSoftenAmount");
    private static readonly int DistanceSoftenRadiusId  = Shader.PropertyToID("_RiverDistanceSoftenRadius");
    private static readonly int DistanceSoftenFeatherId = Shader.PropertyToID("_RiverDistanceSoftenFeather");
    private static readonly int BlockSizeId           = Shader.PropertyToID("_RiverEdgeRippleBlockSize");
    private static readonly int BlockScreenId         = Shader.PropertyToID("_RiverEdgeRippleBlockScreen");
    private static readonly int LowResStyleId         = Shader.PropertyToID("_RiverEdgeRippleLowResStyle");
    private static readonly int ScatterGrainId        = Shader.PropertyToID("_RiverEdgeRippleScatterGrain");
    private static readonly int DebugId             = Shader.PropertyToID("_RiverEdgeRippleDebug");
    private static readonly int ShineMask1Id        = Shader.PropertyToID("_RiverShineMask1");
    private static readonly int ShineMask2Id        = Shader.PropertyToID("_RiverShineMask2");
    private static readonly int ShineParamsId       = Shader.PropertyToID("_RiverShineParams");

    /// <summary>
    /// Publishes one set of ripple numbers to the shaders — the tuner's if it is driving, this
    /// world's otherwise, and none at all if the world has no preset.
    ///
    /// Called every frame rather than once. These are bare globals with nothing behind them, so a
    /// set-once push is undone by the next material or shader reimport and never comes back.
    /// </summary>
    public static void Push(RiverEdgeRippleSettings settings)
    {
        Showing(settings).Apply();
    }

    /// <summary>The numbers showing now for <paramref name="settings"/>: the tuner's while it is
    /// driving, else these, else none. What <see cref="Push"/> writes, and what the lakes' Ripple
    /// Areas take their lighting from (RippleAreas.Push).</summary>
    public static RiverEdgeRippleSettings Showing(RiverEdgeRippleSettings settings) => Live ?? settings ?? None;

    /// <summary>
    /// The debug view, which belongs to whoever is LOOKING rather than to a preset — it is a way
    /// of reading the water, not a way the water is meant to look, and nothing should be able to
    /// save it on by accident. The world holds one on its designer data; the tuner parks its own
    /// in <see cref="LiveDebug"/> while its window is open, and that wins the same way Live does.
    ///
    /// Kept out of <see cref="Apply"/> so there is still exactly one write of the property, with
    /// both routes going through here.
    /// </summary>
    public static RiverRippleDebugView? LiveDebug;

    public static void PushDebug(RiverRippleDebugView view)
    {
        Shader.SetGlobalFloat(DebugId, (float)(LiveDebug ?? view));
    }

    private void Apply()
    {
        Shader.SetGlobalFloat(SpacingId,             spacing);
        Shader.SetGlobalFloat(StrengthId,            strength);
        Shader.SetGlobalFloat(SpeedId,               speed);
        Shader.SetGlobalFloat(WidthId,               width);
        Shader.SetGlobalFloat(SoftnessId,            softness * overallSoftness);

        Shader.SetGlobalFloat(ReachId,               reachPercent);
        Shader.SetGlobalFloat(BevelId,               bevel);
        Shader.SetGlobalFloat(DistortStrengthId,     distortStrength);
        Shader.SetGlobalFloat(DistortScaleId,        distortScale);
        Shader.SetGlobalFloat(DistortSpeedId,        distortionSpeed);

        // The switch goes over as 1 and 0. There is no bool global to set, and a float is what
        // the shader compares against a half anyway.
        Shader.SetGlobalFloat(FlowSpaceId,           driftAlongLines ? 1f : 0f);

        Shader.SetGlobalFloat(SecondDistortStrengthId, secondDistortStrength);
        Shader.SetGlobalFloat(SecondDistortScaleId,    secondDistortScale);
        Shader.SetGlobalFloat(SecondDistortSpeedId,    secondDistortionSpeed);

        Shader.SetGlobalFloat(PoolSpacingId,         poolSpacing);
        Shader.SetGlobalFloat(PoolReachId,           poolReach);
        Shader.SetGlobalFloat(PoolSpeedId,           poolSpeed);
        Shader.SetGlobalFloat(PoolDistortStrengthId, poolDistortStrength);
        Shader.SetGlobalFloat(PoolDistortScaleId,    poolDistortScale);
        Shader.SetGlobalFloat(PoolDistortSpeedId,    poolDistortionSpeed);
        Shader.SetGlobalFloat(PoolWidthId,           poolWidth);
        Shader.SetGlobalFloat(PoolSecondDistortStrengthId, poolSecondDistortStrength);
        Shader.SetGlobalFloat(PoolSecondDistortScaleId,    poolSecondDistortScale);
        Shader.SetGlobalFloat(PoolSecondDistortSpeedId,    poolSecondDistortionSpeed);
        Shader.SetGlobalFloat(JoinOverlapId,         joinOverlap);


        Shader.SetGlobalFloat(GrainStrengthId,       grainStrength);
        Shader.SetGlobalFloat(GrainSizeId,           grainSize);
        Shader.SetGlobalFloat(GrainAlphaId,          grainAlpha);
        Shader.SetGlobalFloat(GrainAlphaInnerId,     grainAlphaInner);
        Shader.SetGlobalFloat(GrainAlphaRadiusId,    grainAlphaRadius);

        Shader.SetGlobalFloat(WaveBandStrengthId,        waveBandStrength);
        Shader.SetGlobalFloat(WaveBandAngleId,           waveBandAngle);
        Shader.SetGlobalFloat(WaveBandFrequencyId,       waveBandFrequency);
        Shader.SetGlobalFloat(WaveBandSpeedId,           waveBandSpeed);
        Shader.SetGlobalFloat(WaveBandWidthId,           waveBandWidth);
        Shader.SetGlobalFloat(WaveBandSoftnessId,        waveBandSoftness * overallSoftness);
        Shader.SetGlobalFloat(WaveBandWavinessId,        waveBandWaviness);
        Shader.SetGlobalFloat(WaveBandWavinessScaleId,   waveBandWavinessScale);
        Shader.SetGlobalFloat(WaveBandMeanderStrengthId, waveBandMeanderStrength);
        Shader.SetGlobalFloat(WaveBandMeanderScaleId,    waveBandMeanderScale);
        Shader.SetGlobalFloat(WaveBandGrainStrengthId,   waveBandGrainStrength);
        Shader.SetGlobalFloat(WaveBandGrainSizeId,       waveBandGrainSize);
        Shader.SetGlobalFloat(WaveBandBoatDistortId,     waveBandBoatDistort);
        Shader.SetGlobalFloat(WaveBandBoatReachId,       waveBandBoatReach);
        Shader.SetGlobalFloat(WaveBandBoatBevelId,       waveBandBoatBevel);
        Shader.SetGlobalFloat(WaveBandBoatScaleId,       waveBandBoatScale);
        Shader.SetGlobalFloat(WaveBandBoatSpreadId,      waveBandBoatSpread);
        Shader.SetGlobalFloat(WaveBandBoatAheadId,       waveBandBoatAhead);
        Shader.SetGlobalFloat(WaveBandDisturbStrengthId, waveBandDisturbStrength);
        Shader.SetGlobalFloat(WaveBandDisturbScaleId,    waveBandDisturbScale);
        Shader.SetGlobalFloat(GrainRippleRockId,          grainRippleRock);
        Shader.SetGlobalFloat(GrainRippleCarryId,         grainRippleCarry);
        Shader.SetGlobalFloat(GrainRippleCarryCycleId,    grainRippleCarryCycle);
        Shader.SetGlobalFloat(WaveBandRippleRockId,       waveBandRippleRock);
        Shader.SetGlobalFloat(WaveBandRippleCarryId,      waveBandRippleCarry);
        Shader.SetGlobalFloat(WaveBandRippleCarryCycleId, waveBandRippleCarryCycle);
        // The Boat Light Bump is pushed by LevelSelectLight now (moved 2026-12-06).

        Shader.SetGlobalFloat(DistanceSoftenAmountId,  distanceSoftenAmount);
        Shader.SetGlobalFloat(DistanceSoftenRadiusId,  distanceSoftenRadius);
        Shader.SetGlobalFloat(DistanceSoftenFeatherId, distanceSoftenFeather);

        Shader.SetGlobalFloat(BlockSizeId,           blockSize);
        Shader.SetGlobalFloat(BlockScreenId,         blocksOnScreen ? 1f : 0f);
        Shader.SetGlobalFloat(LowResStyleId,         (float)lowResStyle);
        Shader.SetGlobalFloat(ScatterGrainId,        scatterGrain);

        // An empty mask goes in as white, which the shader reads as no shine.
        Shader.SetGlobalTexture(ShineMask1Id, rippleAreaShineMask1 != null ? rippleAreaShineMask1 : Texture2D.whiteTexture);
        Shader.SetGlobalTexture(ShineMask2Id, rippleAreaShineMask2 != null ? rippleAreaShineMask2 : Texture2D.whiteTexture);
        Shader.SetGlobalVector(ShineParamsId, new Vector4(rippleAreaShineStrength, rippleAreaShineSize1,
                                                          rippleAreaShineSize2, rippleAreaShineCrestWidth));

        // TEMP [ShineDebug] 2026-11-22: what reaches the shader, logged only when it changes.
        var t1 = Shader.GetGlobalTexture(ShineMask1Id);
        var t2 = Shader.GetGlobalTexture(ShineMask2Id);
        string dbg = $"[ShineDebug] from={(this == Live ? "TUNER (Apply Live)" : this == None ? "NONE (no preset)" : "world preset")} " +
                     $"mask1={(t1 != null ? t1.name : "null")} mask2={(t2 != null ? t2.name : "null")} " +
                     $"strength={rippleAreaShineStrength:F2} size1={rippleAreaShineSize1:F2} size2={rippleAreaShineSize2:F2} " +
                     $"crestWidth={rippleAreaShineCrestWidth:F2} rippleAreaCount={Shader.GetGlobalFloat("_RiverRippleAreaCount")} " +
                     $"upBrightness={rippleAreaUpBrightness:F2} play={Application.isPlaying}";
        if (dbg != s_shineDbgLast) { s_shineDbgLast = dbg; Debug.Log(dbg); }
    }

    private static string s_shineDbgLast;   // TEMP [ShineDebug]

    /// <summary>Field-by-field copy, so the tuner can load a preset without holding on to it.</summary>
    public void CopyFrom(RiverEdgeRippleSettings other)
    {
        if (other == null) return;

        overallSoftness = other.overallSoftness;

        spacing  = other.spacing;
        strength = other.strength;
        speed    = other.speed;
        width    = other.width;
        softness = other.softness;

        reachPercent    = other.reachPercent;
        bevel           = other.bevel;
        distortStrength = other.distortStrength;
        distortScale    = other.distortScale;
        distortionSpeed = other.distortionSpeed;
        driftAlongLines = other.driftAlongLines;

        secondDistortStrength = other.secondDistortStrength;
        secondDistortScale    = other.secondDistortScale;
        secondDistortionSpeed = other.secondDistortionSpeed;

        poolSpacing         = other.poolSpacing;
        poolReach           = other.poolReach;
        poolSpeed           = other.poolSpeed;
        poolDistortStrength = other.poolDistortStrength;
        poolDistortScale    = other.poolDistortScale;
        poolDistortionSpeed = other.poolDistortionSpeed;
        poolWidth           = other.poolWidth;
        poolSecondDistortStrength = other.poolSecondDistortStrength;
        poolSecondDistortScale    = other.poolSecondDistortScale;
        poolSecondDistortionSpeed = other.poolSecondDistortionSpeed;
        joinOverlap         = other.joinOverlap;


        grainStrength = other.grainStrength;
        grainSize     = other.grainSize;
        grainAlpha    = other.grainAlpha;
        grainAlphaInner = other.grainAlphaInner;
        grainAlphaRadius = other.grainAlphaRadius;

        waveBandStrength        = other.waveBandStrength;
        waveBandAngle           = other.waveBandAngle;
        waveBandFrequency       = other.waveBandFrequency;
        waveBandSpeed           = other.waveBandSpeed;
        waveBandWidth           = other.waveBandWidth;
        waveBandSoftness        = other.waveBandSoftness;
        waveBandWaviness        = other.waveBandWaviness;
        waveBandWavinessScale   = other.waveBandWavinessScale;
        waveBandMeanderStrength = other.waveBandMeanderStrength;
        waveBandMeanderScale    = other.waveBandMeanderScale;
        waveBandGrainStrength   = other.waveBandGrainStrength;
        waveBandGrainSize       = other.waveBandGrainSize;
        waveBandBoatDistort     = other.waveBandBoatDistort;
        waveBandBoatReach       = other.waveBandBoatReach;
        waveBandBoatBevel       = other.waveBandBoatBevel;
        waveBandBoatScale       = other.waveBandBoatScale;
        waveBandBoatSpread      = other.waveBandBoatSpread;
        waveBandBoatAhead       = other.waveBandBoatAhead;
        waveBandDisturbStrength = other.waveBandDisturbStrength;
        waveBandDisturbScale    = other.waveBandDisturbScale;
        grainRippleRock          = other.grainRippleRock;
        grainRippleCarry         = other.grainRippleCarry;
        grainRippleCarryCycle    = other.grainRippleCarryCycle;
        waveBandRippleRock       = other.waveBandRippleRock;
        waveBandRippleCarry      = other.waveBandRippleCarry;
        waveBandRippleCarryCycle = other.waveBandRippleCarryCycle;
        waveBandBumpStrength    = other.waveBandBumpStrength;
        // A copy, not the same curve: shared, editing the tuner's would edit the preset's on disk.
        waveBandBumpShape       = CopyCurve(other.waveBandBumpShape);

        rippleAreaUpBrightness   = other.rippleAreaUpBrightness;
        rippleAreaDownBrightness = other.rippleAreaDownBrightness;
        rippleAreaNormalStrength = other.rippleAreaNormalStrength;
        rippleAreaNormalSoftness = other.rippleAreaNormalSoftness;
        rippleAreaShineMask1      = other.rippleAreaShineMask1;
        rippleAreaShineSize1      = other.rippleAreaShineSize1;
        rippleAreaShineMask2      = other.rippleAreaShineMask2;
        rippleAreaShineSize2      = other.rippleAreaShineSize2;
        rippleAreaShineStrength   = other.rippleAreaShineStrength;
        rippleAreaShineCrestWidth = other.rippleAreaShineCrestWidth;

        distanceSoftenAmount  = other.distanceSoftenAmount;
        distanceSoftenRadius  = other.distanceSoftenRadius;
        distanceSoftenFeather = other.distanceSoftenFeather;

        blockSize      = other.blockSize;
        blocksOnScreen = other.blocksOnScreen;
        lowResStyle    = other.lowResStyle;
        scatterGrain   = other.scatterGrain;
    }
}
