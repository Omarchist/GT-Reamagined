// Spray thrown up by the tyres on a wet road (CarSpray in WeatherSystem.cs). Particles carry
// their colour (the ambient light) and fade in their vertex alpha; the GTR lights tint them, so
// spray behind a car glows red in its tail lamps at night. Drawn as soft round blobs.
Shader "GTR/Retro Spray"
{
    Properties
    {
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Spray"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "GTR.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                half fogFactor    : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(world);
                o.color = half4(input.color.rgb + GTR_LightsAtPoint(world) * 0.5, input.color.a);
                o.uv = input.uv;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float d = length(i.uv * 2.0 - 1.0);
                half a = saturate(1.0 - d);
                a = a * a * a * i.color.a; // soft edges, so blobs don't read as bubbles
                // A few hard steps rather than a smooth falloff.
                a = floor(a * 6.0 + 0.5) / 6.0;
                half3 col = MixFog(i.color.rgb, i.fogFactor);
                return half4(col, a);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
