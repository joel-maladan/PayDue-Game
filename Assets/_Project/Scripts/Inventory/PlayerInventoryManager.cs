using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Singleton persisten antar scene (DontDestroyOnLoad) yang menyimpan
    /// dua instance InventoryData: Bag (kapasitas terbatas) dan Chest (kapasitas lebih besar).
    /// </summary>
    public class PlayerInventoryManager : MonoBehaviour
    {
        public static PlayerInventoryManager Instance { get; private set; }

        [Header("Inventory Instances")]
        [Tooltip("Tas yang dibawa Acep saat menyelam di laut (kapasitas terbatas)")]
        [SerializeField] private InventoryData bag = new InventoryData(9);

        [Tooltip("Peti penyimpanan di darat/Lapak (kapasitas lebih besar)")]
        [SerializeField] private InventoryData chest = new InventoryData(50);

        [Header("Konfigurasi Fase Laut")]
        [Tooltip("Nama scene laut untuk otomatis menyimpan kondisi awal fase saat scene dimuat")]
        [SerializeField] private string seaSceneName = "Awal";

        private readonly List<FishStack> phaseStartBagSnapshot = new List<FishStack>();
        private readonly List<FishStack> phaseStartChestSnapshot = new List<FishStack>();

        public event Action OnBagFull;

        public InventoryData Bag => bag;
        public InventoryData Chest => chest;

        /// <summary>Total ikan di Bag + Chest.</summary>
        public int TotalFishCount => (bag != null ? bag.TotalCount : 0) + (chest != null ? chest.TotalCount : 0);

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
                SceneManager.sceneLoaded += OnSceneLoaded;
                CapturePhaseStartState();
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                SceneManager.sceneLoaded -= OnSceneLoaded;
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (!string.IsNullOrEmpty(seaSceneName) &&
                string.Equals(scene.name, seaSceneName, StringComparison.OrdinalIgnoreCase))
            {
                CapturePhaseStartState();
            }
        }

        /// <summary>
        /// Memicu event saat Bag penuh agar UI atau listener lain dapat menampilkan pesan "Tas penuh".
        /// </summary>
        public void NotifyBagFull()
        {
            OnBagFull?.Invoke();
        }

        /// <summary>
        /// Menyimpan snapshot isi Bag dan Chest pada awal fase laut.
        /// </summary>
        public void CapturePhaseStartState()
        {
            CopyItems(bag, phaseStartBagSnapshot);
            CopyItems(chest, phaseStartChestSnapshot);
        }

        /// <summary>
        /// Mengembalikan Bag dan Chest ke kondisi awal fase laut (misalnya saat oksigen habis dan fase laut diulang).
        /// </summary>
        public void ResetToPhaseStart()
        {
            RestoreItems(bag, phaseStartBagSnapshot);
            RestoreItems(chest, phaseStartChestSnapshot);
            Debug.Log("[PlayerInventoryManager] Bag dan Chest dikembalikan ke kondisi awal fase.");
        }

        /// <summary>
        /// Mengosongkan Bag, Chest, dan snapshot fase untuk memulai hari baru (Day 2, Day 3, dst.).
        /// </summary>
        public void ResetForNewDay()
        {
            bag.Clear();
            chest.Clear();
            phaseStartBagSnapshot.Clear();
            phaseStartChestSnapshot.Clear();
            Debug.Log("[PlayerInventoryManager] Bag dan Chest dikosongkan untuk hari baru.");
        }

        /// <summary>
        /// Memindahkan seluruh isi Bag ke Chest sejauh kapasitas Chest mencukupi.
        /// Mengembalikan total jumlah ikan yang berhasil dipindahkan.
        /// </summary>
        public int TransferAllBagToChest()
        {
            if (bag == null || chest == null) return 0;

            int totalMoved = 0;
            List<FishStack> snapshot = new List<FishStack>(bag.Items.Count);
            for (int i = 0; i < bag.Items.Count; i++)
            {
                FishStack stack = bag.Items[i];
                if (stack != null && stack.jumlah > 0)
                {
                    snapshot.Add(new FishStack(stack.idIkan, stack.jumlah));
                }
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                totalMoved += InventoryData.Transfer(bag, chest, snapshot[i].idIkan, snapshot[i].jumlah);
            }

            return totalMoved;
        }

        private static void CopyItems(InventoryData source, List<FishStack> destination)
        {
            destination.Clear();
            if (source == null) return;

            for (int i = 0; i < source.Items.Count; i++)
            {
                FishStack stack = source.Items[i];
                if (stack != null && stack.jumlah > 0)
                {
                    destination.Add(new FishStack(stack.idIkan, stack.jumlah));
                }
            }
        }

        private static void RestoreItems(InventoryData target, List<FishStack> snapshot)
        {
            if (target == null) return;

            target.Clear();
            for (int i = 0; i < snapshot.Count; i++)
            {
                FishStack stack = snapshot[i];
                if (stack != null && stack.jumlah > 0)
                {
                    target.Add(stack.idIkan, stack.jumlah);
                }
            }
        }
    }
}
