using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Satu titik kelemahan boss (Tentakel Atas/Tengah/Bawah atau Final Kepala).
    /// - Menampilkan target pixel reticle (Animator) saat tahapnya aktif (baik saat Attack maupun saat Lengah).
    /// - Saat momen Lengah ala Hades Hydra, reticle & cahaya berdenyut lebih terang keemasan-pink.
    /// - Saat satu tentakel berhasil ditarik, tentakel itu langsung pecah & padam sementara pasangannya tetap aktif.
    /// </summary>
    public class BossWeaknessPart : MonoBehaviour, IHarpoonTarget
    {
        [SerializeField] private BossBrainRunner runner;
        [SerializeField] private BossWeakness weakness = BossWeakness.KnobLeft;

        [Header("Visual")]
        [SerializeField] private SpriteRenderer[] renderers;
        [Tooltip("Cahaya kecil yang berdenyut saat kelemahan aktif (opsional).")]
        [SerializeField] private Light2D glowLight;
        [SerializeField] private Color idleColor = new Color(0.45f, 0.28f, 0.38f, 1f);
        [SerializeField] private Color litColor = new Color(1f, 0.25f, 0.52f, 1f);
        [SerializeField] private Color vulnerableBoostColor = new Color(1f, 0.86f, 0.42f, 1f);
        [SerializeField] private Color destroyedColor = new Color(0.16f, 0.13f, 0.15f, 1f);
        [SerializeField] private float pulseSpeed = 7f;
        [SerializeField] private float glowIntensity = 1.6f;
        [Tooltip("Tint per segmen tersisa.")]
        [SerializeField] private float[] segmentTint = { 0.7f, 1f };
        [Tooltip("Petunjuk: menyala sebentar di akhir transisi menuju tahapnya (detik).")]
        [SerializeField] private float transitionHintTime = 0.8f;

        [Header("Feedback kerusakan")]
        [Tooltip("Lama kedip putih saat gauge berhasil (detik nyata).")]
        [SerializeField] private float flashDuration = 0.2f;
        [SerializeField] private float flashGlowMultiplier = 2.5f;

        private static readonly int AnimActive = Animator.StringToHash("Active");
        private static readonly int AnimHit = Animator.StringToHash("Hit");

        private Collider2D[] colliders;
        private Animator reticleAnimator;
        private int lastSeenSegments = -1;
        private bool initializedBreakState;
        private bool wasBroken;
        private bool wasGaugeTarget;
        private float flashUntil = -1f;

        public BossWeakness Weakness => weakness;
        public float Glow { get; private set; }
        public bool IsHighlighting { get; private set; }
        public bool IsHadesBoosted { get; private set; }
        public bool IsLatched { get; private set; }
        public bool IsFlashing => Time.unscaledTime < flashUntil;
        public float BlinkWave { get; private set; }

        public bool IsBroken => runner != null && runner.Brain != null && runner.Brain.IsWeaknessBroken(weakness);

        /// <summary>Tahap pemilik kelemahan ini (1=Atas, 2=Tengah, 3=Bawah, 4=Kepala).</summary>
        public int OwnerPhase => BossBrain.OwnerPhaseOf(weakness);

        private void Awake()
        {
            colliders = GetComponentsInChildren<Collider2D>();
            if (renderers == null || renderers.Length == 0) renderers = GetComponentsInChildren<SpriteRenderer>();
            reticleAnimator = GetComponent<Animator>();
            if (reticleAnimator != null) reticleAnimator.keepAnimatorStateOnDisable = true;
        }

        private void OnEnable()
        {
            if (runner != null) runner.RegisterWeakness(this);
        }

        private void OnDisable()
        {
            if (runner != null) runner.UnregisterWeakness(this);
        }

        public bool Intersects(Ray ray)
        {
            foreach (var collider in colliders)
            {
                if (collider == null || !collider.enabled) continue;
                Bounds bounds = collider.bounds;
                bounds.Expand(new Vector3(.1f, .1f, 2f));
                if (bounds.IntersectRay(ray)) return true;
            }
            return false;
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

            DetectBreakOrSegmentLoss(b);

            bool destroyed = IsBroken;
            bool targetable = b.IsWeaknessTargetable(weakness);
            bool latched = (b.State == BossState.LatchClicker || b.State == BossState.Gauge) && b.LatchedWeakness == weakness;
            bool hadesVuln = targetable && b.IsHadesVulnerable;
            bool hint = !destroyed && b.State == BossState.Transition && b.Phase + 1 == OwnerPhase
                        && b.TransitionTimeRemaining <= transitionHintTime;

            foreach (var collider in colliders)
            {
                if (collider != null) collider.enabled = !destroyed && (targetable || latched);
            }

            Color color;
            float glow = 0f;
            if (Time.unscaledTime < flashUntil)
            {
                color = LapakJuice.ReduceFlash ? litColor : Color.white;
                glow = glowIntensity * (LapakJuice.ReduceFlash ? 1f : flashGlowMultiplier);
            }
            else if (destroyed)
            {
                color = destroyedColor;
            }
            else if (latched)
            {
                float pulse = LapakJuice.ReduceFlash ? 0.9f : 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 18f);
                color = Color.Lerp(litColor, Color.white, 0.45f) * new Color(pulse, pulse, pulse, 1f);
                color.a = 1f;
                glow = glowIntensity * 1.45f * pulse;
            }
            else if (hadesVuln)
            {
                float pulse = LapakJuice.ReduceFlash ? 0.85f : 0.72f + 0.28f * Mathf.Sin(Time.time * (pulseSpeed * 1.35f));
                color = Color.Lerp(litColor, vulnerableBoostColor, 0.42f) * new Color(pulse, pulse, pulse, 1f);
                color.a = 1f;
                glow = glowIntensity * 1.35f * pulse;
            }
            else if (targetable || hint)
            {
                float pulse = LapakJuice.ReduceFlash ? 0.78f : 0.72f + 0.28f * Mathf.Sin(Time.time * pulseSpeed);
                float tint = b.Phase == OwnerPhase ? SegmentTint(b.SegmentsRemaining) : 1f;
                color = Color.Lerp(destroyedColor, litColor, tint) * new Color(pulse, pulse, pulse, 1f);
                color.a = 1f;
                glow = glowIntensity * 0.92f * pulse;
            }
            else
            {
                color = idleColor;
            }

            bool showReticle = !destroyed && (targetable || latched || hint || Time.unscaledTime < flashUntil);
            IsHighlighting = !destroyed && (targetable || latched || hint);
            IsHadesBoosted = hadesVuln;
            IsLatched = latched;
            float blinkFreq = hadesVuln ? pulseSpeed * 1.75f : (latched ? pulseSpeed * 2.2f : pulseSpeed * 1.25f);
            BlinkWave = IsHighlighting
                ? (LapakJuice.ReduceFlash ? 0.55f : 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * blinkFreq))
                : 0f;

            if (showReticle) transform.rotation = Quaternion.identity;
            if (reticleAnimator != null && reticleAnimator.runtimeAnimatorController != null)
                reticleAnimator.SetBool(AnimActive, showReticle);

            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.enabled = showReticle;
                r.color = color;
            }
            Glow = destroyed ? 0f : glow;
            if (glowLight != null) glowLight.intensity = Glow;
        }

        private void DetectBreakOrSegmentLoss(BossBrain b)
        {
            if (b.State == BossState.Gauge || b.State == BossState.LatchClicker)
                wasGaugeTarget = b.LatchedWeakness == weakness;

            bool brokenNow = b.IsWeaknessBroken(weakness);
            if (!initializedBreakState)
            {
                initializedBreakState = true;
                wasBroken = brokenNow;
                lastSeenSegments = b.Phase == OwnerPhase ? b.SegmentsRemaining : -1;
                return;
            }
            if (brokenNow && !wasBroken)
            {
                wasBroken = true;
                flashUntil = Time.unscaledTime + flashDuration * 1.5f;
                if (reticleAnimator != null && reticleAnimator.runtimeAnimatorController != null)
                    reticleAnimator.SetTrigger(AnimHit);
                BossVfx.Burst(transform.position, BossVfx.WeaknessBreak);
                lastSeenSegments = 0;
                return;
            }
            wasBroken = brokenNow;

            int seen = b.Phase == OwnerPhase ? b.SegmentsRemaining : -1;
            if (seen >= 0 && lastSeenSegments >= 0 && seen < lastSeenSegments && wasGaugeTarget)
            {
                flashUntil = Time.unscaledTime + flashDuration;
                if (reticleAnimator != null && reticleAnimator.runtimeAnimatorController != null)
                    reticleAnimator.SetTrigger(AnimHit);
                BossVfx.Burst(transform.position, seen == 0 ? BossVfx.WeaknessBreak : BossVfx.SegmentHit);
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
