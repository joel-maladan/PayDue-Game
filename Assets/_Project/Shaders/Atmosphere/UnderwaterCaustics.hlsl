#ifndef PAYDUE_UNDERWATER_CAUSTICS_INCLUDED
#define PAYDUE_UNDERWATER_CAUSTICS_INCLUDED

// Caustics lembut Sunpetall Bay (Tahap 4).
// Aktif hanya bila global _PayDueCausticsMode.x > 0.5 (diset DepthAtmosphereController di Awal,
// direset ke 0 saat scene ditinggalkan). Scene lain tetap memakai PayDue_PixelCaustics lama.
//
// _PayDueCausticsMode = (aktif, Y permukaan, Y batas bawah zona, jumlah tingkat)
//
// - Dua lapis pola riak yang di-scroll pelan dengan arah BERLAWANAN.
// - Hanya di zona atas: memudar dari permukaan ke batas bawah zona.
// - Posisi sudah di-snap ke grid piksel oleh pemanggil, hasil dibuat bertingkat (tanpa dither
//   supaya pola yang bergerak tidak berkedip).

float PayDue_SoftCaustics(float2 snappedPosWS, float time, float scale, float speed, float4 mode)
{
    float zoneTop = mode.y;
    float zoneBottom = min(mode.z, zoneTop - 0.5);
    float zone = saturate((snappedPosWS.y - zoneBottom) / (zoneTop - zoneBottom));
    if (zone <= 0.0)
        return 0.0;

    float s = max(0.02, scale);
    float t = time * speed;
    float2 uv = snappedPosWS * s;

    // Lapis 1 bergerak ke kanan-atas, lapis 2 ke kiri-bawah (berlawanan), dengan rotasi berbeda.
    float2 p1 = uv + float2(t * 0.23, t * 0.07);
    float2 p2 = float2(uv.x * 0.80 - uv.y * 0.60, uv.x * 0.60 + uv.y * 0.80) * 1.31 - float2(t * 0.19, t * 0.11);

    float r1 = abs(sin(p1.x * 3.14159265 + sin(p1.y * 2.1) * 0.9));
    float r2 = abs(sin(p2.x * 3.14159265 + sin(p2.y * 2.3) * 0.8));

    // Garis terang di tempat salah satu riak mendekati nol, ditambah sedikit cahaya di persilangan.
    float ribbons = pow(saturate(1.0 - min(r1, r2)), 2.6);
    float crossGlow = pow(saturate(1.0 - (r1 + r2) * 0.5), 2.0) * 0.35;
    float raw = saturate(ribbons * 0.85 + crossGlow) * zone;

    float levels = max(2.0, floor(mode.w));
    return floor(raw * levels + 0.35) / levels;
}

#endif // PAYDUE_UNDERWATER_CAUSTICS_INCLUDED
