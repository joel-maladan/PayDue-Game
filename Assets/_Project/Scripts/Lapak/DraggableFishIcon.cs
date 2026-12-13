using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Ikon ikan yang berenang aktif di dalam akuarium Lapak, sedikit menghindar halus saat kursor mendekat,
    /// menampilkan tooltip saat hover, dan bisa diseret (drag) ke Stasiun Kresek.
    /// </summary>
    public class DraggableFishIcon : MonoBehaviour,
        IBeginDragHandler, IDragHandler, IEndDragHandler,
        IPointerEnterHandler, IPointerExitHandler
    {
        [Header("Komponen Visual")]
        [SerializeField] private UnityEngine.UI.Image iconImage;
        [SerializeField] private UnityEngine.UI.Text countText;

        [Header("Pengaturan Gerak Renang")]
        [SerializeField, Min(10f)] private float minSwimSpeed = 48f;
        [SerializeField, Min(10f)] private float maxSwimSpeed = 96f;
        [SerializeField, Min(0.5f)] private float minTurnInterval = 1.4f;
        [SerializeField, Min(0.5f)] private float maxTurnInterval = 3.2f;
        [SerializeField, Min(0f)] private float bobAmplitude = 15f;
        [SerializeField, Min(0f)] private float bobFrequency = 2.8f;
        [SerializeField, Min(0f)] private float wobbleAngle = 7f;
        [SerializeField, Min(0f)] private float wobbleFrequency = 5.5f;
        [SerializeField, Min(0f)] private float edgePadding = 52f;
        [SerializeField] private bool defaultFacingLeft = false;

        [Header("Efek Lincah Menghindar Kursor (Halus)")]
        [SerializeField] private bool evadeCursor = true;
        [SerializeField, Min(20f)] private float evadeRadius = 115f;
        [SerializeField, Min(0f)] private float evadeAcceleration = 180f;
        [SerializeField, Min(30f)] private float maxEvadeSpeed = 148f;

        private RectTransform rectTransform;
        private CanvasGroup canvasGroup;
        private Canvas rootCanvas;
        private RectTransform canvasRectTransform;
        private RectTransform swimBounds;

        private Transform originalParent;
        private int originalSiblingIndex;
        private Vector2 originalAnchoredPosition;

        private Vector2 swimVelocity;
        private float baseSwimSpeed;
        private float turnTimer;
        private float swimPhase;
        private bool isSwimming;
        private bool isDragging;
        private bool isHovered;
        private bool wasDroppedOnSlot;
        private float currentScale = 1f;

        public string FishId { get; private set; }
        public string DisplayName { get; private set; }
        public int SellPrice { get; private set; }
        public Sprite FishSprite => iconImage != null ? iconImage.sprite : null;

        public event Action<DraggableFishIcon, bool> OnHoverChanged;
        public event Action<DraggableFishIcon, bool> OnDragStateChanged;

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
            // Transisi skala hover/drag yang snappy
            float targetScale = isDragging ? 1.18f : (isHovered ? 1.13f : 1f);
            currentScale = Mathf.Lerp(currentScale, targetScale, Time.unscaledDeltaTime * 16f);
            if (rectTransform != null)
            {
                rectTransform.localScale = new Vector3(currentScale, currentScale, 1f);
            }

            if (isDragging)
            {
                if (iconImage != null)
                {
                    float wriggle = Mathf.Sin(Time.unscaledTime * 20f) * 10f;
                    iconImage.rectTransform.localRotation = Quaternion.Euler(0f, 0f, wriggle);
                }
                return;
            }

            if (!isSwimming || swimBounds == null || rectTransform == null) return;

            UpdateSwimming();
        }

        public void InitializeComponents(UnityEngine.UI.Image icon, UnityEngine.UI.Text count)
        {
            iconImage = icon;
            countText = count;
        }

        public void Setup(string fishId, int displayCount, Sprite sprite, Canvas canvas, string displayName = null, int sellPrice = 0)
        {
            FishId = fishId;
            DisplayName = string.IsNullOrWhiteSpace(displayName) ? fishId : displayName;
            SellPrice = sellPrice;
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

        public void EnableSwimming(RectTransform bounds, bool randomizePosition = true)
        {
            if (rectTransform == null) rectTransform = GetComponent<RectTransform>();

            swimBounds = bounds;
            isSwimming = bounds != null;
            baseSwimSpeed = UnityEngine.Random.Range(minSwimSpeed, maxSwimSpeed);
            swimPhase = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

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

        public void MarkDropped()
        {
            wasDroppedOnSlot = true;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            isHovered = true;
            OnHoverChanged?.Invoke(this, true);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            isHovered = false;
            OnHoverChanged?.Invoke(this, false);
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
            isHovered = false;
            wasDroppedOnSlot = false;
            originalParent = transform.parent;
            originalSiblingIndex = transform.GetSiblingIndex();
            originalAnchoredPosition = rectTransform.anchoredPosition;

            OnHoverChanged?.Invoke(this, false);
            OnDragStateChanged?.Invoke(this, true);

            if (rootCanvas != null)
            {
                transform.SetParent(rootCanvas.transform, true);
                transform.SetAsLastSibling();
            }

            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 0.94f;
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

            OnDragStateChanged?.Invoke(this, false);

            if (!wasDroppedOnSlot && originalParent != null)
            {
                transform.SetParent(originalParent, false);
                transform.SetSiblingIndex(originalSiblingIndex);
                rectTransform.anchoredPosition = isSwimming
                    ? ClampToBounds(originalAnchoredPosition)
                    : originalAnchoredPosition;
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

            // Sedikit menghindar halus saat kursor mendekat di dalam tangki
            if (evadeCursor && Mouse.current != null && !isHovered)
            {
                Camera uiCam = rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay
                    ? rootCanvas.worldCamera
                    : null;

                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(
                        swimBounds,
                        Mouse.current.position.ReadValue(),
                        uiCam,
                        out Vector2 pointerLocal))
                {
                    if (swimBounds.rect.Contains(pointerLocal))
                    {
                        Vector2 away = rectTransform.anchoredPosition - pointerLocal;
                        float dist = away.magnitude;
                        if (dist > 8f && dist < evadeRadius)
                        {
                            float factor = 1f - (dist / evadeRadius);
                            swimVelocity += away.normalized * (evadeAcceleration * factor * dt);
                            if (swimVelocity.magnitude > maxEvadeSpeed)
                            {
                                swimVelocity = swimVelocity.normalized * maxEvadeSpeed;
                            }
                        }
                    }
                }
            }

            // Redam perlahan kembali ke kecepatan renang normal setelah menghindar
            float speed = swimVelocity.magnitude;
            if (speed > baseSwimSpeed)
            {
                float damped = Mathf.Lerp(speed, baseSwimSpeed, dt * 2.8f);
                swimVelocity = swimVelocity.normalized * damped;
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
            float dirX = UnityEngine.Random.value < 0.5f ? -1f : 1f;
            float dirY = UnityEngine.Random.Range(-0.42f, 0.42f);
            Vector2 dir = new Vector2(dirX, dirY).normalized;
            swimVelocity = dir * baseSwimSpeed;
            turnTimer = UnityEngine.Random.Range(minTurnInterval, maxTurnInterval);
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
            return new Vector2(UnityEngine.Random.Range(-halfW, halfW), UnityEngine.Random.Range(-halfH, halfH));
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
