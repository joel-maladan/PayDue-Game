using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue.Tests
{
    public class PixelLightingTests
    {
        private static readonly string[] AllBuildScenes =
        {
            "Awal",
            "OutsideShop",
            "Pantai",
            "Lapak",
            "BossArena_DarkAbyss",
            "TheTrench",
            "Ending"
        };

        private static readonly string[] LitGameplayScenes =
        {
            "Awal",
            "OutsideShop",
            "Pantai",
            "Lapak",
            "BossArena_DarkAbyss",
            "TheTrench"
        };

        [TestCase("tileset_tier1_coral_32")]
        [TestCase("tileset_tier1_coral_slopes_32")]
        public void EdgesFaceTransparentNeighboursInsideEachTile(string name)
        {
            string path = $"Assets/_Project/Art/Environment/{name}.png";
            var source = (TextureImporter)AssetImporter.GetAtPath(path);
            var secondary = source.secondarySpriteTextures;
            Assert.IsNotNull(secondary.Single(t => t.name == "_MaskTex").texture);
            var edge = secondary.Single(t => t.name == "_EdgeTex").texture;
            string edgePath = AssetDatabase.GetAssetPath(edge);
            var importer = (TextureImporter)AssetImporter.GetAtPath(edgePath);
            Assert.AreEqual(FilterMode.Point, importer.filterMode);
            Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
            Assert.IsFalse(importer.sRGBTexture || importer.mipmapEnabled || importer.alphaIsTransparency);

            var cpu = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                Assert.IsTrue(cpu.LoadImage(File.ReadAllBytes(path)));
                var pixels = cpu.GetPixels32();
                int width = cpu.width;
                Assert.IsTrue(cpu.LoadImage(File.ReadAllBytes(edgePath)));
                var edges = cpu.GetPixels32();
                Assert.AreEqual(width, cpu.width);
                Assert.AreEqual(pixels.Length, edges.Length);
                var directions = new[] { Vector2Int.right, Vector2Int.up, Vector2Int.left, Vector2Int.down };
                int step = Mathf.RoundToInt(source.spritePixelsPerUnit / 32);
                int lit = 0;
                foreach (var sprite in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
                {
                    var rect = sprite.rect;
                    for (int y = (int)rect.yMin; y < rect.yMax; ++y)
                    for (int x = (int)rect.xMin; x < rect.xMax; ++x)
                    {
                        int index = x + width * y;
                        for (int channel = 0; channel < 4; ++channel)
                        {
                            int expected = 0;
                            if (pixels[index].a > 115)
                            {
                                for (int distance = 1; distance <= 2 * step; ++distance)
                                {
                                    Vector2Int p = new Vector2Int(x, y) + directions[channel] * distance;
                                    if (!rect.Contains((Vector2)p)) break;
                                    if (pixels[p.x + width * p.y].a > 115) continue;
                                    expected = distance <= step ? 255 : 92;
                                    break;
                                }
                            }
                            if (edges[index][channel] != expected)
                                Assert.Fail($"Incorrect channel {channel} at ({x}, {y}) in {sprite.name}");
                            if (expected > 0) ++lit;
                        }
                    }
                }
                Assert.Greater(lit, 0);
            }
            finally { Object.DestroyImmediate(cpu); }
        }

        [Test]
        public void PixelLitShaderCompilesCleanly()
        {
            var shader = Shader.Find("PayDue/2D/PixelLitSprite2D");
            Assert.IsNotNull(shader, "PayDue/2D/PixelLitSprite2D shader missing.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader), "PayDue/2D/PixelLitSprite2D has compile errors.");
        }

        [TestCaseSource(nameof(AllBuildScenes))]
        public void BuildSceneUsesPixelSnappingNotUpscaleRT(string sceneName)
        {
            WithScene(sceneName, scene =>
            {
                var ppcs = FindComponentsByTypeName(scene, "PixelPerfectCamera");
                Assert.GreaterOrEqual(ppcs.Length, 1, $"{sceneName}: missing PixelPerfectCamera.");
                foreach (var ppc in ppcs)
                {
                    var so = new SerializedObject(ppc);
                    int gridSnapping = so.FindProperty("m_GridSnapping").intValue;
                    Assert.AreEqual(1, gridSnapping, $"{sceneName}: expected PixelSnapping (1), got {gridSnapping}.");
                }
            });
        }

        [TestCaseSource(nameof(LitGameplayScenes))]
        public void LitSceneHasHdrPostProcessingBloomAndProfile(string sceneName)
        {
            WithScene(sceneName, scene =>
            {
                var cameras = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<Camera>(true))
                    .Where(c => c.CompareTag("MainCamera"))
                    .ToArray();
                Assert.AreEqual(1, cameras.Length, $"{sceneName}: expected exactly 1 MainCamera.");
                Assert.IsTrue(cameras[0].allowHDR, $"{sceneName}: MainCamera.allowHDR must be enabled.");

                var ucd = cameras[0].GetComponents<Component>()
                    .FirstOrDefault(c => c != null && c.GetType().Name == "UniversalAdditionalCameraData");
                Assert.IsNotNull(ucd, $"{sceneName}: missing UniversalAdditionalCameraData.");
                Assert.IsTrue(new SerializedObject(ucd).FindProperty("m_RenderPostProcessing").boolValue,
                    $"{sceneName}: camera post-processing must be enabled.");

                var volumes = FindComponentsByTypeName(scene, "Volume");
                Assert.GreaterOrEqual(volumes.Length, 1, $"{sceneName}: missing Volume.");
                bool hasActiveBloom = false;
                foreach (var vol in volumes)
                {
                    var profileObj = new SerializedObject(vol).FindProperty("sharedProfile").objectReferenceValue;
                    if (profileObj == null) continue;
                    var componentsProp = new SerializedObject(profileObj).FindProperty("components");
                    for (int i = 0; i < componentsProp.arraySize; ++i)
                    {
                        var comp = componentsProp.GetArrayElementAtIndex(i).objectReferenceValue;
                        if (comp == null || comp.GetType().Name != "Bloom") continue;
                        var bso = new SerializedObject(comp);
                        if (bso.FindProperty("active").boolValue &&
                            bso.FindProperty("intensity.m_Value").floatValue > 0f &&
                            bso.FindProperty("threshold.m_Value").floatValue >= 0.9f)
                        {
                            hasActiveBloom = true;
                        }
                    }
                }
                Assert.IsTrue(hasActiveBloom, $"{sceneName}: missing active Bloom override in Volume profile.");

                var managers = FindComponentsByTypeName(scene, "PixelLight2DManager");
                Assert.AreEqual(1, managers.Length, $"{sceneName}: expected exactly 1 PixelLight2DManager.");
                Assert.IsNotNull(new SerializedObject(managers[0]).FindProperty("profile").objectReferenceValue,
                    $"{sceneName}: PixelLight2DManager.profile must be assigned.");
            });
        }

        [Test]
        public void AwalSceneKeepsOnlyThreeCoreLightsAndNoLegacyDuplicates()
        {
            WithScene("Awal", scene =>
            {
                var lights = FindComponentsByTypeName(scene, "Light2D");
                Assert.AreEqual(3, lights.Length, $"Awal should have 3 core Light2D, found {lights.Length}.");

                var names = lights.Select(l => l.gameObject.name).ToHashSet();
                Assert.IsTrue(names.Contains("Light_GlobalOcean"), "Missing Light_GlobalOcean.");
                Assert.IsTrue(names.Contains("Light_OverheadSunSpot"), "Missing Light_OverheadSunSpot.");
                Assert.IsTrue(names.Contains("Light_AcepDiver"), "Missing Light_AcepDiver.");

                string[] forbidden = { "Light_SunRim_Top", "Light_AcepRim", "Light_GodRay_1", "Light_GodRay_2", "Light_GodRay_3" };
                var allNames = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<Transform>(true))
                    .Select(t => t.name)
                    .ToHashSet();
                foreach (var bad in forbidden)
                    Assert.IsFalse(allNames.Contains(bad), $"Legacy light object '{bad}' should be removed from Awal.");

                var gpuLights = FindComponentsByTypeName(scene, "PixelDynamicLight2D");
                Assert.GreaterOrEqual(gpuLights.Length, 10, "Awal should have migrated GPU PixelDynamicLight2D lights.");
            });
        }

        [Test]
        public void BossArenaPrunedLight2DsAndHasCoralTilemapRim()
        {
            WithScene("BossArena_DarkAbyss", scene =>
            {
                var lights = FindComponentsByTypeName(scene, "Light2D");
                Assert.LessOrEqual(lights.Length, 12, $"BossArena Light2D count should stay pruned (<= 12), found {lights.Length}.");

                var gpuLights = FindComponentsByTypeName(scene, "PixelDynamicLight2D");
                Assert.GreaterOrEqual(gpuLights.Length, 30, "BossArena should have migrated rock/flora lights on GPU.");

                var tilemaps = scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<UnityEngine.Tilemaps.Tilemap>(true))
                    .ToArray();
                bool hasCoralTerrain = tilemaps.Any(tm =>
                {
                    var tr = tm.GetComponent<UnityEngine.Tilemaps.TilemapRenderer>();
                    if (tr == null || tr.sharedMaterial == null || tr.sharedMaterial.shader.name != "PayDue/2D/PixelLitSprite2D")
                        return false;
                    foreach (var p in tm.cellBounds.allPositionsWithin)
                    {
                        var t = tm.GetTile(p);
                        if (t != null && t.name.Contains("Coral")) return true;
                    }
                    return false;
                });
                Assert.IsTrue(hasCoralTerrain, "BossArena terrain tilemaps should use the dark coral tileset with _EdgeTex rim.");
            });
        }

        private static Component[] FindComponentsByTypeName(Scene scene, string typeName)
        {
            return scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Component>(true))
                .Where(c => c != null && c.GetType().Name == typeName)
                .ToArray();
        }

        private static void WithScene(string sceneName, System.Action<Scene> check)
        {
            string path = $"Assets/_Project/Scenes/{sceneName}.unity";
            Scene existing = SceneManager.GetSceneByPath(path);
            if (existing.IsValid() && existing.isLoaded)
            {
                check(existing);
                return;
            }

            Scene opened = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                check(opened);
            }
            finally
            {
                EditorSceneManager.CloseScene(opened, true);
            }
        }
    }
}
