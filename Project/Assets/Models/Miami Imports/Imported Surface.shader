Shader "Ocean Drive/Imported Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Authored Color", 2D) = "white" {}
        _BaseFactor("Color Factor", Vector) = (1,1,1,1)
        _PackedMap("Authored Reflectance and Roughness", 2D) = "white" {}
        [Normal] _BumpMap("Authored Normals", 2D) = "bump" {}
        _OcclusionMap("Authored Occlusion", 2D) = "white" {}
        _ClearCoatMap("Authored Clear Coat", 2D) = "white" {}
        _ClearCoatFactors("Coat Strength, Roughness and UV", Vector) = (0,0,0,0)
        _EmissionMap("Authored Emission", 2D) = "white" {}
        _SpecVolumeMap("Specular Strength", 2D) = "white" {}
        _SpecColorMap("Specular Color", 2D) = "white" {}
        _SpecFactor("Specular Factor", Vector) = (1,1,1,1)
        _EmissionFactor("Emission Factor", Vector) = (0,0,0,0)
        _SurfaceFactors("Metallic, Roughness, Gloss, Specular Strength", Vector) = (1,1,1,1)
        _MapFactors("Normal Strength, AO Strength, Specular Glossiness", Vector) = (1,1,0,0)
        _UVSlots("Color, Reflectance, Normal, Occlusion UVs", Vector) = (0,0,0,0)
        _MoreUVSlots("Emission and Specular UVs", Vector) = (0,0,0,0)
        [HideInInspector] _Cutoff("Alpha Cutoff", Range(0,1)) = .5
        [HideInInspector] _Cull("Cull", Float) = 2
        [HideInInspector] _SrcBlend("Source Blend", Float) = 1
        [HideInInspector] _DstBlend("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite("Depth Write", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Miami Imported Surface"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            Blend [_SrcBlend] [_DstBlend]
            ZWrite [_ZWrite]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _BLENDED_GLASS
            #pragma shader_feature_local_fragment _HAS_NORMALS
            #pragma shader_feature_local_fragment _CLEARCOAT
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #define _SPECULAR_SETUP 1
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Assets/Materials/Ocean Drive 2005/Street Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PackedMap); SAMPLER(sampler_PackedMap);
            TEXTURE2D(_BumpMap); SAMPLER(sampler_BumpMap);
            TEXTURE2D(_OcclusionMap); SAMPLER(sampler_OcclusionMap);
            TEXTURE2D(_ClearCoatMap); SAMPLER(sampler_ClearCoatMap);
            TEXTURE2D(_EmissionMap); SAMPLER(sampler_EmissionMap);
            TEXTURE2D(_SpecVolumeMap); SAMPLER(sampler_SpecVolumeMap);
            TEXTURE2D(_SpecColorMap); SAMPLER(sampler_SpecColorMap);
            CBUFFER_START(UnityPerMaterial)
                half4 _BaseFactor, _SpecFactor, _EmissionFactor;
                half4 _SurfaceFactors, _MapFactors, _UVSlots, _MoreUVSlots;
                half4 _ClearCoatFactors;
                half _Cutoff;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float4 color : COLOR;
                float2 uv0 : TEXCOORD0;
                float2 uv1 : TEXCOORD1;
                float2 uv2 : TEXCOORD2;
                float2 uv3 : TEXCOORD3;
                float2 uv4 : TEXCOORD4;
                float2 uv5 : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
                half4 tangent : TEXCOORD2;
                float4 uv01 : TEXCOORD3;
                float4 uv23 : TEXCOORD4;
                float4 uv45 : TEXCOORD5;
                half3 vertexLight : TEXCOORD6;
                half fog : TEXCOORD7;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.world = p.positionWS;
                o.normal = TransformObjectToWorldNormal(input.normalOS);
                o.tangent = half4(TransformObjectToWorldDir(input.tangentOS.xyz, false), input.tangentOS.w * GetOddNegativeScale());
                o.uv01 = float4(input.uv0, input.uv1);
                o.uv23 = float4(input.uv2, input.uv3);
                o.uv45 = float4(input.uv4, input.uv5);
                o.vertexLight = VertexLighting(p.positionWS, o.normal);
                o.fog = ComputeFogFactor(p.positionCS.z);
                o.color = input.color;
                return o;
            }

            float2 UV(Varyings input, half index)
            {
                if(index < .5h) return input.uv01.xy;
                if(index < 1.5h) return input.uv01.zw;
                if(index < 2.5h) return input.uv23.xy;
                if(index < 3.5h) return input.uv23.zw;
                if(index < 4.5h) return input.uv45.xy;
                return input.uv45.zw;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE face : FRONT_FACE_SEMANTIC) : SV_Target
            {
                half4 base = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, UV(input,_UVSlots.x)) * _BaseFactor * input.color;
                #if defined(_ALPHATEST_ON)
                    clip(base.a - _Cutoff);
                #endif
                half4 specMask = SAMPLE_TEXTURE2D(_PackedMap,sampler_PackedMap,UV(input,_UVSlots.y));
                half facing = IS_FRONT_VFACE(face,1.0h,-1.0h);
                half3 normal = NormalizeNormalPerPixel(input.normal) * facing;
                #if defined(_HAS_NORMALS)
                    float2 st = UV(input,_UVSlots.z);
                    half3 n = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap,sampler_BumpMap,st),_MapFactors.x);
                    half3 t, b;
                    if (abs(input.tangent.w) > 0.5h)
                    {
                        t = SafeNormalize(input.tangent.xyz);
                        // The import flips one world axis and the UV vertical axis.
                        b = cross(t,normal) * input.tangent.w;
                    }
                    else
                    {
                        float2 stx=ddx(st),sty=ddy(st);
                        float3 dx=ddx(input.world),dy=ddy(input.world);
                        float signUV = stx.x * sty.y - stx.y * sty.x < 0 ? -1 : 1;
                        t = SafeNormalize((dx * sty.y - dy * stx.y) * signUV);
                        b = -SafeNormalize((dy * stx.x - dx * sty.x) * signUV);
                    }
                    normal = NormalizeNormalPerPixel(n.x*t + n.y*b + n.z*normal);
                #endif

                half metal = saturate(specMask.b * _SurfaceFactors.x);
                half3 dielectric = min(1.0h, .04h * _SpecFactor.rgb
                    * SAMPLE_TEXTURE2D(_SpecColorMap,sampler_SpecColorMap,UV(input,_MoreUVSlots.z)).rgb);
                dielectric *= _SurfaceFactors.w * SAMPLE_TEXTURE2D(_SpecVolumeMap,sampler_SpecVolumeMap,UV(input,_MoreUVSlots.y)).a;

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = _MapFactors.z > .5h ? base.rgb : base.rgb * (1.0h - metal);
                surface.alpha = base.a;
                surface.specular = _MapFactors.z > .5h ? saturate(_SpecFactor.rgb * specMask.rgb) : lerp(dielectric,base.rgb,metal);
                surface.smoothness = _MapFactors.z > .5h ? saturate(_SurfaceFactors.z * specMask.a)
                    : saturate(1.0h - _SurfaceFactors.y * specMask.g);
                surface.occlusion = lerp(1.0h,SAMPLE_TEXTURE2D(_OcclusionMap,sampler_OcclusionMap,UV(input,_UVSlots.w)).r,_MapFactors.y);
                #if defined(_CLEARCOAT)
                    surface.clearCoatMask = _ClearCoatFactors.x * SAMPLE_TEXTURE2D(_ClearCoatMap, sampler_ClearCoatMap,
                        UV(input, _ClearCoatFactors.z)).r;
                    surface.clearCoatSmoothness = 1.0h - _ClearCoatFactors.y;
                #endif
                surface.normalTS = half3(0,0,1);
                surface.emission = _EmissionFactor.rgb * SAMPLE_TEXTURE2D(_EmissionMap,sampler_EmissionMap,UV(input,_MoreUVSlots.x)).rgb;

                InputData d = (InputData)0;
                d.positionWS = input.world;
                d.positionCS = input.positionCS;
                d.normalWS = normal;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.world);
                d.shadowCoord = TransformWorldToShadowCoord(input.world);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                d.vertexLighting = input.vertexLight;
                d.bakedGI = SampleSH(normal);
                d.shadowMask = 1.0h;

                half3 outColor = UniversalFragmentPBR(d, surface).rgb;
                half3 reflected = reflect(-d.viewDirectionWS, normal);
                half reflectivity = max(surface.specular.r,max(surface.specular.g,surface.specular.b));
                half fresnel = Pow4(1.0h - saturate(dot(d.viewDirectionWS,normal)));
                half3 streetColor = SampleStreetLighting(input.world.xz,0,1.10);
                outColor += base.rgb * surface.occlusion * (half3(.059h,.040h,.064h) + .56h * streetColor);
                half rim = .11h + .48h * fresnel + reflectivity * surface.smoothness * .54h;
                if(rim > .12h)
                    outColor += ReflectedStreetLights(input.world,reflected,lerp(2.7h,.85h,surface.smoothness)) * rim * .47h;
                half tunnel = TunnelCover(input.world);
                if(tunnel > .0h)
                {
                    half3 t = base.rgb * surface.occlusion * (.16h + .62h*TunnelDiffuse(input.world,normal));
                    t += surface.emission + rim*TunnelLampReflection(input.world,reflected,1.0h-surface.smoothness)*.37h;
                    outColor = lerp(MixFog(outColor,input.fog),TunnelMist(t,input.world),tunnel);
                }
                else outColor = MixFog(outColor,input.fog);

                #if defined(_BLENDED_GLASS)
                    return half4(outColor,surface.alpha);
                #else
                    return half4(outColor,1.0h);
                #endif
            }
            ENDHLSL
        }
    }
    Fallback Off
}
