using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Proyektil serangan boss pixel-perfect (dipakai ulang lewat pool):
    /// mendukung gerak lurus, gerak mengorbit (bola memutar), orientasi arah (dart),
    /// perlambatan saat fase Clicker (20% speed), dan snap ke grid 32 PPU.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public class BossProjectile : MonoBehaviour
    {
        private const float PixelGrid = 32f;

        private BossBrainRunner runner;
        private SpriteRenderer spriteRenderer;
        private CircleCollider2D circleCollider;
        private Rect bounds;
        private Vector2 simPos;
        private Vector2 velocity;
        private float lifetime;
        private float hitRadius = 0.25f;

        // Orbit mode (cluster bola memutar)
        private bool orbiting;
        private Vector2 orbitCenter;
        private Vector2 orbitCenterVelocity;
        private float orbitRadius;
        private float orbitAngle;
        private float orbitAngularSpeed;
        private bool orientToVelocity;

        public bool IsActive => gameObject.activeSelf;

        public void Init(BossBrainRunner owner)
        {
            runner = owner;
            spriteRenderer = GetComponent<SpriteRenderer>();
            circleCollider = GetComponent<CircleCollider2D>();
            var rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            circleCollider.isTrigger = true;
            gameObject.SetActive(false);
        }

        public void ConfigureVisual(Sprite sprite, Material material, Color color, float visualScale, float colliderRadius, bool faceVelocity)
        {
            if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();
            if (circleCollider == null) circleCollider = GetComponent<CircleCollider2D>();

            if (sprite != null) spriteRenderer.sprite = sprite;
            if (material != null) spriteRenderer.sharedMaterial = material;
            spriteRenderer.color = color;
            transform.localScale = Vector3.one * visualScale;
            hitRadius = colliderRadius;
            circleCollider.radius = visualScale > 0.001f ? colliderRadius / visualScale : 0.25f;
            orientToVelocity = faceVelocity;
        }

        public void Fire(Vector2 position, Vector2 vel, Rect arenaBounds, float maxLifetime)
        {
            orbiting = false;
            simPos = position;
            velocity = vel;
            bounds = arenaBounds;
            lifetime = maxLifetime;
            ApplyPixelTransform(vel);
            gameObject.SetActive(true);
        }

        public void FireOrbiting(Vector2 center, Vector2 centerVel, float radius, float startAngleRad, float angularSpeedRad, Rect arenaBounds, float maxLifetime)
        {
            orbiting = true;
            orbitCenter = center;
            orbitCenterVelocity = centerVel;
            orbitRadius = radius;
            orbitAngle = startAngleRad;
            orbitAngularSpeed = angularSpeedRad;
            bounds = arenaBounds;
            lifetime = maxLifetime;
            simPos = orbitCenter + new Vector2(Mathf.Cos(orbitAngle), Mathf.Sin(orbitAngle)) * orbitRadius;
            ApplyPixelTransform(centerVel);
            gameObject.SetActive(true);
        }

        public void Despawn()
        {
            orbiting = false;
            gameObject.SetActive(false);
        }

        private void Update()
        {
            float dt = BossTime.Delta * BossAttackController.BulletSpeedScale;
            if (dt <= 0f) return;

            Vector2 moveDir;
            if (orbiting)
            {
                orbitCenter += orbitCenterVelocity * dt;
                orbitAngle += orbitAngularSpeed * dt;
                Vector2 next = orbitCenter + new Vector2(Mathf.Cos(orbitAngle), Mathf.Sin(orbitAngle)) * orbitRadius;
                moveDir = next - simPos;
                simPos = next;
            }
            else
            {
                simPos += velocity * dt;
                moveDir = velocity;
            }

            ApplyPixelTransform(moveDir);

            lifetime -= dt;
            if (lifetime <= 0f || !bounds.Contains(simPos))
            {
                Despawn();
                return;
            }

            // Karang pelindung menahan bola.
            ArenaCoral coral = ArenaCoral.FindOverlapping(simPos, hitRadius);
            if (coral != null)
            {
                coral.TakeHit(simPos);
                Despawn();
            }
        }

        private void ApplyPixelTransform(Vector2 dir)
        {
            float sx = Mathf.Round(simPos.x * PixelGrid) / PixelGrid;
            float sy = Mathf.Round(simPos.y * PixelGrid) / PixelGrid;
            transform.position = new Vector3(sx, sy, 0f);

            if (orientToVelocity && dir.sqrMagnitude > 0.0001f)
            {
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                // Snap rotasi ke kelipatan 15 derajat supaya sprite dart tetap tajam pixel-perfect
                angle = Mathf.Round(angle / 15f) * 15f;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
            else
            {
                transform.rotation = Quaternion.identity;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.GetComponentInParent<PlayerMovement>() == null) return;
            runner?.DamagePlayer(simPos);
            Despawn();
        }
    }
}
