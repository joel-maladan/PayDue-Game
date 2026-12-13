using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Arena graybox boss Dark Abyss (Spec Bagian 1).
    /// Ukuran arena diatur di Inspector; script ini menata 4 dinding (collider + sprite kotak sementara)
    /// dan latar belakang supaya selalu cocok dengan ukuran itu.
    /// BossArenaCamera membaca <see cref="OuterRect"/> agar kamera tidak menampilkan area di luar dinding.
    ///
    /// Setiap dinding: Transform berskala (lebar, tinggi) + BoxCollider2D ukuran 1x1 + SpriteRenderer kotak 1 unit.
    /// Pusat arena = posisi GameObject ini (jangan diputar/diskalakan).
    /// </summary>
    public class BossArenaBounds : MonoBehaviour
    {
        [Header("Ukuran Arena (world unit)")]
        [Tooltip("Lebar x tinggi ruang renang DI DALAM dinding.\n" +
                 "Referensi layar Pixel Perfect 640x360 @32 PPU = 20 x 11,25 unit.\n" +
                 "Default 28 x 11,5 + dinding 1 unit = 30 x 13,5 unit (~1,5 lebar layar, ~1,2 tinggi layar).")]
        [SerializeField] private Vector2 innerSize = new Vector2(28f, 11.5f);

        [Tooltip("Tebal dinding (world unit). Kamera dibatasi sampai tepi luar dinding.")]
        [SerializeField, Min(0.1f)] private float wallThickness = 1f;

        [Header("Dinding & Latar (diatur otomatis dari ukuran di atas)")]
        [SerializeField] private Transform wallLeft;
        [SerializeField] private Transform wallRight;
        [SerializeField] private Transform wallTop;
        [SerializeField] private Transform wallBottom;

        [Tooltip("Latar belakang gelap. Sementara warna polos; nanti diganti recolor background Sunpetall.")]
        [SerializeField] private Transform background;

        [Tooltip("Kelebihan ukuran latar di luar tepi dinding (world unit).")]
        [SerializeField, Min(0f)] private float backgroundMargin = 2f;

        [Header("Gizmo")]
        [SerializeField] private Color innerGizmoColor = new Color(0.3f, 0.9f, 1f, 0.9f);
        [SerializeField] private Color outerGizmoColor = new Color(0.2f, 0.4f, 1f, 0.6f);

        public Vector2 InnerSize => innerSize;
        public float WallThickness => wallThickness;
        public Vector2 OuterSize => innerSize + Vector2.one * (wallThickness * 2f);
        public Vector2 Center => transform.position;

        /// <summary>Ruang renang di dalam dinding (world space).</summary>
        public Rect InnerRect => RectFromCenter(Center, innerSize);

        /// <summary>Arena termasuk dinding (world space). Batas yang boleh ditampilkan kamera.</summary>
        public Rect OuterRect => RectFromCenter(Center, OuterSize);

        private void Awake()
        {
            ApplyLayout();
        }

        private void Reset()
        {
            AutoAssignChildren();
            ApplyLayout();
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            innerSize.x = Mathf.Max(1f, innerSize.x);
            innerSize.y = Mathf.Max(1f, innerSize.y);

            // Tunda supaya tidak mengubah Transform di tengah OnValidate (menghindari warning SendMessage).
            UnityEditor.EditorApplication.delayCall -= ApplyLayoutDelayed;
            UnityEditor.EditorApplication.delayCall += ApplyLayoutDelayed;
        }

        private void ApplyLayoutDelayed()
        {
            if (this == null) return;
            ApplyLayout();
        }
#endif

        /// <summary>
        /// Menata posisi & skala dinding dan latar sesuai ukuran arena di Inspector.
        /// </summary>
        [ContextMenu("Apply Layout")]
        public void ApplyLayout()
        {
            float halfW = innerSize.x * 0.5f;
            float halfH = innerSize.y * 0.5f;
            float t = wallThickness;
            float outerH = innerSize.y + t * 2f;

            // Dinding samping setinggi arena luar supaya sudut tertutup rapat.
            PlaceBlock(wallLeft, new Vector2(-(halfW + t * 0.5f), 0f), new Vector2(t, outerH));
            PlaceBlock(wallRight, new Vector2(halfW + t * 0.5f, 0f), new Vector2(t, outerH));
            PlaceBlock(wallTop, new Vector2(0f, halfH + t * 0.5f), new Vector2(innerSize.x, t));
            PlaceBlock(wallBottom, new Vector2(0f, -(halfH + t * 0.5f)), new Vector2(innerSize.x, t));

            Vector2 bgSize = OuterSize + Vector2.one * (backgroundMargin * 2f);
            PlaceBlock(background, Vector2.zero, bgSize);
        }

        /// <summary>Membatasi sebuah titik supaya tetap di dalam ruang renang (dengan jarak aman).</summary>
        public Vector2 ClampInside(Vector2 point, float padding = 0f)
        {
            Rect r = InnerRect;
            float px = Mathf.Min(padding, r.width * 0.5f);
            float py = Mathf.Min(padding, r.height * 0.5f);
            return new Vector2(
                Mathf.Clamp(point.x, r.xMin + px, r.xMax - px),
                Mathf.Clamp(point.y, r.yMin + py, r.yMax - py));
        }

        private static void PlaceBlock(Transform block, Vector2 localPos, Vector2 size)
        {
            if (block == null) return;

            Vector3 pos = block.localPosition;
            block.localPosition = new Vector3(localPos.x, localPos.y, pos.z);
            block.localRotation = Quaternion.identity;
            block.localScale = new Vector3(size.x, size.y, 1f);
        }

        private void AutoAssignChildren()
        {
            if (wallLeft == null) wallLeft = transform.Find("Wall_Left");
            if (wallRight == null) wallRight = transform.Find("Wall_Right");
            if (wallTop == null) wallTop = transform.Find("Wall_Top");
            if (wallBottom == null) wallBottom = transform.Find("Wall_Bottom");
            if (background == null) background = transform.Find("Background_DarkAbyss");
        }

        private static Rect RectFromCenter(Vector2 center, Vector2 size)
        {
            return new Rect(center - size * 0.5f, size);
        }

        private void OnDrawGizmos()
        {
            DrawRectGizmo(OuterRect, outerGizmoColor);
            DrawRectGizmo(InnerRect, innerGizmoColor);
        }

        private static void DrawRectGizmo(Rect r, Color color)
        {
            Gizmos.color = color;
            Vector3 a = new Vector3(r.xMin, r.yMin, 0f);
            Vector3 b = new Vector3(r.xMax, r.yMin, 0f);
            Vector3 c = new Vector3(r.xMax, r.yMax, 0f);
            Vector3 d = new Vector3(r.xMin, r.yMax, 0f);
            Gizmos.DrawLine(a, b);
            Gizmos.DrawLine(b, c);
            Gizmos.DrawLine(c, d);
            Gizmos.DrawLine(d, a);
        }
    }
}
