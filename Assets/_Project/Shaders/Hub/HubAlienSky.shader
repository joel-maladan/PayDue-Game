Shader "PayDue/Hub/AlienSky"
{
    // Langit pagi planet asing (OutsideShop): gradien bertingkat tosca (atas) -> lavender (horizon),
    // matahari peach-pink, awan tipis, satu planet besar pucat bercincin, bintang samar, kabut di horizon.
    // Dipasang di SpriteRenderer (sprite Square uv 0..1). Bawah quad = garis horizon.
    // Semua posisi dalam PIKSEL quad (_SizePx = ukuran quad * 32).
    Properties
    {
        [HideInInspector] _MainTex("Sprite", 2D) = "white" {}
        _SizePx("Ukuran Quad (px)", Vector) = (832, 216, 0, 0)

        [Header(Gradien Langit)]
        _SkyTop("Atas (tosca)", Color) = (0.235, 0.604, 0.639, 1)
        _SkyHigh("Tinggi (aqua)", Color) = (0.525, 0.788, 0.800, 1)
        _SkyMid("Tengah (lavender)", Color) = (0.749, 0.682, 0.890, 1)
        _SkyHorizon("Horizon (lavender pucat)", Color) = (0.914, 0.776, 0.902, 1)
        _SkyBands("Jumlah Pita", Range(3, 24)) = 10
        _SkyCurve("Lengkung Gradien", Range(0.3, 2)) = 0.8

        [Header(Matahari)]
        _SunPx("Posisi Matahari (px)", Vector) = (592, 30, 0, 0)
        _SunRadiusPx("Radius (px)", Float) = 13
        _SunCore("Inti (HDR)", Color) = (2.4, 2.3, 2.2, 1)
        _SunRim("Pinggir Peach-Pink (HDR)", Color) = (1.55, 1.0, 0.95, 1)
        _SunGlow("Warna Pendar Langit", Color) = (1.0, 0.765, 0.733, 1)
        _SunGlowRadiusPx("Radius Pendar (px)", Float) = 170
        _SunGlowStrength("Kekuatan Pendar", Range(0, 1)) = 0.6

        [Header(Planet)]
        _PlanetPx("Posisi Planet (px)", Vector) = (224, 91, 0, 0)
        _PlanetRadiusPx("Radius Planet (px)", Float) = 34
        _PlanetLight("Terang", Color) = (0.953, 0.925, 0.973, 1)
        _PlanetMid("Tengah", Color) = (0.835, 0.792, 0.906, 1)
        _PlanetDark("Gelap", Color) = (0.690, 0.639, 0.808, 1)
        _PlanetAlpha("Kepucatan (alpha)", Range(0, 1)) = 0.78
        _RingColor("Cincin", Color) = (0.965, 0.886, 0.925, 1)
        _RingTilt("Kemiringan Cincin (rad)", Float) = -0.32

        [Header(Awan dan Bintang)]
        _CloudColor("Awan", Color) = (0.910, 0.847, 0.945, 1)
        _CloudLit("Awan Terkena Matahari", Color) = (1.0, 0.875, 0.839, 1)
        _CloudCover("Kepadatan Awan", Range(0, 1)) = 0.42
        _CloudSpeedPx("Kecepatan Awan (px/detik)", Float) = 2
        _StarAmount("Bintang Samar", Range(0, 1)) = 0.5

        [Header(Kabut Horizon)]
        _MistColor("Kabut", Color) = (0.953, 0.890, 0.949, 1)
        _MistHeightPx("Tinggi Kabut (px)", Float) = 18
        _MistStrength("Kekuatan Kabut", Range(0, 1)) = 0.55
    }

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        HLSLINCLUDE
        #include "Assets/_Project/Shaders/Hub/HubPixelCommon.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _SizePx;
            half4 _SkyTop, _SkyHigh, _SkyMid, _SkyHorizon;
            float _SkyBands, _SkyCurve;
            float4 _SunPx;
            float _SunRadiusPx;
            half4 _SunCore, _SunRim, _SunGlow;
            float _SunGlowRadiusPx, _SunGlowStrength;
            float4 _PlanetPx;
            float _PlanetRadiusPx;
            half4 _PlanetLight, _PlanetMid, _PlanetDark;
            float _PlanetAlpha;
            half4 _RingColor;
            float _RingTilt;
            half4 _CloudColor, _CloudLit;
            float _CloudCover, _CloudSpeedPx, _StarAmount;
            half4 _MistColor;
            float _MistHeightPx, _MistStrength;
        CBUFFER_END

        // 0 = tidak ada, 1 = ada; out warna cincin. front: 1 = bagian depan planet.
        float RingMask(float2 q, out float front)
        {
            float s = sin(_RingTilt), c = cos(_RingTilt);
            float2 r = float2(c * q.x - s * q.y, s * q.x + c * q.y);
            float e = length(float2(r.x, r.y * 4.2));
            front = step(r.y, 0.0);
            float band = step(1.28, e) * step(e, 1.62);
            float gap = step(1.43, e) * step(e, 1.47);
            return band * (1.0 - gap);
        }

        half4 SkyFragment(HubVaryings input) : SV_Target
        {
            float2 size = max(_SizePx.xy, float2(1, 1));
            float2 px = floor(input.uv * size) + 0.5;
            float t = HubSteppedTime(8.0);

            // --- gradien bertingkat
            float h = saturate(px.y / size.y);
            float hb = HubBand(pow(h, _SkyCurve), _SkyBands, px, 0.9);
            half3 col = HubRamp4(_SkyHorizon.rgb, _SkyMid.rgb, _SkyHigh.rgb, _SkyTop.rgb, hb);

            // --- pendar hangat di sekitar matahari (bertingkat + dither)
            float2 toSun = px - _SunPx.xy;
            float dSun = length(toSun * float2(0.8, 1.15));
            float glow = pow(saturate(1.0 - dSun / max(1.0, _SunGlowRadiusPx)), 1.6) * _SunGlowStrength;
            col = lerp(col, _SunGlow.rgb, HubBand(glow, 5.0, px + 2.0, 1.0));

            // --- bintang samar di langit atas
            float starZone = saturate((h - 0.55) / 0.45) * _StarAmount;
            float star = step(1.0 - 0.0035 * starZone, HubHash21(px));
            float twinkle = step(0.35, HubHash21(px + floor(_Time.y * 1.5)));
            col = lerp(col, half3(1, 1, 1), star * twinkle * 0.55);

            // --- planet pucat bercincin
            float2 q = (px - _PlanetPx.xy) / max(1.0, _PlanetRadiusPx);
            float front;
            float ring = RingMask(q, front);
            float inPlanet = step(dot(q, q), 1.0);
            // cincin bagian belakang (tertutup planet)
            col = lerp(col, _RingColor.rgb, ring * (1.0 - front) * (1.0 - inPlanet) * _PlanetAlpha * 0.8);
            if (inPlanet > 0.5)
            {
                float3 n = float3(q, sqrt(saturate(1.0 - dot(q, q))));
                float2 lDir2 = normalize(_SunPx.xy - _PlanetPx.xy);
                float3 l = normalize(float3(lDir2, 0.45));
                float lam = saturate(dot(n, l));
                float lb = HubBand(lam, 3.0, px, 0.8);
                half3 pc = (lb > 0.66) ? _PlanetLight.rgb : ((lb > 0.33) ? _PlanetMid.rgb : _PlanetDark.rgb);
                // bintik / kawah
                float spots = HubValueNoise(q * 3.2 + 7.1);
                pc = (spots > 0.66) ? lerp(pc, _PlanetDark.rgb, 0.55) : pc;
                // garis pita samar
                pc = (frac((q.y + 0.08 * q.x) * 3.0) < 0.12) ? lerp(pc, _PlanetMid.rgb, 0.4) : pc;
                col = lerp(col, pc, _PlanetAlpha);
            }
            // cincin bagian depan
            col = lerp(col, _RingColor.rgb, ring * front * _PlanetAlpha * 0.9);

            // --- awan tipis memanjang (bergeser per piksel)
            float cloudZone = smoothstep(0.12, 0.3, h) * (1.0 - smoothstep(0.62, 0.85, h));
            float2 cp = float2((px.x + floor(_Time.y * _CloudSpeedPx)) / 56.0, px.y / 5.0);
            float cn = HubValueNoise(cp) * 0.65 + HubValueNoise(cp * 2.3 + 3.7) * 0.35;
            float thr = lerp(0.95, 0.55, _CloudCover);
            float cloud = step(thr, cn) * cloudZone;
            float cloudCore = step(thr + 0.07, cn) * cloudZone;
            float sunSide = saturate(1.0 - dSun / max(1.0, _SunGlowRadiusPx * 1.4));
            half3 cc = lerp(_CloudColor.rgb, _CloudLit.rgb, step(0.25, sunSide + 0.15 * cloudCore));
            col = lerp(col, cc, cloud * 0.85);

            // --- kabut tipis menempel di horizon (bergeser pelan)
            float mistH = saturate(1.0 - px.y / max(1.0, _MistHeightPx));
            float mn = HubValueNoise(float2((px.x + t * 5.0) / 38.0, px.y / 4.0));
            float mist = mistH * (0.55 + 0.45 * mn) * _MistStrength;
            col = lerp(col, _MistColor.rgb, HubBand(mist, 4.0, px + 1.0, 1.0));

            // --- matahari (paling depan, HDR untuk bloom)
            float dDisk = length(toSun);
            if (dDisk < _SunRadiusPx + 0.5)
            {
                col = (dDisk < _SunRadiusPx - 2.5) ? _SunCore.rgb : _SunRim.rgb;
            }
            else if (dDisk < _SunRadiusPx + 3.5)
            {
                col = lerp(col, _SunRim.rgb * 0.75, 0.45);
            }

            return half4(col, input.color.a);
        }
        ENDHLSL

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex HubVertex
            #pragma fragment SkyFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex HubVertex
            #pragma fragment SkyFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
    }
}
