using System.Linq;
using PayDue.Atmosphere;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PayDue.Editor
{
    /// <summary>
    /// Pencahayaan pagi planet asing di OutsideShop (tahap 3):
    /// langit + laut shader prosedural (parallax), greybox diwarnai pink & lit, Light2D matahari/pantulan,
    /// Volume pasca-proses, debu berkilau, dan OutsideShopAtmosphere. Aman dijalankan berulang.
    /// Angka tata letak (dunia x -15..15, toko x -10, dermaga kanan) diambil dari OutsideShopLayout;
    /// kamera, trigger, dan batas jalan dipasang oleh OutsideShopAreaSetupTool (yang juga memanggil tool ini).
    /// </summary>
    public static class OutsideShopLightingSetupTool
    {
        private const string MatFolder = "Assets/_Project/Materials/Hub";
        private const string SourceProfile = "Assets/_Project/Settings/Atmosphere/LapakMorningVolumeProfile.asset";
        private const string ProfilePath = "Assets/_Project/Settings/Atmosphere/OutsideShopAlienMorningVolumeProfile.asset";
        private const float PPU = 32f;

        // Layout (world unit) — sumbernya OutsideShopLayout (dipakai juga oleh tool area/kamera).
        private static Rect SkyRect => OutsideShopLayout.SkyRect;
        private static Rect SeaBackRect => OutsideShopLayout.SeaBackRect;
        private static Rect GroundRect => OutsideShopLayout.GroundRect;
        private static Rect SeaFrontRect => OutsideShopLayout.SeaFrontRect;
        private static Rect DockRect => OutsideShopLayout.DockRect;
        private static float[] DockPostX => OutsideShopLayout.DockPostX;
        private static Vector2 SunWorld => OutsideShopLayout.SunWorld;
        private static Vector2 PlanetWorld => OutsideShopLayout.PlanetWorld;

        // Palet
        private static readonly Color SandPink = Hex(0xFAC4BF);
        private static readonly Color ShopMauve = Hex(0xB48DA3);
        private static readonly Color DockPlum = Hex(0x8A5C6E);
        private static readonly Color DockPostPlum = Hex(0x6A4356);
        private static readonly Color AmbientLavender = Hex(0xF2E4F0);
        private const float AmbientIntensity = 1.0f;
        private static readonly Color SunPeach = Hex(0xFFC6B4);
        private static readonly Color SeaBounce = Hex(0x7FD8CD);
        private static readonly Color HorizonLavender = Hex(0xE9C6E6);

        [MenuItem("Tools/PayDue/Hub/Setup OutsideShop Lighting (Pagi Planet Asing)")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[OutsideShopLighting] Hentikan Play Mode dulu: tool ini mengubah dan menyimpan scene.");
                return;
            }
            var scene = EditorSceneManager.GetActiveScene();
            if (scene.name != "OutsideShop")
            {
                Debug.LogError("[OutsideShopLighting] Buka scene OutsideShop dulu.");
                return;
            }
            EnsureFolder(MatFolder);

            Sprite square = FindSquareSprite();
            if (square == null) { Debug.LogError("[OutsideShopLighting] Sprite 'Square' greybox tidak ditemukan."); return; }

            // ── material
            Material skyMat = LoadOrCreateMat("Mat_Hub_Sky", "PayDue/Hub/AlienSky");
            skyMat.SetVector("_SizePx", new Vector4(SkyRect.width * PPU, SkyRect.height * PPU, 0, 0));
            skyMat.SetVector("_SunPx", new Vector4(Mathf.Round((SunWorld.x - SkyRect.xMin) * PPU), Mathf.Round((SunWorld.y - SkyRect.yMin) * PPU), 0, 0));
            skyMat.SetVector("_PlanetPx", new Vector4(Mathf.Round((PlanetWorld.x - SkyRect.xMin) * PPU), Mathf.Round((PlanetWorld.y - SkyRect.yMin) * PPU), 0, 0));

            // Laut belakang: laut lepas tanpa pantai, dipecah jadi pita parallax. Tiap pita punya material sendiri
            // berisi offset-nya dari horizon supaya pola baris ombak menyambung di posisi acuan.
            var strips = OutsideShopLayout.SeaStrips;
            float seaTotalPx = (OutsideShopLayout.HorizonY - SeaBackRect.yMin) * PPU;
            var stripMats = new Material[strips.Length];
            for (int i = 0; i < strips.Length; i++)
            {
                string matName = i == 0 ? "Mat_Hub_SeaBackdrop" : "Mat_Hub_SeaBackdrop_" + strips[i].Name.Replace("Laut_", "");
                Material m = LoadOrCreateMat(matName, "PayDue/Hub/AlienSea");
                m.SetVector("_SizePx", new Vector4(SeaBackRect.width * PPU, (strips[i].TopY - strips[i].BottomY) * PPU, 0, 0));
                m.SetFloat("_Foreground", 0f);
                m.SetFloat("_Overlay", 0f);
                m.SetFloat("_OpenSea", 1f);
                m.SetVector("_StripPx", new Vector4((OutsideShopLayout.HorizonY - strips[i].TopY) * PPU, seaTotalPx, 0, 0));
                m.SetFloat("_TealZone", 0.32f);
                m.SetFloat("_BreakZone", 0.78f);
                stripMats[i] = m;
            }

            Material seaFrontMat = LoadOrCreateMat("Mat_Hub_SeaFront", "PayDue/Hub/AlienSea");
            SetFrontSea(seaFrontMat, false);
            Material seaGlassMat = LoadOrCreateMat("Mat_Hub_SeaFrontKaca", "PayDue/Hub/AlienSea");
            SetFrontSea(seaGlassMat, true);

            Material greyboxMat = LoadOrCreateMat("Mat_Hub_GreyboxLit", "PayDue/2D/PixelLitSprite2D");
            SetLitCommon(greyboxMat);
            greyboxMat.SetFloat("_EnableSpriteShading", 0f);

            Material acepMat = LoadOrCreateMat("Mat_Hub_AcepLit", "PayDue/2D/PixelLitSprite2D");
            SetLitCommon(acepMat);
            acepMat.SetFloat("_EnableSpriteShading", 1f);
            acepMat.SetColor("_RimColor", Color.white);
            acepMat.SetFloat("_RimStrength", 0.5f);
            acepMat.SetFloat("_RimHDRBoost", 1.5f);
            acepMat.SetFloat("_BottomShadeStrength", 0.12f);
            acepMat.SetFloat("_FormShadeStrength", 0.06f);

            Material dustMat = LoadOrCreateMat("Mat_Hub_Dust", "Universal Render Pipeline/2D/Sprite-Unlit-Default");
            dustMat.mainTexture = square.texture;

            AssetDatabase.SaveAssets();

            // ── langit & laut belakang (parallax)
            SpriteRenderer sky = EnsureQuad("Langit", null, square, skyMat, SkyRect, "Background", 0);
            EnsureParallax(sky.gameObject, 0.03f, 0f);
            var seaRenderers = new System.Collections.Generic.List<SpriteRenderer>();
            for (int i = 0; i < strips.Length; i++)
            {
                var r = new Rect(SeaBackRect.xMin, strips[i].BottomY, SeaBackRect.width, strips[i].TopY - strips[i].BottomY);
                SpriteRenderer strip = EnsureQuad(strips[i].Name, null, square, stripMats[i], r, "Background", strips[i].Order);
                EnsureParallax(strip.gameObject, strips[i].FactorX, 0f);
                seaRenderers.Add(strip);
            }

            // ── greybox
            GameObject ground = FindRoot("Tanah_Pasir") ?? FindRoot("Square");
            if (ground != null)
            {
                ground.name = "Tanah_Pasir";
                SpriteRenderer sr = ground.GetComponent<SpriteRenderer>();
                ApplyRect(ground.transform, GroundRect);
                StyleGreybox(sr, greyboxMat, SandPink, "Terrain", 0);
            }

            GameObject shop = FindRoot("toko");
            if (shop != null) StyleGreybox(shop.GetComponent<SpriteRenderer>(), greyboxMat, ShopMauve, "Terrain", 2);

            GameObject seaFrontGo = FindRoot("Laut_Depan") ?? FindRoot("Square (1)");
            SpriteRenderer seaFront;
            if (seaFrontGo != null)
            {
                seaFrontGo.name = "Laut_Depan";
                seaFront = seaFrontGo.GetComponent<SpriteRenderer>();
                ApplyRect(seaFrontGo.transform, SeaFrontRect);
                seaFront.sprite = square;
                seaFront.sharedMaterial = seaFrontMat;
                seaFront.color = Color.white;
                seaFront.sortingLayerName = "Terrain";
                seaFront.sortingOrder = 5;
            }
            else
            {
                seaFront = EnsureQuad("Laut_Depan", null, square, seaFrontMat, SeaFrontRect, "Terrain", 5);
            }
            seaRenderers.Add(seaFront);

            // Air kaca: air yang sama di depan tiang (Props/2, tiang Props/0), semi-transparan bertingkat kedalaman.
            SpriteRenderer seaGlass = EnsureQuad("Laut_Depan_Kaca", null, square, seaGlassMat, SeaFrontRect, "Props", 2);
            seaRenderers.Add(seaGlass);

            GameObject dock = FindRoot("Dermaga") ?? new GameObject("Dermaga");
            dock.transform.position = Vector3.zero;
            SpriteRenderer plank = EnsureQuad("Papan", dock.transform, square, greyboxMat, DockRect, "Props", 1);
            plank.color = DockPlum;
            for (int i = 0; i < DockPostX.Length; i++)
            {
                float postH = DockRect.yMin - OutsideShopLayout.DockPostBottomY;
                float hw = OutsideShopLayout.DockPostHalfWidth;
                var r = new Rect(DockPostX[i] - hw, OutsideShopLayout.DockPostBottomY, hw * 2f, postH);
                SpriteRenderer post = EnsureQuad("Tiang_" + i, dock.transform, square, greyboxMat, r, "Props", 0);
                post.color = DockPostPlum;
            }

            // ── Acep
            GameObject player = FindRoot("PLAYER");
            if (player != null)
            {
                foreach (SpriteRenderer sr in player.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (!sr.enabled && sr.sprite == null) continue;
                    sr.sharedMaterial = acepMat;
                    sr.sortingLayerName = "Entities";
                }
            }

            // ── cahaya
            int[] allLayers = SortingLayer.layers.Select(l => l.id).ToArray();
            Light2D global = FindRoot("Global Light 2D")?.GetComponent<Light2D>();
            if (global != null)
            {
                global.color = AmbientLavender;
                global.intensity = AmbientIntensity;
                SetLightLayers(global, allLayers);
            }

            Light2D sun = EnsurePointLight("Light2D_Matahari", SunPeach, 0.6f, 3f, 24f, 0.55f, allLayers);
            sun.transform.position = new Vector3(SunWorld.x + 2.5f, SunWorld.y - 1.5f, 0f);
            Light2D bounce = EnsurePointLight("Light2D_PantulanLaut", SeaBounce, 0.3f, 1f, 7.5f, 0.7f, allLayers);
            bounce.transform.position = new Vector3(OutsideShopLayout.SeaBounceLight.x, OutsideShopLayout.SeaBounceLight.y, 0f);

            // ── Volume
            VolumeProfile profile = EnsureProfile();
            GameObject volGo = FindRoot("Volume_PagiAlien") ?? new GameObject("Volume_PagiAlien");
            Volume vol = volGo.GetComponent<Volume>();
            if (vol == null) vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 1f;
            vol.sharedProfile = profile;

            Camera cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = HorizonLavender;
                cam.allowHDR = true;
                var acd = cam.GetComponent<UniversalAdditionalCameraData>();
                if (acd != null) acd.renderPostProcessing = true;
                EnsureDust(cam.transform, dustMat);
            }

            // ── pengatur suasana
            GameObject atmoGo = FindRoot("Atmosfer_OutsideShop") ?? new GameObject("Atmosfer_OutsideShop");
            var atmo = atmoGo.GetComponent<OutsideShopAtmosphere>();
            if (atmo == null) atmo = atmoGo.AddComponent<OutsideShopAtmosphere>();
            var so = new SerializedObject(atmo);
            so.FindProperty("sky").objectReferenceValue = sky;
            SerializedProperty seas = so.FindProperty("seas");
            seas.arraySize = seaRenderers.Count;
            for (int i = 0; i < seaRenderers.Count; i++) seas.GetArrayElementAtIndex(i).objectReferenceValue = seaRenderers[i];
            so.FindProperty("sunLight").objectReferenceValue = sun;
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[OutsideShopLighting] Pagi planet asing terpasang: langit, laut, greybox lit, Light2D, Volume, debu.");
        }

        // ───────────────────────── helpers ─────────────────────────
        private static void SetFrontSea(Material m, bool glass)
        {
            m.SetVector("_SizePx", new Vector4(SeaFrontRect.width * PPU, SeaFrontRect.height * PPU, 0, 0));
            m.SetFloat("_Foreground", 1f);
            m.SetFloat("_OpenSea", 0f);
            m.SetFloat("_SurfaceWavePx", 2f);
            m.SetFloat("_CrestPx", 2f);
            m.SetColor("_Teal", new Color(0.36f, 0.73f, 0.76f));
            m.SetColor("_TealLight", new Color(0.55f, 0.84f, 0.85f));
            m.SetColor("_TealDeep", new Color(0.15f, 0.49f, 0.57f));
            m.SetVector("_GlintWidthPx", new Vector4(14, 46, 0, 0));
            m.SetFloat("_Overlay", glass ? 1f : 0f);
            m.SetVector("_GlassAlpha", new Vector4(0.15f, 0.64f, 0, 0));
            m.SetFloat("_PostHalfPx", OutsideShopLayout.DockPostHalfWidth * PPU);
            var posts = new Vector4(-999, -999, -999, -999);
            for (int i = 0; i < Mathf.Min(4, DockPostX.Length); i++) posts[i] = Mathf.Round((DockPostX[i] - SeaFrontRect.xMin) * PPU);
            m.SetVector("_PostPx", posts);
        }

        private static void SetLitCommon(Material m)
        {
            m.SetFloat("_CausticsStrength", 0f);
            m.SetFloat("_FogInfluence", 0f);
            m.SetFloat("_OverhangShadeStrength", 0f);
            m.SetFloat("_EmissiveIntensity", 0f);
            m.SetFloat("_LightBands", 6f);
            m.SetFloat("_DitherStrength", 0.25f);
            m.SetColor("_ShadowColor", Hex(0x3B2A4A));
            m.SetFloat("_ShadowStrength", 0.3f);
        }

        private static void StyleGreybox(SpriteRenderer sr, Material mat, Color color, string layer, int order)
        {
            if (sr == null) return;
            sr.sharedMaterial = mat;
            sr.color = color;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
        }

        private static SpriteRenderer EnsureQuad(string name, Transform parent, Sprite sprite, Material mat, Rect rect, string layer, int order)
        {
            Transform t = parent != null ? parent.Find(name) : FindRoot(name)?.transform;
            GameObject go = t != null ? t.gameObject : new GameObject(name);
            if (parent != null && go.transform.parent != parent) go.transform.SetParent(parent, false);
            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sharedMaterial = mat;
            sr.color = Color.white;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            ApplyRect(go.transform, rect);
            return sr;
        }

        private static void ApplyRect(Transform t, Rect r)
        {
            // Sprite Square = 1x1 unit, pivot tengah.
            t.position = new Vector3(r.center.x, r.center.y, 0f);
            t.rotation = Quaternion.identity;
            t.localScale = new Vector3(r.width, r.height, 1f);
        }

        private static void EnsureParallax(GameObject go, float fx, float fy)
        {
            var p = go.GetComponent<ParallaxLayer>();
            if (p == null) p = go.AddComponent<ParallaxLayer>();
            var so = new SerializedObject(p);
            so.FindProperty("factorX").floatValue = fx;
            so.FindProperty("factorY").floatValue = fy;
            // Acuan tetap = posisi kamera saat layout dibuat, supaya posisi lapisan tidak bergantung
            // pada di mana kamera mulai (mis. Acep muncul di depan toko atau dermaga).
            so.FindProperty("referenceMode").enumValueIndex = (int)ParallaxLayer.ReferenceMode.ManualPoint;
            so.FindProperty("manualReferencePoint").vector2Value = OutsideShopLayout.ParallaxReference;
            so.ApplyModifiedProperties();
        }

        private static Light2D EnsurePointLight(string name, Color color, float intensity, float inner, float outer, float falloff, int[] layers)
        {
            GameObject go = FindRoot(name) ?? new GameObject(name);
            Light2D l = go.GetComponent<Light2D>();
            if (l == null) l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.blendStyleIndex = 0;
            l.color = color;
            l.intensity = intensity;
            l.pointLightInnerRadius = inner;
            l.pointLightOuterRadius = outer;
            l.falloffIntensity = falloff;
            l.shadowsEnabled = false;
            SetLightLayers(l, layers);
            return l;
        }

        private static void SetLightLayers(Light2D light, int[] layers)
        {
            var so = new SerializedObject(light);
            SerializedProperty p = so.FindProperty("m_ApplyToSortingLayers");
            if (p == null) return;
            p.arraySize = layers.Length;
            for (int i = 0; i < layers.Length; i++) p.GetArrayElementAtIndex(i).intValue = layers[i];
            so.ApplyModifiedProperties();
        }

        private static VolumeProfile EnsureProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            if (profile == null)
            {
                AssetDatabase.CopyAsset(SourceProfile, ProfilePath);
                profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(ProfilePath);
            }

            if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>();
            bloom.active = true;
            bloom.threshold.Override(1.0f);
            bloom.intensity.Override(0.75f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(Hex(0xFFD3C4));

            if (!profile.TryGet(out ColorAdjustments ca)) ca = profile.Add<ColorAdjustments>();
            ca.active = true;
            ca.postExposure.Override(0.05f);
            ca.contrast.Override(8f);
            ca.saturation.Override(10f);
            ca.colorFilter.Override(new Color(1f, 0.975f, 0.985f));
            ca.hueShift.Override(0f);

            if (!profile.TryGet(out SplitToning st)) st = profile.Add<SplitToning>();
            st.active = true;
            st.shadows.Override(Hex(0x3FA7A3));
            st.highlights.Override(Hex(0xFFB8A8));
            st.balance.Override(-15f);

            if (!profile.TryGet(out Vignette vg)) vg = profile.Add<Vignette>();
            vg.active = true;
            vg.intensity.Override(0.24f);
            vg.smoothness.Override(0.45f);
            vg.color.Override(Hex(0x3A2448));

            if (!profile.TryGet(out Tonemapping tm)) tm = profile.Add<Tonemapping>();
            tm.active = true;
            tm.mode.Override(TonemappingMode.Neutral);

            EditorUtility.SetDirty(profile);
            foreach (var c in profile.components) EditorUtility.SetDirty(c);
            AssetDatabase.SaveAssets();
            return profile;
        }

        private static void EnsureDust(Transform cam, Material mat)
        {
            Transform t = cam.Find("Debu_Kilau");
            GameObject go = t != null ? t.gameObject : new GameObject("Debu_Kilau");
            go.transform.SetParent(cam, false);
            go.transform.localPosition = new Vector3(0f, 0.5f, 10f);
            ParticleSystem ps = go.GetComponent<ParticleSystem>();
            if (ps == null) ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.prewarm = true;
            main.duration = 10f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.12f);
            main.startSize = new ParticleSystem.MinMaxCurve(1f / PPU, 2f / PPU);
            main.startColor = new ParticleSystem.MinMaxGradient(Hex(0xFFE2D6), Hex(0xD9FFF6));
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 90;

            var em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 7f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(22f, 9f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(-0.12f, -0.04f);
            vel.y = new ParticleSystem.MinMaxCurve(0.01f, 0.06f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.12f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.2f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0.25f, 0.35f),
                        new GradientAlphaKey(0.95f, 0.55f), new GradientAlphaKey(0.3f, 0.75f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingLayerName = "ForegroundVFX";
            r.sortingOrder = 0;
        }

        private static Material LoadOrCreateMat(string name, string shaderName)
        {
            string path = $"{MatFolder}/{name}.mat";
            Shader shader = Shader.Find(shaderName);
            if (shader == null) { Debug.LogError($"[OutsideShopLighting] Shader tidak ditemukan: {shaderName}"); }
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            else if (shader != null && m.shader != shader)
            {
                m.shader = shader;
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Sprite FindSquareSprite()
        {
            GameObject g = FindRoot("toko") ?? FindRoot("Tanah_Pasir") ?? FindRoot("Square");
            SpriteRenderer sr = g != null ? g.GetComponent<SpriteRenderer>() : null;
            return sr != null ? sr.sprite : null;
        }

        private static GameObject FindRoot(string name)
        {
            return EditorSceneManager.GetActiveScene().GetRootGameObjects().FirstOrDefault(g => g.name == name);
        }

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
