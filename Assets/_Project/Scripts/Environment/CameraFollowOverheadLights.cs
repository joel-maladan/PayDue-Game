using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    // Keep the shadow-casting sun aligned with the pixel grid.
    [DefaultExecutionOrder(200)]
    public class CameraFollowOverheadLights : MonoBehaviour
    {
        [Header("Referensi Kamera & Lampu Sorot Atas")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light2D overheadKeySpot;
        private PixelLight2DManager lightingManager;

        [Header("Key Overhead Spotlight (1 Arah Bayangan Rapi)")]
        [SerializeField, Range(-45f, 45f)] private float sunAngleDegrees = 12f;
        [SerializeField] private float keyHeightAboveCam = 13.5f;
        [SerializeField] private float shallowKeyIntensity = 1.08f;
        [SerializeField] private float twilightKeyIntensity = 0.52f;
        [SerializeField] private float deepKeyIntensity = 0.06f;
        [SerializeField] private Color shallowKeyColor = new Color(0.82f, 1.00f, 0.90f, 1f);
        [SerializeField] private Color twilightKeyColor = new Color(0.45f, 0.88f, 0.85f, 1f);
        [SerializeField] private Color deepKeyColor = new Color(0.16f, 0.42f, 0.55f, 1f);
        [Tooltip("Snap posisi sun spot ke grid 1/PPU supaya tepi band cahaya tidak merayap sub-piksel. 0 = mati.")]
        [SerializeField, Min(0f)] private float lightPixelSnapPPU = 32f;

        private void Awake() => TryGetComponent(out lightingManager);

        private void Start()
        {
            if (targetCamera == null) targetCamera = Camera.main;
            if (targetCamera != null)
            {
                float depth01 = DepthAtmosphereController.Instance != null
                    ? DepthAtmosphereController.Instance.DepthNormalized
                    : 0f;
                SyncToCamera(targetCamera.transform.position, depth01);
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

            SyncToCamera(targetCamera.transform.position, depth01);
        }

        public void SyncToCamera(Vector3 camPos, float depth01)
        {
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

                var profile = lightingManager ? lightingManager.profile : null;
                if (profile)
                {
                    overheadKeySpot.intensity = profile.sunIntensity.Evaluate(depth01);
                    overheadKeySpot.color = profile.sun.Evaluate(depth01);
                }
                else if (depth01 < 0.45f)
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
        }
    }
}
