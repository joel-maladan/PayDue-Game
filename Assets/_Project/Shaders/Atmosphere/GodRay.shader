// Sinar matahari dekoratif (god ray) untuk Sunpetall Bay: unlit, additive, tidak menerangi objek lain.
// Dipasang pada SpriteRenderer dengan sprite persegi 1x1 unit berpivot ATAS-TENGAH, lalu di-scale (lebar, panjang).
// Bentuk sinar dihitung di ruang objek dari posisi dunia yang di-snap ke grid piksel (_PixelPPU),
// lalu intensitasnya dibuat bertingkat (_Steps) supaya satu gaya dengan pixel art.
// Kecerahan per sinar = alpha warna SpriteRenderer (diatur GodRayField: fade kedalaman, ayunan).
Shader "PayDue/2D/GodRay"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite (tidak dipakai)", 2D) = "white" {}
        _Color("Warna Sinar", Color) = (0.62, 0.95, 0.82, 1)
        _Intensity("Intensitas", Range(0, 2)) = 0.35
        _Steps("Tingkat Terang (0-1 = halus, 2+ = bertingkat)", Range(0, 8)) = 0
        _EdgeSoftness("Kelembutan Tepi (proporsi lebar)", Range(0.05, 1)) = 1
        _LengthFadePower("Pudar ke Bawah (pangkat)", Range(0.2, 4)) = 1.4
        _TopFade("Pudar di Pangkal (proporsi panjang)", Range(0, 0.5)) = 0.06
        _PixelPPU("Grid Piksel (PPU, 0 = tanpa snap)", Float) = 32

        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        // True GPU Screen blend: sinar bertumpuk lembut sinematik tanpa gosong putih.
        Blend One OneMinusSrcColor
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Attributes
        {
            float3 positionOS : POSITION;
            half4 color : COLOR;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            half4 color : COLOR;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _Intensity;
            float _Steps;
            float _EdgeSoftness;
            float _LengthFadePower;
            float _TopFade;
            float _PixelPPU;
        CBUFFER_END

        Varyings GodRayVertex(Attributes input)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            o.positionWS = TransformObjectToWorld(input.positionOS);
            o.positionCS = TransformWorldToHClip(o.positionWS);
            o.color = input.color;
            o.uv = input.uv;
            return o;
        }

        half4 GodRayFragment(Varyings input) : SV_Target
        {
            // Snap ke tengah piksel dunia, lalu ubah selisihnya ke UV lewat turunan layar
            // (aman untuk sprite batching yang sudah mentransformasi vertex ke ruang dunia).
            float ppu = max(1.0, _PixelPPU);
            float2 posWS = input.positionWS.xy;
            float2 snappedWS = (_PixelPPU > 0.5) ? (floor(posWS * ppu) + 0.5) / ppu : posWS;
            float2 dPdx = ddx(posWS);
            float2 dPdy = ddy(posWS);
            float2 uvPerWorldX = (abs(dPdx.x) > 1e-6) ? ddx(input.uv) / dPdx.x : float2(0.0, 0.0);
            float2 uvPerWorldY = (abs(dPdy.y) > 1e-6) ? ddy(input.uv) / dPdy.y : float2(0.0, 0.0);
            float2 delta = snappedWS - posWS;
            float2 uv = input.uv + delta.x * uvPerWorldX + delta.y * uvPerWorldY;

            // Sprite pivot atas-tengah: uv.x 0..1 melintang, uv.y 1 (pangkal/atas) .. 0 (ujung bawah).
            float across = saturate(abs(uv.x - 0.5) * 2.0);
            float along = saturate(1.0 - uv.y);

            float edge = 1.0 - smoothstep(1.0 - _EdgeSoftness, 1.0, across);
            float lengthFade = pow(saturate(1.0 - along), _LengthFadePower);
            float topFade = (_TopFade > 0.001) ? smoothstep(0.0, _TopFade, along) : 1.0;

            float v = edge * lengthFade * topFade;
            // _Steps < 2: gradasi halus. _Steps >= 2: bertingkat gaya pixel art.
            float q = v;
            if (_Steps >= 2.0)
            {
                float steps = floor(_Steps);
                q = floor(v * steps + 0.5) / steps;
            }

            half3 rgb = _Color.rgb * input.color.rgb * (half)(q * _Intensity) * input.color.a;
            return half4(rgb, 1.0h);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex GodRayVertex
            #pragma fragment GodRayFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex GodRayVertex
            #pragma fragment GodRayFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
