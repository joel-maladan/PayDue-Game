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
    ///    - Gauge meter (FishingGaugeUI) muncul. Ikan menggantung di ujung harpoon.
    ///    - Sukses: ikan ditarik ke Player (atau teleport / ke tujuan khusus) dan onCaught dipanggil.
    ///    - Gagal : ikan kabur (Escape) dan onCaught TIDAK dipanggil.
    /// </summary>
    public class FishNPC : MonoBehaviour
    {
        public enum VisualFacingMode
        {
            FlipSpriteX,
            RotateToHeading,
            None
        }

        public enum CaughtAction
        {
            PullWithHarpoonToPlayer,
            TeleportToPlayer,
            MoveToCustomDestination
        }

        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Area & Pergerakan Renang")]
        [SerializeField] private Transform roamCenter;
        [SerializeField] private float roamRadius = 6f;
        [SerializeField] private float swimSpeed = 2f;
        [SerializeField] private float minIdleTime = 1f;
        [SerializeField] private float maxIdleTime = 3f;
        [SerializeField] private float maxSwimDuration = 5f;

        [Header("Visual & Animasi")]
        [SerializeField] private VisualFacingMode facingMode = VisualFacingMode.FlipSpriteX;
        [SerializeField] private bool defaultFacingLeft = false;
        [SerializeField] private bool enableSwimWobble = true;
        [SerializeField] private float wobbleFrequency = 6f;
        [SerializeField] private float wobbleMagnitude = 0.08f;

        [Header("Gauge Meter")]
        [Tooltip("Jika true, gauge meter muncul saat ikan terkena harpoon. Jika false, ikan langsung tertangkap.")]
        [SerializeField] private bool useGaugeMinigame = true;

        [Tooltip("Setelah kabur, ikan kebal dari harpoon selama beberapa detik (mencegah tertangkap berulang).")]
        [SerializeField] private float escapeImmunityTime = 1.5f;

        [Header("Perlawanan Saat Terkait (Gauge)")]
        [Tooltip("Pengali kecepatan renang saat ikan melawan/menjauh dari player")]
        [SerializeField] private float struggleSpeedMultiplier = 1.5f;

        [Tooltip("Jarak maksimal ikan dari player (panjang tali). Lewat dari ini ikan hanya berputar.")]
        [SerializeField] private float struggleMaxDistance = 14f;

        [Tooltip("Seberapa besar arah kabur menyimpang kiri-kanan (derajat)")]
        [SerializeField] private float struggleDirectionJitter = 35f;

        [Tooltip("Kecepatan ikan berganti arah saat melawan")]
        [SerializeField] private float struggleJitterFrequency = 3f;

        [Header("Mekanik Tertangkap Harpoon")]
        [SerializeField] private CaughtAction caughtAction = CaughtAction.PullWithHarpoonToPlayer;
        [SerializeField] private Transform caughtDestination;
        [SerializeField] private Vector2 caughtPlayerOffset = new Vector2(0f, 0f);
        [SerializeField] private bool stayCaught = true;
        [SerializeField] private float respawnDelay = 3f;

        [Header("Data Ikan & Inventory")]
        [Tooltip("Aset FishData ikan ini (Rank A, B, atau C) untuk disimpan ke inventory saat tertangkap")]
        [SerializeField] private FishData fishData;
        [Tooltip("Jika true, ikan akan langsung di-hide (masuk tas) setelah sukses ditangkap")]
        [SerializeField] private bool hideOnCaught = false;

        [Header("Events (Opsional)")]
        [Tooltip("Dipanggil HANYA saat ikan berhasil ditangkap (gauge sukses). Hubungkan ke storage di sini.")]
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
        private bool isEscaping = false;
        private bool isStruggling = false;   // sedang dalam minigame gauge
        private float immunityTimer = 0f;
        private float stateTimer = 0f;
        private float swimTimer = 0f;
        private float wobbleTimer = 0f;

        private Transform harpoonTransform;
        private Transform playerTransform;
        private HarpoonProjectile currentHarpoon;

        public bool IsCaught => isCaught;
        public bool IsIdle => isIdle;
        public bool IsStruggling => isStruggling;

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
            if (immunityTimer > 0f) immunityTimer -= Time.deltaTime;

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
            if (isEscaping) return;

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
        /// Terpanggil saat terkena Harpoon. Memulai gauge meter (jika aktif).
        /// </summary>
        public void Catch(HarpoonProjectile harpoon = null)
        {
            if (isCaught) return;
            if (immunityTimer > 0f) return; // baru saja kabur

            isCaught = true;

            if (harpoon != null)
            {
                currentHarpoon = harpoon;
                harpoonTransform = harpoon.transform;
                playerTransform = harpoon.OwnerTransform;
            }

            if (playerTransform == null)
            {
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

            bool useGauge = useGaugeMinigame
                            && FishingGaugeUI.Instance != null
                            && !FishingGaugeUI.Instance.IsActive;

            if (useGauge)
            {
                // Ikan TIDAK dibekukan: tetap berenang menjauh selama gauge,
                // harpoon yang mengikuti ikan. Hasil gauge menentukan nasibnya.
                isStruggling = true;
                isIdle = false;
                wobbleTimer = 0f;

                if (harpoon != null) harpoon.HoldForMinigame();
                FishingGaugeUI.Instance.StartMinigame(this, harpoon, OnGaugeSuccess, OnGaugeFail);
                return;
            }

            // Tanpa gauge: langsung tertangkap
            FreezeForCatch();
            if (harpoonTransform != null) transform.position = harpoonTransform.position;
            FinishCatch();
        }

        /// <summary>
        /// Hentikan fisika & collider ikan agar bisa ditarik tanpa bertabrakan.
        /// </summary>
        private void FreezeForCatch()
        {
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero;
                rb.bodyType = RigidbodyType2D.Kinematic;
            }
            if (col != null)
            {
                col.enabled = false;
            }
        }

        /// <summary>
        /// Ikan melawan: berenang menjauh dari player dengan arah bergoyang.
        /// Tali (jarak maksimal) membatasi sehingga ikan hanya berputar jika sudah mentok.
        /// </summary>
        private void HandleStruggleMovement()
        {
            Vector2 pos = transform.position;
            Vector2 playerPos = playerTransform != null ? (Vector2)playerTransform.position : pos - Vector2.right;

            Vector2 away = pos - playerPos;
            float dist = away.magnitude;
            Vector2 awayDir = dist > 0.01f ? away / dist : Random.insideUnitCircle.normalized;

            // Arah kabur bergoyang kiri-kanan agar terlihat memberontak
            wobbleTimer += Time.deltaTime * struggleJitterFrequency;
            float jitterRad = Mathf.Sin(wobbleTimer) * struggleDirectionJitter * Mathf.Deg2Rad;
            float cos = Mathf.Cos(jitterRad);
            float sin = Mathf.Sin(jitterRad);
            Vector2 dir = new Vector2(awayDir.x * cos - awayDir.y * sin, awayDir.x * sin + awayDir.y * cos);

            // Tali mentok: berputar di sekeliling player, sedikit tertarik ke dalam
            if (dist >= struggleMaxDistance)
            {
                Vector2 tangent = new Vector2(-awayDir.y, awayDir.x) * (Mathf.Sin(wobbleTimer) >= 0f ? 1f : -1f);
                dir = (tangent - awayDir * 0.5f).normalized;
            }

            Vector2 velocity = dir * (swimSpeed * struggleSpeedMultiplier);

            if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
            {
                rb.linearVelocity = velocity;
            }
            else
            {
                transform.position = (Vector2)transform.position + (velocity * Time.deltaTime);
            }

            UpdateFacing(dir);
        }

        private void OnGaugeSuccess()
        {
            if (!isStruggling) return;
            isStruggling = false;

            FreezeForCatch();
            if (currentHarpoon != null) currentHarpoon.ResumeRetract(); // tarik harpoon + ikan ke player
            FinishCatch();
        }

        private void OnGaugeFail()
        {
            if (!isStruggling) return;
            isStruggling = false;

            if (currentHarpoon != null) currentHarpoon.ResumeRetract(); // tarik balik harpoon kosong

            // Ikan kabur menjauhi player
            Vector2 from = playerTransform != null ? (Vector2)playerTransform.position : (Vector2)transform.position;
            Escape(from);
        }

        private void FinishCatch()
        {
            if (fishData != null && PlayerInventoryManager.Instance != null)
            {
                string fishId = !string.IsNullOrWhiteSpace(fishData.fishId) ? fishData.fishId : fishData.name;
                bool addedToBag = PlayerInventoryManager.Instance.Bag.Add(fishId, 1);
                if (!addedToBag)
                {
                    Debug.LogWarning("Tas penuh");
                    PlayerInventoryManager.Instance.NotifyBagFull();
                }
                else if (InventorySystem.Instance != null)
                {
                    InventorySystem.Instance.AddFish(fishData);
                }
            }
            else if (fishData != null && InventorySystem.Instance != null)
            {
                bool added = InventorySystem.Instance.AddFish(fishData);
                if (!added)
                {
                    Debug.LogWarning($"[FishNPC] {gameObject.name} tidak dapat dimasukkan: Inventory Penuh!");
                }
            }

            ExecuteCaughtPlacement();
            onCaught?.Invoke();
            Debug.Log($"[FishNPC] {gameObject.name} berhasil ditangkap! Aksi: {caughtAction}.");

            bool waitPullToHide = caughtAction == CaughtAction.PullWithHarpoonToPlayer && harpoonTransform != null;
            if (hideOnCaught && !waitPullToHide)
            {
                gameObject.SetActive(false);
            }
        }

        private void ExecuteCaughtPlacement()
        {
            switch (caughtAction)
            {
                case CaughtAction.TeleportToPlayer:
                    transform.position = GetPlayerTargetPosition();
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
                    if (harpoonTransform != null)
                    {
                        transform.position = harpoonTransform.position;
                    }
                    else
                    {
                        transform.position = GetPlayerTargetPosition();
                        CheckRespawn();
                    }
                    break;
            }
        }

        private void HandleCaughtUpdate()
        {
            // Selama gauge berjalan, ikan melawan dan harpoon mengikuti ikan
            if (isStruggling)
            {
                HandleStruggleMovement();
                return;
            }

            if (caughtAction != CaughtAction.PullWithHarpoonToPlayer) return;

            if (harpoonTransform != null)
            {
                transform.position = harpoonTransform.position;
            }
            else
            {
                transform.position = GetPlayerTargetPosition();
                if (hideOnCaught)
                {
                    gameObject.SetActive(false);
                    return;
                }
                CheckRespawn();
            }
        }

        private Vector2 GetPlayerTargetPosition()
        {
            if (playerTransform != null)
            {
                return (Vector2)playerTransform.position + caughtPlayerOffset;
            }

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
            isStruggling = false;
            harpoonTransform = null;

            if (col != null) col.enabled = true;
            if (rb != null) rb.bodyType = RigidbodyType2D.Dynamic;

            Vector2 center = roamCenter != null ? (Vector2)roamCenter.position : originPosition;
            transform.position = center + (Random.insideUnitCircle * roamRadius);

            PickNewRandomDestination();
            onReleased?.Invoke();
            Debug.Log($"[FishNPC] {gameObject.name} telah di-respawn dan kembali berenang.");
        }

        /// <summary>
        /// Dipanggil saat minigame gauge meter gagal: ikan berhasil melepaskan diri!
        /// </summary>
        public void Escape(Vector2 harpoonPosition)
        {
            isCaught = false;
            isStruggling = false;
            harpoonTransform = null;
            immunityTimer = escapeImmunityTime;

            if (col != null) col.enabled = true;
            if (rb != null) rb.bodyType = RigidbodyType2D.Dynamic;

            Vector2 escapeDir = ((Vector2)transform.position - harpoonPosition).normalized;
            if (escapeDir.sqrMagnitude < 0.01f)
            {
                escapeDir = Random.insideUnitCircle.normalized;
            }

            StopAllCoroutines();
            StartCoroutine(EscapeRoutine(escapeDir));
        }

        private IEnumerator EscapeRoutine(Vector2 escapeDir)
        {
            isEscaping = true;
            float timer = 1.5f;
            float boostSpeed = swimSpeed * 3f;

            while (timer > 0f)
            {
                timer -= Time.deltaTime;
                if (rb != null && rb.bodyType == RigidbodyType2D.Dynamic)
                {
                    rb.linearVelocity = escapeDir * boostSpeed;
                }
                else
                {
                    transform.position += (Vector3)(escapeDir * boostSpeed * Time.deltaTime);
                }
                UpdateFacing(escapeDir);
                yield return null;
            }

            isEscaping = false;
            PickNewRandomDestination();
            onReleased?.Invoke();
            Debug.Log($"[FishNPC] {gameObject.name} berhasil lepas dari harpoon dan melarikan diri!");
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