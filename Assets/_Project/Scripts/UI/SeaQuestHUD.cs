using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// HUD pengingat objektif tangkapan ikan di pojok kanan atas layar laut,
    /// mengikuti layout "QUEST" pada referensi UI LAUT Figma.
    /// Bersifat pengingat ringan (tanpa mengunci pemain naik ke permukaan).
    /// </summary>
    public class SeaQuestHUD : MonoBehaviour
    {
        [Header("Pengaturan Target Rekomendasi")]
        [Tooltip("Target bawaan untuk hari yang tidak punya entri di DayManager > Target Tangkapan Ikan per Hari")]
        [SerializeField, Min(1)] private int recommendedCatchCount = 5;

        [SerializeField] private string questHeaderTitle = "QUEST";
        [SerializeField] private string progressBodyFormat = "Tangkap Ikan: {0}/{1}\nKumpulkan ikan untuk Lapak";
        [SerializeField] private string completeBodyFormat = "Tangkapan: {0}/{1} (Siap!)\nNaik ke permukaan untuk buka Lapak";

        [Header("Quest Day 2 (Spot Kapal Selam)")]
        [Tooltip("Teks Day 2 sebelum target ikan tercapai. {0} = tangkapan, {1} = target")]
        [SerializeField] private string day2ProgressBodyFormat = "Tangkap Ikan: {0}/{1}\nKapal selam menunggu setelahnya";
        [Tooltip("Teks Day 2 setelah target ikan tercapai")]
        [SerializeField] private string day2QuestBody = "Temukan Kapal Selam ~110m\nIkuti jejak puing besi ke bawah";
        [SerializeField] private Color day2AccentColor = new Color(1.0f, 0.82f, 0.40f, 1f); // #FFD166

        [Header("Quest Day 3 (Portal ke Arena Boss)")]
        [Tooltip("Mulai hari ini quest menunjuk ke portal pusaran di lokasi kapal selam")]
        [SerializeField, Min(1)] private int portalDay = 3;
        [SerializeField] private string portalQuestBody = "Masuki pusaran di lokasi kapal selam ~110m\nSesuatu menunggu di Dark Abyss...";
        [SerializeField] private Color portalAccentColor = new Color(0.62f, 0.4f, 1f, 1f);

        [Header("Referensi UI (Opsional - otomatis dibuat jika kosong)")]
        [SerializeField] private GameObject questPanelRoot;
        [SerializeField] private Text questTitleText;
        [SerializeField] private Text questBodyText;
        [SerializeField] private Image questBadgeImage;

        [Header("Warna Status")]
        [SerializeField] private Color frameSlateColor = new Color(0.18f, 0.27f, 0.31f, 1f);
        [SerializeField] private Color panelBgColor = new Color(0.08f, 0.13f, 0.17f, 0.86f);
        [SerializeField] private Color progressAccentColor = new Color(0.95f, 0.85f, 0.42f, 1f);
        [SerializeField] private Color completeAccentColor = new Color(0.36f, 0.93f, 0.88f, 1f);

        private int lastDisplayedCount = -1;
        private int lastDisplayedDay = -1;
        private bool subscribedToInventoryManager;
        private bool subscribedToInventorySystem;
        private bool subscribedToDayManager;

        private void Start()
        {
            SetupUIIfMissing();
            SubscribeEvents();
            RefreshDisplay(true);
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void Update()
        {
            // Fallback bila singleton inventory baru terbentuk setelah Start
            if (!subscribedToInventoryManager && PlayerInventoryManager.Instance != null)
            {
                SubscribeEvents();
                RefreshDisplay(true);
            }
            else if (!subscribedToInventorySystem && InventorySystem.Instance != null)
            {
                SubscribeEvents();
                RefreshDisplay(true);
            }

            if (!subscribedToDayManager && DayManager.Instance != null)
            {
                SubscribeEvents();
                RefreshDisplay(true);
            }
            else if (DayManager.Instance != null && DayManager.Instance.CurrentDay != lastDisplayedDay)
            {
                RefreshDisplay(true);
            }
        }

        /// <summary>
        /// Mengubah target rekomendasi tangkapan secara dinamis (misalnya berbeda per hari).
        /// </summary>
        public void SetRecommendedTarget(int newTarget)
        {
            recommendedCatchCount = Mathf.Max(1, newTarget);
            RefreshDisplay(true);
        }

        /// <summary>
        /// Memperbarui isi panel Quest dari hari aktif dan total tangkapan Bag + Chest saat ini.
        /// </summary>
        public void RefreshDisplay(bool force = false)
        {
            int currentDay = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            int totalCaught = GetCurrentTotalFishCount();
            if (!force && totalCaught == lastDisplayedCount && currentDay == lastDisplayedDay) return;

            lastDisplayedCount = totalCaught;
            lastDisplayedDay = currentDay;

            int target = GetCatchTarget(currentDay);
            bool isTargetMet = totalCaught >= target;

            if (currentDay >= portalDay)
            {
                // Portal langsung aktif tanpa target ikan (Spec US-71a/71b).
                if (questTitleText != null)
                {
                    questTitleText.text = $"{questHeaderTitle} - DAY {currentDay}";
                    questTitleText.color = portalAccentColor;
                }
                if (questBodyText != null)
                {
                    questBodyText.text = portalQuestBody;
                    questBodyText.color = new Color(0.93f, 0.88f, 1f, 1f);
                }
                if (questBadgeImage != null) questBadgeImage.color = portalAccentColor;
                return;
            }

            if (currentDay == 2)
            {
                if (questTitleText != null)
                {
                    questTitleText.text = $"{questHeaderTitle} - DAY 2";
                    questTitleText.color = isTargetMet ? day2AccentColor : Color.white;
                }

                if (questBodyText != null)
                {
                    questBodyText.text = isTargetMet ? day2QuestBody : string.Format(day2ProgressBodyFormat, totalCaught, target);
                    questBodyText.color = isTargetMet
                        ? new Color(1f, 0.95f, 0.84f, 1f)
                        : new Color(0.9f, 0.95f, 0.98f, 1f);
                }

                if (questBadgeImage != null)
                {
                    questBadgeImage.color = isTargetMet ? day2AccentColor : progressAccentColor;
                }
                return;
            }

            if (questTitleText != null)
            {
                questTitleText.text = questHeaderTitle;
                questTitleText.color = isTargetMet ? completeAccentColor : Color.white;
            }

            if (questBodyText != null)
            {
                string template = isTargetMet ? completeBodyFormat : progressBodyFormat;
                questBodyText.text = string.Format(template, totalCaught, target);
                questBodyText.color = isTargetMet
                    ? new Color(0.84f, 1f, 0.96f, 1f)
                    : new Color(0.9f, 0.95f, 0.98f, 1f);
            }

            if (questBadgeImage != null)
            {
                questBadgeImage.color = isTargetMet ? completeAccentColor : progressAccentColor;
            }
        }

        private int GetCatchTarget(int day)
        {
            if (DayManager.Instance != null && DayManager.Instance.TryGetCatchTarget(day, out int target))
            {
                return target;
            }
            return recommendedCatchCount;
        }

        private int GetCurrentTotalFishCount()
        {
            if (PlayerInventoryManager.Instance != null)
            {
                int bagCount = PlayerInventoryManager.Instance.Bag != null ? PlayerInventoryManager.Instance.Bag.TotalCount : 0;
                int chestCount = PlayerInventoryManager.Instance.Chest != null ? PlayerInventoryManager.Instance.Chest.TotalCount : 0;
                return bagCount + chestCount;
            }

            if (InventorySystem.Instance != null && InventorySystem.Instance.Slots != null)
            {
                int count = 0;
                var slots = InventorySystem.Instance.Slots;
                for (int i = 0; i < slots.Count; i++)
                {
                    if (slots[i] != null) count++;
                }
                return count;
            }

            return 0;
        }

        private void SubscribeEvents()
        {
            if (!subscribedToInventoryManager && PlayerInventoryManager.Instance != null)
            {
                if (PlayerInventoryManager.Instance.Bag != null)
                {
                    PlayerInventoryManager.Instance.Bag.OnChanged += HandleInventoryChanged;
                }
                if (PlayerInventoryManager.Instance.Chest != null)
                {
                    PlayerInventoryManager.Instance.Chest.OnChanged += HandleInventoryChanged;
                }
                subscribedToInventoryManager = true;
            }

            if (!subscribedToInventorySystem && InventorySystem.Instance != null)
            {
                InventorySystem.Instance.OnInventoryChanged += HandleInventoryChanged;
                subscribedToInventorySystem = true;
            }

            if (!subscribedToDayManager && DayManager.Instance != null)
            {
                DayManager.Instance.OnDayStarted += HandleDayStarted;
                subscribedToDayManager = true;
            }
        }

        private void UnsubscribeEvents()
        {
            if (subscribedToInventoryManager && PlayerInventoryManager.Instance != null)
            {
                if (PlayerInventoryManager.Instance.Bag != null)
                {
                    PlayerInventoryManager.Instance.Bag.OnChanged -= HandleInventoryChanged;
                }
                if (PlayerInventoryManager.Instance.Chest != null)
                {
                    PlayerInventoryManager.Instance.Chest.OnChanged -= HandleInventoryChanged;
                }
            }
            subscribedToInventoryManager = false;

            if (subscribedToInventorySystem && InventorySystem.Instance != null)
            {
                InventorySystem.Instance.OnInventoryChanged -= HandleInventoryChanged;
            }
            subscribedToInventorySystem = false;

            if (subscribedToDayManager && DayManager.Instance != null)
            {
                DayManager.Instance.OnDayStarted -= HandleDayStarted;
            }
            subscribedToDayManager = false;
        }

        private void HandleDayStarted(int day)
        {
            RefreshDisplay(true);
        }

        private void HandleInventoryChanged()
        {
            RefreshDisplay();
        }

        private void SetupUIIfMissing()
        {
            if (questPanelRoot != null || questBodyText != null) return;

            Canvas canvas = GetComponentInParent<Canvas>() ?? FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                GameObject canvasObj = new GameObject("SeaQuestCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                canvas = canvasObj.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 10;

                CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.matchWidthOrHeight = 0.5f;
            }

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            Sprite whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f);

            // Root panel di pojok kanan atas (sesuai posisi QUEST pada UI LAUT Figma)
            questPanelRoot = new GameObject("QuestHUD_Panel", typeof(RectTransform), typeof(Image));
            questPanelRoot.transform.SetParent(canvas.transform, false);

            RectTransform rootRect = questPanelRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = new Vector2(1f, 1f);
            rootRect.anchorMax = new Vector2(1f, 1f);
            rootRect.pivot = new Vector2(1f, 1f);
            rootRect.anchoredPosition = new Vector2(-28f, -24f);
            rootRect.sizeDelta = new Vector2(360f, 76f);

            Image frameImg = questPanelRoot.GetComponent<Image>();
            frameImg.sprite = whiteSprite;
            frameImg.color = frameSlateColor;
            frameImg.raycastTarget = false;

            // Inner dark backdrop
            GameObject innerObj = new GameObject("InnerBg", typeof(RectTransform), typeof(Image));
            innerObj.transform.SetParent(questPanelRoot.transform, false);
            RectTransform innerRect = innerObj.GetComponent<RectTransform>();
            innerRect.anchorMin = Vector2.zero;
            innerRect.anchorMax = Vector2.one;
            innerRect.offsetMin = new Vector2(3f, 3f);
            innerRect.offsetMax = new Vector2(-3f, -3f);
            Image innerImg = innerObj.GetComponent<Image>();
            innerImg.sprite = whiteSprite;
            innerImg.color = panelBgColor;
            innerImg.raycastTarget = false;

            // Badge ikon "!" di sisi kanan panel (sesuai mockup Figma)
            GameObject badgeFrame = new GameObject("QuestBadgeFrame", typeof(RectTransform), typeof(Image));
            badgeFrame.transform.SetParent(innerObj.transform, false);
            RectTransform badgeFrameRect = badgeFrame.GetComponent<RectTransform>();
            badgeFrameRect.anchorMin = new Vector2(1f, 0.5f);
            badgeFrameRect.anchorMax = new Vector2(1f, 0.5f);
            badgeFrameRect.pivot = new Vector2(1f, 0.5f);
            badgeFrameRect.anchoredPosition = new Vector2(-10f, 0f);
            badgeFrameRect.sizeDelta = new Vector2(40f, 40f);
            Image badgeFrameImg = badgeFrame.GetComponent<Image>();
            badgeFrameImg.sprite = whiteSprite;
            badgeFrameImg.color = frameSlateColor;
            badgeFrameImg.raycastTarget = false;

            GameObject badgeInner = new GameObject("QuestBadgeIcon", typeof(RectTransform), typeof(Image));
            badgeInner.transform.SetParent(badgeFrame.transform, false);
            RectTransform badgeInnerRect = badgeInner.GetComponent<RectTransform>();
            badgeInnerRect.anchorMin = Vector2.zero;
            badgeInnerRect.anchorMax = Vector2.one;
            badgeInnerRect.offsetMin = new Vector2(3f, 3f);
            badgeInnerRect.offsetMax = new Vector2(-3f, -3f);
            questBadgeImage = badgeInner.GetComponent<Image>();
            questBadgeImage.sprite = whiteSprite;
            questBadgeImage.color = progressAccentColor;
            questBadgeImage.raycastTarget = false;

            GameObject bangObj = new GameObject("BadgeSymbol", typeof(RectTransform), typeof(Text));
            bangObj.transform.SetParent(badgeInner.transform, false);
            RectTransform bangRect = bangObj.GetComponent<RectTransform>();
            bangRect.anchorMin = Vector2.zero;
            bangRect.anchorMax = Vector2.one;
            bangRect.offsetMin = Vector2.zero;
            bangRect.offsetMax = Vector2.zero;
            Text bangText = bangObj.GetComponent<Text>();
            bangText.font = uiFont;
            bangText.fontSize = 22;
            bangText.fontStyle = FontStyle.Bold;
            bangText.alignment = TextAnchor.MiddleCenter;
            bangText.color = frameSlateColor;
            bangText.text = "!";
            bangText.raycastTarget = false;

            // Header "QUEST" rata kanan di sebelah kiri ikon
            GameObject titleObj = new GameObject("QuestTitleText", typeof(RectTransform), typeof(Text));
            titleObj.transform.SetParent(innerObj.transform, false);
            RectTransform titleRect = titleObj.GetComponent<RectTransform>();
            titleRect.anchorMin = new Vector2(0f, 1f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.pivot = new Vector2(1f, 1f);
            titleRect.offsetMin = new Vector2(12f, -26f);
            titleRect.offsetMax = new Vector2(-58f, -4f);

            questTitleText = titleObj.GetComponent<Text>();
            questTitleText.font = uiFont;
            questTitleText.fontSize = 15;
            questTitleText.fontStyle = FontStyle.Bold;
            questTitleText.alignment = TextAnchor.MiddleRight;
            questTitleText.color = Color.white;
            questTitleText.text = questHeaderTitle;
            questTitleText.raycastTarget = false;

            // Body teks progres tangkapan rata kanan
            GameObject bodyObj = new GameObject("QuestBodyText", typeof(RectTransform), typeof(Text));
            bodyObj.transform.SetParent(innerObj.transform, false);
            RectTransform bodyRect = bodyObj.GetComponent<RectTransform>();
            bodyRect.anchorMin = new Vector2(0f, 0f);
            bodyRect.anchorMax = new Vector2(1f, 1f);
            bodyRect.offsetMin = new Vector2(12f, 6f);
            bodyRect.offsetMax = new Vector2(-58f, -25f);

            questBodyText = bodyObj.GetComponent<Text>();
            questBodyText.font = uiFont;
            questBodyText.fontSize = 13;
            questBodyText.fontStyle = FontStyle.Normal;
            questBodyText.alignment = TextAnchor.UpperRight;
            questBodyText.color = new Color(0.9f, 0.95f, 0.98f, 1f);
            questBodyText.lineSpacing = 1.15f;
            questBodyText.raycastTarget = false;
        }
    }
}
