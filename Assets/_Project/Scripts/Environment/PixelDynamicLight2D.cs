using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    [ExecuteAlways, DisallowMultipleComponent]
    public sealed class PixelDynamicLight2D : MonoBehaviour
    {
        public enum Source { Flora, Chest, Custom, MirrorURP }
        public Source source;
        public Color color = Color.white;
        [Min(0)] public float intensity = .85f;
        [Min(0)] public float innerRadius = .3f;
        [Min(.01f)] public float radius = 2.6f;
        [Min(0)] public float rimStrength = 1f;

        private Light2D mirror;
        private float proximity;

        private void OnEnable()
        {
            TryGetComponent(out mirror);
            PixelLight2DManager.Lights.Add(this);
        }

        private void OnDisable()
        {
            PixelLight2DManager.Lights.Remove(this);
            proximity = 0;
            inReach = false;
        }

        // Ease the chest glow in and out without a flash or a change to simulation time.
        public void SetInReach(bool value) => inReach = value;
        private bool inReach;

        private void Update()
        {
            if (source == Source.Chest && Application.IsPlaying(gameObject))
                proximity = Mathf.MoveTowards(proximity, inReach ? 1 : 0, Time.unscaledDeltaTime * 4f);
        }

        internal bool TryPack(PixelLightingProfile profile, out PixelLight2DManager.LightData data)
        {
            data = default;
            bool rimOnly = source == Source.MirrorURP;
            if (rimOnly && (!mirror || !mirror.isActiveAndEnabled)) return false;

            float outer = rimOnly ? mirror.pointLightOuterRadius : radius;
            float inner = rimOnly ? mirror.pointLightInnerRadius : innerRadius;
            float power = rimOnly ? mirror.intensity : intensity;
            Color tint = rimOnly ? mirror.color : color;
            if (source == Source.Flora) tint = profile.flora;
            if (source == Source.Chest)
            {
                tint = profile.chest;
                power *= 1f + .32f * Mathf.SmoothStep(0, 1, proximity);
            }
            if (outer <= 0 || power <= 0) return false;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) tint = tint.linear;
            Vector3 p = transform.position;
            data.position = new Vector4(p.x, p.y, outer, 1f / Mathf.Max(.001f, outer - inner));
            data.energy = new Vector4(tint.r * power, tint.g * power, tint.b * power, rimOnly ? 0 : 1);
            data.cone = new Vector4(0, 0, -2f, 1f);
            if (rimOnly && mirror.pointLightOuterAngle < 360)
            {
                Vector3 axis = transform.up;
                float cutoff = Mathf.Cos(mirror.pointLightOuterAngle * .5f * Mathf.Deg2Rad);
                float core = Mathf.Cos(mirror.pointLightInnerAngle * .5f * Mathf.Deg2Rad);
                data.cone = new Vector4(axis.x, axis.y, cutoff, 1f / Mathf.Max(.0001f, core - cutoff));
            }
            data.rim = new Vector4(rimStrength * profile.rimGain, 0, 0, 0);
            return true;
        }
    }
}
