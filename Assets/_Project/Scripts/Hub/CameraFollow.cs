using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Kamera 2D yang mengikuti pergerakan Player secara halus (smooth follow)
    /// dan membatasi pergerakan agar tidak melewati batas kiri/kanan scene.
    /// </summary>
    public class CameraFollow : MonoBehaviour
    {
        [Header("Target")]
        [Tooltip("Transform Player yang akan diikuti kamera")]
        [SerializeField] private Transform target;

        [Header("Kehalusan (Smoothing)")]
        [Tooltip("Waktu redaman untuk kehalusan kamera (semakin kecil nilainya semakin cepat responsnya)")]
        [SerializeField] private float smoothTime = 0.25f;

        [Tooltip("Offset posisi kamera terhadap player (Z harus tetap negatif, misalnya -10)")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 1f, -10f);

        [Header("Batas Pandangan Kamera (Boundary X)")]
        [Tooltip("Batas X paling kiri untuk posisi kamera")]
        [SerializeField] private float minCameraX = -5f;

        [Tooltip("Batas X paling kanan untuk posisi kamera")]
        [SerializeField] private float maxCameraX = 5f;

        [Header("Pengaturan Sumbu Y")]
        [Tooltip("Kunci posisi Y kamera pada ketinggian tetap (cocok untuk hub 2D horizontal)")]
        [SerializeField] private bool lockFixedY = true;

        [Tooltip("Nilai posisi Y jika lockFixedY aktif")]
        [SerializeField] private float fixedY = 0f;

        private Vector3 currentVelocity = Vector3.zero;

        private void LateUpdate()
        {
            if (target == null) return;

            // Hitung posisi target X kamera
            float targetX = target.position.x + offset.x;

            // Batasi posisi X kamera agar tidak keluar dari area scene
            float clampedX = Mathf.Clamp(targetX, minCameraX, maxCameraX);

            // Tentukan posisi Y (apakah mengikuti player atau tetap di satu ketinggian)
            float clampedY = lockFixedY ? fixedY : target.position.y + offset.y;

            // Tentukan koordinat akhir kamera
            Vector3 destination = new Vector3(clampedX, clampedY, offset.z);

            // Interpolasi halus menggunakan SmoothDamp
            transform.position = Vector3.SmoothDamp(transform.position, destination, ref currentVelocity, smoothTime);
        }

        /// <summary>
        /// Menggambar batas kamera di Scene View untuk memudahkan pengaturan di Inspector.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            float yPos = lockFixedY ? fixedY : transform.position.y;

            // Garis batas kamera kiri & kanan
            Gizmos.DrawLine(new Vector3(minCameraX, yPos - 5f, 0f), new Vector3(minCameraX, yPos + 5f, 0f));
            Gizmos.DrawLine(new Vector3(maxCameraX, yPos - 5f, 0f), new Vector3(maxCameraX, yPos + 5f, 0f));
        }
    }
}
