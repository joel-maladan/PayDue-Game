using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PayDue.Atmosphere
{
    /// <summary>
    /// God ray dekoratif Sunpetall Bay: sedikit sinar (3-5 di layar) yang besar & lembut,
    /// semuanya miring dengan sudut yang sama dari arah permukaan, bergoyang pelan bersamaan
    /// (fase sedikit beda), memudar makin dalam, dan ikut parallax horizontal di lapis belakang.
    /// Sinar memakai shader PayDue/2D/GodRay (unlit additive): tidak menerangi objek & tanpa bayangan.
    /// Pangkal sinar terkunci di garis permukaan air (koordinat dunia).
    /// </summary>
    [DisallowMultipleComponent]
    public class GodRayField : MonoBehaviour
    {
        [Header("Aset")]
        [Tooltip("Sprite persegi 1x1 unit berpivot atas-tengah (mesh Full Rect).")]
        [SerializeField] private Sprite raySprite;
        [Tooltip("Material dengan shader PayDue/2D/GodRay.")]
        [SerializeField] private Material rayMaterial;
        [SerializeField] private string sortingLayerName = "Background";
        [SerializeField] private int sortingOrder = -37;

        [Header("Susunan")]
        [Tooltip("Jumlah sinar dalam satu bentang wrap.")]
        [SerializeField, Min(1)] private int rayCount = 7;
        [Tooltip("Lebar bentang wrap (unit). Harus > lebar layar + kemiringan sinar supaya lompatan wrap terjadi di luar layar.")]
        [SerializeField, Min(1f)] private float wrapSpan = 44f;
        [Tooltip("Acak posisi tiap sinar di dalam slotnya (proporsi jarak antar-sinar).")]
        [SerializeField, Range(0f, 0.45f)] private float positionJitter = 0.25f;
        [Tooltip("Lebar sinar (unit), acak per sinar.")]
        [SerializeField] private Vector2 widthRange = new Vector2(2.4f, 4.4f);
        [Tooltip("Panjang sinar (unit), acak per sinar.")]
        [SerializeField] private Vector2 lengthRange = new Vector2(24f, 32f);
        [Tooltip("Kecerahan dasar per sinar (alpha), acak per sinar.")]
        [SerializeField] private Vector2 brightnessRange = new Vector2(0.55f, 1f);
        [Tooltip("Seed acak susunan (tetap sama tiap main).")]
        [SerializeField] private int seed = 1207;

        [Header("Arah & Parallax")]
        [Tooltip("Y dunia permukaan air (pangkal sinar).")]
        [SerializeField] private float surfaceY = 10f;
        [Tooltip("Sudut kemiringan sinar dari vertikal (derajat). Samakan dengan sudut matahari.")]
        [SerializeField, Range(-45f, 45f)] private float sunAngleDegrees = 12f;
        [Tooltip("Kecepatan geser horizontal sinar di layar (0 = ikut kamera, 1 = diam di dunia).")]
        [SerializeField, Range(0f, 1f)] private float parallaxFactorX = 0.2f;
        [Tooltip("Snap posisi pangkal ke grid 1/PPU. 0 = mati.")]
        [SerializeField, Min(0f)] private float pixelsPerUnit = 32f;

        [Header("Ayunan (pelan, bersamaan)")]
        [SerializeField, Range(0f, 10f)] private float swayDegrees = 1.6f;
        [Tooltip("Kecepatan ayunan (radian/detik). 0.35 = satu siklus ~18 detik.")]
        [SerializeField, Min(0f)] private float swaySpeed = 0.35f;
        [Tooltip("Beda fase antar-sinar (radian). Kecil = bergoyang hampir bersamaan.")]
        [SerializeField, Range(0f, 3.14f)] private float swayPhaseStep = 0.45f;
        [Tooltip("Variasi kecerahan pelan (Perlin), proporsi.")]
        [SerializeField, Range(0f, 0.5f)] private float brightnessDrift = 0.12f;
        [SerializeField, Min(0f)] private float brightnessDriftSpeed = 0.12f;

        [Header("Pudar Kedalaman (dari DepthAtmosphereController)")]
        [Tooltip("Kecerahan sinar terhadap kedalaman Acep (0 = permukaan, 1 = dasar).")]
        [SerializeField] private AnimationCurve brightnessByDepth = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(0.2f, 0.85f), new Keyframe(0.5f, 0.2f), new Keyframe(0.7f, 0f));

        public PixelLight2DManager lightingManager;

        private class Ray
        {
            public Transform tr;
            public SpriteRenderer sr;
            public float baseX;
            public float brightness;
            public float noiseSeed;
        }

        private readonly List<Ray> rays = new List<Ray>();

        private void Start()
        {
            if (raySprite == null || rayMaterial == null)
            {
                Debug.LogWarning($"[GodRayField] {name}: raySprite/rayMaterial belum diisi, god ray dimatikan.", this);
                enabled = false;
                return;
            }
            BuildRays();
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void BuildRays()
        {
            var rng = new System.Random(seed);
            float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

            float spacing = wrapSpan / rayCount;
            for (int i = 0; i < rayCount; i++)
            {
                var go = new GameObject($"GodRay_{i:00}");
                go.layer = gameObject.layer;
                go.transform.SetParent(transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = raySprite;
                sr.sharedMaterial = rayMaterial;
                sr.sortingLayerName = sortingLayerName;
                sr.sortingOrder = sortingOrder;
                go.transform.localScale = new Vector3(Rand(widthRange.x, widthRange.y), Rand(lengthRange.x, lengthRange.y), 1f);

                rays.Add(new Ray
                {
                    tr = go.transform,
                    sr = sr,
                    baseX = (i + 0.5f) * spacing - wrapSpan * 0.5f + Rand(-positionJitter, positionJitter) * spacing,
                    brightness = Rand(brightnessRange.x, brightnessRange.y),
                    noiseSeed = Rand(0f, 100f),
                });
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (rays.Count == 0 || cam == null || cam.cameraType != CameraType.Game) return;
            Camera main = Camera.main;
            if (main != null && cam != main) return;

            float camX = cam.transform.position.x;
            float t = Time.time;
            float half = wrapSpan * 0.5f;

            float depth01 = PayDue.DepthAtmosphereController.Instance != null
                ? PayDue.DepthAtmosphereController.Instance.DepthNormalized
                : 0f;
            float depthFade = Mathf.Clamp01(brightnessByDepth.Evaluate(depth01));

            for (int i = 0; i < rays.Count; i++)
            {
                Ray r = rays[i];

                // Kecepatan geser layar = parallaxFactorX; posisi di-wrap supaya selalu ada sinar di sekitar kamera.
                float screenX = r.baseX - camX * parallaxFactorX;
                float wrapped = Mathf.Repeat(screenX + half, wrapSpan) - half;
                Vector3 p = new Vector3(camX + wrapped, surfaceY, 0f);
                if (pixelsPerUnit > 0f)
                {
                    p.x = Mathf.Round(p.x * pixelsPerUnit) / pixelsPerUnit;
                    p.y = Mathf.Round(p.y * pixelsPerUnit) / pixelsPerUnit;
                }
                r.tr.position = p;

                // Semua sinar miring dengan sudut matahari yang sama; ayunan kecil dengan fase sedikit beda.
                float sway = Mathf.Sin(t * swaySpeed + i * swayPhaseStep) * swayDegrees;
                // Rotasi negatif: ujung bawah sinar condong ke kiri (matahari di kanan atas, sama dengan rig lama).
                r.tr.rotation = Quaternion.Euler(0f, 0f, -sunAngleDegrees + sway);

                float drift = 1f + (Mathf.PerlinNoise(r.noiseSeed, t * brightnessDriftSpeed) - 0.5f) * 2f * brightnessDrift;
                float a = Mathf.Clamp01(r.brightness * drift * depthFade);
                var profile = lightingManager ? lightingManager.profile : null;
                Color tint = profile ? (i % 4 == 1 ? profile.accentRay : profile.ray) : Color.white;
                tint.a = a;
                r.sr.color = tint;
                r.sr.enabled = a > 0.003f;
            }
        }
    }
}
