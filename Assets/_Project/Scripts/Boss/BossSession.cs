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
        private static int pendingCheckpointPhase = 1;

        /// <summary>True jika scene boss yang sedang berjalan adalah percobaan ulang (kesempatan terakhir).</summary>
        public static bool IsRetry { get; private set; }

        /// <summary>Fase checkpoint tempat Acep respawn pada kesempatan terakhir (1..BossConfig.PhaseCount).</summary>
        public static int CheckpointPhase { get; private set; } = 1;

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
            CheckpointPhase = pendingRetry ? Mathf.Clamp(pendingCheckpointPhase, 1, BossConfig.PhaseCount) : 1;
            pendingRetry = false;
            pendingCheckpointPhase = 1;
            Outcome = BossOutcome.None;
        }

        /// <summary>Tandai bahwa load scene berikutnya adalah percobaan ulang dari checkpoint fase terakhir.</summary>
        public static void RequestRetry(int checkpointPhase = 1)
        {
            pendingRetry = true;
            pendingCheckpointPhase = Mathf.Clamp(checkpointPhase, 1, BossConfig.PhaseCount);
        }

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
            pendingCheckpointPhase = 1;
            IsRetry = false;
            CheckpointPhase = 1;
            Outcome = BossOutcome.None;
            MoneyBeforeBoss = 0;
            RareFishValue = 0;
            RentTarget = 500;
        }
    }
}
