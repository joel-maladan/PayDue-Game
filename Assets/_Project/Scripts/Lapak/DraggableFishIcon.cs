using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Ikon ikan di dalam pop-up akuarium yang berenang bebas di dalam batas tangki
    /// dan bisa diseret (drag) ke slot kresek. Jika dilepas di luar kresek, ikan kembali berenang di akuarium.
    /// </summary>
    public class DraggableFishIcon : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [Header("Komponen Visual")]
        [SerializeField] private Image iconImage;
        [SerializeField] private Text countText;

        [Header("Pengaturan Gerak Renang")]
        [SerializeField, Min(5f)] private float minSwimSpeed = 35f;
        [SerializeField, Min(5f)] private float maxSwimSpeed = 75f;
        [SerializeField, Min(0.5f)] private float minTurnInterval = 1.5f;
        [SerializeField, Min(0.5f)] private float maxTurnInterval = 3.5f;
        [SerializeField, Min(0f)] private float bobAmplitude = 14f;
        [SerializeField, Min(0f)] private float bobFrequency = 2.6f;
        [SerializeField, Min(0f)] private float wobbleAngle = 7f;
        [SerializeField, Min(0f)] private float wobbleFrequency = 5f;
        [SerializeField, Min(0f)] private float edgePadding = 48f;
        [SerializeField] private bool defaultFacingLeft = false;

        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;
        private Canvas rootCanvas;
        private RectTransform canvasRectTransform;
        private RectTransform swimBounds;

        private Transform originalParent;
        private int originalSiblingIndex;
        private Vector2 originalAnchoredPosition;

        private Vector2 swimVelocity;
        private float swimSpeed;
        private float turnTimer;
        private float swimPhase;
        private bool isSwimming;
        private bool isDragging;
        private bool wasDroppedOnSlot;

        public string FishId { get; private set; }

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
            canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
            {
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
            }
        }

        private void Update()
        {
            if (isDragging)
            {
                // Efek ikan sedikit meronta saat dipegang kursor
                if (iconImage != null)
                {
                    float wriggle = Mathf.Sin(Time.unscaledTime * 18f) * 8f;
                    iconImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, wriggle);
                }
                return;
            }

            if (!isSwimming || swimBounds == null || rectTransform == null) return;

            UpdateSwimming();
        }

        /// <summary>
        /// Mengatur referensi komponen UI saat ikon dibuat secara dinamis.
        /// </summary>
        public void InitializeComponents(Image icon, Text count)
        {
            iconImage = icon;
            countText = count;
        }

        /// <summary>
        /// Mengisi data ikan, sprite, teks jumlah opsional, dan referensi Canvas untuk proses drag.
        /// </summary>
        public void Setup(string fishId, int displayCount, Sprite sprite, Canvas canvas)
        {
            FishId = fishId;
            rootCanvas = canvas != null ? canvas.rootCanvas : GetComponentInParent<Canvas>()?.rootCanvas;
            canvasRectTransform = rootCanvas != null ? rootCanvas.GetComponent<RectTransform>() : null;

            if (iconImage != null)
            {
                iconImage.sprite = sprite;
                iconImage.enabled = sprite != null;
            }

            if (countText != null)
            {
                bool showCount = displayCount > 1;
                countText.text = showCount ? $"x{displayCount}" : string.Empty;
                countText.gameObject.SetActive(showCount);
            }
        }

        /// <summary>
        /// Mengaktifkan gerak renang bebas di dalam area RectTransform akuarium.
        /// </summary>
        public void EnableSwimming(RectTransform bounds, bool randomizePosition = true)
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();

            swimBounds = bounds;
            isSwimming = bounds != null;
            swimSpeed = Random.Range(minSwimSpeed, maxSwimSpeed);
            swimPhase = Random.Range(0f, Mathf.PI * 2f);

            rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);

            if (randomizePosition && swimBounds != null)
            {
                rectTransform.anchoredPosition = GetRandomPointInBounds();
            }

            PickNewSwimVelocity();
            ApplyFacingAndWobble(0f);
        }

        /// <summary>
        /// Menandai bahwa ikon berhasil dilepas di atas slot kresek.
        /// </summary>
        public void MarkDropped()
        {
            wasDroppedOnSlot = true;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();
            if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>()?.rootCanvas;
            if (canvasRectTransform == null && rootCanvas != null)
            {
                canvasRectTransform = rootCanvas.GetComponent<RectTransform>();
            }

            isDragging = true;
            wasDroppedOnSlot = false;
            originalParent = transform.parent;
            originalSiblingIndex = transform.GetSiblingIndex();
            originalAnchoredPosition = rectTransform.anchoredPosition;

            if (rootCanvas != null)
            {
                transform.SetParent(rootCanvas.transform, true);
                transform.SetAsLastSibling();
            }

            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 0.9f;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (canvasRectTransform == null) return;

            if (RectTransformUtility.ScreenPointToWorldPointInRectangle(
                    canvasRectTransform,
                    eventData.position,
                    eventData.pressEventCamera,
                    out Vector3 worldPoint))
            {
                rectTransform.position = worldPoint;
            }
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            isDragging = false;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;

            if (iconImage != null)
            {
                iconImage.rectTransform.localRotation = Quaternion.identity;
            }

            // Jika dilepas di luar kresek, kembalikan ke posisi semula di akuarium dan lanjut berenang
            if (!wasDroppedOnSlot && originalParent != null)
            {
                transform.SetParent(originalParent, false);
                transform.SetSiblingIndex(originalSiblingIndex);
                rectTransform.anchoredPosition = isSwimming
                    ? ClampToBounds(originalAnchoredPosition)
                    : originalAnchoredPosition;

                if (!isSwimming)
                {
                    RectTransform parentRect = originalParent as RectTransform;
                    if (parentRect != null)
                    {
                        LayoutRebuilder.ForceRebuildLayoutImmediate(parentRect);
                    }
                }
            }
        }

        private void UpdateSwimming()
        {
            float dt = Time.deltaTime;
            turnTimer -= dt;
            if (turnTimer <= 0f)
            {
                PickNewSwimVelocity();
            }

            float t = Time.time + swimPhase;
            Vector2 pos = rectTransform.anchoredPosition;
            pos += swimVelocity * dt;
            pos.y += Mathf.Sin(t * bobFrequency) * bobAmplitude * dt;

            Rect rect = swimBounds.rect;
            float halfW = Mathf.Max(0f, rect.width * 0.5f - edgePadding);
            float halfH = Mathf.Max(0f, rect.height * 0.5f - edgePadding);

            if (pos.x < -halfW)
            {
                pos.x = -halfW;
                swimVelocity.x = Mathf.Abs(swimVelocity.x);
            }
            else if (pos.x > halfW)
            {
                pos.x = halfW;
                swimVelocity.x = -Mathf.Abs(swimVelocity.x);
            }

            if (pos.y < -halfH)
            {
                pos.y = -halfH;
                swimVelocity.y = Mathf.Abs(swimVelocity.y);
            }
            else if (pos.y > halfH)
            {
                pos.y = halfH;
                swimVelocity.y = -Mathf.Abs(swimVelocity.y);
            }

            rectTransform.anchoredPosition = pos;
            ApplyFacingAndWobble(Mathf.Sin(t * wobbleFrequency) * wobbleAngle);
        }

        private void PickNewSwimVelocity()
        {
            float dirX = Random.value < 0.5f ? -1f : 1f;
            float dirY = Random.Range(-0.45f, 0.45f);
            Vector2 dir = new Vector2(dirX, dirY).normalized;
            swimVelocity = dir * swimSpeed;
            turnTimer = Random.Range(minTurnInterval, maxTurnInterval);
        }

        private void ApplyFacingAndWobble(float angleZ)
        {
            if (iconImage == null) return;

            if (Mathf.Abs(swimVelocity.x) > 0.01f)
            {
                bool movingLeft = swimVelocity.x < 0f;
                float scaleX = (movingLeft == defaultFacingLeft) ? 1f : -1f;
                Vector3 scale = iconImage.rectTransform.localScale;
                scale.x = scaleX;
                iconImage.rectTransform.localScale = scale;
            }

            iconImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, angleZ);
        }

        private Vector2 GetRandomPointInBounds()
        {
            Rect rect = swimBounds.rect;
            float halfW = Mathf.Max(0f, rect.width * 0.5f - edgePadding);
            float halfH = Mathf.Max(0f, rect.height * 0.5f - edgePadding);
            return new Vector2(Random.Range(-halfW, halfW), Random.Range(-halfH, halfH));
        }

        private Vector2 ClampToBounds(Vector2 pos)
        {
            if (swimBounds == null) return pos;

            Rect rect = swimBounds.rect;
            float halfW = Mathf.Max(0f, rect.width * 0.5f - edgePadding);
            float halfH = Mathf.Max(0f, rect.height * 0.5f - edgePadding);
            return new Vector2(Mathf.Clamp(pos.x, -halfW, halfW), Mathf.Clamp(pos.y, -halfH, halfH));
        }
    }
}
