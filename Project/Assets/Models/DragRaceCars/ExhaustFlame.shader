Shader "Drag Racing/Exhaust Flame"
{
    Properties
    {
        [HDR] _FlameColor("Flame Color", Color) = (1, 0.18, 0.018, 1)
        _FlameStrength("Flame Strength", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex FlameVertex
            #pragma fragment FlameFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _FlameColor;
                half _FlameStrength;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings FlameVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 FlameFragment(Varyings input) : SV_Target
            {
                half length = input.uv.y;
                half side = abs(input.uv.x * 2.0h - 1.0h);
                half width = lerp(0.94h, 0.035h, length);
                half shape = 1.0h - smoothstep(width * 0.85h, width, side);
                half core = step(side, width * 0.48h) * (1.0h - step(0.52h, length));
                half3 color = lerp(_FlameColor.rgb, half3(1.0h, 0.91h, 0.76h), core * 0.45h);
                return half4(color, shape * _FlameStrength * 0.92h);
            }
            ENDHLSL
        }
    }
}
