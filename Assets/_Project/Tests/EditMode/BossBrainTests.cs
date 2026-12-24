using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace PayDue.Tests
{
    /// <summary>
    /// Tes EditMode untuk BossBrain 4 tahap (Atas -> Tengah -> Bawah -> Final Kepala),
    /// serang saat pattern berjalan + momen Lengah ala Hades, mekanik Clicker makin berat per fase,
    /// serta 5 varian pola Soul Knight + Laser + Blast.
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

        private void UseRuleBreakingCycles()
        {
            const BossPattern All = BossPattern.FanBalls | BossPattern.SweepLaser | BossPattern.DelayedBlast |
                                    BossPattern.RadialBurst | BossPattern.MicroSwarm | BossPattern.SpiralVortex |
                                    BossPattern.OrbitingOrbs | BossPattern.AutoRifleStream;
            for (int i = 0; i < BossConfig.PhaseCount; i++)
            {
                config.phases[i].cycles = new[] { new BossCycle(All, BossPattern.SweepLaser | BossPattern.DelayedBlast) };
            }
        }

        private static void PlayMixedRunToStunned(BossBrainDriver d)
        {
            d.FinishIntro();
            int guard = 0;
            while (d.Brain.State != BossState.Stunned)
            {
                d.LetVulnerableTimeOut();
                d.FailGauge();
                d.Brain.AttackFinished();
                d.WinGauge();
                d.FinishTransition();
                Assert.Less(++guard, 80, "Pertarungan tidak pernah mencapai Pingsan.");
            }
        }

        // ─────────────────────── Tahap & Pola ───────────────────────

        [Test]
        public void AfterIntro_IsPhase1Attack_AndTopTentaclesAreImmediatelyTargetable()
        {
            var d = NewDriver();
            Assert.AreEqual(BossState.Intro, d.Brain.State);

            d.Brain.IntroFinished();

            Assert.AreEqual(BossState.Attack, d.Brain.State);
            Assert.AreEqual(1, d.Brain.Phase);
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.KnobLeft));
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.KnobRight));
            Assert.IsFalse(d.Brain.IsWeaknessTargetable(BossWeakness.MidLeft));
            Assert.IsFalse(d.Brain.IsWeaknessTargetable(BossWeakness.Throat));
        }

        [Test]
        public void PlayerCanHarpoonActiveTentacleMidAttack_WithoutWaitingForCycleEnd()
        {
            var d = NewDriver();
            d.FinishIntro();
            Assert.AreEqual(BossState.Attack, d.Brain.State);

            Assert.IsTrue(d.Brain.TryHarpoonHit(BossWeakness.KnobRight));
            Assert.AreEqual(BossState.LatchClicker, d.Brain.State);
            Assert.AreEqual(BossWeakness.KnobRight, d.Brain.LatchedWeakness);
            Assert.IsFalse(d.Brain.LatchedDuringVulnerable);

            d.CompleteLatchClicker();
            Assert.AreEqual(BossState.Gauge, d.Brain.State);
            d.Brain.GaugeSucceeded();

            // Tentakel kanan atas langsung hancur; kiri atas masih aktif!
            Assert.IsTrue(d.Brain.IsWeaknessBroken(BossWeakness.KnobRight));
            Assert.IsFalse(d.Brain.IsWeaknessBroken(BossWeakness.KnobLeft));
            Assert.IsFalse(d.Brain.TryHarpoonHit(BossWeakness.KnobRight));
            Assert.IsTrue(d.Brain.TryHarpoonHit(BossWeakness.KnobLeft));
        }

        [Test]
        public void HadesVulnerableWindow_MakesClickerEasierThanMidAttack()
        {
            var dAttack = NewDriver();
            dAttack.FinishIntro();
            Assert.IsTrue(dAttack.Brain.TryHarpoonHit(BossWeakness.KnobLeft));
            Assert.IsFalse(dAttack.Brain.LatchedDuringVulnerable);
            dAttack.Brain.RegisterLatchClick();
            float gainDuringAttack = dAttack.Brain.ClickerProgress - BossBrain.InitialClickerProgress;
            float durationDuringAttack = dAttack.Brain.ClickerDuration;

            var dVuln = NewDriver();
            dVuln.ReachVulnerable();
            Assert.IsTrue(dVuln.Brain.IsHadesVulnerable);
            Assert.IsTrue(dVuln.Brain.TryHarpoonHit(BossWeakness.KnobLeft));
            Assert.IsTrue(dVuln.Brain.LatchedDuringVulnerable);
            dVuln.Brain.RegisterLatchClick();
            float gainDuringVuln = dVuln.Brain.ClickerProgress - BossBrain.InitialClickerProgress;
            float durationDuringVuln = dVuln.Brain.ClickerDuration;

            Assert.Greater(gainDuringVuln, gainDuringAttack);
            Assert.Greater(durationDuringVuln, durationDuringAttack);
        }

        [Test]
        public void ClickerGetsHeavierEachPhase_AndFailsIntoCounterAttackOnTimeout()
        {
            float prevGain = float.MaxValue;
            float prevDecay = -1f;
            for (int p = 1; p <= BossConfig.PhaseCount; p++)
            {
                BossPhaseConfig cfg = config.GetPhase(p);
                Assert.Less(cfg.clickerGainPerClick, prevGain, $"Fase {p} harus lebih berat dari fase {p - 1}.");
                Assert.Greater(cfg.clickerDecayRate, prevDecay, $"Decay fase {p} harus lebih cepat dari fase {p - 1}.");
                prevGain = cfg.clickerGainPerClick;
                prevDecay = cfg.clickerDecayRate;
            }

            var d = NewDriver();
            d.ReachLatchClicker();
            d.Brain.TickClicker(d.Brain.ClickerDuration + 0.1f);

            Assert.AreEqual(BossState.CounterAttack, d.Brain.State);
            Assert.AreEqual(BossWeakness.None, d.Brain.LatchedWeakness);
        }

        [Test]
        public void FourPhaseTierProgression_Top_Mid_Bottom_Head_ToStunnedAndCaptured()
        {
            var d = NewDriver();
            d.FinishIntro();

            // Phase 1: Top Tentacles
            Assert.AreEqual(1, d.Brain.Phase);
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.KnobLeft));
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.KnobRight));
            d.ClearPhase();
            Assert.AreEqual(BossState.Transition, d.Brain.State);
            d.FinishTransition();

            // Phase 2: Mid Tentacles
            Assert.AreEqual(2, d.Brain.Phase);
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.MidLeft));
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.MidRight));
            Assert.IsFalse(d.Brain.IsWeaknessTargetable(BossWeakness.LowLeft));
            d.ClearPhase();
            Assert.AreEqual(BossState.Transition, d.Brain.State);
            d.FinishTransition();

            // Phase 3: Bottom Tentacles
            Assert.AreEqual(3, d.Brain.Phase);
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.LowLeft));
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.LowRight));
            Assert.IsFalse(d.Brain.IsWeaknessTargetable(BossWeakness.Throat));
            d.ClearPhase();
            Assert.AreEqual(BossState.Transition, d.Brain.State);
            d.FinishTransition();

            // Phase 4: Final Head
            Assert.AreEqual(4, d.Brain.Phase);
            Assert.IsTrue(d.Brain.IsWeaknessTargetable(BossWeakness.Throat));
            d.ClearPhase();
            Assert.AreEqual(BossState.Stunned, d.Brain.State);

            // Final Net -> Captured
            Assert.IsTrue(d.Brain.TryNetHit());
            Assert.AreEqual(BossState.FinalGauge, d.Brain.State);
            d.Brain.GaugeFailed();
            Assert.AreEqual(BossState.Stunned, d.Brain.State);
            Assert.IsTrue(d.Brain.TryNetHit());
            d.Brain.GaugeSucceeded();
            Assert.AreEqual(BossState.Captured, d.Brain.State);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void NoAttackRunsMoreThanTwoPatterns_AndRespectsPhaseAvailability(bool ruleBreakingData)
        {
            if (ruleBreakingData) UseRuleBreakingCycles();
            var d = NewDriver();
            PlayMixedRunToStunned(d);

            Assert.That(d.Attacks.Select(a => a.Phase).Distinct(), Is.EquivalentTo(new[] { 1, 2, 3, 4 }));
            foreach (var attack in d.Attacks)
            {
                Assert.LessOrEqual(BossBrain.CountPatterns(attack.Patterns), 2,
                    $"Fase {attack.Phase} siklus {attack.Cycle}: {attack.Patterns}");
                Assert.AreEqual(BossPattern.None, attack.Patterns & ~BossBrain.PatternsAvailableIn(attack.Phase),
                    $"Fase {attack.Phase} memakai pola yang belum tersedia: {attack.Patterns}");
            }
        }

        [Test]
        public void LaserSource_IsNoneInPhase1_AndMouthInPhases2To4()
        {
            var d = NewDriver();
            d.FinishIntro();
            Assert.AreEqual(LaserSource.None, d.Brain.LaserSource);

            for (int p = 2; p <= 4; p++)
            {
                d.ReachPhase(p);
                Assert.AreEqual(LaserSource.Mouth, d.Brain.LaserSource);
            }
        }

        [TestCase(BossState.Intro)]
        [TestCase(BossState.Transition)]
        [TestCase(BossState.Stunned)]
        public void Weakness_CannotBeHarpooned_DuringBlockedStates(BossState state)
        {
            var d = NewDriver();
            d.ReachState(state);

            foreach (BossWeakness w in System.Enum.GetValues(typeof(BossWeakness)))
            {
                Assert.IsFalse(d.Brain.TryHarpoonHit(w), $"{w} menancap saat {state}");
            }
            Assert.AreEqual(state, d.Brain.State);
        }

        [TestCase(BossState.Intro)]
        [TestCase(BossState.Attack)]
        [TestCase(BossState.Vulnerable)]
        [TestCase(BossState.LatchClicker)]
        [TestCase(BossState.Gauge)]
        [TestCase(BossState.CounterAttack)]
        [TestCase(BossState.Transition)]
        [TestCase(BossState.Stunned)]
        [TestCase(BossState.FinalGauge)]
        public void OxygenDepleted_FromAnyState_GivesDefeatedExactlyOnce(BossState state)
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
        public void Captured_EmitsRareFishCaughtExactlyOnce()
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

            Assert.AreEqual(BossState.Captured, d.Brain.State);
            Assert.AreEqual(1, caught);
        }

        [Test]
        public void CheckpointStartPhase_MarksEarlierTentaclesBroken_AndTargetsCurrentPhase()
        {
            var brain = new BossBrain(config, startPhase: 3);
            brain.IntroFinished();

            Assert.AreEqual(3, brain.Phase);
            Assert.AreEqual(BossState.Attack, brain.State);
            Assert.AreEqual(config.GetPhase(3).weaknessSegments, brain.SegmentsRemaining);
            Assert.IsTrue(brain.IsWeaknessBroken(BossWeakness.KnobLeft));
            Assert.IsTrue(brain.IsWeaknessBroken(BossWeakness.KnobRight));
            Assert.IsTrue(brain.IsWeaknessBroken(BossWeakness.MidLeft));
            Assert.IsTrue(brain.IsWeaknessBroken(BossWeakness.MidRight));
            Assert.IsFalse(brain.IsWeaknessBroken(BossWeakness.LowLeft));
            Assert.IsFalse(brain.IsWeaknessBroken(BossWeakness.LowRight));
            Assert.IsTrue(brain.IsWeaknessTargetable(BossWeakness.LowLeft));
            Assert.IsTrue(brain.IsWeaknessTargetable(BossWeakness.LowRight));
            Assert.IsFalse(brain.IsWeaknessTargetable(BossWeakness.Throat));
        }
    }
}
