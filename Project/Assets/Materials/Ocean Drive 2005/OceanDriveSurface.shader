Shader "Ocean Drive/2005 Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Surface", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (0.5,0.5,0.5,1)
        [HDR] _EmissionColor("Illumination", Color) = (0,0,0,0)
        _TextureScale("Texture Metres", Float) = 1
        _Smoothness("Gloss", Range(0,1)) = 0.35
        _Metallic("Metal", Range(0,1)) = 0
        _BakedAmbient("Ambient Detail", Range(0,1)) = 0.12
        _RoadSurface("Wet Asphalt", Float) = 0
        [Enum(Dry,0,Walkway,1,Wall,2,Paint,3,Window,4)] _RainSurface("Rain Exposure", Float) = 0
        _Foliage("Foliage", Float) = 0
        _UseMeshUV("Use Object UVs", Float) = 0
        _WindStrength("Crown Wind", Range(0, 0.4)) = 0
        [Enum(Default,0,Masonry,1,Concrete,2,Sign,3,LanePaint,4)] _Weathering("Weathering", Float) = 0
        _Relief("Surface Relief", Range(0,1)) = 0.18
        [HideInInspector] _DampPatchBounds("Damp Road Centre and Half Size", Vector) = (0,0,0,0)
        [HideInInspector] _DampPatchBlend("Damp Road Edge Blend", Float) = 6
        [Toggle(_ALPHATEST_ON)] _AlphaClip("Leaf Cutout", Float) = 0
        [HideInInspector] _Cull("Cull",Float) = 2
        [HideInInspector] _Cutoff("Cutoff",Float) = 0.5
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Name "Ocean Drive Surface"
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull [_Cull]
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex SurfaceVertex
            #pragma fragment SurfaceFragment
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Street Lighting.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float4 _SV_ExhaustFlash;
            half _SV_ExhaustWarmth;
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor, _EmissionColor;
                half _TextureScale, _Smoothness, _Metallic, _BakedAmbient, _RoadSurface, _Foliage;
                half _UseMeshUV, _Relief, _AlphaClip, _Cutoff, _WindStrength, _Weathering, _RainSurface;
                float4 _DampPatchBounds;
                float _DampPatchBlend;
            CBUFFER_END
            float4 _OD_CarPositions[2];
            float4 _OD_CarForwards[2];
            half _OD_OpeningLights;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                float4 shadowCoord : TEXCOORD2;
                half fog : TEXCOORD3;
                half3 vertexLighting : TEXCOORD4;
                float2 uv : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings SurfaceVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                if (_WindStrength > 0.001h)
                {
                    float3 origin = TransformObjectToWorld(float3(0, 0, 0));
                    float limb = smoothstep(0.35, 2.7, length(position.positionWS.xz - origin.xz));
                    float gust = sin(_Time.y * 1.22 + origin.z * 0.14 + origin.x * 0.31);
                    float flutter = sin(_Time.y * 3.1 + dot(position.positionWS, float3(0.6, 0.1, 0.8)));
                    position.positionWS += float3(gust, flutter * 0.24, 0.52 * gust + 0.29 * flutter) * limb * _WindStrength;
                    position.positionCS = TransformWorldToHClip(position.positionWS);
                }
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.shadowCoord = GetShadowCoord(position);
                output.fog = ComputeFogFactor(position.positionCS.z);
                output.vertexLighting = VertexLighting(position.positionWS, output.normalWS);
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return output;
            }
            float WetNoise(float2 position)
            {
                float2 cell = floor(position);
                float2 t = frac(position);
                t = t * t * (3.0 - 2.0 * t);
                float n = dot(cell, float2(127.1, 311.7));
                float4 corners = frac(sin(n + float4(0, 127.1, 311.7, 438.8)) * 43758.5453);
                return lerp(lerp(corners.x, corners.y, t.x), lerp(corners.z, corners.w, t.x), t.y);
            }

            float RoadLateral(float2 road)
            {
                float z = road.y;
                if (_OD_TunnelBounds.z > 0.0 && z > _OD_TunnelRoad.x)
                    return abs(road.x - TunnelRoadCenter(z));
                float center = 0.00525 * (z - 14.0) + max(0.0, z - 510.0) * 0.0055;
                center += max(0.0, z - 700.0) * 0.034 + max(0.0, z - 745.0) * 0.0346;
                return abs(road.x - center);
            }

            half3 WeatheredAlbedo(half3 albedo, half grain, float3 world, half3 normal)
            {
                float2 wall = float2(abs(normal.x) > abs(normal.z) ? world.z : world.x, world.y);
                half dirt = WetNoise(wall * float2(4.1, 0.36));
                half pits = WetNoise(wall * 28.0);
                if (_Weathering < 1.5h)
                {
                    half lowWall = 1.0h - smoothstep(0.25, 3.6, world.y);
                    half broken = smoothstep(0.63h, 0.71h, WetNoise(wall * 1.27) * 0.75h + pits * 0.25h + lowWall * 0.12h);
                    float row = floor(wall.y / 0.104);
                    float2 tile = frac(float2(wall.x / 0.303 + row * 0.5, wall.y / 0.104));
                    float2 distanceToEdge = min(tile, 1.0 - tile);
                    half brick = smoothstep(0.02, 0.072, distanceToEdge.x) * smoothstep(0.025, 0.107, distanceToEdge.y);
                    half tone = WetNoise(float2(floor(wall.x / 0.303 + row * 0.5), row) * 1.37);
                    half3 clay = lerp(half3(0.105h, 0.071h, 0.056h),
                        lerp(half3(0.105h, 0.029h, 0.016h), half3(0.26h, 0.075h, 0.042h), tone), brick);
                    albedo *= lerp(0.71h, 1.10h, saturate(dirt * 0.78h + pits * 0.22h));
                    return lerp(albedo, clay * lerp(0.58h, 1.02h, grain), broken * 0.85h * (1.0h - saturate(abs(normal.y))));
                }
                if (_Weathering < 2.5h)
                {
                    half streak = smoothstep(0.40h, 0.78h, dirt);
                    half drip = streak * lerp(0.47h, 1.0h, WetNoise(world.xz * 3.05));
                    return albedo * lerp(1.03h, 0.58h, drip * 0.69h + pits * 0.18h);
                }
                if (_Weathering < 3.5h)
                {
                    half seam = 1.0h - smoothstep(0.012h, 0.035h, abs(frac(wall.y / 0.41) - 0.5h));
                    half worn = smoothstep(0.69h, 0.87h, pits * 0.60h + dirt * 0.40h);
                    return lerp(albedo * (1.0h - seam * 0.23h), half3(0.075h, 0.072h, 0.065h), worn * 0.39h);
                }

                half rubbed = WetNoise(world.xz * float2(15.7, 8.2));
                return albedo * lerp(0.60h, 1.06h, smoothstep(0.21h, 0.72h, rubbed));
            }


            half RoadPuddles(float2 road, float lateral)
            {
                float gutterLine = 4.88 + (WetNoise(road * float2(0.45, 0.17)) - 0.5) * 0.55;
                half gutter = 1.0h - smoothstep(0.15h, 0.98h, abs(lateral - gutterLine));
                half shape = WetNoise(road * float2(1.03, 0.31));
                half edges = WetNoise(road * float2(3.85, 0.94));
                half pool = smoothstep(0.51h, 0.62h, shape * 0.79h + edges * 0.21h + gutter * 0.27h);
                return pool * lerp(0.70h, 1.0h, gutter);
            }

            half WallRain(float3 world, half3 normal)
            {
                float2 plane = float2(abs(normal.x) > abs(normal.z) ? world.z : world.x, world.y);
                float column = floor(plane.x * 8.3);
                half seed = WetNoise(float2(column * 1.4, floor((plane.y + 0.11) / 2.67) * 1.75));
                half track = 1.0h - smoothstep(0.10h, 0.39h, abs(frac(plane.x * 8.3 + seed * 0.28h) - 0.48h));
                half fall = smoothstep(0.32h, 0.94h, frac((plane.y + 0.11) / 2.67));
                half stain = smoothstep(0.28h, 0.77h, WetNoise(plane * float2(2.8, 0.62)));
                half foot = 1.0h - smoothstep(0.15h, 0.77h, world.y);
                return saturate(0.15h + stain * 0.29h + foot * 0.32h
                    + track * smoothstep(0.46h, 0.80h, seed) * fall * 0.68h);
            }

            float2 MirrorPoint(float3 world, float3 source, float eyeHeight)
            {
                float amount = eyeHeight / (eyeHeight + max(0.17, source.y - world.y));
                return lerp(_WorldSpaceCameraPos.xz, source.xz, amount);
            }

            half3 WetReflections(float3 world, half3 normal, half3 view, half grain, half wetness, half puddles)
            {
                float2 road = world.xz;
                float2 delta = road - _WorldSpaceCameraPos.xz;
                float distance = length(delta);
                float2 along = delta / max(0.18, distance);
                half facing = saturate(dot(normal, view));
                half fresnel = Pow4(1.0h - facing);
                half grazing = 0.42h + 0.58h * fresnel;
                half broken = smoothstep(0.18h, 0.82h, grain * 0.56h + WetNoise(road * float2(12.3, 3.8)) * 0.61h);
                half film = lerp(0.36h + broken * 0.54h, 0.98h, puddles);
                float2 surfaceMotion = float2(WetNoise(road * float2(3.6, 2.4)), WetNoise(road.yx * float2(2.9, 4.1))) - 0.5;
                half3 mirrorNormal = normalize(lerp(half3(0,1,0), normal, 0.48h - 0.39h * puddles));
                mirrorNormal.xz += surfaceMotion * lerp(0.014, 0.0022, puddles);
                float3 mirror = reflect(-view, normalize(mirrorNormal));
                float lod = lerp(1.39, 0.19, puddles) + smoothstep(20.0, 100.0, distance) * 0.68;
                half shelter = TunnelCover(world);
                half3 reflected = ReflectedStreetLights(world, mirror, lod) * (1.0h - shelter);
                // The softened lobe extends the lamps on rough pavement. Still water gets a sharper core.
                half3 streak = ReflectedStreetLayer(world, mirror, 3.36, 4.0, lod + 0.68)
                    + ReflectedStreetLayer(world, mirror, 4.76, 5.0, lod + 0.78);
                half3 result = (reflected * 1.84h + streak * 0.62h * (1.0h - shelter)) * grazing * wetness * film;
                if (shelter > 0.0h)
                    result += TunnelLampReflection(world, mirror, lerp(0.82h, 0.43h, puddles))
                        * (0.46h * shelter * grazing * wetness * film);
                half3 sky = lerp(half3(0.013h, 0.012h, 0.020h), half3(0.060h, 0.026h, 0.050h), fresnel);
                half3 streetColor = SampleStreetLighting(road, 0.0, 1.0);
                result += (sky + streetColor * 0.065h) * (1.0h - shelter) * wetness
                    * lerp(0.19h, 0.92h, puddles) * (0.54h + 0.46h * fresnel);

                float eyeHeight = max(0.20, _WorldSpaceCameraPos.y - world.y);
                [unroll] for (int car = 0; car < 2; car++)
                {
                    float4 position = _OD_CarPositions[car];
                    float4 direction = _OD_CarForwards[car];
                    float2 forward = direction.xz;
                    float2 right = float2(forward.y, -forward.x);
                    float2 offset = road - position.xz;
                    float acrossCar = dot(offset, right);
                    float alongCar = dot(offset, forward);
                    float beamZ = alongCar - (car == 0 ? 1.93 : 2.01);
                    float beamWidth = 0.27 + max(0.0, beamZ) * 0.11;
                    float beamX = (abs(acrossCar) - (0.63 + max(0.0, beamZ) * 0.05)) / beamWidth;
                    half beam = exp2(-beamX * beamX * 1.9) * smoothstep(0.0, 2.1, beamZ)
                        * (1.0h - smoothstep(7.0, 28.0, beamZ));
                    result += half3(0.105h, 0.117h, 0.15h) * beam * lerp(0.41h, 0.91h, film) * position.w
                        * (1.0h + 0.46h * _OD_OpeningLights);

                    float2 bumper = position.xz - forward * (car == 0 ? 2.11 : 2.19);
                    float width = car == 0 ? 0.72 : 0.78;
                    float lampY = position.y + (car == 0 ? 0.13 : 0.10);
                    float2 left = bumper - right * width;
                    float2 rightLamp = bumper + right * width;
                    float2 leftDelta = road - MirrorPoint(world, float3(left.x, lampY, left.y), eyeHeight);
                    float2 rightDelta = road - MirrorPoint(world, float3(rightLamp.x, lampY, rightLamp.y), eyeHeight);
                    float2 crossView = float2(along.y, -along.x);
                    float acrossScale = lerp(4.0, 6.8, puddles);
                    float alongScale = lerp(0.68, 1.55, puddles);
                    float wobble = surfaceMotion.x * lerp(0.6, 0.12, puddles);
                    float2 a = float2(dot(leftDelta, crossView) * acrossScale + wobble, dot(leftDelta, along) * alongScale);
                    float2 b = float2(dot(rightDelta, crossView) * acrossScale + wobble, dot(rightDelta, along) * alongScale);
                    half tail = saturate(exp2(-dot(a, a) * 1.4) + exp2(-dot(b, b) * 1.4));
                    result += half3(0.87h, 0.025h, 0.055h) * tail * film * wetness * grazing * position.w
                        * lerp(0.94h, 1.36h, direction.w) * (1.0h + 0.22h * _OD_OpeningLights);

                    if (_OD_OpeningLights > 0.0h && beamZ > 0.0)
                    {
                        float2 nose = position.xz + forward * (car == 0 ? 1.92 : 2.03);
                        float lampHeight = position.y - 0.12;
                        float2 lampSide = right * (car == 0 ? 0.60 : 0.74);
                        float2 nearLamp = nose - lampSide;
                        float2 farLamp = nose + lampSide;
                        float2 l = road - MirrorPoint(world, float3(nearLamp.x, lampHeight, nearLamp.y), eyeHeight);
                        float2 r = road - MirrorPoint(world, float3(farLamp.x, lampHeight, farLamp.y), eyeHeight);
                        float2 scale = float2(acrossScale * 1.08, alongScale * 0.70);
                        l = float2(dot(l, crossView) + wobble * 0.15, dot(l, along)) * scale;
                        r = float2(dot(r, crossView) + wobble * 0.15, dot(r, along)) * scale;
                        half reflection = saturate(exp2(-dot(l, l)) + exp2(-dot(r, r)));
                        result += half3(0.74h, 0.82h, 0.99h) * reflection * film * wetness * grazing
                            * smoothstep(0.0, 0.6, beamZ) * position.w * _OD_OpeningLights;
                    }
                }
                return result;
            }

            half TunnelCarShadow(float3 world)
            {
                half shadow = 0.0h;
                [unroll] for (int car = 0; car < 2; car++)
                {
                    float4 position = _OD_CarPositions[car];
                    float2 forward = _OD_CarForwards[car].xz;
                    float2 right = float2(forward.y, -forward.x);
                    float2 delta = world.xz - position.xz;
                    float2 oval = float2(dot(delta, right) / 1.16, dot(delta, forward) / 2.85);
                    shadow = max(shadow, position.w * exp2(-dot(oval, oval) * 3.0));
                }
                return shadow;
            }

            half4 SurfaceFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 normal = NormalizeNormalPerPixel(input.normalWS);
                float scale = max(0.01, _TextureScale);
                half3 weights = pow(abs(normal),4);
                weights /= max(0.0001h,weights.x+weights.y+weights.z);
                half4 texel = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.positionWS.zy/scale)*weights.x
                    + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.positionWS.xz/scale)*weights.y
                    + SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.positionWS.xy/scale)*weights.z;
                if (_UseMeshUV > 0.5h)
                    texel = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                if (_AlphaClip > 0.5h)
                    clip(texel.a - _Cutoff);
                // Screen-space surface gradients keep physical texture scale consistent
                // on the existing buildings and native road meshes.
                float3 dx = ddx(input.positionWS), dy = ddy(input.positionWS);
                float3 rx = cross(dy, normal), ry = cross(normal, dx);
                float det = dot(dx, rx);
                float height = dot(texel.rgb, half3(0.3h, 0.59h, 0.11h));
                float3 gradient = (ddx(height) * rx + ddy(height) * ry)
                    / (max(abs(det), 0.00001) * (det < 0 ? -1.0 : 1.0));
                normal = normalize(normal - clamp(gradient, -0.55, 0.55) * _Relief);

                half wetness = 0;
                half puddles = 0;
                half tireWear = 0;
                bool pavement = _RoadSurface > 0.5h;
                bool stripe = _RainSurface > 2.5h && _RainSurface < 3.5h;
                bool walkway = _RainSurface > 0.5h && _RainSurface < 1.5h;
                if (pavement || walkway || stripe)
                {
                    float2 road = input.positionWS.xz;
                    float lateral = RoadLateral(road);
                    half film = WetNoise(road * float2(0.53, 0.23));
                    puddles = RoadPuddles(road, lateral) * smoothstep(0.33h, 0.92h, normal.y);
                    if (!pavement)
                        puddles *= stripe ? 0.53h : 0.77h;
                    wetness = saturate(lerp(0.59h, 0.84h, film) + puddles * 0.22h) *
                        (pavement ? 1.0h : stripe ? 0.65h : lerp(0.43h, 0.79h, saturate(normal.y)));
                    if (pavement)
                    {
                        puddles = saturate(puddles + 0.14h * smoothstep(0.64h, 0.91h, film));
                        half lane = 1.0h - smoothstep(0.07, 0.43, min(abs(lateral - 0.95), abs(lateral - 2.58)));
                        tireWear = lane * lerp(0.17h, 0.56h, WetNoise(road * float2(4.25, 0.77)));
                    }
                    normal = normalize(lerp(normal, normalize(input.normalWS), puddles * 0.72h));
                }
                else if (_RainSurface > 1.5h)
                    wetness = WallRain(input.positionWS, normal);
                // The existing road renderer receives the same bounds as its physical grip zone.
                // No overlay mesh or physical step is added to the racing surface.
                half dampPatch = 0;
                if (_DampPatchBounds.w > 0.0 && input.normalWS.y > 0.9h && abs(input.positionWS.y) < 0.045)
                {
                    float2 p = input.positionWS.xz - _DampPatchBounds.xy;
                    float across = _DampPatchBounds.z - abs(p.x + 0.18 * sin(p.y * 0.19) + 0.10 * sin(p.y * 0.73));
                    float along = _DampPatchBounds.w - abs(p.y) - 0.4 * sin(p.x * 1.3);
                    dampPatch = smoothstep(0.0, 0.8, across) * smoothstep(0.0, max(0.1, _DampPatchBlend), along);
                    wetness = max(wetness, dampPatch * 0.62h);
                }
                half3 albedo = texel.rgb * _BaseColor.rgb * lerp(1.0h, _RainSurface > 2.5h ? 0.77h : 0.56h, wetness);
                albedo *= 1.0h - tireWear * 0.45h;
                if (pavement)
                    albedo *= lerp(1.0h, 0.66h, puddles);
                if (_Weathering > 0.5h)
                    albedo = WeatheredAlbedo(albedo, texel.r, input.positionWS, normal);
                half edgeShade = lerp(0.72h,1.0h,saturate(normal.y*0.6h+0.6h));
                InputData lighting=(InputData)0;
                lighting.positionWS=input.positionWS;
                lighting.positionCS=input.positionCS;
                lighting.normalWS=normal;
                lighting.viewDirectionWS=GetWorldSpaceNormalizeViewDir(input.positionWS);
                lighting.shadowCoord=input.shadowCoord;
                lighting.normalizedScreenSpaceUV=GetNormalizedScreenSpaceUV(input.positionCS);
                lighting.vertexLighting=input.vertexLighting;
                lighting.bakedGI=SampleSH(normal);
                lighting.shadowMask=half4(1,1,1,1);
                SurfaceData surface=(SurfaceData)0;
                surface.albedo=albedo;
                surface.alpha=1;
                surface.occlusion=lerp(0.78h,1.0h,texel.r);
                surface.smoothness=_Smoothness * lerp(0.63h, 1.0h, texel.a);
                half wetGloss = _RainSurface > 3.5h ? 0.94h : _RainSurface > 1.5h && _RainSurface < 2.5h ? 0.73h : 0.81h;
                surface.smoothness=lerp(surface.smoothness, wetGloss, wetness);
                surface.smoothness=lerp(surface.smoothness, 0.975h, puddles);
                surface.metallic=_Metallic;
                surface.normalTS=half3(0,0,1);
                surface.emission=_EmissionColor.rgb*texel.rgb + albedo*_BakedAmbient*edgeShade;
                half3 groundLight = SampleStreetLighting(input.positionWS.xz, 0.0, 0.45);
                surface.emission += albedo * groundLight * 0.82h;
                half4 color = UniversalFragmentPBR(lighting, surface);
                half shelter = TunnelCover(input.positionWS);
                if (pavement)
                {
                    half peak = max(color.r, max(color.g, color.b));
                    color.rgb /= 1.0h + peak * 16.0h;
                }
                if (shelter > 0.0h)
                {
                    half floorShadow = normal.y > 0.55h ? TunnelCarShadow(input.positionWS) : 0.0h;
                    half3 tunnel = albedo * TunnelDiffuse(input.positionWS, normal) * (1.0h - 0.73h * floorShadow);
                    if (pavement)
                        tunnel *= 0.65h;
                    tunnel += _EmissionColor.rgb * texel.rgb;
                    color.rgb = lerp(color.rgb, tunnel, shelter);
                }
                if ((pavement || walkway || stripe || dampPatch > 0.0h) && normal.y > 0.32h)
                    color.rgb += WetReflections(input.positionWS,normal,lighting.viewDirectionWS,texel.r,
                        wetness * (dampPatch > 0.0h ? 0.30h : pavement ? 1.0h : 0.48h)
                        * smoothstep(0.25h,0.89h,normal.y),puddles);
                if (pavement && _SV_ExhaustFlash.w > 0.0)
                {
                    float2 fire = (_SV_ExhaustFlash.xz - input.positionWS.xz) * float2(1.88, 0.94);
                    half shine = saturate(1.0 - dot(fire, fire));
                    half3 pulseColor = lerp(half3(0.11h, 0.16h, 0.44h), half3(0.46h, 0.092h, 0.033h), _SV_ExhaustWarmth);
                    color.rgb += pulseColor * shine * shine * _SV_ExhaustFlash.w
                        * lerp(0.32h, 0.94h, wetness * (0.65h + 0.35h * texel.r));
                }
                if(_Foliage>0.5h)
                    color.rgb+=albedo*0.018h*saturate(dot(-normal,lighting.viewDirectionWS));
                half3 outdoorFog = MixFog(color.rgb, input.fog);
                color.rgb = shelter > 0.0h
                    ? lerp(outdoorFog, TunnelMist(color.rgb, input.positionWS), shelter) : outdoorFog;
                return color;
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
    }
}
