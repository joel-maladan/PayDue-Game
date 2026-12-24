using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Sistem Gauge Meter (Minigame QTE) saat ikan tertangkap harpoon.
    /// Mode 1 TimingSweetSpot: tekan Space/E/Klik saat jarum di zona hijau.
    /// Mode 2 ButtonMash: spam tombol untuk mengisi bar sebelum waktu habis.
    ///
    /// Pasang script ini di Empty GameObject (BUKAN di panel UI). UI dibuat otomatis jika kosong.
    /// Dipanggil oleh FishNPC.Catch() lewat StartMinigame().
    /// </summary>
    public class FishingGaugeUI : MonoBehaviour
    {
        public static FishingGaugeUI Instance { get; private set; }

        public enum GaugeMode
        {
            TimingSweetSpot,
            ButtonMash
        }

        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Mode Minigame")]
        [SerializeField] private GaugeMode minigameMode = GaugeMode.TimingSweetSpot;

        [Tooltip("Jika true, mode dipilih acak tiap ikan. Jika false, pakai Minigame Mode di atas.")]
        [SerializeField] private bool randomizeModeEachFish = false;

        [Header("Durasi Waktu")]
        [SerializeField] private float timeLimit = 4f;

        [Header("Pengaturan: Timing Sweet Spot")]
        [SerializeField] private float needleSpeed = 1.6f;
        [SerializeField, Range(0.1f, 0.7f)] private float sweetSpotStart = 0.45f;
        [SerializeField, Range(0.1f, 0.4f)] private float sweetSpotWidth = 0.25f;

        [Tooltip("Acak posisi zona hijau tiap ikan agar tidak hafal")]
        [SerializeField] private bool randomizeSweetSpot = true;

        [Header("Pengaturan: Button Mash")]
        [SerializeField] private float mashGainPerPress = 0.12f;
        [SerializeField] private float mashDecayRate = 0.22f;

        [Header("Referensi UI (Opsional)")]
        [SerializeField] private GameObject minigamePanel;
        [SerializeField] private Slider mainGaugeSlider;
        [SerializeField] private RectTransform needleTransform;
        [SerializeField] private RectTransform sweetSpotTransform;
        [SerializeField] private Image timerFillImage;
        [SerializeField] private Text promptText;
        [SerializeField] private Text resultText;

        [Header("Visual Arc / Speedometer (Opsional)")]
        [Tooltip("Jika true, jarum berputar pada sumbu Z dan zona sweet spot / mash memakai Radial180.")]
        [SerializeField] private bool useArcVisual = false;
        [SerializeField] private float arcStartAngleZ = 84f;
        [SerializeField] private float arcEndAngleZ = -84f;
        [SerializeField] private Image sweetSpotArcImage;
        [SerializeField] private Image mashFillArcImage;

        [Header("Screen Shake (Saat Sukses)")]
        [Tooltip("Aktifkan sedikit getaran kamera saat minigame gauge berhasil")]
        [SerializeField] private bool enableScreenShakeOnSuccess = true;
        [SerializeField] private float successShakeDuration = 0.25f;
        [SerializeField] private float successShakeMagnitude = 0.2f;

        [Header("Events")]
        public UnityEvent onMinigameSuccess;
        public UnityEvent onMinigameFailed;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private bool isMinigameActive = false;
        private float currentTimer = 0f;
        private float gaugeValue = 0f;
        private float needleDirection = 1f;
        private GaugeMode activeMode;
        private float activeSweetStart;
        // Parameter kesulitan per minigame (1 = sama dengan Hari 1). Dipakai gauge boss.
        private float activeSweetWidth;
        private float activeNeedleSpeed;
        private float activeMashDecay;

        private RectTransform mashFillRect; // bar isi untuk mode mash (auto-generate)

        // Klik yang masih terbawa dari aksi sebelumnya (mis. klik terakhir clicker boss) tidak boleh dihitung sebagai input gauge.
        private const float InputGraceSeconds = 0.4f;
        private float inputGraceUntil;

        private Action currentSuccessCallback;
        private Action currentFailCallback;
        private FishNPC currentFish;
        private HarpoonProjectile currentHarpoon;

        public bool IsActive => isMinigameActive;
        public FishNPC CurrentFish => currentFish;
        public HarpoonProjectile CurrentHarpoon => currentHarpoon;

        /// <summary>
        /// Dipanggil setiap kali pemain menekan tombol aksi saat mode ButtonMash (untuk animasi tarikan).
        /// </summary>
        public event Action OnMashPulse;

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            SetupUIIfMissing();
            HideUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private void Update()
        {
            if (!isMinigameActive) return;

            UpdateTimer();
            if (!isMinigameActive) return; // timer bisa mengakhiri minigame

            switch (activeMode)
            {
                case GaugeMode.TimingSweetSpot:
                    UpdateTimingMode();
                    break;

                case GaugeMode.ButtonMash:
                    UpdateButtonMashMode();
                    break;
            }
        }

        // ─────────────────────── START / STOP MINIGAME ─────────────────
        public void StartMinigame(FishNPC fish, HarpoonProjectile harpoon, Action onSuccess, Action onFail)
        {
            StartMinigame(fish, harpoon, onSuccess, onFail, 1f, 1f);
        }

        /// <summary>
        /// Versi dengan parameter kesulitan (dipakai boss): successZoneScale mengecilkan zona hijau,
        /// pullStrength mempercepat jarum (mode timing) dan peluruhan bar (mode mash).
        /// Nilai 1 dan 1 = persis seperti Hari 1.
        /// </summary>
        public void StartMinigame(FishNPC fish, HarpoonProjectile harpoon, Action onSuccess, Action onFail,
            float successZoneScale, float pullStrength)
        {
            if (isMinigameActive) return;

            activeSweetWidth = Mathf.Clamp(sweetSpotWidth * Mathf.Max(0.05f, successZoneScale), 0.02f, 0.8f);
            activeNeedleSpeed = needleSpeed * Mathf.Max(0.1f, pullStrength);
            activeMashDecay = mashDecayRate * Mathf.Max(0.1f, pullStrength);

            currentFish = fish;
            currentHarpoon = harpoon;
            currentSuccessCallback = onSuccess;
            currentFailCallback = onFail;

            activeMode = randomizeModeEachFish
                ? (UnityEngine.Random.value < 0.5f ? GaugeMode.TimingSweetSpot : GaugeMode.ButtonMash)
                : minigameMode;

            isMinigameActive = true;
            currentTimer = timeLimit;
            inputGraceUntil = Time.unscaledTime + InputGraceSeconds;

            if (activeMode == GaugeMode.TimingSweetSpot)
            {
                gaugeValue = 0f;
                needleDirection = 1f;

                activeSweetStart = randomizeSweetSpot
                    ? UnityEngine.Random.Range(0.15f, Mathf.Max(0.15f, 1f - activeSweetWidth - 0.05f))
                    : sweetSpotStart;

                if (promptText != null) promptText.text = "TEKAN [SPACE] DI ZONA HIJAU!";
            }
            else
            {
                gaugeValue = 0.2f;
                if (promptText != null) promptText.text = "SPAM [SPACE] SECEPAT MUNGKIN!";
            }

            if (resultText != null) resultText.text = "";

            ShowUI();
        }

        private void UpdateTimer()
        {
            currentTimer -= Time.deltaTime;

            if (timerFillImage != null)
            {
                timerFillImage.fillAmount = Mathf.Clamp01(currentTimer / timeLimit);
            }

            if (currentTimer <= 0f)
            {
                FinishMinigame(false);
            }
        }

        // ─────────────────────── TIMING SWEET SPOT MODE ────────────────
        private void UpdateTimingMode()
        {
            gaugeValue += needleDirection * activeNeedleSpeed * Time.deltaTime;
            if (gaugeValue >= 1f)
            {
                gaugeValue = 1f;
                needleDirection = -1f;
            }
            else if (gaugeValue <= 0f)
            {
                gaugeValue = 0f;
                needleDirection = 1f;
            }

            UpdateNeedleVisual(gaugeValue);

            if (WasActionPressed())
            {
                float sweetSpotEnd = activeSweetStart + activeSweetWidth;
                bool isInside = gaugeValue >= activeSweetStart && gaugeValue <= sweetSpotEnd;
                FinishMinigame(isInside);
            }
        }

        // ─────────────────────── BUTTON MASH MODE ───────────────────────
        private void UpdateButtonMashMode()
        {
            gaugeValue -= activeMashDecay * Time.deltaTime;
            gaugeValue = Mathf.Clamp01(gaugeValue);

            if (WasActionPressed())
            {
                gaugeValue += mashGainPerPress;
                OnMashPulse?.Invoke();
            }

            gaugeValue = Mathf.Clamp01(gaugeValue);

            if (mainGaugeSlider != null)
            {
                mainGaugeSlider.value = gaugeValue;
            }

            if (mashFillRect != null)
            {
                mashFillRect.anchorMax = new Vector2(gaugeValue, 1f);
            }

            if (useArcVisual)
            {
                UpdateMashArcVisual(gaugeValue);
                UpdateNeedleVisual(gaugeValue);
            }

            if (gaugeValue >= 1f)
            {
                FinishMinigame(true);
            }
        }

        // ─────────────────────── FINISH HANDLER ────────────────────────
        private void FinishMinigame(bool success)
        {
            if (!isMinigameActive) return;
            isMinigameActive = false;

            StartCoroutine(FinishRoutine(success));
        }

        private IEnumerator FinishRoutine(bool success)
        {
            if (resultText != null)
            {
                resultText.text = success ? "TERTANGKAP!" : "IKAN LEPAS!";
                resultText.color = success ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.3f, 0.3f);
            }

            if (success)
            {
                if (enableScreenShakeOnSuccess)
                {
                    CameraShake.ShakeCamera(successShakeDuration, successShakeMagnitude);
                }

                onMinigameSuccess?.Invoke();
                currentSuccessCallback?.Invoke();
            }
            else
            {
                onMinigameFailed?.Invoke();
                currentFailCallback?.Invoke();
            }

            yield return new WaitForSeconds(0.7f);

            HideUI();
            currentFish = null;
            currentHarpoon = null;
            currentSuccessCallback = null;
            currentFailCallback = null;
        }

        // ─────────────────────── INPUT HELPER ──────────────────────────
        private bool WasActionPressed()
        {
            if (Time.unscaledTime < inputGraceUntil) return false;

            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.spaceKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)
                    return true;
            }

            if (Mouse.current != null)
            {
                if (Mouse.current.leftButton.wasPressedThisFrame)
                    return true;
            }

            if (Gamepad.current != null)
            {
                if (Gamepad.current.buttonSouth.wasPressedThisFrame)
                    return true;
            }

            return false;
        }

        // ─────────────────────── UI MANAGEMENT ─────────────────────────
        private void ShowUI()
        {
            if (minigamePanel != null)
            {
                minigamePanel.SetActive(true);
            }

            bool timing = activeMode == GaugeMode.TimingSweetSpot;
            if (needleTransform != null) needleTransform.gameObject.SetActive(timing || useArcVisual);
            if (mashFillRect != null)
            {
                mashFillRect.gameObject.SetActive(!timing);
                mashFillRect.anchorMax = new Vector2(gaugeValue, 1f);
            }
            if (mashFillArcImage != null)
            {
                mashFillArcImage.gameObject.SetActive(!timing);
                if (!timing) UpdateMashArcVisual(gaugeValue);
            }

            UpdateSweetSpotVisual();
            if (timing || useArcVisual) UpdateNeedleVisual(timing ? 0f : gaugeValue);
            if (timerFillImage != null) timerFillImage.fillAmount = 1f;
        }

        private void HideUI()
        {
            if (minigamePanel != null)
            {
                minigamePanel.SetActive(false);
            }
        }

        private void UpdateNeedleVisual(float value)
        {
            if (needleTransform != null)
            {
                if (useArcVisual)
                {
                    float angleZ = Mathf.Lerp(arcStartAngleZ, arcEndAngleZ, Mathf.Clamp01(value));
                    needleTransform.localEulerAngles = new Vector3(0f, 0f, angleZ);
                }
                else if (needleTransform.parent is RectTransform barRect)
                {
                    float barWidth = barRect.rect.width;
                    float posX = (value * barWidth) - (barWidth * 0.5f);
                    needleTransform.anchoredPosition = new Vector2(posX, 0f);
                }
            }

            if (mainGaugeSlider != null)
            {
                mainGaugeSlider.value = value;
            }
        }

        private void UpdateSweetSpotVisual()
        {
            if (useArcVisual && sweetSpotArcImage != null)
            {
                bool showSweet = activeMode == GaugeMode.TimingSweetSpot;
                sweetSpotArcImage.gameObject.SetActive(showSweet);
                if (showSweet)
                {
                    float totalSpan = Mathf.Abs(arcStartAngleZ - arcEndAngleZ);
                    float startNeedleZ = Mathf.Lerp(arcStartAngleZ, arcEndAngleZ, activeSweetStart);
                    sweetSpotArcImage.rectTransform.localEulerAngles = new Vector3(0f, 0f, startNeedleZ - 90f);
                    sweetSpotArcImage.fillAmount = Mathf.Clamp01((activeSweetWidth * totalSpan) / 180f);
                }
                return;
            }

            if (sweetSpotTransform != null && sweetSpotTransform.parent is RectTransform barRect)
            {
                float barWidth = barRect.rect.width;
                float width = activeSweetWidth * barWidth;
                float posX = ((activeSweetStart + (activeSweetWidth * 0.5f)) * barWidth) - (barWidth * 0.5f);

                sweetSpotTransform.sizeDelta = new Vector2(width, sweetSpotTransform.sizeDelta.y);
                sweetSpotTransform.anchoredPosition = new Vector2(posX, 0f);
                sweetSpotTransform.gameObject.SetActive(activeMode == GaugeMode.TimingSweetSpot);
            }
        }

        private void UpdateMashArcVisual(float value)
        {
            if (mashFillArcImage == null) return;
            float totalSpan = Mathf.Abs(arcStartAngleZ - arcEndAngleZ);
            mashFillArcImage.rectTransform.localEulerAngles = new Vector3(0f, 0f, arcStartAngleZ - 90f);
            mashFillArcImage.fillAmount = Mathf.Clamp01((Mathf.Clamp01(value) * totalSpan) / 180f);
        }

        // ─────────────────────── AUTO GENERATE UI (FALLBACK) ───────────
        private void SetupUIIfMissing()
        {
            if (minigamePanel != null) return;

            // Pilih canvas aktif milik scene; abaikan overlay khusus (mis. clicker boss) yang bisa tersembunyi.
            Canvas canvas = null;
            foreach (Canvas candidate in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (candidate == null || !candidate.enabled || !candidate.gameObject.activeInHierarchy) continue;
                if (candidate.name == "BossLatchClickerCanvas") continue;
                if (candidate.renderMode == RenderMode.WorldSpace) continue;
                canvas = candidate;
                break;
            }
            if (canvas == null)
            {
                GameObject canvasObj = new GameObject("FishingCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
            }

            // Panel Minigame
            GameObject panel = new GameObject("MinigamePanel", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(canvas.transform, false);
            RectTransform panelRect = panel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.75f);
            panelRect.anchorMax = new Vector2(0.5f, 0.75f);
            panelRect.sizeDelta = new Vector2(460, 140);
            panel.GetComponent<Image>().color = new Color(0.1f, 0.12f, 0.16f, 0.85f);
            minigamePanel = panel;

            // Background Bar
            GameObject bar = new GameObject("GaugeBar", typeof(RectTransform), typeof(Image));
            bar.transform.SetParent(panel.transform, false);
            RectTransform barRect = bar.GetComponent<RectTransform>();
            barRect.sizeDelta = new Vector2(400, 32);
            barRect.anchoredPosition = new Vector2(0f, -5f);
            bar.GetComponent<Image>().color = new Color(0.2f, 0.22f, 0.28f, 1f);

            // Mash Fill (mode ButtonMash), diatur lewat anchorMax.x
            GameObject mashFill = new GameObject("MashFill", typeof(RectTransform), typeof(Image));
            mashFill.transform.SetParent(bar.transform, false);
            mashFillRect = mashFill.GetComponent<RectTransform>();
            mashFillRect.anchorMin = new Vector2(0f, 0f);
            mashFillRect.anchorMax = new Vector2(0.2f, 1f);
            mashFillRect.offsetMin = Vector2.zero;
            mashFillRect.offsetMax = Vector2.zero;
            mashFill.GetComponent<Image>().color = new Color(1f, 0.6f, 0.15f, 1f);
            mashFill.SetActive(false);

            // Sweet Spot Zone
            GameObject sweetSpot = new GameObject("SweetSpot", typeof(RectTransform), typeof(Image));
            sweetSpot.transform.SetParent(bar.transform, false);
            sweetSpotTransform = sweetSpot.GetComponent<RectTransform>();
            sweetSpotTransform.sizeDelta = new Vector2(100, 32);
            sweetSpot.GetComponent<Image>().color = new Color(0.15f, 0.85f, 0.35f, 0.85f);

            // Needle
            GameObject needle = new GameObject("Needle", typeof(RectTransform), typeof(Image));
            needle.transform.SetParent(bar.transform, false);
            needleTransform = needle.GetComponent<RectTransform>();
            needleTransform.sizeDelta = new Vector2(10, 46);
            needle.GetComponent<Image>().color = new Color(1f, 0.9f, 0.2f, 1f);

            // Timer bar tipis di bawah panel (opsional visual waktu)
            GameObject timerObj = new GameObject("TimerBar", typeof(RectTransform), typeof(Image));
            timerObj.transform.SetParent(panel.transform, false);
            RectTransform timerRect = timerObj.GetComponent<RectTransform>();
            timerRect.anchorMin = new Vector2(0f, 0f);
            timerRect.anchorMax = new Vector2(1f, 0f);
            timerRect.pivot = new Vector2(0.5f, 0f);
            timerRect.sizeDelta = new Vector2(0f, 6f);
            timerRect.anchoredPosition = Vector2.zero;
            Image timerImg = timerObj.GetComponent<Image>();
            timerImg.color = new Color(0.9f, 0.9f, 0.9f, 0.9f);
            // Tanpa sprite, fillAmount tidak jalan, jadi pakai skala X
            timerFillImage = null;
            timerBarRect = timerRect;

            // Prompt Text
            GameObject textObj = new GameObject("PromptText", typeof(RectTransform), typeof(Text));
            textObj.transform.SetParent(panel.transform, false);
            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchoredPosition = new Vector2(0f, 38f);
            textRect.sizeDelta = new Vector2(400, 30);
            promptText = textObj.GetComponent<Text>();
            promptText.text = "TEKAN [SPACE] DI ZONA HIJAU!";
            promptText.alignment = TextAnchor.MiddleCenter;
            promptText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            promptText.fontSize = 18;
            promptText.color = Color.white;

            // Result Text
            GameObject resObj = new GameObject("ResultText", typeof(RectTransform), typeof(Text));
            resObj.transform.SetParent(panel.transform, false);
            RectTransform resRect = resObj.GetComponent<RectTransform>();
            resRect.anchoredPosition = new Vector2(0f, -48f);
            resRect.sizeDelta = new Vector2(400, 30);
            resultText = resObj.GetComponent<Text>();
            resultText.text = "";
            resultText.alignment = TextAnchor.MiddleCenter;
            resultText.font = promptText.font;
            resultText.fontSize = 20;
            resultText.fontStyle = FontStyle.Bold;
            resultText.color = Color.yellow;
        }

        private RectTransform timerBarRect;

        private void LateUpdate()
        {
            // Timer bar auto-generate: perkecil lebar sesuai sisa waktu
            if (timerBarRect != null && isMinigameActive)
            {
                float t = Mathf.Clamp01(currentTimer / timeLimit);
                timerBarRect.anchorMax = new Vector2(t, 0f);
                timerBarRect.anchorMin = new Vector2(0f, 0f);
            }
        }
    }
}