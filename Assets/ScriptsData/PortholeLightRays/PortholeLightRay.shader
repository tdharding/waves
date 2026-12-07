// A porthole's light rays: the round beam each PortholeLightRay draws, leading out of the hole
// away from the Level Select Light. Unlit and added on top of what is behind it, seen from inside
// and out. Its colour along the beam is the preset's Gradient Ramp (uv.y: 0 at the hole, 1 at the
// tip), times Brightness; how strongly it shows is the ramp's alpha times Opacity. All three are
// set on each ray by PortholeLightRay through a property block, so one material serves them all.
Shader "Waves/Porthole Light Ray"
{
    Properties
    {
        [NoScaleOffset] _RayRamp ("Gradient Ramp", 2D) = "white" {}
        _RayBrightness ("Brightness", Float) = 1
        _RayOpacity ("Opacity", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "PortholeLightRay"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RayRamp);
            SAMPLER(sampler_RayRamp);

            CBUFFER_START(UnityPerMaterial)
                float _RayBrightness;
                float _RayOpacity;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float  along      : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.along      = v.uv.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half4 ramp = SAMPLE_TEXTURE2D(_RayRamp, sampler_RayRamp, float2(saturate(i.along), 0.5));
                return half4(ramp.rgb * _RayBrightness, saturate(ramp.a * _RayOpacity));
            }
            ENDHLSL
        }
    }
}
