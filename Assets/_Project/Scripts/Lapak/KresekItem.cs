using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Kresek bening yang sudah diikat, menunggu di dalam baskom. Pemain menyeretnya ke pelanggan
    /// di konter. Dilepas di tempat lain = kembali ke baskom. Isi ikan terlihat sebagai ikon mini.
    /// </summary>
    public class KresekItem : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;
        private Canvas rootCanvas;
        private RectTransform homeParent;
        private bool isDragging;
        private bool interactable = true;
        private Coroutine returnRoutine;

        private readonly List<PackedFishEntry> contents = new List<PackedFishEntry>();

        public IReadOnlyList<PackedFishEntry> Contents => contents;
        public RectTransform RectTransform => rectTransform;
        public bool IsDragging => isDragging;

        public event Action<KresekItem> OnDragStarted;
        public event Action<KresekItem, Vector2> OnDragMoved;
        public event Action<KresekItem, Vector2> OnReleased;

        /// <summary>
        /// Bangun visual kresek (badan + ikon mini isi) di dalam parent baskom.
        /// </summary>
        public void Build(RectTransform parent, Canvas canvas, Sprite bagSprite, IReadOnlyList<PackedFishEntry> packed, Vector2 size)
        {
            rootCanvas = canvas != null ? canvas.rootCanvas : null;
            homeParent = parent;

            rectTransform = GetComponent<RectTransform>();
            if (rectTransform == null) rectTransform = gameObject.AddComponent<RectTransform>();
            transform.SetParent(parent, false);
            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.sizeDelta = size;
            rectTransform.anchoredPosition = Vector2.zero;

            canvasGroup = gameObject.GetComponent<CanvasGroup>();
            if (canvasGroup == null) canvasGroup = gameObject.AddComponent<CanvasGroup>();

            Image bag = gameObject.GetComponent<Image>();
            if (bag == null) bag = gameObject.AddComponent<Image>();
            bag.sprite = bagSprite;
            bag.preserveAspect = true;
            bag.raycastTarget = true;

            contents.Clear();
            if (packed != null) contents.AddRange(packed);

            // Ikon mini isi kresek (kresek bening: ikan terlihat samar)
            int count = contents.Count;
            float spacing = count <= 1 ? 0f : size.x * 0.20f;
            float startX = -spacing * (count - 1) * 0.5f;
            float iconSize = size.x * 0.38f;
            for (int i = 0; i < count; i++)
            {
                if (contents[i].sprite == null) continue;
                GameObject fishMini = new GameObject($"BagFish_{i}", typeof(RectTransform), typeof(Image));
                fishMini.transform.SetParent(rectTransform, false);
                RectTransform fRect = fishMini.GetComponent<RectTransform>();
                fRect.anchorMin = new Vector2(0.5f, 0.36f);
                fRect.anchorMax = new Vector2(0.5f, 0.36f);
                fRect.sizeDelta = new Vector2(iconSize, iconSize);
                fRect.anchoredPosition = new Vector2(startX + i * spacing, (i % 2 == 0) ? -size.y * 0.03f : size.y * 0.04f);
                fRect.localRotation = Quaternion.Euler(0f, 0f, contents[i].tilt * 0.6f);

                Image fImg = fishMini.GetComponent<Image>();
                fImg.sprite = contents[i].sprite;
                fImg.preserveAspect = true;
                fImg.raycastTarget = false;
                fImg.color = new Color(1f, 1f, 1f, 0.85f);
            }
        }

        public void SetInteractable(bool value)
        {
            interactable = value;
            if (canvasGroup != null) canvasGroup.blocksRaycasts = value;
        }

        /// <summary>Posisi tengah kresek di layar (untuk animasi lempar).</summary>
        public Vector2 GetScreenPosition()
        {
            Camera cam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;
            return RectTransformUtility.WorldToScreenPoint(cam, rectTransform.position);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!interactable) return;

            if (returnRoutine != null)
            {
                StopCoroutine(returnRoutine);
                returnRoutine = null;
            }

            isDragging = true;
            if (rootCanvas != null)
            {
                transform.SetParent(rootCanvas.transform, true);
                transform.SetAsLastSibling();
            }
            canvasGroup.blocksRaycasts = false;
            rectTransform.localScale = new Vector3(1.1f, 1.1f, 1f);
            OnDragStarted?.Invoke(this);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!isDragging || rootCanvas == null) return;

            RectTransform canvasRect = rootCanvas.transform as RectTransform;
            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(canvasRect, eventData.position, eventData.pressEventCamera, out Vector3 world))
            {
                rectTransform.position = world;
            }

            // Sedikit miring mengikuti arah seret
            float tilt = Mathf.Clamp(-eventData.delta.x * 0.8f, -16f, 16f);
            rectTransform.localRotation = Quaternion.Slerp(rectTransform.localRotation, Quaternion.Euler(0f, 0f, tilt), 0.35f);

            OnDragMoved?.Invoke(this, eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!isDragging) return;
            isDragging = false;
            canvasGroup.blocksRaycasts = interactable;
            OnReleased?.Invoke(this, eventData.position);
        }

        /// <summary>
        /// Kembali ke tengah baskom dengan tween singkat (dilepas bukan di pelanggan).
        /// </summary>
        public void ReturnHome(float duration)
        {
            if (homeParent == null) return;
            if (returnRoutine != null) StopCoroutine(returnRoutine);
            returnRoutine = StartCoroutine(ReturnHomeRoutine(Mathf.Max(0.01f, duration)));
        }

        private IEnumerator ReturnHomeRoutine(float duration)
        {
            Vector3 startWorld = rectTransform.position;
            Quaternion startRot = rectTransform.localRotation;
            transform.SetParent(homeParent, true);

            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = LapakStyle.EaseOutCubic(elapsed / duration);
                Vector3 homeWorld = homeParent.TransformPoint(homeParent.rect.center);
                rectTransform.position = Vector3.LerpUnclamped(startWorld, homeWorld, t);
                rectTransform.localRotation = Quaternion.Slerp(startRot, Quaternion.identity, t);
                float s = Mathf.Lerp(1.1f, 1f, t);
                rectTransform.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            rectTransform.anchoredPosition = Vector2.zero;
            rectTransform.localRotation = Quaternion.identity;
            rectTransform.localScale = Vector3.one;
            returnRoutine = null;
        }
    }
}
