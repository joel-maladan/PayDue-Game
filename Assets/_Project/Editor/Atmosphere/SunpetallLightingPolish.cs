using System.Collections.Generic;
using System.IO;
using PayDue.Atmosphere;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PayDue.AtmosphereEditor
{
    /// <summary>
    /// Tahap 4 polish Sunpetall Bay (Awal.unity): satu sumber kebenaran untuk setelan lighting baru.
    /// Dipanggil otomatis di akhir "Tools/PayDue/Apply Full Awal Lighting Setup" supaya tool lama
    /// tidak menimpa balik hasil polish, dan bisa dijalankan sendiri lewat menu.
    /// </summary>
    public static class SunpetallLightingPolish
    {
        private const string ArtDir = "Assets/_Project/Art/Atmosphere";
        private const string MatDir = "Assets/_Project/Materials/Atmosphere";
        private const string SettingsDir = "Assets/_Project/Settings/Atmosphere";
        private const string RaySpritePath = ArtDir + "/spr_godray_quad.png";
        private const string RayMaterialPath = MatDir + "/Mat_GodRay.mat";
        private const string SourceProfilePath = "Assets/_Project/Settings/UnderwaterVolumeProfile.asset";
        private const string PolishProfilePath = SettingsDir + "/UnderwaterVolumeProfile_Sunpetall.asset";
        private const string Renderer2DPath = "Assets/Settings/Renderer2D.asset";

        // Lampu yang tetap memberi bayangan (keputusan: hanya senter Acep + sun spot).
        private static readonly HashSet<string> ShadowCastingLights = new HashSet<string> { "Light_AcepDiver", "Light_OverheadSunSpot" };

        private static readonly Color AmbientLightGreen = new Color(0.80f, 1.00f, 0.90f, 1f);

        [MenuItem("Tools/PayDue/Sunpetall/Apply Lighting Polish (Awal)")]
        public static void ApplyFromMenu()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (scene.name != "Awal")
            {
                Debug.LogWarning("[SunpetallPolish] Buka scene Awal dulu.");
                return;
            }
            ApplyToScene(scene, true);
        }

        /// <summary>True bila scene sudah memakai rig polish (dipakai verifikasi tool lama).</summary>
        public static bool IsPolishApplied()
        {
            return Object.FindAnyObjectByType<GodRayField>(FindObjectsInactive.Include) != null;
        }

        public static void ApplyToScene(Scene scene, bool save)
        {
            EnsureFolder(ArtDir);
            EnsureFolder(MatDir);
            EnsureFolder(SettingsDir);

            Sprite raySprite = EnsureRaySprite();
            Material rayMat = EnsureRayMaterial();

            // 1. God ray Light2D lama dimatikan, diganti sprite dekoratif.
            for (int i = 1; i <= 3; i++) SetActive(scene, $"Light_GodRay_{i}", false);
            EnsureGodRayField(scene, raySprite, rayMat);

            // 2. Strip sprite caustics lama dimatikan (caustics baru di shader).
            SetActive(scene, "VFX_SurfaceCaustics", false);

            // 3. Bayangan & bentuk lampu.
            ConfigureLights(scene);

            // 4. Nilai rig cahaya yang ada.
            ConfigureOverheadLights();
            ConfigureDepthAtmosphere();

            // 5. Post-processing (profil duplikat) & Light RT scale.
            ConfigureVolume(scene);
            ConfigureRenderer2D();

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (save) EditorSceneManager.SaveScene(scene);
            Debug.Log("[SunpetallPolish] Lighting polish diterapkan ke Awal.");
        }

        // ───────────────────────── Aset ─────────────────────────

        private static Sprite EnsureRaySprite()
        {
            if (!File.Exists(RaySpritePath))
            {
                var tex = new Texture2D(8, 8, TextureFormat.RGBA32, false);
                var px = new Color32[64];
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(px);
                File.WriteAllBytes(RaySpritePath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(RaySpritePath, ImportAssetOptions.ForceUpdate);
            }

            var importer = (TextureImporter)AssetImporter.GetAtPath(RaySpritePath);
            bool dirty = importer.textureType != TextureImporterType.Sprite
                || importer.spritePixelsPerUnit != 8f
                || importer.filterMode != FilterMode.Point;
            if (dirty)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 8f;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteAlignment = (int)SpriteAlignment.TopCenter;
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(RaySpritePath);
        }

        private static Material EnsureRayMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(RayMaterialPath);
            if (mat == null)
            {
                mat = new Material(Shader.Find("PayDue/2D/GodRay"));
                mat.SetColor("_Color", new Color(0.62f, 0.95f, 0.82f, 1f));
                mat.SetFloat("_Intensity", 0.35f);
                mat.SetFloat("_Steps", 0f);          // halus (tanpa tingkat)
                mat.SetFloat("_EdgeSoftness", 1f);
                AssetDatabase.CreateAsset(mat, RayMaterialPath);
            }
            return mat;
        }

        private static void EnsureGodRayField(Scene scene, Sprite sprite, Material mat)
        {
            GameObject root = FindInScene(scene, "ParallaxBackground");
            if (root == null)
            {
                root = new GameObject("ParallaxBackground");
                SceneManager.MoveGameObjectToScene(root, scene);
            }

            Transform existing = root.transform.Find("GodRays");
            GameObject go = existing != null ? existing.gameObject : new GameObject("GodRays");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.layer = 0;

            var field = go.GetComponent<GodRayField>();
            if (field == null) field = go.AddComponent<GodRayField>();
            var so = new SerializedObject(field);
            so.FindProperty("wrapSpan").floatValue = 88;
            so.FindProperty("rayCount").intValue = 14;
            so.FindProperty("raySprite").objectReferenceValue = sprite;
            so.FindProperty("rayMaterial").objectReferenceValue = mat;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────── Lampu ─────────────────────────

        private static void ConfigureLights(Scene scene)
        {
            foreach (GameObject rootGo in scene.GetRootGameObjects())
            {
                foreach (Light2D l in rootGo.GetComponentsInChildren<Light2D>(true))
                {
                    if (l.lightType == Light2D.LightType.Global) continue;

                    // Lampu milik ikan gameplay tidak disentuh (aturan: jangan ubah ikan gameplay).
                    if (l.GetComponentInParent<FishNPC>(true) != null) continue;

                    bool keep = ShadowCastingLights.Contains(l.name);
                    if (l.shadowsEnabled != keep)
                    {
                        Undo.RecordObject(l, "Sunpetall shadows");
                        l.shadowsEnabled = keep;
                        EditorUtility.SetDirty(l);
                    }
                }
            }

            // Sun spot & SunRim: ditinggikan (rig) jadi radius & sudut disesuaikan supaya layar
            // berada di zona intensitas penuh dan bayangan hampir sejajar.
            foreach (string name in new[] { "Light_OverheadSunSpot", "Light_SunRim_Top" })
            {
                GameObject go = FindInScene(scene, name);
                if (go == null || !go.TryGetComponent(out Light2D l)) continue;
                Undo.RecordObject(l, "Sunpetall sun light");
                l.pointLightInnerRadius = 52f;
                l.pointLightOuterRadius = 66f;
                l.pointLightInnerAngle = 30f;
                l.pointLightOuterAngle = 44f;
                l.falloffIntensity = 0.6f;
                l.color = AmbientLightGreen;
                EditorUtility.SetDirty(l);
            }
        }

        private static void ConfigureOverheadLights()
        {
            var follow = Object.FindAnyObjectByType<CameraFollowOverheadLights>(FindObjectsInactive.Include);
            if (follow == null) return;

            var so = new SerializedObject(follow);
            so.FindProperty("keyHeightAboveCam").floatValue = 45f;
            so.FindProperty("shallowKeyColor").colorValue = new Color(0.82f, 1.00f, 0.90f, 1f);
            so.FindProperty("twilightKeyColor").colorValue = new Color(0.45f, 0.88f, 0.85f, 1f);
            so.FindProperty("deepKeyColor").colorValue = new Color(0.16f, 0.42f, 0.55f, 1f);
            so.FindProperty("lightPixelSnapPPU").floatValue = 32f;
            // God ray Light2D lama sudah mati; pastikan tidak ada pulse/sway bila dinyalakan lagi.
            so.FindProperty("rayPulseAmount").floatValue = 0f;
            so.FindProperty("raySwayDegrees").floatValue = 0f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void ConfigureDepthAtmosphere()
        {
            var dac = Object.FindAnyObjectByType<DepthAtmosphereController>(FindObjectsInactive.Include);
            if (dac == null) return;

            var so = new SerializedObject(dac);
            so.FindProperty("useDepthCurves").boolValue = true;
            so.FindProperty("useSoftCaustics").boolValue = true;
            so.FindProperty("shallowRimColor").colorValue = AmbientLightGreen;
            so.FindProperty("shallowCausticsColor").colorValue = new Color(0.80f, 1.00f, 0.90f, 1f);
            so.FindProperty("shallowCausticsStrength").floatValue = 0.6f;
            so.FindProperty("twilightCausticsStrength").floatValue = 0.12f;
            so.FindProperty("deepCausticsStrength").floatValue = 0f;
            so.FindProperty("causticsSpeed").floatValue = 0.5f;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ───────────────────────── Post-processing ─────────────────────────

        private static void ConfigureVolume(Scene scene)
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(PolishProfilePath) == null)
                AssetDatabase.CopyAsset(SourceProfilePath, PolishProfilePath);

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PolishProfilePath);
            if (profile == null) return;

            if (profile.TryGet(out SplitToning split))
            {
                split.highlights.Override(new Color(0.86f, 1.00f, 0.90f, 1f));
                split.shadows.Override(new Color(0.16f, 0.44f, 0.50f, 1f));
            }
            if (profile.TryGet(out Vignette vignette))
            {
                vignette.intensity.Override(0.14f);
            }
            EditorUtility.SetDirty(profile);

            GameObject volGo = FindInScene(scene, "GlobalVolume_Underwater");
            if (volGo != null && volGo.TryGetComponent(out Volume vol))
            {
                Undo.RecordObject(vol, "Sunpetall volume");
                vol.sharedProfile = profile;
                EditorUtility.SetDirty(vol);
            }
        }

        private static void ConfigureRenderer2D()
        {
            var data = AssetDatabase.LoadAssetAtPath<ScriptableObject>(Renderer2DPath);
            if (data == null) return;
            var so = new SerializedObject(data);
            SerializedProperty scale = so.FindProperty("m_LightRenderTextureScale");
            if (scale != null && !Mathf.Approximately(scale.floatValue, 1f))
            {
                scale.floatValue = 1f;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(data);
            }
        }

        // ───────────────────────── Helpers ─────────────────────────

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static void SetActive(Scene scene, string name, bool active)
        {
            GameObject go = FindInScene(scene, name);
            if (go == null || go.activeSelf == active) return;
            Undo.RecordObject(go, "Sunpetall toggle");
            go.SetActive(active);
            EditorUtility.SetDirty(go);
        }

        private static GameObject FindInScene(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == name) return root;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t.gameObject;
            }
            return null;
        }
    }
}
