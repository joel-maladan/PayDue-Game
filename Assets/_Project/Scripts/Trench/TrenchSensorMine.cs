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

        private void Awake()
        {
            detector = GetComponent<CircleCollider2D>();
            detector.isTrigger = true;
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
            if (body != null) body.color = on ? blinkColor : idleColor;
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
            if (body != null) body.gameObject.SetActive(true);
            if (rangeIndicator != null) rangeIndicator.gameObject.SetActive(true);
            if (detector != null) detector.enabled = true;
            ApplyIdleVisual();
        }

        private void ApplyIdleVisual()
        {
            if (body != null) body.color = idleColor;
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
