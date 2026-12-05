using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// UI dua panel untuk memindahkan ikan antara Bag dan Chest menggunakan InventoryData.Transfer.
    /// </summary>
    public class BagChestUI : MonoBehaviour
    {
        [Header("Root Panel")]
        [Tooltip("Panel utama yang menampung kedua panel (Bag & Chest)")]
        [SerializeField] private GameObject panelRoot;

        [Header("Panel Bag")]
        [SerializeField] private Transform bagContentContainer;
        [SerializeField] private Text bagCapacityText;

        [Header("Panel Chest")]
        [SerializeField] private Transform chestContentContainer;
        [SerializeField] private Text chestCapacityText;

        [Header("Prefab Item & Tombol Tutup")]
        [SerializeField] private ChestFishItemUI itemPrefab;
        [SerializeField] private Button closeButton;

        [Header("Database Visual Ikan (Opsional)")]
        [Tooltip("Daftar FishData untuk menampilkan nama & icon ikan (jika kosong, tampilkan idIkan)")]
        [SerializeField] private List<FishData> fishDatabase = new List<FishData>();

        [Header("Pengaturan Transfer")]
        [SerializeField, Min(1)] private int transferAmountPerClick = 1;

        [Header("Pengaturan Input Tutup")]
        [SerializeField] private Key interactKey = Key.E;
        [SerializeField] private Key closeKey = Key.Escape;

        [Header("Pengaturan Oksigen & Kontrol")]
        [Tooltip("Jika true (default), oksigen tetap berkurang saat UI terbuka. Jika false, oksigen berhenti sementara.")]
        [SerializeField] private bool drainOxygenWhileOpen = true;

        [Tooltip("Kunci gerak dan tembakan player saat UI Chest terbuka")]
        [SerializeField] private bool lockPlayerWhileOpen = true;

        private readonly List<ChestFishItemUI> spawnedBagItems = new List<ChestFishItemUI>();
        private readonly List<ChestFishItemUI> spawnedChestItems = new List<ChestFishItemUI>();
        private readonly Dictionary<string, FishData> fishLookup = new Dictionary<string, FishData>();

        private bool isOpen;
        private int openedFrame = -1;
        private PlayerMovement playerMovement;
        private HarpoonSystem harpoonSystem;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            BuildFishLookup();

            if (closeButton != null)
            {
                closeButton.onClick.AddListener(Close);
            }

            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }
        }

        private void OnDestroy()
        {
            if (closeButton != null)
            {
                closeButton.onClick.RemoveListener(Close);
            }

            UnregisterInventoryEvents();
            RestoreGameplayState();
        }

        private void Update()
        {
            if (!isOpen) return;
            if (Time.frameCount == openedFrame) return;

            if (Keyboard.current != null)
            {
                if (Keyboard.current[interactKey].wasPressedThisFrame ||
                    Keyboard.current[closeKey].wasPressedThisFrame)
                {
                    Close();
                }
            }
        }

        /// <summary>
        /// Membuka UI dua panel Bag dan Chest.
        /// </summary>
        public void Open()
        {
            if (isOpen) return;
            if (PlayerInventoryManager.Instance == null)
            {
                Debug.LogWarning("[BagChestUI] PlayerInventoryManager.Instance tidak ditemukan!");
                return;
            }

            isOpen = true;
            openedFrame = Time.frameCount;

            if (panelRoot != null)
            {
                panelRoot.SetActive(true);
            }

            RegisterInventoryEvents();
            RefreshUI();
            ApplyOpenGameplayState();
        }

        /// <summary>
        /// Menutup UI dua panel Bag dan Chest.
        /// </summary>
        public void Close()
        {
            if (!isOpen) return;
            isOpen = false;

            if (panelRoot != null)
            {
                panelRoot.SetActive(false);
            }

            UnregisterInventoryEvents();
            RestoreGameplayState();
        }

        public void RefreshUI()
        {
            if (PlayerInventoryManager.Instance == null) return;

            InventoryData bag = PlayerInventoryManager.Instance.Bag;
            InventoryData chest = PlayerInventoryManager.Instance.Chest;

            RefreshPanel(bag, bagContentContainer, bagCapacityText, spawnedBagItems, OnBagItemClicked);
            RefreshPanel(chest, chestContentContainer, chestCapacityText, spawnedChestItems, OnChestItemClicked);
        }

        private void RefreshPanel(
            InventoryData data,
            Transform container,
            Text capacityText,
            List<ChestFishItemUI> spawnedList,
            System.Action<string> onClick)
        {
            if (data == null) return;

            if (capacityText != null)
            {
                capacityText.text = $"{data.TotalCount}/{data.MaxCapacity}";
            }

            ClearSpawnedItems(spawnedList);

            if (container == null || itemPrefab == null) return;

            for (int i = 0; i < data.Items.Count; i++)
            {
                FishStack stack = data.Items[i];
                if (stack == null || stack.jumlah <= 0) continue;

                ChestFishItemUI itemUI = Instantiate(itemPrefab, container);
                itemUI.Setup(stack.idIkan, stack.jumlah, GetFishData(stack.idIkan), onClick);
                spawnedList.Add(itemUI);
            }
        }

        private void OnBagItemClicked(string idIkan)
        {
            if (PlayerInventoryManager.Instance == null) return;

            InventoryData.Transfer(
                PlayerInventoryManager.Instance.Bag,
                PlayerInventoryManager.Instance.Chest,
                idIkan,
                transferAmountPerClick
            );
        }

        private void OnChestItemClicked(string idIkan)
        {
            if (PlayerInventoryManager.Instance == null) return;

            InventoryData.Transfer(
                PlayerInventoryManager.Instance.Chest,
                PlayerInventoryManager.Instance.Bag,
                idIkan,
                transferAmountPerClick
            );
        }

        private void RegisterInventoryEvents()
        {
            if (PlayerInventoryManager.Instance == null) return;

            PlayerInventoryManager.Instance.Bag.OnChanged += RefreshUI;
            PlayerInventoryManager.Instance.Chest.OnChanged += RefreshUI;
        }

        private void UnregisterInventoryEvents()
        {
            if (PlayerInventoryManager.Instance == null) return;

            if (PlayerInventoryManager.Instance.Bag != null)
                PlayerInventoryManager.Instance.Bag.OnChanged -= RefreshUI;

            if (PlayerInventoryManager.Instance.Chest != null)
                PlayerInventoryManager.Instance.Chest.OnChanged -= RefreshUI;
        }

        private void ApplyOpenGameplayState()
        {
            if (!drainOxygenWhileOpen && OxygenSystem.Instance != null)
            {
                OxygenSystem.Instance.SetDrainPaused(true);
            }

            if (lockPlayerWhileOpen)
            {
                if (playerMovement == null) playerMovement = FindAnyObjectByType<PlayerMovement>();
                if (harpoonSystem == null) harpoonSystem = FindAnyObjectByType<HarpoonSystem>();

                if (playerMovement != null) playerMovement.enabled = false;
                if (harpoonSystem != null) harpoonSystem.enabled = false;
            }
        }

        private void RestoreGameplayState()
        {
            if (OxygenSystem.Instance != null)
            {
                OxygenSystem.Instance.SetDrainPaused(false);
            }

            if (lockPlayerWhileOpen)
            {
                if (playerMovement != null) playerMovement.enabled = true;
                if (harpoonSystem != null) harpoonSystem.enabled = true;
            }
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

        private FishData GetFishData(string idIkan)
        {
            if (string.IsNullOrEmpty(idIkan)) return null;
            fishLookup.TryGetValue(idIkan, out FishData data);
            return data;
        }

        private static void ClearSpawnedItems(List<ChestFishItemUI> list)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] != null)
                {
                    Destroy(list[i].gameObject);
                }
            }
            list.Clear();
        }
    }
}
