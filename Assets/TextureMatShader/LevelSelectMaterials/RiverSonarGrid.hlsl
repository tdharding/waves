// River Sonar Grid — TEST. A 3D sonar lattice drawn inside the level select's river water.
//
// NO GRID MESH. For each pixel of water, the stretch of water behind it runs from the water
// surface (this pixel) down to whatever opaque thing the scene depth finds behind it: the river
// bed, a wall, a fish. Every lattice plane that stretch crosses is worked out exactly, and the grid
// lines on that plane are drawn where it is crossed. So the lines sit at real places in the water.
// They slide past each other as the camera moves, stop at the bed and at fish, and only ever
// appear where there is water, whatever shape the run, pool or lake is.
//
// THE LATTICE is world-fixed cubes of Cell Size: horizontal levels at every multiple of Cell Size in
// Y, and upright walls at every multiple in X and in Z, the same three kinds of plane the old
// SonarPlaneGenerator built as meshes (Horizontal / Vertical / CrossVertical).
//
// THE CIRCLE is measured flat (X/Z) from the boat at each crossing point, so the grid fills a
// cylinder of water around the boat. Radius 0 = no grid, and the water is left untouched.
//
// Goes on the water's colour, before River Water Grain, so the grain and White Fade go over it.
// Not in this test: the whirl pulling the grid in, and alpha (the grid only colours the water).
//
// Settings: RiverSonarGridTest (ScriptsData/SonarScripts), pushed every frame as globals.

#ifndef RIVER_SONAR_GRID_INCLUDED
#define RIVER_SONAR_GRID_INCLUDED

// Most lattice planes of ONE kind a pixel can cross. Water is shallow at level select scale,
// so this is only reached looking a long way across the water at a low angle.
#define RIVER_SONAR_GRID_MAX_PLANES 32

float4 _RiverSonarCentre;    // .xyz = the boat, the middle of the grid circle
float  _RiverSonarRadius;    // world units from the boat the grid reaches; 0 = off
float  _RiverSonarEdge;      // world units the circle's edge softens over, inside Radius
float  _RiverSonarCellSize;  // world size of one lattice cube
float  _RiverSonarLineWidth; // line half-width as a fraction of a cell (0..0.5)
float4 _RiverSonarColour;    // line colour; .a = how much it shows over the water

// The world position of the opaque surface behind this pixel. Same maths as River Water Depth.
float3 RiverSonarGrid_BehindPosition(float2 screenUV, float rawDepth)
{
#if !UNITY_REVERSED_Z
    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
#endif
    return ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
}

// World size of one screen pixel at this distance from the camera, for soft line edges.
float RiverSonarGrid_PixelSize(float distanceFromCamera)
{
    if (unity_OrthoParams.w > 0.5)
        return 2.0 * unity_OrthoParams.y / _ScreenParams.y;
    return distanceFromCamera * 2.0 / (abs(UNITY_MATRIX_P[1][1]) * _ScreenParams.y);
}

// How much of the boat's circle this point is in (flat X/Z distance).
float RiverSonarGrid_Circle(float3 p)
{
    float d    = length(p.xz - _RiverSonarCentre.xz);
    float edge = max(_RiverSonarEdge, 1e-5);
    return 1.0 - smoothstep(_RiverSonarRadius - edge, _RiverSonarRadius, d);
}

// Grid lines on one lattice plane. uv is the point's two in-plane coordinates in cells.
float RiverSonarGrid_Lines(float2 uv, float soft)
{
    float2 f       = frac(uv);
    float2 d       = min(f, 1.0 - f);
    float  nearest = min(d.x, d.y);
    float  w       = _RiverSonarLineWidth;
    return 1.0 - smoothstep(w - soft, w + soft, nearest);
}

// Every plane of one kind crossed between the surface (a) and what's behind (b). axis 0 = walls
// across X, 1 = horizontal levels, 2 = walls across Z. Planes are walked from the surface inward so
// the nearest are the ones kept if the cap is reached. clear = how much of the water is still
// free of lines; each crossing takes its share away.
void RiverSonarGrid_Planes(float3 a, float3 b, int axis, float3 cam, inout float clear)
{
    float cell = _RiverSonarCellSize;
    float s0 = (axis == 0 ? a.x : (axis == 1 ? a.y : a.z)) / cell;
    float s1 = (axis == 0 ? b.x : (axis == 1 ? b.y : b.z)) / cell;
    float span = s1 - s0;
    if (abs(span) < 1e-6) return;            // looking along this kind of plane: never crosses one

    float dir    = span > 0.0 ? 1.0 : -1.0;
    float kStart = dir > 0.0 ? ceil(s0) : floor(s0);

    [loop]
    for (int i = 0; i < RIVER_SONAR_GRID_MAX_PLANES; i++)
    {
        float t = (kStart + dir * i - s0) / span;
        if (t > 1.0) break;                  // past the bed

        float3 h  = lerp(a, b, t);
        float2 uv = (axis == 0 ? h.yz : (axis == 1 ? h.xz : h.xy)) / cell;
        float  soft = max(RiverSonarGrid_PixelSize(distance(cam, h)) / cell, 1e-4);

        float onLine = RiverSonarGrid_Lines(uv, soft) * RiverSonarGrid_Circle(h);
        clear *= 1.0 - onLine;
    }
}

void RiverSonarGrid_float(
    float4 In,
    float3 WorldPos,
    float4 ScreenPos,
    float  SceneDepthRaw,
    out float4 Out)
{
    Out = In;
#if !defined(SHADERGRAPH_PREVIEW)
    if (_RiverSonarRadius <= 0.0 || _RiverSonarCellSize <= 0.0) return;

    float3 behind = RiverSonarGrid_BehindPosition(ScreenPos.xy, SceneDepthRaw);
    float3 cam    = _WorldSpaceCameraPos;

    float clear = 1.0;
    RiverSonarGrid_Planes(WorldPos, behind, 0, cam, clear);
    RiverSonarGrid_Planes(WorldPos, behind, 1, cam, clear);
    RiverSonarGrid_Planes(WorldPos, behind, 2, cam, clear);

    float grid = (1.0 - clear) * saturate(_RiverSonarColour.a);
    Out = float4(lerp(In.rgb, _RiverSonarColour.rgb, grid), In.a);
#endif
}

void RiverSonarGrid_half(
    half4 In,
    half3 WorldPos,
    half4 ScreenPos,
    half  SceneDepthRaw,
    out half4 Out)
{
    float4 o;
    RiverSonarGrid_float(In, WorldPos, ScreenPos, SceneDepthRaw, o);
    Out = (half4)o;
}

#endif // RIVER_SONAR_GRID_INCLUDED
