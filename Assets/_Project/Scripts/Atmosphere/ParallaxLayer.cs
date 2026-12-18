using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PayDue.Atmosphere
{
    /// <summary>
    /// Lapisan parallax untuk scene laut (Sunpetall Bay).
    ///
    /// Faktor = kecepatan geser lapisan di layar relatif ke bidang gameplay:
    ///   0 = ikut kamera penuh (jauh tak terhingga), 1 = diam di dunia seperti tilemap.
    ///   Contoh: BG Far 0.1/0.05, BG Mid 0.25/0.15, BG Near 0.45/0.3.
    ///
    /// Posisi dihitung absolut dari offset kamera terhadap titik acuan (bukan akumulasi delta),
    /// jadi tidak bisa drift. Update dilakukan tepat sebelum kamera game merender
    /// (setelah Cinemachine bergerak), lalu di-snap ke grid 1/PPU supaya tidak shimmer.
    ///
    /// Wrap horizontal: isi wrapWidth dengan lebar satu salinan konten yang bisa diulang.
    /// Lapisan akan "melompat" sejauh wrapWidth supaya selalu menutupi kamera.
    /// Aktifkan createWrapCopies untuk menggandakan anak-anaknya ke kiri dan kanan otomatis.
    /// </summary>
    [DisallowMultipleComponent]
    public class ParallaxLayer : MonoBehaviour
    {
        public enum ReferenceMode
        {
            [Tooltip("Titik acuan = posisi kamera di frame pertama yang dirender.")]
            CameraAtStart,
            [Tooltip("Titik acuan = manualReferencePoint (posisi kamera saat lapisan berada di posisi aslinya).")]
            ManualPoint
        }

        [Header("Faktor Parallax (0 = ikut kamera, 1 = diam di dunia)")]
        [Tooltip("Kecepatan geser horizontal. Makin jauh lapisan, makin kecil.")]
        [Range(0f, 1f)] [SerializeField] private float factorX = 0.25f;

        [Tooltip("Kecepatan geser vertikal. Biasanya lebih kecil dari X. Pakai 1 untuk konten yang ditata di koordinat dunia (mis. tilemap) supaya tidak 'memampat'.")]
        [Range(0f, 1f)] [SerializeField] private float factorY = 0.15f;

        [Header("Titik Acuan")]
        [SerializeField] private ReferenceMode referenceMode = ReferenceMode.CameraAtStart;

        [Tooltip("Dipakai bila referenceMode = ManualPoint.")]
        [SerializeField] private Vector2 manualReferencePoint = Vector2.zero;

        [Header("Pixel Snap")]
        [Tooltip("Ambil PPU dari PixelPerfectCamera di kamera bila ada.")]
        [SerializeField] private bool autoPixelsPerUnit = true;

        [Tooltip("PPU untuk snap bila tidak otomatis / tidak ada PixelPerfectCamera. 0 = tanpa snap.")]
        [Min(0f)] [SerializeField] private float pixelsPerUnit = 32f;

        [Header("Wrap Horizontal (opsional)")]
        [Tooltip("Lebar satu salinan konten (unit dunia). 0 = wrap mati.")]
        [Min(0f)] [SerializeField] private float wrapWidth = 0f;

        [Tooltip("Saat Awake, gandakan semua anak langsung ke kiri & kanan sejauh wrapWidth.")]
        [SerializeField] private bool createWrapCopies = false;

        private Vector3 basePosition;
        private Vector2 cameraReference;
        private bool hasBase;
        private bool hasReference;
        private Camera targetCamera;
        private float resolvedPpu;

        public float FactorX { get => factorX; set => factorX = Mathf.Clamp01(value); }
        public float FactorY { get => factorY; set => factorY = Mathf.Clamp01(value); }

        /// <summary>Posisi dunia lapisan saat kamera tepat di titik acuan.</summary>
        public Vector3 BasePosition => basePosition;

        private void Awake()
        {
            basePosition = transform.position;
            hasBase = true;

            if (referenceMode == ReferenceMode.ManualPoint)
            {
                cameraReference = manualReferencePoint;
                hasReference = true;
            }

            if (createWrapCopies && wrapWidth > 0f)
                CreateWrapCopies();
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

        /// <summary>Jadikan posisi kamera saat ini sebagai titik acuan baru (mis. setelah teleport besar).</summary>
        public void RecaptureReference()
        {
            hasReference = false;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            SyncToCamera(cam);
        }

        /// <summary>
        /// Taruh lapisan di posisi parallax untuk kamera ini. Murni dari basePosition + posisi kamera, jadi aman
        /// dipanggil berkali-kali per frame — skrip lain boleh memanggilnya dulu sebelum membaca bounds lapisan
        /// (urutan callback beginCameraRendering tidak dijamin).
        /// </summary>
        public void SyncToCamera(Camera cam)
        {
            if (!hasBase || cam == null || cam.cameraType != CameraType.Game) return;
            Camera main = Camera.main;
            if (main != null && cam != main) return;

            if (targetCamera != cam)
            {
                targetCamera = cam;
                resolvedPpu = ResolvePixelsPerUnit(cam);
            }

            Vector2 camPos = cam.transform.position;
            if (!hasReference)
            {
                cameraReference = camPos;
                hasReference = true;
            }

            Vector2 camOffset = camPos - cameraReference;
            Vector3 p = basePosition;
            p.x += camOffset.x * (1f - factorX);
            p.y += camOffset.y * (1f - factorY);

            if (wrapWidth > 0f)
            {
                // Geser lapisan per kelipatan wrapWidth supaya pusatnya selalu dekat kamera.
                float k = Mathf.Round((camPos.x - p.x) / wrapWidth);
                p.x += k * wrapWidth;
            }

            if (resolvedPpu > 0f)
            {
                p.x = Mathf.Round(p.x * resolvedPpu) / resolvedPpu;
                p.y = Mathf.Round(p.y * resolvedPpu) / resolvedPpu;
            }

            transform.position = p;
        }

        private float ResolvePixelsPerUnit(Camera cam)
        {
            if (autoPixelsPerUnit && cam.TryGetComponent(out PixelPerfectCamera ppc) && ppc.enabled)
                return ppc.assetsPPU;
            return pixelsPerUnit;
        }

        private void CreateWrapCopies()
        {
            int count = transform.childCount;
            var originals = new Transform[count];
            for (int i = 0; i < count; i++) originals[i] = transform.GetChild(i);

            foreach (Transform child in originals)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    Transform copy = Instantiate(child, transform);
                    copy.name = child.name + (side < 0 ? " (wrap L)" : " (wrap R)");
                    copy.localPosition = child.localPosition + new Vector3(side * wrapWidth / Mathf.Max(0.0001f, transform.lossyScale.x), 0f, 0f);
                    copy.localRotation = child.localRotation;
                    copy.localScale = child.localScale;
                }
            }
        }

        [ContextMenu("Isi wrapWidth dari lebar renderer anak")]
        private void FillWrapWidthFromRenderers()
        {
            var renderers = GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Debug.LogWarning($"[ParallaxLayer] {name}: tidak ada renderer anak untuk mengukur lebar.", this);
                return;
            }

            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            wrapWidth = b.size.x;
        }

        private void OnValidate()
        {
            if (factorY > factorX && factorY < 1f)
            {
                // Hanya pengingat; tidak dipaksa karena konten berbasis dunia boleh memakai Y = 1.
                Debug.LogWarning($"[ParallaxLayer] {name}: factorY ({factorY}) > factorX ({factorX}). Biasanya Y lebih kecil dari X.", this);
            }
        }
    }
}
