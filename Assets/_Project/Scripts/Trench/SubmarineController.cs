using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Kontroler kapal selam The Trench (pola sama dengan PlayerMovement: Rigidbody2D gravity 0).
    /// - WASD/panah 8 arah dengan akselerasi; meluncur pelan setelah tombol dilepas (linear damping).
    /// - Shift = boost singkat dengan cooldown (angka dari TrenchConfig). Selama boost kapal "cepat".
    /// - Benturan dinding saat cepat atau saat di arus kencang → TrenchGame.ReportHit (TrenchRun yang memutuskan,
    ///   zona aman diabaikan). Benturan biasa hanya memantul.
    /// Sprite (child "Visual") berputar menghadap arah gerak; Rigidbody tidak ikut berputar.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class SubmarineController : MonoBehaviour
    {
        [Header("Gerak")]
        [SerializeField, Min(0.1f)] private float maxSpeed = 5.5f;
        [Tooltip("Seberapa cepat mencapai kecepatan maksimal (unit/detik²). Kecil = terasa berat.")]
        [SerializeField, Min(0.1f)] private float acceleration = 11f;
        [Tooltip("Hambatan air saat tombol dilepas. Kecil = meluncur lebih jauh.")]
        [SerializeField, Min(0f)] private float glideDamping = 1.6f;
        [Tooltip("Kecepatan aliran (unit/detik) per 1 satuan gaya arus di TrenchConfig. Default: arus biasa 6 → 3 u/s, kencang 14 → 7 u/s (> kecepatan maks).")]
        [SerializeField, Min(0f)] private float flowPerForce = 0.5f;

        [Header("Boost")]
        [SerializeField, Min(0.1f)] private float boostSpeed = 13f;
        [Tooltip("Kecepatan relatif minimal agar benturan saat boost/arus kencang dihitung keras.")]
        [SerializeField, Min(0f)] private float crashMinSpeed = 3.5f;

        [Header("Umpan Balik")]
        [SerializeField] private Transform visual;
        [SerializeField] private SpriteRenderer visualRenderer;
        [SerializeField, Min(0f)] private float turnSpeed = 540f;
        [SerializeField, Min(0f)] private float knockbackSpeed = 7f;
        [SerializeField] private ParticleSystem boostParticles;
        [SerializeField] private Color boostTint = new Color(1f, 0.85f, 0.55f, 1f);

        private Rigidbody2D rb;
        private Vector2 moveInput;
        private Vector2 lastFacing = Vector2.right;
        private Vector2 pendingCurrentForce;
        private float boostUntil = float.NegativeInfinity;
        private float boostReadyAt = float.NegativeInfinity;
        private float strongCurrentUntil = float.NegativeInfinity;
        private float lastBumpSoundTime;
        private bool destroyed;
        private Coroutine blinkRoutine;
        private Color baseColor = Color.white;

        public bool IsBoosting => Time.time < boostUntil;
        public bool IsInStrongCurrent => Time.time < strongCurrentUntil;
        /// <summary>"Cepat": benturan dinding sekarang bisa merusak hull.</summary>
        public bool IsFast => IsBoosting || IsInStrongCurrent;
        public float BoostCooldownRemaining => Mathf.Max(0f, boostReadyAt - Time.time);
        public float BoostCooldownTotal => Config != null ? Config.boostCooldown : 1.5f;
        public Vector2 Velocity => rb != null ? rb.linearVelocity : Vector2.zero;
        public Vector2 Facing => lastFacing;

        private static TrenchConfig Config => TrenchGame.Instance != null ? TrenchGame.Instance.Config : null;

        private void Awake()
        {
            rb = GetComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.linearDamping = glideDamping;

            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0);
            if (visualRenderer == null) visualRenderer = GetComponentInChildren<SpriteRenderer>();
            if (visualRenderer != null) baseColor = visualRenderer.color;
        }

        private void Update()
        {
            bool locked = destroyed || (TrenchGame.Instance != null && TrenchGame.Instance.InputLocked);
            moveInput = locked ? Vector2.zero : ReadMove();

            if (!locked && WasBoostPressed()) TryBoost();

            UpdateVisual();
        }

        private void FixedUpdate()
        {
            if (destroyed)
            {
                rb.linearVelocity = Vector2.MoveTowards(rb.linearVelocity, Vector2.zero, 20f * Time.fixedDeltaTime);
                pendingCurrentForce = Vector2.zero;
                return;
            }

            // Arus = air yang mengalir: kapal bergerak relatif terhadap air, jadi kecepatan tujuan = input + aliran.
            // Arus kencang (aliran > maxSpeed) tidak bisa dilawan tanpa boost.
            Vector2 flow = pendingCurrentForce * flowPerForce;
            pendingCurrentForce = Vector2.zero;
            bool hasInput = moveInput.sqrMagnitude > 0.01f;
            bool inFlow = flow.sqrMagnitude > 0.0001f;

            Vector2 v = rb.linearVelocity;
            if (IsBoosting)
            {
                // Boost menembus arus; aliran hanya membelokkan sedikit.
                v += flow * (0.25f * Time.fixedDeltaTime);
            }
            else if (hasInput || inFlow)
            {
                Vector2 target = moveInput * maxSpeed + flow;
                float accel = hasInput ? acceleration : acceleration * 0.6f;
                v = Vector2.MoveTowards(v, target, accel * Time.fixedDeltaTime);
            }
            // Tanpa input dan tanpa arus: linear damping membuat kapal meluncur lalu berhenti.

            rb.linearVelocity = v;
        }

        // ─────────────────────── API untuk rintangan & TrenchGame ───────────────────────

        /// <summary>Dipanggil zona arus (OnTriggerStay2D, sekali per langkah fisika) selama kapal di dalamnya.</summary>
        public void ApplyCurrent(Vector2 force, bool strong)
        {
            pendingCurrentForce += force;
            if (strong) strongCurrentUntil = Time.time + 0.15f;
        }

        public void Teleport(Vector3 position)
        {
            if (rb == null) rb = GetComponent<Rigidbody2D>();
            rb.position = position;
            transform.position = position;
            rb.linearVelocity = Vector2.zero;
            pendingCurrentForce = Vector2.zero;
            boostUntil = float.NegativeInfinity;
            strongCurrentUntil = float.NegativeInfinity;
        }

        /// <summary>Terkena tapi masih hidup: dorong mundur, getarkan layar, berkedip selama kebal.</summary>
        public void PlayHitFeedback(Vector2 pushDirection, float invulnerableDuration)
        {
            boostUntil = float.NegativeInfinity;
            Vector2 dir = pushDirection.sqrMagnitude > 0.001f ? pushDirection.normalized : -lastFacing;
            rb.linearVelocity = dir * knockbackSpeed;
            CameraShake.ShakeCamera(0.25f, 0.22f);

            if (blinkRoutine != null) StopCoroutine(blinkRoutine);
            blinkRoutine = StartCoroutine(BlinkRoutine(invulnerableDuration));
        }

        /// <summary>Hull habis: ledakan kecil, kapal hilang sampai Revive.</summary>
        public void PlayDestroyed()
        {
            destroyed = true;
            if (blinkRoutine != null) StopCoroutine(blinkRoutine);
            CameraShake.ShakeCamera(0.45f, 0.35f);
            SpawnExplosion(transform.position, 1.6f, new Color(1f, 0.6f, 0.25f, 1f));
            if (visual != null) visual.gameObject.SetActive(false);
            if (boostParticles != null) boostParticles.Stop();
        }

        public void Revive()
        {
            destroyed = false;
            if (visual != null) visual.gameObject.SetActive(true);
            if (visualRenderer != null) visualRenderer.color = baseColor;
            boostReadyAt = float.NegativeInfinity;
        }

        // ─────────────────────── Benturan ───────────────────────

        private void OnCollisionEnter2D(Collision2D collision) => HandleCollision(collision, true);

        private void OnCollisionStay2D(Collision2D collision)
        {
            // Terjepit arus kencang ke dinding terus-menerus: kena lagi setelah jendela kebal habis.
            if (IsInStrongCurrent) HandleCollision(collision, false);
        }

        private void HandleCollision(Collision2D collision, bool isEnter)
        {
            if (destroyed || TrenchGame.Instance == null) return;

            // Dinding retak ditabrak saat boost: dindingnya yang hancur (TrenchCrackedWall), kapal tidak rusak.
            if (IsBoosting && collision.collider.GetComponent<TrenchCrackedWall>() != null) return;

            Vector2 normal = collision.contactCount > 0 ? collision.GetContact(0).normal : -lastFacing;
            float impact = collision.relativeVelocity.magnitude;

            bool hard = IsBoosting ? impact >= crashMinSpeed * 0.5f
                : IsInStrongCurrent && (!isEnter || impact >= crashMinSpeed * 0.5f);

            if (hard)
            {
                TrenchHitSource source = IsBoosting ? TrenchHitSource.BoostCrash : TrenchHitSource.StrongCurrentCrash;
                TrenchHitResult result = TrenchGame.Instance.ReportHit(source, normal);
                if (result == TrenchHitResult.Ignored && isEnter) Bump(normal, impact);
                return;
            }

            if (isEnter) Bump(normal, impact);
        }

        /// <summary>Benturan aman: memantul pelan (material fisika memberi pantulan, ini menambah sedikit dorongan).</summary>
        private void Bump(Vector2 normal, float impact)
        {
            boostUntil = float.NegativeInfinity;
            if (impact > 1.5f && Time.time - lastBumpSoundTime > 0.2f)
            {
                lastBumpSoundTime = Time.time;
                TrenchAudio.Play(TrenchSfx.Bump, Mathf.Clamp01(impact / 8f));
            }
            Vector2 v = rb.linearVelocity;
            if (Vector2.Dot(v, normal) < 1.2f) rb.linearVelocity = v + normal * 1.2f;
        }

        // ─────────────────────── Internal ───────────────────────

        private void TryBoost()
        {
            if (Time.time < boostReadyAt) return;
            TrenchConfig cfg = Config;
            float duration = cfg != null ? cfg.boostDuration : 0.4f;
            float cooldown = cfg != null ? cfg.boostCooldown : 1.5f;

            Vector2 dir = moveInput.sqrMagnitude > 0.01f ? moveInput.normalized : lastFacing;
            rb.linearVelocity = dir * boostSpeed;
            boostUntil = Time.time + duration;
            boostReadyAt = Time.time + cooldown;
            TrenchAudio.Play(TrenchSfx.Boost);
            if (boostParticles != null) boostParticles.Play();
        }

        private void UpdateVisual()
        {
            Vector2 v = rb.linearVelocity;
            if (v.sqrMagnitude > 0.25f) lastFacing = v.normalized;
            else if (moveInput.sqrMagnitude > 0.01f) lastFacing = moveInput.normalized;

            if (visual != null)
            {
                float angle = Mathf.Atan2(lastFacing.y, lastFacing.x) * Mathf.Rad2Deg;
                bool facingLeft = lastFacing.x < -0.05f;
                // Saat menghadap kiri, balik sumbu Y supaya kapal tidak terbalik.
                visual.localScale = new Vector3(Mathf.Abs(visual.localScale.x), Mathf.Abs(visual.localScale.y) * (facingLeft ? -1f : 1f), 1f);
                Quaternion target = Quaternion.Euler(0f, 0f, angle);
                visual.rotation = Quaternion.RotateTowards(visual.rotation, target, turnSpeed * Time.deltaTime);
            }

            if (visualRenderer != null && blinkRoutine == null && !destroyed)
            {
                visualRenderer.color = IsBoosting ? boostTint : baseColor;
            }

            if (boostParticles != null && !IsBoosting && boostParticles.isEmitting) boostParticles.Stop();
        }

        private IEnumerator BlinkRoutine(float duration)
        {
            float end = Time.time + Mathf.Max(0.2f, duration);
            while (Time.time < end)
            {
                if (visualRenderer != null)
                {
                    bool on = Mathf.Repeat(Time.time * 12f, 1f) < 0.5f;
                    visualRenderer.color = on ? new Color(1f, 0.4f, 0.4f, 1f) : new Color(baseColor.r, baseColor.g, baseColor.b, 0.25f);
                }
                yield return null;
            }
            if (visualRenderer != null) visualRenderer.color = baseColor;
            blinkRoutine = null;
        }

        /// <summary>Ledakan kecil placeholder (partikel), dipakai juga oleh ranjau.</summary>
        public static void SpawnExplosion(Vector3 position, float size, Color color)
        {
            // Versi pixel art (Resources/Trench/TrenchPixelFx). Placeholder di bawah hanya cadangan.
            TrenchPixelFx pixel = TrenchPixelFx.Instance;
            if (pixel != null && pixel.explosion != null)
            {
                pixel.SpawnExplosion(position, size, color);
                return;
            }

            GameObject go = new GameObject("Explosion_FX");
            go.transform.position = position;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.4f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(size * 2f, size * 5f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.15f, size * 0.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.white);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.stopAction = ParticleSystemStopAction.Destroy;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.RoundToInt(20 + size * 10)) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = size * 0.2f;

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerName = "ForegroundVFX";
            renderer.sortingOrder = 50;
            renderer.material = TrenchFxMaterial.Get();

            ps.Play();
        }

        private static Vector2 ReadMove()
        {
            Vector2 input = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) input.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) input.y -= 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) input.x -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) input.x += 1f;
            }
            if (Gamepad.current != null)
            {
                Vector2 stick = Gamepad.current.leftStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f) input = stick;
            }
#endif
            return input.sqrMagnitude > 1f ? input.normalized : input;
        }

        private static bool WasBoostPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            bool key = kb != null && (kb.leftShiftKey.wasPressedThisFrame || kb.rightShiftKey.wasPressedThisFrame);
            bool pad = Gamepad.current != null && Gamepad.current.rightTrigger.wasPressedThisFrame;
            return key || pad;
#else
            return Input.GetKeyDown(KeyCode.LeftShift);
#endif
        }

#if UNITY_EDITOR
        public void EditorSetup(Transform visualRoot, SpriteRenderer renderer, ParticleSystem boostFx)
        {
            visual = visualRoot;
            visualRenderer = renderer;
            boostParticles = boostFx;
        }
#endif
    }
}
