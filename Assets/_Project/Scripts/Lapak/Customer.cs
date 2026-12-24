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

        [Header("Pengaturan Gerak 2D Side-View")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 3.8f;
        [SerializeField, Min(0f)] private float walkBobHeight = 0.08f;
        [SerializeField, Min(0f)] private float walkBobFrequency = 10f;
        [SerializeField] private bool defaultFacingLeft = false;

        [Header("Bubble Pesanan (UI di Canvas, lihat LapakUISkin)")]
        [Tooltip("Perkiraan titik tengah bubble di dunia, dipakai untuk posisi efek pop skor.")]
        [SerializeField] private Vector3 bubbleOffset = new Vector3(0f, 1.55f, 0f);

        private CustomerOrder currentOrder;
        private float maxPatience = 16f;
        private float remainingPatience = 16f;
        private float queuedPatienceRate = 0.3f;
        private CustomerState state = CustomerState.WalkingToSlot;

        private int queueSlotIndex;
        private bool assignedToCounter;
        private Vector3 targetSlotPosition;
        private Vector3 exitPosition;
        private float baseY;
        private float walkTimer;
        private bool isPatienceFrozen;
        private bool isHandoverHighlighted;
        private Color baseBodyColor = Color.white;

        private Camera mainCamera;
        private Collider2D hitCollider;
        private OrderBubbleUI orderBubble;

        private Sprite runtimeBodySprite;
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
        public bool IsAssignedToCounter => assignedToCounter;

        /// <summary>Dipanggil CustomerManager: true = kursi konter (dilayani), false = antre di belakang.</summary>
        public void SetSeatAssignment(bool atCounter) { assignedToCounter = atCounter; }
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
            if (orderBubble != null)
            {
                Destroy(orderBubble.gameObject);
                orderBubble = null;
            }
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
            assignedToCounter = queueSlotIndex == 0;
            targetSlotPosition = slotPos;
            exitPosition = exitPos;
            walkSpeed = Mathf.Max(0.5f, moveSpeed);
            baseY = transform.position.y;
            walkTimer = 0f;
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
        /// Membekukan kesabaran begitu kresek dilepas ke pelanggan ini.
        /// </summary>
        public void FreezeForHandover()
        {
            if (state != CustomerState.WaitingAtCounter) return;
            SetHandoverHighlight(false);
            isPatienceFrozen = true;
            state = CustomerState.BeingServed;
        }

        /// <summary>Pelanggan sedang menunggu di konter dan bisa menerima kresek.</summary>
        public bool CanReceiveKresek => state == CustomerState.WaitingAtCounter;

        /// <summary>
        /// Apakah titik layar berada di atas badan pelanggan atau bubble pesanannya.
        /// </summary>
        public bool ContainsScreenPoint(Vector2 screenPos)
        {
            if (mainCamera == null) mainCamera = Camera.main;
            if (mainCamera == null) return false;

            Vector3 world = mainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -mainCamera.transform.position.z));
            if (hitCollider != null && hitCollider.OverlapPoint(world)) return true;

            return orderBubble != null && orderBubble.ContainsScreenPoint(screenPos);
        }

        /// <summary>
        /// Highlight saat kresek diseret di atas pelanggan: badan lebih terang, bubble membesar.
        /// Tidak membocorkan cocok/salah.
        /// </summary>
        public void SetHandoverHighlight(bool on)
        {
            if (isHandoverHighlighted == on) return;
            if (on && state != CustomerState.WaitingAtCounter) return;
            isHandoverHighlighted = on;

            if (bodyRenderer != null)
            {
                bodyRenderer.color = on ? Color.Lerp(baseBodyColor, Color.white, 0.45f) : baseBodyColor;
            }

            if (orderBubble != null)
            {
                orderBubble.SetHighlight(on);
            }
        }

        /// <summary>
        /// Menyelesaikan pesanan dengan reaksi senang/kecewa sebelum pelanggan berjalan keluar.
        /// </summary>
        public void CompleteOrder(bool satisfied = true)
        {
            if (state == CustomerState.WalkingOut) return;

            OnOrderCompleted?.Invoke(this);
            SetHandoverHighlight(false);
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

            if (assignedToCounter)
            {
                state = CustomerState.WaitingAtCounter;
                if (orderBubble != null) orderBubble.PopIn();
                OnArrivedAtCounter?.Invoke(this);
            }
            else
            {
                state = CustomerState.Queued;
                SetBubbleVisible(false);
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
            // Getar saat kesabaran tipis ditangani OrderBubbleUI
            UpdatePatienceBarVisual(PatienceRatio);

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
            if (orderBubble != null) orderBubble.SetBubbleVisible(visible);
        }

        private void SetPatienceVisible(bool visible)
        {
            if (orderBubble != null) orderBubble.SetBarVisible(visible);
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

            PixelLight2DManager.ApplyToSprite(bodyRenderer);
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

            // Bubble pesanan + bar kesabaran (UI Canvas, aset desain di LapakUISkin)
            if (orderBubble == null)
            {
                orderBubble = OrderBubbleUI.Create(transform);
            }
        }

        private void RebuildOrderBubbleIcons()
        {
            if (orderBubble != null)
            {
                orderBubble.SetOrder(currentOrder, fallbackFishSpriteRef);
            }
        }

        private void UpdatePatienceBarVisual(float ratio)
        {
            if (orderBubble != null)
            {
                orderBubble.SetPatience(ratio);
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

        private static void DestroyRuntimeSprite(Sprite sprite)
        {
            if (sprite == null) return;
            if (sprite.texture != null) Destroy(sprite.texture);
            Destroy(sprite);
        }
    }
}
