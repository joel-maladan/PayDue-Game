using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Satu kelemahan boss (bonggol, sensor, tenggorokan). Menjadi target harpoon dan
    /// menampilkan state BossBrain: menyala saat lengah, makin gelap per segmen, rusak setelah hancur.
    /// Tidak mengubah aturan; keputusan menancap/memantul ada di BossBrain lewat BossBrainRunner.
    /// </summary>
    public class BossWeaknessPart : MonoBehaviour, IHarpoonTarget
    {
        [SerializeField] private BossBrainRunner runner;
        [SerializeField] private BossWeakness weakness = BossWeakness.KnobLeft;

        [Header("Visual (graybox)")]
        [SerializeField] private SpriteRenderer[] renderers;
        [Tooltip("Cahaya kecil yang berdenyut saat kelemahan aktif (opsional).")]
        [SerializeField] private Light2D glowLight;
        [SerializeField] private Color idleColor = new Color(0.45f, 0.28f, 0.38f, 1f);
        [SerializeField] private Color litColor = new Color(1f, 0.85f, 0.25f, 1f);
        [SerializeField] private Color destroyedColor = new Color(0.16f, 0.13f, 0.15f, 1f);
        [SerializeField] private float pulseSpeed = 6f;
        [SerializeField] private float glowIntensity = 1.6f;
        [Tooltip("Tint per segmen tersisa: 3 = 100%, 2 = 75%, 1 = 50% (Spec Bagian 7).")]
        [SerializeField] private float[] segmentTint = { 0.5f, 0.75f, 1f };
        [Tooltip("Petunjuk: menyala sebentar di akhir transisi menuju fasenya (detik).")]
        [SerializeField] private float transitionHintTime = 0.8f;

        [Header("Feedback kerusakan (Spec Bagian 7)")]
        [Tooltip("Lama kedip putih saat gauge berhasil (detik nyata).")]
        [SerializeField] private float flashDuration = 0.18f;
        [SerializeField] private float flashGlowMultiplier = 2.5f;

        private Collider2D[] colliders;
        private int lastSeenSegments = -1;
        private bool wasGaugeTarget;
        private float flashUntil = -1f;

        public BossWeakness Weakness => weakness;

        /// <summary>Fase pemilik kelemahan ini.</summary>
        public int OwnerPhase
        {
            get
            {
                switch (weakness)
                {
                    case BossWeakness.KnobLeft:
                    case BossWeakness.KnobRight: return 1;
                    case BossWeakness.Sensors: return 2;
                    default: return 3;
                }
            }
        }

        private void Awake()
        {
            colliders = GetComponentsInChildren<Collider2D>();
            if (renderers == null || renderers.Length == 0) renderers = GetComponentsInChildren<SpriteRenderer>();
        }

        private void OnEnable()
        {
            if (runner != null) runner.RegisterWeakness(this);
        }

        private void OnDisable()
        {
            if (runner != null) runner.UnregisterWeakness(this);
        }

        public bool Contains(Vector2 point, float margin)
        {
            if (colliders == null) return false;
            foreach (var c in colliders)
            {
                if (c == null || !c.enabled) continue;
                Bounds b = c.bounds;
                b.Expand(margin * 2f);
                if (b.Contains(new Vector3(point.x, point.y, b.center.z))) return true;
            }
            return false;
        }

        public bool OnHarpoonHit(HarpoonProjectile harpoon, Vector2 hitPoint)
        {
            return runner != null && runner.HandleHarpoonHit(weakness, harpoon);
        }

        private void Update()
        {
            if (runner == null || runner.Brain == null) return;
            BossBrain b = runner.Brain;

            DetectSegmentLoss(b);

            bool destroyed = b.Phase > OwnerPhase || (b.Phase == OwnerPhase && b.SegmentsRemaining == 0);
            bool lit = b.IsWeaknessLit && b.ActiveWeakness == weakness;
            bool hint = b.State == BossState.Transition && b.Phase + 1 == OwnerPhase
                        && b.TransitionTimeRemaining <= transitionHintTime;

            Color color;
            float glow = 0f;
            if (Time.unscaledTime < flashUntil)
            {
                // Kedip putih: placeholder dan sprite memakai warna asli penuh + cahaya melonjak.
                color = Color.white;
                glow = glowIntensity * flashGlowMultiplier;
            }
            else if (destroyed)
            {
                color = destroyedColor;
            }
            else if (lit || hint)
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * pulseSpeed);
                float tint = b.Phase == OwnerPhase ? SegmentTint(b.SegmentsRemaining) : 1f;
                color = Color.Lerp(destroyedColor, litColor, tint) * new Color(pulse, pulse, pulse, 1f);
                color.a = 1f;
                glow = glowIntensity * pulse;
            }
            else
            {
                float tint = b.Phase == OwnerPhase ? SegmentTint(b.SegmentsRemaining) : 1f;
                color = Color.Lerp(destroyedColor, idleColor, tint);
            }

            foreach (var r in renderers)
            {
                if (r != null) r.color = color;
            }
            if (glowLight != null) glowLight.intensity = glow;
        }

        /// <summary>
        /// Segmen berkurang (gauge berhasil): kelemahan yang ditancap berkedip putih + partikel;
        /// segmen terakhir = semua bagian kelemahan fase ini pecah dengan partikel besar.
        /// Hanya membaca BossBrain, tidak mengubah state.
        /// </summary>
        private void DetectSegmentLoss(BossBrain b)
        {
            if (b.State == BossState.Gauge) wasGaugeTarget = b.ActiveWeakness == weakness;

            int seen = b.Phase == OwnerPhase ? b.SegmentsRemaining : -1;
            if (seen >= 0 && lastSeenSegments >= 0 && seen < lastSeenSegments)
            {
                Vector3 pos = transform.position;
                if (seen == 0)
                {
                    flashUntil = Time.unscaledTime + flashDuration * 1.5f;
                    BossVfx.Burst(pos, BossVfx.WeaknessBreak);
                }
                else if (wasGaugeTarget)
                {
                    flashUntil = Time.unscaledTime + flashDuration;
                    BossVfx.Burst(pos, BossVfx.SegmentHit);
                }
            }
            lastSeenSegments = seen;
        }

        private float SegmentTint(int segmentsRemaining)
        {
            if (segmentTint == null || segmentTint.Length == 0) return 1f;
            int index = Mathf.Clamp(segmentsRemaining - 1, 0, segmentTint.Length - 1);
            return segmentTint[index];
        }
    }
}
