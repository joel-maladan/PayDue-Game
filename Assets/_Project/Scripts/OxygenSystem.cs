using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Sistem Oksigen Pemain:
    /// - Bar diletakkan di bagian bawah layar.
    /// - Berkurang secara konstan hingga habis dalam 3 menit (normal).
    /// - Berkurang lebih cepat ketika tombol Shift ditekan (sprint).
    /// - Otomatis membuat UI Bar di bawah layar jika belum ada UI yang di-assign di Inspector.
    /// </summary>
    public class OxygenSystem : MonoBehaviour
    {
        public static OxygenSystem Instance { get; private set; }

        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Pengaturan Durasi & Pengurangan")]
        [Tooltip("Durasi total oksigen habis dalam kondisi normal (dalam menit). Default: 3 menit")]
        [SerializeField] private float normalDurationMinutes = 3f;

        [Tooltip("Pengali konsumsi oksigen saat pemain menekan tombol Shift / Sprint (misal: 2.5x lebih cepat)")]
        [SerializeField] private float sprintDrainMultiplier = 2.5f;

        [Header("Tampilan UI (Opsional)")]
        [Tooltip("Slider UI untuk bar oksigen. Kosongkan jika ingin auto-generate UI bar di bawah layar.")]
        [SerializeField] private Slider oxygenSlider;

        [Tooltip("Image fill untuk bar (alternatif selain slider).")]
        [SerializeField] private Image oxygenFillImage;

        [Tooltip("RectTransform dari objek bar yang akan menyusut (otomatis terisi jika pakai auto-generate).")]
        [SerializeField] private RectTransform oxygenBarFillRect;

        [Tooltip("Teks untuk menampilkan sisa waktu atau persentase (opsional).")]
        [SerializeField] private Text oxygenText;

        [Tooltip("Panel overlay kematian saat kehabisan oksigen (opsional; otomatis dibuat jika kosong).")]
        [SerializeField] private GameObject deathOverlayPanel;

        [Header("Spawn & Kematian (Death & Respawn)")]
        [Tooltip("Transform titik spawn. Jika kosong, otomatis menggunakan posisi awal Player saat game dimulai.")]
        [SerializeField] private Transform spawnPoint;

        [Tooltip("Jeda waktu (detik) saat mati sebelum teleport kembali ke spawn point")]
        [SerializeField] private float respawnDelay = 2f;

        [Tooltip("Aktifkan efek layar teks 'KEHABISAN OKSIGEN' saat mati")]
        [SerializeField] private bool showDeathScreen = true;

        [Header("Warna Bar Oksigen")]
        [SerializeField] private Color normalColor = new Color(0.36f, 0.93f, 0.88f, 1f);   // Cyan pixel-art (sesuai UI ref)
        [SerializeField] private Color warningColor = new Color(1f, 0.75f, 0.15f, 1f);     // Kuning oranye
        [SerializeField] private Color criticalColor = new Color(1f, 0.25f, 0.25f, 1f);    // Merah

        [Tooltip("Persentase (0.0 - 1.0) saat oksigen mulai berstatus kritis/berkedip")]
        [SerializeField, Range(0.05f, 0.35f)] private float criticalThreshold = 0.2f;

        [Header("Damage Rintangan & Invincibility (I-Frame)")]
        [Tooltip("Durasi kebal sementara (detik) setelah terkena rintangan atau serangan")]
        [SerializeField, Min(0f)] private float invincibilityDuration = 1.2f;

        [Tooltip("Kedipkan sprite pemain selama durasi kebal sementara")]
        [SerializeField] private bool enableHitBlink = true;

        [Tooltip("Interval kedip sprite saat i-frame (detik)")]
        [SerializeField, Min(0.02f)] private float hitBlinkInterval = 0.08f;

        [Tooltip("Warna flash singkat saat terkena damage oksigen")]
        [SerializeField] private Color hitFlashColor = new Color(1f, 0.35f, 0.35f, 1f);

        [Tooltip("Aktifkan screen shake saat terkena rintangan")]
        [SerializeField] private bool enableHitShake = true;
        [SerializeField, Min(0f)] private float hitShakeDuration = 0.22f;
        [SerializeField, Min(0f)] private float hitShakeMagnitude = 0.2f;

        [Header("Events")]
        [Tooltip("Dipanggil ketika oksigen berkurang karena terkena rintangan/serangan (nilai detik yang hilang)")]
        public UnityEvent<float> onOxygenDamaged;

        [Tooltip("Dipanggil ketika oksigen benar-benar habis")]
        public UnityEvent onOxygenEmpty;

        [Tooltip("Dipanggil ketika oksigen menyentuh batas kritis (< 20%)")]
        public UnityEvent onOxygenCritical;

        [Tooltip("Dipanggil ketika pemain mati kehabisan oksigen")]
        public UnityEvent onPlayerDied;

        [Tooltip("Dipanggil ketika pemain telah respawn dan oksigen terisi penuh kembali")]
        public UnityEvent onPlayerRespawn;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private float maxOxygenSeconds;
        private float currentOxygen;
        private bool isCriticalTriggered = false;
        private bool isEmptyTriggered = false;
        private bool isDrainPaused = false;
        private float invincibilityTimer = 0f;
        private float damageFlashTimer = 0f;

        private PlayerMovement playerMovement;
        private Rigidbody2D playerRb;
        private SpriteRenderer playerBodyRenderer;
        private Color playerBaseColor = Color.white;
        private Coroutine hitBlinkCoroutine;
        private Vector3 initialSpawnPosition;
        private GameObject deathOverlayObj;

        // Properti Publik
        public float CurrentOxygen => currentOxygen;
        public float MaxOxygen => maxOxygenSeconds;
        public float OxygenPercentage => Mathf.Clamp01(currentOxygen / maxOxygenSeconds);
        public bool IsOutOfOxygen => currentOxygen <= 0f;
        public bool IsInvincible => invincibilityTimer > 0f;

        /// <summary>
        /// Pengali laju drain oksigen (1 = normal Stage 1). Scene boss memakai 0.5 dari BossConfig.
        /// </summary>
        public float DrainRateMultiplier { get; set; } = 1f;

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

            maxOxygenSeconds = normalDurationMinutes * 60f;
            currentOxygen = maxOxygenSeconds;

            // Cari komponen PlayerMovement & Rigidbody2D
            playerMovement = GetComponent<PlayerMovement>() ?? FindAnyObjectByType<PlayerMovement>();
            if (playerMovement != null)
            {
                playerRb = playerMovement.GetComponent<Rigidbody2D>();
                initialSpawnPosition = playerMovement.transform.position;
                ResolvePlayerRenderer();
            }
            else if (spawnPoint != null)
            {
                initialSpawnPosition = spawnPoint.position;
            }
            else
            {
                initialSpawnPosition = transform.position;
            }

            // Setup UI otomatis jika belum di-assign di Inspector
            SetupUIIfMissing();
        }

        private void Start()
        {
            // Pastikan posisi spawn awal tersimpan tepat saat scene mulai
            if (playerMovement != null && spawnPoint == null)
            {
                initialSpawnPosition = playerMovement.transform.position;
            }

            UpdateUI();
        }

        private void Update()
        {
            if (invincibilityTimer > 0f)
            {
                invincibilityTimer = Mathf.Max(0f, invincibilityTimer - Time.deltaTime);
            }

            if (damageFlashTimer > 0f)
            {
                damageFlashTimer = Mathf.Max(0f, damageFlashTimer - Time.deltaTime);
                UpdateUI();
            }

            if (isEmptyTriggered || isDrainPaused) return;

            DrainOxygen();
            UpdateUI();
        }

        /// <summary>
        /// Mengurangi oksigen saat terkena rintangan laut, bahaya dungeon, atau serangan boss.
        /// Memicu knockback singkat, i-frame + kedip sprite, dan screen shake tanpa membatalkan gauge.
        /// Mengembalikan true jika damage diterima, false jika sedang kebal atau sudah kehabisan oksigen.
        /// </summary>
        public bool TakeOxygenDamage(
            float secondsToLose,
            Vector2 knockbackImpulse = default,
            float knockbackDuration = 0.22f,
            bool ignoreInvincibility = false)
        {
            if (isEmptyTriggered || secondsToLose <= 0f) return false;
            if (IsInvincible && !ignoreInvincibility) return false;

            currentOxygen = Mathf.Max(0f, currentOxygen - secondsToLose);
            invincibilityTimer = invincibilityDuration;
            damageFlashTimer = 0.25f;

            if (playerMovement != null && knockbackImpulse.sqrMagnitude > 0.001f)
            {
                playerMovement.ApplyKnockback(knockbackImpulse, knockbackDuration);
            }

            if (enableHitShake && hitShakeDuration > 0f && hitShakeMagnitude > 0f)
            {
                CameraShake.ShakeCamera(hitShakeDuration, hitShakeMagnitude);
            }

            if (enableHitBlink && invincibilityDuration > 0f)
            {
                StartHitBlink(invincibilityDuration);
            }

            onOxygenDamaged?.Invoke(secondsToLose);

            if (!isCriticalTriggered && OxygenPercentage <= criticalThreshold)
            {
                isCriticalTriggered = true;
                onOxygenCritical?.Invoke();
            }

            UpdateUI();

            if (currentOxygen <= 0f)
            {
                currentOxygen = 0f;
                isEmptyTriggered = true;
                onOxygenEmpty?.Invoke();
                StartCoroutine(DeathAndRespawnRoutine());
            }

            return true;
        }

        private void ResolvePlayerRenderer()
        {
            if (playerMovement == null) return;

            Transform visualRoot = playerMovement.transform.Find("VisualRoot");
            if (visualRoot != null)
            {
                playerBodyRenderer = visualRoot.GetComponent<SpriteRenderer>();
            }
            if (playerBodyRenderer == null)
            {
                playerBodyRenderer = playerMovement.GetComponentInChildren<SpriteRenderer>();
            }
            if (playerBodyRenderer != null)
            {
                playerBaseColor = playerBodyRenderer.color;
            }
        }

        private void StartHitBlink(float duration)
        {
            if (playerBodyRenderer == null) ResolvePlayerRenderer();
            if (playerBodyRenderer == null) return;

            if (hitBlinkCoroutine != null)
            {
                StopCoroutine(hitBlinkCoroutine);
            }
            hitBlinkCoroutine = StartCoroutine(HitBlinkRoutine(duration));
        }

        private void StopHitBlinkAndRestoreColor()
        {
            if (hitBlinkCoroutine != null)
            {
                StopCoroutine(hitBlinkCoroutine);
                hitBlinkCoroutine = null;
            }

            if (playerBodyRenderer != null)
            {
                playerBodyRenderer.color = playerBaseColor;
            }
        }

        private IEnumerator HitBlinkRoutine(float duration)
        {
            float elapsed = 0f;
            float interval = Mathf.Max(0.02f, hitBlinkInterval);

            // Flash merah singkat di awal hit
            playerBodyRenderer.color = hitFlashColor;
            yield return new WaitForSeconds(Mathf.Min(0.12f, duration));
            elapsed += Mathf.Min(0.12f, duration);

            bool dim = true;
            while (elapsed < duration && !isEmptyTriggered)
            {
                Color c = playerBaseColor;
                c.a = dim ? 0.35f : playerBaseColor.a;
                playerBodyRenderer.color = c;
                dim = !dim;

                yield return new WaitForSeconds(interval);
                elapsed += interval;
            }

            playerBodyRenderer.color = playerBaseColor;
            hitBlinkCoroutine = null;
        }

        /// <summary>
        /// Menjeda atau melanjutkan pengurangan oksigen (misal saat UI Chest terbuka).
        /// </summary>
        public void SetDrainPaused(bool paused)
        {
            isDrainPaused = paused;
        }

        // ─────────────────────── OXYGEN CONSUMPTION ────────────────────
        private void DrainOxygen()
        {
            // Cek apakah pemain sedang sprint (tekan shift)
            bool isSprinting = CheckIsSprinting();

            // Hitung laju pengurangan per detik
            float drainRate = DrainRateMultiplier; // 1 detik per detik pada kondisi normal
            if (isSprinting)
            {
                drainRate *= sprintDrainMultiplier;
            }

            // Kurangi oksigen
            currentOxygen -= drainRate * Time.deltaTime;

            // Cek status kritis (< 20%)
            if (!isCriticalTriggered && OxygenPercentage <= criticalThreshold)
            {
                isCriticalTriggered = true;
                onOxygenCritical?.Invoke();
                Debug.LogWarning("[OxygenSystem] Oksigen berada pada tingkat kritis!");
            }

            // Cek jika habis (Player Mati)
            if (currentOxygen <= 0f)
            {
                currentOxygen = 0f;
                isEmptyTriggered = true;
                onOxygenEmpty?.Invoke();
                Debug.LogError("[OxygenSystem] Oksigen habis! Player mati.");
                StartCoroutine(DeathAndRespawnRoutine());
            }
        }

        // ─────────────────────── DEATH & RESPAWN ────────────────────────
        private IEnumerator DeathAndRespawnRoutine()
        {
            StopHitBlinkAndRestoreColor();
            invincibilityTimer = 0f;
            onPlayerDied?.Invoke();

            // 1. Kunci dan hentikan gerak player
            if (playerMovement != null)
            {
                playerMovement.ClearKnockback();
                playerMovement.enabled = false;
            }
            if (playerRb != null)
            {
                playerRb.linearVelocity = Vector2.zero;
            }

            // 2. Tampilkan teks / overlay kematian jika diaktifkan
            if (showDeathScreen && deathOverlayObj != null)
            {
                deathOverlayObj.SetActive(true);
            }
            if (oxygenText != null)
            {
                oxygenText.text = "PLAYER MATI (KEHABISAN OKSIGEN)";
                oxygenText.color = Color.red;
            }

            // Jeda waktu kematian
            yield return new WaitForSeconds(respawnDelay);

            // 3. Teleport kembali ke spawn point
            Vector3 targetSpawn = spawnPoint != null ? spawnPoint.position : initialSpawnPosition;
            if (playerMovement != null)
            {
                playerMovement.transform.position = targetSpawn;
            }
            else
            {
                transform.position = targetSpawn;
            }

            if (playerRb != null)
            {
                playerRb.linearVelocity = Vector2.zero;
            }

            // 4. Sembunyikan death overlay
            if (deathOverlayObj != null)
            {
                deathOverlayObj.SetActive(false);
            }

            // 5. Pulihkan oksigen kembali penuh (100%)
            RefillFull();

            // Reset Bag dan Chest ke kondisi awal fase saat fase laut diulang
            PlayerInventoryManager.Instance?.ResetToPhaseStart();

            // 6. Aktifkan kembali kontrol player
            if (playerMovement != null)
            {
                playerMovement.enabled = true;
            }

            onPlayerRespawn?.Invoke();
            Debug.Log($"[OxygenSystem] Player telah di-respawn di {targetSpawn} dengan oksigen penuh!");
        }

        private bool CheckIsSprinting()
        {
            // Prioritas 1: Baca langsung dari PlayerMovement jika ada
            if (playerMovement != null && playerMovement.IsSprinting)
            {
                return true;
            }

            // Prioritas 2: Baca tombol Shift langsung via New Input System
            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed)
                {
                    return true;
                }
            }

            // Dukungan Gamepad (Left Stick / Shoulder)
            if (Gamepad.current != null)
            {
                if (Gamepad.current.leftShoulder.isPressed || Gamepad.current.leftTrigger.isPressed)
                {
                    return true;
                }
            }

            return false;
        }

        // ─────────────────────── REFILL & MANAGEMENT ───────────────────
        /// <summary>
        /// Mengisi ulang sejumlah oksigen (dalam satuan detik).
        /// Berguna untuk item gelembung oksigen atau tabung selam.
        /// </summary>
        public void AddOxygen(float secondsToAdd)
        {
            currentOxygen = Mathf.Clamp(currentOxygen + secondsToAdd, 0f, maxOxygenSeconds);
            if (OxygenPercentage > criticalThreshold)
            {
                isCriticalTriggered = false;
            }
            if (currentOxygen > 0f)
            {
                isEmptyTriggered = false;
            }
            UpdateUI();
        }

        /// <summary>
        /// Mengisi ulang oksigen hingga penuh (100%), misal saat naik ke permukaan air.
        /// </summary>
        public void RefillFull()
        {
            currentOxygen = maxOxygenSeconds;
            isCriticalTriggered = false;
            isEmptyTriggered = false;
            invincibilityTimer = 0f;
            damageFlashTimer = 0f;
            StopHitBlinkAndRestoreColor();
            UpdateUI();
        }

        /// <summary>
        /// Menerapkan warna bar dari UIThemeSettings tanpa mengubah logika oksigen.
        /// </summary>
        public void ApplyBarColors(Color normal, Color warning, Color critical)
        {
            normalColor = normal;
            warningColor = warning;
            criticalColor = critical;
            if (Application.isPlaying && maxOxygenSeconds > 0f)
            {
                UpdateUI();
            }
            else if (oxygenFillImage != null)
            {
                oxygenFillImage.color = normalColor;
            }
        }

        // ─────────────────────── UI UPDATE ─────────────────────────────
        private void UpdateUI()
        {
            float pct = OxygenPercentage;

            // 1. Update Slider jika ada
            if (oxygenSlider != null)
            {
                oxygenSlider.value = pct;
            }

            // 2. Update Image Fill (jika bertipe Filled dan ada sprite)
            if (oxygenFillImage != null)
            {
                if (oxygenFillImage.type == Image.Type.Filled && oxygenFillImage.sprite != null)
                {
                    oxygenFillImage.fillAmount = pct;
                }
                oxygenFillImage.color = GetCurrentColor(pct);
            }

            // 3. Update RectTransform Width / Anchor (Paling ampuh & universal untuk mengecilkan bar secara fisik)
            RectTransform targetRect = oxygenBarFillRect != null ? oxygenBarFillRect : 
                                       (oxygenFillImage != null ? oxygenFillImage.rectTransform : null);
            if (targetRect != null && (oxygenFillImage == null || oxygenFillImage.type != Image.Type.Filled || oxygenFillImage.sprite == null))
            {
                targetRect.anchorMin = new Vector2(0f, 0f);
                targetRect.anchorMax = new Vector2(pct, 1f);
                targetRect.offsetMin = Vector2.zero;
                targetRect.offsetMax = Vector2.zero;
            }

            // Update Text (format Menit:Detik)
            if (oxygenText != null)
            {
                int minutes = Mathf.FloorToInt(currentOxygen / 60f);
                int seconds = Mathf.FloorToInt(currentOxygen % 60f);
                oxygenText.text = $"O2: {minutes:00}:{seconds:00} ({Mathf.RoundToInt(pct * 100f)}%)";
            }
        }

        private Color GetCurrentColor(float pct)
        {
            if (damageFlashTimer > 0f)
            {
                return hitFlashColor;
            }

            if (pct <= criticalThreshold)
            {
                // Efek kedip merah saat kritis
                float pulse = Mathf.PingPong(Time.time * 4f, 1f);
                return Color.Lerp(criticalColor, Color.white, pulse * 0.35f);
            }
            else if (pct <= 0.5f)
            {
                float t = Mathf.InverseLerp(criticalThreshold, 0.5f, pct);
                return Color.Lerp(warningColor, normalColor, t);
            }

            return normalColor;
        }

        // ─────────────────────── AUTO GENERATE UI (FALLBACK) ───────────
        /// <summary>
        /// Membuat UI bar oksigen secara otomatis di bagian bawah layar jika di Inspector belum ada.
        /// </summary>
        private void SetupUIIfMissing()
        {
            if (deathOverlayPanel != null)
            {
                deathOverlayObj = deathOverlayPanel;
                deathOverlayObj.SetActive(false);
            }

            if (oxygenSlider != null || oxygenFillImage != null || oxygenBarFillRect != null)
            {
                if (showDeathScreen && deathOverlayObj == null)
                {
                    Canvas existingCanvas = FindAnyObjectByType<Canvas>();
                    if (existingCanvas != null)
                    {
                        Sprite fallbackSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);
                        CreateFallbackDeathOverlay(existingCanvas, fallbackSprite);
                    }
                }
                return;
            }

            // Cari Canvas di scene atau buat Canvas baru
            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                GameObject canvasObj = new GameObject("OxygenCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
            }

            // Pastikan Canvas tidak ber-skala nol
            if (canvas.transform.localScale.sqrMagnitude < 0.001f)
            {
                canvas.transform.localScale = Vector3.one;
            }

            // Buat sprite putih 4x4 agar image dapat dirender dan difill dengan sempurna
            Texture2D whiteTex = Texture2D.whiteTexture;
            Sprite whiteSprite = Sprite.Create(whiteTex, new Rect(0, 0, 4, 4), Vector2.one * 0.5f);

            // 1. Root HUD Oksigen di pojok kiri atas (sesuai referensi UI LAUT Figma)
            GameObject hudRoot = new GameObject("OxygenBar_HUD", typeof(RectTransform));
            hudRoot.transform.SetParent(canvas.transform, false);

            RectTransform rootRect = hudRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(0f, 1f);
            rootRect.anchorMax = new Vector2(0f, 1f);
            rootRect.pivot = new Vector2(0f, 1f);
            rootRect.anchoredPosition = new Vector2(28f, -24f);
            rootRect.sizeDelta = new Vector2(400f, 64f);

            Color borderSlate = new Color(0.18f, 0.27f, 0.31f, 1f);
            Color emptySlate = new Color(0.13f, 0.19f, 0.22f, 0.92f);

            // Label "OXYGEN" di kiri atas bar
            GameObject titleObj = new GameObject("OxygenLabel", typeof(RectTransform), typeof(Text));
            titleObj.transform.SetParent(hudRoot.transform, false);
            RectTransform titleRect = titleObj.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(0f, 1f);
            titleRect.anchoredPosition = new Vector2(4f, 0f);
            titleRect.sizeDelta = new Vector2(220f, 22f);

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            Text titleText = titleObj.GetComponent<Text>();
            titleText.font = uiFont;
            titleText.fontSize = 16;
            titleText.fontStyle = FontStyle.Bold;
            titleText.alignment = TextAnchor.MiddleLeft;
            titleText.color = new Color(0.78f, 0.92f, 0.94f, 1f);
            titleText.text = "OXYGEN";
            Outline titleOutline = titleObj.AddComponent<Outline>();
            titleOutline.effectColor = borderSlate;
            titleOutline.effectDistance = new Vector2(1.5f, -1.5f);

            // Ikon pixel O2 di sisi kiri bar
            GameObject iconOuter = new GameObject("OxygenIcon", typeof(RectTransform), typeof(Image));
            iconOuter.transform.SetParent(hudRoot.transform, false);
            RectTransform iconRect = iconOuter.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0f);
            iconRect.anchorMax = new Vector2(0f, 0f);
            iconRect.pivot = new Vector2(0f, 0f);
            iconRect.anchoredPosition = new Vector2(0f, 2f);
            iconRect.sizeDelta = new Vector2(36f, 36f);
            Image iconOuterImg = iconOuter.GetComponent<Image>();
            iconOuterImg.sprite = whiteSprite;
            iconOuterImg.color = borderSlate;

            GameObject iconMid = new GameObject("IconMid", typeof(RectTransform), typeof(Image));
            iconMid.transform.SetParent(iconOuter.transform, false);
            RectTransform iconMidRect = iconMid.GetComponent<RectTransform>();
            iconMidRect.anchorMin = Vector2.zero;
            iconMidRect.anchorMax = Vector2.one;
            iconMidRect.offsetMin = new Vector2(4f, 4f);
            iconMidRect.offsetMax = new Vector2(-4f, -4f);
            Image iconMidImg = iconMid.GetComponent<Image>();
            iconMidImg.sprite = whiteSprite;
            iconMidImg.color = normalColor;

            GameObject iconCore = new GameObject("IconCore", typeof(RectTransform), typeof(Image));
            iconCore.transform.SetParent(iconMid.transform, false);
            RectTransform iconCoreRect = iconCore.GetComponent<RectTransform>();
            iconCoreRect.anchorMin = Vector2.zero;
            iconCoreRect.anchorMax = Vector2.one;
            iconCoreRect.offsetMin = new Vector2(6f, 6f);
            iconCoreRect.offsetMax = new Vector2(-6f, -6f);
            Image iconCoreImg = iconCore.GetComponent<Image>();
            iconCoreImg.sprite = whiteSprite;
            iconCoreImg.color = new Color(0.86f, 0.99f, 1f, 1f);

            // Container Bar Oksigen di sebelah kanan ikon
            GameObject barContainer = new GameObject("BarFrame", typeof(RectTransform), typeof(Image));
            barContainer.transform.SetParent(hudRoot.transform, false);

            RectTransform containerRect = barContainer.GetComponent<RectTransform>();
            containerRect.anchorMin = new Vector2(0f, 0f);
            containerRect.anchorMax = new Vector2(0f, 0f);
            containerRect.pivot = new Vector2(0f, 0f);
            containerRect.anchoredPosition = new Vector2(42f, 5f);
            containerRect.sizeDelta = new Vector2(330f, 30f);

            Image bgImg = barContainer.GetComponent<Image>();
            bgImg.sprite = whiteSprite;
            bgImg.color = borderSlate;

            // Latar dalam bar
            GameObject innerBg = new GameObject("BarInnerBg", typeof(RectTransform), typeof(Image));
            innerBg.transform.SetParent(barContainer.transform, false);
            RectTransform innerBgRect = innerBg.GetComponent<RectTransform>();
            innerBgRect.anchorMin = Vector2.zero;
            innerBgRect.anchorMax = Vector2.one;
            innerBgRect.offsetMin = new Vector2(4f, 4f);
            innerBgRect.offsetMax = new Vector2(-4f, -4f);
            Image innerBgImg = innerBg.GetComponent<Image>();
            innerBgImg.sprite = whiteSprite;
            innerBgImg.color = emptySlate;

            // 2. Area Dalam Bar
            GameObject fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(innerBg.transform, false);
            RectTransform areaRect = fillArea.GetComponent<RectTransform>();
            areaRect.anchorMin = new Vector2(0f, 0f);
            areaRect.anchorMax = new Vector2(1f, 1f);
            areaRect.offsetMin = Vector2.zero;
            areaRect.offsetMax = Vector2.zero;

            // 3. Batang Bar Pengisi (Fill) yang akan memendek/menyusut
            GameObject fillObj = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillObj.transform.SetParent(fillArea.transform, false);

            RectTransform fillRect = fillObj.GetComponent<RectTransform>();
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(1f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            oxygenBarFillRect = fillRect;

            oxygenFillImage = fillObj.GetComponent<Image>();
            oxygenFillImage.sprite = whiteSprite;
            oxygenFillImage.type = Image.Type.Filled;
            oxygenFillImage.fillMethod = Image.FillMethod.Horizontal;
            oxygenFillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            oxygenFillImage.color = normalColor;

            // 4. Teks Oksigen di tengah bar
            GameObject textObj = new GameObject("OxygenText", typeof(RectTransform), typeof(Text));
            textObj.transform.SetParent(barContainer.transform, false);

            RectTransform textRect = textObj.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            oxygenText = textObj.GetComponent<Text>();
            oxygenText.alignment = TextAnchor.MiddleCenter;
            oxygenText.font = uiFont;
            oxygenText.fontSize = 14;
            oxygenText.fontStyle = FontStyle.Bold;
            oxygenText.color = Color.white;
            oxygenText.text = "O2: 03:00 (100%)";

            // Outline teks agar selalu terbaca jelas di atas warna bar apapun
            Outline textOutline = textObj.AddComponent<Outline>();
            textOutline.effectColor = new Color(0f, 0f, 0f, 0.9f);
            textOutline.effectDistance = new Vector2(1f, -1f);

            // 5. Layar Notifikasi Kematian (Death Overlay)
            if (deathOverlayObj == null)
            {
                CreateFallbackDeathOverlay(canvas, whiteSprite);
            }
        }

        private void CreateFallbackDeathOverlay(Canvas canvas, Sprite whiteSprite)
        {
            Font fallbackFont = oxygenText != null && oxygenText.font != null
                ? oxygenText.font
                : (Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf"));

            deathOverlayObj = new GameObject("DeathOverlay", typeof(RectTransform), typeof(Image));
            deathOverlayObj.transform.SetParent(canvas.transform, false);

            RectTransform overlayRect = deathOverlayObj.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            Image overlayImg = deathOverlayObj.GetComponent<Image>();
            overlayImg.sprite = whiteSprite;
            overlayImg.color = new Color(0.2f, 0.04f, 0.04f, 0.8f);

            GameObject noticeObj = new GameObject("DeathNoticeText", typeof(RectTransform), typeof(Text));
            noticeObj.transform.SetParent(deathOverlayObj.transform, false);

            RectTransform noticeRect = noticeObj.GetComponent<RectTransform>();
            noticeRect.anchorMin = new Vector2(0.5f, 0.5f);
            noticeRect.anchorMax = new Vector2(0.5f, 0.5f);
            noticeRect.sizeDelta = new Vector2(800f, 160f);

            Text noticeText = noticeObj.GetComponent<Text>();
            noticeText.alignment = TextAnchor.MiddleCenter;
            noticeText.font = fallbackFont;
            noticeText.fontSize = 28;
            noticeText.fontStyle = FontStyle.Bold;
            noticeText.color = new Color(1f, 0.35f, 0.35f, 1f);
            noticeText.text = "KEHABISAN OKSIGEN!\n\nKembali ke Titik Awal...";

            deathOverlayObj.SetActive(false);
        }
    }
}
