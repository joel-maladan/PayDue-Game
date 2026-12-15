using System;
using System.Collections.Generic;

namespace PayDue
{
    /// <summary>Angka generator dungeon (diisi dari TrenchConfig).</summary>
    public sealed class TrenchDungeonSettings
    {
        public int Width = 4;
        public int Height = 4;
        public int MinRooms = 12;
        public int MaxRooms = 14;
        public int MinLoops = 1;
        public int MaxLoops = 2;

        /// <summary>Jumlah dinding retak per main: 1 menutupi kunci, 1 jalan pintas (loop) atau buntu berhadiah.</summary>
        public const int HiddenDoors = 2;
    }

    /// <summary>
    /// Denah dungeon The Trench: ruangan di grid, sambungan pintu antar ruangan bersebelahan, dan peran tiap ruangan
    /// (start, boss, kunci, hadiah). Kelas C# biasa tanpa Unity supaya bisa dites. <see cref="Generate"/> membuat denah
    /// acak dari seed; konstruktor + AddRoom/Connect/Set* dipakai tes untuk denah buatan tangan.
    ///
    /// Aturan denah hasil Generate:
    /// - Semua ruangan tersambung. Bentuknya pohon bercabang + beberapa loop.
    /// - Ruang boss = ruang buntu terjauh dari start.
    /// - 3 kunci di ruang buntu lain (yang lebih jauh = kunci yang lebih sulit: Arus, Ranjau, Gabungan).
    /// - Ruang buntu sisanya berisi perbaikan hull atau ikan bonus.
    /// - Tepat 2 dinding retak: satu menutupi salah satu ruang kunci, satu di loop (jalan pintas) atau buntu berhadiah.
    /// - Tier kesulitan 1..3 naik sesuai jarak dari start; start dan boss tier 0 (aman).
    /// </summary>
    public sealed class TrenchDungeonLayout
    {
        private const int MaxAttempts = 500;

        private sealed class Room
        {
            public TrenchRoomRole Role;
            public TrenchBranch? Key;
            public int Distance = -1;
            public int Tier;
            public readonly TrenchLinkKind[] Links = new TrenchLinkKind[4];
        }

        private readonly Dictionary<TrenchCell, Room> rooms = new Dictionary<TrenchCell, Room>();
        private readonly List<TrenchCell> order = new List<TrenchCell>();
        private readonly TrenchCell?[] keyCells = new TrenchCell?[3];

        public TrenchDungeonLayout(int width, int height)
        {
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "Grid minimal 1x1.");
            Width = width;
            Height = height;
        }

        public int Width { get; }
        public int Height { get; }

        /// <summary>Seed yang dipakai Generate (0 untuk denah buatan tangan).</summary>
        public int Seed { get; private set; }

        public TrenchCell Start { get; private set; }
        public TrenchCell Boss { get; private set; }
        public int MaxDistance { get; private set; }

        /// <summary>Semua ruangan, urut sesuai saat ditambahkan.</summary>
        public IReadOnlyList<TrenchCell> Cells => order;

        public int RoomCount => order.Count;

        // ─────────────────────── BACA ───────────────────────

        public bool InBounds(TrenchCell cell) => cell.X >= 0 && cell.Y >= 0 && cell.X < Width && cell.Y < Height;

        public bool HasRoom(TrenchCell cell) => rooms.ContainsKey(cell);

        public TrenchRoomRole RoleOf(TrenchCell cell) => Get(cell).Role;

        /// <summary>Kunci di ruangan ini, atau null.</summary>
        public TrenchBranch? KeyAt(TrenchCell cell) => Get(cell).Key;

        public TrenchCell CellOfKey(TrenchBranch key) =>
            keyCells[(int)key] ?? throw new InvalidOperationException($"Kunci {key} belum ditempatkan.");

        /// <summary>Jarak (jumlah pintu) dari start, menghitung dinding retak sebagai pintu.</summary>
        public int DistanceOf(TrenchCell cell) => Get(cell).Distance;

        /// <summary>0 = aman (start/boss), 1..3 = makin sulit.</summary>
        public int TierOf(TrenchCell cell) => Get(cell).Tier;

        public TrenchLinkKind GetLink(TrenchCell cell, TrenchDir dir) =>
            rooms.TryGetValue(cell, out Room room) ? room.Links[(int)dir] : TrenchLinkKind.None;

        /// <summary>Jumlah sambungan (pintu terbuka + dinding retak) ruangan ini.</summary>
        public int Degree(TrenchCell cell)
        {
            int count = 0;
            foreach (TrenchLinkKind link in Get(cell).Links) if (link != TrenchLinkKind.None) count++;
            return count;
        }

        public bool IsDeadEnd(TrenchCell cell) => Degree(cell) == 1;

        /// <summary>Jumlah sambungan di seluruh denah (tiap pasangan dihitung sekali).</summary>
        public int LinkCount(TrenchLinkKind kind)
        {
            int count = 0;
            foreach (TrenchCell cell in order)
            {
                // Hitung hanya ke kanan dan ke atas supaya tiap pasangan sekali.
                if (GetLink(cell, TrenchDir.Right) == kind) count++;
                if (GetLink(cell, TrenchDir.Up) == kind) count++;
            }
            return count;
        }

        /// <summary>
        /// Langkah pertama di jalur terpendek dari <paramref name="from"/> ke sel mana pun yang memenuhi
        /// <paramref name="isTarget"/>. <paramref name="canPass"/> memutuskan sambungan mana yang boleh dilewati.
        /// Null kalau from sendiri target atau tidak ada jalur.
        /// </summary>
        public TrenchDir? FirstStepToward(TrenchCell from, Func<TrenchCell, bool> isTarget, Func<TrenchCell, TrenchDir, bool> canPass)
        {
            if (!HasRoom(from) || isTarget(from)) return null;

            var firstStep = new Dictionary<TrenchCell, TrenchDir>();
            var queue = new Queue<TrenchCell>();
            var seen = new HashSet<TrenchCell> { from };
            queue.Enqueue(from);

            while (queue.Count > 0)
            {
                TrenchCell cell = queue.Dequeue();
                foreach (TrenchDir dir in TrenchDirs.All)
                {
                    if (GetLink(cell, dir) == TrenchLinkKind.None || !canPass(cell, dir)) continue;
                    TrenchCell next = cell.Step(dir);
                    if (!seen.Add(next)) continue;
                    TrenchDir step = cell == from ? dir : firstStep[cell];
                    if (isTarget(next)) return step;
                    firstStep[next] = step;
                    queue.Enqueue(next);
                }
            }
            return null;
        }

        // ─────────────────────── BANGUN (dipakai Generate & tes) ───────────────────────

        public void AddRoom(TrenchCell cell)
        {
            if (!InBounds(cell)) throw new ArgumentOutOfRangeException(nameof(cell), $"{cell} di luar grid {Width}x{Height}.");
            if (rooms.ContainsKey(cell)) return;
            rooms.Add(cell, new Room());
            order.Add(cell);
        }

        /// <summary>Sambungkan dua ruangan bersebelahan (dua arah sekaligus).</summary>
        public void Connect(TrenchCell a, TrenchCell b, TrenchLinkKind kind)
        {
            TrenchDir dir = a.DirectionTo(b) ?? throw new ArgumentException($"{a} dan {b} tidak bersebelahan.");
            Get(a).Links[(int)dir] = kind;
            Get(b).Links[(int)dir.Opposite()] = kind;
        }

        public void SetStart(TrenchCell cell)
        {
            Get(cell).Role = TrenchRoomRole.Start;
            Start = cell;
        }

        public void SetBoss(TrenchCell cell)
        {
            Get(cell).Role = TrenchRoomRole.Boss;
            Boss = cell;
        }

        public void SetKey(TrenchCell cell, TrenchBranch key)
        {
            Room room = Get(cell);
            room.Role = TrenchRoomRole.Key;
            room.Key = key;
            keyCells[(int)key] = cell;
        }

        public void SetReward(TrenchCell cell, TrenchRoomRole reward)
        {
            if (reward != TrenchRoomRole.HullReward && reward != TrenchRoomRole.FishReward)
                throw new ArgumentException("Hadiah hanya HullReward atau FishReward.", nameof(reward));
            Get(cell).Role = reward;
        }

        /// <summary>Hitung ulang jarak dari start dan tier kesulitan. Panggil setelah denah selesai disusun.</summary>
        public void Recompute()
        {
            foreach (Room room in rooms.Values) room.Distance = -1;
            MaxDistance = 0;
            if (!rooms.ContainsKey(Start)) return;

            var queue = new Queue<TrenchCell>();
            Get(Start).Distance = 0;
            queue.Enqueue(Start);
            while (queue.Count > 0)
            {
                TrenchCell cell = queue.Dequeue();
                int d = Get(cell).Distance;
                if (d > MaxDistance) MaxDistance = d;
                foreach (TrenchDir dir in TrenchDirs.All)
                {
                    if (GetLink(cell, dir) == TrenchLinkKind.None) continue;
                    Room next = Get(cell.Step(dir));
                    if (next.Distance >= 0) continue;
                    next.Distance = d + 1;
                    queue.Enqueue(cell.Step(dir));
                }
            }

            foreach (KeyValuePair<TrenchCell, Room> pair in rooms)
            {
                Room room = pair.Value;
                if (room.Role == TrenchRoomRole.Start || room.Role == TrenchRoomRole.Boss)
                {
                    room.Tier = 0;
                    continue;
                }
                float k = MaxDistance > 0 ? (float)room.Distance / MaxDistance : 0f;
                room.Tier = k <= 0.4f ? 1 : k <= 0.75f ? 2 : 3;
            }
        }

        private Room Get(TrenchCell cell) =>
            rooms.TryGetValue(cell, out Room room) ? room : throw new ArgumentException($"Tidak ada ruangan di {cell}.");

        // ─────────────────────── GENERATOR ───────────────────────

        /// <summary>Buat denah acak. Seed sama = denah sama.</summary>
        public static TrenchDungeonLayout Generate(TrenchDungeonSettings settings, int seed)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            int cellCount = settings.Width * settings.Height;
            int minRooms = Math.Max(5, Math.Min(settings.MinRooms, cellCount));
            int maxRooms = Math.Max(minRooms, Math.Min(settings.MaxRooms, cellCount));
            int minLoops = Math.Max(0, Math.Min(settings.MinLoops, settings.MaxLoops));
            int maxLoops = Math.Max(minLoops, settings.MaxLoops);

            var rng = new Random(seed);
            for (int attempt = 0; attempt < MaxAttempts; attempt++)
            {
                TrenchDungeonLayout layout = TryGenerate(settings.Width, settings.Height, rng.Next(minRooms, maxRooms + 1),
                    rng.Next(minLoops, maxLoops + 1), minLoops, rng);
                if (layout == null) continue;
                layout.Seed = seed;
                return layout;
            }
            throw new InvalidOperationException(
                $"Gagal membuat dungeon {settings.Width}x{settings.Height} dengan {minRooms}-{maxRooms} ruangan. Perbesar grid atau kurangi jumlah ruangan.");
        }

        private static TrenchDungeonLayout TryGenerate(int width, int height, int roomCount, int loopTarget, int minLoops, Random rng)
        {
            var layout = new TrenchDungeonLayout(width, height);

            // 1) Start di tepi grid supaya ada ruang untuk menjauh.
            var perimeter = new List<TrenchCell>();
            for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                if (x == 0 || y == 0 || x == width - 1 || y == height - 1) perimeter.Add(new TrenchCell(x, y));
            }
            TrenchCell start = perimeter[rng.Next(perimeter.Count)];
            layout.AddRoom(start);
            layout.SetStart(start);

            // 2) Tumbuhkan pohon: tiap langkah pilih acak (ruangan, arah) ke sel kosong. Menghasilkan banyak cabang & buntu.
            var frontier = new List<KeyValuePair<TrenchCell, TrenchDir>>();
            while (layout.RoomCount < roomCount)
            {
                frontier.Clear();
                foreach (TrenchCell cell in layout.order)
                {
                    foreach (TrenchDir dir in TrenchDirs.All)
                    {
                        TrenchCell next = cell.Step(dir);
                        if (layout.InBounds(next) && !layout.HasRoom(next)) frontier.Add(new KeyValuePair<TrenchCell, TrenchDir>(cell, dir));
                    }
                }
                if (frontier.Count == 0) return null;
                KeyValuePair<TrenchCell, TrenchDir> pick = frontier[rng.Next(frontier.Count)];
                TrenchCell added = pick.Key.Step(pick.Value);
                layout.AddRoom(added);
                layout.Connect(pick.Key, added, TrenchLinkKind.Open);
            }

            // 3) Loop: sambungkan pasangan bersebelahan yang belum tersambung, hanya antar ruangan non-buntu
            //    (supaya ruang buntu tetap buntu).
            var loopCandidates = new List<KeyValuePair<TrenchCell, TrenchDir>>();
            foreach (TrenchCell cell in layout.order)
            {
                foreach (TrenchDir dir in new[] { TrenchDir.Right, TrenchDir.Up })
                {
                    TrenchCell next = cell.Step(dir);
                    if (!layout.HasRoom(next) || layout.GetLink(cell, dir) != TrenchLinkKind.None) continue;
                    if (layout.Degree(cell) < 2 || layout.Degree(next) < 2) continue;
                    loopCandidates.Add(new KeyValuePair<TrenchCell, TrenchDir>(cell, dir));
                }
            }
            Shuffle(loopCandidates, rng);
            var loops = new List<KeyValuePair<TrenchCell, TrenchDir>>();
            for (int i = 0; i < loopCandidates.Count && loops.Count < loopTarget; i++)
            {
                KeyValuePair<TrenchCell, TrenchDir> c = loopCandidates[i];
                layout.Connect(c.Key, c.Key.Step(c.Value), TrenchLinkKind.Open);
                loops.Add(c);
            }
            if (loops.Count < minLoops) return null;

            // 4) Ruang buntu: boss = terjauh, 3 kunci, sisanya hadiah.
            layout.Recompute();
            var deadEnds = new List<TrenchCell>();
            foreach (TrenchCell cell in layout.order)
            {
                if (cell != start && layout.IsDeadEnd(cell)) deadEnds.Add(cell);
            }
            if (deadEnds.Count < 4) return null;

            Shuffle(deadEnds, rng); // acak dulu supaya jarak yang sama tidak selalu memilih ruangan yang sama
            deadEnds.Sort((a, b) => layout.DistanceOf(b).CompareTo(layout.DistanceOf(a)));
            TrenchCell boss = deadEnds[0];
            // Boss jangan menempel ke start.
            if (layout.DistanceOf(boss) < 3) return null;
            layout.SetBoss(boss);
            deadEnds.RemoveAt(0);

            var keyRooms = new List<TrenchCell>();
            var pool = new List<TrenchCell>(deadEnds);
            Shuffle(pool, rng);
            for (int i = 0; i < 3; i++) keyRooms.Add(pool[i]);
            keyRooms.Sort((a, b) => layout.DistanceOf(a).CompareTo(layout.DistanceOf(b)));
            layout.SetKey(keyRooms[0], TrenchBranch.Arus);
            layout.SetKey(keyRooms[1], TrenchBranch.Ranjau);
            layout.SetKey(keyRooms[2], TrenchBranch.Gabungan);

            var rewardRooms = new List<TrenchCell>();
            for (int i = 3; i < pool.Count; i++) rewardRooms.Add(pool[i]);
            for (int i = 0; i < rewardRooms.Count; i++)
            {
                // Bergantian supaya kalau ada 2+ buntu hadiah, keduanya muncul.
                layout.SetReward(rewardRooms[i], i % 2 == 0 ? TrenchRoomRole.HullReward : TrenchRoomRole.FishReward);
            }

            // 5) Dinding retak #1: pintu satu-satunya ke salah satu ruang kunci.
            TrenchCell hiddenKey = keyRooms[rng.Next(keyRooms.Count)];
            layout.Connect(hiddenKey, hiddenKey.Step(layout.OnlyLink(hiddenKey)), TrenchLinkKind.Hidden);

            // Dinding retak #2: loop (jalan pintas) kalau ada, kalau tidak buntu berhadiah.
            if (loops.Count > 0)
            {
                KeyValuePair<TrenchCell, TrenchDir> loop = loops[rng.Next(loops.Count)];
                layout.Connect(loop.Key, loop.Key.Step(loop.Value), TrenchLinkKind.Hidden);
            }
            else if (rewardRooms.Count > 0)
            {
                TrenchCell reward = rewardRooms[rng.Next(rewardRooms.Count)];
                layout.Connect(reward, reward.Step(layout.OnlyLink(reward)), TrenchLinkKind.Hidden);
            }
            else
            {
                return null;
            }

            layout.Recompute();
            return layout;
        }

        private TrenchDir OnlyLink(TrenchCell cell)
        {
            foreach (TrenchDir dir in TrenchDirs.All)
            {
                if (GetLink(cell, dir) != TrenchLinkKind.None) return dir;
            }
            throw new InvalidOperationException($"{cell} tidak punya sambungan.");
        }

        private static void Shuffle<T>(IList<T> list, Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }
    }
}
