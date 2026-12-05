using UnityEngine;
using UnityEngine.Events;

namespace PayDue
{
    /// <summary>
    /// Komponen dasar reusable untuk semua rintangan laut, bahaya dungeon (The Trench),
    /// maupun serangan/proyektil Boss (Dark Abyss) yang mengurangi oksigen Acep.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SeaHazard : MonoBehaviour
    {
        [Header("Pengaturan Damage Oksigen")]
        [Tooltip("Jumlah oksigen (dalam detik) yang berkurang saat Acep terkena rintangan ini")]
        [SerializeField, Min(1f)] private float oxygenDamage = 20f;

        [Tooltip("Kekuatan dorongan knockback menjauhi rintangan")]
        [SerializeField, Min(0f)] private float knockbackForce = 7.5f;

        [Tooltip("Durasi knockback (detik)")]
        [SerializeField, Min(0.05f)] private float knockbackDuration = 0.22f;

        [Tooltip("Jika true, tetap mengurangi oksigen jika pemain diam di dalam collider setelah i-frame habis")]
        [SerializeField] private bool damageOnStay = true;

        [Header("Filter Pemain")]
        [SerializeField] private string playerTag = "Player";

        [Header("Events")]
        [Tooltip("Dipanggil saat rintangan berhasil mengenai pemain (cocok untuk SFX/VFX)")]
        public UnityEvent onHitPlayer;

        private Collider2D hazardCollider;

        public float OxygenDamage
        {
            get => oxygenDamage;
            set => oxygenDamage = Mathf.Max(0f, value);
        }

        public void Configure(float damage, float kbForce, float kbDuration)
        {
            oxygenDamage = Mathf.Max(0f, damage);
            knockbackForce = Mathf.Max(0f, kbForce);
            knockbackDuration = Mathf.Max(0.05f, kbDuration);
        }

        private void Awake()
        {
            hazardCollider = GetComponent<Collider2D>();
            if (hazardCollider != null)
            {
                hazardCollider.isTrigger = true;
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            TryDamagePlayer(other);
        }

        private void OnTriggerStay2D(Collider2D other)
        {
            if (!damageOnStay) return;
            TryDamagePlayer(other);
        }

        private void TryDamagePlayer(Collider2D other)
        {
            if (other == null) return;
            if (!IsPlayerCollider(other, out Transform playerRoot)) return;
            if (OxygenSystem.Instance == null) return;

            Vector2 awayDir = (Vector2)(playerRoot.position - transform.position);
            if (awayDir.sqrMagnitude < 0.0001f)
            {
                awayDir = Vector2.up;
            }
            else
            {
                awayDir.Normalize();
            }

            Vector2 impulse = awayDir * knockbackForce;
            bool damaged = OxygenSystem.Instance.TakeOxygenDamage(oxygenDamage, impulse, knockbackDuration);
            if (damaged)
            {
                onHitPlayer?.Invoke();
            }
        }

        private bool IsPlayerCollider(Collider2D other, out Transform playerRoot)
        {
            PlayerMovement movement = other.GetComponent<PlayerMovement>() ?? other.GetComponentInParent<PlayerMovement>();
            if (movement != null)
            {
                playerRoot = movement.transform;
                return true;
            }

            if (!string.IsNullOrEmpty(playerTag) && other.CompareTag(playerTag))
            {
                playerRoot = other.transform;
                return true;
            }

            playerRoot = null;
            return false;
        }

        private void OnDrawGizmosSelected()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col == null) return;

            Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.3f);
            Gizmos.DrawCube(col.bounds.center, col.bounds.size);
            Gizmos.color = new Color(1f, 0.25f, 0.25f, 0.9f);
            Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
        }
    }
}
