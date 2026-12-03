Shader "Ocean Drive/Launch Rubber"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-12" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex RubberVertex
            #pragma fragment RubberFragment
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float3 positionOS:POSITION; float2 uv:TEXCOORD0; half4 color:COLOR; };
            struct Varyings
            {
                float4 positionCS:SV_POSITION;
                float2 positionXZ:TEXCOORD0;
                half across:TEXCOORD1;
                half alpha:TEXCOORD2;
                half fog:TEXCOORD3;
            };

            Varyings RubberVertex(Attributes input)
            {
                Varyings output;
                float3 position = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(position);
                output.positionXZ = position.xz;
                output.across = input.uv.x;
                output.alpha = input.color.a;
                output.fog = ComputeFogFactor(output.positionCS.z);
                return output;
            }

            half4 RubberFragment(Varyings input):SV_Target
            {
                half edge = smoothstep(0.02h, 0.24h, min(input.across, 1.0h - input.across));
                half grooves = 0.73h + 0.27h * smoothstep(0.08h, 0.18h, frac(input.across * 5.0h));
                half grit = 0.62h + 0.38h * frac(sin(dot(floor(input.positionXZ * 140), float2(17.13, 23.87))) * 8281.62);
                return half4(MixFog(half3(0.013h, 0.017h, 0.015h), input.fog), input.alpha * edge * grooves * grit);
            }
            ENDHLSL
        }
    }
}
