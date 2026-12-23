using UnityEngine;

namespace PayDue
{
    [CreateAssetMenu(menuName = "PayDue/Pixel Lighting Profile")]
    public sealed class PixelLightingProfile : ScriptableObject
    {
        [Header("Depth (0 = surface, 1 = abyss)")]
        public Gradient ambient = Ramp(new Color(.56f, .98f, .97f), new Color(.24f, .75f, .78f), new Color(.07f, .32f, .38f));
        public Gradient water = Ramp(new Color(.17f, .81f, .83f), new Color(.05f, .40f, .47f), new Color(.01f, .08f, .13f));
        public Gradient sun = Ramp(new Color(.57f, 1f, .96f), new Color(.30f, .83f, .88f), new Color(.1f, .4f, .52f));
        public AnimationCurve ambientIntensity = new AnimationCurve(new Keyframe(0, .42f), new Keyframe(.45f, .25f), new Keyframe(1, .12f));
        public AnimationCurve sunIntensity = new AnimationCurve(new Keyframe(0, .94f), new Keyframe(.45f, .45f), new Keyframe(1, .06f));
        public AnimationCurve diverIntensity = AnimationCurve.EaseInOut(0, .58f, 1, 1.55f);

        [Header("Local lights and atmosphere")]
        public Color diver = new Color(1f, .48f, .44f);
        public Color flora = new Color(1f, .20f, .56f);
        public Color chest = new Color(1f, .40f, .51f);
        public Color caustics = new Color(.36f, .97f, 1f);
        public Color ray = new Color(.42f, .97f, .95f);
        public Color accentRay = new Color(1f, .49f, .68f);
        [Min(0)] public float rimGain = 1.25f;

        private static Gradient Ramp(Color top, Color middle, Color bottom)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(top, 0), new GradientColorKey(middle, .45f), new GradientColorKey(bottom, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
            return gradient;
        }
    }
}
