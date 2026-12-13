using System;
using System.Collections.Generic;

namespace PayDue
{
    /// <summary>
    /// Otak boss Dark Abyss (Spec "Seam pengujian", Bagian 3, 4, 6).
    /// Kelas C# biasa tanpa MonoBehaviour: menerima waktu berjalan (Tick) dan kejadian dari scene,
    /// lalu mengeluarkan state (fase, siklus, pola, kelemahan, segmen, lengah) dan event.
    /// Rig, modul pola, kamera dan efek hanya membaca state ini; mereka tidak membuat aturan sendiri.
    ///
    /// Mesin state:
    ///   Intro -> Attack (siklus 2–3 serangan) -> Vulnerable (3–4 dtk)
    ///     harpoon kena kelemahan aktif -> Gauge (lengah dibekukan)
    ///       berhasil: segmen-1 -> (sisa > 0 ? Attack : Transition / Stunned di fase 3)
    ///       gagal: CounterAttack -> Attack
    ///     waktu habis -> Attack
    ///   Transition (2,5 dtk) -> fase berikutnya
    ///   Stunned -> jala -> FinalGauge -> berhasil: Captured / gagal: Stunned
    ///   State apa pun + oksigen habis -> Defeated
    /// </summary>
    public sealed class BossBrain
    {
        public const int MaxSimultaneousPatterns = 2;

        private readonly BossConfig config;

        private BossPattern[] currentCycle = Array.Empty<BossPattern>();
        private int dataCycleIndex;
        private BossPattern pendingIntroductions;
        private bool nextKnobIsLeft = true;
        private float timer;
        private bool rareFishEmitted;

        // ─────────────────────── STATE (dibaca visual) ───────────────────────
        public BossState State { get; private set; } = BossState.Intro;

        /// <summary>Fase aktif, 1..3.</summary>
        public int Phase { get; private set; } = 1;

        /// <summary>Nomor siklus di fase ini, mulai 1. 0 sebelum siklus pertama.</summary>
        public int CycleNumber { get; private set; }

        /// <summary>Index serangan di dalam siklus yang sedang berjalan.</summary>
        public int AttackIndex { get; private set; }

        /// <summary>Jumlah serangan di siklus yang sedang berjalan.</summary>
        public int AttacksInCycle => currentCycle.Length;

        /// <summary>Pola yang sedang dijalankan. None di luar state Attack/CounterAttack.</summary>
        public BossPattern CurrentPatterns { get; private set; } = BossPattern.None;

        /// <summary>Kelemahan yang menyala. None di luar state Vulnerable/Gauge.</summary>
        public BossWeakness ActiveWeakness { get; private set; } = BossWeakness.None;

        public bool IsWeaknessLit => State == BossState.Vulnerable || State == BossState.Gauge;

        /// <summary>Segmen kelemahan fase ini yang tersisa.</summary>
        public int SegmentsRemaining { get; private set; }

        /// <summary>Sisa waktu lengah (detik). Tidak berkurang selama Gauge.</summary>
        public float VulnerableTimeRemaining => State == BossState.Vulnerable || State == BossState.Gauge ? timer : 0f;

        /// <summary>Sisa waktu transisi fase (detik).</summary>
        public float TransitionTimeRemaining => State == BossState.Transition ? timer : 0f;

        /// <summary>Lama state saat ini sudah berjalan (detik).</summary>
        public float StateTime { get; private set; }

        /// <summary>Asal laser: sensor di fase 2, mulut terbuka di fase dengan kelemahan tenggorokan.</summary>
        public LaserSource LaserSource
        {
            get
            {
                if ((PatternsAvailableIn(Phase) & BossPattern.SweepLaser) == 0) return LaserSource.None;
                return WeaknessKindOf(Phase) == BossWeakness.Throat ? LaserSource.Mouth : LaserSource.Sensor;
            }
        }

        /// <summary>Telegraph serangan saat ini (serangan balasan lebih pendek).</summary>
        public float CurrentTelegraphDuration => State == BossState.CounterAttack
            ? config.counterAttackTelegraph
            : config.GetPhase(Phase).telegraphDuration;

        /// <summary>Parameter kesulitan gauge saat ini (gauge final memakai angka final).</summary>
        public float GaugeSuccessZone => State == BossState.FinalGauge || State == BossState.Stunned
            ? config.finalGaugeSuccessZone
            : config.GetPhase(Phase).gaugeSuccessZone;

        public float GaugePullStrength => State == BossState.FinalGauge || State == BossState.Stunned
            ? config.finalGaugePullStrength
            : config.GetPhase(Phase).gaugePullStrength;

        /// <summary>Drain oksigen berhenti saat intro dan transisi (Spec Bagian 1, 5, 6).</summary>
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
        /// <summary>Segmen hancur tapi kelemahan belum: fase, sisa segmen.</summary>
        public event Action<int, int> SegmentDestroyed;
        /// <summary>Segmen terakhir hancur: fase.</summary>
        public event Action<int> WeaknessDestroyed;
        public event Action<int> PhaseChanged;
        public event Action RareFishCaught;
        public event Action Defeated;

        public BossBrain(BossConfig config)
        {
            this.config = config ?? throw new ArgumentNullException(nameof(config));
            SegmentsRemaining = Math.Max(1, config.GetPhase(1).weaknessSegments);
            pendingIntroductions = NewPatternsIn(1);
        }

        // ─────────────────────── INPUT: waktu ───────────────────────
        /// <summary>Majukan waktu. Diberi Time.deltaTime (berhenti otomatis saat pause).</summary>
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
                        // Jendela lengah terlewat tanpa harpoon: langsung siklus berikutnya.
                        ActiveWeakness = BossWeakness.None;
                        StartNextCycle();
                    }
                    break;

                case BossState.Transition:
                    timer -= deltaTime;
                    if (timer <= 0f) BeginPhase(Phase + 1);
                    break;

                // Gauge: lengah dibekukan, timer tidak berjalan.
            }
        }

        // ─────────────────────── INPUT: kejadian ───────────────────────
        /// <summary>Intro selesai, boss mulai menyerang.</summary>
        public void IntroFinished()
        {
            if (State != BossState.Intro) return;
            StartNextCycle();
        }

        /// <summary>Modul pola melaporkan serangan saat ini (atau serangan balasan) selesai.</summary>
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
        /// Harpoon mengenai bagian boss. True = menancap (gauge dimulai),
        /// false = memantul (bukan lengah, atau bukan kelemahan aktif).
        /// </summary>
        public bool TryHarpoonHit(BossWeakness target)
        {
            if (State != BossState.Vulnerable) return false;
            if (target == BossWeakness.None || target != ActiveWeakness) return false;

            SetState(BossState.Gauge);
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

            SegmentsRemaining = Math.Max(0, SegmentsRemaining - 1);
            ActiveWeakness = BossWeakness.None;

            if (SegmentsRemaining > 0)
            {
                SegmentDestroyed?.Invoke(Phase, SegmentsRemaining);
                StartNextCycle();
                return;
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
                // Boss tidak bangun: kembali pingsan, pemain bisa melempar jala lagi.
                EnterStunned();
                return;
            }

            if (State != BossState.Gauge) return;

            // Segmen tetap. Serangan balasan cepat dulu, baru siklus berikutnya.
            ActiveWeakness = BossWeakness.None;
            CurrentPatterns = BossPattern.FanBalls;
            SetState(BossState.CounterAttack);
            AttackStarted?.Invoke(CurrentPatterns, true);
        }

        /// <summary>Jala mengenai boss. True = gauge final dimulai.</summary>
        public bool TryNetHit()
        {
            if (State != BossState.Stunned) return false;
            SetState(BossState.FinalGauge);
            return true;
        }

        /// <summary>Oksigen Acep habis. Dari state mana pun (kecuali sudah selesai) menjadi Kalah.</summary>
        public void OxygenDepleted()
        {
            if (IsFinished) return;

            CurrentPatterns = BossPattern.None;
            ActiveWeakness = BossWeakness.None;
            SetState(BossState.Defeated);
            Defeated?.Invoke();
        }

        // ─────────────────────── ATURAN ───────────────────────
        /// <summary>Pola yang tersedia per fase (Spec Bagian 3, tabel fase).</summary>
        public static BossPattern PatternsAvailableIn(int phase)
        {
            switch (phase)
            {
                case 1: return BossPattern.FanBalls;
                case 2: return BossPattern.FanBalls | BossPattern.SweepLaser;
                default: return BossPattern.FanBalls | BossPattern.SweepLaser | BossPattern.DelayedBlast;
            }
        }

        /// <summary>Pola yang baru muncul di fase ini.</summary>
        public static BossPattern NewPatternsIn(int phase)
        {
            BossPattern previous = phase <= 1 ? BossPattern.None : PatternsAvailableIn(phase - 1);
            return PatternsAvailableIn(phase) & ~previous;
        }

        public static int CountPatterns(BossPattern patterns)
        {
            int count = 0;
            for (int bits = (int)patterns; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        /// <summary>Jenis kelemahan per fase (Spec Bagian 4). Fase 1 diwakili KnobLeft.</summary>
        public static BossWeakness WeaknessKindOf(int phase)
        {
            switch (phase)
            {
                case 1: return BossWeakness.KnobLeft;
                case 2: return BossWeakness.Sensors;
                default: return BossWeakness.Throat;
            }
        }

        // ─────────────────────── INTERNAL ───────────────────────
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

        /// <summary>
        /// Susun siklus berikutnya. Pola baru di fase ini diperkenalkan sendirian dulu,
        /// lalu siklus reguler dari data diputar berulang dengan pola tak tersedia dibuang
        /// dan kombo dibatasi 2 pola.
        /// </summary>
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
            for (int bit = 1; bit <= (int)BossPattern.DelayedBlast; bit <<= 1)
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

            if (Phase == 1)
            {
                ActiveWeakness = nextKnobIsLeft ? BossWeakness.KnobLeft : BossWeakness.KnobRight;
                nextKnobIsLeft = !nextKnobIsLeft;
            }
            else
            {
                ActiveWeakness = WeaknessKindOf(Phase);
            }

            timer = config.GetPhase(Phase).vulnerableDuration;
            SetState(BossState.Vulnerable);
            VulnerableStarted?.Invoke(ActiveWeakness);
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
            SetState(BossState.Stunned);
        }

        private void SetState(BossState next)
        {
            BossState previous = State;
            State = next;
            StateTime = 0f;
            // Pergantian serangan di dalam siklus (Attack -> Attack) dikabarkan lewat AttackStarted.
            if (previous != next)
            {
                StateChanged?.Invoke(previous, next);
            }
        }
    }
}
