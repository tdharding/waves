using UnityEngine;

/// <summary>
/// Anything that pushes fog away. Rocks, blocks, spline walls, the boat and lit street lights
/// are all the same thing wearing different numbers — a tight firm rock that fog wraps close
/// around, a small soft moving boat that fog eases aside for, a wide strong street light that
/// holds a clear space.
///
/// Registered with <see cref="FogFieldManager"/>. Nothing here knows what a rock is.
///
/// Repelling is the ONLY influence anything has on where fog is. Placement belongs to the arena
/// map and nothing else — a lamp pushes fog out of its pool, it never gathers fog to itself.
///
/// Because clearing is physical rather than scored, this interface is also the whole of the
/// "clear the fog" mechanic: light enough street lights along a stretch and the fog has nowhere
/// left to sit. Switch one off, its repeller goes with it, and fog creeps back on its own.
/// </summary>
public interface IFogRepeller
{
    /// <summary>
    /// World position at the waterline. The fog is a flat field, so .xz places it; .y is only
    /// tested against the Fog Map's height window around the fog plane.
    /// </summary>
    Vector3 RepelCentre { get; }

    /// <summary>The obstacle's own radius at the waterline.</summary>
    float RepelRadius { get; }

    /// <summary>
    /// Clear water kept beyond the radius. Fixed rather than scaled with size, so every rock
    /// gets a ring of the same width instead of big rocks getting enormous moats.
    ///
    /// Worth knowing: the clear radius does not simply add a gap. The spine is stretched around a bigger
    /// circle, so the same fog covers more ground and the mass thins. Raise body thickness with it.
    /// </summary>
    float RepelClearRadius { get; }

    /// <summary>
    /// How hard fog is pushed out. 1 pins the skeleton exactly on the repel radius; lower lets it
    /// press in, which suits a moving repeller like the boat where fog should lag and recover.
    ///
    /// May exceed 1. The global multiplier scales every repeller at once, so a value above 1 here
    /// is how one obstacle type reaches full push while the multiplier is held low for the rest.
    /// The product is what gets clamped, never this on its own.
    /// </summary>
    float RepelStrength { get; }

    /// <summary>
    /// Clear water the FRAGMENT MASK cuts, beyond the radius. Separate from the repel clearance
    /// on purpose: the push shapes fog around an obstacle and the mask decides where fog is
    /// allowed to be drawn, and those two want different distances. A wide gentle push with a
    /// tight mask gives fog that leans away from a rock and is cut cleanly at its edge; the
    /// reverse gives fog that barely reacts but keeps well clear.
    /// </summary>
    float MaskClearRadius { get; }

    /// <summary>How soft the mask's edge is, in world units. 0 is a hard cut.</summary>
    float MaskFeather { get; }

    bool RepelActive { get; }
}

/// <summary>
/// A repeller that stands up from a base to a top — a freestanding structure's column. The Fog
/// Map's height window tests the whole of that height, not one point: it counts when ANY part of
/// it, base to top, is within the window of the fog plane. A tall column standing in a channel
/// the fog passes over still counts once its top reaches the window.
/// </summary>
public interface IFogRepellerSpan
{
    /// <summary>World height of its base.</summary>
    float RepelBottomY { get; }

    /// <summary>World height of its top.</summary>
    float RepelTopY { get; }
}

/// <summary>
/// A repeller with a rim the fog has to be under to be held back — a river run's chain, whose
/// points sit on the run's rim top. In place of the Fog Map's height window: it counts while the
/// fog plane over it is below its rim top, and the fog passes straight over it once it rises
/// above.
/// </summary>
public interface IFogRepellerRim
{
    /// <summary>World height of the rim top, the highest point of the river there.</summary>
    float RimTopY { get; }
}
