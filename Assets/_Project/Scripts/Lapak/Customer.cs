using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Merepresentasikan satu pelanggan 2D side-view (ala Dave the Diver) di scene Lapak.
    /// Pelanggan berjalan masuk dari kiri menuju kasir, menunggu dengan gelembung pesanan
    /// dan bar kesabaran, lalu berjalan keluar setelah dilayani atau kesabarannya habis.
    /// </summary>
    public class Customer : MonoBehaviour
    {
        private enum CustomerState
        {
            WalkingIn,
            WaitingAtCounter,
            WalkingOut
        }

        [Header("Visual (Opsional - otomatis dibuat jika kosong)")]
        [SerializeField] private SpriteRenderer bodyRenderer;
        [SerializeField] private SpriteRenderer bubbleRenderer;
        [SerializeField] private SpriteRenderer orderIconRenderer;
        [SerializeField] private Transform patienceBarRoot;
        [SerializeField] private Transform patienceFillTransform;
        [SerializeField] private SpriteRenderer patienceFillRenderer;

        [Header("Pengaturan Gerak 2D Side-View")]
        [SerializeField, Min(0.5f)] private float walkSpeed = 3.5f;
        [SerializeField, Min(0f)] private float walkBobHeight = 0.08f;
        [SerializeField, Min(0f)] private float walkBobFrequency = 10f;
        [SerializeField] private bool defaultFacingLeft = false;

        [Header("Pengaturan Visual Placeholder")]
        [SerializeField] private Vector3 bubbleOffset = new Vector3(0f, 1.45f, 0f);
        [SerializeField] private Vector3 patienceBarOffset = new Vector3(0f, 0.92f, 0f);
        [SerializeField] private float patienceBarWidth = 1.2f;

        private FishData requestedFish;
        private float maxPatience = 15f;
        private float remainingPatience = 15f;
        private CustomerState state = CustomerState.WalkingIn;

        private Vector3 counterPosition;
        private Vector3 exitPosition;
        private float baseY;
        private float walkTimer;

        private Camera mainCamera;
        private Collider2D hitCollider;

        private Sprite runtimeBodySprite;
        private Sprite runtimeBubbleSprite;
        private Sprite runtimeFishPlaceholder;
        private Sprite runtimeBarSprite;

        public FishData RequestedFish => requestedFish;
        public string RequestedFishId => requestedFish != null
            ? (!string.IsNullOrWhiteSpace(requestedFish.fishId) ? requestedFish.fishId : requestedFish.name)
            : string.Empty;
        public float RemainingPatience => remainingPatience;
        public float MaxPatience => maxPatience;
        public bool IsWaitingAtCounter => state == CustomerState.WaitingAtCounter;

        public event Action<Customer> OnClicked;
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
                case CustomerState.WalkingIn:
                    UpdateWalkingTo(counterPosition, HandleArrivedAtCounter);
                    break;

                case CustomerState.WaitingAtCounter:
                    UpdatePatience();
                    CheckMouseClick();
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
        /// Menginisialisasi pelanggan dengan pesanan ikan, durasi kesabaran, serta titik kasir dan keluar.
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
            requestedFish = fish;
            maxPatience = Mathf.Max(0.1f, patienceDuration);
            remainingPatience = maxPatience;
            counterPosition = counterPos;
            exitPosition = exitPos;
            walkSpeed = Mathf.Max(0.5f, moveSpeed);
            baseY = transform.position.y;
            walkTimer = 0f;
            state = CustomerState.WalkingIn;

            EnsureVisuals(customerSprite, fallbackFishSprite);
            SetOrderUIVisible(false);
            UpdatePatienceBarVisual(1f);
            UpdateFacing(counterPosition.x - transform.position.x);
        }

        /// <summary>
        /// Dipanggil saat pesanan pelanggan selesai diserahkan agar pelanggan berjalan pergi.
        /// </summary>
        public void CompleteOrder()
        {
            if (state != CustomerState.WaitingAtCounter) return;

            OnOrderCompleted?.Invoke(this);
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

            if (Vector2.Distance(new Vector2(nextBase.x, nextBase.y), new Vector2(flatTarget.x, flatTarget.y)) <= 0.02f)
            {
                transform.position = flatTarget;
                baseY = flatTarget.y;
                onArrived?.Invoke();
            }
        }

        private void HandleArrivedAtCounter()
        {
            state = CustomerState.WaitingAtCounter;
            UpdateFacing(1f); // Menghadap ke kanan (ke arah kasir)
            SetOrderUIVisible(true);
        }

        private void StartWalkingOut()
        {
            state = CustomerState.WalkingOut;
            walkTimer = 0f;
            SetOrderUIVisible(false);
            UpdateFacing(exitPosition.x - transform.position.x);
        }

        private void HandleReachedExit()
        {
            OnExited?.Invoke(this);
        }

        private void UpdatePatience()
        {
            remainingPatience -= Time.deltaTime;
            float ratio = Mathf.Clamp01(remainingPatience / maxPatience);
            UpdatePatienceBarVisual(ratio);

            if (remainingPatience <= 0f)
            {
                OnPatienceExpired?.Invoke(this);
                StartWalkingOut();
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

        private void SetOrderUIVisible(bool visible)
        {
            if (bubbleRenderer != null)
            {
                bubbleRenderer.gameObject.SetActive(visible);
            }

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

        private void EnsureVisuals(Sprite customerSprite, Sprite fallbackFishSprite)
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
                runtimeBodySprite = CreateSolidSprite(24, 34, new Color(0.95f, 0.78f, 0.55f, 1f), 24f);
                bodyRenderer.sprite = runtimeBodySprite;
            }

            // Gelembung pesanan
            if (bubbleRenderer == null)
            {
                GameObject bubbleObj = new GameObject("OrderBubble");
                bubbleObj.transform.SetParent(transform, false);
                bubbleObj.transform.localPosition = bubbleOffset;
                bubbleRenderer = bubbleObj.AddComponent<SpriteRenderer>();
                bubbleRenderer.sortingOrder = bodyRenderer.sortingOrder + 1;
                runtimeBubbleSprite = CreateSolidSprite(24, 24, new Color(1f, 1f, 1f, 0.95f), 24f);
                bubbleRenderer.sprite = runtimeBubbleSprite;
            }

            // Ikon ikan di dalam gelembung
            if (orderIconRenderer == null)
            {
                GameObject iconObj = new GameObject("OrderFishIcon");
                iconObj.transform.SetParent(bubbleRenderer.transform, false);
                iconObj.transform.localPosition = Vector3.zero;
                iconObj.transform.localScale = new Vector3(0.65f, 0.65f, 1f);
                orderIconRenderer = iconObj.AddComponent<SpriteRenderer>();
                orderIconRenderer.sortingOrder = bubbleRenderer.sortingOrder + 1;
            }

            if (requestedFish != null && requestedFish.icon != null)
            {
                orderIconRenderer.sprite = requestedFish.icon;
            }
            else if (fallbackFishSprite != null)
            {
                orderIconRenderer.sprite = fallbackFishSprite;
            }
            else
            {
                runtimeFishPlaceholder = CreateSolidSprite(16, 16, new Color(0.35f, 0.75f, 0.95f, 1f), 16f);
                orderIconRenderer.sprite = runtimeFishPlaceholder;
            }

            // Bar kesabaran
            if (patienceFillTransform == null)
            {
                runtimeBarSprite = CreateSolidSprite(16, 4, Color.white, 16f);

                GameObject barBg = new GameObject("PatienceBarBg");
                barBg.transform.SetParent(transform, false);
                barBg.transform.localPosition = patienceBarOffset;
                barBg.transform.localScale = new Vector3(patienceBarWidth, 0.6f, 1f);
                patienceBarRoot = barBg.transform;
                SpriteRenderer bgRenderer = barBg.AddComponent<SpriteRenderer>();
                bgRenderer.sprite = runtimeBarSprite;
                bgRenderer.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);
                bgRenderer.sortingOrder = bodyRenderer.sortingOrder + 1;

                GameObject barFill = new GameObject("PatienceBarFill");
                barFill.transform.SetParent(barBg.transform, false);
                barFill.transform.localPosition = Vector3.zero;
                patienceFillTransform = barFill.transform;
                patienceFillRenderer = barFill.AddComponent<SpriteRenderer>();
                patienceFillRenderer.sprite = runtimeBarSprite;
                patienceFillRenderer.sortingOrder = bgRenderer.sortingOrder + 1;
            }
        }

        private void UpdatePatienceBarVisual(float ratio)
        {
            if (patienceFillTransform != null)
            {
                Vector3 scale = patienceFillTransform.localScale;
                scale.x = ratio;
                patienceFillTransform.localScale = scale;
            }

            if (patienceFillRenderer != null)
            {
                patienceFillRenderer.color = Color.Lerp(new Color(0.9f, 0.25f, 0.25f, 1f), new Color(0.25f, 0.85f, 0.4f, 1f), ratio);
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
