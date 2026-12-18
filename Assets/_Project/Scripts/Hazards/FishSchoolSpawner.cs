using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Dynamic Spawner untuk event "Gerombolan Ikan Numpang Lewat":
    /// 1. Memicu event acak tiap 12-18 detik di ketinggian Y Acep (otomatis mati di zona aman dekat Chest/permukaan).
    /// 2. Menampilkan indikator hitbox merah berkedip (world-space) + tanda seru '!' di tepi layar arah datangnya selama 1.6 detik.
    /// 3. Menunda spawn baru jika pemain sedang Fishing Gauge atau membuka Chest UI.
    /// 4. Meluncurkan konvoi panjang FishSchoolRush melesat cepat menembus layar lalu langsung hilang.
    /// </summary>
    public class FishSchoolSpawner : MonoBehaviour
    {
        [Header("Jadwal & Zona Aman")]
        [Tooltip("Jeda awal (detik) setelah scene dimulai sebelum peluang event pertama")]
        [SerializeField, Min(1f)] private float initialDelay = 6f;

        [Tooltip("Interval minimum antar event gerombolan ikan (detik)")]
        [SerializeField, Min(2f)] private float minSpawnInterval = 12f;

        [Tooltip("Interval maksimum antar event gerombolan ikan (detik)")]
        [SerializeField, Min(2f)] private float maxSpawnInterval = 18f;

        [Tooltip("Batas atas Y yang boleh memicu event (di atas nilai ini = zona aman dekat Chest/permukaan)")]
        [SerializeField] private float maxAllowedPlayerY = 4.5f;

        [Tooltip("Variasi acak kecil pada Y jalur agar tidak selalu tepat 100% di tengah badan Acep")]
        [SerializeField, Min(0f)] private float verticalJitter = 0.35f;

        [Header("Telegraph Warning (Hitbox Merah + Tanda Seru '!')")]
        [Tooltip("Durasi warning sebelum gerombolan melintas (detik)")]
        [SerializeField, Min(0.4f)] private float warningDuration = 1.6f;

        [Tooltip("Tinggi jalur hitbox merah (Unity units)")]
        [SerializeField, Min(0.6f)] private float laneHeight = 1.55f;

        [SerializeField] private Color laneFillColor = new Color(1f, 0.14f, 0.18f, 0.24f);
        [SerializeField] private Color laneBorderColor = new Color(1f, 0.28f, 0.28f, 0.92f);
        [SerializeField] private Color badgeBgColor = new Color(0.86f, 0.14f, 0.18f, 0.96f);
        [SerializeField] private Color badgeBorderColor = new Color(1f, 0.88f, 0.32f, 1f);

        [Header("Konvoi Gerombolan Ikan")]
        [Tooltip("Kecepatan melesat konvoi (Unity units/detik)")]
        [SerializeField, Min(4f)] private float rushSpeed = 14.5f;

        [Tooltip("Panjang konvoi memanjang (Unity units)")]
        [SerializeField, Min(2.5f)] private float convoyLength = 6.2f;

        [Tooltip("Damage oksigen (detik) saat Acep tertabrak gerombolan")]
        [SerializeField, Min(1f)] private float oxygenDamage = 18f;

        [SerializeField, Min(0f)] private float knockbackForce = 8.5f;
        [SerializeField, Min(0.05f)] private float knockbackDuration = 0.24f;

        [Header("Aset Visual")]
        [SerializeField] private Sprite schoolClusterSprite;
        [SerializeField] private Sprite singleFishSprite;
        [SerializeField] private Material fishSpriteMaterial;
        [SerializeField] private Material bubbleParticleMaterial;
        [SerializeField] private int fishSortingOrder = 4;
        [Tooltip("Sorting layer ikan konvoi dan jalur peringatan. Harus di depan layer Background.")]
        [SerializeField] private string fishSortingLayer = "Entities";

        [Header("Events (untuk SFX / Efek Tambahan)")]
        public UnityEvent onWarningStarted;
        public UnityEvent onRushStarted;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private PlayerMovement playerMovement;
        private BagChestUI bagChestUI;
        private Camera mainCam;

        private float spawnTimer;
        private bool isEventRunning;

        // Warning UI & World Objects (diciptakan sekali lalu di-reuse)
        private Sprite whitePixelSprite;
        private GameObject laneRoot;
        private SpriteRenderer laneFillRenderer;
        private SpriteRenderer laneTopBorder;
        private SpriteRenderer laneBottomBorder;

        private GameObject warningCanvasObj;
        private RectTransform warningCanvasRect;
        private RectTransform edgeBadgeRect;
        private Image edgeBadgeBg;
        private Image edgeBadgeBorder;
        private Text edgeBadgeText;
        private Text edgeArrowText;

        private void Start()
        {
            playerMovement = FindAnyObjectByType<PlayerMovement>();
            bagChestUI = FindAnyObjectByType<BagChestUI>();
            mainCam = Camera.main;

            EnsureWarningVisuals();
            HideWarningVisuals();

            spawnTimer = initialDelay;
        }

        private void OnDestroy()
        {
            if (laneRoot != null) Destroy(laneRoot);
            if (warningCanvasObj != null) Destroy(warningCanvasObj);
        }

        private void Update()
        {
            if (isEventRunning) return;

            if (playerMovement == null)
            {
                playerMovement = FindAnyObjectByType<PlayerMovement>();
                if (playerMovement == null) return;
            }

            if (mainCam == null) mainCam = Camera.main;
            if (mainCam == null) return;

            // Fairness guard: jangan habiskan timer atau mulai spawn baru saat kondisi aman / UI / gauge aktif
            if (IsSpawnBlockedByFairness()) return;

            spawnTimer -= Time.deltaTime;
            if (spawnTimer <= 0f)
            {
                StartCoroutine(RunTelegraphAndRushRoutine());
            }
        }

        /// <summary>
        /// Memicu event gerombolan ikan seketika (berguna untuk testing atau trigger skrip lain).
        /// </summary>
        [ContextMenu("Trigger Fish School Rush Now")]
        public void TriggerRushNow()
        {
            if (isEventRunning) return;
            if (playerMovement == null) playerMovement = FindAnyObjectByType<PlayerMovement>();
            if (mainCam == null) mainCam = Camera.main;
            if (playerMovement == null || mainCam == null) return;

            StartCoroutine(RunTelegraphAndRushRoutine());
        }

        private bool IsSpawnBlockedByFairness()
        {
            // 1. Pemain sedang di zona aman dekat Chest / permukaan
            if (playerMovement.transform.position.y > maxAllowedPlayerY) return true;

            // 2. Pemain sedang dalam minigame Fishing Gauge (gerak terkunci)
            if (FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive) return true;

            // 3. UI Chest sedang terbuka
            if (bagChestUI != null && bagChestUI.IsOpen) return true;

            // 4. Pemain sedang mati / respawn kehabisan oksigen
            if (OxygenSystem.Instance != null && OxygenSystem.Instance.IsOutOfOxygen) return true;

            // 5. Kontrol gerak pemain sedang dinonaktifkan
            if (!playerMovement.enabled) return true;

            return false;
        }

        private IEnumerator RunTelegraphAndRushRoutine()
        {
            isEventRunning = true;

            // Kunci posisi Y jalur & arah datang acak (kiri -> kanan atau kanan -> kiri)
            float rawY = playerMovement.transform.position.y + Random.Range(-verticalJitter, verticalJitter);
            float lockedLaneY = Mathf.Min(rawY, maxAllowedPlayerY - (laneHeight * 0.5f));
            float dirX = Random.value < 0.5f ? 1f : -1f; // +1 = datang dari kiri ke kanan, -1 = dari kanan ke kiri

            onWarningStarted?.Invoke();

            // ── FASE 1: TELEGRAPH WARNING (1.6 detik) ───────────────────
            ShowWarningVisuals(dirX);
            float elapsed = 0f;

            while (elapsed < warningDuration)
            {
                elapsed += Time.deltaTime;
                float norm = Mathf.Clamp01(elapsed / warningDuration);

                // Kedip pelan di awal, makin cepat di 0.6 detik terakhir
                float blinkFreq = norm > 0.62f ? 22f : 9f;
                float pulse = 0.5f + (0.5f * Mathf.Sin(elapsed * blinkFreq));

                UpdateLaneTransformAndBlink(lockedLaneY, pulse, norm);
                UpdateEdgeBadgeTransformAndBlink(lockedLaneY, dirX, pulse, norm);

                yield return null;
            }

            // ── FASE 2: LANCARKAN KONVOI GEROMBOLAN IKAN ────────────────
            if (edgeBadgeRect != null) edgeBadgeRect.gameObject.SetActive(false);

            SpawnConvoy(lockedLaneY, dirX);
            onRushStarted?.Invoke();

            // Pudarkan pita merah dengan halus saat ikan mulai menyapu layar
            float fadeDuration = 0.25f;
            float fadeElapsed = 0f;
            while (fadeElapsed < fadeDuration)
            {
                fadeElapsed += Time.deltaTime;
                float alphaMul = 1f - Mathf.Clamp01(fadeElapsed / fadeDuration);
                UpdateLaneAlpha(alphaMul);
                yield return null;
            }

            HideWarningVisuals();

            // Jadwalkan event berikutnya
            spawnTimer = Random.Range(Mathf.Min(minSpawnInterval, maxSpawnInterval), Mathf.Max(minSpawnInterval, maxSpawnInterval));
            isEventRunning = false;
        }

        private void SpawnConvoy(float laneY, float dirX)
        {
            float halfViewWidth = GetCameraHalfWidth();
            float camX = mainCam != null ? mainCam.transform.position.x : playerMovement.transform.position.x;

            float spawnMargin = (convoyLength * 0.55f) + 2.5f;
            float spawnX = camX - (dirX * (halfViewWidth + spawnMargin));
            float exitX = camX + (dirX * (halfViewWidth + 3.5f));

            GameObject rushObj = new GameObject("FishSchoolRush_Active");
            rushObj.transform.position = new Vector3(spawnX, laneY, 0f);

            rushObj.AddComponent<Rigidbody2D>();
            rushObj.AddComponent<BoxCollider2D>();
            rushObj.AddComponent<SeaHazard>();
            FishSchoolRush rush = rushObj.AddComponent<FishSchoolRush>();

            rush.SortingLayerName = fishSortingLayer;
            rush.Initialize(
                dirX,
                rushSpeed,
                exitX,
                laneHeight,
                convoyLength,
                oxygenDamage,
                knockbackForce,
                knockbackDuration,
                schoolClusterSprite,
                singleFishSprite,
                fishSpriteMaterial,
                bubbleParticleMaterial,
                fishSortingOrder
            );
        }

        // ─────────────────────── VISUAL WARNING SETUP ──────────────────
        private void EnsureWarningVisuals()
        {
            if (whitePixelSprite == null)
            {
                whitePixelSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            }

            if (laneRoot == null)
            {
                Shader unlitShader = Shader.Find("Sprites/Default");
                Material unlitMat = unlitShader != null ? new Material(unlitShader) : null;

                laneRoot = new GameObject("FishSchool_WarningLane");

                GameObject fillObj = new GameObject("Fill");
                fillObj.transform.SetParent(laneRoot.transform, false);
                laneFillRenderer = fillObj.AddComponent<SpriteRenderer>();
                laneFillRenderer.sprite = whitePixelSprite;
                laneFillRenderer.sortingLayerName = fishSortingLayer;
                laneFillRenderer.sortingOrder = 15;
                if (unlitMat != null) laneFillRenderer.sharedMaterial = unlitMat;

                GameObject topObj = new GameObject("BorderTop");
                topObj.transform.SetParent(laneRoot.transform, false);
                laneTopBorder = topObj.AddComponent<SpriteRenderer>();
                laneTopBorder.sprite = whitePixelSprite;
                laneTopBorder.sortingLayerName = fishSortingLayer;
                laneTopBorder.sortingOrder = 16;
                if (unlitMat != null) laneTopBorder.sharedMaterial = unlitMat;

                GameObject botObj = new GameObject("BorderBottom");
                botObj.transform.SetParent(laneRoot.transform, false);
                laneBottomBorder = botObj.AddComponent<SpriteRenderer>();
                laneBottomBorder.sprite = whitePixelSprite;
                laneBottomBorder.sortingLayerName = fishSortingLayer;
                laneBottomBorder.sortingOrder = 16;
                if (unlitMat != null) laneBottomBorder.sharedMaterial = unlitMat;
            }

            if (warningCanvasObj == null)
            {
                warningCanvasObj = new GameObject("FishSchool_WarningCanvas", typeof(Canvas), typeof(CanvasScaler));
                Canvas canvas = warningCanvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 60;

                CanvasScaler scaler = warningCanvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;

                warningCanvasRect = warningCanvasObj.GetComponent<RectTransform>();

                Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

                // Badge tepi layar: kotak merah berbingkai kuning/emas dengan tanda seru "!" + panah arah
                GameObject badgeObj = new GameObject("EdgeWarningBadge", typeof(RectTransform), typeof(Image));
                badgeObj.transform.SetParent(warningCanvasObj.transform, false);
                edgeBadgeRect = badgeObj.GetComponent<RectTransform>();
                edgeBadgeRect.anchorMin = new Vector2(0f, 0.5f);
                edgeBadgeRect.anchorMax = new Vector2(0f, 0.5f);
                edgeBadgeRect.pivot = new Vector2(0.5f, 0.5f);
                edgeBadgeRect.sizeDelta = new Vector2(82f, 82f);

                edgeBadgeBorder = badgeObj.GetComponent<Image>();
                edgeBadgeBorder.sprite = whitePixelSprite;
                edgeBadgeBorder.color = badgeBorderColor;
                edgeBadgeBorder.raycastTarget = false;

                GameObject innerObj = new GameObject("Inner", typeof(RectTransform), typeof(Image));
                innerObj.transform.SetParent(badgeObj.transform, false);
                RectTransform innerRect = innerObj.GetComponent<RectTransform>();
                innerRect.anchorMin = Vector2.zero;
                innerRect.anchorMax = Vector2.one;
                innerRect.offsetMin = new Vector2(5f, 5f);
                innerRect.offsetMax = new Vector2(-5f, -5f);

                edgeBadgeBg = innerObj.GetComponent<Image>();
                edgeBadgeBg.sprite = whitePixelSprite;
                edgeBadgeBg.color = badgeBgColor;
                edgeBadgeBg.raycastTarget = false;

                // Simbol "!" besar di tengah
                GameObject bangObj = new GameObject("ExclamationText", typeof(RectTransform), typeof(Text));
                bangObj.transform.SetParent(innerObj.transform, false);
                RectTransform bangRect = bangObj.GetComponent<RectTransform>();
                bangRect.anchorMin = Vector2.zero;
                bangRect.anchorMax = Vector2.one;
                bangRect.offsetMin = Vector2.zero;
                bangRect.offsetMax = Vector2.zero;

                edgeBadgeText = bangObj.GetComponent<Text>();
                edgeBadgeText.font = uiFont;
                edgeBadgeText.fontSize = 46;
                edgeBadgeText.fontStyle = FontStyle.Bold;
                edgeBadgeText.alignment = TextAnchor.MiddleCenter;
                edgeBadgeText.color = Color.white;
                edgeBadgeText.text = "!";
                edgeBadgeText.raycastTarget = false;

                Outline bangOutline = bangObj.AddComponent<Outline>();
                bangOutline.effectColor = new Color(0.2f, 0f, 0f, 0.95f);
                bangOutline.effectDistance = new Vector2(2f, -2f);

                // Panah arah kecil di samping kotak ("»" untuk datang dari kiri, "«" untuk dari kanan)
                GameObject arrowObj = new GameObject("DirectionArrow", typeof(RectTransform), typeof(Text));
                arrowObj.transform.SetParent(badgeObj.transform, false);
                RectTransform arrowRect = arrowObj.GetComponent<RectTransform>();
                arrowRect.anchorMin = new Vector2(0.5f, 0.5f);
                arrowRect.anchorMax = new Vector2(0.5f, 0.5f);
                arrowRect.sizeDelta = new Vector2(46f, 64f);

                edgeArrowText = arrowObj.GetComponent<Text>();
                edgeArrowText.font = uiFont;
                edgeArrowText.fontSize = 36;
                edgeArrowText.fontStyle = FontStyle.Bold;
                edgeArrowText.alignment = TextAnchor.MiddleCenter;
                edgeArrowText.color = badgeBorderColor;
                edgeArrowText.text = "»";
                edgeArrowText.raycastTarget = false;

                Outline arrowOutline = arrowObj.AddComponent<Outline>();
                arrowOutline.effectColor = new Color(0.25f, 0f, 0f, 0.95f);
                arrowOutline.effectDistance = new Vector2(2f, -2f);
            }
        }

        private void ShowWarningVisuals(float dirX)
        {
            if (laneRoot != null) laneRoot.SetActive(true);
            if (edgeBadgeRect != null)
            {
                edgeBadgeRect.gameObject.SetActive(true);

                bool fromLeft = dirX > 0f;
                float anchorX = fromLeft ? 0f : 1f;
                edgeBadgeRect.anchorMin = new Vector2(anchorX, 0.5f);
                edgeBadgeRect.anchorMax = new Vector2(anchorX, 0.5f);

                if (edgeArrowText != null)
                {
                    edgeArrowText.text = fromLeft ? "»" : "«";
                    edgeArrowText.rectTransform.anchoredPosition = new Vector2(fromLeft ? 58f : -58f, 0f);
                }
            }
        }

        private void HideWarningVisuals()
        {
            if (laneRoot != null) laneRoot.SetActive(false);
            if (edgeBadgeRect != null) edgeBadgeRect.gameObject.SetActive(false);
        }

        private void UpdateLaneTransformAndBlink(float laneY, float pulse, float normalizedProgress)
        {
            if (laneRoot == null || mainCam == null) return;

            float camX = mainCam.transform.position.x;
            float laneWidth = (GetCameraHalfWidth() * 2f) + 14f;
            float borderThickness = 0.085f;

            laneRoot.transform.position = new Vector3(camX, laneY, 0f);

            if (laneFillRenderer != null)
            {
                laneFillRenderer.transform.localPosition = Vector3.zero;
                laneFillRenderer.transform.localScale = new Vector3(laneWidth, laneHeight, 1f);
                Color c = laneFillColor;
                c.a = Mathf.Lerp(laneFillColor.a * 0.45f, laneFillColor.a * (1.25f + normalizedProgress * 0.35f), pulse);
                laneFillRenderer.color = c;
            }

            if (laneTopBorder != null)
            {
                laneTopBorder.transform.localPosition = new Vector3(0f, laneHeight * 0.5f, 0f);
                laneTopBorder.transform.localScale = new Vector3(laneWidth, borderThickness, 1f);
                Color bc = laneBorderColor;
                bc.a = Mathf.Lerp(0.45f, 1f, pulse);
                laneTopBorder.color = bc;
            }

            if (laneBottomBorder != null)
            {
                laneBottomBorder.transform.localPosition = new Vector3(0f, -laneHeight * 0.5f, 0f);
                laneBottomBorder.transform.localScale = new Vector3(laneWidth, borderThickness, 1f);
                Color bc = laneBorderColor;
                bc.a = Mathf.Lerp(0.45f, 1f, pulse);
                laneBottomBorder.color = bc;
            }
        }

        private void UpdateLaneAlpha(float alphaMul)
        {
            if (laneFillRenderer != null)
            {
                Color c = laneFillRenderer.color;
                c.a *= alphaMul;
                laneFillRenderer.color = c;
            }
            if (laneTopBorder != null)
            {
                Color c = laneTopBorder.color;
                c.a *= alphaMul;
                laneTopBorder.color = c;
            }
            if (laneBottomBorder != null)
            {
                Color c = laneBottomBorder.color;
                c.a *= alphaMul;
                laneBottomBorder.color = c;
            }
        }

        private void UpdateEdgeBadgeTransformAndBlink(float laneY, float dirX, float pulse, float normalizedProgress)
        {
            if (edgeBadgeRect == null || mainCam == null || warningCanvasRect == null) return;

            Vector3 viewport = mainCam.WorldToViewportPoint(new Vector3(mainCam.transform.position.x, laneY, 0f));
            float canvasHeight = warningCanvasRect.rect.height > 1f ? warningCanvasRect.rect.height : 1080f;

            float yFromCenter = (viewport.y - 0.5f) * canvasHeight;
            float maxOffsetY = (canvasHeight * 0.5f) - 96f;
            float clampedY = Mathf.Clamp(yFromCenter, -maxOffsetY, maxOffsetY);

            bool fromLeft = dirX > 0f;
            float edgeX = fromLeft ? 68f : -68f;
            edgeBadgeRect.anchoredPosition = new Vector2(edgeX, clampedY);

            float scale = 1f + (pulse * (0.12f + normalizedProgress * 0.1f));
            edgeBadgeRect.localScale = new Vector3(scale, scale, 1f);

            if (edgeBadgeBg != null)
            {
                edgeBadgeBg.color = Color.Lerp(badgeBgColor, new Color(1f, 0.28f, 0.22f, 1f), pulse);
            }
        }

        private float GetCameraHalfWidth()
        {
            if (mainCam == null) return 10f;
            if (mainCam.orthographic)
            {
                return mainCam.orthographicSize * mainCam.aspect;
            }
            return 10f;
        }
    }
}
