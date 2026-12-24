using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Menjalankan pola serangan brutal pixel-perfect ala Soul Knight & Moon Lord yang dipilih BossBrain:
    /// FanBalls, MicroSwarm, RadialBurst (360°), SpiralVortex, OrbitingOrbs, AutoRifleStream
    /// (rentetan panjang + garis ancang-ancang laser), SweepLaser, dan DelayedBlast.
    /// Saat BossState.LatchClicker, peluru melambat ke 20% dan boss berhenti meluncurkan pola baru.
    /// </summary>
    public class BossAttackController : MonoBehaviour
    {
        /// <summary>Pengali kecepatan semua peluru di layar (0.2 saat LatchClicker, 1.0 normal).</summary>
        public static float BulletSpeedScale { get; private set; } = 1f;

        [Header("Referensi")]
        [SerializeField] private BossBrainRunner runner;
        [SerializeField] private BossArenaLayout arena;

        [Header("Titik Asal Serangan")]
        [SerializeField] private Transform mouthPoint;
        [SerializeField] private Light2D lightTemplate;

        [Header("Tampilan Pixel-Perfect")]
        [SerializeField] private Sprite circleSprite;
        [SerializeField] private Sprite largeOrbSprite;
        [SerializeField] private Sprite smallOrbSprite;
        [SerializeField] private Sprite dartSprite;
        [Tooltip("Material pixel-stepped untuk laser, vortex, & blast (DumeEnergy).")]
        [SerializeField] private Material unlitMaterial;
        [Tooltip("Material pixel-art HDR untuk sprite peluru (DumeBullet).")]
        [SerializeField] private Material bulletMaterial;
        [SerializeField] private string sortingLayer = "ForegroundVFX";
        [SerializeField] private int sortingOrder = 10;

        [Header("Telegraph Mulut")]
        [SerializeField] private SpriteRenderer mouthTelegraph;
        [SerializeField] private Color mouthTelegraphColor = new Color(1f, 0.28f, 0.65f, 1f);

        [Header("Proyektil & Pool")]
        [SerializeField] private float ballRadius = 0.26f;
        [SerializeField] private Color ballColor = new Color(1f, 0.35f, 0.72f, 1f);
        [Tooltip("Jumlah bola yang dihilangkan di FanBalls untuk celah menghindar.")]
        [SerializeField] private int ballsRemovedForGap = 1;
        [SerializeField] private int poolSize = 180;
        [SerializeField] private float ballMaxLifetime = 8.5f;
        [Tooltip("Pengali kecepatan bola serangan balasan.")]
        [SerializeField] private float counterSpeedMultiplier = 1.35f;
        [Tooltip("Pengali kecepatan peluru saat player sedang spam klik Clicker.")]
        [SerializeField] private float clickerBulletSlowMultiplier = 0.2f;

        [Header("Laser Menyapu & Auto-Rifle")]
        [SerializeField] private float laserWidth = 0.42f;
        [SerializeField] private float laserTelegraphWidth = 0.06f;
        [SerializeField] private float laserHitRadius = 0.45f;
        [SerializeField] private Color laserColor = new Color(1f, 0.28f, 0.65f, 1f);
        [SerializeField] private Color laserTelegraphColor = new Color(1f, 0.14f, 0.48f, 0.78f);

        [Header("Ledakan Delay")]
        [SerializeField] private float blastRadius = 1.4f;
        [SerializeField] private Color blastWarningColor = new Color(1f, 0.2f, 0.55f, 0.45f);
        [SerializeField] private Color blastColor = new Color(1f, 0.85f, 0.95f, 0.95f);
        [SerializeField] private float blastFlashDuration = 0.15f;

        [Header("Ritme")]
        [Tooltip("Jeda singkat setelah satu serangan selesai sebelum serangan berikutnya (detik).")]
        [SerializeField] private float pauseAfterAttack = 0.28f;

        private readonly List<BossProjectile> pool = new List<BossProjectile>();
        private readonly List<SpriteRenderer> blastCircles = new List<SpriteRenderer>();
        private readonly List<Light2D> blastLights = new List<Light2D>();
        private readonly LineRenderer[] sweepArrows = new LineRenderer[2];
        private Transform poolRoot;
        private LineRenderer laserLine, corona, rifleLine;
        private Light2D muzzle, impact;
        private MaterialPropertyBlock energy;
        private static readonly int Shape = Shader.PropertyToID("_Shape");
        private static readonly int Power = Shader.PropertyToID("_Power");
        private enum EnergyShape { Orb, Beam, Corona, Warning, Vortex }

        private int activeChargeSources;
        private Coroutine running;
        private int attackToken;
        private int holdStillCount;

        private BossBrain Brain => runner.Brain;
        private Transform Player => runner.PlayerTransform;

        /// <summary>True selama boss sedang telegraph/menembak pola berat atau ditancap clicker.</summary>
        public bool IsHoldingStill => holdStillCount > 0 || (Brain != null && Brain.State == BossState.LatchClicker);

        private void SetEnergy(Renderer target, EnergyShape shape, float power = 1f)
        {
            energy.Clear();
            energy.SetFloat(Shape, (float)shape);
            energy.SetFloat(Power, power);
            target.SetPropertyBlock(energy);
        }

        private Light2D CreateLight(string label, Transform parent)
        {
            if (!lightTemplate) return null;
            var light = Instantiate(lightTemplate, parent, false);
            light.name = label;
            light.transform.localPosition = Vector3.zero;
            light.pointLightOuterRadius = 2.5f;
            light.intensity = 0f;
            light.enabled = false;
            return light;
        }

        private void Start()
        {
            BulletSpeedScale = 1f;
            energy = new MaterialPropertyBlock();
            muzzle = CreateLight("Muzzle", mouthPoint);
            impact = CreateLight("Impact", transform);
            BuildPool();
            laserLine = CreateLine("Laser");
            corona = CreateLine("Corona");
            corona.sortingOrder = sortingOrder;
            SetEnergy(corona, EnergyShape.Corona);
            rifleLine = CreateLine("RifleTelegraph");
            rifleLine.sortingOrder = sortingOrder + 1;
            if (mouthTelegraph) SetEnergy(mouthTelegraph, EnergyShape.Vortex);
            for (int i = 0; i < sweepArrows.Length; i++)
            {
                sweepArrows[i] = CreateLine("LaserSweepArrow" + i);
                sweepArrows[i].positionCount = 3;
            }
            if (mouthTelegraph != null) mouthTelegraph.enabled = false;

            Brain.AttackStarted += OnAttackStarted;
            Brain.StateChanged += OnStateChanged;

            if ((Brain.State == BossState.Attack || Brain.State == BossState.CounterAttack) &&
                Brain.CurrentPatterns != BossPattern.None && running == null)
            {
                OnAttackStarted(Brain.CurrentPatterns, Brain.State == BossState.CounterAttack);
            }
        }

        private void Update()
        {
            if (runner == null || Brain == null) return;
            if (running == null &&
                (Brain.State == BossState.Attack || Brain.State == BossState.CounterAttack) &&
                Brain.CurrentPatterns != BossPattern.None)
            {
                OnAttackStarted(Brain.CurrentPatterns, Brain.State == BossState.CounterAttack);
            }
        }

        private void OnDestroy()
        {
            BulletSpeedScale = 1f;
            if (runner != null && runner.Brain != null)
            {
                runner.Brain.AttackStarted -= OnAttackStarted;
                runner.Brain.StateChanged -= OnStateChanged;
            }
        }

        private void OnAttackStarted(BossPattern patterns, bool isCounter)
        {
            BulletSpeedScale = 1f;
            attackToken++;
            if (running != null)
            {
                StopAllCoroutines();
                holdStillCount = 0;
                activeChargeSources = 0;
                ClearNonBulletEffects();
            }
            running = StartCoroutine(RunAttack(patterns, isCounter, attackToken));
        }

        private void OnStateChanged(BossState from, BossState to)
        {
            if (to == BossState.LatchClicker)
            {
                // Peluru tetap melayang tapi melambat drastis ke 20%, sementara laser/pola baru dihentikan.
                BulletSpeedScale = clickerBulletSlowMultiplier;
                attackToken++;
                StopAllCoroutines();
                running = null;
                holdStillCount = 0;
                activeChargeSources = 0;
                ClearNonBulletEffects();
                return;
            }

            BulletSpeedScale = 1f;

            if (to == BossState.Gauge || to == BossState.Transition || to == BossState.Stunned ||
                to == BossState.Defeated || to == BossState.Captured)
            {
                attackToken++;
                StopAllCoroutines();
                running = null;
                holdStillCount = 0;
                activeChargeSources = 0;
                ClearAll();
            }
        }

        private IEnumerator RunAttack(BossPattern patterns, bool isCounter, int token)
        {
            BossPhaseConfig phase = runner.Config.GetPhase(Brain.Phase);
            float telegraph = Brain.CurrentTelegraphDuration;
            var parts = new List<Coroutine>();

            if ((patterns & BossPattern.FanBalls) != 0)
                parts.Add(StartCoroutine(FanBalls(phase, telegraph, isCounter)));
            if ((patterns & BossPattern.MicroSwarm) != 0)
                parts.Add(StartCoroutine(MicroSwarm(phase, telegraph)));
            if ((patterns & BossPattern.RadialBurst) != 0)
                parts.Add(StartCoroutine(RadialBurst(phase, telegraph)));
            if ((patterns & BossPattern.SpiralVortex) != 0)
                parts.Add(StartCoroutine(SpiralVortex(phase, telegraph)));
            if ((patterns & BossPattern.OrbitingOrbs) != 0)
                parts.Add(StartCoroutine(OrbitingOrbs(phase, telegraph)));
            if ((patterns & BossPattern.AutoRifleStream) != 0)
                parts.Add(StartCoroutine(AutoRifleStream(phase, telegraph)));
            if ((patterns & BossPattern.SweepLaser) != 0)
                parts.Add(StartCoroutine(SweepLaser(phase, telegraph)));
            if ((patterns & BossPattern.DelayedBlast) != 0)
                parts.Add(StartCoroutine(DelayedBlast(phase)));

            foreach (var part in parts) yield return part;
            yield return BossTime.Wait(pauseAfterAttack);

            running = null;
            if (token == attackToken &&
                (Brain.State == BossState.Attack || Brain.State == BossState.CounterAttack))
            {
                Brain.AttackFinished();
            }
        }

        // ─────────────────────── 1. BOLA KIPAS BERLAPIS ───────────────────────
        private IEnumerator FanBalls(BossPhaseConfig phase, float telegraph, bool isCounter)
        {
            holdStillCount++;
            yield return ChargeTelegraph(telegraph * (isCounter ? 0.8f : 1f));

            int waves = isCounter ? 1 : (Brain.Phase >= 3 ? 3 : 2);
            int count = Mathf.Max(3, phase.fanBallCount);
            float spread = phase.fanAngle;
            float speed = phase.fanBallSpeed * (isCounter ? counterSpeedMultiplier : 1f);
            var fired = new List<BossProjectile>();

            // Terarah & rapi: bidikan dikunci ke kelipatan 15°, jarak antar bola berupa derajat bulat, simetris di kiri-kanan bidikan.
            float lockedAngle = SnapAim(AngleToPlayer(MouthPos()));
            float step = AngleStep(spread, count);
            int gap = Mathf.Clamp(ballsRemovedForGap, 0, Mathf.Max(0, count - 3));
            int gapStart = -1;
            if (count > 3)
            {
                bool leftOfCenter = (Brain.CycleNumber + Brain.AttackIndex) % 2 == 0;
                gapStart = Mathf.Clamp(count / 2 + (leftOfCenter ? -2 : 1), 1, count - gap - 1);
            }

            for (int w = 0; w < waves; w++)
            {
                Vector2 origin = MouthPos();

                for (int i = 0; i < count; i++)
                {
                    if (gap > 0 && i >= gapStart && i < gapStart + gap) continue;
                    float angle = lockedAngle + (i - (count - 1) * 0.5f) * step;
                    float spd = speed * (1f + 0.05f * w);
                    SpawnLinear(origin, AngleToDir(angle) * spd, BulletStyle.LargeOrb, fired);
                }

                if (w < waves - 1) yield return BossTime.Wait(0.34f);
            }

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 1.15f);
        }

        // ─────────────────────── 2. DENSE MICRO-SWARM (KECIL TAPI BANYAK) ───────────────────────
        private IEnumerator MicroSwarm(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            yield return ChargeTelegraph(telegraph * 0.75f);

            int waves = Mathf.Max(2, phase.microSwarmWaves);
            int count = Mathf.Max(6, phase.microSwarmCount);
            // Rapat dan lurus: tanpa jitter, jarak sudut bulat, simetris, celah bergeser teratur (zigzag).
            float spread = Mathf.Clamp(phase.fanAngle * 1.25f, 80f, 135f);
            float lockedAngle = SnapAim(AngleToPlayer(MouthPos()));
            float step = AngleStep(spread, count);
            var fired = new List<BossProjectile>();

            for (int w = 0; w < waves; w++)
            {
                Vector2 origin = MouthPos();
                int gapIdx = Mathf.Clamp(count / 2 + ((w % 3) - 1) * 2, 2, count - 4);

                for (int i = 0; i < count; i++)
                {
                    if (i == gapIdx || i == gapIdx + 1) continue; // celah sempit yang adil
                    float angle = lockedAngle + (i - (count - 1) * 0.5f) * step;
                    SpawnLinear(origin, AngleToDir(angle) * phase.microSwarmSpeed, BulletStyle.MicroDart, fired);
                }

                if (w < waves - 1) yield return BossTime.Wait(0.3f);
            }

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 0.95f);
        }

        // ─────────────────────── 3. 360° RADIAL BURST (MEMANCAR KE SEMUA MAP) ───────────────────────
        private IEnumerator RadialBurst(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            yield return ChargeTelegraph(telegraph * 0.85f);

            int waves = Mathf.Max(2, phase.radialWaveCount);
            int count = Mathf.Max(10, phase.radialRingCount);
            float step = 360f / count;
            var fired = new List<BossProjectile>();

            for (int w = 0; w < waves; w++)
            {
                Vector2 origin = MouthPos();
                float offset = (w % 2 == 0 ? 0f : step * 0.5f); // selang-seling setengah langkah: pola kisi teratur
                float spd = phase.radialSpeed * (1f + 0.06f * w);

                for (int i = 0; i < count; i++)
                {
                    float angle = offset + i * step;
                    SpawnLinear(origin, AngleToDir(angle) * spd, BulletStyle.SmallOrb, fired);
                }

                if (w < waves - 1) yield return BossTime.Wait(0.36f);
            }

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 1.0f);
        }

        // ─────────────────────── 4. SPIRAL VORTEX (SPIRAL) ───────────────────────
        private IEnumerator SpiralVortex(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            yield return ChargeTelegraph(telegraph * 0.7f);

            int arms = Mathf.Clamp(phase.spiralArms, 2, 5);
            float duration = Mathf.Max(1.0f, phase.spiralDuration);
            float interval = Brain.Phase >= 3 ? 0.11f : 0.135f;
            float spinRate = Brain.Phase >= 3 ? 135f : 105f;
            float angle = SnapAim(AngleToPlayer(MouthPos()));
            var fired = new List<BossProjectile>();

            BeginCharge();
            float nextShot = 0f;
            for (float t = 0f; t < duration; t += BossTime.Delta)
            {
                Charge(0.75f + 0.3f * Mathf.Sin(t * 10f));
                angle += spinRate * (1f + 0.25f * (t / duration)) * BossTime.Delta;
                if (t >= nextShot)
                {
                    nextShot += interval;
                    Vector2 origin = MouthPos();
                    for (int a = 0; a < arms; a++)
                    {
                        float armAngle = angle + (360f / arms) * a;
                        SpawnLinear(origin, AngleToDir(armAngle) * phase.spiralSpeed, BulletStyle.SmallOrb, fired);
                    }
                }
                yield return null;
            }
            EndCharge();

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 0.75f);
        }

        // ─────────────────────── 5. ORBITING ORBS (BOLA MEMUTAR) ───────────────────────
        private IEnumerator OrbitingOrbs(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            yield return ChargeTelegraph(telegraph * 0.85f);

            int clusters = Mathf.Max(1, phase.orbitClusterCount);
            int perCluster = Mathf.Clamp(phase.orbitBallsPerCluster, 3, 6);
            var fired = new List<BossProjectile>();

            for (int c = 0; c < clusters; c++)
            {
                Vector2 origin = MouthPos();
                float spreadOffset = clusters == 1 ? 0f : Mathf.Lerp(-24f, 24f, c / (float)(clusters - 1));
                float aimAngle = AngleToPlayer(origin) + spreadOffset;
                Vector2 centerVel = AngleToDir(aimAngle) * phase.orbitMoveSpeed;
                float spinDir = (c % 2 == 0) ? 1f : -1f;
                float angularSpeed = spinDir * (Brain.Phase >= 3 ? 4.4f : 3.5f);
                float radius = 0.95f;

                for (int b = 0; b < perCluster; b++)
                {
                    float startAngle = (Mathf.PI * 2f / perCluster) * b;
                    BossProjectile p = GetFromPool();
                    if (p == null) break;
                    ApplyStyle(p, BulletStyle.LargeOrb);
                    p.FireOrbiting(origin, centerVel, radius, startAngle, angularSpeed, ArenaRect(1.6f), ballMaxLifetime);
                    fired.Add(p);
                }

                if (c < clusters - 1) yield return BossTime.Wait(0.42f);
            }

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 1.1f);
        }

        // ─────────────────────── 6. AUTO-RIFLE STREAM (DERETAN PANJANG + GARIS ANCANG-ANCANG) ───────────────────────
        private IEnumerator AutoRifleStream(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            int bursts = Mathf.Max(1, phase.autoRifleBursts);
            int bullets = Mathf.Max(6, phase.autoRifleBullets);
            float bulletGap = 0.055f;
            var fired = new List<BossProjectile>();

            BeginCharge();
            for (int b = 0; b < bursts; b++)
            {
                float aimTime = b == 0 ? telegraph * 0.85f : 0.48f;
                float lockRatio = 0.65f;
                float lockedAngle = AngleToPlayer(MouthPos());

                // Fase ancang-ancang: garis laser tipis mengikuti Acep, lalu mengunci & berkedip cepat sebelum muntah peluru.
                for (float t = 0f; t < aimTime; t += BossTime.Delta)
                {
                    Vector2 origin = MouthPos();
                    float progress = aimTime > 0.001f ? t / aimTime : 1f;
                    bool locked = progress >= lockRatio;
                    if (!locked) lockedAngle = AngleToPlayer(origin);

                    Charge(0.35f + progress * 0.75f);
                    Color lineCol = locked
                        ? Color.Lerp(laserTelegraphColor, Color.white, LapakJuice.ReduceFlash ? 0.5f : 0.5f + 0.5f * Mathf.Sin(t * 28f))
                        : laserTelegraphColor;
                    lineCol.a = locked ? 0.95f : 0.65f;
                    DrawLineToWall(rifleLine, origin, lockedAngle, locked ? laserTelegraphWidth * 1.45f : laserTelegraphWidth, lineCol, out _);
                    yield return null;
                }

                rifleLine.enabled = false;
                Vector2 dir = AngleToDir(lockedAngle);

                // Rentetan panjang peluru cepat persis menyusuri garis ancang-ancang!
                for (int i = 0; i < bullets; i++)
                {
                    Vector2 origin = MouthPos();
                    Charge(1.1f);
                    SpawnLinear(origin, dir * phase.autoRifleSpeed, BulletStyle.RifleDart, fired);
                    if (i < bullets - 1) yield return BossTime.Wait(bulletGap);
                }

                if (b < bursts - 1) yield return BossTime.Wait(0.24f);
            }
            EndCharge();

            holdStillCount = Mathf.Max(0, holdStillCount - 1);
            yield return WaitVolleyBrief(fired, 0.75f);
        }

        // ─────────────────────── 7. LASER MENYAPU (MOON LORD PIXEL-PERFECT) ───────────────────────
        private IEnumerator SweepLaser(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            BeginCharge();
            Transform originT = mouthPoint != null ? mouthPoint : transform;
            Vector2 origin = originT.position;
            Vector2 playerPos = Player != null ? (Vector2)Player.position : origin + Vector2.down;

            SweepPlan plan = BossSweepPlanner.Plan(origin, playerPos, ArenaRect(0f), phase.laserSweepAngle);
            float sign = plan.Direction;
            float startAngle = plan.StartAngle;

            for (float t = 0f; t < telegraph; t += BossTime.Delta)
            {
                float charge = Mathf.SmoothStep(0, 1, t / telegraph);
                Charge(charge);
                Color warning = laserTelegraphColor;
                warning.a = LapakJuice.ReduceFlash ? .8f : .7f + .22f * Mathf.Sin(t * 11f);
                float length = DrawLineToWall(laserLine, originT.position, startAngle, laserTelegraphWidth, warning, out _);
                DrawSweepArrows(originT.position, startAngle, length, plan.Direction, t);
                yield return null;
            }
            HideSweepArrows();

            float duration = Mathf.Max(0.05f, phase.laserSweepDuration);
            var coralsHit = new HashSet<ArenaCoral>();
            for (float t = 0f; t < duration; t += BossTime.Delta)
            {
                float angle = startAngle + sign * phase.laserSweepAngle * (t / duration);
                Vector2 o = originT.position;
                float ramp = Mathf.SmoothStep(0, 1, t / .26f);
                float maxMul = Brain.Phase >= 4 ? 1.8f : (Brain.Phase >= 3 ? 1.55f : 1.15f);
                float width = laserWidth * Mathf.Lerp(.58f, maxMul, ramp);
                float length = DrawLineToWall(laserLine, o, angle, width, laserColor, out ArenaCoral blocker);
                Vector2 end = o + AngleToDir(angle) * length;
                corona.enabled = true;
                corona.startColor = corona.endColor = laserTelegraphColor;
                corona.startWidth = width * 2.1f;
                corona.endWidth = width * 2.85f;
                corona.SetPosition(0, o);
                corona.SetPosition(1, end);
                Charge(1f + ramp * .45f);
                if (impact)
                {
                    impact.enabled = true;
                    impact.transform.position = end;
                    impact.intensity = .8f + ramp;
                }
                if (blocker != null && coralsHit.Add(blocker))
                {
                    blocker.TakeHit(end);
                }

                if (Player != null)
                {
                    Vector2 dir = AngleToDir(angle);
                    Vector2 p = Player.position;
                    float along = Mathf.Clamp(Vector2.Dot(p - o, dir), 0f, length);
                    if (Vector2.Distance(p, o + dir * along) <= laserHitRadius)
                    {
                        runner.DamagePlayer(o + dir * along);
                    }
                }
                yield return null;
            }

            laserLine.enabled = corona.enabled = false;
            if (impact) impact.enabled = false;
            EndCharge();
            holdStillCount = Mathf.Max(0, holdStillCount - 1);
        }

        // ─────────────────────── 8. LEDAKAN DELAY ───────────────────────
        private IEnumerator DelayedBlast(BossPhaseConfig phase)
        {
            holdStillCount++;
            int count = Mathf.Max(1, phase.blastCount);
            var parts = new List<Coroutine>();
            for (int i = 0; i < count; i++)
            {
                Vector2 target = Player != null ? (Vector2)Player.position : Vector2.zero;
                parts.Add(StartCoroutine(SingleBlast(i, target, phase.blastDelay)));
                if (i < count - 1) yield return BossTime.Wait(phase.blastInterval);
            }
            foreach (var part in parts) yield return part;
            holdStillCount = Mathf.Max(0, holdStillCount - 1);
        }

        private IEnumerator SingleBlast(int index, Vector2 target, float delay)
        {
            var circle = GetBlastCircle(index);
            var flash = blastLights[index];
            if (flash) flash.transform.position = target;
            circle.transform.position = target;
            circle.transform.localScale = Vector3.one * blastRadius * 2f;
            circle.enabled = true;

            for (float t = 0f; t < delay; t += BossTime.Delta)
            {
                circle.color = blastWarningColor;
                SetEnergy(circle, EnergyShape.Warning, LapakJuice.ReduceFlash ? .8f : .7f + .22f * Mathf.Sin(t * 13f));
                yield return null;
            }

            circle.color = blastColor;
            var burst = BossVfx.SegmentHit;
            burst.color = blastWarningColor;
            burst.radius = blastRadius * .65f;
            BossVfx.Burst(target, burst);
            ArenaCoral coral = ArenaCoral.FindOverlapping(target, blastRadius);
            if (coral != null) coral.TakeHit(target);
            if (Player != null && Vector2.Distance(Player.position, target) <= blastRadius)
            {
                runner.DamagePlayer(target);
            }
            bool reduced = LapakJuice.ReduceFlash;
            if (flash) flash.enabled = !reduced;
            for (float t = 0; t < blastFlashDuration; t += BossTime.Delta)
            {
                float fade = 1f - Mathf.SmoothStep(0, 1, t / blastFlashDuration);
                SetEnergy(circle, EnergyShape.Orb, reduced ? .32f * fade : fade);
                if (flash) flash.intensity = 1.75f * fade;
                yield return null;
            }
            if (flash) flash.enabled = false;
            circle.enabled = false;
        }

        // ─────────────────────── HELPERS VISUAL & POOL ───────────────────────
        private enum BulletStyle { LargeOrb, SmallOrb, MicroDart, RifleDart }

        private void SpawnLinear(Vector2 origin, Vector2 velocity, BulletStyle style, List<BossProjectile> tracker)
        {
            BossProjectile p = GetFromPool();
            if (p == null) return;
            ApplyStyle(p, style);
            p.Fire(origin, velocity, ArenaRect(0.6f), ballMaxLifetime);
            tracker.Add(p);
        }

        private void ApplyStyle(BossProjectile p, BulletStyle style)
        {
            Material mat = bulletMaterial != null ? bulletMaterial : unlitMaterial;
            switch (style)
            {
                case BulletStyle.LargeOrb:
                    p.ConfigureVisual(largeOrbSprite != null ? largeOrbSprite : circleSprite, mat, Color.white, 1.15f, ballRadius * 0.95f, false);
                    break;
                case BulletStyle.SmallOrb:
                    p.ConfigureVisual(smallOrbSprite != null ? smallOrbSprite : circleSprite, mat, new Color(1f, 0.85f, 0.96f, 1f), 1.0f, ballRadius * 0.65f, false);
                    break;
                case BulletStyle.MicroDart:
                    p.ConfigureVisual(dartSprite != null ? dartSprite : circleSprite, mat, new Color(1f, 0.72f, 0.92f, 1f), 0.92f, ballRadius * 0.55f, true);
                    break;
                case BulletStyle.RifleDart:
                    p.ConfigureVisual(dartSprite != null ? dartSprite : circleSprite, mat, new Color(1f, 0.96f, 1f, 1f), 1.1f, ballRadius * 0.6f, true);
                    break;
            }
        }

        private IEnumerator ChargeTelegraph(float duration)
        {
            BeginCharge();
            for (float t = 0f; t < duration; t += BossTime.Delta)
            {
                Charge(duration > 0.001f ? Mathf.SmoothStep(0f, 1f, t / duration) : 1f);
                yield return null;
            }
            EndCharge();
        }

        private void BeginCharge()
        {
            activeChargeSources++;
        }

        private void EndCharge()
        {
            activeChargeSources = Mathf.Max(0, activeChargeSources - 1);
            if (activeChargeSources == 0) HideCharge();
        }

        private void Charge(float strength)
        {
            if (muzzle)
            {
                muzzle.enabled = true;
                muzzle.intensity = strength * 1.25f;
            }
            if (!mouthTelegraph) return;
            mouthTelegraph.enabled = true;
            mouthTelegraph.color = mouthTelegraphColor;
            mouthTelegraph.transform.localScale = Vector3.one * (.38f + strength * .85f);
            SetEnergy(mouthTelegraph, EnergyShape.Vortex, .22f + strength * .78f);
        }

        private void HideCharge()
        {
            if (muzzle) muzzle.enabled = false;
            if (mouthTelegraph) mouthTelegraph.enabled = false;
        }

        /// <summary>Tunggu singkat agar pola brutal tetap terasa padat tanpa menunggu semua bola keluar layar 8 detik.</summary>
        private IEnumerator WaitVolleyBrief(List<BossProjectile> fired, float maxWait)
        {
            float waited = 0f;
            while (waited < maxWait && fired.Exists(p => p.IsActive))
            {
                waited += BossTime.Delta;
                yield return null;
            }
        }

        private Vector2 MouthPos() => mouthPoint != null ? (Vector2)mouthPoint.position : (Vector2)transform.position;

        /// <summary>Kunci bidikan ke kelipatan 15° supaya pola kipas/swarm/spiral selalu rapi dan terbaca.</summary>
        private static float SnapAim(float angleDeg) => Mathf.Round(angleDeg / 15f) * 15f;

        /// <summary>Jarak sudut antar peluru dalam derajat bulat (minimal 3°) untuk kipas selebar spread.</summary>
        private static float AngleStep(float spread, int count) =>
            count <= 1 ? 0f : Mathf.Max(3f, Mathf.Round(spread / (count - 1)));

        private float AngleToPlayer(Vector2 origin)
        {
            Vector2 toPlayer = Player != null ? (Vector2)Player.position - origin : Vector2.down;
            return Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;
        }

        private void DrawSweepArrows(Vector2 origin, float angleDeg, float length, int direction, float time)
        {
            Vector2 dir = AngleToDir(angleDeg);
            Vector2 side = new Vector2(-dir.y, dir.x) * direction;
            bool on = LapakJuice.ReduceFlash || Mathf.Repeat(time, 0.4f) < 0.29f;
            Color c = laserTelegraphColor;
            c.a = 1f;
            for (int i = 0; i < sweepArrows.Length; i++)
            {
                LineRenderer lr = sweepArrows[i];
                if (lr == null) continue;
                lr.enabled = on;
                if (!on) continue;
                Vector2 p = origin + dir * (length * (0.45f + 0.25f * i)) + side * 0.35f;
                lr.startWidth = lr.endWidth = laserTelegraphWidth * 1.5f;
                lr.startColor = lr.endColor = c;
                lr.SetPosition(0, p - side * 0.25f + dir * 0.3f);
                lr.SetPosition(1, p + side * 0.2f);
                lr.SetPosition(2, p - side * 0.25f - dir * 0.3f);
            }
        }

        private void HideSweepArrows()
        {
            foreach (LineRenderer lr in sweepArrows)
                if (lr != null) lr.enabled = false;
        }

        private float DrawLineToWall(LineRenderer lr, Vector2 origin, float angleDeg, float width, Color color, out ArenaCoral blocker)
        {
            Vector2 dir = AngleToDir(angleDeg);
            float length = RayLengthInsideArena(origin, dir);
            blocker = ArenaCoral.Raycast(origin, dir, length, out float coralDistance);
            if (blocker != null) length = coralDistance;
            lr.enabled = true;
            lr.startWidth = lr.endWidth = width;
            lr.startColor = lr.endColor = color;
            lr.SetPosition(0, origin);
            lr.SetPosition(1, origin + dir * length);
            return length;
        }

        private void BuildPool()
        {
            poolRoot = new GameObject("BossProjectilePool").transform;
            poolRoot.SetParent(transform, false);
            int initial = Mathf.Max(120, poolSize);
            for (int i = 0; i < initial; i++) pool.Add(CreateProjectile(i));
        }

        private BossProjectile CreateProjectile(int index)
        {
            var go = new GameObject("BossBall_" + index, typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D));
            go.transform.SetParent(poolRoot, false);
            var sr = go.GetComponent<SpriteRenderer>();
            sr.sprite = largeOrbSprite != null ? largeOrbSprite : circleSprite;
            if (bulletMaterial != null) sr.sharedMaterial = bulletMaterial;
            else if (unlitMaterial != null) sr.sharedMaterial = unlitMaterial;
            sr.color = Color.white;
            sr.sortingLayerName = sortingLayer;
            sr.sortingOrder = sortingOrder;
            var p = go.AddComponent<BossProjectile>();
            p.Init(runner);
            return p;
        }

        private BossProjectile GetFromPool()
        {
            for (int i = 0; i < pool.Count; i++)
                if (!pool[i].IsActive) return pool[i];

            // Ekspansi dinamis supaya pola bullet hell Soul Knight tidak pernah gagal spawn peluru.
            if (pool.Count < 320)
            {
                var extra = CreateProjectile(pool.Count);
                pool.Add(extra);
                return extra;
            }
            return null;
        }

        private SpriteRenderer GetBlastCircle(int index)
        {
            while (blastCircles.Count <= index)
            {
                var go = new GameObject("BlastCircle_" + blastCircles.Count, typeof(SpriteRenderer));
                go.transform.SetParent(transform, false);
                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = circleSprite;
                if (unlitMaterial != null) sr.sharedMaterial = unlitMaterial;
                sr.sortingLayerName = sortingLayer;
                sr.sortingOrder = sortingOrder - 1;
                sr.enabled = false;
                blastLights.Add(CreateLight("BlastFlash", transform));
                blastCircles.Add(sr);
            }
            return blastCircles[index];
        }

        private LineRenderer CreateLine(string lineName)
        {
            var go = new GameObject(lineName, typeof(LineRenderer));
            go.transform.SetParent(transform, false);
            var lr = go.GetComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            if (unlitMaterial != null) lr.sharedMaterial = unlitMaterial;
            lr.sortingLayerName = sortingLayer;
            lr.sortingOrder = sortingOrder + 1;
            lr.numCapVertices = 2;
            lr.enabled = false;
            SetEnergy(lr, EnergyShape.Beam);
            return lr;
        }

        private void ClearNonBulletEffects()
        {
            HideCharge();
            if (impact) impact.enabled = false;
            if (corona) corona.enabled = false;
            if (rifleLine) rifleLine.enabled = false;
            foreach (var flash in blastLights) if (flash) flash.enabled = false;
            foreach (var c in blastCircles) c.enabled = false;
            if (laserLine != null) laserLine.enabled = false;
            HideSweepArrows();
            if (mouthTelegraph != null) mouthTelegraph.enabled = false;
        }

        private void ClearAll()
        {
            ClearNonBulletEffects();
            foreach (var p in pool) p.Despawn();
        }

        private Rect ArenaRect(float margin)
        {
            Rect r = arena != null ? arena.InnerRect : new Rect(-15f, -7f, 30f, 14f);
            return new Rect(r.xMin - margin, r.yMin - margin, r.width + margin * 2f, r.height + margin * 2f);
        }

        private float RayLengthInsideArena(Vector2 origin, Vector2 dir)
        {
            Rect r = ArenaRect(0f);
            float tMax = 100f;
            if (Mathf.Abs(dir.x) > 1e-5f)
                tMax = Mathf.Min(tMax, Mathf.Max((r.xMin - origin.x) / dir.x, (r.xMax - origin.x) / dir.x));
            if (Mathf.Abs(dir.y) > 1e-5f)
                tMax = Mathf.Min(tMax, Mathf.Max((r.yMin - origin.y) / dir.y, (r.yMax - origin.y) / dir.y));
            return Mathf.Max(0f, tMax);
        }

        private static Vector2 AngleToDir(float angleDeg)
        {
            float a = angleDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(a), Mathf.Sin(a));
        }
    }
}
