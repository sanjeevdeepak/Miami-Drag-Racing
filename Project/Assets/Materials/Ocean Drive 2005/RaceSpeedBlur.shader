Shader "Hidden/Ocean Drive/Race Speed Blur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Car Mask"
            Cull Off
            ZTest LEqual
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MaskVertex
            #pragma fragment MaskFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float4 MaskVertex(float3 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS);
            }

            half MaskFragment() : SV_Target
            {
                return 1.0h;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Scenery Blur"
            Cull Off
            ZTest Always
            ZWrite Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment BlurFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_RaceCarMask);
            float4 _RaceBlur;

            half4 BlurFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 original = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half car = SAMPLE_TEXTURE2D_X(_RaceCarMask, sampler_LinearClamp, uv).r;
                float2 fromRoad = uv - _RaceBlur.xy;
                float radius = length(fromRoad * float2(_RaceBlur.w * 0.5625, 0.84));
                float edge = smoothstep(0.10, 0.51, radius);
                if (car > 0.5h || edge < 0.001)
                    return original;

                // Single-frame taps keep light streaks from lingering across frames.
                float2 trail = fromRoad * (_RaceBlur.z * edge);
                half3 sum = original.rgb;
                half weightSum = 1.0h;
                [unroll] for (int i = 1; i <= 8; i++)
                {
                    float t = i * 0.125;
                    float2 sampleUv = uv - trail * t;
                    half clear = 1.0h - saturate(SAMPLE_TEXTURE2D_X(_RaceCarMask, sampler_LinearClamp, sampleUv).r * 4.0h);
                    half weight = (1.0h - t * 0.65h) * clear;
                    sum += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, sampleUv).rgb * weight;
                    weightSum += weight;
                }

                return half4(lerp(sum / weightSum, original.rgb, saturate(car * 3.0h)), original.a);
            }
            ENDHLSL
        }
    }
}
