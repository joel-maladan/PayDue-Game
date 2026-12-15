using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Ranjau melayang (Spec US-46): naik-turun pelan (sinus), meledak saat disentuh kapal → RegisterHit(Mine),
    /// lalu hilang sampai ruangan di-reset (respawn / masuk lagi ke cabang).
    /// </summary>
    [RequireComponent(typeof(CircleCollider2D))]
    public class TrenchFloatingMine : MonoBehaviour, ITrenchResettable
    {
        [SerializeField] private float bobAmplitude = 0.8f;
        [SerializeField] private float bobSpeed = 1.2f;
        [Tooltip("Geser fase supaya ranjau berdekatan tidak bergerak serempak.")]
        [SerializeField] private float phase;
        [SerializeField] private GameObject visual;

        private Vector3 basePosition;
        private bool exploded;
        private CircleCollider2D col;

        private void Awake()
        {
            col = GetComponent<CircleCollider2D>();
            col.isTrigger = true;
            basePosition = transform.localPosition;
            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0).gameObject;
        }

        private void Update()
        {
            if (exploded) return;
            transform.localPosition = basePosition + Vector3.up * Mathf.Sin((Time.time + phase) * bobSpeed) * bobAmplitude;
            if (visual != null) visual.transform.localRotation = Quaternion.Euler(0f, 0f, Time.time * 20f);
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (exploded) return;
            SubmarineController sub = other.GetComponentInParent<SubmarineController>();
            if (sub == null) return;

            Explode();
            if (TrenchGame.Instance != null)
            {
                Vector2 push = (Vector2)(sub.transform.position - transform.position);
                TrenchGame.Instance.ReportHit(TrenchHitSource.Mine, push);
            }
        }

        private void Explode()
        {
            exploded = true;
            TrenchAudio.Play(TrenchSfx.MineExplode);
            SubmarineController.SpawnExplosion(transform.position, 1.2f, new Color(1f, 0.55f, 0.2f, 1f));
            CameraShake.ShakeCamera(0.2f, 0.15f);
            if (visual != null) visual.SetActive(false);
            col.enabled = false;
        }

        public void ResetHazard()
        {
            // Ruangan yang belum pernah aktif belum menjalankan Awake: ranjaunya masih utuh, jangan disentuh.
            if (col == null) return;
            exploded = false;
            transform.localPosition = basePosition;
            if (visual != null) visual.SetActive(true);
            if (col != null) col.enabled = true;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject mineVisual, float amplitude, float speed, float phaseOffset)
        {
            visual = mineVisual;
            bobAmplitude = amplitude;
            bobSpeed = speed;
            phase = phaseOffset;
        }
#endif
    }
}
