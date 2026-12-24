using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Penghubung tipis antara scene dan BossBrain (Spec Bagian 6, "Keputusan implementasi").
    /// Meneruskan Time.deltaTime dan kejadian scene (intro selesai, harpoon, gauge, jala, oksigen habis)
    /// ke BossBrain, lalu menjalankan akibatnya memakai sistem yang sudah ada:
    /// FishingGaugeUI (gauge), OxygenSystem (damage, drain), CameraShake (feedback).
    /// Aturan permainan tetap di BossBrain.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class BossBrainRunner : MonoBehaviour
    {
        [Header("Konfigurasi")]
        [SerializeField] private BossConfig config;

        [Header("Referensi Scene")]
        [SerializeField] private BossIntroController intro;
        [SerializeField] private PlayerMovement player;
        [Tooltip("Kosongkan untuk memakai OxygenSystem.Instance.")]
        [SerializeField] private OxygenSystem oxygen;

        [Header("Damage ke Acep")]
        [Tooltip("Kecepatan dorongan knockback menjauhi sumber serangan.")]
        [SerializeField] private float knockbackSpeed = 7f;
        [SerializeField] private float knockbackDuration = 0.2f;

        [Header("Feedback (CameraShake yang sudah ada)")]
        [SerializeField] private float segmentShakeDuration = 0.25f;
        [SerializeField] private float segmentShakeMagnitude = 0.2f;
        [SerializeField] private float weaknessShakeDuration = 0.6f;
        [SerializeField] private float weaknessShakeMagnitude = 0.45f;

        [Header("Hit-stop (detik nyata)")]
        [SerializeField] private float hitStopSegment = 0.08f;
        [SerializeField] private float hitStopWeakness = 0.16f;
        [SerializeField] private float hitStopPlayerHit = 0.05f;
        [SerializeField] private float hitStopBounce = 0.03f;

        [Header("Gelembung Oksigen (Spec Bagian 5)")]
        [SerializeField] private BossArenaLayout arena;
        [SerializeField] private Sprite bubbleSprite;
        [SerializeField] private Material bubbleMaterial;
        [Tooltip("Diameter gelembung di dunia (unit).")]
        [SerializeField] private float bubbleSize = 1f;
        [Tooltip("Tinggi gelembung dari lantai arena (unit).")]
        [SerializeField] private float bubbleHeightAboveFloor = 3.5f;
        [Tooltip("Jarak gelembung dari tengah arena, porsi lebar arena (0.3 = 30%).")]
        [SerializeField] private float bubbleSideOffset = 0.3f;
        [Tooltip("Light2D nonaktif yang diklon untuk cahaya gelembung (Light2D buatan kode saat runtime tidak punya target sorting layer).")]
        [SerializeField] private UnityEngine.Rendering.Universal.Light2D bubbleGlowTemplate;

        [Header("Kalah & Ending")]
        [Tooltip("Jalankan alur kalah/menang: kalah pertama = coba lagi sekali, kalah kedua atau boss tertangkap = scene Ending.")]
        [SerializeField] private bool reloadSceneOnDefeat = true;
        [Tooltip("Batas tunggu respawn OxygenSystem sebelum coba lagi / ending (detik).")]
        [SerializeField] private float reloadFallbackDelay = 3f;
        [Tooltip("Nama scene ending (harus ada di Build Settings).")]
        [SerializeField] private string endingSceneName = "Ending";
        [Tooltip("Jeda setelah boss tertangkap sebelum pindah ke Ending, supaya efek tangkap terlihat (detik).")]
        [SerializeField] private float endingDelayAfterCapture = 3f;

        [Header("Debug")]
        [Tooltip("Tampilkan state BossBrain di pojok layar (hanya untuk uji graybox, bukan HUD boss).")]
        [SerializeField] private bool showDebugOverlay = true;
        [Tooltip("Uang awal saat scene boss dites sendiri (belum ada uang dari Lapak). -1 = mati. Tidak dipakai di alur game normal.")]
        [SerializeField] private int debugStartMoney = 300;

        [Header("Events")]
        public UnityEvent onBossCaptured;
        public UnityEvent onBossDefeatedPlayer;

        public BossBrain Brain { get; private set; }
        public BossConfig Config => config;
        public Transform PlayerTransform => player != null ? player.transform : null;

        private readonly List<BossWeaknessPart> weaknessParts = new List<BossWeaknessPart>();
        private readonly List<OxygenBubblePickup> bubbles = new List<OxygenBubblePickup>();
        private BossLatchClickerUI clickerUI;
        private HarpoonProjectile latchedHarpoon;
        private float defeatTimer = -1f;
        private float endingTimer = -1f;
        private bool sceneExitStarted;
        private bool lastDrainPaused;
        private int moneyAtStart;

        /// <summary>True jika ini percobaan ulang (kesempatan terakhir).</summary>
        public bool IsLastChance => BossSession.IsRetry;

        private void Awake()
        {
            if (config == null)
            {
                Debug.LogError("[BossBrainRunner] BossConfig belum diisi, memakai angka bawaan.", this);
                config = ScriptableObject.CreateInstance<BossConfig>();
            }

            BossSession.OnBossSceneStarted();
            if (debugStartMoney >= 0 && !MoneyManager.HasSessionMoney)
            {
                // Scene boss dites langsung tanpa lewat Lapak.
                MoneyManager.SetSessionMoney(debugStartMoney);
                Debug.Log($"[BossBrainRunner] Debug: uang awal Rp{debugStartMoney} (scene boss dites sendiri).");
            }
            moneyAtStart = MoneyManager.SessionMoney;

            int startPhase = BossSession.IsRetry ? BossSession.CheckpointPhase : 1;
            Brain = new BossBrain(config, startPhase);
            Brain.StateChanged += OnStateChanged;
            Brain.LatchSucceeded += OnLatchSucceeded;
            Brain.LatchFailed += OnLatchFailed;
            Brain.SegmentDestroyed += (_, __) =>
            {
                if (!LapakJuice.ReduceShake) CameraShake.ShakeCamera(segmentShakeDuration, segmentShakeMagnitude);
                HitStop.Trigger(hitStopSegment);
            };
            Brain.WeaknessDestroyed += _ =>
            {
                if (!LapakJuice.ReduceShake) CameraShake.ShakeCamera(weaknessShakeDuration, weaknessShakeMagnitude);
                HitStop.Trigger(hitStopWeakness);
            };
            Brain.RareFishCaught += OnRareFishCaught;
            Brain.Defeated += OnDefeated;

            clickerUI = GetComponent<BossLatchClickerUI>();
            if (clickerUI == null) clickerUI = gameObject.AddComponent<BossLatchClickerUI>();
            clickerUI.Init(this);

            if (player == null) player = FindAnyObjectByType<PlayerMovement>();
            if (arena == null) arena = FindAnyObjectByType<BossArenaLayout>();

            // Slow-mo bidik dibatasi hanya di scene boss (Stage 1 tidak memanggil ini).
            HarpoonSystem harpoonSystem = player != null ? player.GetComponent<HarpoonSystem>() : null;
            if (harpoonSystem == null) harpoonSystem = FindAnyObjectByType<HarpoonSystem>();
            if (harpoonSystem != null) harpoonSystem.ConfigureSlowMoLimit(config.aimSlowMoMaxDuration, config.aimSlowMoCooldown);
        }

        private void Start()
        {
            if (oxygen == null) oxygen = OxygenSystem.Instance;
            if (oxygen != null)
            {
                oxygen.DrainRateMultiplier = config.oxygenDrainMultiplier;
                oxygen.onOxygenEmpty.AddListener(Brain.OxygenDepleted);
                oxygen.onPlayerRespawn.AddListener(OnPlayerRespawn);
            }

            if (intro != null)
            {
                intro.IntroFinished += Brain.IntroFinished;
            }
            else
            {
                Brain.IntroFinished();
            }

            ApplyDrainPause(force: true);
        }

        private void OnDestroy()
        {
            if (intro != null && Brain != null) intro.IntroFinished -= Brain.IntroFinished;
            if (oxygen != null)
            {
                if (Brain != null) oxygen.onOxygenEmpty.RemoveListener(Brain.OxygenDepleted);
                oxygen.onPlayerRespawn.RemoveListener(OnPlayerRespawn);
                oxygen.DrainRateMultiplier = 1f;
            }
        }

        private void Update()
        {
            Brain.Tick(BossTime.Delta);

            if (defeatTimer >= 0f)
            {
                defeatTimer -= Time.unscaledDeltaTime;
                if (defeatTimer <= 0f) ContinueAfterDefeat();
            }

            if (endingTimer >= 0f)
            {
                endingTimer -= Time.unscaledDeltaTime;
                if (endingTimer <= 0f) LoadEnding();
            }
        }

        // ─────────────────────── HARPOON, CLICKER & GAUGE ───────────────────────
        // The mouth/tentacle node can lie behind the tail/body in a shot from below.
        // Let a well-aimed harpoon reach any currently targetable weakness node first.
        public bool AimedAtWeakness(Vector2 point, Vector2 direction)
        {
            if (Brain == null) return false;
            var ray = new Ray(point, direction);
            foreach (var part in weaknessParts)
            {
                if (part != null && Brain.IsWeaknessTargetable(part.Weakness) && part.Intersects(ray)) return true;
            }
            return false;
        }

        public void RegisterWeakness(BossWeaknessPart part)
        {
            if (part != null && !weaknessParts.Contains(part)) weaknessParts.Add(part);
        }

        public void UnregisterWeakness(BossWeaknessPart part)
        {
            weaknessParts.Remove(part);
        }

        /// <summary>
        /// Kelemahan di titik kena (dipakai saat harpoon mengenai badan tepat di samping kelemahan).
        /// </summary>
        public BossWeakness FindWeaknessAt(Vector2 point, float margin)
        {
            if (Brain != null)
            {
                foreach (var part in weaknessParts)
                    if (part != null && Brain.IsWeaknessTargetable(part.Weakness) && part.Contains(point, margin))
                        return part.Weakness;
            }
            foreach (var part in weaknessParts)
            {
                if (part != null && part.Contains(point, margin)) return part.Weakness;
            }
            return BossWeakness.None;
        }

        /// <summary>
        /// Harpoon mengenai bagian boss.
        /// - Saat Stunned: langsung masuk FinalGauge (lempar jala).
        /// - Saat kelemahan aktif (baik Attack maupun Lengah): harpoon menempel dan masuk fase LatchClicker dulu!
        /// </summary>
        public bool HandleHarpoonHit(BossWeakness hitWeakness, HarpoonProjectile harpoon)
        {
            FishingGaugeUI gauge = FishingGaugeUI.Instance;
            if (gauge == null)
            {
                Debug.LogError("[BossBrainRunner] FishingGaugeUI tidak ada di scene, gauge boss tidak bisa dimulai.", this);
                return false;
            }
            if (gauge.IsActive || BossLatchClickerUI.IsActive) return false;

            if (Brain.State == BossState.Stunned)
            {
                if (!Brain.TryNetHit()) return Bounce(harpoon);
                if (harpoon != null) harpoon.HoldForMinigame();
                HitStop.Trigger(hitStopBounce);
                StartFishingGauge(harpoon);
                return true;
            }

            if (!Brain.TryHarpoonHit(hitWeakness)) return Bounce(harpoon);

            // Harpoon menempel -> mulai fase Clicker sebelum masuk Gauge!
            latchedHarpoon = harpoon;
            if (harpoon != null) harpoon.HoldForMinigame();
            HitStop.Trigger(hitStopBounce);
            if (!LapakJuice.ReduceShake) CameraShake.ShakeCamera(0.08f, 0.08f);
            if (clickerUI != null) clickerUI.BeginLatch(harpoon);
            return true;
        }

        private bool Bounce(HarpoonProjectile harpoon)
        {
            if (harpoon != null) BossVfx.Burst(harpoon.transform.position, BossVfx.Spark);
            HitStop.Trigger(hitStopBounce);
            return false;
        }

        private void OnLatchSucceeded(BossWeakness target)
        {
            HarpoonProjectile harpoon = latchedHarpoon;
            latchedHarpoon = null;
            if (clickerUI != null) clickerUI.EndLatch();

            if (harpoon != null) BossVfx.Burst(harpoon.transform.position, BossVfx.SegmentHit);
            if (!LapakJuice.ReduceShake) CameraShake.ShakeCamera(0.18f, 0.16f);
            HitStop.Trigger(0.06f);
            StartFishingGauge(harpoon);
        }

        private void OnLatchFailed(BossWeakness target)
        {
            HarpoonProjectile harpoon = latchedHarpoon;
            latchedHarpoon = null;
            if (clickerUI != null) clickerUI.EndLatch();

            if (harpoon != null)
            {
                BossVfx.Burst(harpoon.transform.position, BossVfx.Spark);
                ReleaseHarpoon(harpoon);
            }
            HitStop.Trigger(hitStopBounce);
        }

        private void StartFishingGauge(HarpoonProjectile harpoon)
        {
            FishingGaugeUI gauge = FishingGaugeUI.Instance;
            if (gauge == null)
            {
                ReleaseHarpoon(harpoon);
                return;
            }
            gauge.StartMinigame(null, harpoon,
                () => { Brain.GaugeSucceeded(); ReleaseHarpoon(harpoon); },
                () => { Brain.GaugeFailed(); ReleaseHarpoon(harpoon); },
                Brain.GaugeSuccessZone, Brain.GaugePullStrength);
        }

        private static void ReleaseHarpoon(HarpoonProjectile harpoon)
        {
            if (harpoon != null) harpoon.ResumeRetract(false);
        }

        // ─────────────────────── DAMAGE ───────────────────────
        /// <summary>
        /// Satu titik masuk damage untuk semua sumber (bola, laser, ledakan, kontak badan).
        /// Mengurangi porsi oksigen maksimum dari BossConfig; kebal setelah kena diurus OxygenSystem.
        /// </summary>
        public bool DamagePlayer(Vector2 sourcePosition)
        {
            if (oxygen == null || player == null || Brain.IsFinished) return false;
            if (Brain.State == BossState.Intro || Brain.State == BossState.Transition) return false;

            Vector2 away = (Vector2)player.transform.position - sourcePosition;
            if (away.sqrMagnitude < 0.0001f) away = Vector2.down;
            Vector2 knockback = away.normalized * knockbackSpeed;

            bool hit = oxygen.TakeOxygenDamage(config.damagePercent * oxygen.MaxOxygen, knockback, knockbackDuration);
            if (hit) HitStop.Trigger(hitStopPlayerHit);
            return hit;
        }

        /// <summary>Kontak badan/lengan boss hanya melukai saat boss aktif (bukan intro, transisi, pingsan).</summary>
        public bool IsBodyHarmful =>
            Brain.State == BossState.Attack || Brain.State == BossState.Vulnerable || Brain.State == BossState.CounterAttack;

        // ─────────────────────── STATE ───────────────────────
        private void OnStateChanged(BossState from, BossState to)
        {
            ApplyDrainPause(force: false);

            // Gelembung fase sebelumnya hilang saat fase itu selesai; transisi memunculkan gelembung fase berikutnya.
            if (to == BossState.Transition || to == BossState.Captured || to == BossState.Defeated)
            {
                if (clickerUI != null && BossLatchClickerUI.IsActive)
                {
                    clickerUI.EndLatch();
                    ReleaseHarpoon(latchedHarpoon);
                    latchedHarpoon = null;
                }
                ClearBubbles();
            }
            if (to == BossState.Transition)
            {
                SpawnBubbles(config.GetPhase(Brain.Phase + 1).oxygenBubbles);
            }
            Debug.Log($"[BossBrain] {from} -> {to} (fase {Brain.Phase}, segmen {Brain.SegmentsRemaining})");
        }

        // ─────────────────────── GELEMBUNG OKSIGEN ───────────────────────
        private void SpawnBubbles(int count)
        {
            if (count <= 0) return;
            if (bubbleSprite == null)
            {
                Debug.LogWarning("[BossBrainRunner] bubbleSprite belum diisi, gelembung oksigen tidak muncul.", this);
                return;
            }

            Rect inner = arena != null ? arena.InnerRect : new Rect(-18f, -11f, 36f, 22f);
            float y = inner.yMin + bubbleHeightAboveFloor;
            float offset = inner.width * bubbleSideOffset;
            float playerX = player != null ? player.transform.position.x : inner.center.x;

            if (count == 1)
            {
                // Satu gelembung: di sisi yang jauh dari Acep, supaya mengambilnya adalah keputusan.
                float side = playerX <= inner.center.x ? 1f : -1f;
                SpawnBubble(new Vector2(inner.center.x + side * offset, y));
                return;
            }

            for (int i = 0; i < count; i++)
            {
                float t = count == 1 ? 0.5f : i / (float)(count - 1);
                SpawnBubble(new Vector2(inner.center.x + Mathf.Lerp(-offset, offset, t), y));
            }
        }

        private void SpawnBubble(Vector2 position)
        {
            var go = new GameObject("OxygenBubble");
            go.transform.position = position;
            float spriteSize = Mathf.Max(0.01f, bubbleSprite.bounds.size.x);
            go.transform.localScale = Vector3.one * (bubbleSize / spriteSize);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = bubbleSprite;
            if (bubbleMaterial != null) sr.sharedMaterial = bubbleMaterial;
            int props = SortingLayer.NameToID("Props");
            sr.sortingLayerID = SortingLayer.IsValid(props) ? props : 0;
            sr.sortingOrder = 10;

            var col = go.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = spriteSize * 0.5f;

            if (bubbleGlowTemplate != null)
            {
                var light = Instantiate(bubbleGlowTemplate, go.transform);
                light.name = "Glow";
                light.transform.localPosition = Vector3.zero;
                light.gameObject.SetActive(true);
            }

            var bubble = go.AddComponent<OxygenBubblePickup>();
            bubble.Init(config.oxygenBubbleRestorePercent);
            bubbles.Add(bubble);
        }

        private void ClearBubbles()
        {
            foreach (var b in bubbles)
            {
                if (b != null) b.Dismiss();
            }
            bubbles.Clear();
        }

        private void ApplyDrainPause(bool force)
        {
            if (oxygen == null) return;
            bool paused = Brain.IsOxygenDrainPaused;
            if (!force && paused == lastDrainPaused) return;
            lastDrainPaused = paused;
            oxygen.SetDrainPaused(paused);
        }

        private void OnRareFishCaught()
        {
            // Ikan langka langsung dijual: nilainya masuk uang sewa.
            int fishValue = Mathf.Max(0, config.rareFishValue);
            MoneyManager.AddSessionMoney(fishValue);
            BossSession.SetResult(BossOutcome.Captured, moneyAtStart, fishValue, ResolveRentTarget());
            Debug.Log($"[BossBrain] Boss tertangkap! Ikan langka Rp{fishValue}, uang Rp{moneyAtStart} -> Rp{BossSession.TotalMoney} " +
                      $"(target Rp{BossSession.RentTarget}, {(BossSession.RentPaid ? "happy" : "sad")} ending).");

            if (oxygen != null) oxygen.SetDrainPaused(true);
            onBossCaptured?.Invoke();
            if (reloadSceneOnDefeat) endingTimer = endingDelayAfterCapture;
        }

        private void OnDefeated()
        {
            Debug.Log(BossSession.HasRetryLeft
                ? "[BossBrain] Oksigen habis: kalah, boss diulang sekali lagi (kesempatan terakhir)."
                : "[BossBrain] Oksigen habis di kesempatan terakhir: sad ending.");
            onBossDefeatedPlayer?.Invoke();
            if (reloadSceneOnDefeat) defeatTimer = reloadFallbackDelay;
        }

        private void OnPlayerRespawn()
        {
            if (Brain.State == BossState.Defeated && reloadSceneOnDefeat) ContinueAfterDefeat();
        }

        /// <summary>Kalah pertama: ulang scene boss sebagai kesempatan terakhir. Kalah kedua: Ending.</summary>
        private void ContinueAfterDefeat()
        {
            defeatTimer = -1f;
            if (sceneExitStarted) return;

            if (BossSession.HasRetryLeft)
            {
                sceneExitStarted = true;
                int checkpoint = Brain != null ? Brain.Phase : 1;
                BossSession.RequestRetry(checkpoint);
                Debug.Log($"[BossBrain] Respawn di checkpoint Fase {checkpoint} (kesempatan terakhir).");
                LoadSceneByNameOrPath(SceneManager.GetActiveScene().name, SceneManager.GetActiveScene().path);
                return;
            }

            BossSession.SetResult(BossOutcome.OutOfChances, moneyAtStart, 0, ResolveRentTarget());
            LoadEnding();
        }

        private void LoadEnding()
        {
            endingTimer = -1f;
            if (sceneExitStarted) return;
            sceneExitStarted = true;
            LoadSceneByNameOrPath(endingSceneName, "Assets/_Project/Scenes/" + endingSceneName + ".unity");
        }

        private int ResolveRentTarget()
        {
            return MoneyManager.Instance != null ? MoneyManager.Instance.RentTarget : config.rentTarget;
        }

        private static void LoadSceneByNameOrPath(string sceneName, string editorPath)
        {
            // Pastikan waktu normal sebelum pindah scene (slow-mo/hit-stop tidak terbawa).
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;

            if (Application.CanStreamedLevelBeLoaded(sceneName))
            {
                SceneManager.LoadScene(sceneName);
                return;
            }
#if UNITY_EDITOR
            // Scene belum masuk Build Settings: di Editor tetap bisa dimuat lewat path.
            UnityEditor.SceneManagement.EditorSceneManager.LoadSceneInPlayMode(
                editorPath, new LoadSceneParameters(LoadSceneMode.Single));
#else
            Debug.LogError($"[BossBrainRunner] Scene '{sceneName}' tidak ada di Build Settings.");
#endif
        }

        // ─────────────────────── DEBUG ───────────────────────
        private void OnGUI()
        {
            if (!showDebugOverlay || Brain == null) return;
            var b = Brain;
            string text =
                $"BOSS (debug graybox)\n" +
                $"State: {b.State}\nFase: {b.Phase}  Segmen: {b.SegmentsRemaining}\n" +
                $"Siklus: {b.CycleNumber}  Serangan: {b.AttackIndex + 1}/{b.AttacksInCycle}\n" +
                $"Pola: {b.CurrentPatterns}\n" +
                $"Kelemahan aktif: {b.ActiveWeakness}" +
                (b.State == BossState.Vulnerable ? $"  ({b.VulnerableTimeRemaining:0.0} dtk)" : "") +
                (b.State == BossState.Stunned ? "\nTembak boss = lempar jala" : "") +
                (BossSession.IsRetry ? "\nKesempatan terakhir" : "") +
                $"\nUang: Rp{MoneyManager.SessionMoney}";
            GUI.Label(new Rect(12, Screen.height - 150, 420, 140), text);
        }
    }
}
