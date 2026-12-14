using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Bola serangan boss (dipakai ulang lewat pool). Bergerak lurus, hilang saat keluar arena,
    /// mengenai karang pelindung, atau mengenai Acep. Damage lewat BossBrainRunner.DamagePlayer.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public class BossProjectile : MonoBehaviour
    {
        private BossBrainRunner runner;
        private Rect bounds;
        private Vector2 velocity;
        private float lifetime;

        public bool IsActive => gameObject.activeSelf;

        public void Init(BossBrainRunner owner)
        {
            runner = owner;
            var rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            GetComponent<CircleCollider2D>().isTrigger = true;
            gameObject.SetActive(false);
        }

        public void Fire(Vector2 position, Vector2 vel, Rect arenaBounds, float maxLifetime)
        {
            transform.position = position;
            velocity = vel;
            bounds = arenaBounds;
            lifetime = maxLifetime;
            gameObject.SetActive(true);
        }

        public void Despawn()
        {
            gameObject.SetActive(false);
        }

        private void Update()
        {
            transform.position += (Vector3)(velocity * BossTime.Delta);
            lifetime -= BossTime.Delta;
            if (lifetime <= 0f || !bounds.Contains(transform.position))
            {
                Despawn();
                return;
            }

            // Karang pelindung menahan bola (cek manual: bola kinematic tidak selalu memicu trigger dengan collider statis).
            ArenaCoral coral = ArenaCoral.FindOverlapping(transform.position, transform.lossyScale.x * 0.5f);
            if (coral != null)
            {
                coral.TakeHit(transform.position);
                Despawn();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.GetComponentInParent<PlayerMovement>() == null) return;
            runner?.DamagePlayer(transform.position);
            Despawn();
        }
    }
}
