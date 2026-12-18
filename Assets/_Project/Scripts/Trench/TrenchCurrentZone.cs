using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Zona arus (Spec US-43/44/45): mendorong kapal ke satu arah (sumbu kanan/transform.right zona ini).
    /// Arus biasa tidak merusak. Arus kencang menandai kapal "cepat", jadi terhantam ke dinding mengurangi hull.
    /// Visual: area transparan + gelembung yang mengalir searah arus (biru = biasa, merah tebal = kencang).
    /// </summary>
    [RequireComponent(typeof(BoxCollider2D))]
    public class TrenchCurrentZone : MonoBehaviour
    {
        [SerializeField] private bool strong;
        [Tooltip("Kalau > 0, menimpa gaya dari TrenchConfig.")]
        [SerializeField, Min(0f)] private float forceOverride;

        [Header("Visual (otomatis dibuat jika kosong)")]
        [SerializeField] private SpriteRenderer areaRenderer;
        [SerializeField] private ParticleSystem bubbles;

        public bool IsStrong => strong;
        public Vector2 Direction => transform.right;

        private float Force
        {
            get
            {
                if (forceOverride > 0f) return forceOverride;
                TrenchConfig cfg = TrenchGame.Instance != null ? TrenchGame.Instance.Config : null;
                if (cfg == null) return strong ? 14f : 6f;
                return strong ? cfg.strongCurrentForce : cfg.currentForce;
            }
        }

        private void Awake()
        {
            GetComponent<BoxCollider2D>().isTrigger = true;
            if (bubbles != null) return;
            TrenchPixelFx pixel = TrenchPixelFx.Instance;
            if (pixel != null && pixel.streakWeak != null && pixel.streakStrong != null)
                pixel.BuildCurrent(transform, GetComponent<BoxCollider2D>(), strong);
            else
                bubbles = CreateBubbles();
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            SubmarineController sub = other.GetComponentInParent<SubmarineController>();
            if (sub == null) return;
            // Gaya dalam Newton; massa kapal 1, jadi kira-kira percepatan.
            sub.ApplyCurrent(Direction * Force, strong);
        }

        private ParticleSystem CreateBubbles()
        {
            BoxCollider2D box = GetComponent<BoxCollider2D>();
            Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.y)));

            GameObject go = new GameObject("CurrentBubbles");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = (Vector3)box.offset + Vector3.left * (box.size.x * 0.5f);
            go.transform.localRotation = Quaternion.identity;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startSpeed = strong ? 7f : 3f;
            main.startLifetime = size.x / (strong ? 7f : 3f);
            main.startSize = strong ? new ParticleSystem.MinMaxCurve(0.18f, 0.35f) : new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = strong ? new Color(1f, 0.35f, 0.3f, 0.85f) : new Color(0.6f, 0.9f, 1f, 0.55f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 300;

            var emission = ps.emission;
            emission.rateOverTime = size.y * (strong ? 14f : 6f);

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.05f, box.size.y, 0.05f);
            shape.rotation = new Vector3(0f, 90f, 0f); // Arah emisi = sumbu X lokal.

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            // Ketiga sumbu wajib mode kurva yang sama (TwoConstants).
            vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.y = new ParticleSystem.MinMaxCurve(-0.3f, 0.3f);
            vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            ParticleSystemRenderer r = go.GetComponent<ParticleSystemRenderer>();
            r.sortingLayerName = "Props";
            r.sortingOrder = 5;
            r.material = TrenchFxMaterial.Get();
            if (strong)
            {
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.lengthScale = 2.5f;
            }

            ps.Play();
            return ps;
        }

        private void OnDrawGizmos()
        {
            BoxCollider2D box = GetComponent<BoxCollider2D>();
            if (box == null) return;
            Gizmos.color = strong ? new Color(1f, 0.3f, 0.3f, 0.6f) : new Color(0.4f, 0.8f, 1f, 0.6f);
            Matrix4x4 old = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(box.offset, box.size);
            Gizmos.DrawLine(box.offset, box.offset + Vector2.right * box.size.x * 0.4f);
            Gizmos.matrix = old;
        }

#if UNITY_EDITOR
        public void EditorSetup(bool isStrong, SpriteRenderer area)
        {
            strong = isStrong;
            areaRenderer = area;
        }
#endif
    }
}
