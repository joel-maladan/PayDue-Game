using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace PayDue
{
    /// <summary>
    /// Daftar jenis ikan yang boleh diminta pelanggan pada hari tertentu (opsional/referensi).
    /// </summary>
    [Serializable]
    public class DayFishPool
    {
        [Min(1)] public int day = 1;
        public List<FishData> allowedFish = new List<FishData>();
    }

    /// <summary>
    /// Mengelola antrean pelanggan 1 jalur (kadang Selo, kadang Jam Ramai) di scene Lapak.
    /// Pesanan 1-3 ikan selalu mengikuti stok akuarium yang tersedia, dan toko baru tutup
    /// setelah semua ikan habis terjual (TotalFishCount == 0).
    /// </summary>
    public class CustomerManager : MonoBehaviour
    {
        public static CustomerManager Instance { get; private set; }

        [Header("Pengaturan Dasar & Ekonomi")]
        [Tooltip("Denda uang kecil saat kesabaran pelanggan habis (minimal uang tetap Rp0)")]
        [SerializeField, Min(0)] private int patienceExpiredPenalty = 20;
        [Tooltip("Rasio kesabaran minimum untuk mendapat Bonus Tip Cepat (0.5 = sisa >50%)")]
        [SerializeField, Range(0.1f, 0.9f)] private float quickServePatienceThreshold = 0.5f;
        [Tooltip("Persentase Bonus Tip Cepat dari total harga pesanan")]
        [SerializeField, Range(0f, 1f)] private float quickServeTipRatio = 0.25f;
        [Tooltip("Bonus tambahan per streak (mulai streak >= 2)")]
        [SerializeField, Min(0)] private int streakBonusPerStep = 10;

        [Header("Pengaturan Antrean & Gerak 2D")]
        [SerializeField, Min(0.5f)] private float customerWalkSpeed = 3.8f;
        [Tooltip("Jarak horizontal antar pelanggan dalam antrean 1 jalur")]
        [SerializeField, Min(0.8f)] private float queueSpacing = 1.95f;
        [SerializeField] private Transform entryPoint;
        [SerializeField] private Transform counterPoint;
        [SerializeField] private Transform exitPoint;

        [Header("Eskalasi Harian (Day 1-3: Selo vs Jam Ramai)")]
        [SerializeField] private List<DayWaveSettings> waveSettingsPerDay = new List<DayWaveSettings>();

        [Header("Pengujian Standalone di Editor")]
        [Tooltip("Jika scene Lapak dibuka langsung tanpa stok dari laut, isi ikan contoh agar bisa langsung diuji")]
        [SerializeField] private bool populateDemoStockIfEmptyInEditor = true;
        [SerializeField, Min(1)] private int demoStockCountPerFish = 4;

        [Header("Visual & Database Ikan")]
        [SerializeField] private Customer customerPrefab;
        [SerializeField] private Sprite placeholderCustomerSprite;
        [SerializeField] private Sprite placeholderFishSprite;
        [SerializeField] private List<DayFishPool> fishPoolsPerDay = new List<DayFishPool>();
        [SerializeField] private List<FishData> defaultAllowedFish = new List<FishData>();

        [Header("Events (Inspector)")]
        [SerializeField] private UnityEvent onShiftFinished;
        [SerializeField] private UnityEvent onRushHourStarted;

        private readonly List<Customer> activeQueue = new List<Customer>();
        private readonly List<Customer> leavingCustomers = new List<Customer>();
        private readonly Dictionary<string, FishData> fishLookup = new Dictionary<string, FishData>(StringComparer.OrdinalIgnoreCase);

        private DayWaveSettings activeDaySettings;
        private ShiftStats shiftStats = new ShiftStats();

        private bool shiftStarted;
        private bool shiftFinished;
        private bool isRushHour;
        private float waveTimer;
        private float spawnCooldown;
        private int totalCustomersSpawned;
        private int fishHeldInKresekCount;

        private static readonly Color[] CustomerTints =
        {
            new Color(0.96f, 0.78f, 0.58f, 1f),
            new Color(0.86f, 0.74f, 0.94f, 1f),
            new Color(0.72f, 0.90f, 0.80f, 1f),
            new Color(0.98f, 0.85f, 0.62f, 1f),
            new Color(0.75f, 0.84f, 0.96f, 1f)
        };

        public Customer CurrentCustomer => activeQueue.Count > 0 ? activeQueue[0] : null;
        public IReadOnlyList<Customer> ActiveQueue => activeQueue;
        public bool IsRushHour => isRushHour;
        public bool IsShiftFinished => shiftFinished;
        public ShiftStats Stats => shiftStats;
        public float QuickServeThreshold => quickServePatienceThreshold;
        public float QuickServeTipRatio => quickServeTipRatio;
        public int StreakBonusPerStep => streakBonusPerStep;
        public int PatienceExpiredPenalty => patienceExpiredPenalty;

        public event Action<Customer> OnCustomerClicked;
        public event Action<Customer> OnFrontCustomerChanged;
        public event Action<Customer, int> OnCustomerExpiredPenalty;
        public event Action<bool> OnRushStateChanged;
        public event Action<ShiftStats> OnStatsChanged;
        public event Action OnShiftFinished;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                BuildFishLookup();
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            // Jalankan di akhir frame Start pertama supaya AquariumManager sudah sempat import dari Bag+Chest
            StartCoroutine(BeginShiftAfterAquariumInit());
        }

        private System.Collections.IEnumerator BeginShiftAfterAquariumInit()
        {
            yield return null;
            StartShift();
        }

        private void Update()
        {
            if (!shiftStarted || shiftFinished) return;

            UpdateWaveCycle();
            UpdateQueueSpawning();
            CheckSoldOutCondition();
        }

        private void OnDestroy()
        {
            CleanupAllCustomers();
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Mendaftarkan database FishData tambahan dari komponen lain (mis. OrderPopupUI).
        /// </summary>
        public void RegisterFishDatabase(IEnumerable<FishData> database)
        {
            if (database == null) return;
            foreach (FishData data in database)
            {
                RegisterFishData(data);
            }
        }

        /// <summary>
        /// Memberi tahu jumlah ikan yang sedang berada di dalam kresek (belum diserahkan)
        /// agar kondisi Habis Terjual tidak terpicu sebelum kresek diserahkan.
        /// </summary>
        public void SetKresekHeldCount(int count)
        {
            fishHeldInKresekCount = Mathf.Max(0, count);
        }

        /// <summary>
        /// Memulai shift Lapak hari ini.
        /// </summary>
        public void StartShift()
        {
            if (shiftStarted) return;

            int currentDay = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1;
            activeDaySettings = GetWaveSettingsForDay(currentDay);

            int startMoney = MoneyManager.Instance != null ? MoneyManager.Instance.CurrentMoney : 0;
            shiftStats.Reset(startMoney);

#if UNITY_EDITOR
            if (populateDemoStockIfEmptyInEditor &&
                AquariumManager.Instance != null &&
                AquariumManager.Instance.TotalFishCount == 0)
            {
                PopulateDemoStock();
            }
#endif

            shiftStarted = true;
            shiftFinished = false;
            isRushHour = false;
            waveTimer = activeDaySettings.calmDuration;
            spawnCooldown = 0.25f;
            totalCustomersSpawned = 0;

            OnRushStateChanged?.Invoke(false);
            OnStatsChanged?.Invoke(shiftStats);

            if (AquariumManager.Instance != null && AquariumManager.Instance.TotalFishCount == 0)
            {
                FinishShift();
            }
        }

        /// <summary>
        /// Mencatat hasil penyerahan kresek dari workstation dan memperbarui statistik/streak.
        /// </summary>
        public void RecordHandoverResult(bool isMatch, int basePayment, int tipBonus)
        {
            if (isMatch)
            {
                shiftStats.customersServed++;
                shiftStats.fishSalesTotal += Mathf.Max(0, basePayment);
                shiftStats.tipBonusTotal += Mathf.Max(0, tipBonus);
                shiftStats.currentStreak++;
                if (shiftStats.currentStreak > shiftStats.bestStreak)
                {
                    shiftStats.bestStreak = shiftStats.currentStreak;
                }
            }
            else
            {
                shiftStats.customersWrong++;
                shiftStats.currentStreak = 0;
            }

            OnStatsChanged?.Invoke(shiftStats);
        }

        /// <summary>
        /// Dipanggil setelah kresek selesai diserahkan ke pelanggan paling depan.
        /// Memastikan pesanan pelanggan antrean belakang tetap cocok dengan stok tersisa.
        /// </summary>
        public void NotifyCustomerServed(Customer customer, bool satisfied)
        {
            if (customer == null) return;

            if (activeQueue.Remove(customer))
            {
                leavingCustomers.Add(customer);
                customer.CompleteOrder(satisfied);
                AdvanceRemainingQueue();
            }

            ReconcileQueuedOrdersWithStock();
            CheckSoldOutCondition();
        }

        public FishData LookupFishData(string fishId)
        {
            if (string.IsNullOrWhiteSpace(fishId)) return null;
            fishLookup.TryGetValue(fishId, out FishData data);
            return data;
        }

        private void UpdateWaveCycle()
        {
            if (activeDaySettings == null) return;

            waveTimer -= Time.deltaTime;
            if (waveTimer > 0f) return;

            isRushHour = !isRushHour;
            waveTimer = isRushHour ? activeDaySettings.rushDuration : activeDaySettings.calmDuration;

            OnRushStateChanged?.Invoke(isRushHour);
            if (isRushHour)
            {
                onRushHourStarted?.Invoke();
                // Segera panggil pelanggan tambahan saat Jam Ramai dimulai
                spawnCooldown = Mathf.Min(spawnCooldown, 0.25f);
            }
        }

        private void UpdateQueueSpawning()
        {
            if (activeDaySettings == null || AquariumManager.Instance == null) return;

            int desiredMaxQueue = isRushHour ? activeDaySettings.rushMaxQueue : activeDaySettings.calmMaxQueue;
            if (activeQueue.Count >= desiredMaxQueue) return;

            spawnCooldown -= Time.deltaTime;
            if (spawnCooldown > 0f) return;

            Dictionary<string, int> unreservedStock = BuildUnreservedStockMap();
            int unreservedTotal = SumValues(unreservedStock);
            if (unreservedTotal <= 0) return;

            SpawnCustomerForStock(unreservedStock);
            spawnCooldown = isRushHour ? activeDaySettings.rushSpawnDelay : activeDaySettings.calmSpawnDelay;
        }

        private void SpawnCustomerForStock(Dictionary<string, int> availableStock)
        {
            CustomerOrder order = BuildOrderFromStock(availableStock);
            if (order == null || order.TotalFishCount <= 0) return;

            int slotIndex = activeQueue.Count;
            Vector3 startPos = entryPoint != null ? entryPoint.position : new Vector3(-9.5f, 1.35f, 0f);
            Vector3 slotPos = GetQueueSlotPosition(slotIndex);
            Vector3 leavePos = exitPoint != null ? exitPoint.position : startPos;

            Customer customer;
            if (customerPrefab != null)
            {
                customer = Instantiate(customerPrefab, startPos, Quaternion.identity);
            }
            else
            {
                GameObject customerObj = new GameObject($"Customer_{totalCustomersSpawned + 1}");
                customerObj.transform.position = startPos;
                customer = customerObj.AddComponent<Customer>();
            }

            Color? tint = placeholderCustomerSprite == null
                ? CustomerTints[totalCustomersSpawned % CustomerTints.Length]
                : (Color?)null;

            totalCustomersSpawned++;

            customer.OnClicked += HandleCustomerClicked;
            customer.OnArrivedAtCounter += HandleCustomerArrivedAtCounter;
            customer.OnPatienceExpired += HandleCustomerPatienceExpired;
            customer.OnExited += HandleCustomerExited;

            customer.InitializeOrder(
                order,
                activeDaySettings.patienceDuration,
                activeDaySettings.queuedPatienceRate,
                slotIndex,
                slotPos,
                leavePos,
                customerWalkSpeed,
                placeholderCustomerSprite,
                placeholderFishSprite,
                tint
            );

            activeQueue.Add(customer);
            if (slotIndex == 0)
            {
                OnFrontCustomerChanged?.Invoke(customer);
            }
        }

        private CustomerOrder BuildOrderFromStock(Dictionary<string, int> availableStock)
        {
            int totalAvailable = SumValues(availableStock);
            if (totalAvailable <= 0) return null;

            int minFish = Mathf.Clamp(activeDaySettings != null ? activeDaySettings.minOrderFish : 1, 1, 3);
            int maxFish = Mathf.Clamp(activeDaySettings != null ? activeDaySettings.maxOrderFish : 2, minFish, 3);
            int desiredCount = Mathf.Min(totalAvailable, UnityEngine.Random.Range(minFish, maxFish + 1));

            // Salin map agar aman dikurangi saat memilih ikan
            Dictionary<string, int> workingStock = new Dictionary<string, int>(availableStock, StringComparer.OrdinalIgnoreCase);
            List<string> candidateKeys = new List<string>();
            CustomerOrder order = new CustomerOrder();

            for (int i = 0; i < desiredCount; i++)
            {
                candidateKeys.Clear();
                foreach (KeyValuePair<string, int> kv in workingStock)
                {
                    if (kv.Value > 0)
                    {
                        candidateKeys.Add(kv.Key);
                    }
                }

                if (candidateKeys.Count == 0) break;

                string chosenId = candidateKeys[UnityEngine.Random.Range(0, candidateKeys.Count)];
                workingStock[chosenId]--;
                order.AddFish(LookupFishData(chosenId), chosenId, 1);
            }

            return order;
        }

        private void HandleCustomerClicked(Customer customer)
        {
            OnCustomerClicked?.Invoke(customer);
        }

        private void HandleCustomerArrivedAtCounter(Customer customer)
        {
            if (activeQueue.Count > 0 && activeQueue[0] == customer)
            {
                OnFrontCustomerChanged?.Invoke(customer);
            }
        }

        private void HandleCustomerPatienceExpired(Customer customer)
        {
            if (customer == null) return;

            if (activeQueue.Remove(customer))
            {
                leavingCustomers.Add(customer);
                AdvanceRemainingQueue();
            }

            int actualPenalty = 0;
            if (patienceExpiredPenalty > 0 && MoneyManager.Instance != null)
            {
                actualPenalty = MoneyManager.Instance.DeductMoney(patienceExpiredPenalty);
            }

            shiftStats.customersExpired++;
            shiftStats.penaltyTotal += actualPenalty;
            shiftStats.currentStreak = 0;

            OnStatsChanged?.Invoke(shiftStats);
            OnCustomerExpiredPenalty?.Invoke(customer, actualPenalty);
        }

        private void HandleCustomerExited(Customer customer)
        {
            if (customer == null) return;

            activeQueue.Remove(customer);
            leavingCustomers.Remove(customer);
            CleanupCustomer(customer);

            CheckSoldOutCondition();
        }

        private void AdvanceRemainingQueue()
        {
            for (int i = 0; i < activeQueue.Count; i++)
            {
                activeQueue[i].AdvanceToSlot(i, GetQueueSlotPosition(i));
            }

            OnFrontCustomerChanged?.Invoke(CurrentCustomer);
        }

        /// <summary>
        /// Menjamin antrean belakang tidak meminta ikan yang stoknya sudah habis terbuang.
        /// </summary>
        private void ReconcileQueuedOrdersWithStock()
        {
            if (AquariumManager.Instance == null) return;

            Dictionary<string, int> stockSnapshot = GetCurrentAquariumStockMap();
            for (int i = 0; i < activeQueue.Count; i++)
            {
                Customer c = activeQueue[i];
                if (c == null || c.IsLeaving || c.IsBeingServed) continue;

                if (CanFulfillOrder(c.Order, stockSnapshot))
                {
                    SubtractOrderFromMap(c.Order, stockSnapshot);
                }
                else
                {
                    int remaining = SumValues(stockSnapshot);
                    if (remaining > 0)
                    {
                        CustomerOrder adjusted = BuildOrderFromStock(stockSnapshot);
                        if (adjusted != null && adjusted.TotalFishCount > 0)
                        {
                            c.ReplaceOrder(adjusted);
                            SubtractOrderFromMap(adjusted, stockSnapshot);
                        }
                    }
                    else
                    {
                        // Tidak ada ikan tersisa untuk pelanggan ini -> pulang sopan
                        activeQueue.RemoveAt(i);
                        i--;
                        leavingCustomers.Add(c);
                        c.CompleteOrder(true);
                    }
                }
            }

            AdvanceRemainingQueue();
        }

        private void CheckSoldOutCondition()
        {
            if (shiftFinished || !shiftStarted) return;

            int tankFish = AquariumManager.Instance != null ? AquariumManager.Instance.TotalFishCount : 0;
            if (tankFish <= 0 && fishHeldInKresekCount <= 0 && activeQueue.Count == 0 && leavingCustomers.Count == 0)
            {
                FinishShift();
            }
        }

        private void FinishShift()
        {
            if (shiftFinished) return;
            shiftFinished = true;

            OnShiftFinished?.Invoke();
            onShiftFinished?.Invoke();
        }

        private Vector3 GetQueueSlotPosition(int slotIndex)
        {
            Vector3 counterPos = counterPoint != null ? counterPoint.position : new Vector3(1.5f, 1.35f, 0f);
            return counterPos + new Vector3(-slotIndex * queueSpacing, 0f, 0f);
        }

        private Dictionary<string, int> GetCurrentAquariumStockMap()
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (AquariumManager.Instance == null) return map;

            IReadOnlyList<FishStack> items = AquariumManager.Instance.Items;
            for (int i = 0; i < items.Count; i++)
            {
                FishStack stack = items[i];
                if (stack == null || stack.jumlah <= 0) continue;

                if (map.TryGetValue(stack.idIkan, out int existing))
                {
                    map[stack.idIkan] = existing + stack.jumlah;
                }
                else
                {
                    map[stack.idIkan] = stack.jumlah;
                }
            }

            return map;
        }

        private Dictionary<string, int> BuildUnreservedStockMap()
        {
            Dictionary<string, int> map = GetCurrentAquariumStockMap();
            for (int i = 0; i < activeQueue.Count; i++)
            {
                Customer c = activeQueue[i];
                if (c == null || c.IsLeaving || c.Order == null) continue;
                SubtractOrderFromMap(c.Order, map);
            }
            return map;
        }

        private static bool CanFulfillOrder(CustomerOrder order, Dictionary<string, int> stock)
        {
            if (order == null || order.TotalFishCount <= 0) return false;
            Dictionary<string, int> needed = order.GetCountsByFishId();
            foreach (KeyValuePair<string, int> kv in needed)
            {
                if (!stock.TryGetValue(kv.Key, out int available) || available < kv.Value)
                {
                    return false;
                }
            }
            return true;
        }

        private static void SubtractOrderFromMap(CustomerOrder order, Dictionary<string, int> stock)
        {
            if (order == null) return;
            Dictionary<string, int> needed = order.GetCountsByFishId();
            foreach (KeyValuePair<string, int> kv in needed)
            {
                if (stock.TryGetValue(kv.Key, out int available))
                {
                    stock[kv.Key] = Mathf.Max(0, available - kv.Value);
                }
            }
        }

        private static int SumValues(Dictionary<string, int> map)
        {
            int sum = 0;
            foreach (KeyValuePair<string, int> kv in map)
            {
                sum += Mathf.Max(0, kv.Value);
            }
            return sum;
        }

        private DayWaveSettings GetWaveSettingsForDay(int dayNumber)
        {
            for (int i = 0; i < waveSettingsPerDay.Count; i++)
            {
                if (waveSettingsPerDay[i] != null && waveSettingsPerDay[i].day == dayNumber)
                {
                    return waveSettingsPerDay[i];
                }
            }
            return DayWaveSettings.CreateDefaultForDay(dayNumber);
        }

        private void BuildFishLookup()
        {
            fishLookup.Clear();
            for (int i = 0; i < defaultAllowedFish.Count; i++)
            {
                RegisterFishData(defaultAllowedFish[i]);
            }

            for (int i = 0; i < fishPoolsPerDay.Count; i++)
            {
                DayFishPool pool = fishPoolsPerDay[i];
                if (pool == null || pool.allowedFish == null) continue;
                for (int j = 0; j < pool.allowedFish.Count; j++)
                {
                    RegisterFishData(pool.allowedFish[j]);
                }
            }
        }

        private void RegisterFishData(FishData data)
        {
            if (data == null) return;
            string key = !string.IsNullOrWhiteSpace(data.fishId) ? data.fishId : data.name;
            if (!fishLookup.ContainsKey(key))
            {
                fishLookup.Add(key, data);
            }
        }

        private void PopulateDemoStock()
        {
            if (AquariumManager.Instance == null) return;

            int addedTypes = 0;
            foreach (KeyValuePair<string, FishData> kv in fishLookup)
            {
                if (kv.Value != null && !string.IsNullOrWhiteSpace(kv.Value.fishId))
                {
                    AquariumManager.Instance.AddFish(kv.Key, demoStockCountPerFish);
                    addedTypes++;
                    if (addedTypes >= 3) break;
                }
            }

            if (addedTypes == 0)
            {
                AquariumManager.Instance.AddFish("ikan_badut", demoStockCountPerFish);
                AquariumManager.Instance.AddFish("ikan_badut_ungu", Mathf.Max(2, demoStockCountPerFish - 1));
            }
        }

        private void CleanupCustomer(Customer customer)
        {
            if (customer == null) return;
            customer.OnClicked -= HandleCustomerClicked;
            customer.OnArrivedAtCounter -= HandleCustomerArrivedAtCounter;
            customer.OnPatienceExpired -= HandleCustomerPatienceExpired;
            customer.OnExited -= HandleCustomerExited;
            Destroy(customer.gameObject);
        }

        private void CleanupAllCustomers()
        {
            for (int i = 0; i < activeQueue.Count; i++)
            {
                CleanupCustomer(activeQueue[i]);
            }
            activeQueue.Clear();

            for (int i = 0; i < leavingCustomers.Count; i++)
            {
                CleanupCustomer(leavingCustomers[i]);
            }
            leavingCustomers.Clear();
        }
    }
}
