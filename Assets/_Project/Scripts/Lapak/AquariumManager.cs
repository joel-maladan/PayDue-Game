using System;
using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Singleton pengelola isi akuarium di scene Lapak.
    /// Memakai ulang struktur InventoryData untuk menyimpan daftar ikan per jenis,
    /// dan otomatis mengambil ikan dari Bag serta Chest saat scene Lapak dimuat.
    /// </summary>
    public class AquariumManager : MonoBehaviour
    {
        public static AquariumManager Instance { get; private set; }

        [Header("Data Akuarium")]
        [Tooltip("Penyimpanan ikan di akuarium menggunakan struktur InventoryData yang sudah ada")]
        [SerializeField] private InventoryData aquariumStorage = new InventoryData(999);

        [Header("Pengaturan Scene")]
        [Tooltip("Jika true, semua ikan dari Bag dan Chest otomatis dipindah ke akuarium saat Start")]
        [SerializeField] private bool importFromInventoryOnStart = true;

        public event Action OnAquariumChanged;

        public IReadOnlyList<FishStack> Items => aquariumStorage.Items;
        public int TotalFishCount => aquariumStorage.TotalCount;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                aquariumStorage.OnChanged += HandleStorageChanged;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            if (importFromInventoryOnStart)
            {
                ImportFromPlayerInventory();
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                aquariumStorage.OnChanged -= HandleStorageChanged;
                Instance = null;
            }
        }

        /// <summary>
        /// Mengambil seluruh ikan dari Bag dan Chest (PlayerInventoryManager) ke dalam akuarium.
        /// </summary>
        public void ImportFromPlayerInventory()
        {
            if (PlayerInventoryManager.Instance == null) return;

            ImportFrom(PlayerInventoryManager.Instance.Bag);
            ImportFrom(PlayerInventoryManager.Instance.Chest);
        }

        /// <summary>
        /// Mengembalikan jumlah ikan dengan jenis tertentu di akuarium.
        /// </summary>
        public int GetFish(string fishType)
        {
            return aquariumStorage.Count(fishType);
        }

        /// <summary>
        /// Overload GetFish menggunakan aset FishData.
        /// </summary>
        public int GetFish(FishData fishData)
        {
            return GetFish(GetFishId(fishData));
        }

        /// <summary>
        /// Mengurangi sejumlah ikan dengan jenis tertentu dari akuarium.
        /// </summary>
        public bool RemoveFish(string fishType, int amount = 1)
        {
            return aquariumStorage.Remove(fishType, amount);
        }

        /// <summary>
        /// Overload RemoveFish menggunakan aset FishData.
        /// </summary>
        public bool RemoveFish(FishData fishData, int amount = 1)
        {
            return RemoveFish(GetFishId(fishData), amount);
        }

        /// <summary>
        /// Mengecek apakah akuarium memiliki minimal satu ikan dengan jenis tertentu.
        /// </summary>
        public bool HasFish(string fishType)
        {
            return GetFish(fishType) > 0;
        }

        /// <summary>
        /// Overload HasFish menggunakan aset FishData.
        /// </summary>
        public bool HasFish(FishData fishData)
        {
            return HasFish(GetFishId(fishData));
        }

        /// <summary>
        /// Menambahkan ikan langsung ke akuarium (berguna untuk pengujian di Editor).
        /// </summary>
        public bool AddFish(string fishType, int amount = 1)
        {
            return aquariumStorage.Add(fishType, amount);
        }

        private void ImportFrom(InventoryData source)
        {
            if (source == null || source.Items.Count == 0) return;

            // Salin daftar agar aman saat Transfer mengubah source.Items
            List<FishStack> snapshot = new List<FishStack>(source.Items.Count);
            for (int i = 0; i < source.Items.Count; i++)
            {
                FishStack stack = source.Items[i];
                if (stack != null && stack.jumlah > 0)
                {
                    snapshot.Add(new FishStack(stack.idIkan, stack.jumlah));
                }
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                InventoryData.Transfer(source, aquariumStorage, snapshot[i].idIkan, snapshot[i].jumlah);
            }
        }

        private static string GetFishId(FishData fishData)
        {
            if (fishData == null) return string.Empty;
            return !string.IsNullOrWhiteSpace(fishData.fishId) ? fishData.fishId : fishData.name;
        }

        private void HandleStorageChanged()
        {
            OnAquariumChanged?.Invoke();
        }
    }
}
