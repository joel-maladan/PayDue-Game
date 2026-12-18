using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Kamera 2D yang mengikuti pergerakan Player secara halus (smooth follow)
    /// dan membatasi pergerakan agar tidak melewati batas kiri/kanan scene.
    /// Posisi halus disimpan terpisah, lalu posisi kamera dibulatkan ke grid piksel (1/PPU)
    /// supaya pixel art tidak bergetar/shimmer saat kamera bergerak.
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

        [Header("Pixel Perfect")]
        [Tooltip("Bulatkan posisi kamera ke grid piksel dunia (1/PPU).")]
        [SerializeField] private bool snapToPixelGrid = true;

        [Tooltip("PPU grid. Otomatis diambil dari PixelPerfectCamera bila ada.")]
        [SerializeField] private float pixelsPerUnit = 32f;

        private Vector3 currentVelocity = Vector3.zero;
        private Vector3 smoothPosition;
        private bool initialized;

        public float MinCameraX => minCameraX;
        public float MaxCameraX => maxCameraX;

        private void Awake()
        {
            if (TryGetComponent(out PixelPerfectCamera ppc) && ppc.enabled && ppc.assetsPPU > 0)
            {
                pixelsPerUnit = ppc.assetsPPU;
            }
        }

        private void Start()
        {
            SnapToTarget();
        }

        /// <summary>Langsung pindah ke posisi tujuan tanpa meluncur (mis. saat scene baru dimuat atau player teleport).</summary>
        public void SnapToTarget()
        {
            if (target == null) return;
            smoothPosition = Destination();
            currentVelocity = Vector3.zero;
            ApplyPosition();
            initialized = true;
        }

        private void LateUpdate()
        {
            if (target == null) return;
            if (!initialized)
            {
                SnapToTarget();
                return;
            }

            // Interpolasi halus menggunakan SmoothDamp pada posisi halus (bukan posisi yang sudah dibulatkan)
            smoothPosition = Vector3.SmoothDamp(smoothPosition, Destination(), ref currentVelocity, smoothTime);
            ApplyPosition();
        }

        private Vector3 Destination()
        {
            // Hitung posisi target X kamera lalu batasi agar tidak keluar dari area scene
            float clampedX = Mathf.Clamp(target.position.x + offset.x, minCameraX, maxCameraX);

            // Tentukan posisi Y (apakah mengikuti player atau tetap di satu ketinggian)
            float y = lockFixedY ? fixedY : target.position.y + offset.y;
            return new Vector3(clampedX, y, offset.z);
        }

        private void ApplyPosition()
        {
            Vector3 p = smoothPosition;
            if (snapToPixelGrid && pixelsPerUnit > 0f)
            {
                p.x = Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit;
                p.y = Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit;
            }
            transform.position = p;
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
