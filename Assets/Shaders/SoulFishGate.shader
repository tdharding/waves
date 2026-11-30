// The gate across a Soul Fish Area pool's doorways: white grid lines over a faint white fill.
// UVs are world units (across the mouth, up from the rim top), so the grid keeps its size on any
// doorway. _Fade is driven per gate by LevelSelectSoulFishGate through a property block —
// 1 there, 0 gone.
Shader "Waves/SoulFishGate"
{
    Properties
    {
        _LineColor ("Line Colour", Color) = (1, 1, 1, 1)
        _FillColor ("Fill Colour", Color) = (1, 1, 1, 0.12)
        _CellSize  ("Cell Size (world units)", Float) = 0.08
        _LineWidth ("Line Width (share of a cell)", Range(0.01, 0.5)) = 0.12
        _Fade      ("Fade", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"     = "Transparent"
            // +1: always after the river water (BranchWaterShader, Transparent 3000), so the
            // gate shows above it instead of the two swapping by distance.
            "Queue"          = "Transparent+1"
        }

        Pass
        {
            Name "SoulFishGate"
            Tags { "LightMode" = "UniversalForward" }

            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _LineColor;
                float4 _FillColor;
                float  _CellSize;
                float  _LineWidth;
                float  _Fade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv          : TEXCOORD0;
            };

            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv          = IN.uv;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                // Distance to the nearest grid line in cells, softened by a pixel so it stays clean far off.
                float2 cell  = IN.uv / max(_CellSize, 1e-4);
                float2 toLine = abs(frac(cell + 0.5) - 0.5);
                float2 px    = fwidth(cell);
                float2 onLines = 1.0 - smoothstep(_LineWidth * 0.5 - px, _LineWidth * 0.5 + px, toLine);
                float  onGrid  = max(onLines.x, onLines.y);

                half4 col = lerp(_FillColor, _LineColor, onGrid);
                col.a *= _Fade;
                return col;
            }
            ENDHLSL
        }
    }

    Fallback Off
}
