using System.Collections;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace PayDue
{
    /// <summary>
    /// Pustaka efek pixel art The Trench (ledakan, gelombang kejut, gelembung, serpihan, garis arus, sprite ranjau).
    /// Disimpan di Resources/Trench/TrenchPixelFx supaya semua skrip Trench bisa memakainya tanpa wiring scene.
    /// Kalau aset tidak ada, setiap pemakai jatuh kembali ke efek placeholder lama.
    /// Sprite dibuat oleh generator pixel (Art/Trench/FX), 32 PPU, filter Point.
    /// </summary>
    [CreateAssetMenu(menuName = "PayDue/Trench/Pixel FX Library", fileName = "TrenchPixelFx")]
    public class TrenchPixelFx : ScriptableObject
    {
        public const string ResourcePath = "Trench/TrenchPixelFx";

        [Header("Material partikel (tekstur sheet 1 baris, filter Point)")]
        public Material explosion;      // 8 frame 64px: kilat → bola api → asap
        public Material shockwave;      // 6 frame 128px: cincin mengembang
        public Material bubbles;        // 4 frame 8px: gelembung kecil → besar
        public Material debris;         // 4 frame 8px: 2 serpihan logam, 2 percikan
        public Material streakWeak;     // 4 frame 16x4: garis arus biasa
        public Material streakStrong;   // 4 frame 16x4: garis arus kencang

        [Header("Sprite ranjau (frame 0 = lampu mati, 1 = menyala)")]
        public Sprite[] floatingMine = new Sprite[2];
        public Sprite[] sensorMine = new Sprite[2];

        [Header("Juice")]
        [Tooltip("Lampu kilat Light2D saat ledakan.")]
        public bool flashLight = true;
        public Color flashColor = new Color(1f, 0.62f, 0.3f, 1f);
        [Min(0f)] public float flashIntensity = 2.2f;
        [Min(0.01f)] public float flashDuration = 0.28f;

        private static TrenchPixelFx cached;
        private static bool loaded;

        public static TrenchPixelFx Instance
        {
            get
            {
                if (!loaded)
                {
                    cached = Resources.Load<TrenchPixelFx>(ResourcePath);
                    loaded = true;
                }
                return cached;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            cached = null;
            loaded = false;
        }

        // ─────────────────────── LEDAKAN ───────────────────────

        /// <summary>
        /// Ledakan bawah air pixel art. <paramref name="radius"/> = jangkauan ledakan (unit dunia): cincin gelombang
        /// kejut berakhir tepat di radius ini, jadi pemain bisa membaca area bahayanya.
        /// Warna dengan saturasi rendah (abu/krem) = debu tabrakan: tanpa bola api, hanya asap + serpihan.
        /// </summary>
        public void SpawnExplosion(Vector3 position, float radius, Color tint)
        {
            Color.RGBToHSV(tint, out _, out float sat, out _);
            bool dust = sat < 0.3f;
            radius = Mathf.Max(0.6f, radius);

            GameObject root = new GameObject(dust ? "PixelDust_FX" : "PixelExplosion_FX");
            root.transform.position = position;

            // 1) Bola api / asap: satu partikel flipbook. Rotasi 90° kelipatan supaya pixel tetap lurus.
            float ballSize = Mathf.Clamp(radius * 1.35f, 1.6f, 5.5f);
            ParticleSystem ball = NewSystem(root.transform, "Fireball", explosion, 8, 60);
            var bm = ball.main;
            bm.startLifetime = dust ? 0.45f : 0.62f;
            bm.startSize = ballSize;
            var bt = ball.textureSheetAnimation;
            // Debu memakai frame asap saja (4..7).
            bt.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, dust ? 0.5f : 0f, 1f, 0.999f));
            EmitOne(ball, Random.Range(0, 4) * 90f, dust ? new Color(0.9f, 0.88f, 0.84f, 1f) : Color.white);

            // 2) Gelombang kejut: diameter akhir = 2 × radius.
            ParticleSystem ring = NewSystem(root.transform, "Shockwave", shockwave, 6, 58);
            var rm = ring.main;
            rm.startLifetime = 0.38f;
            rm.startSize = radius * 2f;
            var rt = ring.textureSheetAnimation;
            rt.frameOverTime = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
            EmitOne(ring, 0f, dust ? new Color(0.85f, 0.9f, 0.9f, 0.8f) : Color.white);

            // 3) Gelembung: menyebar lalu naik pelan.
            ParticleSystem bub = NewSystem(root.transform, "Bubbles", bubbles, 4, 57);
            var um = bub.main;
            um.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.6f);
            um.startSpeed = new ParticleSystem.MinMaxCurve(radius * 0.8f, radius * 2.6f);
            um.startSize = 0.25f; // 8 px @ 32 PPU = 1:1
            um.gravityModifier = -0.12f;
            RandomFrame(bub, 4);
            var ul = bub.limitVelocityOverLifetime;
            ul.enabled = true;
            ul.limit = 0.6f;
            ul.dampen = 0.12f;
            var un = bub.noise;
            un.enabled = true;
            un.strength = 0.35f;
            un.frequency = 0.6f;
            SetCircle(bub, radius * 0.25f);
            Burst(bub, Mathf.RoundToInt(Mathf.Lerp(10, 26, Mathf.InverseLerp(1f, 4f, radius))));

            // 4) Serpihan logam + percikan: terlempar cepat lalu tenggelam.
            ParticleSystem deb = NewSystem(root.transform, "Debris", debris, 4, 59);
            var dm = deb.main;
            dm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            dm.startSpeed = new ParticleSystem.MinMaxCurve(radius * 2.2f, radius * 4.5f);
            dm.startSize = 0.25f;
            dm.gravityModifier = 0.35f;
            RandomFrame(deb, dust ? 2 : 4);
            var dl = deb.limitVelocityOverLifetime;
            dl.enabled = true;
            dl.limit = 1.2f;
            dl.dampen = 0.2f;
            SetCircle(deb, radius * 0.15f);
            Burst(deb, Mathf.RoundToInt(Mathf.Lerp(6, 16, Mathf.InverseLerp(1f, 4f, radius))));

            TrenchFxLifetime life = root.AddComponent<TrenchFxLifetime>();
            life.lifetime = 2.2f;
            if (flashLight && !dust) life.flash = AddFlash(root, radius);
            life.flashPeak = flashIntensity;
            life.flashDuration = flashDuration;
        }

        private Light2D AddFlash(GameObject root, float radius)
        {
            GameObject go = new GameObject("Flash");
            go.transform.SetParent(root.transform, false);
            Light2D light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = flashColor;
            light.intensity = flashIntensity;
            light.pointLightOuterRadius = radius * 2.4f;
            light.pointLightInnerRadius = radius * 0.4f;
            light.falloffIntensity = 0.6f;
            return light;
        }

        // ─────────────────────── ARUS ───────────────────────

        /// <summary>Membuat partikel garis arus + gelembung pixel yang mengalir ke sumbu X lokal zona.</summary>
        public void BuildCurrent(Transform zone, BoxCollider2D box, bool strong)
        {
            float speed = strong ? 7f : 3f;
            Vector2 size = box.size;
            Vector3 start = (Vector3)box.offset + Vector3.left * (size.x * 0.5f);

            ParticleSystem streak = NewSystem(zone, "CurrentStreaks", strong ? streakStrong : streakWeak, 4, 5);
            streak.transform.localPosition = start;
            ConfigureFlow(streak, size, speed, strong ? 10f : 4f, strong);
            var sm = streak.main;
            sm.startSize3D = true;
            sm.startSizeX = 0.5f;   // 16 px
            sm.startSizeY = 0.125f; // 4 px
            sm.startSizeZ = 1f;
            RandomFrame(streak, 4);
            Renderer(streak).alignment = ParticleSystemRenderSpace.Local;

            ParticleSystem bub = NewSystem(zone, "CurrentBubbles", bubbles, 4, 4);
            bub.transform.localPosition = start;
            ConfigureFlow(bub, size, speed * 0.85f, strong ? 3f : 2f, strong);
            var bm = bub.main;
            bm.startSize = 0.25f;
            RandomFrame(bub, 3);

            streak.Play();
            bub.Play();
        }

        private static void ConfigureFlow(ParticleSystem ps, Vector2 size, float speed, float ratePerUnit, bool strong)
        {
            var main = ps.main;
            main.loop = true;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.85f, speed * 1.15f);
            main.startLifetime = size.x / speed;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 300;
            main.prewarm = true;

            var emission = ps.emission;
            emission.rateOverTime = size.y * ratePerUnit;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.05f, size.y, 0.05f);
            shape.rotation = new Vector3(0f, 90f, 0f); // emisi ke +X lokal

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(strong ? -0.15f : -0.3f, strong ? 0.15f : 0.3f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            // Muncul & hilang dengan cepat di ujung zona supaya tidak "terpotong".
            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            float a = strong ? 0.95f : 0.7f;
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(a, 0.08f), new GradientAlphaKey(a, 0.88f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        // ─────────────────────── UTIL ───────────────────────

        private static ParticleSystem NewSystem(Transform parent, string name, Material mat, int tiles, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.playOnAwake = false;
            main.startSpeed = 0f;
            main.startColor = Color.white;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var shape = ps.shape;
            shape.enabled = false;

            var tex = ps.textureSheetAnimation;
            tex.enabled = true;
            tex.mode = ParticleSystemAnimationMode.Grid;
            tex.numTilesX = tiles;
            tex.numTilesY = 1;

            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sortingLayerName = order >= 50 ? "ForegroundVFX" : "Props";
            r.sortingOrder = order;
            r.material = mat != null ? mat : TrenchFxMaterial.Get();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            return ps;
        }

        private static ParticleSystemRenderer Renderer(ParticleSystem ps) => ps.GetComponent<ParticleSystemRenderer>();

        private static void RandomFrame(ParticleSystem ps, int frames)
        {
            var tex = ps.textureSheetAnimation;
            tex.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            // startFrame dihitung dalam satuan frame; batas atas eksklusif, jadi sedikit di bawah jumlah frame.
            tex.startFrame = new ParticleSystem.MinMaxCurve(0f, frames - 0.01f);
        }

        private static void SetCircle(ParticleSystem ps, float radius)
        {
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(0.05f, radius);
        }

        private static void Burst(ParticleSystem ps, int count)
        {
            var emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Max(1, count)) });
            ps.Play();
        }

        private static void EmitOne(ParticleSystem ps, float rotationDeg, Color color)
        {
            ps.Play();
            var p = new ParticleSystem.EmitParams
            {
                position = ps.transform.position,
                applyShapeToPosition = false,
                rotation = rotationDeg,
                startColor = color,
                velocity = Vector3.zero,
            };
            ps.Emit(p, 1);
        }
    }

    /// <summary>Menghancurkan objek efek setelah waktu nyata tertentu (aman saat hit-stop).</summary>
    public class TrenchFxLifetime : MonoBehaviour
    {
        public float lifetime = -1f;
        [Tooltip("Lampu kilat yang meredup ease-out (opsional).")]
        public Light2D flash;
        public float flashPeak = 2f;
        public float flashDuration = 0.25f;
        private float born;

        private void Awake() => born = Time.unscaledTime;

        private void Update()
        {
            // Waktu nyata: kilat dan umur efek tetap jalan saat hit-stop.
            float age = Time.unscaledTime - born;
            if (flash != null)
            {
                float k = Mathf.Clamp01(1f - age / Mathf.Max(0.01f, flashDuration));
                flash.intensity = flashPeak * k * k;
                if (k <= 0f) flash.enabled = false;
            }
            if (lifetime > 0f && age >= lifetime) Destroy(gameObject);
        }
    }
}
