using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Mengontrol pergerakan horizontal karakter di area Hub (OutsideShop).
    /// Karakter hanya bergerak ke kiri dan ke kanan menggunakan Rigidbody2D.
    /// Dilengkapi batas gerak (boundaries), auto-flip arah hadap, dan variabel Speed untuk Animator.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class PlayerHubMovement : MonoBehaviour
    {
        [Header("Pergerakan")]
        [Tooltip("Kecepatan jalan karakter (A/D atau tombol panah)")]
        [SerializeField] private float moveSpeed = 4f;

        [Header("Batas Wilayah (Boundary X)")]
        [Tooltip("Koordinat X paling kiri yang bisa dilewati player")]
        [SerializeField] private float minX = -8f;

        [Tooltip("Koordinat X paling kanan yang bisa dilewati player")]
        [SerializeField] private float maxX = 8f;

        [Header("Animasi (Opsional)")]
        [Tooltip("Animator karakter. Jika kosong, script tetap berjalan tanpa error.")]
        [SerializeField] private Animator animator;

        [Tooltip("Nama parameter float di Animator untuk kecepatan gerak.")]
        [SerializeField] private string speedParameterName = "Speed";

        [Header("Pulse & Squash-Stretch (Opsional)")]
        [Tooltip("Komponen CharacterSquashStretch untuk denyut napas & elastisitas jalan di Hub.")]
        [SerializeField] private CharacterSquashStretch squashStretch;
        [SerializeField] private float idleBreathAmplitude = 0.012f;
        [SerializeField] private float idleBreathFrequency = 1.15f;
        [SerializeField] private float walkPulseAmplitude = 0.02f;
        [SerializeField] private float walkPulseFrequency = 4.2f;
        [SerializeField] private float startWalkStretch = 0.07f;
        [SerializeField] private float stopWalkSquash = 0.07f;
        [SerializeField] private float turnAroundSquash = 0.08f;

        // Referensi internal
        private Rigidbody2D rb;
        private float horizontalInput;
        private float rawInput;
        private float initialScaleX;
        private bool wasMoving;
        private bool facingRight = true;

        // Properti publik untuk dibaca script lain atau Animator
        public float MoveSpeed => moveSpeed;
        public float HorizontalInput => horizontalInput;
        public float CurrentSpeed => Mathf.Abs(horizontalInput * moveSpeed);
        public bool IsMoving => Mathf.Abs(horizontalInput) > 0.01f;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();

            // Setup otomatis Rigidbody2D sesuai aturan teknis
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            // Simpan ukuran asli skala X agar saat flip tidak merusak perbandingan ukuran
            initialScaleX = Mathf.Abs(transform.localScale.x);
            if (initialScaleX < 0.0001f) initialScaleX = 1f;

            if (animator == null)
            {
                animator = GetComponent<Animator>();
                if (animator == null) animator = GetComponentInChildren<Animator>();
            }

            if (squashStretch == null)
            {
                squashStretch = GetComponent<CharacterSquashStretch>();
            }

            facingRight = transform.localScale.x >= 0f;
            if (squashStretch != null)
            {
                squashStretch.SetPulse(idleBreathAmplitude, idleBreathFrequency);
            }
        }

        private void Update()
        {
            ReadInput();
            HandleFacingDirection();
            UpdateSquashStretch();
            UpdateAnimator();
        }

        private void FixedUpdate()
        {
            ApplyMovement();
        }

        /// <summary>
        /// Membaca input horizontal (A/D dan panah kiri/kanan).
        /// Mendukung New Input System maupun Legacy Input Manager secara otomatis.
        /// </summary>
        private void ReadInput()
        {
            float input = 0f;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                var kb = Keyboard.current;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input += 1f;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            input = Input.GetAxisRaw("Horizontal");
#endif

            // Input mentah tetap dipakai untuk arah hadap; input gerak dinolkan saat mentok batas
            // supaya Acep tidak "jalan di tempat" menembus dinding tak terlihat (animasi/rambut kembali idle).
            rawInput = input;
            float x = rb != null ? rb.position.x : transform.position.x;
            bool blocked = (input < 0f && x <= minX + 0.001f) || (input > 0f && x >= maxX - 0.001f);
            horizontalInput = blocked ? 0f : input;
        }

        /// <summary>
        /// Menggerakkan karakter memakai Rigidbody2D dan membatasi posisi agar tidak keluar batas X.
        /// </summary>
        private void ApplyMovement()
        {
            float targetVelocityX = horizontalInput * moveSpeed;

            // Jika player sudah di batas dan masih berusaha menembus batas, hentikan kecepatannya
            if (rb.position.x <= minX && targetVelocityX < 0f)
            {
                targetVelocityX = 0f;
            }
            else if (rb.position.x >= maxX && targetVelocityX > 0f)
            {
                targetVelocityX = 0f;
            }

            // Terapkan kecepatan ke Rigidbody2D (Linear Velocity untuk Unity 6, velocity untuk versi lama)
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = new Vector2(targetVelocityX, 0f);
#else
            rb.velocity = new Vector2(targetVelocityX, 0f);
#endif

            // Pastikan posisi player tetap terkunci di antara batas minX dan maxX
            float clampedX = Mathf.Clamp(rb.position.x, minX, maxX);
            if (Mathf.Abs(rb.position.x - clampedX) > 0.001f)
            {
                rb.position = new Vector2(clampedX, rb.position.y);
            }
        }

        /// <summary>
        /// Mengubah hadap karakter dengan membalik scale X (menghadap kiri/kanan).
        /// </summary>
        private void HandleFacingDirection()
        {
            bool prevFacingRight = facingRight;

            if (rawInput > 0.01f)
            {
                // Menghadap kanan (nilai X positif)
                facingRight = true;
                transform.localScale = new Vector3(initialScaleX, transform.localScale.y, transform.localScale.z);
            }
            else if (rawInput < -0.01f)
            {
                // Menghadap kiri (nilai X negatif)
                facingRight = false;
                transform.localScale = new Vector3(-initialScaleX, transform.localScale.y, transform.localScale.z);
            }

            if (facingRight != prevFacingRight && squashStretch != null)
            {
                squashStretch.TriggerHorizontalSquash(turnAroundSquash);
            }
        }

        /// <summary>
        /// Mengatur ritme Pulse dan impuls Squash & Stretch saat mulai/berhenti berjalan di Hub.
        /// </summary>
        private void UpdateSquashStretch()
        {
            if (squashStretch == null) return;

            bool movingNow = IsMoving;
            if (movingNow && !wasMoving)
            {
                squashStretch.TriggerHorizontalStretch(startWalkStretch);
            }
            else if (!movingNow && wasMoving)
            {
                squashStretch.TriggerVerticalSquash(stopWalkSquash);
            }

            if (movingNow)
            {
                squashStretch.SetPulse(walkPulseAmplitude, walkPulseFrequency);
            }
            else
            {
                squashStretch.SetPulse(idleBreathAmplitude, idleBreathFrequency);
            }

            wasMoving = movingNow;
        }

        /// <summary>
        /// Meneruskan nilai kecepatan ke Animator jika komponen terpasang.
        /// </summary>
        private void UpdateAnimator()
        {
            if (animator != null && !string.IsNullOrEmpty(speedParameterName))
            {
                animator.SetFloat(speedParameterName, Mathf.Abs(horizontalInput));
            }
        }

        /// <summary>
        /// Menggambar garis panduan batas gerak di Scene View Unity agar mudah dilihat.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Vector3 pos = transform.position;

            // Garis batas kiri
            Gizmos.DrawLine(new Vector3(minX, pos.y - 2f, 0f), new Vector3(minX, pos.y + 2f, 0f));
            // Garis batas kanan
            Gizmos.DrawLine(new Vector3(maxX, pos.y - 2f, 0f), new Vector3(maxX, pos.y + 2f, 0f));
        }
    }
}
