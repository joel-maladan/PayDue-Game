Shader "PayDue/2D/PixelLitSprite2D"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask", 2D) = "white" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [Header(Pixel Lighting)]
        _LightPixelsPerUnit("Light Grid PPU", Float) = 32
        _LightBands("Light Shading Bands", Range(2, 12)) = 5
        _DitherStrength("Pixel Dither Strength", Range(0, 1)) = 0.22
        _HighlightBoost("Highlight Boost", Range(0.5, 2.0)) = 1.12

        [Header(Shadow Shading)]
        _ShadowColor("Shadow Tint (Neutral)", Color) = (0.14, 0.13, 0.12, 1)
        _ShadowStrength("Shadow Tint Strength", Range(0, 1)) = 0.30

        [Header(Pixel Sprite Form and Rim Shading)]
        [MaterialToggle] _EnableSpriteShading("Enable Sprite Rim & Form Shading", Float) = 1
        _RimColor("Top Rim Light Color", Color) = (1.0, 0.96, 0.88, 1)
        _RimStrength("Top Rim Strength", Range(0, 1)) = 0.24
        _BottomShadeStrength("Bottom Edge Shade", Range(0, 0.6)) = 0.16
        _FormShadeStrength("Vertical Form Shading", Range(0, 0.4)) = 0.10

        [HideInInspector] _Color("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor("RendererColor", Color) = (1,1,1,1)
        [HideInInspector] _AlphaTex("External Alpha", 2D) = "white" {}
        [HideInInspector] _EnableExternalAlpha("Enable External Alpha", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Off
        ZWrite [_ZWrite]

        Pass
        {
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex PixelLitVertex
            #pragma fragment PixelLitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_INPUTS
                half4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
                half4 color : COLOR;
                float3 pixelPosWS : TEXCOORD4;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/LightingUtility.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightVariables.hlsl"
            #if defined(DEBUG_DISPLAY)
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Debug/Debugging2D.hlsl"
            #endif
            #include "Assets/_Project/Shaders/PixelLighting2DNodes.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            TEXTURE2D(_MaskTex);
            SAMPLER(sampler_MaskTex);
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_TexelSize;
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _BottomShadeStrength;
                float _FormShadeStrength;
            CBUFFER_END

            Varyings PixelLitVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 posWS = TransformObjectToWorld(input.positionOS);
                o.positionCS = TransformWorldToHClip(posWS);
                o.pixelPosWS = posWS;
                o.uv = input.uv;
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.color = input.color * _Color * unity_SpriteColor;

            #if defined(DEBUG_DISPLAY)
                o.positionWS = posWS;
                o.normalWS = TransformObjectToWorldDir(input.normal);
            #endif

                return o;
            }

            half4 PixelLitFragment(Varyings input) : SV_Target
            {
                half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half alpha = main.a;
                if (alpha <= 0.001h)
                    discard;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);

                // Snap world position to exact pixel grid so 2D lighting is pixelated & world-locked
                float3 snappedPosWS;
                float2 pixelCoord;
                PixelSnapWorldPos_float(input.pixelPosWS, _LightPixelsPerUnit, snappedPosWS, pixelCoord);
                float4 snappedCS = TransformWorldToHClip(snappedPosWS);
                half2 lightingUV = half2(ComputeScreenPos(snappedCS / snappedCS.w).xy);

            #if USE_SHAPE_LIGHT_TYPE_0
                half4 shapeLight0 = SAMPLE_TEXTURE2D(_ShapeLightTexture0, sampler_ShapeLightTexture0, lightingUV);
                if (any(_ShapeLightMaskFilter0))
                {
                    half4 processedMask = (1 - _ShapeLightInvertedFilter0) * mask + _ShapeLightInvertedFilter0 * (1 - mask);
                    shapeLight0 *= dot(processedMask, _ShapeLightMaskFilter0);
                }
                half4 shapeLight0Modulate = shapeLight0 * _ShapeLightBlendFactors0.x;
                half4 shapeLight0Additive = shapeLight0 * _ShapeLightBlendFactors0.y;
            #else
                half4 shapeLight0Modulate = 0;
                half4 shapeLight0Additive = 0;
            #endif

            #if USE_SHAPE_LIGHT_TYPE_1
                half4 shapeLight1 = SAMPLE_TEXTURE2D(_ShapeLightTexture1, sampler_ShapeLightTexture1, lightingUV);
                if (any(_ShapeLightMaskFilter1))
                {
                    half4 processedMask = (1 - _ShapeLightInvertedFilter1) * mask + _ShapeLightInvertedFilter1 * (1 - mask);
                    shapeLight1 *= dot(processedMask, _ShapeLightMaskFilter1);
                }
                half4 shapeLight1Modulate = shapeLight1 * _ShapeLightBlendFactors1.x;
                half4 shapeLight1Additive = shapeLight1 * _ShapeLightBlendFactors1.y;
            #else
                half4 shapeLight1Modulate = 0;
                half4 shapeLight1Additive = 0;
            #endif

            #if USE_SHAPE_LIGHT_TYPE_2
                half4 shapeLight2 = SAMPLE_TEXTURE2D(_ShapeLightTexture2, sampler_ShapeLightTexture2, lightingUV);
                if (any(_ShapeLightMaskFilter2))
                {
                    half4 processedMask = (1 - _ShapeLightInvertedFilter2) * mask + _ShapeLightInvertedFilter2 * (1 - mask);
                    shapeLight2 *= dot(processedMask, _ShapeLightMaskFilter2);
                }
                half4 shapeLight2Modulate = shapeLight2 * _ShapeLightBlendFactors2.x;
                half4 shapeLight2Additive = shapeLight2 * _ShapeLightBlendFactors2.y;
            #else
                half4 shapeLight2Modulate = 0;
                half4 shapeLight2Additive = 0;
            #endif

            #if USE_SHAPE_LIGHT_TYPE_3
                half4 shapeLight3 = SAMPLE_TEXTURE2D(_ShapeLightTexture3, sampler_ShapeLightTexture3, lightingUV);
                if (any(_ShapeLightMaskFilter3))
                {
                    half4 processedMask = (1 - _ShapeLightInvertedFilter3) * mask + _ShapeLightInvertedFilter3 * (1 - mask);
                    shapeLight3 *= dot(processedMask, _ShapeLightMaskFilter3);
                }
                half4 shapeLight3Modulate = shapeLight3 * _ShapeLightBlendFactors3.x;
                half4 shapeLight3Additive = shapeLight3 * _ShapeLightBlendFactors3.y;
            #else
                half4 shapeLight3Modulate = 0;
                half4 shapeLight3Additive = 0;
            #endif

                half3 litRGB;
                half lightLum = 1.0h;

            #if !USE_SHAPE_LIGHT_TYPE_0 && !USE_SHAPE_LIGHT_TYPE_1 && !USE_SHAPE_LIGHT_TYPE_2 && !USE_SHAPE_LIGHT_TYPE_3
                litRGB = main.rgb;
            #else
                half3 finalModulate = (shapeLight0Modulate + shapeLight1Modulate + shapeLight2Modulate + shapeLight3Modulate).rgb;
                half3 finalAdditive = (shapeLight0Additive + shapeLight1Additive + shapeLight2Additive + shapeLight3Additive).rgb;

                half3 quantizedMod;
                PixelQuantizeLight_half(
                    finalModulate,
                    (half2)pixelCoord,
                    (half)_LightBands,
                    (half)_DitherStrength,
                    _ShadowColor.rgb,
                    (half)_ShadowStrength,
                    (half)_HighlightBoost,
                    quantizedMod);

                half3 quantizedAdd;
                PixelQuantizeLight_half(
                    finalAdditive,
                    (half2)pixelCoord,
                    (half)_LightBands,
                    (half)_DitherStrength,
                    half3(0.0h, 0.0h, 0.0h),
                    0.0h,
                    1.0h,
                    quantizedAdd);

                lightLum = dot(quantizedMod + quantizedAdd, half3(0.299h, 0.587h, 0.114h));
                litRGB = _HDREmulationScale * (main.rgb * quantizedMod + quantizedAdd);
            #endif

                if (_EnableSpriteShading > 0.5)
                {
                    float2 uvTop = input.uv + float2(0.0, _MainTex_TexelSize.y);
                    float2 uvBot = input.uv - float2(0.0, _MainTex_TexelSize.y);
                    half topAlpha = (uvTop.y <= 1.0) ? SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvTop).a : 0.0h;
                    half botAlpha = (uvBot.y >= 0.0) ? SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uvBot).a : 0.0h;

                    half3 shadedRGB;
                    PixelSpriteRimShade_half(
                        litRGB,
                        topAlpha,
                        botAlpha,
                        lightLum,
                        (half)input.uv.y,
                        _RimColor.rgb,
                        (half)_RimStrength,
                        (half)_BottomShadeStrength,
                        (half)_FormShadeStrength,
                        shadedRGB);
                    litRGB = shadedRGB;
                }

                return half4(max(0.0h, litRGB), alpha);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex NormalsRenderingVertex
            #pragma fragment NormalsRenderingFragment

            #pragma multi_compile_instancing
            #pragma multi_compile _ SKINNED_SPRITE

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
                float4 color : COLOR;
                UNITY_SKINNED_VERTEX_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
                half4 color : COLOR;
            };

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_TexelSize;
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _BottomShadeStrength;
                float _FormShadeStrength;
            CBUFFER_END

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                return CommonNormalsFragment(input, input.color);
            }
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" "Queue" = "Transparent" "RenderType" = "Transparent" }

            HLSLPROGRAM
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment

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

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY SKINNED_SPRITE

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_TexelSize;
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _BottomShadeStrength;
                float _FormShadeStrength;
            CBUFFER_END

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                return CommonUnlitFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
