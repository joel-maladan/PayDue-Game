using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Ranjau sensor (Spec US-47): saat kapal masuk radius deteksi, berkedip selama TrenchConfig.sensorMineDelay,
    /// lalu meledak di area sekitarnya. Kalau kapal masih dalam radius ledakan → RegisterHit(Mine).
    /// Setelah meledak nonaktif sampai ruangan di-reset.
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public class TrenchSensorMine : MonoBehaviour, ITrenchResettable
    {
        [Tooltip("Radius ledakan (unit dunia). Radius deteksi = ukuran CircleCollider2D.")]
        [SerializeField, Min(0.1f)] private float blastRadius = 2.6f;
        [SerializeField] private SpriteRenderer body;
        [Tooltip("Lingkaran penanda radius deteksi (opsional).")]
        [SerializeField] private SpriteRenderer rangeIndicator;
        [SerializeField] private Color idleColor = new Color(0.55f, 0.6f, 0.65f, 1f);
        [SerializeField] private Color blinkColor = new Color(1f, 0.2f, 0.15f, 1f);

        private enum State { Idle, Arming, Exploded }

        private State state;
        private float explodeAt;
        private float nextBlinkSound;
        private CircleCollider2D detector;

        // Versi pixel art: kedip = ganti frame lensa (bukan mewarnai badan), plus badan menggembung menjelang meledak.
        private Sprite[] pixelFrames;
        private Vector3 bodyBaseScale = Vector3.one;

        private void Awake()
        {
            detector = GetComponent<CircleCollider2D>();
            detector.isTrigger = true;
            TrenchPixelFx fx = TrenchPixelFx.Instance;
            if (fx != null && body != null && fx.sensorMine != null && fx.sensorMine.Length >= 2 && fx.sensorMine[0] != null)
            {
                pixelFrames = fx.sensorMine;
                body.sprite = pixelFrames[0];
            }
            if (body != null) bodyBaseScale = body.transform.localScale;
            ApplyIdleVisual();
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (state != State.Idle) return;
            if (other.GetComponentInParent<SubmarineController>() == null) return;

            TrenchConfig cfg = TrenchGame.Instance != null ? TrenchGame.Instance.Config : null;
            state = State.Arming;
            explodeAt = Time.time + (cfg != null ? cfg.sensorMineDelay : 1f);
            nextBlinkSound = 0f;
        }

        private void Update()
        {
            if (state != State.Arming) return;

            float remaining = explodeAt - Time.time;
            // Kedip makin cepat menjelang ledakan.
            float rate = Mathf.Lerp(16f, 6f, Mathf.Clamp01(remaining));
            bool on = Mathf.Repeat(Time.time * rate, 1f) < 0.5f;
            if (body != null)
            {
                if (pixelFrames != null)
                {
                    body.sprite = pixelFrames[on ? 1 : 0];
                    // Antisipasi: 0.25 dtk terakhir badan menggembung (squash & stretch) sebelum meledak.
                    float swell = 1f - Mathf.Clamp01(remaining / 0.25f);
                    body.transform.localScale = new Vector3(bodyBaseScale.x * (1f + 0.25f * swell), bodyBaseScale.y * (1f + 0.12f * swell), bodyBaseScale.z);
                }
                else body.color = on ? blinkColor : idleColor;
            }
            if (rangeIndicator != null) rangeIndicator.color = new Color(1f, 0.2f, 0.15f, on ? 0.35f : 0.15f);
            if (Time.time >= nextBlinkSound)
            {
                nextBlinkSound = Time.time + 1f / rate * 2f;
                TrenchAudio.Play(TrenchSfx.SensorBlink, 0.6f);
            }

            if (remaining <= 0f) Explode();
        }

        private void Explode()
        {
            state = State.Exploded;
            TrenchAudio.Play(TrenchSfx.MineExplode);
            SubmarineController.SpawnExplosion(transform.position, blastRadius, new Color(1f, 0.35f, 0.2f, 1f));
            CameraShake.ShakeCamera(0.3f, 0.2f);
            if (body != null) body.gameObject.SetActive(false);
            if (rangeIndicator != null) rangeIndicator.gameObject.SetActive(false);
            detector.enabled = false;

            TrenchGame game = TrenchGame.Instance;
            if (game == null || game.Submarine == null) return;
            Vector2 toSub = game.Submarine.transform.position - transform.position;
            if (toSub.magnitude <= blastRadius) game.ReportHit(TrenchHitSource.Mine, toSub);
        }

        public void ResetHazard()
        {
            state = State.Idle;
            if (body != null)
            {
                body.gameObject.SetActive(true);
                body.transform.localScale = bodyBaseScale;
            }
            if (rangeIndicator != null) rangeIndicator.gameObject.SetActive(true);
            if (detector != null) detector.enabled = true;
            ApplyIdleVisual();
        }

        private void ApplyIdleVisual()
        {
            if (body != null)
            {
                body.color = pixelFrames != null ? Color.white : idleColor;
                if (pixelFrames != null) body.sprite = pixelFrames[0];
            }
            if (rangeIndicator != null) rangeIndicator.color = new Color(1f, 0.4f, 0.3f, 0.12f);
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.3f, 0.2f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, blastRadius);
        }

#if UNITY_EDITOR
        public void EditorSetup(SpriteRenderer mineBody, SpriteRenderer range, float blast)
        {
            body = mineBody;
            rangeIndicator = range;
            blastRadius = blast;
        }
#endif
    }
}
