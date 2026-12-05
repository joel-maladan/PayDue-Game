//UNITY_SHADER_NO_UPGRADE
#ifndef PAYDUE_PIXEL_LIGHTING_2D_NODES_INCLUDED
#define PAYDUE_PIXEL_LIGHTING_2D_NODES_INCLUDED

// ============================================================================
// PayDue 2D Pixel Lighting & Shading Custom Functions (HLSL)
// Compatible with URP 17.3 / Shader Graph 17.3 Custom Function Node (Type: File)
// ============================================================================

// 2x2 ordered Bayer matrix indexed by integer world-space pixel coordinate
float PayDue_Bayer2x2(float2 pixelCoord)
{
    float2 p = floor(abs(pixelCoord));
    float x = fmod(p.x, 2.0);
    float y = fmod(p.y, 2.0);
    float b = (y < 0.5) ? ((x < 0.5) ? 0.0 : 2.0) : ((x < 0.5) ? 3.0 : 1.0);
    return (b * 0.25) - 0.375;
}

// Shader Graph Custom Function: PixelSnapWorldPos
// Inputs:  WorldPos (Vector3), PixelsPerUnit (Float)
// Outputs: SnappedWorldPos (Vector3), PixelCoord (Vector2)
void PixelSnapWorldPos_float(float3 WorldPos, float PixelsPerUnit, out float3 SnappedWorldPos, out float2 PixelCoord)
{
    float ppu = max(1.0, PixelsPerUnit);
    PixelCoord = floor(WorldPos.xy * ppu);
    SnappedWorldPos = float3((PixelCoord + 0.5) / ppu, WorldPos.z);
}

void PixelSnapWorldPos_half(half3 WorldPos, half PixelsPerUnit, out half3 SnappedWorldPos, out half2 PixelCoord)
{
    float3 snapped;
    float2 coord;
    PixelSnapWorldPos_float((float3)WorldPos, (float)PixelsPerUnit, snapped, coord);
    SnappedWorldPos = (half3)snapped;
    PixelCoord = (half2)coord;
}

// Shader Graph Custom Function: PixelQuantizeLight
// Quantizes smooth 2D light energy into crisp pixel-art shading bands with
// world-locked Bayer 2x2 pixel dithering and neutral shadow/highlight control.
// Inputs:  LightColor (Vector3), PixelCoord (Vector2), Bands (Float),
//          DitherStrength (Float), ShadowTint (Vector3), ShadowStrength (Float),
//          HighlightBoost (Float)
// Outputs: OutLight (Vector3)
void PixelQuantizeLight_float(
    float3 LightColor,
    float2 PixelCoord,
    float Bands,
    float DitherStrength,
    float3 ShadowTint,
    float ShadowStrength,
    float HighlightBoost,
    out float3 OutLight)
{
    float lum = dot(LightColor, float3(0.299, 0.587, 0.114));
    float safeBands = max(2.0, floor(Bands + 0.5));
    float dither = PayDue_Bayer2x2(PixelCoord) * DitherStrength / safeBands;

    float baseLum = saturate(lum);
    float qBase = floor(saturate(baseLum + dither) * safeBands + 0.0001) / safeBands;
    float overLum = max(0.0, lum - 1.0);
    float qOver = floor(overLum * safeBands) / safeBands;
    float targetLum = (qBase + qOver) * HighlightBoost;

    float3 lightChroma = (lum > 0.0001) ? (LightColor / lum) : float3(1.0, 1.0, 1.0);
    float3 quantized = lightChroma * targetLum;

    // Warm-neutral shadow floor so dark regions keep clean tonal richness without blue wash
    float shadowMask = saturate(1.0 - qBase * 1.65) * ShadowStrength;
    OutLight = lerp(quantized, max(quantized, ShadowTint), shadowMask);
}

void PixelQuantizeLight_half(
    half3 LightColor,
    half2 PixelCoord,
    half Bands,
    half DitherStrength,
    half3 ShadowTint,
    half ShadowStrength,
    half HighlightBoost,
    out half3 OutLight)
{
    float3 res;
    PixelQuantizeLight_float(
        (float3)LightColor,
        (float2)PixelCoord,
        (float)Bands,
        (float)DitherStrength,
        (float3)ShadowTint,
        (float)ShadowStrength,
        (float)HighlightBoost,
        res);
    OutLight = (half3)res;
}

// Shader Graph Custom Function: PixelSpriteRimShade
// Adds 1-pixel top-edge rim highlight, bottom contact shading, and quantized
// vertical form shading for pixel-art sprites.
// Inputs:  BaseRGB (Vector3), TopAlpha (Float), BottomAlpha (Float),
//          LightLuminance (Float), UVy (Float), RimColor (Vector3),
//          RimStrength (Float), BottomShadeStrength (Float), FormShadeStrength (Float)
// Outputs: OutRGB (Vector3)
void PixelSpriteRimShade_float(
    float3 BaseRGB,
    float TopAlpha,
    float BottomAlpha,
    float LightLuminance,
    float UVy,
    float3 RimColor,
    float RimStrength,
    float BottomShadeStrength,
    float FormShadeStrength,
    out float3 OutRGB)
{
    float topEdge = step(TopAlpha, 0.5);
    float bottomEdge = step(BottomAlpha, 0.5);

    // 3-band vertical form shading (lower darker, mid neutral, upper lifted)
    float formStep = floor(saturate(UVy) * 3.0) / 2.0;
    float formFactor = lerp(1.0 - FormShadeStrength, 1.0 + FormShadeStrength * 0.4, formStep);

    float3 shaded = BaseRGB * formFactor;
    shaded *= (1.0 - bottomEdge * BottomShadeStrength);

    float litFactor = saturate(LightLuminance * 1.15);
    shaded += RimColor * (topEdge * RimStrength * litFactor);

    OutRGB = max(0.0, shaded);
}

void PixelSpriteRimShade_half(
    half3 BaseRGB,
    half TopAlpha,
    half BottomAlpha,
    half LightLuminance,
    half UVy,
    half3 RimColor,
    half RimStrength,
    half BottomShadeStrength,
    half FormShadeStrength,
    out half3 OutRGB)
{
    float3 res;
    PixelSpriteRimShade_float(
        (float3)BaseRGB,
        (float)TopAlpha,
        (float)BottomAlpha,
        (float)LightLuminance,
        (float)UVy,
        (float3)RimColor,
        (float)RimStrength,
        (float)BottomShadeStrength,
        (float)FormShadeStrength,
        res);
    OutRGB = (half3)res;
}

#endif // PAYDUE_PIXEL_LIGHTING_2D_NODES_INCLUDED
