// The Landscape Maps Tuner's Scene view overlay: the open map's cells laid over the baked landscape
// tiles, and the brush ring drawn on the ground round the mouse.
//
// Drawn by the tuner (LandscapeMapsTuner.Brush.cs) as a second, see-through pass over each tile's
// own mesh, for Scene view cameras only and only while the tuner window is open in front — so the
// landscape's own shader is untouched and nothing of this reaches the game.
//
//   _MainTex      the open map, one texel per cell (the Texture tab several), laid over _MapArea
//   _MapArea      xy the map's min world X/Z, zw its width/depth; z = 0 draws no map
//   _MapFrame     the space the map lies in: xy an origin (world X/Z), zw cos and sin of a turn
//                 over a size — world to the map's own space. zw both 0 (the default, the Landscape
//                 Maps Tuner) is the world itself. A lake island's Paint mode (Preset Editor) sets
//                 it per island, as its LakeIslandTextureMap does for the ground's shader.
//   _MapAlpha     how see-through the map is over the ground
//   _Brush        xy the brush's centre (world XZ), z its radius in world units (0 = none),
//                 w the ring's width in screen pixels
//   _BrushColour  the ring's colour
//
// The ring is measured flat in X and Z, so it lies on the ground whatever the hills do.
Shader "Hidden/Waves/LandscapeMapsOverlay"
{
    Properties
    {
        _MainTex     ("Map", 2D) = "black" {}
        _MapArea     ("Map Area", Vector) = (0, 0, 0, 0)
        _MapFrame    ("Map Frame", Vector) = (0, 0, 0, 0)
        _MapAlpha    ("Map Alpha", Range(0, 1)) = 0.8
        _Brush       ("Brush", Vector) = (0, 0, 0, 3)
        _BrushColour ("Brush Colour", Color) = (1, 0.92, 0.016, 1)
    }

    SubShader
    {
        Tags
        {
            "RenderType"     = "Transparent"
            "Queue"          = "Transparent+50"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "LandscapeMapsOverlay"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off
            // The same mesh as the ground under it: pulled a touch toward the camera so it always wins.
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _MapArea;
                float4 _MapFrame;
                float  _MapAlpha;
                float4 _Brush;
                float4 _BrushColour;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 xz = i.positionWS.xz;

                // The map, only inside its own area.
                half4 map = 0;
                if (_MapArea.z > 0.0 && _MapArea.w > 0.0)
                {
                    float2 at = xz;
                    if (_MapFrame.z != 0.0 || _MapFrame.w != 0.0)
                    {
                        float2 d = xz - _MapFrame.xy;
                        at = float2(d.x * _MapFrame.z - d.y * _MapFrame.w, d.x * _MapFrame.w + d.y * _MapFrame.z);
                    }
                    float2 uv = (at - _MapArea.xy) / _MapArea.zw;
                    if (all(uv >= 0.0) && all(uv <= 1.0))
                    {
                        half4 cell = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
                        map = half4(cell.rgb, cell.a * _MapAlpha);
                    }
                }

                // The ring: a band _Brush.w pixels wide on the circle, anti-aliased by the screen
                // size of a world unit here.
                half ring = 0;
                if (_Brush.z > 0.0)
                {
                    float d     = distance(xz, _Brush.xy);
                    float pixel = max(fwidth(d), 1e-5);
                    float half_ = max(_Brush.w, 1.0) * 0.5;
                    ring = saturate(half_ + 0.5 - abs(d - _Brush.z) / pixel) * _BrushColour.a;
                }

                // The ring over the map.
                half  a   = ring + map.a * (1.0 - ring);
                half3 rgb = (_BrushColour.rgb * ring + map.rgb * map.a * (1.0 - ring)) / max(a, 1e-4);
                clip(a - 0.002);
                return half4(rgb, a);
            }
            ENDHLSL
        }
    }
}
