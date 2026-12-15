using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Konfigurasi The Trench: semua angka tuning di satu tempat. Dibaca oleh TrenchRun, generator dungeon,
    /// kontroler kapal selam, rintangan, sonar, dan sequencer cutscene ledakan.
    /// </summary>
    [CreateAssetMenu(fileName = "TrenchConfig", menuName = "PayDue/Trench/Trench Config")]
    public class TrenchConfig : ScriptableObject
    {
        [Header("Hull")]
        [Tooltip("Nyawa kapal selam. Kembali penuh saat respawn; pickup perbaikan di ruang buntu menambah sebagian.")]
        [Min(1)] public int maxHull = 3;
        [Tooltip("Lama kebal setelah terkena (detik).")]
        [Min(0f)] public float invulnerableAfterHit = 1f;

        [Header("Boost (dipakai kontroler kapal selam)")]
        [Tooltip("Lama boost aktif (detik). Selama aktif kapal ditandai 'cepat'.")]
        [Min(0f)] public float boostDuration = 0.4f;
        [Tooltip("Jeda sebelum boost bisa dipakai lagi (detik).")]
        [Min(0f)] public float boostCooldown = 1.5f;

        [Header("Sonar")]
        [Tooltip("Lama panah sonar tampil (detik).")]
        [Min(0f)] public float sonarArrowDuration = 2f;
        [Tooltip("Jeda sejak sonar dipakai sampai bisa dipakai lagi (detik).")]
        [Min(0f)] public float sonarCooldown = 4f;

        [Header("Rintangan (dipakai komponen rintangan)")]
        [Tooltip("Jeda dari pemain masuk radius sampai ranjau sensor meledak (detik).")]
        [Min(0f)] public float sensorMineDelay = 1f;
        [Tooltip("Gaya dorong zona arus biasa.")]
        [Min(0f)] public float currentForce = 6f;
        [Tooltip("Gaya dorong zona arus kencang.")]
        [Min(0f)] public float strongCurrentForce = 14f;

        [Header("Dungeon (grid acak)")]
        [Tooltip("Lebar grid dungeon (jumlah kolom ruangan).")]
        [Min(2)] public int gridWidth = 4;
        [Tooltip("Tinggi grid dungeon (jumlah baris ruangan).")]
        [Min(2)] public int gridHeight = 4;
        [Tooltip("Jumlah ruangan minimal (termasuk start & boss).")]
        [Min(5)] public int minRooms = 12;
        [Tooltip("Jumlah ruangan maksimal.")]
        [Min(5)] public int maxRooms = 14;
        [Tooltip("Jumlah loop (jalan memutar) minimal.")]
        [Min(0)] public int minLoops = 1;
        [Tooltip("Jumlah loop (jalan memutar) maksimal.")]
        [Min(0)] public int maxLoops = 2;

        [Header("Seed")]
        [Tooltip("Pakai seed tetap (untuk testing). Kalau mati, dungeon diacak setiap main.")]
        public bool useFixedSeed;
        public int fixedSeed = 12345;

        [Header("Hadiah Ruang Buntu")]
        [Tooltip("Hull yang dipulihkan pickup perbaikan.")]
        [Min(1)] public int hullRepairAmount = 1;
        [Tooltip("Jumlah ikan yang masuk Chest saat menabrak gerombolan ikan bonus.")]
        [Min(1)] public int fishSchoolCount = 3;

        [Header("Slow-mo Tangkap Ikan (cutscene ledakan)")]
        [Tooltip("Lama jendela tangkap (detik, waktu nyata).")]
        [Min(0f)] public float catchWindowDuration = 4f;
        [Tooltip("Jumlah ikan receh yang beterbangan.")]
        [Min(0)] public int catchFishSpawnCount = 8;
        [Tooltip("Batas ikan yang bisa ditangkap.")]
        [Min(0)] public int catchFishMax = 6;
        [Tooltip("Time scale selama slow-mo.")]
        [Range(0.01f, 1f)] public float slowMoTimeScale = 0.2f;

        /// <summary>Angka generator dungeon dari config ini.</summary>
        public TrenchDungeonSettings DungeonSettings => new TrenchDungeonSettings
        {
            Width = gridWidth,
            Height = gridHeight,
            MinRooms = minRooms,
            MaxRooms = maxRooms,
            MinLoops = minLoops,
            MaxLoops = maxLoops,
        };

        private void OnValidate()
        {
            if (catchFishMax > catchFishSpawnCount)
                Debug.LogWarning($"[TrenchConfig] {name}: batas tangkap ({catchFishMax}) lebih besar dari ikan yang muncul ({catchFishSpawnCount}).", this);
            if (sonarArrowDuration > sonarCooldown)
                Debug.LogWarning($"[TrenchConfig] {name}: panah sonar ({sonarArrowDuration} dtk) lebih lama dari cooldown ({sonarCooldown} dtk).", this);
            if (maxRooms < minRooms)
                Debug.LogWarning($"[TrenchConfig] {name}: maxRooms ({maxRooms}) lebih kecil dari minRooms ({minRooms}).", this);
            if (minRooms > gridWidth * gridHeight)
                Debug.LogWarning($"[TrenchConfig] {name}: minRooms ({minRooms}) melebihi jumlah sel grid ({gridWidth * gridHeight}).", this);
        }
    }
}
