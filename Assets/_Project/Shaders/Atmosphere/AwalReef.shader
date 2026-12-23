Shader "PayDue/2D/AwalReef"
{
    Properties
    {
        [PerRendererData] _MainTex("Sprite", 2D) = "white" {}
        _Tint("Water tint", Color) = (1,1,1,1)
        _FogInfluence("Water fade", Range(0,1)) = .5
        _Display("Show resolved background", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            ZWrite Off Cull Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            TEXTURE2D(_AwalBackground);
            half4 _PayDueFogColor;
            float4 _PayDueSunDir;
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                float _FogInfluence, _Display;
            CBUFFER_END
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                if (_Display > .5)
                    return half4(SAMPLE_TEXTURE2D(_AwalBackground, sampler_LinearClamp,
                        i.positionCS.xy / _ScaledScreenParams.xy).rgb, 1);
                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half3 tint = tex.rgb * _Tint.rgb * lerp(1, .22, saturate(_PayDueSunDir.w));
                half3 water = dot(_PayDueFogColor.rgb, _PayDueFogColor.rgb) > 0
                    ? _PayDueFogColor.rgb : half3(.36, .9, .8);
                return half4(lerp(tint, water, _FogInfluence), tex.a * _Tint.a);
            }
            ENDHLSL
        }
    }
}
