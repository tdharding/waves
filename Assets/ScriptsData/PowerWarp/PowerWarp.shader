// The Power Warp — a pinch or bulge of the screen round each ticked lollipop's orb.
//
// Pass 0 (Warp): the full-screen bend, read by PowerWarpRendererFeature through Blitter. Every
// warp is a circle (centre in screen uv, radius as a share of the screen's height) that bends
// the picture inside it, fading out over its feather. Wherever the mask is set the picture is
// left alone, and a bent pixel never picks up a masked one: it backs off towards where it
// started until it finds the background.
//
// Pass 1 (Mask): the ticked towers, the boat and the angel, drawn white into the mask, tested
// against the scene's depth so whatever stands in front of them still bends.
Shader "Waves/PowerWarp"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }

        HLSLINCLUDE
        // How far out from a masked thing a bent pixel keeps clear, in pixels. Its edge pixels
        // are part it and part the background, but the mask is hard — reading them would carry
        // a faint copy of its outline into the bend.
        #define POWER_WARP_CLEAR 2.0
        ENDHLSL

        Pass
        {
            Name "PowerWarp"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragWarp

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #define POWER_WARP_MAX 16

            TEXTURE2D_X(_PowerWarpMask);
            TEXTURE2D_X(_PowerWarpMaskGrown);   // the mask grown by POWER_WARP_CLEAR pixels (pass 2)

            float4 _PowerWarpShape[POWER_WARP_MAX];   // xy centre (screen uv), z radius (share of height), w feather
            float4 _PowerWarpBend[POWER_WARP_MAX];    // x strength: above 0 bulge, below 0 pinch; y brightness;
                                                      // z its row of _PowerWarpGradients
            int    _PowerWarpCount;
            float  _PowerWarpAspect;                  // width / height

            // Each warp's Brightness Gradient Map, one row per warp, dark at the left (PowerWarp.GradientTexture).
            TEXTURE2D(_PowerWarpGradients);

            // A colour's brightness as the eye reads it, 0..1 — where it falls along a Gradient Map.
            // Taken in sRGB, as a paint program's gradient map would (the same as the Distant Fade
            // Planes), so the middle of the gradient is mid grey on screen.
            float Brightness(float3 colour)
            {
                float l = saturate(dot(max(colour, 0.0), float3(0.2126, 0.7152, 0.0722)));
            #if !defined(UNITY_COLORSPACE_GAMMA)
                l = l <= 0.0031308 ? l * 12.92 : 1.055 * pow(l, 1.0 / 2.4) - 0.055;
            #endif
                return saturate(l);
            }

            float Masked(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_PowerWarpMask, sampler_PointClamp, uv).r;
            }

            // The mask grown by POWER_WARP_CLEAR pixels all round — grown once a frame by pass 2,
            // so each look here is one read rather than nine.
            float MaskedGrown(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_PowerWarpMaskGrown, sampler_PointClamp, uv).r;
            }

            half4 FragWarp(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;

                // The towers, the boat and the angel: never bent.
                if (Masked(uv) > 0.5)
                    return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);

                float2 offset  = 0;
                bool   touched = false;
                [loop]
                for (int k = 0; k < _PowerWarpCount; k++)
                {
                    float4 s = _PowerWarpShape[k];
                    float2 d = uv - s.xy;
                    d.x *= _PowerWarpAspect;                 // round on screen, not stretched

                    float dist = length(d);
                    float r    = dist / max(s.z, 1e-5);
                    if (r >= 1.0 || dist < 1e-6) continue;
                    touched = true;

                    // Bulge reads from nearer the middle (r^p, p above 1), swelling the picture out;
                    // pinch from further out (p below 1), drawing it in. Both meet the unbent
                    // picture at the edge, where r^p = r = 1.
                    float b    = _PowerWarpBend[k].x;
                    float p    = b >= 0.0 ? 1.0 + 3.0 * b : 1.0 / (1.0 - 3.0 * b);
                    float bent = pow(r, p);

                    // Feather: full strength inside, fading to nothing at the edge.
                    float w = s.w > 0.0 ? 1.0 - smoothstep(1.0 - s.w, 1.0, r) : 1.0;

                    float2 move = d * (lerp(r, bent, w) / r - 1.0);
                    move.x /= _PowerWarpAspect;
                    offset += move;
                }

                // Inside no warp: the picture as it is (what the rest would come to anyway).
                if (!touched)
                    return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);

                float2 at = uv + offset;

                // Landed on (or just beside) a tower, the boat or the angel — what is behind it isn't
                // in the picture, so it reads from as far along its bend as stays clear of it. Found
                // by halving in on that point rather than in fixed steps, so neighbouring pixels land
                // on neighbouring spots and no bands show.
                if (MaskedGrown(at) > 0.5)
                {
                    if (MaskedGrown(uv) > 0.5)
                    {
                        at = uv;   // right beside it already: unbent
                    }
                    else
                    {
                        float clear = 0.0, hit = 1.0;   // along the bend: 0 = unbent, 1 = fully bent
                        [unroll]
                        for (int j = 0; j < 8; j++)
                        {
                            float mid = (clear + hit) * 0.5;
                            if (MaskedGrown(lerp(uv, at, mid)) > 0.5) hit = mid;
                            else                                      clear = mid;
                        }
                        at = lerp(uv, at, clear);
                    }
                }

                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, at);

                // Brightness: the picture's own brightness looked up on each warp's Gradient Map and
                // taken towards it, fading out over the feather like the bend; the map's alpha is
                // how strongly. Every warp reads the true colour; where warps overlap, each later
                // one goes on over the last.
                float t = Brightness(col.rgb);
                [loop]
                for (int n = 0; n < _PowerWarpCount; n++)
                {
                    float lift = saturate(_PowerWarpBend[n].y);
                    if (lift <= 0.0) continue;

                    float4 s = _PowerWarpShape[n];
                    float2 d = uv - s.xy;
                    d.x *= _PowerWarpAspect;
                    float r = length(d) / max(s.z, 1e-5);
                    if (r >= 1.0) continue;

                    float  w   = s.w > 0.0 ? 1.0 - smoothstep(1.0 - s.w, 1.0, r) : 1.0;
                    float4 map = SAMPLE_TEXTURE2D_LOD(_PowerWarpGradients, sampler_LinearClamp,
                                                      float2(t, _PowerWarpBend[n].z), 0);
                    col.rgb = lerp(col.rgb, map.rgb, lift * w * map.a);
                }
                return col;
            }
            ENDHLSL
        }

        Pass
        {
            Name "PowerWarpMask"
            ZTest LEqual
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex MaskVert
            #pragma fragment MaskFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct MaskAttributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct MaskVaryings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            MaskVaryings MaskVert(MaskAttributes v)
            {
                MaskVaryings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                return o;
            }

            half4 MaskFrag(MaskVaryings i) : SV_Target
            {
                return 1;
            }
            ENDHLSL
        }

        // Pass 2 (Grow): the mask grown by POWER_WARP_CLEAR pixels all round, once a frame, for
        // the warp's MaskedGrown. Read through Blitter, the mask as _BlitTexture.
        Pass
        {
            Name "PowerWarpGrow"
            ZTest Always
            ZWrite Off
            Cull Off
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragGrow

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float Masked(float2 uv)
            {
                return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv).r;
            }

            half4 FragGrow(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float2 px = POWER_WARP_CLEAR / _ScaledScreenParams.xy;

                float m = Masked(uv);
                m = max(m, Masked(uv + float2( px.x, 0)));
                m = max(m, Masked(uv + float2(-px.x, 0)));
                m = max(m, Masked(uv + float2(0,  px.y)));
                m = max(m, Masked(uv + float2(0, -px.y)));
                m = max(m, Masked(uv + px * 0.7071));
                m = max(m, Masked(uv - px * 0.7071));
                m = max(m, Masked(uv + float2(px.x, -px.y) * 0.7071));
                m = max(m, Masked(uv + float2(-px.x, px.y) * 0.7071));
                return m;
            }
            ENDHLSL
        }
    }
}
