// Late-90s console look for URP:
//  - vertices snap to a low-resolution grid (the "wobble")
//  - affine (non perspective-correct) texture mapping (the "warp") on everything further than
//    a few car lengths away; nearer the camera textures stay perspective-correct, so the big
//    ground and road polygons there don't smear into stretched bands
//  - per-vertex lighting from the main light (sun or moon) + ambient
//  - per-pixel light from the game's own lights (headlights, floodlights; see GTR.hlsl)
//  - wet roads: darker, with sky reflections, puddles and light glints (_WetResponse)
//  - glowing car lamps from a lamp mask (_GlowMap: R = headlamps, G = tail lamps)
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
        _WetResponse ("Gets Wet (roads 1, grass less)", Range(0, 1)) = 0
        [NoScaleOffset] _GlowMap ("Lamp Mask (R head, G tail)", 2D) = "black" {}
        _LampHead ("Headlamps On", Range(0, 1)) = 0
        _LampTail ("Tail Lamps On", Range(0, 1)) = 0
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
            half _WetResponse;
            half _LampHead;
            half _LampTail;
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
            #include "GTR.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_GlowMap);
            SAMPLER(sampler_GlowMap);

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
                float3 positionWS               : TEXCOORD4;
                float3 normalWS                 : TEXCOORD5;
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
                half3 ambient = GTR_Ambient(normalWS, SampleSH(normalWS));
                o.lighting = lerp(diffuse + ambient, half3(1, 1, 1), _Emission);

                o.color = lerp(half4(1, 1, 1, 1), input.color, _UseVertexColor);
                o.fogFactor = ComputeFogFactor(pos.positionCS.z);
                o.positionWS = pos.positionWS;
                o.normalWS = normalWS;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uvAffine = i.uvAffine.xy / i.uvAffine.z;
                float2 uv = lerp(i.uvPerspective, uvAffine, _AffineStrength);
                half3 albedo = (SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv) * _BaseColor * i.color).rgb;

                // Wet surfaces darken, more so where puddles gather.
                half wet = saturate(_GTR_Wetness * _WetResponse);
                half puddle = 0;
                if (wet > 0.001)
                {
                    puddle = GTR_Puddles(i.positionWS.xz) * saturate(wet * 2.0 - 0.6);
                    albedo *= 1.0 - wet * (0.30 + 0.20 * puddle);
                }

                half3 lit = i.lighting;
                half3 extra = 0;
                if (_GTR_LightCount > 0.5 || wet > 0.001)
                {
                    float3 n = normalize(i.normalWS);
                    float3 v = normalize(_WorldSpaceCameraPos - i.positionWS);
                    float3 r = reflect(-v, n);
                    half3 diffuse, specular;
                    GTR_LightsDiffuseSpecular(i.positionWS, n, r, 48, diffuse, specular);
                    lit += diffuse * (1.0 - _Emission);

                    if (wet > 0.001)
                    {
                        // Sky reflections (strongest at a glancing angle) and glints of the sun,
                        // moon and every light, stretched out along the wet road.
                        half shine = wet * lerp(0.4, 1.0, puddle);
                        half fresnel = 0.05 + 0.95 * pow(1.0 - saturate(dot(n, v)), 5.0);
                        Light mainLight = GetMainLight();
                        extra += GTR_SkyColor(r) * fresnel * shine * 0.75;
                        extra += mainLight.color * pow(saturate(dot(r, mainLight.direction)), 80.0) * shine * 1.5;
                        extra += specular * shine * 1.3;
                    }
                }

                half3 col = albedo * lit + extra;

                // Car lamps, unaffected by the lighting and seen through more of the fog.
                half3 glowMask = SAMPLE_TEXTURE2D(_GlowMap, sampler_GlowMap, uv).rgb;
                half head = glowMask.r * _LampHead;
                half tail = glowMask.g * _LampTail;
                col += head * half3(1.5, 1.42, 1.2) + tail * half3(1.7, 0.12, 0.08);
                half fog = lerp(i.fogFactor, 1.0, saturate(max(head, tail)) * 0.7);

                col = MixFog(col, fog);
                return half4(col, 1);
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
