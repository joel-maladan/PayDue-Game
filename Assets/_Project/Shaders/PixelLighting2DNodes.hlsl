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

// Smooth atmospheric diffuse lighting (ala Sea of Stars / Eastward) with micro-dither
// to avoid harsh concentric rings while keeping sprites & 1-2px Tilemap rim crisp pixel-art.
void PixelSoftLight_float(
    float3 LightColor,
    float2 PixelCoord,
    float DitherStrength,
    float3 ShadowTint,
    float ShadowStrength,
    float HighlightBoost,
    out float3 OutLight)
{
    float lum = dot(LightColor, float3(0.299, 0.587, 0.114));
    float microDither = PayDue_Bayer2x2(PixelCoord) * DitherStrength * 0.035;
    float targetLum = max(0.0, lum + microDither) * HighlightBoost;

    float3 lightChroma = (lum > 0.0001) ? (LightColor / lum) : float3(1.0, 1.0, 1.0);
    float3 softLit = lightChroma * targetLum;

    float shadowMask = saturate(1.0 - saturate(lum) * 1.65) * ShadowStrength;
    OutLight = lerp(softLit, max(softLit, ShadowTint), shadowMask);
}

// Hybrid cinematic blend: Multiply base + Soft Light midtone richness + Screen luminous lift.
// Preserves shadow depth while giving bright Pink/Teal lights an airy, filmic light wash.
void PayDue_CinematicBlend_float(
    float3 BaseRGB,
    float3 LightRGB,
    float SoftLightMix,
    float ScreenLiftMix,
    out float3 OutRGB)
{
    float3 mulCol = BaseRGB * LightRGB;

    float3 b = saturate(BaseRGB);
    float3 l = saturate(LightRGB);
    float3 softCol = (1.0 - 2.0 * l) * (b * b) + 2.0 * l * b;
    // Preserve HDR overshoot above 1.0 cleanly alongside Soft Light
    float3 hdrOver = BaseRGB * max(0.0, LightRGB - 1.0);
    float3 blended = lerp(mulCol, softCol + hdrOver, saturate(SoftLightMix));

    // Gentle Screen lift for luminous Pink/Teal wash without washing out deep shadows
    float lightLum = dot(LightRGB, float3(0.299, 0.587, 0.114));
    float liftMask = smoothstep(0.18, 1.15, lightLum) * saturate(ScreenLiftMix);
    float3 liftGlow = saturate(LightRGB * 0.42);
    float3 screenCol = 1.0 - (1.0 - saturate(blended)) * (1.0 - liftGlow);
    OutRGB = max(0.0, lerp(blended, screenCol + max(0.0, blended - 1.0), liftMask));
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

#if defined(PAYDUE_PIXEL_LIGHTS)
// Matches PixelLight2DManager.LightData. URP already computed the diffuse term
// of mirrored lights, so energy.w is zero for those sources.
struct PayDueLight
{
    float4 position; // center.xy, outer radius, reciprocal fade width
    float4 energy;   // linear RGB * intensity, diffuse weight
    float4 cone;     // axis.xy, outer cosine, reciprocal cosine range
    float4 rim;      // gain
};
StructuredBuffer<PayDueLight> _PayDueDynamicLights;
int _PayDueLightCount;
float4 _PayDueBiolumColor;

void PayDueDynamicLighting(float2 world, float4 edges, float4 axes, out float3 diffuse, out float3 rim)
{
    diffuse = 0;
    rim = 0;
    [loop] for (int i = 0; i < _PayDueLightCount; ++i)
    {
        PayDueLight light = _PayDueDynamicLights[i];
        float2 offset = light.position.xy - world;
        float dist2 = dot(offset, offset);
        if (dist2 >= light.position.z * light.position.z) continue;

        float dist = sqrt(dist2);
        float2 dir = offset / max(dist, 0.0001);
        float fade = saturate((light.position.z - dist) * light.position.w);
        float spot = saturate((dot(-dir, light.cone.xy) - light.cone.z) * light.cone.w);
        float3 incoming = light.energy.rgb * smoothstep(0, 1, fade) * smoothstep(0, 1, spot);
        diffuse += incoming * light.energy.w;

        // Use tile UV axes so RuleTile flips and quarter turns rotate the four channels.
        float2 local = float2(dot(dir, axes.xy), dot(dir, axes.zw));
        float facing = saturate(dot(edges, max(0, float4(local, -local))));
        rim += incoming * (facing * light.rim.x);
    }
}
#endif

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

// Crisp 32-PPU pixel-locked world-space underwater caustic light ribbons
float PayDue_PixelCaustics(float2 snappedPosWS, float time, float scale, float speed, float2 sunDirWS)
{
    float safeScale = max(0.02, scale);
    float slant = clamp(sunDirWS.x / max(0.35, sunDirWS.y), -0.65, 0.65);
    float2 sheared = float2(snappedPosWS.x - snappedPosWS.y * slant * 0.35, snappedPosWS.y * 1.35);
    float2 uv = sheared * safeScale;
    float t = time * speed;

    float2 p1 = uv + float2(t * 0.37, -t * 0.21);
    float2 p2 = float2(uv.x * 0.85 - uv.y * 0.55, uv.x * 0.55 + uv.y * 0.85) * 1.25 + float2(-t * 0.29, t * 0.31);

    float w1 = abs(sin(p1.x * 3.14159265 + sin(p1.y * 2.2) * 0.85));
    float w2 = abs(cos(p2.x * 3.14159265 + sin(p2.y * 2.4) * 0.75));

    float raw = pow(saturate(1.0 - min(w1, w2)), 3.2) + pow(saturate(1.0 - (w1 + w2) * 0.5), 2.5) * 0.45;
    return (raw > 0.62) ? 1.0 : ((raw > 0.36) ? 0.55 : 0.0);
}

// Shader Graph / HLSL Function: PixelUnderwaterRimAndShade
// Combines directional Mask Map rim lighting (R), selective HDR biolum emissive (G),
// underside shadow/AO (B), and top-surface caustics with procedural directional fallback.
void PixelUnderwaterRimAndShade_float(
    float3 BaseRGB,
    float LightSideAlpha,
    float DarkSideAlpha,
    float Top2Alpha,
    float3 MaskRGB,
    float HasCustomMask,
    float LightLuminance,
    float3 DepthRimColor,
    float3 RimColor,
    float RimStrength,
    float RimHDRBoost,
    float BottomShadeStrength,
    float3 ShadowTint,
    float3 EmissiveColor,
    float EmissiveIntensity,
    float CausticsPattern,
    float3 CausticsColor,
    float CausticsStrength,
    float IsTerrain,
    out float3 OutRGB)
{
    float procRim = step(LightSideAlpha, 0.45);
    float procBottom = step(DarkSideAlpha, 0.45);

    float rimMask = (IsTerrain > 0.5)
        ? ((HasCustomMask > 0.5) ? saturate(MaskRGB.r) : procRim)
        : ((HasCustomMask > 0.5) ? saturate(max(MaskRGB.r, procRim * 0.65)) : procRim);

    float underMask = (IsTerrain > 0.5)
        ? ((HasCustomMask > 0.5) ? saturate(MaskRGB.b) : procBottom)
        : ((HasCustomMask > 0.5) ? saturate(max(MaskRGB.b, procBottom)) : procBottom);

    float3 darkTarget = BaseRGB * saturate(ShadowTint * 2.4 + 0.18);
    float3 shaded = lerp(BaseRGB, darkTarget, saturate(underMask * BottomShadeStrength));

    float topSurfaceMask = (IsTerrain > 0.5)
        ? ((HasCustomMask > 0.5) ? saturate(MaskRGB.r * 1.35) : saturate(max(rimMask, step(Top2Alpha, 0.45) * 0.85)))
        : saturate(rimMask + (1.0 - underMask) * 0.25);

    float litGate = saturate(LightLuminance * 1.1);
    shaded += CausticsColor * (CausticsPattern * topSurfaceMask * litGate * CausticsStrength);

    float rimLitFactor = saturate(LightLuminance * 1.25);
    shaded += (RimColor * DepthRimColor) * (rimMask * RimStrength * RimHDRBoost * rimLitFactor);

    float emissiveMask = (HasCustomMask > 0.5) ? saturate(MaskRGB.g) : 0.0;
    float3 emissiveTint = lerp(BaseRGB, float3(1.0, 1.0, 1.0), 0.35) * EmissiveColor;
    shaded += emissiveTint * (emissiveMask * EmissiveIntensity);

    OutRGB = max(0.0, shaded);
}

void PixelUnderwaterRimAndShade_half(
    half3 BaseRGB,
    half LightSideAlpha,
    half DarkSideAlpha,
    half Top2Alpha,
    half3 MaskRGB,
    half HasCustomMask,
    half LightLuminance,
    half3 DepthRimColor,
    half3 RimColor,
    half RimStrength,
    half RimHDRBoost,
    half BottomShadeStrength,
    half3 ShadowTint,
    half3 EmissiveColor,
    half EmissiveIntensity,
    half CausticsPattern,
    half3 CausticsColor,
    half CausticsStrength,
    half IsTerrain,
    out half3 OutRGB)
{
    float3 res;
    PixelUnderwaterRimAndShade_float(
        (float3)BaseRGB,
        (float)LightSideAlpha,
        (float)DarkSideAlpha,
        (float)Top2Alpha,
        (float3)MaskRGB,
        (float)HasCustomMask,
        (float)LightLuminance,
        (float3)DepthRimColor,
        (float3)RimColor,
        (float)RimStrength,
        (float)RimHDRBoost,
        (float)BottomShadeStrength,
        (float3)ShadowTint,
        (float3)EmissiveColor,
        (float)EmissiveIntensity,
        (float)CausticsPattern,
        (float3)CausticsColor,
        (float)CausticsStrength,
        (float)IsTerrain,
        res);
    OutRGB = (half3)res;
}

#endif // PAYDUE_PIXEL_LIGHTING_2D_NODES_INCLUDED
