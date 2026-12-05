using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Mengatur atmosfer laut dinamis berdasarkan kedalaman Y pemain (ala Dave the Diver):
    /// - Semakin turun, cahaya global meredup dari cerah mint-tosca (#91F2C5 / #5CE5DB) ke tosca gelap pekat (#05161B).
    /// - Cahaya senter penyelam (Light_AcepDiver) otomatis menguat saat masuk zona gelap.
    /// - Vignette post-processing ikut menguat di kedalaman.
    /// - Menampilkan Depth Meter ringkas (0m - 120m + nama zona) di bawah bar Oksigen kiri atas.
    /// </summary>
    public class DepthAtmosphereController : MonoBehaviour
    {
        public static DepthAtmosphereController Instance { get; private set; }

        [Header("Referensi Target & Pencahayaan")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private Light2D globalOceanLight;
        [SerializeField] private Light2D diverFlashlight;
        [SerializeField] private Volume globalVolume;
        [SerializeField] private Camera targetCamera;

        [Header("Kalibrasi Kedalaman (World Y -> Meter)")]
        [SerializeField] private float surfaceY = 10f;
        [SerializeField] private float abyssY = -58f;
        [SerializeField, Min(10f)] private float maxDepthMeters = 120f;
        [SerializeField, Range(1f, 15f)] private float transitionSmoothSpeed = 4.5f;

        [Header("Gradasi Cahaya Global (Terang -> Twilight -> Tosca Gelap)")]
        [SerializeField] private float shallowGlobalIntensity = 0.92f;
        [SerializeField] private float twilightGlobalIntensity = 0.36f;
        [SerializeField] private float deepGlobalIntensity = 0.09f;

        [SerializeField] private Color shallowGlobalColor = new Color(0.92f, 1f, 0.98f, 1f);
        [SerializeField] private Color twilightGlobalColor = new Color(0.42f, 0.78f, 0.80f, 1f);
        [SerializeField] private Color deepGlobalColor = new Color(0.08f, 0.28f, 0.32f, 1f);

        [Header("Senter Penyelam Acep (Makin Kuat di Gelap)")]
        [SerializeField] private float shallowLightIntensity = 0.25f;
        [SerializeField] private float deepLightIntensity = 1.60f;
        [SerializeField] private float shallowLightRadius = 5.5f;
        [SerializeField] private float deepLightRadius = 8.6f;

        [Header("Warna Kamera & Vignette (Palet Resmi #5CE5DB -> #05161B)")]
        [SerializeField] private Color shallowWaterColor = new Color(0.361f, 0.898f, 0.859f, 1f); // #5CE5DB
        [SerializeField] private Color twilightWaterColor = new Color(0.110f, 0.450f, 0.500f, 1f);
        [SerializeField] private Color deepWaterColor = new Color(0.020f, 0.086f, 0.106f, 1f);    // #05161B
        [SerializeField] private float shallowVignette = 0.16f;
        [SerializeField] private float deepVignette = 0.48f;

        [Header("Depth Meter HUD (Opsional - otomatis dibuat di bawah Oxygen Bar)")]
        [SerializeField] private bool showDepthHUD = true;
        [SerializeField] private Text depthLabelText;

        private Vignette vignetteOverride;
        private float smoothedDepth01;

        public float DepthNormalized => smoothedDepth01;
        public float CurrentDepthMeters => smoothedDepth01 * maxDepthMeters;
        public string CurrentZoneName { get; private set; } = "SUNPETALL SHALLOWS";

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) Destroy(this);
        }

        private void Start()
        {
            ResolveReferences();
            if (showDepthHUD) EnsureDepthHUD();

            smoothedDepth01 = ComputeRawDepth01();
            ApplyAtmosphere(smoothedDepth01);
            UpdateDepthHUD(smoothedDepth01);
        }

        private void Update()
        {
            if (playerTransform == null)
            {
                PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
                if (pm != null) playerTransform = pm.transform;
                else return;
            }

            float targetDepth = ComputeRawDepth01();
            smoothedDepth01 = Mathf.Lerp(smoothedDepth01, targetDepth, 1f - Mathf.Exp(-transitionSmoothSpeed * Time.deltaTime));

            ApplyAtmosphere(smoothedDepth01);
            UpdateDepthHUD(smoothedDepth01);
        }

        /// <summary>
        /// Memaksa sinkronisasi instan terhadap posisi Y pemain saat ini (berguna saat teleport/respawn/testing).
        /// </summary>
        public void SnapToCurrentPlayerDepth()
        {
            smoothedDepth01 = ComputeRawDepth01();
            ApplyAtmosphere(smoothedDepth01);
            UpdateDepthHUD(smoothedDepth01);
        }

        private void ResolveReferences()
        {
            if (playerTransform == null)
            {
                PlayerMovement pm = FindAnyObjectByType<PlayerMovement>();
                if (pm != null) playerTransform = pm.transform;
            }

            if (targetCamera == null) targetCamera = Camera.main;

            if (globalOceanLight == null || diverFlashlight == null)
            {
                Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    if (globalOceanLight == null && lights[i].lightType == Light2D.LightType.Global)
                    {
                        globalOceanLight = lights[i];
                    }
                    else if (diverFlashlight == null && lights[i].name.Contains("Acep"))
                    {
                        diverFlashlight = lights[i];
                    }
                }
            }

            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
            if (globalVolume != null && globalVolume.profile != null)
            {
                globalVolume.profile.TryGet(out vignetteOverride);
            }
        }

        private float ComputeRawDepth01()
        {
            if (playerTransform == null) return 0f;
            return Mathf.Clamp01(Mathf.InverseLerp(surfaceY, abyssY, playerTransform.position.y));
        }

        private void ApplyAtmosphere(float d)
        {
            float globalIntensity;
            Color globalColor;
            Color waterColor;

            if (d < 0.45f)
            {
                float t = d / 0.45f;
                globalIntensity = Mathf.Lerp(shallowGlobalIntensity, twilightGlobalIntensity, t);
                globalColor = Color.Lerp(shallowGlobalColor, twilightGlobalColor, t);
                waterColor = Color.Lerp(shallowWaterColor, twilightWaterColor, t);
            }
            else
            {
                float t = (d - 0.45f) / 0.55f;
                globalIntensity = Mathf.Lerp(twilightGlobalIntensity, deepGlobalIntensity, t);
                globalColor = Color.Lerp(twilightGlobalColor, deepGlobalColor, t);
                waterColor = Color.Lerp(twilightWaterColor, deepWaterColor, t);
            }

            if (globalOceanLight != null)
            {
                globalOceanLight.intensity = globalIntensity;
                globalOceanLight.color = globalColor;
            }

            if (diverFlashlight != null)
            {
                diverFlashlight.intensity = Mathf.Lerp(shallowLightIntensity, deepLightIntensity, Mathf.SmoothStep(0f, 1f, d));
                diverFlashlight.pointLightOuterRadius = Mathf.Lerp(shallowLightRadius, deepLightRadius, d);
            }

            if (targetCamera != null)
            {
                targetCamera.backgroundColor = waterColor;
            }

            if (vignetteOverride != null)
            {
                vignetteOverride.intensity.Override(Mathf.Lerp(shallowVignette, deepVignette, d));
            }
        }

        private void UpdateDepthHUD(float d)
        {
            int meters = Mathf.RoundToInt(d * maxDepthMeters);
            Color accent;

            if (meters < 40)
            {
                CurrentZoneName = "SUNPETALL SHALLOWS";
                accent = new Color(0.980f, 0.769f, 0.749f, 1f); // #FAC4BF
            }
            else if (meters < 80)
            {
                CurrentZoneName = "CORAL TWILIGHT";
                accent = new Color(0.361f, 0.898f, 0.859f, 1f); // #5CE5DB
            }
            else
            {
                CurrentZoneName = "DEEP TRENCH";
                accent = new Color(1.000f, 0.820f, 0.400f, 1f); // #FFD166
            }

            if (depthLabelText != null)
            {
                depthLabelText.text = $"DEPTH {meters:000}m  |  {CurrentZoneName}";
                depthLabelText.color = accent;
            }
        }

        private void EnsureDepthHUD()
        {
            if (depthLabelText != null) return;

            Canvas canvas = FindAnyObjectByType<Canvas>();
            if (canvas == null) return;

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
            Sprite whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), Vector2.one * 0.5f);

            GameObject pill = new GameObject("DepthMeter_HUD", typeof(RectTransform), typeof(Image));
            pill.transform.SetParent(canvas.transform, false);

            RectTransform rt = pill.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28f, -96f);
            rt.sizeDelta = new Vector2(290f, 26f);

            Image bg = pill.GetComponent<Image>();
            bg.sprite = whiteSprite;
            bg.color = new Color(0.08f, 0.14f, 0.17f, 0.86f);
            bg.raycastTarget = false;

            Outline frame = pill.AddComponent<Outline>();
            frame.effectColor = new Color(0.20f, 0.31f, 0.34f, 1f); // #335056
            frame.effectDistance = new Vector2(1.5f, -1.5f);

            GameObject txtObj = new GameObject("DepthText", typeof(RectTransform), typeof(Text));
            txtObj.transform.SetParent(pill.transform, false);
            RectTransform trt = txtObj.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(10f, 0f);
            trt.offsetMax = new Vector2(-8f, 0f);

            depthLabelText = txtObj.GetComponent<Text>();
            depthLabelText.font = uiFont;
            depthLabelText.fontSize = 12;
            depthLabelText.fontStyle = FontStyle.Bold;
            depthLabelText.alignment = TextAnchor.MiddleLeft;
            depthLabelText.raycastTarget = false;
        }
    }
}
