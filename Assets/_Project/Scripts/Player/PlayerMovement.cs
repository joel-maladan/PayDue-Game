using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Script pergerakan karakter 2D (Top-Down / 8 arah).
    /// Mengontrol gerak atas, bawah, kiri, kanan, serta serong (diagonal).
    /// Menggunakan tombol WASD untuk bergerak dan Shift untuk menambah kecepatan (sprint).
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerMovement : MonoBehaviour
    {
        [Header("Movement Speeds")]
        [Tooltip("Kecepatan jalan normal (WASD)")]
        [SerializeField] private float walkSpeed = 5f;

        [Tooltip("Kecepatan lari ketika tombol Shift ditekan")]
        [SerializeField] private float sprintSpeed = 8.5f;

        [Header("Smoothness / Akselerasi")]
        [Tooltip("Aktifkan untuk transisi akselerasi halus. Nonaktifkan jika ingin gerak instan (snappy).")]
        [SerializeField] private bool useSmoothMovement = true;

        [Tooltip("Seberapa cepat karakter mencapai kecepatan maksimal")]
        [SerializeField] private float acceleration = 50f;

        [Tooltip("Seberapa cepat karakter berhenti saat tombol dilepas")]
        [SerializeField] private float deceleration = 60f;

        [Header("Lock")]
        [Tooltip("Kunci gerak player selama gauge meter (minigame tangkap ikan) berjalan")]
        [SerializeField] private bool lockDuringGauge = true;

        [Header("Bubble Particles (Gelembung Renang)")]
        [Tooltip("Particle System gelembung saat sprint. Jika kosong, otomatis dibuat sebagai child.")]
        [SerializeField] private ParticleSystem sprintBubbleParticles;

        // Komponen & Variabel Internal
        private Rigidbody2D rb;
        private Vector2 moveInput;
        private bool isSprinting;
        private float currentSpeed;
        private bool externalBubbleControl;
        private Vector2 knockbackVelocity;
        private float knockbackTimer;
        private float knockbackTotalDuration;

        // Properti publik (bisa diakses oleh script animasi atau UI)
        public Vector2 MoveInput => moveInput;
        public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
        public bool IsSprinting => isSprinting;
        public bool IsKnockedBack => knockbackTimer > 0f;
        public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;

        /// <summary>
        /// Memberikan dorongan knockback singkat (misalnya saat terkena rintangan atau serangan boss).
        /// </summary>
        public void ApplyKnockback(Vector2 impulseVelocity, float duration = 0.22f)
        {
            if (impulseVelocity.sqrMagnitude < 0.0001f || duration <= 0f) return;

            bool duringGauge = lockDuringGauge && FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive;
            float scale = duringGauge ? 0.35f : 1f;

            knockbackVelocity = impulseVelocity * scale;
            knockbackTotalDuration = duration;
            knockbackTimer = duration;
        }

        /// <summary>
        /// Menghentikan knockback aktif (misalnya saat respawn).
        /// </summary>
        public void ClearKnockback()
        {
            knockbackVelocity = Vector2.zero;
            knockbackTimer = 0f;
            knockbackTotalDuration = 0f;
        }

        /// <summary>
        /// Dipanggil oleh PlayerDiveAnimator jika kontrol partikel gelembung diambil alih secara penuh.
        /// </summary>
        public void SetExternalBubbleControl(bool controlledExternally)
        {
            externalBubbleControl = controlledExternally;
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();

            // Setup otomatis Rigidbody2D untuk top-down 2D
            rb.gravityScale = 0f;                                            // Tanpa gravitasi (top-down)
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;          // Mencegah karakter berputar saat tabrakan
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;        // Pergerakan visual halus (anti-jitter)

            SetupBubbleParticlesIfMissing();
        }

        private void Update()
        {
            ReadInput();
            UpdateBubbleParticles();
        }

        private void FixedUpdate()
        {
            ApplyMovement();
        }

        /// <summary>
        /// Membaca input dari keyboard (WASD & Shift) menggunakan New Input System.
        /// </summary>
        private void ReadInput()
        {
            Vector2 input = Vector2.zero;
            bool shiftPressed = false;

            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;

                // Gerak Vertikal (W = Atas, S = Bawah)
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1f;

                // Gerak Horizontal (A = Kiri, D = Kanan)
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;

                // Tombol Shift untuk Sprint
                shiftPressed = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
            }

            // Dukungan Gamepad (opsional jika dicolokkan)
            if (Gamepad.current != null)
            {
                Vector2 stick = Gamepad.current.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f)
                {
                    input = stick;
                }
                if (Gamepad.current.leftShoulder.isPressed || Gamepad.current.leftTrigger.isPressed)
                {
                    shiftPressed = true;
                }
            }

            // Kunci gerak saat gauge meter berjalan
            if (lockDuringGauge && FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive)
            {
                input = Vector2.zero;
                shiftPressed = false;
            }

            // Kunci gerak selama DialogBox tampil
            if (DialogBox.IsAnyOpen)
            {
                input = Vector2.zero;
                shiftPressed = false;
            }

            // Normalisasi vektor agar gerak serong/diagonal tidak lebih cepat dari gerak lurus
            moveInput = input.sqrMagnitude > 1f ? input.normalized : input;

            // Status sprint hanya aktif saat ada pergerakan
            isSprinting = shiftPressed && IsMoving;
        }

        /// <summary>
        /// Menerapkan kecepatan ke Rigidbody2D pada siklus fisika.
        /// </summary>
        private void ApplyMovement()
        {
            if (knockbackTimer > 0f)
            {
                knockbackTimer = Mathf.Max(0f, knockbackTimer - Time.fixedDeltaTime);
                float ratio = knockbackTotalDuration > 0.0001f ? (knockbackTimer / knockbackTotalDuration) : 0f;
                Vector2 activeKnockback = knockbackVelocity * ratio;
                Vector2 controlVelocity = moveInput * (walkSpeed * 0.35f);
                rb.linearVelocity = activeKnockback + controlVelocity;
                return;
            }

            float targetSpeed = (isSprinting ? sprintSpeed : walkSpeed) * moveInput.magnitude;

            if (useSmoothMovement)
            {
                float accelRate = IsMoving ? acceleration : deceleration;
                currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, accelRate * Time.fixedDeltaTime);
                rb.linearVelocity = moveInput * currentSpeed;
            }
            else
            {
                rb.linearVelocity = moveInput * (isSprinting ? sprintSpeed : walkSpeed);
            }
        }

        // ─────────────────────── BUBBLE PARTICLES ──────────────────────
        private void SetupBubbleParticlesIfMissing()
        {
            if (sprintBubbleParticles != null) return;

            sprintBubbleParticles = GetComponentInChildren<ParticleSystem>();
            if (sprintBubbleParticles != null) return;

            // Buat child GameObject baru untuk Bubble Trail
            GameObject bubbleObj = new GameObject("BubbleTrail");
            bubbleObj.transform.SetParent(transform, false);
            bubbleObj.transform.localPosition = new Vector3(0f, -0.3f, 0f);

            sprintBubbleParticles = bubbleObj.AddComponent<ParticleSystem>();

            var main = sprintBubbleParticles.main;
            main.playOnAwake = true;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.0f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = new Color(0.75f, 0.95f, 1f, 0.8f);
            main.gravityModifier = -0.05f; // sedikit melayang naik (gelembung air)

            var emission = sprintBubbleParticles.emission;
            emission.enabled = false;
            emission.rateOverTime = 25f;

            var shape = sprintBubbleParticles.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.15f;

            var colorOverLifetime = sprintBubbleParticles.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0.0f), new GradientColorKey(new Color(0.6f, 0.9f, 1f), 1.0f) },
                new GradientAlphaKey[] { new GradientAlphaKey(0.85f, 0.0f), new GradientAlphaKey(0.0f, 1.0f) }
            );
            colorOverLifetime.color = grad;

            var renderer = bubbleObj.GetComponent<ParticleSystemRenderer>();
            renderer.sortingOrder = 4;
            renderer.material = new Material(Shader.Find("Sprites/Default"));

            sprintBubbleParticles.Play();
        }

        private void UpdateBubbleParticles()
        {
            if (externalBubbleControl || sprintBubbleParticles == null) return;

            var emission = sprintBubbleParticles.emission;

            if (isSprinting && IsMoving)
            {
                if (!emission.enabled)
                {
                    emission.enabled = true;
                }

                // Posisi emisi selalu di belakang arah gerak
                Vector3 behindOffset = (Vector3)(-moveInput.normalized * 0.4f);
                sprintBubbleParticles.transform.localPosition = behindOffset;
            }
            else
            {
                if (emission.enabled)
                {
                    emission.enabled = false;
                }
            }
        }
    }
}
