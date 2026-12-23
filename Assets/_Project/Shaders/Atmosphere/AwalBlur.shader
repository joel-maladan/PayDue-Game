Shader "Hidden/PayDue/AwalBlur"
{
    SubShader
    {
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            float4 _StepUV;
            half4 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv); }
            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float2 d = _StepUV.xy * float2(_BlitTexture_TexelSize.x * _BlitTexture_TexelSize.w, 1);
                return (Tap(uv) * 6 + (Tap(uv + d) + Tap(uv - d)) * 4 +
                    Tap(uv + 2 * d) + Tap(uv - 2 * d)) / 16;
            }
            ENDHLSL
        }
    }
}
