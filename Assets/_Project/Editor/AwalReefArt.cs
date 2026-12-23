using PayDue.Atmosphere;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue.EditorTools
{
    public static class AwalReefArt
    {
        private const string ScenePath = "Assets/_Project/Scenes/Awal.unity";

        [MenuItem("Tools/PayDue/Apply Crisp 4-Layer Cave Parallax")]
        public static void ApplyCrispCaveParallax()
        {
            CleanupUnusedPngs();
            UpdateMaterials();
            DisableBlurRendererFeature();
            SetupTilemapParallaxInAwal();
            AssetDatabase.SaveAssets();
        }

        private static void CleanupUnusedPngs()
        {
            foreach (string name in new[] { "AwalFar", "AwalMid", "AwalNear" })
            {
                string path = $"Assets/_Project/Art/Environment/{name}.png";
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                    AssetDatabase.DeleteAsset(path);
            }
        }

        private static void UpdateMaterials()
        {
            var litTemplate = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Mat_PixelLitBackground.mat");
            var litWarpTemplate = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/Mat_PixelLitBackground_Warp.mat");
            if (litTemplate == null)
            {
                Debug.LogError("[AwalReefArt] Missing Mat_PixelLitBackground.mat!");
                return;
            }

            // All 4 cave parallax layers use the full 2D-lit PixelLitSprite2D shader so Light2D
            // (GlobalOcean, OverheadSunSpot, DiverFlashlight, BiolumFlora, OxygenVent) illuminates them properly,
            // with progressive _Color + _FogInfluence fading farther caves smoothly into the water.
            ConfigureLitBackgroundMaterial("Assets/_Project/Materials/Atmosphere/AwalRocks.mat",
                litWarpTemplate != null ? litWarpTemplate : litTemplate,
                new Color(0.78f, 0.88f, 0.90f, 1f), 0.24f, enableWarp: true);
            ConfigureLitBackgroundMaterial("Assets/_Project/Materials/Atmosphere/AwalNear.mat",
                litTemplate,
                new Color(1.15f, 1.38f, 1.35f, 1f), 0.46f, enableWarp: false);
            ConfigureLitBackgroundMaterial("Assets/_Project/Materials/Atmosphere/AwalMid.mat",
                litTemplate,
                new Color(1.55f, 1.95f, 1.90f, 1f), 0.68f, enableWarp: false);
            ConfigureLitBackgroundMaterial("Assets/_Project/Materials/Atmosphere/AwalFar.mat",
                litTemplate,
                new Color(2.05f, 2.65f, 2.55f, 1f), 0.86f, enableWarp: false);
        }

        private static void ConfigureLitBackgroundMaterial(string path, Material template, Color colorTint, float fogInfluence, bool enableWarp)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) return;
            mat.shader = template.shader;
            mat.CopyPropertiesFromMaterial(template);
            mat.SetColor("_Color", colorTint);
            mat.SetFloat("_FogInfluence", fogInfluence);
            if (enableWarp)
            {
                mat.EnableKeyword("_UNDERWATER_WARP");
                mat.SetFloat("_UnderwaterWarp", 1f);
            }
            else
            {
                mat.DisableKeyword("_UNDERWATER_WARP");
                mat.SetFloat("_UnderwaterWarp", 0f);
            }
            EditorUtility.SetDirty(mat);
        }

        private static void DisableBlurRendererFeature()
        {
            const string rendererPath = "Assets/Settings/Renderer2D.asset";
            var rendererAsset = AssetDatabase.LoadMainAssetAtPath(rendererPath);
            if (rendererAsset)
            {
                using var so = new SerializedObject(rendererAsset);
                var mask = so.FindProperty("m_LayerMask");
                if (mask != null) mask.intValue = -1; // Render all layers directly, crisp pixel art.
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rendererAsset);
            }

            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(rendererPath))
            {
                if (sub != null && sub.GetType().Name == "AwalDepthFeature")
                {
                    using var fso = new SerializedObject(sub);
                    var active = fso.FindProperty("m_Active");
                    if (active != null) active.boolValue = false;
                    fso.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(sub);
                }
            }
        }

        private static void SetupTilemapParallaxInAwal()
        {
            var active = EditorSceneManager.GetActiveScene();
            bool alreadyOpen = active.IsValid() && active.path == ScenePath;
            var scene = alreadyOpen ? active : EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            try
            {
                OceanMapGenerator generator = null;
                Tilemap bgRocks = null;
                var matBgOcean = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Mat_PixelLitBackground.mat");

                foreach (var root in scene.GetRootGameObjects())
                {
                    if (generator == null)
                        generator = root.GetComponentInChildren<OceanMapGenerator>(true);

                    foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                    {
                        switch (tr.name)
                        {
                            case "Awal depth composite":
                            case "Reef_Far":
                            case "Reef_Mid":
                            case "Reef_Near":
                                tr.gameObject.SetActive(false);
                                break;
                            case "BG_OceanDepth":
                                tr.gameObject.layer = 0;
                                var oceanSr = tr.GetComponent<SpriteRenderer>();
                                if (oceanSr != null && matBgOcean != null)
                                    oceanSr.sharedMaterial = matBgOcean;
                                break;
                            case "GodRays":
                            case "Fish_Far":
                            case "Fish_Mid":
                                tr.gameObject.layer = 0;
                                break;
                            case "Tilemap_BgRocks":
                                bgRocks = tr.GetComponent<Tilemap>();
                                break;
                        }
                    }
                }

                if (bgRocks == null || generator == null)
                {
                    Debug.LogError("[AwalReefArt] Could not find Tilemap_BgRocks or OceanMapGenerator in Awal.unity.");
                    return;
                }

                Transform gridParent = bgRocks.transform.parent;

                var matRocks = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/AwalRocks.mat");
                var matNear = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/AwalNear.mat");
                var matMid = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/AwalMid.mat");
                var matFar = AssetDatabase.LoadAssetAtPath<Material>("Assets/_Project/Materials/Atmosphere/AwalFar.mat");

                ConfigureTilemapLayer(bgRocks.gameObject, 0, -20, matRocks, 0.72f, 1.00f);
                var bgNear = EnsureParallaxTilemap(gridParent, "Tilemap_BgRocks_Near", 0, -31, matNear, 0.50f, 0.45f);
                var bgMid = EnsureParallaxTilemap(gridParent, "Tilemap_BgRocks_Mid", 0, -38, matMid, 0.30f, 0.26f);
                var bgFar = EnsureParallaxTilemap(gridParent, "Tilemap_BgRocks_Far", 0, -45, matFar, 0.14f, 0.12f);

                using (var so = new SerializedObject(generator))
                {
                    so.FindProperty("bgNearTilemap").objectReferenceValue = bgNear;
                    so.FindProperty("bgMidTilemap").objectReferenceValue = bgMid;
                    so.FindProperty("bgFarTilemap").objectReferenceValue = bgFar;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                generator.GenerateMap(1042);

                EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);
                Debug.Log("[AwalReefArt] Applied lit crisp 4-layer Tilemap cave parallax in Awal.unity.");
            }
            finally
            {
                if (!alreadyOpen)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static Tilemap EnsureParallaxTilemap(
            Transform gridParent,
            string name,
            int layer,
            int sortingOrder,
            Material mat,
            float factorX,
            float factorY)
        {
            Transform existing = gridParent.Find(name);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
                go.SetActive(true);
            }
            else
            {
                go = new GameObject(name);
                go.transform.SetParent(gridParent, false);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                go.transform.localScale = Vector3.one;
                go.AddComponent<Tilemap>();
                go.AddComponent<TilemapRenderer>();
                go.AddComponent<ParallaxLayer>();
            }

            ConfigureTilemapLayer(go, layer, sortingOrder, mat, factorX, factorY);
            return go.GetComponent<Tilemap>();
        }

        private static void ConfigureTilemapLayer(
            GameObject go,
            int layer,
            int sortingOrder,
            Material mat,
            float factorX,
            float factorY)
        {
            go.layer = layer;
            go.transform.localPosition = Vector3.zero;
            go.transform.localScale = Vector3.one;

            // Force fully opaque Tilemap tint so nearer cave walls cleanly occlude farther layers (no ghosting).
            var tm = go.GetComponent<Tilemap>();
            if (tm != null)
                tm.color = Color.white;

            var tr = go.GetComponent<TilemapRenderer>();
            if (tr != null)
            {
                tr.sortingLayerName = "Background";
                tr.sortingOrder = sortingOrder;
                if (mat != null) tr.sharedMaterial = mat;
            }

            var pl = go.GetComponent<ParallaxLayer>();
            if (pl == null) pl = go.AddComponent<ParallaxLayer>();
            using var so = new SerializedObject(pl);
            so.FindProperty("factorX").floatValue = factorX;
            so.FindProperty("factorY").floatValue = factorY;
            so.FindProperty("referenceMode").enumValueIndex = (int)ParallaxLayer.ReferenceMode.ManualPoint;
            so.FindProperty("manualReferencePoint").vector2Value = Vector2.zero;
            so.FindProperty("autoPixelsPerUnit").boolValue = true;
            so.FindProperty("pixelsPerUnit").floatValue = 32f;
            so.FindProperty("wrapWidth").floatValue = 0f;
            so.FindProperty("createWrapCopies").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
