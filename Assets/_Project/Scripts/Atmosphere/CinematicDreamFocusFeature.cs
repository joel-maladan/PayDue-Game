using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace PayDue.Atmosphere
{
    /// <summary>
    /// Dreamy center-focus soft glow & peripheral blur pass for URP 2D (Unity 6 RenderGraph).
    /// Keeps Acep & the central gameplay zone 100% pixel-sharp while wrapping the edges of the
    /// frame in a soft Orton/Screen luminous haze before URP post-processing & UI overlay.
    /// </summary>
    public sealed class CinematicDreamFocusFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader dreamShader;
        [SerializeField] private string[] enabledScenes = { "Awal", "OutsideShop", "Pantai", "Lapak", "BossArena_DarkAbyss", "TheTrench" };
        [SerializeField, Range(0.05f, 0.7f)] private float focusInnerRadius = 0.44f;
        [SerializeField, Range(0.3f, 1.3f)] private float focusOuterRadius = 0.92f;
        [SerializeField, Range(0f, 1f)] private float peripheralBlurStrength = 0.62f;
        [SerializeField, Range(0f, 1f)] private float peripheralScreenGlow = 0.34f;
        [SerializeField, Range(0f, 0.35f)] private float ambientDreamGlow = 0.0f;
        [SerializeField, Range(0.5f, 5f)] private float blurSpread = 2.6f;
        [SerializeField] private Color glowTint = new Color(1.0f, 0.96f, 0.98f, 1f);

        private DreamFocusPass pass;

        public override void Create()
        {
            pass?.Release();
            if (dreamShader == null)
                dreamShader = Shader.Find("Hidden/PayDue/CinematicDreamFocus");
            pass = dreamShader != null ? new DreamFocusPass(dreamShader) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            if (pass == null) return;
            Camera cam = data.cameraData.camera;
            if (cam == null || cam.cameraType != CameraType.Game || !cam.CompareTag("MainCamera")) return;
            if (!IsSceneEnabled(cam.gameObject.scene.name)) return;

            pass.Configure(focusInnerRadius, focusOuterRadius, peripheralBlurStrength,
                peripheralScreenGlow, ambientDreamGlow, blurSpread, glowTint);
            renderer.EnqueuePass(pass);
        }

        private bool IsSceneEnabled(string sceneName)
        {
            if (enabledScenes == null || enabledScenes.Length == 0) return true;
            for (int i = 0; i < enabledScenes.Length; i++)
                if (enabledScenes[i] == sceneName) return true;
            return false;
        }

        protected override void Dispose(bool disposing) => pass?.Release();

        private sealed class DreamFocusPass : ScriptableRenderPass
        {
            private static readonly int StepUvId = Shader.PropertyToID("_DreamStepUV");
            private static readonly int BlurTexId = Shader.PropertyToID("_DreamBlurTex");
            private static readonly int ParamsId = Shader.PropertyToID("_DreamParams");
            private static readonly int TintId = Shader.PropertyToID("_DreamGlowTint");

            private readonly Material blurHMat;
            private readonly Material blurVMat;
            private readonly Material compMat;
            private Vector4 dreamParams;
            private Vector4 dreamTint;
            private float spread;

            public DreamFocusPass(Shader shader)
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
                blurHMat = CoreUtils.CreateEngineMaterial(shader);
                blurVMat = CoreUtils.CreateEngineMaterial(shader);
                compMat = CoreUtils.CreateEngineMaterial(shader);
            }

            public void Configure(float innerR, float outerR, float edgeBlur, float edgeGlow, float baseGlow, float blurSpread, Color tint)
            {
                dreamParams = new Vector4(innerR, Mathf.Max(innerR + 0.05f, outerR), edgeBlur, edgeGlow);
                dreamTint = new Vector4(tint.r, tint.g, tint.b, baseGlow);
                spread = blurSpread;
            }

            public void Release()
            {
                if (blurHMat != null) CoreUtils.Destroy(blurHMat);
                if (blurVMat != null) CoreUtils.Destroy(blurVMat);
                if (compMat != null) CoreUtils.Destroy(compMat);
            }

            private sealed class BlitPassData
            {
                public TextureHandle source;
                public Material material;
                public int passIndex;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;

                var cameraData = frame.Get<UniversalCameraData>();
                var src = resources.activeColorTexture;
                var fullDesc = cameraData.cameraTargetDescriptor;
                fullDesc.depthBufferBits = 0;
                fullDesc.msaaSamples = 1;

                var halfDesc = fullDesc;
                halfDesc.width = Mathf.Max(64, fullDesc.width / 3);
                halfDesc.height = Mathf.Max(36, fullDesc.height / 3);

                var blurH = UniversalRenderer.CreateRenderGraphTexture(graph, halfDesc, "DreamBlurH", false, FilterMode.Bilinear);
                var blurV = UniversalRenderer.CreateRenderGraphTexture(graph, halfDesc, "DreamBlurV", false, FilterMode.Bilinear);
                var output = UniversalRenderer.CreateRenderGraphTexture(graph, fullDesc, "DreamFocusOut", false, FilterMode.Bilinear);

                blurHMat.SetVector(StepUvId, new Vector4(spread / halfDesc.width, 0f, 0f, 0f));
                blurVMat.SetVector(StepUvId, new Vector4(0f, spread / halfDesc.height, 0f, 0f));
                compMat.SetVector(ParamsId, dreamParams);
                compMat.SetVector(TintId, dreamTint);

                using (var builder = graph.AddRasterRenderPass<BlitPassData>("PayDue Dream Blur H", out var data))
                {
                    data.source = src;
                    data.material = blurHMat;
                    data.passIndex = 0;
                    builder.UseTexture(data.source, AccessFlags.Read);
                    builder.SetRenderAttachment(blurH, 0, AccessFlags.Write);
                    builder.SetRenderFunc(static (BlitPassData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, d.passIndex));
                }

                using (var builder = graph.AddRasterRenderPass<BlitPassData>("PayDue Dream Blur V", out var data))
                {
                    data.source = blurH;
                    data.material = blurVMat;
                    data.passIndex = 0;
                    builder.UseTexture(data.source, AccessFlags.Read);
                    builder.SetRenderAttachment(blurV, 0, AccessFlags.Write);
                    builder.SetGlobalTextureAfterPass(blurV, BlurTexId);
                    builder.SetRenderFunc(static (BlitPassData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, d.passIndex));
                }

                using (var builder = graph.AddRasterRenderPass<BlitPassData>("PayDue Dream Composite", out var data))
                {
                    data.source = src;
                    data.material = compMat;
                    data.passIndex = 1;
                    builder.UseTexture(data.source, AccessFlags.Read);
                    builder.UseTexture(blurV, AccessFlags.Read);
                    builder.SetRenderAttachment(output, 0, AccessFlags.Write);
                    builder.SetRenderFunc(static (BlitPassData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, d.passIndex));
                }

                resources.cameraColor = output;
            }
        }
    }
}
