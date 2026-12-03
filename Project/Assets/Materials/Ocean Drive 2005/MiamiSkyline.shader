Shader "Ocean Drive/Miami Skyline"
{
    Properties
    {
        [MainColor] _BaseColor("Facade", Color) = (0.16, 0.20, 0.20, 1)
        _WindowColor("Window Light", Color) = (1, 0.72, 0.40, 1)
        _WindowFill("Window Opening", Vector) = (0.68, 0.59, 0, 0)
        _LitFraction("Lit Rooms", Range(0,1)) = 0.34
        _FacadeStyle("Facade Type", Range(0,3)) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Name "Skyline"
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vertex
            #pragma fragment Fragment
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor, _WindowColor, _WindowFill;
                half _LitFraction, _FacadeStyle;
            CBUFFER_END

            struct Attributes { float3 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; half3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; };

            Varyings Vertex(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                return output;
            }

            float Hash(float2 p)
            {
                float3 n = frac(float3(p.xyx) * 0.1031);
                n += dot(n, n.yzx + 33.33);
                return frac((n.x + n.y) * n.z);
            }

            half4 Fragment(Varyings input) : SV_Target
            {
                float distanceToEye = distance(input.positionWS, _WorldSpaceCameraPos);
                half light = 0.35h + 0.32h * saturate(dot(normalize(input.normalWS), half3(0.58h, 0.64h, -0.5h)));
                half3 color = _BaseColor.rgb * light;
                half3 glow = 0;
                if (_FacadeStyle > 0.5h && _FacadeStyle < 1.5h)
                {
                    float4x4 model = GetObjectToWorldMatrix();
                    float2 address = floor(float2(model[0].w, model[2].w) * 0.13);
                    float2 cell = floor(input.uv) + address;
                    float2 fromCenter = abs(frac(input.uv) - 0.5);
                    float2 pixel = max(0.015, fwidth(input.uv));
                    float2 opening = 1.0 - smoothstep(_WindowFill.xy * 0.5 - pixel, _WindowFill.xy * 0.5 + pixel, fromCenter);
                    half window = opening.x * opening.y;
                    float seed = Hash(cell + 17.0);
                    float changes = Hash(cell + 78.0);
                    float timer = _Time.y * (0.027 + changes * 0.018) + Hash(cell + 125.0) * 20.0;
                    float activityA = step(Hash(cell + floor(timer) * 37.0), 0.46);
                    float activityB = step(Hash(cell + (floor(timer) + 1.0) * 37.0), 0.46);
                    half activity = lerp(activityA, activityB, smoothstep(0.84, 1.0, frac(timer)));
                    half occupied = seed < _LitFraction ? (changes < 0.27 ? activity : 1.0h) : 0.0h;
                    half stable = 1.0h - smoothstep(0.35, 0.95, max(pixel.x, pixel.y));
                    half3 lit = lerp(_WindowColor.rgb, half3(0.63h, 0.52h, 0.60h),
                        smoothstep(0.25, 0.46, changes) * 0.22h);
                    color = lerp(color, color * 0.54h + half3(0.006h, 0.003h, 0.008h), window * stable);
                    glow = lit * lerp(_LitFraction * 0.08h, occupied * window * (0.15h + changes * 0.57h), stable);
                }
                else if (_FacadeStyle > 1.5h && _FacadeStyle < 2.5h)
                {
                    half sweep = 0.5h + 0.5h * sin(_Time.y * 0.12h + input.positionWS.y * 0.018h);
                    glow = lerp(half3(0.08h, 0.58h, 0.71h), half3(0.74h, 0.16h, 0.38h), sweep) * 1.4h;
                }
                else if (_FacadeStyle > 2.5h)
                {
                    float timer = frac(_Time.y * 0.27 + Hash(floor(input.positionWS.xz / 5.0)));
                    glow = half3(1.8h, 0.075h, 0.034h) * (1 - smoothstep(0.13, 0.23, timer));
                }

                // Preserve distant silhouettes past the road's local fog range.
                half haze = 1.0h - exp2(-distanceToEye * 0.0035);
                half height = max(0.0h, normalize(input.positionWS - _WorldSpaceCameraPos).y);
                half3 horizon = lerp(half3(0.014h, 0.008h, 0.011h), half3(0.083h, 0.022h, 0.037h),
                    exp2(-height * 13.0h));
                color = lerp(color, horizon, haze * 0.76h);
                glow *= lerp(1.0h, 0.12h, haze);
                return half4(color + glow, 1);
            }
            ENDHLSL
        }
    }
}
