using System.Collections;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Script Screen Shake untuk memberikan efek getaran pada kamera.
    /// Bekerja dengan Camera standar maupun Cinemachine (Unity 6).
    /// Menggunakan DefaultExecutionOrder(1000) agar getaran diaplikasikan setelah Cinemachine selesai memposisikan kamera.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class CameraShake : MonoBehaviour
    {
        public static CameraShake Instance { get; private set; }

        [Header("Pengaturan Default")]
        [Tooltip("Durasi getaran standar (detik)")]
        [SerializeField] private float defaultDuration = 0.25f;

        [Tooltip("Kekuatan getaran standar")]
        [SerializeField] private float defaultMagnitude = 0.18f;

        private Camera targetCamera;
        private float shakeTimer = 0f;
        private float currentMagnitude = 0f;
        private Vector3 lastOffset = Vector3.zero;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
            }
            else if (Instance != this)
            {
                Destroy(this);
                return;
            }

            targetCamera = GetComponent<Camera>() ?? Camera.main;
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }

            if (shakeTimer > 0f)
            {
                // Hitung offset acak kecil
                Vector2 randomPoint = Random.insideUnitCircle * currentMagnitude;
                Vector3 newOffset = new Vector3(randomPoint.x, randomPoint.y, 0f);

                // Aplikasikan offset ke posisi kamera
                targetCamera.transform.position += (newOffset - lastOffset);
                lastOffset = newOffset;

                shakeTimer -= Time.unscaledDeltaTime;

                // Kurangi magnitude secara halus (fade out)
                currentMagnitude = Mathf.MoveTowards(currentMagnitude, 0f, (defaultMagnitude / defaultDuration) * Time.unscaledDeltaTime);

                if (shakeTimer <= 0f)
                {
                    // Kembalikan offset terakhir ke 0
                    targetCamera.transform.position -= lastOffset;
                    lastOffset = Vector3.zero;
                }
            }
        }

        /// <summary>
        /// Memicu screen shake dengan durasi dan kekuatan tertentu.
        /// </summary>
        public void Shake(float duration, float magnitude)
        {
            shakeTimer = duration;
            currentMagnitude = magnitude;
        }

        public void ShakeDefault()
        {
            Shake(defaultDuration, defaultMagnitude);
        }

        /// <summary>
        /// Fungsi statis pembantu agar bisa dipanggil dari script manapun tanpa perlu referensi manual.
        /// </summary>
        public static void ShakeCamera(float duration = 0.25f, float magnitude = 0.18f)
        {
            if (Instance == null)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    Instance = cam.gameObject.AddComponent<CameraShake>();
                }
            }

            Instance?.Shake(duration, magnitude);
        }
    }
}
