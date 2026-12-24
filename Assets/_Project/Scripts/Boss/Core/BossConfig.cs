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
    /// Angka tuning per tahap (4 tahap: Atas -> Tengah -> Bawah -> Final Kepala).
    /// </summary>
    [Serializable]
    public class BossPhaseConfig
    {
        [Header("Siklus Serangan")]
        [Tooltip("Jumlah serangan di siklus perkenalan pola baru fase ini (pola baru tampil sendirian).")]
        public int introCycleAttacks = 2;

        [Tooltip("Daftar siklus reguler, diputar berulang setelah siklus perkenalan. " +
                 "Pola yang tidak tersedia di fase ini diabaikan, kombo dibatasi 2 pola.")]
        public BossCycle[] cycles = Array.Empty<BossCycle>();

        [Tooltip("Lama telegraph sebelum tiap serangan (detik).")]
        public float telegraphDuration = 1.0f;

        [Header("Bola Kipas")]
        public int fanBallCount = 7;
        [Tooltip("Sudut kipas (derajat).")]
        public float fanAngle = 72f;
        [Tooltip("Kecepatan bola (unit/detik).")]
        public float fanBallSpeed = 4.8f;

        [Header("Bullet Hell (Soul Knight)")]
        [Tooltip("Jumlah peluru per cincin 360°.")]
        public int radialRingCount = 14;
        [Tooltip("Jumlah gelombang cincin 360°.")]
        public int radialWaveCount = 2;
        [Tooltip("Kecepatan cincin 360°.")]
        public float radialSpeed = 4.2f;

        [Tooltip("Jumlah peluru kecil per volley MicroSwarm.")]
        public int microSwarmCount = 11;
        [Tooltip("Jumlah volley MicroSwarm.")]
        public int microSwarmWaves = 3;
        [Tooltip("Kecepatan peluru MicroSwarm.")]
        public float microSwarmSpeed = 6.2f;

        [Tooltip("Jumlah lengan spiral (2..4).")]
        public int spiralArms = 3;
        [Tooltip("Durasi spiral memancar (detik).")]
        public float spiralDuration = 2.2f;
        [Tooltip("Kecepatan bola spiral.")]
        public float spiralSpeed = 4.4f;

        [Tooltip("Jumlah cluster bola berputar.")]
        public int orbitClusterCount = 2;
        [Tooltip("Jumlah bola per cluster berputar.")]
        public int orbitBallsPerCluster = 4;
        [Tooltip("Kecepatan gerak pusat cluster.")]
        public float orbitMoveSpeed = 3.4f;

        [Tooltip("Jumlah burst Auto-Rifle (garis ancang-ancang + rentetan panjang).")]
        public int autoRifleBursts = 1;
        [Tooltip("Jumlah peluru per rentetan Auto-Rifle.")]
        public int autoRifleBullets = 11;
        [Tooltip("Kecepatan peluru Auto-Rifle.")]
        public float autoRifleSpeed = 10.5f;

        [Header("Laser Menyapu")]
        [Tooltip("Sudut sapuan (derajat).")]
        public float laserSweepAngle = 90f;
        [Tooltip("Durasi sapuan (detik).")]
        public float laserSweepDuration = 2f;

        [Header("Ledakan Delay")]
        public int blastCount = 3;
        [Tooltip("Jeda dari lingkaran target muncul sampai meledak (detik).")]
        public float blastDelay = 0.95f;
        [Tooltip("Jeda antar ledakan berurutan (detik).")]
        public float blastInterval = 0.35f;

        [Header("Lengah (Hades Hydra), Clicker & Gauge")]
        [Tooltip("Lama jendela lengah setelah siklus selesai (detik). Dibekukan saat clicker/gauge.")]
        public float vulnerableDuration = 3.8f;
        [Tooltip("Jumlah segmen kelemahan fase ini (2 = kiri+kanan tentakel atau 2 hit kepala).")]
        public int weaknessSegments = 2;
        [Tooltip("Isi progress bar per 1 klik pada fase ini (makin kecil = makin berat).")]
        public float clickerGainPerClick = 0.21f;
        [Tooltip("Laju surut progress bar per detik pada fase ini (makin besar = makin berat).")]
        public float clickerDecayRate = 0.14f;
        [Tooltip("Batas waktu clicker untuk menancapkan harpoon (detik nyata).")]
        public float clickerDuration = 2.8f;
        [Tooltip("Lebar zona sukses gauge relatif ke dasar Hari 1 (1 = 100%).")]
        public float gaugeSuccessZone = 1f;
        [Tooltip("Kekuatan tarikan boss di gauge (1 = 1,0x).")]
        public float gaugePullStrength = 1f;

        [Header("Transisi Menuju Fase Ini")]
        [Tooltip("Jumlah gelembung oksigen yang muncul saat transisi menuju fase ini.")]
        public int oxygenBubbles = 0;
    }

    /// <summary>
    /// Konfigurasi boss Dark Abyss: semua angka tuning 4 tahap di satu tempat.
    /// </summary>
    [CreateAssetMenu(fileName = "BossConfig", menuName = "PayDue/Boss/Boss Config")]
    public class BossConfig : ScriptableObject
    {
        public const int PhaseCount = 4;

        [Tooltip("Tepat 4 elemen: 0 = Tentakel Atas, 1 = Tentakel Tengah, 2 = Tentakel Bawah, 3 = Final Kepala.")]
        public BossPhaseConfig[] phases = CreateDefaultPhases();

        [Header("Transisi Fase")]
        [Tooltip("Lama jeda transisi antar fase (detik).")]
        public float transitionDuration = 2.2f;

        [Header("Clicker Bonus Saat Lengah (Hades Hydra)")]
        [Tooltip("Pengali isi bar per klik saat boss sedang Lengah (>1 lebih ringan).")]
        public float vulnerableClickerGainMultiplier = 1.25f;
        [Tooltip("Pengali laju surut bar saat boss sedang Lengah (<1 lebih pelan).")]
        public float vulnerableClickerDecayMultiplier = 0.55f;
        [Tooltip("Bonus waktu clicker saat boss sedang Lengah (detik).")]
        public float vulnerableClickerBonusTime = 0.6f;

        [Header("Serangan Balasan (clicker / gauge gagal)")]
        [Tooltip("Telegraph serangan balasan, lebih pendek dari biasa (detik).")]
        public float counterAttackTelegraph = 0.45f;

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

        /// <summary>Konfigurasi fase (1..4). Nilai di luar rentang di-clamp.</summary>
        public BossPhaseConfig GetPhase(int phase)
        {
            if (phases == null || phases.Length < PhaseCount) phases = CreateDefaultPhases();
            int index = Mathf.Clamp(phase - 1, 0, phases.Length - 1);
            return phases[index];
        }

        /// <summary>Angka awal 4 tahap (Atas -> Tengah -> Bawah -> Final Kepala) dengan 5 varian Soul Knight + Laser + Blast.</summary>
        public static BossPhaseConfig[] CreateDefaultPhases()
        {
            const BossPattern Fan = BossPattern.FanBalls;
            const BossPattern Micro = BossPattern.MicroSwarm;
            const BossPattern Radial = BossPattern.RadialBurst;
            const BossPattern Rifle = BossPattern.AutoRifleStream;
            const BossPattern Laser = BossPattern.SweepLaser;
            const BossPattern Spiral = BossPattern.SpiralVortex;
            const BossPattern Orbit = BossPattern.OrbitingOrbs;
            const BossPattern Blast = BossPattern.DelayedBlast;

            return new[]
            {
                // Tahap 1 — Tentakel Atas: brutal opener (Fan, MicroSwarm, 360 Radial, Auto-Rifle), clicker ringan (~5-6 klik).
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[]
                    {
                        new BossCycle(Fan, Micro, Radial),
                        new BossCycle(Rifle, Fan, Micro),
                    },
                    telegraphDuration = 0.95f,
                    fanBallCount = 7, fanAngle = 72f, fanBallSpeed = 4.6f,
                    radialRingCount = 12, radialWaveCount = 2, radialSpeed = 4.0f,
                    microSwarmCount = 10, microSwarmWaves = 3, microSwarmSpeed = 6.0f,
                    autoRifleBursts = 1, autoRifleBullets = 10, autoRifleSpeed = 9.5f,
                    vulnerableDuration = 4.0f, weaknessSegments = 2,
                    clickerGainPerClick = 0.21f, clickerDecayRate = 0.14f, clickerDuration = 2.8f,
                    gaugeSuccessZone = 1.0f, gaugePullStrength = 1.0f,
                    oxygenBubbles = 0,
                },
                // Tahap 2 — Tentakel Tengah: + Laser, Spiral Vortex, Orbiting Orbs; clicker sedang (~7-8 klik).
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[]
                    {
                        new BossCycle(Spiral, Orbit, Laser),
                        new BossCycle(Rifle, Radial, Laser, Fan),
                    },
                    telegraphDuration = 0.9f,
                    fanBallCount = 8, fanAngle = 84f, fanBallSpeed = 5.1f,
                    radialRingCount = 15, radialWaveCount = 2, radialSpeed = 4.5f,
                    microSwarmCount = 12, microSwarmWaves = 3, microSwarmSpeed = 6.5f,
                    spiralArms = 3, spiralDuration = 2.2f, spiralSpeed = 4.3f,
                    orbitClusterCount = 2, orbitBallsPerCluster = 4, orbitMoveSpeed = 3.2f,
                    autoRifleBursts = 2, autoRifleBullets = 11, autoRifleSpeed = 10.5f,
                    laserSweepAngle = 90f, laserSweepDuration = 2.0f,
                    vulnerableDuration = 3.6f, weaknessSegments = 2,
                    clickerGainPerClick = 0.165f, clickerDecayRate = 0.20f, clickerDuration = 2.7f,
                    gaugeSuccessZone = 0.85f, gaugePullStrength = 1.25f,
                    oxygenBubbles = 1,
                },
                // Tahap 3 — Tentakel Bawah: + DelayedBlast & kombo brutal; clicker berat (~9-10 klik).
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[]
                    {
                        new BossCycle(Spiral | Blast, Rifle, Orbit | Laser),
                        new BossCycle(Micro | Blast, Radial, Fan | Laser),
                    },
                    telegraphDuration = 0.85f,
                    fanBallCount = 9, fanAngle = 96f, fanBallSpeed = 5.6f,
                    radialRingCount = 18, radialWaveCount = 3, radialSpeed = 4.9f,
                    microSwarmCount = 14, microSwarmWaves = 4, microSwarmSpeed = 7.0f,
                    spiralArms = 4, spiralDuration = 2.4f, spiralSpeed = 4.7f,
                    orbitClusterCount = 3, orbitBallsPerCluster = 5, orbitMoveSpeed = 3.6f,
                    autoRifleBursts = 2, autoRifleBullets = 13, autoRifleSpeed = 11.5f,
                    laserSweepAngle = 95f, laserSweepDuration = 1.75f,
                    blastCount = 3, blastDelay = 0.95f, blastInterval = 0.35f,
                    vulnerableDuration = 3.3f, weaknessSegments = 2,
                    clickerGainPerClick = 0.135f, clickerDecayRate = 0.27f, clickerDuration = 2.6f,
                    gaugeSuccessZone = 0.72f, gaugePullStrength = 1.45f,
                    oxygenBubbles = 1,
                },
                // Tahap 4 — Final Kepala: semua pola puncak + kombo Soul Knight brutal; clicker terberat (~11-12 klik).
                new BossPhaseConfig
                {
                    introCycleAttacks = 2,
                    cycles = new[]
                    {
                        new BossCycle(Spiral | Laser, Rifle | Blast, Orbit | Blast),
                        new BossCycle(Radial | Laser, Micro | Blast, Fan | Blast),
                    },
                    telegraphDuration = 0.8f,
                    fanBallCount = 10, fanAngle = 108f, fanBallSpeed = 6.0f,
                    radialRingCount = 20, radialWaveCount = 3, radialSpeed = 5.3f,
                    microSwarmCount = 15, microSwarmWaves = 4, microSwarmSpeed = 7.5f,
                    spiralArms = 4, spiralDuration = 2.6f, spiralSpeed = 5.1f,
                    orbitClusterCount = 3, orbitBallsPerCluster = 6, orbitMoveSpeed = 4.0f,
                    autoRifleBursts = 3, autoRifleBullets = 14, autoRifleSpeed = 12.2f,
                    laserSweepAngle = 100f, laserSweepDuration = 1.55f,
                    blastCount = 4, blastDelay = 0.9f, blastInterval = 0.3f,
                    vulnerableDuration = 3.0f, weaknessSegments = 2,
                    clickerGainPerClick = 0.115f, clickerDecayRate = 0.34f, clickerDuration = 2.5f,
                    gaugeSuccessZone = 0.62f, gaugePullStrength = 1.65f,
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
