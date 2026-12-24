using System;
using System.Collections.Generic;

namespace PayDue.Tests
{
    /// <summary>
    /// Pembantu tes: menyusun kejadian untuk BossBrain 4 tahap (termasuk fase LatchClicker -> Gauge).
    /// </summary>
    internal sealed class BossBrainDriver
    {
        private const int SafetyLimit = 200;

        public readonly BossBrain Brain;
        public readonly List<BossState> StateLog = new List<BossState>();
        public readonly List<AttackRecord> Attacks = new List<AttackRecord>();
        public readonly List<BossWeakness> VulnerableLog = new List<BossWeakness>();

        public struct AttackRecord
        {
            public int Phase;
            public int Cycle;
            public BossPattern Patterns;
            public bool IsCounter;
            public BossState StateWhenStarted;
        }

        public BossBrainDriver(BossConfig config)
        {
            Brain = new BossBrain(config);
            Brain.StateChanged += (_, to) => StateLog.Add(to);
            Brain.AttackStarted += (patterns, isCounter) => Attacks.Add(new AttackRecord
            {
                Phase = Brain.Phase,
                Cycle = Brain.CycleNumber,
                Patterns = patterns,
                IsCounter = isCounter,
                StateWhenStarted = Brain.State,
            });
            Brain.VulnerableStarted += w => VulnerableLog.Add(w);
        }

        public void FinishIntro()
        {
            if (Brain.State == BossState.Intro) Brain.IntroFinished();
        }

        /// <summary>Selesaikan semua serangan siklus berjalan sampai boss lengah (Hades Hydra).</summary>
        public void FinishCycle()
        {
            FinishIntro();
            int guard = 0;
            while (Brain.State == BossState.Attack || Brain.State == BossState.CounterAttack)
            {
                Brain.AttackFinished();
                if (++guard > SafetyLimit) throw new InvalidOperationException("Siklus tidak pernah selesai.");
            }
        }

        public void ReachVulnerable()
        {
            if (Brain.State != BossState.Vulnerable) FinishCycle();
        }

        public BossWeakness PickAliveWeakness()
        {
            foreach (BossWeakness w in Enum.GetValues(typeof(BossWeakness)))
            {
                if (w != BossWeakness.None && BossBrain.OwnerPhaseOf(w) == Brain.Phase && !Brain.IsWeaknessBroken(w))
                    return w;
            }
            throw new InvalidOperationException($"Tidak ada kelemahan aktif di fase {Brain.Phase}.");
        }

        public void ReachLatchClicker()
        {
            ReachVulnerable();
            BossWeakness target = PickAliveWeakness();
            if (!Brain.TryHarpoonHit(target))
                throw new InvalidOperationException($"Harpoon ke {target} saat lengah seharusnya menempel.");
        }

        public void CompleteLatchClicker()
        {
            int guard = 0;
            while (Brain.State == BossState.LatchClicker)
            {
                Brain.RegisterLatchClick();
                if (++guard > SafetyLimit) throw new InvalidOperationException("Clicker tidak pernah penuh.");
            }
        }

        public void ReachGauge()
        {
            ReachLatchClicker();
            CompleteLatchClicker();
        }

        public void WinGauge()
        {
            ReachGauge();
            Brain.GaugeSucceeded();
        }

        public void FailGauge()
        {
            ReachGauge();
            Brain.GaugeFailed();
        }

        public void LetVulnerableTimeOut()
        {
            ReachVulnerable();
            Brain.Tick(Brain.VulnerableTimeRemaining + 0.01f);
        }

        public void ClearPhase()
        {
            int phase = Brain.Phase;
            int guard = 0;
            while (Brain.Phase == phase && Brain.State != BossState.Transition && Brain.State != BossState.Stunned)
            {
                WinGauge();
                if (++guard > SafetyLimit) throw new InvalidOperationException("Fase tidak pernah selesai.");
            }
        }

        public void FinishTransition()
        {
            if (Brain.State == BossState.Transition) Brain.Tick(Brain.TransitionTimeRemaining + 0.01f);
        }

        public void ReachPhase(int phase)
        {
            FinishIntro();
            while (Brain.Phase < phase)
            {
                ClearPhase();
                FinishTransition();
            }
        }

        public void ReachStunned()
        {
            ReachPhase(BossConfig.PhaseCount);
            ClearPhase();
        }

        public void ReachFinalGauge()
        {
            ReachStunned();
            Brain.TryNetHit();
        }

        public void ReachState(BossState state)
        {
            switch (state)
            {
                case BossState.Intro: break;
                case BossState.Attack: FinishIntro(); break;
                case BossState.Vulnerable: ReachVulnerable(); break;
                case BossState.LatchClicker: ReachLatchClicker(); break;
                case BossState.Gauge: ReachGauge(); break;
                case BossState.CounterAttack: FailGauge(); break;
                case BossState.Transition: FinishIntro(); ClearPhase(); break;
                case BossState.Stunned: ReachStunned(); break;
                case BossState.FinalGauge: ReachFinalGauge(); break;
                default: throw new ArgumentOutOfRangeException(nameof(state), state, null);
            }

            if (Brain.State != state)
                throw new InvalidOperationException($"Gagal mencapai {state}, sekarang {Brain.State}.");
        }
    }
}
