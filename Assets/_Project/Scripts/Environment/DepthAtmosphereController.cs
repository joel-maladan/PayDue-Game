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
    /// - Menampilkan Depth Meter ringkas (0m - 160m + nama zona) di bawah bar Oksigen kiri atas.
    /// </summary>
    public class DepthAtmosphereController : MonoBehaviour
    {
        public static DepthAtmosphereController Instance { get; private set; }
        public static Vector2 CurrentSunDirection { get; private set; } = new Vector2(0.20791f, 0.97815f);

        private static readonly int ShaderSunDirId = Shader.PropertyToID("_PayDueSunDir");
        private static readonly int ShaderCausticsParamsId = Shader.PropertyToID("_PayDueCausticsParams");
        private static readonly int ShaderCausticsColorId = Shader.PropertyToID("_PayDueCausticsColor");
        private static readonly int ShaderDepthRimColorId = Shader.PropertyToID("_PayDueDepthRimColor");
        private static readonly int ShaderFogColorId = Shader.PropertyToID("_PayDueFogColor");
        private static readonly int ShaderFogParamsId = Shader.PropertyToID("_PayDueFogParams");
        private static readonly int ShaderFlashlightPosId = Shader.PropertyToID("_PayDueFlashlightPos");

        [Header("Referensi Target & Pencahayaan")]
        [SerializeField] private Transform playerTransform;
        [SerializeField] private Light2D globalOceanLight;
        [SerializeField] private Light2D diverFlashlight;
        [SerializeField] private Light2D sunRimTopLight;
        [SerializeField] private Light2D diverRimLight;
        [SerializeField] private Light2D[] godRayLights;
        [SerializeField] private Volume globalVolume;
        [SerializeField] private Camera targetCamera;

        [Header("Kalibrasi Kedalaman (World Y -> Meter)")]
        [SerializeField] private float surfaceY = 10f;
        [SerializeField] private float abyssY = -82f;
        [SerializeField, Min(10f)] private float maxDepthMeters = 160f;
        [SerializeField, Range(1f, 15f)] private float transitionSmoothSpeed = 4.5f;

        [Header("Arah Matahari & Rim Lighting Dinamis")]
        [SerializeField, Range(-45f, 45f)] private float sunAngleDegrees = 12f;
        [SerializeField] private float shallowSunRimIntensity = 0.85f;
        [SerializeField] private float twilightSunRimIntensity = 0.36f;
        [SerializeField] private float deepSunRimIntensity = 0.02f;
        [SerializeField] private float shallowDiverRimIntensity = 0.06f;
        [SerializeField] private float deepDiverRimIntensity = 0.95f;
        [SerializeField] private Color shallowRimColor = new Color(1.00f, 0.95f, 0.82f, 1f);
        [SerializeField] private Color twilightRimColor = new Color(0.45f, 0.96f, 0.92f, 1f);
        [SerializeField] private Color deepRimColor = new Color(1.00f, 0.91f, 0.70f, 1f);

        [Header("Top-Surface Caustics & Depth Fog")]
        [SerializeField] private float shallowCausticsStrength = 1.0f;
        [SerializeField] private float twilightCausticsStrength = 0.28f;
        [SerializeField] private float deepCausticsStrength = 0.0f;
        [SerializeField] private float causticsScale = 0.24f;
        [SerializeField] private float causticsSpeed = 0.95f;
        [SerializeField] private Color shallowCausticsColor = new Color(0.92f, 1.00f, 0.97f, 1f);
        [SerializeField, Range(0f, 1.5f)] private float globalFogMultiplier = 1.0f;

        [Header("Gradasi Cahaya Global (Ambient Shadow-Fill -> Twilight -> Tosca Gelap)")]
        [SerializeField] private float shallowGlobalIntensity = 0.34f;
        [SerializeField] private float twilightGlobalIntensity = 0.20f;
        [SerializeField] private float deepGlobalIntensity = 0.08f;

        [SerializeField] private Color shallowGlobalColor = new Color(0.92f, 1f, 0.98f, 1f);
        [SerializeField] private Color twilightGlobalColor = new Color(0.42f, 0.78f, 0.80f, 1f);
        [SerializeField] private Color deepGlobalColor = new Color(0.08f, 0.28f, 0.32f, 1f);

        [Header("Senter Penyelam Acep (Makin Kuat di Gelap)")]
        [SerializeField] private float shallowLightIntensity = 0.25f;
        [SerializeField] private float deepLightIntensity = 1.60f;
        [SerializeField] private float shallowLightRadius = 5.5f;
        [SerializeField] private float deepLightRadius = 8.6f;

        [Header("Warna Kamera, Vignette & Color Filter")]
        [SerializeField] private Color shallowWaterColor = new Color(0.361f, 0.898f, 0.859f, 1f); // #5CE5DB
        [SerializeField] private Color twilightWaterColor = new Color(0.110f, 0.450f, 0.500f, 1f);
        [SerializeField] private Color deepWaterColor = new Color(0.020f, 0.086f, 0.106f, 1f);    // #05161B
        [SerializeField] private float shallowVignette = 0.16f;
        [SerializeField] private float deepVignette = 0.48f;
        [SerializeField] private Color vignetteDeepTealColor = new Color(0.020f, 0.086f, 0.106f, 1f);
        [SerializeField] private Color shallowColorFilter = new Color(1.00f, 1.00f, 0.99f, 1f);
        [SerializeField] private Color deepColorFilter = new Color(0.84f, 0.95f, 0.98f, 1f);

        [Header("Gradasi Kedalaman via Kurva & Gradient (Sunpetall polish)")]
        [Tooltip("Pakai kurva/gradient di bawah untuk Global Light, warna air (kamera & fog), dan vignette. Matikan untuk kembali ke nilai shallow/twilight/deep lama.")]
        [SerializeField] private bool useDepthCurves = true;
        [Tooltip("Intensitas Global Light 2D terhadap kedalaman (0 = permukaan, 1 = dasar).")]
        [SerializeField] private AnimationCurve globalIntensityByDepth = new AnimationCurve(
            new Keyframe(0f, 0.36f), new Keyframe(0.45f, 0.20f), new Keyframe(1f, 0.07f));
        [Tooltip("Warna Global Light 2D: hijau-tosca terang di permukaan, gelap kebiruan di dasar.")]
        [SerializeField] private Gradient globalColorByDepth = MakeGradient(
            new Color(0.78f, 1.00f, 0.88f), new Color(0.40f, 0.80f, 0.78f), new Color(0.10f, 0.26f, 0.38f));
        [Tooltip("Warna air (warna clear kamera + depth fog shader).")]
        [SerializeField] private Gradient waterColorByDepth = MakeGradient(
            new Color(0.36f, 0.90f, 0.80f), new Color(0.10f, 0.45f, 0.50f), new Color(0.02f, 0.07f, 0.13f));
        [Tooltip("Intensitas vignette terhadap kedalaman (tipis).")]
        [SerializeField] private AnimationCurve vignetteByDepth = AnimationCurve.EaseInOut(0f, 0.14f, 1f, 0.30f);

        [Header("Caustics Lembut (khusus scene ini)")]
        [Tooltip("Pakai caustics dua lapis noise yang lebih lembut. Flag global, direset saat scene ini ditinggalkan.")]
        [SerializeField] private bool useSoftCaustics = true;
        [Tooltip("Caustics hanya di zona atas: memudar dari permukaan sampai sedalam ini (unit dunia).")]
        [SerializeField, Min(1f)] private float softCausticsZoneDepth = 22f;
        [Tooltip("Jumlah tingkat terang caustics (bertingkat gaya pixel).")]
        [SerializeField, Range(2f, 8f)] private float softCausticsLevels = 4f;

        [Header("Depth Meter HUD (Opsional - otomatis dibuat di bawah Oxygen Bar)")]
        [SerializeField] private bool showDepthHUD = true;
        [SerializeField] private Text depthLabelText;

        private Vignette vignetteOverride;
        private ColorAdjustments colorAdjustmentsOverride;
        private float smoothedDepth01;

        public float DepthNormalized => smoothedDepth01;
        public float CurrentDepthMeters => smoothedDepth01 * maxDepthMeters;
        public string CurrentZoneName { get; private set; } = "SUNPETALL SHALLOWS";

        private static readonly int ShaderCausticsModeId = Shader.PropertyToID("_PayDueCausticsMode");

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else if (Instance != this) Destroy(this);
        }

        private void OnDisable()
        {
            // Flag caustics lembut hanya berlaku selama scene ini aktif (boss / Trench tetap caustics lama).
            Shader.SetGlobalVector(ShaderCausticsModeId, Vector4.zero);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private static Gradient MakeGradient(Color shallow, Color twilight, Color deep)
        {
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(shallow, 0f), new GradientColorKey(twilight, 0.45f), new GradientColorKey(deep, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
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

            if (globalOceanLight == null || diverFlashlight == null || sunRimTopLight == null || diverRimLight == null)
            {
                Light2D[] lights = FindObjectsByType<Light2D>(FindObjectsSortMode.None);
                for (int i = 0; i < lights.Length; i++)
                {
                    Light2D l = lights[i];
                    if (l == null) continue;

                    if (globalOceanLight == null && l.lightType == Light2D.LightType.Global)
                    {
                        globalOceanLight = l;
                    }
                    else if (sunRimTopLight == null && l.name.Contains("SunRim"))
                    {
                        sunRimTopLight = l;
                    }
                    else if (diverRimLight == null && l.name.Contains("AcepRim"))
                    {
                        diverRimLight = l;
                    }
                    else if (diverFlashlight == null && l.name.Contains("Acep") && !l.name.Contains("Rim"))
                    {
                        diverFlashlight = l;
                    }
                }
            }

            if (globalVolume == null) globalVolume = FindAnyObjectByType<Volume>();
            if (globalVolume != null && globalVolume.profile != null)
            {
                globalVolume.profile.TryGet(out vignetteOverride);
                globalVolume.profile.TryGet(out colorAdjustmentsOverride);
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
            Color activeRimColor;
            float sunRimIntensity;
            float causticsStrength;
            float sunStrength;

            if (d < 0.45f)
            {
                float t = Mathf.SmoothStep(0, 1, d / 0.45f);
                globalIntensity = Mathf.Lerp(shallowGlobalIntensity, twilightGlobalIntensity, t);
                globalColor = Color.Lerp(shallowGlobalColor, twilightGlobalColor, t);
                waterColor = Color.Lerp(shallowWaterColor, twilightWaterColor, t);
                activeRimColor = Color.Lerp(shallowRimColor, twilightRimColor, t);
                sunRimIntensity = Mathf.Lerp(shallowSunRimIntensity, twilightSunRimIntensity, t);
                causticsStrength = Mathf.Lerp(shallowCausticsStrength, twilightCausticsStrength, t);
                sunStrength = Mathf.Lerp(1.0f, 0.55f, t);
            }
            else
            {
                float t = Mathf.SmoothStep(0, 1, (d - 0.45f) / 0.55f);
                globalIntensity = Mathf.Lerp(twilightGlobalIntensity, deepGlobalIntensity, t);
                globalColor = Color.Lerp(twilightGlobalColor, deepGlobalColor, t);
                waterColor = Color.Lerp(twilightWaterColor, deepWaterColor, t);
                activeRimColor = Color.Lerp(twilightRimColor, deepRimColor, t);
                sunRimIntensity = Mathf.Lerp(twilightSunRimIntensity, deepSunRimIntensity, t);
                causticsStrength = Mathf.Lerp(twilightCausticsStrength, deepCausticsStrength, t);
                sunStrength = Mathf.Lerp(0.55f, 0.05f, t);
            }

            float vignetteIntensity = Mathf.Lerp(shallowVignette, deepVignette, d);
            if (useDepthCurves)
            {
                if (globalIntensityByDepth != null && globalIntensityByDepth.length > 0) globalIntensity = globalIntensityByDepth.Evaluate(d);
                if (globalColorByDepth != null) globalColor = globalColorByDepth.Evaluate(d);
                if (waterColorByDepth != null) waterColor = waterColorByDepth.Evaluate(d);
                if (vignetteByDepth != null && vignetteByDepth.length > 0) vignetteIntensity = vignetteByDepth.Evaluate(d);
            }

            float rad = sunAngleDegrees * Mathf.Deg2Rad;
            Vector2 sunDir = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad)).normalized;
            CurrentSunDirection = sunDir;

            if (globalOceanLight != null)
            {
                globalOceanLight.intensity = globalIntensity;
                globalOceanLight.color = globalColor;
            }

            float flashSmooth = Mathf.SmoothStep(0f, 1f, d);
            float flashIntensity = Mathf.Lerp(shallowLightIntensity, deepLightIntensity, flashSmooth);
            float flashRadius = Mathf.Lerp(shallowLightRadius, deepLightRadius, d);

            if (diverFlashlight != null)
            {
                diverFlashlight.intensity = flashIntensity;
                diverFlashlight.pointLightOuterRadius = flashRadius;
            }

            if (sunRimTopLight != null)
            {
                sunRimTopLight.intensity = sunRimIntensity;
                sunRimTopLight.color = d < 0.45f ? Color.Lerp(shallowRimColor, twilightRimColor, d / 0.45f) : twilightRimColor;
            }

            if (diverRimLight != null)
            {
                diverRimLight.intensity = Mathf.Lerp(shallowDiverRimIntensity, deepDiverRimIntensity, flashSmooth);
                diverRimLight.pointLightOuterRadius = flashRadius;
                diverRimLight.color = deepRimColor;
            }

            if (targetCamera != null)
            {
                targetCamera.backgroundColor = waterColor;
            }

            if (vignetteOverride != null)
            {
                vignetteOverride.color.Override(vignetteDeepTealColor);
                vignetteOverride.intensity.Override(vignetteIntensity);
            }

            if (colorAdjustmentsOverride != null)
            {
                colorAdjustmentsOverride.colorFilter.Override(Color.Lerp(shallowColorFilter, deepColorFilter, d));
            }

            UpdateShaderGlobals(d, sunDir, sunStrength, causticsStrength, activeRimColor, waterColor, flashSmooth, flashRadius, flashIntensity);
        }

        private void UpdateShaderGlobals(
            float d,
            Vector2 sunDir,
            float sunStrength,
            float causticsStrength,
            Color activeRimColor,
            Color waterColor,
            float flashlightRimWeight,
            float flashRadius,
            float flashIntensity)
        {
            Vector3 flashPos = diverFlashlight != null
                ? diverFlashlight.transform.position
                : (playerTransform != null ? playerTransform.position : Vector3.zero);

            Shader.SetGlobalVector(ShaderSunDirId, new Vector4(sunDir.x, sunDir.y, sunStrength, d));
            Shader.SetGlobalVector(ShaderCausticsParamsId, new Vector4(causticsStrength, causticsScale, causticsSpeed, 32f));
            Shader.SetGlobalColor(ShaderCausticsColorId, shallowCausticsColor);
            Shader.SetGlobalColor(ShaderDepthRimColorId, activeRimColor);
            Shader.SetGlobalColor(ShaderFogColorId, waterColor);
            Shader.SetGlobalVector(ShaderFogParamsId, new Vector4(globalFogMultiplier, surfaceY, abyssY, Mathf.SmoothStep(0.15f, 1.0f, flashlightRimWeight)));
            Shader.SetGlobalVector(ShaderFlashlightPosId, new Vector4(flashPos.x, flashPos.y, flashRadius, flashIntensity));
            Shader.SetGlobalVector(ShaderCausticsModeId, useSoftCaustics
                ? new Vector4(1f, surfaceY, surfaceY - softCausticsZoneDepth, softCausticsLevels)
                : Vector4.zero);
        }

        private void UpdateDepthHUD(float d)
        {
            int meters = Mathf.RoundToInt(d * maxDepthMeters);
            Color accent;

            if (d < Mathf.InverseLerp(surfaceY, abyssY, -16f))
            {
                CurrentZoneName = "SUNPETALL SHALLOWS";
                accent = new Color(0.980f, 0.769f, 0.749f, 1f); // #FAC4BF
            }
            else if (d < Mathf.InverseLerp(surfaceY, abyssY, -50f))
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
