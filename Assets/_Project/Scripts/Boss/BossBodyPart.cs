using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Badan/lengan boss: harpoon memantul (kecuali tepat di samping kelemahan aktif, atau saat boss
    /// pingsan = lemparan jala), dan kontak dengan Acep memberi damage (Spec Bagian 4 dan 5).
    /// </summary>
    public class BossBodyPart : MonoBehaviour, IHarpoonTarget
    {
        [SerializeField] private BossBrainRunner runner;

        [Tooltip("Harpoon yang kena badan sejauh ini dari kelemahan dianggap mengenai kelemahan itu (unit).")]
        [SerializeField] private float weaknessSnapMargin = 0.35f;

        public bool AllowsPassThrough(Vector2 point, Vector2 direction) =>
            runner != null && runner.AimedAtWeakness(point, direction);

        public bool OnHarpoonHit(HarpoonProjectile harpoon, Vector2 hitPoint)
        {
            if (runner == null) return false;
            BossWeakness near = runner.FindWeaknessAt(hitPoint, weaknessSnapMargin);
            return runner.HandleHarpoonHit(near, harpoon);
        }

        private void OnCollisionStay2D(Collision2D collision) => TryContactDamage(collision.collider);
        private void OnTriggerStay2D(Collider2D other) => TryContactDamage(other);

        private void TryContactDamage(Collider2D other)
        {
            if (runner == null || !runner.IsBodyHarmful) return;
            if (other.GetComponentInParent<PlayerMovement>() == null) return;
            runner.DamagePlayer(transform.position);
        }
    }
}
