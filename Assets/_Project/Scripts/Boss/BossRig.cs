using System;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Rig modular boss (Spec Bagian 2), versi placeholder:
    /// - Melayang horizontal menuju posisi X Acep dengan kecepatan terbatas dan smoothing,
    ///   tinggi tetap di atas-tengah arena dengan sedikit naik-turun.
    /// - Berhenti total saat telegraph/menembakkan pola (BossAttackController.IsHoldingStill),
    ///   saat gauge, dan saat boss tidak aktif (intro, pingsan, tertangkap, kalah).
    /// - 8 lengan (4 per sisi) bergoyang lewat kode: gelombang sinus per sendi dengan fase berbeda.
    /// Sprite final cukup ditukar pada child "Visual" tiap sendi; rig dan gerak tidak berubah.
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
            [Tooltip("Offset fase gelombang lengan ini supaya 8 lengan tidak bergerak serempak.")]
            public float phase;
            [Tooltip("-1 untuk lengan kiri (sudut dicerminkan), 1 untuk kanan.")]
            public float side = 1f;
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
                    return vulnerableSpeedMultiplier;
                default:
                    // Intro, Gauge (harpoon menancap), Stunned, FinalGauge, Captured, Defeated.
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
            // Saat lengah/gauge, bonggol di ujung lengan jadi sasaran harpoon: goyang ditenangkan supaya bisa dibidik.
            bool calm = holding || (brain != null && (brain.State == BossState.Gauge || brain.State == BossState.Vulnerable));
            float targetScale = limp ? 0.2f : (calm ? holdSwayMultiplier : 1f);
            swayScale = Mathf.MoveTowards(swayScale, targetScale, dt * 2f);
            swayTime += dt * swaySpeed * (limp ? 0.4f : 1f);

            foreach (Arm arm in arms)
            {
                if (arm == null || arm.joints == null) continue;
                for (int j = 0; j < arm.joints.Length; j++)
                {
                    Transform joint = arm.joints[j];
                    if (joint == null) continue;
                    float rest = arm.restAngles != null && j < arm.restAngles.Length ? arm.restAngles[j] : 0f;
                    // Ujung lengan bergoyang lebih lebar dari pangkal.
                    float tipWeight = 0.6f + 0.4f * (j / Mathf.Max(1f, arm.joints.Length - 1f));
                    float wave = Mathf.Sin(swayTime + arm.phase - j * jointPhaseStep) * swayAmplitude * tipWeight * swayScale;
                    joint.localRotation = Quaternion.Euler(0f, 0f, arm.side * (rest + wave));
                }
            }
        }
    }
}
