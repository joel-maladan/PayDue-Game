using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Rintangan Gerombolan Ikan (Fish School): melintas cepat bolak-balik di jalur patroli
    /// sehingga Acep harus membaca ritme sebelum menyeberang.
    /// </summary>
    [RequireComponent(typeof(SeaHazard))]
    [RequireComponent(typeof(Rigidbody2D))]
    public class FishSchoolHazard : MonoBehaviour
    {
        public enum PatrolMode
        {
            PingPong,
            LoopReset
        }

        [Header("Jalur Melintas")]
        [Tooltip("Mode patroli: PingPong (bolak-balik) atau LoopReset (ulang dari titik awal)")]
        [SerializeField] private PatrolMode patrolMode = PatrolMode.PingPong;

        [Tooltip("Arah gerak awal gerombolan (mis. (1, 0) untuk ke kanan)")]
        [SerializeField] private Vector2 moveDirection = Vector2.right;

        [Tooltip("Panjang lintasan sebelum berbalik / reset (dalam Unity units)")]
        [SerializeField, Min(1f)] private float patrolDistance = 9f;

        [Tooltip("Kecepatan melintas gerombolan ikan")]
        [SerializeField, Min(0.5f)] private float swimSpeed = 5.5f;

        [Tooltip("Jeda singkat di ujung jalur sebelum melintas kembali (detik)")]
        [SerializeField, Min(0f)] private float turnPauseDuration = 0.6f;

        [Header("Gerak Gelombang & Visual")]
        [SerializeField] private float waveAmplitude = 0.22f;
        [SerializeField] private float waveFrequency = 5.5f;
        [SerializeField] private bool defaultFacingRight = true;

        [Header("Liuk Badan (FishSwimVisual)")]
        [Tooltip("Pergeseran fase liuk sepanjang tinggi sprite (radian) supaya ikan di baris atas & bawah gerombolan tidak sinkron")]
        [SerializeField] private float bodyWaveRowPhase = 4.7f;
        [Tooltip("Pengali amplitudo liuk untuk sprite gerombolan")]
        [SerializeField, Min(0f)] private float bodyWaveAmpScale = 0.8f;

        private Rigidbody2D rb;
        private FishSwimVisual swimVisual;
        private SpriteRenderer[] spriteRenderers;
        private Vector2 startPos;
        private Vector2 endPos;
        private Vector2 currentDir;
        private float progressDistance;
        private float pauseTimer;
        private bool movingForward = true;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            spriteRenderers = GetComponentsInChildren<SpriteRenderer>();

            swimVisual = GetComponent<FishSwimVisual>();
            if (swimVisual == null) swimVisual = gameObject.AddComponent<FishSwimVisual>();
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                // Hanya sprite ber-shader PixelLitSprite2D yang didaftarkan (shadow dsb. otomatis dilewati)
                swimVisual.AddRenderer(spriteRenderers[i], defaultFacingRight, bodyWaveRowPhase, bodyWaveAmpScale);
            }
            swimVisual.SetMode(FishSwimVisual.SwimMode.Fast);

            Vector2 dir = moveDirection.sqrMagnitude > 0.001f ? moveDirection.normalized : Vector2.right;
            moveDirection = dir;
            startPos = transform.position;
            endPos = startPos + (dir * patrolDistance);
            currentDir = dir;
            UpdateVisualFacing();
        }

        private void FixedUpdate()
        {
            if (pauseTimer > 0f)
            {
                pauseTimer -= Time.fixedDeltaTime;
                if (swimVisual != null) swimVisual.SetMode(FishSwimVisual.SwimMode.Idle);
                return;
            }

            if (swimVisual != null) swimVisual.SetMode(FishSwimVisual.SwimMode.Fast);

            progressDistance += swimSpeed * Time.fixedDeltaTime;

            if (progressDistance >= patrolDistance)
            {
                if (patrolMode == PatrolMode.PingPong)
                {
                    progressDistance = 0f;
                    movingForward = !movingForward;
                    currentDir = movingForward ? moveDirection : -moveDirection;
                    pauseTimer = turnPauseDuration;
                    UpdateVisualFacing();
                }
                else
                {
                    progressDistance = 0f;
                    pauseTimer = turnPauseDuration;
                    rb.position = startPos;
                    return;
                }
            }

            Vector2 anchor = movingForward ? startPos : endPos;
            Vector2 basePos = anchor + (currentDir * progressDistance);
            Vector2 perp = new Vector2(-currentDir.y, currentDir.x);
            float waveOffset = Mathf.Sin(Time.fixedTime * waveFrequency) * waveAmplitude;

            rb.MovePosition(basePos + (perp * waveOffset));
        }

        private void UpdateVisualFacing()
        {
            if (spriteRenderers == null || spriteRenderers.Length == 0) return;

            bool movingLeft = currentDir.x < -0.01f;
            bool flipX = defaultFacingRight ? movingLeft : !movingLeft;

            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                if (spriteRenderers[i] != null)
                {
                    spriteRenderers[i].flipX = flipX;
                }
            }
        }

        private void OnDrawGizmosSelected()
        {
            Vector2 dir = moveDirection.sqrMagnitude > 0.001f ? moveDirection.normalized : Vector2.right;
            Vector3 p0 = Application.isPlaying ? (Vector3)startPos : transform.position;
            Vector3 p1 = p0 + (Vector3)(dir * patrolDistance);

            Gizmos.color = new Color(1f, 0.65f, 0.15f, 0.9f);
            Gizmos.DrawLine(p0, p1);
            Gizmos.DrawSphere(p0, 0.15f);
            Gizmos.DrawSphere(p1, 0.15f);
        }
    }
}
