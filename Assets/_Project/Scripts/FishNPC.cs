using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PayDue
{
    /// <summary>
    /// Script NPC Ikan:
    /// 1. Berenang acak (random patrol) di dalam radius tertentu.
    /// 2. Menghadap arah gerak (flip sprite atau rotasi Z).
    /// 3. Ketika terkena Harpoon:
    ///    - Default: Ikan menempel di ujung harpoon dan ikut ditarik ke posisi Player!
    ///    - Atau opsi: Langsung berpindah posisi ke Player / target tertentu.
    /// </summary>
    public class FishNPC : MonoBehaviour
    {
        public enum VisualFacingMode
        {
            FlipSpriteX,      // Membalik SpriteRenderer (flipX) kiri/kanan
            RotateToHeading,  // Memutar rotasi Z menghadap arah renang (top-down 360°)
            None              // Tidak mengubah visual
        }

        public enum CaughtAction
        {
            PullWithHarpoonToPlayer,  // Menempel pada harpoon dan ikut ditarik ke posisi Player
            TeleportToPlayer,         // Langsung teleport ke posisi Player seketika
            MoveToCustomDestination   // Pindah ke target khusus yang diatur di Inspector (misal: perahu/keranjang)
        }

        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Area & Pergerakan Renang")]
        [Tooltip("Pusat area renang. Jika kosong, otomatis menggunakan posisi awal ikan saat game mulai.")]
        [SerializeField] private Transform roamCenter;

        [Tooltip("Jarak maksimal ikan berenang dari titik pusat")]
        [SerializeField] private float roamRadius = 6f;

        [Tooltip("Kecepatan berenang ikan")]
        [SerializeField] private float swimSpeed = 2f;

        [Tooltip("Waktu diam minimal (istirahat/mengambang) sebelum ganti arah")]
        [SerializeField] private float minIdleTime = 1f;

        [Tooltip("Waktu diam maksimal sebelum ganti arah")]
        [SerializeField] private float maxIdleTime = 3f;

        [Tooltip("Batas waktu maksimal berenang ke satu target (mencegah nyangkut jika menabrak dinding)")]
        [SerializeField] private float maxSwimDuration = 5f;

        [Header("Visual & Animasi")]
        [Tooltip("Mode penyesuaian visual saat menghadap arah gerak")]
        [SerializeField] private VisualFacingMode facingMode = VisualFacingMode.FlipSpriteX;

        [Tooltip("Centang jika gambar sprite ikan secara default menghadap ke arah kiri")]
        [SerializeField] private bool defaultFacingLeft = false;

        [Tooltip("Efek goyang/liuk lembut (wobble) agar ikan terlihat hidup saat berenang")]
        [SerializeField] private bool enableSwimWobble = true;

        [Tooltip("Frekuensi goyangan ikan saat berenang")]
        [SerializeField] private float wobbleFrequency = 6f;

        [Tooltip("Kekuatan goyangan ikan")]
        [SerializeField] private float wobbleMagnitude = 0.08f;

        [Header("Mekanik Tertangkap Harpoon")]
        [Tooltip("Cara ikan berpindah posisi saat terkena harpoon:\n" +
                 "- PullWithHarpoonToPlayer: Nempel di harpoon dan ikut ditarik ke Player.\n" +
                 "- TeleportToPlayer: Langsung pindah ke posisi Player.\n" +
                 "- MoveToCustomDestination: Pindah ke target di field CaughtDestination.")]
        [SerializeField] private CaughtAction caughtAction = CaughtAction.PullWithHarpoonToPlayer;

        [Tooltip("Target tujuan khusus jika menggunakan mode MoveToCustomDestination (misal: Perahu, Keranjang, Ember)")]
        [SerializeField] private Transform caughtDestination;

        [Tooltip("Offset posisi saat berada di Player (misal: sedikit di bawah/samping player)")]
        [SerializeField] private Vector2 caughtPlayerOffset = new Vector2(0f, 0f);

        [Tooltip("Apakah ikan tetap berada di posisi tangkap (true) atau respawn kembali berenang setelah beberapa detik (false)")]
        [SerializeField] private bool stayCaught = true;

        [Tooltip("Jeda waktu respawn jika stayCaught = false")]
        [SerializeField] private float respawnDelay = 3f;

        [Header("Events (Opsional)")]
        public UnityEvent onCaught;
        public UnityEvent onReleased;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private SpriteRenderer spriteRenderer;
        private Rigidbody2D rb;
        private Collider2D col;

        private Vector2 originPosition;
        private Vector2 currentTargetPoint;
        private bool isIdle = false;
        private bool isCaught = false;
        private float stateTimer = 0f;
        private float swimTimer = 0f;
        private float wobbleTimer = 0f;

        // Referensi saat tertangkap
        private Transform harpoonTransform;
        private Transform playerTransform;

        // Properti publik
        public bool IsCaught => isCaught;
        public bool IsIdle => isIdle;

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
            rb = GetComponent<Rigidbody2D>();
            col = GetComponent<Collider2D>();

            if (rb != null)
            {
                rb.gravityScale = 0f;
                rb.constraints = RigidbodyConstraints2D.FreezeRotation;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            }

            originPosition = roamCenter != null ? (Vector2)roamCenter.position : (Vector2)transform.position;
        }

        private void Start()
        {
            PickNewRandomDestination();
        }

        private void Update()
        {
            if (isCaught)
            {
                HandleCaughtUpdate();
                return;
            }

            HandleSwimmingUpdate();
        }

        // ─────────────────────── SWIMMING LOGIC ────────────────────────
        private void HandleSwimmingUpdate()
        {
            Vector2 currentPos = transform.position;

            if (isIdle)
            {
                stateTimer -= Time.deltaTime;
                if (stateTimer <= 0f)
                {
                    PickNewRandomDestination();
                }
                return;
            }

            Vector2 direction = (currentTargetPoint - currentPos);
            float distance = direction.magnitude;

            swimTimer += Time.deltaTime;
            if (distance < 0.2f || swimTimer >= maxSwimDuration)
            {
                StartIdle();
                return;
            }

            Vector2 moveDir = direction.normalized;

            Vector2 wobbleOffset = Vector2.zero;
            if (enableSwimWobble)
            {
                wobbleTimer += Time.deltaTime * wobbleFrequency;
                Vector2 perpendicular = new Vector2(-moveDir.y, moveDir.x);
                wobbleOffset = perpendicular * (Mathf.Sin(wobbleTimer) * wobbleMagnitude);
            }

            Vector2 targetVelocity = (moveDir * swimSpeed) + wobbleOffset;

            if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
            {
                rb.linearVelocity = targetVelocity;
            }
            else
            {
                transform.position = (Vector2)transform.position + (targetVelocity * Time.deltaTime);
            }

            UpdateFacing(moveDir);
        }

        private void PickNewRandomDestination()
        {
            isIdle = false;
            swimTimer = 0f;

            Vector2 center = roamCenter != null ? (Vector2)roamCenter.position : originPosition;
            Vector2 randomOffset = Random.insideUnitCircle * roamRadius;
            currentTargetPoint = center + randomOffset;
        }

        private void StartIdle()
        {
            isIdle = true;
            stateTimer = Random.Range(minIdleTime, maxIdleTime);

            if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
            {
                rb.linearVelocity = Vector2.zero;
            }
        }

        // ─────────────────────── VISUAL FACING ─────────────────────────
        private void UpdateFacing(Vector2 direction)
        {
            if (direction.sqrMagnitude < 0.001f) return;

            switch (facingMode)
            {
                case VisualFacingMode.FlipSpriteX:
                    if (spriteRenderer != null)
                    {
                        bool isMovingLeft = direction.x < 0f;
                        spriteRenderer.flipX = defaultFacingLeft ? !isMovingLeft : isMovingLeft;
                    }
                    break;

                case VisualFacingMode.RotateToHeading:
                    float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                    transform.rotation = Quaternion.Euler(0f, 0f, angle);
                    break;

                case VisualFacingMode.None:
                    break;
            }
        }

        // ─────────────────────── CAUGHT MECHANIC ───────────────────────
        /// <summary>
        /// Terpanggil saat terkena Harpoon.
        /// </summary>
        public void Catch(HarpoonProjectile harpoon = null)
        {
            if (isCaught) return;

            isCaught = true;

            // Nonaktifkan fisika & collider agar tidak bertabrakan saat ditarik
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.bodyType = RigidbodyType2D.Kinematic;
            }
            if (col != null)
            {
                col.enabled = false;
            }

            // Cari referensi Harpoon dan Player
            if (harpoon != null)
            {
                harpoonTransform = harpoon.transform;
                playerTransform = harpoon.OwnerTransform;
            }

            if (playerTransform == null)
            {
                // Fallback cari Player di scene jika belum terisi
                PlayerMovement playerComp = FindAnyObjectByType<PlayerMovement>();
                if (playerComp != null)
                {
                    playerTransform = playerComp.transform;
                }
                else
                {
                    GameObject playerObj = GameObject.FindWithTag("Player");
                    if (playerObj != null) playerTransform = playerObj.transform;
                }
            }

            // Eksekusi perpindahan posisi sesuai aksi yang dipilih
            ExecuteCaughtPlacement();

            onCaught?.Invoke();
            Debug.Log($"[FishNPC] {gameObject.name} terkena Harpoon! Aksi: {caughtAction}.");
        }

        private void ExecuteCaughtPlacement()
        {
            switch (caughtAction)
            {
                case CaughtAction.TeleportToPlayer:
                    Vector2 targetPos = GetPlayerTargetPosition();
                    transform.position = targetPos;
                    CheckRespawn();
                    break;

                case CaughtAction.MoveToCustomDestination:
                    if (caughtDestination != null)
                    {
                        transform.position = caughtDestination.position;
                    }
                    else
                    {
                        transform.position = GetPlayerTargetPosition();
                    }
                    CheckRespawn();
                    break;

                case CaughtAction.PullWithHarpoonToPlayer:
                    // Posisi awal langsung menempel ke ujung harpoon
                    if (harpoonTransform != null)
                    {
                        transform.position = harpoonTransform.position;
                    }
                    else
                    {
                        // Fallback jika tidak ada referensi harpoon
                        transform.position = GetPlayerTargetPosition();
                        CheckRespawn();
                    }
                    break;
            }
        }

        private void HandleCaughtUpdate()
        {
            if (caughtAction != CaughtAction.PullWithHarpoonToPlayer) return;

            // Jika harpoon masih aktif, ikuti gerak harpoon (yang sedang ditarik kembali ke player)
            if (harpoonTransform != null)
            {
                transform.position = harpoonTransform.position;
            }
            else
            {
                // Harpoon sudah selesai ditarik dan hancur -> ikan menetap di posisi player
                Vector2 targetPos = GetPlayerTargetPosition();
                transform.position = targetPos;

                CheckRespawn();
            }
        }

        private Vector2 GetPlayerTargetPosition()
        {
            if (playerTransform != null)
            {
                return (Vector2)playerTransform.position + caughtPlayerOffset;
            }

            // Jika tidak ada player sama sekali, tetap di posisi sekarang
            return transform.position;
        }

        private void CheckRespawn()
        {
            if (!stayCaught)
            {
                StopAllCoroutines();
                StartCoroutine(RespawnRoutine());
            }
        }

        private IEnumerator RespawnRoutine()
        {
            yield return new WaitForSeconds(respawnDelay);
            Respawn();
        }

        /// <summary>
        /// Mengembalikan ikan untuk hidup dan berenang kembali.
        /// </summary>
        public void Respawn()
        {
            isCaught = false;
            harpoonTransform = null;

            if (col != null) col.enabled = true;
            if (rb != null) rb.bodyType = RigidbodyType2D.Dynamic;

            // Munculkan di titik acak baru di area renang
            Vector2 center = roamCenter != null ? (Vector2)roamCenter.position : originPosition;
            transform.position = center + (Random.insideUnitCircle * roamRadius);

            PickNewRandomDestination();
            onReleased?.Invoke();
            Debug.Log($"[FishNPC] {gameObject.name} telah di-respawn dan kembali berenang.");
        }

        // ─────────────────────── COLLISION DETECTION ───────────────────
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (isCaught) return;

            HarpoonProjectile harpoon = other.GetComponent<HarpoonProjectile>() ?? other.GetComponentInParent<HarpoonProjectile>();
            if (harpoon != null)
            {
                Catch(harpoon);
                return;
            }

            if (other.CompareTag("Harpoon") || other.name.ToLower().Contains("harpoon"))
            {
                Catch(null);
            }
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (isCaught) return;

            HarpoonProjectile harpoon = collision.gameObject.GetComponent<HarpoonProjectile>() ?? collision.gameObject.GetComponentInParent<HarpoonProjectile>();
            if (harpoon != null)
            {
                Catch(harpoon);
                return;
            }

            if (collision.gameObject.CompareTag("Harpoon") || collision.gameObject.name.ToLower().Contains("harpoon"))
            {
                Catch(null);
            }
        }

        // ─────────────────────── GIZMOS ────────────────────────────────
        private void OnDrawGizmosSelected()
        {
            Vector2 center = roamCenter != null ? (Vector2)roamCenter.position : 
                             (Application.isPlaying ? originPosition : (Vector2)transform.position);

            Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.4f);
            Gizmos.DrawWireSphere(center, roamRadius);

            if (Application.isPlaying)
            {
                Gizmos.color = isIdle ? Color.yellow : Color.green;
                Gizmos.DrawLine(transform.position, currentTargetPoint);
                Gizmos.DrawSphere(currentTargetPoint, 0.15f);
            }
        }
    }
}
