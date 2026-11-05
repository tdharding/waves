using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// How far each soul route's band has drawn out, handed to the River Glow shader so the soul path
/// glow baked round a route comes up behind its band's front and nowhere ahead of it.
///
/// The bake (Bake Soul Path Glow, in the Level Select River Tuner) gives every route a slot and
/// keeps the routes in slot order on <see cref="LevelSelectLight.soulGlowRouteIds"/>; the shader
/// reads route N's front from slot N of <c>_SoulGlowFronts</c>.
///
/// Each soul juice tank's pool fill has a slot of its own after the routes' (<see cref="FillSlotId"/>):
/// its front is how far the fill has grown out from under the spout, so its glow spreads with it.
///
/// In play mode <see cref="TravellingSoulFishController"/> hands over its fronts every frame. Out
/// of play mode nothing draws out, so every route is shown whole — that is how the bake is seen
/// while it is being tuned. In play mode with no controller handing fronts over, none shows.
/// </summary>
public static class SoulPathGlow
{
    /// <summary>Most routes the bake keeps. Must match SOULGLOW_MAX_ROUTES in RiverGlow.hlsl.</summary>
    public const int MaxRoutes = 32;

    // Past the end of any route, and before the start of any.
    private const float Whole  = 1e9f;
    private const float NotYet = -1e9f;

    private static readonly int     FrontsId = Shader.PropertyToID("_SoulGlowFronts");
    private static readonly float[] Fronts   = new float[MaxRoutes];

    // 1 where the slot is a tank's pool fill (lit by the light's Pool Glow Strength), 0 a route.
    private static readonly int     IsPoolId = Shader.PropertyToID("_SoulGlowIsPool");
    private static readonly float[] IsPool   = new float[MaxRoutes];
    private const string FillPrefix = "fill:";

    private static IReadOnlyDictionary<string, float> _fronts;
    private static IReadOnlyDictionary<string, float> _fills;
    private static int _frontsFrame = -1;

    /// <summary>The slot id the bake gives the pool fill of the soul juice tank on this pool node.</summary>
    public static string FillSlotId(string poolNodeId) => FillPrefix + poolNodeId;

    /// <summary>
    /// Every open route's band front, in world units along the route, keyed by route id, and every
    /// filling or filled tank's pool fill radius, world units, keyed by <see cref="FillSlotId"/>.
    /// Called every frame by the controller; a route or tank missing from them shows no glow.
    /// </summary>
    public static void SetFronts(IReadOnlyDictionary<string, float> fronts, IReadOnlyDictionary<string, float> fills)
    {
        _fronts      = fronts;
        _fills       = fills;
        _frontsFrame = Time.frameCount;
        PushFronts(LevelSelectLight.Current);
    }

    /// <summary>
    /// Publishes the fronts, by the slots <paramref name="light"/>'s bake gave the routes. Every
    /// frame, the whole array, the same length each time — a bare global array keeps the length
    /// it was first sent with.
    /// </summary>
    public static void PushFronts(LevelSelectLight light)
    {
        bool driven = Application.isPlaying && _fronts != null && Time.frameCount - _frontsFrame <= 1;
        var  ids    = light != null ? light.soulGlowRouteIds : null;

        for (int i = 0; i < MaxRoutes; i++)
        {
            string slotId = ids != null && i < ids.Count ? ids[i] : null;
            IsPool[i] = slotId != null && slotId.StartsWith(FillPrefix) ? 1f : 0f;

            if (!driven)
            {
                Fronts[i] = Application.isPlaying ? NotYet : Whole;
                continue;
            }

            Fronts[i] = slotId != null && (_fronts.TryGetValue(slotId, out float front) ||
                                           _fills != null && _fills.TryGetValue(slotId, out front)) ? front : NotYet;
        }

        Shader.SetGlobalFloatArray(FrontsId, Fronts);
        Shader.SetGlobalFloatArray(IsPoolId, IsPool);
    }
}
