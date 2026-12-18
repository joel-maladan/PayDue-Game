using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Satu ikan yang sedang ada di baskom atau di dalam kresek.
    /// </summary>
    [Serializable]
    public struct PackedFishEntry
    {
        public string fishId;
        public string displayName;
        public Sprite sprite;
        /// <summary>Kemiringan acak (derajat) supaya tumpukan terlihat alami.</summary>
        public float tilt;
    }

    /// <summary>
    /// Baskom di meja kerja Lapak: menerima ikan yang diseret dari akuarium (maks kapasitas),
    /// menampilkannya bertumpuk, dan terkunci selama ada kresek terikat di dalamnya.
    /// Ikan di tumpukan bisa diseret keluar (lihat BaskomFishItem).
    /// </summary>
    public class BaskomStation : MonoBehaviour, IDropHandler, IPointerEnterHandler, IPointerExitHandler
    {
        // Posisi tumpukan ternormalisasi di area tumpukan (0..1). Urutan = urutan masuk, yang terakhir paling atas.
        private static readonly Vector2[] PilePositions =
        {
            new Vector2(0.50f, 0.34f),
            new Vector2(0.32f, 0.52f),
            new Vector2(0.68f, 0.60f),
            new Vector2(0.48f, 0.74f),
            new Vector2(0.30f, 0.82f),
        };

        private Image backgroundImage;
        private Outline highlightOutline;
        private RectTransform pileRoot;
        private Text hintText;
        private Canvas rootCanvas;

        private readonly List<BaskomFishItem> pileItems = new List<BaskomFishItem>();
        private int capacity = 3;
        private bool isLocked;
        private bool isFishDragActive;
        private bool isPointerOver;
        private float glowTimer;

        public RectTransform RectTransform => transform as RectTransform;
        public RectTransform PileRoot => pileRoot;
        public bool IsLocked => isLocked;
        public int Capacity => capacity;

        /// <summary>Ikan dari akuarium dilepas di atas baskom.</summary>
        public event Action<DraggableFishIcon> OnFishDropped;
        /// <summary>Ikan dilepas di baskom tapi ditolak (penuh / terkunci kresek).</summary>
        public event Action OnDropRejected;
        /// <summary>Ikan ke-i di tumpukan diseret keluar baskom.</summary>
        public event Action<int> OnPileFishDraggedOut;

        public void Initialize(Image bg, Outline outline, RectTransform pile, Text hint, Canvas canvas)
        {
            backgroundImage = bg;
            highlightOutline = outline;
            pileRoot = pile;
            hintText = hint;
            rootCanvas = canvas != null ? canvas.rootCanvas : null;
        }

        public void SetCapacity(int value)
        {
            capacity = Mathf.Clamp(value, 1, PilePositions.Length);
        }

        public void SetLocked(bool locked)
        {
            isLocked = locked;
            for (int i = 0; i < pileItems.Count; i++)
            {
                if (pileItems[i] != null) pileItems[i].SetDraggable(!locked);
            }
        }

        public void SetFishDragActive(bool dragging)
        {
            isFishDragActive = dragging;
            if (!dragging) isPointerOver = false;
        }

        public void SetHint(string text, Color color)
        {
            if (hintText == null) return;
            hintText.text = text;
            hintText.color = color;
        }

        /// <summary>
        /// Bangun ulang visual tumpukan sesuai isi baskom.
        /// </summary>
        public void SetPile(IReadOnlyList<PackedFishEntry> entries)
        {
            for (int i = 0; i < pileItems.Count; i++)
            {
                if (pileItems[i] != null) Destroy(pileItems[i].gameObject);
            }
            pileItems.Clear();

            if (pileRoot == null || entries == null) return;

            Rect area = pileRoot.rect;
            float fishSize = Mathf.Min(area.width * 0.55f, area.height * 0.78f);

            for (int i = 0; i < entries.Count; i++)
            {
                PackedFishEntry entry = entries[i];
                GameObject obj = new GameObject($"PileFish_{i}", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                obj.transform.SetParent(pileRoot, false);

                RectTransform rect = obj.GetComponent<RectTransform>();
                Vector2 n = PilePositions[Mathf.Min(i, PilePositions.Length - 1)];
                rect.anchorMin = n;
                rect.anchorMax = n;
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = new Vector2(fishSize, fishSize);
                rect.anchoredPosition = Vector2.zero;
                rect.localRotation = Quaternion.Euler(0f, 0f, entry.tilt);

                Image img = obj.GetComponent<Image>();
                img.sprite = entry.sprite;
                img.preserveAspect = true;
                img.enabled = entry.sprite != null;
                img.raycastTarget = true;

                BaskomFishItem item = obj.AddComponent<BaskomFishItem>();
                item.Initialize(this, i, rootCanvas);
                item.SetDraggable(!isLocked);
                pileItems.Add(item);
            }
        }

        /// <summary>Dipanggil BaskomFishItem saat ikan dilepas di luar baskom.</summary>
        internal void NotifyPileFishDraggedOut(int index)
        {
            OnPileFishDraggedOut?.Invoke(index);
        }

        /// <summary>Apakah titik layar berada di atas baskom.</summary>
        public bool ContainsScreenPoint(Vector2 screenPos, Camera eventCamera)
        {
            return RectTransform != null && RectTransformUtility.RectangleContainsScreenPoint(RectTransform, screenPos, eventCamera);
        }

        public void OnDrop(PointerEventData eventData)
        {
            if (eventData.pointerDrag == null) return;

            DraggableFishIcon draggedIcon = eventData.pointerDrag.GetComponent<DraggableFishIcon>();
            if (draggedIcon == null || string.IsNullOrEmpty(draggedIcon.FishId)) return;
            if (isLocked || pileItems.Count >= capacity)
            {
                OnDropRejected?.Invoke();
                return;
            }

            draggedIcon.MarkDropped();
            OnFishDropped?.Invoke(draggedIcon);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isPointerOver = true;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isPointerOver = false;
        }

        private void Update()
        {
            if (backgroundImage == null) return;

            bool canAccept = !isLocked && pileItems.Count < capacity;

            if (isFishDragActive && canAccept && isPointerOver)
            {
                glowTimer += Time.unscaledDeltaTime * 8f;
                float pulse = (Mathf.Sin(glowTimer) + 1f) * 0.5f;
                backgroundImage.color = Color.Lerp(LapakStyle.KresekHover, LapakStyle.ActionGreen, pulse * 0.35f);
                if (highlightOutline != null)
                {
                    highlightOutline.effectColor = Color.Lerp(LapakStyle.SuccessMint, Color.white, pulse * 0.4f);
                }
            }
            else if (isFishDragActive && canAccept)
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
    }
}
