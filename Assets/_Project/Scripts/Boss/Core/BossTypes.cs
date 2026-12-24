using System;

namespace PayDue
{
    /// <summary>
    /// State mesin boss (Spec Bagian 6).
    /// </summary>
    public enum BossState
    {
        Intro,          // Intro arena, boss belum menyerang
        Attack,         // Fase(n).Serang — menjalankan serangan dari siklus
        Vulnerable,     // Fase(n).Lengah — kelemahan aktif menyala
        Gauge,          // Fase(n).Gauge — harpoon menancap, lengah dibekukan
        CounterAttack,  // Serangan balasan setelah gauge gagal
        Transition,     // Jeda antar fase, boss kebal
        Stunned,        // Pingsan setelah kelemahan fase 3 hancur
        FinalGauge,     // Gauge final setelah jala mengenai boss
        Captured,       // Tertangkap (menang)
        Defeated        // Kalah (oksigen habis)
    }

    /// <summary>
    /// Pola serangan boss (Spec Bagian 3). Flags: satu serangan kombo bisa berisi 2 pola.
    /// </summary>
    [Flags]
    public enum BossPattern
    {
        None = 0,
        FanBalls = 1 << 0,      // Bola kipas dari mulut
        SweepLaser = 1 << 1,    // Laser menyapu
        DelayedBlast = 1 << 2   // Ledakan delay dari hantaman lengan
    }

    /// <summary>
    /// Kelemahan boss (Spec Bagian 4).
    /// </summary>
    public enum BossWeakness
    {
        None,
        KnobLeft,   // Fase 1: bonggol lengan atas kiri
        KnobRight,  // Fase 1: bonggol lengan atas kanan
        Sensors,    // Fase 2: empat ujung tentakel tengah dan bawah
        Throat      // Fase 3: tenggorokan (mulut terbuka lebar)
    }

    /// <summary>
    /// Asal laser menyapu (Spec Bagian 3).
    /// </summary>
    public enum LaserSource
    {
        None,
        Sensor,
        Mouth
    }
}
