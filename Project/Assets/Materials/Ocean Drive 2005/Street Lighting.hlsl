#ifndef OCEAN_DRIVE_STREET_LIGHTING
#define OCEAN_DRIVE_STREET_LIGHTING

#include "Tunnel Lighting.hlsl"

TEXTURE2D(_OD_StreetLightMap);
SAMPLER(sampler_OD_StreetLightMap);
float _OD_HasStreetLighting;

half3 SampleStreetLighting(float2 position, float layer, float lod)
{
    half portalBlend = 1.0h;
    if (_OD_TunnelBounds.z > 0.0 && position.y >= _OD_TunnelBounds.y)
    {
        portalBlend = smoothstep(_OD_TunnelBounds.y, _OD_TunnelBounds.y + 45.0, position.y);
        position.y -= _OD_TunnelReturn.x;
        position.x += _OD_TunnelReturn.y + (position.y - _OD_TunnelReturn.z) * _OD_TunnelReturn.w
            - TunnelRoadCenter(position.y + _OD_TunnelReturn.x);
    }

    // Each strip covers the whole street. The first is ground-level color and the rest
    // are reflections of fixtures at six heights, with padding around every strip.
    float2 region = (position - float2(-21.0, -46.0)) * float2(1.0 / 75.0, 1.0 / 1180.0);
    float edge = min(min(region.x, 1.0 - region.x), min(region.y, 1.0 - region.y));
    float2 pixel = saturate(region) * float2(176.0, 2032.0) + float2(192.0 * layer + 8.0, 8.0);
    float2 uv = pixel / float2(1344.0, 2048.0);
    return SAMPLE_TEXTURE2D_LOD(_OD_StreetLightMap, sampler_OD_StreetLightMap, uv, lod).rgb
        * (4.0h * _OD_HasStreetLighting * portalBlend * smoothstep(0.0, 0.025, edge));
}

half3 ReflectedStreetLayer(float3 origin, float3 direction, float height, float slice, float lod)
{
    float inverseSlope = sign(direction.y) / max(0.026, abs(direction.y));
    float travel = (height - origin.y) * inverseSlope;
    float visibility = smoothstep(-0.04, 0.48, travel) * (1.0 - smoothstep(110.0, 182.0, travel))
        * smoothstep(0.013, 0.048, abs(direction.y));
    float2 target = origin.xz + direction.xz * clamp(travel, 0.0, 182.0);
    return SampleStreetLighting(target, slice, lod + smoothstep(27.0, 120.0, travel) * 0.46) * visibility;
}

half3 ReflectedStreetLights(float3 origin, float3 direction, float lod)
{
    half3 low = ReflectedStreetLayer(origin, direction, 0.62, 1.0, lod)
        + ReflectedStreetLayer(origin, direction, 1.58, 2.0, lod);
    half3 neon = ReflectedStreetLayer(origin, direction, 2.68, 3.0, lod)
        + ReflectedStreetLayer(origin, direction, 3.98, 4.0, lod);
    half3 high = ReflectedStreetLayer(origin, direction, 5.42, 5.0, lod)
        + ReflectedStreetLayer(origin, direction, 6.95, 6.0, lod);
    return low * 0.80h + neon + high * 0.84h;
}

#endif

