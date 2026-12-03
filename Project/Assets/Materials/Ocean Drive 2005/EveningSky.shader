Shader "Ocean Drive/Evening Sky"
{
    Properties
    {
        _CloudMap("Cloud Texture", 2D)="gray" {}
        _Zenith("Zenith",Color)=(0.133,0.094,0.110,1)
        _Horizon("Horizon",Color)=(0.380,0.180,0.247,1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex SkyVertex
            #pragma fragment SkyFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_CloudMap); SAMPLER(sampler_CloudMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon;
            CBUFFER_END

            struct Varyings { float4 positionCS:SV_POSITION; float3 direction:TEXCOORD0; };

            Varyings SkyVertex(float3 positionOS:POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.direction = positionOS;
                return output;
            }

            half Cloud(float2 uv)
            {
                half broad = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, uv).r;
                half ruffled = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, uv * 2.43 + float2(0.27, 0.49)).r;
                half fringe = SAMPLE_TEXTURE2D(_CloudMap, sampler_CloudMap, uv * 5.56 - float2(0.31, 0.14)).r;
                return broad * 0.67h + ruffled * 0.24h + fringe * 0.09h;
            }

            half4 SkyFragment(Varyings input):SV_Target
            {
                float3 ray = normalize(input.direction);
                float altitude = max(0.0, ray.y);
                float floorFade = smoothstep(-0.16, 0.015, ray.y);
                half horizon = exp2(-altitude * 15.0);
                half3 sky = lerp(_Zenith.rgb, _Horizon.rgb, horizon);

                float2 lowDome = ray.xz / (0.37 + altitude * 1.59);
                float2 highDome = ray.xz / (0.87 + altitude * 0.91);
                float nightTime = _Time.y;
                float2 lowUV = lowDome * float2(0.79, 1.12) + float2(nightTime * 0.0014, -nightTime * 0.0007);
                float2 highUV = highDome * float2(2.05, 1.24) + float2(0.53 - nightTime * 0.00058, nightTime * 0.00048);
                half cloudShade = smoothstep(0.29h, 0.79h, Cloud(lowUV)) * 0.12h
                    + smoothstep(0.47h, 0.77h, Cloud(highUV)) * 0.06h;
                sky *= lerp(0.72h, 1.0h - cloudShade, floorFade);
                return half4(sky, 1);
            }
            ENDHLSL
        }
    }
}
