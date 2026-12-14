using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Gelembung oksigen boss fight (Spec Bagian 5): muncul saat transisi fase, harus diambil sendiri oleh Acep,
    /// memulihkan sebagian oksigen, lalu pecah. Tidak hilang sendiri; BossBrainRunner membersihkannya
    /// saat fase berikutnya selesai.
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public class OxygenBubblePickup : MonoBehaviour
    {
        [SerializeField] private float restorePercent = 0.25f;
        [SerializeField] private float appearDuration = 0.5f;
        [SerializeField] private float bobAmplitude = 0.18f;
        [SerializeField] private float bobPeriod = 2.2f;
        [SerializeField] private float pulseAmount = 0.06f;

        private Vector3 basePosition;
        private Vector3 baseScale;
        private float age;
        private float phaseOffset;
        private Light2D glow;
        private float glowIntensity;
        private bool collected;

        public bool IsCollected => collected;

        /// <summary>Dipanggil spawner tepat setelah dibuat.</summary>
        public void Init(float restore)
        {
            restorePercent = restore;
        }

        private void Awake()
        {
            basePosition = transform.position;
            baseScale = transform.localScale;
            phaseOffset = Random.value * 10f;
            glow = GetComponentInChildren<Light2D>();
            if (glow != null) glowIntensity = glow.intensity;
            GetComponent<CircleCollider2D>().isTrigger = true;
            transform.localScale = Vector3.zero;
        }

        private void Update()
        {
            // Waktu boss: gelembung tetap hidup saat Acep slow-mo, beku saat pause/hit-stop.
            float dt = BossTime.Delta;
            age += dt;

            float appear = Mathf.Clamp01(age / Mathf.Max(0.01f, appearDuration));
            appear = 1f - (1f - appear) * (1f - appear); // ease-out
            float pulse = 1f + Mathf.Sin((age + phaseOffset) * 5f) * pulseAmount;
            transform.localScale = baseScale * (appear * pulse);

            float bob = Mathf.Sin((age + phaseOffset) * Mathf.PI * 2f / Mathf.Max(0.1f, bobPeriod)) * bobAmplitude;
            transform.position = basePosition + new Vector3(0f, bob, 0f);

            if (glow != null) glow.intensity = glowIntensity * appear * (0.85f + 0.15f * pulse);
        }

        private void OnTriggerEnter2D(Collider2D other) => TryCollect(other);
        private void OnTriggerStay2D(Collider2D other) => TryCollect(other);

        private void TryCollect(Collider2D other)
        {
            if (collected || age < appearDuration * 0.5f) return;
            if (other.GetComponentInParent<PlayerMovement>() == null) return;

            OxygenSystem oxygen = OxygenSystem.Instance;
            if (oxygen == null || oxygen.IsOutOfOxygen) return;

            collected = true;
            oxygen.AddOxygen(restorePercent * oxygen.MaxOxygen);
            BossVfx.Burst(transform.position, BossVfx.BubblePop);
            Destroy(gameObject);
        }

        /// <summary>Hilang tanpa memulihkan oksigen (fase berikutnya selesai).</summary>
        public void Dismiss()
        {
            if (collected) return;
            collected = true;
            BossVfx.Burst(transform.position, BossVfx.BubblePop);
            Destroy(gameObject);
        }
    }
}
