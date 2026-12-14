// Sky dome for the time of day and weather (WeatherSystem.cs): a gradient from the horizon
// (the fog colour) to the top of the sky, a sun disc with a glow, a moon, single-pixel stars
// at night and banded clouds that thicken into a grey lid when it's overcast or raining.
// The dome is drawn first, around the camera, behind everything.
Shader "GTR/Retro Sky"
{
    Properties
    {
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Sky"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest Always
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GTR.hlsl"

            float4 _GTR_SunDir;      // xyz towards the sun, w = how visible the disc is
            float4 _GTR_SunColor;    // rgb disc and glow colour
            float4 _GTR_MoonDir;     // xyz towards the moon, w = how visible it is
            float4 _GTR_SkyParams;   // x = stars, y = cloud cover, z = cloud drift, w = unused
            float4 _GTR_CloudColor;  // rgb lit cloud colour, a = cloud underside darkness

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 dir        : TEXCOORD0;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 dir = normalize(input.positionOS.xyz);
                // Always centred on the camera, well inside the far plane.
                o.positionCS = TransformWorldToHClip(_WorldSpaceCameraPos + dir * 50.0);
                o.dir = dir;
                return o;
            }

            float CloudNoise(float2 p)
            {
                float n = GTR_ValueNoise(p) * 0.55;
                n += GTR_ValueNoise(p * 2.1 + 3.7) * 0.3;
                n += GTR_ValueNoise(p * 4.3 + 9.1) * 0.15;
                return n;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = d.y;

                half3 col = lerp(_GTR_SkyHorizon.rgb, _GTR_SkyTop.rgb, pow(saturate(h), 0.55));
                if (h < 0)
                    col = _GTR_SkyHorizon.rgb * lerp(1.0, 0.9, saturate(-h * 4.0));

                // Sun glow and disc.
                float sd = dot(d, _GTR_SunDir.xyz);
                col += _GTR_SunColor.rgb * pow(saturate(sd), 10.0) * 0.35 * _GTR_SunDir.w;
                half3 sky = col;
                float sun = step(0.99925, sd) * _GTR_SunDir.w * step(-0.01, h);
                col = lerp(col, _GTR_SunColor.rgb * 1.6 + 0.4, sun);

                // Stars: one pixel each, on a grid of directions.
                if (_GTR_SkyParams.x > 0.001 && h > 0.03)
                {
                    float3 cell = floor(d * 260.0);
                    float r = GTR_Hash31(cell);
                    float star = step(0.9972, r) * (0.45 + 0.55 * frac(r * 173.0));
                    col += star * _GTR_SkyParams.x * saturate(h * 5.0);
                }

                // Moon.
                float md = dot(d, _GTR_MoonDir.xyz);
                col += half3(0.55, 0.62, 0.8) * pow(saturate(md), 90.0) * 0.25 * _GTR_MoonDir.w;
                float moon = smoothstep(0.99955, 0.99965, md) * _GTR_MoonDir.w;
                col = lerp(col, half3(0.88, 0.9, 0.95), moon);

                // Clouds, drawn on a flat layer overhead, in a few hard bands like an old game.
                float cover = _GTR_SkyParams.y;
                if (cover > 0.001 && h > -0.05)
                {
                    float2 p = d.xz / (max(h, 0.0) + 0.1) * 0.9 + float2(_GTR_SkyParams.z, _GTR_SkyParams.z * 0.37);
                    float n = CloudNoise(p);
                    float c = smoothstep(1.0 - cover - 0.1, 1.0 - cover + 0.25, n);
                    c = saturate(c + saturate((cover - 0.82) * 6.0)); // overcast: a closed lid
                    c = floor(c * 4.0 + 0.5) / 4.0;
                    half shade = lerp(1.0, 1.0 - _GTR_CloudColor.a, saturate(n * 1.4 - 0.2));
                    half3 cloud = _GTR_CloudColor.rgb * shade;
                    // Far clouds sink into the haze on the horizon.
                    cloud = lerp(cloud, sky, saturate(1.0 - h * 4.0) * 0.8);
                    col = lerp(col, cloud, c);
                }

                return half4(col, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
