using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Gerombolan ikan bonus di ruang buntu berhadiah. Ikan berputar-putar; ditabrak kapal = beberapa ikan
    /// rank C masuk Chest (TrenchConfig.fishSchoolCount), lalu gerombolan bubar. Sekali per main.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class TrenchFishSchool : MonoBehaviour
    {
        [SerializeField] private GameObject visual;
        [Tooltip("Ikan-ikan (child visual) yang berputar mengelilingi pusat.")]
        [SerializeField] private Transform[] fish;
        [SerializeField] private float orbitRadius = 1.4f;
        [SerializeField] private float orbitSpeed = 1.6f;

        private Collider2D col;
        private bool subscribed;

        private void Awake()
        {
            col = GetComponent<Collider2D>();
            col.isTrigger = true;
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
            if (fish == null || visual == null || !visual.activeSelf) return;
            for (int i = 0; i < fish.Length; i++)
            {
                if (fish[i] == null) continue;
                float phase = i * Mathf.PI * 2f / fish.Length;
                float a = Time.time * orbitSpeed + phase;
                float r = orbitRadius * (0.75f + 0.25f * Mathf.Sin(Time.time * 2.3f + i));
                Vector2 p = new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * r;
                fish[i].localPosition = p;
                // Hadapkan ikan ke arah gerak (tangen lingkaran).
                Vector2 tangent = new Vector2(-Mathf.Sin(a), Mathf.Cos(a) * 0.6f);
                fish[i].localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg);
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.GetComponentInParent<SubmarineController>() == null) return;
            TrenchGame game = TrenchGame.Instance;
            if (game == null) return;
            if (game.RequestFishSchool() > 0)
            {
                SubmarineController.SpawnExplosion(transform.position, 1.2f, new Color(0.55f, 0.85f, 1f, 1f));
                Refresh();
            }
        }

        public void Refresh()
        {
            TrenchGame game = TrenchGame.Instance;
            bool present = game != null && game.Run != null && game.Run.IsFishSchoolAvailable;
            if (visual != null) visual.SetActive(present);
            if (col == null) col = GetComponent<Collider2D>();
            if (col != null) col.enabled = present;
        }

#if UNITY_EDITOR
        public void EditorSetup(GameObject schoolVisual, Transform[] schoolFish)
        {
            visual = schoolVisual;
            fish = schoolFish;
        }
#endif
    }
}
