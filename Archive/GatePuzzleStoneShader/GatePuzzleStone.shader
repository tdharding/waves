// A gate puzzle's stone: one of the River Run Shading Tuner's stone types — its colour or gradient,
// grain, decals and normal maps — lit by the level select's made-up light the way a run is, then
// multiplied by a brightness. No seams and no waterline: the parts are flat shapes on a screen and
// a small sphere, with no corners worth inking.
//
// Then the two world layers RiverRunShader lays over its stone, in the same order: the boat's
// light added onto the lit stone (under the decals above the lighting), and the White Fade over the
// finished colour last. Both are bare $Globals pushed every frame, so they follow the boat and the
// Lighting window's White Fade foldout as the walls around the screen do. Brightness goes on the
// stone before either, so a black part still takes the boat's light and fades white like the rest.
//
// The stone types are the run shading's bare $Globals, pushed every frame by the world, so this
// follows the Run Shading Tuner live like every generated piece does. Which stone, its scale and its
// brightness are per part, set by LevelSelectGatePuzzleInteract through a property block from the
// screen's Gate Puzzle Preset.
//
// UV0 is the part's own flat position in metres, which the grain is laid on.
Shader "Waves/GatePuzzleStone"
{
    Properties
    {
        _Stone      ("Stone (1 = A)", Float) = 4
        _StoneScale ("Stone Scale", Float) = 1
        _Brightness ("Brightness", Float) = 1
        _PatternOffset ("Pattern Offset (metres, part's own x y)", Vector) = (0, 0, 0, 0)

        // Solid as it is; a part with a soft edge gets a copy set to blend by its corners' alpha.
        [HideInInspector] _SrcBlend ("Src Blend", Float) = 1
        [HideInInspector] _DstBlend ("Dst Blend", Float) = 0
        [HideInInspector] _ZWrite   ("Z Write", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"     = "Opaque"
            "Queue"          = "Geometry"
        }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float _Stone;
            float _StoneScale;
            float _Brightness;
            float4 _PatternOffset;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "GatePuzzleStone"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite [_ZWrite]
            Blend [_SrcBlend] [_DstBlend]

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            #include "Assets/TextureMatShader/LevelSelectMaterials/RiverRunShading.hlsl"
            #include "Assets/TextureMatShader/LevelSelectMaterials/WhiteFade.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                float3 patternWS   : TEXCOORD3;
                float  alpha       : TEXCOORD4;
            };

            // The Pattern Offset slides where the stone's grain and decals are read from, not the
            // part: uv for the grain, a world position for the decals. The light, the boat light,
            // the gradient and the White Fade all keep the part's real place.
            Varyings vert (Attributes IN)
            {
                Varyings OUT;
                OUT.positionWS  = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionHCS = TransformWorldToHClip(OUT.positionWS);
                OUT.normalWS    = TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv          = IN.uv - _PatternOffset.xy;
                OUT.patternWS   = OUT.positionWS
                                - mul((float3x3)GetObjectToWorldMatrix(), float3(_PatternOffset.xy, 0.0));
                OUT.alpha       = IN.color.a;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float3 worldPos = IN.positionWS;
                float3 n        = normalize(IN.normalWS);

                // The stone type taken as it is (z 0), marked as real (w 1); y, the surface width, only
                // feeds the seams, which are not drawn here.
                float4 faceData = float4(_Stone, 1.0, 0.0, 1.0);
                float  scale    = max(_StoneScale, 1e-3);
                int    index    = RiverRunStoneIndex(faceData);

                float3 bent  = RiverRunNormalDecalsOnStone(IN.patternWS, n, index, scale);
                float  light = RiverRunLight(bent, worldPos);

                // Zeros on the gradient data: the gradient runs across this part's own bounds.
                float3 stone = RiverRunStone(faceData, worldPos, float3(0.786, 0.786, 0.786), float4(0, 0, 0, 0));
                float  grain = RiverRunGrain(IN.uv, faceData, scale);

                float3 aboveKeep;
                float4 above;
                RiverRunDecalsOnStone(IN.patternWS, n, index, scale, stone, aboveKeep, above);

                float  brightness = max(_Brightness, 0.0);

                // The boat's light onto the lit stone, as RiverRunShading_float does outside.
                float3 lit = stone * light * grain * brightness;
                lit = LevelSelectBoatLightOnto(lit, bent, worldPos, 1.0);

                // The decals above the lighting, as RiverRunDecalsAboveLight lays them.
                float3 colour = max(lit * aboveKeep + above.rgb * grain * brightness, 0.0);

                // The White Fade over the lot, last, as the graph wires it.
                float3 faded;
                WhiteFade_float(colour, worldPos, faded);

                // Only a soft part's copy blends by it; eased so the edge fades in without a crease.
                return half4(faded, smoothstep(0.0, 1.0, saturate(IN.alpha)));
            }
            ENDHLSL
        }

        // Into the depth texture, so the screen camera's depth of field sees the sphere where it is.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag

            float4 vert (float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half frag () : SV_Target { return 0; }
            ENDHLSL
        }
    }

    Fallback Off
}
