using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace PayDue.Tests
{
    /// <summary>
    /// Tes EditMode untuk setiap poin "Seam BossBrain" di Spec Boss Dark Abyss
    /// (Bagian 1, 3, 4, 6, dan kejadian segmen di Bagian 7).
    /// </summary>
    public class BossBrainTests
    {
        private BossConfig config;

        [SetUp]
        public void SetUp()
        {
            config = ScriptableObject.CreateInstance<BossConfig>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(config);
        }

        private BossBrainDriver NewDriver() => new BossBrainDriver(config);

        /// <summary>Config dengan data siklus yang sengaja melanggar aturan: brain tetap harus menegakkannya.</summary>
        private void UseRuleBreakingCycles()
        {
            const BossPattern All = BossPattern.FanBalls | BossPattern.SweepLaser | BossPattern.DelayedBlast;
            config.phases[0].cycles = new[] { new BossCycle(BossPattern.SweepLaser, All), new BossCycle(BossPattern.DelayedBlast) };
            config.phases[1].cycles = new[] { new BossCycle(All, BossPattern.SweepLaser | BossPattern.FanBalls), new BossCycle(All) };
            config.phases[2].cycles = new[] { new BossCycle(All, All, All) };
        }

        /// <summary>Main dari intro sampai pingsan dengan campuran waktu habis, gauge gagal dan berhasil.</summary>
        private static void PlayMixedRunToStunned(BossBrainDriver d)
        {
            d.FinishIntro();
            int guard = 0;
            while (d.Brain.State != BossState.Stunned)
            {
                d.LetVulnerableTimeOut();
                d.FailGauge();
                d.Brain.AttackFinished(); // serangan balasan selesai
                d.WinGauge();
                d.FinishTransition();
                Assert.Less(++guard, 50, "Pertarungan tidak pernah mencapai Pingsan.");
            }
        }

        // ─────────────────────── Bagian 1 ───────────────────────

        [Test]
        public void Bagian1_AfterIntro_IsPhase1FirstCycleAndWeaknessNotLit()
        {
            var d = NewDriver();
            Assert.AreEqual(BossState.Intro, d.Brain.State);

            d.Brain.IntroFinished();

            Assert.AreEqual(BossState.Attack, d.Brain.State);
            Assert.AreEqual(1, d.Brain.Phase);
            Assert.AreEqual(1, d.Brain.CycleNumber);
            Assert.AreEqual(0, d.Brain.AttackIndex);
            Assert.AreEqual(BossWeakness.None, d.Brain.ActiveWeakness);
            Assert.IsFalse(d.Brain.IsWeaknessLit);
        }

        // ─────────────────────── Bagian 3 ───────────────────────

        [Test]
        public void Bagian3_Phase1_OnlyEverSelectsFanBalls()
        {
            var d = NewDriver();
            d.FinishIntro();
            for (int i = 0; i < 10; i++) d.LetVulnerableTimeOut();
            d.FailGauge();
            d.Brain.AttackFinished();
            d.ClearPhase();

            var phase1 = d.Attacks.Where(a => a.Phase == 1).ToList();
            Assert.IsNotEmpty(phase1);
            Assert.That(phase1.Select(a => a.Patterns), Is.All.EqualTo(BossPattern.FanBalls));
        }

        [Test]
        public void Bagian3_Phase1_OnlyFanBalls_EvenWithRuleBreakingData()
        {
            UseRuleBreakingCycles();
            var d = NewDriver();
            d.FinishIntro();
            for (int i = 0; i < 6; i++) d.LetVulnerableTimeOut();

            Assert.That(d.Attacks.Select(a => a.Patterns), Is.All.EqualTo(BossPattern.FanBalls));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Bagian3_NoAttackRunsMoreThanTwoPatterns_InAnyPhase(bool ruleBreakingData)
        {
            if (ruleBreakingData) UseRuleBreakingCycles();
            var d = NewDriver();
            PlayMixedRunToStunned(d);

            Assert.That(d.Attacks.Select(a => a.Phase).Distinct(), Is.EquivalentTo(new[] { 1, 2, 3 }));
            foreach (var attack in d.Attacks)
            {
                Assert.LessOrEqual(BossBrain.CountPatterns(attack.Patterns), 2,
                    $"Fase {attack.Phase} siklus {attack.Cycle}: {attack.Patterns}");
                Assert.AreEqual(BossPattern.None, attack.Patterns & ~BossBrain.PatternsAvailableIn(attack.Phase),
                    $"Fase {attack.Phase} memakai pola yang belum tersedia: {attack.Patterns}");
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void Bagian3_FirstCycleWithNewPattern_ContainsOnlyThatPattern(bool ruleBreakingData)
        {
            if (ruleBreakingData) UseRuleBreakingCycles();
            var d = NewDriver();
            PlayMixedRunToStunned(d);

            for (int phase = 1; phase <= BossConfig.PhaseCount; phase++)
            {
                BossPattern newPattern = BossBrain.NewPatternsIn(phase);
                var cycles = d.Attacks
                    .Where(a => a.Phase == phase && !a.IsCounter)
                    .GroupBy(a => a.Cycle)
                    .OrderBy(g => g.Key)
                    .ToList();

                var firstWithNew = cycles.First(g => g.Any(a => (a.Patterns & newPattern) != 0));
                Assert.That(firstWithNew.Select(a => a.Patterns), Is.All.EqualTo(newPattern),
                    $"Fase {phase}, siklus {firstWithNew.Key} harus hanya berisi {newPattern}");
            }
        }

        [Test]
        public void Bagian3_LaserSource_IsSensorInPhase2_AndMouthInPhase3()
        {
            var d = NewDriver();
            d.FinishIntro();
            Assert.AreEqual(LaserSource.None, d.Brain.LaserSource);

            d.ReachPhase(2);
            Assert.AreEqual(LaserSource.Sensor, d.Brain.LaserSource);

            d.ReachPhase(3);
            Assert.AreEqual(3, d.Brain.Phase);
            Assert.AreEqual(LaserSource.Mouth, d.Brain.LaserSource);
        }

        [Test]
        public void Bagian3_GaugeFailed_TriggersCounterAttackBeforeNextCycle()
        {
            var d = NewDriver();
            d.ReachGauge();
            int cycleBefore = d.Brain.CycleNumber;
            int attacksBefore = d.Attacks.Count;

            d.Brain.GaugeFailed();

            Assert.AreEqual(BossState.CounterAttack, d.Brain.State);
            Assert.AreEqual(cycleBefore, d.Brain.CycleNumber, "Siklus berikutnya belum boleh dimulai.");
            Assert.AreEqual(attacksBefore + 1, d.Attacks.Count);
            var counter = d.Attacks.Last();
            Assert.IsTrue(counter.IsCounter);
            Assert.AreEqual(BossPattern.FanBalls, counter.Patterns);
            Assert.AreEqual(config.counterAttackTelegraph, d.Brain.CurrentTelegraphDuration);

            d.Brain.AttackFinished();

            Assert.AreEqual(BossState.Attack, d.Brain.State);
            Assert.AreEqual(cycleBefore + 1, d.Brain.CycleNumber);
            Assert.IsFalse(d.Attacks.Last().IsCounter);
        }

        // ─────────────────────── Bagian 4 ───────────────────────

        [TestCase(BossState.Intro)]
        [TestCase(BossState.Attack)]
        [TestCase(BossState.CounterAttack)]
        [TestCase(BossState.Transition)]
        [TestCase(BossState.Stunned)]
        public void Bagian4_Weakness_CannotBeHarpooned_WhenNotVulnerable(BossState state)
        {
            var d = NewDriver();
            d.ReachState(state);

            foreach (BossWeakness w in System.Enum.GetValues(typeof(BossWeakness)))
            {
                Assert.IsFalse(d.Brain.TryHarpoonHit(w), $"{w} menancap saat {state}");
            }
            Assert.AreEqual(state, d.Brain.State);
        }

        [Test]
        public void Bagian4_Harpoon_OnInactiveWeakness_Bounces_EvenWhenVulnerable()
        {
            var d = NewDriver();
            d.ReachVulnerable();
            Assert.AreEqual(BossWeakness.KnobLeft, d.Brain.ActiveWeakness);

            Assert.IsFalse(d.Brain.TryHarpoonHit(BossWeakness.KnobRight));
            Assert.IsFalse(d.Brain.TryHarpoonHit(BossWeakness.Throat));
            Assert.IsFalse(d.Brain.TryHarpoonHit(BossWeakness.None));
            Assert.AreEqual(BossState.Vulnerable, d.Brain.State);
        }

        [Test]
        public void Bagian4_Vulnerable_DoesNotEnd_WhileGaugeRuns_EvenPastItsTime()
        {
            var d = NewDriver();
            d.ReachVulnerable();
            d.Brain.Tick(1f);
            float remaining = d.Brain.VulnerableTimeRemaining;
            Assert.IsTrue(d.Brain.TryHarpoonHit(d.Brain.ActiveWeakness));

            d.Brain.Tick(config.GetPhase(1).vulnerableDuration * 10f);

            Assert.AreEqual(BossState.Gauge, d.Brain.State);
            Assert.IsTrue(d.Brain.IsWeaknessLit);
            Assert.AreEqual(remaining, d.Brain.VulnerableTimeRemaining, 1e-5f);
        }

        [Test]
        public void Bagian4_GaugeSuccess_RemovesExactlyOneSegment()
        {
            var d = NewDriver();
            d.ReachGauge();
            int before = d.Brain.SegmentsRemaining;

            d.Brain.GaugeSucceeded();

            Assert.AreEqual(before - 1, d.Brain.SegmentsRemaining);
        }

        [Test]
        public void Bagian4_GaugeFailed_DoesNotChangeSegments()
        {
            var d = NewDriver();
            d.WinGauge(); // segmen yang sudah hancur tidak boleh pulih
            d.ReachGauge();
            int before = d.Brain.SegmentsRemaining;

            d.Brain.GaugeFailed();
            d.Brain.AttackFinished();

            Assert.AreEqual(before, d.Brain.SegmentsRemaining);
        }

        [Test]
        public void Bagian4_Phase1_KnobAlternatesLeftRight_EveryVulnerableWindow()
        {
            var d = NewDriver();
            d.LetVulnerableTimeOut();      // jendela 1: dilewatkan
            d.FailGauge();                 // jendela 2: gauge gagal
            d.Brain.AttackFinished();
            d.WinGauge();                  // jendela 3: berhasil
            d.LetVulnerableTimeOut();      // jendela 4
            d.WinGauge();                  // jendela 5

            Assert.AreEqual(new[]
            {
                BossWeakness.KnobLeft, BossWeakness.KnobRight, BossWeakness.KnobLeft,
                BossWeakness.KnobRight, BossWeakness.KnobLeft,
            }, d.VulnerableLog);
            Assert.AreEqual(1, d.Brain.Phase);
        }

        [Test]
        public void Bagian4_ThreeSuccessfulGauges_MoveBossToNextPhase()
        {
            var d = NewDriver();
            d.WinGauge();
            d.WinGauge();
            Assert.AreEqual(1, d.Brain.Phase);
            Assert.AreNotEqual(BossState.Transition, d.Brain.State);

            d.WinGauge();
            Assert.AreEqual(BossState.Transition, d.Brain.State);

            d.FinishTransition();
            Assert.AreEqual(2, d.Brain.Phase);
            Assert.AreEqual(BossState.Attack, d.Brain.State);
            Assert.AreEqual(config.GetPhase(2).weaknessSegments, d.Brain.SegmentsRemaining);
            Assert.AreEqual(1, d.Brain.CycleNumber);
        }

        // ─────────────────────── Bagian 6 ───────────────────────

        [Test]
        public void Bagian6_StateSequence_IntroToCaptured_FollowsStateMachine()
        {
            var d = NewDriver();
            var b = d.Brain;

            b.IntroFinished();                                      // Intro -> Attack
            d.FinishCycle(); b.TryHarpoonHit(b.ActiveWeakness);      // -> V -> G
            b.GaugeSucceeded();                                      // segmen 2 -> Attack
            d.FinishCycle(); b.Tick(10f);                            // -> V -> waktu habis -> Attack
            d.FinishCycle(); b.TryHarpoonHit(b.ActiveWeakness);      // -> V -> G
            b.GaugeFailed(); b.AttackFinished();                     // -> CounterAttack -> Attack
            d.WinGauge();                                            // -> V -> G -> Attack (segmen 1)
            d.WinGauge();                                            // -> V -> G -> Transition
            b.Tick(10f);                                             // -> Attack (fase 2)
            d.WinGauge(); d.WinGauge(); d.WinGauge();                // fase 2 -> Transition
            b.Tick(10f);                                             // -> Attack (fase 3)
            d.WinGauge(); d.WinGauge(); d.WinGauge();                // fase 3 -> Stunned
            b.TryNetHit();                                           // -> FinalGauge
            b.GaugeFailed();                                         // -> Stunned
            b.TryNetHit();                                           // -> FinalGauge
            b.GaugeSucceeded();                                      // -> Captured

            CollectionAssert.AreEqual(BuildExpected(), d.StateLog);
            Assert.AreEqual(BossState.Captured, b.State);
        }

        private static List<BossState> BuildExpected()
        {
            const BossState A = BossState.Attack, V = BossState.Vulnerable, G = BossState.Gauge;
            var e = new List<BossState>
            {
                // Fase 1
                A, V, G, A,                 // segmen 3 -> 2
                V, A,                       // lengah terlewat
                V, G, BossState.CounterAttack, A, // gauge gagal
                V, G, A,                    // segmen 2 -> 1
                V, G, BossState.Transition, // segmen 1 -> 0
                // Fase 2
                A, V, G, A, V, G, A, V, G, BossState.Transition,
                // Fase 3
                A, V, G, A, V, G, A, V, G, BossState.Stunned,
                // Jala dan gauge final
                BossState.FinalGauge, BossState.Stunned, BossState.FinalGauge, BossState.Captured,
            };
            return e;
        }

        [Test]
        public void Bagian6_NoPatternSelected_DuringTransitionAndStunned()
        {
            var d = NewDriver();
            d.FinishIntro();
            d.ClearPhase();
            Assert.AreEqual(BossState.Transition, d.Brain.State);
            int attacksAtTransition = d.Attacks.Count;

            for (int i = 0; i < 10; i++)
            {
                d.Brain.AttackFinished();
                d.Brain.Tick(0.1f);
                if (d.Brain.State != BossState.Transition) break;
                Assert.AreEqual(BossPattern.None, d.Brain.CurrentPatterns);
            }
            Assert.AreEqual(attacksAtTransition, d.Attacks.Count, "Ada pola dipilih selama Transition.");

            d.ReachStunned();
            int attacksAtStunned = d.Attacks.Count;
            for (int i = 0; i < 10; i++)
            {
                d.Brain.AttackFinished();
                d.Brain.Tick(5f);
                Assert.AreEqual(BossState.Stunned, d.Brain.State);
                Assert.AreEqual(BossPattern.None, d.Brain.CurrentPatterns);
            }
            Assert.AreEqual(attacksAtStunned, d.Attacks.Count, "Ada pola dipilih selama Stunned.");
            Assert.IsFalse(d.Attacks.Any(a => a.StateWhenStarted == BossState.Transition || a.StateWhenStarted == BossState.Stunned));
        }

        [Test]
        public void Bagian6_FinalGaugeFailed_ReturnsToStunned_NotPhase3()
        {
            var d = NewDriver();
            d.ReachFinalGauge();
            int attacksBefore = d.Attacks.Count;

            d.Brain.GaugeFailed();

            Assert.AreEqual(BossState.Stunned, d.Brain.State);
            Assert.AreEqual(3, d.Brain.Phase);
            Assert.AreEqual(BossPattern.None, d.Brain.CurrentPatterns);
            Assert.AreEqual(attacksBefore, d.Attacks.Count);
            Assert.IsTrue(d.Brain.TryNetHit(), "Pemain harus bisa melempar jala lagi.");
        }

        [TestCase(BossState.Intro)]
        [TestCase(BossState.Attack)]
        [TestCase(BossState.Vulnerable)]
        [TestCase(BossState.Gauge)]
        [TestCase(BossState.CounterAttack)]
        [TestCase(BossState.Transition)]
        [TestCase(BossState.Stunned)]
        [TestCase(BossState.FinalGauge)]
        public void Bagian6_OxygenDepleted_FromAnyState_GivesDefeated(BossState state)
        {
            var d = NewDriver();
            int defeatedEvents = 0;
            d.Brain.Defeated += () => defeatedEvents++;
            d.ReachState(state);

            d.Brain.OxygenDepleted();
            d.Brain.OxygenDepleted();

            Assert.AreEqual(BossState.Defeated, d.Brain.State);
            Assert.AreEqual(1, defeatedEvents);
            Assert.AreEqual(BossPattern.None, d.Brain.CurrentPatterns);
        }

        [Test]
        public void Bagian6_Captured_EmitsRareFishCaughtExactlyOnce()
        {
            var d = NewDriver();
            int caught = 0;
            d.Brain.RareFishCaught += () => caught++;
            d.ReachFinalGauge();
            Assert.AreEqual(0, caught);

            d.Brain.GaugeSucceeded();
            d.Brain.GaugeSucceeded();
            d.Brain.TryNetHit();
            d.Brain.OxygenDepleted();
            d.Brain.Tick(10f);

            Assert.AreEqual(BossState.Captured, d.Brain.State);
            Assert.AreEqual(1, caught);
        }

        // ─────────────────────── Bagian 7 (kejadian dari BossBrain) ───────────────────────

        [Test]
        public void Bagian7_EachGaugeSuccess_EmitsSegmentDestroyed_ThirdEmitsWeaknessDestroyedInstead()
        {
            var d = NewDriver();
            var segmentEvents = new List<int>();
            var weaknessEvents = new List<int>();
            d.Brain.SegmentDestroyed += (phase, remaining) => segmentEvents.Add(remaining);
            d.Brain.WeaknessDestroyed += phase => weaknessEvents.Add(phase);

            d.WinGauge();
            d.WinGauge();
            Assert.AreEqual(new[] { 2, 1 }, segmentEvents);
            Assert.IsEmpty(weaknessEvents);

            d.WinGauge();
            Assert.AreEqual(new[] { 2, 1 }, segmentEvents, "Segmen ketiga tidak boleh mengeluarkan SegmentDestroyed.");
            Assert.AreEqual(new[] { 1 }, weaknessEvents);
        }
    }
}
