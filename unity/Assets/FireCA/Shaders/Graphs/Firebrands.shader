// Draws each Firebrand as a bright streak along its velocity. The streak fades with the age of the Firebrand
// (docs/07-suppression-spotting.md, "Display and controls"). The shader is a hand-written HDRP forward pass.
// One slot of the Firebrand buffer is one quad of 6 vertices that faces the camera. A free slot draws nothing.
Shader "FireCA/Firebrands"
{
    Properties
    {
        _Brightness("Brightness", Float) = 3.0
        _StreakSeconds("Streak length (s)", Float) = 0.6
        _SizeM("Streak width (m)", Float) = 1.2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "HDRenderPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Name "ForwardOnly"
            Tags { "LightMode" = "ForwardOnly" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "Packages/com.unity.render-pipelines.high-definition/Runtime/ShaderLibrary/ShaderVariables.hlsl"
            #include "../Compute/Firebrands.hlsl"

            StructuredBuffer<Firebrand> _Brands;
            float _Brightness;
            float _StreakSeconds;
            float _SizeM;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR0;
                float2 quad : TEXCOORD0;    // x: 0 at the head and 1 at the tail, y: -1 to 1 across the streak
            };

            Varyings Vert(uint vertexId : SV_VertexID)
            {
                Varyings o;
                static const float2 corners[6] =
                {
                    float2(0.0, -1.0), float2(0.0, 1.0), float2(1.0, -1.0),
                    float2(1.0, -1.0), float2(0.0, 1.0), float2(1.0, 1.0),
                };
                Firebrand b = _Brands[vertexId / 6u];
                float2 corner = corners[vertexId % 6u];
                o.quad = corner;
                o.color = float4(0.0, 0.0, 0.0, 0.0);
                o.positionCS = float4(0.0, 0.0, -1.0, 1.0);
                if (b.life <= 0.0)
                    return o;

                float speed = length(b.velocity);
                float3 direction = speed > 1.0e-4 ? b.velocity / speed : float3(0.0, -1.0, 0.0);
                float streakM = max(speed * _StreakSeconds, 2.0 * _SizeM);
                float3 headWS = b.position;
                float3 tailWS = headWS - direction * streakM;
                float4 headCS = TransformWorldToHClip(GetCameraRelativePositionWS(headWS));
                float4 tailCS = TransformWorldToHClip(GetCameraRelativePositionWS(tailWS));
                if (headCS.w < 0.05 || tailCS.w < 0.05)
                    return o;

                // A new Firebrand is yellow, and an old one is a dim red.
                float burn = saturate(1.0 - b.age / b.life);
                float3 color = lerp(float3(1.0, 0.16, 0.03), float3(1.0, 0.78, 0.30), burn);
                o.color = float4(color * _Brightness, lerp(0.25, 1.0, burn));

                float2 headPx = headCS.xy / headCS.w * 0.5 * _ScreenSize.xy;
                float2 tailPx = tailCS.xy / tailCS.w * 0.5 * _ScreenSize.xy;
                float2 along = tailPx - headPx;
                float alongLength = length(along);
                along = alongLength > 1.0e-3 ? along / alongLength : float2(1.0, 0.0);
                float2 across = float2(-along.y, along.x);
                float4 endCS = corner.x > 0.5 ? tailCS : headCS;
                float pixelsPerMeter = abs(UNITY_MATRIX_P[1][1]) * 0.5 * _ScreenSize.y / endCS.w;
                float halfWidthPx = max(0.5 * _SizeM * pixelsPerMeter, 1.0);
                endCS.xy += across * corner.y * halfWidthPx * 2.0 * _ScreenSize.zw * endCS.w;
                o.positionCS = endCS;
                return o;
            }

            float4 Frag(Varyings i) : SV_Target
            {
                float side = saturate(1.0 - i.quad.y * i.quad.y);
                float alpha = i.color.a * (1.0 - i.quad.x) * side;
                return float4(i.color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}
