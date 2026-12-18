using PayDue.Atmosphere;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Suasana pagi planet asing di OutsideShop.
    /// - Menimpa global shader PayDue yang tertinggal dari scene bawah laut (kaustik, kabut, senter) supaya
    ///   PixelLitSprite2D di darat bersih, dan mengarahkan rim light ke matahari (peach-pink, dari kanan).
    /// - Menaruh Light2D matahari di posisi matahari yang digambar shader langit (ikut parallax langit).
    /// - Mengisi kolom kilau (_GlintU) tiap shader laut supaya pantulan selalu di bawah matahari.
    /// </summary>
    [ExecuteAlways]
    public class OutsideShopAtmosphere : MonoBehaviour
    {
        private static readonly int SunDirId = Shader.PropertyToID("_PayDueSunDir");
        private static readonly int CausticsParamsId = Shader.PropertyToID("_PayDueCausticsParams");
        private static readonly int CausticsModeId = Shader.PropertyToID("_PayDueCausticsMode");
        private static readonly int DepthRimColorId = Shader.PropertyToID("_PayDueDepthRimColor");
        private static readonly int FogParamsId = Shader.PropertyToID("_PayDueFogParams");
        private static readonly int FlashlightPosId = Shader.PropertyToID("_PayDueFlashlightPos");
        private static readonly int SizePxId = Shader.PropertyToID("_SizePx");
        private static readonly int SunPxId = Shader.PropertyToID("_SunPx");
        private static readonly int GlintUId = Shader.PropertyToID("_GlintU");

        [Header("Langit & Laut")]
        [SerializeField] private SpriteRenderer sky;
        [SerializeField] private SpriteRenderer[] seas;

        [Header("Cahaya")]
        [SerializeField] private Light2D sunLight;
        [Tooltip("Geser Light2D matahari dari posisi matahari di langit (world unit). Turun & ke kanan = cahaya rendah dari samping.")]
        [SerializeField] private Vector2 sunLightOffset = new Vector2(2.5f, -1.5f);

        [Header("Rim Light (PixelLitSprite2D)")]
        [Tooltip("Arah datang cahaya matahari di dunia (dari objek ke matahari).")]
        [SerializeField] private Vector2 sunDirection = new Vector2(0.93f, 0.37f);
        [SerializeField, Range(0f, 1f)] private float sunRimStrength = 1f;
        [SerializeField] private Color rimColor = new Color(1f, 0.78f, 0.74f, 1f);

        private MaterialPropertyBlock mpb;

        private void OnEnable()
        {
            ApplyGlobals();
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void LateUpdate()
        {
            ApplyGlobals();
            ApplySunAndSeas();
        }

        // Langit & laut digeser ParallaxLayer saat kamera mulai render (setelah LateUpdate). Hitung ulang di sini,
        // sesudah menyinkronkan lapisannya sendiri, supaya kilau, ujung pantai, dan Light2D matahari tidak telat 1 frame.
        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (!Application.isPlaying || cam == null || cam.cameraType != CameraType.Game) return;
            if (Camera.main != null && cam != Camera.main) return;

            SyncParallax(sky, cam);
            if (seas != null)
            {
                for (int i = 0; i < seas.Length; i++) SyncParallax(seas[i], cam);
            }
            ApplySunAndSeas();
        }

        private static void SyncParallax(SpriteRenderer sr, Camera cam)
        {
            if (sr == null) return;
            var layer = sr.GetComponent<ParallaxLayer>();
            if (layer != null) layer.SyncToCamera(cam);
        }

        private void ApplySunAndSeas()
        {
            if (sky == null || sky.sharedMaterial == null) return;

            Vector2 sunWorld = SunWorldPosition();
            if (sunLight != null)
            {
                sunLight.transform.position = new Vector3(sunWorld.x + sunLightOffset.x, sunWorld.y + sunLightOffset.y, sunLight.transform.position.z);
            }

            if (seas == null) return;
            if (mpb == null) mpb = new MaterialPropertyBlock();
            for (int i = 0; i < seas.Length; i++)
            {
                SpriteRenderer sea = seas[i];
                if (sea == null) continue;
                Bounds b = sea.bounds;
                float u = b.size.x > 0.001f ? (sunWorld.x - b.min.x) / b.size.x : 0.5f;
                sea.GetPropertyBlock(mpb);
                mpb.SetFloat(GlintUId, u);
                sea.SetPropertyBlock(mpb);
            }
        }

        /// <summary>Posisi pusat matahari di dunia, dihitung dari _SunPx material langit dan bounds quad langit.</summary>
        public Vector2 SunWorldPosition()
        {
            if (sky == null || sky.sharedMaterial == null) return transform.position;
            Material m = sky.sharedMaterial;
            Vector4 size = m.GetVector(SizePxId);
            Vector4 sunPx = m.GetVector(SunPxId);
            Bounds b = sky.bounds;
            float u = size.x > 0f ? sunPx.x / size.x : 0.5f;
            float v = size.y > 0f ? sunPx.y / size.y : 0.5f;
            return new Vector2(b.min.x + u * b.size.x, b.min.y + v * b.size.y);
        }

        private void ApplyGlobals()
        {
            Vector2 dir = sunDirection.sqrMagnitude > 0.0001f ? sunDirection.normalized : Vector2.up;
            Shader.SetGlobalVector(SunDirId, new Vector4(dir.x, dir.y, Mathf.Max(0.0002f, sunRimStrength), 0f));
            Shader.SetGlobalColor(DepthRimColorId, rimColor);
            // y > 0 menandakan global terisi; x = 0 -> kaustik mati.
            Shader.SetGlobalVector(CausticsParamsId, new Vector4(0f, 1f, 0f, 32f));
            Shader.SetGlobalVector(CausticsModeId, Vector4.zero);
            // Kabut kedalaman & senter mati di darat.
            Shader.SetGlobalVector(FogParamsId, Vector4.zero);
            Shader.SetGlobalVector(FlashlightPosId, Vector4.zero);
        }
    }
}
