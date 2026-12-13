using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Mengelola penutupan shift di scene Lapak saat semua ikan habis terjual (OnShiftFinished):
    /// menampilkan Panel Ringkasan Tutup Toko dengan animasi bar progres sewa dan tombol Lanjut manual.
    /// </summary>
    public class LapakShiftFlow : MonoBehaviour
    {
        [Header("Konfigurasi Transisi")]
        [SerializeField] private string outsideShopSceneName = "OutsideShop";
        [Tooltip("Jeda singkat (detik) setelah pelanggan terakhir keluar sebelum panel ringkasan muncul")]
        [SerializeField, Min(0f)] private float summaryShowDelay = 0.55f;

        private bool isSummaryShown;
        private bool isLoadingNextScene;
        private GameObject summaryRootObj;

        private void Start()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnShiftFinished += HandleShiftFinished;
            }
        }

        private void OnDestroy()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnShiftFinished -= HandleShiftFinished;
            }
        }

        private void HandleShiftFinished()
        {
            if (isSummaryShown) return;
            isSummaryShown = true;
            StartCoroutine(ShowSummaryAfterDelayRoutine());
        }

        private IEnumerator ShowSummaryAfterDelayRoutine()
        {
            if (summaryShowDelay > 0f)
            {
                yield return new WaitForSeconds(summaryShowDelay);
            }

            ShowEndOfShiftSummaryPanel();
        }

        private void ShowEndOfShiftSummaryPanel()
        {
            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null)
            {
                ProceedToOutsideShop();
                return;
            }

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            ShiftStats stats = CustomerManager.Instance != null ? CustomerManager.Instance.Stats : new ShiftStats();
            int currentDay = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            int maxDays = DayManager.Instance != null ? DayManager.Instance.MaxDays : 3;
            int finalMoney = MoneyManager.Instance != null ? MoneyManager.Instance.CurrentMoney : stats.startMoney + stats.NetDayEarnings;
            int rentTarget = MoneyManager.Instance != null ? MoneyManager.Instance.RentTarget : 500;

            // Dimmed modal backdrop
            summaryRootObj = new GameObject("EndOfShiftSummaryOverlay", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(CanvasGroup));
            summaryRootObj.transform.SetParent(canvas.transform, false);
            summaryRootObj.transform.SetAsLastSibling();

            RectTransform overlayRect = summaryRootObj.GetComponent<RectTransform>();
            overlayRect.anchorMin = Vector2.zero;
            overlayRect.anchorMax = Vector2.one;
            overlayRect.offsetMin = Vector2.zero;
            overlayRect.offsetMax = Vector2.zero;

            UnityEngine.UI.Image overlayImg = summaryRootObj.GetComponent<UnityEngine.UI.Image>();
            overlayImg.color = new Color(0.03f, 0.06f, 0.10f, 0.78f);
            overlayImg.raycastTarget = true;

            // Kartu ringkasan utama
            GameObject cardObj = new GameObject("SummaryCard", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Outline));
            cardObj.transform.SetParent(overlayRect, false);
            RectTransform cardRect = cardObj.GetComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.pivot = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(740f, 620f);

            UnityEngine.UI.Image cardBg = cardObj.GetComponent<UnityEngine.UI.Image>();
            cardBg.color = LapakStyle.CounterFrame;

            UnityEngine.UI.Outline cardOutline = cardObj.GetComponent<UnityEngine.UI.Outline>();
            cardOutline.effectColor = LapakStyle.GoldAccent;
            cardOutline.effectDistance = new Vector2(3f, -3f);

            // Header Banner
            GameObject bannerObj = new GameObject("HeaderBanner", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            bannerObj.transform.SetParent(cardRect, false);
            RectTransform bannerRect = bannerObj.GetComponent<RectTransform>();
            bannerRect.anchorMin = new Vector2(0f, 0.80f);
            bannerRect.anchorMax = new Vector2(1f, 1f);
            bannerRect.offsetMin = Vector2.zero;
            bannerRect.offsetMax = Vector2.zero;
            bannerObj.GetComponent<UnityEngine.UI.Image>().color = LapakStyle.HudPill;

            CreateText(bannerRect, "Title", "HABIS TERJUAL!", uiFont, 40, FontStyle.Bold, LapakStyle.GoldAccent, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.34f), new Vector2(1f, 0.96f));
            CreateText(bannerRect, "Subtitle", $"Shift Lapak Hari {currentDay} / {maxDays} Selesai", uiFont, 20, FontStyle.Bold, LapakStyle.TextSecondary, TextAnchor.MiddleCenter,
                new Vector2(0f, 0.06f), new Vector2(1f, 0.38f));

            // Baris statistik pelanggan
            string custSummary = $"Puas: {stats.customersServed}   ·   Salah: {stats.customersWrong}   ·   Kabur: {stats.customersExpired}   ·   Best Streak: x{stats.bestStreak}";
            CreateText(cardRect, "CustomerSummary", custSummary, uiFont, 19, FontStyle.Bold, LapakStyle.TextSecondary, TextAnchor.MiddleCenter,
                new Vector2(0.05f, 0.71f), new Vector2(0.95f, 0.78f));

            // Rincian Keuangan
            CreateStatRow(cardRect, uiFont, "Penjualan Ikan", $"+Rp{stats.fishSalesTotal:N0}", LapakStyle.TextPrimary, 0.62f, 0.69f);
            CreateStatRow(cardRect, uiFont, "Bonus Tip & Streak", $"+Rp{stats.tipBonusTotal:N0}", LapakStyle.GoldAccent, 0.54f, 0.61f);
            CreateStatRow(cardRect, uiFont, "Denda Pelanggan Kabur",
                stats.penaltyTotal > 0 ? $"-Rp{stats.penaltyTotal:N0}" : "Rp0",
                stats.penaltyTotal > 0 ? LapakStyle.DangerRed : LapakStyle.TextSecondary, 0.46f, 0.53f);

            // Garis pemisah
            GameObject divider = new GameObject("Divider", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            divider.transform.SetParent(cardRect, false);
            RectTransform divRect = divider.GetComponent<RectTransform>();
            divRect.anchorMin = new Vector2(0.08f, 0.44f);
            divRect.anchorMax = new Vector2(0.92f, 0.444f);
            divRect.offsetMin = Vector2.zero;
            divRect.offsetMax = Vector2.zero;
            divider.GetComponent<UnityEngine.UI.Image>().color = new Color(0.45f, 0.65f, 0.80f, 0.35f);

            int net = stats.NetDayEarnings;
            string netSign = net >= 0 ? "+" : "-";
            CreateStatRow(cardRect, uiFont, "Total Bersih Hari Ini", $"{netSign}Rp{Mathf.Abs(net):N0}",
                net >= 0 ? LapakStyle.SuccessMint : LapakStyle.DangerRed, 0.35f, 0.43f, 26);

            // Bar Progres Sewa (beranimasi naik dari startMoney ke finalMoney)
            CreateText(cardRect, "RentSectionTitle", "PROGRES TARGET SEWA", uiFont, 16, FontStyle.Bold, LapakStyle.TextSecondary, TextAnchor.MiddleLeft,
                new Vector2(0.08f, 0.27f), new Vector2(0.92f, 0.32f));

            GameObject trackObj = new GameObject("SummaryRentTrack", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            trackObj.transform.SetParent(cardRect, false);
            RectTransform trackRect = trackObj.GetComponent<RectTransform>();
            trackRect.anchorMin = new Vector2(0.08f, 0.19f);
            trackRect.anchorMax = new Vector2(0.92f, 0.265f);
            trackRect.offsetMin = Vector2.zero;
            trackRect.offsetMax = Vector2.zero;
            trackObj.GetComponent<UnityEngine.UI.Image>().color = new Color(0.05f, 0.09f, 0.14f, 1f);

            GameObject fillObj = new GameObject("SummaryRentFill", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            fillObj.transform.SetParent(trackRect, false);
            RectTransform fillRect = fillObj.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(rentTarget > 0 ? Mathf.Clamp01((float)stats.startMoney / rentTarget) : 1f, 1f);
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fillObj.GetComponent<UnityEngine.UI.Image>().color = LapakStyle.ActionGreen;

            UnityEngine.UI.Text rentValueText = CreateText(trackRect, "SummaryRentText",
                $"Rp{stats.startMoney:N0} / Rp{rentTarget:N0}", uiFont, 22, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one);

            // Tombol Lanjut manual
            GameObject btnObj = new GameObject("ContinueButton", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
            btnObj.transform.SetParent(cardRect, false);
            RectTransform btnRect = btnObj.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.18f, 0.045f);
            btnRect.anchorMax = new Vector2(0.82f, 0.145f);
            btnRect.offsetMin = Vector2.zero;
            btnRect.offsetMax = Vector2.zero;
            btnObj.GetComponent<UnityEngine.UI.Image>().color = LapakStyle.ActionGreen;

            UnityEngine.UI.Button continueBtn = btnObj.GetComponent<UnityEngine.UI.Button>();
            UnityEngine.UI.ColorBlock cb = continueBtn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            cb.pressedColor = new Color(0.86f, 0.86f, 0.86f, 1f);
            continueBtn.colors = cb;
            continueBtn.onClick.AddListener(ProceedToOutsideShop);

            string btnCaption = currentDay < maxDays ? "LANJUT HARI BERIKUTNYA" : "KEMBALI KE LUAR TOKO";
            CreateText(btnRect, "ButtonLabel", btnCaption, uiFont, 24, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleCenter,
                Vector2.zero, Vector2.one);

            StartCoroutine(AnimateSummaryCardAndRentBar(cardRect, summaryRootObj.GetComponent<CanvasGroup>(), fillRect, rentValueText, stats.startMoney, finalMoney, rentTarget));
        }

        private IEnumerator AnimateSummaryCardAndRentBar(
            RectTransform cardRect,
            CanvasGroup overlayGroup,
            RectTransform fillRect,
            UnityEngine.UI.Text rentText,
            int startMoney,
            int endMoney,
            int rentTarget)
        {
            // Pop-in kartu ala Balatro
            float popDuration = 0.28f;
            float elapsed = 0f;
            while (elapsed < popDuration && cardRect != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / popDuration);
                if (overlayGroup != null) overlayGroup.alpha = t;
                float s = LapakStyle.EaseOutBack(t, 1.5f);
                cardRect.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            if (overlayGroup != null) overlayGroup.alpha = 1f;
            if (cardRect != null) cardRect.localScale = Vector3.one;

            // Animasi count-up bar sewa
            float barDuration = 0.65f;
            elapsed = 0f;
            while (elapsed < barDuration && fillRect != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = LapakStyle.EaseOutCubic(elapsed / barDuration);
                int displayedMoney = Mathf.RoundToInt(Mathf.Lerp(startMoney, endMoney, t));
                float ratio = rentTarget > 0 ? Mathf.Clamp01((float)displayedMoney / rentTarget) : 1f;

                Vector2 aMax = fillRect.anchorMax;
                aMax.x = ratio;
                fillRect.anchorMax = aMax;

                if (rentText != null)
                {
                    rentText.text = $"Rp{displayedMoney:N0} / Rp{rentTarget:N0}";
                }
                yield return null;
            }

            if (fillRect != null)
            {
                Vector2 aMax = fillRect.anchorMax;
                aMax.x = rentTarget > 0 ? Mathf.Clamp01((float)endMoney / rentTarget) : 1f;
                fillRect.anchorMax = aMax;
            }

            if (rentText != null)
            {
                rentText.text = $"Rp{endMoney:N0} / Rp{rentTarget:N0}";
            }
        }

        public void ProceedToOutsideShop()
        {
            if (isLoadingNextScene) return;
            isLoadingNextScene = true;

            if (DayManager.Instance != null && DayManager.Instance.CurrentDay < DayManager.Instance.MaxDays)
            {
                DayManager.Instance.StartNextDay();
            }

            if (!string.IsNullOrWhiteSpace(outsideShopSceneName))
            {
                SceneManager.LoadScene(outsideShopSceneName);
            }
        }

        private static void CreateStatRow(
            RectTransform parent,
            Font font,
            string leftLabel,
            string rightValue,
            Color valueColor,
            float yMin,
            float yMax,
            int fontSize = 22)
        {
            CreateText(parent, $"Label_{leftLabel}", leftLabel, font, fontSize, FontStyle.Bold, LapakStyle.TextPrimary, TextAnchor.MiddleLeft,
                new Vector2(0.08f, yMin), new Vector2(0.62f, yMax));
            CreateText(parent, $"Value_{leftLabel}", rightValue, font, fontSize, FontStyle.Bold, valueColor, TextAnchor.MiddleRight,
                new Vector2(0.62f, yMin), new Vector2(0.92f, yMax));
        }

        private static UnityEngine.UI.Text CreateText(
            RectTransform parent,
            string name,
            string content,
            Font font,
            int fontSize,
            FontStyle style,
            Color color,
            TextAnchor alignment,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform), typeof(UnityEngine.UI.Text));
            obj.transform.SetParent(parent, false);
            RectTransform rect = obj.GetComponent<RectTransform>();
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            UnityEngine.UI.Text txt = obj.GetComponent<UnityEngine.UI.Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.color = color;
            txt.alignment = alignment;
            txt.text = content;
            txt.raycastTarget = false;
            return txt;
        }
    }
}
