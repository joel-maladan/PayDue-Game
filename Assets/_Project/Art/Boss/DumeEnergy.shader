Shader "PayDue/2D/DumeEnergy"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
        _Shape ("0 orb, 1 beam, 2 corona, 3 warning, 4 vortex", Float) = 0
        _Power ("Energy", Float) = 1
        _PixelDensity ("Pixel Grid (PPU)", Float) = 32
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
                float _Shape, _Power, _PixelDensity;
            CBUFFER_END

            struct Input { float3 pos : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 pos : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; float2 worldPos : TEXCOORD1; };

            Varyings Vert(Input v)
            {
                Varyings o;
                float3 wp = TransformObjectToWorld(v.pos);
                o.pos = TransformWorldToHClip(wp);
                o.worldPos = wp.xy;
                o.uv = v.uv;
                o.color = v.color;
                if (_Shape < .5 || _Shape > 2.5) o.color *= unity_SpriteColor;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float ppu = max(8.0, _PixelDensity);
                float t = floor(_Time.y * 18.0) / 18.0; // crisp stepped pixel animation
                half3 pink = i.color.rgb;
                half3 core = half3(1.0, 0.78, 0.94);
                float energy = _Power * i.color.a;

                if (_Shape > 0.5 && _Shape < 2.5)
                {
                    // Pixel-stepped laser beam & crackling corona (32 PPU along world X and stepped Y)
                    float ySteps = (_Shape < 1.5) ? 10.0 : 16.0;
                    float py = (floor(i.uv.y * ySteps) + 0.5) / ySteps * 2.0 - 1.0;
                    float d = abs(py);
                    float wx = floor((i.worldPos.x + i.worldPos.y) * ppu * 0.35) / (ppu * 0.35);

                    if (_Shape < 1.5)
                    {
                        float mask = step(d, 0.85);
                        float hot = step(d, 0.38);
                        return half4(lerp(pink * 2.5, core * 3.4, hot), energy * mask);
                    }

                    float wave = 0.56 + 0.14 * sin(14.0 * wx - 11.0 * t) + 0.08 * sin(29.0 * wx + 7.0 * t);
                    float arc = step(abs(d - wave), 0.14);
                    float body = step(d, 0.72) * 0.55;
                    float outer = step(d, 0.95) * 0.22;
                    return half4(pink * 2.5, energy * saturate(body + outer + arc * 0.65));
                }

                // Pixel-stepped radial shapes (Orb, Warning Ring, Mouth Vortex)
                float grid = (_Shape > 2.5 && _Shape < 3.5) ? 32.0 : 24.0;
                float2 qUv = (floor(i.uv * grid) + 0.5) / grid;
                float2 p = qUv * 2.0 - 1.0;
                float r = length(p);

                if (_Shape > 2.5 && _Shape < 3.5)
                {
                    // Pixel-perfect DelayedBlast warning ring + inner cross-fill
                    float rim = step(abs(r - 0.84), 0.095);
                    float fill = step(r, 0.76) * 0.14;
                    float dash = step(0.0, sin(atan2(p.y, p.x + 0.0001) * 8.0 + t * 8.0)) * step(abs(r - 0.52), 0.06) * 0.55;
                    return half4(lerp(pink, core, rim * 0.45) * 2.2, energy * saturate(fill + rim + dash));
                }

                float spiral = 0.0;
                if (_Shape > 3.5)
                {
                    spiral = step(0.45, sin(3.0 * atan2(p.y, p.x + 0.0001) + 9.0 * r - 9.0 * t));
                }

                float outerMask = step(r, 0.92);
                float midMask = step(r, 0.66);
                float hotMask = step(r, 0.36);
                float alpha = saturate(outerMask * 0.35 + midMask * 0.55 + hotMask * 0.4 + spiral * outerMask * 0.55);
                return half4(lerp(pink * 2.4, core * 3.5, hotMask), energy * alpha);
            }
            ENDHLSL
        }
    }
}
