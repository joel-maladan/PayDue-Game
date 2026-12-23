using System;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Mengelola progres hari (Day 1, Day 2, Day 3).
    /// Saat Day 2 dan Day 3 dimulai, Bag dan Chest otomatis dikosongkan.
    /// </summary>
    public class DayManager : MonoBehaviour
    {
        public static DayManager Instance { get; private set; }

        [Header("Konfigurasi Hari")]
        [SerializeField, Min(1)] private int currentDay = 1;
        [SerializeField, Min(1)] private int maxDays = 3;

        [Header("Target Tangkapan Ikan per Hari")]
        [Tooltip("Elemen 0 = Day 1, elemen 1 = Day 2, dst. Hari tanpa entri memakai target bawaan SeaQuestHUD.")]
        [SerializeField] private int[] catchTargetPerDay = { 5, 7 };

        public event Action<int> OnDayStarted;

        /// <summary>True setelah shift Lapak hari ini selesai. Direset saat hari berganti; ikut bertahan antar scene.</summary>
        public bool HasSoldToday { get; private set; }

        public int CurrentDay => currentDay;
        public int MaxDays => maxDays;

        /// <summary>
        /// Target tangkapan ikan (Bag + Chest) untuk hari tertentu. False jika hari itu tidak punya target khusus.
        /// </summary>
        public bool TryGetCatchTarget(int day, out int target)
        {
            int i = day - 1;
            if (catchTargetPerDay != null && i >= 0 && i < catchTargetPerDay.Length && catchTargetPerDay[i] > 0)
            {
                target = catchTargetPerDay[i];
                return true;
            }

            target = 0;
            return false;
        }

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                DontDestroyOnLoad(gameObject);
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// Memulai hari tertentu. Pada Day 2 dan Day 3, Bag dan Chest dipastikan kosong.
        /// </summary>
        public void StartDay(int dayNumber)
        {
            currentDay = Mathf.Clamp(dayNumber, 1, maxDays);
            HasSoldToday = false;

            if (currentDay == 2 || currentDay == 3)
            {
                PlayerInventoryManager.Instance?.ResetForNewDay();
            }

            OnDayStarted?.Invoke(currentDay);
            Debug.Log($"[DayManager] Day {currentDay} dimulai.");
        }

        /// <summary>Dipanggil saat shift Lapak selesai (semua ikan terjual).</summary>
        public void MarkSoldToday()
        {
            HasSoldToday = true;
        }

        /// <summary>
        /// Berpindah ke hari berikutnya (Day 1 -> Day 2 -> Day 3).
        /// </summary>
        public void StartNextDay()
        {
            if (currentDay >= maxDays)
            {
                Debug.Log($"[DayManager] Sudah mencapai hari terakhir (Day {maxDays}).");
                return;
            }

            StartDay(currentDay + 1);
        }
    }
}
