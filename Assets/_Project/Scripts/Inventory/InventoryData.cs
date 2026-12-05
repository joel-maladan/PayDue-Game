using System;
using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Entri data satu jenis ikan beserta jumlahnya di dalam inventory.
    /// </summary>
    [Serializable]
    public class FishStack
    {
        public string idIkan;
        public int jumlah;

        public FishStack(string idIkan, int jumlah)
        {
            this.idIkan = idIkan;
            this.jumlah = jumlah;
        }
    }

    /// <summary>
    /// Sistem inventory berbasis data murni (tanpa UI).
    /// Menyimpan daftar (idIkan, jumlah) dengan kapasitas total maksimum.
    /// </summary>
    [Serializable]
    public class InventoryData
    {
        [Tooltip("Kapasitas maksimum total ikan yang dapat ditampung")]
        [SerializeField, Min(0)] private int maxCapacity = 10;

        [SerializeField] private List<FishStack> items = new List<FishStack>();

        public event Action OnChanged;

        public int MaxCapacity => maxCapacity;
        public IReadOnlyList<FishStack> Items => items;

        public int TotalCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null && items[i].jumlah > 0)
                    {
                        total += items[i].jumlah;
                    }
                }
                return total;
            }
        }

        public int RemainingCapacity => Mathf.Max(0, maxCapacity - TotalCount);
        public bool IsFull => TotalCount >= maxCapacity;

        public InventoryData() { }

        public InventoryData(int maxCapacity)
        {
            this.maxCapacity = Mathf.Max(0, maxCapacity);
        }

        /// <summary>
        /// Menambahkan sejumlah ikan ke inventory.
        /// Mengembalikan false jika inventory penuh atau sisa kapasitas tidak mencukupi.
        /// </summary>
        public bool Add(string idIkan, int jumlah)
        {
            if (string.IsNullOrWhiteSpace(idIkan) || jumlah <= 0) return false;
            if (RemainingCapacity < jumlah) return false;

            FishStack existing = FindStack(idIkan);
            if (existing != null)
            {
                existing.jumlah += jumlah;
            }
            else
            {
                items.Add(new FishStack(idIkan, jumlah));
            }

            OnChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Mengurangi sejumlah ikan dari inventory.
        /// Mengembalikan false jika ikan tidak ditemukan atau jumlah tidak mencukupi.
        /// </summary>
        public bool Remove(string idIkan, int jumlah)
        {
            if (string.IsNullOrWhiteSpace(idIkan) || jumlah <= 0) return false;

            int index = FindStackIndex(idIkan);
            if (index < 0) return false;

            FishStack stack = items[index];
            if (stack.jumlah < jumlah) return false;

            stack.jumlah -= jumlah;
            if (stack.jumlah <= 0)
            {
                items.RemoveAt(index);
            }

            OnChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Mengembalikan jumlah ikan dengan idIkan tertentu di inventory ini.
        /// </summary>
        public int Count(string idIkan)
        {
            if (string.IsNullOrWhiteSpace(idIkan)) return 0;

            FishStack stack = FindStack(idIkan);
            return stack != null ? stack.jumlah : 0;
        }

        /// <summary>
        /// Mengosongkan seluruh isi inventory.
        /// </summary>
        public void Clear()
        {
            if (items.Count == 0) return;
            items.Clear();
            OnChanged?.Invoke();
        }

        /// <summary>
        /// Memindahkan sejumlah ikan dari satu InventoryData ke InventoryData lain.
        /// Mengembalikan jumlah ikan yang berhasil dipindahkan.
        /// </summary>
        public static int Transfer(InventoryData dari, InventoryData ke, string idIkan, int jumlah)
        {
            if (dari == null || ke == null || dari == ke) return 0;
            if (string.IsNullOrWhiteSpace(idIkan) || jumlah <= 0) return 0;

            int available = dari.Count(idIkan);
            int space = ke.RemainingCapacity;
            int toMove = Mathf.Min(jumlah, available, space);

            if (toMove <= 0) return 0;

            if (!dari.Remove(idIkan, toMove)) return 0;

            if (!ke.Add(idIkan, toMove))
            {
                // Rollback jika gagal masuk ke tujuan
                dari.Add(idIkan, toMove);
                return 0;
            }

            return toMove;
        }

        private FishStack FindStack(string idIkan)
        {
            int idx = FindStackIndex(idIkan);
            return idx >= 0 ? items[idx] : null;
        }

        private int FindStackIndex(string idIkan)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != null && string.Equals(items[i].idIkan, idIkan, StringComparison.Ordinal))
                {
                    return i;
                }
            }
            return -1;
        }
    }
}
