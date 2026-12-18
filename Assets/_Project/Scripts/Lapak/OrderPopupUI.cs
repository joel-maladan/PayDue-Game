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
        [SerializeField] private UnityEngine.UI.Button submitButton;
        [SerializeField] private UnityEngine.UI.Text feedbackText;

        [Header("Tuning (semua angka ada di aset LapakTuning)")]
        [Tooltip("Kosong = pakai Resources/Lapak/LapakTuning")]
        [SerializeField] private LapakTuning tuning;

        [Header("Animasi Kresek & Score Pop (Ala Balatro)")]
        [SerializeField] private Sprite customKresekSprite;

        [Header("Aset UI Lapak (Art/UI/Lapak)")]
        [Tooltip("ui_lapak_frame_akuarium: bingkai akuarium, tengahnya transparan")]
        [SerializeField] private Sprite aquariumFrameSprite;
        [Tooltip("ui_lapak_button_blank: tombol aksi tanpa tulisan (teks dari Unity) untuk IKAT")]
        [SerializeField] private Sprite actionButtonSprite;
        [Tooltip("ui_lapak_button_blank_lepas: versi warna untuk LEPAS. Kosong = pakai sprite IKAT")]
        [SerializeField] private Sprite releaseButtonSprite;
        [Tooltip("Sprite baskom final dari tim art. Kosong = placeholder runtime")]
        [SerializeField] private Sprite baskomSprite;

        // Koordinat ternormalisasi di dalam Frame_akuarium_toko (1807x672, origin kiri-bawah).
        // Jendela kaca: x 37..1639, y-dari-atas 45..587. Plat kanan-bawah (area isi): x ~830..1730, y-dari-atas ~560..650.
        private const float FrameAspectFallback = 1807f / 672f;
        private static readonly Vector2 FrameWindowMin = new Vector2(0.018f, 0.12f);
        private static readonly Vector2 FrameWindowMax = new Vector2(0.910f, 0.937f);
        private static readonly Vector2 FramePlateMin = new Vector2(0.462f, 0.035f);
        private static readonly Vector2 FramePlateMax = new Vector2(0.955f, 0.165f);
        private const float ActionButtonAspectFallback = 549f / 217f;
        private static readonly Color ActionButtonTextShadow = new Color(0.216f, 0.471f, 0.451f, 1f); // #377873 dari aset
        private static readonly Color ReleaseButtonTextShadow = new Color(0.47f, 0.30f, 0.20f, 1f);
        private static readonly Color ActionButtonDisabledTint = new Color(0.62f, 0.66f, 0.68f, 1f);

        private LapakTuning Tuning => LapakTuning.Resolve(tuning);
        private Vector2 swimmingFishSize => Tuning.swimmingFishSize;
        private int maxVisibleFish => Tuning.maxVisibleFish;
        private float tiePopDuration => Tuning.tiePopDuration;
        private float flyArcDuration => Tuning.flyArcDuration;
        private float flyArcHeight => Tuning.flyArcHeight;
        private int wrongFishPayment => Tuning.wrongFishPayment;
        private int fallbackFishPrice => Tuning.fallbackFishPrice;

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
        // Isi baskom (belum diikat) dan isi kresek terikat yang menunggu diserahkan
        private readonly List<PackedFishEntry> packedFish = new List<PackedFishEntry>();
        private readonly List<PackedFishEntry> kresekFish = new List<PackedFishEntry>();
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
        private BaskomStation activeBaskom;
        private RectTransform kresekHomeRect;
        private KresekItem activeKresek;
        private Customer highlightedCustomer;
        private LapakJuice juice;
        private float lastRentPunchTime;
        private int lastHintKey = int.MinValue;
        private UnityEngine.UI.Button activeSubmitButton;
        private UnityEngine.UI.Image activeSubmitBg;
        private UnityEngine.UI.Text activeSubmitLabel;
        private UnityEngine.UI.Shadow labelShadow;
        private UnityEngine.UI.Outline labelOutline;
        private RectTransform fxOverlayRoot;

        private Sprite runtimeFallbackSprite;
        private Sprite runtimeKresekSprite;
        private Sprite runtimeBaskomSprite;
        private DraggableFishIcon hoveredFish;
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
                CustomerManager.Instance.OnCustomerArrivedAtCounter += HandleCustomerArrivedAtCounter;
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
                CustomerManager.Instance.OnCustomerArrivedAtCounter -= HandleCustomerArrivedAtCounter;
            }

            if (AquariumManager.Instance != null)
            {
                AquariumManager.Instance.OnAquariumChanged -= HandleAquariumChanged;
            }

            if (activeBaskom != null)
            {
                activeBaskom.OnFishDropped -= HandleFishDroppedToBaskom;
                activeBaskom.OnPileFishDraggedOut -= HandlePileFishDraggedOut;
                activeBaskom.OnDropRejected -= HandleBaskomDropRejected;
            }

            DetachKresekEvents(activeKresek);
            ClearCustomerHighlight();

            if (activeSubmitButton != null)
            {
                activeSubmitButton.onClick.RemoveListener(HandleActionButtonClicked);
            }

            DestroyRuntimeSprite(runtimeFallbackSprite);
            DestroyRuntimeSprite(runtimeKresekSprite);
            DestroyRuntimeSprite(runtimeBaskomSprite);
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

            // Juice: getar UI root (Overlay tidak ikut kamera), kilat, koin; audio dengan bunyi sintetis sementara
            juice = gameObject.AddComponent<LapakJuice>();
            juice.Initialize(Tuning, rootRect, fxOverlayRoot);
            LapakAudio.Ensure(gameObject);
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

            // Opsi kenyamanan: Kurangi Getar / Kurangi Kilat (disimpan di PlayerPrefs)
            CreateComfortToggle(hudBarRect, "ShakeToggle", new Vector2(0.292f, 0.53f), new Vector2(0.362f, 0.90f),
                () => LapakJuice.ReduceShake, v => LapakJuice.ReduceShake = v, "GETAR");
            CreateComfortToggle(hudBarRect, "FlashToggle", new Vector2(0.292f, 0.10f), new Vector2(0.362f, 0.47f),
                () => LapakJuice.ReduceFlash, v => LapakJuice.ReduceFlash = v, "KILAT");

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

        /// <summary>Tombol kecil di HUD: "GETAR: NORMAL" / "GETAR: KURANG".</summary>
        private void CreateComfortToggle(RectTransform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Func<bool> getReduced, Action<bool> setReduced, string label)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            obj.transform.SetParent(parent, false);
            RectTransform r = obj.GetComponent<RectTransform>();
            r.anchorMin = anchorMin;
            r.anchorMax = anchorMax;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;

            UnityEngine.UI.Image bg = obj.GetComponent<UnityEngine.UI.Image>();
            bg.color = LapakStyle.HudPill;

            UnityEngine.UI.Text txt = CreateLabel(r, "Label", string.Empty, 14, FontStyle.Bold, LapakStyle.TextSecondary, TextAnchor.MiddleCenter);

            Action refresh = () =>
            {
                bool reduced = getReduced();
                txt.text = reduced ? $"{label}: KURANG" : $"{label}: NORMAL";
                txt.color = reduced ? LapakStyle.GoldAccent : LapakStyle.TextSecondary;
            };
            refresh();

            UnityEngine.UI.Button btn = obj.GetComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = bg;
            btn.onClick.AddListener(() =>
            {
                setReduced(!getReduced());
                refresh();
                LapakAudio.Play(LapakSfx.KresekReturn, 0.6f);
            });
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

            // === KIRI (70%): AKUARIUM BERENANG di dalam Frame_akuarium_toko ===
            GameObject aqPanel = new GameObject("AquariumSection", typeof(RectTransform));
            aqPanel.transform.SetParent(bottomRect, false);
            RectTransform aqRect = aqPanel.GetComponent<RectTransform>();
            aqRect.anchorMin = new Vector2(0.012f, 0.03f);
            aqRect.anchorMax = new Vector2(0.692f, 0.955f);
            aqRect.offsetMin = Vector2.zero;
            aqRect.offsetMax = Vector2.zero;

            // Root yang menjaga rasio frame agar jendela & plat selalu pas dengan gambar
            GameObject frameRootObj = new GameObject("AquariumFrameRoot", typeof(RectTransform), typeof(UnityEngine.UI.AspectRatioFitter));
            frameRootObj.transform.SetParent(aqRect, false);
            RectTransform frameRoot = frameRootObj.GetComponent<RectTransform>();
            StretchFull(frameRoot);
            UnityEngine.UI.AspectRatioFitter frameFitter = frameRootObj.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            frameFitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
            frameFitter.aspectRatio = GetSpriteAspect(aquariumFrameSprite, FrameAspectFallback);

            // Tangki Air Berenang (di belakang frame, mengisi jendela kaca)
            GameObject tankObj = new GameObject("SwimmingTank", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.RectMask2D));
            tankObj.transform.SetParent(frameRoot, false);
            swimmingTankRect = tankObj.GetComponent<RectTransform>();
            swimmingTankRect.anchorMin = FrameWindowMin;
            swimmingTankRect.anchorMax = FrameWindowMax;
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

            // Gelembung ambient (di belakang ikan: ikan ditambahkan sesudahnya sebagai sibling)
            GameObject bubblesObj = new GameObject("TankBubbles", typeof(RectTransform));
            bubblesObj.transform.SetParent(swimmingTankRect, false);
            StretchFull(bubblesObj.GetComponent<RectTransform>());
            bubblesObj.AddComponent<AquariumBubblesUI>().Initialize(Tuning, Tuning.tankBubbleSprite);

            // Teks saat akuarium kosong
            emptyTankText = CreateLabel(swimmingTankRect, "EmptyTankText", "Semua ikan sudah terjual!", 26, FontStyle.Bold, new Color(0.85f, 0.94f, 1f, 0.85f), TextAnchor.MiddleCenter);
            emptyTankText.gameObject.SetActive(false);

            // Bingkai akuarium di atas tangki (aset Frame_akuarium_toko)
            GameObject frameObj = new GameObject("AquariumFrame", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            frameObj.transform.SetParent(frameRoot, false);
            StretchFull(frameObj.GetComponent<RectTransform>());
            UnityEngine.UI.Image frameImg = frameObj.GetComponent<UnityEngine.UI.Image>();
            frameImg.raycastTarget = false;
            if (aquariumFrameSprite != null)
            {
                frameImg.sprite = aquariumFrameSprite;
                frameImg.type = UnityEngine.UI.Image.Type.Simple;
            }
            else
            {
                Debug.LogWarning("[OrderPopupUI] aquariumFrameSprite belum diisi, frame akuarium tidak tampil.");
                frameImg.enabled = false;
            }

            // Strip ringkas sisa stok per jenis ikan, di plat kanan-bawah frame
            GameObject stripObj = new GameObject("StockStrip", typeof(RectTransform), typeof(UnityEngine.UI.HorizontalLayoutGroup));
            stripObj.transform.SetParent(frameRoot, false);
            stockStripContainer = stripObj.GetComponent<RectTransform>();
            stockStripContainer.anchorMin = FramePlateMin;
            stockStripContainer.anchorMax = FramePlateMax;
            stockStripContainer.offsetMin = Vector2.zero;
            stockStripContainer.offsetMax = Vector2.zero;

            UnityEngine.UI.HorizontalLayoutGroup stripLayout = stripObj.GetComponent<UnityEngine.UI.HorizontalLayoutGroup>();
            stripLayout.padding = new RectOffset(6, 6, 3, 3);
            stripLayout.spacing = 8f;
            stripLayout.childAlignment = TextAnchor.MiddleCenter;
            stripLayout.childControlWidth = false;
            stripLayout.childControlHeight = true;
            stripLayout.childForceExpandWidth = false;
            stripLayout.childForceExpandHeight = true;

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
            headerRect.anchorMin = new Vector2(0.03f, 0.855f);
            headerRect.anchorMax = new Vector2(0.97f, 0.975f);
            headerRect.offsetMin = Vector2.zero;
            headerRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image headerBg = headerObj.GetComponent<UnityEngine.UI.Image>();
            headerBg.color = LapakStyle.StockStripBg;
            headerBg.raycastTarget = false;

            frontOrderHeaderText = CreateLabel(headerRect, "FrontOrderHeader", "Menunggu pelanggan...", 20, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter);

            // Zona Baskom (drop ikan dari akuarium)
            GameObject dropZoneObj = new GameObject("BaskomDropZone", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline), typeof(BaskomStation));
            dropZoneObj.transform.SetParent(ksRect, false);
            RectTransform dropRect = dropZoneObj.GetComponent<RectTransform>();
            dropRect.anchorMin = new Vector2(0.03f, 0.33f);
            dropRect.anchorMax = new Vector2(0.97f, 0.84f);
            dropRect.offsetMin = Vector2.zero;
            dropRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image dropBg = dropZoneObj.GetComponent<UnityEngine.UI.Image>();
            dropBg.color = LapakStyle.KresekIdle;
            dropBg.raycastTarget = true;

            UnityEngine.UI.Outline dropOutline = dropZoneObj.GetComponent<UnityEngine.UI.Outline>();
            dropOutline.effectColor = new Color(0.32f, 0.56f, 0.72f, 0.5f);
            dropOutline.effectDistance = new Vector2(3f, -3f);

            // Baskom (placeholder runtime sampai tim art mengirim sprite final)
            GameObject baskomObj = new GameObject("Baskom", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            baskomObj.transform.SetParent(dropRect, false);
            RectTransform baskomRect = baskomObj.GetComponent<RectTransform>();
            baskomRect.anchorMin = new Vector2(0.06f, 0.18f);
            baskomRect.anchorMax = new Vector2(0.94f, 0.97f);
            baskomRect.offsetMin = Vector2.zero;
            baskomRect.offsetMax = Vector2.zero;
            UnityEngine.UI.Image baskomImg = baskomObj.GetComponent<UnityEngine.UI.Image>();
            baskomImg.sprite = baskomSprite != null ? baskomSprite : GetRuntimeBaskomSprite();
            baskomImg.preserveAspect = true;
            baskomImg.raycastTarget = false;

            // Area tumpukan ikan di mulut baskom (ikan ditumpuk di sini)
            GameObject pileObj = new GameObject("BaskomPile", typeof(RectTransform));
            pileObj.transform.SetParent(dropRect, false);
            RectTransform pileRect = pileObj.GetComponent<RectTransform>();
            pileRect.anchorMin = new Vector2(0.14f, 0.36f);
            pileRect.anchorMax = new Vector2(0.86f, 0.98f);
            pileRect.offsetMin = Vector2.zero;
            pileRect.offsetMax = Vector2.zero;

            // Titik tunggu kresek terikat (di tengah baskom)
            GameObject kresekHomeObj = new GameObject("KresekHome", typeof(RectTransform));
            kresekHomeObj.transform.SetParent(dropRect, false);
            kresekHomeRect = kresekHomeObj.GetComponent<RectTransform>();
            kresekHomeRect.anchorMin = new Vector2(0.2f, 0.3f);
            kresekHomeRect.anchorMax = new Vector2(0.8f, 0.95f);
            kresekHomeRect.pivot = new Vector2(0.5f, 0.5f);
            kresekHomeRect.offsetMin = Vector2.zero;
            kresekHomeRect.offsetMax = Vector2.zero;

            // Hint bawah kresek
            GameObject hintObj = new GameObject("KresekHint", typeof(RectTransform), typeof(UnityEngine.UI.Text));
            hintObj.transform.SetParent(dropRect, false);
            RectTransform hintRect = hintObj.GetComponent<RectTransform>();
            hintRect.anchorMin = new Vector2(0.03f, 0.02f);
            hintRect.anchorMax = new Vector2(0.97f, 0.17f);
            hintRect.offsetMin = Vector2.zero;
            hintRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Text hintText = hintObj.GetComponent<UnityEngine.UI.Text>();
            hintText.font = uiFont;
            hintText.fontSize = 15;
            hintText.fontStyle = FontStyle.Bold;
            hintText.alignment = TextAnchor.MiddleCenter;
            hintText.color = LapakStyle.TextSecondary;
            hintText.raycastTarget = false;

            activeBaskom = dropZoneObj.GetComponent<BaskomStation>();
            activeBaskom.Initialize(dropBg, dropOutline, pileRect, hintText, parentCanvas);
            activeBaskom.SetCapacity(Tuning.baskomCapacity);
            activeBaskom.OnFishDropped += HandleFishDroppedToBaskom;
            activeBaskom.OnPileFishDraggedOut += HandlePileFishDraggedOut;
            activeBaskom.OnDropRejected += HandleBaskomDropRejected;

            // Tombol aksi IKAT / LEPAS (aset Button_serahkan versi kosong; label dari Unity).
            GameObject btnAreaObj = new GameObject("ActionButtonArea", typeof(RectTransform));
            btnAreaObj.transform.SetParent(ksRect, false);
            RectTransform btnAreaRect = btnAreaObj.GetComponent<RectTransform>();
            btnAreaRect.anchorMin = new Vector2(0.06f, 0.025f);
            btnAreaRect.anchorMax = new Vector2(0.94f, 0.31f);
            btnAreaRect.offsetMin = Vector2.zero;
            btnAreaRect.offsetMax = Vector2.zero;

            GameObject btnObj = new GameObject("TieAndServeButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UnityEngine.UI.AspectRatioFitter));
            btnObj.transform.SetParent(btnAreaRect, false);
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            StretchFull(btnRect);
            UnityEngine.UI.AspectRatioFitter btnFitter = btnObj.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            btnFitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.FitInParent;
            btnFitter.aspectRatio = GetSpriteAspect(actionButtonSprite, ActionButtonAspectFallback);

            activeSubmitBg = btnObj.GetComponent<UnityEngine.UI.Image>();
            activeSubmitBg.sprite = actionButtonSprite;
            activeSubmitBg.color = actionButtonSprite != null ? ActionButtonDisabledTint : LapakStyle.ActionDisabled;

            activeSubmitButton = btnObj.GetComponent<UnityEngine.UI.Button>();
            UnityEngine.UI.ColorBlock cb = activeSubmitButton.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            // Dengan sprite, warna disabled diatur lewat tint Image (lihat RefreshSubmitButtonInteractable)
            cb.disabledColor = actionButtonSprite != null ? Color.white : new Color(0.7f, 0.7f, 0.7f, 0.75f);
            activeSubmitButton.colors = cb;
            activeSubmitButton.onClick.AddListener(HandleActionButtonClicked);
            activeSubmitButton.interactable = false;

            activeSubmitLabel = CreateLabel(btnRect, "SubmitLabel", "IKAT", 34, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
            labelShadow = activeSubmitLabel.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            labelShadow.effectColor = ActionButtonTextShadow;
            labelShadow.effectDistance = new Vector2(3f, -3f);
            labelOutline = activeSubmitLabel.gameObject.AddComponent<UnityEngine.UI.Outline>();
            labelOutline.effectColor = ActionButtonTextShadow;
            labelOutline.effectDistance = new Vector2(1.5f, -1.5f);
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
                juice?.Play(Tuning.juiceRush);
                LapakAudio.Play(LapakSfx.RushStart);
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
            LapakAudio.Play(LapakSfx.Expired);
            if (juice != null) juice.Play(Tuning.juiceExpired, Tuning.wrongFlashColor);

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
                juice?.Play(Tuning.juiceGrab);
                LapakAudio.Play(LapakSfx.FishGrab, 1f, UnityEngine.Random.Range(0.94f, 1.08f));
            }

            if (activeBaskom != null)
            {
                activeBaskom.SetFishDragActive(isDragging);
            }
        }

        // === BASKOM: IKAN MASUK / KELUAR ===

        private void HandleFishDroppedToBaskom(DraggableFishIcon draggedIcon)
        {
            if (AquariumManager.Instance == null || draggedIcon == null || activeBaskom == null) return;
            if (activeKresek != null || packedFish.Count >= activeBaskom.Capacity) return;

            string fishId = draggedIcon.FishId;
            if (string.IsNullOrEmpty(fishId)) return;

            if (!AquariumManager.Instance.RemoveFish(fishId, 1))
            {
                return;
            }

            FishData data = GetFishData(fishId);
            float tiltRange = Tuning.pileTiltRange;
            packedFish.Add(new PackedFishEntry
            {
                fishId = fishId,
                displayName = GetDisplayName(fishId, data),
                sprite = GetFishSprite(data),
                tilt = UnityEngine.Random.Range(-tiltRange, tiltRange)
            });

            RemoveSpawnedIcon(draggedIcon);
            activeBaskom.SetPile(packedFish);
            UpdateHeldFishCount();

            onFishDroppedInKresek?.Invoke();
            StartCoroutine(PunchScaleRoutine(activeBaskom.RectTransform, 1.07f, 0.16f));
            if (juice != null)
            {
                juice.Play(Tuning.juiceBaskom);
                juice.Splash(juice.CenterInFx(activeBaskom.RectTransform) + new Vector2(0f, 30f), new Color(0.62f, 0.90f, 1f, 0.9f));
            }
            // Nada naik tiap ikan tambahan di baskom (1 -> 3)
            LapakAudio.Play(LapakSfx.FishSplash, 1f, 0.92f + 0.08f * packedFish.Count);
            RefreshHeaderAndButtons();
        }

        private void HandlePileFishDraggedOut(int pileIndex)
        {
            if (pileIndex < 0 || pileIndex >= packedFish.Count || AquariumManager.Instance == null) return;

            PackedFishEntry entry = packedFish[pileIndex];
            packedFish.RemoveAt(pileIndex);

            AquariumManager.Instance.AddFish(entry.fishId, 1);
            LapakAudio.Play(LapakSfx.FishSplash, 0.6f, 1.15f);
            activeBaskom?.SetPile(packedFish);
            UpdateHeldFishCount();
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
                for (int i = 0; i < kresekFish.Count; i++)
                {
                    AquariumManager.Instance.AddFish(kresekFish[i].fishId, 1);
                }
            }

            packedFish.Clear();
            kresekFish.Clear();
            DestroyActiveKresek();
            activeBaskom?.SetPile(packedFish);
            activeBaskom?.SetLocked(false);
            UpdateHeldFishCount();
            RefreshHeaderAndButtons();
        }

        private void UpdateHeldFishCount()
        {
            if (CustomerManager.Instance == null) return;
            List<string> held = new List<string>(packedFish.Count + kresekFish.Count);
            for (int i = 0; i < packedFish.Count; i++) held.Add(packedFish[i].fishId);
            for (int i = 0; i < kresekFish.Count; i++) held.Add(kresekFish[i].fishId);
            CustomerManager.Instance.SetHeldFish(held);
        }

        // === TOMBOL IKAT / LEPAS ===

        private void HandleActionButtonClicked()
        {
            if (activeKresek == null)
            {
                TieBaskomIntoKresek();
            }
            else if (!activeKresek.IsDragging)
            {
                ReleaseKresekToAquarium();
            }
        }

        /// <summary>
        /// IKAT: semua ikan di baskom dipindah ke satu kresek bening yang menunggu di baskom.
        /// </summary>
        private void TieBaskomIntoKresek()
        {
            if (packedFish.Count == 0 || activeBaskom == null || kresekHomeRect == null) return;

            kresekFish.Clear();
            kresekFish.AddRange(packedFish);
            packedFish.Clear();
            activeBaskom.SetPile(packedFish);
            activeBaskom.SetLocked(true);

            GameObject kresekObj = new GameObject("KresekTerikat", typeof(RectTransform));
            activeKresek = kresekObj.AddComponent<KresekItem>();
            activeKresek.Build(
                kresekHomeRect,
                parentCanvas,
                customKresekSprite != null ? customKresekSprite : GetRuntimeKresekSprite(),
                kresekFish,
                Tuning.kresekSize);
            activeKresek.OnDragStarted += HandleKresekDragStarted;
            activeKresek.OnDragMoved += HandleKresekDragMoved;
            activeKresek.OnReleased += HandleKresekReleased;

            onKresekTiedAndThrown?.Invoke();
            StartCoroutine(TiePopRoutine(activeKresek.RectTransform));
            juice?.Play(Tuning.juiceTie);
            LapakAudio.Play(LapakSfx.Tie);

            // Acep packing lalu kewalahan; makin banyak ikan / Jam Ramai makin heboh (tidak memblokir input)
            if (AcepCounterAnimator.Instance != null)
            {
                int acepIntensity = (kresekFish.Count - 1) + (isRushActive ? 1 : 0);
                AcepCounterAnimator.Instance.PlayPackAndStruggle(acepIntensity);
            }

            UpdateHeldFishCount();
            RefreshHeaderAndButtons();
        }

        /// <summary>
        /// LEPAS: kresek dibuka, ikannya kembali ke akuarium, baskom bisa diisi lagi.
        /// </summary>
        private void ReleaseKresekToAquarium()
        {
            if (AquariumManager.Instance != null)
            {
                for (int i = 0; i < kresekFish.Count; i++)
                {
                    AquariumManager.Instance.AddFish(kresekFish[i].fishId, 1);
                }
            }

            kresekFish.Clear();
            DestroyActiveKresek();
            activeBaskom?.SetLocked(false);
            UpdateHeldFishCount();
            RefreshHeaderAndButtons();

            juice?.Play(Tuning.juiceRelease);
            LapakAudio.Play(LapakSfx.Release);
            AcepCounterAnimator.Instance?.PlayNgomel();
        }

        private IEnumerator TiePopRoutine(RectTransform bag)
        {
            float elapsed = 0f;
            float duration = tiePopDuration;
            while (elapsed < duration && bag != null)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float sx = t < 0.5f ? Mathf.Lerp(1f, 1.28f, t * 2f) : Mathf.Lerp(1.28f, 0.86f, (t - 0.5f) * 2f);
                float sy = t < 0.5f ? Mathf.Lerp(1f, 0.76f, t * 2f) : Mathf.Lerp(0.76f, 1.20f, (t - 0.5f) * 2f);
                float rot = Mathf.Sin(t * Mathf.PI * 3f) * 14f;
                bag.localScale = new Vector3(sx, sy, 1f);
                bag.localRotation = Quaternion.Euler(0f, 0f, rot);
                yield return null;
            }

            if (bag != null)
            {
                bag.localScale = Vector3.one;
                bag.localRotation = Quaternion.identity;
            }
        }

        private void DestroyActiveKresek()
        {
            if (activeKresek == null) return;
            DetachKresekEvents(activeKresek);
            ClearCustomerHighlight();
            Destroy(activeKresek.gameObject);
            activeKresek = null;
        }

        private void DetachKresekEvents(KresekItem kresek)
        {
            if (kresek == null) return;
            kresek.OnDragStarted -= HandleKresekDragStarted;
            kresek.OnDragMoved -= HandleKresekDragMoved;
            kresek.OnReleased -= HandleKresekReleased;
        }

        // === KRESEK DISERET KE PELANGGAN ===

        private void HandleKresekDragStarted(KresekItem kresek)
        {
            LapakAudio.Play(LapakSfx.KresekPickup, 1f, UnityEngine.Random.Range(0.95f, 1.06f));
            RefreshSubmitButtonInteractable();
        }

        private void HandleBaskomDropRejected()
        {
            if (activeBaskom == null) return;
            LapakAudio.Play(LapakSfx.BaskomReject);
            StartCoroutine(ShakeRectRoutine(activeBaskom.RectTransform, 9f, 0.22f));
        }

        private void HandleCustomerArrivedAtCounter(Customer customer)
        {
            LapakAudio.Play(LapakSfx.CustomerArrive, 0.55f, UnityEngine.Random.Range(0.95f, 1.08f));
        }

        /// <summary>Goyang horizontal singkat (tanda "tidak bisa"), kembali tepat ke posisi semula.</summary>
        private IEnumerator ShakeRectRoutine(RectTransform rect, float amplitude, float duration)
        {
            if (rect == null) yield break;
            Vector2 rest = rect.anchoredPosition;
            float t = 0f;
            while (t < duration && rect != null)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Clamp01(t / duration);
                rect.anchoredPosition = rest + new Vector2(Mathf.Sin(t * 70f) * amplitude * k, 0f);
                yield return null;
            }
            if (rect != null) rect.anchoredPosition = rest;
        }

        private void HandleKresekDragMoved(KresekItem kresek, Vector2 screenPos)
        {
            Customer target = FindReceivingCustomerAt(screenPos);
            if (target == highlightedCustomer) return;

            ClearCustomerHighlight();
            highlightedCustomer = target;
            if (highlightedCustomer != null)
            {
                highlightedCustomer.SetHandoverHighlight(true);
            }
        }

        private void HandleKresekReleased(KresekItem kresek, Vector2 screenPos)
        {
            Customer target = FindReceivingCustomerAt(screenPos);
            ClearCustomerHighlight();

            if (target == null)
            {
                kresek.ReturnHome(Tuning.kresekReturnDuration);
                LapakAudio.Play(LapakSfx.KresekReturn);
                RefreshSubmitButtonInteractable();
                return;
            }

            DeliverKresekTo(target, kresek);
        }

        private Customer FindReceivingCustomerAt(Vector2 screenPos)
        {
            if (CustomerManager.Instance == null) return null;

            IReadOnlyList<Customer> queue = CustomerManager.Instance.ActiveQueue;
            for (int i = 0; i < queue.Count; i++)
            {
                Customer c = queue[i];
                if (c != null && c.CanReceiveKresek && c.ContainsScreenPoint(screenPos))
                {
                    return c;
                }
            }
            return null;
        }

        private void ClearCustomerHighlight()
        {
            if (highlightedCustomer != null)
            {
                highlightedCustomer.SetHandoverHighlight(false);
            }
            highlightedCustomer = null;
        }

        /// <summary>
        /// Kresek dilepas di pelanggan: nilai cocok/salah, baskom langsung kosong & terbuka lagi,
        /// lalu animasi lempar + pembayaran.
        /// </summary>
        private void DeliverKresekTo(Customer targetCustomer, KresekItem kresek)
        {
            if (targetCustomer == null || kresek == null || CustomerManager.Instance == null) return;

            // Bekukan kesabaran pelanggan seketika agar pemain tidak rugi waktu saat animasi
            targetCustomer.FreezeForHandover();

            List<string> submittedIds = new List<string>(kresekFish.Count);
            List<Sprite> submittedSprites = new List<Sprite>(kresekFish.Count);
            for (int i = 0; i < kresekFish.Count; i++)
            {
                submittedIds.Add(kresekFish[i].fishId);
                submittedSprites.Add(kresekFish[i].sprite);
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
                    quickTip = Mathf.Max(Tuning.quickServeTipMinimum, Mathf.RoundToInt(basePayment * CustomerManager.Instance.QuickServeTipRatio));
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

            Vector2 startPos = ScreenToOverlayPosition(kresek.GetScreenPosition());

            // Kresek sudah terpakai (benar maupun salah); baskom langsung bisa diisi lagi
            kresekFish.Clear();
            DestroyActiveKresek();
            activeBaskom?.SetLocked(false);
            UpdateHeldFishCount();
            RefreshHeaderAndButtons();

            LapakAudio.Play(LapakSfx.Throw);
            StartCoroutine(PlayBalatroHandoverRoutine(
                targetCustomer,
                submittedSprites,
                submittedIds,
                startPos,
                isMatch,
                basePayment,
                quickTip,
                streakBonus,
                predictedStreak));
        }

        private Vector2 ScreenToOverlayPosition(Vector2 screenPos)
        {
            if (fxOverlayRoot == null) return screenPos;
            Camera cam = parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? parentCanvas.worldCamera : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(fxOverlayRoot, screenPos, cam, out Vector2 local);
            return local;
        }

        // === ANIMASI BALATRO: LUNCUR BUSUR -> IMPACT & SCORE POP ===

        private IEnumerator PlayBalatroHandoverRoutine(
            Customer targetCustomer,
            List<Sprite> packedSprites,
            List<string> deliveredFishIds,
            Vector2 startPos,
            bool isMatch,
            int basePayment,
            int quickTip,
            int streakBonus,
            int predictedStreak)
        {

            Vector2 endPos = targetCustomer != null
                ? WorldToCanvasPosition(targetCustomer.HandoverTargetWorldPosition)
                : new Vector2(180f, 130f);

            RectTransform flyingBag = CreateFlyingKresekVisual(startPos, packedSprites);
            float elapsed;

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

            int wrongPenalty = 0;
            if (CustomerManager.Instance != null)
            {
                wrongPenalty = CustomerManager.Instance.RecordHandoverResult(isMatch, basePayment, totalTip, deliveredFishIds);
                CustomerManager.Instance.NotifyCustomerServed(targetCustomer, isMatch);
            }

            Vector2 popAnchor = targetCustomer != null
                ? WorldToCanvasPosition(targetCustomer.BubbleWorldPosition)
                : endPos + new Vector2(0f, 80f);

            if (isMatch)
            {
                onOrderSuccess?.Invoke();
                SpawnBalatroFloatingBadge(popAnchor, $"+Rp{basePayment:N0}", LapakStyle.SuccessMint, 34, -6f, false);

                LapakAudio.Play(LapakSfx.Correct);
                AcepCounterAnimator.Instance?.PlayLega();
                if (juice != null)
                {
                    LapakTuning tn = Tuning;
                    juice.Play(tn.juiceCorrect, tn.correctFlashColor);
                    juice.CoinBurst(popAnchor, rentBarContainer, juice.CoinCountFor(totalEarned), tn.juiceCorrect.hitStop, HandleCoinArrived);
                }

                if (quickTip > 0)
                {
                    onOrderTipBonus?.Invoke();
                    LapakAudio.Play(LapakSfx.QuickTip, 0.9f);
                    StartCoroutine(DelayedFloatingBadge(0.09f, popAnchor + new Vector2(56f, 44f), $"CEPAT! +Rp{quickTip:N0}", LapakStyle.GoldAccent, 26, 7f));
                }

                if (streakBonus > 0)
                {
                    LapakAudio.Play(LapakSfx.Streak, 0.9f, 1f + Mathf.Min(0.3f, 0.05f * (predictedStreak - 2)));
                    StartCoroutine(DelayedFloatingBadge(0.17f, popAnchor + new Vector2(-42f, 82f), $"x{predictedStreak} STREAK! +Rp{streakBonus:N0}", new Color(1f, 0.70f, 0.22f, 1f), 23, -4f));
                }
            }
            else
            {
                onOrderWrong?.Invoke();
                LapakAudio.Play(LapakSfx.Wrong);
                if (juice != null) juice.Play(Tuning.juiceWrong, Tuning.wrongFlashColor);
                if (targetCustomer != null) StartCoroutine(ShakeCustomerRoutine(targetCustomer.transform, 0.12f, 0.3f));
                string wrongText = wrongPenalty > 0 ? $"SALAH! -Rp{wrongPenalty:N0}" : "SALAH! Rp0";
                SpawnBalatroFloatingBadge(popAnchor, wrongText, LapakStyle.DangerRed, 32, 6f, true);
            }

            RefreshHeaderAndButtons();
        }

        private void HandleCoinArrived(int index, int total)
        {
            // Bunyi koin naik bertahap supaya rentetan terasa "mengisi"
            float pitch = 1f + 0.5f * (index / (float)Mathf.Max(1, total));
            LapakAudio.Play(LapakSfx.CoinTick, 0.6f, pitch);

            if (rentBarContainer != null && Time.unscaledTime - lastRentPunchTime > 0.06f)
            {
                lastRentPunchTime = Time.unscaledTime;
                StartCoroutine(PunchScaleRoutine(rentBarContainer, 1.06f, 0.1f));
            }
        }

        /// <summary>Pelanggan yang menerima kresek salah bergidik (posisi visual kembali tepat).</summary>
        private IEnumerator ShakeCustomerRoutine(Transform target, float amplitude, float duration)
        {
            if (target == null) yield break;
            float t = 0f;
            Vector3 lastOffset = Vector3.zero;
            while (t < duration && target != null)
            {
                t += Time.unscaledDeltaTime;
                float k = 1f - Mathf.Clamp01(t / duration);
                Vector3 offset = new Vector3(Mathf.Sin(t * 60f) * amplitude * k, 0f, 0f);
                target.position += offset - lastOffset;
                lastOffset = offset;
                yield return null;
            }
            if (target != null) target.position -= lastOffset;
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

            Dictionary<string, int> targetVisible = BuildVisibleFishTargets(out _);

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
                emptyTankText.gameObject.SetActive(AquariumManager.Instance.TotalFishCount == 0 && packedFish.Count + kresekFish.Count == 0);
            }
        }

        /// <summary>
        /// Bagi jatah ikan yang tampil (maxVisibleFish) bergiliran antar jenis, supaya tiap jenis
        /// tetap terlihat. hiddenCount = ikan di stok yang tidak ditampilkan (ditulis +N).
        /// </summary>
        private Dictionary<string, int> BuildVisibleFishTargets(out int hiddenCount)
        {
            Dictionary<string, int> visible = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> stock = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            List<string> order = new List<string>();
            hiddenCount = 0;
            if (AquariumManager.Instance == null) return visible;

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;
                if (!stock.ContainsKey(stack.idIkan))
                {
                    stock[stack.idIkan] = 0;
                    visible[stack.idIkan] = 0;
                    order.Add(stack.idIkan);
                }
                stock[stack.idIkan] += stack.jumlah;
                total += stack.jumlah;
            }

            int budget = Mathf.Max(1, maxVisibleFish);
            bool added = true;
            while (budget > 0 && added)
            {
                added = false;
                for (int i = 0; i < order.Count && budget > 0; i++)
                {
                    string id = order[i];
                    if (visible[id] < stock[id])
                    {
                        visible[id]++;
                        budget--;
                        added = true;
                    }
                }
            }

            int shown = 0;
            foreach (KeyValuePair<string, int> kv in visible) shown += kv.Value;
            hiddenCount = Mathf.Max(0, total - shown);
            return visible;
        }

        private void SpawnSwimmingFish(string fishId)
        {
            if (swimmingTankRect == null) return;

            FishData data = GetFishData(fishId);
            DraggableFishIcon icon = CreateDraggableIcon();
            string displayName = GetDisplayName(fishId, data);
            int price = data != null ? data.sellPrice : fallbackFishPrice;

            icon.Setup(fishId, 1, GetFishSprite(data), parentCanvas, displayName, price);
            icon.ApplyTuning(Tuning);
            icon.EnableSwimming(swimmingTankRect, true);
            icon.OnHoverChanged += HandleFishHovered;
            icon.OnDragStateChanged += HandleFishDragStateChanged;
            spawnedIcons.Add(icon);
        }

        private DraggableFishIcon CreateDraggableIcon()
        {
            if (draggableFishPrefab != null)
            {
                DraggableFishIcon fromPrefab = Instantiate(draggableFishPrefab, swimmingTankRect);
                ((RectTransform)fromPrefab.transform).sizeDelta = swimmingFishSize;
                return fromPrefab;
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
                int totalRemaining = totalInTank + packedFish.Count + kresekFish.Count;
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

            BuildVisibleFishTargets(out int hiddenFish);
            if (hiddenFish > 0)
            {
                GameObject moreChip = new GameObject("HiddenFishChip", typeof(RectTransform), typeof(UnityEngine.UI.Text));
                moreChip.transform.SetParent(stockStripContainer, false);
                moreChip.GetComponent<RectTransform>().sizeDelta = new Vector2(70f, 32f);
                UnityEngine.UI.Text more = moreChip.GetComponent<UnityEngine.UI.Text>();
                more.font = uiFont;
                more.fontSize = 20;
                more.fontStyle = FontStyle.Bold;
                more.alignment = TextAnchor.MiddleCenter;
                more.color = LapakStyle.GoldAccent;
                more.text = $"+{hiddenFish}";
                more.raycastTarget = false;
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
            // Chip gelap transparan supaya menyatu dengan plat logam frame akuarium
            bg.color = new Color(0.10f, 0.15f, 0.18f, 0.55f);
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
                CustomerManager cm = CustomerManager.Instance;
                int waitingAtCounter = cm != null ? cm.CustomersWaitingAtCounter : 0;
                int seats = cm != null ? cm.CounterSeatCount : 1;
                int inLine = cm != null ? cm.WaitingLineCount : 0;
                if (waitingAtCounter > 0)
                {
                    string lineText = inLine > 0 ? $"  ·  Antre {inLine}" : string.Empty;
                    frontOrderHeaderText.text = $"Di Konter {waitingAtCounter}/{seats}{lineText}";
                    frontOrderHeaderText.color = LapakStyle.GoldAccent;
                }
                else if (cm != null && cm.ActiveQueue.Count > 0)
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
                int totalRemaining = AquariumManager.Instance.TotalFishCount + packedFish.Count + kresekFish.Count;
                remainingFishText.text = $"Sisa Ikan: {totalRemaining}";
            }

            RefreshSubmitButtonInteractable();
        }

        private void RefreshSubmitButtonInteractable()
        {
            if (activeSubmitButton == null) return;

            // IKAT saat belum ada kresek (butuh >=1 ikan di baskom); LEPAS saat kresek menunggu di baskom
            bool hasKresek = activeKresek != null;
            bool canAct = hasKresek ? !activeKresek.IsDragging : packedFish.Count > 0;

            activeSubmitButton.interactable = canAct;

            string label = hasKresek ? "LEPAS" : "IKAT";
            if (activeSubmitLabel != null && activeSubmitLabel.text != label)
            {
                activeSubmitLabel.text = label;
            }

            Color shadowColor = hasKresek ? ReleaseButtonTextShadow : ActionButtonTextShadow;
            if (labelShadow != null && labelShadow.effectColor != shadowColor) labelShadow.effectColor = shadowColor;
            if (labelOutline != null && labelOutline.effectColor != shadowColor) labelOutline.effectColor = shadowColor;

            if (activeSubmitBg != null)
            {
                if (actionButtonSprite != null)
                {
                    Sprite wanted = hasKresek && releaseButtonSprite != null ? releaseButtonSprite : actionButtonSprite;
                    if (activeSubmitBg.sprite != wanted) activeSubmitBg.sprite = wanted;
                    activeSubmitBg.color = canAct ? Color.white : ActionButtonDisabledTint;
                }
                else
                {
                    activeSubmitBg.color = canAct
                        ? (hasKresek ? LapakStyle.DangerRed : LapakStyle.ActionGreen)
                        : LapakStyle.ActionDisabled;
                }
            }

            int hintKey = hasKresek ? -1 : packedFish.Count;
            if (activeBaskom != null && hintKey != lastHintKey)
            {
                lastHintKey = hintKey;
                if (hasKresek)
                {
                    activeBaskom.SetHint("Seret kresek ke pelanggan  ·  LEPAS = batal", LapakStyle.GoldAccent);
                }
                else if (packedFish.Count == 0)
                {
                    activeBaskom.SetHint($"Seret ikan ke baskom (maks {activeBaskom.Capacity})", LapakStyle.TextSecondary);
                }
                else
                {
                    activeBaskom.SetHint($"Baskom {packedFish.Count}/{activeBaskom.Capacity}  ·  tekan IKAT", LapakStyle.TextPrimary);
                }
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

        private static float GetSpriteAspect(Sprite sprite, float fallback)
        {
            if (sprite == null || sprite.rect.height <= 0f) return fallback;
            return sprite.rect.width / sprite.rect.height;
        }

        /// <summary>
        /// PLACEHOLDER baskom plastik (tampak samping, mulut lebar) sampai tim art mengirim sprite final.
        /// </summary>
        private Sprite GetRuntimeBaskomSprite()
        {
            if (runtimeBaskomSprite != null) return runtimeBaskomSprite;

            const int w = 48;
            const int h = 28;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            Color[] pixels = new Color[w * h];

            Color outline = new Color(0.08f, 0.20f, 0.36f, 1f);
            Color body = new Color(0.22f, 0.52f, 0.86f, 1f);
            Color bodyShade = new Color(0.16f, 0.40f, 0.70f, 1f);
            Color rim = new Color(0.45f, 0.72f, 0.98f, 1f);
            Color inside = new Color(0.10f, 0.28f, 0.50f, 1f);

            for (int y = 0; y < h; y++)
            {
                // Badan meruncing ke bawah: lebar penuh di atas (y=h-1), lebih sempit di dasar (y=0)
                float t = y / (float)(h - 1);
                float halfW = Mathf.Lerp(17f, 23.5f, t);
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Abs(x - (w - 1) * 0.5f);
                    Color c = Color.clear;
                    if (dx <= halfW)
                    {
                        bool edge = dx > halfW - 1.2f || y == 0;
                        if (y >= h - 6)
                        {
                            // Bibir baskom + bagian dalam yang terlihat
                            c = (y >= h - 3) ? rim : inside;
                            if (y == h - 1 || dx > halfW - 1.2f) c = outline;
                        }
                        else
                        {
                            c = edge ? outline : (dx > halfW * 0.6f ? bodyShade : body);
                        }
                    }
                    pixels[y * w + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            runtimeBaskomSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 32f);
            return runtimeBaskomSprite;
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
