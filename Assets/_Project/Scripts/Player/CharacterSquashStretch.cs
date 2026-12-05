using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Komponen modular reusable untuk efek Pulse (denyut terus-menerus) dan
    /// Squash & Stretch berbasis Damped Harmonic Spring + Volume-Preserving.
    ///
    /// Cara pakai:
    /// - Mode Standalone (autoApplyToTarget = true): pasang di Root karakter (misal Hub/NPC),
    ///   arahkan targetVisual ke child VisualRoot. Skala & kompensasi pijakan kaki diterapkan otomatis.
    /// - Mode Delegasi (autoApplyToTarget = false): digunakan oleh controller seperti PlayerDiveAnimator
    ///   yang membaca CurrentScaleMultiplier untuk digabung dengan flip/bobbing/rotasi sendiri.
    /// </summary>
    public class CharacterSquashStretch : MonoBehaviour
    {
        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Target Visual")]
        [Tooltip("Transform visual yang akan diubah skalanya (sebaiknya child VisualRoot, bukan root Collider)")]
        [SerializeField] private Transform targetVisual;

        [Tooltip("Jika true, komponen ini otomatis menerapkan skala & offset kaki ke targetVisual setiap LateUpdate")]
        [SerializeField] private bool autoApplyToTarget = true;

        [Header("Fisika Pegas (Damped Harmonic Spring)")]
        [Tooltip("Frekuensi pegas (Hz). Nilai 3.0–4.0 terasa snappy dengan 1–2 pantulan elastis")]
        [SerializeField, Range(1f, 8f)] private float springFrequency = 3.4f;

        [Tooltip("Rasio redaman (0.35–0.5 = pantulan elastis ringan, 1.0 = tanpa pantulan)")]
        [SerializeField, Range(0.15f, 1.2f)] private float dampingRatio = 0.42f;

        [Tooltip("Menjaga luas/volume sprite (scaleY = 1 / scaleX) agar karakter terasa berisi")]
        [SerializeField] private bool preserveVolume = true;

        [Tooltip("Gunakan unscaledDeltaTime untuk pegas agar reaksi impuls tetap snappy saat slow-motion")]
        [SerializeField] private bool useUnscaledTimeForSpring = true;

        [Tooltip("Batas deformasi maksimal agar pixel art tetap rapi dan tidak ekstrem")]
        [SerializeField, Range(0.05f, 0.45f)] private float maxDeform = 0.30f;

        [Header("Continuous Pulse (Denyut Halus)")]
        [Tooltip("Aktifkan denyut halus otomatis saat idle/gerak")]
        [SerializeField] private bool enableContinuousPulse = true;

        [Tooltip("Amplitudo denyut awal (0.03–0.06 cocok untuk pixel art 64x64)")]
        [SerializeField, Range(0f, 0.15f)] private float pulseAmplitude = 0.035f;

        [Tooltip("Frekuensi denyut awal (Hz)")]
        [SerializeField, Range(0.2f, 10f)] private float pulseFrequency = 1.15f;

        [Tooltip("Kecepatan transisi halus saat amplitudo/frekuensi pulse berubah antar state")]
        [SerializeField] private float pulseBlendSpeed = 8f;

        [Header("Kompensasi Pijakan Kaki (Untuk Karakter Darat/Hub)")]
        [Tooltip("Jika true, geser posisi Y visual agar telapak kaki tetap menapak tanah saat memipih/memanjang")]
        [SerializeField] private bool anchorFeetToGround = false;

        [Tooltip("Tinggi setengah sprite (world unit). Jika 0, otomatis dihitung dari SpriteRenderer di targetVisual")]
        [SerializeField] private float groundedHalfHeight = 0f;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private float springPos;
        private float springVel;
        private float currentPulseAmp;
        private float currentPulseFreq;
        private float targetPulseAmp;
        private float targetPulseFreq;
        private float pulsePhase;

        private Vector3 baseLocalScale = Vector3.one;
        private Vector3 baseLocalPosition = Vector3.zero;
        private bool baseCaptured;
        private float resolvedHalfHeight;

        // Properti Publik
        public Vector2 CurrentScaleMultiplier { get; private set; } = Vector2.one;
        public float CurrentDeform { get; private set; }
        public bool AutoApplyToTarget
        {
            get => autoApplyToTarget;
            set => autoApplyToTarget = value;
        }
        public Transform TargetVisual
        {
            get => targetVisual;
            set
            {
                targetVisual = value;
                CaptureBaseTransform();
            }
        }

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            if (targetVisual == null)
            {
                Transform found = transform.Find("VisualRoot");
                targetVisual = found != null ? found : transform;
            }

            CaptureBaseTransform();

            currentPulseAmp = pulseAmplitude;
            targetPulseAmp = pulseAmplitude;
            currentPulseFreq = pulseFrequency;
            targetPulseFreq = pulseFrequency;
        }

        private void Update()
        {
            StepSimulation();
        }

        private void LateUpdate()
        {
            if (autoApplyToTarget)
            {
                ApplyToTargetVisual();
            }
        }

        // ─────────────────────── PUBLIC API ────────────────────────────
        /// <summary>
        /// Mengatur ritme Continuous Pulse secara halus (misal Idle breath, Swim kick, Sprint, Hub walk).
        /// </summary>
        public void SetPulse(float amplitude, float frequencyHz)
        {
            targetPulseAmp = Mathf.Max(0f, amplitude);
            targetPulseFreq = Mathf.Max(0.1f, frequencyHz);
        }

        /// <summary>
        /// Memicu peregangan horizontal (+X, -Y) — cocok untuk start gerak, sprint burst, atau mendarat/berhenti.
        /// </summary>
        public void TriggerHorizontalStretch(float amount, float velocityKick = 1.6f)
        {
            float clamped = Mathf.Abs(amount);
            springPos = Mathf.Clamp(springPos + clamped, -maxDeform, maxDeform);
            springVel += clamped * velocityKick;
        }

        /// <summary>
        /// Memicu penyempitan horizontal / peregangan vertikal (-X, +Y) — cocok untuk recoil tembak, balik arah, atau catch pop.
        /// </summary>
        public void TriggerHorizontalSquash(float amount, float velocityKick = 1.6f)
        {
            float clamped = Mathf.Abs(amount);
            springPos = Mathf.Clamp(springPos - clamped, -maxDeform, maxDeform);
            springVel -= clamped * velocityKick;
        }

        /// <summary>
        /// Alias intuitif: gepeng vertikal (+X melebar, -Y memendek) — cocok untuk berhenti di darat / antisipasi.
        /// </summary>
        public void TriggerVerticalSquash(float amount, float velocityKick = 1.6f)
        {
            TriggerHorizontalStretch(amount, velocityKick);
        }

        /// <summary>
        /// Alias intuitif: melar vertikal (-X menyempit, +Y memanjang) — cocok untuk lompat / pop senang.
        /// </summary>
        public void TriggerVerticalStretch(float amount, float velocityKick = 1.6f)
        {
            TriggerHorizontalSquash(amount, velocityKick);
        }

        /// <summary>
        /// Memicu dorongan murni ke kecepatan pegas tanpa loncatan posisi instan (terasa sangat organik).
        /// Nilai positif = dorong ke stretch X; nilai negatif = dorong ke squash X / stretch Y.
        /// </summary>
        public void AddSpringImpulse(float deformVelocity)
        {
            springVel += deformVelocity;
        }

        /// <summary>
        /// Mengembalikan pegas ke netral seketika (misal saat respawn/reset).
        /// </summary>
        public void ResetImmediate()
        {
            springPos = 0f;
            springVel = 0f;
            CurrentDeform = 0f;
            CurrentScaleMultiplier = Vector2.one;
            if (autoApplyToTarget)
            {
                ApplyToTargetVisual();
            }
        }

        /// <summary>
        /// Menghitung offset posisi Y untuk menjaga kaki menapak tanah berdasarkan skala Y saat ini.
        /// </summary>
        public float GetGroundedOffsetY()
        {
            if (!anchorFeetToGround || resolvedHalfHeight <= 0.0001f) return 0f;
            return (CurrentScaleMultiplier.y - 1f) * resolvedHalfHeight;
        }

        // ─────────────────────── SIMULATION ────────────────────────────
        private void StepSimulation()
        {
            // 1. Damped Harmonic Spring (2 sub-step agar stabil di semua framerate)
            float springDt = Mathf.Min(useUnscaledTimeForSpring ? Time.unscaledDeltaTime : Time.deltaTime, 0.033f);
            float omega = springFrequency * Mathf.PI * 2f;
            float subDt = springDt * 0.5f;

            for (int i = 0; i < 2; i++)
            {
                float accel = -(omega * omega * springPos) - (2f * dampingRatio * omega * springVel);
                springVel += accel * subDt;
                springPos += springVel * subDt;
            }

            // Redam micro-oscillation saat nyaris diam
            if (Mathf.Abs(springPos) < 0.0004f && Mathf.Abs(springVel) < 0.001f)
            {
                springPos = 0f;
                springVel = 0f;
            }

            // 2. Continuous Pulse (ikut Time.deltaTime agar napas melambat sinematik saat slow-mo Aim)
            float pulseOffset = 0f;
            if (enableContinuousPulse)
            {
                float blendT = 1f - Mathf.Exp(-pulseBlendSpeed * Time.unscaledDeltaTime);
                currentPulseAmp = Mathf.Lerp(currentPulseAmp, targetPulseAmp, blendT);
                currentPulseFreq = Mathf.Lerp(currentPulseFreq, targetPulseFreq, blendT);

                pulsePhase += Time.deltaTime * currentPulseFreq * Mathf.PI * 2f;
                if (pulsePhase > Mathf.PI * 200f) pulsePhase -= Mathf.PI * 200f;

                pulseOffset = Mathf.Sin(pulsePhase) * currentPulseAmp;
            }

            // 3. Gabungkan deformasi + hitung skala Volume-Preserving
            CurrentDeform = Mathf.Clamp(springPos + pulseOffset, -maxDeform, maxDeform);

            float scaleX = Mathf.Max(0.55f, 1f + CurrentDeform);
            float scaleY = preserveVolume
                ? (1f / scaleX)
                : Mathf.Max(0.55f, 1f - CurrentDeform);

            CurrentScaleMultiplier = new Vector2(scaleX, scaleY);
        }

        private void ApplyToTargetVisual()
        {
            if (targetVisual == null) return;
            if (!baseCaptured) CaptureBaseTransform();

            // Pertahankan tanda flip X yang mungkin diubah script lain jika targetVisual == transform
            float signX = targetVisual.localScale.x < 0f ? -1f : 1f;
            targetVisual.localScale = new Vector3(
                signX * Mathf.Abs(baseLocalScale.x) * CurrentScaleMultiplier.x,
                Mathf.Abs(baseLocalScale.y) * CurrentScaleMultiplier.y,
                baseLocalScale.z
            );

            if (anchorFeetToGround)
            {
                Vector3 pos = baseLocalPosition;
                pos.y += GetGroundedOffsetY();
                targetVisual.localPosition = pos;
            }
        }

        private void CaptureBaseTransform()
        {
            if (targetVisual == null) return;

            baseLocalScale = new Vector3(
                Mathf.Abs(targetVisual.localScale.x) > 0.001f ? Mathf.Abs(targetVisual.localScale.x) : 1f,
                Mathf.Abs(targetVisual.localScale.y) > 0.001f ? Mathf.Abs(targetVisual.localScale.y) : 1f,
                Mathf.Abs(targetVisual.localScale.z) > 0.001f ? Mathf.Abs(targetVisual.localScale.z) : 1f
            );
            baseLocalPosition = targetVisual.localPosition;
            baseCaptured = true;

            if (groundedHalfHeight > 0.001f)
            {
                resolvedHalfHeight = groundedHalfHeight;
            }
            else
            {
                SpriteRenderer sr = targetVisual.GetComponent<SpriteRenderer>();
                if (sr != null && sr.sprite != null)
                {
                    // Pakai tight sprite bounds * base scale agar pas dengan ujung kaki
                    resolvedHalfHeight = sr.sprite.bounds.extents.y * baseLocalScale.y * 0.85f;
                }
                else
                {
                    resolvedHalfHeight = 0.75f;
                }
            }
        }
    }
}
