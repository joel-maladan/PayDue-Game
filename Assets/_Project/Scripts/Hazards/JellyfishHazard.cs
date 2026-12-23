using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Rintangan Ubur-ubur (Jellyfish): mengapung dan berpatroli naik-turun dengan denyutan
    /// propulsi khas ubur-ubur serta goyangan horizontal lembut.
    /// </summary>
    [RequireComponent(typeof(SeaHazard))]
    [RequireComponent(typeof(Rigidbody2D))]
    public class JellyfishHazard : MonoBehaviour
    {
        [Header("Pola Patroli Mengapung")]
        [Tooltip("Jarak gerak vertikal (atas-bawah) dari titik awal")]
        [SerializeField, Min(0f)] private float verticalAmplitude = 1.8f;

        [Tooltip("Frekuensi siklus naik-turun ubur-ubur")]
        [SerializeField, Min(0.1f)] private float verticalFrequency = 1.15f;

        [Tooltip("Jarak goyangan horizontal (kiri-kanan) dari titik awal")]
        [SerializeField, Min(0f)] private float horizontalSway = 0.65f;

        [Tooltip("Frekuensi goyangan horizontal")]
        [SerializeField, Min(0.1f)] private float horizontalFrequency = 0.6f;

        [Header("Animasi Denyut Lonceng Ubur-ubur")]
        [SerializeField, Range(0f, 0.25f)] private float pulseSquashAmount = 0.1f;
        [SerializeField] private float pulseFrequency = 2.4f;
        [SerializeField] private Transform visualTarget;

        private Rigidbody2D rb;
        private Vector2 originPosition;
        private Vector3 baseVisualScale = Vector3.one;
        private float phaseOffset;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            if (visualTarget && visualTarget != transform) baseVisualScale = visualTarget.localScale;
            originPosition = transform.position;
            phaseOffset = Random.Range(0f, Mathf.PI * 2f);
        }

        private void FixedUpdate()
        {
            float t = Time.fixedTime + phaseOffset;

            // Kurva asimetris lembut agar gerak naik sedikit lebih mantap daripada melayang turun
            float verticalWave = Mathf.Sin(t * verticalFrequency) + (0.2f * Mathf.Sin(t * verticalFrequency * 2f));
            float offsetY = verticalWave * (verticalAmplitude * 0.85f);
            float offsetX = Mathf.Sin(t * horizontalFrequency * 1.1f) * horizontalSway;

            Vector2 targetPos = originPosition + new Vector2(offsetX, offsetY);
            rb.MovePosition(targetPos);
        }

        private void Update()
        {
            if (!visualTarget || visualTarget == transform) return;

            float pulse = Mathf.Sin((Time.time + phaseOffset) * pulseFrequency);
            float scaleX = 1f + (pulse * pulseSquashAmount);
            float scaleY = 1f - (pulse * pulseSquashAmount * 0.85f);

            visualTarget.localScale = new Vector3(
                baseVisualScale.x * scaleX,
                baseVisualScale.y * scaleY,
                baseVisualScale.z
            );
        }

        private void OnDisable()
        {
            if (visualTarget && visualTarget != transform) visualTarget.localScale = baseVisualScale;
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 center = Application.isPlaying ? (Vector3)originPosition : transform.position;
            Gizmos.color = new Color(0.85f, 0.45f, 1f, 0.7f);
            Gizmos.DrawWireCube(center, new Vector3(horizontalSway * 2f + 0.5f, verticalAmplitude * 2f + 0.5f, 0.1f));
        }
    }
}
