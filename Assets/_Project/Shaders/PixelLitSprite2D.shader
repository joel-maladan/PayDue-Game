Shader "PayDue/2D/PixelLitSprite2D"
{
    Properties
    {
        _MainTex("Diffuse", 2D) = "white" {}
        _MaskTex("Mask (R=Rim, G=Emissive, B=UnderAO)", 2D) = "black" {}
        [PerRendererData] _CellSides("Exposed Cell Sides", 2D) = "black" {}
        [HideInInspector] _CellGrid("Cell Origin and Inverse Size", Vector) = (0,0,0,0)
        [PerRendererData] _EdgeTex("Terrain Edges (Right, Up, Left, Down)", 2D) = "black" {}
        _NormalMap("Normal Map", 2D) = "bump" {}
        [MaterialToggle] _ZWrite("ZWrite", Float) = 0

        [Header(Pixel Lighting)]
        _LightPixelsPerUnit("Light Grid PPU", Float) = 32
        _LightBands("Light Shading Bands", Range(2, 12)) = 5
        _DitherStrength("Pixel Dither Strength", Range(0, 1)) = 0.22
        _HighlightBoost("Highlight Boost", Range(0.5, 2.0)) = 1.12

        [Header(Shadow Shading)]
        _AmbientFloor("Minimum Sprite Lighting", Range(0, 2)) = 0
        _ShadowColor("Shadow Tint (Neutral)", Color) = (0.14, 0.13, 0.12, 1)
        _ShadowStrength("Shadow Tint Strength", Range(0, 1)) = 0.30

        [Header(Pixel Sprite Form and Rim Shading)]
        [MaterialToggle] _EnableSpriteShading("Enable Sprite Rim & Form Shading", Float) = 1
        _RimColor("Top Rim Light Color", Color) = (1.0, 0.96, 0.88, 1)
        _RimStrength("Top Rim Strength", Range(0, 1)) = 0.24
        _RimHDRBoost("Rim HDR Multiplier", Range(0.5, 3.0)) = 1.35
        _BottomShadeStrength("Bottom Edge Shade", Range(0, 0.6)) = 0.16
        _FormShadeStrength("Vertical Form Shading", Range(0, 0.4)) = 0.10

        [Header(Underwater Emissive Caustics and Depth)]
        [MaterialToggle] _UseBiolumPalette("Use Profile Biolum Color", Float) = 0
        _EmissiveColor("Emissive / Biolum Color", Color) = (1.0, 1.0, 1.0, 1)
        _EmissiveIntensity("Emissive Intensity (HDR)", Range(0, 4.0)) = 0.0
        _CausticsStrength("Top-Surface Caustics Strength", Range(0, 1.5)) = 0.35
        [MaterialToggle] _InteriorDepthEnable("Enable Interior Core-to-Edge Gradient", Float) = 0
        _InteriorCoreColor("Interior Deep Core Color", Color) = (0.016, 0.094, 0.102, 1)
        _InteriorEdgeColor("Interior Near-Edge Color", Color) = (0.078, 0.431, 0.400, 1)
        _InteriorDepthStrength("Interior Gradient Strength", Range(0, 1)) = 0.85
        _InteriorDepthBands("Interior Gradient Bands", Range(2, 12)) = 5
        _InteriorDepthDither("Interior Bayer Dither Strength", Range(0, 1)) = 0.35
        _InteriorDepthCurve("Interior Depth Falloff Curve", Range(0.3, 3.0)) = 1
        [MaterialToggle] _IsTerrain("Terrain Top-Surface Mode", Float) = 0
        _FogInfluence("Depth Fog Influence", Range(0, 1)) = 0.08
        _OverhangShadeStrength("Terrain Underside Overhang Shade", Range(0, 0.8)) = 0.0

        [Header(Swim Wave  runtime by FishSwimVisual)]
        _SwimWaveAmp("Swim Wave Amplitude (texel)", Float) = 0
        _SwimWavePhase("Swim Wave Phase", Float) = 0
        _SwimWaveCount("Swim Wave Count", Float) = 1
        _SwimWaveDir("Swim Wave Direction", Float) = 1
        _SwimWaveRowPhase("Swim Wave Row Phase", Float) = 0
        [MaterialToggle] _SwimPixelSnap("Swim Wave Pixel Snap", Float) = 1
        [HideInInspector] _SwimTilt("Swim Tilt (rad)", Float) = 0
        [HideInInspector] _SwimTurnScale("Swim Turn Scale", Float) = 1
        [HideInInspector] _SwimPivotWS("Swim Pivot WS (head xy, center zw)", Vector) = (0,0,0,0)

        [Header(Underwater UV Warp  Sunpetall bebatuan)]
        [Toggle(_UNDERWATER_WARP)] _UnderwaterWarp("Enable Underwater Warp", Float) = 0
        _WarpAmplitude("Warp Amplitude (piksel kamera)", Range(0, 2)) = 1
        _WarpNoiseScale("Warp Noise Scale (rad/unit)", Range(0.05, 4)) = 0.9
        _WarpSpeed("Warp Speed (rad/detik)", Range(0, 4)) = 1.2
        _WarpDirection("Warp Arah Dominan (xy)", Vector) = (1, 0, 0, 0)
        _WarpSecondary("Warp Lapis Kedua (proporsi)", Range(0, 1)) = 0.5
        _WarpGridPPU("Warp Grid PPU (kamera)", Float) = 32
        _WarpCellTexels("Warp Clamp Sel Atlas (texel, 0 = mati)", Float) = 16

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

            #pragma multi_compile _ PAYDUE_PIXEL_LIGHTS
            #pragma target 4.5 PAYDUE_PIXEL_LIGHTS
            #pragma vertex PixelLitVertex
            #pragma fragment PixelLitFragment

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"

            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY
            #pragma multi_compile _ SKINNED_SPRITE
            #pragma shader_feature_local_fragment _ _UNDERWATER_WARP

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
                float4 worldToUvBasis : TEXCOORD5;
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
        #if defined(PAYDUE_PIXEL_LIGHTS)
            TEXTURE2D(_CellSides);
            SAMPLER(sampler_CellSides);
            TEXTURE2D(_EdgeTex);
            SAMPLER(sampler_EdgeTex);
        #endif
            TEXTURE2D(_NormalMap);
            SAMPLER(sampler_NormalMap);

            float4 _MainTex_TexelSize;
            float4 _MaskTex_TexelSize;

            // Global runtime underwater uniforms driven by DepthAtmosphereController (outside UnityPerMaterial for SRP Batcher)
            float4 _PayDueSunDir;
            float4 _PayDueCausticsParams;
            half4 _PayDueCausticsColor;
            half4 _PayDueDepthRimColor;
            half4 _PayDueFogColor;
            float4 _PayDueFogParams;
            float4 _PayDueFlashlightPos;
            float4 _PayDueCausticsMode; // Sunpetall: (aktif, Y permukaan, Y bawah zona, tingkat)

            TEXTURE2D(_PayDueTerrainDepthTex);
            SAMPLER(sampler_PayDueTerrainDepthTex);
            float4 _PayDueTerrainDepthBounds;

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                float _AmbientFloor;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _RimHDRBoost;
                float _BottomShadeStrength;
                float _FormShadeStrength;
                half4 _EmissiveColor;
                float _EmissiveIntensity;
                float _UseBiolumPalette;
                float _CausticsStrength;
                float4 _InteriorCoreColor;
                float4 _InteriorEdgeColor;
                float _InteriorDepthEnable;
                float _InteriorDepthStrength;
                float _InteriorDepthBands;
                float _InteriorDepthDither;
                float _InteriorDepthCurve;
                float _IsTerrain;
                float4 _CellGrid;
                float _FogInfluence;
                float _OverhangShadeStrength;
                float _SwimWaveAmp;
                float _SwimWavePhase;
                float _SwimWaveCount;
                float _SwimWaveDir;
                float _SwimWaveRowPhase;
                float _SwimPixelSnap;
                float _SwimTilt;
                float _SwimTurnScale;
                float4 _SwimPivotWS;
                float _WarpAmplitude;
                float _WarpNoiseScale;
                float _WarpSpeed;
                float4 _WarpDirection;
                float _WarpSecondary;
                float _WarpGridPPU;
                float _WarpCellTexels;
            CBUFFER_END

            #include "Assets/_Project/Shaders/PayDueSwimDeform.hlsl"
            #if defined(_UNDERWATER_WARP)
            #include "Assets/_Project/Shaders/Atmosphere/UnderwaterWarp.hlsl"
            #endif
            #include "Assets/_Project/Shaders/Atmosphere/UnderwaterCaustics.hlsl"

            Varyings PixelLitVertex(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                float3 posWS = PayDueSwimDeformWS(TransformObjectToWorld(input.positionOS));
                o.positionCS = TransformWorldToHClip(posWS);
                o.pixelPosWS = posWS;
                o.uv = input.uv;
                o.lightingUV = half2(ComputeScreenPos(o.positionCS / o.positionCS.w).xy);
                o.color = input.color * _Color * unity_SpriteColor;

                float2 flipSafe = float2(
                    (abs(unity_SpriteProps.x) > 0.001) ? unity_SpriteProps.x : 1.0,
                    (abs(unity_SpriteProps.y) > 0.001) ? unity_SpriteProps.y : 1.0);
                float2 xToUv = TransformWorldToObjectDir(float3(1.0, 0.0, 0.0), false).xy * flipSafe;
                float2 yToUv = TransformWorldToObjectDir(float3(0.0, 1.0, 0.0), false).xy * flipSafe;
                o.worldToUvBasis = PayDueSwimRotateUvBasis(xToUv, yToUv);

            #if defined(DEBUG_DISPLAY)
                o.positionWS = posWS;
                o.normalWS = TransformObjectToWorldDir(input.normal);
            #endif

                return o;
            }

            half4 PixelLitFragment(Varyings input) : SV_Target
            {
            #if defined(PAYDUE_PIXEL_LIGHTS)
                // Derivatives before warp/discard avoid discontinuities at snapped pixels.
                float2 dx = ddx(input.pixelPosWS.xy), dy = ddy(input.pixelPosWS.xy);
                float2 ux = ddx(input.uv), uy = ddy(input.uv);
                // Top-left rasterisation can place a fragment exactly on an atlas
                // boundary. Bias by 1/64 of a screen pixel towards the covered cell.
                #if UNITY_UV_STARTS_AT_TOP
                    input.uv += (ux + uy) / 64.0;
                #else
                    input.uv += (ux - uy) / 64.0;
                #endif
                float signDet = sign(dx.x * dy.y - dy.x * dx.y);
                float2 axisU = signDet * (ux.x * float2(dy.y, -dy.x) + uy.x * float2(-dx.y, dx.x));
                float2 axisV = signDet * (ux.y * float2(dy.y, -dy.x) + uy.y * float2(-dx.y, dx.x));
                float4 axes = float4(axisU / max(length(axisU), 1e-14), axisV / max(length(axisV), 1e-14));
            #endif
                input.uv = PayDueSwimWaveUV(input.uv);
            #if defined(_UNDERWATER_WARP)
                input.uv = PayDue_UnderwaterWarpUV(input.uv, input.pixelPosWS.xy);
            #endif
                half4 main = input.color * SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv);
                half alpha = main.a;
                if (alpha <= 0.001h)
                    discard;

                half4 mask = SAMPLE_TEXTURE2D(_MaskTex, sampler_MaskTex, input.uv);
            #if defined(PAYDUE_PIXEL_LIGHTS)
                // TilemapRenderer binds secondary textures without updating _TexelSize.
                uint maskWidth, maskHeight;
                _MaskTex.GetDimensions(maskWidth, maskHeight);
                half hasCustomMask = (maskWidth > 4 || maskHeight > 4) ? 1.0h : 0.0h;
            #else
                half hasCustomMask = (_MaskTex_TexelSize.z > 4.5 || _MaskTex_TexelSize.w > 4.5) ? 1.0h : 0.0h;

            #endif
                // Snap world position to exact pixel grid so 2D lighting is pixelated & world-locked
                float3 snappedPosWS;
                float2 pixelCoord;
                PixelSnapWorldPos_float(input.pixelPosWS, _LightPixelsPerUnit, snappedPosWS, pixelCoord);
                if (_IsTerrain > 0.5 && _InteriorDepthEnable > 0.5 && _PayDueTerrainDepthBounds.z > 0.00001)
                {
                    float2 uvDepth = (snappedPosWS.xy - _PayDueTerrainDepthBounds.xy) * _PayDueTerrainDepthBounds.zw;
                    float depth = SAMPLE_TEXTURE2D(_PayDueTerrainDepthTex, sampler_PayDueTerrainDepthTex, uvDepth).r;
                    // Two nested 2x2 Bayer matrices, including negative world coordinates.
                    float2 lo = floor(frac(pixelCoord * 0.5) * 2.0);
                    float2 hi = floor(frac(pixelCoord * 0.25) * 2.0);
                    float bayer = 4.0 * (2.0 * abs(lo.x - lo.y) + lo.y) + 2.0 * abs(hi.x - hi.y) + hi.y;
                    float bands = max(1.0, round(_InteriorDepthBands) - 1.0);
                    float jitter = ((bayer + 0.5) / 16.0 - 0.5) * _InteriorDepthDither;
                    float bandedDepth = saturate(floor(pow(saturate(depth), _InteriorDepthCurve) * bands + 0.5 + jitter) / bands);
                    float3 tint = lerp(_InteriorEdgeColor.rgb, _InteriorCoreColor.rgb, bandedDepth);
                    float3 baseRock = float3(0.003677, 0.078187, 0.070360);
                    #if defined(UNITY_COLORSPACE_GAMMA)
                        baseRock = float3(12, 79, 75) / 255.0;
                    #endif
                    float3 weights = float3(0.2126, 0.7152, 0.0722);
                    float strata = clamp(dot(main.rgb, weights) / dot(baseRock, weights), 0.65, 1.45);
                    main.rgb = lerp(main.rgb, tint * strata, mask.g * _InteriorDepthStrength * hasCustomMask);
                }
            #if defined(PAYDUE_PIXEL_LIGHTS)
                half2 lightingUV = input.lightingUV;
            #else
                float4 snappedCS = TransformWorldToHClip(snappedPosWS);
                half2 lightingUV = half2(ComputeScreenPos(snappedCS / snappedCS.w).xy);
            #endif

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

            #if defined(PAYDUE_PIXEL_LIGHTS)
                float4 edges = 0;
                if (_IsTerrain > 0.5)
                {
                    if (_CellGrid.z > 0 && _CellGrid.w > 0)
                    {
                        uint w, h;
                        _CellSides.GetDimensions(w, h);
                        float2 cell = (snappedPosWS.xy - _CellGrid.xy) * _CellGrid.zw;
                        float2 uv = (floor(cell) + 0.5) / float2(w, h);
                        float2 p = frac(cell);
                        float4 distancePx = float4(1 - p, p) * _LightPixelsPerUnit / _CellGrid.zwzw;
                        edges = SAMPLE_TEXTURE2D_LOD(_CellSides, sampler_CellSides, uv, 0) * saturate(1.8 - distancePx);
                        axes = float4(1, 0, 0, 1);
                    }
                    else
                    {
                        uint edgeWidth, edgeHeight;
                        _EdgeTex.GetDimensions(edgeWidth, edgeHeight);
                        if (edgeWidth > 4 || edgeHeight > 4)
                            edges = SAMPLE_TEXTURE2D(_EdgeTex, sampler_EdgeTex, input.uv);
                    }
                }
                float3 localDiffuse, terrainRim;
                PayDueDynamicLighting(input.pixelPosWS.xy, edges, axes, localDiffuse, terrainRim);
            #endif
                half3 litRGB;
                half lightLum = 1.0h;

            #if !USE_SHAPE_LIGHT_TYPE_0 && !USE_SHAPE_LIGHT_TYPE_1 && !USE_SHAPE_LIGHT_TYPE_2 && !USE_SHAPE_LIGHT_TYPE_3
                litRGB = main.rgb;
            #if defined(PAYDUE_PIXEL_LIGHTS)
                litRGB *= 1 + localDiffuse;
            #endif
            #else
                half3 finalModulate = (shapeLight0Modulate + shapeLight1Modulate + shapeLight2Modulate + shapeLight3Modulate).rgb;
                half3 finalAdditive = (shapeLight0Additive + shapeLight1Additive + shapeLight2Additive + shapeLight3Additive).rgb;

            #if defined(PAYDUE_PIXEL_LIGHTS)
                finalModulate += localDiffuse / max(_HDREmulationScale, 0.001);
                float3 quantizedMod;
                PixelSoftLight_float(finalModulate, pixelCoord, _DitherStrength,
                    _ShadowColor.rgb, _ShadowStrength, _HighlightBoost, quantizedMod);
            #else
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
            #endif

                // Light quantization on additive channel while preserving HDR rim & low-intensity falloff
                half3 quantizedAdd;
                PixelQuantizeLight_half(
                    finalAdditive,
                    (half2)pixelCoord,
                    (half)max(8.0, _LightBands * 1.5),
                    (half)(_DitherStrength * 0.5),
                    half3(0.0h, 0.0h, 0.0h),
                    0.0h,
                    1.0h,
                    quantizedAdd);
                half3 preservedAdd = max(quantizedAdd, finalAdditive * 0.85h);

                lightLum = dot(quantizedMod + preservedAdd, half3(0.299h, 0.587h, 0.114h));
            #if defined(PAYDUE_PIXEL_LIGHTS)
                float3 cinLit;
                PayDue_CinematicBlend_float((float3)main.rgb, quantizedMod, 0.34, 0.14, cinLit);
                litRGB = _HDREmulationScale * ((half3)cinLit + preservedAdd);
            #else
                litRGB = _HDREmulationScale * (main.rgb * quantizedMod + preservedAdd);
            #endif
            #endif

                // World-space directional sun
                float2 sunDirWS = (dot(_PayDueSunDir.xy, _PayDueSunDir.xy) > 0.001) ? normalize(_PayDueSunDir.xy) : float2(0.20791, 0.97815);

                // Resolve runtime vs edit-mode underwater globals
                bool hasCausticsGlobals = (_PayDueCausticsParams.y > 0.001);
                float causticsGlobal = hasCausticsGlobals ? saturate(_PayDueCausticsParams.x) : 0.72;
                float causticsScale = hasCausticsGlobals ? _PayDueCausticsParams.y : 0.24;
                float causticsSpeed = hasCausticsGlobals ? _PayDueCausticsParams.z : 0.95;
                half3 causticsCol = (dot(_PayDueCausticsColor.rgb, _PayDueCausticsColor.rgb) > 0.001h) ? _PayDueCausticsColor.rgb : half3(0.91h, 1.0h, 0.97h);

                if (_EnableSpriteShading > 0.5 || _CausticsStrength > 0.001 || _EmissiveIntensity > 0.001)
                {
                    if (_FormShadeStrength > 0.001 && _IsTerrain < 0.5 && hasCustomMask < 0.5h)
                    {
                        float formStep = floor(saturate(input.uv.y) * 3.0) / 2.0;
                        float formFactor = lerp(1.0 - _FormShadeStrength, 1.0 + _FormShadeStrength * 0.4, formStep);
                        litRGB *= (half)formFactor;
                    }

                    half causticsPattern = (_PayDueCausticsMode.x > 0.5)
                        ? (half)PayDue_SoftCaustics(snappedPosWS.xy, _Time.y, causticsScale, causticsSpeed, _PayDueCausticsMode)
                        : (half)PayDue_PixelCaustics(snappedPosWS.xy, _Time.y, causticsScale, causticsSpeed, sunDirWS);

                    half under = mask.b * hasCustomMask;
                    half shade = saturate(under * _BottomShadeStrength * _EnableSpriteShading);
                    litRGB *= lerp(1.0h, saturate(_ShadowColor.rgb * 2.4h + 0.18h), shade);
                #if defined(PAYDUE_PIXEL_LIGHTS)
                    half surface = _IsTerrain > 0.5 ? edges.g : (1.0h - under) * 0.25h;
                    litRGB += causticsCol * (causticsPattern * surface * saturate(lightLum * 1.1h)
                        * _CausticsStrength * causticsGlobal);
                    if (_IsTerrain > 0.5)
                        litRGB += terrainRim * (_RimStrength * _RimHDRBoost * _EnableSpriteShading);
                    else
                    {
                        half3 emission = _UseBiolumPalette > 0.5 ? _PayDueBiolumColor.rgb : _EmissiveColor.rgb;
                        half3 naturalEmissive = lerp(main.rgb, half3(1.0h, 1.0h, 1.0h), 0.20h) * emission;
                        litRGB += naturalEmissive * (mask.g * hasCustomMask * _EmissiveIntensity);
                    }
                #else
                    // Lightweight fallback (shader level < 4.5 / preview) with zero extra _MainTex neighbor reads.
                    half surface = _IsTerrain > 0.5 ? (mask.r * hasCustomMask) : (1.0h - under) * 0.25h;
                    litRGB += causticsCol * (causticsPattern * surface * saturate(lightLum * 1.1h)
                        * _CausticsStrength * causticsGlobal);
                    if (_IsTerrain < 0.5)
                    {
                        half3 naturalEmissive = lerp(main.rgb, half3(1.0h, 1.0h, 1.0h), 0.20h) * _EmissiveColor.rgb;
                        litRGB += naturalEmissive * (mask.g * hasCustomMask * _EmissiveIntensity);
                    }
                #endif
                }

                // Terrain overhang ceiling darkening beneath caves and ledges
                if (_OverhangShadeStrength > 0.001)
                {
                    half overhangMask = mask.b * hasCustomMask;
                    half3 overhangColor = litRGB * saturate(_ShadowColor.rgb * 1.8h + 0.12h);
                    litRGB = lerp(litRGB, overhangColor, saturate(overhangMask * (half)_OverhangShadeStrength));
                }

                litRGB = max(litRGB, main.rgb * _AmbientFloor);

                // Smooth atmospheric Depth Fog (runs last after pixel lighting)
                if (_FogInfluence > 0.001)
                {
                    bool hasFogGlobals = (_PayDueFogParams.y > _PayDueFogParams.z + 0.1);
                    float fogMult = hasFogGlobals ? _PayDueFogParams.x : 0.85;
                    float fogSurfaceY = hasFogGlobals ? _PayDueFogParams.y : 10.0;
                    float fogAbyssY = hasFogGlobals ? _PayDueFogParams.z : -58.0;
                    half3 fogColor = (dot(_PayDueFogColor.rgb, _PayDueFogColor.rgb) > 0.0001h) ? _PayDueFogColor.rgb : half3(0.11h, 0.45h, 0.50h);

                    float pxDepth01 = saturate((fogSurfaceY - input.pixelPosWS.y) / max(1.0, fogSurfaceY - fogAbyssY));
                    float fogAmt = saturate(_FogInfluence * (0.25 + 0.75 * pxDepth01) * fogMult);
                    half3 fogTarget = fogColor * lerp(0.78h, 0.58h, (half)pxDepth01);
                    litRGB = lerp(litRGB, fogTarget, (half)fogAmt);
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
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                float _AmbientFloor;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _RimHDRBoost;
                float _BottomShadeStrength;
                float _FormShadeStrength;
                half4 _EmissiveColor;
                float _EmissiveIntensity;
                float _UseBiolumPalette;
                float _CausticsStrength;
                float4 _InteriorCoreColor;
                float4 _InteriorEdgeColor;
                float _InteriorDepthEnable;
                float _InteriorDepthStrength;
                float _InteriorDepthBands;
                float _InteriorDepthDither;
                float _InteriorDepthCurve;
                float _IsTerrain;
                float4 _CellGrid;
                float _FogInfluence;
                float _OverhangShadeStrength;
                float _SwimWaveAmp;
                float _SwimWavePhase;
                float _SwimWaveCount;
                float _SwimWaveDir;
                float _SwimWaveRowPhase;
                float _SwimPixelSnap;
                float _SwimTilt;
                float _SwimTurnScale;
                float4 _SwimPivotWS;
                float _WarpAmplitude;
                float _WarpNoiseScale;
                float _WarpSpeed;
                float4 _WarpDirection;
                float _WarpSecondary;
                float _WarpGridPPU;
                float _WarpCellTexels;
            CBUFFER_END

            float4 _MainTex_TexelSize;
            #include "Assets/_Project/Shaders/PayDueSwimDeform.hlsl"

            Varyings NormalsRenderingVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonNormalsVertex(input);
                o.positionCS = TransformWorldToHClip(PayDueSwimDeformWS(TransformObjectToWorld(input.positionOS)));
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 NormalsRenderingFragment(Varyings input) : SV_Target
            {
                input.uv = PayDueSwimWaveUV(input.uv);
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
                float _LightPixelsPerUnit;
                float _LightBands;
                float _DitherStrength;
                float _HighlightBoost;
                float _AmbientFloor;
                half4 _ShadowColor;
                float _ShadowStrength;
                float _EnableSpriteShading;
                half4 _RimColor;
                float _RimStrength;
                float _RimHDRBoost;
                float _BottomShadeStrength;
                float _FormShadeStrength;
                half4 _EmissiveColor;
                float _EmissiveIntensity;
                float _UseBiolumPalette;
                float _CausticsStrength;
                float4 _InteriorCoreColor;
                float4 _InteriorEdgeColor;
                float _InteriorDepthEnable;
                float _InteriorDepthStrength;
                float _InteriorDepthBands;
                float _InteriorDepthDither;
                float _InteriorDepthCurve;
                float _IsTerrain;
                float4 _CellGrid;
                float _FogInfluence;
                float _OverhangShadeStrength;
                float _SwimWaveAmp;
                float _SwimWavePhase;
                float _SwimWaveCount;
                float _SwimWaveDir;
                float _SwimWaveRowPhase;
                float _SwimPixelSnap;
                float _SwimTilt;
                float _SwimTurnScale;
                float4 _SwimPivotWS;
                float _WarpAmplitude;
                float _WarpNoiseScale;
                float _WarpSpeed;
                float4 _WarpDirection;
                float _WarpSecondary;
                float _WarpGridPPU;
                float _WarpCellTexels;
            CBUFFER_END

            float4 _MainTex_TexelSize;
            #include "Assets/_Project/Shaders/PayDueSwimDeform.hlsl"

            Varyings UnlitVertex(Attributes input)
            {
                UNITY_SKINNED_VERTEX_COMPUTE(input);
                SetUpSpriteInstanceProperties();
                input.positionOS = UnityFlipSprite(input.positionOS, unity_SpriteProps.xy);

                Varyings o = CommonUnlitVertex(input);
                o.positionCS = TransformWorldToHClip(PayDueSwimDeformWS(TransformObjectToWorld(input.positionOS)));
                o.color = input.color * _Color * unity_SpriteColor;
                return o;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                input.uv = PayDueSwimWaveUV(input.uv);
                return CommonUnlitFragment(input, input.color);
            }
            ENDHLSL
        }
    }
}
