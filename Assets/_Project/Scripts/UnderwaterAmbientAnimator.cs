using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Menganimasikan efek atmosfer bawah air secara halus:
    /// - Denyut & ayunan ringan pada sinar permukaan (God Rays Light2D).
    /// - Gerakan pelan overlay caustics di dekat permukaan air.
    /// - Opsional: sedikit memperkuat vignette saat oksigen menipis.
    /// </summary>
    public class UnderwaterAmbientAnimator : MonoBehaviour
    {
        [Header("Sinar Permukaan (God Rays)")]
        [SerializeField] private Light2D[] godRays;
        [SerializeField] private float rayPulseSpeed = 0.85f;
        [SerializeField] private float rayPulseAmount = 0.16f;
        [SerializeField] private float raySwayDegrees = 2.2f;
        [SerializeField] private float raySwaySpeed = 0.45f;

        [Header("Overlay Caustics Permukaan")]
        [SerializeField] private Transform causticsTransform;
        [SerializeField] private float causticsDriftX = 0.45f;
        [SerializeField] private float causticsDriftSpeed = 0.6f;

        private float[] baseIntensities;
        private float[] baseVolumeIntensities;
        private Quaternion[] baseRotations;
        private Vector3 causticsBasePos;
        private bool overheadLightsControlledExternally;

        private void Awake()
        {
            overheadLightsControlledExternally = GetComponent<CameraFollowOverheadLights>() != null;

            if (!overheadLightsControlledExternally && godRays != null && godRays.Length > 0)
            {
                baseIntensities = new float[godRays.Length];
                baseVolumeIntensities = new float[godRays.Length];
                baseRotations = new Quaternion[godRays.Length];
                for (int i = 0; i < godRays.Length; i++)
                {
                    if (godRays[i] != null)
                    {
                        baseIntensities[i] = godRays[i].intensity;
                        baseVolumeIntensities[i] = godRays[i].volumeIntensity;
                        baseRotations[i] = godRays[i].transform.localRotation;
                    }
                }
            }

            if (causticsTransform != null)
            {
                causticsBasePos = causticsTransform.localPosition;
            }
        }

        private void Update()
        {
            float t = Time.time;
            float depth01 = DepthAtmosphereController.Instance != null ? DepthAtmosphereController.Instance.DepthNormalized : 0f;
            float depthAttenuation = Mathf.Clamp01(1f - depth01 * 1.45f);

            if (!overheadLightsControlledExternally && godRays != null && baseIntensities != null)
            {
                for (int i = 0; i < godRays.Length; i++)
                {
                    Light2D ray = godRays[i];
                    if (ray == null) continue;

                    float phase = i * 1.73f;
                    float pulse = Mathf.Sin(t * rayPulseSpeed + phase) * rayPulseAmount;
                    ray.intensity = Mathf.Max(0.05f, baseIntensities[i] + pulse) * depthAttenuation;

                    if (baseVolumeIntensities != null && baseVolumeIntensities[i] > 0f)
                    {
                        ray.volumeIntensity = baseVolumeIntensities[i] * depthAttenuation;
                    }

                    float sway = Mathf.Sin(t * raySwaySpeed + phase * 0.7f) * raySwayDegrees;
                    ray.transform.localRotation = baseRotations[i] * Quaternion.Euler(0f, 0f, sway);
                }
            }

            if (causticsTransform != null)
            {
                float offsetX = Mathf.Sin(t * causticsDriftSpeed) * causticsDriftX;
                float offsetY = Mathf.Cos(t * causticsDriftSpeed * 0.7f) * 0.08f;
                causticsTransform.localPosition = causticsBasePos + new Vector3(offsetX, offsetY, 0f);
            }
        }
    }
}
