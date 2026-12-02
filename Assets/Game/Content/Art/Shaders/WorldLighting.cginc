#ifndef SKETCHLAND_WORLD_LIGHTING_INCLUDED
#define SKETCHLAND_WORLD_LIGHTING_INCLUDED

sampler2D _WorldForegroundLightmap;
sampler2D _WorldBackgroundLightmap;
float4 _WorldLightmapBounds;
float _WorldLightingEnabled;

fixed3 SampleWorldLight(float2 worldPosition)
{
    if (_WorldLightingEnabled < 0.5) return fixed3(1, 1, 1);
    float2 uv = (worldPosition - _WorldLightmapBounds.xy) / _WorldLightmapBounds.zw;
    return tex2D(_WorldBackgroundLightmap, uv).rgb;
}

// Foreground geometry can extend beyond the grid's solid cells. Normalize the
// filtered solid samples, and fade to propagated light only as coverage runs out.
fixed3 SampleTerrainLight(float2 worldPosition)
{
    if (_WorldLightingEnabled < 0.5) return fixed3(1, 1, 1);
    float2 uv = (worldPosition - _WorldLightmapBounds.xy) / _WorldLightmapBounds.zw;
    float4 foreground = tex2D(_WorldForegroundLightmap, uv);
    float3 surface = foreground.rgb / max(foreground.a, 0.0001);
    float3 propagated = tex2D(_WorldBackgroundLightmap, uv).rgb;
    return lerp(propagated, surface, smoothstep(0.0, 0.25, foreground.a));
}

#endif
