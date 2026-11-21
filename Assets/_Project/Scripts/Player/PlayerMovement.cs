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

        // Komponen & Variabel Internal
        private Rigidbody2D rb;
        private Vector2 moveInput;
        private bool isSprinting;
        private float currentSpeed;

        // Properti publik (bisa diakses oleh script animasi atau UI)
        public Vector2 MoveInput => moveInput;
        public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
        public bool IsSprinting => isSprinting;
        public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();

            // Setup otomatis Rigidbody2D untuk top-down 2D
            rb.gravityScale = 0f;                                            // Tanpa gravitasi (top-down)
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;          // Mencegah karakter berputar saat tabrakan
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;        // Pergerakan visual halus (anti-jitter)
        }

        private void Update()
        {
            ReadInput();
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
    }
}
