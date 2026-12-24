Shader "PayDue/2D/DumeEnergy"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Shape ("0 orb, 1 beam, 2 corona, 3 warning, 4 vortex", Float) = 0
        _Power ("Energy", Float) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" }
        Blend SrcAlpha One
        Cull Off
        ZWrite Off
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Shape, _Power;
            CBUFFER_END
            struct Input { float3 pos : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            Varyings Vert(Input v)
            {
                Varyings o;
                o.pos = TransformObjectToHClip(v.pos);
                o.uv = v.uv;
                o.color = v.color;
                if (_Shape < .5 || _Shape > 2.5) o.color *= unity_SpriteColor;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float r = length(p);
                float t = _Time.y;
                half3 pink = i.color.rgb;
                half3 core = half3(1, .74, .92);
                float energy = _Power * i.color.a;
                if (_Shape > .5 && _Shape < 2.5)
                {
                    float d = abs(p.y);
                    if (_Shape < 1.5)
                        return half4(pink * 3, energy * (1 - smoothstep(.55, 1, d)));
                    float wave = .55 + .12 * sin(54*i.uv.x - 12*t) + .06 * sin(121*i.uv.x + 7*t);
                    float arc = 1 - smoothstep(.02, .09, abs(d - wave));
                    return half4(pink * 2.5, energy * (.7 * (1-d)*(1-d) + arc * .42));
                }
                float rim = 1 - smoothstep(.025, .085, abs(r - .88));
                if (_Shape > 2.5 && _Shape < 3.5)
                    return half4(pink * 2, energy * (.085 + rim) * (1 - smoothstep(.96, 1, r)));
                float spiral = 0;
                if (_Shape > 3.5)
                    spiral = pow(saturate(sin(3 * atan2(p.y, p.x + .0001) + 10*r - 8*t)), 4);
                float hot = 1 - smoothstep(.24, .59, r);
                return half4(lerp(pink, core, hot) * (2.6 + hot),
                    energy * (1 - smoothstep(.42, 1, r)) * (.72 + .28*hot + .55*spiral));
            }
            ENDHLSL
        }
    }
}
