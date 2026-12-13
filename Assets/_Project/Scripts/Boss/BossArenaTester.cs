using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Tester manual berbasis tombol untuk Spec Bagian 1 (arena, kamera, intro), mengikuti pola InventoryDataTester.
    /// - Mencatat lama intro dan oksigen di awal/akhir intro ke Console (cek "oksigen tidak berkurang selama intro").
    /// - Teleport Acep ke 4 sudut arena untuk cek batas kamera.
    /// - Memberi warning kalau pandangan kamera keluar dari tepi luar dinding.
    /// Hapus/nonaktifkan komponen ini sebelum build final.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class BossArenaTester : MonoBehaviour
    {
        [Header("Referensi (kosong = cari otomatis)")]
        [SerializeField] private BossIntroDirector introDirector;
        [SerializeField] private BossArenaBounds arenaBounds;
        [SerializeField] private Camera targetCamera;
        [SerializeField] private PlayerMovement player;

        [Header("Parameter Tes")]
        [Tooltip("Jarak aman dari dinding saat teleport ke sudut (world unit).")]
        [SerializeField, Min(0f)] private float cornerPadding = 1.5f;

        [Tooltip("Cek tiap frame apakah kamera menampilkan area di luar dinding.")]
        [SerializeField] private bool checkCameraBounds = true;

        [Header("Shortcut Keyboard")]
        [SerializeField] private Key replayIntroKey = Key.F1;
        [SerializeField] private Key skipIntroKey = Key.F2;
        [SerializeField] private Key printOxygenKey = Key.F3;
        [SerializeField] private Key cornerTopLeftKey = Key.Digit1;
        [SerializeField] private Key cornerTopRightKey = Key.Digit2;
        [SerializeField] private Key cornerBottomLeftKey = Key.Digit3;
        [SerializeField] private Key cornerBottomRightKey = Key.Digit4;

        private float introStartTime;
        private float introStartOxygen;
        private bool cameraOutsideReported;

        private void Awake()
        {
            if (introDirector == null) introDirector = FindAnyObjectByType<BossIntroDirector>();
            if (arenaBounds == null) arenaBounds = FindAnyObjectByType<BossArenaBounds>();
            if (targetCamera == null) targetCamera = Camera.main;
            if (player == null) player = FindAnyObjectByType<PlayerMovement>();
        }

        private void OnEnable()
        {
            if (introDirector == null) return;
            introDirector.onIntroStarted.AddListener(HandleIntroStarted);
            introDirector.onIntroFinished.AddListener(HandleIntroFinished);
        }

        private void OnDisable()
        {
            if (introDirector == null) return;
            introDirector.onIntroStarted.RemoveListener(HandleIntroStarted);
            introDirector.onIntroFinished.RemoveListener(HandleIntroFinished);
        }

        private void Update()
        {
            if (Keyboard.current == null) return;
            Keyboard kb = Keyboard.current;

            if (kb[replayIntroKey].wasPressedThisFrame)
            {
                if (introDirector != null) introDirector.PlayIntro();
            }
            else if (kb[skipIntroKey].wasPressedThisFrame)
            {
                if (introDirector != null) introDirector.SkipIntro();
            }
            else if (kb[printOxygenKey].wasPressedThisFrame)
            {
                PrintOxygen();
            }
            else if (kb[cornerTopLeftKey].wasPressedThisFrame)
            {
                TeleportToCorner(-1f, 1f, "kiri atas");
            }
            else if (kb[cornerTopRightKey].wasPressedThisFrame)
            {
                TeleportToCorner(1f, 1f, "kanan atas");
            }
            else if (kb[cornerBottomLeftKey].wasPressedThisFrame)
            {
                TeleportToCorner(-1f, -1f, "kiri bawah");
            }
            else if (kb[cornerBottomRightKey].wasPressedThisFrame)
            {
                TeleportToCorner(1f, -1f, "kanan bawah");
            }
        }

        private void LateUpdate()
        {
            if (checkCameraBounds) CheckCameraInsideArena();
        }

        // ─────────────────────── INTRO ──────────────────────────────────
        private void HandleIntroStarted()
        {
            introStartTime = Time.time;
            introStartOxygen = OxygenSystem.Instance != null ? OxygenSystem.Instance.CurrentOxygen : -1f;
            Debug.Log($"[BossArenaTester] Intro mulai. Oksigen: {FormatOxygen()}");
        }

        private void HandleIntroFinished()
        {
            float duration = Time.time - introStartTime;
            float endOxygen = OxygenSystem.Instance != null ? OxygenSystem.Instance.CurrentOxygen : -1f;
            float lost = introStartOxygen - endOxygen;

            Debug.Log($"[BossArenaTester] Intro selesai dalam {duration:0.00} dtk. Oksigen: {FormatOxygen()}, " +
                      $"berkurang selama intro: {lost:0.000} dtk-oksigen (harus 0). Kontrol dibuka.");

            if (lost > 0.001f)
            {
                Debug.LogWarning("[BossArenaTester] Oksigen berkurang selama intro!");
            }
        }

        // ─────────────────────── OKSIGEN ────────────────────────────────
        [ContextMenu("Print Oksigen")]
        public void PrintOxygen()
        {
            string intro = introDirector != null && introDirector.IsPlaying ? "intro berjalan" : "intro tidak berjalan";
            Debug.Log($"[BossArenaTester] Oksigen: {FormatOxygen()} ({intro})");
        }

        private static string FormatOxygen()
        {
            OxygenSystem o2 = OxygenSystem.Instance;
            if (o2 == null) return "OxygenSystem tidak ditemukan";
            return $"{o2.CurrentOxygen:0.00}/{o2.MaxOxygen:0} dtk ({o2.OxygenPercentage * 100f:0.0}%)";
        }

        // ─────────────────────── SUDUT ARENA ────────────────────────────
        private void TeleportToCorner(float signX, float signY, string label)
        {
            if (arenaBounds == null || player == null) return;

            Rect r = arenaBounds.InnerRect;
            Vector2 corner = new Vector2(signX < 0f ? r.xMin : r.xMax, signY < 0f ? r.yMin : r.yMax);
            Vector2 target = arenaBounds.ClampInside(corner, cornerPadding);

            Rigidbody2D rb = player.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                rb.position = target;
                rb.linearVelocity = Vector2.zero;
            }
            player.transform.position = new Vector3(target.x, target.y, player.transform.position.z);
            cameraOutsideReported = false;

            Debug.Log($"[BossArenaTester] Acep dipindah ke sudut {label} {target}.");
        }

        // ─────────────────────── CEK KAMERA ─────────────────────────────
        private void CheckCameraInsideArena()
        {
            if (arenaBounds == null || targetCamera == null || !targetCamera.orthographic) return;

            const float tolerance = 0.05f; // toleransi pembulatan Pixel Perfect Camera
            Rect arena = arenaBounds.OuterRect;
            float halfH = targetCamera.orthographicSize;
            float halfW = halfH * targetCamera.aspect;
            Vector3 c = targetCamera.transform.position;

            // Sumbu yang lebih kecil dari pandangan dikunci di tengah oleh BossArenaCamera, jadi tidak dicek.
            bool outsideX = arena.width > halfW * 2f &&
                            (c.x - halfW < arena.xMin - tolerance || c.x + halfW > arena.xMax + tolerance);
            bool outsideY = arena.height > halfH * 2f &&
                            (c.y - halfH < arena.yMin - tolerance || c.y + halfH > arena.yMax + tolerance);

            if ((outsideX || outsideY) && !cameraOutsideReported)
            {
                cameraOutsideReported = true;
                Debug.LogWarning($"[BossArenaTester] Kamera menampilkan area di luar dinding! Posisi kamera {c}, arena {arena}.");
            }
        }
    }
}
