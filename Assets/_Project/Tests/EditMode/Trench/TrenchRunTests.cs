using NUnit.Framework;
using UnityEngine;

namespace PayDue.Tests
{
    /// <summary>
    /// Tes EditMode untuk TrenchRun (aturan dungeon The Trench) memakai denah buatan tangan:
    ///
    ///   y=2      .      KGab ── D ── Fish
    ///                            │
    ///   y=1    KArus   KRanjau   C ── Hull
    ///            │       ┊       │
    ///   y=0      S ───── A ───── B ── Boss
    ///          x=0     x=1     x=2   x=3
    ///
    /// ┊ = dinding retak (A ↔ KRanjau). Semua tes hanya lewat API publik; waktu selalu parameter.
    /// </summary>
    public class TrenchRunTests
    {
        private static readonly TrenchCell S = new TrenchCell(0, 0);
        private static readonly TrenchCell A = new TrenchCell(1, 0);
        private static readonly TrenchCell B = new TrenchCell(2, 0);
        private static readonly TrenchCell Boss = new TrenchCell(3, 0);
        private static readonly TrenchCell KArus = new TrenchCell(0, 1);
        private static readonly TrenchCell KRanjau = new TrenchCell(1, 1);
        private static readonly TrenchCell C = new TrenchCell(2, 1);
        private static readonly TrenchCell Hull = new TrenchCell(3, 1);
        private static readonly TrenchCell KGab = new TrenchCell(1, 2);
        private static readonly TrenchCell D = new TrenchCell(2, 2);
        private static readonly TrenchCell Fish = new TrenchCell(3, 2);

        private TrenchConfig config;
        private float now;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<TrenchConfig>();
            now = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(config);
        }

        private static TrenchDungeonLayout HandLayout()
        {
            var layout = new TrenchDungeonLayout(4, 3);
            foreach (TrenchCell cell in new[] { S, A, B, Boss, KArus, KRanjau, C, Hull, KGab, D, Fish }) layout.AddRoom(cell);
            layout.Connect(S, A, TrenchLinkKind.Open);
            layout.Connect(A, B, TrenchLinkKind.Open);
            layout.Connect(B, Boss, TrenchLinkKind.Open);
            layout.Connect(S, KArus, TrenchLinkKind.Open);
            layout.Connect(A, KRanjau, TrenchLinkKind.Hidden);
            layout.Connect(B, C, TrenchLinkKind.Open);
            layout.Connect(C, Hull, TrenchLinkKind.Open);
            layout.Connect(C, D, TrenchLinkKind.Open);
            layout.Connect(D, KGab, TrenchLinkKind.Open);
            layout.Connect(D, Fish, TrenchLinkKind.Open);

            layout.SetStart(S);
            layout.SetBoss(Boss);
            layout.SetKey(KArus, TrenchBranch.Arus);
            layout.SetKey(KRanjau, TrenchBranch.Ranjau);
            layout.SetKey(KGab, TrenchBranch.Gabungan);
            layout.SetReward(Hull, TrenchRoomRole.HullReward);
            layout.SetReward(Fish, TrenchRoomRole.FishReward);
            layout.Recompute();
            return layout;
        }

        private TrenchRun NewRun() => new TrenchRun(config, HandLayout());

        private static void Go(TrenchRun run, params TrenchDir[] path)
        {
            foreach (TrenchDir dir in path) Assert.IsTrue(run.Move(dir), $"Gagal bergerak {dir} dari {run.CurrentCell}");
        }

        private TrenchHitResult Hit(TrenchRun run)
        {
            TrenchHitResult result = run.RegisterHit(TrenchHitSource.BoostCrash, now);
            now += 10f;
            return result;
        }

        private void Destroy(TrenchRun run)
        {
            for (int i = 0; i < 10 && !run.IsDestroyed; i++) Hit(run);
            Assert.IsTrue(run.IsDestroyed);
        }

        /// <summary>Ambil ketiga kunci lewat jalur yang sah, berakhir di ruang KGab.</summary>
        private static void CollectAllKeys(TrenchRun run)
        {
            Go(run, TrenchDir.Up);
            Assert.IsTrue(run.PickUpKey(TrenchBranch.Arus));
            Go(run, TrenchDir.Down, TrenchDir.Right);
            Assert.IsTrue(run.BreakHiddenWall(TrenchDir.Up));
            Go(run, TrenchDir.Up);
            Assert.IsTrue(run.PickUpKey(TrenchBranch.Ranjau));
            Go(run, TrenchDir.Down, TrenchDir.Right, TrenchDir.Up, TrenchDir.Up, TrenchDir.Left);
            Assert.IsTrue(run.PickUpKey(TrenchBranch.Gabungan));
        }

        // ─────────────────────── Config ───────────────────────

        [Test]
        public void Config_AngkaAwal()
        {
            Assert.AreEqual(3, config.maxHull);
            Assert.AreEqual(1f, config.invulnerableAfterHit);
            Assert.AreEqual(0.4f, config.boostDuration);
            Assert.AreEqual(1.5f, config.boostCooldown);
            Assert.AreEqual(2f, config.sonarArrowDuration);
            Assert.AreEqual(4f, config.sonarCooldown);
            Assert.AreEqual(4, config.gridWidth);
            Assert.AreEqual(4, config.gridHeight);
            Assert.AreEqual(12, config.minRooms);
            Assert.AreEqual(14, config.maxRooms);
            Assert.AreEqual(1, config.minLoops);
            Assert.AreEqual(2, config.maxLoops);
            Assert.IsFalse(config.useFixedSeed);
            Assert.AreEqual(1, config.hullRepairAmount);
            Assert.AreEqual(3, config.fishSchoolCount);
            Assert.AreEqual(6, config.catchFishMax);
        }

        [Test]
        public void Config_DungeonSettingsMengikutiConfig()
        {
            config.gridWidth = 5;
            config.minRooms = 15;
            TrenchDungeonSettings s = config.DungeonSettings;
            Assert.AreEqual(5, s.Width);
            Assert.AreEqual(15, s.MinRooms);
        }

        // ─────────────────────── Awal ───────────────────────

        [Test]
        public void Mulai_DiStartDenganHullPenuhTanpaKunci()
        {
            TrenchRun run = NewRun();

            Assert.AreEqual(S, run.CurrentCell);
            Assert.AreEqual(TrenchRoomRole.Start, run.CurrentRole);
            Assert.AreEqual(3, run.Hull);
            Assert.AreEqual(0, run.PermanentKeyCount);
            Assert.IsFalse(run.HasSeenTutorial);
            Assert.IsTrue(run.IsInSafeRoom);
        }

        [Test]
        public void KeluarDariStart_TutorialDitandaiSudahDilihat()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);
            Assert.IsTrue(run.HasSeenTutorial);
            Assert.AreEqual(A, run.CurrentCell);
            Assert.IsTrue(run.HasVisited(A));
        }

        // ─────────────────────── Pintu ───────────────────────

        [Test]
        public void Move_LewatPintuTerbuka_Berhasil_LewatDinding_Gagal()
        {
            TrenchRun run = NewRun();

            Assert.IsFalse(run.Move(TrenchDir.Left), "Di luar grid");
            Assert.IsFalse(run.Move(TrenchDir.Down), "Di luar grid");
            Go(run, TrenchDir.Right, TrenchDir.Right);
            Assert.AreEqual(B, run.CurrentCell);
            Go(run, TrenchDir.Up, TrenchDir.Right);
            Assert.AreEqual(Hull, run.CurrentCell);
            Assert.IsFalse(run.Move(TrenchDir.Down), "Hull ↔ Boss tidak tersambung");
        }

        [Test]
        public void DindingRetak_TidakBisaDilewatiSebelumDihancurkan()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);

            Assert.IsFalse(run.CanMove(TrenchDir.Up));
            Assert.IsFalse(run.Move(TrenchDir.Up));
            Assert.AreEqual(A, run.CurrentCell);
        }

        [Test]
        public void DindingRetak_DihancurkanSekali_TerbukaDariDuaSisi()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);

            Assert.IsTrue(run.BreakHiddenWall(TrenchDir.Up));
            Assert.IsFalse(run.BreakHiddenWall(TrenchDir.Up), "Sudah hancur");
            Assert.IsTrue(run.IsWallBroken(A, TrenchDir.Up));
            Assert.IsTrue(run.IsWallBroken(KRanjau, TrenchDir.Down));
            Go(run, TrenchDir.Up, TrenchDir.Down, TrenchDir.Up);
            Assert.AreEqual(KRanjau, run.CurrentCell);
            Assert.AreEqual(1, run.BrokenWallCount);
        }

        [Test]
        public void DindingRetak_HanyaSambunganHiddenYangBisaDihancurkan()
        {
            TrenchRun run = NewRun();
            Assert.IsFalse(run.BreakHiddenWall(TrenchDir.Right), "Pintu terbuka bukan dinding retak");
            Assert.IsFalse(run.BreakHiddenWall(TrenchDir.Left), "Dinding biasa");
            Assert.IsFalse(run.BreakHiddenWall(TrenchDir.Up), "Pintu terbuka S ↔ KArus");
        }

        // ─────────────────────── Kunci ───────────────────────

        [Test]
        public void Kunci_HanyaBisaDiambilDiRuangannya()
        {
            TrenchRun run = NewRun();

            Assert.IsNull(run.KeyInCurrentRoom);
            Assert.IsFalse(run.PickUpKey(TrenchBranch.Arus));
            Go(run, TrenchDir.Up);
            Assert.AreEqual(TrenchBranch.Arus, run.KeyInCurrentRoom);
            Assert.IsFalse(run.PickUpKey(TrenchBranch.Ranjau), "Kunci lain tidak ada di sini");
            Assert.IsTrue(run.PickUpKey(TrenchBranch.Arus));
            Assert.IsFalse(run.PickUpKey(TrenchBranch.Arus), "Sudah diambil");
            Assert.IsNull(run.KeyInCurrentRoom);
            Assert.IsTrue(run.HasKey(TrenchBranch.Arus));
            Assert.AreEqual(1, run.PermanentKeyCount);
        }

        [Test]
        public void TigaKunci_PintuBossBisaDibuka()
        {
            TrenchRun run = NewRun();
            Assert.IsFalse(run.CanOpenBossDoor);
            Assert.AreEqual(3, run.MissingKeyCount);

            CollectAllKeys(run);

            Assert.AreEqual(3, run.PermanentKeyCount);
            Assert.AreEqual(0, run.MissingKeyCount);
            Assert.IsTrue(run.CanOpenBossDoor);
        }

        // ─────────────────────── Hull & respawn ───────────────────────

        [Test]
        public void Hit_DiRuangStartDanBoss_Diabaikan()
        {
            TrenchRun run = NewRun();
            Assert.AreEqual(TrenchHitResult.Ignored, Hit(run));
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Right);
            Assert.AreEqual(Boss, run.CurrentCell);
            Assert.AreEqual(TrenchHitResult.Ignored, Hit(run));
            Assert.AreEqual(3, run.Hull);
        }

        [Test]
        public void Hit_DiRuangBiasa_MengurangiHull_DenganJendelaKebal()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);

            Assert.AreEqual(TrenchHitResult.Damaged, run.RegisterHit(TrenchHitSource.Mine, 0f));
            Assert.AreEqual(TrenchHitResult.Ignored, run.RegisterHit(TrenchHitSource.Mine, 0.5f));
            Assert.AreEqual(TrenchHitResult.Damaged, run.RegisterHit(TrenchHitSource.Mine, 1.1f));
            Assert.AreEqual(1, run.Hull);
            Assert.AreEqual(TrenchHitResult.Destroyed, run.RegisterHit(TrenchHitSource.Mine, 5f));
            Assert.IsTrue(run.IsDestroyed);
            Assert.AreEqual(TrenchHitResult.Ignored, run.RegisterHit(TrenchHitSource.Mine, 10f));
        }

        [Test]
        public void Hancur_TidakBisaBergerakAtauMengambil()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);
            Destroy(run);

            Assert.IsFalse(run.Move(TrenchDir.Right));
            Assert.IsFalse(run.BreakHiddenWall(TrenchDir.Up));
        }

        [Test]
        public void Respawn_KembaliKeStart_HullPenuh_ProgresTetap()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Up);
            run.PickUpKey(TrenchBranch.Arus);
            Go(run, TrenchDir.Down, TrenchDir.Right);
            run.BreakHiddenWall(TrenchDir.Up);
            Go(run, TrenchDir.Right, TrenchDir.Up);
            Destroy(run);

            Assert.IsTrue(run.RespawnAtStart());

            Assert.AreEqual(S, run.CurrentCell);
            Assert.AreEqual(3, run.Hull);
            Assert.IsFalse(run.IsDestroyed);
            Assert.IsTrue(run.HasKey(TrenchBranch.Arus), "Kunci aman");
            Assert.IsTrue(run.IsWallBroken(A, TrenchDir.Up), "Dinding yang hancur tetap hancur");
        }

        [Test]
        public void Respawn_DitolakKalauBelumHancur()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);
            Assert.IsFalse(run.RespawnAtStart());
            Assert.AreEqual(A, run.CurrentCell);
        }

        [Test]
        public void Respawn_SetelahItuBisaTerkenaLagiTanpaMenungguKebal()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);
            run.RegisterHit(TrenchHitSource.Mine, 0f);
            run.RegisterHit(TrenchHitSource.Mine, 2f);
            run.RegisterHit(TrenchHitSource.Mine, 4f);
            run.RespawnAtStart();
            Go(run, TrenchDir.Right);
            Assert.AreEqual(TrenchHitResult.Damaged, run.RegisterHit(TrenchHitSource.Mine, 4.1f));
        }

        // ─────────────────────── Hadiah buntu ───────────────────────

        [Test]
        public void PerbaikanHull_SaatPenuh_TidakDipakai()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Up, TrenchDir.Right);

            Assert.IsTrue(run.IsHullRepairAvailable);
            Assert.AreEqual(TrenchHullRepairResult.HullFull, run.CollectHullRepair());
            Assert.IsTrue(run.IsHullRepairAvailable);
        }

        [Test]
        public void PerbaikanHull_SetelahTerkena_MenambahSatuLaluHabis()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Up, TrenchDir.Right);
            Hit(run);
            Hit(run);
            Assert.AreEqual(1, run.Hull);

            Assert.AreEqual(TrenchHullRepairResult.Repaired, run.CollectHullRepair());
            Assert.AreEqual(2, run.Hull);
            Assert.IsFalse(run.IsHullRepairAvailable);
            Assert.IsTrue(run.IsRewardCollected(Hull));
            Assert.AreEqual(TrenchHullRepairResult.None, run.CollectHullRepair());
        }

        [Test]
        public void PerbaikanHull_DiRuangLain_TidakAda()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right);
            Hit(run);
            Assert.AreEqual(TrenchHullRepairResult.None, run.CollectHullRepair());
        }

        [Test]
        public void IkanBonus_SekaliSaja()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Up, TrenchDir.Up, TrenchDir.Right);

            Assert.IsTrue(run.IsFishSchoolAvailable);
            Assert.AreEqual(3, run.CollectFishSchool());
            Assert.AreEqual(0, run.CollectFishSchool());
            Assert.IsFalse(run.IsFishSchoolAvailable);
        }

        [Test]
        public void Hadiah_TetapTerambilSetelahRespawn()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Up, TrenchDir.Up, TrenchDir.Right);
            run.CollectFishSchool();
            Go(run, TrenchDir.Left, TrenchDir.Down);
            Destroy(run);
            run.RespawnAtStart();

            Assert.IsTrue(run.IsRewardCollected(Fish));
        }

        // ─────────────────────── Sonar ───────────────────────

        [Test]
        public void Sonar_DariStart_MenunjukPintuKeKunciTerdekat()
        {
            TrenchRun run = NewRun();
            TrenchSonarTarget target = run.GetSonarTarget();
            Assert.AreEqual(TrenchSonarTargetKind.Door, target.Kind);
            Assert.AreEqual(TrenchDir.Up, target.Door);
        }

        [Test]
        public void Sonar_DiRuangKunci_MenunjukKunci_LaluPintuBerikutnya()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Up);
            Assert.AreEqual(TrenchSonarTargetKind.Key, run.GetSonarTarget().Kind);

            run.PickUpKey(TrenchBranch.Arus);
            TrenchSonarTarget target = run.GetSonarTarget();
            Assert.AreEqual(TrenchSonarTargetKind.Door, target.Kind);
            Assert.AreEqual(TrenchDir.Down, target.Door);
        }

        [Test]
        public void Sonar_MenunjukDindingRetakKalauItuJalurTerpendek()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Up);
            run.PickUpKey(TrenchBranch.Arus);
            Go(run, TrenchDir.Down, TrenchDir.Right);

            TrenchSonarTarget target = run.GetSonarTarget();
            Assert.AreEqual(TrenchSonarTargetKind.Door, target.Kind);
            Assert.AreEqual(TrenchDir.Up, target.Door, "Kunci Ranjau di balik dinding retak di atas A");
        }

        [Test]
        public void Sonar_SetelahTigaKunci_MenujuRuangBoss_LaluPintuBoss()
        {
            TrenchRun run = NewRun();
            CollectAllKeys(run);

            TrenchSonarTarget fromKGab = run.GetSonarTarget();
            Assert.AreEqual(TrenchSonarTargetKind.Door, fromKGab.Kind);
            Assert.AreEqual(TrenchDir.Right, fromKGab.Door);

            Go(run, TrenchDir.Right, TrenchDir.Down, TrenchDir.Down, TrenchDir.Right);
            Assert.IsTrue(run.IsInBossRoom);
            Assert.AreEqual(TrenchSonarTargetKind.BossDoor, run.GetSonarTarget().Kind);
        }

        [Test]
        public void Sonar_DiRuangBossTanpaKunciLengkap_MenunjukJalanKeluar()
        {
            TrenchRun run = NewRun();
            Go(run, TrenchDir.Right, TrenchDir.Right, TrenchDir.Right);
            TrenchSonarTarget target = run.GetSonarTarget();
            Assert.AreEqual(TrenchSonarTargetKind.Door, target.Kind);
            Assert.AreEqual(TrenchDir.Left, target.Door);
        }

        [Test]
        public void Sonar_Cooldown()
        {
            TrenchRun run = NewRun();
            Assert.IsTrue(run.TriggerSonar(0f));
            Assert.IsTrue(run.IsSonarArrowVisible(1.9f));
            Assert.IsFalse(run.IsSonarArrowVisible(2f));
            Assert.IsFalse(run.TriggerSonar(3f));
            Assert.AreEqual(1f, run.SonarCooldownRemaining(3f), 0.0001f);
            Assert.IsTrue(run.TriggerSonar(4f));
        }

        // ─────────────────────── Puzzle pintu boss ───────────────────────

        [Test]
        public void Puzzle_DitolakSebelumTigaKunci()
        {
            TrenchRun run = NewRun();
            Assert.AreEqual(TrenchKeyPlacement.Wrong, run.TryPlaceKey(TrenchBranch.Arus, TrenchBranch.Arus));
            Assert.IsFalse(run.IsSlotFilled(TrenchBranch.Arus));
        }

        [Test]
        public void Puzzle_BentukSalahMemantul_BentukBenarTerkunci_SelesaiSetelahTiga()
        {
            TrenchRun run = NewRun();
            CollectAllKeys(run);

            Assert.AreEqual(TrenchKeyPlacement.Wrong, run.TryPlaceKey(TrenchBranch.Arus, TrenchBranch.Ranjau));
            Assert.IsFalse(run.IsSlotFilled(TrenchBranch.Ranjau));
            Assert.AreEqual(TrenchKeyPlacement.Correct, run.TryPlaceKey(TrenchBranch.Arus, TrenchBranch.Arus));
            Assert.AreEqual(TrenchKeyPlacement.Correct, run.TryPlaceKey(TrenchBranch.Ranjau, TrenchBranch.Ranjau));
            Assert.IsFalse(run.IsPuzzleSolved);
            Assert.AreEqual(TrenchKeyPlacement.Correct, run.TryPlaceKey(TrenchBranch.Gabungan, TrenchBranch.Gabungan));
            Assert.IsTrue(run.IsPuzzleSolved);
            Assert.AreEqual(TrenchSonarTargetKind.None, run.GetSonarTarget().Kind);
        }

        // ─────────────────────── Slow-mo tangkap ikan ───────────────────────

        [Test]
        public void JendelaTangkap_BatasEnam_DanTutupSetelahEmpatDetik()
        {
            TrenchRun run = NewRun();
            run.OpenCatchWindow(100f);

            for (int i = 0; i < 6; i++) Assert.IsTrue(run.TryCatchFish(100f + i * 0.1f));
            Assert.IsFalse(run.TryCatchFish(101f), "Batas 6");
            Assert.AreEqual(6, run.FishCaught);
            Assert.IsTrue(run.IsCatchWindowOpen(103.9f));
            Assert.IsFalse(run.IsCatchWindowOpen(104f));
        }

        [Test]
        public void JendelaTangkap_DitutupManual_TangkapanTetap()
        {
            TrenchRun run = NewRun();
            run.OpenCatchWindow(0f);
            run.TryCatchFish(0.5f);
            run.CloseCatchWindow();

            Assert.IsFalse(run.IsCatchWindowOpen(1f));
            Assert.IsFalse(run.TryCatchFish(1f));
            Assert.AreEqual(1, run.FishCaught);
        }

        // ─────────────────────── Integrasi dengan generator ───────────────────────

        [Test]
        public void DenahAcak_SelaluBisaDiselesaikan_LewatJalurSonar()
        {
            for (int seed = 0; seed < 100; seed++)
            {
                TrenchDungeonLayout layout = TrenchDungeonLayout.Generate(config.DungeonSettings, seed);
                var run = new TrenchRun(config, layout);

                // Ikuti sonar seperti pemain: ambil kunci, hancurkan dinding retak yang ditunjuk, sampai pintu boss.
                for (int step = 0; step < 200 && run.GetSonarTarget().Kind != TrenchSonarTargetKind.BossDoor; step++)
                {
                    TrenchSonarTarget target = run.GetSonarTarget();
                    if (target.Kind == TrenchSonarTargetKind.Key)
                    {
                        Assert.IsTrue(run.PickUpKey(run.KeyInCurrentRoom.Value), $"seed {seed}");
                        continue;
                    }
                    Assert.AreEqual(TrenchSonarTargetKind.Door, target.Kind, $"seed {seed}: sonar buntu di {run.CurrentCell}");
                    TrenchDir dir = target.Door.Value;
                    if (!run.CanMove(dir)) Assert.IsTrue(run.BreakHiddenWall(dir), $"seed {seed}: pintu {dir} di {run.CurrentCell} tidak bisa dilewati");
                    Assert.IsTrue(run.Move(dir), $"seed {seed}");
                }

                Assert.IsTrue(run.IsInBossRoom, $"seed {seed}: tidak sampai ruang boss");
                Assert.IsTrue(run.CanOpenBossDoor, $"seed {seed}");
            }
        }
    }
}
