// How deep the level select's river water is, and the colour that gives it.
//
// MEASURED STRAIGHT DOWN. The river bed behind each pixel of water is found from the scene depth
// and put back into the world, and the depth is simply how far that bed point sits below the water
// surface. So a spot of water reads the same depth whichever way the camera looks at it.
//
// This replaces Depth Fade Basic on the river water. That one measured how far the camera's sight
// line travelled through the water instead, so shallow water looked deep whenever the camera
// looked across it at a low angle, and changed as the camera moved.
//
// THE COLOUR IS LAID ON LIKE A NORMAL LAYER, not an overlay: from Depth Start down to Depth the
// water fades from its own colour to the Depth Colour, and Depth Opacity is how much of it shows.
// It goes on to the water's own colour only — the lines, wave bands, boat wake and soul fish are
// all added over it afterwards, so deep water keeps them.
//
// Settings: Level Select River Tuner > Depth (RiverDepthSettings), pushed every frame as globals.

#ifndef RIVER_WATER_DEPTH_INCLUDED
#define RIVER_WATER_DEPTH_INCLUDED

float  _RiverDepthStart;   // metres below the surface where the Depth Colour begins
float  _RiverDepth;        // metres below the surface where it is at full
float4 _RiverDepthColour;  // what deep water turns into
float  _RiverDepthOpacity; // how much of it shows; 0 = the water is untouched

// The world position of whatever opaque surface is behind this pixel — the river bed.
// RawDepth comes from a Scene Depth node (Raw) in the subgraph; that node is also what makes
// Shader Graph give this shader the camera depth texture at all.
float3 RiverWaterDepth_BedPosition(float2 screenUV, float rawDepth)
{
#if !UNITY_REVERSED_Z
    // OpenGL-style depth runs -1..1 in clip space; the texture holds 0..1.
    rawDepth = lerp(UNITY_NEAR_CLIP_VALUE, 1.0, rawDepth);
#endif
    return ComputeWorldSpacePosition(screenUV, rawDepth, UNITY_MATRIX_I_VP);
}

void RiverWaterDepth_float(
    float4 In,
    float3 WorldPos,
    float4 ScreenPos,
    float  SceneDepthRaw,
    out float4 Out)
{
#if defined(SHADERGRAPH_PREVIEW)
    // No scene behind the graph preview to measure.
    Out = In;
#else
    float3 bed   = RiverWaterDepth_BedPosition(ScreenPos.xy, SceneDepthRaw);
    float  depth = WorldPos.y - bed.y;

    // Shallower than Depth Start = no tint; full by Depth. Depth set at or below Depth Start
    // gives a hard step at Depth Start.
    float  range  = max(_RiverDepth - _RiverDepthStart, 1e-4);
    float  amount = saturate((depth - _RiverDepthStart) / range) * saturate(_RiverDepthOpacity);

    Out = float4(lerp(In.rgb, _RiverDepthColour.rgb, amount), In.a);
#endif
}

#endif // RIVER_WATER_DEPTH_INCLUDED
