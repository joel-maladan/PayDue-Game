using System;

namespace PayDue
{
    /// <summary>
    /// State mesin boss Dark Abyss (4 tahap: Atas -> Tengah -> Bawah -> Final Kepala).
    /// </summary>
    public enum BossState
    {
        Intro,          // Intro arena, boss belum menyerang
        Attack,         // Fase(n).Serang — pola brutal berjalan; kelemahan fase aktif SUDAH bisa ditembak
        Vulnerable,     // Fase(n).Lengah (ala Hades Hydra) — boss diam, goyang pelan, bonus clicker
        LatchClicker,   // Spam klik untuk menancapkan harpoon sebelum masuk Gauge
        Gauge,          // Harpoon tertancap penuh — Fishing Gauge Meter
        CounterAttack,  // Serangan balasan cepat setelah clicker / gauge gagal
        Transition,     // Jeda antar tahap, boss kebal + muncul gelembung oksigen
        Stunned,        // Pingsan setelah Final Kepala (Tahap 4) hancur
        FinalGauge,     // Gauge final setelah jala mengenai boss
        Captured,       // Tertangkap (menang)
        Defeated        // Kalah (oksigen habis)
    }

    /// <summary>
    /// Pola serangan boss (Flags: satu serangan kombo bisa berisi sampai 2 pola).
    /// </summary>
    [Flags]
    public enum BossPattern
    {
        None = 0,
        FanBalls = 1 << 0,          // Bola kipas berlapis
        SweepLaser = 1 << 1,        // Laser menyapu pink-putih dari mulut
        DelayedBlast = 1 << 2,      // Ledakan delay di posisi Acep
        RadialBurst = 1 << 3,       // Cincin peluru 360° memancar ke semua map
        MicroSwarm = 1 << 4,        // Hujan peluru kecil tapi banyak
        SpiralVortex = 1 << 5,      // Peluru spiral memutar kontinu
        OrbitingOrbs = 1 << 6,      // Cluster bola besar berputar meluncur
        AutoRifleStream = 1 << 7    // Deretan panjang bola cepat + garis ancang-ancang laser
    }

    /// <summary>
    /// Kelemahan boss per tahap (Atas -> Tengah -> Bawah -> Final Kepala).
    /// </summary>
    public enum BossWeakness
    {
        None = 0,
        KnobLeft = 1,   // Tahap 1: tentakel atas kiri
        KnobRight = 2,  // Tahap 1: tentakel atas kanan
        MidLeft = 3,    // Tahap 2: tentakel tengah kiri
        MidRight = 4,   // Tahap 2: tentakel tengah kanan
        LowLeft = 5,    // Tahap 3: tentakel bawah kiri
        LowRight = 6,   // Tahap 3: tentakel bawah kanan
        Throat = 7      // Tahap 4 (Final): kepala / mulut
    }

    /// <summary>
    /// Asal laser menyapu.
    /// </summary>
    public enum LaserSource
    {
        None,
        Sensor,
        Mouth
    }
}
