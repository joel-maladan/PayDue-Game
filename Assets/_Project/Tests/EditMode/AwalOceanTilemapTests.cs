using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace PayDue.Tests
{
    public class AwalOceanTilemapTests
    {
        private const string Root = "Assets/_Project/";
        private const string Art = Root + "Art/Environment/";
        private const string Tiles = Root + "Tiles/";
        private const string Materials = Root + "Materials/Atmosphere/";

        private static TextureImporter Importer(string path, float expectedPpu = 32)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            Assert.IsNotNull(importer, path);
            Assert.AreEqual(FilterMode.Point, importer.filterMode, path);
            Assert.AreEqual(expectedPpu, importer.spritePixelsPerUnit, path);
            Assert.AreEqual(TextureWrapMode.Clamp, importer.wrapMode, path);
            Assert.IsFalse(importer.mipmapEnabled, path);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression, path);
            return importer;
        }

        private static void CheckMask(string path, bool terrain)
        {
            var mask = Importer(path, terrain ? 64 : 32).secondarySpriteTextures.Single(t => t.name == "_MaskTex").texture;
            Assert.IsNotNull(mask, path);
            string target = AssetDatabase.GetAssetPath(mask);
            Assert.AreEqual(Root + "Art/Masks/" + Path.GetFileNameWithoutExtension(path) + "_Mask.png", target);
            var importer = (TextureImporter)AssetImporter.GetAtPath(target);
            Assert.IsFalse(importer.sRGBTexture);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
            if (terrain) Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
            var cpu = new Texture2D(2, 2);
            try
            {
                Assert.IsTrue(cpu.LoadImage(File.ReadAllBytes(target)));
                var pixels = cpu.GetPixels32();
                Assert.IsTrue(pixels.Any(c => c.r > 0) && pixels.Any(c => c.g > 0) && pixels.Any(c => c.b > 0), target);
                Assert.IsTrue(cpu.LoadImage(File.ReadAllBytes(path)));
                var source = cpu.GetPixels32();
                Assert.AreEqual(source.Length, pixels.Length);
                for (int i = 0; i < source.Length; i++)
                {
                    var c = source[i];
                    if (c.a == 0 || c.r > 160 && c.r > c.b) Assert.Zero(pixels[i].g);
                    if (!terrain && pixels[i].g > 0) Assert.Greater(c.b, c.r);
                    if (terrain && c.a > 0 && c.r < 40 && c.g > c.r) Assert.AreEqual(255, pixels[i].g);
                }
            }
            finally { Object.DestroyImmediate(cpu); }
        }

        [Test]
        public void SlicesRulesSlopesAndMasks()
        {
            foreach (bool bg in new[] { false, true })
            {
                string path = Art + "tileset_tier1_coral_" + (bg ? "bg_silhouette_" : "") + "32.png";
                var sprites = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().ToArray();
                Importer(path, 64);
                Assert.AreEqual(64, sprites.Length);
                Assert.AreEqual(64, sprites.Select(s => s.rect).Distinct().Count());
                Assert.IsTrue(sprites.All(s => s.rect.size == new Vector2(64, 64) && s.texture.width == 512 && s.texture.height == 512));
                var tile = AssetDatabase.LoadAssetAtPath<TileBase>(Tiles + "RuleTile_Tier1_Coral" + (bg ? "BgSilhouette" : "") + ".asset");
                Assert.AreEqual("SeabedRuleTile", tile.GetType().Name);
                using var serialized = new SerializedObject(tile);
                var rules = serialized.FindProperty("m_TilingRules");
                Assert.AreEqual(47, rules.arraySize);
                var references = new List<Sprite>();
                for (int i = 0; i < rules.arraySize; i++)
                {
                    var rule = rules.GetArrayElementAtIndex(i);
                    var output = rule.FindPropertyRelative("m_Sprites");
                    if (output.arraySize > 1)
                    {
                        Assert.AreEqual(1, rule.FindPropertyRelative("m_Output").intValue);
                        Assert.AreEqual(0.35f, rule.FindPropertyRelative("m_PerlinScale").floatValue);
                    }
                    for (int j = 0; j < output.arraySize; j++)
                        references.Add((Sprite)output.GetArrayElementAtIndex(j).objectReferenceValue);
                }
                CollectionAssert.AreEquivalent(sprites, references);
                foreach (string side in new[] { "TL", "TR", "BL", "BR" })
                {
                    var slope = AssetDatabase.LoadAssetAtPath<Tile>(Tiles + "Slopes/Tile_Coral" + (bg ? "Bg" : "") + "Slope_45_" + side + ".asset");
                    Assert.IsTrue(slope.sprite.name.EndsWith("45_" + side));
                    Importer(AssetDatabase.GetAssetPath(slope.sprite), 64);
                    var triangle = new List<Vector2>();
                    Assert.AreEqual(1, slope.sprite.GetPhysicsShapeCount());
                    slope.sprite.GetPhysicsShape(0, triangle);
                    Assert.AreEqual(3, triangle.Count);
                    Assert.IsTrue(triangle.All(v => Mathf.Approximately(Mathf.Abs(v.x), .5f) && Mathf.Approximately(Mathf.Abs(v.y), .5f)));
                    if (!bg) Assert.AreEqual(Tile.ColliderType.Sprite, slope.colliderType);
                }
            }
            CheckMask(Art + "tileset_tier1_coral_32.png", true);
            CheckMask(Art + "tileset_tier1_coral_slopes_32.png", true);
        }

        [Test]
        public void PropsMaterialsAndSources()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { Root + "Prefabs/Environment/SunpetallProps" });
            Assert.AreEqual(8, guids.Length);
            foreach (string guid in guids)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                var sr = prefab.GetComponent<SpriteRenderer>();
                Assert.IsNull(prefab.GetComponentInChildren<Collider2D>(true));
                Assert.AreEqual("Props", sr.sortingLayerName);
                Assert.AreEqual(-5, sr.sortingOrder);
                Assert.AreEqual("Mat_PixelLitProp_Sway", sr.sharedMaterial.name);
                Assert.IsTrue(sr.sharedMaterial.IsKeywordEnabled("_UNDERWATER_WARP"));
                Assert.AreEqual(.65f, sr.sharedMaterial.GetFloat("_EmissiveIntensity"));
                Assert.IsNotNull(sr.sprite, prefab.name);
                Assert.AreEqual(new Vector2(.5f, prefab.name.Contains("Ceiling") ? 1 : 0), sr.sprite.pivot / sr.sprite.rect.size);
                CheckMask(AssetDatabase.GetAssetPath(sr.sprite), false);
            }
            foreach (var path in new[] { Materials + "Mat_PixelLitTerrain_Warp.mat", Root + "Materials/Mat_PixelLitTerrain.mat" })
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsFalse(ShaderUtil.ShaderHasError(mat.shader));
                Assert.AreEqual(1, mat.GetFloat("_InteriorDepthEnable"));
                Assert.Less(mat.GetColor("_InteriorCoreColor").g, mat.GetColor("_InteriorEdgeColor").g);
            }
            foreach (string file in new[] { "coral_tileset", "flora_props" })
            {
                using var reader = new BinaryReader(File.OpenRead("../tilemap/sunpetall_" + file + "_32.aseprite"));
                Assert.AreEqual(reader.BaseStream.Length, reader.ReadUInt32());
                Assert.AreEqual(0xA5E0, reader.ReadUInt16());
            }
        }

        [Test]
        public void AwalDepthBandsAndReferences()
        {
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/Awal.unity");
            try
            {
                var objects = scene.GetRootGameObjects().SelectMany(o => o.GetComponentsInChildren<Transform>(true)).ToArray();
                foreach (var tr in objects)
                    Assert.Zero(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject), tr.name);
                foreach (var (name, order, fog) in new[] {
                    ("Tilemap_BgRocks_Far", -45, .86f),
                    ("Tilemap_BgRocks_Mid", -38, .68f),
                    ("Tilemap_BgRocks_Near", -31, .46f),
                    ("Tilemap_BgRocks", -20, .24f) })
                {
                    var root = objects.Single(t => t.name == name);
                    var tilemap = root.GetComponent<Tilemap>();
                    var renderer = root.GetComponent<TilemapRenderer>();
                    Assert.IsNotNull(tilemap, name);
                    Assert.IsNotNull(renderer, name);
                    Assert.AreEqual(0, root.gameObject.layer, name);
                    Assert.AreEqual(Color.white, tilemap.color, name);
                    Assert.AreEqual("Background", renderer.sortingLayerName, name);
                    Assert.AreEqual(order, renderer.sortingOrder, name);
                    Assert.AreEqual("PayDue/2D/PixelLitSprite2D", renderer.sharedMaterial.shader.name, name);
                    Assert.AreEqual(fog, renderer.sharedMaterial.GetFloat("_FogInfluence"), 0.001f, name);
                    Assert.AreEqual(1f, renderer.sharedMaterial.GetColor("_Color").a, 0.001f, name);
                    Assert.IsFalse(ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader), name);
                    Assert.IsNotNull(root.GetComponents<MonoBehaviour>().SingleOrDefault(c => c.GetType().Name == "ParallaxLayer"), name);
                    Assert.Greater(tilemap.GetUsedTilesCount(), 0, name);
                }
                var ocean = objects.Single(t => t.name == "BG_OceanDepth").GetComponent<SpriteRenderer>();
                Assert.AreEqual("PayDue/2D/PixelLitSprite2D", ocean.sharedMaterial.shader.name);
                Assert.AreEqual(0, ocean.gameObject.layer);
                foreach (var disabled in new[] { "Awal depth composite", "Reef_Far", "Reef_Mid", "Reef_Near" })
                {
                    var obj = objects.FirstOrDefault(t => t.name == disabled);
                    if (obj != null) Assert.IsFalse(obj.gameObject.activeSelf, disabled);
                }
                var rendererMain = AssetDatabase.LoadMainAssetAtPath("Assets/Settings/Renderer2D.asset");
                using (var rso = new SerializedObject(rendererMain))
                    Assert.AreEqual(uint.MaxValue, rso.FindProperty("m_LayerMask.m_Bits").uintValue);
                var feature = AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/Renderer2D.asset")
                    .FirstOrDefault(a => a != null && a.GetType().Name == "AwalDepthFeature");
                if (feature != null)
                {
                    using var settings = new SerializedObject(feature);
                    Assert.IsFalse(settings.FindProperty("m_Active").boolValue);
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void DailyMapsPaintSlopesDepthAndAnchoredProps()
        {
            const string tex = "_PayDueTerrainDepthTex", bounds = "_PayDueTerrainDepthBounds";
            var previous = Shader.GetGlobalTexture(tex);
            var oldBounds = Shader.GetGlobalVector(bounds);
            var scene = EditorSceneManager.OpenPreviewScene(Root + "Scenes/Awal.unity");
            try
            {
                // The test asmdef cannot statically reference Assembly-CSharp.
                var generator = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<MonoBehaviour>(true))
                    .Single(c => c && c.GetType().FullName == "PayDue.OceanMapGenerator");
                using var data = new SerializedObject(generator);
                Tilemap Map(string field) => (Tilemap)data.FindProperty(field).objectReferenceValue;
                var terrain = Map("terrainTilemap");
                var background = Map("bgSilhouetteTilemap");
                Assert.IsFalse(data.FindProperty("allowShallow21Slopes").boolValue);
                Assert.AreEqual(.65f, data.FindProperty("slopeChance").floatValue);
                int x0 = data.FindProperty("minX").intValue, y0 = data.FindProperty("minY").intValue;
                int w = data.FindProperty("maxX").intValue - x0 + 1, h = data.FindProperty("maxY").intValue - y0 + 1;
                Assert.AreEqual((-42, -84, 84, 96), (x0, y0, w, h - 1)); // Inclusive top row at y=12.
                Assert.AreEqual(4f, data.FindProperty("interiorDepthMaxTiles").floatValue);
                foreach (var (field, count) in new[] { ("oxygenVents", 4), ("midTierFish", 4),
                    ("shallowFish", 4), ("urchinHazards", 9), ("jellyfishHazards", 9),
                    ("wreckageProps", 11), ("biolumFlora", 8), ("deepPredators", 0) })
                {
                    var array = data.FindProperty(field);
                    Assert.AreEqual(count, array.arraySize, field);
                    for (int i = 0; i < count; i++)
                    {
                        var tr = (Transform)array.GetArrayElementAtIndex(i).objectReferenceValue;
                        Assert.IsTrue(tr, field);
                        if (field == "jellyfishHazards")
                        {
                            var bell = tr.GetComponentInChildren<SpriteRenderer>();
                            Assert.AreNotSame(tr, bell.transform);
                            Assert.IsNull(bell.GetComponent<Collider2D>());
                        }
                        foreach (var animator in tr.GetComponentsInChildren<Animator>(true))
                            Assert.IsTrue(animator.runtimeAnimatorController, animator.name);
                    }
                }
                using var confiner = new SerializedObject(data.FindProperty("confiner").objectReferenceValue);
                var polygon = (PolygonCollider2D)confiner.FindProperty("BoundingShape2D").objectReferenceValue;
                Vector2[] corners = { new(-42, -84), new(42, -84), new(42, 13), new(-42, 13) };
                CollectionAssert.AreEqual(corners, polygon.points);
                var seen = new HashSet<string>();
                Texture2D first = null;
                string[] initial = null;
                foreach (int seed in new[] { 1042, 333, 777, 1042 })
                {
                    polygon.points = new[] { Vector2.zero, Vector2.right, Vector2.up };
                    generator.GetType().GetMethod("GenerateMap").Invoke(generator, new object[] { seed });
                    CollectionAssert.AreEqual(corners, polygon.points);
                    Assert.IsFalse(terrain.HasTile(Vector3Int.zero));
                    int overlap = 0;
                    foreach (var cell in terrain.cellBounds.allPositionsWithin)
                        if (terrain.HasTile(cell) && background.HasTile(cell)) overlap++;
                    Assert.Greater(overlap, 100, "Background was cut away behind walls");
                    foreach (int lane in new[] { -25, 0, 25 })
                    for (int y = -72; y <= -5; y++)
                    {
                        int open = 0, widest = 0;
                        for (int x = lane - 10; x <= lane + 10; x++)
                        {
                            open = terrain.HasTile(new Vector3Int(x, y)) ? 0 : open + 1;
                            widest = Mathf.Max(open, widest);
                        }
                        Assert.GreaterOrEqual(widest, 4, $"Lane {lane} at {y}");
                    }
                    foreach (var map in new[] { terrain, background })
                    {
                        var tiles = map.GetTilesBlock(map.cellBounds).Where(t => t).ToArray();
                        Assert.IsTrue(tiles.Any(t => t.GetType().Name == "SeabedRuleTile"));
                        Assert.IsFalse(tiles.Any(t => t.name.Contains("21_")));
                        foreach (var tile in tiles.Where(t => t.name.Contains("45_"))) seen.Add(tile.name);
                        foreach (var pos in map.cellBounds.allPositionsWithin)
                        {
                            var t = map.GetTile(pos);
                            if (t == null || !t.name.Contains("45_TR")) continue;
                            var leftName = map.GetSprite(pos + Vector3Int.left)?.name ?? "";
                            var downName = map.GetSprite(pos + Vector3Int.down)?.name ?? "";
                            Assert.IsFalse(leftName.Contains("_76") || leftName.Contains("_205"), $"Disconnected LEFT neighbor {leftName} beside {t.name} at {pos}");
                            Assert.IsFalse(downName.Contains("_110") || downName.Contains("_38"), $"Disconnected DOWN neighbor {downName} below {t.name} at {pos}");
                        }
                    }
                    var depth = (Texture2D)Shader.GetGlobalTexture(tex);
                    Assert.IsNotNull(depth);
                    if (!first) first = depth;
                    Assert.AreSame(first, depth);
                    Assert.AreEqual(new Vector4(x0, y0, 1f / w, 1f / h), Shader.GetGlobalVector(bounds));
                    Assert.AreEqual(w, depth.width);
                    Assert.AreEqual(h, depth.height);
                    var pixels = depth.GetPixels32();
                    Assert.IsTrue(pixels.Any(c => c.r == 255));
                    var rock = terrain.GetTilesBlock(new BoundsInt(x0, y0, 0, w, h, 1))
                        .Select(t => t && !t.name.Contains("45_")).ToArray();
                    for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int best = rock[x + y * w] ? 16 : 0;
                        for (int j = Mathf.Max(0, y - 3); best > 0 && j <= Mathf.Min(h - 1, y + 3); j++)
                        for (int i = Mathf.Max(0, x - 3); i <= Mathf.Min(w - 1, x + 3); i++)
                            if (!rock[i + j * w]) best = Mathf.Min(best, (i-x)*(i-x) + (j-y)*(j-y));
                        Assert.AreEqual(Mathf.RoundToInt(255 * Mathf.Sqrt(best) / 4), pixels[x + y * w].r);
                    }
                    var props = generator.transform.Find("Generated_SunpetallProps").GetComponentsInChildren<SpriteRenderer>();
                    Assert.IsNotEmpty(props);
                    foreach (var sr in props)
                    {
                        var cell = terrain.WorldToCell(sr.transform.position);
                        Assert.AreEqual("SeabedRuleTile", terrain.GetTile(cell)?.GetType().Name);
                        Assert.IsFalse(terrain.HasTile(cell + (sr.sprite.pivot.y > 0 ? Vector3Int.down : Vector3Int.up)));
                        Assert.AreEqual("Props", sr.sortingLayerName);
                        Assert.IsNull(sr.GetComponent<Collider2D>());
                        Assert.AreEqual("Mat_PixelLitProp_Sway", sr.sharedMaterial.name);
                    }
                    if (seed != 1042) continue;
                    var layout = props.Select(sr => sr.name + sr.transform.position).ToArray();
                    if (initial == null) initial = layout;
                    else CollectionAssert.AreEqual(initial, layout);
                }
                Assert.AreEqual(8, seen.Count);
                data.Update();
                data.FindProperty("minX").intValue = -32;
                data.FindProperty("maxX").intValue = 31;
                data.FindProperty("minY").intValue = -68;
                data.FindProperty("tier1BaseBoundaryY").intValue = -13;
                data.FindProperty("tier2BaseBoundaryY").intValue = -40;
                data.ApplyModifiedPropertiesWithoutUndo();
                generator.GetType().GetMethod("GenerateMap").Invoke(generator, new object[] { 1042 });
                Assert.AreEqual(new Vector2(-32, -68), polygon.points[0]);
                Assert.AreEqual(new Vector2(32, 13), polygon.points[2]);
                foreach (int x in new[] { -19, 0, 19 })
                    for (int y = -58; y < -4; y++)
                        Assert.IsTrue(Enumerable.Range(x - 6, 13).Any(i => !terrain.HasTile(new Vector3Int(i, y))));
                var sub = (Transform)data.FindProperty("submarineSpot").objectReferenceValue;
                Assert.That(sub.position.y, Is.InRange(-63f, -60f));
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                Shader.SetGlobalTexture(tex, previous);
                Shader.SetGlobalVector(bounds, oldBounds);
            }
        }
    }
}
