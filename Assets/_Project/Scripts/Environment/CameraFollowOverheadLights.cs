using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Keeps the overhead sunlight key spotlight, SunRim spotlight, and volumetric God-Ray
    /// spotlights anchored above the active camera viewport so directional shadows and light
    /// shafts track the player across X and Y (with subtle horizontal parallax on god rays)
    /// and fade naturally with ocean depth.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class CameraFollowOverheadLights : MonoBehaviour
    {
        [Header("Referensi Kamera & Lampu Sorot Atas")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light2D overheadKeySpot;
        [SerializeField] private Light2D sunRimSpot;
        [SerializeField] private Light2D[] godRaySpots;

        [Header("Key Overhead Spotlight (1 Arah Bayangan Rapi)")]
        [SerializeField, Range(-45f, 45f)] private float sunAngleDegrees = 12f;
        [SerializeField] private float keyHeightAboveCam = 13.5f;
        [SerializeField] private float shallowKeyIntensity = 1.08f;
        [SerializeField] private float twilightKeyIntensity = 0.52f;
        [SerializeField] private float deepKeyIntensity = 0.06f;
        [SerializeField] private Color shallowKeyColor = new Color(0.82f, 1.00f, 0.90f, 1f);
        [SerializeField] private Color twilightKeyColor = new Color(0.45f, 0.88f, 0.85f, 1f);
        [SerializeField] private Color deepKeyColor = new Color(0.16f, 0.42f, 0.55f, 1f);
        [Tooltip("Snap posisi sun spot & SunRim ke grid 1/PPU supaya tepi band cahaya tidak merayap sub-piksel. 0 = mati.")]
        [SerializeField, Min(0f)] private float lightPixelSnapPPU = 32f;

        [Header("Volumetric God-Ray Spotlights (Parallax + Sway)")]
        [SerializeField] private float godRayHeightAboveCam = 9.5f;
        [SerializeField] private float[] godRayBaseOffsetsX = { -6.5f, 1.2f, 8.8f };
        [SerializeField, Range(0f, 1f)] private float horizontalParallaxFactor = 0.25f;
        [SerializeField] private float wrapSpanX = 26f;
        [SerializeField] private float edgeFadeStartX = 10.5f;
        [SerializeField] private float rayPulseSpeed = 0.85f;
        [SerializeField] private float rayPulseAmount = 0.14f;
        [SerializeField] private float raySwayDegrees = 2.4f;
        [SerializeField] private float raySwaySpeed = 0.45f;

        private float[] baseRayIntensities;
        private float[] baseRayVolIntensities;

        private void Awake()
        {
            CacheBaseRayValues();
        }

        private void Start()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera != null)
            {
                float depth01 = DepthAtmosphereController.Instance != null
                    ? DepthAtmosphereController.Instance.DepthNormalized
                    : 0f;
                SyncToCamera(targetCamera.transform.position, depth01, Time.time);
            }
        }

        private void LateUpdate()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }

            float depth01 = DepthAtmosphereController.Instance != null
                ? DepthAtmosphereController.Instance.DepthNormalized
                : 0f;

            SyncToCamera(targetCamera.transform.position, depth01, Time.time);
        }

        public void SyncToCamera(Vector3 camPos, float depth01, float time)
        {
            if (baseRayIntensities == null && godRaySpots != null)
            {
                CacheBaseRayValues();
            }

            // In URP 2D, Point/Spot Light2D with Z=0 aims UP (+Y); Z=180-angle aims down-left by angle.
            float baseZAngle = 180f - sunAngleDegrees;
            Quaternion baseAim = Quaternion.Euler(0f, 0f, baseZAngle);
            float tanAngle = Mathf.Tan(sunAngleDegrees * Mathf.Deg2Rad);

            float keyOffsetX = keyHeightAboveCam * tanAngle;
            Vector3 keyPos = new Vector3(camPos.x + keyOffsetX, camPos.y + keyHeightAboveCam, 0f);
            if (lightPixelSnapPPU > 0f)
            {
                keyPos.x = Mathf.Round(keyPos.x * lightPixelSnapPPU) / lightPixelSnapPPU;
                keyPos.y = Mathf.Round(keyPos.y * lightPixelSnapPPU) / lightPixelSnapPPU;
            }

            if (overheadKeySpot != null)
            {
                overheadKeySpot.transform.position = keyPos;
                overheadKeySpot.transform.rotation = baseAim;

                if (depth01 < 0.45f)
                {
                    float t = depth01 / 0.45f;
                    overheadKeySpot.intensity = Mathf.Lerp(shallowKeyIntensity, twilightKeyIntensity, t);
                    overheadKeySpot.color = Color.Lerp(shallowKeyColor, twilightKeyColor, t);
                }
                else
                {
                    float t = (depth01 - 0.45f) / 0.55f;
                    overheadKeySpot.intensity = Mathf.Lerp(twilightKeyIntensity, deepKeyIntensity, t);
                    overheadKeySpot.color = Color.Lerp(twilightKeyColor, deepKeyColor, t);
                }
            }

            if (sunRimSpot != null)
            {
                sunRimSpot.transform.position = keyPos;
                sunRimSpot.transform.rotation = baseAim;
            }

            if (godRaySpots == null || godRaySpots.Length == 0) return;

            float rayDepthFade = Mathf.Clamp01(1f - depth01 * 1.45f);
            float slantX = godRayHeightAboveCam * tanAngle;
            float halfSpan = wrapSpanX * 0.5f;

            for (int i = 0; i < godRaySpots.Length; i++)
            {
                Light2D ray = godRaySpots[i];
                if (ray == null) continue;

                float baseX = (godRayBaseOffsetsX != null && i < godRayBaseOffsetsX.Length)
                    ? godRayBaseOffsetsX[i]
                    : ((i - 1) * 7.5f);

                float rawX = baseX - camPos.x * horizontalParallaxFactor;
                float wrappedX = Mathf.Repeat(rawX + halfSpan, wrapSpanX) - halfSpan;
                float edgeFade = 1f - Mathf.InverseLerp(edgeFadeStartX, halfSpan, Mathf.Abs(wrappedX));

                ray.transform.position = new Vector3(camPos.x + wrappedX + slantX, camPos.y + godRayHeightAboveCam, 0f);

                float sway = Mathf.Sin(time * raySwaySpeed + i * 1.21f) * raySwayDegrees;
                ray.transform.rotation = Quaternion.Euler(0f, 0f, baseZAngle + sway);

                float baseInt = (baseRayIntensities != null && i < baseRayIntensities.Length) ? baseRayIntensities[i] : 0.52f;
                float baseVol = (baseRayVolIntensities != null && i < baseRayVolIntensities.Length) ? baseRayVolIntensities[i] : 0.30f;

                float pulse = Mathf.Sin(time * rayPulseSpeed + i * 1.73f) * rayPulseAmount;
                ray.intensity = Mathf.Max(0.02f, baseInt + pulse) * rayDepthFade * edgeFade;
                ray.volumeIntensity = baseVol * rayDepthFade * edgeFade;
            }
        }

        private void CacheBaseRayValues()
        {
            if (godRaySpots == null) return;

            baseRayIntensities = new float[godRaySpots.Length];
            baseRayVolIntensities = new float[godRaySpots.Length];
            for (int i = 0; i < godRaySpots.Length; i++)
            {
                if (godRaySpots[i] != null)
                {
                    baseRayIntensities[i] = godRaySpots[i].intensity > 0.01f ? godRaySpots[i].intensity : ((i == 1) ? 0.62f : 0.48f);
                    baseRayVolIntensities[i] = godRaySpots[i].volumeIntensity > 0.01f ? godRaySpots[i].volumeIntensity : ((i == 1) ? 0.34f : 0.28f);
                }
            }
        }
    }
}
