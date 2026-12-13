using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Intro boss Dark Abyss (Spec Bagian 1), total sekitar 3 detik:
    /// 1. Kontrol Acep dikunci (PlayerMovement + HarpoonSystem dimatikan) dan drain oksigen dijeda.
    /// 2. Kamera pan ke boss.
    /// 3. Boss muncul dari gelap: intensitas Light2D boss naik dari 0, tint sprite boss dari gelap ke normal.
    /// 4. Nama boss tampil.
    /// 5. Kamera kembali ke Acep, nama memudar, lalu kontrol dibuka dan drain oksigen jalan lagi.
    ///
    /// Memakai waktu ber-skala (Time.deltaTime), jadi pause global (Time.timeScale = 0) ikut membekukan intro.
    /// Kejadian selesai (IntroFinished / onIntroFinished) disediakan untuk BossBrain di bagian berikutnya.
    /// </summary>
    public class BossIntroDirector : MonoBehaviour
    {
        [Header("Referensi Acep (kosong = cari otomatis)")]
        [SerializeField] private PlayerMovement player;
        [SerializeField] private HarpoonSystem harpoon;
        [SerializeField] private OxygenSystem oxygen;

        [Header("Referensi Kamera & Boss")]
        [SerializeField] private BossArenaCamera arenaCamera;

        [Tooltip("Titik yang disorot kamera saat intro (biasanya pusat badan boss).")]
        [SerializeField] private Transform bossFocusPoint;

        [Tooltip("Light2D yang menerangi boss. Intensitasnya dinaikkan dari 0 saat boss muncul.")]
        [SerializeField] private Light2D bossRevealLight;

        [Tooltip("Sprite boss yang ikut dipudarkan dari gelap ke warna aslinya.")]
        [SerializeField] private SpriteRenderer[] bossRenderers;

        [Header("UI Nama Boss")]
        [SerializeField] private CanvasGroup bossNameGroup;
        [SerializeField] private Text bossNameText;
        [SerializeField] private string bossName = "NAMA BOSS";

        [Header("Durasi Intro (detik) — total default 3,0")]
        [Tooltip("Kamera bergerak dari Acep ke boss.")]
        [SerializeField, Min(0f)] private float panToBossDuration = 0.7f;

        [Tooltip("Boss muncul dari gelap (Light2D naik).")]
        [SerializeField, Min(0f)] private float bossRevealDuration = 0.9f;

        [Tooltip("Nama boss tampil sementara kamera menahan di boss.")]
        [SerializeField, Min(0f)] private float nameHoldDuration = 0.6f;

        [Tooltip("Kamera kembali ke Acep. Kontrol dibuka setelah ini selesai.")]
        [SerializeField, Min(0f)] private float panBackDuration = 0.8f;

        [Tooltip("Lama fade-in / fade-out teks nama boss.")]
        [SerializeField, Min(0f)] private float nameFadeDuration = 0.25f;

        [Header("Cahaya Boss")]
        [Tooltip("Intensitas akhir Light2D boss setelah muncul.")]
        [SerializeField, Min(0f)] private float bossLightIntensity = 1.4f;

        [Tooltip("Warna sprite boss saat masih tersembunyi dalam gelap.")]
        [SerializeField] private Color bossHiddenTint = Color.black;

        [Header("Alur")]
        [Tooltip("Putar intro otomatis saat scene dimulai.")]
        [SerializeField] private bool playOnStart = true;

        [Header("Events")]
        public UnityEvent onIntroStarted;
        public UnityEvent onIntroFinished;

        /// <summary>Dipanggil sekali setiap intro selesai atau dilewati.</summary>
        public event Action IntroFinished;

        public bool IsPlaying { get; private set; }

        public float TotalDuration => panToBossDuration + bossRevealDuration + nameHoldDuration + panBackDuration;

        private Color[] bossBaseColors = Array.Empty<Color>();
        private Coroutine introRoutine;
        private bool gameplayLocked;

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            ResolveReferences();
            CacheBossColors();

            if (bossNameText != null)
            {
                bossNameText.text = bossName;
            }

            // Set keadaan awal sebelum frame pertama dirender, supaya boss tidak "berkedip" terlihat.
            SetBossReveal(playOnStart ? 0f : 1f);
            SetNameAlpha(0f);
        }

        private void Start()
        {
            if (playOnStart)
            {
                PlayIntro();
            }
        }

        private void OnDisable()
        {
            // Jangan biarkan Acep terkunci kalau director dimatikan di tengah intro.
            if (introRoutine != null)
            {
                StopCoroutine(introRoutine);
                introRoutine = null;
            }

            if (gameplayLocked)
            {
                SetGameplayLocked(false);
            }

            IsPlaying = false;
        }

        // ─────────────────────── PUBLIC API ─────────────────────────────

        /// <summary>Mulai (atau ulang dari awal) intro penuh.</summary>
        [ContextMenu("Play Intro")]
        public void PlayIntro()
        {
            if (introRoutine != null)
            {
                StopCoroutine(introRoutine);
            }

            introRoutine = StartCoroutine(IntroRoutine());
        }

        /// <summary>Lewati intro: boss langsung terlihat, kamera kembali ke Acep, kontrol dibuka.</summary>
        [ContextMenu("Skip Intro")]
        public void SkipIntro()
        {
            if (!IsPlaying) return;

            if (introRoutine != null)
            {
                StopCoroutine(introRoutine);
                introRoutine = null;
            }

            SetBossReveal(1f);
            SetNameAlpha(0f);
            if (arenaCamera != null) arenaCamera.SnapToFollowTarget();
            FinishIntro();
        }

        // ─────────────────────── SEQUENCE ───────────────────────────────
        private IEnumerator IntroRoutine()
        {
            IsPlaying = true;
            SetGameplayLocked(true);
            SetBossReveal(0f);
            SetNameAlpha(0f);
            onIntroStarted?.Invoke();

            // Tunggu satu frame supaya lonjakan deltaTime saat scene baru dimuat tidak melompati pan kamera.
            yield return null;

            // 1. Kamera pan ke boss
            if (arenaCamera != null && bossFocusPoint != null)
            {
                arenaCamera.PanTo(bossFocusPoint.position, panToBossDuration);
            }
            yield return WaitScaled(panToBossDuration);

            // 2. Boss muncul dari gelap lewat Light2D
            float elapsed = 0f;
            while (elapsed < bossRevealDuration)
            {
                elapsed += Time.deltaTime;
                SetBossReveal(Mathf.SmoothStep(0f, 1f, elapsed / bossRevealDuration));
                yield return null;
            }
            SetBossReveal(1f);

            // 3. Nama boss tampil
            elapsed = 0f;
            while (elapsed < nameHoldDuration)
            {
                elapsed += Time.deltaTime;
                SetNameAlpha(FadeProgress(elapsed));
                yield return null;
            }
            SetNameAlpha(1f);

            // 4. Kamera kembali ke Acep, nama memudar
            if (arenaCamera != null)
            {
                arenaCamera.ReturnToFollow(panBackDuration);
            }

            elapsed = 0f;
            while (elapsed < panBackDuration)
            {
                elapsed += Time.deltaTime;
                SetNameAlpha(1f - FadeProgress(elapsed));
                yield return null;
            }
            SetNameAlpha(0f);

            // 5. Kontrol dibuka
            introRoutine = null;
            FinishIntro();
        }

        private void FinishIntro()
        {
            SetGameplayLocked(false);
            IsPlaying = false;

            onIntroFinished?.Invoke();
            IntroFinished?.Invoke();
        }

        private static IEnumerator WaitScaled(float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }
        }

        private float FadeProgress(float elapsed)
        {
            return nameFadeDuration > 0f ? Mathf.Clamp01(elapsed / nameFadeDuration) : 1f;
        }

        // ─────────────────────── HELPERS ────────────────────────────────
        private void SetGameplayLocked(bool locked)
        {
            gameplayLocked = locked;

            if (player != null)
            {
                if (locked)
                {
                    player.ClearKnockback();
                    Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
                    if (rb != null) rb.linearVelocity = Vector2.zero;
                }
                player.enabled = !locked;
            }

            // Menonaktifkan HarpoonSystem juga mengembalikan timeScale & menyembunyikan garis bidik (OnDisable).
            if (harpoon != null)
            {
                harpoon.enabled = !locked;
            }

            if (oxygen != null)
            {
                oxygen.SetDrainPaused(locked);
            }
        }

        private void SetBossReveal(float amount)
        {
            float k = Mathf.Clamp01(amount);

            if (bossRevealLight != null)
            {
                bossRevealLight.intensity = bossLightIntensity * k;
            }

            if (bossRenderers == null) return;

            for (int i = 0; i < bossRenderers.Length && i < bossBaseColors.Length; i++)
            {
                SpriteRenderer sr = bossRenderers[i];
                if (sr == null) continue;

                Color baseColor = bossBaseColors[i];
                Color hidden = new Color(bossHiddenTint.r, bossHiddenTint.g, bossHiddenTint.b, baseColor.a);
                sr.color = Color.Lerp(hidden, baseColor, k);
            }
        }

        private void SetNameAlpha(float alpha)
        {
            if (bossNameGroup != null)
            {
                bossNameGroup.alpha = Mathf.Clamp01(alpha);
            }
        }

        private void CacheBossColors()
        {
            if (bossRenderers == null)
            {
                bossBaseColors = Array.Empty<Color>();
                return;
            }

            bossBaseColors = new Color[bossRenderers.Length];
            for (int i = 0; i < bossRenderers.Length; i++)
            {
                bossBaseColors[i] = bossRenderers[i] != null ? bossRenderers[i].color : Color.white;
            }
        }

        private void ResolveReferences()
        {
            if (player == null) player = FindAnyObjectByType<PlayerMovement>();
            if (harpoon == null && player != null) harpoon = player.GetComponent<HarpoonSystem>();
            if (oxygen == null) oxygen = OxygenSystem.Instance != null ? OxygenSystem.Instance : FindAnyObjectByType<OxygenSystem>();
            if (arenaCamera == null) arenaCamera = FindAnyObjectByType<BossArenaCamera>();
        }
    }
}
