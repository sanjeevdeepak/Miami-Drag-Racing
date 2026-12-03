Shader "Drag Racing/Street Car"
{
    Properties
    {
        [MainTexture] _BaseMap("Surface Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Surface Color", Color) = (1, 1, 1, 1)
        _Metallic("Metallic", Range(0, 1)) = 0
        _Smoothness("Smoothness", Range(0, 1)) = 0.5
        _ClearCoat("Clear Coat", Range(0, 1)) = 0
        _StreetReflectivity("Street Reflection Strength", Range(0, 1)) = 0
        _RainMap("Water Beads", 2D) = "black" {}
        _RainAmount("Rain Exposure", Range(0, 1)) = 0
        [NoScaleOffset] _FinishMap("Finish Microtexture", 2D) = "gray" {}
        _FinishAmount("Finish Microtexture Strength", Range(0, 1)) = 0
        _FinishTiling("Finish Microtexture per Meter", Range(1, 20)) = 5
        _EdgeTint("Paint Edge Tint", Color) = (1, 1, 1, 1)
        [HDR] _EmissionColor("Emission", Color) = (0, 0, 0, 0)
        _OpeningLampBoost("Opening Lamp Boost", Range(0, 15)) = 0
        _OpeningProjector("Opening Projector (Center XZ, Radius XZ)", Vector) = (0, 0, 0, 0)
        [HDR] _BrakeEmission("Brake Emission", Color) = (0, 0, 0, 0)
        [HideInInspector] _BrakeLampStrength("Brake Strength", Range(0, 1)) = 0
        [HideInInspector] _Cutoff("Alpha Cutoff", Range(0, 1)) = 0.3
        [HideInInspector] _Cull("Cull", Float) = 2
        [Normal] _BumpMap("Surface Normal", 2D) = "bump" {}
        _BumpScale("Normal Strength", Range(0, 2)) = 1
        [HideInInspector] _SurfaceOpacity("Surface Opacity", Range(0, 1)) = 1
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }

        Pass
        {
            Name "Street Car"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex StreetVertex
            #pragma fragment StreetFragment
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _NORMALMAP
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog

            #define _CLEARCOAT 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Materials/Ocean Drive 2005/Street Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_RainMap); SAMPLER(sampler_RainMap);
            TEXTURE2D(_FinishMap); SAMPLER(sampler_FinishMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            float4 _SV_ExhaustFlash;
            half _SV_ExhaustWarmth;
            half _OD_OpeningLights;
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _EmissionColor, _BrakeEmission;
                half _Metallic, _Smoothness, _ClearCoat, _StreetReflectivity, _Cutoff, _RainAmount;
                half _FinishAmount, _FinishTiling;
                half _BumpScale, _SurfaceOpacity, _OpeningLampBoost;
                half4 _EdgeTint;
                float4 _OpeningProjector;
            CBUFFER_END
            half _BrakeLampStrength;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float2 uv : TEXCOORD2;
                float4 shadowCoord : TEXCOORD3;
                half fog : TEXCOORD4;
                half3 vertexLighting : TEXCOORD5;
                float3 positionOS : TEXCOORD6;
            };

            Varyings StreetVertex(Attributes input)
            {
                Varyings output;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.positionOS = input.positionOS.xyz;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.shadowCoord = GetShadowCoord(position);
                output.fog = ComputeFogFactor(position.positionCS.z);
                output.vertexLighting = VertexLighting(position.positionWS, output.normalWS);
                return output;
            }

            half3 StreetReflection(float3 position, half3 reflected, half facing)
            {
                half sky = smoothstep(-0.15h, 0.75h, reflected.y);
                half horizon = exp2(-12.0h * abs(reflected.y - 0.11h));
                half3 glaze = lerp(half3(0.017h, 0.008h, 0.012h), half3(0.15h, 0.062h, 0.10h), sky);
                half strip = exp2(-22.0h * abs(reflected.y - 0.07h));
                half streetSide = smoothstep(-0.14h, 0.75h, reflected.x);
                glaze += lerp(half3(0.26h, 0.045h, 0.142h), half3(0.07h, 0.065h, 0.09h), streetSide) * horizon;
                glaze += half3(0.07h, 0.035h, 0.046h) * strip;
                float lod = lerp(2.38, 0.78, _Smoothness);
                glaze += ReflectedStreetLights(position, reflected, lod) * 0.68h;
                glaze += SampleStreetLighting(position.xz, 0.0, 0.60) * 0.32h;
                half fresnel = Pow4(1.0h - facing);
                return glaze * _StreetReflectivity * (0.20h + 0.80h * fresnel);
            }

            half4 StreetFragment(Varyings input) : SV_Target
            {
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                #if defined(_ALPHATEST_ON)
                    clip(texel.a - _Cutoff);
                #endif

                InputData lighting = (InputData)0;
                lighting.positionWS = input.positionWS;
                lighting.positionCS = input.positionCS;
                lighting.normalWS = NormalizeNormalPerPixel(input.normalWS);
                #if defined(_NORMALMAP)
                    float3 dx = ddx(input.positionWS), dy = ddy(input.positionWS);
                    float2 stx = ddx(input.uv), sty = ddy(input.uv);
                    float uvSign = stx.x * sty.y - stx.y * sty.x < 0.0 ? -1.0 : 1.0;
                    half3 tangent = SafeNormalize((dx * sty.y - dy * stx.y) * uvSign);
                    half3 bitangent = SafeNormalize((dy * stx.x - dx * sty.x) * uvSign);
                    half3 mapNormal = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);
                    lighting.normalWS = NormalizeNormalPerPixel(tangent * mapNormal.x + bitangent * mapNormal.y + lighting.normalWS * mapNormal.z);
                #endif
                lighting.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord = input.shadowCoord;
                lighting.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.vertexLighting = input.vertexLighting;
                lighting.bakedGI = SampleSH(lighting.normalWS);
                lighting.shadowMask = half4(1, 1, 1, 1);

                half water = 0;
                if (_RainAmount > 0.005h)
                {
                    half fromAbove = abs(lighting.normalWS.y);
                    float2 pattern = float2(input.positionOS.z + input.positionOS.x * 0.69,
                        lerp(input.positionOS.y, input.positionOS.x - input.positionOS.z * 0.16, smoothstep(0.40h, 0.86h, fromAbove)));
                    pattern.y *= lerp(0.38, 1.0, fromAbove);
                    half4 bead = SAMPLE_TEXTURE2D(_RainMap, sampler_RainMap, pattern * 2.54);
                    half coverage = lerp(bead.a, bead.b, fromAbove);
                    water = coverage * _RainAmount;
                    half2 ripple = (bead.rg * 2.0h - 1.0h) * _RainAmount * saturate(0.25h + coverage * 1.25h);
                    float3 dx = ddx(input.positionWS), dy = ddy(input.positionWS);
                    half3 tangent = SafeNormalize(dx * ddy(pattern.y) - dy * ddx(pattern.y));
                    half3 across = SafeNormalize(cross(lighting.normalWS, tangent));
                    lighting.normalWS = normalize(lighting.normalWS + ripple.x * tangent * 0.10h + ripple.y * across * 0.10h);
                }

                half finishRoughness = 0;
                half finishFlake = 0;
                half finishFacing = saturate(dot(lighting.viewDirectionWS, lighting.normalWS));
                if (_FinishAmount > 0.005h)
                {
                    float3 shapeNormal = abs(TransformWorldToObjectNormal(lighting.normalWS));
                    float3 weights = Pow4(shapeNormal);
                    weights /= max(dot(weights, 1.0), 0.001);
                    float3 pos = input.positionOS * _FinishTiling;
                    half3 micro = SAMPLE_TEXTURE2D(_FinishMap, sampler_FinishMap, pos.zy).rgb * weights.x
                        + SAMPLE_TEXTURE2D(_FinishMap, sampler_FinishMap, pos.xz).rgb * weights.y
                        + SAMPLE_TEXTURE2D(_FinishMap, sampler_FinishMap, pos.xy).rgb * weights.z;
                    finishRoughness = (micro.g - 0.5h) * _FinishAmount;
                    finishFlake = smoothstep(0.57h, 0.93h, micro.r) * _FinishAmount;
                    half3 pigment = lerp(1.0h, _EdgeTint.rgb, _FinishAmount * Pow4(1.0h - finishFacing));
                    texel.rgb *= pigment * (0.96h + micro.b * 0.08h + finishFlake * 0.15h);
                }
                SurfaceData surface = (SurfaceData)0;
                surface.albedo = texel.rgb * (1.0h-water*0.16h);
                surface.alpha = 1;
                surface.occlusion = 1;
                surface.metallic = _Metallic;
                surface.smoothness = saturate(_Smoothness + water * 0.10h + _RainAmount * 0.038h
                    + finishRoughness * 0.13h + finishFlake * 0.08h);
                surface.normalTS = half3(0, 0, 1);
                surface.clearCoatMask = saturate(_ClearCoat + water * 0.28h);
                surface.clearCoatSmoothness = lerp(0.58h, 0.96h, _Smoothness);
                surface.emission = (_EmissionColor.rgb * (1.0h + _OpeningLampBoost * _OD_OpeningLights)
                    + _BrakeEmission.rgb * _BrakeLampStrength) * texel.rgb;

                half4 color = UniversalFragmentPBR(lighting, surface);
                half3 reflected = reflect(-lighting.viewDirectionWS, lighting.normalWS);
                half facing = saturate(dot(lighting.viewDirectionWS, lighting.normalWS));
                half shelter = TunnelCover(input.positionWS);
                color.rgb += StreetReflection(input.positionWS, reflected, facing) * (1.0h + water * 0.51h);
                color.rgb += water * (1.0h - facing) * half3(0.042h, 0.032h, 0.046h);
                if (shelter > 0.0h)
                {
                    half3 wash = TunnelDiffuse(input.positionWS, lighting.normalWS);
                    half3 lamps = TunnelLampReflection(input.positionWS, reflected, 1.0h - surface.smoothness);
                    half reflectivity = _StreetReflectivity * (0.35h + 0.65h * Pow4(1.0h - facing));
                    half3 tunnel = surface.albedo * wash * lerp(1.0h, 0.36h, _Metallic) + surface.emission;
                    tunnel += (lamps * 1.25h + wash * half3(0.23h, 0.225h, 0.22h))
                        * reflectivity * (1.0h + water * 0.32h);
                    color.rgb = lerp(color.rgb, tunnel, shelter);
                }
                float3 toFlash = _SV_ExhaustFlash.xyz - input.positionWS;
                half flash = saturate(1.0 - dot(toFlash, toFlash) * 3.1) * _SV_ExhaustFlash.w;
                half3 pulseColor = lerp(half3(0.15h, 0.23h, 0.65h), half3(0.67h, 0.18h, 0.064h), _SV_ExhaustWarmth);
                color.rgb += pulseColor * flash * flash
                    * (0.32h + 0.68h * saturate(dot(normalize(toFlash + 0.001), lighting.normalWS)));
                if (_OpeningProjector.w > 0.0 && _OD_OpeningLights > 0.0h)
                {
                    float2 lamp = float2(abs(input.positionOS.x), input.positionOS.z);
                    float2 projector = (lamp - _OpeningProjector.xy) / _OpeningProjector.zw;
                    half bulb = 1.0h - smoothstep(0.27h, 1.18h, length(projector));
                    color.rgb += half3(0.78h, 0.88h, 1.0h) * bulb * bulb * _OD_OpeningLights
                        * (5.25h / max(_SurfaceOpacity, 0.12h));
                }
                half3 outdoorFog = MixFog(color.rgb, input.fog);
                color.rgb = shelter > 0.0h
                    ? lerp(outdoorFog, TunnelMist(color.rgb, input.positionWS), shelter) : outdoorFog;
                return half4(color.rgb, _SurfaceOpacity);
            }
            ENDHLSL
        }

        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
