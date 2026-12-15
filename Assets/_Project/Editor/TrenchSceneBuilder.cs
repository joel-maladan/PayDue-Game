using System;
using System.Collections.Generic;
using System.IO;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PayDue.EditorTools
{
    /// <summary>
    /// Builder The Trench (dungeon grid acak) dan scene Pantai.
    ///
    /// - Scene TheTrench.unity hanya berisi sistem (kapal selam, kamera, HUD, puzzle, cutscene, TrenchGame).
    ///   Denah dungeon dibuat SAAT MAIN oleh TrenchGame dari prefab template, jadi scene aman dibangun ulang.
    /// - Template ruangan & pickup disimpan sebagai prefab di Prefabs/Trench. Prefab yang sudah ada TIDAK ditimpa
    ///   oleh "Build The Trench", jadi boleh diedit manual di Unity. Pakai menu "Rebuild Room Templates" untuk
    ///   membuat ulang semuanya dari kode (edit manual hilang).
    ///
    /// Aturan template: semua ruangan berukuran sama (interior 36x20), pintu di tengah tiap sisi. Keempat pintu
    /// dan RewardPoint harus saling terjangkau, karena pintu mana yang terbuka ditentukan acak.
    /// Menu: Tools/PayDue/Trench/...
    /// </summary>
    public static class TrenchSceneBuilder
    {
        private const string TrenchScenePath = "Assets/_Project/Scenes/TheTrench.unity";
        private const string PantaiScenePath = "Assets/_Project/Scenes/Pantai.unity";
        private const string DataFolder = "Assets/_Project/DaTA/Trench";
        private const string ConfigPath = DataFolder + "/TrenchConfig.asset";
        private const string PhysicsMaterialPath = DataFolder + "/PM_Submarine.physicsMaterial2D";
        private const string FxMaterialPath = DataFolder + "/M_TrenchFx.mat";
        private const string ArtFolder = "Assets/_Project/Art/Trench/Placeholder";
        private const string SubSpritePath = "Assets/_Project/Art/Environment/spr_kapal_selam_spot.png";
        private const string AcepSpritePath = "Assets/_Project/Art/spr_player_acep.png";
        private const string RoomPrefabFolder = "Assets/_Project/Prefabs/Trench/Rooms";
        private const string PickupPrefabFolder = "Assets/_Project/Prefabs/Trench/Pickups";

        // Ukuran ruangan (semua template sama).
        private static readonly Vector2 Interior = new Vector2(36f, 20f);
        private const float WallThickness = 2f;
        private const float DoorGap = 4f;
        private const float ArrivalInset = 3.5f; // dari pusat slot ke dalam ruangan
        private const float RoomOrtho = 5.625f;

        private static readonly Color BgColor = new Color(0.05f, 0.09f, 0.12f, 1f);
        private static readonly Color BossBgColor = new Color(0.08f, 0.05f, 0.1f, 1f);
        private static readonly Color WallColor = new Color(0.24f, 0.29f, 0.32f, 1f);
        private static readonly Color CrackedColor = new Color(0.29f, 0.31f, 0.31f, 1f);
        private static readonly Color CrackLineColor = new Color(0.1f, 0.11f, 0.12f, 1f);
        private static readonly Color RockColor = new Color(0.2f, 0.24f, 0.27f, 1f);
        private static readonly Color DoorColor = new Color(0.45f, 0.9f, 1f, 1f);

        private static readonly Dictionary<TrenchShapes.Shape, Sprite> Sprites = new Dictionary<TrenchShapes.Shape, Sprite>();
        private static Material fxMaterial;
        private static Font labelFont;

        // ───────────────────────────── MENU ─────────────────────────────

        [MenuItem("Tools/PayDue/Trench/Build The Trench")]
        private static void BuildTrenchMenu()
        {
            if (!EditorUtility.DisplayDialog("Build The Trench",
                    "Scene TheTrench.unity akan DIBANGUN ULANG dari kode.\n" +
                    "Prefab template ruangan yang sudah ada TIDAK ditimpa (hanya yang belum ada yang dibuat). Lanjut?",
                    "Bangun", "Batal")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(BuildTrench(false));
        }

        [MenuItem("Tools/PayDue/Trench/Rebuild Room Templates (timpa prefab)")]
        private static void RebuildTemplatesMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild Room Templates",
                    "SEMUA prefab template ruangan & pickup di " + RoomPrefabFolder + " dan " + PickupPrefabFolder +
                    " akan DITIMPA dari kode (edit manual hilang), lalu scene TheTrench dibangun ulang. Lanjut?",
                    "Timpa", "Batal")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(BuildTrench(true));
        }

        [MenuItem("Tools/PayDue/Trench/Build Pantai Scene")]
        private static void BuildPantaiMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Debug.Log(BuildPantai());
        }

        // ───────────────────────────── THE TRENCH ─────────────────────────────

        public static string BuildTrench(bool overwriteTemplates)
        {
            PrepareAssets();
            TrenchConfig config = EnsureConfig();
            PhysicsMaterial2D subMaterial = EnsurePhysicsMaterial();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            TemplateSet templates = EnsureTemplates(overwriteTemplates);

            Transform roomsRoot = new GameObject("Rooms").transform;

            SubmarineController sub = BuildSubmarine(Vector3.zero, subMaterial);

            Camera cam = BuildCamera(sub.transform.position, out CinemachineCamera vcam, out CinemachineConfiner2D confiner);
            vcam.Follow = sub.transform;

            GameObject globalLightGo = new GameObject("GlobalLight2D");
            Light2D global = globalLightGo.AddComponent<Light2D>();
            global.lightType = Light2D.LightType.Global;
            global.intensity = 0.7f;
            global.color = new Color(0.62f, 0.8f, 0.95f, 1f);
            SetLightLayers(global);

            GameObject systems = new GameObject("Systems");
            GameObject fxGo = new GameObject("TrenchFx");
            fxGo.transform.SetParent(systems.transform, false);
            fxGo.AddComponent<TrenchFxMaterial>().EditorSetup(fxMaterial);

            GameObject audioGo = new GameObject("TrenchAudio");
            audioGo.transform.SetParent(systems.transform, false);
            audioGo.AddComponent<TrenchAudio>();

            GameObject hudGo = new GameObject("TrenchHUD");
            hudGo.AddComponent<TrenchHUD>();

            GameObject puzzleGo = new GameObject("KeyPuzzle");
            TrenchKeyPuzzleUI puzzle = puzzleGo.AddComponent<TrenchKeyPuzzleUI>();

            List<FishData> rankC = LoadRankCFish();
            GameObject explosionGo = new GameObject("ExplosionSequence");
            TrenchExplosionSequence explosion = explosionGo.AddComponent<TrenchExplosionSequence>();
            explosion.EditorSetup(null, null, rankC); // pintu & mata boss diisi TrenchGame saat ruang boss dibuat

            GameObject es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>();

            GameObject gameGo = new GameObject("TrenchGame");
            TrenchGame game = gameGo.AddComponent<TrenchGame>();
            game.EditorSetup(config, sub, vcam, confiner, roomsRoot, templates.Start, templates.Boss, templates.Normal.ToArray(),
                templates.Key, templates.Hull, templates.Fish, rankC, puzzle, explosion);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, TrenchScenePath)) return "[TrenchSceneBuilder] GAGAL menyimpan " + TrenchScenePath;
            EnsureInBuildSettings(TrenchScenePath, "Ending");
            return $"[TrenchSceneBuilder] TheTrench dibangun ulang ({templates.Normal.Count} template ruang biasa, " +
                   $"{templates.Created} prefab baru dibuat). Denah dungeon diacak saat Play.";
        }

        // ───────────────────────────── TEMPLATE ─────────────────────────────

        private sealed class TemplateSet
        {
            public TrenchRoom Start;
            public TrenchRoom Boss;
            public readonly List<TrenchRoom> Normal = new List<TrenchRoom>();
            public TrenchKeyPickup Key;
            public TrenchHullPickup Hull;
            public TrenchFishSchool Fish;
            public int Created;
        }

        private sealed class RoomDef
        {
            public string Name;
            public TrenchRoomTheme Theme;
            public int Tier;
            public Vector2 Reward;
            public string Label;
            public Action<Transform> Build;
        }

        private static TemplateSet EnsureTemplates(bool overwrite)
        {
            EnsureFolder(RoomPrefabFolder);
            EnsureFolder(PickupPrefabFolder);
            var set = new TemplateSet();

            set.Start = EnsurePrefab(RoomPrefabFolder + "/Room_Start.prefab", overwrite, BuildStartRoom, set);
            set.Boss = EnsurePrefab(RoomPrefabFolder + "/Room_Boss.prefab", overwrite, BuildBossRoom, set);
            foreach (RoomDef def in NormalRoomDefs())
            {
                RoomDef d = def;
                set.Normal.Add(EnsurePrefab($"{RoomPrefabFolder}/Room_{d.Name}.prefab", overwrite, () => BuildNormalRoom(d), set));
            }

            set.Key = EnsurePrefab(PickupPrefabFolder + "/Pickup_Key.prefab", overwrite, BuildKeyPickup, set);
            set.Hull = EnsurePrefab(PickupPrefabFolder + "/Pickup_Hull.prefab", overwrite, BuildHullPickup, set);
            set.Fish = EnsurePrefab(PickupPrefabFolder + "/Pickup_FishSchool.prefab", overwrite, BuildFishSchool, set);

            // Template ruang biasa buatan tim (prefab lain di folder Rooms) ikut dipakai.
            foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { RoomPrefabFolder }))
            {
                TrenchRoom room = AssetDatabase.LoadAssetAtPath<TrenchRoom>(AssetDatabase.GUIDToAssetPath(guid));
                if (room != null && room.Kind == TrenchTemplateKind.Normal && !set.Normal.Contains(room)) set.Normal.Add(room);
            }
            return set;
        }

        private static T EnsurePrefab<T>(string path, bool overwrite, Func<T> build, TemplateSet set) where T : Component
        {
            if (!overwrite)
            {
                T existing = AssetDatabase.LoadAssetAtPath<T>(path);
                if (existing != null) return existing;
            }

            T instance = build();
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(instance.gameObject, path);
            Object.DestroyImmediate(instance.gameObject);
            set.Created++;
            return saved.GetComponent<T>();
        }

        /// <summary>Sembilan template: 3 tier x (aman/arus, ranjau, campuran/arus).</summary>
        private static IEnumerable<RoomDef> NormalRoomDefs()
        {
            // Pintu ada di (0, ±11) dan (±19, 0); titik muncul di (0, ±7.5) dan (±15.5, 0). Jauhkan hazard dari sana.
            yield return new RoomDef
            {
                Name = "Gua_Tenang", Theme = TrenchRoomTheme.Aman, Tier = 1, Reward = new Vector2(-13f, -6.5f),
                Label = "GUA TENANG",
                Build = r =>
                {
                    Solid(r, "Rock_A", new Vector2(-9f, 5f), new Vector2(4f, 3f));
                    Solid(r, "Rock_B", new Vector2(9f, 5f), new Vector2(4f, 3f));
                    Solid(r, "Rock_C", new Vector2(-9f, -5f), new Vector2(4f, 3f));
                    Solid(r, "Rock_D", new Vector2(9f, -5f), new Vector2(4f, 3f));
                },
            };
            yield return new RoomDef
            {
                Name = "Arus_Landai", Theme = TrenchRoomTheme.Arus, Tier = 1, Reward = new Vector2(-13f, -7f),
                Label = "ARUS LANDAI",
                Build = r =>
                {
                    Current(r, "Current_Down", new Vector2(-8f, 0f), new Vector2(5f, 20f), Vector2.down, false);
                    Current(r, "Current_Up", new Vector2(8f, 0f), new Vector2(5f, 20f), Vector2.up, false);
                    Solid(r, "Rock_A", new Vector2(0f, 4f), new Vector2(3f, 2f));
                    Solid(r, "Rock_B", new Vector2(13f, 6f), new Vector2(3f, 3f));
                    RoomLabel(r, "Arus biasa: mendorong, tidak merusak", new Vector2(0f, -9f));
                },
            };
            yield return new RoomDef
            {
                Name = "Ranjau_Sedikit", Theme = TrenchRoomTheme.Ranjau, Tier = 1, Reward = new Vector2(13f, -7f),
                Label = "RANJAU",
                Build = r =>
                {
                    Vector2[] mines = { new Vector2(-10f, 5f), new Vector2(-6f, -5f), new Vector2(6f, 5f), new Vector2(10f, -4.5f), new Vector2(-12f, -2.5f), new Vector2(12f, 3f) };
                    for (int i = 0; i < mines.Length; i++) FloatingMine(r, i, mines[i]);
                    RoomLabel(r, "Ranjau melayang: jangan disentuh", new Vector2(0f, -9f));
                },
            };
            yield return new RoomDef
            {
                Name = "Arus_Deras", Theme = TrenchRoomTheme.Arus, Tier = 2, Reward = new Vector2(14f, 6f),
                Label = "ARUS DERAS",
                Build = r =>
                {
                    Current(r, "Current_Up", new Vector2(-8f, 0f), new Vector2(5f, 20f), Vector2.up, false);
                    Current(r, "Current_Strong", new Vector2(7f, 0f), new Vector2(5f, 20f), Vector2.down, true);
                    Solid(r, "Shelter", new Vector2(13f, -6f), new Vector2(3f, 4f));
                    RoomLabel(r, "Arus KENCANG: boost menyeberang!", new Vector2(7f, 9f));
                },
            };
            yield return new RoomDef
            {
                Name = "Ranjau_Ladang", Theme = TrenchRoomTheme.Ranjau, Tier = 2, Reward = new Vector2(12f, -6.5f),
                Label = "LADANG RANJAU",
                Build = r =>
                {
                    Vector2[] mines =
                    {
                        new Vector2(8f, -3f), new Vector2(8f, -7.5f), new Vector2(11f, -3.5f), new Vector2(14.5f, -3.5f),
                        new Vector2(11.5f, -9f), new Vector2(15.5f, -7f), new Vector2(-5f, 6f), new Vector2(-12f, 6f),
                        new Vector2(4f, 4f), new Vector2(-3f, -5f),
                    };
                    for (int i = 0; i < mines.Length; i++) FloatingMine(r, i, mines[i]);
                    SensorMine(r, 0, new Vector2(-9f, 0f));
                    SensorMine(r, 1, new Vector2(6f, 7f));
                    RoomLabel(r, "Ranjau sensor: lewati cepat!", new Vector2(-9f, -9f));
                },
            };
            yield return new RoomDef
            {
                Name = "Campuran_Arus_Ranjau", Theme = TrenchRoomTheme.Campuran, Tier = 2, Reward = new Vector2(14f, -7f),
                Label = "ARUS + RANJAU",
                Build = r =>
                {
                    Current(r, "Current_Up", new Vector2(0f, 0f), new Vector2(14f, 20f), Vector2.up, false);
                    Vector2[] mines = { new Vector2(-4f, 4f), new Vector2(-3f, -4f), new Vector2(1f, 1f), new Vector2(4f, 6f), new Vector2(4f, -3f) };
                    for (int i = 0; i < mines.Length; i++) FloatingMine(r, i, mines[i]);
                    SensorMine(r, 0, new Vector2(12f, -5f));
                    Solid(r, "Rock", new Vector2(-12f, 6f), new Vector2(3f, 3f));
                },
            };
            yield return new RoomDef
            {
                Name = "Arus_Pusaran", Theme = TrenchRoomTheme.Arus, Tier = 3, Reward = new Vector2(14f, -7f),
                Label = "PUSARAN",
                Build = r =>
                {
                    Current(r, "Current_StrongDown", new Vector2(-7f, 0f), new Vector2(4f, 20f), Vector2.down, true);
                    Current(r, "Current_StrongUp", new Vector2(7f, 0f), new Vector2(4f, 20f), Vector2.up, true);
                    Solid(r, "Rock_A", new Vector2(0f, 3.5f), new Vector2(2f, 2f));
                    Solid(r, "Rock_B", new Vector2(0f, -3.5f), new Vector2(2f, 2f));
                    Solid(r, "Shelter", new Vector2(14f, -3.5f), new Vector2(4f, 1.5f));
                    RoomLabel(r, "Dua arus kencang: atur jeda boost!", new Vector2(0f, 9f));
                },
            };
            yield return new RoomDef
            {
                Name = "Ranjau_Sensor", Theme = TrenchRoomTheme.Ranjau, Tier = 3, Reward = new Vector2(-14f, -7f),
                Label = "SARANG SENSOR",
                Build = r =>
                {
                    SensorMine(r, 0, new Vector2(-10f, 0f));
                    SensorMine(r, 1, new Vector2(10f, 0f));
                    SensorMine(r, 2, new Vector2(0f, 4f));
                    SensorMine(r, 3, new Vector2(0f, -4f));
                    Vector2[] mines =
                    {
                        new Vector2(-5f, 6f), new Vector2(5f, 6f), new Vector2(-5f, -6f), new Vector2(5f, -6f),
                        new Vector2(-12f, -5f), new Vector2(-16f, -4.5f), new Vector2(-11f, -8.5f), new Vector2(14f, 6f),
                    };
                    for (int i = 0; i < mines.Length; i++) FloatingMine(r, i, mines[i]);
                },
            };
            yield return new RoomDef
            {
                Name = "Campuran_Neraka", Theme = TrenchRoomTheme.Campuran, Tier = 3, Reward = new Vector2(-14f, 8f),
                Label = "NERAKA ARUS",
                Build = r =>
                {
                    Current(r, "Current_StrongRight", new Vector2(0f, 4.5f), new Vector2(36f, 3f), Vector2.right, true);
                    SensorMine(r, 0, new Vector2(-10f, -4f));
                    SensorMine(r, 1, new Vector2(10f, -4f));
                    Vector2[] mines = { new Vector2(-5f, 0f), new Vector2(5f, -1f), new Vector2(2f, -4.5f), new Vector2(-11f, 8.5f), new Vector2(8f, 8f) };
                    for (int i = 0; i < mines.Length; i++) FloatingMine(r, i, mines[i]);
                    RoomLabel(r, "Arus kencang ke kanan: boost menembusnya!", new Vector2(4f, 8.8f));
                },
            };
        }

        private static TrenchRoom BuildNormalRoom(RoomDef def)
        {
            TrenchRoom room = RoomShell("Room_" + def.Name, BgColor, out PolygonCollider2D bounds, out Transform spawn, out TrenchDoorSlot[] slots);
            RoomLabel(room.transform, $"{def.Label}  ·  tier {def.Tier}", new Vector2(-12f, 9.2f));
            def.Build(room.transform);

            Transform reward = new GameObject("RewardPoint").transform;
            reward.SetParent(room.transform, false);
            reward.localPosition = def.Reward;

            room.EditorSetup(TrenchTemplateKind.Normal, def.Theme, def.Tier, bounds, RoomOrtho, spawn, reward, slots, null);
            return room;
        }

        private static TrenchRoom BuildStartRoom()
        {
            TrenchRoom room = RoomShell("Room_Start", BgColor, out PolygonCollider2D bounds, out Transform spawn, out TrenchDoorSlot[] slots);
            RoomLabel(room.transform, "RUANG AWAL (aman)", new Vector2(0f, 3f));
            Solid(room.transform, "Rock_A", new Vector2(-10f, 5f), new Vector2(3f, 2f));
            Solid(room.transform, "Rock_B", new Vector2(10f, -5f), new Vector2(3f, 2f));
            Solid(room.transform, "Rock_C", new Vector2(-9f, -6f), new Vector2(2f, 2f));
            room.gameObject.AddComponent<TrenchTutorialSequence>();
            room.EditorSetup(TrenchTemplateKind.Start, TrenchRoomTheme.Aman, 0, bounds, RoomOrtho, spawn, spawn, slots, null);
            return room;
        }

        private static TrenchRoom BuildBossRoom()
        {
            TrenchRoom room = RoomShell("Room_Boss", BossBgColor, out PolygonCollider2D bounds, out Transform spawn, out TrenchDoorSlot[] slots);
            spawn.localPosition = new Vector3(0f, -4f, 0f);
            RoomLabel(room.transform, "RUANG BOSS (aman)", new Vector2(-12f, 9.2f));
            Solid(room.transform, "Pillar_L", new Vector2(-9f, 2f), new Vector2(2f, 6f), new Color(0.2f, 0.16f, 0.22f, 1f));
            Solid(room.transform, "Pillar_R", new Vector2(9f, 2f), new Vector2(2f, 6f), new Color(0.2f, 0.16f, 0.22f, 1f));
            TrenchDoor door = BossDoor(room.transform, new Vector2(0f, 2.5f));
            room.EditorSetup(TrenchTemplateKind.Boss, TrenchRoomTheme.Aman, 0, bounds, RoomOrtho, spawn, spawn, slots, door);
            return room;
        }

        /// <summary>Kerangka ruangan: latar, dinding dengan celah di tengah tiap sisi, 4 slot pintu, batas kamera, spawn.</summary>
        private static TrenchRoom RoomShell(string name, Color bg, out PolygonCollider2D bounds, out Transform spawn, out TrenchDoorSlot[] slots)
        {
            GameObject go = new GameObject(name);
            TrenchRoom room = go.AddComponent<TrenchRoom>();
            Transform t = go.transform;

            Vector2 h = Interior * 0.5f;
            const float w = WallThickness;
            float gapHalf = DoorGap * 0.5f;
            Rect(t, "Background", Vector2.zero, Interior + new Vector2(w * 2f, w * 2f), bg, "Background", 0);

            // Dinding atas/bawah: dua potong dari pojok ke celah pintu.
            float hLen = h.x + w - gapHalf;
            float hCenter = gapHalf + hLen * 0.5f;
            float yWall = h.y + w * 0.5f;
            Solid(t, "Wall_Top_L", new Vector2(-hCenter, yWall), new Vector2(hLen, w), WallColor);
            Solid(t, "Wall_Top_R", new Vector2(hCenter, yWall), new Vector2(hLen, w), WallColor);
            Solid(t, "Wall_Bottom_L", new Vector2(-hCenter, -yWall), new Vector2(hLen, w), WallColor);
            Solid(t, "Wall_Bottom_R", new Vector2(hCenter, -yWall), new Vector2(hLen, w), WallColor);

            // Dinding kiri/kanan: dua potong dari celah ke dinding atas/bawah.
            float vLen = h.y - gapHalf;
            float vCenter = gapHalf + vLen * 0.5f;
            float xWall = h.x + w * 0.5f;
            Solid(t, "Wall_Left_T", new Vector2(-xWall, vCenter), new Vector2(w, vLen), WallColor);
            Solid(t, "Wall_Left_B", new Vector2(-xWall, -vCenter), new Vector2(w, vLen), WallColor);
            Solid(t, "Wall_Right_T", new Vector2(xWall, vCenter), new Vector2(w, vLen), WallColor);
            Solid(t, "Wall_Right_B", new Vector2(xWall, -vCenter), new Vector2(w, vLen), WallColor);

            slots = new[]
            {
                DoorSlot(t, TrenchDir.Up, new Vector2(0f, yWall)),
                DoorSlot(t, TrenchDir.Right, new Vector2(xWall, 0f)),
                DoorSlot(t, TrenchDir.Down, new Vector2(0f, -yWall)),
                DoorSlot(t, TrenchDir.Left, new Vector2(-xWall, 0f)),
            };

            GameObject boundsGo = new GameObject("CameraBounds");
            boundsGo.transform.SetParent(t, false);
            boundsGo.layer = 2; // Ignore Raycast
            bounds = boundsGo.AddComponent<PolygonCollider2D>();
            bounds.isTrigger = true;
            Vector2 b = h + new Vector2(1f, 1f);
            bounds.pathCount = 1;
            bounds.SetPath(0, new[] { new Vector2(-b.x, -b.y), new Vector2(b.x, -b.y), new Vector2(b.x, b.y), new Vector2(-b.x, b.y) });

            GameObject spawnGo = new GameObject("Spawn");
            spawnGo.transform.SetParent(t, false);
            spawn = spawnGo.transform;
            return room;
        }

        /// <summary>
        /// Slot pintu di celah dinding: Plug (dinding biasa), Cracked (dinding retak), Door (pintu terbuka + trigger),
        /// Backstop (penahan di balik pintu), Arrival (titik muncul di dalam ruangan).
        /// </summary>
        private static TrenchDoorSlot DoorSlot(Transform room, TrenchDir dir, Vector2 pos)
        {
            bool horizontalWall = dir == TrenchDir.Up || dir == TrenchDir.Down;
            Vector2 size = horizontalWall ? new Vector2(DoorGap, WallThickness) : new Vector2(WallThickness, DoorGap);
            Vector2 outward = new Vector2(dir.Dx(), dir.Dy());

            GameObject go = new GameObject("Slot_" + dir);
            go.transform.SetParent(room, false);
            go.transform.localPosition = pos;
            TrenchDoorSlot slot = go.AddComponent<TrenchDoorSlot>();

            GameObject plug = Solid(go.transform, "Plug", Vector2.zero, size, WallColor);

            // Dinding retak: warna sedikit beda + garis retakan. Sengaja samar.
            // Collider di objek tanpa scale supaya garis retakan (anak) tidak ikut gepeng.
            GameObject cracked = Group(go.transform, "Cracked");
            cracked.AddComponent<BoxCollider2D>().size = size;
            cracked.AddComponent<TrenchCrackedWall>().EditorSetup(slot);
            Rect(cracked.transform, "Body", Vector2.zero, size, CrackedColor, "Terrain", 0);
            for (int i = 0; i < 3; i++)
            {
                float offset = (i - 1) * DoorGap * 0.27f;
                Vector2 p = horizontalWall ? new Vector2(offset, 0f) : new Vector2(0f, offset);
                GameObject line = Rect(cracked.transform, "Crack" + i, p, new Vector2(0.1f, 1.5f), CrackLineColor, "Terrain", 1);
                line.transform.localRotation = Quaternion.Euler(0f, 0f, (horizontalWall ? 0f : 90f) + 25f + i * 55f);
            }

            GameObject door = Group(go.transform, "Door");
            BoxCollider2D trigger = door.AddComponent<BoxCollider2D>();
            trigger.isTrigger = true;
            trigger.size = size;
            door.AddComponent<TrenchPassage>().EditorSetup(slot);
            Vector2 frameSize = horizontalWall ? new Vector2(DoorGap + 0.4f, 0.35f) : new Vector2(0.35f, DoorGap + 0.4f);
            Rect(door.transform, "Glow", Vector2.zero, size, new Color(DoorColor.r, DoorColor.g, DoorColor.b, 0.18f), "Props", 2);
            Rect(door.transform, "Frame", -outward * (WallThickness * 0.5f), frameSize, new Color(DoorColor.r, DoorColor.g, DoorColor.b, 0.85f), "Props", 5);
            GameObject arrow = Rect(door.transform, "Arrow", Vector2.zero, new Vector2(0.9f, 0.9f), Color.white, "Props", 6, TrenchShapes.Shape.Triangle);
            arrow.transform.localRotation = Quaternion.Euler(0f, 0f, ArrowAngle(dir));

            // Penahan di luar celah (kalau pindah ruangan ditolak, kapal tidak keluar peta).
            Vector2 backSize = horizontalWall ? new Vector2(DoorGap + 2f, 1f) : new Vector2(1f, DoorGap + 2f);
            Solid(go.transform, "Backstop", outward * (WallThickness * 0.5f + 0.5f), backSize, WallColor);

            GameObject arrival = new GameObject("Arrival");
            arrival.transform.SetParent(go.transform, false);
            arrival.transform.localPosition = -outward * ArrivalInset;

            slot.EditorSetup(dir, plug, cracked, door, arrival.transform);
            return slot;
        }

        private static float ArrowAngle(TrenchDir dir)
        {
            // Sprite segitiga menunjuk ke atas.
            switch (dir)
            {
                case TrenchDir.Up: return 0f;
                case TrenchDir.Right: return -90f;
                case TrenchDir.Down: return 180f;
                default: return 90f;
            }
        }

        private static TrenchDoor BossDoor(Transform parent, Vector2 pos)
        {
            GameObject go = new GameObject("Door_Boss");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            BoxCollider2D col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(9f, 4.5f);

            GameObject visualGo = Group(go.transform, "Visual");
            Transform visual = visualGo.transform;
            Rect(visual, "Body", Vector2.zero, new Vector2(9.4f, 3.6f), new Color(0.22f, 0.17f, 0.24f, 1f), "Props", 4);
            Rect(visual, "Gap", Vector2.zero, new Vector2(0.25f, 3.6f), new Color(0.02f, 0.02f, 0.03f, 1f), "Props", 5);

            SpriteRenderer[] slots = new SpriteRenderer[TrenchRun.TotalKeys];
            for (int i = 0; i < slots.Length; i++)
            {
                TrenchBranch b = (TrenchBranch)i;
                Vector2 p = new Vector2((i - 1) * 2.9f, 0f);
                Rect(visual, "SlotFrame_" + b, p, new Vector2(1.7f, 1.7f), new Color(0.05f, 0.06f, 0.07f, 1f), "Props", 6);
                slots[i] = Rect(visual, "Slot_" + b, p, new Vector2(1.3f, 1.3f), new Color(0.08f, 0.1f, 0.12f, 1f), "Props", 7, TrenchShapes.KeyShape(b))
                    .GetComponent<SpriteRenderer>();
            }

            GameObject seal = Group(go.transform, "Seal");
            Rect(seal.transform, "SealBar", new Vector2(0f, 1.45f), new Vector2(9.4f, 0.25f), new Color(0.75f, 0.6f, 0.3f, 1f), "Props", 8);
            Rect(seal.transform, "SealBar2", new Vector2(0f, -1.45f), new Vector2(9.4f, 0.25f), new Color(0.75f, 0.6f, 0.3f, 1f), "Props", 8);

            SpriteRenderer[] eyes = new SpriteRenderer[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject eye = Rect(go.transform, "BossEye" + i, new Vector2(i == 0 ? -0.55f : 0.55f, 0.35f), new Vector2(0.42f, 0.42f),
                    new Color(1f, 0.15f, 0.1f, 0f), "ForegroundVFX", 30, TrenchShapes.Shape.Circle);
                SpriteRenderer sr = eye.GetComponent<SpriteRenderer>();
                sr.sharedMaterial = fxMaterial;
                eyes[i] = sr;
            }

            Label(go.transform, "PINTU BOSS", new Vector2(0f, -2.6f), 0.7f, new Color(1f, 0.82f, 0.4f, 1f));

            TrenchDoor door = go.AddComponent<TrenchDoor>();
            door.EditorSetup(seal, slots, visual, eyes);
            return door;
        }

        // ───────────────────────────── PICKUP ─────────────────────────────

        private static TrenchKeyPickup BuildKeyPickup()
        {
            const TrenchBranch branch = TrenchBranch.Arus;
            Color c = TrenchShapes.BranchColor(branch);
            GameObject go = new GameObject("Pickup_Key");
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.9f;

            GameObject visual = Group(go.transform, "Visual");
            GameObject glow = Rect(visual.transform, "Glow", Vector2.zero, new Vector2(1.8f, 1.8f), new Color(c.r, c.g, c.b, 0.3f), "Props", 9, TrenchShapes.Shape.Circle);
            glow.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
            GameObject shape = Rect(visual.transform, "Shape", Vector2.zero, new Vector2(1.2f, 1.2f), c, "Props", 10, TrenchShapes.KeyShape(branch));
            shape.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;

            TrenchKeyPickup key = go.AddComponent<TrenchKeyPickup>();
            key.EditorSetup(branch, visual, shape.GetComponent<SpriteRenderer>(), glow.GetComponent<SpriteRenderer>());
            return key;
        }

        private static TrenchHullPickup BuildHullPickup()
        {
            Color green = new Color(0.4f, 1f, 0.55f, 1f);
            GameObject go = new GameObject("Pickup_Hull");
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.9f;

            GameObject visual = Group(go.transform, "Visual");
            GameObject glow = Rect(visual.transform, "Glow", Vector2.zero, new Vector2(1.9f, 1.9f), new Color(green.r, green.g, green.b, 0.25f), "Props", 9, TrenchShapes.Shape.Circle);
            glow.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
            Rect(visual.transform, "Ring", Vector2.zero, new Vector2(1.3f, 1.3f), green, "Props", 10, TrenchShapes.Shape.Ring);
            Rect(visual.transform, "PlusH", Vector2.zero, new Vector2(0.8f, 0.22f), green, "Props", 11);
            Rect(visual.transform, "PlusV", Vector2.zero, new Vector2(0.22f, 0.8f), green, "Props", 11);
            Label(visual.transform, "+HULL", new Vector2(0f, -1.2f), 0.35f, green);

            TrenchHullPickup pickup = go.AddComponent<TrenchHullPickup>();
            pickup.EditorSetup(visual);
            return pickup;
        }

        private static TrenchFishSchool BuildFishSchool()
        {
            GameObject go = new GameObject("Pickup_FishSchool");
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 1.6f;

            GameObject visual = Group(go.transform, "Visual");
            Color[] colors =
            {
                new Color(1f, 0.75f, 0.35f, 1f), new Color(0.55f, 0.85f, 1f, 1f), new Color(1f, 0.55f, 0.6f, 1f),
            };
            var fish = new Transform[6];
            for (int i = 0; i < fish.Length; i++)
            {
                GameObject f = Group(visual.transform, "Fish" + i);
                Color c = colors[i % colors.Length];
                Rect(f.transform, "Body", Vector2.zero, new Vector2(0.55f, 0.3f), c, "Entities", 5, TrenchShapes.Shape.Circle);
                GameObject tail = Rect(f.transform, "Tail", new Vector2(-0.32f, 0f), new Vector2(0.25f, 0.25f), c, "Entities", 5, TrenchShapes.Shape.Triangle);
                tail.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                fish[i] = f.transform;
            }
            Label(visual.transform, "IKAN!", new Vector2(0f, -1.6f), 0.35f, new Color(0.7f, 0.9f, 1f, 1f));

            TrenchFishSchool school = go.AddComponent<TrenchFishSchool>();
            school.EditorSetup(visual, fish);
            return school;
        }

        // ───────────────────────────── RINTANGAN ─────────────────────────────

        private static void Current(Transform parent, string name, Vector2 center, Vector2 worldSize, Vector2 dir, bool strong)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            go.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            bool vertical = Mathf.Abs(dir.y) > Mathf.Abs(dir.x);
            Vector2 local = vertical ? new Vector2(worldSize.y, worldSize.x) : worldSize; // x lokal = arah aliran

            BoxCollider2D col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = local;

            Color tint = strong ? new Color(1f, 0.3f, 0.25f, 0.22f) : new Color(0.4f, 0.8f, 1f, 0.12f);
            GameObject area = Rect(go.transform, "Area", Vector2.zero, local, tint, "Background", 5);
            area.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;

            int count = Mathf.Max(2, Mathf.FloorToInt(local.x / 3f));
            int rows = Mathf.Max(1, Mathf.FloorToInt(local.y / 4f));
            for (int i = 0; i < count; i++)
            {
                for (int r = 0; r < rows; r++)
                {
                    float x = -local.x * 0.5f + (i + 0.5f) * local.x / count;
                    float y = -local.y * 0.5f + (r + 0.5f) * local.y / rows;
                    GameObject chev = Rect(go.transform, "Chevron", new Vector2(x, y), strong ? new Vector2(1f, 1f) : new Vector2(0.7f, 0.7f),
                        strong ? new Color(1f, 0.35f, 0.3f, 0.45f) : new Color(0.6f, 0.9f, 1f, 0.25f), "Background", 6, TrenchShapes.Shape.Triangle);
                    chev.transform.localRotation = Quaternion.Euler(0f, 0f, -90f);
                    chev.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
                }
            }

            TrenchCurrentZone zone = go.AddComponent<TrenchCurrentZone>();
            zone.EditorSetup(strong, area.GetComponent<SpriteRenderer>());
        }

        private static void FloatingMine(Transform parent, int index, Vector2 pos)
        {
            GameObject go = new GameObject("FloatingMine_" + index);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.45f;

            GameObject visual = Group(go.transform, "Visual");
            Color body = new Color(0.36f, 0.38f, 0.42f, 1f);
            for (int s = 0; s < 4; s++)
            {
                GameObject spike = Rect(visual.transform, "Spike" + s, Vector2.zero, new Vector2(0.18f, 1.25f), body, "Props", 11);
                spike.transform.localRotation = Quaternion.Euler(0f, 0f, s * 45f);
            }
            Rect(visual.transform, "Body", Vector2.zero, new Vector2(0.9f, 0.9f), body, "Props", 12, TrenchShapes.Shape.Circle);
            GameObject dot = Rect(visual.transform, "Light", Vector2.zero, new Vector2(0.28f, 0.28f), new Color(1f, 0.25f, 0.2f, 1f), "Props", 13, TrenchShapes.Shape.Circle);
            dot.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;

            go.AddComponent<TrenchFloatingMine>().EditorSetup(visual, 0.8f, 1.2f, index * 0.9f);
        }

        private static void SensorMine(Transform parent, int index, Vector2 pos)
        {
            const float detect = 3f;
            const float blast = 3f;
            GameObject go = new GameObject("SensorMine_" + index);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = detect;

            GameObject range = Rect(go.transform, "Range", Vector2.zero, new Vector2(detect * 2f, detect * 2f), new Color(1f, 0.4f, 0.3f, 0.12f), "Background", 7, TrenchShapes.Shape.Ring);
            range.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
            GameObject bodyGo = Rect(go.transform, "Body", Vector2.zero, new Vector2(1f, 1f), new Color(0.55f, 0.6f, 0.65f, 1f), "Props", 12, TrenchShapes.Shape.Diamond);
            bodyGo.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;

            go.AddComponent<TrenchSensorMine>().EditorSetup(bodyGo.GetComponent<SpriteRenderer>(), range.GetComponent<SpriteRenderer>(), blast);
        }

        // ───────────────────────────── KAPAL SELAM & KAMERA ─────────────────────────────

        private static SubmarineController BuildSubmarine(Vector3 position, PhysicsMaterial2D material)
        {
            GameObject go = new GameObject("Submarine");
            go.transform.position = position;
            Rigidbody2D rb = go.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.mass = 1f;
            rb.linearDamping = 1.6f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            CircleCollider2D col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.5f;
            col.sharedMaterial = material;

            GameObject visual = Group(go.transform, "Visual");
            GameObject body = new GameObject("Body");
            body.transform.SetParent(visual.transform, false);
            SpriteRenderer sr = body.AddComponent<SpriteRenderer>();
            Sprite subSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SubSpritePath);
            if (subSprite != null)
            {
                sr.sprite = subSprite;
                const float scale = 0.6f;
                body.transform.localScale = new Vector3(scale, scale, 1f);
                body.transform.localPosition = -subSprite.bounds.center * scale; // pusatkan
            }
            else
            {
                sr.sprite = Spr(TrenchShapes.Shape.Circle);
                sr.color = new Color(1f, 0.8f, 0.3f, 1f);
                body.transform.localScale = new Vector3(1.6f, 0.9f, 1f);
            }
            sr.sortingLayerName = "Entities";
            sr.sortingOrder = 10;

            ParticleSystem boostFx = BuildBoostParticles(visual.transform);

            GameObject head = new GameObject("Headlight");
            head.transform.SetParent(visual.transform, false);
            head.transform.localPosition = new Vector3(0.8f, 0f, 0f);
            head.transform.localRotation = Quaternion.Euler(0f, 0f, -90f); // Light2D menghadap +Y lokal
            Light2D headLight = head.AddComponent<Light2D>();
            headLight.lightType = Light2D.LightType.Point;
            headLight.pointLightOuterRadius = 7f;
            headLight.pointLightInnerRadius = 0.5f;
            headLight.pointLightOuterAngle = 75f;
            headLight.pointLightInnerAngle = 35f;
            headLight.intensity = 0.9f;
            headLight.color = new Color(0.85f, 0.95f, 1f, 1f);
            SetLightLayers(headLight);

            GameObject aura = new GameObject("Aura");
            aura.transform.SetParent(go.transform, false);
            Light2D auraLight = aura.AddComponent<Light2D>();
            auraLight.lightType = Light2D.LightType.Point;
            auraLight.pointLightOuterRadius = 3f;
            auraLight.pointLightInnerRadius = 0.2f;
            auraLight.intensity = 0.5f;
            auraLight.color = new Color(0.6f, 0.85f, 1f, 1f);
            SetLightLayers(auraLight);

            SubmarineController controller = go.AddComponent<SubmarineController>();
            controller.EditorSetup(visual.transform, sr, boostFx);

            GameObject arrow = Rect(go.transform, "SonarArrow", new Vector2(0f, 1.7f), new Vector2(0.7f, 0.7f), new Color(0.45f, 1f, 0.95f, 1f), "ForegroundVFX", 20, TrenchShapes.Shape.Triangle);
            arrow.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
            GameObject wave = Rect(go.transform, "SonarWave", Vector2.zero, Vector2.one, new Color(0.45f, 1f, 0.95f, 0.6f), "ForegroundVFX", 15, TrenchShapes.Shape.Ring);
            wave.GetComponent<SpriteRenderer>().sharedMaterial = fxMaterial;
            TrenchSonar sonar = go.AddComponent<TrenchSonar>();
            sonar.EditorSetup(arrow.transform, arrow.GetComponent<SpriteRenderer>(), wave.GetComponent<SpriteRenderer>());

            return controller;
        }

        private static ParticleSystem BuildBoostParticles(Transform parent)
        {
            GameObject go = new GameObject("BoostFx");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(-0.85f, 0f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.3f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.6f, 0.9f), new Color(0.7f, 0.95f, 1f, 0.7f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 70f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 18f;
            shape.radius = 0.15f;
            shape.rotation = new Vector3(0f, -90f, 0f); // Arah emisi = -X lokal (belakang kapal)

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = fxMaterial;
            renderer.sortingLayerName = "Entities";
            renderer.sortingOrder = 9;
            return ps;
        }

        private static Camera BuildCamera(Vector3 at, out CinemachineCamera vcam, out CinemachineConfiner2D confiner)
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(at.x, at.y, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = RoomOrtho;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.04f, 0.06f, 1f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<CinemachineBrain>();
            camGo.AddComponent<CameraShake>();

            GameObject vcamGo = new GameObject("CM TrenchCamera");
            vcamGo.transform.position = new Vector3(at.x, at.y, -10f);
            vcam = vcamGo.AddComponent<CinemachineCamera>();
            LensSettings lens = LensSettings.Default;
            lens.OrthographicSize = RoomOrtho;
            lens.NearClipPlane = 0.3f;
            lens.FarClipPlane = 100f;
            vcam.Lens = lens;

            CinemachinePositionComposer composer = vcamGo.AddComponent<CinemachinePositionComposer>();
            composer.CameraDistance = 10f;
            composer.Damping = new Vector3(0.5f, 0.5f, 0f);

            confiner = vcamGo.AddComponent<CinemachineConfiner2D>();
            return cam;
        }

        // ───────────────────────────── PANTAI ─────────────────────────────

        public static string BuildPantai()
        {
            PrepareAssets();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.625f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.8f, 0.95f, 1f);
            camGo.AddComponent<AudioListener>();

            GameObject lightGo = new GameObject("GlobalLight2D");
            Light2D global = lightGo.AddComponent<Light2D>();
            global.lightType = Light2D.LightType.Global;
            global.intensity = 1f;
            global.color = new Color(1f, 0.95f, 0.88f, 1f);
            SetLightLayers(global);

            Transform world = new GameObject("Beach").transform;
            Rect(world, "Sky", new Vector2(0f, 3f), new Vector2(24f, 7f), new Color(0.6f, 0.82f, 0.96f, 1f), "Background", 0);
            Rect(world, "Sun", new Vector2(6.5f, 3.8f), new Vector2(2.2f, 2.2f), new Color(1f, 0.92f, 0.6f, 1f), "Background", 1, TrenchShapes.Shape.Circle);
            Rect(world, "Sea", new Vector2(0f, -0.2f), new Vector2(24f, 2.4f), new Color(0.15f, 0.45f, 0.7f, 1f), "Background", 2);
            Rect(world, "Foam", new Vector2(0f, -1.45f), new Vector2(24f, 0.25f), new Color(0.92f, 0.97f, 1f, 1f), "Background", 3);
            Rect(world, "Sand", new Vector2(0f, -4f), new Vector2(24f, 5f), new Color(0.93f, 0.84f, 0.6f, 1f), "Terrain", 0);
            Rect(world, "Debris_A", new Vector2(-5f, -2.6f), new Vector2(1.6f, 0.4f), new Color(0.35f, 0.3f, 0.28f, 1f), "Props", 0);
            Rect(world, "Debris_B", new Vector2(4.2f, -3.3f), new Vector2(0.9f, 0.9f), new Color(0.4f, 0.42f, 0.45f, 1f), "Props", 0, TrenchShapes.Shape.Diamond);

            Transform acep = null;
            Sprite acepSprite = AssetDatabase.LoadAssetAtPath<Sprite>(AcepSpritePath);
            if (acepSprite != null)
            {
                GameObject acepGo = new GameObject("Acep_Terdampar");
                acepGo.transform.SetParent(world, false);
                acepGo.transform.localPosition = new Vector3(0f, -3f, 0f);
                acepGo.transform.localRotation = Quaternion.Euler(0f, 0f, 88f);
                float h = acepSprite.bounds.size.y;
                float s = h > 0.01f ? 1.6f / h : 1f;
                acepGo.transform.localScale = new Vector3(s, s, 1f);
                SpriteRenderer sr = acepGo.AddComponent<SpriteRenderer>();
                sr.sprite = acepSprite;
                sr.sortingLayerName = "Entities";
                acep = acepGo.transform;
            }

            GameObject es = new GameObject("EventSystem", typeof(EventSystem));
            es.AddComponent<InputSystemUIInputModule>();

            GameObject seqGo = new GameObject("PantaiSequence");
            seqGo.AddComponent<PantaiSequence>().EditorSetup(acep);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, PantaiScenePath)) return "[TrenchSceneBuilder] GAGAL menyimpan " + PantaiScenePath;
            EnsureInBuildSettings(PantaiScenePath, "Ending");
            return "[TrenchSceneBuilder] Pantai dibangun: " + PantaiScenePath;
        }

        // ───────────────────────────── ASET ─────────────────────────────

        private static void PrepareAssets()
        {
            EnsureFolder(DataFolder);
            EnsureFolder(ArtFolder);
            labelFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            Sprites.Clear();
            foreach (TrenchShapes.Shape shape in Enum.GetValues(typeof(TrenchShapes.Shape)))
            {
                string path = $"{ArtFolder}/trench_shape_{shape.ToString().ToLowerInvariant()}.png";
                if (!File.Exists(path))
                {
                    Texture2D tex = TrenchShapes.CreateTexture(shape);
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    TextureImporter importer = (TextureImporter)AssetImporter.GetAtPath(path);
                    importer.textureType = TextureImporterType.Sprite;
                    importer.spriteImportMode = SpriteImportMode.Single;
                    importer.spritePixelsPerUnit = 64f;
                    importer.alphaIsTransparency = true;
                    importer.mipmapEnabled = false;
                    importer.filterMode = FilterMode.Bilinear;
                    importer.wrapMode = TextureWrapMode.Clamp;
                    importer.SaveAndReimport();
                }
                Sprites[shape] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }

            fxMaterial = AssetDatabase.LoadAssetAtPath<Material>(FxMaterialPath);
            if (fxMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
                fxMaterial = new Material(shader) { name = "M_TrenchFx" };
                fxMaterial.mainTexture = Sprites[TrenchShapes.Shape.Circle].texture;
                AssetDatabase.CreateAsset(fxMaterial, FxMaterialPath);
            }
        }

        private static TrenchConfig EnsureConfig()
        {
            TrenchConfig config = AssetDatabase.LoadAssetAtPath<TrenchConfig>(ConfigPath);
            if (config != null) return config;
            config = ScriptableObject.CreateInstance<TrenchConfig>();
            AssetDatabase.CreateAsset(config, ConfigPath);
            AssetDatabase.SaveAssets();
            return config;
        }

        private static PhysicsMaterial2D EnsurePhysicsMaterial()
        {
            PhysicsMaterial2D pm = AssetDatabase.LoadAssetAtPath<PhysicsMaterial2D>(PhysicsMaterialPath);
            if (pm != null) return pm;
            pm = new PhysicsMaterial2D("PM_Submarine") { bounciness = 0.35f, friction = 0f };
            AssetDatabase.CreateAsset(pm, PhysicsMaterialPath);
            return pm;
        }

        private static List<FishData> LoadRankCFish()
        {
            List<FishData> list = new List<FishData>();
            foreach (string guid in AssetDatabase.FindAssets("t:FishData"))
            {
                FishData f = AssetDatabase.LoadAssetAtPath<FishData>(AssetDatabase.GUIDToAssetPath(guid));
                // Yang fishId-nya kosong tetap dimasukkan; runtime melewatinya sampai datanya diisi.
                if (f != null && f.rank == FishRank.C) list.Add(f);
            }
            return list;
        }

        private static void EnsureInBuildSettings(string scenePath, string insertBeforeName)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    if (!scenes[i].enabled)
                    {
                        scenes[i] = new EditorBuildSettingsScene(scenePath, true);
                        EditorBuildSettings.scenes = scenes.ToArray();
                    }
                    return;
                }
            }

            int index = scenes.FindIndex(s => Path.GetFileNameWithoutExtension(s.path) == insertBeforeName);
            EditorBuildSettingsScene entry = new EditorBuildSettingsScene(scenePath, true);
            if (index < 0) scenes.Add(entry);
            else scenes.Insert(index, entry);
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // ───────────────────────────── HELPER OBJEK ─────────────────────────────

        private static Sprite Spr(TrenchShapes.Shape shape) => Sprites.TryGetValue(shape, out Sprite s) ? s : null;

        private static GameObject Group(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go;
        }

        private static GameObject Rect(Transform parent, string name, Vector2 center, Vector2 size, Color color, string layer, int order,
            TrenchShapes.Shape shape = TrenchShapes.Shape.Square)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Spr(shape);
            sr.color = color;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            return go;
        }

        private static GameObject Solid(Transform parent, string name, Vector2 center, Vector2 size, Color? color = null)
        {
            GameObject go = Rect(parent, name, center, size, color ?? RockColor, "Terrain", 0);
            go.AddComponent<BoxCollider2D>();
            return go;
        }

        private static void RoomLabel(Transform parent, string text, Vector2 pos)
        {
            Label(parent, text, pos, 0.42f, new Color(0.75f, 0.88f, 0.92f, 0.8f));
        }

        private static void Label(Transform parent, string text, Vector2 pos, float height, Color color)
        {
            GameObject go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.font = labelFont;
            tm.fontSize = 64;
            tm.characterSize = height / 6.4f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = color;
            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = labelFont.material;
            mr.sortingLayerName = "ForegroundVFX";
            mr.sortingOrder = 40;
        }

        private static void SetLightLayers(Light2D light)
        {
            SerializedObject so = new SerializedObject(light);
            SerializedProperty layers = so.FindProperty("m_ApplyToSortingLayers");
            SortingLayer[] all = SortingLayer.layers;
            layers.arraySize = all.Length;
            for (int i = 0; i < all.Length; i++) layers.GetArrayElementAtIndex(i).intValue = all[i].id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
