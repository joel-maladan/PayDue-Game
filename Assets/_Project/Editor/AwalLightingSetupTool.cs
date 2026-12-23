using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace PayDue.Editor
{
    /// <summary>
    /// Idempotent one-click setup and verification tool for Scene "Awal" lighting,
    /// Sorting Layers, Mask Maps, Hybrid Shadows, Volumetric God Rays, and Post-Processing.
    /// </summary>
    public static class AwalLightingSetupTool
    {
        private const string ScenePath = "Assets/_Project/Scenes/Awal.unity";
        private const string ShaderName = "PayDue/2D/PixelLitSprite2D";
        private const string VolumeProfilePath = "Assets/_Project/Settings/UnderwaterVolumeProfile.asset";
        private const string ShadowBlobPath = "Assets/_Project/Art/Underwater/spr_px_shadow_blob.png";

        private const string MatBgPath = "Assets/_Project/Materials/Mat_PixelLitBackground.mat";
        private const string MatTerrainPath = "Assets/_Project/Materials/Mat_PixelLitTerrain.mat";
        private const string MatSpritePath = "Assets/_Project/Materials/Mat_PixelLitSprite.mat";
        private const string MatBiolumPath = "Assets/_Project/Materials/Mat_PixelLitBiolum.mat";

        private static readonly string[] RequiredSortingLayers =
        {
            "Default",
            "Background",
            "Terrain",
            "Props",
            "Entities",
            "ForegroundVFX"
        };

        [MenuItem("Tools/PayDue/Apply Full Awal Lighting Setup")]
        public static void RunFullLightingSetup()
        {
            Debug.Log("[AwalLightingSetup] Starting full underwater lighting setup...");

            EnsureSortingLayers();
            int maskCount = SpriteMaskMapGenerator.GenerateAllAwalMaskMaps();

            Material matBg, matTerrain, matSprite, matBiolum;
            CreateOrUpdateMaterials(out matBg, out matTerrain, out matSprite, out matBiolum);

            VolumeProfile volumeProfile = ConfigurePostProcessing();
            Sprite shadowBlobSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ShadowBlobPath);
            if (shadowBlobSprite == null)
            {
                Debug.LogWarning($"[AwalLightingSetup] Shadow blob sprite not found at {ShadowBlobPath}; fallback sprite will be used.");
            }

            UpgradeDivingPrefabs(matSprite, matBiolum, shadowBlobSprite);
            UpgradeAwalScene(matBg, matTerrain, matSprite, matBiolum, volumeProfile, shadowBlobSprite);

            // Polish Sunpetall (Tahap 4) diterapkan terakhir supaya tool ini tidak menimpa balik hasilnya.
            PayDue.AtmosphereEditor.SunpetallLightingPolish.ApplyToScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            bool ok = VerifySetup(maskCount);
            if (!ok)
            {
                throw new InvalidOperationException("[AwalLightingSetup] FAIL: One or more verification checks failed. See errors above.");
            }
        }

        [MenuItem("Tools/PayDue/Verify Awal Lighting Setup")]
        public static void RunVerifyOnly()
        {
            VerifySetup(-1);
        }

        // ─────────────────────── 1. SORTING LAYERS ───────────────────────
        private static void EnsureSortingLayers()
        {
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                throw new InvalidOperationException("[AwalLightingSetup] Could not load ProjectSettings/TagManager.asset");
            }

            SerializedObject so = new SerializedObject(assets[0]);
            SerializedProperty layersProp = so.FindProperty("m_SortingLayers");
            if (layersProp == null || !layersProp.isArray)
            {
                throw new InvalidOperationException("[AwalLightingSetup] TagManager missing m_SortingLayers array");
            }

            Dictionary<string, int> existingIds = new Dictionary<string, int>();
            Dictionary<string, bool> existingLocked = new Dictionary<string, bool>();
            List<string> extraLayers = new List<string>();

            for (int i = 0; i < layersProp.arraySize; i++)
            {
                SerializedProperty elem = layersProp.GetArrayElementAtIndex(i);
                string name = elem.FindPropertyRelative("name").stringValue;
                int uid = elem.FindPropertyRelative("uniqueID").intValue;
                bool locked = elem.FindPropertyRelative("locked").boolValue;
                if (!string.IsNullOrEmpty(name) && !existingIds.ContainsKey(name))
                {
                    if (name == "Default" || uid > 0)
                    {
                        existingIds[name] = uid;
                    }
                    existingLocked[name] = locked;
                    if (Array.IndexOf(RequiredSortingLayers, name) < 0)
                    {
                        extraLayers.Add(name);
                    }
                }
            }

            List<string> finalOrder = new List<string>(RequiredSortingLayers);
            finalOrder.AddRange(extraLayers);

            layersProp.arraySize = finalOrder.Count;
            for (int i = 0; i < finalOrder.Count; i++)
            {
                string layerName = finalOrder[i];
                int uid;
                if (layerName == "Default")
                {
                    uid = 0;
                }
                else if (existingIds.TryGetValue(layerName, out int prevId) && prevId > 0)
                {
                    uid = prevId;
                }
                else
                {
                    uid = ComputeDeterministicLayerId(layerName, existingIds.Values);
                }

                existingIds[layerName] = uid;
                SerializedProperty elem = layersProp.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("name").stringValue = layerName;
                elem.FindPropertyRelative("uniqueID").intValue = uid;
                elem.FindPropertyRelative("locked").boolValue = existingLocked.TryGetValue(layerName, out bool lck) && lck;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
            Debug.Log($"[AwalLightingSetup] Sorting Layers configured: {string.Join(", ", finalOrder)}");
        }

        private static int ComputeDeterministicLayerId(string name, ICollection<int> usedIds)
        {
            unchecked
            {
                int hash = 17;
                for (int i = 0; i < name.Length; i++)
                {
                    hash = hash * 31 + name[i];
                }
                hash &= 0x7FFFFFFF;
                if (hash <= 0) hash = 1001;
                while (hash <= 0 || usedIds.Contains(hash))
                {
                    hash = (hash + 1) & 0x7FFFFFFF;
                    if (hash == 0) hash = 1001;
                }
                return hash;
            }
        }

        // ─────────────────────── 2. MATERIAL PRESETS ─────────────────────
        private static void CreateOrUpdateMaterials(
            out Material matBg,
            out Material matTerrain,
            out Material matSprite,
            out Material matBiolum)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"[AwalLightingSetup] Shader not found: {ShaderName}");
            }

            matBg = CreateOrUpdateMaterial(MatBgPath, shader, m =>
            {
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_LightPixelsPerUnit", 32f);
                m.SetFloat("_LightBands", 6f);
                m.SetFloat("_DitherStrength", 0.28f);
                m.SetFloat("_HighlightBoost", 1.08f);
                m.SetColor("_ShadowColor", new Color(0.06f, 0.14f, 0.17f, 1f));
                m.SetFloat("_ShadowStrength", 0.25f);
                m.SetFloat("_EnableSpriteShading", 0f);
                m.SetColor("_RimColor", new Color(1.0f, 0.96f, 0.88f, 1f));
                m.SetFloat("_RimStrength", 0f);
                m.SetFloat("_RimHDRBoost", 1.0f);
                m.SetFloat("_BottomShadeStrength", 0f);
                m.SetFloat("_FormShadeStrength", 0f);
                m.SetColor("_EmissiveColor", Color.white);
                m.SetFloat("_EmissiveIntensity", 0f);
                m.SetFloat("_CausticsStrength", 0f);
                m.SetFloat("_IsTerrain", 0f);
                m.SetFloat("_FogInfluence", 0.62f);
                m.SetFloat("_OverhangShadeStrength", 0f);
                m.DisableKeyword("_ENABLESPRITESHADING_ON");
            });

            matTerrain = CreateOrUpdateMaterial(MatTerrainPath, shader, m =>
            {
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_LightPixelsPerUnit", 32f);
                m.SetFloat("_LightBands", 5f);
                m.SetFloat("_DitherStrength", 0.24f);
                m.SetFloat("_HighlightBoost", 1.12f);
                m.SetColor("_ShadowColor", new Color(0.07f, 0.16f, 0.20f, 1f));
                m.SetFloat("_ShadowStrength", 0.34f);
                m.SetFloat("_EnableSpriteShading", 1f);
                m.SetColor("_RimColor", new Color(1.0f, 0.96f, 0.86f, 1f));
                m.SetFloat("_RimStrength", 0.28f);
                m.SetFloat("_RimHDRBoost", 1.25f);
                m.SetFloat("_BottomShadeStrength", 0.28f);
                m.SetFloat("_FormShadeStrength", 0f);
                m.SetColor("_EmissiveColor", Color.white);
                m.SetFloat("_EmissiveIntensity", 0f);
                m.SetFloat("_CausticsStrength", 0.42f);
                m.SetFloat("_IsTerrain", 1f);
                m.SetFloat("_FogInfluence", 0.14f);
                m.SetFloat("_OverhangShadeStrength", 0.34f);
                m.DisableKeyword("_ENABLESPRITESHADING_ON");
            });

            matSprite = CreateOrUpdateMaterial(MatSpritePath, shader, m =>
            {
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_LightPixelsPerUnit", 32f);
                m.SetFloat("_LightBands", 5f);
                m.SetFloat("_DitherStrength", 0.22f);
                m.SetFloat("_HighlightBoost", 1.15f);
                m.SetColor("_ShadowColor", new Color(0.08f, 0.16f, 0.20f, 1f));
                m.SetFloat("_ShadowStrength", 0.28f);
                m.SetFloat("_EnableSpriteShading", 1f);
                m.SetColor("_RimColor", new Color(1.0f, 0.96f, 0.88f, 1f));
                m.SetFloat("_RimStrength", 0.36f);
                m.SetFloat("_RimHDRBoost", 1.40f);
                m.SetFloat("_BottomShadeStrength", 0.24f);
                m.SetFloat("_FormShadeStrength", 0.10f);
                m.SetColor("_EmissiveColor", Color.white);
                m.SetFloat("_EmissiveIntensity", 0f);
                m.SetFloat("_CausticsStrength", 0.24f);
                m.SetFloat("_IsTerrain", 0f);
                m.SetFloat("_FogInfluence", 0.08f);
                m.SetFloat("_OverhangShadeStrength", 0f);
                m.DisableKeyword("_ENABLESPRITESHADING_ON");
            });

            matBiolum = CreateOrUpdateMaterial(MatBiolumPath, shader, m =>
            {
                m.SetFloat("_ZWrite", 0f);
                m.SetFloat("_LightPixelsPerUnit", 32f);
                m.SetFloat("_LightBands", 5f);
                m.SetFloat("_DitherStrength", 0.22f);
                m.SetFloat("_HighlightBoost", 1.15f);
                m.SetColor("_ShadowColor", new Color(0.08f, 0.16f, 0.20f, 1f));
                m.SetFloat("_ShadowStrength", 0.28f);
                m.SetFloat("_EnableSpriteShading", 1f);
                m.SetColor("_RimColor", new Color(1.0f, 0.96f, 0.88f, 1f));
                m.SetFloat("_RimStrength", 0.32f);
                m.SetFloat("_RimHDRBoost", 1.35f);
                m.SetFloat("_BottomShadeStrength", 0.24f);
                m.SetFloat("_FormShadeStrength", 0.10f);
                m.SetColor("_EmissiveColor", new Color(1.0f, 0.96f, 1.0f, 1f));
                m.SetFloat("_EmissiveIntensity", 1.65f);
                m.SetFloat("_CausticsStrength", 0.14f);
                m.SetFloat("_IsTerrain", 0f);
                m.SetFloat("_FogInfluence", 0.04f);
                m.SetFloat("_OverhangShadeStrength", 0f);
                m.DisableKeyword("_ENABLESPRITESHADING_ON");
            });

            AssetDatabase.SaveAssets();
        }

        private static Material CreateOrUpdateMaterial(string assetPath, Shader shader, Action<Material> configure)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
            }

            configure(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ─────────────────────── 3. POST-PROCESSING ──────────────────────
        private static VolumeProfile ConfigurePostProcessing()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            Tonemapping tonemapping = GetOrAddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            ColorAdjustments colorAdj = GetOrAddOverride<ColorAdjustments>(profile);
            colorAdj.postExposure.Override(0.06f);
            colorAdj.contrast.Override(14f);
            colorAdj.saturation.Override(10f);
            colorAdj.colorFilter.Override(Color.white);

            SplitToning splitToning = GetOrAddOverride<SplitToning>(profile);
            splitToning.highlights.Override(new Color(1.0f, 0.94f, 0.80f, 1f));
            splitToning.shadows.Override(new Color(0.18f, 0.46f, 0.56f, 1f));
            splitToning.balance.Override(-12f);

            Bloom bloom = GetOrAddOverride<Bloom>(profile);
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.35f);
            bloom.scatter.Override(0.55f);
            bloom.highQualityFiltering.Override(true);
            bloom.tint.Override(Color.white);

            Vignette vignette = GetOrAddOverride<Vignette>(profile);
            vignette.color.Override(new Color(0.020f, 0.086f, 0.106f, 1f));
            vignette.intensity.Override(0.18f);
            vignette.smoothness.Override(0.48f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static T GetOrAddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T comp) || comp == null)
            {
                comp = profile.Add<T>(true);
            }
            if (!EditorUtility.IsPersistent(comp) && string.IsNullOrEmpty(AssetDatabase.GetAssetPath(comp)))
            {
                AssetDatabase.AddObjectToAsset(comp, profile);
            }
            comp.active = true;
            EditorUtility.SetDirty(comp);
            return comp;
        }

        // ─────────────────────── 4. DIVING PREFABS ───────────────────────
        private static void UpgradeDivingPrefabs(Material matSprite, Material matBiolum, Sprite shadowBlobSprite)
        {
            int[] allLightLayers = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities");

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Fish_Badut.prefab",
                matSprite, "Entities",
                addShadow: true, shadowScale: new Vector2(0.75f, 0.30f), shadowHover: 0.55f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: null, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Fish_BadutUngu.prefab",
                matBiolum, "Entities",
                addShadow: true, shadowScale: new Vector2(0.80f, 0.32f), shadowHover: 0.55f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: allLightLayers, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Hazard_UburUbur.prefab",
                matBiolum, "Entities",
                addShadow: true, shadowScale: new Vector2(0.85f, 0.34f), shadowHover: 0.70f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: null, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Hazard_BuluBabi.prefab",
                matSprite, "Props",
                addShadow: false, shadowScale: Vector2.zero, shadowHover: 0f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: null, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Hazard_GerombolanIkan.prefab",
                matSprite, "Entities",
                addShadow: false, shadowScale: Vector2.zero, shadowHover: 0f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: null, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Harpoon.prefab",
                matSprite, "Entities",
                addShadow: false, shadowScale: Vector2.zero, shadowHover: 0f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: null, lightTargetLayers: null, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Prop_OxygenVent.prefab",
                matBiolum, "Props",
                addShadow: false, shadowScale: Vector2.zero, shadowHover: 0f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: "ForegroundVFX", lightTargetLayers: allLightLayers, volumetricVal: -1f,
                addSpriteShadowCaster: false, casterTargetLayers: null);

            ConfigurePrefab(
                "Assets/_Project/Prefabs/Landmark_SubmarineSpot.prefab",
                matBiolum, "Props",
                addShadow: false, shadowScale: Vector2.zero, shadowHover: 0f,
                shadowBlobSprite: shadowBlobSprite, particleLayer: "ForegroundVFX", lightTargetLayers: allLightLayers, volumetricVal: 0.18f,
                addSpriteShadowCaster: true, casterTargetLayers: allLightLayers);
        }

        private static void ConfigurePrefab(
            string prefabPath,
            Material targetMaterial,
            string sortingLayerName,
            bool addShadow,
            Vector2 shadowScale,
            float shadowHover,
            Sprite shadowBlobSprite,
            string particleLayer,
            int[] lightTargetLayers,
            float volumetricVal,
            bool addSpriteShadowCaster,
            int[] casterTargetLayers)
        {
            if (!File.Exists(ToFullPath(prefabPath)))
            {
                Debug.LogWarning($"[AwalLightingSetup] Missing prefab: {prefabPath}");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                int layerId = SortingLayer.NameToID(sortingLayerName);
                SpriteRenderer[] renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    SpriteRenderer sr = renderers[i];
                    if (sr.name.StartsWith("Shadow_", StringComparison.OrdinalIgnoreCase)) continue;
                    sr.sharedMaterial = targetMaterial;
                    sr.sortingLayerID = layerId;
                }

                if (!string.IsNullOrEmpty(particleLayer))
                {
                    int pLayerId = SortingLayer.NameToID(particleLayer);
                    ParticleSystemRenderer[] psrs = root.GetComponentsInChildren<ParticleSystemRenderer>(true);
                    for (int i = 0; i < psrs.Length; i++)
                    {
                        psrs[i].sortingLayerID = pLayerId;
                    }
                }

                if (lightTargetLayers != null)
                {
                    Light2D[] lights = root.GetComponentsInChildren<Light2D>(true);
                    for (int i = 0; i < lights.Length; i++)
                    {
                        SetLightTargetSortingLayers(lights[i], lightTargetLayers);
                        if (volumetricVal >= 0f)
                        {
                            lights[i].volumetricEnabled = true;
                            lights[i].volumeIntensity = volumetricVal;
                        }
                    }
                }

                if (addShadow)
                {
                    AttachOrConfigureDropShadow(root, shadowBlobSprite, shadowScale, shadowHover);
                }

                if (addSpriteShadowCaster && casterTargetLayers != null)
                {
                    ConfigureSpriteShadowCaster(root, casterTargetLayers, 0.06f, 0.25f);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // ─────────────────────── 5. SCENE AWAL SETUP ─────────────────────
        private static void UpgradeAwalScene(
            Material matBg,
            Material matTerrain,
            Material matSprite,
            Material matBiolum,
            VolumeProfile volumeProfile,
            Sprite shadowBlobSprite)
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            if (!scene.IsValid())
            {
                throw new InvalidOperationException($"[AwalLightingSetup] Failed to open scene {ScenePath}");
            }

            int bgLayer = SortingLayer.NameToID("Background");
            int terrainLayer = SortingLayer.NameToID("Terrain");
            int propsLayer = SortingLayer.NameToID("Props");
            int entitiesLayer = SortingLayer.NameToID("Entities");
            int fgVfxLayer = SortingLayer.NameToID("ForegroundVFX");

            // A. Sync any scene prefab instances whose material/layer overrides drifted from updated prefabs
            SyncScenePrefabInstances(scene);

            // B. Background & Caustics & Terrain
            ConfigureSpriteRenderer("BG_OceanDepth", matBg, bgLayer, -50);
            Material matBgRocks = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/AwalRocks.mat")
                ?? AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/Mat_PixelLitBackground_Warp.mat");
            Material matTerrainWarp = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/Mat_PixelLitTerrain_Warp.mat");
            ConfigureTilemapRenderer("Tilemap_BgRocks", matBgRocks != null ? matBgRocks : matBg, bgLayer, -20);
            ConfigureSpriteRenderer("VFX_SurfaceCaustics", matBg, bgLayer, -5);
            ConfigureTilemapRenderer("Tilemap_Terrain", matTerrainWarp != null ? matTerrainWarp : matTerrain, terrainLayer, 0);

            // C. Props (Wreckage, Flora, Chest)
            int[] allLitLayers = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities");
            for (int i = 1; i <= 11; i++)
            {
                GameObject wreck = GameObject.Find($"Wreckage_Iron_{i}");
                if (wreck == null) continue;
                ConfigureSpriteRendererOnGo(wreck, matSprite, propsLayer, -2);
                ConfigureSpriteShadowCaster(wreck, allLitLayers, 0.05f, 0.25f);
            }

            for (int i = 1; i <= 8; i++)
            {
                GameObject flora = GameObject.Find($"Flora_Biolum_{i}");
                if (flora == null) continue;
                ConfigureSpriteRendererOnGo(flora, matBiolum, propsLayer, -1);
                Light2D fl = flora.GetComponent<Light2D>();
                if (fl != null)
                {
                    fl.shadowsEnabled = true;
                    fl.shadowIntensity = 0.45f;
                    fl.shadowSoftness = 0.08f;
                    fl.volumetricEnabled = true;
                    fl.volumeIntensity = 0.14f;
                    SetLightTargetSortingLayers(fl, allLitLayers);
                }
            }

            GameObject chest = GameObject.Find("spr_chest_laut");
            if (chest != null)
            {
                ConfigureSpriteRendererOnGo(chest, matSprite, propsLayer, 0);
                ConfigureSpriteShadowCaster(chest, allLitLayers, 0.05f, 0.25f);
                AttachOrConfigureDropShadow(chest, shadowBlobSprite, new Vector2(1.1f, 0.38f), 0.55f);
                Light2D chestGlow = chest.GetComponentInChildren<Light2D>(true);
                if (chestGlow != null)
                {
                    SetLightTargetSortingLayers(chestGlow, allLitLayers);
                }
            }

            // D. Player (Capsule) & Shadow_Under & HarpoonGunVisual & Bubbles
            GameObject capsule = GameObject.Find("Capsule");
            if (capsule != null)
            {
                Transform visualRoot = capsule.transform.Find("VisualRoot");
                if (visualRoot != null)
                {
                    ConfigureSpriteRendererOnGo(visualRoot.gameObject, matSprite, entitiesLayer, 0);
                }
                Transform gunVisual = capsule.transform.Find("HarpoonGunVisual") ?? (visualRoot != null ? visualRoot.Find("HarpoonGunVisual") : null);
                if (gunVisual == null)
                {
                    GameObject gunGo = GameObject.Find("HarpoonGunVisual");
                    if (gunGo != null) gunVisual = gunGo.transform;
                }
                if (gunVisual != null)
                {
                    ConfigureSpriteRendererOnGo(gunVisual.gameObject, matSprite, entitiesLayer, 1);
                }

                Transform shadowUnder = capsule.transform.Find("Shadow_Under");
                if (shadowUnder != null)
                {
                    SpriteRenderer shadowSr = shadowUnder.GetComponent<SpriteRenderer>();
                    if (shadowSr != null)
                    {
                        shadowSr.sortingLayerID = propsLayer;
                        shadowSr.sortingOrder = -8;
                    }
                }

                AttachOrConfigureDropShadow(capsule, shadowBlobSprite, new Vector2(1.15f, 0.44f), 0.78f);
            }

            // E. Shallow Fish in Scene
            string[] shallowFishNames =
            {
                "Circle", "Circle (1)", "Circle (2)",
                "ikan kecil paydue", "ikan kecil paydue_0", "ikan kecil paydue_0 (1)"
            };
            for (int i = 0; i < shallowFishNames.Length; i++)
            {
                GameObject fish = GameObject.Find(shallowFishNames[i]);
                if (fish == null) continue;
                ConfigureSpriteRendererOnGo(fish, matSprite, entitiesLayer, 0);
                AttachOrConfigureDropShadow(fish, shadowBlobSprite, new Vector2(0.70f, 0.28f), 0.50f);
            }

            // F. FishSchoolSpawner Material
            FishSchoolSpawner spawner = UnityEngine.Object.FindAnyObjectByType<FishSchoolSpawner>();
            if (spawner != null)
            {
                SerializedObject spawnerSo = new SerializedObject(spawner);
                SerializedProperty fishMatProp = spawnerSo.FindProperty("fishSpriteMaterial");
                if (fishMatProp != null)
                {
                    fishMatProp.objectReferenceValue = matSprite;
                    spawnerSo.ApplyModifiedPropertiesWithoutUndo();
                }
                EditorUtility.SetDirty(spawner);
            }

            // G. Foreground VFX
            ConfigureParticleSorting("VFX_AcepBubbles", fgVfxLayer);
            ConfigureParticleSorting("VFX_UnderwaterPlankton", fgVfxLayer);

            // H. Terrain ShadowCaster2D (ShapeProvider -> CompositeCollider2D)
            ConfigureTerrainShadowCaster();

            // I. Light2D Rig & Volumetric God Rays & Rim Lights
            ConfigureLightsAndAtmosphere(volumeProfile);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
            {
                throw new InvalidOperationException($"[AwalLightingSetup] Failed to save scene {ScenePath}");
            }
        }

        private static void SyncScenePrefabInstances(Scene scene)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int r = 0; r < roots.Length; r++)
            {
                SpriteRenderer[] srs = roots[r].GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < srs.Length; i++)
                {
                    SpriteRenderer sr = srs[i];
                    if (!PrefabUtility.IsPartOfPrefabInstance(sr)) continue;
                    SpriteRenderer srcSr = PrefabUtility.GetCorrespondingObjectFromSource(sr);
                    if (srcSr == null) continue;

                    SerializedObject srSo = new SerializedObject(sr);
                    SerializedProperty matArrProp = srSo.FindProperty("m_Materials");
                    if (matArrProp != null && matArrProp.prefabOverride)
                    {
                        PrefabUtility.RevertPropertyOverride(matArrProp, InteractionMode.AutomatedAction);
                    }
                    SerializedProperty slProp = srSo.FindProperty("m_SortingLayerID");
                    if (slProp != null && slProp.prefabOverride)
                    {
                        PrefabUtility.RevertPropertyOverride(slProp, InteractionMode.AutomatedAction);
                    }
                }
            }
        }

        private static void ConfigureTerrainShadowCaster()
        {
            GameObject terrainGo = GameObject.Find("Tilemap_Terrain");
            if (terrainGo == null)
            {
                throw new InvalidOperationException("[AwalLightingSetup] Tilemap_Terrain not found in Awal.unity");
            }

            CompositeCollider2D compCol = terrainGo.GetComponent<CompositeCollider2D>();
            if (compCol == null)
            {
                throw new InvalidOperationException("[AwalLightingSetup] CompositeCollider2D missing on Tilemap_Terrain");
            }

            ShadowCaster2D sc = terrainGo.GetComponent<ShadowCaster2D>();
            if (sc == null)
            {
                sc = terrainGo.AddComponent<ShadowCaster2D>();
            }

            SerializedObject so = new SerializedObject(sc);
            so.FindProperty("m_ShadowCastingSource").intValue = 2; // ShapeProvider
            so.FindProperty("m_ShadowShape2DComponent").objectReferenceValue = compCol;
            so.FindProperty("m_CastingOption").intValue = (int)ShadowCaster2D.ShadowCastingOptions.CastAndSelfShadow;
            so.FindProperty("m_CastsShadows").boolValue = true;
            so.FindProperty("m_SelfShadows").boolValue = true;

            SerializedProperty providerProp = so.FindProperty("m_ShadowShape2DProvider");
            if (providerProp != null && providerProp.managedReferenceValue == null)
            {
                Type providerType = typeof(ShadowCaster2D).Assembly.GetType("UnityEngine.Rendering.Universal.ShadowShape2DProvider_Collider2D");
                if (providerType != null)
                {
                    providerProp.managedReferenceValue = Activator.CreateInstance(providerType);
                }
            }

            SerializedProperty trimProp = so.FindProperty("m_ShadowMesh.m_TrimEdge");
            if (trimProp != null)
            {
                trimProp.floatValue = 0.14f;
            }

            // Cast shadows onto Default, Background, Terrain, Props, Entities (exclude ForegroundVFX)
            int[] castTargets = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities");
            SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
            layersProp.arraySize = castTargets.Length;
            for (int i = 0; i < castTargets.Length; i++)
            {
                layersProp.GetArrayElementAtIndex(i).intValue = castTargets[i];
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(sc);
        }

        private static void ConfigureSpriteShadowCaster(
            GameObject go,
            int[] targetLayers,
            float trimEdge = 0.04f,
            float alphaCutoff = 0.25f)
        {
            if (go == null) return;
            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) return;

            ShadowCaster2D sc = go.GetComponent<ShadowCaster2D>();
            if (sc == null)
            {
                sc = go.AddComponent<ShadowCaster2D>();
            }

            SerializedObject so = new SerializedObject(sc);
            so.FindProperty("m_ShadowCastingSource").intValue = 2; // ShapeProvider
            so.FindProperty("m_ShadowShape2DComponent").objectReferenceValue = sr;
            so.FindProperty("m_CastingOption").intValue = (int)ShadowCaster2D.ShadowCastingOptions.CastShadow;
            so.FindProperty("m_CastsShadows").boolValue = true;
            so.FindProperty("m_SelfShadows").boolValue = false;

            SerializedProperty cutoffProp = so.FindProperty("m_AlphaCutoff");
            if (cutoffProp != null) cutoffProp.floatValue = alphaCutoff;

            SerializedProperty providerProp = so.FindProperty("m_ShadowShape2DProvider");
            if (providerProp != null && providerProp.managedReferenceValue == null)
            {
                Type providerType = typeof(ShadowCaster2D).Assembly.GetType("UnityEngine.Rendering.Universal.ShadowShape2DProvider_SpriteRenderer");
                if (providerType != null)
                {
                    providerProp.managedReferenceValue = Activator.CreateInstance(providerType);
                }
            }

            SerializedProperty trimProp = so.FindProperty("m_ShadowMesh.m_TrimEdge");
            if (trimProp != null)
            {
                trimProp.floatValue = trimEdge;
            }

            if (targetLayers != null)
            {
                SerializedProperty layersProp = so.FindProperty("m_ApplyToSortingLayers");
                layersProp.arraySize = targetLayers.Length;
                for (int i = 0; i < targetLayers.Length; i++)
                {
                    layersProp.GetArrayElementAtIndex(i).intValue = targetLayers[i];
                }
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(sc);
        }

        private static void ConfigureLightsAndAtmosphere(VolumeProfile volumeProfile)
        {
            int[] allLayers = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities", "ForegroundVFX");
            int[] allLitLayers = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities");
            int[] rimLayers = ResolveSortingLayerIds("Terrain", "Props", "Entities");

            GameObject atmosphereGo = GameObject.Find("UnderwaterAtmosphere");
            GameObject capsuleGo = GameObject.Find("Capsule");
            Camera mainCam = Camera.main ?? UnityEngine.Object.FindAnyObjectByType<Camera>();
            Vector3 camPos = mainCam != null ? mainCam.transform.position : new Vector3(-0.02f, 0.15f, -10f);

            const float sunAngleDeg = 12f;
            Quaternion overheadAim = Quaternion.Euler(0f, 0f, 180f - sunAngleDeg);
            float tanSun = Mathf.Tan(sunAngleDeg * Mathf.Deg2Rad);
            float keyHeightAboveCam = 13.5f;
            Vector3 keyPos = new Vector3(camPos.x + keyHeightAboveCam * tanSun, camPos.y + keyHeightAboveCam, 0f);

            // 1. Global Ocean Light (Ambient Shadow-Fill)
            GameObject globalLightGo = GameObject.Find("Light_GlobalOcean");
            if (globalLightGo != null && globalLightGo.TryGetComponent(out Light2D globalLight))
            {
                globalLight.intensity = 0.34f;
                globalLight.color = new Color(0.92f, 1f, 0.98f, 1f);
                SetLightTargetSortingLayers(globalLight, allLayers);
            }

            // 2. Key Overhead Sunlight Spotlight (Light_OverheadSunSpot)
            Light2D overheadKeySpot = null;
            if (atmosphereGo != null)
            {
                Transform existingKey = atmosphereGo.transform.Find("Light_OverheadSunSpot");
                GameObject keyGo = existingKey != null ? existingKey.gameObject : new GameObject("Light_OverheadSunSpot");
                if (existingKey == null)
                {
                    keyGo.transform.SetParent(atmosphereGo.transform, false);
                }
                keyGo.transform.position = keyPos;
                keyGo.transform.rotation = overheadAim;

                overheadKeySpot = keyGo.GetComponent<Light2D>() ?? keyGo.AddComponent<Light2D>();
                overheadKeySpot.lightType = Light2D.LightType.Point;
                overheadKeySpot.blendStyleIndex = 0;
                overheadKeySpot.pointLightInnerRadius = 18.5f;
                overheadKeySpot.pointLightOuterRadius = 32.0f;
                overheadKeySpot.pointLightInnerAngle = 72f;
                overheadKeySpot.pointLightOuterAngle = 104f;
                overheadKeySpot.falloffIntensity = 0.45f;
                overheadKeySpot.color = new Color(1.00f, 0.97f, 0.89f, 1f);
                overheadKeySpot.intensity = 1.08f;
                overheadKeySpot.shadowsEnabled = true;
                overheadKeySpot.shadowIntensity = 0.82f;
                overheadKeySpot.shadowSoftness = 0.08f;
                overheadKeySpot.volumetricEnabled = false;
                SetLightTargetSortingLayers(overheadKeySpot, allLitLayers);
                EditorUtility.SetDirty(overheadKeySpot);
            }

            // 3. Camera-Following Volumetric God-Ray Spotlights (Light_GodRay_1..3)
            float[] godRayOffsetsX = { -6.5f, 1.2f, 8.8f };
            float godRayHeight = 9.5f;
            float godRaySlantX = godRayHeight * tanSun;
            Light2D[] godRays = new Light2D[3];
            for (int i = 1; i <= 3; i++)
            {
                GameObject rayGo = GameObject.Find($"Light_GodRay_{i}");
                if (rayGo == null || !rayGo.TryGetComponent(out Light2D rayLight)) continue;

                rayGo.transform.position = new Vector3(camPos.x + godRayOffsetsX[i - 1] + godRaySlantX, camPos.y + godRayHeight, 0f);
                rayGo.transform.rotation = overheadAim;

                rayLight.lightType = Light2D.LightType.Point;
                rayLight.blendStyleIndex = 0;
                rayLight.pointLightInnerRadius = 10.5f;
                rayLight.pointLightOuterRadius = 25.0f;
                rayLight.pointLightInnerAngle = (i == 2) ? 14f : 11f;
                rayLight.pointLightOuterAngle = (i == 2) ? 28f : 23f;
                rayLight.falloffIntensity = 0.55f;
                rayLight.color = new Color(1.00f, 0.96f, 0.85f, 1f);
                rayLight.intensity = (i == 2) ? 0.62f : 0.48f;
                rayLight.volumetricEnabled = true;
                rayLight.volumeIntensity = (i == 2) ? 0.34f : 0.28f;
                rayLight.shadowsEnabled = true;
                rayLight.shadowIntensity = 0.72f;
                rayLight.shadowSoftness = 0.08f;
                rayLight.volumetricShadowsEnabled = true;
                rayLight.shadowVolumeIntensity = 0.88f;
                SetLightTargetSortingLayers(rayLight, allLitLayers);

                EditorUtility.SetDirty(rayLight);
                godRays[i - 1] = rayLight;
            }

            // 4. Camera-Following Mask-Filtered Sun Rim Spotlight (Light_SunRim_Top -> BlendStyle 3 Additive with Mask)
            Light2D sunRimLight = null;
            if (atmosphereGo != null)
            {
                Transform existingSunRim = atmosphereGo.transform.Find("Light_SunRim_Top");
                GameObject sunRimGo = existingSunRim != null ? existingSunRim.gameObject : new GameObject("Light_SunRim_Top");
                if (existingSunRim == null)
                {
                    sunRimGo.transform.SetParent(atmosphereGo.transform, false);
                }
                sunRimGo.transform.position = keyPos;
                sunRimGo.transform.rotation = overheadAim;

                sunRimLight = sunRimGo.GetComponent<Light2D>() ?? sunRimGo.AddComponent<Light2D>();
                sunRimLight.lightType = Light2D.LightType.Point;
                sunRimLight.blendStyleIndex = 3; // Additive with Mask (Channel R)
                sunRimLight.pointLightInnerRadius = 18.0f;
                sunRimLight.pointLightOuterRadius = 32.0f;
                sunRimLight.pointLightInnerAngle = 74f;
                sunRimLight.pointLightOuterAngle = 108f;
                sunRimLight.falloffIntensity = 0.45f;
                sunRimLight.color = new Color(1.0f, 0.95f, 0.82f, 1.0f);
                sunRimLight.intensity = 0.85f;
                sunRimLight.shadowsEnabled = true;
                sunRimLight.shadowIntensity = 0.88f;
                sunRimLight.shadowSoftness = 0.06f;
                sunRimLight.volumetricEnabled = false;
                SetLightTargetSortingLayers(sunRimLight, rimLayers);
                EditorUtility.SetDirty(sunRimLight);
            }

            // 5. Diver Flashlight + Diver Rim Light
            GameObject acepDivGo = GameObject.Find("Light_AcepDiver");
            if (acepDivGo != null && acepDivGo.TryGetComponent(out Light2D diverLight))
            {
                diverLight.blendStyleIndex = 0;
                diverLight.shadowsEnabled = true;
                diverLight.shadowIntensity = 0.55f;
                diverLight.shadowSoftness = 0.06f;
                SetLightTargetSortingLayers(diverLight, allLitLayers);
                EditorUtility.SetDirty(diverLight);
            }

            Light2D diverRimLight = null;
            if (capsuleGo != null)
            {
                Transform existingAcepRim = capsuleGo.transform.Find("Light_AcepRim");
                GameObject acepRimGo = existingAcepRim != null ? existingAcepRim.gameObject : new GameObject("Light_AcepRim");
                if (existingAcepRim == null)
                {
                    acepRimGo.transform.SetParent(capsuleGo.transform, false);
                }
                acepRimGo.transform.localPosition = new Vector3(0f, 0.15f, 0f);
                acepRimGo.transform.localRotation = Quaternion.identity;

                diverRimLight = acepRimGo.GetComponent<Light2D>() ?? acepRimGo.AddComponent<Light2D>();
                diverRimLight.lightType = Light2D.LightType.Point;
                diverRimLight.blendStyleIndex = 3; // Additive with Mask (Channel R)
                diverRimLight.intensity = 0.06f;
                diverRimLight.pointLightInnerRadius = 0.6f;
                diverRimLight.pointLightOuterRadius = 5.5f;
                diverRimLight.falloffIntensity = 0.55f;
                diverRimLight.color = new Color(1.0f, 0.92f, 0.74f, 1.0f);
                diverRimLight.shadowsEnabled = true;
                diverRimLight.shadowIntensity = 0.65f;
                diverRimLight.shadowSoftness = 0.06f;
                diverRimLight.volumetricEnabled = false;
                SetLightTargetSortingLayers(diverRimLight, rimLayers);
                EditorUtility.SetDirty(diverRimLight);
            }

            // 6. Post-Processing Global Volume & Main Camera Verification
            GameObject volGo = GameObject.Find("GlobalVolume_Underwater");
            Volume vol = volGo != null ? volGo.GetComponent<Volume>() : UnityEngine.Object.FindAnyObjectByType<Volume>();
            if (vol != null)
            {
                vol.enabled = true;
                vol.isGlobal = true;
                vol.sharedProfile = volumeProfile;
                EditorUtility.SetDirty(vol);
            }

            if (mainCam != null && mainCam.TryGetComponent(out UniversalAdditionalCameraData camData))
            {
                camData.renderPostProcessing = true;
                if (vol != null)
                {
                    camData.volumeLayerMask |= (1 << vol.gameObject.layer);
                }
                EditorUtility.SetDirty(camData);
            }

            // 7. Wire DepthAtmosphereController & CameraFollowOverheadLights
            if (atmosphereGo != null && atmosphereGo.TryGetComponent(out DepthAtmosphereController dac))
            {
                SerializedObject dacSo = new SerializedObject(dac);
                if (sunRimLight != null) dacSo.FindProperty("sunRimTopLight").objectReferenceValue = sunRimLight;
                if (diverRimLight != null) dacSo.FindProperty("diverRimLight").objectReferenceValue = diverRimLight;
                if (vol != null) dacSo.FindProperty("globalVolume").objectReferenceValue = vol;
                if (mainCam != null) dacSo.FindProperty("targetCamera").objectReferenceValue = mainCam;

                dacSo.FindProperty("shallowGlobalIntensity").floatValue = 0.34f;
                dacSo.FindProperty("twilightGlobalIntensity").floatValue = 0.20f;
                dacSo.FindProperty("deepGlobalIntensity").floatValue = 0.08f;

                SerializedProperty raysProp = dacSo.FindProperty("godRayLights");
                if (raysProp != null && raysProp.isArray)
                {
                    raysProp.arraySize = godRays.Length;
                    for (int i = 0; i < godRays.Length; i++)
                    {
                        raysProp.GetArrayElementAtIndex(i).objectReferenceValue = godRays[i];
                    }
                }

                dacSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(dac);
            }

            if (atmosphereGo != null)
            {
                CameraFollowOverheadLights followLights = atmosphereGo.GetComponent<CameraFollowOverheadLights>()
                    ?? atmosphereGo.AddComponent<CameraFollowOverheadLights>();
                SerializedObject flSo = new SerializedObject(followLights);
                if (mainCam != null) flSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
                if (overheadKeySpot != null) flSo.FindProperty("overheadKeySpot").objectReferenceValue = overheadKeySpot;
                if (sunRimLight != null) flSo.FindProperty("sunRimSpot").objectReferenceValue = sunRimLight;
                flSo.FindProperty("sunAngleDegrees").floatValue = sunAngleDeg;

                SerializedProperty spotRaysProp = flSo.FindProperty("godRaySpots");
                if (spotRaysProp != null && spotRaysProp.isArray)
                {
                    spotRaysProp.arraySize = godRays.Length;
                    for (int i = 0; i < godRays.Length; i++)
                    {
                        spotRaysProp.GetArrayElementAtIndex(i).objectReferenceValue = godRays[i];
                    }
                }

                flSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(followLights);
            }
        }

        // ─────────────────────── VERIFICATION ────────────────────────────
        private static bool VerifySetup(int expectedMasks)
        {
            bool allGood = true;

            // 1. Sorting Layers
            foreach (string req in RequiredSortingLayers)
            {
                bool exists = SortingLayer.layers.Any(l => l.name == req);
                if (!exists)
                {
                    Debug.LogError($"[AwalLightingSetup] FAIL: Missing Sorting Layer '{req}'");
                    allGood = false;
                }
            }

            // 2. Shader compilation check
            Shader shader = Shader.Find(ShaderName);
            if (shader == null || ShaderUtil.ShaderHasError(shader))
            {
                Debug.LogError($"[AwalLightingSetup] FAIL: Shader '{ShaderName}' missing or has compilation errors.");
                allGood = false;
            }

            // 3. Materials
            foreach (string matPath in new[] { MatBgPath, MatTerrainPath, MatSpritePath, MatBiolumPath })
            {
                Material m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (m == null || m.shader != shader)
                {
                    Debug.LogError($"[AwalLightingSetup] FAIL: Material invalid at '{matPath}'");
                    allGood = false;
                }
            }

            // 4. Mask textures
            string[] maskFiles = Directory.Exists(ToFullPath(SpriteMaskMapGenerator.MaskOutputFolder))
                ? Directory.GetFiles(ToFullPath(SpriteMaskMapGenerator.MaskOutputFolder), "*_Mask.png")
                : Array.Empty<string>();
            if (maskFiles.Length < 15 || (expectedMasks > 0 && maskFiles.Length < expectedMasks))
            {
                Debug.LogError($"[AwalLightingSetup] FAIL: Expected >=15 mask files, found {maskFiles.Length}");
                allGood = false;
            }

            // Verify sample secondary texture link
            TextureImporter acepImporter = AssetImporter.GetAtPath("Assets/_Project/Art/spr_player_acep_dive_sheet.png") as TextureImporter;
            bool hasAcepMask = false;
            if (acepImporter != null)
            {
                SerializedObject impSo = new SerializedObject(acepImporter);
                SerializedProperty secProp = impSo.FindProperty("m_SpriteSheet.m_SecondaryTextures");
                for (int i = 0; i < secProp.arraySize; i++)
                {
                    SerializedProperty el = secProp.GetArrayElementAtIndex(i);
                    if (el.FindPropertyRelative("name").stringValue == "_MaskTex" &&
                        el.FindPropertyRelative("texture").objectReferenceValue != null)
                    {
                        hasAcepMask = true;
                    }
                }
            }
            if (!hasAcepMask)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: spr_player_acep_dive_sheet.png missing _MaskTex Secondary Texture.");
                allGood = false;
            }

            // 5. VolumeProfile & Sub-Assets Persistence
            UnityEngine.Object[] volAssets = AssetDatabase.LoadAllAssetsAtPath(VolumeProfilePath);
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null || volAssets == null || volAssets.Length < 6 ||
                !profile.Has<Tonemapping>() || !profile.Has<ColorAdjustments>() ||
                !profile.Has<SplitToning>() || !profile.Has<Bloom>() || !profile.Has<Vignette>())
            {
                Debug.LogError($"[AwalLightingSetup] FAIL: UnderwaterVolumeProfile sub-assets incomplete (total={volAssets?.Length ?? 0}).");
                allGood = false;
            }

            // 6. Active Scene Checks
            Scene activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.path != ScenePath)
            {
                activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            GameObject terrainGo = GameObject.Find("Tilemap_Terrain");
            ShadowCaster2D sc = terrainGo != null ? terrainGo.GetComponent<ShadowCaster2D>() : null;
            int terrainLayerId = SortingLayer.NameToID("Terrain");
            if (sc == null || sc.castingOption != ShadowCaster2D.ShadowCastingOptions.CastAndSelfShadow)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: Tilemap_Terrain missing ShadowCaster2D with CastAndSelfShadow mode.");
                allGood = false;
            }
            else
            {
                SerializedObject scSo = new SerializedObject(sc);
                SerializedProperty scLayersProp = scSo.FindProperty("m_ApplyToSortingLayers");
                bool targetsTerrain = false;
                if (scLayersProp != null && scLayersProp.isArray)
                {
                    for (int i = 0; i < scLayersProp.arraySize; i++)
                    {
                        if (scLayersProp.GetArrayElementAtIndex(i).intValue == terrainLayerId)
                        {
                            targetsTerrain = true;
                            break;
                        }
                    }
                }
                if (scSo.FindProperty("m_ShadowCastingSource").intValue != 2 ||
                    scSo.FindProperty("m_ShadowShape2DComponent").objectReferenceValue == null ||
                    scSo.FindProperty("m_ShadowShape2DProvider").managedReferenceValue == null ||
                    !targetsTerrain)
                {
                    Debug.LogError("[AwalLightingSetup] FAIL: ShadowCaster2D ShapeProvider, CompositeCollider2D, or Terrain target layer invalid.");
                    allGood = false;
                }
            }

            GameObject keySpotGo = GameObject.Find("Light_OverheadSunSpot");
            if (keySpotGo == null || !keySpotGo.TryGetComponent(out Light2D keySpotL) ||
                keySpotL.lightType != Light2D.LightType.Point || !keySpotL.shadowsEnabled || keySpotL.shadowIntensity < 0.75f)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: Light_OverheadSunSpot missing, wrong lightType, or weak shadows.");
                allGood = false;
            }

            // Setelah polish Sunpetall, god ray Light2D sengaja dimatikan (diganti GodRayField dekoratif).
            bool sunpetallPolish = PayDue.AtmosphereEditor.SunpetallLightingPolish.IsPolishApplied();
            for (int i = 1; i <= 3 && !sunpetallPolish; i++)
            {
                GameObject rayGo = GameObject.Find($"Light_GodRay_{i}");
                if (rayGo == null || !rayGo.TryGetComponent(out Light2D rayL) ||
                    rayL.lightType != Light2D.LightType.Point || !rayL.volumetricEnabled || !rayL.volumetricShadowsEnabled)
                {
                    Debug.LogError($"[AwalLightingSetup] FAIL: Light_GodRay_{i} must be volumetric shadow-casting Point spotlight.");
                    allGood = false;
                }
            }

            GameObject sunRimGo = GameObject.Find("Light_SunRim_Top");
            GameObject acepRimGo = GameObject.Find("Light_AcepRim");
            if (sunRimGo == null || !sunRimGo.TryGetComponent(out Light2D srL) || srL.blendStyleIndex != 3 || srL.lightType != Light2D.LightType.Point ||
                acepRimGo == null || !acepRimGo.TryGetComponent(out Light2D arL) || arL.blendStyleIndex != 3)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: Light_SunRim_Top or Light_AcepRim missing or wrong blendStyleIndex/lightType.");
                allGood = false;
            }

            CameraFollowOverheadLights followLights = UnityEngine.Object.FindAnyObjectByType<CameraFollowOverheadLights>();
            if (followLights == null)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: CameraFollowOverheadLights missing on UnderwaterAtmosphere.");
                allGood = false;
            }
            else
            {
                SerializedObject flSo = new SerializedObject(followLights);
                if (flSo.FindProperty("overheadKeySpot").objectReferenceValue == null ||
                    flSo.FindProperty("sunRimSpot").objectReferenceValue == null ||
                    flSo.FindProperty("godRaySpots").arraySize < 3)
                {
                    Debug.LogError("[AwalLightingSetup] FAIL: CameraFollowOverheadLights missing light references.");
                    allGood = false;
                }
            }

            ShadowCaster2D[] allCasters = UnityEngine.Object.FindObjectsByType<ShadowCaster2D>(FindObjectsSortMode.None);
            if (allCasters.Length < 9)
            {
                Debug.LogError($"[AwalLightingSetup] FAIL: Expected >=9 ShadowCaster2D components in scene (Terrain + props), found {allCasters.Length}.");
                allGood = false;
            }

            DynamicDropShadow2D[] dropShadows = UnityEngine.Object.FindObjectsByType<DynamicDropShadow2D>(FindObjectsSortMode.None);
            if (dropShadows.Length < 4)
            {
                Debug.LogError($"[AwalLightingSetup] FAIL: Expected >=4 DynamicDropShadow2D instances in scene, found {dropShadows.Length}.");
                allGood = false;
            }

            Camera cam = Camera.main;
            if (cam == null || !cam.TryGetComponent(out UniversalAdditionalCameraData cd) || !cd.renderPostProcessing)
            {
                Debug.LogError("[AwalLightingSetup] FAIL: Main Camera missing UniversalAdditionalCameraData or renderPostProcessing=false.");
                allGood = false;
            }

            if (allGood)
            {
                Debug.Log($"[AwalLightingSetup] VERIFY PASSED | SortingLayers={SortingLayer.layers.Length} | MaskMaps={maskFiles.Length} | VolumeSubAssets={volAssets.Length} | ShadowCasters={allCasters.Length} | DropShadowsInScene={dropShadows.Length} | OverheadSpotlights=OK | CastAndSelfShadow=OK | PostProcessing=OK");
            }
            return allGood;
        }

        // ─────────────────────── HELPERS ─────────────────────────────────
        private static void ConfigureSpriteRenderer(string goName, Material mat, int sortingLayerId, int sortingOrder)
        {
            GameObject go = GameObject.Find(goName);
            if (go != null)
            {
                ConfigureSpriteRendererOnGo(go, mat, sortingLayerId, sortingOrder);
            }
        }

        private static void ConfigureSpriteRendererOnGo(GameObject go, Material mat, int sortingLayerId, int sortingOrder)
        {
            if (go.TryGetComponent(out SpriteRenderer sr))
            {
                sr.sharedMaterial = mat;
                sr.sortingLayerID = sortingLayerId;
                sr.sortingOrder = sortingOrder;
                EditorUtility.SetDirty(sr);
            }
        }

        private static void ConfigureTilemapRenderer(string goName, Material mat, int sortingLayerId, int sortingOrder)
        {
            GameObject go = GameObject.Find(goName);
            if (go != null && go.TryGetComponent(out TilemapRenderer tr))
            {
                tr.sharedMaterial = mat;
                tr.sortingLayerID = sortingLayerId;
                tr.sortingOrder = sortingOrder;
                EditorUtility.SetDirty(tr);
            }
        }

        private static void ConfigureParticleSorting(string goName, int sortingLayerId)
        {
            GameObject go = GameObject.Find(goName);
            if (go != null && go.TryGetComponent(out ParticleSystemRenderer psr))
            {
                psr.sortingLayerID = sortingLayerId;
                EditorUtility.SetDirty(psr);
            }
        }

        private static void AttachOrConfigureDropShadow(
            GameObject target,
            Sprite shadowBlobSprite,
            Vector2 baseScale,
            float hoverOffset)
        {
            DynamicDropShadow2D dds = target.GetComponent<DynamicDropShadow2D>() ?? target.AddComponent<DynamicDropShadow2D>();
            SerializedObject so = new SerializedObject(dds);
            if (shadowBlobSprite != null)
            {
                so.FindProperty("shadowSprite").objectReferenceValue = shadowBlobSprite;
            }
            so.FindProperty("baseScale").vector2Value = baseScale;
            so.FindProperty("bodyHoverOffset").floatValue = hoverOffset;
            so.FindProperty("shadowSortingLayer").stringValue = "Props";
            so.FindProperty("shadowSortingOrder").intValue = -8;
            so.FindProperty("pixelsPerUnit").floatValue = 32f;
            so.FindProperty("snapToPixelGrid").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(dds);
        }

        private static void SetLightTargetSortingLayers(Light2D light, int[] layerIds)
        {
            if (light == null || layerIds == null) return;
            SerializedObject so = new SerializedObject(light);
            SerializedProperty prop = so.FindProperty("m_ApplyToSortingLayers");
            if (prop != null && prop.isArray)
            {
                prop.arraySize = layerIds.Length;
                for (int i = 0; i < layerIds.Length; i++)
                {
                    prop.GetArrayElementAtIndex(i).intValue = layerIds[i];
                }
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(light);
            }
        }

        private static int[] ResolveSortingLayerIds(params string[] names)
        {
            List<int> ids = new List<int>(names.Length);
            for (int i = 0; i < names.Length; i++)
            {
                if (SortingLayer.layers.Any(l => l.name == names[i]))
                {
                    ids.Add(SortingLayer.NameToID(names[i]));
                }
            }
            return ids.ToArray();
        }

        private static string ToFullPath(string assetPath)
        {
            string projectRoot = Path.GetDirectoryName(Application.dataPath);
            return Path.Combine(projectRoot ?? string.Empty, assetPath).Replace('\\', '/');
        }
    }
}
