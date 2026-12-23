using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PayDue
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PixelLight2DManager : MonoBehaviour
    {
        // Keep aligned with PayDueLight in PixelLighting2DNodes.hlsl.
        internal struct LightData
        {
            public Vector4 position, energy, cone, rim;
        }

        public PixelLightingProfile profile;
        internal static readonly List<PixelDynamicLight2D> Lights = new();
        private static readonly int BufferId = Shader.PropertyToID("_PayDueDynamicLights");
        private static readonly int CountId = Shader.PropertyToID("_PayDueLightCount");
        private const string Keyword = "PAYDUE_PIXEL_LIGHTS";
        private static PixelLight2DManager owner;
        private GraphicsBuffer buffer;
        private LightData[] staging;
        private readonly Plane[] planes = new Plane[6];

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += Upload;

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= Upload;
            ResetGlobals();
            buffer?.Dispose();
            buffer = null;
        }

        private void ResetGlobals()
        {
            if (owner != this) return;
            Shader.DisableKeyword(Keyword);
            Shader.SetGlobalInt(CountId, 0);
            owner = null;
        }

        private void Upload(ScriptableRenderContext context, Camera camera)
        {
            if (!profile || gameObject.scene != SceneManager.GetActiveScene() || camera.cameraType == CameraType.Preview ||
                SystemInfo.graphicsShaderLevel < 45 || SystemInfo.maxComputeBufferInputsFragment == 0)
            {
                ResetGlobals();
                return;
            }

            if (buffer == null || staging.Length < Lights.Count)
            {
                buffer?.Dispose();
                staging = new LightData[Mathf.NextPowerOfTwo(Mathf.Max(1, Lights.Count))];
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, staging.Length, 4 * 16);
            }

            GeometryUtility.CalculateFrustumPlanes(camera, planes);
            int count = 0;
            foreach (var light in Lights)
            {
                if (!light || light.gameObject.scene != gameObject.scene || !light.TryPack(profile, out var data)) continue;
                var bounds = new Bounds(light.transform.position, Vector3.one * (2 * data.position.z));
                if (GeometryUtility.TestPlanesAABB(planes, bounds)) staging[count++] = data;
            }
            if (count > 0) buffer.SetData(staging, 0, 0, count);
            Shader.SetGlobalBuffer(BufferId, buffer);
            Shader.SetGlobalInt(CountId, count);
            Shader.EnableKeyword(Keyword);
            owner = this;
        }
    }
}
