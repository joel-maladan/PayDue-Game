using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Titik semburan gelembung oksigen (Oxygen Vent) bercahaya tosca cerah (#5CE5DB) di Tier 2 & Tier 3.
    /// Saat Acep berenang melewatinya, oksigen terisi ulang lalu vent masuk masa cooldown agar tidak bisa di-camp terus.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class OxygenVent : MonoBehaviour
    {
        [Header("Pengaturan Oksigen & Cooldown")]
        [Tooltip("Jumlah oksigen (detik) yang dipulihkan saat pemain melewati vent ini")]
        [SerializeField, Min(5f)] private float oxygenRestoreSeconds = 30f;

        [Tooltip("Waktu tunggu (detik) sebelum vent aktif kembali")]
        [SerializeField, Min(1f)] private float cooldownSeconds = 20f;

        [SerializeField] private string playerTag = "Player";

        [Header("Visual & Cahaya (#5CE5DB)")]
        [SerializeField] private Light2D ventLight;
        [SerializeField] private ParticleSystem bubbleParticles;
        [SerializeField] private float readyLightIntensity = 1.25f;
        [SerializeField] private float cooldownLightIntensity = 0.22f;
        [SerializeField] private Color ventGlowColor = new Color(0.361f, 0.898f, 0.859f, 1f); // #5CE5DB

        [Header("Events")]
        public UnityEvent onOxygenRestored;

        private PixelDynamicLight2D pixelGlow;
        private float cooldownTimer;
        private float readyBubbleRate = 12f;

        public bool IsReady => cooldownTimer <= 0f;
        public float CooldownRemaining => Mathf.Max(0f, cooldownTimer);

        private void Awake()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null) col.isTrigger = true;

            pixelGlow = GetComponentInChildren<PixelDynamicLight2D>();
            if (ventLight == null) ventLight = GetComponentInChildren<Light2D>();
            if (bubbleParticles == null) bubbleParticles = GetComponentInChildren<ParticleSystem>();

            if (pixelGlow) pixelGlow.color = ventGlowColor;
            if (ventLight) ventLight.color = ventGlowColor;
            SetIntensity(readyLightIntensity);

            if (bubbleParticles != null)
            {
                readyBubbleRate = bubbleParticles.emission.rateOverTime.constant;
                if (readyBubbleRate < 1f) readyBubbleRate = 12f;
            }
        }

        private void Update()
        {
            if (cooldownTimer > 0f)
            {
                cooldownTimer = Mathf.Max(0f, cooldownTimer - Time.deltaTime);
                if (cooldownTimer <= 0f)
                {
                    SetVisualState(true);
                }
            }
            else if (ventLight || pixelGlow)
            {
                float pulse = Mathf.Sin(Time.time * 3.2f) * 0.18f;
                SetIntensity(readyLightIntensity + pulse);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryRestorePlayer(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            TryRestorePlayer(other);
        }

        private void TryRestorePlayer(Collider2D other)
        {
            if (!IsReady || other == null) return;
            if (!IsPlayer(other)) return;
            if (OxygenSystem.Instance == null || OxygenSystem.Instance.IsOutOfOxygen) return;

            OxygenSystem.Instance.AddOxygen(oxygenRestoreSeconds);
            cooldownTimer = cooldownSeconds;
            SetVisualState(false);

            if (bubbleParticles != null)
            {
                bubbleParticles.Emit(18);
            }

            onOxygenRestored?.Invoke();
        }

        private void SetVisualState(bool ready)
        {
            SetIntensity(ready ? readyLightIntensity : cooldownLightIntensity);

            if (bubbleParticles != null)
            {
                var emission = bubbleParticles.emission;
                emission.rateOverTime = ready ? readyBubbleRate : 1.5f;
            }
        }

        private void SetIntensity(float value)
        {
            if (pixelGlow) pixelGlow.intensity = value;
            if (ventLight) ventLight.intensity = value;
        }

        private bool IsPlayer(Collider2D other)
        {
            return other.GetComponentInParent<PlayerMovement>() != null
                || (!string.IsNullOrEmpty(playerTag) && other.CompareTag(playerTag));
        }
    }
}
