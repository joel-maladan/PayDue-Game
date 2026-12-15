#ifndef PAYDUE_SWIM_DEFORM_INCLUDED
#define PAYDUE_SWIM_DEFORM_INCLUDED

// Efek renang prosedural untuk sprite ikan (dikendalikan oleh FishSwimVisual.cs lewat MaterialPropertyBlock).
// Wajib di-include SETELAH CBUFFER UnityPerMaterial (yang memuat _Swim*) dan deklarasi _MainTex_TexelSize.
// Nilai default (amp 0, tilt 0, turn 1) = tidak ada efek, jadi sprite lain yang memakai shader ini aman.

// Deformasi vertex di world space:
// 1) Animasi berbalik: lebar sprite di-scale (sumbu X dunia) terhadap pusat sprite.
// 2) Tilt: rotasi kaku terhadap titik kepala.
float3 PayDueSwimDeformWS(float3 posWS)
{
    float2 center = _SwimPivotWS.zw;
    float2 head = _SwimPivotWS.xy;

    posWS.x = center.x + (posWS.x - center.x) * _SwimTurnScale;
    head.x = center.x + (head.x - center.x) * _SwimTurnScale;

    float s, c;
    sincos(_SwimTilt, s, c);
    float2 d = posWS.xy - head;
    posWS.xy = head + float2(d.x * c - d.y * s, d.x * s + d.y * c);
    return posWS;
}

// Basis world->UV untuk arah cahaya rim, dikoreksi supaya ikut tilt sprite.
float4 PayDueSwimRotateUvBasis(float2 xToUv, float2 yToUv)
{
    float s, c;
    sincos(_SwimTilt, s, c);
    return float4(c * xToUv - s * yToUv, s * xToUv + c * yToUv);
}

// Gelombang UV: setiap kolom texel digeser vertikal mengikuti sinus yang merambat kepala -> ekor.
float2 PayDueSwimWaveUV(float2 uv)
{
    if (_SwimWaveAmp <= 0.0001)
        return uv;

    float2 texSize = _MainTex_TexelSize.zw;
    float colX = (floor(uv.x * texSize.x) + 0.5) / texSize.x; // per kolom texel -> tetap pixel-perfect
    float rowY = (floor(uv.y * texSize.y) + 0.5) / texSize.y;

    float phase = colX * _SwimWaveCount * 6.2831853 * _SwimWaveDir
                + _SwimWavePhase
                + rowY * _SwimWaveRowPhase;

    float offsetTexels = sin(phase) * _SwimWaveAmp;
    offsetTexels = (_SwimPixelSnap > 0.5) ? round(offsetTexels) : offsetTexels;

    uv.y -= offsetTexels * _MainTex_TexelSize.y;
    return uv;
}

#endif // PAYDUE_SWIM_DEFORM_INCLUDED
