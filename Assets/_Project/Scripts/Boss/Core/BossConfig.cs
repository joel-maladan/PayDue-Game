using System;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Satu serangan di dalam siklus: satu pola, atau kombo paling banyak 2 pola bersamaan.
    /// </summary>
    [Serializable]
    public class BossCycle
    {
        [Tooltip("Urutan serangan dalam siklus ini. Satu elemen = satu serangan (boleh kombo 2 pola).")]
        public BossPattern[] attacks = Array.Empty<BossPattern>();

        public BossCycle() { }

        public BossCycle(params BossPattern[] attacks)
        {
            this.attacks = attacks;
        }
    }

    /// <summary>
    /// Angka tuning per fase (Spec Lampiran "Angka tuning awal").
    /// </summary>
    [Serializable]
    public class BossPhaseConfig
    {
        [Header("Siklus Serangan")]
        [Tooltip("Jumlah serangan di siklus perkenalan pola baru fase ini (pola baru tampil sendirian).")]
        public int introCycleAttacks = 2;

        [Tooltip("Daftar siklus reguler, diputar berulang setelah siklus perkenalan. " +
                 "Selang-seling siklus tunggal dan kombo. Pola yang tidak tersedia di fase ini diabaikan, kombo dibatasi 2 pola.")]
        public BossCycle[] cycles = Array.Empty<BossCycle>();

        [Tooltip("Lama telegraph sebelum tiap serangan (detik).")]
        public float telegraphDuration = 0.8f;

        [Header("Bola Kipas")]
        public int fanBallCount = 5;
        [Tooltip("Sudut kipas (derajat).")]
        public float fanAngle = 60f;
        [Tooltip("Kecepatan bola (unit/detik).")]
        public float fanBallSpeed = 4f;

        [Header("Laser Menyapu")]
        [Tooltip("Sudut sapuan (derajat). Tidak dipakai di fase yang tidak punya laser.")]
        public float laserSweepAngle = 90f;
        [Tooltip("Durasi sapuan (detik).")]
        public float laserSweepDuration = 2f;

        [Header("Ledakan Delay")]
        public int blastCount = 3;
        [Tooltip("Jeda dari lingkaran target muncul sampai meledak (detik).")]
        public float blastDelay = 1f;
        [Tooltip("Jeda antar ledakan berurutan (detik).")]
        public float blastInterval = 0.4f;

        [Header("Lengah & Gauge")]
        [Tooltip("Lama jendela lengah setelah siklus selesai (detik). Dibekukan saat gauge.")]
        public float vulnerableDuration = 4f;
        [Tooltip("Jumlah segmen kelemahan fase ini.")]
        public int weaknessSegments = 3;
        [Tooltip("Lebar zona sukses gauge relatif ke dasar Hari 1 (1 = 100%).")]
        public float gaugeSuccessZone = 1f;
        [Tooltip("Kekuatan tarikan boss di gauge (1 = 1,0x).")]
        public float gaugePullStrength = 1f;

        [Header("Transisi Menuju Fase Ini")]
        [Tooltip("Jumlah gelembung oksigen yang muncul saat transisi menuju fase ini.")]
        public int oxygenBubbles = 0;
    }

    /// <summary>
    /// Konfigurasi boss Dark Abyss: semua angka tuning di satu tempat (Spec Lampiran).
    /// Dibaca oleh BossBrain dan nanti oleh modul pola, gauge, oksigen.
    /// </summary>
    [CreateAssetMenu(fileName = "BossConfig", menuName = "PayDue/Boss/Boss Config")]
    public class BossConfig : ScriptableObject
    {
        public const int PhaseCount = 3;

        [Tooltip("Tepat 3 elemen: index 0 = Fase 1, 1 = Fase 2, 2 = Fase 3.")]
        public BossPhaseConfig[] phases = CreateDefaultPhases();

        [Header("Transisi Fase")]
        [Tooltip("Lama jeda transisi antar fase (detik).")]
        public float transitionDuration = 2.5f;

        [Header("Serangan Balasan (gauge gagal)")]
        [Tooltip("Telegraph serangan balasan, lebih pendek dari biasa (detik).")]
        public float counterAttackTelegraph = 0.5f;

        [Header("Gauge Final (jala)")]
        public float finalGaugeSuccessZone = 0.5f;
        public float finalGaugePullStrength = 1.8f;

        [Header("Damage & Oksigen")]
        [Tooltip("Oksigen hilang per hit, porsi dari oksigen maksimum (0.15 = 15%).")]
        public float damagePercent = 0.15f;
        [Tooltip("Lama kebal setelah terkena (detik).")]
        public float invulnerableAfterHit = 1f;
        [Tooltip("Pengali laju drain oksigen dibanding Stage 1 (0.5 = 50%).")]
        public float oxygenDrainMultiplier = 0.5f;
        [Tooltip("Oksigen yang dipulihkan satu gelembung, porsi dari maksimum (0.25 = 25%).")]
        public float oxygenBubbleRestorePercent = 0.25f;

        [Header("Karang Pelindung")]
        [Tooltip("Jumlah hit sebelum karang hancur. Tidak pulih antar fase.")]
        public int coralHitPoints = 4;

        [Header("Hasil & Ending")]
        [Tooltip("Harga jual ikan langka (boss) yang ditambahkan ke uang sewa saat tertangkap.")]
        public int rareFishValue = 250;
        [Tooltip("Target sewa kontrakan untuk happy ending (dipakai jika MoneyManager tidak ada di scene).")]
        public int rentTarget = 500;

        [Header("Slow-mo Bidik (hanya scene boss)")]
        public float aimSlowMoMaxDuration = 1.5f;
        public float aimSlowMoCooldown = 3f;

        /// <summary>Konfigurasi fase (1..3). Nilai di luar rentang di-clamp.</summary>
        public BossPhaseConfig GetPhase(int phase)
        {
            if (phases == null || phases.Length == 0) phases = CreateDefaultPhases();
            int index = Mathf.Clamp(phase - 1, 0, phases.Length - 1);
            return phases[index];
        }

        /// <summary>Angka awal dari Spec Lampiran "Angka tuning awal".</summary>
        public static BossPhaseConfig[] CreateDefaultPhases()
        {
            const BossPattern Fan = BossPattern.FanBalls;
            const BossPattern Laser = BossPattern.SweepLaser;
            const BossPattern Blast = BossPattern.DelayedBlast;

            return new[]
            {
                // Fase 1: hanya bola kipas, 2 serangan per siklus.
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[] { new BossCycle(Fan, Fan) },
                    fanBallCount = 5, fanAngle = 60f, fanBallSpeed = 4f,
                    vulnerableDuration = 4f, weaknessSegments = 3,
                    gaugeSuccessZone = 1f, gaugePullStrength = 1f,
                    oxygenBubbles = 0,
                },
                // Fase 2: bola kipas + laser, 2–3 serangan. Kombo lalu tunggal, bergantian.
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[]
                    {
                        new BossCycle(Fan | Laser, Fan),
                        new BossCycle(Laser, Fan, Laser),
                    },
                    fanBallCount = 6, fanAngle = 70f, fanBallSpeed = 5f,
                    laserSweepAngle = 90f, laserSweepDuration = 2f,
                    vulnerableDuration = 3.5f, weaknessSegments = 3,
                    gaugeSuccessZone = 0.8f, gaugePullStrength = 1.3f,
                    oxygenBubbles = 1,
                },
                // Fase 3: semua pola, 3 serangan. Kombo lalu tunggal, bergantian.
                new BossPhaseConfig
                {
                    introCycleAttacks = 3,
                    cycles = new[]
                    {
                        new BossCycle(Fan | Blast, Laser, Fan | Laser),
                        new BossCycle(Fan, Blast, Laser),
                    },
                    fanBallCount = 7, fanAngle = 80f, fanBallSpeed = 6f,
                    laserSweepAngle = 90f, laserSweepDuration = 1.6f,
                    blastCount = 3, blastDelay = 1f, blastInterval = 0.4f,
                    vulnerableDuration = 3f, weaknessSegments = 3,
                    gaugeSuccessZone = 0.65f, gaugePullStrength = 1.6f,
                    oxygenBubbles = 2,
                },
            };
        }

        private void OnValidate()
        {
            if (phases == null || phases.Length != PhaseCount)
            {
                Debug.LogWarning($"[BossConfig] {name}: harus tepat {PhaseCount} fase.", this);
                return;
            }

            for (int p = 0; p < PhaseCount; p++)
            {
                BossPattern allowed = BossBrain.PatternsAvailableIn(p + 1);
                BossCycle[] cycles = phases[p].cycles;
                if (cycles == null) continue;

                for (int c = 0; c < cycles.Length; c++)
                {
                    if (cycles[c]?.attacks == null) continue;
                    foreach (BossPattern attack in cycles[c].attacks)
                    {
                        if ((attack & ~allowed) != 0)
                            Debug.LogWarning($"[BossConfig] Fase {p + 1} siklus {c + 1}: {attack} memuat pola yang belum tersedia di fase ini, akan diabaikan.", this);
                        if (BossBrain.CountPatterns(attack) > BossBrain.MaxSimultaneousPatterns)
                            Debug.LogWarning($"[BossConfig] Fase {p + 1} siklus {c + 1}: {attack} lebih dari {BossBrain.MaxSimultaneousPatterns} pola, akan dipotong.", this);
                    }
                }
            }
        }
    }
}
