// Ikan latar dekoratif (Sunpetall Bay): gradient map satu tone.
// luminance sprite -> lerp(_ShadowColor, _LightColor), alpha dikali _LayerAlpha.
// Tidak memakai warna RGB SpriteRenderer (hanya alpha-nya, untuk fade).
// Ikut gelap sesuai kedalaman Acep dan berbaur ke warna air lewat global dari DepthAtmosphereController
// (_PayDueSunDir.w = depth01, _PayDueFogColor = warna air).
// Mendukung deform renang PayDueSwimDeform.hlsl (dikendalikan BackgroundFishSpawner lewat MaterialPropertyBlock).
Shader "PayDue/2D/BGFishTint"
{
    Properties
    {
        _MainTex("Sprite", 2D) = "white" {}

        [Header(Gradient Map)]
        [MaterialToggle] _SilhouetteMode("Pure Solid Silhouette", Float) = 0
        _SilhouetteColor("Silhouette Base Color", Color) = (0.08, 0.30, 0.36, 1)
        _ShadowColor("Shadow Color", Color) = (0.12, 0.42, 0.37, 1)
        _LightColor("Light Color", Color) = (0.50, 0.88, 0.69, 1)
        _LumRange("Luminance Range (min, max)", Vector) = (0.05, 0.95, 0, 0)
        _ToneSteps("Tone Steps (0 = halus)", Range(0, 8)) = 4
        _LayerAlpha("Layer Alpha", Range(0, 1)) = 0.85

        [Header(Water and Depth)]
        _WaterBlend("Blend ke Warna Air", Range(0, 1)) = 0.25
        _DeepBrightness("Kecerahan di Dasar", Range(0, 1)) = 0.35
        _FallbackWaterColor("Warna Air (fallback)", Color) = (0.30, 0.79, 0.77, 1)

        [Header(Swim Wave  runtime by BackgroundFishSpawner)]
        [HideInInspector] _SwimWaveAmp("Swim Wave Amplitude (texel)", Float) = 0
        [HideInInspector] _SwimWavePhase("Swim Wave Phase", Float) = 0
        [HideInInspector] _SwimWaveCount("Swim Wave Count", Float) = 1
        [HideInInspector] _SwimWaveDir("Swim Wave Direction", Float) = 1
        [HideInInspector] _SwimWaveRowPhase("Swim Wave Row Phase", Float) = 0
        [HideInInspector] _SwimPixelSnap("Swim Wave Pixel Snap", Float) = 1
        [HideInInspector] _SwimTilt("Swim Tilt (rad)", Float) = 0
        [HideInInspector] _SwimTurnScale("Swim Turn Scale", Float) = 1
        [HideInInspector] _SwimPivotWS("Swim Pivot WS (head xy, center zw)", Vector) = (0,0,0,0)

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

        struct Attributes
        {
            COMMON_2D_INPUTS
            half4 color : COLOR;
            UNITY_SKINNED_VERTEX_INPUTS
        };

        struct Varyings
        {
            COMMON_2D_OUTPUTS
            half4 color : COLOR;
        };

        #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

        // _MainTex & sampler_MainTex sudah dideklarasikan oleh 2DCommon.hlsl.
        float4 _MainTex_TexelSize;

        // Global dari DepthAtmosphereController (di luar UnityPerMaterial).
        float4 _PayDueSunDir;
        half4 _PayDueFogColor;

        CBUFFER_START(UnityPerMaterial)
            half4 _Color;
            float _SilhouetteMode;
            half4 _SilhouetteColor;
            half4 _ShadowColor;
            half4 _LightColor;
            float4 _LumRange;
            float _ToneSteps;
            float _LayerAlpha;
            float _WaterBlend;
            float _DeepBrightness;
            half4 _FallbackWaterColor;
            float _SwimWaveAmp;
            float _SwimWavePhase;
            float _SwimWaveCount;
            float _SwimWaveDir;
            float _SwimWaveRowPhase;
            float _SwimPixelSnap;
            float _SwimTilt;
            float _SwimTurnScale;
            float4 _SwimPivotWS;
        CBUFFER_END

        #include "Assets/_Project/Shaders/PayDueSwimDeform.hlsl"

        Varyings BGFishVertex(Attributes input)
        {
            UNITY_SKINNED_VERTEX_COMPUTE(input);
            SetUpSpriteInstanceProperties();
            input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

            Varyings o = CommonUnlitVertex(input);
            o.positionCS = TransformWorldToHClip(PayDueSwimDeformWS(TransformObjectToWorld(input.positionOS)));
            // Hanya alpha renderer yang dipakai (untuk fade); RGB diabaikan.
            o.color = half4(1, 1, 1, input.color.a * _Color.a * unity_SpriteColor.a);
            return o;
        }

        half4 BGFishFragment(Varyings input) : SV_Target
        {
            float2 uv = PayDueSwimWaveUV(input.uv);
            half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv);
            half alpha = tex.a * input.color.a * (half)_LayerAlpha;
            if (alpha <= 0.001h)
                discard;

            half3 rgb;
            if (_SilhouetteMode > 0.5)
            {
                // Full solid silhouette matching parallax depth & ocean fog (zero internal sprite details)
                rgb = _SilhouetteColor.rgb;
            }
            else
            {
                half lum = dot(tex.rgb, half3(0.299h, 0.587h, 0.114h));
                float lumMin = _LumRange.x;
                float lumMax = max(_LumRange.y, lumMin + 0.001);
                half t = (half)saturate((lum - lumMin) / (lumMax - lumMin));
                if (_ToneSteps >= 1.0)
                {
                    // Bertingkat supaya tetap terasa pixel art (tanpa gradasi halus).
                    float steps = floor(_ToneSteps);
                    t = (half)(floor(t * steps + 0.5) / steps);
                }

                rgb = lerp(_ShadowColor.rgb, _LightColor.rgb, t);
            }

            bool hasDepthGlobals = (_PayDueSunDir.x * _PayDueSunDir.x + _PayDueSunDir.y * _PayDueSunDir.y) > 0.0001;
            half depth01 = hasDepthGlobals ? (half)saturate(_PayDueSunDir.w) : 0.0h;
            rgb *= lerp(1.0h, (half)_DeepBrightness, depth01);

            half3 waterColor = (dot(_PayDueFogColor.rgb, _PayDueFogColor.rgb) > 0.0001h) ? _PayDueFogColor.rgb : _FallbackWaterColor.rgb;
            rgb = lerp(rgb, waterColor, (half)_WaterBlend);

            return half4(rgb, alpha);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma vertex BGFishVertex
            #pragma fragment BGFishFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex BGFishVertex
            #pragma fragment BGFishFragment
            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE
            ENDHLSL
        }
    }

    Fallback "Sprites/Default"
}
