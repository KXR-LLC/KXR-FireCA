// Draws each Wind Particle as a ribbon along the trail of the particle (docs/decisions.md, decision D45).
// The ribbon is bright at the head and fades to nothing at the tail, so it shows the direction of the wind.
// The color is the wind speed with the color map of the Surface wind Overlay (0 to 20 m/s), or the vertical
// wind. A dark edge keeps the ribbon visible over bright terrain. The blend is a normal alpha blend, so the
// ribbons do not add up to white. The shader is a hand-written HDRP forward pass.
// One particle is _TrailPoints segments of 6 vertices. A ribbon faces the camera and is at least 5 pixels wide at the head.
Shader "FireCA/WindParticles"
{
    Properties
    {
        _Brightness("Brightness", Float) = 0.9
        _Opacity("Opacity", Float) = 0.85
        _SizeM("Ribbon width (m)", Float) = 5
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"

            struct Particle
            {
                float4 positionAge;
                float4 velocitySeed;
            };

            StructuredBuffer<Particle> _Particles;
            StructuredBuffer<float4> _Trail;
            float _Brightness;
            float _Opacity;
            float _LifeS;
            float _SizeM;
            int _TrailPoints;
            int _TrailHead;
            float _TrailFraction;   // the time since the newest entry of the trail, over the time between two entries
            int _ColorMode;         // 0: wind speed, 1: vertical wind
            float _VerticalRange;   // the vertical wind with the full color, m/s

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR0;
                float3 ribbon : TEXCOORD0;  // x: 0 at the head and 1 at the tail, y: -1 to 1 across
            };

            // Point j of the ribbon of a particle. Point 0 is the particle. Point _TrailPoints is the tail.
            float3 RibbonPoint(uint particle, int j, float3 head)
            {
                int n = _TrailPoints;
                j = clamp(j, 0, n);
                if (j == 0)
                    return head;
                uint base = particle * (uint)n;
                // Entry k of the trail, from the newest entry (k = 0) to the oldest (k = n - 1).
                int k = j - 1;
                float3 a = _Trail[base + (uint)((_TrailHead - k + 2 * n) % n)].xyz;
                if (j < n)
                    return a;
                // The tail moves from the oldest entry to the entry before it, so the tail does not jump when the
                // trail takes a new entry.
                float3 b = _Trail[base + (uint)((_TrailHead - (k - 1) + 2 * n) % n)].xyz;
                return lerp(a, b, saturate(_TrailFraction));
            }

            float2 ToPixels(float4 cs) { return cs.xy / cs.w * 0.5 * _ScreenSize.xy; }

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                Varyings o;
                // Corners of a segment: (end, side) for the two triangles 0 1 2 and 2 1 3.
                static const float2 corners[6] =
                {
                    float2(0.0, -1.0), float2(0.0, 1.0), float2(1.0, -1.0),
                    float2(1.0, -1.0), float2(0.0, 1.0), float2(1.0, 1.0),
                };
                uint perParticle = 6u * (uint)_TrailPoints;
                uint particle = vertexId / perParticle;
                int segment = (int)((vertexId % perParticle) / 6u);
                float2 corner = corners[vertexId % 6u];
                Particle p = _Particles[particle];
                float3 velocity = p.velocitySeed.xyz;
                float speed = length(velocity);
                float age = p.positionAge.w;
                float3 head = p.positionAge.xyz;

                int j = segment + (int)corner.x;
                float3 here = RibbonPoint(particle, j, head);
                float3 before = RibbonPoint(particle, j - 1, head);
                float3 after = RibbonPoint(particle, j + 1, head);
                float3 segmentA = RibbonPoint(particle, segment, head);
                float3 segmentB = RibbonPoint(particle, segment + 1, head);

                float4 hereCS = TransformWorldToHClip(GetCameraRelativePositionWS(here));
                float4 beforeCS = TransformWorldToHClip(GetCameraRelativePositionWS(before));
                float4 afterCS = TransformWorldToHClip(GetCameraRelativePositionWS(after));

                float3 color;
                if (_ColorMode == 1)
                {
                    // Blue for sinking air, white for level flow, orange for rising air.
                    float v = clamp(velocity.y / max(_VerticalRange, 0.1), -1.0, 1.0);
                    color = v < 0.0 ? lerp(float3(0.95, 0.97, 1.0), float3(0.15, 0.50, 1.0), -v) : lerp(float3(0.95, 0.97, 1.0), float3(1.0, 0.50, 0.10), v);
                }
                else
                {
                    // Wind speed from 0 to 20 m/s: pale blue, white, yellow, orange. The colors are bright at each
                    // speed, so a slow particle shows over the terrain. The color map of the Surface wind Overlay
                    // is too dark at its low end for a thin ribbon.
                    float s = saturate(speed / 20.0);
                    color = s < 0.25 ? lerp(float3(0.55, 0.85, 1.0), float3(1.0, 1.0, 1.0), s / 0.25)
                          : s < 0.6 ? lerp(float3(1.0, 1.0, 1.0), float3(1.0, 0.90, 0.35), (s - 0.25) / 0.35)
                          : lerp(float3(1.0, 0.90, 0.35), float3(1.0, 0.45, 0.15), (s - 0.6) / 0.4);
                }
                float t = (float)j / (float)_TrailPoints;
                float fade = saturate(age * 1.5) * saturate((_LifeS - age) * 0.7) * p.velocitySeed.w;
                // A segment of no length belongs to a new particle with no trail yet.
                float segmentLength = length(segmentB - segmentA);
                fade *= saturate(segmentLength * 4.0);
                o.color = float4(color * _Brightness, fade * _Opacity);
                o.ribbon = float3(t, corner.y, 0.0);

                // A ribbon with a point behind the camera is not drawn.
                if (hereCS.w < 0.05 || beforeCS.w < 0.05 || afterCS.w < 0.05)
                {
                    o.positionCS = float4(0.0, 0.0, -1.0, 1.0);
                    o.color.a = 0.0;
                    return o;
                }

                // Widen the ribbon in screen space, across the direction of the trail at this point.
                float2 along = ToPixels(afterCS) - ToPixels(beforeCS);
                float alongLength = length(along);
                along = alongLength > 1.0e-3 ? along / alongLength : float2(1.0, 0.0);
                float2 across = float2(-along.y, along.x);
                float pixelsPerMeter = abs(UNITY_MATRIX_P[1][1]) * 0.5 * _ScreenSize.y / hereCS.w;
                // The ribbon narrows toward the tail.
                float halfWidthPx = max(0.5 * _SizeM * pixelsPerMeter, 2.5) * lerp(1.0, 0.45, t);
                hereCS.xy += across * corner.y * halfWidthPx * 2.0 * _ScreenSize.zw * hereCS.w;
                o.positionCS = hereCS;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float side = abs(i.ribbon.y);
                // The ribbon fades toward the tail and has a soft border.
                float alpha = i.color.a * pow(saturate(1.0 - i.ribbon.x), 1.4) * saturate((1.0 - side) * 3.0);
                // A dark edge on both sides shows the ribbon over bright terrain. The bright core shows it over dark terrain.
                float core = smoothstep(0.8, 0.45, side);
                float3 color = lerp(i.color.rgb * 0.04, i.color.rgb, core);
                return float4(color, alpha);
            }
            ENDHLSL
        }
    }
}
