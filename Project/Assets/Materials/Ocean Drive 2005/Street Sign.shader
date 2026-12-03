Shader "Ocean Drive/Street Sign"
{
    Properties
    {
        _BaseMap("Sign faces", 2D) = "white" {}
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "AlphaTest" "RenderType" = "TransparentCutout" }

        Pass
        {
            Name "Sign Face"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Tunnel Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            float4 _OD_CarPositions[2];
            float4 _OD_CarForwards[2];

            struct Input
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float2 uv : TEXCOORD2;
            };

            Varyings Vertex(Input input)
            {
                Varyings output;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(output.world);
                output.normal = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                half4 face = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(face.a - 0.5h);
                float3 normal = normalize(input.normal);
                float3 towardViewer = SafeNormalize(GetCameraPositionWS() - input.world);
                Light sun = GetMainLight();
                half3 light = half3(0.23h, 0.25h, 0.29h) + max(0.0h, SampleSH(normal)) * 0.6h
                    + sun.color * saturate(dot(normal, sun.direction));
                half cover = TunnelCover(input.world);
                if (cover > 0.0h)
                    light = lerp(light, 0.28h + TunnelDiffuse(input.world, normal), cover);

                // White lettering and borders return more of the beam than the printed green.
                half ink = smoothstep(0.12h, 0.65h, min(face.r, min(face.g, face.b)));
                [unroll] for (int car = 0; car < 2; car++)
                {
                    float4 source = _OD_CarPositions[car];
                    float3 forward = _OD_CarForwards[car].xyz;
                    float3 offset = input.world - (source.xyz + forward * 1.9 + float3(0, 0.23, 0));
                    float distanceToLamp = length(offset);
                    float3 fromLamp = SafeNormalize(offset);
                    half beam = smoothstep(0.90, 0.995, dot(fromLamp, forward));
                    half angle = saturate(dot(normal, -fromLamp));
                    half returnCone = smoothstep(0.70, 0.99, dot(-fromLamp, towardViewer));
                    half falloff = 1.0h - smoothstep(8.0, 45.0, distanceToLamp);
                    light += half3(1.10h, 1.16h, 1.27h)
                        * (beam * angle * returnCone * falloff * source.w * lerp(0.16h, 1.0h, ink));
                }

                return half4(face.rgb * light, 1.0h);
            }
            ENDHLSL
        }
    }
}
