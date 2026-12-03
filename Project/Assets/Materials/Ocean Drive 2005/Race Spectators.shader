Shader "Ocean Drive/Race Spectators"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex CrowdVertex
            #pragma fragment CrowdFragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                half fog : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings CrowdVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.fog = ComputeFogFactor(output.positionCS.z);
                output.color = input.color;
                return output;
            }

            half4 CrowdFragment(Varyings input) : SV_Target
            {
                half3 n = normalize(input.normalWS);
                Light moon = GetMainLight();
                half3 ambient = max(SampleSH(n), half3(.23h, .22h, .34h));
                half warm = saturate(dot(n, half3(-.69h, .55h, -.45h)));
                half neon = saturate(dot(n, half3(.49h, .62h, .61h)));
                half moonlight = .32h * saturate(dot(n, moon.direction));
                half3 stage = ambient + moonlight * moon.color
                    + warm * half3(.29h, .20h, .14h) + neon * half3(.11h, .19h, .24h);
                half3 color = input.color.rgb * stage + input.color.a * half3(2.2h, 2.6h, 3.3h);
                return half4(MixFog(color, input.fog), 1);
            }
            ENDHLSL
        }
    }
}
