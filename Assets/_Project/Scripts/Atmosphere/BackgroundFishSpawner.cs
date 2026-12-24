using System.Collections.Generic;
using UnityEngine;

namespace PayDue.Atmosphere
{
    /// <summary>
    /// Spawner ikan latar dekoratif untuk satu lapis parallax (pasang di GameObject yang sama dengan ParallaxLayer).
    /// Ikan dibuat sekali (pooling) sebagai anak object ini: hanya SpriteRenderer, tanpa collider/Rigidbody/FishNPC/tag,
    /// jadi tidak bisa dibidik harpoon, tidak kena jala, dan tidak masuk database/bag.
    ///
    /// Perilaku per kelompok (ikan tunggal = kelompok 1 ekor):
    ///   Meluncur -> (melayang | putar balik: melambat dulu baru flip | melesat, jarang) dengan durasi acak.
    /// Gerombolan memakai formasi ber-offset + jitter Perlin per anggota, dan anggota berbalik dengan jeda acak.
    /// Semua posisi dihitung di ruang lokal lapis (jadi otomatis ikut parallax).
    /// </summary>
    [DisallowMultipleComponent]
    public class BackgroundFishSpawner : MonoBehaviour
    {
        [SerializeField] private BackgroundFishLayerSettings settings;

        [Tooltip("Pusat zona awal (biasanya Acep). Kosong = posisi kamera di frame pertama.")]
        [SerializeField] private Transform startZoneAnchor;

        [Tooltip("Kosong = Camera.main.")]
        [SerializeField] private Camera targetCamera;

        private enum State { Glide, Hover, TurnSlow, TurnFlip, Dart }

        private class Fish
        {
            public Transform tr;
            public SpriteRenderer sr;
            public Group group;
            public bool headFacesRight;
            public float scale;

            public Vector2 pos;
            public Vector2 offset;
            public float jitterSeed;

            public float bobAmp, bobFreq, bobPhase;
            public float waveAmp, waveFreq, wavePhase;
            public float pitchDeg;

            public int facing = 1;
            public float turnStartTime = -1f;
            public float turnT = -1f;
            public int turnTargetFacing = 1;

            public float fade = 1f;
        }

        private class Group
        {
            public readonly List<Fish> members = new List<Fish>();
            public Vector2 pos;
            public float baseSpeed;
            public float speed;
            public int facing = 1;
            public float driftSlope;
            public State state;
            public float stateTime;
            public float stateDuration;
            public bool isIntro;
            public Vector2 spread;
        }

        private static readonly int WaveAmpId = Shader.PropertyToID("_SwimWaveAmp");
        private static readonly int WavePhaseId = Shader.PropertyToID("_SwimWavePhase");
        private static readonly int WaveCountId = Shader.PropertyToID("_SwimWaveCount");
        private static readonly int WaveDirId = Shader.PropertyToID("_SwimWaveDir");
        private static readonly int PixelSnapId = Shader.PropertyToID("_SwimPixelSnap");
        private static readonly int TiltId = Shader.PropertyToID("_SwimTilt");
        private static readonly int TurnScaleId = Shader.PropertyToID("_SwimTurnScale");
        private static readonly int PivotId = Shader.PropertyToID("_SwimPivotWS");

        private const float HeadPivotFraction = 0.3f;

        private readonly List<Fish> pool = new List<Fish>();
        private readonly Stack<Fish> free = new Stack<Fish>();
        private readonly List<Group> groups = new List<Group>();
        private MaterialPropertyBlock mpb;

        private bool initialized;
        private bool prewarmed;
        private Vector2 startZoneCenter;
        private float sceneTime;
        private float nextSpawnTime;
        private float introTime = -1f;
        private bool introDone;
        private float totalSpriteWeight;

        public int ActiveFishCount => pool.Count - free.Count;

        private void Start()
        {
            if (settings == null || settings.sprites == null || settings.sprites.Length == 0 || settings.material == null)
            {
                Debug.LogWarning($"[BackgroundFishSpawner] {name}: settings/sprite/material belum diisi, spawner dimatikan.", this);
                enabled = false;
                return;
            }

            mpb = new MaterialPropertyBlock();
            totalSpriteWeight = 0f;
            foreach (var e in settings.sprites)
                if (e != null && e.sprite != null) totalSpriteWeight += Mathf.Max(0f, e.weight);

            if (totalSpriteWeight <= 0f)
            {
                Debug.LogWarning($"[BackgroundFishSpawner] {name}: tidak ada sprite dengan weight > 0.", this);
                enabled = false;
                return;
            }

            BuildPool();
            if (settings.introSchool)
                introTime = Random.Range(settings.introDelay.x, settings.introDelay.y);
        }

        private void BuildPool()
        {
            for (int i = 0; i < settings.maxFish; i++)
            {
                var go = new GameObject($"BGFish_{i:00}");
                go.layer = gameObject.layer;
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = settings.material;
                sr.sortingLayerName = settings.sortingLayerName;
                sr.sortingOrder = settings.sortingOrder;
                go.SetActive(false);

                var f = new Fish { tr = go.transform, sr = sr };
                pool.Add(f);
                free.Push(f);
            }
        }

        private void Update()
        {
            Camera cam = targetCamera != null ? targetCamera : Camera.main;
            if (cam == null) return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            sceneTime += dt;

            Vector2 layerPos = transform.position;
            Vector2 camWorld = cam.transform.position;
            Vector2 camLocal = camWorld - layerPos;
            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;

            if (!initialized)
            {
                startZoneCenter = startZoneAnchor != null ? (Vector2)startZoneAnchor.position : camWorld;
                nextSpawnTime = sceneTime + Random.Range(settings.spawnInterval.x, settings.spawnInterval.y);
                initialized = true;
            }

            float startZoneRadius = settings.startZoneRadiusScreens * halfW * 2f;
            bool inStartZone = Vector2.Distance(camWorld, startZoneCenter) <= startZoneRadius;
            int target = Mathf.Min(settings.maxFish, inStartZone ? settings.startZoneCount : settings.baseCount);

            if (!prewarmed)
            {
                prewarmed = true;
                if (settings.prewarmOnStart)
                    Prewarm(Mathf.RoundToInt(target * settings.prewarmFraction), camLocal, halfW, halfH, layerPos.y);
            }

            if (!introDone && introTime >= 0f && sceneTime >= introTime)
            {
                introDone = true;
                SpawnIntroSchool(camLocal, halfW, halfH, layerPos.y);
            }

            if (ActiveFishCount < target && sceneTime >= nextSpawnTime)
            {
                SpawnGroup(target - ActiveFishCount, camLocal, halfW, halfH, layerPos.y);
                nextSpawnTime = sceneTime + Random.Range(settings.spawnInterval.x, settings.spawnInterval.y);
            }

            for (int i = groups.Count - 1; i >= 0; i--)
            {
                Group g = groups[i];
                UpdateGroup(g, dt, layerPos.y);

                if (IsFarOutside(g, camLocal, halfW, halfH))
                {
                    RecycleGroup(g);
                    groups.RemoveAt(i);
                    continue;
                }

                for (int m = 0; m < g.members.Count; m++)
                    UpdateFish(g.members[m], g, dt);
            }
        }

        // ───────────────────────── Spawn ─────────────────────────

        private void Prewarm(int count, Vector2 camLocal, float halfW, float halfH, float layerY)
        {
            int guard = 0;
            while (ActiveFishCount < count && free.Count > 0 && guard++ < 64)
            {
                Vector2 center = camLocal + new Vector2(Random.Range(-halfW * 1.5f, halfW * 1.5f), Random.Range(-halfH, halfH));
                int facing = Random.value < 0.5f ? -1 : 1;
                int size = PickGroupSize(count - ActiveFishCount);
                Group g = CreateGroup(center, facing, size, layerY, false);
                if (g == null) break;
                foreach (Fish f in g.members) f.fade = 0f;
            }
        }

        private void SpawnGroup(int budget, Vector2 camLocal, float halfW, float halfH, float layerY)
        {
            int size = PickGroupSize(budget);
            if (size <= 0) return;

            int side = Random.value < 0.5f ? -1 : 1;
            float spreadX = size > 1 ? settings.schoolSpread.x : 0f;
            Vector2 center = new Vector2(
                camLocal.x + side * (halfW + settings.spawnMargin + spreadX),
                camLocal.y + Random.Range(-halfH * 0.9f, halfH * 0.9f));
            CreateGroup(center, -side, size, layerY, false);
        }

        private void SpawnIntroSchool(Vector2 camLocal, float halfW, float halfH, float layerY)
        {
            int size = Random.Range(settings.introSchoolSize.x, settings.introSchoolSize.y + 1);
            FreeUpPool(size, camLocal, halfW, halfH);

            int side = Random.value < 0.5f ? -1 : 1;
            Vector2 center = new Vector2(
                camLocal.x + side * (halfW + settings.schoolSpread.x * 0.6f),
                camLocal.y + Random.Range(-halfH * 0.25f, halfH * 0.25f));
            CreateGroup(center, -side, Mathf.Min(size, free.Count), layerY, true);
        }

        private int PickGroupSize(int budget)
        {
            budget = Mathf.Min(budget, free.Count);
            if (budget <= 0) return 0;

            bool school = Random.value < settings.schoolChance && budget >= settings.schoolSize.x;
            if (!school) return 1;
            return Mathf.Min(budget, Random.Range(settings.schoolSize.x, settings.schoolSize.y + 1));
        }

        private Group CreateGroup(Vector2 center, int facing, int size, float layerY, bool intro)
        {
            if (size <= 0 || free.Count == 0) return null;

            Vector2 spread = size > 1 ? settings.schoolSpread : Vector2.zero;
            center.y = ClampLocalY(center.y, layerY, spread.y);
            if (float.IsNaN(center.y)) return null;

            var g = new Group
            {
                pos = center,
                facing = facing,
                isIntro = intro,
                spread = spread,
                baseSpeed = intro
                    ? settings.cruiseSpeed.y * settings.introSpeedMultiplier
                    : Random.Range(settings.cruiseSpeed.x, settings.cruiseSpeed.y),
            };
            g.speed = g.baseSpeed;
            EnterState(g, State.Glide);
            if (intro)
            {
                g.stateDuration = float.MaxValue; // lewat lurus melintasi layar
                g.driftSlope = 0f;
            }

            for (int i = 0; i < size && free.Count > 0; i++)
            {
                Fish f = free.Pop();
                Vector2 off = size > 1 ? Vector2.Scale(Random.insideUnitCircle, spread) : Vector2.zero;
                ActivateFish(f, g, center + off, off, facing);
                g.members.Add(f);
            }

            groups.Add(g);
            return g;
        }

        private void ActivateFish(Fish f, Group g, Vector2 pos, Vector2 offset, int facing)
        {
            var entry = PickSprite();
            f.group = g;
            f.sr.sprite = entry.sprite;
            f.headFacesRight = entry.headFacesRight;
            f.scale = Random.Range(settings.scaleRange.x, settings.scaleRange.y) * entry.scaleMultiplier;
            f.tr.localScale = new Vector3(f.scale, f.scale, 1f);

            f.pos = pos;
            f.offset = offset;
            f.jitterSeed = Random.Range(0f, 1000f);

            f.bobAmp = Random.Range(settings.bobAmplitude.x, settings.bobAmplitude.y);
            f.bobFreq = Random.Range(settings.bobFrequency.x, settings.bobFrequency.y);
            f.bobPhase = Random.Range(0f, Mathf.PI * 2f);

            f.waveAmp = Random.Range(settings.waveAmplitude.x, settings.waveAmplitude.y);
            f.waveFreq = Random.Range(settings.waveFrequency.x, settings.waveFrequency.y);
            f.wavePhase = Random.Range(0f, Mathf.PI * 2f); // "frame awal" acak
            f.pitchDeg = 0f;

            f.facing = facing;
            f.turnTargetFacing = facing;
            f.turnStartTime = -1f;
            f.turnT = -1f;
            f.fade = 1f;

            f.sr.flipX = FlipFor(f, facing);
            f.sr.color = Color.white;
            f.tr.gameObject.SetActive(true);
        }

        private BackgroundFishLayerSettings.SpriteEntry PickSprite()
        {
            float r = Random.value * totalSpriteWeight;
            BackgroundFishLayerSettings.SpriteEntry last = null;
            foreach (var e in settings.sprites)
            {
                if (e == null || e.sprite == null || e.weight <= 0f) continue;
                last = e;
                r -= e.weight;
                if (r <= 0f) return e;
            }
            return last;
        }

        private void FreeUpPool(int needed, Vector2 camLocal, float halfW, float halfH)
        {
            // Recycle kelompok yang tidak terlihat (terjauh dulu) sampai pool cukup.
            while (free.Count < needed)
            {
                int best = -1;
                float bestDist = -1f;
                for (int i = 0; i < groups.Count; i++)
                {
                    Group g = groups[i];
                    if (g.isIntro || IsVisible(g, camLocal, halfW, halfH)) continue;
                    float d = Mathf.Abs(g.pos.x - camLocal.x);
                    if (d > bestDist) { bestDist = d; best = i; }
                }
                if (best < 0) return;
                RecycleGroup(groups[best]);
                groups.RemoveAt(best);
            }
        }

        // ───────────────────────── Update ─────────────────────────

        private void EnterState(Group g, State s)
        {
            g.state = s;
            g.stateTime = 0f;
            switch (s)
            {
                case State.Glide:
                    g.stateDuration = Random.Range(settings.glideDuration.x, settings.glideDuration.y);
                    g.driftSlope = Random.Range(settings.verticalDrift.x, settings.verticalDrift.y);
                    break;
                case State.Hover:
                    g.stateDuration = Random.Range(settings.hoverDuration.x, settings.hoverDuration.y);
                    g.driftSlope = Random.Range(settings.verticalDrift.x, settings.verticalDrift.y) * 2f;
                    break;
                case State.Dart:
                    g.stateDuration = Random.Range(settings.dartDuration.x, settings.dartDuration.y);
                    g.driftSlope *= 0.5f;
                    break;
                case State.TurnSlow:
                    g.stateDuration = settings.turnSlowDuration;
                    break;
                case State.TurnFlip:
                    g.stateDuration = settings.turnFlipDuration + settings.memberTurnDelay;
                    g.facing = -g.facing;
                    foreach (Fish f in g.members)
                    {
                        f.turnTargetFacing = g.facing;
                        f.turnStartTime = sceneTime + (g.members.Count > 1 ? Random.Range(0f, settings.memberTurnDelay) : 0f);
                    }
                    break;
            }
        }

        private void NextState(Group g)
        {
            switch (g.state)
            {
                case State.Glide:
                {
                    float r = Random.value;
                    if (r < settings.turnChance) EnterState(g, State.TurnSlow);
                    else if (r < settings.turnChance + settings.hoverChance) EnterState(g, State.Hover);
                    else if (r < settings.turnChance + settings.hoverChance + settings.dartChance) EnterState(g, State.Dart);
                    else EnterState(g, State.Glide);
                    break;
                }
                case State.Hover:
                    EnterState(g, Random.value < Mathf.Clamp01(settings.turnChance * 1.5f) ? State.TurnSlow : State.Glide);
                    break;
                case State.TurnSlow:
                    EnterState(g, State.TurnFlip);
                    break;
                default:
                    EnterState(g, State.Glide);
                    break;
            }
        }

        private void UpdateGroup(Group g, float dt, float layerY)
        {
            g.stateTime += dt;
            if (g.stateTime >= g.stateDuration) NextState(g);

            float targetSpeed;
            float accel = settings.acceleration;
            switch (g.state)
            {
                case State.Hover: targetSpeed = g.baseSpeed * settings.hoverSpeedFactor; break;
                case State.Dart: targetSpeed = g.baseSpeed * settings.dartSpeedMultiplier; accel *= 3f; break;
                case State.TurnSlow: targetSpeed = 0f; accel = 3f / Mathf.Max(0.05f, settings.turnSlowDuration); break;
                case State.TurnFlip: targetSpeed = g.baseSpeed * 0.3f; break;
                default: targetSpeed = g.baseSpeed; break;
            }
            g.speed = Mathf.Lerp(g.speed, targetSpeed, 1f - Mathf.Exp(-accel * dt));

            // Jaga di dalam batas vertikal dunia (di bawah permukaan, di atas dasar).
            float worldY = g.pos.y + layerY;
            if (worldY > settings.maxWorldY - g.spread.y) g.driftSlope = -Mathf.Abs(g.driftSlope) - 0.05f;
            else if (worldY < settings.minWorldY + g.spread.y) g.driftSlope = Mathf.Abs(g.driftSlope) + 0.05f;

            float hoverDrift = g.state == State.Hover ? 0.15f : 0f; // melayang tetap sedikit naik-turun
            g.pos += new Vector2(g.facing * g.speed, g.speed * g.driftSlope + hoverDrift * g.driftSlope) * dt;
        }

        private void UpdateFish(Fish f, Group g, float dt)
        {
            // Posisi: ikuti titik formasi + jitter Perlin halus (termasuk meander acak untuk ikan tunggal).
            float t = sceneTime * 0.42f;
            Vector2 jitter = new Vector2(
                Mathf.PerlinNoise(f.jitterSeed, t) - 0.5f,
                Mathf.PerlinNoise(t, f.jitterSeed) - 0.5f) * (2f * settings.memberJitter);
            if (g.members.Count > 1)
            {
                Vector2 target = g.pos + f.offset + jitter;
                f.pos = Vector2.Lerp(f.pos, target, 1f - Mathf.Exp(-settings.memberFollowSharpness * dt));
            }
            else
            {
                f.pos = g.pos + new Vector2(jitter.x * 0.45f, jitter.y * 1.15f);
            }

            // Berbalik badan (dengan jeda per anggota).
            float turnScale = 1f;
            if (f.facing != f.turnTargetFacing && f.turnStartTime >= 0f && sceneTime >= f.turnStartTime && f.turnT < 0f)
                f.turnT = 0f;

            if (f.turnT >= 0f)
            {
                f.turnT += dt / settings.turnFlipDuration;
                if (f.turnT >= 0.5f && f.facing != f.turnTargetFacing)
                {
                    f.facing = f.turnTargetFacing;
                    f.sr.flipX = FlipFor(f, f.facing);
                }

                if (f.turnT >= 1f)
                {
                    f.turnT = -1f;
                    f.turnStartTime = -1f;
                }
                else
                {
                    float h = f.turnT < 0.5f ? 1f - f.turnT * 2f : (f.turnT - 0.5f) * 2f;
                    turnScale = Mathf.Max(0.08f, h * h * (3f - 2f * h));
                }
            }

            // Fade-in (hanya untuk prewarm).
            if (f.fade < 1f)
            {
                f.fade = Mathf.Min(1f, f.fade + dt / settings.fadeInDuration);
                f.sr.color = new Color(1f, 1f, 1f, f.fade);
            }

            // Posisi akhir + ayunan sinus, di-snap ke grid piksel.
            float bob = Mathf.Sin(sceneTime * f.bobFreq * Mathf.PI * 2f + f.bobPhase) * f.bobAmp;
            Vector2 p = f.pos + new Vector2(0f, bob);
            if (settings.pixelsPerUnit > 0f)
            {
                p.x = Mathf.Round(p.x * settings.pixelsPerUnit) / settings.pixelsPerUnit;
                p.y = Mathf.Round(p.y * settings.pixelsPerUnit) / settings.pixelsPerUnit;
            }
            f.tr.localPosition = new Vector3(p.x, p.y, 0f);

            ApplySwim(f, g, dt, turnScale);
        }

        private void ApplySwim(Fish f, Group g, float dt, float turnScale)
        {
            float ratio = g.baseSpeed > 0.0001f ? g.speed / g.baseSpeed : 0f;
            float slow = Mathf.Clamp01(ratio);
            float fast = Mathf.Max(0f, ratio - 1f);
            float freq = f.waveFreq * (0.45f + 0.55f * slow + 0.35f * fast);
            float amp = f.waveAmp * (0.6f + 0.4f * slow + 0.25f * Mathf.Min(1f, fast));
            f.wavePhase = Mathf.Repeat(f.wavePhase + Mathf.PI * 2f * freq * dt, Mathf.PI * 2f * 64f);

            float targetPitch = Mathf.Clamp(Mathf.Atan(g.driftSlope) * Mathf.Rad2Deg, -settings.maxTiltDegrees, settings.maxTiltDegrees);
            if (g.state == State.Hover || g.state == State.TurnSlow) targetPitch *= 0.4f;
            f.pitchDeg = Mathf.Lerp(f.pitchDeg, targetPitch, 1f - Mathf.Exp(-3f * dt));

            bool facingRightOnScreen = f.facing > 0;
            float headSign = facingRightOnScreen ? 1f : -1f;
            Sprite s = f.sr.sprite;
            Vector3 centerWS = f.tr.position;
            Vector3 headWS = centerWS;
            if (s != null)
            {
                Bounds b = s.bounds;
                centerWS = f.tr.TransformPoint(b.center);
                headWS = f.tr.TransformPoint(b.center + new Vector3(headSign * b.size.x * HeadPivotFraction, 0f, 0f));
            }

            f.sr.GetPropertyBlock(mpb);
            mpb.SetFloat(WaveAmpId, amp);
            mpb.SetFloat(WavePhaseId, f.wavePhase);
            mpb.SetFloat(WaveCountId, settings.waveCount);
            mpb.SetFloat(WaveDirId, f.headFacesRight ? 1f : -1f);
            mpb.SetFloat(PixelSnapId, settings.wavePixelSnap ? 1f : 0f);
            mpb.SetFloat(TiltId, f.pitchDeg * headSign * Mathf.Deg2Rad);
            mpb.SetFloat(TurnScaleId, turnScale);
            mpb.SetVector(PivotId, new Vector4(headWS.x, headWS.y, centerWS.x, centerWS.y));
            f.sr.SetPropertyBlock(mpb);
        }

        // ───────────────────────── Helpers ─────────────────────────

        private static bool FlipFor(Fish f, int facing)
        {
            // flipX = true bila arah layar berlawanan dengan arah kepala di sprite.
            bool wantRight = facing > 0;
            return wantRight != f.headFacesRight;
        }

        private float ClampLocalY(float localY, float layerY, float margin)
        {
            float lo = settings.minWorldY + margin - layerY;
            float hi = settings.maxWorldY - margin - layerY;
            if (lo > hi) return float.NaN;
            return Mathf.Clamp(localY, lo, hi);
        }

        private bool IsFarOutside(Group g, Vector2 camLocal, float halfW, float halfH)
        {
            float limitX = halfW + settings.recycleMargin + g.spread.x;
            float limitY = halfH + settings.recycleMargin + g.spread.y;
            return Mathf.Abs(g.pos.x - camLocal.x) > limitX || Mathf.Abs(g.pos.y - camLocal.y) > limitY;
        }

        private static bool IsVisible(Group g, Vector2 camLocal, float halfW, float halfH)
        {
            return Mathf.Abs(g.pos.x - camLocal.x) < halfW + g.spread.x + 1f
                && Mathf.Abs(g.pos.y - camLocal.y) < halfH + g.spread.y + 1f;
        }

        private void RecycleGroup(Group g)
        {
            foreach (Fish f in g.members)
            {
                f.group = null;
                f.tr.gameObject.SetActive(false);
                free.Push(f);
            }
            g.members.Clear();
        }
    }
}
