using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Liuk renang UV untuk ikan UI di akuarium Lapak. Memakai shader PayDue/UI/SwimFish yang
    /// meng-include PayDueSwimDeform.hlsl (fungsi gelombang yang sama dengan ikan di laut) dan
    /// preset state dari FishSwimVisual. Tiap ikon punya instance material sendiri karena UI
    /// tidak mendukung MaterialPropertyBlock.
    /// </summary>
    [DisallowMultipleComponent]
    public class UISwimFishVisual : MonoBehaviour
    {
        public const string ShaderName = "PayDue/UI/SwimFish";

        private static readonly int WaveAmpId = Shader.PropertyToID("_SwimWaveAmp");
        private static readonly int WavePhaseId = Shader.PropertyToID("_SwimWavePhase");
        private static readonly int WaveCountId = Shader.PropertyToID("_SwimWaveCount");
        private static readonly int WaveDirId = Shader.PropertyToID("_SwimWaveDir");
        private static readonly int PixelSnapId = Shader.PropertyToID("_SwimPixelSnap");
        private static readonly int TexelSizeId = Shader.PropertyToID("_SwimTexelSize");
        private static readonly int OutlineAlphaId = Shader.PropertyToID("_OutlineAlpha");
        private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
        private static readonly int OutlineWidthId = Shader.PropertyToID("_OutlineWidth");

        private UnityEngine.UI.Image image;
        private Material material;
        private LapakTuning tuning;
        private FishSwimVisual.SwimMode mode = FishSwimVisual.SwimMode.Swim;

        private float curAmp;
        private float curFreq;
        private float phase;
        private float outline;
        private float outlineTarget;
        private float waveDir = 1f;
        private Texture lastTexture;

        public FishSwimVisual.SwimMode Mode => mode;

        /// <summary>Pasang efek renang ke Image ini. headFacesRight = arah kepala di sprite asli.</summary>
        public void Init(UnityEngine.UI.Image targetImage, LapakTuning lapakTuning, bool headFacesRight, FishSwimVisual.SwimMode startMode)
        {
            image = targetImage;
            tuning = lapakTuning;
            waveDir = headFacesRight ? 1f : -1f;
            mode = startMode;
            phase = Random.Range(0f, Mathf.PI * 2f);

            FishSwimVisual.WavePreset p = GetPreset(mode);
            curAmp = p.amplitude;
            curFreq = p.frequency;

            if (image == null) return;

            Material template = tuning != null ? tuning.uiSwimFishMaterial : null;
            if (template != null)
            {
                material = new Material(template);
            }
            else
            {
                Shader shader = Shader.Find(ShaderName);
                if (shader == null)
                {
                    Debug.LogWarning("[UISwimFishVisual] Shader PayDue/UI/SwimFish tidak ditemukan; ikan tanpa liuk.");
                    enabled = false;
                    return;
                }
                material = new Material(shader);
            }

            material.name = "UISwimFish (Instance)";
            image.material = material;
            ApplyStatic();
            Push();
        }

        public void SetMode(FishSwimVisual.SwimMode newMode)
        {
            mode = newMode;
        }

        public void SetOutline(bool visible)
        {
            outlineTarget = visible ? 1f : 0f;
        }

        private void LateUpdate()
        {
            if (material == null || image == null) return;

            float dt = Time.unscaledDeltaTime;
            float blend = tuning != null ? tuning.swimModeBlendSpeed : 4f;
            float k = 1f - Mathf.Exp(-blend * dt);

            FishSwimVisual.WavePreset target = GetPreset(mode);
            curAmp = Mathf.Lerp(curAmp, target.amplitude, k);
            curFreq = Mathf.Lerp(curFreq, target.frequency, k);
            // Fase diintegrasi supaya ganti frekuensi tidak membuat liuk melompat (sama seperti FishSwimVisual)
            phase = Mathf.Repeat(phase + Mathf.PI * 2f * curFreq * dt, Mathf.PI * 2f * 64f);

            outline = Mathf.MoveTowards(outline, outlineTarget, dt * 12f);

            Push();
        }

        private void ApplyStatic()
        {
            if (material == null) return;
            material.SetFloat(WaveCountId, tuning != null ? tuning.swimWaveCount : 1f);
            material.SetFloat(WaveDirId, waveDir);
            material.SetFloat(PixelSnapId, 1f);
            if (tuning != null)
            {
                material.SetColor(OutlineColorId, tuning.hoverOutlineColor);
                material.SetFloat(OutlineWidthId, tuning.hoverOutlineWidth);
            }
        }

        private void Push()
        {
            Texture tex = image.mainTexture;
            if (tex != lastTexture && tex != null)
            {
                lastTexture = tex;
                material.SetVector(TexelSizeId, new Vector4(1f / tex.width, 1f / tex.height, tex.width, tex.height));
            }

            float ampMul = tuning != null ? tuning.swimAmplitudeMultiplier : 1f;
            material.SetFloat(WaveAmpId, curAmp * ampMul);
            material.SetFloat(WavePhaseId, phase);
            material.SetFloat(OutlineAlphaId, outline);
        }

        private FishSwimVisual.WavePreset GetPreset(FishSwimVisual.SwimMode m)
        {
            if (tuning == null) return new FishSwimVisual.WavePreset(1.5f, 1.6f, 6f);
            switch (m)
            {
                case FishSwimVisual.SwimMode.Idle: return tuning.swimIdle;
                case FishSwimVisual.SwimMode.Fast: return tuning.swimFast;
                case FishSwimVisual.SwimMode.Struggle:
                case FishSwimVisual.SwimMode.Pulled: return tuning.swimStruggle;
                default: return tuning.swimNormal;
            }
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                if (image != null && image.material == material) image.material = null;
                Destroy(material);
            }
        }
    }
}
