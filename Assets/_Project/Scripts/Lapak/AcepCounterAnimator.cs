using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Animasi Acep di belakang konter Lapak (sprite sheet spr_acep_counter_sheet).
    /// Reaksi ke aksi pemain tanpa pernah memblokir input:
    ///  - IKAT   : packing (sekali) lalu struggle singkat; intensitas menambah fps + overlay (keringat, ikan terbang, "!!").
    ///  - Benar  : lega.
    ///  - LEPAS  : ngomel (dengan tanda kesal).
    /// Selesai satu reaksi selalu kembali ke idle. Aksi baru langsung memotong aksi lama.
    /// </summary>
    public class AcepCounterAnimator : MonoBehaviour
    {
        private enum State { Idle, Packing, Struggle, Lega, Ngomel }

        public static AcepCounterAnimator Instance { get; private set; }

        [Header("Renderer")]
        [SerializeField] private SpriteRenderer body;
        [Tooltip("Overlay depan A: keringat / tanda kesal")]
        [SerializeField] private SpriteRenderer fxA;
        [Tooltip("Overlay depan B: ikan terbang / \"!!\"")]
        [SerializeField] private SpriteRenderer fxB;
        [SerializeField] private CharacterSquashStretch squash;

        [Header("Frame (dari spr_acep_counter_sheet)")]
        [SerializeField] private Sprite[] idleFrames;
        [SerializeField] private Sprite[] packFrames;
        [SerializeField] private Sprite[] struggleFrames;
        [SerializeField] private Sprite[] legaFrames;
        [SerializeField] private Sprite[] ngomelFrames;

        [Header("Overlay")]
        [SerializeField] private Sprite[] sweatFrames;
        [SerializeField] private Sprite[] flyingFishFrames;
        [SerializeField] private Sprite bangSprite;
        [SerializeField] private Sprite angerSprite;

        [Header("Tuning")]
        [Tooltip("Kosong = pakai Resources/Lapak/LapakTuning")]
        [SerializeField] private LapakTuning tuning;

        private LapakTuning Tuning => LapakTuning.Resolve(tuning);

        private State state = State.Idle;
        private float frameTimer;
        private int frameIndex;
        private int loopsLeft;
        private float struggleTimeLeft;
        private int intensity;

        private void Awake()
        {
            Instance = this;
            if (body == null) body = GetComponentInChildren<SpriteRenderer>();
            EnterIdle();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // ─────────────────────── API ───────────────────────

        /// <summary>IKAT: packing lalu struggle. intensity 0..2 (jumlah ikan / Jam Ramai).</summary>
        public void PlayPackAndStruggle(int newIntensity)
        {
            intensity = Mathf.Clamp(newIntensity, 0, 2);
            if (!HasFrames(packFrames))
            {
                EnterStruggle();
                return;
            }
            Enter(State.Packing, 1);
            Kick(-1f);
        }

        public void PlayLega()
        {
            if (!HasFrames(legaFrames)) return;
            Enter(State.Lega, 1);
            Kick(1f);
        }

        public void PlayNgomel()
        {
            if (!HasFrames(ngomelFrames)) return;
            Enter(State.Ngomel, Mathf.Max(1, Tuning.acepNgomelLoops));
            if (squash != null) squash.TriggerHorizontalStretch(Tuning.acepSquashAmount);
        }

        // ─────────────────────── Mesin state ───────────────────────

        private void Update()
        {
            Sprite[] frames = FramesFor(state);
            if (!HasFrames(frames) || body == null) return;

            // Time.deltaTime: Acep ikut membeku saat hit-stop (terasa satu dunia dengan impact)
            float dt = Time.deltaTime;
            frameTimer += dt;

            if (state == State.Struggle)
            {
                struggleTimeLeft -= dt;
                if (struggleTimeLeft <= 0f)
                {
                    EnterIdle();
                    return;
                }
            }

            float frameDuration = 1f / Mathf.Max(0.1f, FpsFor(state));
            while (frameTimer >= frameDuration)
            {
                frameTimer -= frameDuration;
                frameIndex++;

                if (frameIndex >= frames.Length)
                {
                    frameIndex = 0;
                    if (state == State.Packing)
                    {
                        EnterStruggle();
                        return;
                    }
                    if (state == State.Lega || state == State.Ngomel)
                    {
                        loopsLeft--;
                        if (loopsLeft <= 0)
                        {
                            EnterIdle();
                            return;
                        }
                    }
                }

                ApplyFrame();
                if (state == State.Struggle && intensity >= 1 && (frameIndex % 2 == 0))
                {
                    Kick(frameIndex % 4 == 0 ? -0.6f : 0.6f);
                }
            }
        }

        private void Enter(State newState, int loops)
        {
            state = newState;
            frameIndex = 0;
            frameTimer = 0f;
            loopsLeft = loops;
            ApplyFrame();
        }

        private void EnterStruggle()
        {
            struggleTimeLeft = Tuning.acepStruggleDuration;
            if (!HasFrames(struggleFrames) || struggleTimeLeft <= 0f)
            {
                EnterIdle();
                return;
            }
            Enter(State.Struggle, 1);
        }

        private void EnterIdle()
        {
            Enter(State.Idle, 1);
        }

        private void ApplyFrame()
        {
            Sprite[] frames = FramesFor(state);
            if (body != null && HasFrames(frames))
            {
                body.sprite = frames[Mathf.Clamp(frameIndex, 0, frames.Length - 1)];
            }
            ApplyOverlays();
        }

        private void ApplyOverlays()
        {
            Sprite a = null;
            Sprite b = null;

            if (state == State.Struggle)
            {
                if (intensity >= 1) a = Pick(sweatFrames, frameIndex);
                if (intensity >= 2)
                {
                    b = (frameIndex % 3 == 2 && bangSprite != null) ? bangSprite : Pick(flyingFishFrames, frameIndex);
                }
            }
            else if (state == State.Ngomel)
            {
                // Tanda kesal berkedip tiap frame genap
                a = frameIndex % 2 == 0 ? angerSprite : null;
            }

            SetOverlay(fxA, a);
            SetOverlay(fxB, b);
        }

        private static void SetOverlay(SpriteRenderer sr, Sprite s)
        {
            if (sr == null) return;
            sr.sprite = s;
            sr.enabled = s != null;
        }

        private float FpsFor(State s)
        {
            LapakTuning t = Tuning;
            switch (s)
            {
                case State.Packing: return t.acepPackFps;
                case State.Struggle: return intensity == 0 ? t.acepStruggleFps.x : (intensity == 1 ? t.acepStruggleFps.y : t.acepStruggleFps.z);
                case State.Lega: return t.acepLegaFps;
                case State.Ngomel: return t.acepNgomelFps;
                default: return t.acepIdleFps;
            }
        }

        private Sprite[] FramesFor(State s)
        {
            switch (s)
            {
                case State.Packing: return packFrames;
                case State.Struggle: return struggleFrames;
                case State.Lega: return legaFrames;
                case State.Ngomel: return ngomelFrames;
                default: return idleFrames;
            }
        }

        private void Kick(float direction)
        {
            if (squash == null) return;
            float amount = Tuning.acepSquashAmount;
            if (direction < 0f) squash.TriggerVerticalSquash(amount * Mathf.Abs(direction));
            else squash.TriggerVerticalStretch(amount * direction);
        }

        private static Sprite Pick(Sprite[] arr, int i)
        {
            if (!HasFrames(arr)) return null;
            return arr[Mathf.Abs(i) % arr.Length];
        }

        private static bool HasFrames(Sprite[] arr)
        {
            return arr != null && arr.Length > 0;
        }
    }
}
