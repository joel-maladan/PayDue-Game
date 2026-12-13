using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Titik fokus kamera di arena boss. Mengikuti Acep, tetapi digeser sedikit ke arah boss
    /// supaya boss tidak lama keluar layar. Kamera Cinemachine mengikuti titik ini;
    /// smoothing diatur di CinemachinePositionComposer (Damping), batas di CinemachineConfiner2D.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class BossArenaCameraFocus : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Transform Acep (pemain).")]
        [SerializeField] private Transform player;

        [Tooltip("Transform boss (atau titik fokus boss).")]
        [SerializeField] private Transform boss;

        [Header("Geser ke Arah Boss")]
        [Tooltip("Porsi jarak Acep→boss yang dipakai sebagai geser fokus. 0 = tepat di Acep.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float biasTowardBoss = 0.2f;

        [Tooltip("Batas maksimum geser fokus dari Acep (unit dunia), per sumbu.")]
        [SerializeField] private Vector2 maxBiasOffset = new Vector2(3f, 2f);

        public Transform Player => player;
        public Transform Boss => boss;

        private void Update()
        {
            SnapToTarget();
        }

        private void LateUpdate()
        {
            // Ulangi di LateUpdate agar posisi interpolasi Rigidbody terbaru terpakai sebelum Cinemachine.
            SnapToTarget();
        }

        /// <summary>Hitung ulang posisi fokus sekarang (dipanggil juga saat setup).</summary>
        public void SnapToTarget()
        {
            if (player == null) return;

            Vector2 p = player.position;
            Vector2 offset = Vector2.zero;
            if (boss != null && biasTowardBoss > 0f)
            {
                offset = ((Vector2)boss.position - p) * biasTowardBoss;
                offset.x = Mathf.Clamp(offset.x, -maxBiasOffset.x, maxBiasOffset.x);
                offset.y = Mathf.Clamp(offset.y, -maxBiasOffset.y, maxBiasOffset.y);
            }

            transform.position = new Vector3(p.x + offset.x, p.y + offset.y, transform.position.z);
        }

        private void OnDrawGizmosSelected()
        {
            if (player == null) return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(player.position, transform.position);
            Gizmos.DrawWireSphere(transform.position, 0.25f);
        }
    }
}
