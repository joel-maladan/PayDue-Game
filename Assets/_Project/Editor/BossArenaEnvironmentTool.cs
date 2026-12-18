using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Tilemaps;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace PayDue.EditorTools
{
    /// <summary>
    /// Membangun lingkungan batu alami di arena boss Dark Abyss, memakai aset yang sama dengan scene Awal:
    /// - Tile Palette "Palette_Seabed" (supaya tim bisa melukis/merapikan manual setelahnya).
    /// - Bingkai batu dekoratif (RuleTile abu-abu + aksen tosca) di atas dinding; collider dinding tetap persegi panjang.
    /// - Latar: gradien laut dalam + 2 lapis siluet batu parallax.
    /// - Cahaya gelap: global teal redup, flora biolum di tepi batu, tanpa god ray. Volume post-processing abyss.
    /// - 2 karang pelindung di sepertiga bawah arena (ArenaCoral).
    /// Aman dijalankan ulang: semua objek buatan tool dihapus lalu dibangun ulang.
    /// </summary>
    public static class BossArenaEnvironmentTool
    {
        private const string ScenePath = "Assets/_Project/Scenes/BossArena_DarkAbyss.unity";
        private const string PaletteFolder = "Assets/_Project/Tiles/Palettes";
        private const string PalettePath = PaletteFolder + "/Palette_Seabed.prefab";
        private const string VolumeProfilePath = "Assets/_Project/Settings/AbyssVolumeProfile.asset";

        private const string RuleTilePath = "Assets/_Project/Tiles/RuleTile_GreyDraft.asset";
        private const string BgTilePath = "Assets/_Project/Tiles/Tile_GreyBgSilhouette.asset";
        private const string ToscaTilePath = "Assets/_Project/Tiles/Tile_Tier3_Tosca.asset";
        private const string PinkTilePath = "Assets/_Project/Tiles/Tile_Tier1_Pink.asset";
        private const string TwilightTilePath = "Assets/_Project/Tiles/Tile_Tier2_Twilight.asset";

        private const string MatTerrainPath = "Assets/_Project/Materials/Mat_PixelLitTerrain.mat";
        private const string MatBackgroundPath = "Assets/_Project/Materials/Mat_PixelLitBackground.mat";
        private const string MatBiolumPath = "Assets/_Project/Materials/Mat_PixelLitBiolum.mat";
        private const string MatSpritePath = "Assets/_Project/Materials/Mat_PixelLitSprite.mat";
        // Latar jauh sengaja unlit: siluet laut dalam tidak boleh tersorot senter Acep (merusak ilusi jarak).
        private const string MatUnlitPath = "Packages/com.unity.render-pipelines.universal/Runtime/Materials/Sprite-Unlit-Default.mat";

        private const string GradientSpritePath = "Assets/_Project/Art/Environment/spr_bg_alien_ocean_gradient.png";
        private const string FloraSpritePath = "Assets/_Project/Art/Environment/spr_flora_biolum.png";
        private const string WreckSpritePath = "Assets/_Project/Art/Environment/spr_puing_besi.png";
        private const string TilesetSpritePath = "Assets/_Project/Art/Environment/tileset_grey_draft_16.png";

        private const string RootName = "Environment_Rocks";
        private const string CoralRootName = "Corals";
        private const string VolumeName = "GlobalVolume_Abyss";

        // Ukuran arena final (bilangan bulat genap supaya tepi batu tile 1 unit pas dengan collider dinding).
        // 36 x 18 = 1,8 layar lebar, 1,6 layar tinggi: ruang menghindar lega, boss tetap dekat.
        public const float InnerWidth = 36f;
        public const float InnerHeight = 22f; // revisi 18 Des: +4 supaya laser selalu bisa dihindari
        private const float WallThickness = 2f;

        private const float FloraScale = 1.5f; // sama dengan flora di Awal

        private static readonly Color PinkGlow = new Color(1f, 0.42f, 0.66f, 1f);
        private static readonly Color ToscaGlow = new Color(0.30f, 1f, 0.85f, 1f);

        [MenuItem("Tools/PayDue/Boss Arena/Build Rock Environment")]
        public static void BuildRockEnvironment()
        {
            Scene scene = EnsureSceneOpen();
            if (!scene.IsValid()) return;

            var assets = Assets.Load();
            if (!assets.IsValid(out string missing))
            {
                EditorUtility.DisplayDialog("Boss Arena", "Aset tidak ditemukan: " + missing, "OK");
                return;
            }

            EnsureTilePalette(assets);

            BossArenaLayout layout = Object.FindFirstObjectByType<BossArenaLayout>();
            if (layout == null)
            {
                Debug.LogError("[BossArenaEnv] BossArenaLayout tidak ditemukan di scene.");
                return;
            }

            ConfigureArenaLayout(layout);
            Vector3 center = layout.transform.position;

            GameObject old = GameObject.Find(RootName);
            if (old != null) Object.DestroyImmediate(old);

            var root = new GameObject(RootName);
            root.transform.position = Vector3.zero;

            BuildGradient(root.transform, center, assets);
            // Siluet makin dekat makin gelap/pekat (kabut laut dalam memudarkan yang jauh).
            BuildBackgroundLayer(root.transform, center, assets, "Grid_BgFar", "Tilemap_BgFar", 0.6f, -40,
                new Color(0.07f, 0.20f, 0.24f, 0.75f), far: true);
            BuildBackgroundLayer(root.transform, center, assets, "Grid_BgMid", "Tilemap_BgMid", 0.3f, -30,
                new Color(0.03f, 0.10f, 0.12f, 0.9f), far: false);
            BuildRockFrame(root.transform, center, assets);
            BuildRockWashLights(root.transform, center);
            BuildProps(root.transform, center, assets);
            BuildCorals(root.transform, center, assets);

            ConfigureLighting();
            ConfigureVolume();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[BossArenaEnv] Lingkungan batu arena boss selesai dibangun dan scene disimpan.");
        }

        // ─────────────────────── SCENE & ASET ───────────────────────
        private static Scene EnsureSceneOpen()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.path == ScenePath) return active;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return default;
            return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private class Assets
        {
            public TileBase ruleTile, bgTile, toscaTile, pinkTile, twilightTile;
            public Material matTerrain, matBackground, matBiolum, matSprite, matUnlit;
            public Sprite gradient, flora, wreck, debris;

            public static Assets Load()
            {
                var a = new Assets
                {
                    ruleTile = AssetDatabase.LoadAssetAtPath<TileBase>(RuleTilePath),
                    bgTile = AssetDatabase.LoadAssetAtPath<TileBase>(BgTilePath),
                    toscaTile = AssetDatabase.LoadAssetAtPath<TileBase>(ToscaTilePath),
                    pinkTile = AssetDatabase.LoadAssetAtPath<TileBase>(PinkTilePath),
                    twilightTile = AssetDatabase.LoadAssetAtPath<TileBase>(TwilightTilePath),
                    matTerrain = AssetDatabase.LoadAssetAtPath<Material>(MatTerrainPath),
                    matBackground = AssetDatabase.LoadAssetAtPath<Material>(MatBackgroundPath),
                    matBiolum = AssetDatabase.LoadAssetAtPath<Material>(MatBiolumPath),
                    matSprite = AssetDatabase.LoadAssetAtPath<Material>(MatSpritePath),
                    matUnlit = AssetDatabase.LoadAssetAtPath<Material>(MatUnlitPath),
                    gradient = AssetDatabase.LoadAssetAtPath<Sprite>(GradientSpritePath),
                    flora = AssetDatabase.LoadAssetAtPath<Sprite>(FloraSpritePath),
                    wreck = AssetDatabase.LoadAssetAtPath<Sprite>(WreckSpritePath),
                };
                foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(TilesetSpritePath))
                {
                    if (o is Sprite s) { a.debris = s; break; }
                }
                return a;
            }

            public bool IsValid(out string missing)
            {
                var list = new List<string>();
                if (ruleTile == null) list.Add(RuleTilePath);
                if (bgTile == null) list.Add(BgTilePath);
                if (toscaTile == null) list.Add(ToscaTilePath);
                if (matTerrain == null) list.Add(MatTerrainPath);
                if (matBackground == null) list.Add(MatBackgroundPath);
                if (matBiolum == null) list.Add(MatBiolumPath);
                if (matSprite == null) list.Add(MatSpritePath);
                if (matUnlit == null) list.Add(MatUnlitPath);
                if (gradient == null) list.Add(GradientSpritePath);
                if (flora == null) list.Add(FloraSpritePath);
                if (wreck == null) list.Add(WreckSpritePath);
                missing = string.Join(", ", list);
                return list.Count == 0;
            }
        }

        // ─────────────────────── TILE PALETTE ───────────────────────
        private static void EnsureTilePalette(Assets a)
        {
            if (!AssetDatabase.IsValidFolder(PaletteFolder))
            {
                Directory.CreateDirectory(PaletteFolder);
                AssetDatabase.Refresh();
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PalettePath) == null)
            {
                GridPaletteUtility.CreateNewPalette(PaletteFolder, "Palette_Seabed", GridLayout.CellLayout.Rectangle,
                    GridPalette.CellSizing.Automatic, Vector3.one, GridLayout.CellSwizzle.XYZ);
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(PalettePath);
            try
            {
                Tilemap tm = contents.GetComponentInChildren<Tilemap>();
                if (tm == null)
                {
                    var layer = new GameObject("Layer1", typeof(Tilemap), typeof(TilemapRenderer));
                    layer.transform.SetParent(contents.transform, false);
                    tm = layer.GetComponent<Tilemap>();
                }

                TileBase[] tiles = { a.ruleTile, a.toscaTile, a.bgTile, a.twilightTile, a.pinkTile };
                for (int i = 0; i < tiles.Length; i++)
                {
                    if (tiles[i] != null) tm.SetTile(new Vector3Int(i, 0, 0), tiles[i]);
                }
                PrefabUtility.SaveAsPrefabAsset(contents, PalettePath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        // ─────────────────────── ARENA ───────────────────────
        private static void ConfigureArenaLayout(BossArenaLayout layout)
        {
            var so = new SerializedObject(layout);
            so.FindProperty("innerWidth").floatValue = InnerWidth;
            so.FindProperty("innerHeight").floatValue = InnerHeight;
            so.FindProperty("wallThickness").floatValue = WallThickness;
            so.FindProperty("backdropPadding").floatValue = 6f;
            so.ApplyModifiedPropertiesWithoutUndo();
            layout.ApplyLayout();

            // Dinding tetap ada sebagai collider; tampilannya diganti bingkai batu.
            foreach (string wallName in new[] { "wallTop", "wallBottom", "wallLeft", "wallRight" })
            {
                var wall = so.FindProperty(wallName).objectReferenceValue as Transform;
                if (wall != null && wall.TryGetComponent(out SpriteRenderer sr))
                {
                    sr.enabled = false;
                    EditorUtility.SetDirty(sr);
                }
            }

            // Backdrop lama jadi warna dasar laut paling gelap (cadangan di balik gradien).
            var backdrop = so.FindProperty("backdrop").objectReferenceValue as Transform;
            if (backdrop != null && backdrop.TryGetComponent(out SpriteRenderer bsr))
            {
                bsr.color = new Color(0.020f, 0.086f, 0.106f, 1f);
                EditorUtility.SetDirty(bsr);
            }
            EditorUtility.SetDirty(layout);
        }

        private static Grid CreateGrid(Transform parent, string name, Vector3 position)
        {
            var go = new GameObject(name, typeof(Grid));
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            Grid g = go.GetComponent<Grid>();
            g.cellSize = Vector3.one;
            return g;
        }

        private static Tilemap CreateTilemap(Transform grid, string name, Material mat, string sortingLayer, int order, Color color)
        {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(grid, false);
            Tilemap tm = go.GetComponent<Tilemap>();
            tm.color = color;
            TilemapRenderer r = go.GetComponent<TilemapRenderer>();
            r.sharedMaterial = mat;
            r.sortingLayerName = sortingLayer;
            r.sortingOrder = order;
            r.mode = TilemapRenderer.Mode.Chunk;
            return tm;
        }

        // ─────────────────────── LATAR ───────────────────────
        private static void BuildGradient(Transform root, Vector3 center, Assets a)
        {
            var go = new GameObject("BG_AbyssGradient", typeof(SpriteRenderer));
            go.transform.SetParent(root, false);
            go.transform.position = new Vector3(center.x, center.y, 0f);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = a.gradient;
            sr.sharedMaterial = a.matUnlit;
            sr.sortingLayerName = "Background";
            sr.sortingOrder = -60;
            sr.color = new Color(0.34f, 0.48f, 0.54f, 1f);

            // Hampir menempel ke kamera. Dibuat tinggi (30 unit) supaya layar hanya menangkap
            // bagian tengah gradien (teal), bukan ujung terang/gelapnya.
            Vector2 size = a.gradient.bounds.size;
            go.transform.localScale = new Vector3(26f / size.x, 30f / size.y, 1f);
            go.AddComponent<ParallaxLayer2D>().Factor = new Vector2(0.9f, 0.9f);
        }

        private static void BuildBackgroundLayer(Transform root, Vector3 center, Assets a, string gridName, string tmName,
            float parallax, int order, Color tint, bool far)
        {
            Grid grid = CreateGrid(root, gridName, new Vector3(center.x, center.y, 0f));
            grid.gameObject.AddComponent<ParallaxLayer2D>().Factor = new Vector2(parallax, parallax);
            Tilemap tm = CreateTilemap(grid.transform, tmName, a.matUnlit, "Background", order, tint);

            int halfW = Mathf.CeilToInt(InnerWidth * 0.5f + WallThickness) + 10;
            int halfH = Mathf.CeilToInt(InnerHeight * 0.5f + WallThickness) + 6;
            int floorY = -Mathf.RoundToInt(InnerHeight * 0.5f);
            int ceilY = Mathf.RoundToInt(InnerHeight * 0.5f);
            float seed = far ? 37.1f : 11.7f;

            for (int x = -halfW; x < halfW; x++)
            {
                float n1 = Mathf.PerlinNoise(seed + x * (far ? 0.09f : 0.16f), seed * 0.5f);
                float n2 = Mathf.PerlinNoise(seed * 2f + x * (far ? 0.07f : 0.13f), seed + 3.3f);

                // Gundukan dasar + pilar/stalagmit yang menjulang.
                // Dijaga rendah supaya bagian tengah arena (tempat serangan) tetap lapang dan terbaca.
                int floorH = far ? 2 + Mathf.RoundToInt(n1 * 4f) : 1 + Mathf.RoundToInt(n1 * 2.5f);
                if (!far && Mathf.PerlinNoise(seed + x * 0.45f, 9.1f) > 0.68f) floorH += 2;
                // Stalaktit dari langit-langit.
                int ceilH = far ? 1 + Mathf.RoundToInt(n2 * 3f) : Mathf.RoundToInt(n2 * 2f);
                if (!far && Mathf.PerlinNoise(seed + x * 0.5f, 21.4f) > 0.74f) ceilH += 1;

                for (int y = -halfH; y < floorY + floorH; y++) tm.SetTile(new Vector3Int(x, y, 0), a.bgTile);
                for (int y = ceilY - ceilH; y < halfH; y++) tm.SetTile(new Vector3Int(x, y, 0), a.bgTile);

                // Lapisan jauh: beberapa bongkahan melayang samar di tengah.
                if (far)
                {
                    for (int y = floorY + floorH; y < ceilY - ceilH; y++)
                    {
                        float blob = Mathf.PerlinNoise(seed + 50f + x * 0.12f, seed + 50f + y * 0.16f);
                        if (blob > 0.78f) tm.SetTile(new Vector3Int(x, y, 0), a.bgTile);
                    }
                }
            }
            tm.CompressBounds();
        }

        // ─────────────────────── BINGKAI BATU ───────────────────────
        private static void BuildRockFrame(Transform root, Vector3 center, Assets a)
        {
            Grid grid = CreateGrid(root, "Grid_RockFrame", new Vector3(center.x, center.y, 0f));
            Tilemap frame = CreateTilemap(grid.transform, "Tilemap_RockFrame", a.matTerrain, "Terrain", 0, Color.white);
            Tilemap accent = CreateTilemap(grid.transform, "Tilemap_RockAccent", a.matTerrain, "Terrain", 1,
                new Color(0.85f, 1f, 0.95f, 1f));

            int innerHalfW = Mathf.RoundToInt(InnerWidth * 0.5f);   // 15
            int innerHalfH = Mathf.RoundToInt(InnerHeight * 0.5f);  // 7
            int padW = Mathf.CeilToInt(WallThickness) + 8;          // cadangan untuk screen shake
            int padH = Mathf.CeilToInt(WallThickness) + 6;

            for (int x = -innerHalfW - padW; x < innerHalfW + padW; x++)
            {
                for (int y = -innerHalfH - padH; y < innerHalfH + padH; y++)
                {
                    bool inside = x >= -innerHalfW && x < innerHalfW && y >= -innerHalfH && y < innerHalfH;
                    if (inside) continue;

                    var cell = new Vector3Int(x, y, 0);
                    frame.SetTile(cell, a.ruleTile);

                    // Aksen tosca hanya di lapis kedua ke dalam batu, supaya tepi RuleTile tetap utuh.
                    int dx = x < -innerHalfW ? -innerHalfW - x : (x >= innerHalfW ? x - innerHalfW + 1 : 0);
                    int dy = y < -innerHalfH ? -innerHalfH - y : (y >= innerHalfH ? y - innerHalfH + 1 : 0);
                    int depth = Mathf.Max(dx, dy);
                    if (depth >= 2 && Mathf.PerlinNoise(80f + x * 0.35f, 80f + y * 0.35f) > 0.6f)
                    {
                        accent.SetTile(cell, a.toscaTile);
                    }
                }
            }
            frame.CompressBounds();
            accent.CompressBounds();
        }

        /// <summary>
        /// Cahaya teal redup yang hanya mengenai layer Terrain, supaya tepi batu (dasar, langit-langit,
        /// dinding samping) tetap terbaca tanpa membuat air dan latar ikut terang.
        /// </summary>
        private static void BuildRockWashLights(Transform root, Vector3 center)
        {
            var lights = new GameObject("Lights_RockWash").transform;
            lights.SetParent(root, false);
            int[] terrainOnly = ResolveSortingLayerIds("Terrain");
            Color wash = new Color(0.38f, 0.72f, 0.78f, 1f);

            float halfW = InnerWidth * 0.5f;
            float halfH = InnerHeight * 0.5f;
            int index = 1;
            for (float x = -halfW + 2f; x <= halfW - 2f + 0.01f; x += 6.5f)
            {
                CreateWash(lights, index++, center + new Vector3(x, -halfH + 0.6f, 0f), wash, 0.42f, 5f, terrainOnly);
                CreateWash(lights, index++, center + new Vector3(x + 3.2f, halfH - 0.6f, 0f), wash, 0.32f, 4.5f, terrainOnly);
            }
            foreach (float side in new[] { -1f, 1f })
            {
                for (float y = -halfH + 3f; y <= halfH - 3f + 0.01f; y += 4f)
                {
                    CreateWash(lights, index++, center + new Vector3(side * (halfW - 0.6f), y, 0f), wash, 0.32f, 4.5f, terrainOnly);
                }
            }
        }

        private static void CreateWash(Transform parent, int index, Vector3 pos, Color color, float intensity, float radius, int[] layers)
        {
            var go = new GameObject("Light_RockWash_" + index, typeof(Light2D));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Light2D l = go.GetComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.pointLightInnerRadius = 0.5f;
            l.pointLightOuterRadius = radius;
            l.falloffIntensity = 0.7f;
            l.shadowsEnabled = false;
            l.volumetricEnabled = false;
            SetLightTargetSortingLayers(l, layers);
        }

        // ─────────────────────── PROPS: FLORA & PUING ───────────────────────
        private static void BuildProps(Transform root, Vector3 center, Assets a)
        {
            var props = new GameObject("Props").transform;
            props.SetParent(root, false);

            float floorY = center.y - InnerHeight * 0.5f;
            float ceilY = center.y + InnerHeight * 0.5f;
            int[] litLayers = ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities");
            float halfFlora = a.flora.bounds.extents.y * FloraScale;

            // Flora di dasar (menghadap atas) dan di langit-langit (menggantung).
            // Karang ada di x -10..-5 dan 6..11; flora dan puing mengisi celah di antaranya.
            float[] floorXs = { -16.5f, -12.0f, -3.0f, 3.4f, 13.0f, 16.8f };
            float[] ceilXs = { -14.0f, -6.5f, 1.5f, 7.5f, 14.5f };
            int index = 1;
            for (int i = 0; i < floorXs.Length; i++, index++)
            {
                CreateFlora(props, a, index, new Vector3(center.x + floorXs[i], floorY + halfFlora, 0f), false,
                    i % 2 == 0 ? PinkGlow : ToscaGlow, litLayers);
            }
            for (int i = 0; i < ceilXs.Length; i++, index++)
            {
                CreateFlora(props, a, index, new Vector3(center.x + ceilXs[i], ceilY - halfFlora, 0f), true,
                    i % 2 == 0 ? ToscaGlow : PinkGlow, litLayers);
            }

            // Puing besi tergeletak di dasar.
            float halfWreck = a.wreck.bounds.extents.y;
            CreateWreck(props, a, 1, new Vector3(center.x - 14.2f, floorY + halfWreck * 0.8f, 0f), -8f, false);
            CreateWreck(props, a, 2, new Vector3(center.x + 15.0f, floorY + halfWreck * 0.8f, 0f), 6f, true);
        }

        private static void CreateFlora(Transform parent, Assets a, int index, Vector3 pos, bool hanging, Color glow, int[] litLayers)
        {
            var go = new GameObject("Flora_Biolum_" + index, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = new Vector3(FloraScale, hanging ? -FloraScale : FloraScale, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = a.flora;
            sr.sharedMaterial = a.matBiolum;
            sr.sortingLayerName = "Props";
            sr.sortingOrder = -1;
            sr.color = Color.Lerp(Color.white, glow, 0.25f);

            Light2D l = go.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point;
            l.color = glow;
            l.intensity = 0.8f;
            l.pointLightInnerRadius = 0.2f;
            l.pointLightOuterRadius = 3.0f;
            l.falloffIntensity = 0.6f;
            l.shadowsEnabled = false;
            l.volumetricEnabled = true;
            l.volumeIntensity = 0.12f;
            SetLightTargetSortingLayers(l, litLayers);
        }

        private static void CreateWreck(Transform parent, Assets a, int index, Vector3 pos, float rotZ, bool flip)
        {
            var go = new GameObject("Wreckage_Iron_" + index, typeof(SpriteRenderer));
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, 0f, rotZ);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = a.wreck;
            sr.sharedMaterial = a.matSprite;
            sr.sortingLayerName = "Props";
            sr.sortingOrder = -2;
            sr.flipX = flip;
            sr.color = new Color(0.8f, 0.85f, 0.88f, 1f);
        }

        // ─────────────────────── KARANG PELINDUNG ───────────────────────
        private static void BuildCorals(Transform root, Vector3 center, Assets a)
        {
            var corals = new GameObject(CoralRootName).transform;
            corals.SetParent(root, false);

            BossBrainRunner runner = Object.FindFirstObjectByType<BossBrainRunner>();
            int floor = Mathf.RoundToInt(center.y - InnerHeight * 0.5f);

            // Dua bongkahan di sepertiga bawah, mengapit titik tengah (boss menembak dari atas-tengah).
            CreateCoral(corals, a, runner, "Coral_Left", new Vector3Int(Mathf.RoundToInt(center.x) - 8, floor, 0));
            CreateCoral(corals, a, runner, "Coral_Right", new Vector3Int(Mathf.RoundToInt(center.x) + 8, floor, 0));
        }

        private static void CreateCoral(Transform parent, Assets a, BossBrainRunner runner, string name, Vector3Int baseCell)
        {
            var go = new GameObject(name, typeof(Grid));
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(baseCell.x, baseCell.y, 0f);
            go.GetComponent<Grid>().cellSize = Vector3.one;

            Tilemap body = CreateTilemap(go.transform, "Tilemap_CoralBody", a.matTerrain, "Terrain", 2, Color.white);
            Tilemap accent = CreateTilemap(go.transform, "Tilemap_CoralAccent", a.matTerrain, "Terrain", 3, Color.white);

            // Gundukan 5 lebar x 3 tinggi, makin ke atas makin sempit.
            int[][] rows =
            {
                new[] { -2, -1, 0, 1, 2 },
                new[] { -2, -1, 0, 1 },
                new[] { -1, 0 },
            };
            for (int y = 0; y < rows.Length; y++)
            {
                foreach (int x in rows[y])
                {
                    body.SetTile(new Vector3Int(x, y, 0), a.ruleTile);
                    if (y == rows.Length - 1) accent.SetTile(new Vector3Int(x, y, 0), a.toscaTile);
                }
            }
            body.CompressBounds();
            accent.CompressBounds();

            // Collider padat dari tilemap badan (menghalangi Acep, dipakai cek serangan boss).
            var rb = body.gameObject.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Static;
            var tmCol = body.gameObject.AddComponent<TilemapCollider2D>();
            tmCol.compositeOperation = Collider2D.CompositeOperation.Merge;
            var comp = body.gameObject.AddComponent<CompositeCollider2D>();
            comp.geometryType = CompositeCollider2D.GeometryType.Polygons;
            comp.generationType = CompositeCollider2D.GenerationType.Synchronous;

            // Cahaya tosca kecil supaya karang terbaca sebagai tempat berlindung.
            var glowGo = new GameObject("Glow", typeof(Light2D));
            glowGo.transform.SetParent(go.transform, false);
            glowGo.transform.localPosition = new Vector3(0f, 2.6f, 0f);
            Light2D glow = glowGo.GetComponent<Light2D>();
            glow.lightType = Light2D.LightType.Point;
            glow.color = ToscaGlow;
            glow.intensity = 0.55f;
            glow.pointLightInnerRadius = 0.3f;
            glow.pointLightOuterRadius = 2.6f;
            glow.falloffIntensity = 0.6f;
            SetLightTargetSortingLayers(glow, ResolveSortingLayerIds("Default", "Background", "Terrain", "Props", "Entities"));

            ArenaCoral coral = go.AddComponent<ArenaCoral>();
            var so = new SerializedObject(coral);
            so.FindProperty("runner").objectReferenceValue = runner;
            SetObjectArray(so.FindProperty("tilemaps"), body, accent);
            SetObjectArray(so.FindProperty("colliders"), comp);
            so.FindProperty("glow").objectReferenceValue = glow;
            so.FindProperty("debrisSprite").objectReferenceValue = a.debris;
            so.FindProperty("debrisMaterial").objectReferenceValue = a.matTerrain;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ─────────────────────── CAHAYA & VOLUME ───────────────────────
        private static void ConfigureLighting()
        {
            GameObject globalGo = GameObject.Find("Light_GlobalAbyss");
            if (globalGo != null && globalGo.TryGetComponent(out Light2D global))
            {
                // Teal laut dalam (selaras zona terdalam Awal), sedikit lebih terang supaya serangan tetap terbaca.
                global.color = new Color(0.30f, 0.52f, 0.60f, 1f);
                global.intensity = 0.22f;
                EditorUtility.SetDirty(global);
            }
            else
            {
                Debug.LogWarning("[BossArenaEnv] Light_GlobalAbyss tidak ditemukan; cahaya global tidak diubah.");
            }
        }

        private static void ConfigureVolume()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            var tonemapping = GetOrAddOverride<Tonemapping>(profile);
            tonemapping.mode.Override(TonemappingMode.Neutral);

            var colorAdj = GetOrAddOverride<ColorAdjustments>(profile);
            colorAdj.postExposure.Override(0f);
            colorAdj.contrast.Override(18f);
            colorAdj.saturation.Override(6f);
            colorAdj.colorFilter.Override(new Color(0.84f, 0.95f, 0.98f, 1f));

            var split = GetOrAddOverride<SplitToning>(profile);
            split.highlights.Override(new Color(1.0f, 0.94f, 0.80f, 1f));
            split.shadows.Override(new Color(0.12f, 0.36f, 0.46f, 1f));
            split.balance.Override(-20f);

            var bloom = GetOrAddOverride<Bloom>(profile);
            bloom.threshold.Override(0.95f);
            bloom.intensity.Override(0.55f);
            bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(true);

            var vignette = GetOrAddOverride<Vignette>(profile);
            vignette.color.Override(new Color(0.020f, 0.086f, 0.106f, 1f));
            vignette.intensity.Override(0.42f);
            vignette.smoothness.Override(0.5f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            GameObject volGo = GameObject.Find(VolumeName) ?? new GameObject(VolumeName, typeof(Volume));
            Volume vol = volGo.GetComponent<Volume>() ?? volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 0f;
            vol.sharedProfile = profile;
            EditorUtility.SetDirty(vol);

            Camera cam = Camera.main;
            if (cam != null && cam.TryGetComponent(out UniversalAdditionalCameraData data))
            {
                data.renderPostProcessing = true;
                data.volumeLayerMask |= 1 << volGo.layer;
                EditorUtility.SetDirty(data);
            }
        }

        // ─────────────────────── UTIL ───────────────────────
        private static T GetOrAddOverride<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (!profile.TryGet(out T comp) || comp == null)
            {
                comp = profile.Add<T>(true);
            }
            if (string.IsNullOrEmpty(AssetDatabase.GetAssetPath(comp)))
            {
                AssetDatabase.AddObjectToAsset(comp, profile);
            }
            comp.active = true;
            EditorUtility.SetDirty(comp);
            return comp;
        }

        private static int[] ResolveSortingLayerIds(params string[] names)
        {
            var ids = new List<int>();
            foreach (string n in names)
            {
                int id = SortingLayer.NameToID(n);
                if (SortingLayer.IsValid(id)) ids.Add(id);
            }
            return ids.ToArray();
        }

        private static void SetLightTargetSortingLayers(Light2D light, int[] layerIds)
        {
            var so = new SerializedObject(light);
            SerializedProperty prop = so.FindProperty("m_ApplyToSortingLayers");
            if (prop == null || !prop.isArray) return;
            prop.arraySize = layerIds.Length;
            for (int i = 0; i < layerIds.Length; i++) prop.GetArrayElementAtIndex(i).intValue = layerIds[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetObjectArray(SerializedProperty prop, params Object[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
