// The boat light's pool alone — where the boat is, the light's numbers, and how much of the pool
// a point is in. Split out of LevelSelectBoatLight.hlsl (2026-12-06) so LevelSelectReflection.hlsl
// can brighten the reflections inside the pool without taking in the instanced lights too (the
// wave water is at DX11's sampler limit). Both include this; it is guarded.
//
// All bare $Globals: the settings pushed by LevelSelectLight.Push(), the boat's position by
// LevelSelectBoatToShaders. No light in the scene → all 0 → no pool.

#ifndef LEVEL_SELECT_BOAT_LIGHT_POOL_INCLUDED
#define LEVEL_SELECT_BOAT_LIGHT_POOL_INCLUDED

// xyz where the boat is drawn. (The water's boat-centred effects measure from this; the light
// does not — it has its own centre below.)
float4 _LevelSelectBoatPosition;

// The light's own centre (2026-12-06): xyz the middle of the soul fish's head, w how lit the
// soul is, 0 to 1 — it goes out as a knocked-off soul sinks and comes back on when it is
// returned. Pushed by LevelSelectBoatToShaders (a boat with no soul fish: the hull, w 1).
float4 _LevelSelectBoatLightCentre;

// x Radius, y Softness, z Strength, w Facing Strength.
float4 _LevelSelectBoatLight;

// rgb the light's colour.
float4 _LevelSelectBoatLightColour;

// The pool's shape alone: 1 within Radius of the soul, fading to 0 over Softness past it —
// all of it times how lit the soul is.
float LevelSelectBoatLightPool(float3 worldPos)
{
    float dist   = length(_LevelSelectBoatLightCentre.xyz - worldPos);
    float radius = max(_LevelSelectBoatLight.x, 0.0);
    return (1.0 - smoothstep(radius, radius + max(_LevelSelectBoatLight.y, 1e-4), dist))
         * saturate(_LevelSelectBoatLightCentre.w);
}

#endif
