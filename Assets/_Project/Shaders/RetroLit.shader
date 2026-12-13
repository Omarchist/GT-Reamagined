// Late-90s console look for URP:
//  - vertices snap to a low-resolution grid (the "wobble")
//  - affine (non perspective-correct) texture mapping (the "warp") on everything further than
//    a few car lengths away; nearer the camera textures stay perspective-correct, so the big
//    ground and road polygons there don't smear into stretched bands
//  - per-vertex lighting from the main light + ambient
//  - linear distance fog
Shader "GTR/Retro Lit"
{
    Properties
    {
        [MainTexture] _BaseMap ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [Toggle] _UseVertexColor ("Use Vertex Colors", Float) = 0
        _SnapStrength ("Vertex Snap Strength", Range(0, 1)) = 1
        _AffineStrength ("Affine Texture Warp", Range(0, 1)) = 1
        _Emission ("Self Illumination", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _UseVertexColor;
            half _SnapStrength;
            half _AffineStrength;
            half _Emission;
        CBUFFER_END

        // Set globally by RetroCamera: xy = virtual screen resolution used for snapping.
        float4 _GTR_SnapResolution;

        // Set globally by RetroCamera: distance from the camera, in metres, where the affine
        // warp starts. 0 (not set, e.g. editor previews) uses the default below.
        float _GTR_AffineStart;
        #define GTR_DEFAULT_AFFINE_START 15.0

        // Texture coordinates are interpolated as (uv * h, h) and divided per pixel. With the
        // GPU's perspective-correct interpolation that gives:
        //   h = 1         -> perspective-correct UVs (vertices near the camera)
        //   h = w / start -> affine UVs, the 90s warp (vertices beyond 'start')
        // A triangle reaching from the near plane into the distance is weighted towards its
        // near vertices, so it no longer smears, while small distant triangles keep the warp.
        float AffineDepthWeight(float clipW)
        {
            float start = _GTR_AffineStart > 0 ? _GTR_AffineStart : GTR_DEFAULT_AFFINE_START;
            return max(1.0, clipW / start);
        }

        float4 SnapClipPosition(float4 positionCS)
        {
            if (_GTR_SnapResolution.x <= 0 || positionCS.w <= 0)
                return positionCS;
            float2 halfRes = _GTR_SnapResolution.xy * 0.5;
            float2 ndc = positionCS.xy / positionCS.w;
            float2 snapped = round(ndc * halfRes) / halfRes;
            positionCS.xy = lerp(positionCS.xy, snapped * positionCS.w, _SnapStrength);
            return positionCS;
        }
        ENDHLSL

        Pass
        {
            Name "RetroForward"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS               : SV_POSITION;
                float3 uvAffine                 : TEXCOORD0; // uv * h, h (see AffineDepthWeight)
                float2 uvPerspective            : TEXCOORD1;
                half3 lighting                  : TEXCOORD2;
                half fogFactor                  : TEXCOORD3;
                half4 color                     : COLOR;
            };

            Varyings vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings o;

                VertexPositionInputs pos = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = SnapClipPosition(pos.positionCS);

                float2 uv = TRANSFORM_TEX(input.uv, _BaseMap);
                float h = AffineDepthWeight(pos.positionCS.w);
                o.uvAffine = float3(uv * h, h);
                o.uvPerspective = uv;

                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                Light mainLight = GetMainLight();
                half3 diffuse = mainLight.color * saturate(dot(normalWS, mainLight.direction));
                half3 ambient = SampleSH(normalWS);
                o.lighting = lerp(diffuse + ambient, half3(1, 1, 1), _Emission);

                o.color = lerp(half4(1, 1, 1, 1), input.color, _UseVertexColor);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uvAffine = i.uvAffine.xy / i.uvAffine.z;
                float2 uv = lerp(i.uvPerspective, uvAffine, _AffineStrength);
                half4 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor * i.color;
                col.rgb *= i.lighting;
                col.rgb = MixFog(col.rgb, i.fogFactor);
                return half4(col.rgb, 1);
            }
            ENDHLSL
        }

        // Lets the URP depth prepass and depth texture see retro objects.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float4 vert(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return SnapClipPosition(TransformObjectToHClip(input.positionOS.xyz));
            }

            half frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
