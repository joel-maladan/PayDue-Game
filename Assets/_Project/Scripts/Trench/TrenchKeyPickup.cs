using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Kunci di ruang buntu. Dimunculkan TrenchGame di RewardPoint ruang kunci lalu <see cref="Setup"/> memberi
    /// bentuk & warna sesuai kuncinya. Tampil selama kunci belum diambil; berkilau dan melayang pelan;
    /// disentuh kapal = diambil (langsung permanen).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchKeyPickup : MonoBehaviour
    {
        [SerializeField] private TrenchBranch branch;
        [Tooltip("Visual kunci (child). Disembunyikan saat kunci tidak ada.")]
        [SerializeField] private GameObject visual;
        [Tooltip("Bentuk kunci (diganti sesuai jenis kunci).")]
        [SerializeField] private SpriteRenderer shape;
        [Tooltip("Kilau berdenyut di belakang kunci (opsional).")]
        [SerializeField] private SpriteRenderer glow;
        [SerializeField] private float bobAmplitude = 0.2f;
        [SerializeField] private float bobSpeed = 2.2f;

        private Collider2D col;
        private Vector3 visualBasePos;
        private bool subscribed;

        public TrenchBranch Branch => branch;

        private void Awake()
        {
            col = GetComponent<Collider2D>();
            col.isTrigger = true;
            if (visual != null) visualBasePos = visual.transform.localPosition;
        }

        /// <summary>Tentukan kunci apa ini (bentuk & warna ikut berubah).</summary>
        public void Setup(TrenchBranch key)
        {
            branch = key;
            Color c = TrenchShapes.BranchColor(key);
            if (shape != null)
            {
                Sprite sprite = TrenchShapes.Get(TrenchShapes.KeyShape(key));
                if (sprite != null) shape.sprite = sprite;
                shape.color = c;
            }
            if (glow != null) glow.color = new Color(c.r, c.g, c.b, glow.color.a);
            gameObject.name = "Key_" + TrenchShapes.BranchName(key);
        }

        private void OnEnable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && !subscribed)
            {
                game.StateChanged += Refresh;
                subscribed = true;
            }
            Refresh();
        }

        private void OnDisable()
        {
            TrenchGame game = TrenchGame.Instance;
            if (game != null && subscribed) game.StateChanged -= Refresh;
            subscribed = false;
        }

        private void Update()
        {
            if (visual == null || !visual.activeSelf) return;
            visual.transform.localPosition = visualBasePos + Vector3.up * Mathf.Sin(Time.time * bobSpeed) * bobAmplitude;
            visual.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 1.3f) * 10f);
            if (glow != null)
            {
                float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
                glow.transform.localScale = Vector3.one * Mathf.Lerp(1.6f, 2.2f, k);
                Color c = glow.color;
                c.a = Mathf.Lerp(0.15f, 0.45f, k);
                glow.color = c;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.GetComponentInParent<SubmarineController>() == null) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;
            if (game.RequestPickUpKey(branch))
            {
                SubmarineController.SpawnExplosion(transform.position, 0.8f, TrenchShapes.BranchColor(branch));
                Refresh();
            }
        }

        public void Refresh()
        {
            TrenchGame game = TrenchGame.Instance;
            bool present = game != null && game.Run != null && !game.Run.HasKey(branch);
            if (visual != null) visual.SetActive(present);
            if (col == null) col = GetComponent<Collider2D>();
            if (col != null) col.enabled = present;
        }

#if UNITY_EDITOR
        public void EditorSetup(TrenchBranch keyBranch, GameObject keyVisual, SpriteRenderer keyShape, SpriteRenderer keyGlow)
        {
            branch = keyBranch;
            visual = keyVisual;
            shape = keyShape;
            glow = keyGlow;
        }
#endif
    }
}
