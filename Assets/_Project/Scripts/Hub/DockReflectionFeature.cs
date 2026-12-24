using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    public sealed class DockReflectionFeature : ScriptableRendererFeature
    {
        [SerializeField] private Shader reflectionShader;
        private Material material;
        private ReflectionPass pass;

        public override void Create()
        {
            CoreUtils.Destroy(material);
            material = reflectionShader ? CoreUtils.CreateEngineMaterial(reflectionShader) : null;
            pass = new ReflectionPass(material);
        }

        protected override void Dispose(bool disposing) => CoreUtils.Destroy(material);

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData data)
        {
            var cam = data.cameraData.camera;
            if (!material || !cam || cam.cameraType != CameraType.Game || !cam.orthographic ||
                !cam.CompareTag("MainCamera") || cam.gameObject.scene.name != "OutsideShop") return;
            renderer.EnqueuePass(pass);
        }

        private sealed class ReflectionPass : ScriptableRenderPass
        {
            private readonly Material material;

            public ReflectionPass(Material material)
            {
                this.material = material;
                renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
                requiresIntermediateTexture = true;
            }

            private sealed class PassData
            {
                public TextureHandle source;
                public Material material;
            }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                var resources = frame.Get<UniversalResourceData>();
                if (resources.isActiveTargetBackBuffer) return;
                var cameraData = frame.Get<UniversalCameraData>();
                var cam = cameraData.camera;
                var pos = cam.transform.position;
                float height = 2f * cam.orthographicSize;
                material.SetVector("_DockView", new Vector4(pos.x, pos.y, height * cam.aspect, height));
                var desc = cameraData.cameraTargetDescriptor;
                desc.depthBufferBits = 0;
                desc.msaaSamples = 1;
                var output = UniversalRenderer.CreateRenderGraphTexture(graph, desc, "Dock Reflection", false, FilterMode.Point);
                using (var builder = graph.AddRasterRenderPass<PassData>("Outside Shop Dock Reflection", out var data))
                {
                    data.source = resources.activeColorTexture;
                    data.material = material;
                    builder.UseTexture(data.source, AccessFlags.Read);
                    builder.SetRenderAttachment(output, 0, AccessFlags.Write);
                    builder.SetRenderFunc(static (PassData d, RasterGraphContext ctx) =>
                        Blitter.BlitTexture(ctx.cmd, d.source, new Vector4(1, 1, 0, 0), d.material, 0));
                }
                resources.cameraColor = output;
            }
        }
    }
}
