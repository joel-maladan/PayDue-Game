using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Burst partikel sekali pakai untuk feedback boss (percikan pantul, kerusakan kelemahan, gelembung pecah).
    /// Dibuat dari kode supaya tidak menambah aset; partikel kotak polos cocok dengan gaya pixel.
    /// </summary>
    public static class BossVfx
    {
        private static Material sharedMaterial;

        public struct BurstSettings
        {
            public Color color;
            public int count;
            public Vector2 speed;      // min, max
            public Vector2 size;       // min, max (unit)
            public Vector2 lifetime;   // min, max (detik)
            public float gravity;      // negatif = naik (gelembung)
            public bool streak;        // garis memanjang searah gerak (percikan logam)
            public float radius;
        }

        public static readonly BurstSettings Spark = new BurstSettings
        {
            color = new Color(1f, 0.93f, 0.62f, 1f),
            count = 10,
            speed = new Vector2(3f, 7f),
            size = new Vector2(0.05f, 0.09f),
            lifetime = new Vector2(0.12f, 0.25f),
            gravity = 0.4f,
            streak = true,
            radius = 0.05f,
        };

        public static readonly BurstSettings SegmentHit = new BurstSettings
        {
            color = new Color(1f, 0.42f, 0.74f, 1f),
            count = 18,
            speed = new Vector2(1.5f, 4.5f),
            size = new Vector2(0.08f, 0.18f),
            lifetime = new Vector2(0.3f, 0.6f),
            gravity = 0.15f,
            radius = 0.2f,
        };

        public static readonly BurstSettings WeaknessBreak = new BurstSettings
        {
            color = new Color(1f, 0.22f, 0.62f, 1f),
            count = 45,
            speed = new Vector2(2f, 7f),
            size = new Vector2(0.1f, 0.26f),
            lifetime = new Vector2(0.5f, 1.1f),
            gravity = 0.25f,
            radius = 0.35f,
        };

        public static readonly BurstSettings BubblePop = new BurstSettings
        {
            color = new Color(0.8f, 0.97f, 1f, 0.95f),
            count = 14,
            speed = new Vector2(1f, 3f),
            size = new Vector2(0.06f, 0.16f),
            lifetime = new Vector2(0.35f, 0.7f),
            gravity = -0.12f,
            radius = 0.3f,
        };

        public static void Burst(Vector3 position, BurstSettings s)
        {
            var go = new GameObject("BossVfxBurst");
            go.transform.position = position;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            // AddComponent langsung memutar sistem; hentikan dulu supaya duration boleh diubah
            // (mencegah error "Setting the duration while system is still playing").
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = 0.2f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(s.lifetime.x, s.lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(s.speed.x, s.speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(s.size.x, s.size.y);
            main.startColor = s.color;
            main.gravityModifier = s.gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, s.count)) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(0.01f, s.radius);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(s.color, 0.35f), new GradientColorKey(s.color, 1f) },
                new[] { new GradientAlphaKey(s.color.a, 0f), new GradientAlphaKey(s.color.a, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = GetMaterial();
            int vfxLayer = SortingLayer.NameToID("ForegroundVFX");
            renderer.sortingLayerID = SortingLayer.IsValid(vfxLayer) ? vfxLayer : 0;
            renderer.sortingOrder = 20;
            if (s.streak)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = 0.05f;
                renderer.lengthScale = 2f;
            }

            ps.Play();
        }

        private static Material GetMaterial()
        {
            if (sharedMaterial != null) return sharedMaterial;
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            sharedMaterial = new Material(shader) { name = "BossVfx (runtime)" };
            return sharedMaterial;
        }
    }
}
