using System;
using System.Collections.Generic;

namespace PayDue.Tests
{
    /// <summary>
    /// Pembantu tes: menyusun kejadian untuk BossBrain seperti yang nanti dikirim scene.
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

        /// <summary>Selesaikan semua serangan siklus berjalan sampai boss lengah.</summary>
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

        public void ReachGauge()
        {
            ReachVulnerable();
            if (!Brain.TryHarpoonHit(Brain.ActiveWeakness))
                throw new InvalidOperationException("Harpoon ke kelemahan aktif saat lengah seharusnya menancap.");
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

        /// <summary>Hancurkan semua segmen fase berjalan (berakhir di Transition atau Stunned).</summary>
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

        /// <summary>Bawa brain ke state tertentu lewat urutan kejadian yang sah.</summary>
        public void ReachState(BossState state)
        {
            switch (state)
            {
                case BossState.Intro: break;
                case BossState.Attack: FinishIntro(); break;
                case BossState.Vulnerable: ReachVulnerable(); break;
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
