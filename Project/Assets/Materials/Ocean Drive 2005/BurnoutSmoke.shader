Shader "Ocean Drive/Burnout Smoke"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex SmokeVertex
            #pragma fragment SmokeFragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            struct Attributes { float3 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float eyeDepth : TEXCOORD1;
            };

            Varyings SmokeVertex(Attributes input)
            {
                Varyings output;
                float3 positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.eyeDepth = -TransformWorldToView(positionWS).z;
                output.color = input.color;
                output.uv = input.uv;
                return output;
            }

            half4 SmokeFragment(Varyings input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float radius = dot(p, p);
                half cloud = 0.55h * exp2(-3.9 * dot(p + float2(0.21,-0.24), p + float2(0.21,-0.24)))
                    + 0.60h * exp2(-4.1 * dot(p - float2(0.27,0.18), p - float2(0.27,0.18)))
                    + 0.35h * exp2(-7.6 * dot(p - float2(-0.12,0.31), p - float2(-0.12,0.31)));
                half detail = 0.93h + 0.07h * sin(p.x * 15.5 + sin(p.y * 8.4)) * cos(p.y * 10.3);
                half rim = 1.0h - smoothstep(0.43h, 1.0h, radius);
                float rawDepth = SampleSceneDepth(GetNormalizedScreenSpaceUV(input.positionCS));
                float surfaceDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                half softIntersection = saturate((surfaceDepth - input.eyeDepth) * 3.5);
                half3 color = input.color.rgb * lerp(0.55h, 0.93h, saturate(input.uv.y + 0.22h));
                return half4(color, saturate(cloud * rim * detail * input.color.a * softIntersection));
            }
            ENDHLSL
        }
    }
}
