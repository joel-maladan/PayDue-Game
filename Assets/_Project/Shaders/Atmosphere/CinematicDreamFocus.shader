Shader "Hidden/PayDue/CinematicDreamFocus"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off

        // Pass 0: Separable 9-tap Gaussian blur (downsampled buffer)
        Pass
        {
            Name "DreamBlur"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragBlur
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _DreamStepUV;

            half4 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv); }

            half4 FragBlur(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 stepUV = _DreamStepUV.xy;
                half4 c = Tap(uv) * 0.227027h;
                c += (Tap(uv + stepUV * 1.0) + Tap(uv - stepUV * 1.0)) * 0.1945946h;
                c += (Tap(uv + stepUV * 2.0) + Tap(uv - stepUV * 2.0)) * 0.1216216h;
                c += (Tap(uv + stepUV * 3.0) + Tap(uv - stepUV * 3.0)) * 0.054054h;
                c += (Tap(uv + stepUV * 4.0) + Tap(uv - stepUV * 4.0)) * 0.016216h;
                return c;
            }
            ENDHLSL
        }

        // Pass 1: Radial center-focus composite around Acep + dreamy Screen/Orton soft glow
        Pass
        {
            Name "DreamComposite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragComposite
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X(_DreamBlurTex);
            float4 _PayDueFocusCenter; // xy = Acep screen UV (default 0.5, 0.5)
            float4 _DreamParams;       // x = innerRadius, y = outerRadius, z = edgeBlurStrength, w = screenGlowStrength
            float4 _DreamGlowTint;     // rgb = dreamy tint, a = centerGlowStrength

            half4 FragComposite(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 sharp = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                half4 blurred = SAMPLE_TEXTURE2D_X(_DreamBlurTex, sampler_LinearClamp, uv);

                float2 center = (_PayDueFocusCenter.w > 0.5) ? _PayDueFocusCenter.xy : float2(0.5, 0.5);
                float aspect = _ScreenParams.x / max(1.0, _ScreenParams.y);
                float2 delta = uv - center;
                // Vignette-style elliptical distance so the whole central gameplay view stays crisp
                delta.x *= lerp(1.0, aspect, 0.35);
                float dist = length(delta);

                float edgeMask = smoothstep(_DreamParams.x, _DreamParams.y, dist);
                edgeMask = pow(edgeMask, 1.35);

                // Keep Acep & central area 100% razor sharp; soft vignette blur strictly at outer edges
                half3 col = lerp(sharp.rgb, blurred.rgb, (half)(edgeMask * _DreamParams.z));

                // Color-matched peripheral soft glow (never milky white): preserve & enrich surrounding hue
                half blurLum = dot(blurred.rgb, half3(0.299h, 0.587h, 0.114h));
                half3 richBlur = max(0.0h, lerp(blurLum.xxx, blurred.rgb, 1.45h));
                // Soft-light blend in periphery enriches local colors without washing out to white
                half3 b = saturate(col);
                half3 l = saturate(richBlur);
                half3 softEdge = (1.0h - 2.0h * l) * (b * b) + 2.0h * l * b;
                half softWeight = (half)(edgeMask * _DreamParams.w);
                col = lerp(col, softEdge + max(0.0h, col - 1.0h), softWeight * 0.65h);

                // Only genuinely bright highlights (> 0.85) get a subtle colored Screen halo at the rim
                half3 brightOnly = max(0.0h, richBlur - 0.85h) * (half3)_DreamGlowTint.rgb;
                half haloWeight = (half)(_DreamGlowTint.a + edgeMask * _DreamParams.w * 0.55);
                half3 screenHalo = 1.0h - (1.0h - saturate(col)) * (1.0h - saturate(brightOnly * haloWeight));
                col = screenHalo + max(0.0h, col - 1.0h);

                return half4(max(0.0h, col), sharp.a);
            }
            ENDHLSL
        }
    }
}
