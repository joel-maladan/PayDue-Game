using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Pickup perbaikan hull di ruang buntu berhadiah. Disentuh = +hull (lihat TrenchConfig.hullRepairAmount).
    /// Kalau hull masih penuh, pickup tidak dipakai dan tetap di tempat (bisa diambil nanti).
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchHullPickup : MonoBehaviour
    {
        [SerializeField] private GameObject visual;
        [SerializeField] private float bobAmplitude = 0.15f;
        [SerializeField] private float bobSpeed = 2f;

        private Collider2D col;
        private Vector3 visualBasePos;
        private bool subscribed;

        private void Awake()
        {
            col = GetComponent<Collider2D>();
            col.isTrigger = true;
            if (visual != null) visualBasePos = visual.transform.localPosition;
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
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.GetComponentInParent<SubmarineController>() == null) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;
            if (game.RequestHullRepair() == TrenchHullRepairResult.Repaired)
            {
                SubmarineController.SpawnExplosion(transform.position, 0.8f, new Color(0.4f, 1f, 0.55f, 1f));
                Refresh();
            }
        }

        public void Refresh()
        {
            TrenchGame game = TrenchGame.Instance;
            bool present = game != null && game.Run != null && game.Run.IsHullRepairAvailable;
            if (visual != null) visual.SetActive(present);
            if (col == null) col = GetComponent<Collider2D>();
            if (col != null) col.enabled = present;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject pickupVisual) => visual = pickupVisual;
#endif
    }
}
