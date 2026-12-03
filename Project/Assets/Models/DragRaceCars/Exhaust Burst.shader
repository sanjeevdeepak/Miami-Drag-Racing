Shader "Drag Racing/Exhaust Burst"
{
    Properties
    {
        _FlameColor("Flame Color", Color) = (1, 0.38, 0.07, 1)
        _FlameStrength("Flame Strength", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex FlameVertex
            #pragma fragment FlameFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FlameColor;
                half _FlameStrength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; half distance : TEXCOORD0; };

            Varyings FlameVertex(Attributes input)
            {
                Varyings output;
                float3 position = input.positionOS.xyz;
                output.distance = saturate(-position.z);
                position.xy *= lerp(0.90, 0.04, output.distance);
                output.positionCS = TransformObjectToHClip(position);
                return output;
            }

            half4 FlameFragment(Varyings input) : SV_Target
            {
                half hot = 1.0h - step(0.35h, input.distance);
                half3 color = lerp(_FlameColor.rgb, half3(1.0h, 0.91h, 0.76h), hot * 0.37h);
                return half4(color, saturate(_FlameStrength) * (0.90h - input.distance * 0.19h));
            }
            ENDHLSL
        }
    }
}
