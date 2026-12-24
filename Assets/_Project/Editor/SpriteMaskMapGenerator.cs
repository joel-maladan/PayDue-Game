using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PayDue.Editor
{
    /// <summary>
    /// Generates channel-packed linear Mask Maps (*_Mask.png) directly on CPU from PNG bytes:
    ///   R = Top-Right Rim Light mask (also drives URP Blend Style 3 "Additive with Mask")
    ///   G = Selective HDR Emissive / Bioluminescence mask (triggers Bloom > 1.05)
    ///   B = Underside Shadow / AO mask
    /// Automatically attaches each mask as the "_MaskTex" Secondary Texture on its source sprite.
    /// </summary>
    public static class SpriteMaskMapGenerator
    {
        public const string MaskOutputFolder = "Assets/_Project/Art/Masks";

        private struct MaskTargetSpec
        {
            public string AssetPath;
            public bool IsBiolum;
            public bool IsTileset;
            public bool UseSoftBlurredRim;

            public MaskTargetSpec(string assetPath, bool isBiolum, bool isTileset, bool useSoftBlurredRim = false)
            {
                AssetPath = assetPath;
                IsBiolum = isBiolum;
                IsTileset = isTileset;
                UseSoftBlurredRim = useSoftBlurredRim;
            }
        }

        private static readonly MaskTargetSpec[] AwalTargets =
        {
            // Standard sprites & props
            new MaskTargetSpec("Assets/_Project/Art/spr_player_acep.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_player_acep_dive_sheet.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_player_acep_dive_v2_sheet.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_harpoon.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_harpoon_gun.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/ikan kecil paydue.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_ikan_badut.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/Hazards/spr_rintangan_bulu_babi.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/Hazards/spr_rintangan_gerombolan_ikan.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/Hazards/spr_rintangan_ikan_tunggal.png", false, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/spr_puing_besi.png", false, false),

            // Bioluminescent sprites & landmarks
            new MaskTargetSpec("Assets/_Project/Art/Environment/spr_flora_biolum.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Hazards/spr_rintangan_ubur_ubur.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/spr_ikan_badut_ungu.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/spr_kapal_selam_spot.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/spr_oxygen_vent.png", true, false),

            // Terrain tilesets & rock tiles
            new MaskTargetSpec("Assets/_Project/Art/Environment/tileset_grey_draft_16.png", false, true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_coral_log_curved.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_coral_stump_short.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_coral_branch_tall.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_sunpetall_bush.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_cyan_kelp.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_coral_anemone.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_coral_pebbles.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/Props/spr_prop_ceiling_tendrils.png", true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/tileset_tier1_coral_32.png", false, true, true),
            new MaskTargetSpec("Assets/_Project/Art/Environment/tileset_tier1_coral_slopes_32.png", false, true, true),
            new MaskTargetSpec("Assets/_Project/Art/Environment/tile_batu_tier1_pink.png", false, true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/tile_batu_tier2_twilight.png", false, true, false),
            new MaskTargetSpec("Assets/_Project/Art/Environment/tile_batu_tier3_tosca.png", false, true, false),
        };

        private static readonly string[] AcepLayeredRigFiles =
        {
            "acep_layer_helmet_dome.png",
            "acep_layer_head_window.png",
            "acep_layer_face_normal.png",
            "acep_layer_face_blink.png",
            "acep_layer_face_focus.png",
            "acep_layer_face_struggle.png",
            "acep_layer_face_happy.png",
            "acep_layer_face_shock.png",
            "acep_layer_helmet_gloss.png",
            "acep_layer_torso_chest.png",
            "acep_layer_torso_mid.png",
            "acep_layer_torso_hip.png",
            "acep_layer_chest_pack.png",
            "acep_layer_backpack.png",
            "acep_layer_arm_upper.png",
            "acep_layer_hand.png",
            "acep_layer_thigh.png",
            "acep_layer_boot.png",
        };

        public const string AcepLayeredRigFolder = "Assets/_Project/Resources/AcepLayeredRig";
        public const string AcepLayeredMaskFolder = "Assets/_Project/Resources/AcepLayeredRig/Masks";

        [MenuItem("Tools/PayDue/Configure & Mask Acep Layered 2.5D Rig")]
        public static int ConfigureAndMaskAcepLayeredRig()
        {
            EnsureFolderExists(AcepLayeredMaskFolder);
            int processed = 0;

            for (int i = 0; i < AcepLayeredRigFiles.Length; i++)
            {
                string fileName = AcepLayeredRigFiles[i];
                string assetPath = $"{AcepLayeredRigFolder}/{fileName}";
                if (!File.Exists(ToFullPath(assetPath)))
                {
                    Debug.LogWarning($"[SpriteMaskMapGenerator] Missing layered rig sprite: {assetPath}");
                    continue;
                }

                ConfigurePixelSpriteImporter(assetPath, 32f);

                // Face decals & translucent visor gloss keep clean neutral masks so lighting doesn't darken eyes/skin
                bool neutralMask = fileName.Contains("_face_") || fileName.Contains("_gloss") || fileName.Contains("_head_window");
                Texture2D maskTex = GenerateLayeredRigMask(assetPath, neutralMask);
                if (maskTex != null)
                {
                    processed++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[SpriteMaskMapGenerator] Configured & generated masks for {processed}/{AcepLayeredRigFiles.Length} Acep Layered 2.5D sprites.");
            return processed;
        }

        private static void ConfigurePixelSpriteImporter(string assetPath, float ppu)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            }
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (Mathf.Abs(importer.spritePixelsPerUnit - ppu) > 0.01f) { importer.spritePixelsPerUnit = ppu; dirty = true; }
            if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            if (settings.spriteAlignment != (int)SpriteAlignment.Center || settings.spritePivot != new Vector2(0.5f, 0.5f))
            {
                settings.spriteAlignment = (int)SpriteAlignment.Center;
                settings.spritePivot = new Vector2(0.5f, 0.5f);
                importer.SetTextureSettings(settings);
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static Texture2D GenerateLayeredRigMask(string sourceAssetPath, bool neutralMask)
        {
            string fullSourcePath = ToFullPath(sourceAssetPath);
            if (!File.Exists(fullSourcePath)) return null;

            byte[] pngBytes = File.ReadAllBytes(fullSourcePath);
            Texture2D cpuSrc = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(cpuSrc, pngBytes, false)) return null;
                int width = cpuSrc.width;
                int height = cpuSrc.height;
                Color32[] srcPixels = cpuSrc.GetPixels32();
                Color32[] outPixels = new Color32[width * height];

                for (int i = 0; i < outPixels.Length; i++)
                {
                    outPixels[i] = new Color32(0, 0, 0, 255);
                }

                if (!neutralMask)
                {
                    // Gentle rim on upper edge only; light bottom AO so overlapping hamburger slices blend cleanly
                    RectInt fullRect = new RectInt(0, 0, width, height);
                    ProcessSpriteRect(srcPixels, outPixels, width, height, fullRect, false, false);
                    for (int i = 0; i < outPixels.Length; i++)
                    {
                        Color32 m = outPixels[i];
                        // Soften AO & rim slightly for layered 2.5D slices so internal seams stay smooth
                        outPixels[i] = new Color32((byte)(m.r * 0.72f), m.g, (byte)(m.b * 0.45f), 255);
                    }
                }

                Texture2D cpuOut = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    cpuOut.SetPixels32(outPixels);
                    cpuOut.Apply(false, false);

                    EnsureFolderExists(AcepLayeredMaskFolder);
                    string baseName = Path.GetFileNameWithoutExtension(sourceAssetPath);
                    string maskAssetPath = $"{AcepLayeredMaskFolder}/{baseName}_Mask.png";
                    File.WriteAllBytes(ToFullPath(maskAssetPath), ImageConversion.EncodeToPNG(cpuOut));

                    AssetDatabase.ImportAsset(maskAssetPath, ImportAssetOptions.ForceUpdate);
                    ConfigureMaskTextureImporter(maskAssetPath);

                    Texture2D importedMask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskAssetPath);
                    if (importedMask != null)
                    {
                        AttachSecondaryTexture(sourceAssetPath, "_MaskTex", importedMask);
                    }
                    return importedMask;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(cpuOut);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cpuSrc);
            }
        }

        [MenuItem("Tools/PayDue/Generate Sprite Mask Maps")]
        public static int GenerateAllAwalMaskMaps()
        {
            EnsureFolderExists(MaskOutputFolder);

            int generatedCount = 0;
            for (int i = 0; i < AwalTargets.Length; i++)
            {
                MaskTargetSpec spec = AwalTargets[i];
                if (!File.Exists(ToFullPath(spec.AssetPath)))
                {
                    Debug.LogWarning($"[SpriteMaskMapGenerator] Skipping missing sprite asset: {spec.AssetPath}");
                    continue;
                }

                Texture2D maskTex = GenerateMaskForTexture(spec.AssetPath, spec.IsBiolum, spec.IsTileset, spec.UseSoftBlurredRim);
                if (maskTex != null)
                {
                    generatedCount++;
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[SpriteMaskMapGenerator] Completed mask generation for {generatedCount}/{AwalTargets.Length} sprites in {MaskOutputFolder}.");
            return generatedCount;
        }

        // RGBA = right, up, left, down. Outside a RuleTile slice is a potential
        // neighbour, never empty space. This keeps solid cells free of grid seams.
        public static Color32[] BakeEdges(Color32[] source, int width, IEnumerable<RectInt> cells, int texelsPerPixel = 1)
        {
            var edges = new Color32[source.Length];
            foreach (var cell in cells)
            {
                byte Edge(int x, int y, int dx, int dy)
                {
                    for (int distance = 1; distance <= texelsPerPixel * 2; ++distance)
                    {
                        if (IsTransparentInRect(source, width, cell, x + dx * distance, y + dy * distance, 115, false))
                            return distance <= texelsPerPixel ? (byte)255 : (byte)92;
                    }
                    return 0;
                }

                for (int y = cell.yMin; y < cell.yMax; ++y)
                for (int x = cell.xMin; x < cell.xMax; ++x)
                {
                    int i = y * width + x;
                    if (source[i].a <= 115) continue;
                    edges[i] = new Color32(Edge(x, y, 1, 0), Edge(x, y, 0, 1),
                        Edge(x, y, -1, 0), Edge(x, y, 0, -1));
                }
            }
            return edges;
        }

        [MenuItem("Tools/PayDue/Sunpetall/Bake Terrain Edges")]
        public static void BakeAwalEdges()
        {
            foreach (var spec in AwalTargets)
            {
                if (!spec.IsTileset || !spec.AssetPath.Contains("/tileset_tier1_coral_")) continue;
                var cpu = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                try
                {
                    if (!cpu.LoadImage(File.ReadAllBytes(ToFullPath(spec.AssetPath))))
                        throw new InvalidDataException(spec.AssetPath);
                    SaveEdges(spec.AssetPath, cpu.GetPixels32(), cpu.width, cpu.height,
                        GetSpriteRects(spec.AssetPath, cpu.width, cpu.height));
                }
                finally { UnityEngine.Object.DestroyImmediate(cpu); }
            }
        }

        private static void SaveEdges(string source, Color32[] pixels, int width, int height, List<RectInt> cells)
        {
            EnsureFolderExists(MaskOutputFolder);
            string path = $"{MaskOutputFolder}/{Path.GetFileNameWithoutExtension(source)}_Edge.png";
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
            try
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(source);
                int texelsPerPixel = Mathf.Max(1, Mathf.RoundToInt(importer.spritePixelsPerUnit / 32f));
                texture.SetPixels32(BakeEdges(pixels, width, cells, texelsPerPixel));
                texture.Apply();
                File.WriteAllBytes(ToFullPath(path), texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            ConfigureMaskTextureImporter(path);
            AttachSecondaryTexture(source, "_EdgeTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }

        public static Texture2D GenerateMaskForTexture(string sourceAssetPath, bool isBiolum, bool isTileset, bool useSoftBlurredRim = false)
        {
            string fullSourcePath = ToFullPath(sourceAssetPath);
            if (!File.Exists(fullSourcePath))
            {
                Debug.LogWarning($"[SpriteMaskMapGenerator] File not found: {fullSourcePath}");
                return null;
            }

            byte[] pngBytes = File.ReadAllBytes(fullSourcePath);
            Texture2D cpuSrc = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(cpuSrc, pngBytes, false))
                {
                    Debug.LogError($"[SpriteMaskMapGenerator] Failed to decode PNG: {sourceAssetPath}");
                    return null;
                }

                int width = cpuSrc.width;
                int height = cpuSrc.height;
                Color32[] srcPixels = cpuSrc.GetPixels32();
                Color32[] outPixels = new Color32[width * height];
                for (int i = 0; i < outPixels.Length; i++)
                {
                    outPixels[i] = new Color32(0, 0, 0, 255);
                }

                List<RectInt> rects = GetSpriteRects(sourceAssetPath, width, height);
                for (int r = 0; r < rects.Count; r++)
                {
                    if (useSoftBlurredRim)
                    {
                        ProcessSoftBlurredTilesetRect(srcPixels, outPixels, width, rects[r]);
                    }
                    else
                    {
                        ProcessSpriteRect(srcPixels, outPixels, width, height, rects[r], isBiolum, isTileset);
                    }
                }

                bool coral = sourceAssetPath.EndsWith("/tileset_tier1_coral_32.png") ||
                             sourceAssetPath.EndsWith("/tileset_tier1_coral_slopes_32.png");
                if (coral) SaveEdges(sourceAssetPath, srcPixels, width, height, rects);
                bool flora = sourceAssetPath.Contains("/Environment/Props/spr_prop_");
                if (coral || flora)
                {
                    // Include opaque interior tiles skipped by the directional rim pass.
                    for (int i = 0; i < srcPixels.Length; i++)
                    {
                        Color32 c = srcPixels[i];
                        int green = 0;
                        if (c.a > 115)
                        {
                            if (flora) green = c.b >= 220 && c.g >= 190 && c.b > c.r ? 255 : 0;
                            else if (c.r < 40 && c.g > c.r) green = 255;
                            else if (c.r <= 160) green = Mathf.RoundToInt(Mathf.Clamp01((158f - c.r) / 118f) * 220f);
                        }
                        outPixels[i].g = (byte)green;
                    }
                }

                Texture2D cpuOut = new Texture2D(width, height, TextureFormat.RGBA32, false);
                try
                {
                    cpuOut.SetPixels32(outPixels);
                    cpuOut.Apply(false, false);

                    EnsureFolderExists(MaskOutputFolder);
                    string baseName = Path.GetFileNameWithoutExtension(sourceAssetPath);
                    string maskAssetPath = $"{MaskOutputFolder}/{baseName}_Mask.png";
                    string fullMaskPath = ToFullPath(maskAssetPath);

                    byte[] encoded = ImageConversion.EncodeToPNG(cpuOut);
                    File.WriteAllBytes(fullMaskPath, encoded);

                    AssetDatabase.ImportAsset(maskAssetPath, ImportAssetOptions.ForceUpdate);
                    ConfigureMaskTextureImporter(maskAssetPath, useSoftBlurredRim ? FilterMode.Bilinear : FilterMode.Point);

                    Texture2D importedMask = AssetDatabase.LoadAssetAtPath<Texture2D>(maskAssetPath);
                    if (importedMask == null)
                    {
                        Debug.LogError($"[SpriteMaskMapGenerator] Failed to load imported mask: {maskAssetPath}");
                        return null;
                    }

                    AttachSecondaryTexture(sourceAssetPath, "_MaskTex", importedMask);
                    return importedMask;
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(cpuOut);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(cpuSrc);
            }
        }

        /// <summary>
        /// Generates a smooth, soft-blurred directional rimlight (R) & overhang AO (B) mask
        /// strictly from genuinely exposed transparent pixels inside each tileset cell.
        /// Fully opaque interior/concave tiles receive zero rim (no false horizontal grid lines).
        /// </summary>
        private static void ProcessSoftBlurredTilesetRect(Color32[] src, Color32[] dst, int texWidth, RectInt rect)
        {
            const byte AlphaThreshold = 115;
            const int MaxRadius = 6;

            int rw = rect.width;
            int rh = rect.height;

            bool hasAnyAir = false;
            bool[,] isAir = new bool[rw, rh];
            for (int ry = 0; ry < rh; ry++)
            {
                for (int rx = 0; rx < rw; rx++)
                {
                    bool air = src[(rect.yMin + ry) * texWidth + (rect.xMin + rx)].a <= AlphaThreshold;
                    isAir[rx, ry] = air;
                    if (air) hasAnyAir = true;
                }
            }

            // Opaque interior/concave tile: zero rim & zero underside AO so no grid seams ever appear!
            if (!hasAnyAir)
            {
                return;
            }

            // Sunlight direction (top-right in Unity Y-up space)
            Vector2 lightDir = new Vector2(0.24f, 0.97f).normalized;
            float[,] rimField = new float[rw, rh];
            float[,] aoField = new float[rw, rh];

            for (int ry = 0; ry < rh; ry++)
            {
                for (int rx = 0; rx < rw; rx++)
                {
                    if (isAir[rx, ry]) continue;

                    // Accumulate weighted direction toward nearby exposed air pixels inside THIS rect only
                    // (out-of-bounds = connected tile border = solid, never exposed!)
                    float minDist = MaxRadius + 1f;
                    Vector2 dirSum = Vector2.zero;
                    float weightSum = 0f;

                    int y0 = Mathf.Max(0, ry - MaxRadius);
                    int y1 = Mathf.Min(rh - 1, ry + MaxRadius);
                    int x0 = Mathf.Max(0, rx - MaxRadius);
                    int x1 = Mathf.Min(rw - 1, rx + MaxRadius);

                    for (int ny = y0; ny <= y1; ny++)
                    {
                        int dy = ny - ry;
                        for (int nx = x0; nx <= x1; nx++)
                        {
                            if (!isAir[nx, ny]) continue;
                            int dx = nx - rx;
                            float d2 = dx * dx + dy * dy;
                            if (d2 <= 0f || d2 > MaxRadius * MaxRadius) continue;
                            float d = Mathf.Sqrt(d2);
                            if (d < minDist) minDist = d;
                            float w = 1f / (d2 + 0.35f);
                            dirSum += new Vector2(dx / d, dy / d) * w;
                            weightSum += w;
                        }
                    }

                    if (minDist > MaxRadius || weightSum <= 0.0001f) continue;

                    Vector2 outwardNormal = dirSum.normalized;
                    float falloff = Mathf.Pow(Mathf.Clamp01(1f - (minDist - 1f) / (MaxRadius - 0.5f)), 1.65f);

                    // Top & top-right exposed faces receive soft rim glow (side faces get gentle grazing rim)
                    float topFacing = Mathf.Clamp01((Vector2.Dot(outwardNormal, lightDir) + 0.18f) / 1.18f);
                    rimField[rx, ry] = falloff * Mathf.Pow(topFacing, 1.35f);

                    // Bottom & bottom-left exposed overhangs receive soft AO shading
                    float botFacing = Mathf.Clamp01((Vector2.Dot(outwardNormal, -lightDir) + 0.10f) / 1.10f);
                    aoField[rx, ry] = falloff * Mathf.Pow(botFacing, 1.25f);
                }
            }

            // 2-pass 3x3 Gaussian blur strictly within the cell for silky-smooth, non-hardlight transition
            BlurFieldInPlace(rimField, rw, rh, 2);
            BlurFieldInPlace(aoField, rw, rh, 2);

            for (int ry = 0; ry < rh; ry++)
            {
                for (int rx = 0; rx < rw; rx++)
                {
                    if (isAir[rx, ry]) continue;
                    int idx = (rect.yMin + ry) * texWidth + (rect.xMin + rx);
                    byte rVal = (byte)Mathf.Clamp(Mathf.RoundToInt(rimField[rx, ry] * 215f), 0, 255);
                    byte bVal = (byte)Mathf.Clamp(Mathf.RoundToInt(aoField[rx, ry] * 210f), 0, 255);
                    dst[idx] = new Color32(rVal, 0, bVal, 255);
                }
            }
        }

        private static void BlurFieldInPlace(float[,] field, int w, int h, int passes)
        {
            float[,] tmp = new float[w, h];
            for (int p = 0; p < passes; p++)
            {
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float sum = 0f;
                        float wSum = 0f;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int ny = Mathf.Clamp(y + dy, 0, h - 1);
                            float wy = (dy == 0) ? 2f : 1f;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int nx = Mathf.Clamp(x + dx, 0, w - 1);
                                float k = wy * ((dx == 0) ? 2f : 1f);
                                sum += field[nx, ny] * k;
                                wSum += k;
                            }
                        }
                        tmp[x, y] = sum / wSum;
                    }
                }
                Array.Copy(tmp, field, w * h);
            }
        }

        private static List<RectInt> GetSpriteRects(string sourceAssetPath, int texWidth, int texHeight)
        {
            List<RectInt> rects = new List<RectInt>();
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(sourceAssetPath).OfType<Sprite>().ToArray();
            for (int i = 0; i < sprites.Length; i++)
            {
                Rect r = sprites[i].rect;
                int x = Mathf.Clamp(Mathf.RoundToInt(r.x), 0, texWidth - 1);
                int y = Mathf.Clamp(Mathf.RoundToInt(r.y), 0, texHeight - 1);
                int w = Mathf.Clamp(Mathf.RoundToInt(r.width), 1, texWidth - x);
                int h = Mathf.Clamp(Mathf.RoundToInt(r.height), 1, texHeight - y);
                rects.Add(new RectInt(x, y, w, h));
            }

            if (rects.Count == 0)
            {
                rects.Add(new RectInt(0, 0, texWidth, texHeight));
            }

            return rects;
        }

        private static void ProcessSpriteRect(
            Color32[] src,
            Color32[] dst,
            int texWidth,
            int texHeight,
            RectInt rect,
            bool isBiolum,
            bool isTileset)
        {
            const byte AlphaThreshold = 115;

            int minOpaqueY = rect.yMax;
            int maxOpaqueY = rect.yMin - 1;
            bool hasTransparency = false;

            for (int y = rect.yMin; y < rect.yMax; y++)
            {
                for (int x = rect.xMin; x < rect.xMax; x++)
                {
                    Color32 c = src[y * texWidth + x];
                    if (c.a > AlphaThreshold)
                    {
                        if (y < minOpaqueY) minOpaqueY = y;
                        if (y > maxOpaqueY) maxOpaqueY = y;
                    }
                    else
                    {
                        hasTransparency = true;
                    }
                }
            }

            if (maxOpaqueY < minOpaqueY)
            {
                return;
            }

            if (isTileset && !hasTransparency)
            {
                ProcessOpaqueTilesetCell(src, dst, texWidth, rect);
            }
            else
            {
                int opaqueSpanY = Mathf.Max(1, maxOpaqueY - minOpaqueY);
                for (int y = rect.yMin; y < rect.yMax; y++)
                {
                    for (int x = rect.xMin; x < rect.xMax; x++)
                    {
                        int idx = y * texWidth + x;
                        Color32 c = src[idx];
                        if (c.a <= AlphaThreshold) continue;

                        bool top1Exposed = IsTransparentInRect(src, texWidth, rect, x, y + 1, AlphaThreshold, !isTileset);
                        bool top2Exposed = IsTransparentInRect(src, texWidth, rect, x, y + 2, AlphaThreshold, !isTileset);
                        bool right1Exposed = IsTransparentInRect(src, texWidth, rect, x + 1, y, AlphaThreshold, !isTileset);
                        bool bot1Exposed = IsTransparentInRect(src, texWidth, rect, x, y - 1, AlphaThreshold, !isTileset);
                        bool botLeftExposed = IsTransparentInRect(src, texWidth, rect, x - 1, y - 1, AlphaThreshold, !isTileset);

                        float normY = (float)(y - minOpaqueY) / opaqueSpanY;

                        byte rMask = 0;
                        if (top1Exposed || (right1Exposed && normY >= 0.35f))
                        {
                            rMask = 255;
                        }
                        else if (top2Exposed)
                        {
                            rMask = 115;
                        }

                        byte bMask = 0;
                        if (bot1Exposed || botLeftExposed)
                        {
                            bMask = 255;
                        }
                        else if (!isTileset)
                        {
                            if (normY < 0.25f) bMask = 175;
                            else if (normY < 0.55f) bMask = 90;
                        }

                        dst[idx] = new Color32(rMask, 0, bMask, 255);
                    }
                }
            }

            if (isBiolum)
            {
                for (int y = rect.yMin; y < rect.yMax; y++)
                {
                    for (int x = rect.xMin; x < rect.xMax; x++)
                    {
                        int idx = y * texWidth + x;
                        Color32 c = src[idx];
                        if (c.a <= AlphaThreshold) continue;

                        Color.RGBToHSV(new Color(c.r / 255f, c.g / 255f, c.b / 255f), out _, out float s, out float v);
                        if (v > 0.52f && (s > 0.30f || v > 0.80f))
                        {
                            byte gMask = (byte)Mathf.RoundToInt(Mathf.Clamp01((v - 0.45f) * 1.8f) * 255f);
                            Color32 cur = dst[idx];
                            dst[idx] = new Color32(cur.r, gMask, cur.b, 255);
                        }
                    }
                }
            }
        }

        private static void ProcessOpaqueTilesetCell(Color32[] src, Color32[] dst, int texWidth, RectInt rect)
        {
            int rw = rect.width;
            int rh = rect.height;

            int padX = rw >= 6 ? 2 : 0;
            int padY = rh >= 6 ? 2 : 0;
            float interiorSum = 0f;
            int interiorCount = 0;
            for (int ry = padY; ry < rh - padY; ry++)
            {
                for (int rx = padX; rx < rw - padX; rx++)
                {
                    interiorSum += GetLuminance(src[(rect.yMin + ry) * texWidth + (rect.xMin + rx)]);
                    interiorCount++;
                }
            }
            float meanLum = interiorCount > 0 ? (interiorSum / interiorCount) : 0.4f;

            float topLum = RowMeanLuminance(src, texWidth, rect, rh - 1);
            float top2Lum = rh >= 2 ? RowMeanLuminance(src, texWidth, rect, rh - 2) : topLum;
            float botLum = RowMeanLuminance(src, texWidth, rect, 0);
            float rightLum = ColMeanLuminance(src, texWidth, rect, rw - 1);

            bool topIsDarkOutline = topLum < meanLum * 0.72f;
            bool topIsBrightBevel = (topLum > meanLum * 1.08f) || (top2Lum > meanLum * 1.12f);
            bool hasTopEdge = topIsDarkOutline || topIsBrightBevel;
            bool hasBotEdge = botLum < meanLum * 0.72f;
            bool hasRightEdge = (rightLum < meanLum * 0.72f) || (rightLum > meanLum * 1.08f);

            for (int ry = 0; ry < rh; ry++)
            {
                for (int rx = 0; rx < rw; rx++)
                {
                    int idx = (rect.yMin + ry) * texWidth + (rect.xMin + rx);
                    byte rMask = 0;
                    byte bMask = 0;

                    if (hasTopEdge)
                    {
                        if (topIsDarkOutline)
                        {
                            if (ry == rh - 1) rMask = 140;
                            else if (ry == rh - 2) rMask = 230;
                            else if (ry == rh - 3) rMask = 115;
                        }
                        else
                        {
                            if (ry == rh - 1) rMask = 230;
                            else if (ry == rh - 2) rMask = 125;
                        }
                    }

                    if (hasRightEdge && ry >= Mathf.FloorToInt(rh * 0.4f))
                    {
                        if (rx == rw - 1 || rx == rw - 2)
                        {
                            rMask = (byte)Mathf.Max(rMask, 140);
                        }
                    }

                    if (hasBotEdge)
                    {
                        if (ry == 0) bMask = 255;
                        else if (ry == 1) bMask = 175;
                        else if (ry == 2) bMask = 90;
                    }

                    dst[idx] = new Color32(rMask, 0, bMask, 255);
                }
            }
        }

        private static bool IsTransparentInRect(
            Color32[] src,
            int texWidth,
            RectInt rect,
            int x,
            int y,
            byte alphaThreshold,
            bool outOfBoundsCountsAsExposed)
        {
            if (x < rect.xMin || x >= rect.xMax || y < rect.yMin || y >= rect.yMax)
            {
                return outOfBoundsCountsAsExposed;
            }
            return src[y * texWidth + x].a <= alphaThreshold;
        }

        private static float RowMeanLuminance(Color32[] src, int texWidth, RectInt rect, int localY)
        {
            float sum = 0f;
            int y = rect.yMin + localY;
            for (int rx = 0; rx < rect.width; rx++)
            {
                sum += GetLuminance(src[y * texWidth + (rect.xMin + rx)]);
            }
            return rect.width > 0 ? sum / rect.width : 0f;
        }

        private static float ColMeanLuminance(Color32[] src, int texWidth, RectInt rect, int localX)
        {
            float sum = 0f;
            int x = rect.xMin + localX;
            for (int ry = 0; ry < rect.height; ry++)
            {
                sum += GetLuminance(src[(rect.yMin + ry) * texWidth + x]);
            }
            return rect.height > 0 ? sum / rect.height : 0f;
        }

        private static float GetLuminance(Color32 c)
        {
            return (0.299f * c.r + 0.587f * c.g + 0.114f * c.b) / 255f;
        }

        private static void ConfigureMaskTextureImporter(string maskAssetPath, FilterMode filterMode = FilterMode.Point)
        {
            TextureImporter importer = AssetImporter.GetAtPath(maskAssetPath) as TextureImporter;
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (importer.sRGBTexture) { importer.sRGBTexture = false; dirty = true; }
            if (importer.filterMode != filterMode) { importer.filterMode = filterMode; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.wrapMode != TextureWrapMode.Clamp) { importer.wrapMode = TextureWrapMode.Clamp; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        private static void AttachSecondaryTexture(string sourceAssetPath, string propertyName, Texture2D secondaryTex)
        {
            TextureImporter srcImporter = AssetImporter.GetAtPath(sourceAssetPath) as TextureImporter;
            if (srcImporter == null)
            {
                Debug.LogWarning($"[SpriteMaskMapGenerator] No TextureImporter at {sourceAssetPath}");
                return;
            }

            SerializedObject so = new SerializedObject(srcImporter);
            SerializedProperty secProp = so.FindProperty("m_SpriteSheet.m_SecondaryTextures");
            if (secProp == null || !secProp.isArray)
            {
                Debug.LogWarning($"[SpriteMaskMapGenerator] m_SpriteSheet.m_SecondaryTextures missing on {sourceAssetPath}");
                return;
            }

            int foundIndex = -1;
            for (int i = 0; i < secProp.arraySize; i++)
            {
                SerializedProperty elem = secProp.GetArrayElementAtIndex(i);
                SerializedProperty nameProp = elem.FindPropertyRelative("name");
                if (nameProp != null && nameProp.stringValue == propertyName)
                {
                    foundIndex = i;
                    break;
                }
            }

            bool changed = false;
            if (foundIndex < 0)
            {
                int idx = secProp.arraySize;
                secProp.arraySize = idx + 1;
                SerializedProperty newElem = secProp.GetArrayElementAtIndex(idx);
                newElem.FindPropertyRelative("name").stringValue = propertyName;
                newElem.FindPropertyRelative("texture").objectReferenceValue = secondaryTex;
                changed = true;
            }
            else
            {
                SerializedProperty elem = secProp.GetArrayElementAtIndex(foundIndex);
                SerializedProperty texProp = elem.FindPropertyRelative("texture");
                if (texProp.objectReferenceValue != secondaryTex)
                {
                    texProp.objectReferenceValue = secondaryTex;
                    changed = true;
                }
            }

            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                srcImporter.SaveAndReimport();
            }
        }

        private static void EnsureFolderExists(string assetFolder)
        {
            string fullPath = ToFullPath(assetFolder);
            if (!Directory.Exists(fullPath))
            {
                Directory.CreateDirectory(fullPath);
                AssetDatabase.Refresh();
            }
        }

        private static string ToFullPath(string assetPath)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.Combine(projectRoot ?? string.Empty, assetPath).Replace('\\', '/');
        }
    }
}
