// Rain: a few thousand thin streaks in a box that wraps around the camera, moved entirely in
// the vertex shader (no CPU work). Streaks point along the drop's speed relative to the camera,
// so at speed the rain flies at the windscreen. Drops in a headlight beam light up.
// The mesh is built by RainEffect.cs: per streak, uv0 = corner (x: -1/1 across, y: 0 head, 1 tail)
// and uv1 = (random position in the box xyz, rank 0..1). Streaks ranked above the rain amount
// are left out, so light rain draws fewer of them.
Shader "GTR/Retro Rain"
{
    Properties
    {
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Rain"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GTR.hlsl"

            float4 _GTR_RainParams;      // x = amount 0..1, y = fall speed m/s, z = streak length scale, w = shelter 0..1
            float4 _GTR_RainBox;         // xyz size of the box around the camera
            float4 _GTR_RainWind;        // xyz wind, m/s
            float4 _GTR_CameraVelocity;  // xyz, m/s
            float4 _GTR_RainColor;       // rgb drop colour in the ambient light, a = opacity
            float4 _GTR_RainNear;        // x = distance drops start to show, y = over how far they fade in (0 = defaults)

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 corner     : TEXCOORD0;
                float4 seed       : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color       : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float4 s = input.seed;
                float amount = _GTR_RainParams.x * (1.0 - _GTR_RainParams.w);
                if (s.w >= amount)
                {
                    o.positionCS = float4(0, 0, 0, 0); // left out: degenerate, clipped
                    o.color = 0;
                    return o;
                }

                float3 box = _GTR_RainBox.xyz;
                float speed = _GTR_RainParams.y * (0.85 + 0.3 * frac(s.x * 17.3 + s.z * 7.1));
                float3 velocity = float3(_GTR_RainWind.x, -speed, _GTR_RainWind.z);

                // Each drop falls through the box forever; the box follows the camera (a little
                // ahead of it at speed) and wraps, so the rain is fixed in the world.
                float3 origin = _WorldSpaceCameraPos - box * 0.5 + _GTR_CameraVelocity.xyz * 0.3;
                float3 p = s.xyz * box + velocity * _Time.y;
                p = origin + frac((p - origin) / box) * box;

                float3 relative = velocity - _GTR_CameraVelocity.xyz;
                float relativeSpeed = max(length(relative), 0.001);
                float3 along = relative / relativeSpeed;
                float len = clamp(relativeSpeed * 0.045 * _GTR_RainParams.z, 0.3, 3.0);

                float3 toDrop = p - _WorldSpaceCameraPos;
                float dist = length(toDrop);
                float3 side = cross(along, toDrop / max(dist, 0.001));
                side *= rsqrt(max(dot(side, side), 1e-6));
                float width = max(0.012, dist * 0.0032);

                float3 world = p + along * (input.corner.y - 0.5) * len + side * input.corner.x * width;
                o.positionCS = TransformWorldToHClip(world);

                // Fade in close to the camera and out towards the edges of the box. In the car the
                // near drops are left out altogether: they'd be inside the cabin or a hand's width
                // from the glass, and draw as long grey bars across the hood and the car ahead.
                float nearStart = _GTR_RainNear.x > 0 ? _GTR_RainNear.x : 0.7;
                float nearFade = _GTR_RainNear.y > 0 ? _GTR_RainNear.y : 1.5;
                float fade = saturate((dist - nearStart) / nearFade) * saturate((min(box.x, box.z) * 0.5 - dist) / 4.0);
                half3 light = _GTR_RainColor.rgb + GTR_LightsAtPoint(p) * 0.6;
                half head = lerp(1.0, 0.35, input.corner.y);
                o.color = half4(light, _GTR_RainColor.a * fade * head);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                return i.color;
            }
            ENDHLSL
        }
    }

    FallBack Off
}
