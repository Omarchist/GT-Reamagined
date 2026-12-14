// Draws the low-resolution game image to the screen with reduced colour depth
// and ordered (Bayer) dithering, like a 15-bit colour console framebuffer.
// Photo mode adds colour grading and screen effects; the defaults leave the image as it is.
Shader "GTR/Retro Screen"
{
    Properties
    {
        [PerRendererData] _MainTex ("Game Image", 2D) = "black" {}
        _ColorLevels ("Colour Levels Per Channel", Range(2, 256)) = 32
        _DitherStrength ("Dither Strength", Range(0, 1)) = 1
        _Saturation ("Saturation", Range(0, 2)) = 1
        _Tint ("Tint", Color) = (1, 1, 1, 1)
        _Lift ("Black Lift", Range(0, 0.5)) = 0
        _Scanlines ("Scanlines", Range(0, 1)) = 0
        _Vignette ("Vignette", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Overlay" "RenderType" = "Opaque" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _ColorLevels;
            float _DitherStrength;
            float _Saturation;
            float4 _Tint;
            float _Lift;
            float _Scanlines;
            float _Vignette;

            static const float Bayer4x4[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv     : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                float4 col = tex2D(_MainTex, i.uv);

                // Grading (photo mode): saturation and tint, lifted blacks, vignette, scanlines.
                float luma = dot(col.rgb, float3(0.299, 0.587, 0.114));
                col.rgb = lerp(float3(luma, luma, luma), col.rgb, _Saturation) * _Tint.rgb;
                col.rgb = _Lift + col.rgb * (1.0 - _Lift);
                float2 centre = i.uv - 0.5;
                col.rgb *= 1.0 - _Vignette * saturate(dot(centre, centre) * 2.2);
                // Darkens the lower half of every low-res row, so the lines scale up with the pixels.
                float row = frac(i.uv.y * _MainTex_TexelSize.w);
                col.rgb *= 1.0 - _Scanlines * step(0.5, row);

                // Dither pattern is locked to the low-res pixels, so it scales up chunky.
                int2 pixel = int2(floor(i.uv * _MainTex_TexelSize.zw)) & 3;
                float threshold = Bayer4x4[pixel.y * 4 + pixel.x] / 16.0 - 0.5;

                float steps = max(_ColorLevels - 1.0, 1.0);
                col.rgb = floor(saturate(col.rgb) * steps + 0.5 + threshold * _DitherStrength) / steps;
                col.a = 1;
                return saturate(col);
            }
            ENDCG
        }
    }
}
