#ifndef PAYDUE_HUB_PIXEL_COMMON_INCLUDED
#define PAYDUE_HUB_PIXEL_COMMON_INCLUDED

// Utilitas bersama shader langit & laut Hub (OutsideShop).
// Semua pola dihitung di koordinat piksel objek (uv * ukuran px) supaya selalu jatuh di grid 32 PPU.

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

struct HubAttributes
{
    float3 positionOS : POSITION;
    half4 color : COLOR;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

struct HubVaryings
{
    float4 positionCS : SV_POSITION;
    half4 color : COLOR;
    float2 uv : TEXCOORD0;
    UNITY_VERTEX_OUTPUT_STEREO
};

HubVaryings HubVertex(HubAttributes input)
{
    HubVaryings o = (HubVaryings)0;
    UNITY_SETUP_INSTANCE_ID(input);
    UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.positionCS = TransformObjectToHClip(input.positionOS);
    o.color = input.color;
    o.uv = input.uv;
    return o;
}

float HubHash21(float2 p)
{
    p = frac(p * float2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return frac(p.x * p.y);
}

float HubValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float a = HubHash21(i);
    float b = HubHash21(i + float2(1.0, 0.0));
    float c = HubHash21(i + float2(0.0, 1.0));
    float d = HubHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
}

// Matriks Bayer 4x4 (0..1) untuk dither antar-pita warna gaya pixel art.
float HubBayer4(float2 px)
{
    int x = (int)fmod(abs(floor(px.x)), 4.0);
    int y = (int)fmod(abs(floor(px.y)), 4.0);
    int i = y * 4 + x;
    float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
    return (m[i] + 0.5) / 16.0;
}

// Kuantisasi t (0..1) ke n pita, dengan transisi dither.
float HubBand(float t, float n, float2 px, float ditherAmount)
{
    float d = (HubBayer4(px) - 0.5) * ditherAmount;
    return saturate(floor(saturate(t) * n + 0.5 + d) / n);
}

// Ramp 4 warna, t 0..1.
half3 HubRamp4(half3 c0, half3 c1, half3 c2, half3 c3, float t)
{
    t = saturate(t) * 3.0;
    if (t < 1.0) return lerp(c0, c1, t);
    if (t < 2.0) return lerp(c1, c2, t - 1.0);
    return lerp(c2, c3, t - 2.0);
}

// Waktu bertingkat supaya animasi bergerak per langkah (bukan halus).
float HubSteppedTime(float fps)
{
    return floor(_Time.y * fps) / fps;
}

#endif
