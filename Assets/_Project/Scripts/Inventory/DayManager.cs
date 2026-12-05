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

        public event Action<int> OnDayStarted;

        public int CurrentDay => currentDay;
        public int MaxDays => maxDays;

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

            if (currentDay == 2 || currentDay == 3)
            {
                PlayerInventoryManager.Instance?.ResetForNewDay();
            }

            OnDayStarted?.Invoke(currentDay);
            Debug.Log($"[DayManager] Day {currentDay} dimulai.");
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
