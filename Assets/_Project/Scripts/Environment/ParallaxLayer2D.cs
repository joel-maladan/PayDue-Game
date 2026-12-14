using UnityEngine;
using UnityEngine.Rendering;

namespace PayDue
{
    /// <summary>
    /// Lapisan latar parallax sederhana untuk scene 2D.
    /// Posisi lapisan = posisi awal + (posisi kamera - posisi awal) * factor.
    /// factor 0 = diam bersama dunia (paling dekat), 1 = menempel ke kamera (paling jauh).
    /// Posisi diperbarui tepat sebelum kamera game merender (setelah Cinemachine bergerak),
    /// lalu di-snap ke grid piksel supaya tidak bergetar dengan PixelPerfectCamera.
    /// </summary>
    public class ParallaxLayer2D : MonoBehaviour
    {
        [Tooltip("0 = diam bersama dunia, 1 = ikut kamera penuh. Makin jauh lapisan, makin besar nilainya.")]
        [SerializeField] private Vector2 factor = new Vector2(0.5f, 0.5f);

        [Tooltip("Pixels per unit kamera (PixelPerfectCamera). 0 = tanpa snap.")]
        [SerializeField] private float pixelsPerUnit = 32f;

        private Vector3 basePosition;
        private bool hasBase;

        public Vector2 Factor
        {
            get => factor;
            set => factor = value;
        }

        private void Awake()
        {
            basePosition = transform.position;
            hasBase = true;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            if (hasBase) transform.position = basePosition;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (!hasBase || cam == null || cam.cameraType != CameraType.Game) return;
            if (Camera.main != null && cam != Camera.main) return;

            Vector2 camPos = cam.transform.position;
            Vector2 offset = (camPos - (Vector2)basePosition) * factor;
            Vector3 p = basePosition + (Vector3)offset;

            if (pixelsPerUnit > 0f)
            {
                p.x = Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit;
                p.y = Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit;
            }

            transform.position = p;
        }
    }
}
