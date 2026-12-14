using Unity.Cinemachine;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Layout graybox arena boss: mengatur posisi/ukuran 4 dinding, backdrop gelap,
    /// dan collider batas kamera (dipakai CinemachineConfiner2D) dari satu set angka di Inspector.
    /// Ubah ukuran arena cukup dari Inspector; dinding dan batas kamera ikut menyesuaikan.
    /// </summary>
    [ExecuteAlways]
    public class BossArenaLayout : MonoBehaviour
    {
        [Header("Ukuran Arena (unit dunia, ruang dalam antar dinding)")]
        [Tooltip("Lebar ruang dalam arena. Satu layar = 20 unit (ortho size 5.625, 16:9), jadi 36 = 1,8 layar. Pakai bilangan bulat supaya pas dengan tile batu.")]
        [SerializeField] private float innerWidth = 36f;

        [Tooltip("Tinggi ruang dalam arena. Satu layar = 11.25 unit, jadi 18 = 1,6 layar. Pakai bilangan bulat supaya pas dengan tile batu.")]
        [SerializeField] private float innerHeight = 18f;

        [Tooltip("Tebal dinding. Batas kamera = tepi luar dinding, jadi dinding tebal = lebih banyak batu terlihat di tepi layar.")]
        [SerializeField] private float wallThickness = 2f;

        [Header("Referensi Dinding (child dengan SpriteRenderer + BoxCollider2D ukuran 1x1)")]
        [SerializeField] private Transform wallTop;
        [SerializeField] private Transform wallBottom;
        [SerializeField] private Transform wallLeft;
        [SerializeField] private Transform wallRight;

        [Header("Batas Kamera")]
        [Tooltip("PolygonCollider2D (trigger) yang dipakai CinemachineConfiner2D sebagai batas kamera.")]
        [SerializeField] private PolygonCollider2D cameraBounds;

        [Tooltip("Confiner kamera yang perlu di-refresh saat ukuran arena berubah (opsional).")]
        [SerializeField] private CinemachineConfiner2D[] confiners;

        [Header("Backdrop")]
        [Tooltip("Sprite latar gelap di belakang arena (opsional).")]
        [SerializeField] private Transform backdrop;

        [Tooltip("Kelebihan ukuran backdrop di luar dinding, supaya tidak ada celah saat screen shake.")]
        [SerializeField] private float backdropPadding = 4f;

        public float InnerWidth => innerWidth;
        public float InnerHeight => innerHeight;

        /// <summary>Ruang dalam arena (area renang) dalam koordinat dunia.</summary>
        public Rect InnerRect
        {
            get
            {
                Vector2 c = transform.position;
                return new Rect(c.x - innerWidth * 0.5f, c.y - innerHeight * 0.5f, innerWidth, innerHeight);
            }
        }

        /// <summary>Tepi luar dinding dalam koordinat dunia (= batas kamera).</summary>
        public Rect OuterRect
        {
            get
            {
                Rect r = InnerRect;
                return new Rect(r.xMin - wallThickness, r.yMin - wallThickness,
                    r.width + wallThickness * 2f, r.height + wallThickness * 2f);
            }
        }

        private void Awake()
        {
            ApplyLayout();
        }

        private void OnValidate()
        {
            innerWidth = Mathf.Max(1f, innerWidth);
            innerHeight = Mathf.Max(1f, innerHeight);
            wallThickness = Mathf.Max(0.1f, wallThickness);
            backdropPadding = Mathf.Max(0f, backdropPadding);

#if UNITY_EDITOR
            // Mengubah transform/collider langsung di OnValidate memicu warning Unity; tunda satu tick editor.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this != null) ApplyLayout();
            };
#endif
        }

        /// <summary>
        /// Menata ulang dinding, backdrop, dan batas kamera sesuai angka di Inspector.
        /// </summary>
        [ContextMenu("Apply Layout")]
        public void ApplyLayout()
        {
            float halfW = innerWidth * 0.5f;
            float halfH = innerHeight * 0.5f;
            float halfT = wallThickness * 0.5f;
            float fullW = innerWidth + wallThickness * 2f;
            float fullH = innerHeight + wallThickness * 2f;

            PlaceWall(wallTop, new Vector2(0f, halfH + halfT), new Vector2(fullW, wallThickness));
            PlaceWall(wallBottom, new Vector2(0f, -halfH - halfT), new Vector2(fullW, wallThickness));
            PlaceWall(wallLeft, new Vector2(-halfW - halfT, 0f), new Vector2(wallThickness, fullH));
            PlaceWall(wallRight, new Vector2(halfW + halfT, 0f), new Vector2(wallThickness, fullH));

            if (backdrop != null)
            {
                backdrop.localPosition = new Vector3(0f, 0f, backdrop.localPosition.z);
                backdrop.localScale = new Vector3(fullW + backdropPadding * 2f, fullH + backdropPadding * 2f, 1f);
            }

            if (cameraBounds != null)
            {
                float ox = halfW + wallThickness;
                float oy = halfH + wallThickness;
                cameraBounds.isTrigger = true;
                cameraBounds.transform.localPosition = Vector3.zero;
                cameraBounds.transform.localScale = Vector3.one;
                cameraBounds.offset = Vector2.zero;
                cameraBounds.pathCount = 1;
                cameraBounds.SetPath(0, new[]
                {
                    new Vector2(-ox, -oy),
                    new Vector2(ox, -oy),
                    new Vector2(ox, oy),
                    new Vector2(-ox, oy),
                });
            }

            if (confiners != null)
            {
                foreach (var confiner in confiners)
                {
                    if (confiner != null) confiner.InvalidateBoundingShapeCache();
                }
            }
        }

        private static void PlaceWall(Transform wall, Vector2 localPos, Vector2 size)
        {
            if (wall == null) return;
            wall.localPosition = new Vector3(localPos.x, localPos.y, 0f);
            wall.localRotation = Quaternion.identity;
            wall.localScale = new Vector3(size.x, size.y, 1f);
        }

        private void OnDrawGizmos()
        {
            Rect inner = InnerRect;
            Rect outer = OuterRect;
            Gizmos.color = new Color(0.3f, 1f, 0.9f, 0.9f);
            Gizmos.DrawWireCube(inner.center, inner.size);
            Gizmos.color = new Color(1f, 0.6f, 0.2f, 0.6f);
            Gizmos.DrawWireCube(outer.center, outer.size);
        }
    }
}
