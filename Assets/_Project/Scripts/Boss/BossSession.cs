using UnityEngine;

namespace PayDue
{
    public enum BossOutcome
    {
        None,
        /// <summary>Boss tertangkap, ikan langka dijual.</summary>
        Captured,
        /// <summary>Oksigen habis dan kesempatan coba lagi sudah terpakai.</summary>
        OutOfChances,
    }

    /// <summary>
    /// Status sesi boss yang bertahan antar load scene: kesempatan coba lagi (maksimal sekali)
    /// dan hasil akhir yang dibaca scene Ending. Statis karena scene boss dimuat ulang saat mencoba lagi.
    /// </summary>
    public static class BossSession
    {
        private static bool pendingRetry;

        /// <summary>True jika scene boss yang sedang berjalan adalah percobaan ulang (kesempatan terakhir).</summary>
        public static bool IsRetry { get; private set; }

        /// <summary>Masih boleh mencoba lagi setelah kalah.</summary>
        public static bool HasRetryLeft => !IsRetry;

        public static BossOutcome Outcome { get; private set; }
        public static int MoneyBeforeBoss { get; private set; }
        public static int RareFishValue { get; private set; }
        public static int RentTarget { get; private set; } = 500;

        public static int TotalMoney => MoneyBeforeBoss + RareFishValue;
        public static bool RentPaid => Outcome == BossOutcome.Captured && TotalMoney >= RentTarget;

        /// <summary>Dipanggil sekali saat scene boss mulai (sebelum intro).</summary>
        public static void OnBossSceneStarted()
        {
            IsRetry = pendingRetry;
            pendingRetry = false;
            Outcome = BossOutcome.None;
        }

        /// <summary>Tandai bahwa load scene berikutnya adalah percobaan ulang.</summary>
        public static void RequestRetry() => pendingRetry = true;

        public static void SetResult(BossOutcome outcome, int moneyBefore, int rareFishValue, int rentTarget)
        {
            Outcome = outcome;
            MoneyBeforeBoss = Mathf.Max(0, moneyBefore);
            RareFishValue = Mathf.Max(0, rareFishValue);
            RentTarget = Mathf.Max(1, rentTarget);
        }

        /// <summary>Kosongkan semua status (Main Lagi dari Day 1).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset()
        {
            pendingRetry = false;
            IsRetry = false;
            Outcome = BossOutcome.None;
            MoneyBeforeBoss = 0;
            RareFishValue = 0;
            RentTarget = 500;
        }
    }
}
