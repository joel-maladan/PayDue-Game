using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Kamera arena boss Dark Abyss (Spec Bagian 1).
    /// - Mengikuti Acep dengan smoothing (SmoothDamp), pelan seperti Terraria.
    /// - Titik fokus digeser sedikit ke arah boss supaya boss tidak lama keluar layar.
    /// - Dibatasi ke tepi luar dinding arena (BossArenaBounds.OuterRect), memakai ukuran ortho &amp; aspect
    ///   kamera saat ini, jadi area di luar dinding tidak pernah tampil.
    /// - Menyediakan gerakan skrip (PanTo / ReturnToFollow) untuk intro boss.
    ///
    /// Posisi dasar kamera disimpan sendiri, jadi offset dari CameraShake (execution order 1000)
    /// tidak ikut terbawa ke smoothing.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [DefaultExecutionOrder(100)]
    public class BossArenaCamera : MonoBehaviour
    {
        private enum Mode
        {
            Follow,
            PanToPoint,
            HoldPoint,
            ReturnToFollow
        }

        [Header("Target")]
        [Tooltip("Yang diikuti kamera (Acep). Kosong = cari PlayerMovement di scene.")]
        [SerializeField] private Transform followTarget;

        [Tooltip("Titik fokus boss. Fokus kamera digeser sedikit ke arah titik ini.")]
        [SerializeField] private Transform bossFocus;

        [Tooltip("Batas arena. Kosong = cari BossArenaBounds di scene.")]
        [SerializeField] private BossArenaBounds arenaBounds;

        [Header("Follow")]
        [Tooltip("Waktu redam SmoothDamp (detik). Makin besar makin pelan/halus.")]
        [SerializeField, Min(0f)] private float smoothTime = 0.35f;

        [Tooltip("Geser fokus dari Acep ke arah boss. 0 = tepat di Acep, 0,5 = tengah-tengah Acep dan boss.")]
        [SerializeField, Range(0f, 0.5f)] private float focusBiasTowardBoss = 0.2f;

        [Tooltip("Offset tambahan titik fokus (world unit).")]
        [SerializeField] private Vector2 followOffset = Vector2.zero;

        [Tooltip("Batasi kamera ke tepi luar dinding arena.")]
        [SerializeField] private bool clampToArena = true;

        [Tooltip("Posisi Z kamera (harus negatif untuk 2D).")]
        [SerializeField] private float cameraZ = -10f;

        private Camera cam;
        private Mode mode = Mode.Follow;
        private Vector2 basePosition;
        private Vector2 followVelocity;

        private Vector2 scriptFrom;
        private Vector2 scriptPoint;
        private float scriptDuration;
        private float scriptElapsed;

        /// <summary>True selama kamera dikendalikan intro (pan, tahan, atau kembali).</summary>
        public bool IsScripted => mode != Mode.Follow;

        /// <summary>True selama kamera sedang bergerak skrip (pan ke titik atau kembali ke Acep).</summary>
        public bool IsMovingScripted => mode == Mode.PanToPoint || mode == Mode.ReturnToFollow;

        public Transform FollowTarget
        {
            get => followTarget;
            set => followTarget = value;
        }

        public Transform BossFocus
        {
            get => bossFocus;
            set => bossFocus = value;
        }

        private void Awake()
        {
            cam = GetComponent<Camera>();

            if (followTarget == null)
            {
                PlayerMovement player = FindAnyObjectByType<PlayerMovement>();
                if (player != null) followTarget = player.transform;
            }

            if (arenaBounds == null)
            {
                arenaBounds = FindAnyObjectByType<BossArenaBounds>();
            }

            // Snap di Awake (bukan Start) supaya intro yang dimulai di Start mana pun sudah punya posisi awal yang benar.
            SnapToFollowTarget();
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            Vector2 next = basePosition;

            switch (mode)
            {
                case Mode.Follow:
                {
                    Vector2 goal = ClampToArena(GetFollowGoal());
                    next = smoothTime > 0f
                        ? Vector2.SmoothDamp(basePosition, goal, ref followVelocity, smoothTime, Mathf.Infinity, dt)
                        : goal;
                    break;
                }

                case Mode.PanToPoint:
                {
                    float k = AdvanceScriptedMove(dt);
                    next = Vector2.LerpUnclamped(scriptFrom, ClampToArena(scriptPoint), k);
                    if (k >= 1f) mode = Mode.HoldPoint;
                    break;
                }

                case Mode.HoldPoint:
                    next = ClampToArena(scriptPoint);
                    break;

                case Mode.ReturnToFollow:
                {
                    float k = AdvanceScriptedMove(dt);
                    // Target ikut bergerak bersama Acep, jadi dihitung ulang tiap frame.
                    next = Vector2.LerpUnclamped(scriptFrom, ClampToArena(GetFollowGoal()), k);
                    if (k >= 1f)
                    {
                        mode = Mode.Follow;
                        followVelocity = Vector2.zero;
                    }
                    break;
                }
            }

            SetBasePosition(ClampToArena(next));
        }

        // ─────────────────────── API INTRO ───────────────────────────────

        /// <summary>Gerakkan kamera ke titik dunia dalam durasi tertentu, lalu tahan di sana.</summary>
        public void PanTo(Vector2 worldPoint, float duration)
        {
            BeginScriptedMove(Mode.PanToPoint, duration);
            scriptPoint = worldPoint;
            if (duration <= 0f)
            {
                mode = Mode.HoldPoint;
                SetBasePosition(ClampToArena(scriptPoint));
            }
        }

        /// <summary>Kembalikan kamera ke Acep dalam durasi tertentu, lalu lanjut follow biasa.</summary>
        public void ReturnToFollow(float duration)
        {
            if (duration <= 0f)
            {
                SnapToFollowTarget();
                return;
            }

            BeginScriptedMove(Mode.ReturnToFollow, duration);
        }

        /// <summary>Langsung pindahkan kamera ke titik follow (tanpa smoothing) dan kembali ke mode follow.</summary>
        public void SnapToFollowTarget()
        {
            if (cam == null) cam = GetComponent<Camera>();

            mode = Mode.Follow;
            followVelocity = Vector2.zero;
            SetBasePosition(ClampToArena(GetFollowGoal()));
        }

        // ─────────────────────── INTERNAL ────────────────────────────────

        private void BeginScriptedMove(Mode newMode, float duration)
        {
            mode = newMode;
            scriptFrom = basePosition;
            scriptDuration = Mathf.Max(0f, duration);
            scriptElapsed = 0f;
            followVelocity = Vector2.zero;
        }

        /// <summary>Majukan waktu gerak skrip dan kembalikan progres ber-easing (0..1).</summary>
        private float AdvanceScriptedMove(float dt)
        {
            scriptElapsed += dt;
            float t = scriptDuration > 0f ? Mathf.Clamp01(scriptElapsed / scriptDuration) : 1f;
            return Mathf.SmoothStep(0f, 1f, t);
        }

        private Vector2 GetFollowGoal()
        {
            Vector2 goal = followTarget != null ? (Vector2)followTarget.position : basePosition;

            if (bossFocus != null && focusBiasTowardBoss > 0f)
            {
                goal = Vector2.Lerp(goal, bossFocus.position, focusBiasTowardBoss);
            }

            return goal + followOffset;
        }

        /// <summary>
        /// Batasi pusat kamera supaya seluruh pandangan tetap di dalam tepi luar dinding.
        /// Kalau arena lebih kecil dari pandangan pada satu sumbu, kamera dikunci di tengah sumbu itu.
        /// </summary>
        private Vector2 ClampToArena(Vector2 point)
        {
            if (!clampToArena || arenaBounds == null || cam == null || !cam.orthographic) return point;

            Rect r = arenaBounds.OuterRect;
            float halfH = cam.orthographicSize;
            float halfW = halfH * cam.aspect;

            float x = r.width <= halfW * 2f ? r.center.x : Mathf.Clamp(point.x, r.xMin + halfW, r.xMax - halfW);
            float y = r.height <= halfH * 2f ? r.center.y : Mathf.Clamp(point.y, r.yMin + halfH, r.yMax - halfH);
            return new Vector2(x, y);
        }

        private void SetBasePosition(Vector2 position)
        {
            basePosition = position;
            transform.position = new Vector3(position.x, position.y, cameraZ);
        }
    }
}
