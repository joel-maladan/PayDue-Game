using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PayDue.Atmosphere
{
    public sealed class AwalDepthFeature : ScriptableRendererFeature
    {
        [SerializeField] Shader blur;
        DepthPass pass;

        public override void Create()
        {
            pass?.Release();
            pass = blur ? new DepthPass(blur) : null;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            Camera camera = data.cameraData.camera;
            bool draw = camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera")
                && camera.gameObject.scene.name == "Awal";
#if UNITY_EDITOR
            draw |= camera.cameraType == CameraType.SceneView &&
                UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "Awal";
#endif
            if (pass != null && draw)
                renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing) => pass?.Release();

        sealed class DepthPass : ScriptableRenderPass
        {
            // The 2D renderer may clear camera color after BeforeRenderingTransparents.
            // Keep the result alive for an ordinary Background sprite in its first batch.
            RTHandle result;
            readonly Material[] kernels = new Material[8];
            static readonly int Background = Shader.PropertyToID("_AwalBackground");

            public DepthPass(Shader shader)
            {
                renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
                // Variances add as farther bands pass through subsequent filters.
                float[] radius = { 2.75f, 1.9f, 1.25f, .8f };
                for (int i = 0; i < kernels.Length; ++i)
                {
                    kernels[i] = CoreUtils.CreateEngineMaterial(shader);
                    float r = radius[i / 2] / 432f;
                    kernels[i].SetVector("_StepUV", i % 2 == 0 ? new Vector4(r, 0) : new Vector4(0, r));
                }
            }

            public void Release()
            {
                result?.Release();
                foreach (var kernel in kernels) CoreUtils.Destroy(kernel);
            }

            sealed class DrawData { public RendererListHandle list; }
            sealed class BlurData { public TextureHandle source; public Material kernel; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var camera = frame.Get<UniversalCameraData>();
                var rendering = frame.Get<UniversalRenderingData>();
                var desc = camera.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.msaaSamples = 1;
                // Bound fill rate at high display resolutions.
                desc.width = Mathf.RoundToInt(desc.width * Mathf.Min(1f, 864f / desc.height));
                desc.height = Mathf.Min(desc.height, 864);
                RenderingUtils.ReAllocateHandleIfNeeded(ref result, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "Awal depth");
                var output = graph.ImportTexture(result);
                var color = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "Reef color", true, FilterMode.Bilinear);
                var temp = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "Reef horizontal", false, FilterMode.Bilinear);
                var draw = RenderingUtils.CreateDrawingSettings(new ShaderTagId("Universal2D"), rendering,
                    camera, frame.Get<UniversalLightData>(), SortingCriteria.CommonTransparent);
                for (int band = 0; band < 4; ++band)
                {
                    var filter = new FilteringSettings(RenderQueueRange.all, 1 << (24 + band));
                    using (var builder = graph.AddRasterRenderPass<DrawData>("Awal band " + band, out var data))
                    {
                        data.list = graph.CreateRendererList(new RendererListParams(rendering.cullResults, draw, filter));
                        builder.UseRendererList(data.list);
                        builder.SetRenderAttachment(color, 0, AccessFlags.ReadWrite);
                        builder.SetRenderFunc(static (DrawData d, RasterGraphContext ctx) => ctx.cmd.DrawRendererList(d.list));
                    }
                    for (int axis = 0; axis < 2; axis++)
                    {
                        int i = band * 2 + axis;
                        using var builder = graph.AddRasterRenderPass<BlurData>("Awal Gaussian " + i, out var data);
                        data.kernel = kernels[i];
                        data.source = axis == 0 ? color : temp;
                        builder.UseTexture(data.source);
                        builder.SetRenderAttachment(i == 7 ? output : axis == 0 ? temp : color, 0, AccessFlags.Write);
                        if (i == 7) builder.SetGlobalTextureAfterPass(output, Background);
                        builder.SetRenderFunc(static (BlurData d, RasterGraphContext ctx) =>
                            Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.kernel, 0));
                    }
                }
            }
        }
    }
}
