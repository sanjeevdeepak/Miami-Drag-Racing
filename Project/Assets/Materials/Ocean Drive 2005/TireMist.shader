Shader "Ocean Drive/Tire Mist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex MistVertex
            #pragma fragment MistFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings MistVertex(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }
            half4 MistFragment(Varyings input) : SV_Target
            {
                float2 fromCenter = (input.uv - 0.5) * 2.0;
                half falloff = saturate(1.0 - dot(fromCenter, fromCenter));
                return half4(input.color.rgb, input.color.a * falloff * falloff);
            }
            ENDHLSL
        }
    }
}
