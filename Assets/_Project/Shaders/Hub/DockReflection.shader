Shader "Hidden/PayDue/DockReflection"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off ZTest Always Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment ReflectDock
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"


#include "DockWaves.hlsl"
            float4 _DockView; // camera center and visible extent in world units
            float4 _DockBounds; // left, bottom, right, top
            float4 _DockWave; // pixels per unit, amplitude, fps, crest thickness

            half4 ReflectDock(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                half4 base = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
                // Blit already supplies oriented UVs for this camera color target.
                float2 world = _DockView.xy + (uv - 0.5) * _DockView.zw;
                if (_DockWave.x <= 0 || any(world < _DockBounds.xy) || any(world >= _DockBounds.zw)) return base;

                float ppu = _DockWave.x;
                float2 px = floor((world - _DockBounds.xy) * ppu) + 0.5;
                float t = floor(_Time.y * _DockWave.z) / _DockWave.z;
                float depth = (_DockBounds.w - _DockBounds.y) * ppu - px.y - DockSurface(px.x, t, _DockWave.y);
                if (depth < _DockWave.w) return base;
                float row = floor(depth * 0.5);
                float wave = sin(row * 0.71 + t * 2.3 + px.x * 0.024)
                           + 0.55 * sin(row * 2.47 - t * 3.1 + px.x * 0.053);
                float fade = smoothstep(0, 132, depth);
                float2 shift = round(float2(wave * (1.1 + fade * 3.2),
                    depth * 2.12 + sin(row * 0.93 - t * 1.8) * (0.6 + fade)));
                float2 mirrorUV = uv + shift / (ppu * _DockView.zw);
                if (any(mirrorUV <= 0) || any(mirrorUV >= 1)) return base;
                half3 reflected = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, mirrorUV).rgb;
                float edge = min(mirrorUV.x, 1 - mirrorUV.x);
                float strength = lerp(0.66, 0.12, fade) * smoothstep(0, 0.012, edge);
                strength *= 1 - 0.42 * step(1.05, abs(wave));
                base.rgb = lerp(base.rgb, reflected * half3(0.77, 0.93, 0.96), strength);
                return base;
            }
            ENDHLSL
        }
    }
}
