#ifndef OCEAN_DRIVE_TUNNEL_LIGHTING
#define OCEAN_DRIVE_TUNNEL_LIGHTING

// Portal stations, half-width and floor depth.
float4 _OD_TunnelBounds;
// Descent start, bottom of descent, start of climb and end of climb.
float4 _OD_TunnelRamps;
// Road splice station, center x and tangent, then distance to the straight bore.
float4 _OD_TunnelRoad;
// Source street lighting offset, source x, station and tangent for the outdoor return.
float4 _OD_TunnelReturn;

float TunnelRoadCenter(float z)
{
    float run = _OD_TunnelRoad.w;
    float along = clamp(z - _OD_TunnelRoad.x, 0.0, run);
    return _OD_TunnelRoad.y + _OD_TunnelRoad.z * along * (1.0 - 0.5 * along / max(1.0, run));
}

float TunnelDeck(float z)
{
    return -_OD_TunnelBounds.w
        * smoothstep(_OD_TunnelRamps.x, _OD_TunnelRamps.y, z)
        * (1.0 - smoothstep(_OD_TunnelRamps.z, _OD_TunnelRamps.w, z));
}

half TunnelCover(float3 world)
{
    if (_OD_TunnelBounds.z <= 0.0 || world.z < _OD_TunnelBounds.x - 22.0 || world.z > _OD_TunnelBounds.y + 22.0)
        return 0.0h;
    float x = abs(world.x - TunnelRoadCenter(world.z));
    return smoothstep(_OD_TunnelBounds.x - 12.0, _OD_TunnelBounds.x + 10.0, world.z)
        * (1.0 - smoothstep(_OD_TunnelBounds.y - 10.0, _OD_TunnelBounds.y + 14.0, world.z))
        * (1.0 - smoothstep(_OD_TunnelBounds.z - 0.05, _OD_TunnelBounds.z + 0.7, x))
        * (1.0 - smoothstep(6.8, 8.3, world.y - TunnelDeck(world.z)));
}

static const half3 TunnelWhite = half3(1.0h, 0.99h, 0.97h);
static const float LampSpacing = 6.0;
static const float LampSide = 2.55;
static const float LampHeight = 5.37;

half3 TunnelDiffuse(float3 world, half3 normal)
{
    float first = _OD_TunnelBounds.x + 6.0;
    float nearest = floor((world.z - first) / LampSpacing + 0.5) * LampSpacing + first;
    half amount = 0.0h;
    [unroll] for (int row = -1; row <= 1; row++)
    {
        float z = nearest + LampSpacing * row;
        float base = TunnelRoadCenter(z);
        float roof = TunnelDeck(z) + LampHeight;
        half valid = step(first, z) * step(z, _OD_TunnelBounds.y - 0.25);
        [unroll] for (int side = -1; side <= 1; side += 2)
        {
            float3 toLamp = float3(base + LampSide * side, roof, z) - world;
            float squareDistance = max(1.8, dot(toLamp, toLamp));
            half incidence = saturate(dot(normal, toLamp) * rsqrt(squareDistance));
            amount += valid * incidence * saturate(1.0 - squareDistance / 113.0) * 16.0 / squareDistance;
        }
    }
    return half3(0.155h, 0.158h, 0.162h) + TunnelWhite * amount;
}

half3 TunnelLampReflection(float3 world, float3 direction, half roughness)
{
    float h = TunnelDeck(world.z) + LampHeight;
    float travel = (h - world.y) / max(0.045, direction.y);
    float3 target = world + direction * clamp(travel, 0.0, 125.0);
    travel = (TunnelDeck(target.z) + LampHeight - world.y) / max(0.045, direction.y);
    target = world + direction * clamp(travel, 0.0, 125.0);
    float lane = abs(abs(target.x - TunnelRoadCenter(target.z)) - LampSide);
    float station = abs(frac((target.z - _OD_TunnelBounds.x - 6.0) / LampSpacing + 0.5) - 0.5) * LampSpacing;
    float across = lane / lerp(0.22, 1.18, roughness);
    float along = station / lerp(1.0, 2.55, roughness);
    half highlight = exp2(-across * across - along * along)
        * smoothstep(0.02, 0.13, direction.y) * (1.0h - smoothstep(48.0, 125.0, travel));
    return TunnelWhite * highlight * step(_OD_TunnelBounds.x + 5.0, target.z) * step(target.z, _OD_TunnelBounds.y);
}

half3 TunnelMist(half3 color, float3 world)
{
    float distance = length(world - GetCameraPositionWS());
    return lerp(color, half3(0.052h, 0.061h, 0.070h), 1.0h - exp2(-distance * 0.0026));
}

#endif
