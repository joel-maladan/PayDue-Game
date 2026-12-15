using System.Collections.Generic;
using NUnit.Framework;

namespace PayDue.Tests
{
    /// <summary>
    /// Tes generator dungeon The Trench: setiap denah acak harus memenuhi aturan desain
    /// (grid 4x4, 12-14 ruangan, buntu, loop, 2 dinding retak, boss terjauh, 3 kunci di buntu).
    /// </summary>
    public class TrenchDungeonLayoutTests
    {
        private const int SeedCount = 300;

        private static TrenchDungeonSettings Default => new TrenchDungeonSettings();

        private static IEnumerable<TrenchDungeonLayout> ManyLayouts()
        {
            for (int seed = 0; seed < SeedCount; seed++) yield return TrenchDungeonLayout.Generate(Default, seed);
        }

        [Test]
        public void Generate_SeedSama_DenahSama()
        {
            TrenchDungeonLayout a = TrenchDungeonLayout.Generate(Default, 777);
            TrenchDungeonLayout b = TrenchDungeonLayout.Generate(Default, 777);

            Assert.AreEqual(a.RoomCount, b.RoomCount);
            Assert.AreEqual(a.Start, b.Start);
            Assert.AreEqual(a.Boss, b.Boss);
            CollectionAssert.AreEqual(a.Cells, b.Cells);
            foreach (TrenchCell cell in a.Cells)
            {
                Assert.AreEqual(a.RoleOf(cell), b.RoleOf(cell));
                foreach (TrenchDir dir in TrenchDirs.All) Assert.AreEqual(a.GetLink(cell, dir), b.GetLink(cell, dir));
            }
        }

        [Test]
        public void Generate_SeedBerbeda_DenahBervariasi()
        {
            var shapes = new HashSet<string>();
            for (int seed = 0; seed < 20; seed++)
            {
                TrenchDungeonLayout layout = TrenchDungeonLayout.Generate(Default, seed);
                shapes.Add(string.Join(";", layout.Cells) + "|" + layout.Boss);
            }
            Assert.Greater(shapes.Count, 15, "Denah dari seed berbeda seharusnya hampir selalu berbeda.");
        }

        [Test]
        public void Generate_JumlahRuanganDanBatasGrid()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                Assert.That(layout.RoomCount, Is.InRange(12, 14), $"seed {layout.Seed}");
                foreach (TrenchCell cell in layout.Cells) Assert.IsTrue(layout.InBounds(cell), $"seed {layout.Seed}: {cell}");
            }
        }

        [Test]
        public void Generate_SemuaRuanganTersambungDariStart()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                foreach (TrenchCell cell in layout.Cells)
                    Assert.GreaterOrEqual(layout.DistanceOf(cell), 0, $"seed {layout.Seed}: {cell} tidak terjangkau");
            }
        }

        [Test]
        public void Generate_SambunganSelaluDuaArahKeRuanganYangAda()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                foreach (TrenchCell cell in layout.Cells)
                {
                    foreach (TrenchDir dir in TrenchDirs.All)
                    {
                        TrenchLinkKind link = layout.GetLink(cell, dir);
                        if (link == TrenchLinkKind.None) continue;
                        TrenchCell next = cell.Step(dir);
                        Assert.IsTrue(layout.HasRoom(next), $"seed {layout.Seed}: pintu {cell}->{dir} ke ruang kosong");
                        Assert.AreEqual(link, layout.GetLink(next, dir.Opposite()), $"seed {layout.Seed}: sambungan tidak simetris");
                    }
                }
            }
        }

        [Test]
        public void Generate_AdaLoopSatuSampaiDua()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                int links = layout.LinkCount(TrenchLinkKind.Open) + layout.LinkCount(TrenchLinkKind.Hidden);
                int loops = links - (layout.RoomCount - 1);
                Assert.That(loops, Is.InRange(1, 2), $"seed {layout.Seed}");
            }
        }

        [Test]
        public void Generate_BossDiBuntuTerjauh_DanBukanStart()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                Assert.AreNotEqual(layout.Start, layout.Boss);
                Assert.AreEqual(TrenchRoomRole.Start, layout.RoleOf(layout.Start));
                Assert.AreEqual(TrenchRoomRole.Boss, layout.RoleOf(layout.Boss));
                Assert.IsTrue(layout.IsDeadEnd(layout.Boss), $"seed {layout.Seed}: boss bukan buntu");
                Assert.GreaterOrEqual(layout.DistanceOf(layout.Boss), 3, $"seed {layout.Seed}: boss terlalu dekat");

                foreach (TrenchCell cell in layout.Cells)
                {
                    if (cell != layout.Start && layout.IsDeadEnd(cell))
                        Assert.LessOrEqual(layout.DistanceOf(cell), layout.DistanceOf(layout.Boss), $"seed {layout.Seed}: ada buntu lebih jauh dari boss");
                }
            }
        }

        [Test]
        public void Generate_TigaKunciDiBuntuBerbeda_UrutSesuaiJarak()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                TrenchCell arus = layout.CellOfKey(TrenchBranch.Arus);
                TrenchCell ranjau = layout.CellOfKey(TrenchBranch.Ranjau);
                TrenchCell gabungan = layout.CellOfKey(TrenchBranch.Gabungan);

                CollectionAssert.AllItemsAreUnique(new[] { arus, ranjau, gabungan });
                foreach (TrenchCell key in new[] { arus, ranjau, gabungan })
                {
                    Assert.AreEqual(TrenchRoomRole.Key, layout.RoleOf(key));
                    Assert.IsTrue(layout.IsDeadEnd(key), $"seed {layout.Seed}: kunci {key} bukan di buntu");
                    Assert.AreNotEqual(layout.Start, key);
                    Assert.AreNotEqual(layout.Boss, key);
                }
                Assert.LessOrEqual(layout.DistanceOf(arus), layout.DistanceOf(ranjau), $"seed {layout.Seed}");
                Assert.LessOrEqual(layout.DistanceOf(ranjau), layout.DistanceOf(gabungan), $"seed {layout.Seed}");
            }
        }

        [Test]
        public void Generate_TepatDuaDindingRetak_SatuMenutupiKunci_BossTidakTersembunyi()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                Assert.AreEqual(TrenchDungeonSettings.HiddenDoors, layout.LinkCount(TrenchLinkKind.Hidden), $"seed {layout.Seed}");

                int hiddenKeys = 0;
                foreach (TrenchBranch key in new[] { TrenchBranch.Arus, TrenchBranch.Ranjau, TrenchBranch.Gabungan })
                {
                    TrenchCell cell = layout.CellOfKey(key);
                    foreach (TrenchDir dir in TrenchDirs.All)
                        if (layout.GetLink(cell, dir) == TrenchLinkKind.Hidden) hiddenKeys++;
                }
                Assert.AreEqual(1, hiddenKeys, $"seed {layout.Seed}: tepat satu kunci di balik dinding retak");

                foreach (TrenchDir dir in TrenchDirs.All)
                    Assert.AreNotEqual(TrenchLinkKind.Hidden, layout.GetLink(layout.Boss, dir), $"seed {layout.Seed}: pintu boss tersembunyi");
            }
        }

        [Test]
        public void Generate_TanpaDindingRetak_SemuaSelainKunciRahasiaTetapTerjangkau()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                // Cari ruangan yang terjangkau hanya lewat pintu terbuka.
                var reach = new HashSet<TrenchCell> { layout.Start };
                var queue = new Queue<TrenchCell>();
                queue.Enqueue(layout.Start);
                while (queue.Count > 0)
                {
                    TrenchCell cell = queue.Dequeue();
                    foreach (TrenchDir dir in TrenchDirs.All)
                    {
                        if (layout.GetLink(cell, dir) != TrenchLinkKind.Open) continue;
                        if (reach.Add(cell.Step(dir))) queue.Enqueue(cell.Step(dir));
                    }
                }

                Assert.IsTrue(reach.Contains(layout.Boss), $"seed {layout.Seed}: boss harus bisa dicapai tanpa jalan rahasia");
                int unreachable = layout.RoomCount - reach.Count;
                Assert.That(unreachable, Is.InRange(1, 2), $"seed {layout.Seed}: hanya ruang di balik dinding retak yang tersembunyi");
            }
        }

        [Test]
        public void Generate_BuntuSisanyaJadiHadiah()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                foreach (TrenchCell cell in layout.Cells)
                {
                    TrenchRoomRole role = layout.RoleOf(cell);
                    bool deadEnd = layout.IsDeadEnd(cell) && cell != layout.Start;
                    if (role == TrenchRoomRole.HullReward || role == TrenchRoomRole.FishReward)
                        Assert.IsTrue(deadEnd, $"seed {layout.Seed}: hadiah {cell} bukan di buntu");
                    if (deadEnd)
                        Assert.AreNotEqual(TrenchRoomRole.Normal, role, $"seed {layout.Seed}: buntu {cell} kosong");
                }
            }
        }

        [Test]
        public void Generate_TierNaikSesuaiJarak_StartDanBossAman()
        {
            foreach (TrenchDungeonLayout layout in ManyLayouts())
            {
                Assert.AreEqual(0, layout.TierOf(layout.Start));
                Assert.AreEqual(0, layout.TierOf(layout.Boss));
                foreach (TrenchCell a in layout.Cells)
                {
                    if (a == layout.Start || a == layout.Boss) continue;
                    Assert.That(layout.TierOf(a), Is.InRange(1, 3));
                    foreach (TrenchCell b in layout.Cells)
                    {
                        if (b == layout.Start || b == layout.Boss) continue;
                        if (layout.DistanceOf(a) < layout.DistanceOf(b))
                            Assert.LessOrEqual(layout.TierOf(a), layout.TierOf(b), $"seed {layout.Seed}");
                    }
                }
            }
        }

        [Test]
        public void FirstStepToward_MenemukanArahJalurTerpendek()
        {
            //  (0,1) (1,1)
            //  (0,0)-(1,0)   (0,0)-(0,1) terbuka, (0,1)-(1,1) terbuka
            var layout = new TrenchDungeonLayout(2, 2);
            var a = new TrenchCell(0, 0);
            var b = new TrenchCell(1, 0);
            var c = new TrenchCell(0, 1);
            var d = new TrenchCell(1, 1);
            foreach (TrenchCell cell in new[] { a, b, c, d }) layout.AddRoom(cell);
            layout.Connect(a, b, TrenchLinkKind.Open);
            layout.Connect(a, c, TrenchLinkKind.Open);
            layout.Connect(c, d, TrenchLinkKind.Open);
            layout.SetStart(a);
            layout.Recompute();

            Assert.AreEqual(TrenchDir.Up, layout.FirstStepToward(a, x => x == d, (x, dir) => true));
            Assert.AreEqual(TrenchDir.Right, layout.FirstStepToward(a, x => x == b, (x, dir) => true));
            Assert.IsNull(layout.FirstStepToward(a, x => x == a, (x, dir) => true));
            Assert.IsNull(layout.FirstStepToward(a, x => x == d, (x, dir) => dir != TrenchDir.Up));
        }
    }
}
