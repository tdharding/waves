// The soul zone drawn along a soul route on the level-select water — the band the travelling
// fish swim in. It draws out along the route from its origin when the souls are released, and
// the fish follow behind its front.
//
// The arena's SoulFishWaveMask with the noise taken out: a clean band, soft over its outer edge,
// with the same path-space UV so its grain flows down the route and bends round its corners.
// Its own globals, never the arena's _SoulFish* ones — a global outlives the scene that set it,
// so sharing them would leave the arena's zones painted over the map and the map's over the arena.
//
// Published every frame by TravellingSoulFishController (the points) and by
// RiverSoulZoneSettings through ApplyAesthetics (the look, from the river water preset). Bare
// $Globals: nothing on disk remembers them and a shader reimport empties them, so the every-frame
// push is what brings them back.
//
// Packed points, one flat array shared by every route (a route is a consecutive run of points):
//   .xz = world position on the centre of the river
//   .y  = half-width of the band here (the route's Band Width)
//   .w  = ±(1 + arc length along the route to this point)
//         sign: positive = joins the next point, negative = last point of its route
// A souls pool tower's bowl is one lone point (.w negative) — a disc .y wide filling its water.
#define TRAVELZONE_MAX_POINTS 256

// The soul juice pouring from a tank's tap: an upright column the zone covers in full, its grain
// running down it. Tops .xyz = the spout (the top of the flow), .w = its radius there; Bottoms =
// the y it has poured down to; TipRadii = its radius there — it widens or narrows evenly between
// the two (the tap's Radius at Bottom). Published every frame by TravellingSoulFishController.
#define TRAVELZONE_MAX_FLOWS 8

// The soul juice tanks' discs come first in the points, one each: TankCount of them have a look
// of their own (the tap's Pool Fill once the pool fills) in place of the zone's — x brightness,
// y grain size, z grain strength, w grain speed. TankFills alongside: x where the disc's soft
// edge begins (0..1 of its radius — the Pool Fill's Edge Softness, or the zone's Fade Start
// before it fills), y the full radius the pool fill reaches (world units): above 0 the grain
// spreads out in circles from the disc's middle — under the spout — in place of scrolling.
// Must match MaxZoneTanks in TravellingSoulFishController.
#define TRAVELZONE_MAX_TANKS 8

float4 _TravelSoulZonePositions[TRAVELZONE_MAX_POINTS];
float  _TravelSoulZoneCount;
float4 _TravelSoulZoneTankLooks[TRAVELZONE_MAX_TANKS];
float4 _TravelSoulZoneTankFills[TRAVELZONE_MAX_TANKS];
float  _TravelSoulZoneTankCount;

float4 _TravelSoulZoneFlowTops[TRAVELZONE_MAX_FLOWS];
float  _TravelSoulZoneFlowBottoms[TRAVELZONE_MAX_FLOWS];
float  _TravelSoulZoneFlowTipRadii[TRAVELZONE_MAX_FLOWS];
float  _TravelSoulZoneFlowCount;
float  _TravelSoulZoneStrength;   // master multiplier; 0 hides the band
float  _TravelSoulZoneFadeStart;  // 0..1 of the half-width where the soft edge begins
float  _TravelSoulZoneWidth;      // multiplier on every route's Band Width (the river tuner's Width)
float  _TravelSoulZoneBrightness; // multiplier on Colour's rgb only — coverage (alpha, Mask) untouched
float4 _TravelSoulZoneBaseColour; // the colour under the grain (rgb only)

float  _TravelSoulZoneGrainSize;     // world units per grain cell; 0 = no grain
float  _TravelSoulZoneGrainStrength; // how far the grain lifts the base colour towards white, 0..1; 0 = no grain
float  _TravelSoulZoneScrollSpeed;   // world units per second the grain flows down the route

// Each tap's waterfall has a look of its own (its tank's Tap Waterfall), one per flow: x grain
// size, y grain strength, z world units per second the grain runs down it, w brightness.
// FlowColours = its base colour (rgb only).
float4 _TravelSoulZoneFlowLooks[TRAVELZONE_MAX_FLOWS];
float4 _TravelSoulZoneFlowColours[TRAVELZONE_MAX_FLOWS];

// The band's middle swung from side to side of the route's line along it, an even wave:
// x how far either side (world units; 0 = straight), y the distance along the route per swing.
float4 _TravelSoulZoneMeander;

// The outer path: a wider copy of the band round it, same look and soft edge. x how far it reaches
// past the band's edge on each side (world units; 0 = none), y its strength beside the band's, 0..1.
// Routes and Soul Fish Area rings only — the bowl and pool discs have none.
float4 _TravelSoulZoneOuter;

// The river stone's gradient noise (RiverRunShading.hlsl), copied under its own names so both
// can sit in one graph: the same hash and quintic fade as the Gradient Noise node, about zero.
float2 TravelZoneNoiseDir(float2 p)
{
    p = fmod(p, 289.0);
    float x = fmod((34.0 * p.x + 1.0) * p.x, 289.0) + p.y;
    x = fmod((34.0 * x + 1.0) * x, 289.0);
    x = frac(x / 41.0) * 2.0 - 1.0;
    return normalize(float2(x - floor(x + 0.5), abs(x) - 0.5));
}

float TravelZoneGradientNoise(float2 p)
{
    float2 ip = floor(p);
    float2 fp = frac(p);

    float d00 = dot(TravelZoneNoiseDir(ip),                    fp);
    float d01 = dot(TravelZoneNoiseDir(ip + float2(0.0, 1.0)), fp - float2(0.0, 1.0));
    float d10 = dot(TravelZoneNoiseDir(ip + float2(1.0, 0.0)), fp - float2(1.0, 0.0));
    float d11 = dot(TravelZoneNoiseDir(ip + float2(1.0, 1.0)), fp - float2(1.0, 1.0));

    fp = fp * fp * fp * (fp * (fp * 6.0 - 15.0) + 10.0);
    return lerp(lerp(d00, d10, fp.x), lerp(d01, d11, fp.x), fp.y);
}

// How far the grain lifts the colour towards white at a path-space UV: 0 with no grain.
float TravelZoneGrainLift(float2 uv, float size, float strength, float speed)
{
    if (size <= 0.0 || strength <= 0.0) return 0.0;
    float2 p = float2(uv.x - _Time.y * speed, uv.y) / size;
    return saturate(TravelZoneGradientNoise(p) + 0.5) * saturate(strength);
}

// The same lift, the grain spreading out in circles from a middle instead of scrolling: laid out
// by distance out (moving outward at speed) and round (cells as wide as they are long at reach,
// narrower in towards the middle), so each fleck travels straight out and widens as it goes.
// Round the middle is read twice, the jump in the angle on opposite sides (-x, +x), each faded to
// nothing at its own jump and the two kept to one noise's contrast, so there's no seam.
float TravelZoneSpreadLift(float2 offset, float reach, float size, float strength, float speed)
{
    if (size <= 0.0 || strength <= 0.0) return 0.0;

    float d       = length(offset);
    float outward = (d - _Time.y * speed) / size;
    float around  = reach / size;   // cells per radian

    float wA = d > 1e-5 ? 0.5 + 0.5 * offset.x / d : 0.5;   // 0 at -x, where atan2 jumps
    float wB = 1.0 - wA;                                     // 0 at +x, where the flipped one jumps
    float nA = TravelZoneGradientNoise(float2(outward, atan2( offset.y,  offset.x) * around));
    float nB = TravelZoneGradientNoise(float2(outward, atan2(-offset.y, -offset.x) * around + 37.0));
    float n  = (nA * wA + nB * wB) / max(sqrt(wA * wA + wB * wB), 1e-4);

    return saturate(n + 0.5) * saturate(strength);
}

// Mask   : 0..1 coverage of the band (already times Strength)
// PathUV : x = distance along the route, y = signed distance across it — world units, unscrolled
// Colour : the base colour, lightened by the grain, scrolling along the route, times Mask (alpha included)
void TravellingSoulZone_float(
    float3 WorldPos,
    out float  Mask,
    out float2 PathUV,
    out float4 Colour)
{
    int   count = min((int)_TravelSoulZoneCount, TRAVELZONE_MAX_POINTS);
    float width = max(_TravelSoulZoneWidth, 0.0001);

    float meanderWidth = max(_TravelSoulZoneMeander.x, 0.0);
    float meanderSpace = max(_TravelSoulZoneMeander.y, 0.1);

    float outerWidth    = max(_TravelSoulZoneOuter.x, 0.0);
    float outerStrength = saturate(_TravelSoulZoneOuter.y);

    // Nearest point of any route, as a fraction of the band's half-width there: 0 = centre, 1 = edge.
    // bestOuterT the same against the outer path's half-width.
    float  bestT      = 1e9;
    float  bestOuterT = 1e9;
    float2 bestUV     = float2(0.0, 0.0);

    // The same split two ways, for the look: the nearest tank disc (its own look and UV), and
    // the nearest of everything else.
    int    tankCount  = min((int)_TravelSoulZoneTankCount, TRAVELZONE_MAX_TANKS);
    float  bestTankT  = 1e9;
    float4 tankLook   = float4(0.0, 0.0, 0.0, 0.0);
    float4 tankFill   = float4(0.0, 0.0, 0.0, 0.0);
    float2 tankUV     = float2(0.0, 0.0);
    float2 tankOffset = float2(0.0, 0.0);   // from the disc's middle, for the grain spreading out
    float  bestOtherT = 1e9;
    float2 otherUV    = float2(0.0, 0.0);

    // Inside a tap's flow: covered in full. Its UV runs down the flow and round it, so the grain
    // pours down. A little wider than the flow, since its faces cut in between their corners, and
    // a little below it, so the spot it lands on is covered too.
    int  flowCount = min((int)_TravelSoulZoneFlowCount, TRAVELZONE_MAX_FLOWS);
    bool inFlow    = false;
    int  flowIndex = 0;
    for (int f = 0; f < TRAVELZONE_MAX_FLOWS; f++)
    {
        if (f >= flowCount) break;

        float4 top    = _TravelSoulZoneFlowTops[f];
        float  bottom = _TravelSoulZoneFlowBottoms[f];
        float  down   = saturate((top.y - WorldPos.y) / max(top.y - bottom, 0.0001));
        float  r      = max(lerp(top.w, _TravelSoulZoneFlowTipRadii[f], down), 0.0001);
        float2 pa     = WorldPos.xz - top.xz;
        if (length(pa) <= r * 1.1 &&
            WorldPos.y <= top.y && WorldPos.y >= bottom - r)
        {
            inFlow     = true;
            flowIndex  = f;
            bestT      = 0.0;
            bestOuterT = 0.0;
            bestUV     = float2(top.y - WorldPos.y, atan2(pa.y, pa.x) * r);
            break;
        }
    }

    for (int i = 0; i < TRAVELZONE_MAX_POINTS; i++)
    {
        if (inFlow || i >= count) break;

        float4 P = _TravelSoulZonePositions[i];
        float  r = max(P.y * width, 0.0001);
        float  s = abs(P.w) - 1.0;

        float2 pa = WorldPos.xz - P.xz;

        if (P.w > 0.0 && i < count - 1)
        {
            float2 ba      = _TravelSoulZonePositions[i + 1].xz - P.xz;
            float  segLen2 = dot(ba, ba);
            if (segLen2 > 1e-8)
            {
                float segLen = sqrt(segLen2);
                float h      = saturate(dot(pa, ba) / segLen2);
                float ds     = length(pa - ba * h);
                float crossZ = ba.x * pa.y - ba.y * pa.x;   // > 0 = left of travel
                float along  = s + h * segLen;

                // Across from the band's middle, which the meander swings off the line.
                float across = (crossZ >= 0.0 ? ds : -ds)
                             - meanderWidth * sin(6.28318530718 * along / meanderSpace);

                // The width eases from this point's to the next one's, so two routes of different
                // Band Width meeting at a shared stretch do not step.
                float rSeg = lerp(r, max(_TravelSoulZonePositions[i + 1].y * width, 0.0001), h);
                float t    = abs(across) / rSeg;
                bestOuterT = min(bestOuterT, abs(across) / (rSeg + outerWidth));
                if (t < bestOtherT)
                {
                    bestOtherT = t;
                    otherUV    = float2(along, across);
                }

                if (t < bestT)
                {
                    bestT  = t;
                    bestUV = float2(along, across);
                }
                continue;
            }
        }

        // A lone point: a souls pool tower's bowl filled with the zone, or a route that is only
        // one point so far — the moment it starts drawing. Its UV is the offset from the point,
        // so the grain still lies across the disc and flows over it.
        float tPoint = length(pa) / r;
        float2 pointUV = float2(s + pa.x, pa.y);
        if (i < tankCount)
        {
            if (tPoint < bestTankT)
            {
                bestTankT  = tPoint;
                tankLook   = _TravelSoulZoneTankLooks[i];
                tankFill   = _TravelSoulZoneTankFills[i];
                tankUV     = pointUV;
                tankOffset = pa;
            }
        }
        else if (tPoint < bestOtherT)
        {
            bestOtherT = tPoint;
            otherUV    = pointUV;
        }

        if (tPoint < bestT)
        {
            bestT  = tPoint;
            bestUV = float2(s + pa.x, pa.y);
        }
    }

    // The band, and round it the outer path with the same soft edge at its own strength; where
    // they overlap the stronger shows. A tank's disc has a soft edge of its own (the pool fill's
    // Edge Softness) — kept just short of 1 so a hard edge never divides by nothing.
    float fadeStart = saturate(_TravelSoulZoneFadeStart);
    float tankFade  = min(saturate(tankFill.x), 0.999);
    float tankCover = 1.0 - smoothstep(tankFade, 1.0, bestTankT);
    float inner     = inFlow ? 1.0 : max(1.0 - smoothstep(fadeStart, 1.0, bestOtherT), tankCover);
    float outer     = outerWidth > 0.0 ? (1.0 - smoothstep(fadeStart, 1.0, bestOuterT)) * outerStrength : 0.0;
    Mask   = max(inner, outer) * _TravelSoulZoneStrength;
    PathUV = bestUV;

    // The grain only lightens: it lifts the base colour towards white and never below it, so the
    // base colour is the darkest the band gets. Scrolled down the route in path space, so it
    // bends round the corners. A waterfall's own look in place of the band's.
    float4 flowLook = _TravelSoulZoneFlowLooks[flowIndex];
    float3 colour   = inFlow ? _TravelSoulZoneFlowColours[flowIndex].rgb : _TravelSoulZoneBaseColour.rgb;
    float  lift;
    float  brightness;
    if (inFlow)
    {
        lift       = TravelZoneGrainLift(bestUV, flowLook.x, flowLook.y, flowLook.z);
        brightness = flowLook.w;
    }
    else
    {
        // A tank's pool fill in its own look, everything else in the zone's: blended by how much
        // each covers here, so a route running out of a filled pool doesn't step.
        float otherCover = max(1.0 - smoothstep(fadeStart, 1.0, bestOtherT), outer);
        float covers     = tankCover + otherCover;
        float tankShare  = covers > 1e-4 ? tankCover / covers : 0.0;

        float zoneLift = tankShare < 1.0
                       ? TravelZoneGrainLift(tankShare > 0.0 ? otherUV : bestUV, _TravelSoulZoneGrainSize,
                                             _TravelSoulZoneGrainStrength, _TravelSoulZoneScrollSpeed)
                       : 0.0;
        // A filled pool's grain spreads out in circles from under the spout; before it fills, it
        // scrolls like the zone's.
        float poolLift = tankShare <= 0.0 ? 0.0
                       : tankFill.y > 0.0
                       ? TravelZoneSpreadLift(tankOffset, tankFill.y, tankLook.y, tankLook.z, tankLook.w)
                       : TravelZoneGrainLift(tankUV, tankLook.y, tankLook.z, tankLook.w);
        lift       = lerp(zoneLift, poolLift, tankShare);
        brightness = lerp(_TravelSoulZoneBrightness, tankLook.x, tankShare);
    }
    colour = lerp(colour, float3(1.0, 1.0, 1.0), lift);

    Colour = float4(colour * brightness, 1.0) * Mask;
}

// Half variant — Shader Graph appends _float or _half depending on node/graph precision, and a
// File custom function must provide whichever it asks for.
void TravellingSoulZone_half(
    half3 WorldPos,
    out half  Mask,
    out half2 PathUV,
    out half4 Colour)
{
    float  m;
    float2 uv;
    float4 c;
    TravellingSoulZone_float(WorldPos, m, uv, c);
    Mask   = m;
    PathUV = uv;
    Colour = c;
}
