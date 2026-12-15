using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Membuat child yang posisinya tidak di tengah (mis. lampu umpan anglerfish) ikut pindah sisi
    /// saat sprite induk di-flip lewat SpriteRenderer.flipX (FishNPC hanya mem-flip sprite, bukan transform).
    /// Pasang di child-nya; posisi lokal awal dianggap posisi saat sprite TIDAK di-flip.
    /// </summary>
    [DisallowMultipleComponent]
    public class SpriteFlipFollower : MonoBehaviour
    {
        [Tooltip("Sprite yang flipX-nya diikuti. Kosong = SpriteRenderer di parent.")]
        [SerializeField] private SpriteRenderer source;

        private Vector3 baseLocalPos;

        private void Awake()
        {
            if (source == null && transform.parent != null)
                source = transform.parent.GetComponent<SpriteRenderer>();
            baseLocalPos = transform.localPosition;
        }

        private void LateUpdate()
        {
            if (source == null) return;
            Vector3 p = baseLocalPos;
            if (source.flipX) p.x = -p.x;
            transform.localPosition = p;
        }
    }
}
