using System;
using UnityEngine;

/// <summary>
/// The boat's shape, as a Boat Design Preset holds it — every size the procedural boat is built
/// from (<see cref="BoatDesignBuilder"/>), and how finely each part is built.
///
///            (O)            <- head, on the stem neck
///             |
///   o----[ (  ) ]----o      <- hands on the arms, out of the shoulder's inset hole
///        [      ]           <- stem
///       /        \          <- ramp, from the centre circle on the deck in to the stem
///  <|==|__________|==|>     <- back point, rim (round a sunk deck), front point
///    \______________/       <- hull
///
/// Sizes are in the boat's own space: Y up, the front toward +Z, the bottom of the hull at
/// Y = 0 (raised by the Height Offset) and the middle of the boat at X = Z = 0; the Overall Scale
/// scales the lot about the bottom of the hull. Nothing is sized from anything else — every
/// part keeps the size it is given; a size is only ever held back where the part could not be
/// built at all past it, and the tooltip says where.
/// </summary>
[Serializable]
public class BoatDesign
{
    [Header("Overall")]
    [Tooltip("Scales the whole boat — every part, about the bottom of the hull. 1 = the sizes below as they are. " +
             "The stone keeps its own size; Boat Stone Scale sizes that.")]
    [Min(0.001f)] public float boatOverallScale = 1f;

    [Tooltip("Moves the whole boat up — down when below 0 — in the same units as the sizes below, " +
             "after the Overall Scale.")]
    public float boatHeightOffset = 0f;

    [Header("Hull")]
    [Tooltip("Width of the boat across, at its widest — the middle.")]
    [Min(0.001f)] public float boatWidth = 0.11f;

    [Tooltip("Height of the hull, from its bottom to the top of the rim.")]
    [Min(0.001f)] public float boatHeight = 0.045f;

    [Tooltip("Length of the boat, from the back point's tip to the front point's tip.")]
    [Min(0.001f)] public float boatLength = 0.23f;

    [Header("Rim")]
    [Tooltip("How thick the rim is — its flat top, from the hull's outside in to the deck. " +
             "The deck sits inside it, at the rim's bottom.")]
    [Min(0f)] public float boatRimWidth = 0.008f;

    [Tooltip("How tall the rim stands — the straight-up band round the top of the hull, from the " +
             "deck up. Never more than the Boat Height.")]
    [Min(0f)] public float boatRimHeight = 0.012f;

    [Header("Points")]
    [Tooltip("Length of the triangular cap on the front of the rim, out to the tip. Front and Back " +
             "Point Lengths together are held just short of the Boat Length.")]
    [Min(0f)] public float boatFrontPointLength = 0.03f;

    [Tooltip("Length of the triangular cap on the back of the rim, out to the tip. Front and Back " +
             "Point Lengths together are held just short of the Boat Length.")]
    [Min(0f)] public float boatBackPointLength = 0.02f;

    [Header("Mast")]
    [Tooltip("Radius of the circle on the deck the mast stands in — the foot of the ramp.")]
    [Min(0.001f)] public float boatCenterRadius = 0.022f;

    [Tooltip("Height of the ramp, flaring from the Center Radius on the deck in to the stem. " +
             "0 = no ramp, and the stem stands straight on the deck.")]
    [Min(0f)] public float boatMastRamp = 0.008f;

    [Tooltip("Height of the stem, from the top of the ramp up to the shoulder.")]
    [Min(0f)] public float boatMastStemHeight = 0.035f;

    [Tooltip("Radius of the stem, and of the shoulder on top of it.")]
    [Min(0.001f)] public float boatMastStemRadius = 0.013f;

    [Tooltip("Height of the shoulder — the band on top of the stem that the arms come out of.")]
    [Min(0.001f)] public float boatMastShoulderSegment = 0.02f;

    [Tooltip("Radius of the round hole running through the shoulder, side to side, that the arms " +
             "come out of. 0 = no hole. Never more than fits inside the shoulder.")]
    [Min(0f)] public float boatMastShoulderInsetHoleRadius = 0.007f;

    [Tooltip("Radius of each arm.")]
    [Min(0.001f)] public float boatMastArmRadius = 0.003f;

    [Tooltip("Length of each arm, from the side of the shoulder out to the middle of its hand.")]
    [Min(0f)] public float boatMastArmLength = 0.03f;

    [Tooltip("Radius of the ball on the end of each arm.")]
    [Min(0.001f)] public float boatMastHandRadius = 0.006f;

    [Header("Top")]
    [Tooltip("What sits on top of the shoulder: the thin stem neck and the ball on it, or a soul fish. " +
             "Either turns with the shoulder.")]
    public BoatTop boatMastTop = BoatTop.NeckAndHead;

    [Tooltip("Radius of the thin stem neck rising from the top of the shoulder to the head.")]
    [Min(0.001f)] public float boatMastStemNeckRadius = 0.003f;

    [Tooltip("Height of the stem neck, from the top of the shoulder to where it meets the head.")]
    [Min(0f)] public float boatMastStemNeckHeight = 0.02f;

    [Tooltip("Radius of the ball on top. It sits where the neck's top edge meets it, so the neck " +
             "runs into it with no ledge and no gap.")]
    [Min(0.001f)] public float boatMastHeadRadius = 0.009f;

    [Tooltip("Radius of the soul fish's ball head (when the Top is Soul Fish).")]
    [Min(0.001f)] public float soulFishHeadRadius = 0.007f;

    [Tooltip("Radius of the soul fish's body where it meets the head — the narrow end of the cone. " +
             "Never more than the Soul Fish Head Radius.")]
    [Min(0.001f)] public float soulFishNeckRadius = 0.0035f;

    [Tooltip("Length of the soul fish's body, from the flat tail end up to where it meets the head.")]
    [Min(0f)] public float soulFishBodyLength = 0.033f;

    [Tooltip("Radius of the soul fish's flat tail end — the wide end of the cone.")]
    [Min(0.001f)] public float soulFishTailRadius = 0.01f;

    [Tooltip("Height of the soul fish's flat tail end above the top of the shoulder. 0 = standing on it.")]
    public float soulFishHeight = 0f;

    [Tooltip("How far the soul fish is turned round the mast, in degrees — where its stone grain and seams fall.")]
    public float soulFishFacing = 0f;

    [Header("Soul Fish Material + Light")]
    [Tooltip("How the soul fish looks — its colour, normal map, crease glow and face — tuned in the Soul Fish " +
             "Material Tuner. Empty = that tuner's defaults.")]
    public SoulFishPreset soulFishPreset;

    // The material carrying SoulFishShader, which the Soul Fish Preset's values are written onto.
    // Not drawn: the Soul Fish Preset row took its place. Empty = the boat's Material.
    [HideInInspector] public Material soulFishMaterial;

    [Tooltip("Radius of the light the soul fish gives off from the middle of its head, in metres in the world " +
             "(the Overall Scale doesn't change it). It is one of the instanced lights, like a street light: " +
             "it lights the boat and the stone, landscape and fog round it. 0 = no light. Only when the Top is Soul Fish.")]
    [Min(0f)] public float soulFishLightRadius = 1.5f;

    [Tooltip("Which soul the boat's soul fish is. Picking one claims it, as a pool's soul slots do, so no " +
             "level or pool is handed it too; the soul it replaces is freed.")]
    public SoulData soulFishSoul;

    [Header("Stone")]
    [Tooltip("Which of the NomKabar Structure Material Tuner's stone types the boat wears — every part but the " +
             "soul fish, which takes the tuner's Boat Soul Fish Designation. " +
             "Shows once the Boat Design Model's Material is the river material.")]
    [StoneTypeOnly] public StoneFaceKind boatStoneType = StoneFaceKind.D;

    [Tooltip("Scale of the stone on the boat — its grain, decals, normal maps and seam widths together. " +
             "1 = the sizes the stone type has; below 1 smaller, above 1 bigger.")]
    [Min(0.01f)] public float boatStoneScale = 1f;

    [Tooltip("The boat's own material, tuned in the Boat Material Tuner: its own stone, in place of the Boat " +
             "Stone Type, and the soul fish's light baked onto it. The light shows once the Boat Design Model's " +
             "Material is LevelSelectBoatMat. Empty = the Boat Stone Type and no soul light.")]
    public BoatMaterialPreset boatMaterialPreset;

    [Header("Complexity")]
    [Tooltip("Steps along each side of the hull, the rim and the deck, from the back point to the front point.")]
    [Min(1)] public int hullStepsAlong = 32;

    [Tooltip("Steps down the hull's curve, from the rim to the bottom.")]
    [Min(1)] public int hullStepsDown = 12;

    [Tooltip("Sides round the ramp, the stem, the shoulder and its top. Rounded to a multiple of 4, " +
             "so the shoulder's hole sits square between them.")]
    [Min(4)] public int mastSides = 24;

    [Tooltip("Steps up each side edge of the shoulder, beside its hole.")]
    [Min(1)] public int shoulderStepsUp = 3;

    [Tooltip("Rings between the edge of the shoulder's hole and the edges of the shoulder.")]
    [Min(1)] public int shoulderHoleRings = 3;

    [Tooltip("Sides round each arm, the stem neck and the soul fish's body.")]
    [Min(3)] public int armSides = 12;

    [Tooltip("Sides round the hands, the head and the soul fish's head.")]
    [Min(3)] public int ballSides = 16;

    [Tooltip("Rings from top to bottom of the hands, the head and the soul fish's head.")]
    [Min(2)] public int ballRings = 12;

    /// <summary>A copy — nothing is shared with this one.</summary>
    public BoatDesign Clone() => (BoatDesign)MemberwiseClone();
}

/// <summary>What sits on top of the boat's shoulder.</summary>
public enum BoatTop
{
    NeckAndHead,
    SoulFish,
}
