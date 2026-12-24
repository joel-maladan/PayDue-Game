using System;
using System.Collections.Generic;

namespace PayDue
{
    /// <summary>
    /// Otak boss Dark Abyss (4 tahap: Tentakel Atas -> Tengah -> Bawah -> Final Kepala):
    /// - Kelemahan tahap aktif dapat ditembak harpoon KAPAN SAJA (termasuk saat Attack berjalan).
    /// - Selesai 1 siklus serangan brutal -> masuk momen Lengah (ala Hades Hydra): boss diam + bonus clicker.
    /// - Harpoon kena kelemahan -> LatchClicker (spam klik mengisi bar, makin berat per fase) -> Gauge ->
    ///   berhasil: tentakel tersebut hancur & segmen-1 -> (sisa > 0 ? Attack : Transition / Stunned di fase 4).
    /// - Gagal clicker atau gagal gauge -> CounterAttack -> Attack.
    /// - Stunned -> jala -> FinalGauge -> Captured.
    /// </summary>
    public sealed class BossBrain
    {
        public const int MaxSimultaneousPatterns = 2;
        public const float InitialClickerProgress = 0.14f;

        private readonly BossConfig config;

        private BossPattern[] currentCycle = Array.Empty<BossPattern>();
        private int dataCycleIndex;
        private BossPattern pendingIntroductions;
        private float timer;
        private int brokenWeaknessMask;
        private bool rareFishEmitted;

        // ─────────────────────── STATE (dibaca visual) ───────────────────────
        public BossState State { get; private set; } = BossState.Intro;

        /// <summary>Tahap aktif, 1..4 (1=Atas, 2=Tengah, 3=Bawah, 4=Kepala).</summary>
        public int Phase { get; private set; } = 1;

        /// <summary>Nomor siklus di tahap ini, mulai 1. 0 sebelum siklus pertama.</summary>
        public int CycleNumber { get; private set; }

        /// <summary>Index serangan di dalam siklus yang sedang berjalan.</summary>
        public int AttackIndex { get; private set; }

        /// <summary>Jumlah serangan di siklus yang sedang berjalan.</summary>
        public int AttacksInCycle => currentCycle.Length;

        /// <summary>Pola yang sedang dijalankan. None di luar state Attack/CounterAttack.</summary>
        public BossPattern CurrentPatterns { get; private set; } = BossPattern.None;

        /// <summary>Kelemahan yang sedang ditancap harpoon (selama LatchClicker / Gauge), atau wakil fase saat Vulnerable.</summary>
        public BossWeakness ActiveWeakness { get; private set; } = BossWeakness.None;

        /// <summary>Kelemahan spesifik yang sedang ditempeli harpoon saat LatchClicker / Gauge.</summary>
        public BossWeakness LatchedWeakness { get; private set; } = BossWeakness.None;

        /// <summary>True jika harpoon menancap saat boss sedang Lengah (mendapat bonus clicker lebih ringan).</summary>
        public bool LatchedDuringVulnerable { get; private set; }

        /// <summary>True saat kelemahan sedang terbuka/disorot (Vulnerable, LatchClicker, Gauge).</summary>
        public bool IsWeaknessLit => State == BossState.Vulnerable || State == BossState.LatchClicker || State == BossState.Gauge;

        /// <summary>True khusus saat momen Lengah ala Hades Hydra.</summary>
        public bool IsHadesVulnerable => State == BossState.Vulnerable;

        /// <summary>Progress bar clicker saat ini (0..1).</summary>
        public float ClickerProgress { get; private set; }

        /// <summary>Sisa waktu clicker (detik).</summary>
        public float ClickerTimeRemaining { get; private set; }

        /// <summary>Durasi total clicker saat ini (untuk tampilan timer bar).</summary>
        public float ClickerDuration { get; private set; }

        /// <summary>Segmen kelemahan tahap ini yang tersisa.</summary>
        public int SegmentsRemaining { get; private set; }

        /// <summary>Sisa waktu lengah (detik). Dibekukan selama LatchClicker/Gauge.</summary>
        public float VulnerableTimeRemaining =>
            State == BossState.Vulnerable || State == BossState.LatchClicker || State == BossState.Gauge ? timer : 0f;

        /// <summary>Sisa waktu transisi fase (detik).</summary>
        public float TransitionTimeRemaining => State == BossState.Transition ? timer : 0f;

        /// <summary>Lama state saat ini sudah berjalan (detik).</summary>
        public float StateTime { get; private set; }

        /// <summary>Asal laser: selalu dari mulut pada fase yang memiliki SweepLaser.</summary>
        public LaserSource LaserSource =>
            (PatternsAvailableIn(Phase) & BossPattern.SweepLaser) == 0 ? LaserSource.None : LaserSource.Mouth;

        /// <summary>Telegraph serangan saat ini (serangan balasan lebih pendek).</summary>
        public float CurrentTelegraphDuration => State == BossState.CounterAttack
            ? config.counterAttackTelegraph
            : config.GetPhase(Phase).telegraphDuration;

        /// <summary>Parameter kesulitan gauge saat ini.</summary>
        public float GaugeSuccessZone => State == BossState.FinalGauge || State == BossState.Stunned
            ? config.finalGaugeSuccessZone
            : config.GetPhase(Phase).gaugeSuccessZone;

        public float GaugePullStrength => State == BossState.FinalGauge || State == BossState.Stunned
            ? config.finalGaugePullStrength
            : config.GetPhase(Phase).gaugePullStrength;

        /// <summary>Drain oksigen berhenti saat intro dan transisi.</summary>
        public bool IsOxygenDrainPaused => State == BossState.Intro || State == BossState.Transition;

        /// <summary>Boss sedang tidak boleh diserang/menyerang (intro, transisi).</summary>
        public bool IsInvulnerable => State == BossState.Intro || State == BossState.Transition;

        public bool IsFinished => State == BossState.Captured || State == BossState.Defeated;

        public BossConfig Config => config;

        // ─────────────────────── EVENTS (dibaca feedback) ───────────────────────
        public event Action<BossState, BossState> StateChanged;
        /// <summary>Serangan dimulai: pola, apakah serangan balasan.</summary>
        public event Action<BossPattern, bool> AttackStarted;
        public event Action<BossWeakness> VulnerableStarted;
        /// <summary>Harpoon menempel di titik kelemahan: mulai fase clicker.</summary>
        public event Action<BossWeakness, bool> LatchStarted;
        /// <summary>Satu klik clicker terdaftar: progress baru (0..1).</summary>
        public event Action<float> LatchClicked;
        /// <summary>Bar clicker penuh: harpoon tertancap dalam dan langsung masuk Gauge.</summary>
        public event Action<BossWeakness> LatchSucceeded;
        /// <summary>Waktu clicker habis: harpoon terpental dan boss menyerang balik.</summary>
        public event Action<BossWeakness> LatchFailed;
        /// <summary>Segmen hancur tapi tahap belum selesai: fase, sisa segmen.</summary>
        public event Action<int, int> SegmentDestroyed;
        /// <summary>Segmen terakhir tahap ini hancur: fase.</summary>
        public event Action<int> WeaknessDestroyed;
        public event Action<int> PhaseChanged;
        public event Action RareFishCaught;
        public event Action Defeated;

        public BossBrain(BossConfig config, int startPhase = 1)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            Phase = Math.Max(1, Math.Min(startPhase, BossConfig.PhaseCount));
            SegmentsRemaining = Math.Max(1, config.GetPhase(Phase).weaknessSegments);
            pendingIntroductions = NewPatternsIn(Phase);
            foreach (BossWeakness w in Enum.GetValues(typeof(BossWeakness)))
            {
                if (w != BossWeakness.None && OwnerPhaseOf(w) < Phase)
                    brokenWeaknessMask |= (1 << (int)w);
            }
        }

        // ─────────────────────── QUERY KELEMAHAN ───────────────────────
        public static int OwnerPhaseOf(BossWeakness weakness)
        {
            switch (weakness)
            {
                case BossWeakness.KnobLeft:
                case BossWeakness.KnobRight: return 1;
                case BossWeakness.MidLeft:
                case BossWeakness.MidRight: return 2;
                case BossWeakness.LowLeft:
                case BossWeakness.LowRight: return 3;
                case BossWeakness.Throat: return 4;
                default: return 0;
            }
        }

        public bool IsWeaknessBroken(BossWeakness weakness)
        {
            if (weakness == BossWeakness.None) return true;
            int owner = OwnerPhaseOf(weakness);
            if (owner < Phase) return true;
            if (owner == Phase && SegmentsRemaining <= 0) return true;
            return (brokenWeaknessMask & (1 << (int)weakness)) != 0;
        }

        /// <summary>
        /// True jika titik kelemahan ini sedang bisa ditembak harpoon (baik saat Attack maupun saat Lengah).
        /// </summary>
        public bool IsWeaknessTargetable(BossWeakness weakness)
        {
            if (weakness == BossWeakness.None) return false;
            if (State != BossState.Attack && State != BossState.Vulnerable && State != BossState.CounterAttack)
                return false;
            return OwnerPhaseOf(weakness) == Phase && !IsWeaknessBroken(weakness);
        }

        // ─────────────────────── INPUT: waktu ───────────────────────
        /// <summary>Majukan waktu simulasi boss (BossTime.Delta).</summary>
        public void Tick(float deltaTime)
        {
            if (deltaTime <= 0f || IsFinished) return;
            StateTime += deltaTime;

            switch (State)
            {
                case BossState.Vulnerable:
                    timer -= deltaTime;
                    if (timer <= 0f)
                    {
                        ActiveWeakness = BossWeakness.None;
                        StartNextCycle();
                    }
                    break;

                case BossState.Transition:
                    timer -= deltaTime;
                    if (timer <= 0f) BeginPhase(Phase + 1);
                    break;
            }
        }

        /// <summary>
        /// Majukan timer & surut bar clicker (dipakai dengan Time.unscaledDeltaTime supaya responsif saat slow-mo).
        /// </summary>
        public void TickClicker(float unscaledDeltaTime)
        {
            if (State != BossState.LatchClicker || unscaledDeltaTime <= 0f || IsFinished) return;

            BossPhaseConfig phaseCfg = config.GetPhase(Phase);
            float decayMul = LatchedDuringVulnerable ? config.vulnerableClickerDecayMultiplier : 1f;
            float decay = Math.Max(0f, phaseCfg.clickerDecayRate * decayMul);

            ClickerProgress = Math.Max(0f, ClickerProgress - decay * unscaledDeltaTime);
            ClickerTimeRemaining -= unscaledDeltaTime;

            if (ClickerTimeRemaining <= 0f)
            {
                FailLatchClicker();
            }
        }

        /// <summary>Mendaftarkan satu klik pemain saat fase LatchClicker. True jika bar langsung penuh dan masuk Gauge.</summary>
        public bool RegisterLatchClick()
        {
            if (State != BossState.LatchClicker || IsFinished) return false;

            BossPhaseConfig phaseCfg = config.GetPhase(Phase);
            float gainMul = LatchedDuringVulnerable ? config.vulnerableClickerGainMultiplier : 1f;
            float gain = Math.Max(0.02f, phaseCfg.clickerGainPerClick * gainMul);

            ClickerProgress = Math.Min(1f, ClickerProgress + gain);
            LatchClicked?.Invoke(ClickerProgress);

            if (ClickerProgress >= 1f)
            {
                BossWeakness latched = LatchedWeakness;
                SetState(BossState.Gauge);
                LatchSucceeded?.Invoke(latched);
                return true;
            }
            return false;
        }

        // ─────────────────────── INPUT: kejadian ───────────────────────
        public void IntroFinished()
        {
            if (State != BossState.Intro) return;
            StartNextCycle();
        }

        public void AttackFinished()
        {
            if (State == BossState.CounterAttack)
            {
                StartNextCycle();
                return;
            }

            if (State != BossState.Attack) return;

            AttackIndex++;
            if (AttackIndex < currentCycle.Length)
            {
                StartAttack(currentCycle[AttackIndex], false);
            }
            else
            {
                EnterVulnerable();
            }
        }

        /// <summary>
        /// Harpoon mengenai bagian boss. True = menempel dan masuk fase LatchClicker;
        /// false = memantul (bukan fase aktif, sudah hancur, atau state tidak mengizinkan).
        /// </summary>
        public bool TryHarpoonHit(BossWeakness target)
        {
            if (!IsWeaknessTargetable(target)) return false;

            LatchedDuringVulnerable = State == BossState.Vulnerable;
            LatchedWeakness = target;
            ActiveWeakness = target;
            CurrentPatterns = BossPattern.None;

            BossPhaseConfig phaseCfg = config.GetPhase(Phase);
            ClickerDuration = Math.Max(0.4f, phaseCfg.clickerDuration + (LatchedDuringVulnerable ? config.vulnerableClickerBonusTime : 0f));
            ClickerTimeRemaining = ClickerDuration;
            ClickerProgress = InitialClickerProgress;

            SetState(BossState.LatchClicker);
            LatchStarted?.Invoke(target, LatchedDuringVulnerable);
            return true;
        }

        /// <summary>Gauge (kelemahan atau final) berhasil.</summary>
        public void GaugeSucceeded()
        {
            if (State == BossState.FinalGauge)
            {
                SetState(BossState.Captured);
                if (!rareFishEmitted)
                {
                    rareFishEmitted = true;
                    RareFishCaught?.Invoke();
                }
                return;
            }

            if (State != BossState.Gauge) return;

            // Tentakel kiri/kanan yang berhasil ditarik langsung hancur individual (Fase 1-3).
            if (Phase < BossConfig.PhaseCount && LatchedWeakness != BossWeakness.None)
            {
                brokenWeaknessMask |= (1 << (int)LatchedWeakness);
            }

            SegmentsRemaining = Math.Max(0, SegmentsRemaining - 1);
            LatchedWeakness = BossWeakness.None;
            ActiveWeakness = BossWeakness.None;

            if (SegmentsRemaining > 0)
            {
                SegmentDestroyed?.Invoke(Phase, SegmentsRemaining);
                StartNextCycle();
                return;
            }

            if (Phase == BossConfig.PhaseCount)
            {
                brokenWeaknessMask |= (1 << (int)BossWeakness.Throat);
            }

            WeaknessDestroyed?.Invoke(Phase);
            if (Phase < BossConfig.PhaseCount)
            {
                EnterTransition();
            }
            else
            {
                EnterStunned();
            }
        }

        /// <summary>Gauge (kelemahan atau final) gagal.</summary>
        public void GaugeFailed()
        {
            if (State == BossState.FinalGauge)
            {
                EnterStunned();
                return;
            }

            if (State != BossState.Gauge) return;

            LatchedWeakness = BossWeakness.None;
            ActiveWeakness = BossWeakness.None;
            TriggerCounterAttack();
        }

        public bool TryNetHit()
        {
            if (State != BossState.Stunned) return false;
            SetState(BossState.FinalGauge);
            return true;
        }

        public void OxygenDepleted()
        {
            if (IsFinished) return;

            CurrentPatterns = BossPattern.None;
            ActiveWeakness = BossWeakness.None;
            LatchedWeakness = BossWeakness.None;
            SetState(BossState.Defeated);
            Defeated?.Invoke();
        }

        // ─────────────────────── ATURAN ───────────────────────
        /// <summary>Pola yang tersedia per tahap (1..4).</summary>
        public static BossPattern PatternsAvailableIn(int phase)
        {
            const BossPattern P1 = BossPattern.FanBalls | BossPattern.MicroSwarm | BossPattern.RadialBurst | BossPattern.AutoRifleStream;
            const BossPattern P2 = P1 | BossPattern.SweepLaser | BossPattern.SpiralVortex | BossPattern.OrbitingOrbs;
            const BossPattern P3 = P2 | BossPattern.DelayedBlast;
            switch (phase)
            {
                case 1: return P1;
                case 2: return P2;
                case 3: return P3;
                default: return P3;
            }
        }

        /// <summary>Pola utama yang baru diperkenalkan di tahap ini.</summary>
        public static BossPattern NewPatternsIn(int phase)
        {
            switch (phase)
            {
                case 1: return BossPattern.FanBalls;
                case 2: return BossPattern.SweepLaser;
                case 3: return BossPattern.DelayedBlast;
                default: return BossPattern.None;
            }
        }

        public static int CountPatterns(BossPattern patterns)
        {
            int count = 0;
            for (int bits = (int)patterns; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        /// <summary>Wakil kelemahan utama per tahap (untuk event & kompatibilitas).</summary>
        public static BossWeakness WeaknessKindOf(int phase)
        {
            switch (phase)
            {
                case 1: return BossWeakness.KnobLeft;
                case 2: return BossWeakness.MidLeft;
                case 3: return BossWeakness.LowLeft;
                default: return BossWeakness.Throat;
            }
        }

        // ─────────────────────── INTERNAL ───────────────────────
        private void FailLatchClicker()
        {
            BossWeakness failed = LatchedWeakness;
            LatchedWeakness = BossWeakness.None;
            ActiveWeakness = BossWeakness.None;
            ClickerProgress = 0f;
            ClickerTimeRemaining = 0f;
            LatchFailed?.Invoke(failed);
            TriggerCounterAttack();
        }

        private void TriggerCounterAttack()
        {
            CurrentPatterns = BossPattern.FanBalls;
            SetState(BossState.CounterAttack);
            AttackStarted?.Invoke(CurrentPatterns, true);
        }

        private void BeginPhase(int phase)
        {
            Phase = Math.Min(phase, BossConfig.PhaseCount);
            CycleNumber = 0;
            dataCycleIndex = 0;
            SegmentsRemaining = Math.Max(1, config.GetPhase(Phase).weaknessSegments);
            pendingIntroductions = NewPatternsIn(Phase);
            PhaseChanged?.Invoke(Phase);
            StartNextCycle();
        }

        private void StartNextCycle()
        {
            CycleNumber++;
            currentCycle = BuildCycle();
            AttackIndex = 0;
            StartAttack(currentCycle[0], false);
        }

        private BossPattern[] BuildCycle()
        {
            BossPhaseConfig phaseConfig = config.GetPhase(Phase);

            if (pendingIntroductions != BossPattern.None)
            {
                BossPattern introduced = LowestPattern(pendingIntroductions);
                pendingIntroductions &= ~introduced;

                var intro = new BossPattern[Math.Max(1, phaseConfig.introCycleAttacks)];
                for (int i = 0; i < intro.Length; i++) intro[i] = introduced;
                return intro;
            }

            BossCycle[] cycles = phaseConfig.cycles;
            if (cycles == null || cycles.Length == 0)
            {
                return new[] { BossPattern.FanBalls };
            }

            BossCycle source = cycles[dataCycleIndex % cycles.Length];
            dataCycleIndex++;

            var result = new List<BossPattern>();
            if (source?.attacks != null)
            {
                foreach (BossPattern attack in source.attacks)
                {
                    BossPattern sanitized = Sanitize(attack);
                    if (sanitized != BossPattern.None) result.Add(sanitized);
                }
            }

            if (result.Count == 0) result.Add(BossPattern.FanBalls);
            return result.ToArray();
        }

        private BossPattern Sanitize(BossPattern attack)
        {
            BossPattern allowed = attack & PatternsAvailableIn(Phase);
            BossPattern capped = BossPattern.None;
            int count = 0;
            for (int bit = 1; bit <= (int)BossPattern.AutoRifleStream; bit <<= 1)
            {
                var pattern = (BossPattern)bit;
                if ((allowed & pattern) == 0) continue;
                if (count >= MaxSimultaneousPatterns) break;
                capped |= pattern;
                count++;
            }
            return capped;
        }

        private static BossPattern LowestPattern(BossPattern patterns)
        {
            int bits = (int)patterns;
            return (BossPattern)(bits & -bits);
        }

        private void StartAttack(BossPattern patterns, bool isCounter)
        {
            CurrentPatterns = patterns;
            SetState(BossState.Attack);
            AttackStarted?.Invoke(patterns, isCounter);
        }

        private void EnterVulnerable()
        {
            CurrentPatterns = BossPattern.None;
            ActiveWeakness = FirstAliveWeaknessInPhase(Phase);
            timer = config.GetPhase(Phase).vulnerableDuration;
            SetState(BossState.Vulnerable);
            VulnerableStarted?.Invoke(ActiveWeakness);
        }

        private BossWeakness FirstAliveWeaknessInPhase(int phase)
        {
            switch (phase)
            {
                case 1:
                    return !IsWeaknessBroken(BossWeakness.KnobLeft) ? BossWeakness.KnobLeft : BossWeakness.KnobRight;
                case 2:
                    return !IsWeaknessBroken(BossWeakness.MidLeft) ? BossWeakness.MidLeft : BossWeakness.MidRight;
                case 3:
                    return !IsWeaknessBroken(BossWeakness.LowLeft) ? BossWeakness.LowLeft : BossWeakness.LowRight;
                default:
                    return BossWeakness.Throat;
            }
        }

        private void EnterTransition()
        {
            CurrentPatterns = BossPattern.None;
            timer = config.transitionDuration;
            SetState(BossState.Transition);
        }

        private void EnterStunned()
        {
            CurrentPatterns = BossPattern.None;
            ActiveWeakness = BossWeakness.None;
            LatchedWeakness = BossWeakness.None;
            SetState(BossState.Stunned);
        }

        private void SetState(BossState next)
        {
            BossState previous = State;
            State = next;
            StateTime = 0f;
            if (previous != next)
            {
                StateChanged?.Invoke(previous, next);
            }
        }
    }
}
