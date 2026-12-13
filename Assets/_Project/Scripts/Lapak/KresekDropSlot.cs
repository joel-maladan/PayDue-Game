using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace PayDue
{
    /// <summary>
    /// Stasiun Kresek multi-slot (maksimal 3 ikan) yang menerima drop dari DraggableFishIcon.
    /// Mendukung highlight glow saat ikan diseret di atas area kresek dan klik slot untuk mengembalikan ikan ke akuarium.
    /// </summary>
    public class KresekDropSlot : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        public struct PackedFishEntry
        {
            public string fishId;
            public string displayName;
            public Sprite sprite;
        }

        [Header("Komponen Visual Legacy (Opsional)")]
        [SerializeField] private UnityEngine.UI.Image fishIconImage;
        [SerializeField] private UnityEngine.UI.Text slotLabelText;
        [SerializeField] private string emptyLabel = "Seret 1–3 ikan ke sini";

        [Header("Kapasitas Multi-Slot")]
        [SerializeField, Range(1, 3)] private int maxCapacity = 3;

        private UnityEngine.UI.Image backgroundImage;
        private UnityEngine.UI.Outline highlightOutline;
        private UnityEngine.UI.Text statusText;

        private readonly List<UnityEngine.UI.Image> slotBgImages = new List<UnityEngine.UI.Image>();
        private readonly List<UnityEngine.UI.Image> slotFishImages = new List<UnityEngine.UI.Image>();
        private readonly List<UnityEngine.UI.Text> slotNameTexts = new List<UnityEngine.UI.Text>();
        private readonly List<PackedFishEntry> packedEntries = new List<PackedFishEntry>();

        private bool isGlobalDragActive;
        private bool isPointerOver;
        private float glowTimer;

        public int MaxCapacity => maxCapacity;
        public int CurrentCount => packedEntries.Count;
        public bool IsFull => packedEntries.Count >= maxCapacity;
        public IReadOnlyList<PackedFishEntry> PackedEntries => packedEntries;
        public RectTransform RectTransform => transform as RectTransform;

        public event Action<DraggableFishIcon> OnFishDropped;
        public event Action<int> OnSlotReturnRequested;

        private void Awake()
        {
            backgroundImage = GetComponent<UnityEngine.UI.Image>();
            highlightOutline = GetComponent<UnityEngine.UI.Outline>();
        }

        private void Update()
        {
            if (backgroundImage == null) return;

            if (isPointerOver && isGlobalDragActive && !IsFull)
            {
                glowTimer += Time.unscaledDeltaTime * 8f;
                float pulse = (Mathf.Sin(glowTimer) + 1f) * 0.5f;
                backgroundImage.color = Color.Lerp(LapakStyle.KresekHover, LapakStyle.ActionGreen, pulse * 0.35f);
                if (highlightOutline != null)
                {
                    highlightOutline.effectColor = Color.Lerp(LapakStyle.SuccessMint, Color.white, pulse * 0.4f);
                }
            }
            else if (isGlobalDragActive && !IsFull)
            {
                glowTimer += Time.unscaledDeltaTime * 4f;
                float pulse = (Mathf.Sin(glowTimer) + 1f) * 0.5f;
                backgroundImage.color = Color.Lerp(LapakStyle.KresekIdle, LapakStyle.KresekHover, pulse * 0.4f);
                if (highlightOutline != null)
                {
                    highlightOutline.effectColor = new Color(0.32f, 0.85f, 0.65f, 0.65f);
                }
            }
            else
            {
                backgroundImage.color = LapakStyle.KresekIdle;
                if (highlightOutline != null)
                {
                    highlightOutline.effectColor = new Color(0.30f, 0.50f, 0.66f, 0.45f);
                }
            }
        }

        /// <summary>
        /// Membangun 3 slot visual interaktif di dalam panel Kresek secara dinamis.
        /// </summary>
        public void InitializeMultiSlotVisuals(
            UnityEngine.UI.Image bg,
            UnityEngine.UI.Outline outline,
            UnityEngine.UI.Text hintText,
            Transform slotsRowContainer,
            Font uiFont)
        {
            backgroundImage = bg;
            highlightOutline = outline;
            statusText = hintText;

            slotBgImages.Clear();
            slotFishImages.Clear();
            slotNameTexts.Clear();

            for (int i = 0; i < maxCapacity; i++)
            {
                int slotIndex = i;

                GameObject slotObj = new GameObject($"KresekFishSlot_{i + 1}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
                slotObj.transform.SetParent(slotsRowContainer, false);

                UnityEngine.UI.LayoutElement le = slotObj.AddComponent<UnityEngine.UI.LayoutElement>();
                le.flexibleWidth = 1f;
                le.flexibleHeight = 1f;

                UnityEngine.UI.Image slotBg = slotObj.GetComponent<UnityEngine.UI.Image>();
                slotBg.color = LapakStyle.KresekSlotEmpty;
                slotBg.raycastTarget = true;

                UnityEngine.UI.Outline slotOutline = slotObj.AddComponent<UnityEngine.UI.Outline>();
                slotOutline.effectColor = new Color(0.36f, 0.56f, 0.72f, 0.35f);
                slotOutline.effectDistance = new Vector2(2f, -2f);

                UnityEngine.UI.Button btn = slotObj.GetComponent<UnityEngine.UI.Button>();
                btn.transition = UnityEngine.UI.Selectable.Transition.ColorTint;
                UnityEngine.UI.ColorBlock colors = btn.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = new Color(1.12f, 0.92f, 0.92f, 1f);
                colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
                btn.colors = colors;
                btn.onClick.AddListener(() => HandleSlotClicked(slotIndex));

                // Ikon ikan
                GameObject iconObj = new GameObject("FishIcon", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                iconObj.transform.SetParent(slotObj.transform, false);
                RectTransform iconRect = iconObj.GetComponent<RectTransform>();
                iconRect.anchorMin = new Vector2(0.10f, 0.28f);
                iconRect.anchorMax = new Vector2(0.90f, 0.92f);
                iconRect.offsetMin = Vector2.zero;
                iconRect.offsetMax = Vector2.zero;

                UnityEngine.UI.Image fishImg = iconObj.GetComponent<UnityEngine.UI.Image>();
                fishImg.preserveAspect = true;
                fishImg.enabled = false;
                fishImg.raycastTarget = false;

                // Label nama singkat / nomor slot
                GameObject nameObj = new GameObject("SlotCaption", typeof(RectTransform), typeof(UnityEngine.UI.Text));
                nameObj.transform.SetParent(slotObj.transform, false);
                RectTransform nameRect = nameObj.GetComponent<RectTransform>();
                nameRect.anchorMin = new Vector2(0.04f, 0.02f);
                nameRect.anchorMax = new Vector2(0.96f, 0.28f);
                nameRect.offsetMin = Vector2.zero;
                nameRect.offsetMax = Vector2.zero;

                UnityEngine.UI.Text nameTxt = nameObj.GetComponent<UnityEngine.UI.Text>();
                nameTxt.font = uiFont;
                nameTxt.fontSize = 14;
                nameTxt.fontStyle = FontStyle.Bold;
                nameTxt.alignment = TextAnchor.MiddleCenter;
                nameTxt.color = LapakStyle.TextSecondary;
                nameTxt.text = $"#{i + 1}";
                nameTxt.raycastTarget = false;

                slotBgImages.Add(slotBg);
                slotFishImages.Add(fishImg);
                slotNameTexts.Add(nameTxt);
            }

            RefreshVisuals();
        }

        public void SetDragHighlightActive(bool dragging)
        {
            isGlobalDragActive = dragging;
            if (!dragging)
            {
                isPointerOver = false;
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isPointerOver = false;
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (eventData.pointerDrag == null) return;

            DraggableFishIcon draggedIcon = eventData.pointerDrag.GetComponent<DraggableFishIcon>();
            if (draggedIcon == null || string.IsNullOrEmpty(draggedIcon.FishId)) return;

            if (IsFull) return;

            draggedIcon.MarkDropped();
            OnFishDropped?.Invoke(draggedIcon);
        }

        public void SetPackedFish(IReadOnlyList<PackedFishEntry> entries)
        {
            packedEntries.Clear();
            if (entries != null)
            {
                int limit = Mathf.Min(entries.Count, maxCapacity);
                for (int i = 0; i < limit; i++)
                {
                    packedEntries.Add(entries[i]);
                }
            }
            RefreshVisuals();
        }

        public void SetFish(string displayName, Sprite sprite)
        {
            packedEntries.Clear();
            packedEntries.Add(new PackedFishEntry
            {
                fishId = displayName,
                displayName = displayName,
                sprite = sprite
            });
            RefreshVisuals();
        }

        public void ClearVisual()
        {
            packedEntries.Clear();
            RefreshVisuals();
        }

        private void HandleSlotClicked(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= packedEntries.Count) return;
            OnSlotReturnRequested?.Invoke(slotIndex);
        }

        private void RefreshVisuals()
        {
            // Update multi-slot UI baru
            for (int i = 0; i < slotFishImages.Count; i++)
            {
                bool hasFish = i < packedEntries.Count;
                slotBgImages[i].color = hasFish ? LapakStyle.KresekSlotFilled : LapakStyle.KresekSlotEmpty;
                slotFishImages[i].sprite = hasFish ? packedEntries[i].sprite : null;
                slotFishImages[i].enabled = hasFish && packedEntries[i].sprite != null;
                slotNameTexts[i].text = hasFish ? ShortenName(packedEntries[i].displayName) : $"Slot {i + 1}";
                slotNameTexts[i].color = hasFish ? LapakStyle.TextPrimary : LapakStyle.TextSecondary;
            }

            if (statusText != null)
            {
                if (packedEntries.Count == 0)
                {
                    statusText.text = emptyLabel;
                    statusText.color = LapakStyle.TextSecondary;
                }
                else
                {
                    statusText.text = $"Isi Kresek: {packedEntries.Count}/{maxCapacity}  (Klik slot untuk batal)";
                    statusText.color = LapakStyle.GoldAccent;
                }
            }

            // Kompatibilitas legacy reference
            if (fishIconImage != null)
            {
                bool hasAny = packedEntries.Count > 0 && packedEntries[0].sprite != null;
                fishIconImage.sprite = hasAny ? packedEntries[0].sprite : null;
                fishIconImage.enabled = hasAny;
            }

            if (slotLabelText != null)
            {
                slotLabelText.text = packedEntries.Count > 0
                    ? $"Kresek ({packedEntries.Count}/{maxCapacity})"
                    : emptyLabel;
            }
        }

        private static string ShortenName(string fullName)
        {
            if (string.IsNullOrWhiteSpace(fullName)) return "-";
            string cleaned = fullName.StartsWith("Ikan ", StringComparison.OrdinalIgnoreCase)
                ? fullName.Substring(5).Trim()
                : fullName.Trim();
            return cleaned.Length > 12 ? cleaned.Substring(0, 11) + "…" : cleaned;
        }
    }
}
