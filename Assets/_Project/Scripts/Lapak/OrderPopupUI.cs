using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Mengelola antarmuka Lapak Acep tanpa pop-up (layout split atas-bawah):
    /// - HUD atas tipis: Hari, Sisa Ikan, status Selo/JAM RAMAI!, Streak, dan Bar Progres Sewa.
    /// - Bawah kiri (70%): Akuarium Berenang aktif dengan strip stok & tooltip nama ikan saat hover.
    /// - Bawah kanan (30%): Stasiun Kresek 3-slot + tombol "Ikat & Serahkan".
    /// - Animasi penyerahan kresek meluncur ala Balatro (squash-stretch ikat -> kurva busur ke pelanggan -> score pop miring).
    /// </summary>
    public class OrderPopupUI : MonoBehaviour
    {
        [Header("Referensi Legacy (Dipertahankan untuk kompatibilitas scene)")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private UnityEngine.UI.Image requestedFishIcon;
        [SerializeField] private UnityEngine.UI.Text requestedFishNameText;
        [SerializeField] private Transform aquariumGridContainer;
        [SerializeField] private DraggableFishIcon draggableFishPrefab;
        [SerializeField] private KresekDropSlot kresekSlot;
        [SerializeField] private UnityEngine.UI.Button submitButton;
        [SerializeField] private UnityEngine.UI.Text feedbackText;

        [Header("Pengaturan Akuarium Berenang")]
        [SerializeField] private Vector2 swimmingFishSize = new Vector2(88f, 88f);
        [SerializeField, Min(1)] private int maxVisibleFishPerType = 12;

        [Header("Animasi Kresek & Score Pop (Ala Balatro)")]
        [SerializeField, Min(0.05f)] private float tiePopDuration = 0.13f;
        [SerializeField, Min(0.10f)] private float flyArcDuration = 0.26f;
        [SerializeField, Min(20f)] private float flyArcHeight = 165f;
        [SerializeField] private Sprite customKresekSprite;

        [Header("Pengaturan Pembayaran")]
        [SerializeField, Min(0)] private int wrongFishPayment = 0;
        [SerializeField, Min(0)] private int fallbackFishPrice = 100;

        [Header("Database & Placeholder Visual")]
        [SerializeField] private List<FishData> fishDatabase = new List<FishData>();
        [SerializeField] private Sprite placeholderSprite;

        [Header("Audio Hooks (Pasang SFX di Inspector)")]
        [SerializeField] private UnityEvent onFishGrabbed;
        [SerializeField] private UnityEvent onFishDroppedInKresek;
        [SerializeField] private UnityEvent onKresekTiedAndThrown;
        [SerializeField] private UnityEvent onOrderSuccess;
        [SerializeField] private UnityEvent onOrderTipBonus;
        [SerializeField] private UnityEvent onOrderWrong;
        [SerializeField] private UnityEvent onCustomerExpired;

        private readonly List<DraggableFishIcon> spawnedIcons = new List<DraggableFishIcon>();
        private readonly List<KresekDropSlot.PackedFishEntry> packedFish = new List<KresekDropSlot.PackedFishEntry>();
        private readonly Dictionary<string, FishData> fishLookup = new Dictionary<string, FishData>(StringComparer.OrdinalIgnoreCase);

        private Canvas parentCanvas;
        private RectTransform canvasRect;
        private Font uiFont;

        // UI Runtime Split Layout
        private RectTransform hudBarRect;
        private UnityEngine.UI.Text dayBadgeText;
        private UnityEngine.UI.Text remainingFishText;
        private UnityEngine.UI.Image waveBadgeBg;
        private UnityEngine.UI.Text waveBadgeText;
        private RectTransform streakBadgeRect;
        private UnityEngine.UI.Text streakBadgeText;
        private RectTransform rentBarContainer;
        private RectTransform rentFillRect;
        private UnityEngine.UI.Text rentMoneyText;

        private RectTransform stockStripContainer;
        private RectTransform swimmingTankRect;
        private UnityEngine.UI.Text emptyTankText;
        private RectTransform tooltipRect;
        private UnityEngine.UI.Text tooltipText;

        private UnityEngine.UI.Text frontOrderHeaderText;
        private KresekDropSlot activeKresekSlot;
        private UnityEngine.UI.Button activeSubmitButton;
        private UnityEngine.UI.Image activeSubmitBg;
        private UnityEngine.UI.Text activeSubmitLabel;
        private RectTransform fxOverlayRoot;

        private Sprite runtimeFallbackSprite;
        private Sprite runtimeKresekSprite;
        private DraggableFishIcon hoveredFish;
        private bool isHandoverAnimating;
        private bool isRushActive;
        private float rushPulseTimer;

        private void Awake()
        {
            parentCanvas = GetComponentInParent<Canvas>();
            if (parentCanvas == null)
            {
                parentCanvas = FindAnyObjectByType<Canvas>();
            }
            if (parentCanvas != null)
            {
                canvasRect = parentCanvas.GetComponent<RectTransform>();
            }

            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            BuildFishLookup();
            HideLegacyPanels();
            BuildSplitWorkstationUI();
        }

        private void Start()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.RegisterFishDatabase(fishDatabase);
                CustomerManager.Instance.OnFrontCustomerChanged += HandleFrontCustomerChanged;
                CustomerManager.Instance.OnRushStateChanged += HandleRushStateChanged;
                CustomerManager.Instance.OnStatsChanged += HandleStatsChanged;
                CustomerManager.Instance.OnCustomerExpiredPenalty += HandleCustomerExpiredPenalty;
            }

            if (AquariumManager.Instance != null)
            {
                AquariumManager.Instance.OnAquariumChanged += HandleAquariumChanged;
            }

            if (MoneyManager.Instance != null && rentFillRect != null && rentMoneyText != null)
            {
                MoneyManager.Instance.BindRentHUD(rentFillRect, rentMoneyText, rentBarContainer);
            }

            StartCoroutine(InitializeAfterSceneStart());
        }

        private IEnumerator InitializeAfterSceneStart()
        {
            // Tunggu 2 frame agar AquariumManager import + CustomerManager demo stock selesai
            yield return null;
            yield return null;

            Canvas.ForceUpdateCanvases();
            SyncSwimmingTankWithAquarium();
            RefreshStockStrip();
            RefreshHeaderAndButtons();
            UpdateDayText();
        }

        private void Update()
        {
            UpdateTooltipPosition();
            UpdateRushBadgePulse();
            RefreshSubmitButtonInteractable();
        }

        private void OnDestroy()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnFrontCustomerChanged -= HandleFrontCustomerChanged;
                CustomerManager.Instance.OnRushStateChanged -= HandleRushStateChanged;
                CustomerManager.Instance.OnStatsChanged -= HandleStatsChanged;
                CustomerManager.Instance.OnCustomerExpiredPenalty -= HandleCustomerExpiredPenalty;
            }

            if (AquariumManager.Instance != null)
            {
                AquariumManager.Instance.OnAquariumChanged -= HandleAquariumChanged;
            }

            if (activeKresekSlot != null)
            {
                activeKresekSlot.OnFishDropped -= HandleFishDroppedToKresek;
                activeKresekSlot.OnSlotReturnRequested -= HandleSlotReturnRequested;
            }

            if (activeSubmitButton != null)
            {
                activeSubmitButton.onClick.RemoveListener(HandleSubmitClicked);
            }

            DestroyRuntimeSprite(runtimeFallbackSprite);
            DestroyRuntimeSprite(runtimeKresekSprite);
        }

        /// <summary>
        /// Dipertahankan agar pemanggil lama tidak error; di mode tanpa pop-up akuarium selalu terbuka.
        /// </summary>
        public void OpenPopup(Customer customer)
        {
            RefreshHeaderAndButtons();
        }

        public void ClosePopupAndReturnFish()
        {
            ReturnAllPackedFishToAquarium();
        }

        private void HideLegacyPanels()
        {
            if (popupRoot != null) popupRoot.SetActive(false);
            if (feedbackText != null) feedbackText.gameObject.SetActive(false);

            if (parentCanvas == null) return;

            string[] legacyNames = { "AquariumPanel", "RentProgressHUD", "OrderPopup", "FeedbackText", "PlaceholderBackground" };
            for (int i = 0; i < legacyNames.Length; i++)
            {
                Transform child = parentCanvas.transform.Find(legacyNames[i]);
                if (child != null)
                {
                    child.gameObject.SetActive(false);
                }
            }
        }

        private void BuildSplitWorkstationUI()
        {
            if (parentCanvas == null) return;

            // Root container workstation
            GameObject rootObj = new GameObject("LapakWorkstationHUD", typeof(RectTransform));
            rootObj.transform.SetParent(parentCanvas.transform, false);
            RectTransform rootRect = rootObj.GetComponent<RectTransform>();
            StretchFull(rootRect);

            BuildTopHudBar(rootRect);
            BuildBottomCounterWorkstation(rootRect);
            BuildTooltip(rootRect);

            // Overlay paling depan untuk efek animasi kresek terbang & score pop Balatro
            GameObject fxObj = new GameObject("BalatroFXOverlay", typeof(RectTransform));
            fxObj.transform.SetParent(parentCanvas.transform, false);
            fxOverlayRoot = fxObj.GetComponent<RectTransform>();
            StretchFull(fxOverlayRoot);
        }

        private void BuildTopHudBar(RectTransform parent)
        {
            GameObject hudObj = new GameObject("TopHudBar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            hudObj.transform.SetParent(parent, false);
            hudBarRect = hudObj.GetComponent<RectTransform>();
            hudBarRect.anchorMin = new Vector2(0f, 0.905f);
            hudBarRect.anchorMax = new Vector2(1f, 1f);
            hudBarRect.offsetMin = Vector2.zero;
            hudBarRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image hudBg = hudObj.GetComponent<UnityEngine.UI.Image>();
            hudBg.color = LapakStyle.HudBackground;
            hudBg.raycastTarget = false;

            // Garis aksen bawah HUD
            GameObject accentLine = new GameObject("HudAccentLine", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            accentLine.transform.SetParent(hudBarRect, false);
            RectTransform lineRect = accentLine.GetComponent<RectTransform>();
            lineRect.anchorMin = new Vector2(0f, 0f);
            lineRect.anchorMax = new Vector2(1f, 0f);
            lineRect.pivot = new Vector2(0.5f, 0f);
            lineRect.sizeDelta = new Vector2(0f, 3f);
            UnityEngine.UI.Image lineImg = accentLine.GetComponent<UnityEngine.UI.Image>();
            lineImg.color = new Color(0.28f, 0.65f, 0.80f, 0.55f);
            lineImg.raycastTarget = false;

            // Kiri: Hari & Sisa Ikan
            dayBadgeText = CreateHudPill(hudBarRect, "DayBadge", new Vector2(0.015f, 0.16f), new Vector2(0.125f, 0.84f), LapakStyle.HudPill, "HARI 1 / 3", 22, LapakStyle.TextPrimary);
            remainingFishText = CreateHudPill(hudBarRect, "StockCountBadge", new Vector2(0.135f, 0.16f), new Vector2(0.285f, 0.84f), LapakStyle.HudPill, "Sisa Ikan: 0", 22, LapakStyle.SuccessMint);

            // Tengah: Status Selo / JAM RAMAI! + Streak
            GameObject waveObj = new GameObject("WaveStatusBadge", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            waveObj.transform.SetParent(hudBarRect, false);
            RectTransform waveRect = waveObj.GetComponent<RectTransform>();
            waveRect.anchorMin = new Vector2(0.37f, 0.14f);
            waveRect.anchorMax = new Vector2(0.53f, 0.86f);
            waveRect.offsetMin = Vector2.zero;
            waveRect.offsetMax = Vector2.zero;
            waveBadgeBg = waveObj.GetComponent<UnityEngine.UI.Image>();
            waveBadgeBg.color = LapakStyle.CalmBadge;
            waveBadgeBg.raycastTarget = false;

            waveBadgeText = CreateLabel(waveRect, "WaveText", "SELO", 22, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);
            AddSoftShadow(waveBadgeText.gameObject);

            GameObject streakObj = new GameObject("StreakBadge", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            streakObj.transform.SetParent(hudBarRect, false);
            streakBadgeRect = streakObj.GetComponent<RectTransform>();
            streakBadgeRect.anchorMin = new Vector2(0.54f, 0.16f);
            streakBadgeRect.anchorMax = new Vector2(0.665f, 0.84f);
            streakBadgeRect.offsetMin = Vector2.zero;
            streakBadgeRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image streakBg = streakObj.GetComponent<UnityEngine.UI.Image>();
            streakBg.color = new Color(0.26f, 0.20f, 0.06f, 0.95f);
            streakBg.raycastTarget = false;
            UnityEngine.UI.Outline streakOutline = streakObj.AddComponent<UnityEngine.UI.Outline>();
            streakOutline.effectColor = LapakStyle.GoldAccent;
            streakOutline.effectDistance = new Vector2(2f, -2f);

            streakBadgeText = CreateLabel(streakBadgeRect, "StreakText", "STREAK x0", 20, FontStyle.Bold, LapakStyle.GoldAccent, TextAnchor.MiddleCenter);
            streakBadgeRect.gameObject.SetActive(false);

            // Kanan: Bar Progres Target Sewa
            GameObject rentObj = new GameObject("RentProgressPanel", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            rentObj.transform.SetParent(hudBarRect, false);
            rentBarContainer = rentObj.GetComponent<RectTransform>();
            rentBarContainer.anchorMin = new Vector2(0.69f, 0.14f);
            rentBarContainer.anchorMax = new Vector2(0.985f, 0.86f);
            rentBarContainer.offsetMin = Vector2.zero;
            rentBarContainer.offsetMax = Vector2.zero;
            UnityEngine.UI.Image rentPanelBg = rentObj.GetComponent<UnityEngine.UI.Image>();
            rentPanelBg.color = LapakStyle.HudPill;
            rentPanelBg.raycastTarget = false;

            // Bar track
            GameObject trackObj = new GameObject("RentTrack", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            trackObj.transform.SetParent(rentBarContainer, false);
            RectTransform trackRect = trackObj.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0.03f, 0.14f);
            trackRect.anchorMax = new Vector2(0.97f, 0.86f);
            trackRect.offsetMin = Vector2.zero;
            trackRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image trackImg = trackObj.GetComponent<UnityEngine.UI.Image>();
            trackImg.color = new Color(0.05f, 0.09f, 0.14f, 1f);
            trackImg.raycastTarget = false;

            // Fill bar
            GameObject fillObj = new GameObject("RentFill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            fillObj.transform.SetParent(trackRect, false);
            rentFillRect = fillObj.GetComponent<RectTransform>();
            rentFillRect.anchorMin = new Vector2(0f, 0f);
            rentFillRect.anchorMax = new Vector2(0f, 1f);
            rentFillRect.offsetMin = Vector2.zero;
            rentFillRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image fillImg = fillObj.GetComponent<UnityEngine.UI.Image>();
            fillImg.color = LapakStyle.ActionGreen;
            fillImg.raycastTarget = false;

            rentMoneyText = CreateLabel(trackRect, "RentLabel", "Sewa: Rp0 / Rp500", 21, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);
            AddSoftShadow(rentMoneyText.gameObject);
        }

        private void BuildBottomCounterWorkstation(RectTransform parent)
        {
            // Meja kerja bawah (44% layar)
            GameObject bottomObj = new GameObject("BottomWorkstation", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            bottomObj.transform.SetParent(parent, false);
            RectTransform bottomRect = bottomObj.GetComponent<RectTransform>();
            bottomRect.anchorMin = new Vector2(0f, 0f);
            bottomRect.anchorMax = new Vector2(1f, 0.44f);
            bottomRect.offsetMin = Vector2.zero;
            bottomRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image counterBg = bottomObj.GetComponent<UnityEngine.UI.Image>();
            counterBg.color = LapakStyle.CounterFrame;
            counterBg.raycastTarget = true;

            // Tepi atas meja kayu/aksen hangat pemisah panggung 2D & akuarium
            GameObject topLip = new GameObject("CounterTopLip", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            topLip.transform.SetParent(bottomRect, false);
            RectTransform lipRect = topLip.GetComponent<RectTransform>();
            lipRect.anchorMin = new Vector2(0f, 1f);
            lipRect.anchorMax = new Vector2(1f, 1f);
            lipRect.pivot = new Vector2(0.5f, 1f);
            lipRect.sizeDelta = new Vector2(0f, 8f);
            UnityEngine.UI.Image lipImg = topLip.GetComponent<UnityEngine.UI.Image>();
            lipImg.color = new Color(0.64f, 0.44f, 0.24f, 1f);
            lipImg.raycastTarget = false;

            // === KIRI (70%): AKUARIUM BERENANG ===
            GameObject aqPanel = new GameObject("AquariumSection", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            aqPanel.transform.SetParent(bottomRect, false);
            RectTransform aqRect = aqPanel.GetComponent<RectTransform>();
            aqRect.anchorMin = new Vector2(0.012f, 0.03f);
            aqRect.anchorMax = new Vector2(0.692f, 0.955f);
            aqRect.offsetMin = Vector2.zero;
            aqRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image aqFrameImg = aqPanel.GetComponent<UnityEngine.UI.Image>();
            aqFrameImg.color = LapakStyle.CounterInner;
            aqFrameImg.raycastTarget = false;

            // Strip ringkas sisa stok per jenis ikan di tepi atas tangki
            GameObject stripObj = new GameObject("StockStrip", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.HorizontalLayoutGroup));
            stripObj.transform.SetParent(aqRect, false);
            stockStripContainer = stripObj.GetComponent<RectTransform>();
            stockStripContainer.anchorMin = new Vector2(0.008f, 0.855f);
            stockStripContainer.anchorMax = new Vector2(0.992f, 0.985f);
            stockStripContainer.offsetMin = Vector2.zero;
            stockStripContainer.offsetMax = Vector2.zero;

            UnityEngine.UI.Image stripBg = stripObj.GetComponent<UnityEngine.UI.Image>();
            stripBg.color = LapakStyle.StockStripBg;
            stripBg.raycastTarget = false;

            UnityEngine.UI.HorizontalLayoutGroup stripLayout = stripObj.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            stripLayout.padding = new RectOffset(14, 14, 4, 4);
            stripLayout.spacing = 14f;
            stripLayout.childAlignment = TextAnchor.MiddleLeft;
            stripLayout.childControlWidth = false;
            stripLayout.childControlHeight = true;
            stripLayout.childForceExpandWidth = false;
            stripLayout.childForceExpandHeight = true;

            // Tangki Air Berenang
            GameObject tankObj = new GameObject("SwimmingTank", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.RectMask2D));
            tankObj.transform.SetParent(aqRect, false);
            swimmingTankRect = tankObj.GetComponent<RectTransform>();
            swimmingTankRect.anchorMin = new Vector2(0.008f, 0.02f);
            swimmingTankRect.anchorMax = new Vector2(0.992f, 0.845f);
            swimmingTankRect.offsetMin = Vector2.zero;
            swimmingTankRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image tankWater = tankObj.GetComponent<UnityEngine.UI.Image>();
            tankWater.color = LapakStyle.TankWaterDeep;
            tankWater.raycastTarget = false;

            // Permukaan air berkilau
            GameObject surfaceObj = new GameObject("WaterSurface", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            surfaceObj.transform.SetParent(swimmingTankRect, false);
            RectTransform surfRect = surfaceObj.GetComponent<RectTransform>();
            surfRect.anchorMin = new Vector2(0f, 0.90f);
            surfRect.anchorMax = new Vector2(1f, 1f);
            surfRect.offsetMin = Vector2.zero;
            surfRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image surfImg = surfaceObj.GetComponent<UnityEngine.UI.Image>();
            surfImg.color = LapakStyle.TankWaterSurface;
            surfImg.raycastTarget = false;

            // Dasar pasir akuarium
            GameObject sandObj = new GameObject("SandFloor", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            sandObj.transform.SetParent(swimmingTankRect, false);
            RectTransform sandRect = sandObj.GetComponent<RectTransform>();
            sandRect.anchorMin = new Vector2(0f, 0f);
            sandRect.anchorMax = new Vector2(1f, 0.13f);
            sandRect.offsetMin = Vector2.zero;
            sandRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image sandImg = sandObj.GetComponent<UnityEngine.UI.Image>();
            sandImg.color = LapakStyle.TankSand;
            sandImg.raycastTarget = false;

            // Teks saat akuarium kosong
            emptyTankText = CreateLabel(swimmingTankRect, "EmptyTankText", "Semua ikan sudah terjual!", 26, FontStyle.Bold, new Color(0.85f, 0.94f, 1f, 0.85f), TextAnchor.MiddleCenter);
            emptyTankText.gameObject.SetActive(false);

            // === KANAN (30%): STASIUN KRESEK ===
            GameObject kresekStation = new GameObject("KresekStationSection", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            kresekStation.transform.SetParent(bottomRect, false);
            RectTransform ksRect = kresekStation.GetComponent<RectTransform>();
            ksRect.anchorMin = new Vector2(0.704f, 0.03f);
            ksRect.anchorMax = new Vector2(0.988f, 0.955f);
            ksRect.offsetMin = Vector2.zero;
            ksRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image ksBg = kresekStation.GetComponent<UnityEngine.UI.Image>();
            ksBg.color = LapakStyle.CounterInner;
            ksBg.raycastTarget = false;

            // Header Info Pelanggan Depan
            GameObject headerObj = new GameObject("StationHeader", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            headerObj.transform.SetParent(ksRect, false);
            RectTransform headerRect = headerObj.GetComponent<RectTransform>();
            headerRect.anchorMin = new Vector2(0.03f, 0.83f);
            headerRect.anchorMax = new Vector2(0.97f, 0.975f);
            headerRect.offsetMin = Vector2.zero;
            headerRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image headerBg = headerObj.GetComponent<UnityEngine.UI.Image>();
            headerBg.color = LapakStyle.StockStripBg;
            headerBg.raycastTarget = false;

            frontOrderHeaderText = CreateLabel(headerRect, "FrontOrderHeader", "Menunggu pelanggan...", 20, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);

            // Zona Drop Kresek (3 slot)
            GameObject dropZoneObj = new GameObject("KresekDropZone", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline), typeof(KresekDropSlot));
            dropZoneObj.transform.SetParent(ksRect, false);
            RectTransform dropRect = dropZoneObj.GetComponent<RectTransform>();
            dropRect.anchorMin = new Vector2(0.03f, 0.25f);
            dropRect.anchorMax = new Vector2(0.97f, 0.81f);
            dropRect.offsetMin = Vector2.zero;
            dropRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image dropBg = dropZoneObj.GetComponent<UnityEngine.UI.Image>();
            dropBg.color = LapakStyle.KresekIdle;
            dropBg.raycastTarget = true;

            UnityEngine.UI.Outline dropOutline = dropZoneObj.GetComponent<UnityEngine.UI.Outline>();
            dropOutline.effectColor = new Color(0.32f, 0.56f, 0.72f, 0.5f);
            dropOutline.effectDistance = new Vector2(3f, -3f);

            // Baris 3 slot ikan di dalam Kresek
            GameObject slotsRow = new GameObject("KresekSlotsRow", typeof(RectTransform), typeof(UnityEngine.UI.HorizontalLayoutGroup));
            slotsRow.transform.SetParent(dropRect, false);
            RectTransform rowRect = slotsRow.GetComponent<RectTransform>();
            rowRect.anchorMin = new Vector2(0.03f, 0.22f);
            rowRect.anchorMax = new Vector2(0.97f, 0.93f);
            rowRect.offsetMin = Vector2.zero;
            rowRect.offsetMax = Vector2.zero;

            UnityEngine.UI.HorizontalLayoutGroup rowLayout = slotsRow.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            rowLayout.spacing = 10f;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = true;

            // Hint bawah kresek
            GameObject hintObj = new GameObject("KresekHint", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            hintObj.transform.SetParent(dropRect, false);
            RectTransform hintRect = hintObj.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0.03f, 0.03f);
            hintRect.anchorMax = new Vector2(0.97f, 0.21f);
            hintRect.offsetMin = Vector2.zero;
            hintRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Text hintText = hintObj.GetComponent<UnityEngine.UI.Text>();
            hintText.font = uiFont;
            hintText.fontSize = 15;
            hintText.fontStyle = FontStyle.Bold;
            hintText.alignment = TextAnchor.MiddleCenter;
            hintText.color = LapakStyle.TextSecondary;
            hintText.raycastTarget = false;

            activeKresekSlot = dropZoneObj.GetComponent<KresekDropSlot>();
            activeKresekSlot.InitializeMultiSlotVisuals(dropBg, dropOutline, hintText, rowRect, uiFont);
            activeKresekSlot.OnFishDropped += HandleFishDroppedToKresek;
            activeKresekSlot.OnSlotReturnRequested += HandleSlotReturnRequested;

            // Tombol "IKAT & SERAHKAN"
            GameObject btnObj = new GameObject("TieAndServeButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            btnObj.transform.SetParent(ksRect, false);
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.03f, 0.035f);
            btnRect.anchorMax = new Vector2(0.97f, 0.22f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;

            activeSubmitBg = btnObj.GetComponent<UnityEngine.UI.Image>();
            activeSubmitBg.color = LapakStyle.ActionDisabled;

            activeSubmitButton = btnObj.GetComponent<UnityEngine.UI.Button>();
            UnityEngine.UI.ColorBlock cb = activeSubmitButton.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            cb.disabledColor = new Color(0.7f, 0.7f, 0.7f, 0.75f);
            activeSubmitButton.colors = cb;
            activeSubmitButton.onClick.AddListener(HandleSubmitClicked);
            activeSubmitButton.interactable = false;

            activeSubmitLabel = CreateLabel(btnRect, "SubmitLabel", "IKAT & SERAHKAN", 23, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);
            AddSoftShadow(activeSubmitLabel.gameObject);
        }

        private void BuildTooltip(RectTransform parent)
        {
            GameObject tipObj = new GameObject("FishHoverTooltip", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            tipObj.transform.SetParent(parent, false);
            tooltipRect = tipObj.GetComponent<RectTransform>();
            tooltipRect.anchorMin = new Vector2(0.5f, 0.5f);
            tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
            tooltipRect.pivot = new Vector2(0.5f, 0f);
            tooltipRect.sizeDelta = new Vector2(230f, 38f);

            UnityEngine.UI.Image bg = tipObj.GetComponent<UnityEngine.UI.Image>();
            bg.color = new Color(0.05f, 0.10f, 0.16f, 0.94f);
            bg.raycastTarget = false;

            UnityEngine.UI.Outline outline = tipObj.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = LapakStyle.GoldAccent;
            outline.effectDistance = new Vector2(2f, -2f);

            tooltipText = CreateLabel(tooltipRect, "TooltipText", string.Empty, 17, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);
            tipObj.SetActive(false);
        }

        // === HANDLERS & SINKRONISASI ===

        private void HandleAquariumChanged()
        {
            RefreshStockStrip();
            SyncSwimmingTankWithAquarium();
            RefreshHeaderAndButtons();
        }

        private void HandleFrontCustomerChanged(Customer frontCustomer)
        {
            RefreshHeaderAndButtons();
        }

        private void HandleRushStateChanged(bool isRush)
        {
            isRushActive = isRush;
            if (waveBadgeBg != null && waveBadgeText != null)
            {
                waveBadgeBg.color = isRush ? LapakStyle.RushBadge : LapakStyle.CalmBadge;
                waveBadgeText.text = isRush ? "JAM RAMAI!" : "SELO";
            }

            if (isRush && waveBadgeBg != null)
            {
                StartCoroutine(PunchScaleRoutine(waveBadgeBg.rectTransform, 1.24f, 0.28f));
            }
        }

        private void HandleStatsChanged(ShiftStats stats)
        {
            if (streakBadgeRect == null || streakBadgeText == null || stats == null) return;

            bool showStreak = stats.currentStreak >= 2;
            streakBadgeRect.gameObject.SetActive(showStreak);
            if (showStreak)
            {
                streakBadgeText.text = $"STREAK x{stats.currentStreak}";
                StartCoroutine(PunchScaleRoutine(streakBadgeRect, 1.22f, 0.24f));
            }
        }

        private void HandleCustomerExpiredPenalty(Customer expiredCustomer, int penaltyAmount)
        {
            onCustomerExpired?.Invoke();

            Vector2 screenPos = expiredCustomer != null
                ? WorldToCanvasPosition(expiredCustomer.BubbleWorldPosition)
                : new Vector2(0f, 140f);

            string text = penaltyAmount > 0 ? $"KABUR! -Rp{penaltyAmount:N0}" : "KABUR!";
            SpawnBalatroFloatingBadge(screenPos, text, LapakStyle.DangerRed, 28, -5f, true);
            RefreshHeaderAndButtons();
        }

        private void HandleFishHovered(DraggableFishIcon icon, bool hovered)
        {
            if (hovered)
            {
                hoveredFish = icon;
                if (tooltipRect != null && tooltipText != null)
                {
                    tooltipText.text = $"{icon.DisplayName}  ·  Rp{icon.SellPrice:N0}";
                    tooltipRect.gameObject.SetActive(true);
                    UpdateTooltipPosition();
                }
            }
            else if (hoveredFish == icon)
            {
                hoveredFish = null;
                if (tooltipRect != null)
                {
                    tooltipRect.gameObject.SetActive(false);
                }
            }
        }

        private void HandleFishDragStateChanged(DraggableFishIcon icon, bool isDragging)
        {
            if (isDragging)
            {
                onFishGrabbed?.Invoke();
            }

            if (activeKresekSlot != null)
            {
                activeKresekSlot.SetDragHighlightActive(isDragging);
            }
        }

        private void HandleFishDroppedToKresek(DraggableFishIcon draggedIcon)
        {
            if (AquariumManager.Instance == null || draggedIcon == null || activeKresekSlot == null) return;
            if (packedFish.Count >= activeKresekSlot.MaxCapacity) return;

            string fishId = draggedIcon.FishId;
            if (string.IsNullOrEmpty(fishId)) return;

            if (!AquariumManager.Instance.RemoveFish(fishId, 1))
            {
                return;
            }

            FishData data = GetFishData(fishId);
            packedFish.Add(new KresekDropSlot.PackedFishEntry
            {
                fishId = fishId,
                displayName = GetDisplayName(fishId, data),
                sprite = GetFishSprite(data)
            });

            RemoveSpawnedIcon(draggedIcon);
            activeKresekSlot.SetPackedFish(packedFish);
            CustomerManager.Instance?.SetKresekHeldCount(packedFish.Count);

            onFishDroppedInKresek?.Invoke();
            StartCoroutine(PunchScaleRoutine(activeKresekSlot.RectTransform, 1.07f, 0.16f));
            RefreshHeaderAndButtons();
        }

        private void HandleSlotReturnRequested(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= packedFish.Count || AquariumManager.Instance == null) return;

            KresekDropSlot.PackedFishEntry entry = packedFish[slotIndex];
            packedFish.RemoveAt(slotIndex);

            AquariumManager.Instance.AddFish(entry.fishId, 1);
            activeKresekSlot?.SetPackedFish(packedFish);
            CustomerManager.Instance?.SetKresekHeldCount(packedFish.Count);
            RefreshHeaderAndButtons();
        }

        private void ReturnAllPackedFishToAquarium()
        {
            if (AquariumManager.Instance != null)
            {
                for (int i = 0; i < packedFish.Count; i++)
                {
                    AquariumManager.Instance.AddFish(packedFish[i].fishId, 1);
                }
            }

            packedFish.Clear();
            activeKresekSlot?.ClearVisual();
            CustomerManager.Instance?.SetKresekHeldCount(0);
            RefreshHeaderAndButtons();
        }

        private void HandleSubmitClicked()
        {
            if (isHandoverAnimating || packedFish.Count == 0 || CustomerManager.Instance == null) return;

            Customer targetCustomer = CustomerManager.Instance.CurrentCustomer;
            if (targetCustomer == null || !targetCustomer.IsWaitingAtCounter) return;

            // Bekukan timer pelanggan seketika agar pemain tidak pernah rugi waktu saat animasi meluncur
            targetCustomer.FreezeForHandover();

            List<string> submittedIds = new List<string>(packedFish.Count);
            List<Sprite> submittedSprites = new List<Sprite>(packedFish.Count);
            for (int i = 0; i < packedFish.Count; i++)
            {
                submittedIds.Add(packedFish[i].fishId);
                submittedSprites.Add(packedFish[i].sprite);
            }

            bool isMatch = targetCustomer.Order != null && targetCustomer.Order.Matches(submittedIds);
            float patienceRatio = targetCustomer.PatienceRatio;

            int basePayment = 0;
            int quickTip = 0;
            int streakBonus = 0;
            int predictedStreak = 0;

            if (isMatch)
            {
                basePayment = targetCustomer.Order.CalculateTotalBasePrice(GetFishData, fallbackFishPrice);
                if (patienceRatio >= CustomerManager.Instance.QuickServeThreshold)
                {
                    quickTip = Mathf.Max(10, Mathf.RoundToInt(basePayment * CustomerManager.Instance.QuickServeTipRatio));
                }

                predictedStreak = CustomerManager.Instance.Stats.currentStreak + 1;
                if (predictedStreak >= 2)
                {
                    streakBonus = (predictedStreak - 1) * CustomerManager.Instance.StreakBonusPerStep;
                }
            }
            else
            {
                basePayment = wrongFishPayment;
            }

            // Kosongkan kresek langsung (ikan sudah terpakai, baik benar maupun salah)
            packedFish.Clear();
            activeKresekSlot?.ClearVisual();
            CustomerManager.Instance?.SetKresekHeldCount(0);
            RefreshHeaderAndButtons();

            onKresekTiedAndThrown?.Invoke();
            StartCoroutine(PlayBalatroHandoverRoutine(
                targetCustomer,
                submittedSprites,
                isMatch,
                basePayment,
                quickTip,
                streakBonus,
                predictedStreak));
        }

        // === ANIMASI BALATRO: IKAT -> LUNCUR BUSUR -> IMPACT & SCORE POP ===

        private IEnumerator PlayBalatroHandoverRoutine(
            Customer targetCustomer,
            List<Sprite> packedSprites,
            bool isMatch,
            int basePayment,
            int quickTip,
            int streakBonus,
            int predictedStreak)
        {
            isHandoverAnimating = true;
            RefreshSubmitButtonInteractable();

            Vector2 startPos = GetRectCenterInOverlay(activeKresekSlot != null ? activeKresekSlot.RectTransform : null);
            Vector2 endPos = targetCustomer != null
                ? WorldToCanvasPosition(targetCustomer.HandoverTargetWorldPosition)
                : new Vector2(180f, 130f);

            RectTransform flyingBag = CreateFlyingKresekVisual(startPos, packedSprites);

            // Beat 1: Ikat Pop (squash & stretch cepat + goyang rotasi kencang)
            float elapsed = 0f;
            while (elapsed < tiePopDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / tiePopDuration);
                float sx = t < 0.5f ? Mathf.Lerp(1f, 1.28f, t * 2f) : Mathf.Lerp(1.28f, 0.86f, (t - 0.5f) * 2f);
                float sy = t < 0.5f ? Mathf.Lerp(1f, 0.76f, t * 2f) : Mathf.Lerp(0.76f, 1.20f, (t - 0.5f) * 2f);
                float rot = Mathf.Sin(t * Mathf.PI * 3f) * 14f;

                flyingBag.localScale = new Vector3(sx, sy, 1f);
                flyingBag.localRotation = Quaternion.Euler(0f, 0f, rot);
                yield return null;
            }

            // Beat 2: Luncur dalam kurva busur (parabolic arc) menuju pelanggan
            elapsed = 0f;
            while (elapsed < flyArcDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / flyArcDuration);
                float eased = LapakStyle.EaseInOutQuad(t);

                if (targetCustomer != null)
                {
                    endPos = WorldToCanvasPosition(targetCustomer.HandoverTargetWorldPosition);
                }

                Vector2 pos = Vector2.Lerp(startPos, endPos, eased);
                float arcOffset = Mathf.Sin(t * Mathf.PI) * flyArcHeight;
                pos.y += arcOffset;
                flyingBag.anchoredPosition = pos;

                // Miring mengikuti lintasan lempar + mengecil rapi saat mendarat
                float tilt = Mathf.Lerp(18f, -14f, eased);
                float scale = Mathf.Lerp(1.12f, 0.72f, eased);
                flyingBag.localRotation = Quaternion.Euler(0f, 0f, tilt);
                flyingBag.localScale = new Vector3(scale, scale, 1f);
                yield return null;
            }

            Destroy(flyingBag.gameObject);

            // Beat 3: Impact, pembayaran, & stacked Balatro score pops!
            int totalTip = quickTip + streakBonus;
            int totalEarned = basePayment + totalTip;

            if (totalEarned > 0 && MoneyManager.Instance != null)
            {
                MoneyManager.Instance.AddMoney(totalEarned);
            }

            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.RecordHandoverResult(isMatch, basePayment, totalTip);
                CustomerManager.Instance.NotifyCustomerServed(targetCustomer, isMatch);
            }

            Vector2 popAnchor = targetCustomer != null
                ? WorldToCanvasPosition(targetCustomer.BubbleWorldPosition)
                : endPos + new Vector2(0f, 80f);

            if (isMatch)
            {
                onOrderSuccess?.Invoke();
                SpawnBalatroFloatingBadge(popAnchor, $"+Rp{basePayment:N0}", LapakStyle.SuccessMint, 34, -6f, false);

                if (quickTip > 0)
                {
                    onOrderTipBonus?.Invoke();
                    StartCoroutine(DelayedFloatingBadge(0.09f, popAnchor + new Vector2(56f, 44f), $"CEPAT! +Rp{quickTip:N0}", LapakStyle.GoldAccent, 26, 7f));
                }

                if (streakBonus > 0)
                {
                    StartCoroutine(DelayedFloatingBadge(0.17f, popAnchor + new Vector2(-42f, 82f), $"x{predictedStreak} STREAK! +Rp{streakBonus:N0}", new Color(1f, 0.70f, 0.22f, 1f), 23, -4f));
                }
            }
            else
            {
                onOrderWrong?.Invoke();
                SpawnBalatroFloatingBadge(popAnchor, "SALAH! Rp0", LapakStyle.DangerRed, 32, 6f, true);
            }

            isHandoverAnimating = false;
            RefreshHeaderAndButtons();
        }

        private RectTransform CreateFlyingKresekVisual(Vector2 startPos, List<Sprite> packedSprites)
        {
            GameObject bagObj = new GameObject("FlyingKresek", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            bagObj.transform.SetParent(fxOverlayRoot, false);

            RectTransform bagRect = bagObj.GetComponent<RectTransform>();
            bagRect.anchorMin = new Vector2(0.5f, 0.5f);
            bagRect.anchorMax = new Vector2(0.5f, 0.5f);
            bagRect.pivot = new Vector2(0.5f, 0.5f);
            bagRect.sizeDelta = new Vector2(116f, 126f);
            bagRect.anchoredPosition = startPos;

            UnityEngine.UI.Image bagImg = bagObj.GetComponent<UnityEngine.UI.Image>();
            bagImg.sprite = customKresekSprite != null ? customKresekSprite : GetRuntimeKresekSprite();
            bagImg.preserveAspect = true;
            bagImg.raycastTarget = false;

            // Tampilkan mini ikon ikan di dalam kresek yang meluncur
            int count = Mathf.Min(packedSprites.Count, 3);
            float spacing = count == 1 ? 0f : (count == 2 ? 26f : 22f);
            float startX = -spacing * (count - 1) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                if (packedSprites[i] == null) continue;
                GameObject fishMini = new GameObject($"BagFish_{i}", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                fishMini.transform.SetParent(bagRect, false);
                RectTransform fRect = fishMini.GetComponent<RectTransform>();
                fRect.anchorMin = new Vector2(0.5f, 0.42f);
                fRect.anchorMax = new Vector2(0.5f, 0.42f);
                fRect.sizeDelta = new Vector2(44f, 44f);
                fRect.anchoredPosition = new Vector2(startX + i * spacing, (i % 2 == 0) ? -4f : 4f);

                UnityEngine.UI.Image fImg = fishMini.GetComponent<UnityEngine.UI.Image>();
                fImg.sprite = packedSprites[i];
                fImg.preserveAspect = true;
                fImg.raycastTarget = false;
            }

            return bagRect;
        }

        private IEnumerator DelayedFloatingBadge(float delay, Vector2 pos, string text, Color color, int fontSize, float tiltDeg)
        {
            yield return new WaitForSeconds(delay);
            SpawnBalatroFloatingBadge(pos, text, color, fontSize, tiltDeg, false);
        }

        private void SpawnBalatroFloatingBadge(Vector2 startPos, string message, Color color, int fontSize, float tiltDegrees, bool horizontalShake)
        {
            if (fxOverlayRoot == null) return;

            GameObject obj = new GameObject("BalatroScorePop", typeof(RectTransform), typeof(CanvasGroup), typeof(UnityEngine.UI.Text));
            obj.transform.SetParent(fxOverlayRoot, false);

            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(360f, 64f);
            rect.anchoredPosition = startPos;
            rect.localRotation = Quaternion.Euler(0f, 0f, tiltDegrees);

            UnityEngine.UI.Text txt = obj.GetComponent<UnityEngine.UI.Text>();
            txt.font = uiFont;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = color;
            txt.text = message;
            txt.raycastTarget = false;

            UnityEngine.UI.Outline outline = obj.AddComponent<UnityEngine.UI.Outline>();
            outline.effectColor = new Color(0.04f, 0.07f, 0.11f, 0.96f);
            outline.effectDistance = new Vector2(2.5f, -2.5f);

            StartCoroutine(AnimateFloatingBadgeRoutine(rect, obj.GetComponent<CanvasGroup>(), startPos, tiltDegrees, horizontalShake));
        }

        private IEnumerator AnimateFloatingBadgeRoutine(RectTransform rect, CanvasGroup group, Vector2 origin, float baseTilt, bool shake)
        {
            float popIn = 0.18f;
            float hold = 0.52f;
            float fadeOut = 0.30f;
            float elapsed = 0f;

            // Pop-in overshoot ala Balatro
            while (elapsed < popIn && rect != null)
            {
                elapsed += Time.deltaTime;
                float s = LapakStyle.EaseOutBack(elapsed / popIn, 2.3f);
                rect.localScale = new Vector3(s, s, 1f);
                rect.anchoredPosition = origin + new Vector2(0f, Mathf.Lerp(0f, 22f, elapsed / popIn));
                yield return null;
            }

            // Hold + gentle float / shake
            elapsed = 0f;
            while (elapsed < hold && rect != null)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / hold;
                float xOff = shake ? Mathf.Sin(t * Mathf.PI * 6f) * (1f - t) * 14f : 0f;
                float yOff = 22f + t * 24f;
                rect.anchoredPosition = origin + new Vector2(xOff, yOff);
                rect.localRotation = Quaternion.Euler(0f, 0f, baseTilt + Mathf.Sin(t * Mathf.PI * 2f) * 2.5f);
                yield return null;
            }

            // Fade out
            elapsed = 0f;
            while (elapsed < fadeOut && rect != null)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / fadeOut);
                group.alpha = 1f - t;
                rect.anchoredPosition = origin + new Vector2(0f, 46f + t * 28f);
                yield return null;
            }

            if (rect != null) Destroy(rect.gameObject);
        }

        // === SINKRONISASI TANGKI IKAN & STRIP STOK ===

        private void SyncSwimmingTankWithAquarium()
        {
            if (AquariumManager.Instance == null || swimmingTankRect == null) return;

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            Dictionary<string, int> targetVisible = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;
                targetVisible[stack.idIkan] = Mathf.Min(stack.jumlah, maxVisibleFishPerType);
            }

            // Hapus kelebihan ikan visual (tanpa mereset ikan lain yang sedang berenang mulus!)
            for (int i = spawnedIcons.Count - 1; i >= 0; i--)
            {
                DraggableFishIcon icon = spawnedIcons[i];
                if (icon == null)
                {
                    spawnedIcons.RemoveAt(i);
                    continue;
                }

                int desired = targetVisible.TryGetValue(icon.FishId, out int count) ? count : 0;
                if (CountSpawnedIcons(icon.FishId) > desired)
                {
                    RemoveSpawnedIcon(icon);
                }
            }

            // Tambah ikan visual jika stok bertambah (mis. dikembalikan dari kresek)
            foreach (KeyValuePair<string, int> kv in targetVisible)
            {
                int current = CountSpawnedIcons(kv.Key);
                for (int k = current; k < kv.Value; k++)
                {
                    SpawnSwimmingFish(kv.Key);
                }
            }

            if (emptyTankText != null)
            {
                emptyTankText.gameObject.SetActive(AquariumManager.Instance.TotalFishCount == 0 && packedFish.Count == 0);
            }
        }

        private void SpawnSwimmingFish(string fishId)
        {
            if (swimmingTankRect == null) return;

            FishData data = GetFishData(fishId);
            DraggableFishIcon icon = CreateDraggableIcon();
            string displayName = GetDisplayName(fishId, data);
            int price = data != null ? data.sellPrice : fallbackFishPrice;

            icon.Setup(fishId, 1, GetFishSprite(data), parentCanvas, displayName, price);
            icon.EnableSwimming(swimmingTankRect, true);
            icon.OnHoverChanged += HandleFishHovered;
            icon.OnDragStateChanged += HandleFishDragStateChanged;
            spawnedIcons.Add(icon);
        }

        private DraggableFishIcon CreateDraggableIcon()
        {
            if (draggableFishPrefab != null)
            {
                return Instantiate(draggableFishPrefab, swimmingTankRect);
            }

            GameObject root = new GameObject("SwimmingFish", typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(swimmingTankRect, false);
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = swimmingFishSize;

            GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            iconObj.transform.SetParent(root.transform, false);
            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            StretchFull(iconRect);
            UnityEngine.UI.Image iconImage = iconObj.GetComponent<UnityEngine.UI.Image>();
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = true;

            DraggableFishIcon draggable = root.AddComponent<DraggableFishIcon>();
            draggable.InitializeComponents(iconImage, null);
            return draggable;
        }

        private void RemoveSpawnedIcon(DraggableFishIcon icon)
        {
            if (icon == null) return;
            icon.OnHoverChanged -= HandleFishHovered;
            icon.OnDragStateChanged -= HandleFishDragStateChanged;
            if (hoveredFish == icon)
            {
                hoveredFish = null;
                if (tooltipRect != null) tooltipRect.gameObject.SetActive(false);
            }
            spawnedIcons.Remove(icon);
            Destroy(icon.gameObject);
        }

        private int CountSpawnedIcons(string fishId)
        {
            int count = 0;
            for (int i = 0; i < spawnedIcons.Count; i++)
            {
                if (spawnedIcons[i] != null &&
                    string.Equals(spawnedIcons[i].FishId, fishId, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }
            return count;
        }

        private void RefreshStockStrip()
        {
            if (stockStripContainer == null) return;

            for (int i = stockStripContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(stockStripContainer.GetChild(i).gameObject);
            }

            if (AquariumManager.Instance == null) return;

            int totalInTank = AquariumManager.Instance.TotalFishCount;
            if (remainingFishText != null)
            {
                int totalRemaining = totalInTank + packedFish.Count;
                remainingFishText.text = $"Sisa Ikan: {totalRemaining}";
                remainingFishText.color = totalRemaining > 0 ? LapakStyle.SuccessMint : LapakStyle.GoldAccent;
            }

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            int shown = 0;
            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;

                FishData data = GetFishData(stack.idIkan);
                CreateStockChip(stockStripContainer, GetDisplayName(stack.idIkan, data), stack.jumlah, GetFishSprite(data));
                shown++;
            }

            if (shown == 0)
            {
                GameObject emptyChip = new GameObject("EmptyChip", typeof(RectTransform), typeof(UnityEngine.UI.Text));
                emptyChip.transform.SetParent(stockStripContainer, false);
                RectTransform r = emptyChip.GetComponent<RectTransform>();
                r.sizeDelta = new Vector2(260f, 32f);
                UnityEngine.UI.Text t = emptyChip.GetComponent<UnityEngine.UI.Text>();
                t.font = uiFont;
                t.fontSize = 16;
                t.fontStyle = FontStyle.Bold;
                t.alignment = TextAnchor.MiddleLeft;
                t.color = LapakStyle.TextSecondary;
                t.text = "Stok Akuarium: Kosong";
                t.raycastTarget = false;
            }
        }

        private void CreateStockChip(Transform parent, string fishName, int count, Sprite iconSprite)
        {
            GameObject chip = new GameObject($"StockChip_{fishName}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.HorizontalLayoutGroup));
            chip.transform.SetParent(parent, false);
            RectTransform chipRect = chip.GetComponent<RectTransform>();
            chipRect.sizeDelta = new Vector2(180f, 34f);

            UnityEngine.UI.Image bg = chip.GetComponent<UnityEngine.UI.Image>();
            bg.color = LapakStyle.HudPill;
            bg.raycastTarget = false;

            UnityEngine.UI.HorizontalLayoutGroup layout = chip.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            layout.padding = new RectOffset(8, 10, 3, 3);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = false;

            GameObject imgObj = new GameObject("Icon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            imgObj.transform.SetParent(chip.transform, false);
            imgObj.GetComponent<RectTransform>().sizeDelta = new Vector2(28f, 28f);
            UnityEngine.UI.Image img = imgObj.GetComponent<UnityEngine.UI.Image>();
            img.sprite = iconSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;

            GameObject txtObj = new GameObject("Label", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            txtObj.transform.SetParent(chip.transform, false);
            txtObj.GetComponent<RectTransform>().sizeDelta = new Vector2(130f, 28f);
            UnityEngine.UI.Text txt = txtObj.GetComponent<UnityEngine.UI.Text>();
            txt.font = uiFont;
            txt.fontSize = 16;
            txt.fontStyle = FontStyle.Bold;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = LapakStyle.TextPrimary;
            txt.text = $"{ShortFishLabel(fishName)} x{count}";
            txt.raycastTarget = false;
        }

        private void RefreshHeaderAndButtons()
        {
            if (frontOrderHeaderText != null)
            {
                Customer front = CustomerManager.Instance != null ? CustomerManager.Instance.CurrentCustomer : null;
                if (front != null && front.IsWaitingAtCounter && front.Order != null)
                {
                    int qty = front.Order.TotalFishCount;
                    frontOrderHeaderText.text = $"Pelanggan Depan · Pesan {qty} Ikan";
                    frontOrderHeaderText.color = LapakStyle.GoldAccent;
                }
                else if (front != null)
                {
                    frontOrderHeaderText.text = "Pelanggan sedang menuju kasir...";
                    frontOrderHeaderText.color = LapakStyle.TextSecondary;
                }
                else
                {
                    frontOrderHeaderText.text = "Menunggu pelanggan...";
                    frontOrderHeaderText.color = LapakStyle.TextSecondary;
                }
            }

            if (remainingFishText != null && AquariumManager.Instance != null)
            {
                int totalRemaining = AquariumManager.Instance.TotalFishCount + packedFish.Count;
                remainingFishText.text = $"Sisa Ikan: {totalRemaining}";
            }

            RefreshSubmitButtonInteractable();
        }

        private void RefreshSubmitButtonInteractable()
        {
            if (activeSubmitButton == null) return;

            Customer front = CustomerManager.Instance != null ? CustomerManager.Instance.CurrentCustomer : null;
            bool canSubmit = !isHandoverAnimating &&
                             packedFish.Count > 0 &&
                             front != null &&
                             front.IsWaitingAtCounter;

            activeSubmitButton.interactable = canSubmit;
            if (activeSubmitBg != null)
            {
                activeSubmitBg.color = canSubmit ? LapakStyle.ActionGreen : LapakStyle.ActionDisabled;
            }
        }

        private void UpdateDayText()
        {
            if (dayBadgeText == null) return;
            int day = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            int maxDay = DayManager.Instance != null ? DayManager.Instance.MaxDays : 3;
            dayBadgeText.text = $"HARI {day} / {maxDay}";
        }

        private void UpdateTooltipPosition()
        {
            if (tooltipRect == null || !tooltipRect.gameObject.activeSelf || Mouse.current == null || canvasRect == null) return;

            Camera uiCam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? parentCanvas.worldCamera
                : null;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    canvasRect,
                    Mouse.current.position.ReadValue(),
                    uiCam,
                    out Vector2 localPos))
            {
                tooltipRect.anchoredPosition = localPos + new Vector2(0f, 26f);
            }
        }

        private void UpdateRushBadgePulse()
        {
            if (!isRushActive || waveBadgeBg == null) return;

            rushPulseTimer += Time.unscaledDeltaTime * 7f;
            float pulse = (Mathf.Sin(rushPulseTimer) + 1f) * 0.5f;
            waveBadgeBg.color = Color.Lerp(LapakStyle.RushBadge, new Color(1f, 0.54f, 0.16f, 1f), pulse);
        }

        private IEnumerator PunchScaleRoutine(RectTransform target, float peakScale, float duration)
        {
            if (target == null) yield break;
            float elapsed = 0f;
            while (elapsed < duration && target != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float s = Mathf.Lerp(1f, peakScale, Mathf.Sin(t * Mathf.PI));
                target.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            if (target != null) target.localScale = Vector3.one;
        }

        // === UTILITAS KOORDINAT & DATA ===

        private Vector2 WorldToCanvasPosition(Vector3 worldPos)
        {
            Camera cam = Camera.main;
            if (cam == null || fxOverlayRoot == null) return Vector2.zero;

            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);
            Camera uiCam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? parentCanvas.worldCamera
                : null;

            RectTransformUtility.ScreenPointToLocalPointInRectangle(fxOverlayRoot, screenPos, uiCam, out Vector2 localPoint);
            return localPoint;
        }

        private Vector2 GetRectCenterInOverlay(RectTransform target)
        {
            if (target == null || fxOverlayRoot == null) return new Vector2(460f, -220f);

            Camera uiCam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? parentCanvas.worldCamera
                : null;

            Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(uiCam, target.position);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(fxOverlayRoot, screenPos, uiCam, out Vector2 localPoint);
            return localPoint;
        }

        private void BuildFishLookup()
        {
            fishLookup.Clear();
            for (int i = 0; i < fishDatabase.Count; i++)
            {
                FishData data = fishDatabase[i];
                if (data == null) continue;

                string key = !string.IsNullOrWhiteSpace(data.fishId) ? data.fishId : data.name;
                if (!fishLookup.ContainsKey(key))
                {
                    fishLookup.Add(key, data);
                }
            }
        }

        private FishData GetFishData(string fishType)
        {
            if (string.IsNullOrEmpty(fishType)) return null;
            if (fishLookup.TryGetValue(fishType, out FishData data)) return data;
            return CustomerManager.Instance != null ? CustomerManager.Instance.LookupFishData(fishType) : null;
        }

        private string GetDisplayName(string fishType, FishData data)
        {
            if (data != null && !string.IsNullOrWhiteSpace(data.fishName)) return data.fishName;
            return fishType;
        }

        private static string ShortFishLabel(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "-";
            return fullName.StartsWith("Ikan ", StringComparison.OrdinalIgnoreCase)
                ? fullName.Substring(5).Trim()
                : fullName.Trim();
        }

        private Sprite GetFishSprite(FishData data)
        {
            if (data != null && data.icon != null) return data.icon;
            return GetPlaceholderSprite();
        }

        private Sprite GetPlaceholderSprite()
        {
            if (placeholderSprite != null) return placeholderSprite;

            if (runtimeFallbackSprite == null)
            {
                Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                Color[] pixels = new Color[16 * 16];
                Color fill = new Color(0.55f, 0.85f, 0.95f, 1f);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = fill;
                tex.SetPixels(pixels);
                tex.Apply();
                runtimeFallbackSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }

            return runtimeFallbackSprite;
        }

        /// <summary>
        /// Membuat sprite kantong kresek plastik bening berisi air & ikatan karet (placeholder pixel art siap pakai).
        /// </summary>
        private Sprite GetRuntimeKresekSprite()
        {
            if (runtimeKresekSprite != null) return runtimeKresekSprite;

            const int w = 32;
            const int h = 36;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            Color[] pixels = new Color[w * h];

            Color bagOutline = new Color(0.72f, 0.92f, 1f, 0.95f);
            Color bagBody = new Color(0.56f, 0.86f, 0.98f, 0.58f);
            Color waterFill = new Color(0.24f, 0.72f, 0.92f, 0.72f);
            Color rubberBand = new Color(0.95f, 0.28f, 0.24f, 1f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    Color c = Color.clear;

                    // Bagian ikatan atas kresek (y: 26..34)
                    if (y >= 26 && y <= 34)
                    {
                        float halfW = Mathf.Lerp(3f, 7f, (y - 26f) / 8f);
                        if (Mathf.Abs(x - 15.5f) <= halfW)
                        {
                            c = Mathf.Abs(x - 15.5f) >= halfW - 1.2f ? bagOutline : bagBody;
                        }
                    }

                    // Karet pengikat merah (y: 24..26)
                    if (y >= 24 && y <= 26 && Mathf.Abs(x - 15.5f) <= 4.5f)
                    {
                        c = rubberBand;
                    }

                    // Badan kantong bulat berisi air (y: 2..24)
                    if (y >= 2 && y <= 24)
                    {
                        float nx = (x - 15.5f) / 13.5f;
                        float ny = (y - 12.5f) / 11.5f;
                        float distSq = nx * nx + ny * ny;
                        if (distSq <= 1f)
                        {
                            if (distSq >= 0.82f)
                            {
                                c = bagOutline;
                            }
                            else
                            {
                                c = y <= 16 ? waterFill : bagBody;
                            }
                        }
                    }

                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            runtimeKresekSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
            return runtimeKresekSprite;
        }

        private UnityEngine.UI.Text CreateHudPill(
            RectTransform parent,
            string objName,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Color bgColor,
            string initialText,
            int fontSize,
            Color textColor)
        {
            GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(UnityEngine.UI.Image));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image bg = obj.GetComponent<UnityEngine.UI.Image>();
            bg.color = bgColor;
            bg.raycastTarget = false;

            UnityEngine.UI.Text label = CreateLabel(rect, "Text", initialText, fontSize, FontStyle.Bold, textColor, TextAnchor.MiddleCenter);
            AddSoftShadow(label.gameObject);
            return label;
        }

        private UnityEngine.UI.Text CreateLabel(
            RectTransform parent,
            string objName,
            string text,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment)
        {
            GameObject obj = new GameObject(objName, typeof(RectTransform), typeof(UnityEngine.UI.Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            StretchFull(rect);

            UnityEngine.UI.Text t = obj.GetComponent<UnityEngine.UI.Text>();
            t.font = uiFont;
            t.fontSize = fontSize;
            t.fontStyle = style;
            t.color = color;
            t.alignment = alignment;
            t.text = text;
            t.raycastTarget = false;
            return t;
        }

        private static void StretchFull(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static void AddSoftShadow(GameObject obj)
        {
            UnityEngine.UI.Shadow shadow = obj.AddComponent<UnityEngine.UI.Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.72f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private static void DestroyRuntimeSprite(Sprite sprite)
        {
            if (sprite == null) return;
            if (sprite.texture != null) Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
