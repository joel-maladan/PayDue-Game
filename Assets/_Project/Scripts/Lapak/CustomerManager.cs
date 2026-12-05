using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace PayDue
{
    /// <summary>
    /// Daftar jenis ikan yang boleh diminta pelanggan pada hari tertentu.
    /// </summary>
    [Serializable]
    public class DayFishPool
    {
        [Min(1)] public int day = 1;
        public List<FishData> allowedFish = new List<FishData>();
    }

    /// <summary>
    /// Mengelola kemunculan pelanggan satu per satu secara 2D side-view di scene Lapak.
    /// Pelanggan masuk dari kiri menuju titik kasir, lalu berjalan keluar setelah selesai atau kesabaran habis.
    /// </summary>
    public class CustomerManager : MonoBehaviour
    {
        public static CustomerManager Instance { get; private set; }

        [Header("Pengaturan Shift & Pelanggan")]
        [Tooltip("Jumlah total pelanggan yang datang dalam satu hari/shift")]
        [SerializeField, Min(1)] private int customersPerDay = 5;
        [Tooltip("Durasi kesabaran tiap pelanggan (detik) saat menunggu di kasir")]
        [SerializeField, Min(1f)] private float patienceDuration = 15f;
        [Tooltip("Kecepatan jalan pelanggan dari pintu masuk ke kasir dan sebaliknya")]
        [SerializeField, Min(0.5f)] private float customerWalkSpeed = 3.5f;
        [Tooltip("Jeda sebelum pelanggan berikutnya masuk (detik)")]
        [SerializeField, Min(0f)] private float nextCustomerDelay = 0.5f;

        [Header("Titik Jalur 2D Side-View")]
        [Tooltip("Titik masuk pelanggan di sebelah kiri layar")]
        [SerializeField] private Transform entryPoint;
        [Tooltip("Titik berhenti pelanggan di depan meja kasir")]
        [SerializeField] private Transform counterPoint;
        [Tooltip("Titik keluar pelanggan setelah selesai atau pergi (default sama dengan kiri)")]
        [SerializeField] private Transform exitPoint;

        [Header("Visual Placeholder")]
        [SerializeField] private Customer customerPrefab;
        [SerializeField] private Sprite placeholderCustomerSprite;
        [SerializeField] private Sprite placeholderFishSprite;

        [Header("Daftar Ikan yang Boleh Diminta Per Hari")]
        [SerializeField] private List<DayFishPool> fishPoolsPerDay = new List<DayFishPool>();
        [Tooltip("Daftar cadangan jika hari aktif tidak ditemukan di fishPoolsPerDay")]
        [SerializeField] private List<FishData> defaultAllowedFish = new List<FishData>();

        [Header("Events (Inspector)")]
        [SerializeField] private UnityEvent onShiftFinished;

        private Customer currentCustomer;
        private int customersHandled;
        private bool shiftStarted;
        private bool shiftFinished;

        public Customer CurrentCustomer => currentCustomer;
        public int CustomersHandled => customersHandled;
        public int CustomersPerDay => customersPerDay;

        public event Action<Customer> OnCustomerClicked;
        public event Action OnShiftFinished;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            StartShift();
        }

        private void OnDestroy()
        {
            CleanupCurrentCustomer();
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Memulai shift pelanggan hari ini dan memanggil pelanggan pertama dari sisi kiri.
        /// </summary>
        public void StartShift()
        {
            if (shiftStarted) return;
            shiftStarted = true;
            shiftFinished = false;
            customersHandled = 0;

            SpawnNextCustomer();
        }

        private void SpawnNextCustomer()
        {
            if (shiftFinished) return;

            if (customersHandled >= customersPerDay)
            {
                FinishShift();
                return;
            }

            FishData orderedFish = PickRandomFishForToday();
            Vector3 startPos = entryPoint != null ? entryPoint.position : new Vector3(-9.5f, 0.3f, 0f);
            Vector3 stopPos = counterPoint != null ? counterPoint.position : new Vector3(1.2f, 0.3f, 0f);
            Vector3 leavePos = exitPoint != null ? exitPoint.position : startPos;

            if (customerPrefab != null)
            {
                currentCustomer = Instantiate(customerPrefab, startPos, Quaternion.identity);
            }
            else
            {
                GameObject customerObj = new GameObject($"Customer_{customersHandled + 1}");
                customerObj.transform.position = startPos;
                currentCustomer = customerObj.AddComponent<Customer>();
            }

            currentCustomer.OnClicked += HandleCustomerClicked;
            currentCustomer.OnExited += HandleCustomerExited;
            currentCustomer.Initialize(
                orderedFish,
                patienceDuration,
                stopPos,
                leavePos,
                customerWalkSpeed,
                placeholderCustomerSprite,
                placeholderFishSprite
            );
        }

        private void HandleCustomerClicked(Customer customer)
        {
            OnCustomerClicked?.Invoke(customer);
        }

        private void HandleCustomerExited(Customer customer)
        {
            CleanupCurrentCustomer();
            customersHandled++;

            if (customersHandled >= customersPerDay)
            {
                FinishShift();
            }
            else if (nextCustomerDelay > 0f)
            {
                Invoke(nameof(SpawnNextCustomer), nextCustomerDelay);
            }
            else
            {
                SpawnNextCustomer();
            }
        }

        private void FinishShift()
        {
            if (shiftFinished) return;
            shiftFinished = true;

            OnShiftFinished?.Invoke();
            onShiftFinished?.Invoke();
        }

        private FishData PickRandomFishForToday()
        {
            int currentDay = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            List<FishData> pool = null;

            for (int i = 0; i < fishPoolsPerDay.Count; i++)
            {
                DayFishPool entry = fishPoolsPerDay[i];
                if (entry != null && entry.day == currentDay && entry.allowedFish != null && entry.allowedFish.Count > 0)
                {
                    pool = entry.allowedFish;
                    break;
                }
            }

            if (pool == null || pool.Count == 0)
            {
                pool = defaultAllowedFish;
            }

            if (pool == null || pool.Count == 0) return null;

            int randomIndex = UnityEngine.Random.Range(0, pool.Count);
            return pool[randomIndex];
        }

        private void CleanupCurrentCustomer()
        {
            if (currentCustomer == null) return;

            currentCustomer.OnClicked -= HandleCustomerClicked;
            currentCustomer.OnExited -= HandleCustomerExited;
            Destroy(currentCustomer.gameObject);
            currentCustomer = null;
        }
    }
}
