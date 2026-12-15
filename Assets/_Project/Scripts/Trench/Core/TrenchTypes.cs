using System;

namespace PayDue
{
    /// <summary>
    /// Tiga kunci The Trench. Setiap kunci punya bentuk unik, jadi nilai ini sekaligus menjadi
    /// identitas kunci, identitas slot di pintu boss, dan tema hazard ruang kuncinya
    /// (Arus = arus, Ranjau = ranjau, Gabungan = campuran).
    /// </summary>
    public enum TrenchBranch
    {
        Arus,
        Ranjau,
        Gabungan
    }

    /// <summary>Arah pintu di sebuah ruangan grid. Up = y bertambah.</summary>
    public enum TrenchDir
    {
        Up,
        Right,
        Down,
        Left
    }

    public static class TrenchDirs
    {
        public static readonly TrenchDir[] All = { TrenchDir.Up, TrenchDir.Right, TrenchDir.Down, TrenchDir.Left };

        public static TrenchDir Opposite(this TrenchDir dir) => (TrenchDir)(((int)dir + 2) % 4);

        public static int Dx(this TrenchDir dir) => dir == TrenchDir.Right ? 1 : dir == TrenchDir.Left ? -1 : 0;

        public static int Dy(this TrenchDir dir) => dir == TrenchDir.Up ? 1 : dir == TrenchDir.Down ? -1 : 0;

        public static string Name(this TrenchDir dir)
        {
            switch (dir)
            {
                case TrenchDir.Up: return "Atas";
                case TrenchDir.Right: return "Kanan";
                case TrenchDir.Down: return "Bawah";
                default: return "Kiri";
            }
        }
    }

    /// <summary>Koordinat ruangan di grid dungeon.</summary>
    public readonly struct TrenchCell : IEquatable<TrenchCell>
    {
        public readonly int X;
        public readonly int Y;

        public TrenchCell(int x, int y)
        {
            X = x;
            Y = y;
        }

        public TrenchCell Step(TrenchDir dir) => new TrenchCell(X + dir.Dx(), Y + dir.Dy());

        /// <summary>Arah dari sel ini ke sel tetangga. Null kalau tidak bersebelahan.</summary>
        public TrenchDir? DirectionTo(TrenchCell other)
        {
            foreach (TrenchDir dir in TrenchDirs.All)
            {
                if (Step(dir).Equals(other)) return dir;
            }
            return null;
        }

        public bool Equals(TrenchCell other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is TrenchCell other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Y;
        public static bool operator ==(TrenchCell a, TrenchCell b) => a.Equals(b);
        public static bool operator !=(TrenchCell a, TrenchCell b) => !a.Equals(b);
        public override string ToString() => $"({X},{Y})";
    }

    /// <summary>Jenis sambungan antara dua ruangan bersebelahan.</summary>
    public enum TrenchLinkKind
    {
        None,   // Dinding biasa
        Open,   // Pintu terbuka
        Hidden  // Dinding retak: bisa dilewati setelah ditabrak dengan boost
    }

    /// <summary>Peran ruangan di dungeon.</summary>
    public enum TrenchRoomRole
    {
        Normal,
        Start,      // Ruang aman + tutorial, titik respawn
        Boss,       // Ruang terjauh, berisi pintu boss (aman)
        Key,        // Ruang buntu berisi salah satu kunci
        HullReward, // Ruang buntu berisi perbaikan hull
        FishReward  // Ruang buntu berisi gerombolan ikan bonus
    }

    /// <summary>Sumber kerusakan hull.</summary>
    public enum TrenchHitSource
    {
        BoostCrash,         // Menabrak dinding saat boost
        StrongCurrentCrash, // Terhantam arus kencang ke dinding
        Mine                // Ranjau melayang atau ranjau sensor
    }

    /// <summary>Hasil RegisterHit.</summary>
    public enum TrenchHitResult
    {
        Ignored,    // Ruang aman, jendela kebal, atau kapal sudah hancur
        Damaged,    // Hull berkurang 1, masih tersisa
        Destroyed   // Hull habis: scene memutar ledakan lalu memanggil RespawnAtStart
    }

    /// <summary>Hasil memasang kunci di slot pintu boss.</summary>
    public enum TrenchKeyPlacement
    {
        Wrong,      // Kunci memantul kembali (SFX tok), slot tidak berubah
        Correct     // Kunci terkunci di slot (SFX klik)
    }

    /// <summary>Hasil menyentuh pickup perbaikan hull.</summary>
    public enum TrenchHullRepairResult
    {
        None,       // Bukan ruang hull, atau sudah diambil
        HullFull,   // Hull masih penuh: pickup tidak dipakai, tetap di tempat
        Repaired    // Hull bertambah, pickup habis
    }

    /// <summary>Jenis tujuan yang ditunjuk panah sonar.</summary>
    public enum TrenchSonarTargetKind
    {
        None,       // Tidak ada tujuan (mis. puzzle sudah selesai)
        Door,       // Pintu ruangan ini yang ada di jalur terpendek (termasuk dinding retak)
        Key,        // Kunci di ruangan ini
        BossDoor    // Pintu boss di ruangan ini
    }

    /// <summary>Target sonar: jenis tujuan dan arah pintunya (untuk Door).</summary>
    public readonly struct TrenchSonarTarget
    {
        public readonly TrenchSonarTargetKind Kind;
        public readonly TrenchDir? Door;

        public TrenchSonarTarget(TrenchSonarTargetKind kind, TrenchDir? door = null)
        {
            Kind = kind;
            Door = door;
        }

        public override string ToString() => Door.HasValue ? $"{Kind} ({Door.Value})" : Kind.ToString();
    }
}
