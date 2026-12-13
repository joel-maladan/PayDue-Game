using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Merepresentasikan satu pelanggan 2D side-view di scene Lapak.
    /// Mendukung antrean 1 jalur (Queued -> WaitingAtCounter), pesanan 1-3 ikan,
    /// pembekuan kesabaran saat kresek meluncur, dan reaksi ekspresif ala Balatro.
    /// </summary>
    public class Customer : MonoBehaviour
    {
        private enum CustomerState
        {
            WalkingToSlot,
            Queued,
            WaitingAtCounter,
            BeingServed,
            WalkingOut
        }

        [Header("Visual (Opsional - otomatis dibuat jika kosong)")]
        [SerializeField] private SpriteRenderer bodyRenderer;
        [SerializeField] private SpriteRenderer bubbleRenderer;
        [SerializeField] private Transform patienceBarRoot;
        [SerializeField] private Transform patienceFillTransform;
        [SerializeField] private SpriteRenderer patienceFillRenderer;

        [Header("Pengaturan Gerak 2D Side-View")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 3.8f;
        [SerializeField, Min(0f)] private float walkBobHeight = 0.08f;
        [SerializeField, Min(0f)] private float walkBobFrequency = 10f;
        [SerializeField] private bool defaultFacingLeft = false;

        [Header("Pengaturan Visual Placeholder")]
        [SerializeField] private Vector3 bubbleOffset = new Vector3(0f, 1.55f, 0f);
        [SerializeField] private Vector3 patienceBarOffset = new Vector3(0f, 0.94f, 0f);
        [SerializeField] private float patienceBarWidth = 1.25f;

        private CustomerOrder currentOrder;
        private float maxPatience = 16f;
        private float remainingPatience = 16f;
        private float queuedPatienceRate = 0.3f;
        private CustomerState state = CustomerState.WalkingToSlot;

        private int queueSlotIndex;
        private Vector3 targetSlotPosition;
        private Vector3 exitPosition;
        private float baseY;
        private float walkTimer;
        private float pulseTimer;
        private bool isPatienceFrozen;
        private Color baseBodyColor = Color.white;

        private Camera mainCamera;
        private Collider2D hitCollider;
        private Transform bubbleRoot;
        private Transform orderIconsContainer;
        private readonly List<SpriteRenderer> orderIconRenderers = new List<SpriteRenderer>();

        private Sprite runtimeBodySprite;
        private Sprite runtimeBubbleSprite;
        private Sprite runtimeFishPlaceholder;
        private Sprite runtimeBarSprite;
        private Sprite fallbackFishSpriteRef;
        private Coroutine reactionCoroutine;

        public CustomerOrder Order => currentOrder;
        public FishData RequestedFish => currentOrder != null ? currentOrder.PrimaryFish : null;
        public string RequestedFishId => currentOrder != null ? currentOrder.PrimaryFishId : string.Empty;
        public float RemainingPatience => remainingPatience;
        public float MaxPatience => maxPatience;
        public float PatienceRatio => maxPatience > 0f ? Mathf.Clamp01(remainingPatience / maxPatience) : 0f;
        public int QueueSlotIndex => queueSlotIndex;
        public bool IsWaitingAtCounter => state == CustomerState.WaitingAtCounter;
        public bool IsLeaving => state == CustomerState.WalkingOut;
        public bool IsBeingServed => state == CustomerState.BeingServed;
        public Vector3 BubbleWorldPosition => transform.position + bubbleOffset;
        public Vector3 HandoverTargetWorldPosition => transform.position + new Vector3(0f, 0.35f, 0f);

        public event Action<Customer> OnClicked;
        public event Action<Customer> OnArrivedAtCounter;
        public event Action<Customer> OnPatienceExpired;
        public event Action<Customer> OnOrderCompleted;
        public event Action<Customer> OnExited;

        private void Awake()
        {
            mainCamera = Camera.main;
            EnsureCollider();
        }

        private void Update()
        {
            switch (state)
            {
                case CustomerState.WalkingToSlot:
                    UpdateWalkingTo(targetSlotPosition, HandleArrivedAtSlot);
                    break;

                case CustomerState.Queued:
                    UpdatePatience(queuedPatienceRate);
                    break;

                case CustomerState.WaitingAtCounter:
                    UpdatePatience(1f);
                    CheckMouseClick();
                    break;

                case CustomerState.BeingServed:
                    // Kesabaran dibekukan saat animasi kresek meluncur
                    break;

                case CustomerState.WalkingOut:
                    UpdateWalkingTo(exitPosition, HandleReachedExit);
                    break;
            }
        }

        private void OnDestroy()
        {
            DestroyRuntimeSprite(runtimeBodySprite);
            DestroyRuntimeSprite(runtimeBubbleSprite);
            DestroyRuntimeSprite(runtimeFishPlaceholder);
            DestroyRuntimeSprite(runtimeBarSprite);
        }

        /// <summary>
        /// Overload baru untuk pesanan multi-ikan (1-3 ikan) dan sistem antrean 1 jalur.
        /// </summary>
        public void InitializeOrder(
            CustomerOrder order,
            float patienceDuration,
            float queuedDrainMultiplier,
            int initialSlotIndex,
            Vector3 slotPos,
            Vector3 exitPos,
            float moveSpeed = 3.8f,
            Sprite customerSprite = null,
            Sprite fallbackFishSprite = null,
            Color? tintOverride = null)
        {
            currentOrder = order ?? new CustomerOrder();
            maxPatience = Mathf.Max(0.5f, patienceDuration);
            remainingPatience = maxPatience;
            queuedPatienceRate = Mathf.Clamp(queuedDrainMultiplier, 0.05f, 1f);
            queueSlotIndex = Mathf.Max(0, initialSlotIndex);
            targetSlotPosition = slotPos;
            exitPosition = exitPos;
            walkSpeed = Mathf.Max(0.5f, moveSpeed);
            baseY = transform.position.y;
            walkTimer = 0f;
            pulseTimer = 0f;
            isPatienceFrozen = false;
            fallbackFishSpriteRef = fallbackFishSprite;
            state = CustomerState.WalkingToSlot;

            EnsureVisuals(customerSprite, fallbackFishSprite, tintOverride);
            RebuildOrderBubbleIcons();
            SetBubbleVisible(false);
            SetPatienceVisible(false);
            UpdatePatienceBarVisual(1f);
            UpdateFacing(targetSlotPosition.x - transform.position.x);
        }

        /// <summary>
        /// Overload kompatibilitas mundur untuk pesanan 1 ikan.
        /// </summary>
        public void Initialize(
            FishData fish,
            float patienceDuration,
            Vector3 counterPos,
            Vector3 exitPos,
            float moveSpeed = 3.5f,
            Sprite customerSprite = null,
            Sprite fallbackFishSprite = null)
        {
            CustomerOrder singleOrder = new CustomerOrder();
            if (fish != null)
            {
                string id = !string.IsNullOrWhiteSpace(fish.fishId) ? fish.fishId : fish.name;
                singleOrder.AddFish(fish, id, 1);
            }

            InitializeOrder(singleOrder, patienceDuration, 0.3f, 0, counterPos, exitPos, moveSpeed, customerSprite, fallbackFishSprite);
        }

        /// <summary>
        /// Memindahkan pelanggan ke slot antrean yang lebih depan saat pelanggan di depannya pergi.
        /// </summary>
        public void AdvanceToSlot(int newSlotIndex, Vector3 newSlotPos)
        {
            if (state == CustomerState.WalkingOut || state == CustomerState.BeingServed) return;

            queueSlotIndex = Mathf.Max(0, newSlotIndex);
            targetSlotPosition = newSlotPos;
            state = CustomerState.WalkingToSlot;
            SetBubbleVisible(false);
        }

        /// <summary>
        /// Memperbarui pesanan jika stok berubah akibat kesalahan pesanan sebelumnya.
        /// </summary>
        public void ReplaceOrder(CustomerOrder newOrder)
        {
            currentOrder = newOrder ?? new CustomerOrder();
            RebuildOrderBubbleIcons();
        }

        /// <summary>
        /// Membekukan kesabaran begitu pemain menekan tombol "Ikat & Serahkan".
        /// </summary>
        public void FreezeForHandover()
        {
            if (state != CustomerState.WaitingAtCounter) return;
            isPatienceFrozen = true;
            state = CustomerState.BeingServed;
        }

        /// <summary>
        /// Menyelesaikan pesanan dengan reaksi senang/kecewa sebelum pelanggan berjalan keluar.
        /// </summary>
        public void CompleteOrder(bool satisfied = true)
        {
            if (state == CustomerState.WalkingOut) return;

            OnOrderCompleted?.Invoke(this);
            SetBubbleVisible(false);
            SetPatienceVisible(false);

            if (reactionCoroutine != null)
            {
                StopCoroutine(reactionCoroutine);
            }
            reactionCoroutine = StartCoroutine(PlayReactionThenLeaveRoutine(satisfied));
        }

        private IEnumerator PlayReactionThenLeaveRoutine(bool satisfied)
        {
            state = CustomerState.BeingServed;
            Vector3 originPos = transform.position;
            float duration = satisfied ? 0.24f : 0.30f;
            float elapsed = 0f;

            if (bodyRenderer != null)
            {
                bodyRenderer.color = satisfied
                    ? Color.Lerp(baseBodyColor, new Color(0.75f, 1f, 0.82f, 1f), 0.55f)
                    : Color.Lerp(baseBodyColor, new Color(1f, 0.45f, 0.45f, 1f), 0.65f);
            }

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);

                if (satisfied)
                {
                    float bounce = Mathf.Sin(t * Mathf.PI);
                    transform.localScale = new Vector3(
                        1f + bounce * 0.14f,
                        1f - bounce * 0.10f + Mathf.Sin(t * Mathf.PI * 2f) * 0.08f,
                        1f);
                    transform.position = originPos + new Vector3(0f, bounce * 0.22f, 0f);
                }
                else
                {
                    float shake = Mathf.Sin(t * Mathf.PI * 5f) * (1f - t) * 0.16f;
                    transform.position = originPos + new Vector3(shake, 0f, 0f);
                    transform.localScale = new Vector3(1f - Mathf.Sin(t * Mathf.PI) * 0.08f, 1f + Mathf.Sin(t * Mathf.PI) * 0.06f, 1f);
                }

                yield return null;
            }

            transform.position = originPos;
            transform.localScale = Vector3.one;
            if (bodyRenderer != null)
            {
                bodyRenderer.color = baseBodyColor;
            }

            reactionCoroutine = null;
            StartWalkingOut();
        }

        private void UpdateWalkingTo(Vector3 target, Action onArrived)
        {
            Vector3 currentBase = new Vector3(transform.position.x, baseY, transform.position.z);
            Vector3 flatTarget = new Vector3(target.x, target.y, transform.position.z);

            float deltaX = flatTarget.x - currentBase.x;
            UpdateFacing(deltaX);

            Vector3 nextBase = Vector3.MoveTowards(currentBase, flatTarget, walkSpeed * Time.deltaTime);
            baseY = nextBase.y;

            walkTimer += Time.deltaTime;
            float bobY = Mathf.Abs(Mathf.Sin(walkTimer * walkBobFrequency)) * walkBobHeight;
            transform.position = new Vector3(nextBase.x, baseY + bobY, nextBase.z);

            if (Vector2.Distance(new Vector2(nextBase.x, nextBase.y), new Vector2(flatTarget.x, flatTarget.y)) <= 0.03f)
            {
                transform.position = flatTarget;
                baseY = flatTarget.y;
                onArrived?.Invoke();
            }
        }

        private void HandleArrivedAtSlot()
        {
            UpdateFacing(1f); // Menghadap kanan ke arah kasir
            SetPatienceVisible(true);

            if (queueSlotIndex == 0)
            {
                state = CustomerState.WaitingAtCounter;
                SetBubbleVisible(true);
                StartCoroutine(PopBubbleInRoutine());
                OnArrivedAtCounter?.Invoke(this);
            }
            else
            {
                state = CustomerState.Queued;
                SetBubbleVisible(false);
            }
        }

        private IEnumerator PopBubbleInRoutine()
        {
            Transform bubbleTr = bubbleRoot != null ? bubbleRoot : (bubbleRenderer != null ? bubbleRenderer.transform : null);
            if (bubbleTr == null) yield break;

            float elapsed = 0f;
            float duration = 0.22f;

            while (elapsed < duration && bubbleTr != null)
            {
                elapsed += Time.deltaTime;
                float s = LapakStyle.EaseOutBack(elapsed / duration, 1.9f);
                bubbleTr.localScale = new Vector3(s, s, 1f);
                yield return null;
            }

            if (bubbleTr != null)
            {
                bubbleTr.localScale = Vector3.one;
            }
        }

        private void StartWalkingOut()
        {
            state = CustomerState.WalkingOut;
            walkTimer = 0f;
            SetBubbleVisible(false);
            SetPatienceVisible(false);
            UpdateFacing(exitPosition.x - transform.position.x);
        }

        private void HandleReachedExit()
        {
            OnExited?.Invoke(this);
        }

        private void UpdatePatience(float drainMultiplier)
        {
            if (isPatienceFrozen) return;

            remainingPatience -= Time.deltaTime * drainMultiplier;
            float ratio = PatienceRatio;
            UpdatePatienceBarVisual(ratio);

            // Efek warning halus saat kesabaran < 28%
            if (ratio < 0.28f && patienceBarRoot != null)
            {
                pulseTimer += Time.deltaTime * 16f;
                float shakeX = Mathf.Sin(pulseTimer) * 0.04f;
                patienceBarRoot.localPosition = patienceBarOffset + new Vector3(shakeX, 0f, 0f);
            }
            else if (patienceBarRoot != null)
            {
                patienceBarRoot.localPosition = patienceBarOffset;
            }

            if (remainingPatience <= 0f)
            {
                OnPatienceExpired?.Invoke(this);
                CompleteOrder(false);
            }
        }

        private void CheckMouseClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame) return;
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null || hitCollider == null) return;

            Vector2 screenPos = Mouse.current.position.ReadValue();
            Vector3 worldPos = mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -mainCamera.transform.position.z));

            if (hitCollider.OverlapPoint(worldPos))
            {
                OnClicked?.Invoke(this);
            }
        }

        private void UpdateFacing(float dirX)
        {
            if (bodyRenderer == null || Mathf.Abs(dirX) <= 0.001f) return;

            bool movingLeft = dirX < 0f;
            bodyRenderer.flipX = movingLeft != defaultFacingLeft;
        }

        private void SetBubbleVisible(bool visible)
        {
            if (bubbleRoot != null)
            {
                bubbleRoot.gameObject.SetActive(visible);
            }
            else if (bubbleRenderer != null)
            {
                bubbleRenderer.gameObject.SetActive(visible);
            }
        }

        private void SetPatienceVisible(bool visible)
        {
            if (patienceBarRoot != null)
            {
                patienceBarRoot.gameObject.SetActive(visible);
            }
        }

        private void EnsureCollider()
        {
            hitCollider = GetComponent<Collider2D>();
            if (hitCollider == null)
            {
                BoxCollider2D box = gameObject.AddComponent<BoxCollider2D>();
                box.size = new Vector2(1.2f, 1.5f);
                hitCollider = box;
            }
        }

        private void EnsureVisuals(Sprite customerSprite, Sprite fallbackFishSprite, Color? tintOverride)
        {
            if (bodyRenderer == null)
            {
                bodyRenderer = GetComponent<SpriteRenderer>();
                if (bodyRenderer == null)
                {
                    bodyRenderer = gameObject.AddComponent<SpriteRenderer>();
                }
            }

            if (customerSprite != null)
            {
                bodyRenderer.sprite = customerSprite;
            }
            else if (bodyRenderer.sprite == null)
            {
                runtimeBodySprite = CreateSolidSprite(24, 34, Color.white, 24f);
                bodyRenderer.sprite = runtimeBodySprite;
            }

            baseBodyColor = tintOverride ?? new Color(0.95f, 0.78f, 0.58f, 1f);
            if (customerSprite != null && !tintOverride.HasValue)
            {
                baseBodyColor = Color.white;
            }
            bodyRenderer.color = baseBodyColor;
            bodyRenderer.sortingOrder = 2;

            // Gelembung pesanan (root terpisah agar background bisa melebar tanpa merenggangkan ikon ikan)
            if (bubbleRenderer == null)
            {
                GameObject rootObj = new GameObject("OrderBubbleRoot");
                rootObj.transform.SetParent(transform, false);
                rootObj.transform.localPosition = bubbleOffset;
                bubbleRoot = rootObj.transform;

                GameObject bubbleBgObj = new GameObject("BubbleBg");
                bubbleBgObj.transform.SetParent(bubbleRoot, false);
                bubbleBgObj.transform.localPosition = Vector3.zero;
                bubbleRenderer = bubbleBgObj.AddComponent<SpriteRenderer>();
                bubbleRenderer.sortingOrder = bodyRenderer.sortingOrder + 4;
                runtimeBubbleSprite = CreateRoundedBoxSprite(48, 28, new Color(0.98f, 0.99f, 1f, 0.96f), new Color(0.14f, 0.22f, 0.32f, 1f), 28f);
                bubbleRenderer.sprite = runtimeBubbleSprite;

                GameObject iconGroup = new GameObject("OrderIcons");
                iconGroup.transform.SetParent(bubbleRoot, false);
                iconGroup.transform.localPosition = Vector3.zero;
                orderIconsContainer = iconGroup.transform;
            }
            else if (bubbleRoot == null)
            {
                bubbleRoot = bubbleRenderer.transform;
            }

            if (fallbackFishSprite == null && runtimeFishPlaceholder == null)
            {
                runtimeFishPlaceholder = CreateSolidSprite(16, 16, new Color(0.35f, 0.75f, 0.95f, 1f), 16f);
            }

            // Bar kesabaran
            if (patienceFillTransform == null)
            {
                runtimeBarSprite = CreateSolidSprite(16, 4, Color.white, 16f);

                GameObject barBg = new GameObject("PatienceBarBg");
                barBg.transform.SetParent(transform, false);
                barBg.transform.localPosition = patienceBarOffset;
                barBg.transform.localScale = new Vector3(patienceBarWidth, 0.65f, 1f);
                patienceBarRoot = barBg.transform;

                SpriteRenderer bgRenderer = barBg.AddComponent<SpriteRenderer>();
                bgRenderer.sprite = runtimeBarSprite;
                bgRenderer.color = new Color(0.10f, 0.14f, 0.20f, 0.92f);
                bgRenderer.sortingOrder = bodyRenderer.sortingOrder + 4;

                GameObject barFill = new GameObject("PatienceBarFill");
                barFill.transform.SetParent(barBg.transform, false);
                barFill.transform.localPosition = Vector3.zero;
                patienceFillTransform = barFill.transform;

                patienceFillRenderer = barFill.AddComponent<SpriteRenderer>();
                patienceFillRenderer.sprite = runtimeBarSprite;
                patienceFillRenderer.sortingOrder = bgRenderer.sortingOrder + 1;
            }
        }

        private void RebuildOrderBubbleIcons()
        {
            if (bubbleRenderer == null) return;

            if (orderIconsContainer == null)
            {
                GameObject iconGroup = new GameObject("OrderIcons");
                iconGroup.transform.SetParent(bubbleRenderer.transform, false);
                iconGroup.transform.localPosition = Vector3.zero;
                orderIconsContainer = iconGroup.transform;
            }

            for (int i = 0; i < orderIconRenderers.Count; i++)
            {
                if (orderIconRenderers[i] != null)
                {
                    Destroy(orderIconRenderers[i].gameObject);
                }
            }
            orderIconRenderers.Clear();

            if (currentOrder == null || currentOrder.TotalFishCount == 0) return;

            List<Sprite> sprites = new List<Sprite>();
            for (int i = 0; i < currentOrder.items.Count; i++)
            {
                FishOrderItem item = currentOrder.items[i];
                if (item == null) continue;

                Sprite s = (item.fishData != null && item.fishData.icon != null)
                    ? item.fishData.icon
                    : (fallbackFishSpriteRef != null ? fallbackFishSpriteRef : runtimeFishPlaceholder);

                for (int q = 0; q < item.quantity; q++)
                {
                    sprites.Add(s);
                }
            }

            int count = Mathf.Clamp(sprites.Count, 1, 3);
            float spacing = count == 1 ? 0f : (count == 2 ? 0.64f : 0.58f);
            float bubbleWidthScale = count == 1 ? 0.72f : (count == 2 ? 1.12f : 1.48f);
            if (bubbleRenderer.transform != bubbleRoot)
            {
                bubbleRenderer.transform.localScale = new Vector3(bubbleWidthScale, 1f, 1f);
            }

            // Skala ikon ikan tetap proporsional 1:1
            float iconScale = count == 3 ? 0.50f : 0.56f;
            float startX = -spacing * (count - 1) * 0.5f;

            for (int i = 0; i < count; i++)
            {
                GameObject iconObj = new GameObject($"OrderFish_{i + 1}");
                iconObj.transform.SetParent(orderIconsContainer, false);
                iconObj.transform.localPosition = new Vector3(startX + i * spacing, 0f, 0f);
                iconObj.transform.localScale = new Vector3(iconScale, iconScale, 1f);

                SpriteRenderer sr = iconObj.AddComponent<SpriteRenderer>();
                sr.sprite = sprites[i];
                sr.sortingOrder = bubbleRenderer.sortingOrder + 2;
                orderIconRenderers.Add(sr);
            }
        }

        private void UpdatePatienceBarVisual(float ratio)
        {
            if (patienceFillTransform != null)
            {
                Vector3 scale = patienceFillTransform.localScale;
                scale.x = ratio;
                patienceFillTransform.localScale = scale;

                // Jaga rata kiri saat bar menyusut
                Vector3 localPos = patienceFillTransform.localPosition;
                localPos.x = -(1f - ratio) * 0.5f;
                patienceFillTransform.localPosition = localPos;
            }

            if (patienceFillRenderer != null)
            {
                Color lowColor = new Color(0.95f, 0.25f, 0.25f, 1f);
                Color midColor = new Color(0.98f, 0.78f, 0.22f, 1f);
                Color highColor = new Color(0.24f, 0.88f, 0.44f, 1f);

                patienceFillRenderer.color = ratio >= 0.5f
                    ? Color.Lerp(midColor, highColor, (ratio - 0.5f) * 2f)
                    : Color.Lerp(lowColor, midColor, ratio * 2f);
            }
        }

        private static Sprite CreateSolidSprite(int width, int height, Color color, float pixelsPerUnit)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color[] pixels = new Color[width * height];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = color;
            }

            tex.SetPixels(pixels);
            tex.Apply();

            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        }

        private static Sprite CreateRoundedBoxSprite(int width, int height, Color fill, Color border, float pixelsPerUnit)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color[] pixels = new Color[width * height];
            int corner = 3;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool inCornerCut =
                        (x < corner && y < corner && (x + y < corner)) ||
                        (x >= width - corner && y < corner && ((width - 1 - x) + y < corner)) ||
                        (x < corner && y >= height - corner && (x + (height - 1 - y) < corner)) ||
                        (x >= width - corner && y >= height - corner && ((width - 1 - x) + (height - 1 - y) < corner));

                    if (inCornerCut)
                    {
                        pixels[y * width + x] = Color.clear;
                        continue;
                    }

                    bool isBorder = x <= 1 || x >= width - 2 || y <= 1 || y >= height - 2;
                    pixels[y * width + x] = isBorder ? border : fill;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();

            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), pixelsPerUnit);
        }

        private static void DestroyRuntimeSprite(Sprite sprite)
        {
            if (sprite == null) return;
            if (sprite.texture != null) Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
