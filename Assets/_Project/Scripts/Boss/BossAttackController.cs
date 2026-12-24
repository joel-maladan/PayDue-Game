using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Menjalankan pola serangan yang dipilih BossBrain (Spec Bagian 3):
    /// bola kipas, laser menyapu, ledakan delay, dan serangan balasan.
    /// Tidak memilih pola sendiri; hanya menjalankan lalu melapor AttackFinished ke BossBrain.
    /// Semua angka pola dibaca dari BossConfig per fase.
    /// </summary>
    public class BossAttackController : MonoBehaviour
    {
        [Header("Referensi")]
        [SerializeField] private BossBrainRunner runner;
        [SerializeField] private BossArenaLayout arena;

        [Header("Titik Asal Serangan")]
        [SerializeField] private Transform mouthPoint;
        [SerializeField] private Light2D lightTemplate;

        [Header("Tampilan")]
        [SerializeField] private Sprite circleSprite;
        [Tooltip("Material unlit supaya serangan terbaca di arena gelap.")]
        [SerializeField] private Material unlitMaterial;
        [SerializeField] private string sortingLayer = "ForegroundVFX";
        [SerializeField] private int sortingOrder = 10;

        [Header("Telegraph Mulut (bola kipas)")]
        [SerializeField] private SpriteRenderer mouthTelegraph;
        [SerializeField] private Color mouthTelegraphColor = new Color(1f, 0.55f, 0.15f, 1f);

        [Header("Bola Kipas")]
        [SerializeField] private float ballRadius = 0.32f;
        [SerializeField] private Color ballColor = new Color(1f, 0.45f, 0.3f, 1f);
        [Tooltip("Jumlah bola yang dihilangkan untuk membuat celah (minimal 1 celah selebar Acep).")]
        [SerializeField] private int ballsRemovedForGap = 1;
        [SerializeField] private int poolSize = 32;
        [SerializeField] private float ballMaxLifetime = 8f;
        [Tooltip("Pengali kecepatan bola serangan balasan.")]
        [SerializeField] private float counterSpeedMultiplier = 1.4f;

        [Header("Laser Menyapu")]
        [SerializeField] private float laserWidth = 0.4f;
        [SerializeField] private float laserTelegraphWidth = 0.06f;
        [SerializeField] private float laserHitRadius = 0.45f;
        [SerializeField] private Color laserColor = new Color(1f, 0.25f, 0.35f, 1f);
        [SerializeField] private Color laserTelegraphColor = new Color(1f, 0.1f, 0.1f, 0.7f);

        [Header("Ledakan Delay")]
        [SerializeField] private float blastRadius = 1.4f;
        [SerializeField] private Color blastWarningColor = new Color(1f, 0.2f, 0.2f, 0.35f);
        [SerializeField] private Color blastColor = new Color(1f, 0.85f, 0.5f, 0.9f);
        [SerializeField] private float blastFlashDuration = 0.15f;

        [Header("Ritme")]
        [Tooltip("Jeda singkat setelah satu serangan selesai sebelum serangan berikutnya (detik).")]
        [SerializeField] private float pauseAfterAttack = 0.35f;

        private readonly List<BossProjectile> pool = new List<BossProjectile>();
        private readonly List<SpriteRenderer> blastCircles = new List<SpriteRenderer>();
        private LineRenderer laserLine, corona;
        private Light2D muzzle, impact;
        private readonly List<Light2D> blastLights = new();
        private MaterialPropertyBlock energy;
        private static readonly int Shape = Shader.PropertyToID("_Shape");
        private static readonly int Power = Shader.PropertyToID("_Power");
        private enum EnergyShape { Orb, Beam, Corona, Warning, Vortex }
        private bool fanActive, laserActive;

        private void SetEnergy(Renderer target, EnergyShape shape, float power = 1f)
        {
            energy.Clear();
            energy.SetFloat(Shape, (float)shape);
            energy.SetFloat(Power, power);
            target.SetPropertyBlock(energy);
        }

        // Clone the scene light so the same URP layers and pixel rim settings apply.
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
        private readonly LineRenderer[] sweepArrows = new LineRenderer[2];
        private Coroutine running;
        private int attackToken;

        private int holdStillCount;

        private BossBrain Brain => runner.Brain;
        private Transform Player => runner.PlayerTransform;

        /// <summary>
        /// True selama telegraph dan saat pola sedang ditembakkan (Spec Bagian 3: boss berhenti total).
        /// Bola yang sudah lepas dan sedang melayang tidak menahan boss.
        /// </summary>
        public bool IsHoldingStill => holdStillCount > 0;

        private void Start()
        {
            energy = new MaterialPropertyBlock();
            muzzle = CreateLight("Muzzle", mouthPoint);
            impact = CreateLight("Impact", transform);
            BuildPool();
            laserLine = CreateLine("Laser");
            corona = CreateLine("Corona");
            corona.sortingOrder = sortingOrder;
            SetEnergy(corona, EnergyShape.Corona);
            if (mouthTelegraph) SetEnergy(mouthTelegraph, EnergyShape.Vortex);
            for (int i = 0; i < sweepArrows.Length; i++)
            {
                sweepArrows[i] = CreateLine("LaserSweepArrow" + i);
                sweepArrows[i].positionCount = 3;
            }
            if (mouthTelegraph != null) mouthTelegraph.enabled = false;

            Brain.AttackStarted += OnAttackStarted;
            Brain.StateChanged += OnStateChanged;
        }

        private void OnDestroy()
        {
            if (runner != null && runner.Brain != null)
            {
                runner.Brain.AttackStarted -= OnAttackStarted;
                runner.Brain.StateChanged -= OnStateChanged;
            }
        }

        private void OnAttackStarted(BossPattern patterns, bool isCounter)
        {
            attackToken++;
            if (running != null)
            {
                // Serangan sebelumnya diganti: sub-pola lamanya dihentikan juga supaya hitungan diam tidak bocor.
                StopAllCoroutines();
                holdStillCount = 0;
                ClearAll();
            }
            running = StartCoroutine(RunAttack(patterns, isCounter, attackToken));
        }

        private void OnStateChanged(BossState from, BossState to)
        {
            // Serangan dibersihkan saat boss tidak menyerang lagi (transisi, pingsan, kalah, menang).
            if (to == BossState.Transition || to == BossState.Stunned || to == BossState.Defeated || to == BossState.Captured)
            {
                attackToken++;
                StopAllCoroutines(); // termasuk sub-pola (laser, ledakan) yang masih berjalan
                running = null;
                holdStillCount = 0;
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

        // ─────────────────────── BOLA KIPAS ───────────────────────
        private IEnumerator FanBalls(BossPhaseConfig phase, float telegraph, bool isCounter)
        {
            holdStillCount++;
            fanActive = true;
            for (float t = 0; t < telegraph; t += BossTime.Delta)
            {
                if (!laserActive) Charge(Mathf.SmoothStep(0f, 1f, t / telegraph));
                yield return null;
            }
            fanActive = false;
            if (!laserActive) HideCharge();

            Vector2 origin = mouthPoint != null ? (Vector2)mouthPoint.position : (Vector2)transform.position;
            Vector2 toPlayer = Player != null ? (Vector2)Player.position - origin : Vector2.down;
            float baseAngle = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;

            int count = Mathf.Max(1, phase.fanBallCount);
            float spread = phase.fanAngle;
            float speed = phase.fanBallSpeed * (isCounter ? counterSpeedMultiplier : 1f);

            // Celah: buang beberapa bola di bagian dalam kipas (acak), minimal satu celah.
            int gap = Mathf.Clamp(ballsRemovedForGap, 0, Mathf.Max(0, count - 2));
            int gapStart = count > 2 ? Random.Range(1, count - gap) : -1;

            var fired = new List<BossProjectile>();
            for (int i = 0; i < count; i++)
            {
                if (gap > 0 && i >= gapStart && i < gapStart + gap) continue;
                float t = count == 1 ? 0.5f : i / (float)(count - 1);
                float angle = (baseAngle - spread * 0.5f + spread * t) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                BossProjectile p = GetFromPool();
                if (p == null) break;
                p.Fire(origin, dir * speed, ArenaRect(0.5f), ballMaxLifetime);
                fired.Add(p);
            }

            // Bola sudah lepas: boss boleh bergerak lagi sementara bola melayang.
            holdStillCount = Mathf.Max(0, holdStillCount - 1);

            // Serangan selesai saat semua bola volley ini hilang.
            while (fired.Exists(p => p.IsActive)) yield return null;
        }

        // ─────────────────────── LASER MENYAPU ───────────────────────
        private IEnumerator SweepLaser(BossPhaseConfig phase, float telegraph)
        {
            holdStillCount++;
            laserActive = true;
            Transform originT = mouthPoint != null ? mouthPoint : transform;
            Vector2 origin = originT.position;
            Vector2 playerPos = Player != null ? (Vector2)Player.position : origin + Vector2.down;

            // Sapuan melewati posisi Acep, berputar ke arah ruang kosong terluas supaya selalu ada jalan kabur.
            SweepPlan plan = BossSweepPlanner.Plan(origin, playerPos, ArenaRect(0f), phase.laserSweepAngle);
            float sign = plan.Direction;
            float startAngle = plan.StartAngle;

            // Telegraph: garis pink tipis ke arah awal + panah berkedip yang menunjuk arah putar.
            for (float t = 0f; t < telegraph; t += BossTime.Delta)
            {
                float charge = Mathf.SmoothStep(0, 1, t / telegraph);
                Charge(charge);
                Color warning = laserTelegraphColor;
                warning.a = LapakJuice.ReduceFlash ? .8f : .7f + .22f * Mathf.Sin(t * 11f);
                float length = DrawLaser(originT.position, startAngle, laserTelegraphWidth, warning, out _);
                DrawSweepArrows(originT.position, startAngle, length, plan.Direction, t);
                yield return null;
            }
            HideSweepArrows();

            float duration = Mathf.Max(0.05f, phase.laserSweepDuration);
            var coralsHit = new HashSet<ArenaCoral>(); // satu sapuan = satu hit per karang
            for (float t = 0f; t < duration; t += BossTime.Delta)
            {
                float angle = startAngle + sign * phase.laserSweepAngle * (t / duration);
                Vector2 o = originT.position;
                float ramp = Mathf.SmoothStep(0, 1, t / .26f);
                float width = laserWidth * Mathf.Lerp(.58f, Brain.Phase >= 3 ? 1.65f : 1.1f, ramp);
                float length = DrawLaser(o, angle, width, laserColor, out ArenaCoral blocker);
                Vector2 end = o + AngleToDir(angle) * length;
                corona.enabled = true;
                corona.startColor = corona.endColor = laserTelegraphColor;
                corona.startWidth = width * 2.1f;
                corona.endWidth = width * 2.85f;
                corona.SetPosition(0, o);
                corona.SetPosition(1, end);
                Charge(1f + ramp * .4f);
                if (impact)
                {
                    impact.enabled = true;
                    impact.transform.position = end;
                    impact.intensity = .8f + ramp;
                }
                if (blocker != null && coralsHit.Add(blocker))
                {
                    blocker.TakeHit(o + AngleToDir(angle) * length);
                }

                if (Player != null)
                {
                    Vector2 dir = AngleToDir(angle);
                    Vector2 p = Player.position;
                    float along = Mathf.Clamp(Vector2.Dot(p - o, dir), 0f, length);
                    if (Vector2.Distance(p, o + dir * along) <= laserHitRadius)
                    {
                        runner.DamagePlayer(o + dir * along); // kebal OxygenSystem mencegah damage per frame
                    }
                }
                yield return null;
            }

            laserLine.enabled = corona.enabled = laserActive = false;
            if (impact) impact.enabled = false;
            if (!fanActive) HideCharge();
            holdStillCount = Mathf.Max(0, holdStillCount - 1);
        }

        /// <summary>Dua chevron di sepanjang garis telegraph, menunjuk arah sinar akan berputar.</summary>
        private void DrawSweepArrows(Vector2 origin, float angleDeg, float length, int direction, float time)
        {
            Vector2 dir = AngleToDir(angleDeg);
            Vector2 side = new Vector2(-dir.y, dir.x) * direction; // arah gerak sinar
            bool on = LapakJuice.ReduceFlash || Mathf.Repeat(time, 0.4f) < 0.29f;              // kedip, tetap di bawah 3x/detik untuk kilat besar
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
            {
                if (lr != null) lr.enabled = false;
            }
        }

        private void Charge(float strength)
        {
            if (muzzle)
            {
                muzzle.enabled = true;
                muzzle.intensity = strength * 1.2f;
            }
            if (!mouthTelegraph) return;
            mouthTelegraph.enabled = true;
            mouthTelegraph.color = mouthTelegraphColor;
            mouthTelegraph.transform.localScale = Vector3.one * (.38f + strength * .85f);
            SetEnergy(mouthTelegraph, EnergyShape.Vortex, .2f + strength * .75f);
        }

        private void HideCharge()
        {
            if (muzzle) muzzle.enabled = false;
            if (mouthTelegraph) mouthTelegraph.enabled = false;
        }

        /// <summary>Menggambar laser sampai dinding arena atau karang utuh pertama. blocker = karang yang menahan.</summary>
        private float DrawLaser(Vector2 origin, float angleDeg, float width, Color color, out ArenaCoral blocker)
        {
            Vector2 dir = AngleToDir(angleDeg);
            float length = RayLengthInsideArena(origin, dir);
            blocker = ArenaCoral.Raycast(origin, dir, length, out float coralDistance);
            if (blocker != null) length = coralDistance;
            laserLine.enabled = true;
            laserLine.startWidth = laserLine.endWidth = width;
            laserLine.startColor = laserLine.endColor = color;
            laserLine.SetPosition(0, origin);
            laserLine.SetPosition(1, origin + dir * length);
            return length;
        }

        // ─────────────────────── LEDAKAN DELAY ───────────────────────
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

        // ─────────────────────── UTIL ───────────────────────
        private void BuildPool()
        {
            var root = new GameObject("BossProjectilePool").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < poolSize; i++)
            {
                var go = new GameObject("BossBall_" + i, typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D));
                go.transform.SetParent(root, false);
                go.transform.localScale = Vector3.one * ballRadius * 2f;
                var sr = go.GetComponent<SpriteRenderer>();
                sr.sprite = circleSprite;
                if (unlitMaterial != null) sr.sharedMaterial = unlitMaterial;
                sr.color = ballColor;
                sr.sortingLayerName = sortingLayer;
                sr.sortingOrder = sortingOrder;
                go.GetComponent<CircleCollider2D>().radius = 0.5f;
                var p = go.AddComponent<BossProjectile>();
                p.Init(runner);
                pool.Add(p);
            }
        }

        private BossProjectile GetFromPool()
        {
            foreach (var p in pool)
            {
                if (!p.IsActive) return p;
            }
            Debug.LogWarning("[BossAttack] Pool bola habis, naikkan poolSize.", this);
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

        private void ClearAll()
        {
            fanActive = laserActive = false;
            HideCharge();
            if (impact) impact.enabled = false;
            if (corona) corona.enabled = false;
            foreach (var flash in blastLights) if (flash) flash.enabled = false;
            foreach (var p in pool) p.Despawn();
            foreach (var c in blastCircles) c.enabled = false;
            if (laserLine != null) laserLine.enabled = false;
            HideSweepArrows();
            if (mouthTelegraph != null) mouthTelegraph.enabled = false;
        }

        private Rect ArenaRect(float margin)
        {
            Rect r = arena != null ? arena.InnerRect : new Rect(-15f, -7f, 30f, 14f);
            return new Rect(r.xMin - margin, r.yMin - margin, r.width + margin * 2f, r.height + margin * 2f);
        }

        /// <summary>Panjang sinar dari origin sampai tepi dalam arena (laser berhenti di dinding).</summary>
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
