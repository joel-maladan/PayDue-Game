using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Suasana pagi di Lapak: menerapkan angka cahaya & debu dari LapakTuning ke Light2D dan ParticleSystem di scene.
    /// Sinar jendela/pintu berayun pelan seperti awan lewat. UI (Canvas Overlay) tidak terkena cahaya,
    /// jadi keterbacaan HUD dan akuarium tidak berubah.
    /// </summary>
    public class LapakAtmosphere : MonoBehaviour
    {
        [SerializeField] private Light2D globalLight;
        [SerializeField] private Light2D windowBeam;
        [SerializeField] private Light2D doorBeam;
        [SerializeField] private ParticleSystem[] dustSystems;

        [Tooltip("Kosong = pakai Resources/Lapak/LapakTuning")]
        [SerializeField] private LapakTuning tuning;

        private LapakTuning Tuning => LapakTuning.Resolve(tuning);

        private void Awake()
        {
            Apply();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            if (!Application.isPlaying) return;
            Apply();
        }
#endif

        /// <summary>Terapkan ulang semua angka (bisa dipanggil setelah tuning diubah saat Play).</summary>
        public void Apply()
        {
            LapakTuning t = Tuning;
            if (t == null) return;

            if (globalLight != null)
            {
                globalLight.color = t.morningAmbientColor;
                globalLight.intensity = t.morningAmbientIntensity;
            }
            if (windowBeam != null) windowBeam.color = t.sunBeamColor;
            if (doorBeam != null) doorBeam.color = t.sunBeamColor;
            ApplyBeamIntensity(1f);
            if (globalLight && globalLight.TryGetComponent<PixelLight2DManager>(out var palette))
                palette.ApplyPalette();

            if (dustSystems == null) return;
            for (int i = 0; i < dustSystems.Length; i++)
            {
                ParticleSystem ps = dustSystems[i];
                if (ps == null) continue;

                ParticleSystem.MainModule main = ps.main;
                main.startLifetime = new ParticleSystem.MinMaxCurve(t.dustLifetime * 0.6f, t.dustLifetime);
                main.startSize = new ParticleSystem.MinMaxCurve(t.dustSize.x, t.dustSize.y);
                main.startColor = t.dustColor;
                main.startSpeed = new ParticleSystem.MinMaxCurve(0f, t.dustDriftSpeed);
                main.maxParticles = Mathf.Max(8, Mathf.CeilToInt(t.dustRate * t.dustLifetime * 1.5f));

                ParticleSystem.EmissionModule emission = ps.emission;
                emission.rateOverTime = t.dustRate;
                emission.enabled = t.dustRate > 0f;

                ParticleSystem.NoiseModule noise = ps.noise;
                noise.strength = t.dustDriftSpeed;
            }
        }

        private void Update()
        {
            LapakTuning t = Tuning;
            if (t == null || t.sunBeamSway <= 0f) return;

            // Dua gelombang lambat yang tidak sefase supaya tidak terasa berulang
            float phase = Time.time * (Mathf.PI * 2f) / Mathf.Max(1f, t.sunBeamSwayPeriod);
            float wave = Mathf.Sin(phase) * 0.65f + Mathf.Sin(phase * 0.37f + 1.3f) * 0.35f;
            ApplyBeamIntensity(1f + wave * t.sunBeamSway);
        }

        private void ApplyBeamIntensity(float multiplier)
        {
            LapakTuning t = Tuning;
            if (t == null) return;
            if (windowBeam != null) windowBeam.intensity = t.windowBeamIntensity * multiplier;
            if (doorBeam != null) doorBeam.intensity = t.doorBeamIntensity * multiplier;
        }
    }
}
