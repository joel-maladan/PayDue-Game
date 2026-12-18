using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Panel Recap Penjualan akhir shift (desain Radja): baris per jenis ikan, Tip & Bonus, Denda,
    /// Total bersih (ditegaskan), baris statistik, bar target sewa, tombol LANJUTKAN.
    /// Tata letak memakai satuan mockup (lebar 605) lalu diskala <see cref="LapakUISkin.recapScale"/>;
    /// panel memanjang per baris sampai batas tinggi layar, lewat dari itu baris memadat.
    /// Animasi: baris muncul satu per satu + hitung naik, koin terbang ke Total, bar sewa terisi. Klik = lewati.
    /// </summary>
    public class LapakRecapPanel : MonoBehaviour
    {
        public struct Data
        {
            public ShiftStats stats;
            public int currentDay;
            public int maxDays;
            public int finalMoney;
            public int rentTarget;
        }

        // Ukuran mockup (unit = px mockup 1x)
        private const float PanelWidth = 605f;
        private const float FrameTop = 108f;
        private const float FrameBottom = 218f;
        private const float ContentLeft = 60f;
        private const float ContentRight = 546f;
        private const float TopPad = 34f;
        private const float ExtraRowRatio = 84f / 102f;
        private const float TotalHeight = 112f;
        private const float StatsHeight = 44f;
        private const float RentHeight = 74f;
        private const float BottomPad = 14f;

        private LapakUISkin skin;
        private Data data;
        private Action onContinue;

        private RectTransform panel;
        private CanvasGroup overlayGroup;
        private RectTransform titleRect;
        private CanvasGroup titleGroup;

        private readonly List<RowView> rows = new List<RowView>();
        private RowView totalRow;
        private CanvasGroup statsGroup;
        private CanvasGroup rentGroup;
        private RectTransform rentFill;
        private TextMeshProUGUI rentValue;
        private RectTransform buttonRect;
        private CanvasGroup buttonGroup;
        private readonly List<GameObject> flyingCoins = new List<GameObject>();

        private float panelScale = 1f;
        private bool skipRequested;
        private bool finished;
        private bool continued;

        private static Sprite dashSprite;
        private static Sprite roundSprite;

        private class RowView
        {
            public RectTransform rect;
            public CanvasGroup group;
            public TextMeshProUGUI amountText;
            public RectTransform coinRect;
            public int amount;
            public string sign;
            public bool hasCoinFlight;
        }

        public static LapakRecapPanel Show(Canvas canvas, Data data, Action onContinue)
        {
            GameObject obj = new GameObject("RecapPenjualanOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup), typeof(Button));
            obj.transform.SetParent(canvas.transform, false);
            obj.transform.SetAsLastSibling();
            LapakRecapPanel p = obj.AddComponent<LapakRecapPanel>();
            p.data = data;
            p.onContinue = onContinue;
            p.Build(canvas);
            p.StartCoroutine(p.PlaySequence());
            return p;
        }

        // ─────────────────────────────── Build ───────────────────────────────

        private void Build(Canvas canvas)
        {
            skin = LapakUISkin.Instance;

            RectTransform overlay = GetComponent<RectTransform>();
            overlay.anchorMin = Vector2.zero;
            overlay.anchorMax = Vector2.one;
            overlay.offsetMin = Vector2.zero;
            overlay.offsetMax = Vector2.zero;
            Image dim = GetComponent<Image>();
            dim.color = new Color(0.03f, 0.06f, 0.10f, 0.78f);
            dim.raycastTarget = true;
            overlayGroup = GetComponent<CanvasGroup>();
            overlayGroup.alpha = 0f;

            Button skipBtn = GetComponent<Button>();
            skipBtn.transition = Selectable.Transition.None;
            skipBtn.onClick.AddListener(() => skipRequested = true);

            ShiftStats stats = data.stats ?? new ShiftStats();

            // Baris ikan: pendapatan terbesar dulu
            List<FishSaleRecord> fish = new List<FishSaleRecord>(stats.fishSales);
            fish.Sort((a, b) =>
            {
                int byEarn = b.earnings.CompareTo(a.earnings);
                return byEarn != 0 ? byEarn : b.TotalCount.CompareTo(a.TotalCount);
            });
            int fishRows = Mathf.Max(1, fish.Count);

            // Tinggi panel & pemadatan baris
            float canvasHeight = ((RectTransform)canvas.transform).rect.height;
            float maxPanel = skin.recapMaxScreenFraction * canvasHeight / Mathf.Max(0.05f, skin.recapScale);
            float fixedPart = FrameTop + FrameBottom + TopPad + TotalHeight + StatsHeight + RentHeight + BottomPad;
            float rowH = skin.recapRowHeight;
            float panelH = fixedPart + rowH * (fishRows + 2f * ExtraRowRatio);
            if (panelH > maxPanel)
            {
                rowH = Mathf.Max(skin.recapMinRowHeight, (maxPanel - fixedPart) / (fishRows + 2f * ExtraRowRatio));
                panelH = fixedPart + rowH * (fishRows + 2f * ExtraRowRatio);
            }
            float fit = panelH > maxPanel ? maxPanel / panelH : 1f;
            panelScale = skin.recapScale * fit;

            panel = NewRect("RecapPanel", overlay);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(PanelWidth, panelH);
            panel.localScale = Vector3.one * panelScale;

            Image frame = panel.gameObject.AddComponent<Image>();
            frame.raycastTarget = true; // klik di panel juga melewati animasi
            if (skin.recapFrame != null)
            {
                frame.sprite = skin.recapFrame;
                frame.type = Image.Type.Sliced;
                frame.pixelsPerUnitMultiplier = skin.RecapSourcePerMockup * (100f / Mathf.Max(1f, skin.recapFrame.pixelsPerUnit));
            }
            else
            {
                frame.color = new Color32(209, 212, 219, 255);
            }

            BuildTitle();

            float y = FrameTop + TopPad;
            if (fish.Count == 0)
            {
                rows.Add(BuildEmptyRow(y, rowH));
                y += rowH;
            }
            for (int i = 0; i < fish.Count; i++)
            {
                rows.Add(BuildFishRow(fish[i], y, rowH));
                y += rowH;
            }

            float extraH = rowH * ExtraRowRatio;
            rows.Add(BuildMoneyRow("Tip & Bonus", "Cepat & streak", stats.tipBonusTotal, false, y, extraH));
            y += extraH;
            string dendaSub = $"Kabur {stats.customersExpired}  ·  Salah {stats.customersWrong}";
            rows.Add(BuildMoneyRow("Denda", dendaSub, stats.penaltyTotal, true, y, extraH));
            y += extraH;

            totalRow = BuildTotalRow(stats.NetDayEarnings, y);
            y += TotalHeight;

            BuildStats(stats, y);
            y += StatsHeight;

            BuildRentBar(y);

            BuildButton(panelH);
        }

        private void BuildTitle()
        {
            titleRect = NewRect("Title", panel);
            SetCenter(titleRect, PanelWidth * 0.5f, -6.5f, 560f, 150f);
            titleGroup = titleRect.gameObject.AddComponent<CanvasGroup>();

            TextMeshProUGUI title = AddText(titleRect, "RECAP\nPENJUALAN", skin.ExtraBold, 60f, Color.white, TextAlignmentOptions.Center);
            title.lineSpacing = -22f;
            title.characterSpacing = 2f;
            // Material instance khusus judul: outline tebal + bayangan 3D (underlay)
            Material m = title.fontMaterial;
            title.outlineWidth = 0.28f;
            title.outlineColor = skin.titleOutline;
            m.EnableKeyword(ShaderUtilities.Keyword_Underlay);
            m.SetColor(ShaderUtilities.ID_UnderlayColor, skin.titleOutline);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0.15f);
            m.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.75f);
            m.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.3f);
            m.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0f);
            title.UpdateMeshPadding();
        }

        private RowView BuildFishRow(FishSaleRecord rec, float top, float rowH)
        {
            float k = rowH / skin.recapRowHeight;
            RowView row = NewRow("Row_" + rec.fishId, top, rowH, false);

            RectTransform slot = NewRect("IconSlot", row.rect);
            Vector2 slotSize = new Vector2(108f, 60f) * k;
            SetCenter(slot, 122f, rowH * 0.5f, slotSize.x, slotSize.y);
            Sprite icon = rec.fishData != null ? rec.fishData.icon : null;
            Image img = OrderBubbleUI.FitSpriteInto(slot, icon, slotSize);
            if (icon == null)
            {
                // Ikon belum ada (mis. Ikan Buntal / Kroco Abu): kotak abu sementara
                img.color = skin.lineColor;
                img.rectTransform.sizeDelta = slotSize * 0.6f;
            }

            string name = rec.fishData != null && !string.IsNullOrWhiteSpace(rec.fishData.fishName) ? rec.fishData.fishName : rec.fishId;
            string qty = "x" + rec.TotalCount;
            if (rec.wrongCount > 0)
            {
                qty += $"  <color=#{ColorUtility.ToHtmlStringRGB(skin.amountRed)}>· {rec.wrongCount} salah</color>";
            }
            BuildLabels(row.rect, name, qty, rowH, k);
            BuildAmount(row, rec.earnings, "+", skin.amountGold, rowH, k, false);
            row.hasCoinFlight = rec.earnings > 0;
            return row;
        }

        private RowView BuildEmptyRow(float top, float rowH)
        {
            RowView row = NewRow("Row_Kosong", top, rowH, false);
            RectTransform r = NewRect("Label", row.rect);
            SetTopLeft(r, ContentLeft, 0f, ContentRight - ContentLeft, rowH);
            AddText(r, "Belum ada ikan terjual", skin.Bold, 24f, skin.textMuted, TextAlignmentOptions.Center);
            return row;
        }

        private RowView BuildMoneyRow(string label, string sub, int value, bool isPenalty, float top, float rowH)
        {
            float k = rowH / (skin.recapRowHeight * ExtraRowRatio);
            RowView row = NewRow("Row_" + label, top, rowH, false);

            RectTransform slot = NewRect("IconSlot", row.rect);
            SetCenter(slot, 122f, rowH * 0.5f, 46f * k, 46f * k);
            Image coin = slot.gameObject.AddComponent<Image>();
            coin.sprite = skin.coin;
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            if (isPenalty) coin.color = new Color(1f, 0.55f, 0.52f, 1f);

            BuildLabels(row.rect, label, sub, rowH, k);
            Color amountColor = isPenalty ? (value > 0 ? skin.amountRed : skin.textMuted) : skin.amountGold;
            BuildAmount(row, value, isPenalty ? (value > 0 ? "-" : "") : "+", amountColor, rowH, k, isPenalty);
            row.hasCoinFlight = !isPenalty && value > 0;
            return row;
        }

        private RowView BuildTotalRow(int net, float top)
        {
            RowView row = NewRow("Row_Total", top, TotalHeight, true);

            RectTransform label = NewRect("Total", row.rect);
            SetTopLeft(label, ContentLeft, 20f, 280f, 42f);
            AddText(label, "Total", skin.ExtraBold, 32f, skin.textDark, TextAlignmentOptions.Left);

            RectTransform sub = NewRect("Sub", row.rect);
            SetTopLeft(sub, ContentLeft, 60f, 300f, 28f);
            AddText(sub, "Pendapatan Hari Ini", skin.Regular, 19f, skin.textMuted, TextAlignmentOptions.Left);

            Color c = net >= 0 ? skin.amountGold : skin.amountRed;
            row.coinRect = NewRect("Coin", row.rect);
            SetCenter(row.coinRect, 440f, TotalHeight * 0.5f + 4f, 54f, 54f);
            Image coin = row.coinRect.gameObject.AddComponent<Image>();
            coin.sprite = skin.coin;
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            if (net < 0) coin.color = new Color(1f, 0.55f, 0.52f, 1f);

            RectTransform amt = NewRect("Amount", row.rect);
            SetTopLeft(amt, 474f, 20f, 96f, 56f);
            row.amountText = AddText(amt, "", skin.ExtraBold, 36f, c, TextAlignmentOptions.Left);
            row.amountText.enableAutoSizing = true;
            row.amountText.fontSizeMin = 18f;
            row.amountText.fontSizeMax = 36f;
            row.amount = Mathf.Abs(net);
            row.sign = net >= 0 ? "+" : "-";
            row.amountText.text = row.sign + "0";
            return row;
        }

        private RowView NewRow(string name, float top, float height, bool solidLine)
        {
            RowView row = new RowView();
            row.rect = NewRect(name, panel);
            SetTopLeft(row.rect, 0f, top, PanelWidth, height);
            row.group = row.rect.gameObject.AddComponent<CanvasGroup>();
            row.group.alpha = 0f;

            RectTransform line = NewRect("Separator", row.rect);
            Image li = line.gameObject.AddComponent<Image>();
            li.raycastTarget = false;
            if (solidLine)
            {
                SetTopLeft(line, ContentLeft, -1.5f, ContentRight - ContentLeft, 4f);
                li.color = skin.lineColor;
            }
            else
            {
                SetTopLeft(line, ContentLeft, -1.5f, ContentRight - ContentLeft, 3f);
                li.sprite = GetDashSprite();
                li.type = Image.Type.Tiled;
                li.color = skin.lineColor;
            }
            return row;
        }

        private void BuildLabels(RectTransform row, string title, string sub, float rowH, float k)
        {
            RectTransform t = NewRect("Name", row);
            SetTopLeft(t, 216f, rowH * 0.5f - 34f * k, 200f, 36f * k);
            TextMeshProUGUI tt = AddText(t, title, skin.Bold, 27f * k, skin.textDark, TextAlignmentOptions.BottomLeft);
            tt.enableAutoSizing = true;
            tt.fontSizeMin = 14f;
            tt.fontSizeMax = 27f * k;

            RectTransform s = NewRect("Sub", row);
            SetTopLeft(s, 216f, rowH * 0.5f + 4f * k, 220f, 30f * k);
            TextMeshProUGUI st = AddText(s, sub, skin.Regular, 21f * k, skin.textMuted, TextAlignmentOptions.TopLeft);
            st.enableAutoSizing = true;
            st.fontSizeMin = 12f;
            st.fontSizeMax = 21f * k;
        }

        private void BuildAmount(RowView row, int value, string sign, Color color, float rowH, float k, bool penalty)
        {
            row.coinRect = NewRect("Coin", row.rect);
            SetCenter(row.coinRect, 440f, rowH * 0.5f, 44f * k, 44f * k);
            Image coin = row.coinRect.gameObject.AddComponent<Image>();
            coin.sprite = skin.coin;
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            if (penalty) coin.color = new Color(1f, 0.55f, 0.52f, 1f);

            RectTransform amt = NewRect("Amount", row.rect);
            SetTopLeft(amt, 470f, rowH * 0.5f - 22f * k, 100f, 44f * k);
            row.amountText = AddText(amt, sign + "0", skin.Bold, 28f * k, color, TextAlignmentOptions.Left);
            row.amountText.enableAutoSizing = true;
            row.amountText.fontSizeMin = 14f;
            row.amountText.fontSizeMax = 28f * k;
            row.amount = Mathf.Max(0, value);
            row.sign = sign;
        }

        private void BuildStats(ShiftStats stats, float top)
        {
            RectTransform r = NewRect("Stats", panel);
            SetTopLeft(r, ContentLeft, top + 6f, ContentRight - ContentLeft, StatsHeight - 8f);
            statsGroup = r.gameObject.AddComponent<CanvasGroup>();
            statsGroup.alpha = 0f;
            string line = $"Puas {stats.customersServed}  ·  Salah {stats.customersWrong}  ·  Kabur {stats.customersExpired}  ·  Streak terbaik x{stats.bestStreak}";
            TextMeshProUGUI t = AddText(r, line, skin.Regular, 18f, skin.textMuted, TextAlignmentOptions.Center);
            t.enableAutoSizing = true;
            t.fontSizeMin = 12f;
            t.fontSizeMax = 18f;
        }

        private void BuildRentBar(float top)
        {
            RectTransform root = NewRect("RentBar", panel);
            SetTopLeft(root, ContentLeft, top, ContentRight - ContentLeft, RentHeight);
            rentGroup = root.gameObject.AddComponent<CanvasGroup>();
            rentGroup.alpha = 0f;

            RectTransform label = NewRect("Label", root);
            SetTopLeft(label, 0f, 4f, 240f, 28f);
            AddText(label, "Target sewa", skin.Bold, 19f, skin.textDark, TextAlignmentOptions.Left);

            RectTransform value = NewRect("Value", root);
            SetTopLeft(value, 200f, 4f, ContentRight - ContentLeft - 200f, 28f);
            rentValue = AddText(value, "", skin.Bold, 19f, skin.textDark, TextAlignmentOptions.Right);

            RectTransform track = NewRect("Track", root);
            SetTopLeft(track, 0f, 38f, ContentRight - ContentLeft, 24f);
            Image ti = track.gameObject.AddComponent<Image>();
            ti.sprite = GetRoundSprite();
            ti.type = Image.Type.Sliced;
            ti.color = skin.rentTrack;
            ti.raycastTarget = false;

            rentFill = NewRect("Fill", track);
            rentFill.anchorMin = Vector2.zero;
            rentFill.anchorMax = new Vector2(RentRatio(data.stats != null ? data.stats.startMoney : 0), 1f);
            rentFill.pivot = new Vector2(0f, 0.5f);
            rentFill.offsetMin = Vector2.zero;
            rentFill.offsetMax = Vector2.zero;
            Image fi = rentFill.gameObject.AddComponent<Image>();
            fi.sprite = GetRoundSprite();
            fi.type = Image.Type.Sliced;
            fi.color = skin.rentFill;
            fi.raycastTarget = false;

            SetRentValue(data.stats != null ? data.stats.startMoney : 0);
        }

        private void BuildButton(float panelH)
        {
            Vector2 size = skin.buttonBlank != null
                ? skin.buttonBlank.rect.size / Mathf.Max(0.01f, skin.RecapSourcePerMockup)
                : new Vector2(299f, 113f);

            buttonRect = NewRect("LanjutkanButton", panel);
            SetCenter(buttonRect, PanelWidth * 0.5f, panelH - 126f, size.x, size.y);
            buttonGroup = buttonRect.gameObject.AddComponent<CanvasGroup>();
            buttonGroup.alpha = 0f;
            buttonGroup.interactable = false;
            buttonGroup.blocksRaycasts = false;

            Image img = buttonRect.gameObject.AddComponent<Image>();
            img.sprite = skin.buttonBlank;
            if (skin.buttonBlank == null) img.color = skin.rentFill;

            Button btn = buttonRect.gameObject.AddComponent<Button>();
            ColorBlock cb = btn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.08f, 1.08f, 1.08f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            btn.colors = cb;
            btn.onClick.AddListener(HandleContinue);

            RectTransform label = NewRect("Label", buttonRect);
            label.anchorMin = Vector2.zero;
            label.anchorMax = Vector2.one;
            label.offsetMin = new Vector2(10f, 6f);
            label.offsetMax = new Vector2(-10f, -2f);
            TextMeshProUGUI t = AddText(label, "LANJUTKAN", skin.ExtraBold, 30f, Color.white, TextAlignmentOptions.Center);
            t.characterSpacing = 3f;
            t.outlineWidth = 0.3f;
            t.outlineColor = skin.buttonTextOutline;
        }

        // ─────────────────────────────── Animasi ───────────────────────────────

        private IEnumerator PlaySequence()
        {
            // 1. Redup + panel pop
            float t = 0f;
            const float popDur = 0.3f;
            while (t < popDur && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / popDur);
                overlayGroup.alpha = Mathf.Clamp01(k * 1.6f);
                panel.localScale = Vector3.one * panelScale * Mathf.Lerp(0.6f, 1f, LapakStyle.EaseOutBack(k, 1.6f));
                yield return null;
            }
            overlayGroup.alpha = 1f;
            panel.localScale = Vector3.one * panelScale;

            // 2. Judul jatuh masuk
            yield return Slide(titleRect, titleGroup, new Vector2(0f, 50f), 0.22f);

            // 3. Baris satu per satu + hitung naik
            for (int i = 0; i < rows.Count && !skipRequested; i++)
            {
                RowView row = rows[i];
                StartCoroutine(Slide(row.rect, row.group, new Vector2(-28f, 0f), 0.18f));
                StartCoroutine(CountUp(row, 0.32f));
                if (row.amount > 0) LapakAudio.Play(LapakSfx.CoinTick, 0.5f, 1f + 0.06f * i);
                yield return WaitUnscaled(0.13f);
            }

            // 4. Total: koin terbang dari tiap baris
            if (!skipRequested)
            {
                StartCoroutine(Slide(totalRow.rect, totalRow.group, new Vector2(-28f, 0f), 0.18f));
                yield return WaitUnscaled(0.12f);
                int flights = 0;
                for (int i = 0; i < rows.Count && !skipRequested; i++)
                {
                    if (!rows[i].hasCoinFlight || rows[i].coinRect == null) continue;
                    StartCoroutine(FlyCoin(rows[i].coinRect, totalRow.coinRect, flights));
                    flights++;
                    yield return WaitUnscaled(0.06f);
                }
                yield return CountUp(totalRow, 0.5f);
            }

            // 5. Statistik + bar sewa
            if (!skipRequested)
            {
                yield return Fade(statsGroup, 0.15f);
                yield return Fade(rentGroup, 0.12f);
                yield return RentCountUp(0.65f);
            }

            // 6. Tombol
            if (!skipRequested)
            {
                buttonGroup.blocksRaycasts = true;
                buttonGroup.interactable = true;
                float b = 0f;
                const float bDur = 0.22f;
                while (b < bDur && !skipRequested)
                {
                    b += Time.unscaledDeltaTime;
                    float k = Mathf.Clamp01(b / bDur);
                    buttonGroup.alpha = k;
                    buttonRect.localScale = Vector3.one * LapakStyle.EaseOutBack(k, 2f);
                    yield return null;
                }
            }

            ApplyFinalState();
        }

        private void Update()
        {
            if (skipRequested && !finished)
            {
                ApplyFinalState();
            }
        }

        private void ApplyFinalState()
        {
            if (finished) return;
            finished = true;
            StopAllCoroutines();

            overlayGroup.alpha = 1f;
            panel.localScale = Vector3.one * panelScale;
            ResetSlide(titleRect, titleGroup);
            for (int i = 0; i < rows.Count; i++) FinishRow(rows[i]);
            FinishRow(totalRow);

            for (int i = 0; i < flyingCoins.Count; i++)
            {
                if (flyingCoins[i] != null) Destroy(flyingCoins[i]);
            }
            flyingCoins.Clear();
            if (totalRow.coinRect != null) totalRow.coinRect.localScale = Vector3.one;

            statsGroup.alpha = 1f;
            rentGroup.alpha = 1f;
            rentFill.anchorMax = new Vector2(RentRatio(data.finalMoney), 1f);
            SetRentValue(data.finalMoney);

            buttonGroup.alpha = 1f;
            buttonGroup.interactable = true;
            buttonGroup.blocksRaycasts = true;
            buttonRect.localScale = Vector3.one;
        }

        private void FinishRow(RowView row)
        {
            if (row == null) return;
            ResetSlide(row.rect, row.group);
            if (row.amountText != null) row.amountText.text = row.sign + row.amount.ToString("N0");
        }

        private readonly Dictionary<RectTransform, Vector2> slideHome = new Dictionary<RectTransform, Vector2>();

        private IEnumerator Slide(RectTransform r, CanvasGroup g, Vector2 fromOffset, float duration)
        {
            if (!slideHome.ContainsKey(r)) slideHome[r] = r.anchoredPosition;
            Vector2 home = slideHome[r];
            float t = 0f;
            while (t < duration && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                float k = LapakStyle.EaseOutCubic(t / duration);
                r.anchoredPosition = home + fromOffset * (1f - k);
                g.alpha = k;
                yield return null;
            }
            r.anchoredPosition = home;
            g.alpha = 1f;
        }

        private void ResetSlide(RectTransform r, CanvasGroup g)
        {
            if (r != null && slideHome.TryGetValue(r, out Vector2 home)) r.anchoredPosition = home;
            if (g != null) g.alpha = 1f;
        }

        private IEnumerator Fade(CanvasGroup g, float duration)
        {
            float t = 0f;
            while (t < duration && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                g.alpha = Mathf.Clamp01(t / duration);
                yield return null;
            }
            g.alpha = 1f;
        }

        private IEnumerator CountUp(RowView row, float duration)
        {
            if (row.amountText == null) yield break;
            float t = 0f;
            while (t < duration && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                int shown = Mathf.RoundToInt(row.amount * LapakStyle.EaseOutCubic(t / duration));
                row.amountText.text = row.sign + shown.ToString("N0");
                yield return null;
            }
            row.amountText.text = row.sign + row.amount.ToString("N0");
        }

        private IEnumerator RentCountUp(float duration)
        {
            int start = data.stats != null ? data.stats.startMoney : 0;
            float t = 0f;
            while (t < duration && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                int money = Mathf.RoundToInt(Mathf.Lerp(start, data.finalMoney, LapakStyle.EaseOutCubic(t / duration)));
                rentFill.anchorMax = new Vector2(RentRatio(money), 1f);
                SetRentValue(money);
                yield return null;
            }
            rentFill.anchorMax = new Vector2(RentRatio(data.finalMoney), 1f);
            SetRentValue(data.finalMoney);
        }

        private IEnumerator FlyCoin(RectTransform from, RectTransform to, int index)
        {
            RectTransform coin = NewRect("FlyingCoin", panel);
            Image img = coin.gameObject.AddComponent<Image>();
            img.sprite = skin.coin;
            img.preserveAspect = true;
            img.raycastTarget = false;
            coin.sizeDelta = new Vector2(34f, 34f);
            flyingCoins.Add(coin.gameObject);

            Vector2 start = PanelLocal(from);
            Vector2 end = PanelLocal(to);
            Vector2 ctrl = Vector2.Lerp(start, end, 0.5f) + new Vector2(90f, 0f);
            float dur = 0.34f;
            float t = 0f;
            while (t < dur)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / dur);
                float e = k * k;
                coin.localPosition = Vector2.Lerp(Vector2.Lerp(start, ctrl, e), Vector2.Lerp(ctrl, end, e), e);
                float spin = Mathf.Max(0.25f, Mathf.Abs(Mathf.Cos(t * 16f)));
                coin.localScale = new Vector3(spin, 1f, 1f);
                yield return null;
            }

            flyingCoins.Remove(coin.gameObject);
            Destroy(coin.gameObject);
            LapakAudio.Play(LapakSfx.CoinTick, 0.55f, 1.1f + 0.08f * index);
            StartCoroutine(Punch(to));
        }

        private IEnumerator Punch(RectTransform r)
        {
            float t = 0f;
            const float dur = 0.14f;
            while (t < dur && r != null)
            {
                t += Time.unscaledDeltaTime;
                float s = 1f + 0.22f * Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                r.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            if (r != null) r.localScale = Vector3.one;
        }

        private IEnumerator WaitUnscaled(float seconds)
        {
            float t = 0f;
            while (t < seconds && !skipRequested)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        private void HandleContinue()
        {
            if (continued) return;
            continued = true;
            onContinue?.Invoke();
        }

        // ─────────────────────────────── Util ───────────────────────────────

        private float RentRatio(int money)
        {
            return data.rentTarget > 0 ? Mathf.Clamp01((float)money / data.rentTarget) : 1f;
        }

        private void SetRentValue(int money)
        {
            if (rentValue != null) rentValue.text = $"{money:N0} / {data.rentTarget:N0}";
        }

        private Vector2 PanelLocal(RectTransform r)
        {
            return panel.InverseTransformPoint(r.TransformPoint(r.rect.center));
        }

        private static RectTransform NewRect(string name, Transform parent)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return obj.GetComponent<RectTransform>();
        }

        /// <summary>Posisi dalam satuan mockup: (x, y) dari kiri-atas induk, y ke bawah.</summary>
        private static void SetTopLeft(RectTransform r, float x, float y, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
        }

        private static void SetCenter(RectTransform r, float cx, float cy, float w, float h)
        {
            r.anchorMin = r.anchorMax = new Vector2(0f, 1f);
            r.pivot = new Vector2(0.5f, 0.5f);
            r.anchoredPosition = new Vector2(cx, -cy);
            r.sizeDelta = new Vector2(w, h);
        }

        private static TextMeshProUGUI AddText(RectTransform r, string text, TMP_FontAsset font, float size, Color color, TextAlignmentOptions align)
        {
            TextMeshProUGUI t = r.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            t.text = text;
            return t;
        }

        private static Sprite GetDashSprite()
        {
            if (dashSprite != null) return dashSprite;
            // 14 px per pola: 8 garis + 6 celah (mengikuti garis putus-putus mockup)
            const int w = 14, h = 3;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            Color32[] px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = x < 8 ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            tex.SetPixels32(px);
            tex.Apply();
            dashSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            return dashSprite;
        }

        private static Sprite GetRoundSprite()
        {
            if (roundSprite != null) return roundSprite;
            const int size = 24;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            Color32[] px = new Color32[size * size];
            float r = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - r, dy = y + 0.5f - r;
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            roundSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(11, 11, 11, 11));
            return roundSprite;
        }
    }
}
