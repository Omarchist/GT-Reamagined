// Soft oval shadow drawn under cars. Darkens what's below with a rounded falloff.
Shader "GTR/Blob Shadow"
{
    Properties
    {
        _Darkness ("Darkness", Range(0, 1)) = 0.55
        _Softness ("Edge Softness", Range(0.01, 1)) = 0.45
    }

    SubShader
    {
        Tags { "Queue" = "Transparent-10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        ZWrite Off
        Cull Off
        Blend DstColor Zero
        Offset -1, -1

        Pass
        {
            Name "BlobShadow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _Darkness;
                half _Softness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv * 2 - 1;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                // Rounded rectangle falloff, so a long car gets a long shadow.
                float2 d = abs(i.uv);
                float r = length(max(d - (1 - _Softness), 0)) / _Softness;
                half shade = 1 - _Darkness * saturate(1 - r);
                return half4(shade, shade, shade, 1);
            }
            ENDHLSL
        }
    }
}
