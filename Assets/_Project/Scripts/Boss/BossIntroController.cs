using System;
using System.Collections;
using TMPro;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Intro arena boss (~3 detik): kontrol Acep dikunci, oksigen dijeda, kamera pan ke boss,
    /// boss muncul dari gelap lewat Light2D, nama boss tampil, kamera kembali ke Acep, kontrol dibuka.
    /// Memakai ulang PlayerMovement/HarpoonSystem/OxygenSystem yang sudah ada (komponen dimatikan sementara).
    /// </summary>
    public class BossIntroController : MonoBehaviour
    {
        [Header("Umum")]
        [Tooltip("Putar intro otomatis saat scene dimulai. Matikan untuk langsung main (debug).")]
        [SerializeField] private bool playOnStart = true;

        [Tooltip("Tulis durasi intro dan oksigen sebelum/sesudah ke Console (untuk uji manual).")]
        [SerializeField] private bool logTimings = true;

        [Header("Durasi (detik) — total default 3,0")]
        [Tooltip("Lama kamera pan dari Acep ke boss.")]
        [SerializeField] private float panToBossDuration = 0.65f;

        [Tooltip("Lama boss muncul dari gelap (Light2D naik dari 0).")]
        [SerializeField] private float bossRevealDuration = 0.9f;

        [Tooltip("Lama nama boss ditahan di layar setelah boss terlihat.")]
        [SerializeField] private float nameHoldDuration = 0.8f;

        [Tooltip("Lama kamera pan kembali ke Acep.")]
        [SerializeField] private float panBackDuration = 0.65f;

        [Tooltip("Lama fade in/out teks nama boss.")]
        [SerializeField] private float nameFadeDuration = 0.25f;

        [Header("Kamera")]
        [Tooltip("Brain di Main Camera; blend-nya dipakai untuk pan.")]
        [SerializeField] private CinemachineBrain brain;

        [Tooltip("Kamera Cinemachine yang membidik boss selama intro.")]
        [SerializeField] private CinemachineCamera introCamera;

        [Tooltip("Priority introCamera saat intro (harus > priority kamera follow).")]
        [SerializeField] private int introPriority = 20;

        [Tooltip("Priority introCamera saat tidak intro (harus < priority kamera follow).")]
        [SerializeField] private int idlePriority = 0;

        [Header("Boss Muncul dari Gelap")]
        [Tooltip("Light2D yang menerangi boss. Dimulai dari 0 lalu naik ke target.")]
        [SerializeField] private Light2D bossLight;

        [Tooltip("Intensitas akhir Light2D boss setelah intro.")]
        [SerializeField] private float bossLightTargetIntensity = 1.4f;

        [Tooltip("Kurva fade cahaya boss (0..1).")]
        [SerializeField] private AnimationCurve revealCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Nama Boss")]
        [SerializeField] private CanvasGroup bossNameGroup;
        [SerializeField] private TMP_Text bossNameText;
        [Tooltip("Nama boss yang tampil saat intro (placeholder sampai nama final ditentukan).")]
        [SerializeField] private string bossName = "NAMA BOSS";

        [Header("Coba Lagi (kesempatan terakhir)")]
        [Tooltip("Lama intro singkat saat mengulang boss setelah kalah pertama (detik).")]
        [SerializeField] private float retryIntroDuration = 1f;
        [Tooltip("Teks yang tampil di intro singkat.")]
        [SerializeField] private string retryMessage = "Kesempatan terakhir";
        [SerializeField] private Color retryMessageColor = new Color(1f, 0.55f, 0.45f, 1f);

        [Header("Pemain (komponen yang sudah ada)")]
        [SerializeField] private PlayerMovement playerMovement;
        [SerializeField] private HarpoonSystem harpoonSystem;
        [Tooltip("Kosongkan untuk memakai OxygenSystem.Instance.")]
        [SerializeField] private OxygenSystem oxygenSystem;

        [Header("Events")]
        public UnityEvent onIntroStarted;
        public UnityEvent onIntroFinished;

        public bool IsPlaying { get; private set; }
        public float TotalDuration => panToBossDuration + bossRevealDuration + nameHoldDuration + panBackDuration;
        public event Action IntroFinished;

        private Coroutine routine;

        private void Start()
        {
            if (bossNameText != null) bossNameText.text = bossName;
            if (bossNameGroup != null) bossNameGroup.alpha = 0f;
            if (introCamera != null) introCamera.Priority = idlePriority;

            if (playOnStart && BossSession.IsRetry)
            {
                PlayRetry();
            }
            else if (playOnStart)
            {
                Play();
            }
            else
            {
                SetBossLight(1f);
                SetPlayerLocked(false);
                onIntroFinished?.Invoke();
                IntroFinished?.Invoke();
            }
        }

        /// <summary>Mulai intro penuh (bisa dipanggil ulang dari luar, misal saat mengulang boss).</summary>
        public void Play()
        {
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(IntroRoutine());
        }

        private IEnumerator IntroRoutine()
        {
            IsPlaying = true;
            float startTime = Time.time;
            OxygenSystem oxy = ResolveOxygen();
            float oxygenAtStart = oxy != null ? oxy.CurrentOxygen : -1f;

            SetPlayerLocked(true);
            SetBossLight(0f);
            SetNameAlpha(0f);
            onIntroStarted?.Invoke();

            CinemachineBlendDefinition originalBlend = brain != null ? brain.DefaultBlend : default;

            // 1. Pan ke boss
            if (brain != null)
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, panToBossDuration);
            if (introCamera != null) introCamera.Priority = introPriority;
            yield return Wait(panToBossDuration);

            // 2. Boss muncul dari gelap; nama mulai fade in di akhir reveal
            float nameStart = Mathf.Max(0f, bossRevealDuration - nameFadeDuration);
            for (float t = 0f; t < bossRevealDuration; t += Time.deltaTime)
            {
                SetBossLight(bossRevealDuration > 0f ? t / bossRevealDuration : 1f);
                if (t >= nameStart) SetNameAlpha(nameFadeDuration > 0f ? (t - nameStart) / nameFadeDuration : 1f);
                yield return null;
            }
            SetBossLight(1f);
            SetNameAlpha(1f);

            // 3. Tahan nama boss
            yield return Wait(nameHoldDuration);

            // 4. Pan kembali ke Acep, nama fade out
            if (brain != null)
                brain.DefaultBlend = new CinemachineBlendDefinition(CinemachineBlendDefinition.Styles.EaseInOut, panBackDuration);
            if (introCamera != null) introCamera.Priority = idlePriority;
            for (float t = 0f; t < panBackDuration; t += Time.deltaTime)
            {
                SetNameAlpha(nameFadeDuration > 0f ? 1f - t / nameFadeDuration : 0f);
                yield return null;
            }
            SetNameAlpha(0f);

            if (brain != null) brain.DefaultBlend = originalBlend;

            // 5. Kontrol dibuka
            SetPlayerLocked(false);
            IsPlaying = false;
            routine = null;

            if (logTimings)
            {
                string oxyInfo = oxy != null
                    ? $"oksigen {oxygenAtStart:0.00}s -> {oxy.CurrentOxygen:0.00}s"
                    : "OxygenSystem tidak ditemukan";
                Debug.Log($"[BossIntro] Intro selesai dalam {Time.time - startTime:0.00} detik, {oxyInfo}. Kontrol dibuka.");
            }

            onIntroFinished?.Invoke();
            IntroFinished?.Invoke();
        }

        /// <summary>Intro singkat ~1 detik untuk kesempatan terakhir: tanpa pan kamera, teks peringatan, boss langsung terlihat.</summary>
        public void PlayRetry()
        {
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(RetryIntroRoutine());
        }

        private IEnumerator RetryIntroRoutine()
        {
            IsPlaying = true;
            SetPlayerLocked(true);
            SetBossLight(0f);
            if (bossNameText != null)
            {
                bossNameText.text = $"{retryMessage} · Fase {BossSession.CheckpointPhase}";
                bossNameText.color = retryMessageColor;
            }
            onIntroStarted?.Invoke();

            float duration = Mathf.Max(0.2f, retryIntroDuration);
            float fade = Mathf.Min(nameFadeDuration, duration * 0.3f);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                SetBossLight(t / (duration * 0.5f));
                float alpha = t < fade ? t / fade : (t > duration - fade ? (duration - t) / fade : 1f);
                SetNameAlpha(alpha);
                yield return null;
            }
            SetBossLight(1f);
            SetNameAlpha(0f);

            SetPlayerLocked(false);
            IsPlaying = false;
            routine = null;
            if (logTimings) Debug.Log($"[BossIntro] Intro kesempatan terakhir selesai ({duration:0.0} detik). Kontrol dibuka.");

            onIntroFinished?.Invoke();
            IntroFinished?.Invoke();
        }

        private static IEnumerator Wait(float seconds)
        {
            if (seconds > 0f) yield return new WaitForSeconds(seconds);
        }

        private void SetPlayerLocked(bool locked)
        {
            if (playerMovement != null)
            {
                playerMovement.enabled = !locked;
                if (locked && playerMovement.TryGetComponent(out Rigidbody2D rb))
                {
                    rb.linearVelocity = Vector2.zero;
                }
            }

            if (harpoonSystem != null) harpoonSystem.enabled = !locked;

            OxygenSystem oxy = ResolveOxygen();
            if (oxy != null) oxy.SetDrainPaused(locked);
        }

        private OxygenSystem ResolveOxygen()
        {
            return oxygenSystem != null ? oxygenSystem : OxygenSystem.Instance;
        }

        private void SetBossLight(float normalized)
        {
            if (bossLight == null) return;
            bossLight.intensity = revealCurve.Evaluate(Mathf.Clamp01(normalized)) * bossLightTargetIntensity;
        }

        private void SetNameAlpha(float alpha)
        {
            if (bossNameGroup != null) bossNameGroup.alpha = Mathf.Clamp01(alpha);
        }

        private void OnDisable()
        {
            // Jangan biarkan pemain terkunci kalau objek ini dimatikan di tengah intro.
            if (IsPlaying)
            {
                SetPlayerLocked(false);
                IsPlaying = false;
            }
        }
    }
}
