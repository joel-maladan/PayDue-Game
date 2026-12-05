using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Mengelola pop-up pesanan pelanggan di scene Lapak:
    /// menampilkan ikan permintaan, akuarium dengan ikan yang berenang dan bisa diseret,
    /// slot kresek (maksimal 1 ikan), tombol Serahkan, evaluasi bayaran, dan feedback hasil.
    /// </summary>
    public class OrderPopupUI : MonoBehaviour
    {
        [Header("Root Pop-up & Referensi UI")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private Image requestedFishIcon;
        [SerializeField] private Text requestedFishNameText;
        [SerializeField] private Transform aquariumGridContainer;
        [SerializeField] private DraggableFishIcon draggableFishPrefab;
        [SerializeField] private KresekDropSlot kresekSlot;
        [SerializeField] private Button submitButton;

        [Header("Pengaturan Akuarium Berenang")]
        [Tooltip("Ukuran tiap ikan yang berenang di dalam tangki pop-up")]
        [SerializeField] private Vector2 swimmingFishSize = new Vector2(84f, 84f);
        [Tooltip("Batas maksimal ikan per jenis yang ditampilkan berenang agar tangki tidak terlalu penuh")]
        [SerializeField, Min(1)] private int maxVisibleFishPerType = 12;

        [Header("Feedback Hasil")]
        [SerializeField] private Text feedbackText;
        [SerializeField, Min(0.5f)] private float feedbackDuration = 2f;
        [SerializeField] private Color matchFeedbackColor = new Color(0.25f, 0.9f, 0.4f, 1f);
        [SerializeField] private Color mismatchFeedbackColor = new Color(0.95f, 0.3f, 0.3f, 1f);

        [Header("Pengaturan Pembayaran")]
        [Tooltip("Bayaran kecil atau nol ketika ikan yang diserahkan tidak sesuai permintaan")]
        [SerializeField, Min(0)] private int wrongFishPayment = 0;
        [Tooltip("Harga cadangan jika aset FishData tidak ditemukan")]
        [SerializeField, Min(0)] private int fallbackFishPrice = 100;

        [Header("Database & Placeholder Visual")]
        [Tooltip("Daftar FishData untuk mengambil nama, sprite, dan harga jual ikan")]
        [SerializeField] private List<FishData> fishDatabase = new List<FishData>();
        [SerializeField] private Sprite placeholderSprite;

        private readonly List<DraggableFishIcon> spawnedIcons = new List<DraggableFishIcon>();
        private readonly Dictionary<string, FishData> fishLookup = new Dictionary<string, FishData>(StringComparer.OrdinalIgnoreCase);

        private Canvas parentCanvas;
        private Customer activeCustomer;
        private string fishInKresekId;
        private Sprite runtimeFallbackSprite;
        private Coroutine feedbackCoroutine;

        private void Awake()
        {
            parentCanvas = GetComponentInParent<Canvas>();
            BuildFishLookup();

            // Pastikan tidak ada LayoutGroup yang mengunci posisi ikan saat berenang
            if (aquariumGridContainer != null)
            {
                LayoutGroup layoutGroup = aquariumGridContainer.GetComponent<LayoutGroup>();
                if (layoutGroup != null)
                {
                    layoutGroup.enabled = false;
                }
            }

            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }

            if (feedbackText != null)
            {
                feedbackText.gameObject.SetActive(false);
            }

            if (kresekSlot != null)
            {
                kresekSlot.OnFishDropped += HandleFishDroppedToKresek;
                kresekSlot.ClearVisual();
            }

            if (submitButton != null)
            {
                submitButton.onClick.AddListener(HandleSubmitClicked);
                submitButton.interactable = false;
            }
        }

        private void Start()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnCustomerClicked += OpenPopup;
            }
        }

        private void OnDestroy()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnCustomerClicked -= OpenPopup;
            }

            if (kresekSlot != null)
            {
                kresekSlot.OnFishDropped -= HandleFishDroppedToKresek;
            }

            if (submitButton != null)
            {
                submitButton.onClick.RemoveListener(HandleSubmitClicked);
            }

            UnsubscribeActiveCustomer();

            if (runtimeFallbackSprite != null)
            {
                Destroy(runtimeFallbackSprite.texture);
                Destroy(runtimeFallbackSprite);
            }
        }

        /// <summary>
        /// Membuka pop-up pesanan untuk pelanggan yang diklik.
        /// </summary>
        public void OpenPopup(Customer customer)
        {
            if (customer == null) return;
            if (activeCustomer == customer && popupRoot != null && popupRoot.activeSelf) return;

            if (activeCustomer != null)
            {
                ClosePopupAndReturnFish();
            }

            activeCustomer = customer;
            activeCustomer.OnPatienceExpired += HandleActiveCustomerPatienceExpired;
            fishInKresekId = null;

            SetupRequestedFishVisual(customer);

            if (kresekSlot != null)
            {
                kresekSlot.ClearVisual();
            }

            UpdateSubmitButtonState();

            if (popupRoot != null)
            {
                popupRoot.SetActive(true);
                Canvas.ForceUpdateCanvases();
            }

            RefreshPopupAquarium();
        }

        private void HandleFishDroppedToKresek(DraggableFishIcon draggedIcon)
        {
            if (activeCustomer == null || AquariumManager.Instance == null || draggedIcon == null) return;

            string newFishId = draggedIcon.FishId;
            if (string.IsNullOrEmpty(newFishId)) return;

            // Jika ikan jenis yang sama diseret ulang, kembalikan visual ke tangki tanpa mengubah isi kresek
            if (string.Equals(fishInKresekId, newFishId, StringComparison.OrdinalIgnoreCase))
            {
                RemoveSpawnedIcon(draggedIcon);
                SpawnSwimmingFish(newFishId, 1);
                return;
            }

            // Kembalikan ikan lama dari kresek ke akuarium dan munculkan kembali untuk berenang
            string previousFishId = fishInKresekId;
            if (!string.IsNullOrEmpty(previousFishId))
            {
                AquariumManager.Instance.AddFish(previousFishId, 1);
                fishInKresekId = null;
            }

            // Ambil 1 ikan baru dari akuarium ke kresek
            if (AquariumManager.Instance.RemoveFish(newFishId, 1))
            {
                fishInKresekId = newFishId;
                FishData data = GetFishData(newFishId);
                string displayName = GetDisplayName(newFishId, data);
                Sprite sprite = GetFishSprite(data);

                if (kresekSlot != null)
                {
                    kresekSlot.SetFish(displayName, sprite);
                }

                // Hapus ikon yang baru saja masuk kresek; ikan lain tetap berenang mulus
                RemoveSpawnedIcon(draggedIcon);

                // Jika stok ikan baru masih lebih dari batas visual, tampilkan pengganti dari sisa stok
                int remainingOfNew = AquariumManager.Instance.GetFish(newFishId);
                if (CountSpawnedIcons(newFishId) < Mathf.Min(remainingOfNew, maxVisibleFishPerType))
                {
                    SpawnSwimmingFish(newFishId, 1);
                }

                // Munculkan kembali ikan lama yang dikembalikan ke akuarium
                if (!string.IsNullOrEmpty(previousFishId))
                {
                    int remainingOfOld = AquariumManager.Instance.GetFish(previousFishId);
                    if (CountSpawnedIcons(previousFishId) < Mathf.Min(remainingOfOld, maxVisibleFishPerType))
                    {
                        SpawnSwimmingFish(previousFishId, 1);
                    }
                }
            }
            else if (kresekSlot != null)
            {
                kresekSlot.ClearVisual();
            }

            UpdateSubmitButtonState();
        }

        private void HandleSubmitClicked()
        {
            if (activeCustomer == null || string.IsNullOrEmpty(fishInKresekId)) return;

            bool isMatch = string.Equals(fishInKresekId, activeCustomer.RequestedFishId, StringComparison.OrdinalIgnoreCase);
            int payment;

            if (isMatch)
            {
                FishData fishData = GetFishData(fishInKresekId) ?? activeCustomer.RequestedFish;
                payment = fishData != null ? Mathf.Max(0, fishData.sellPrice) : fallbackFishPrice;
                ShowFeedback($"SESUAI! +Rp{payment}", matchFeedbackColor);
            }
            else
            {
                payment = wrongFishPayment;
                ShowFeedback($"SALAH! +Rp{payment}", mismatchFeedbackColor);
            }

            if (payment > 0 && MoneyManager.Instance != null)
            {
                MoneyManager.Instance.AddMoney(payment);
            }

            // Ikan sudah dihapus dari AquariumManager saat masuk kresek; tidak dikembalikan
            fishInKresekId = null;

            Customer completedCustomer = activeCustomer;
            ClosePopupInternal();
            completedCustomer.CompleteOrder();
        }

        private void HandleActiveCustomerPatienceExpired(Customer customer)
        {
            if (customer != activeCustomer) return;
            ClosePopupAndReturnFish();
        }

        /// <summary>
        /// Menutup pop-up dan mengembalikan ikan di kresek (jika ada) ke akuarium.
        /// </summary>
        public void ClosePopupAndReturnFish()
        {
            if (!string.IsNullOrEmpty(fishInKresekId) && AquariumManager.Instance != null)
            {
                AquariumManager.Instance.AddFish(fishInKresekId, 1);
            }

            fishInKresekId = null;
            ClosePopupInternal();
        }

        private void ClosePopupInternal()
        {
            UnsubscribeActiveCustomer();
            ClearSpawnedIcons();

            if (kresekSlot != null)
            {
                kresekSlot.ClearVisual();
            }

            UpdateSubmitButtonState();

            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
        }

        private void UnsubscribeActiveCustomer()
        {
            if (activeCustomer != null)
            {
                activeCustomer.OnPatienceExpired -= HandleActiveCustomerPatienceExpired;
                activeCustomer = null;
            }
        }

        private void SetupRequestedFishVisual(Customer customer)
        {
            FishData requestedData = customer.RequestedFish ?? GetFishData(customer.RequestedFishId);

            if (requestedFishIcon != null)
            {
                Sprite sprite = GetFishSprite(requestedData);
                requestedFishIcon.sprite = sprite;
                requestedFishIcon.enabled = sprite != null;
            }

            if (requestedFishNameText != null)
            {
                requestedFishNameText.text = $"Pesanan: {GetDisplayName(customer.RequestedFishId, requestedData)}";
            }
        }

        private void RefreshPopupAquarium()
        {
            ClearSpawnedIcons();

            if (AquariumManager.Instance == null || aquariumGridContainer == null) return;

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;

                int visibleCount = Mathf.Min(stack.jumlah, maxVisibleFishPerType);
                for (int j = 0; j < visibleCount; j++)
                {
                    SpawnSwimmingFish(stack.idIkan, 1);
                }
            }
        }

        private void SpawnSwimmingFish(string fishId, int displayCount)
        {
            if (aquariumGridContainer == null) return;

            FishData data = GetFishData(fishId);
            DraggableFishIcon icon = CreateDraggableIcon();
            icon.Setup(fishId, displayCount, GetFishSprite(data), parentCanvas);
            icon.EnableSwimming(aquariumGridContainer as RectTransform, true);
            spawnedIcons.Add(icon);
        }

        private DraggableFishIcon CreateDraggableIcon()
        {
            if (draggableFishPrefab != null)
            {
                return Instantiate(draggableFishPrefab, aquariumGridContainer);
            }

            // Ikon ikan tanpa kotak kaku agar terlihat alami berenang di dalam akuarium
            GameObject root = new GameObject("SwimmingFish", typeof(RectTransform), typeof(CanvasGroup));
            root.transform.SetParent(aquariumGridContainer, false);
            RectTransform rootRect = root.GetComponent<RectTransform>();
            rootRect.sizeDelta = swimmingFishSize;

            GameObject iconObj = new GameObject("Icon", typeof(RectTransform), typeof(Image));
            iconObj.transform.SetParent(root.transform, false);
            RectTransform iconRect = iconObj.GetComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = Vector2.zero;
            iconRect.offsetMax = Vector2.zero;
            Image iconImage = iconObj.GetComponent<Image>();
            iconImage.preserveAspect = true;
            iconImage.raycastTarget = true;

            GameObject countObj = new GameObject("Count", typeof(RectTransform), typeof(Text));
            countObj.transform.SetParent(root.transform, false);
            RectTransform countRect = countObj.GetComponent<RectTransform>();
            countRect.anchorMin = new Vector2(0f, 0f);
            countRect.anchorMax = new Vector2(1f, 0f);
            countRect.pivot = new Vector2(0.5f, 0f);
            countRect.sizeDelta = new Vector2(0f, 20f);
            Text countText = countObj.GetComponent<Text>();
            countText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            countText.fontSize = 14;
            countText.alignment = TextAnchor.MiddleCenter;
            countText.color = Color.white;
            countText.raycastTarget = false;

            DraggableFishIcon draggable = root.AddComponent<DraggableFishIcon>();
            draggable.InitializeComponents(iconImage, countText);
            return draggable;
        }

        private void RemoveSpawnedIcon(DraggableFishIcon icon)
        {
            if (icon == null) return;
            spawnedIcons.Remove(icon);
            Destroy(icon.gameObject);
        }

        private int CountSpawnedIcons(string fishId)
        {
            int count = 0;
            for (int i = 0; i < spawnedIcons.Count; i++)
            {
                if (spawnedIcons[i] != null &&
                    string.Equals(spawnedIcons[i].FishId, fishId, StringComparison.OrdinalIgnoreCase))
                {
                    count++;
                }
            }
            return count;
        }

        private void UpdateSubmitButtonState()
        {
            if (submitButton != null)
            {
                submitButton.interactable = !string.IsNullOrEmpty(fishInKresekId);
            }
        }

        private void ShowFeedback(string message, Color color)
        {
            if (feedbackText == null) return;

            if (feedbackCoroutine != null)
            {
                StopCoroutine(feedbackCoroutine);
            }

            feedbackCoroutine = StartCoroutine(ShowFeedbackRoutine(message, color));
        }

        private IEnumerator ShowFeedbackRoutine(string message, Color color)
        {
            feedbackText.text = message;
            feedbackText.color = color;
            feedbackText.gameObject.SetActive(true);

            yield return new WaitForSeconds(feedbackDuration);

            feedbackText.gameObject.SetActive(false);
            feedbackCoroutine = null;
        }

        private void BuildFishLookup()
        {
            fishLookup.Clear();
            for (int i = 0; i < fishDatabase.Count; i++)
            {
                FishData data = fishDatabase[i];
                if (data == null) continue;

                string key = !string.IsNullOrWhiteSpace(data.fishId) ? data.fishId : data.name;
                if (!fishLookup.ContainsKey(key))
                {
                    fishLookup.Add(key, data);
                }
            }
        }

        private FishData GetFishData(string fishType)
        {
            if (string.IsNullOrEmpty(fishType)) return null;
            fishLookup.TryGetValue(fishType, out FishData data);
            return data;
        }

        private string GetDisplayName(string fishType, FishData data)
        {
            if (data != null && !string.IsNullOrWhiteSpace(data.fishName))
            {
                return data.fishName;
            }
            return fishType;
        }

        private Sprite GetFishSprite(FishData data)
        {
            if (data != null && data.icon != null) return data.icon;
            return GetPlaceholderSprite();
        }

        private Sprite GetPlaceholderSprite()
        {
            if (placeholderSprite != null) return placeholderSprite;

            if (runtimeFallbackSprite == null)
            {
                Texture2D tex = new Texture2D(16, 16, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point
                };
                Color[] pixels = new Color[16 * 16];
                Color fill = new Color(0.55f, 0.85f, 0.95f, 1f);
                for (int i = 0; i < pixels.Length; i++) pixels[i] = fill;
                tex.SetPixels(pixels);
                tex.Apply();

                runtimeFallbackSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 16f);
            }

            return runtimeFallbackSprite;
        }

        private void ClearSpawnedIcons()
        {
            for (int i = 0; i < spawnedIcons.Count; i++)
            {
                if (spawnedIcons[i] != null)
                {
                    Destroy(spawnedIcons[i].gameObject);
                }
            }
            spawnedIcons.Clear();
        }
    }
}
