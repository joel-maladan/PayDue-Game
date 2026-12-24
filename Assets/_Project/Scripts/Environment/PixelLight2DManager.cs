using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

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
        [Header("Fixed palette (leave empty for depth-controlled scenes)")]
        public Light2D ambient;
        public Light2D[] keyLights;
        public Light2D accent;
        [Tooltip("Keep dream focus at the camera center when the accent is a scenery light.")]
        [SerializeField] private bool centerDreamFocusOnCamera;
        public Material spriteMaterial;

        // Called only when creating visuals. Preserve unlit cues and custom materials.
        public static void ApplyToSprite(SpriteRenderer sprite)
        {
            var material = sprite.sharedMaterial;
            if (material && material.shader.name != "Universal Render Pipeline/2D/Sprite-Lit-Default" &&
                material.shader.name != "Sprites/Default") return;
            var manager = FindFirstObjectByType<PixelLight2DManager>();
            if (manager && manager.gameObject.scene == sprite.gameObject.scene && manager.spriteMaterial)
                sprite.sharedMaterial = manager.spriteMaterial;
        }

        public void ApplyPalette()
        {
            if (!profile || !ambient) return;
            ambient.color = profile.ambient.Evaluate(0);
            ambient.intensity = profile.ambientIntensity.Evaluate(0);
            if (keyLights != null)
                foreach (var key in keyLights)
                    if (key) key.color = profile.sun.Evaluate(0);
            if (accent) accent.color = profile.diver;
        }

        private void Start()
        {
            if (Application.IsPlaying(gameObject)) ApplyPalette();
        }

        internal static readonly List<PixelDynamicLight2D> Lights = new();
        private static readonly int BiolumId = Shader.PropertyToID("_PayDueBiolumColor");
        private static readonly int BufferId = Shader.PropertyToID("_PayDueDynamicLights");
        private static readonly int CountId = Shader.PropertyToID("_PayDueLightCount");
        private static readonly int FocusCenterId = Shader.PropertyToID("_PayDueFocusCenter");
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
            bool activeScene = gameObject.scene == SceneManager.GetActiveScene();
            if (centerDreamFocusOnCamera && activeScene && camera.cameraType == CameraType.Game)
                Shader.SetGlobalVector(FocusCenterId, new Vector4(0.5f, 0.5f, 0f, 1f));

            if (!profile || !activeScene || camera.cameraType == CameraType.Preview ||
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

            // Clear water globals left by Awal when transitioning directly into another scene.
            if (ambient)
            {
                Shader.SetGlobalVector("_PayDueCausticsParams", new Vector4(0, 1, 0, 32));
                Shader.SetGlobalVector("_PayDueCausticsMode", Vector4.zero);
                Shader.SetGlobalVector("_PayDueFogParams", new Vector4(0, 1, 0, 0));
                Shader.SetGlobalVector("_PayDueTerrainDepthBounds", Vector4.zero);
                // Keep vignette dream focus cleanly centered (or tracking accent/player light) in non-Awal scenes.
                if (!centerDreamFocusOnCamera && accent != null)
                {
                    Vector3 vp = camera.WorldToViewportPoint(accent.transform.position);
                    Shader.SetGlobalVector(FocusCenterId, new Vector4(Mathf.Clamp01(vp.x), Mathf.Clamp01(vp.y), 0f, 1f));
                }
                else if (!centerDreamFocusOnCamera)
                {
                    Shader.SetGlobalVector(FocusCenterId, new Vector4(0.5f, 0.5f, 0f, 1f));
                }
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
            Shader.SetGlobalColor(BiolumId, QualitySettings.activeColorSpace == ColorSpace.Linear ? profile.flora.linear : profile.flora);
            Shader.SetGlobalBuffer(BufferId, buffer);
            Shader.SetGlobalInt(CountId, count);
            Shader.EnableKeyword(Keyword);
            owner = this;
        }
    }
}
