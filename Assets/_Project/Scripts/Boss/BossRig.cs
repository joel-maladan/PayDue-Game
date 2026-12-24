using System;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Rig modular boss (Spec Bagian 2), Dume:
    /// - Melayang horizontal menuju posisi X Acep dengan kecepatan terbatas dan smoothing,
    ///   tinggi tetap di atas-tengah arena dengan sedikit naik-turun.
    /// - Berhenti total saat telegraph/menembakkan pola (BossAttackController.IsHoldingStill),
    ///   saat gauge, dan saat boss tidak aktif (intro, pingsan, tertangkap, kalah).
    /// - Enam rantai sendi dengan kelemahan yang ikut bergerak.
    /// </summary>
    public class BossRig : MonoBehaviour
    {
        [Serializable]
        public class Arm
        {
            [Tooltip("Sendi dari pangkal ke ujung (transform tanpa scale; visual ada di child).")]
            public Transform[] joints;
            [Tooltip("Sudut istirahat tiap sendi (derajat, lokal). Index 0 = sudut pangkal lengan.")]
            public float[] restAngles;
            [Tooltip("Offset fase gelombang lengan ini supaya lengan tidak bergerak serempak.")]
            public float phase;
            [Tooltip("-1 untuk lengan kiri (sudut dicerminkan), 1 untuk kanan.")]
            public float side = 1f;
            public BossWeaknessPart target;
            public SpriteRenderer[] segments;
            [NonSerialized] public float droop;
        }

        [Header("Referensi")]
        [SerializeField] private BossBrainRunner runner;
        [SerializeField] private BossAttackController attacks;
        [SerializeField] private BossArenaLayout arena;

        [Header("Melayang")]
        [Tooltip("Kecepatan horizontal maksimum (unit/detik).")]
        [SerializeField] private float maxSpeed = 2.4f;
        [Tooltip("Waktu smoothing menuju X target (detik). Makin besar makin lamban.")]
        [SerializeField] private float smoothTime = 0.8f;
        [Tooltip("Pengali kecepatan saat lengah (kelemahan menyala).")]
        [SerializeField] private float vulnerableSpeedMultiplier = 0.5f;
        [Tooltip("Jarak minimum badan ke dinding kiri/kanan (termasuk jangkauan lengan).")]
        [SerializeField] private float wallMargin = 7.5f;
        [Tooltip("Amplitudo naik-turun (unit).")]
        [SerializeField] private float bobAmplitude = 0.22f;
        [Tooltip("Lama satu siklus naik-turun (detik).")]
        [SerializeField] private float bobPeriod = 3.2f;

        [Header("Lengan")]
        [SerializeField] private Arm[] arms = Array.Empty<Arm>();
        [Tooltip("Amplitudo goyang per sendi (derajat). Goyang menumpuk dari pangkal ke ujung, jadi nilai kecil sudah terlihat lebar.")]
        [SerializeField] private float swayAmplitude = 6f;
        [Tooltip("Kecepatan goyang (radian/detik).")]
        [SerializeField] private float swaySpeed = 2.1f;
        [Tooltip("Selisih fase antar sendi: membuat gelombang merambat dari pangkal ke ujung.")]
        [SerializeField] private float jointPhaseStep = 0.65f;
        [Tooltip("Goyang lebih tenang saat boss diam menembak (0-1).")]
        [SerializeField] private float holdSwayMultiplier = 0.45f;

        [Header("Dume")]
        [SerializeField] private SpriteRenderer body;
        [SerializeField] private Transform tail;
        [SerializeField] private Light2D reveal;
        [SerializeField] private Light2D[] glowLights = Array.Empty<Light2D>();
        [SerializeField] private BossWeaknessPart throat;
        [SerializeField] private Light2D[] nodeLights = Array.Empty<Light2D>();
        private static readonly int Emission = Shader.PropertyToID("_EmissiveIntensity");
        private MaterialPropertyBlock properties;
        private float energy;
        private float visibility = 1f;
        private SpriteRenderer tailSprite;
        public bool HasArtwork => body != null;

        private float baseY;
        private float velocityX;
        private float swayScale = 1f;
        private float swayTime;
        private float bobTime;

        public Arm[] Arms => arms;

#if UNITY_EDITOR
        /// <summary>Dipakai BossRigTool saat membangun rig di editor.</summary>
        public void EditorSetArms(Arm[] value) => arms = value ?? Array.Empty<Arm>();
#endif

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            if (tail) tailSprite = tail.GetComponentInChildren<SpriteRenderer>();
            baseY = transform.position.y;
        }

        private void Update()
        {
            float dt = BossTime.Delta;
            if (dt <= 0f) return; // pause/hit-stop: rig ikut beku (SmoothDamp tidak aman dengan dt 0)
            bobTime += dt;
            BossBrain brain = runner != null ? runner.Brain : null;
            bool holding = attacks != null && attacks.IsHoldingStill;

            UpdateHover(brain, holding, dt);
            UpdateArms(brain, holding, dt);
        }

        private void UpdateHover(BossBrain brain, bool holding, float dt)
        {
            Vector3 pos = transform.position;
            float speedMul = MoveSpeedMultiplier(brain, holding);
            float targetX = pos.x;

            Transform player = runner != null ? runner.PlayerTransform : null;
            if (player != null && speedMul > 0f) targetX = ClampX(player.position.x);

            float maxStep = maxSpeed * speedMul;
            if (maxStep <= 0f)
            {
                // Berhenti total: redam sisa kecepatan secepatnya tanpa meluncur.
                velocityX = 0f;
            }
            else
            {
                pos.x = Mathf.SmoothDamp(pos.x, targetX, ref velocityX, smoothTime, maxStep, dt);
            }

            pos.y = baseY + Mathf.Sin(bobTime * (Mathf.PI * 2f / Mathf.Max(0.1f, bobPeriod))) * bobAmplitude;
            transform.position = pos;
        }

        private float MoveSpeedMultiplier(BossBrain brain, bool holding)
        {
            if (brain == null || holding) return 0f;
            switch (brain.State)
            {
                case BossState.Attack:
                case BossState.CounterAttack:
                case BossState.Transition:
                    return 1f;
                case BossState.Vulnerable:
                    // Momen Lengah ala Hades Hydra: boss hampir diam supaya mudah dibidik.
                    return Mathf.Min(0.25f, vulnerableSpeedMultiplier);
                default:
                    // Intro, LatchClicker, Gauge, Stunned, FinalGauge, Captured, Defeated.
                    return 0f;
            }
        }

        private float ClampX(float x)
        {
            if (arena == null) return x;
            Rect r = arena.InnerRect;
            float min = r.xMin + wallMargin;
            float max = r.xMax - wallMargin;
            return min > max ? r.center.x : Mathf.Clamp(x, min, max);
        }

        private void UpdateArms(BossBrain brain, bool holding, float dt)
        {
            bool limp = brain != null && (brain.State == BossState.Stunned || brain.State == BossState.FinalGauge ||
                                          brain.State == BossState.Captured);
            bool hadesVuln = brain != null && brain.State == BossState.Vulnerable;
            bool calm = holding || hadesVuln ||
                        (brain != null && (brain.State == BossState.Gauge || brain.State == BossState.LatchClicker));
            float targetScale = limp ? 0.2f : (hadesVuln ? 0.28f : (calm ? holdSwayMultiplier : 1f));
            swayScale = Mathf.MoveTowards(swayScale, targetScale, dt * 2.5f);
            swayTime += dt * swaySpeed * (limp ? 0.4f : (hadesVuln ? 0.55f : 1f));

            if (body != null) UpdateFace(brain, holding, limp, dt);
            foreach (Arm arm in arms)
            {
                if (arm == null || arm.joints == null) continue;
                bool broken = arm.target != null && arm.target.IsBroken;
                bool latched = arm.target != null && arm.target.IsLatched;
                arm.droop = Mathf.MoveTowards(arm.droop, broken || limp ? 1f : 0f, dt * 1.8f);
                float fall = Mathf.SmoothStep(0f, 1f, arm.droop);
                if (arm.segments != null)
                {
                    Color armTint = Color.Lerp(Color.white, new Color(.34f, .31f, .42f), fall);
                    if (!broken && !limp && arm.target != null)
                    {
                        if (arm.target.IsFlashing)
                            armTint = LapakJuice.ReduceFlash ? new Color(1.5f, .9f, 1.25f) : new Color(2.3f, 2.3f, 2.3f);
                        else if (arm.target.IsHadesBoosted)
                            armTint = Color.Lerp(Color.white, new Color(2.35f, 1.35f, 1.15f), arm.target.BlinkWave);
                        else if (arm.target.IsHighlighting)
                            armTint = Color.Lerp(Color.white, new Color(2.15f, .72f, 1.45f), arm.target.BlinkWave);
                    }
                    Color finalTint = armTint * new Color(visibility, visibility, visibility);
                    finalTint.a = 1f;
                    foreach (var segment in arm.segments)
                        if (segment != null) segment.color = finalTint;
                }
                for (int j = 0; j < arm.joints.Length; j++)
                {
                    Transform joint = arm.joints[j];
                    if (joint == null) continue;
                    float rest = arm.restAngles != null && j < arm.restAngles.Length ? arm.restAngles[j] : 0f;
                    float tipWeight = 0.6f + 0.4f * (j / Mathf.Max(1f, arm.joints.Length - 1f));
                    float wave = Mathf.Sin(swayTime + arm.phase - j * jointPhaseStep) * swayAmplitude * tipWeight * swayScale;
                    // Getaran memberontak saat player spam klik Clicker di tentakel ini!
                    float struggle = latched && !LapakJuice.ReduceShake
                        ? Mathf.Sin(Time.unscaledTime * 36f + j * 1.3f) * 3.8f * tipWeight
                        : 0f;
                    joint.localRotation = Quaternion.Euler(0f, 0f, arm.side * (rest + wave * (1f - .86f * fall) + struggle - fall * (j == 0 ? 24f : 5f)));
                }
            }
        }

        // The four phase-two nodes are the largest simultaneous set.
        private void LateUpdate()
        {
            if (!body || runner == null || runner.Brain == null) return;
            int used = 0;
            foreach (var arm in arms) ShowNode(arm.target, ref used);
            ShowNode(throat, ref used);
            while (used < nodeLights.Length) nodeLights[used++].enabled = false;
        }

        private void ShowNode(BossWeaknessPart part, ref int index)
        {
            if (!part || part.Glow <= 0 || index >= nodeLights.Length) return;
            var light = nodeLights[index++];
            light.transform.position = part.transform.position;
            light.intensity = part.Glow;
            light.enabled = true;
        }

        private void UpdateFace(BossBrain brain, bool holding, bool limp, float dt)
        {
            bool throatLit = this.throat != null && this.throat.IsHighlighting;
            tail.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(swayTime - .6f) * 9f * swayScale);

            visibility = brain != null && brain.State == BossState.Intro && reveal != null
                ? Mathf.Clamp01(reveal.intensity / 1.4f) : 1f;
            Color bodyTint = Color.white;
            if (!limp && this.throat != null && !this.throat.IsBroken)
            {
                if (this.throat.IsFlashing)
                    bodyTint = LapakJuice.ReduceFlash ? new Color(1.45f, .88f, 1.22f) : new Color(2.1f, 2.1f, 2.1f);
                else if (this.throat.IsHadesBoosted)
                    bodyTint = Color.Lerp(Color.white, new Color(2.0f, 1.25f, 1.1f), this.throat.BlinkWave);
                else if (this.throat.IsHighlighting)
                    bodyTint = Color.Lerp(Color.white, new Color(1.7f, .78f, 1.28f), this.throat.BlinkWave);
            }
            body.color = new Color(bodyTint.r * visibility, bodyTint.g * visibility, bodyTint.b * visibility, 1f);
            if (tailSprite) tailSprite.color = new Color(visibility, visibility, visibility, 1f);
            float target = limp || brain?.State == BossState.Defeated ? .055f : holding || throatLit ? 1.45f : .78f;
            energy = Mathf.MoveTowards(energy, target * visibility, dt * 3f);
            float power = energy * (1f + .12f * Mathf.Sin(bobTime * 4f));
            body.GetPropertyBlock(properties);
            properties.SetFloat(Emission, 4.8f * power);
            body.SetPropertyBlock(properties);
            foreach (var light in glowLights)
            {
                // After the intro, reuse the reveal light for the dorsal glow.
                if (light == reveal)
                {
                    if (brain == null || brain.State == BossState.Intro) continue;
                    light.color = new Color(1f, .19f, .54f);
                    light.pointLightOuterRadius = 4.2f;
                    light.intensity = .64f * power;
                }
                else light.intensity = .52f * power;
            }
        }
    }
}
