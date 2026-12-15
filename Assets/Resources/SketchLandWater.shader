Shader "SketchLand/Water"
{
    Properties
    {
        _DeepColor ("Deep color", Color) = (0.0304, 0.2352, 0.51, 1)
        _SurfaceColor ("Surface color", Color) = (0.82, 0.97, 1, 1)
        _Color ("Liquid tint", Color) = (0.08, 0.48, 1, 0.62)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        // Keep the water mesh's overlap behind the hand-drawn terrain edge.
        Stencil
        {
            Ref 1
            ReadMask 1
            Comp NotEqual
        }
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Assets/Game/Content/Art/Shaders/WorldLighting.cginc"

            float4 _Color, _DeepColor, _SurfaceColor;
            int _SplashCount;
            float4 _Splashes[12]; // world x, surface y, start time, strength

            float4 _RippleTime; // simulation clock and duration in seconds

            // One impact launches a crest, a trough and two smaller trailing waves.
            float Slosh(float2 p, float level)
            {
                float displacement = 0;
                [loop] for (int n = 0; n < _SplashCount; n++)
                {
                    float4 hit = _Splashes[n];
                    float dx = abs(p.x - hit.x);
                    if (dx > 6.5 || abs(level - hit.y) > 0.48) continue;
                    float age = max(0, (_RippleTime.y > 0 ? _RippleTime.x : _Time.y) - hit.z);
                    float behind = 4.8 * age + 0.34 - sqrt(dx * dx + 0.012);
                    if (behind < -0.6 || behind > 3.6) continue;
                    float fade = 1 - smoothstep(0.12, max(0.85, _RippleTime.y), age);
                    float envelope = exp2(-max(0, behind) * 1.05)
                                   * smoothstep(-0.48, -0.06, behind)
                                   * (1 - smoothstep(2.6, 3.6, behind));
                    displacement += hit.w * 0.26 * fade * envelope * cos(5.4 * max(0, behind));
                }
                return clamp(displacement, -0.19, 0.32);
            }

            struct Input
            {
                float4 vertex : POSITION;
                float4 profile : TEXCOORD0;
                float4 edges : TEXCOORD1;
                float4 streamData : TEXCOORD2;
                float4 shading : TEXCOORD3;
            };

            struct Interpolators
            {
                float4 position : SV_POSITION;
                float2 world : TEXCOORD0;
                float4 profile : TEXCOORD1;
                float4 edges : TEXCOORD2;
                float4 streamData : TEXCOORD3;
                float4 shading : TEXCOORD4;
            };

            Interpolators Vert(Input v)
            {
                Interpolators o;
                v.vertex.y += saturate(1.0 - (_Time.y - v.shading.y) / 0.06);
                o.position = UnityObjectToClipPos(v.vertex);
                o.world = mul(unity_ObjectToWorld, v.vertex).xy;
                o.profile = v.profile;
                o.edges = v.edges;
                o.streamData = v.streamData;
                o.shading = v.shading;
                return o;
            }

            float Wave(float x, float t)
            {
                return 0.033 * sin(2.32 * x + t * 1.35)
                     + 0.018 * sin(3.7 * x - t * 1.84)
                     + 0.006 * sin(9.8 * x + 0.83 * t);
            }

            fixed4 Frag(Interpolators i) : SV_Target
            {
                float2 p = i.world;
                float t = _Time.y;
                float u = i.profile.x;
                float depth = i.profile.y;
                float height = abs(i.profile.z);
                float exposed = step(0, i.profile.z);
                float pixel = max(0.001, fwidth(p.y));
                // Keep a half-pixel of coverage where the floor and bank skirts meet.
                float pad = 0.5 * pixel;
                if (depth > height + pad && (u < i.shading.z - pad || u > i.shading.w + pad)) discard;
                float falling = i.profile.w;
                float2 side = saturate(float2(u, 1.0 - u));
                // Preserve the slope across the pixel quad at tile boundaries.
                float2 weights = 1.0 - smoothstep(0.0, 1.0, float2(u, 1 - u) + 0.5);
                float slope = dot(i.edges.xy, weights);
                // Blend the shelf's visible depth into the lake over half a tile.
                float2 shelf = (1 - smoothstep(0, 0.5, side)) * step(0.001, -i.edges.zw);
                float blend = max(shelf.x, shelf.y);
                float shelfDepth = -min(i.edges.z, i.edges.w);
                float localDepth = lerp(min(height + slope, 0.35), min(shelfDepth + slope, 0.35), blend);
                float shallow = smoothstep(0.0, 0.35, localDepth);

                // A quarter ellipse draws a steep contact tangent at the wall,
                // easing to a flat surface a fraction of a tile away.
                float2 wall = saturate(1.0 - side / 0.67);
                float curl = dot(1.0 - sqrt(saturate(1.0 - wall * wall)), max(0, i.edges.zw));
                float wave = Wave(p.x, t);
                float surface = depth + exposed * (slope + shallow * (wave + curl * 0.30));
                // Keep a wet floor visible even at the trough of a wave or a dry edge.
                // height - depth is the pixel's elevation above the column bottom.
                const float grassInk = 0.055;
                const float minimumDepth = 1.0 / 8.0 + grassInk;
                if (falling == 0 && height < 1.0)
                    surface = max(surface, minimumDepth - (height - depth));
                surface = lerp(surface, max(surface, depth + minimumDepth - shelfDepth), blend);
                if (_SplashCount > 0 && exposed > 0 && falling == 0 && abs(depth) < 1.0)
                {
                    float ripple = Slosh(p, p.y + depth);
                    surface += ripple * shallow * (1 - saturate(curl)) * (1 - smoothstep(0.65, 1.0, depth));
                }
                float normalScale = length(float2(ddx(surface), ddy(surface))) / pixel;
                float aa = max(pixel, fwidth(surface)) * 0.6;
                float alpha = smoothstep(-aa, aa, surface + (1 - exposed) * 0.22);

                // Continue the crest around exposed sides, leaving rock contacts bare.
                float2 joinHeight = i.streamData.zw - float2(Wave(p.x - u, t), Wave(p.x - u + 1, t));
                float2 openSide = step(0, joinHeight);
                float strength = max(i.streamData.y, smoothstep(0.6, 1.5, height));
                float stream = strength * saturate(openSide.x + openSide.y);
                float along = min(surface, falling > 0 ? height - depth : height);
                float radius = min(0.29, height * 0.45);
                float tip = radius - min(radius, max(0.0, along));
                float inset = radius - sqrt(max(0, radius * radius - tip * tip));
                float edge = min(side.x + 1 - openSide.x, side.y + 1 - openSide.y);
                float flank = edge - inset;
                alpha *= lerp(1, smoothstep(-pixel, pixel, flank + 0.5 * pixel), stream);
                alpha *= 1 - i.streamData.x;
                clip(alpha - 0.001);

                float d = max(0, surface);
                float deep = smoothstep(0.0, 4.4, i.shading.x);
                float3 shallowColor = _Color.rgb;
                float3 deepColor = _DeepColor.rgb;
                float3 body = lerp(shallowColor, deepColor, deep);
                // One pale crest with a slight variation in brush pressure.
                float width = max(pixel, 0.099 + 0.004 * sin(3.1 * p.x + t) + 0.002 * sin(5.8 * p.x - t));
                if (falling == 0) width = min(width, 0.028 + 0.075 * smoothstep(minimumDepth, 0.32, localDepth));
                // Measure thickness perpendicular to the crest. Continue the lower
                // slope into the waterfall to form a miter instead of a square cap.
                float rim = exposed * (1 - smoothstep(width - pixel, width + pixel, d / max(1, normalScale)));
                // Peak derivative of smoothstep times LiquidRenderer.MaxSlope.
                const float gradient = 1.5 * 1.12;
                float2 bevel = max(side - inset, (side * gradient - joinHeight) * rsqrt(1 + gradient * gradient));
                float sideDistance = min(bevel.x, bevel.y);
                rim = max(rim, strength * (1 - smoothstep(width - pixel, width + pixel, sideDistance)));
                body = lerp(body, _SurfaceColor.rgb, rim);

                // Small ink rings in sparse, staggered pairs, fading at the surface.
                float lane = floor(p.x / 3.6);
                float seed = frac(sin(lane * 35.87) * 817.21);
                float2 bubble = float2(frac(p.x / 3.6) * 3.6 - 0.55 - 2.5 * seed,
                    frac((p.y - t * (0.21 + seed * 0.18)) / 6.0 + seed) * 6.0 - 3.0);
                bubble.x += 0.075 * sin(2.2 * p.y + t + lane);
                bubble /= 0.72 + 0.48 * frac(seed * 6.27);
                float ring = min(abs(length(bubble) - 0.078),
                                 abs(length(bubble + float2(0.21 * (seed - 0.5), 0.18 + 0.07 * seed)) - 0.044));
                float bubbles = (1 - smoothstep(0.006, 0.012 + pixel, ring))
                              * smoothstep(0.12, 0.45, d) * saturate(0.023 / pixel);
                body = lerp(body, _SurfaceColor.rgb, bubbles * 0.68);
                float opacity = lerp(saturate(_Color.a * (1.18 + 0.22 * deep)), saturate(_Color.a * 1.58), rim);
                return float4(body * SampleWorldLight(p), _Color.a >= 1.0 ? 1.0 : alpha * opacity);
            }
            ENDCG
        }
    }
}
