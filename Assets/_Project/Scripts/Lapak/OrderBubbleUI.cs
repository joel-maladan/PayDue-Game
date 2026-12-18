using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Bubble pesanan + bar kesabaran satu pelanggan, di Canvas Overlay (aset desain Radja).
    /// - Bubble melebar sesuai jumlah JENIS ikan (1-3), ekor terpisah supaya tidak ikut melar.
    /// - Ikan sejenis digabung: 1 ikon + badge "x2".
    /// - Ikon dipangkas dari ruang transparan lalu dimuatkan ke slot yang sama (tidak pernah keluar bubble).
    /// - Bar di atas bubble selebar bubble; saat antre bar melayang di atas kepala selebar bubble 1 ikon.
    /// </summary>
    public class OrderBubbleUI : MonoBehaviour
    {
        private Transform owner;
        private LapakUISkin skin;
        private OrderBubbleLayer layer;
        private RectTransform rect;

        private RectTransform bubbleGroup;
        private RectTransform bodyRect;
        private RectTransform tailRect;
        private RectTransform iconArea;
        private RectTransform barRect;
        private RectTransform barFillRect;
        private Image barFillImage;

        private readonly List<GameObject> iconObjects = new List<GameObject>();

        private float sourcePerUnit;
        private float bodyHeight;
        private float tailHeight;
        private float tailOverlap;
        private float barHeight;
        private float barGap;
        private float bubbleWidth;
        private float singleSlotWidth;

        private bool bubbleVisible;
        private bool barVisible;
        private bool highlighted;
        private float ratio = 1f;
        private float shakeTimer;
        private float barY;
        private float barWidth;
        private bool barSnapNextFrame = true;
        private Coroutine popRoutine;

        private static Sprite badgeSprite;
        private static Sprite placeholderSprite;

        /// <summary>Urutan gambar: highlight paling depan, lalu yang paling tidak sabar.</summary>
        public float DrawPriority => (highlighted ? 10f : 0f) + (bubbleVisible ? 1f : 0f) + (1f - ratio);

        public RectTransform BodyRect => bodyRect;
        public bool IsBubbleVisible => bubbleVisible;

        public static OrderBubbleUI Create(Transform owner)
        {
            OrderBubbleLayer layer = OrderBubbleLayer.Get();
            if (layer == null) return null;

            GameObject obj = new GameObject($"OrderBubble_{owner.name}", typeof(RectTransform));
            obj.transform.SetParent(layer.Rect, false);
            OrderBubbleUI ui = obj.AddComponent<OrderBubbleUI>();
            ui.owner = owner;
            ui.layer = layer;
            ui.Build();
            layer.Register(ui);
            return ui;
        }

        private void Build()
        {
            skin = LapakUISkin.Instance;
            rect = GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.sizeDelta = Vector2.zero;

            sourcePerUnit = Mathf.Max(0.01f, skin.BubbleSourcePerUnit);
            bodyHeight = skin.bubbleDisplayHeight;
            tailHeight = skin.bubbleTail != null ? skin.bubbleTail.rect.height / sourcePerUnit : 16f;
            tailOverlap = skin.bubbleTail != null ? skin.bubbleTailOverlapPx / sourcePerUnit : 0f;
            barHeight = skin.patienceFrame != null ? skin.patienceFrame.rect.height / sourcePerUnit : 24f;
            barGap = skin.patienceGapPx / sourcePerUnit;
            singleSlotWidth = WidthForSlots(1);
            bubbleWidth = singleSlotWidth;
            barWidth = singleSlotWidth;

            // --- Bubble (pivot di ujung ekor supaya pop & highlight tumbuh dari kepala pelanggan)
            bubbleGroup = NewRect("Bubble", rect, new Vector2(0.5f, 0f));

            bodyRect = NewRect("Body", bubbleGroup, new Vector2(0.5f, 0f));
            Image body = bodyRect.gameObject.AddComponent<Image>();
            ApplySliced(body, skin.bubbleBody, new Color32(209, 212, 219, 255));
            bodyRect.anchoredPosition = new Vector2(0f, tailHeight - tailOverlap);

            tailRect = NewRect("Tail", bubbleGroup, new Vector2(0.5f, 0f));
            Image tail = tailRect.gameObject.AddComponent<Image>();
            tail.sprite = skin.bubbleTail;
            tail.raycastTarget = false;
            if (skin.bubbleTail == null) tail.color = new Color32(209, 212, 219, 255);
            tailRect.sizeDelta = skin.bubbleTail != null
                ? skin.bubbleTail.rect.size / sourcePerUnit
                : new Vector2(18f, tailHeight);

            iconArea = NewRect("Icons", bodyRect, new Vector2(0.5f, 0.5f));
            iconArea.anchorMin = Vector2.zero;
            iconArea.anchorMax = Vector2.one;
            Vector4 border = skin.bubbleBody != null ? skin.bubbleBody.border : Vector4.zero; // L,B,R,T
            iconArea.offsetMin = new Vector2(border.x, border.y) / sourcePerUnit;
            iconArea.offsetMax = -new Vector2(border.z, border.w) / sourcePerUnit;

            // --- Bar kesabaran
            barRect = NewRect("PatienceBar", rect, new Vector2(0.5f, 0f));
            Vector4 inset = skin.patienceTrackInsetPx / sourcePerUnit;

            RectTransform track = NewRect("Track", barRect, new Vector2(0.5f, 0.5f));
            track.anchorMin = Vector2.zero;
            track.anchorMax = Vector2.one;
            track.offsetMin = new Vector2(inset.x, inset.y);
            track.offsetMax = -new Vector2(inset.z, inset.w);
            Image trackImg = track.gameObject.AddComponent<Image>();
            trackImg.color = skin.patienceTrackColor;
            trackImg.raycastTarget = false;

            barFillRect = NewRect("Fill", track, new Vector2(0f, 0.5f));
            barFillRect.anchorMin = Vector2.zero;
            barFillRect.anchorMax = Vector2.one;
            barFillRect.offsetMin = Vector2.zero;
            barFillRect.offsetMax = Vector2.zero;
            barFillImage = barFillRect.gameObject.AddComponent<Image>();
            barFillImage.raycastTarget = false;

            RectTransform frame = NewRect("Frame", barRect, new Vector2(0.5f, 0.5f));
            frame.anchorMin = Vector2.zero;
            frame.anchorMax = Vector2.one;
            frame.offsetMin = Vector2.zero;
            frame.offsetMax = Vector2.zero;
            Image frameImg = frame.gameObject.AddComponent<Image>();
            ApplySliced(frameImg, skin.patienceFrame, new Color32(140, 148, 158, 0));

            SetBubbleWidth(singleSlotWidth);
            barRect.sizeDelta = new Vector2(barWidth, barHeight);
            bubbleGroup.gameObject.SetActive(false);
            barRect.gameObject.SetActive(false);
            SetPatience(1f);
        }

        private void ApplySliced(Image img, Sprite sprite, Color fallbackColor)
        {
            img.raycastTarget = false;
            if (sprite == null)
            {
                img.color = fallbackColor;
                return;
            }

            img.sprite = sprite;
            img.type = sprite.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.fillCenter = true;
            // Border di layar = border px / sourcePerUnit (sprite PPU 100 = referensi canvas 100)
            img.pixelsPerUnitMultiplier = sourcePerUnit * (100f / Mathf.Max(1f, sprite.pixelsPerUnit));
        }

        private float WidthForSlots(int slots)
        {
            Vector4 border = skin.bubbleBody != null ? skin.bubbleBody.border : Vector4.zero;
            float frameX = (border.x + border.z) / sourcePerUnit;
            float inner = slots * skin.bubbleSlotSize.x + Mathf.Max(0, slots - 1) * skin.bubbleSlotGap + skin.bubbleSlotPaddingX * 2f;
            return frameX + inner;
        }

        private void SetBubbleWidth(float width)
        {
            bubbleWidth = width;
            bodyRect.sizeDelta = new Vector2(width, bodyHeight);
        }

        /// <summary>Isi ulang ikon pesanan. Ikan sejenis digabung jadi 1 ikon + badge jumlah.</summary>
        public void SetOrder(CustomerOrder order, Sprite fallbackFish)
        {
            for (int i = 0; i < iconObjects.Count; i++)
            {
                if (iconObjects[i] != null) Destroy(iconObjects[i]);
            }
            iconObjects.Clear();

            List<FishOrderItem> items = new List<FishOrderItem>();
            if (order != null)
            {
                for (int i = 0; i < order.items.Count && items.Count < 3; i++)
                {
                    if (order.items[i] != null && order.items[i].quantity > 0) items.Add(order.items[i]);
                }
            }

            int slots = Mathf.Max(1, items.Count);
            SetBubbleWidth(WidthForSlots(slots));

            Vector2 slotSize = skin.bubbleSlotSize;
            float rowWidth = slots * slotSize.x + (slots - 1) * skin.bubbleSlotGap;
            float startX = -rowWidth * 0.5f + slotSize.x * 0.5f;

            for (int i = 0; i < items.Count; i++)
            {
                FishOrderItem item = items[i];
                Sprite sprite = item.fishData != null && item.fishData.icon != null
                    ? item.fishData.icon
                    : (fallbackFish != null ? fallbackFish : GetPlaceholderSprite());

                RectTransform slot = NewRect($"Slot_{i + 1}", iconArea, new Vector2(0.5f, 0.5f));
                slot.sizeDelta = slotSize;
                slot.anchoredPosition = new Vector2(startX + i * (slotSize.x + skin.bubbleSlotGap), 0f);
                iconObjects.Add(slot.gameObject);

                FitSpriteInto(slot, sprite, slotSize);

                if (item.quantity > 1)
                {
                    BuildBadge(slot, item.quantity);
                }
            }

            if (bubbleVisible)
            {
                // Bar ikut menyesuaikan lebar baru
                barSnapNextFrame = false;
            }
        }

        /// <summary>
        /// Menaruh sprite di slot: ruang transparan (dari mesh sprite Tight) dipangkas,
        /// lalu diskala seragam supaya isi gambar pas di slot tanpa mengubah rasio.
        /// </summary>
        public static Image FitSpriteInto(RectTransform slot, Sprite sprite, Vector2 slotSize)
        {
            RectTransform imgRect = NewRect("Icon", slot, new Vector2(0.5f, 0.5f));
            Image img = imgRect.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            if (sprite == null) return img;

            Rect trim = GetTrimmedPixelRect(sprite);
            float scale = Mathf.Min(slotSize.x / Mathf.Max(1f, trim.width), slotSize.y / Mathf.Max(1f, trim.height));
            Vector2 full = sprite.rect.size;
            imgRect.sizeDelta = full * scale;
            imgRect.anchoredPosition = -(trim.center - full * 0.5f) * scale;
            return img;
        }

        /// <summary>Batas isi sprite dalam px (relatif kiri-bawah rect sprite), dari vertex mesh sprite.</summary>
        public static Rect GetTrimmedPixelRect(Sprite sprite)
        {
            Vector2[] verts = sprite.vertices;
            if (verts == null || verts.Length == 0) return new Rect(Vector2.zero, sprite.rect.size);

            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < verts.Length; i++)
            {
                Vector2 p = verts[i] * sprite.pixelsPerUnit + sprite.pivot;
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }

            min = Vector2.Max(min, Vector2.zero);
            max = Vector2.Min(max, sprite.rect.size);
            if (max.x - min.x < 1f || max.y - min.y < 1f) return new Rect(Vector2.zero, sprite.rect.size);
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }

        private void BuildBadge(RectTransform slot, int quantity)
        {
            RectTransform badge = NewRect("Badge", slot, new Vector2(1f, 0f));
            badge.anchorMin = badge.anchorMax = new Vector2(1f, 0f);
            badge.sizeDelta = new Vector2(26f, 20f);
            badge.anchoredPosition = new Vector2(6f, -5f);
            Image bg = badge.gameObject.AddComponent<Image>();
            bg.sprite = GetBadgeSprite();
            bg.type = Image.Type.Sliced;
            bg.color = new Color32(46, 52, 60, 240);
            bg.raycastTarget = false;

            RectTransform txtRect = NewRect("Qty", badge, new Vector2(0.5f, 0.5f));
            txtRect.anchorMin = Vector2.zero;
            txtRect.anchorMax = Vector2.one;
            txtRect.offsetMin = Vector2.zero;
            txtRect.offsetMax = Vector2.zero;
            TextMeshProUGUI txt = txtRect.gameObject.AddComponent<TextMeshProUGUI>();
            txt.font = skin.ExtraBold;
            txt.fontSize = 14f;
            txt.color = Color.white;
            txt.alignment = TextAlignmentOptions.Center;
            txt.raycastTarget = false;
            txt.textWrappingMode = TextWrappingModes.NoWrap;
            txt.text = "x" + quantity;
        }

        public void SetBubbleVisible(bool visible)
        {
            if (bubbleVisible == visible) return;
            bubbleVisible = visible;
            bubbleGroup.gameObject.SetActive(visible);
            if (!visible)
            {
                if (popRoutine != null) StopCoroutine(popRoutine);
                popRoutine = null;
                highlighted = false;
                bubbleGroup.localScale = Vector3.one;
            }
        }

        public void SetBarVisible(bool visible)
        {
            if (barVisible == visible) return;
            barVisible = visible;
            barRect.gameObject.SetActive(visible);
            if (visible) barSnapNextFrame = true;
        }

        public void PopIn()
        {
            if (!bubbleVisible) SetBubbleVisible(true);
            if (popRoutine != null) StopCoroutine(popRoutine);
            popRoutine = StartCoroutine(PopRoutine());
        }

        private IEnumerator PopRoutine()
        {
            float elapsed = 0f;
            const float duration = 0.22f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float s = LapakStyle.EaseOutBack(elapsed / duration, 1.9f);
                bubbleGroup.localScale = new Vector3(s, s, 1f);
                yield return null;
            }
            bubbleGroup.localScale = Vector3.one * (highlighted ? skin.bubbleHighlightScale : 1f);
            popRoutine = null;
        }

        public void SetHighlight(bool on)
        {
            highlighted = on && bubbleVisible;
            if (popRoutine == null)
            {
                bubbleGroup.localScale = Vector3.one * (highlighted ? skin.bubbleHighlightScale : 1f);
            }
        }

        public void SetPatience(float value)
        {
            ratio = Mathf.Clamp01(value);
            if (barFillRect == null) return;

            barFillRect.anchorMax = new Vector2(ratio, 1f);
            barFillImage.color = ratio >= 0.5f
                ? Color.Lerp(skin.patienceMid, skin.patienceHigh, (ratio - 0.5f) * 2f)
                : Color.Lerp(skin.patienceLow, skin.patienceMid, ratio * 2f);
        }

        public bool ContainsScreenPoint(Vector2 screenPos)
        {
            if (!bubbleVisible || bodyRect == null) return false;
            Camera cam = layer != null && layer.RootCanvas != null && layer.RootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? layer.RootCanvas.worldCamera
                : null;
            return RectTransformUtility.RectangleContainsScreenPoint(bodyRect, screenPos, cam);
        }

        private void LateUpdate()
        {
            if (owner == null)
            {
                Destroy(gameObject);
                return;
            }

            FollowOwner();
            UpdateBarLayout();
        }

        private void FollowOwner()
        {
            Camera cam = Camera.main;
            if (cam == null || layer == null) return;

            Vector3 world = owner.position + (Vector3)skin.bubbleAnchorWorldOffset;
            Vector3 screen = cam.WorldToScreenPoint(world);
            Camera uiCam = layer.RootCanvas != null && layer.RootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                ? layer.RootCanvas.worldCamera
                : null;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(layer.Rect, screen, uiCam, out Vector2 local);
            rect.anchoredPosition = local;
        }

        private void UpdateBarLayout()
        {
            if (!barVisible) return;

            float targetY = bubbleVisible ? (tailHeight - tailOverlap) + bodyHeight + barGap : 0f;
            float targetW = bubbleVisible ? bubbleWidth : singleSlotWidth;

            if (barSnapNextFrame)
            {
                barY = targetY;
                barWidth = targetW;
                barSnapNextFrame = false;
            }
            else
            {
                float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
                barY = Mathf.Lerp(barY, targetY, k);
                barWidth = Mathf.Lerp(barWidth, targetW, k);
            }

            float shakeX = 0f;
            if (ratio < skin.patienceWarningRatio)
            {
                shakeTimer += Time.deltaTime * 16f;
                shakeX = Mathf.Sin(shakeTimer) * 4f;
            }

            barRect.anchoredPosition = new Vector2(shakeX, barY);
            barRect.sizeDelta = new Vector2(barWidth, barHeight);
        }

        private void OnDestroy()
        {
            if (layer != null) layer.Unregister(this);
        }

        private static RectTransform NewRect(string name, Transform parent, Vector2 pivot)
        {
            GameObject obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            RectTransform r = obj.GetComponent<RectTransform>();
            // Pivot bawah = menempel ke dasar induk (ujung ekor), selain itu di tengah induk
            r.anchorMin = r.anchorMax = new Vector2(0.5f, pivot.y <= 0f ? 0f : 0.5f);
            r.pivot = pivot;
            return r;
        }

        private static Sprite GetBadgeSprite()
        {
            if (badgeSprite != null) return badgeSprite;
            // Kapsul membulat 24x24 dengan tepi halus; 9-slice supaya bisa melebar untuk "x3"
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
            badgeSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(10, 10, 10, 10));
            return badgeSprite;
        }

        private static Sprite GetPlaceholderSprite()
        {
            if (placeholderSprite != null) return placeholderSprite;
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            Color32[] px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(140, 148, 158, 255);
            tex.SetPixels32(px);
            tex.Apply();
            placeholderSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 100f);
            return placeholderSprite;
        }
    }
}
