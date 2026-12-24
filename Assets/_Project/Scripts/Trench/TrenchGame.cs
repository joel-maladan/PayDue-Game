using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Pengendali scene The Trench. Saat scene dimuat: membuat denah dungeon acak (<see cref="TrenchDungeonLayout"/>),
    /// membuat satu salinan template ruangan per sel grid, menaruh kunci/hadiah di ruang buntu, lalu memegang satu
    /// <see cref="TrenchRun"/> (semua aturan) dan menerjemahkan hasilnya ke dunia: ruangan aktif, transisi fade,
    /// dinding retak, umpan balik terkena, respawn, target sonar, puzzle pintu boss.
    /// Komponen lain (kapal selam, pintu, pickup, rintangan, HUD) bicara ke sini, bukan ke TrenchRun langsung,
    /// kecuali untuk membaca state.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class TrenchGame : MonoBehaviour
    {
        public static TrenchGame Instance { get; private set; }

        [Header("Konfigurasi")]
        [SerializeField] private TrenchConfig config;

        [Header("Referensi Scene")]
        [SerializeField] private SubmarineController submarine;
        [SerializeField] private CinemachineCamera vcam;
        [SerializeField] private CinemachineConfiner2D confiner;
        [Tooltip("Induk semua salinan ruangan yang dibuat saat main.")]
        [SerializeField] private Transform roomsRoot;

        [Header("Template Ruangan (prefab)")]
        [SerializeField] private TrenchRoom startTemplate;
        [SerializeField] private TrenchRoom bossTemplate;
        [Tooltip("Template ruang biasa/kunci/hadiah. Dipilih sesuai tier (jarak dari start) dan tema kunci.")]
        [SerializeField] private TrenchRoom[] roomTemplates;
        [Tooltip("Jarak antar salinan ruangan di dunia (hanya satu yang aktif, jadi cukup asal tidak bertumpuk).")]
        [SerializeField] private Vector2 roomSpacing = new Vector2(80f, 50f);

        [Header("Pickup (prefab)")]
        [SerializeField] private TrenchKeyPickup keyPrefab;
        [SerializeField] private TrenchHullPickup hullPrefab;
        [SerializeField] private TrenchFishSchool fishSchoolPrefab;
        [Tooltip("Ikan rank C untuk gerombolan ikan bonus (yang fishId-nya kosong dilewati).")]
        [SerializeField] private List<FishData> bonusFishPool = new List<FishData>();

        [Header("Pintu Boss")]
        [SerializeField] private TrenchKeyPuzzleUI keyPuzzle;
        [SerializeField] private TrenchExplosionSequence explosionSequence;

        [Header("Transisi (detik, waktu nyata)")]
        [SerializeField, Min(0f)] private float roomFadeOut = 0.2f;
        [SerializeField, Min(0f)] private float roomFadeIn = 0.25f;
        [Tooltip("Jeda setelah kapal meledak sebelum layar gelap.")]
        [SerializeField, Min(0f)] private float destroyedDelay = 0.9f;
        [SerializeField, Min(0f)] private float respawnFadeOut = 0.45f;
        [SerializeField, Min(0f)] private float respawnFadeIn = 0.5f;

        private readonly Dictionary<TrenchCell, TrenchRoom> rooms = new Dictionary<TrenchCell, TrenchRoom>();
        private int inputLockCount;
        private float nextHullFullMessageTime;
        private bool bossRoomIntroShown;

        public TrenchRun Run { get; private set; }
        public TrenchDungeonLayout Layout { get; private set; }
        public TrenchConfig Config => config;
        public SubmarineController Submarine => submarine;
        public TrenchRoom ActiveRoom { get; private set; }
        public bool IsTransitioning { get; private set; }

        /// <summary>Kontrol kapal dikunci: transisi, dialog, puzzle, cutscene, atau kapal hancur.</summary>
        public bool InputLocked => IsTransitioning || inputLockCount > 0 || DialogBox.IsAnyOpen || (Run != null && Run.IsDestroyed);

        /// <summary>Ruangan baru aktif (setelah teleport, sebelum fade-in selesai).</summary>
        public event Action<TrenchRoom> RoomEntered;
        /// <summary>Progres berubah (pindah ruangan, kunci, dinding hancur, hadiah, respawn).</summary>
        public event Action StateChanged;
        public event Action<TrenchBranch> KeyPickedUp;
        /// <summary>Pesan singkat untuk HUD (mis. "Masih kurang 2 kunci").</summary>
        public event Action<string> MessageRequested;

        private void Awake()
        {
            Instance = this;
            if (config == null)
            {
                Debug.LogError("[TrenchGame] TrenchConfig belum diisi. Memakai nilai default.");
                config = ScriptableObject.CreateInstance<TrenchConfig>();
            }

            int seed = config.useFixedSeed ? config.fixedSeed : Environment.TickCount;
            Layout = TrenchDungeonLayout.Generate(config.DungeonSettings, seed);
            Run = new TrenchRun(config, Layout);
            Debug.Log($"[TrenchGame] Dungeon seed {seed}: {Layout.RoomCount} ruangan, start {Layout.Start}, boss {Layout.Boss}. " +
                      "Isi 'fixedSeed' + centang 'useFixedSeed' di TrenchConfig untuk mengulang denah ini.");

            BuildDungeon(seed);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            // Jaga-jaga: jangan pernah meninggalkan scene dengan waktu melambat.
            Time.timeScale = 1f;
        }

        private void Start()
        {
            Time.timeScale = 1f;
            if (rooms.TryGetValue(Layout.Start, out TrenchRoom start))
                ActivateRoom(start, start.SpawnPoint.position);
        }

        // Trench tidak punya HarpoonSystem: TrenchGame yang membekukan waktu selama HitStop (pemilik tunggal timeScale di scene ini).
        private bool ownsFreeze;

        private void Update()
        {
            if (HitStop.IsActive)
            {
                ownsFreeze = true;
                Time.timeScale = 0f;
            }
            else if (ownsFreeze)
            {
                ownsFreeze = false;
                Time.timeScale = 1f;
            }
        }

        // ─────────────────────── KUNCI INPUT & PESAN ───────────────────────

        public void PushInputLock() => inputLockCount++;

        public void PopInputLock() => inputLockCount = Mathf.Max(0, inputLockCount - 1);

        public void ShowMessage(string message) => MessageRequested?.Invoke(message);

        // ─────────────────────── PERPINDAHAN RUANGAN ───────────────────────

        /// <summary>Kapal masuk pintu terbuka di sisi <paramref name="dir"/> ruangan aktif.</summary>
        public void RequestMove(TrenchDir dir)
        {
            if (IsTransitioning || Run.IsDestroyed || inputLockCount > 0) return;
            if (!Run.Move(dir)) return;

            TrenchRoom next = rooms[Run.CurrentCell];
            Vector3 arrival = next.ArrivalPosition(dir.Opposite());
            StartCoroutine(TransitionRoutine(next, arrival, roomFadeOut, roomFadeIn));
        }

        /// <summary>Dinding retak ditabrak saat boost.</summary>
        public void RequestBreakWall(TrenchDoorSlot slot)
        {
            if (slot == null || IsTransitioning || Run.IsDestroyed) return;
            if (!Run.BreakHiddenWall(slot.Direction)) return;

            Vector3 at = slot.CrackedWallPosition;
            TrenchAudio.Play(TrenchSfx.ChainBreak);
            CameraShake.ShakeCamera(0.35f, 0.25f);
            SubmarineController.SpawnExplosion(at, 1.8f, new Color(0.75f, 0.7f, 0.6f, 1f));
            ShowMessage("Dinding retak hancur!\nJalan rahasia terbuka.");
            NotifyStateChanged();
        }

        // ─────────────────────── KUNCI & HADIAH ───────────────────────

        /// <summary>Kapal menyentuh kunci.</summary>
        public bool RequestPickUpKey(TrenchBranch key)
        {
            if (IsTransitioning || !Run.PickUpKey(key)) return false;
            TrenchAudio.Play(TrenchSfx.KeyPickup);
            KeyPickedUp?.Invoke(key);
            NotifyStateChanged();
            return true;
        }

        /// <summary>Kapal menyentuh pickup perbaikan hull.</summary>
        public TrenchHullRepairResult RequestHullRepair()
        {
            if (IsTransitioning) return TrenchHullRepairResult.None;
            TrenchHullRepairResult result = Run.CollectHullRepair();
            switch (result)
            {
                case TrenchHullRepairResult.Repaired:
                    TrenchAudio.Play(TrenchSfx.KeyPickup);
                    ShowMessage($"Hull diperbaiki! ({Run.Hull}/{Run.MaxHull})");
                    NotifyStateChanged();
                    break;
                case TrenchHullRepairResult.HullFull:
                    if (Time.time >= nextHullFullMessageTime)
                    {
                        nextHullFullMessageTime = Time.time + 3f;
                        ShowMessage("Hull masih penuh.\nPerbaikan ini bisa diambil nanti.");
                    }
                    break;
            }
            return result;
        }

        /// <summary>Kapal menabrak gerombolan ikan bonus. Mengembalikan jumlah ikan yang didapat.</summary>
        public int RequestFishSchool()
        {
            if (IsTransitioning) return 0;
            int count = Run.CollectFishSchool();
            if (count <= 0) return 0;

            List<FishData> pool = new List<FishData>();
            for (int i = 0; i < bonusFishPool.Count; i++)
            {
                FishData f = bonusFishPool[i];
                if (f != null && !string.IsNullOrEmpty(f.fishId)) pool.Add(f);
            }

            int stored = 0;
            PlayerInventoryManager inventory = PlayerInventoryManager.Instance;
            for (int i = 0; i < count && pool.Count > 0; i++)
            {
                FishData fish = pool[UnityEngine.Random.Range(0, pool.Count)];
                if (inventory != null && inventory.Chest.Add(fish.fishId, 1)) stored++;
            }

            TrenchAudio.Play(TrenchSfx.FishCatch);
            if (pool.Count == 0) Debug.LogWarning("[TrenchGame] bonusFishPool kosong: ikan bonus tidak masuk Chest.");
            else if (inventory == null) Debug.LogWarning("[TrenchGame] PlayerInventoryManager tidak ada (scene dibuka langsung?): ikan bonus tidak tersimpan.");

            ShowMessage(stored > 0 ? $"+{stored} ikan masuk Chest!" : $"Gerombolan ikan! (+{count})");
            NotifyStateChanged();
            return count;
        }

        // ─────────────────────── PINTU BOSS ───────────────────────

        public void RequestBossDoor()
        {
            if (IsTransitioning || InputLocked) return;
            if (!Run.CanOpenBossDoor)
            {
                ShowMessage($"Pintu tersegel. Masih kurang {Run.MissingKeyCount} kunci.");
                return;
            }

            if (Run.IsPuzzleSolved) return;
            if (keyPuzzle != null) keyPuzzle.Open();
        }

        /// <summary>Dipanggil puzzle saat ketiga kunci sudah di slotnya.</summary>
        public void OnPuzzleSolved()
        {
            NotifyStateChanged();
            if (explosionSequence != null) explosionSequence.Play();
            else Debug.LogWarning("[TrenchGame] TrenchExplosionSequence belum diisi.");
        }

        // ─────────────────────── TERKENA & RESPAWN ───────────────────────

        /// <summary>
        /// Laporan benturan/ledakan dari kapal atau rintangan. TrenchRun yang memutuskan
        /// (ruang aman dan jendela kebal diabaikan). <paramref name="pushDirection"/> = arah dorongan menjauhi sumber.
        /// </summary>
        public TrenchHitResult ReportHit(TrenchHitSource source, Vector2 pushDirection)
        {
            if (IsTransitioning) return TrenchHitResult.Ignored;

            TrenchHitResult result = Run.RegisterHit(source, Time.time);
            switch (result)
            {
                case TrenchHitResult.Damaged:
                    // Hit-stop tier sedang: ranjau lebih berat dari benturan biasa.
                    HitStop.Trigger(source == TrenchHitSource.Mine ? 0.07f : 0.04f);
                    TrenchAudio.Play(TrenchSfx.Crash);
                    submarine.PlayHitFeedback(pushDirection, config.invulnerableAfterHit);
                    break;
                case TrenchHitResult.Destroyed:
                    HitStop.Trigger(0.12f);
                    StartCoroutine(DestroyedRoutine());
                    break;
            }
            return result;
        }

        private IEnumerator DestroyedRoutine()
        {
            IsTransitioning = true;
            TrenchAudio.Play(TrenchSfx.HullDestroyed);
            submarine.PlayDestroyed();
            yield return new WaitForSecondsRealtime(destroyedDelay);

            yield return Fade(true, respawnFadeOut);

            Run.RespawnAtStart();
            TrenchRoom start = rooms[Layout.Start];
            ActivateRoom(start, start.SpawnPoint.position);
            submarine.Revive();
            NotifyStateChanged();
            ShowMessage("Kapal hancur! Kembali ke ruang awal.\nKunci & jalan rahasia tetap tersimpan.");

            yield return Fade(false, respawnFadeIn);
            IsTransitioning = false;
        }

        // ─────────────────────── SONAR ───────────────────────

        /// <summary>Transform tujuan sonar di ruangan aktif. Null kalau tidak ada.</summary>
        public Transform ResolveSonarTarget(TrenchSonarTarget target)
        {
            if (ActiveRoom == null) return null;
            switch (target.Kind)
            {
                case TrenchSonarTargetKind.Door:
                    TrenchDoorSlot slot = target.Door.HasValue ? ActiveRoom.GetSlot(target.Door.Value) : null;
                    return slot != null ? slot.transform : null;
                case TrenchSonarTargetKind.Key:
                    return ActiveRoom.SpawnedKey != null ? ActiveRoom.SpawnedKey.transform : null;
                case TrenchSonarTargetKind.BossDoor:
                    return ActiveRoom.BossDoor != null ? ActiveRoom.BossDoor.transform : null;
                default:
                    return null;
            }
        }

        // ─────────────────────── MEMBANGUN DUNGEON ───────────────────────

        private void BuildDungeon(int seed)
        {
            if (roomsRoot == null) roomsRoot = new GameObject("Rooms").transform;
            if (startTemplate == null || bossTemplate == null || roomTemplates == null || roomTemplates.Length == 0)
            {
                Debug.LogError("[TrenchGame] Template ruangan belum lengkap. Jalankan Tools/PayDue/Trench/Build The Trench.");
                return;
            }

            var rng = new System.Random(unchecked(seed * 31 + 7));
            var useCount = new Dictionary<TrenchRoom, int>();

            // Buat di bawah induk yang dimatikan supaya Awake/OnEnable komponen ruangan belum jalan sebelum dikonfigurasi.
            roomsRoot.gameObject.SetActive(false);

            foreach (TrenchCell cell in Layout.Cells)
            {
                TrenchRoomRole role = Layout.RoleOf(cell);
                TrenchRoom template = PickTemplate(cell, role, rng, useCount);
                Vector3 position = new Vector3(cell.X * roomSpacing.x, cell.Y * roomSpacing.y, 0f);
                TrenchRoom room = Instantiate(template, position, Quaternion.identity, roomsRoot);
                room.name = $"Room_{cell.X}_{cell.Y}_{role}_{template.name}";
                room.Configure(cell, Layout);
                SpawnContents(room, cell, role);
                room.gameObject.SetActive(false);
                rooms[cell] = room;

                if (role == TrenchRoomRole.Boss && room.BossDoor != null && explosionSequence != null)
                    explosionSequence.Bind(room.BossDoor.DoorVisual, room.BossDoor.BossEyes);
            }

            var lighting = FindFirstObjectByType<PixelLight2DManager>();
            if (lighting && lighting.spriteMaterial)
            {
                foreach (var sprite in roomsRoot.GetComponentsInChildren<SpriteRenderer>(true))
                    if (sprite.sharedMaterial && sprite.sharedMaterial.shader.name == "Universal Render Pipeline/2D/Sprite-Lit-Default")
                        sprite.sharedMaterial = lighting.spriteMaterial;
            }
            roomsRoot.gameObject.SetActive(true);
        }

        private TrenchRoom PickTemplate(TrenchCell cell, TrenchRoomRole role, System.Random rng, Dictionary<TrenchRoom, int> useCount)
        {
            if (role == TrenchRoomRole.Start) return startTemplate;
            if (role == TrenchRoomRole.Boss) return bossTemplate;

            int tier = Layout.TierOf(cell);
            TrenchRoomTheme? theme = null;
            if (role == TrenchRoomRole.Key)
            {
                switch (Layout.KeyAt(cell))
                {
                    case TrenchBranch.Arus: theme = TrenchRoomTheme.Arus; break;
                    case TrenchBranch.Ranjau: theme = TrenchRoomTheme.Ranjau; break;
                    default: theme = TrenchRoomTheme.Campuran; break;
                }
            }

            // Kandidat: tema cocok (kalau ruang kunci), tier paling dekat, lalu yang paling jarang dipakai.
            var candidates = new List<TrenchRoom>();
            int bestTierGap = int.MaxValue;
            int bestUse = int.MaxValue;
            for (int i = 0; i < roomTemplates.Length; i++)
            {
                TrenchRoom t = roomTemplates[i];
                if (t == null || t.Kind != TrenchTemplateKind.Normal) continue;
                if (theme.HasValue && t.Theme != theme.Value) continue;

                int gap = Mathf.Abs(t.Tier - tier);
                useCount.TryGetValue(t, out int used);
                if (gap < bestTierGap || (gap == bestTierGap && used < bestUse))
                {
                    candidates.Clear();
                    bestTierGap = gap;
                    bestUse = used;
                }
                if (gap == bestTierGap && used == bestUse) candidates.Add(t);
            }

            if (candidates.Count == 0)
            {
                Debug.LogWarning($"[TrenchGame] Tidak ada template untuk {cell} (tema {theme}, tier {tier}). Memakai template pertama.");
                candidates.Add(roomTemplates[0]);
            }

            TrenchRoom pick = candidates[rng.Next(candidates.Count)];
            useCount.TryGetValue(pick, out int count);
            useCount[pick] = count + 1;
            return pick;
        }

        private void SpawnContents(TrenchRoom room, TrenchCell cell, TrenchRoomRole role)
        {
            Transform at = room.RewardPoint;
            switch (role)
            {
                case TrenchRoomRole.Key:
                    if (keyPrefab == null) break;
                    TrenchKeyPickup key = Instantiate(keyPrefab, at.position, Quaternion.identity, room.transform);
                    key.Setup(Layout.KeyAt(cell).Value);
                    room.SpawnedKey = key;
                    break;
                case TrenchRoomRole.HullReward:
                    if (hullPrefab != null) Instantiate(hullPrefab, at.position, Quaternion.identity, room.transform);
                    break;
                case TrenchRoomRole.FishReward:
                    if (fishSchoolPrefab != null) Instantiate(fishSchoolPrefab, at.position, Quaternion.identity, room.transform);
                    break;
            }
        }

        // ─────────────────────── INTERNAL ───────────────────────

        private IEnumerator TransitionRoutine(TrenchRoom room, Vector3 spawn, float fadeOut, float fadeIn)
        {
            IsTransitioning = true;
            yield return Fade(true, fadeOut);
            ActivateRoom(room, spawn);
            NotifyStateChanged();
            yield return Fade(false, fadeIn);
            IsTransitioning = false;

            if (Run.IsInBossRoom && !bossRoomIntroShown)
            {
                bossRoomIntroShown = true;
                ShowMessage(Run.CanOpenBossDoor
                    ? "Ini dia Pintu Boss!"
                    : $"Ini ruang Pintu Boss.\nKumpulkan 3 kunci dulu ({Run.PermanentKeyCount}/{TrenchRun.TotalKeys}).");
            }
        }

        private static IEnumerator Fade(bool toBlack, float duration)
        {
            if (ScreenFader.Instance == null) yield break;
            bool done = false;
            if (toBlack) ScreenFader.Instance.FadeOut(duration, Color.black, () => done = true);
            else ScreenFader.Instance.FadeIn(duration, () => done = true);
            while (!done) yield return null;
        }

        private void ActivateRoom(TrenchRoom room, Vector3 spawn)
        {
            foreach (TrenchRoom candidate in rooms.Values)
            {
                if (candidate != room) candidate.SetActiveRoom(false);
            }
            room.ResetHazards();
            room.SetActiveRoom(true);
            ActiveRoom = room;

            submarine.Teleport(spawn);

            if (vcam != null)
            {
                vcam.Lens.OrthographicSize = room.OrthographicSize;
                vcam.PreviousStateIsValid = false; // Potong langsung, tanpa meluncur dari ruangan lama.
            }

            if (confiner != null)
            {
                confiner.BoundingShape2D = room.CameraBounds;
                confiner.InvalidateLensCache();
                confiner.InvalidateBoundingShapeCache();
            }

            RoomEntered?.Invoke(room);
        }

        private void NotifyStateChanged() => StateChanged?.Invoke();

#if UNITY_EDITOR
        /// <summary>Dipakai builder untuk mengisi referensi.</summary>
        public void EditorSetup(TrenchConfig cfg, SubmarineController sub, CinemachineCamera cam, CinemachineConfiner2D conf,
            Transform root, TrenchRoom start, TrenchRoom boss, TrenchRoom[] templates,
            TrenchKeyPickup key, TrenchHullPickup hull, TrenchFishSchool fish, List<FishData> fishPool,
            TrenchKeyPuzzleUI puzzle, TrenchExplosionSequence explosion)
        {
            config = cfg;
            submarine = sub;
            vcam = cam;
            confiner = conf;
            roomsRoot = root;
            startTemplate = start;
            bossTemplate = boss;
            roomTemplates = templates;
            keyPrefab = key;
            hullPrefab = hull;
            fishSchoolPrefab = fish;
            bonusFishPool = fishPool;
            keyPuzzle = puzzle;
            explosionSequence = explosion;
        }
#endif
    }
}
