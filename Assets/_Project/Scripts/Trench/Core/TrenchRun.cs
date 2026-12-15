using System;
using System.Collections.Generic;

namespace PayDue
{
    /// <summary>
    /// Aturan dungeon The Trench: posisi di grid, pintu & dinding retak, kunci, hadiah ruang buntu, hull, respawn,
    /// sonar, puzzle pintu boss, dan jendela tangkap ikan saat slow-mo.
    /// Kelas C# biasa tanpa MonoBehaviour dan tanpa jam Unity: waktu selalu dimasukkan sebagai parameter.
    /// Komponen scene (kapal selam, pintu, pickup, HUD, sonar, puzzle, cutscene) mengirim kejadian ke sini lewat
    /// TrenchGame lalu bereaksi ke hasilnya; mereka tidak membuat aturan sendiri.
    ///
    /// Ringkas:
    /// - Mulai di ruang start. Move(arah) lewat pintu terbuka atau dinding retak yang sudah dihancurkan.
    /// - BreakHiddenWall: dinding retak di ruangan ini hancur permanen (kedua sisi).
    /// - Kunci langsung permanen begitu diambil. 3 kunci = puzzle pintu boss bisa dimainkan.
    /// - Ruang start & boss aman (hit diabaikan).
    /// - Hull habis → RespawnAtStart: kembali ke start dengan hull penuh. Kunci, dinding yang sudah hancur,
    ///   dan hadiah yang sudah diambil tetap tersimpan.
    /// </summary>
    public sealed class TrenchRun
    {
        /// <summary>Jumlah kunci untuk membuka pintu boss.</summary>
        public const int TotalKeys = 3;

        private readonly TrenchConfig config;

        private readonly bool[] keys = new bool[TotalKeys];
        private readonly bool[] filledSlots = new bool[TotalKeys];
        private readonly HashSet<long> brokenWalls = new HashSet<long>();
        private readonly HashSet<TrenchCell> collectedRewards = new HashSet<TrenchCell>();
        private readonly HashSet<TrenchCell> visited = new HashSet<TrenchCell>();

        private float invulnerableUntil = float.NegativeInfinity;
        private float sonarReadyAt = float.NegativeInfinity;
        private float sonarArrowUntil = float.NegativeInfinity;

        private bool catchWindowOpen;
        private float catchWindowEndsAt;

        public TrenchRun(TrenchConfig config, TrenchDungeonLayout layout)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            Layout = layout ?? throw new ArgumentNullException(nameof(layout));
            Hull = MaxHull;
            CurrentCell = layout.Start;
            visited.Add(CurrentCell);
        }

        /// <summary>Hull berubah (terkena, perbaikan, atau respawn). Dipakai HUD hull.</summary>
        public event Action<int> HullChanged;

        public TrenchDungeonLayout Layout { get; }

        // ─────────────────────── POSISI ───────────────────────

        public TrenchCell CurrentCell { get; private set; }

        public TrenchRoomRole CurrentRole => Layout.RoleOf(CurrentCell);

        /// <summary>Ruang start dan ruang boss aman: benturan & ranjau tidak merusak hull.</summary>
        public bool IsInSafeRoom => CurrentCell == Layout.Start || CurrentCell == Layout.Boss;

        /// <summary>Pemain sudah pernah keluar dari ruang start (tutorial selesai).</summary>
        public bool HasSeenTutorial { get; private set; }

        public bool HasVisited(TrenchCell cell) => visited.Contains(cell);

        public int VisitedCount => visited.Count;

        /// <summary>Sambungan bisa dilewati sekarang: pintu terbuka, atau dinding retak yang sudah dihancurkan.</summary>
        public bool IsPassable(TrenchCell cell, TrenchDir dir)
        {
            switch (Layout.GetLink(cell, dir))
            {
                case TrenchLinkKind.Open: return true;
                case TrenchLinkKind.Hidden: return IsWallBroken(cell, dir);
                default: return false;
            }
        }

        public bool CanMove(TrenchDir dir) => !IsDestroyed && IsPassable(CurrentCell, dir);

        /// <summary>Pindah ke ruangan sebelah lewat pintu di arah <paramref name="dir"/>.</summary>
        public bool Move(TrenchDir dir)
        {
            if (!CanMove(dir)) return false;
            if (CurrentCell == Layout.Start) HasSeenTutorial = true;
            CurrentCell = CurrentCell.Step(dir);
            visited.Add(CurrentCell);
            return true;
        }

        // ─────────────────────── DINDING RETAK ───────────────────────

        public bool IsWallBroken(TrenchCell cell, TrenchDir dir) => brokenWalls.Contains(WallId(cell, dir));

        /// <summary>
        /// Hancurkan dinding retak di ruangan saat ini (ditabrak dengan boost). Hanya untuk sambungan Hidden yang
        /// belum hancur. Permanen, dan berlaku dari kedua sisi.
        /// </summary>
        public bool BreakHiddenWall(TrenchDir dir)
        {
            if (IsDestroyed || Layout.GetLink(CurrentCell, dir) != TrenchLinkKind.Hidden || IsWallBroken(CurrentCell, dir)) return false;
            brokenWalls.Add(WallId(CurrentCell, dir));
            return true;
        }

        public int BrokenWallCount => brokenWalls.Count;

        /// <summary>Id unik sambungan, sama dari kedua sisi.</summary>
        private long WallId(TrenchCell cell, TrenchDir dir)
        {
            TrenchCell other = cell.Step(dir);
            // Selalu simpan dari sisi kiri/bawah, arah Right atau Up.
            TrenchCell a = cell;
            TrenchDir d = dir;
            if (dir == TrenchDir.Left || dir == TrenchDir.Down)
            {
                a = other;
                d = dir.Opposite();
            }
            return ((long)a.X * 1000L + a.Y) * 4L + (int)d;
        }

        // ─────────────────────── KUNCI ───────────────────────

        public int PermanentKeyCount
        {
            get
            {
                int count = 0;
                foreach (bool key in keys) if (key) count++;
                return count;
            }
        }

        public bool HasKey(TrenchBranch key) => keys[(int)key];

        /// <summary>Kunci di ruangan saat ini yang belum diambil, atau null.</summary>
        public TrenchBranch? KeyInCurrentRoom
        {
            get
            {
                TrenchBranch? key = Layout.KeyAt(CurrentCell);
                return key.HasValue && !HasKey(key.Value) ? key : null;
            }
        }

        /// <summary>Ambil kunci di ruangan ini. Langsung permanen (tidak hilang saat kapal hancur).</summary>
        public bool PickUpKey(TrenchBranch key)
        {
            if (IsDestroyed || KeyInCurrentRoom != key) return false;
            keys[(int)key] = true;
            return true;
        }

        // ─────────────────────── HADIAH RUANG BUNTU ───────────────────────

        public bool IsRewardCollected(TrenchCell cell) => collectedRewards.Contains(cell);

        /// <summary>Pickup perbaikan hull di ruangan ini masih ada.</summary>
        public bool IsHullRepairAvailable => CurrentRole == TrenchRoomRole.HullReward && !IsRewardCollected(CurrentCell);

        /// <summary>Gerombolan ikan bonus di ruangan ini masih ada.</summary>
        public bool IsFishSchoolAvailable => CurrentRole == TrenchRoomRole.FishReward && !IsRewardCollected(CurrentCell);

        /// <summary>Sentuh pickup perbaikan. Kalau hull masih penuh, pickup tidak dipakai (tetap di tempat).</summary>
        public TrenchHullRepairResult CollectHullRepair()
        {
            if (IsDestroyed || !IsHullRepairAvailable) return TrenchHullRepairResult.None;
            if (Hull >= MaxHull) return TrenchHullRepairResult.HullFull;
            collectedRewards.Add(CurrentCell);
            SetHull(Hull + Math.Max(1, config.hullRepairAmount));
            return TrenchHullRepairResult.Repaired;
        }

        /// <summary>Tabrak gerombolan ikan bonus. Mengembalikan jumlah ikan untuk Chest (0 kalau tidak ada).</summary>
        public int CollectFishSchool()
        {
            if (IsDestroyed || !IsFishSchoolAvailable) return 0;
            collectedRewards.Add(CurrentCell);
            return Math.Max(1, config.fishSchoolCount);
        }

        // ─────────────────────── HULL ───────────────────────

        public int Hull { get; private set; }

        public int MaxHull => Math.Max(1, config.maxHull);

        /// <summary>Hull habis, menunggu RespawnAtStart.</summary>
        public bool IsDestroyed => Hull <= 0;

        /// <summary>
        /// Kapal terkena pada waktu <paramref name="time"/> (detik).
        /// Diabaikan di ruang aman (start/boss), dalam jendela kebal, atau saat sudah hancur.
        /// </summary>
        public TrenchHitResult RegisterHit(TrenchHitSource source, float time)
        {
            if (IsInSafeRoom || IsDestroyed || time < invulnerableUntil)
                return TrenchHitResult.Ignored;

            invulnerableUntil = time + config.invulnerableAfterHit;
            SetHull(Hull - 1);
            return IsDestroyed ? TrenchHitResult.Destroyed : TrenchHitResult.Damaged;
        }

        /// <summary>Setelah hancur: kembali ke ruang start dengan hull penuh. Semua progres lain tetap.</summary>
        public bool RespawnAtStart()
        {
            if (!IsDestroyed) return false;
            CurrentCell = Layout.Start;
            invulnerableUntil = float.NegativeInfinity;
            SetHull(MaxHull);
            return true;
        }

        private void SetHull(int value)
        {
            int clamped = Math.Max(0, Math.Min(MaxHull, value));
            if (clamped == Hull) return;
            Hull = clamped;
            HullChanged?.Invoke(Hull);
        }

        // ─────────────────────── PINTU BOSS & PUZZLE ───────────────────────

        public bool IsInBossRoom => CurrentCell == Layout.Boss;

        public bool CanOpenBossDoor => PermanentKeyCount >= TotalKeys;

        /// <summary>Jumlah kunci yang masih kurang (untuk pesan di pintu boss).</summary>
        public int MissingKeyCount => Math.Max(0, TotalKeys - PermanentKeyCount);

        public bool IsSlotFilled(TrenchBranch slot) => filledSlots[(int)slot];

        public bool IsPuzzleSolved
        {
            get
            {
                foreach (bool filled in filledSlots) if (!filled) return false;
                return true;
            }
        }

        /// <summary>
        /// Lepas kunci di slot. Benar hanya kalau bentuknya cocok (kunci X ke slot X) dan pintu boss bisa dibuka.
        /// Salah tidak mengubah slot apa pun.
        /// </summary>
        public TrenchKeyPlacement TryPlaceKey(TrenchBranch key, TrenchBranch slot)
        {
            if (!CanOpenBossDoor || key != slot) return TrenchKeyPlacement.Wrong;
            filledSlots[(int)slot] = true;
            return TrenchKeyPlacement.Correct;
        }

        // ─────────────────────── SONAR ───────────────────────

        /// <summary>
        /// Tujuan sonar dari ruangan saat ini:
        /// - Kunci ada di ruangan ini → Key.
        /// - Di ruang boss dengan 3 kunci → BossDoor.
        /// - Selain itu → pintu pertama di jalur terpendek ke kunci terdekat yang belum diambil
        ///   (atau ke ruang boss kalau 3 kunci sudah lengkap). Jalur boleh lewat dinding retak yang belum hancur,
        ///   jadi panah yang menunjuk dinding = petunjuk jalan rahasia.
        /// </summary>
        public TrenchSonarTarget GetSonarTarget()
        {
            if (IsPuzzleSolved) return new TrenchSonarTarget(TrenchSonarTargetKind.None);
            if (KeyInCurrentRoom.HasValue) return new TrenchSonarTarget(TrenchSonarTargetKind.Key);

            Func<TrenchCell, bool> isTarget;
            if (CanOpenBossDoor)
            {
                if (IsInBossRoom) return new TrenchSonarTarget(TrenchSonarTargetKind.BossDoor);
                isTarget = cell => cell == Layout.Boss;
            }
            else
            {
                isTarget = cell =>
                {
                    TrenchBranch? key = Layout.KeyAt(cell);
                    return key.HasValue && !HasKey(key.Value);
                };
            }

            TrenchDir? step = Layout.FirstStepToward(CurrentCell, isTarget, (cell, dir) => true);
            return step.HasValue
                ? new TrenchSonarTarget(TrenchSonarTargetKind.Door, step.Value)
                : new TrenchSonarTarget(TrenchSonarTargetKind.None);
        }

        /// <summary>Pancarkan sonar. Ditolak selama cooldown; pemakaian yang ditolak tidak memperpanjang cooldown.</summary>
        public bool TriggerSonar(float time)
        {
            if (!IsSonarReady(time)) return false;
            sonarReadyAt = time + config.sonarCooldown;
            sonarArrowUntil = time + config.sonarArrowDuration;
            return true;
        }

        public bool IsSonarReady(float time) => time >= sonarReadyAt;

        public bool IsSonarArrowVisible(float time) => time < sonarArrowUntil;

        /// <summary>Sisa cooldown sonar (detik), untuk HUD. 0 kalau siap.</summary>
        public float SonarCooldownRemaining(float time) => Math.Max(0f, sonarReadyAt - time);

        // ─────────────────────── SLOW-MO TANGKAP IKAN ───────────────────────

        /// <summary>Ikan receh yang tertangkap di jendela terakhir.</summary>
        public int FishCaught { get; private set; }

        /// <summary>Buka jendela tangkap (waktu nyata). Penghitung tangkapan mulai dari 0.</summary>
        public void OpenCatchWindow(float time)
        {
            catchWindowOpen = true;
            catchWindowEndsAt = time + config.catchWindowDuration;
            FishCaught = 0;
        }

        public bool IsCatchWindowOpen(float time) => catchWindowOpen && time < catchWindowEndsAt;

        /// <summary>Klik ikan receh. Diterima selama jendela terbuka dan tangkapan belum mencapai batas.</summary>
        public bool TryCatchFish(float time)
        {
            if (!IsCatchWindowOpen(time) || FishCaught >= config.catchFishMax) return false;
            FishCaught++;
            return true;
        }

        /// <summary>Tutup jendela tangkap. Hasil tangkapan tetap tersimpan di FishCaught.</summary>
        public void CloseCatchWindow()
        {
            catchWindowOpen = false;
        }
    }
}
