using System;
using System.Collections.Generic;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Satu jenis ikan beserta jumlahnya di dalam pesanan pelanggan.
    /// </summary>
    [Serializable]
    public class FishOrderItem
    {
        public FishData fishData;
        public string fishId;
        public int quantity = 1;

        public FishOrderItem(FishData data, string id, int qty)
        {
            fishData = data;
            fishId = id;
            quantity = Mathf.Max(1, qty);
        }
    }

    /// <summary>
    /// Pesanan pelanggan yang dapat berisi 1 hingga 3 ikan (satu jenis atau kombinasi).
    /// </summary>
    [Serializable]
    public class CustomerOrder
    {
        public List<FishOrderItem> items = new List<FishOrderItem>();

        public int TotalFishCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i] != null) total += items[i].quantity;
                }
                return total;
            }
        }

        public FishData PrimaryFish => items.Count > 0 ? items[0].fishData : null;
        public string PrimaryFishId => items.Count > 0 ? items[0].fishId : string.Empty;

        public void AddFish(FishData data, string fishId, int count = 1)
        {
            if (string.IsNullOrWhiteSpace(fishId) || count <= 0) return;

            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].fishId, fishId, StringComparison.OrdinalIgnoreCase))
                {
                    items[i].quantity += count;
                    if (items[i].fishData == null && data != null)
                    {
                        items[i].fishData = data;
                    }
                    return;
                }
            }

            items.Add(new FishOrderItem(data, fishId, count));
        }

        public Dictionary<string, int> GetCountsByFishId()
        {
            Dictionary<string, int> map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < items.Count; i++)
            {
                FishOrderItem item = items[i];
                if (item == null || string.IsNullOrWhiteSpace(item.fishId) || item.quantity <= 0) continue;

                if (map.TryGetValue(item.fishId, out int existing))
                {
                    map[item.fishId] = existing + item.quantity;
                }
                else
                {
                    map[item.fishId] = item.quantity;
                }
            }
            return map;
        }

        /// <summary>
        /// Mengecek apakah daftar ID ikan yang dimasukkan ke kresek 100% cocok dengan pesanan (urutan bebas).
        /// </summary>
        public bool Matches(IReadOnlyList<string> submittedFishIds)
        {
            if (submittedFishIds == null || submittedFishIds.Count != TotalFishCount)
            {
                return false;
            }

            Dictionary<string, int> expected = GetCountsByFishId();
            for (int i = 0; i < submittedFishIds.Count; i++)
            {
                string id = submittedFishIds[i];
                if (string.IsNullOrWhiteSpace(id)) return false;

                if (!expected.TryGetValue(id, out int remaining) || remaining <= 0)
                {
                    return false;
                }

                expected[id] = remaining - 1;
            }

            foreach (KeyValuePair<string, int> pair in expected)
            {
                if (pair.Value != 0) return false;
            }

            return true;
        }

        public int CalculateTotalBasePrice(Func<string, FishData> lookup, int fallbackPrice)
        {
            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                FishOrderItem item = items[i];
                if (item == null || item.quantity <= 0) continue;

                FishData data = item.fishData ?? lookup?.Invoke(item.fishId);
                int price = data != null ? Mathf.Max(0, data.sellPrice) : fallbackPrice;
                total += price * item.quantity;
            }
            return total;
        }

        public List<FishData> ExpandFishList(Func<string, FishData> lookup)
        {
            List<FishData> expanded = new List<FishData>();
            for (int i = 0; i < items.Count; i++)
            {
                FishOrderItem item = items[i];
                if (item == null) continue;

                FishData data = item.fishData ?? lookup?.Invoke(item.fishId);
                for (int q = 0; q < item.quantity; q++)
                {
                    expanded.Add(data);
                }
            }
            return expanded;
        }
    }

    /// <summary>
    /// Pengaturan eskalasi jumlah ikan pesanan dan ritme Selo vs Jam Ramai per hari.
    /// </summary>
    [Serializable]
    public class DayWaveSettings
    {
        [Min(1)] public int day = 1;
        [Range(1, 3)] public int minOrderFish = 1;
        [Range(1, 3)] public int maxOrderFish = 2;

        [Header("Ritme Selo vs Jam Ramai")]
        [Min(1)] public int calmMaxQueue = 1;
        [Min(1)] public int rushMaxQueue = 2;
        [Min(0.4f)] public float calmSpawnDelay = 2.0f;
        [Min(0.2f)] public float rushSpawnDelay = 0.7f;
        [Min(3f)] public float calmDuration = 14f;
        [Min(3f)] public float rushDuration = 12f;

        [Header("Kesabaran Pelanggan")]
        [Min(3f)] public float patienceDuration = 12f;
        [Range(0.1f, 1f)] public float queuedPatienceRate = 0.45f;

        public static DayWaveSettings CreateDefaultForDay(int dayNumber)
        {
            switch (dayNumber)
            {
                case 1:
                    return new DayWaveSettings
                    {
                        day = 1,
                        minOrderFish = 1,
                        maxOrderFish = 2,
                        calmMaxQueue = 1,
                        rushMaxQueue = 2,
                        calmSpawnDelay = 2.0f,
                        rushSpawnDelay = 0.85f,
                        calmDuration = 14f,
                        rushDuration = 11f,
                        patienceDuration = 12f,
                        queuedPatienceRate = 0.45f
                    };

                case 2:
                    return new DayWaveSettings
                    {
                        day = 2,
                        minOrderFish = 1,
                        maxOrderFish = 3,
                        calmMaxQueue = 1,
                        rushMaxQueue = 3,
                        calmSpawnDelay = 1.6f,
                        rushSpawnDelay = 0.65f,
                        calmDuration = 11f,
                        rushDuration = 14f,
                        patienceDuration = 10.5f,
                        queuedPatienceRate = 0.55f
                    };

                default:
                    return new DayWaveSettings
                    {
                        day = Mathf.Max(3, dayNumber),
                        minOrderFish = 2,
                        maxOrderFish = 3,
                        calmMaxQueue = 1,
                        rushMaxQueue = 3,
                        calmSpawnDelay = 1.3f,
                        rushSpawnDelay = 0.5f,
                        calmDuration = 8.5f,
                        rushDuration = 16f,
                        patienceDuration = 9f,
                        queuedPatienceRate = 0.65f
                    };
            }
        }
    }

    /// <summary>
    /// Statistik shift harian untuk ditampilkan pada Panel Ringkasan Tutup Toko.
    /// </summary>
    [Serializable]
    public class ShiftStats
    {
        public int startMoney;
        public int customersServed;
        public int customersWrong;
        public int customersExpired;
        public int fishSalesTotal;
        public int tipBonusTotal;
        public int penaltyTotal;
        public int currentStreak;
        public int bestStreak;

        public int NetDayEarnings => fishSalesTotal + tipBonusTotal - penaltyTotal;

        public void Reset(int currentMoney)
        {
            startMoney = currentMoney;
            customersServed = 0;
            customersWrong = 0;
            customersExpired = 0;
            fishSalesTotal = 0;
            tipBonusTotal = 0;
            penaltyTotal = 0;
            currentStreak = 0;
            bestStreak = 0;
        }
    }

    /// <summary>
    /// Palet warna terpusat & fungsi easing ala Balatro untuk UI Lapak Acep.
    /// </summary>
    public static class LapakStyle
    {
        // Panel & Surface
        public static readonly Color HudBackground = new Color(0.06f, 0.11f, 0.17f, 0.92f);
        public static readonly Color HudPill = new Color(0.11f, 0.19f, 0.28f, 0.95f);
        public static readonly Color CounterFrame = new Color(0.10f, 0.16f, 0.23f, 0.98f);
        public static readonly Color CounterInner = new Color(0.13f, 0.21f, 0.30f, 1f);
        public static readonly Color TankWaterDeep = new Color(0.05f, 0.27f, 0.40f, 1f);
        public static readonly Color TankWaterSurface = new Color(0.32f, 0.78f, 0.92f, 0.42f);
        public static readonly Color TankSand = new Color(0.76f, 0.62f, 0.40f, 1f);
        public static readonly Color StockStripBg = new Color(0.07f, 0.14f, 0.21f, 0.88f);

        // Kresek & Interaction
        public static readonly Color KresekIdle = new Color(0.14f, 0.24f, 0.35f, 0.95f);
        public static readonly Color KresekHover = new Color(0.17f, 0.44f, 0.36f, 1f);
        public static readonly Color KresekSlotEmpty = new Color(0.09f, 0.16f, 0.24f, 0.9f);
        public static readonly Color KresekSlotFilled = new Color(0.17f, 0.31f, 0.44f, 1f);

        // Semantic Accents
        public static readonly Color ActionGreen = new Color(0.16f, 0.72f, 0.40f, 1f);
        public static readonly Color ActionGreenHover = new Color(0.22f, 0.82f, 0.48f, 1f);
        public static readonly Color ActionDisabled = new Color(0.24f, 0.31f, 0.38f, 0.85f);
        public static readonly Color CalmBadge = new Color(0.16f, 0.56f, 0.70f, 1f);
        public static readonly Color RushBadge = new Color(0.95f, 0.34f, 0.22f, 1f);
        public static readonly Color GoldAccent = new Color(1f, 0.82f, 0.26f, 1f);
        public static readonly Color SuccessMint = new Color(0.28f, 0.93f, 0.52f, 1f);
        public static readonly Color DangerRed = new Color(0.95f, 0.29f, 0.29f, 1f);

        // Text
        public static readonly Color TextPrimary = new Color(0.96f, 0.98f, 1f, 1f);
        public static readonly Color TextSecondary = new Color(0.68f, 0.80f, 0.90f, 1f);
        public static readonly Color TextDark = new Color(0.08f, 0.12f, 0.18f, 1f);

        public static float EaseOutBack(float t, float overshoot = 1.70158f)
        {
            t = Mathf.Clamp01(t);
            float c3 = overshoot + 1f;
            float p = t - 1f;
            return 1f + c3 * p * p * p + overshoot * p * p;
        }

        public static float EaseOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float p = 1f - t;
            return 1f - p * p * p;
        }

        public static float EaseInOutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;
        }
    }
}
