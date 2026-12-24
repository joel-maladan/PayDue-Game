#ifndef PAYDUE_UNDERWATER_WARP_INCLUDED
#define PAYDUE_UNDERWATER_WARP_INCLUDED

// UV warp bawah air untuk bebatuan/terumbu (Sunpetall Bay, Tahap 3).
// Dipakai PixelLitSprite2D saat keyword _UNDERWATER_WARP aktif.
// Wajib di-include SETELAH CBUFFER UnityPerMaterial (yang memuat _Warp*) dan deklarasi _MainTex_TexelSize.
//
// - Offset dihitung dari posisi DUNIA (bukan UV), jadi tile bersebelahan bergelombang menyatu.
// - Dua lapis sinus dengan arah & kecepatan berbeda.
// - Posisi sampel di-snap ke grid piksel kamera (_WarpGridPPU), dan offset dibulatkan ke piksel utuh,
//   jadi piksel bergeser bertahap (tanpa blur / shimmer sub-piksel).
// - UV di-clamp ke sel atlas (_WarpCellTexels) supaya tidak bocor ke sub-sprite tetangga.

float2 PayDue_WarpOffsetPixels(float2 posWS, float time)
{
    float gridPpu = max(1.0, _WarpGridPPU);
    // Snap ke tengah piksel kamera: semua fragmen dalam satu piksel memakai offset yang sama.
    float2 p = (floor(posWS * gridPpu) + 0.5) / gridPpu;

    float2 dir = _WarpDirection.xy;
    dir = (dot(dir, dir) > 1e-5) ? normalize(dir) : float2(1.0, 0.0);
    float2 perp = float2(-dir.y, dir.x);

    float k = max(0.001, _WarpNoiseScale);
    float w = _WarpSpeed;

    // Lapis 1: gelombang utama, menggeser searah 'dir', merambat sepanjang 'perp'.
    float n1 = sin(dot(p, perp) * k + time * w
                   + 0.8 * sin(dot(p, dir) * k * 0.37 - time * w * 0.53));
    // Lapis 2: gelombang sekunder lebih pendek, arah & kecepatan berbeda (berlawanan).
    float n2 = sin(dot(p, dir) * k * 1.71 - time * w * 0.77
                   + 0.6 * sin(dot(p, perp) * k * 0.61 + time * w * 0.31));

    float amp = _WarpAmplitude;
    float2 offPx = dir * (n1 * amp) + perp * (n2 * amp * _WarpSecondary);
    return round(offPx); // piksel kamera utuh
}

float2 PayDue_UnderwaterWarpUV(float2 uv, float2 posWS)
{
    if (_WarpAmplitude <= 0.001)
        return uv;

    float gridPpu = max(1.0, _WarpGridPPU);
    float2 offWS = PayDue_WarpOffsetPixels(posWS, _Time.y) / gridPpu;

    // Peta dunia -> UV dari turunan layar (kamera ortografis tanpa rotasi).
    // Otomatis benar untuk PPU tile berapa pun dan tile yang di-flip/rotasi.
    float2 dPdx = ddx(posWS);
    float2 dPdy = ddy(posWS);
    float2 duvdx = ddx(uv);
    float2 duvdy = ddy(uv);
    float2 uvPerWorldX = (abs(dPdx.x) > 1e-6) ? duvdx / dPdx.x : float2(0.0, 0.0);
    float2 uvPerWorldY = (abs(dPdy.y) > 1e-6) ? duvdy / dPdy.y : float2(0.0, 0.0);

    float2 warped = uv + offWS.x * uvPerWorldX + offWS.y * uvPerWorldY;

    // Clamp ke sel atlas asal (mis. 16 px / 32 px) supaya tidak mengambil piksel sub-sprite tetangga.
    // Jika _WarpCellTexels <= 0, deteksi otomatis ukuran sel per 1x1 world unit dari turunan UV
    // sehingga tile 16x16 dan 32x32 bisa hidup berdampingan di Tilemap yang sama tanpa artefak seam/bleed.
    #if defined(PAYDUE_PIXEL_LIGHTS)
    uint width, height;
    _MainTex.GetDimensions(width, height);
    float2 texSize = float2(width, height);
    #else
    float2 texSize = _MainTex_TexelSize.zw;
    #endif
    float cell = _WarpCellTexels;
    if (cell <= 0.5)
    {
        float pxPerWorldX = max(abs(uvPerWorldX.x), abs(uvPerWorldY.x)) * texSize.x;
        float pxPerWorldY = max(abs(uvPerWorldX.y), abs(uvPerWorldY.y)) * texSize.y;
        float est = round(max(pxPerWorldX, pxPerWorldY));
        cell = clamp(est, 4.0, min(texSize.x, texSize.y));
    }
    if (cell >= 1.0)
    {
        float2 tcOrig = uv * texSize;
        float2 cellMin = floor(tcOrig / cell) * cell;
        float2 tc = clamp(warped * texSize, cellMin + 0.5, cellMin + cell - 0.5);
        warped = tc / texSize;
    }

    return warped;
}

#endif // PAYDUE_UNDERWATER_WARP_INCLUDED
