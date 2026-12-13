// Time Trial ghost car. See-through the 90s way: every other pixel of the low-res screen is
// left out (a checkerboard "mesh"), so no sorting or blending is needed. Tinted, lightly lit,
// and vertex-snapped like everything else.
Shader "GTR/Ghost"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _Tint ("Tint", Color) = (0.65, 0.85, 1.0, 1)
        _TintStrength ("Tint Strength", Range(0, 1)) = 0.55
        _SnapStrength ("Vertex Snap Strength", Range(0, 1)) = 1
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "GhostForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _Tint;
                half _TintStrength;
                half _SnapStrength;
            CBUFFER_END

            float4 _GTR_SnapResolution;

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                half3 lighting    : TEXCOORD1;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                if (_GTR_SnapResolution.x > 0 && positionCS.w > 0)
                {
                    float2 halfRes = _GTR_SnapResolution.xy * 0.5;
                    float2 snapped = round(positionCS.xy / positionCS.w * halfRes) / halfRes;
                    positionCS.xy = lerp(positionCS.xy, snapped * positionCS.w, _SnapStrength);
                }
                o.positionCS = positionCS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);

                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                Light mainLight = GetMainLight();
                o.lighting = mainLight.color * (0.5 + 0.5 * saturate(dot(normalWS, mainLight.direction))) + 0.25;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Checkerboard on the screen's pixels.
                uint2 pixel = (uint2)i.positionCS.xy;
                clip(((pixel.x + pixel.y) & 1u) == 0u ? 1.0 : -1.0);

                half4 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                col.rgb = lerp(col.rgb, _Tint.rgb * (0.4 + 0.6 * dot(col.rgb, half3(0.299, 0.587, 0.114))), _TintStrength);
                col.rgb *= i.lighting;
                return half4(col.rgb, 1);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
