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

        // Versi pixel art: sprite ranjau dengan lampu peringatan yang berkedip (menggantikan putaran bentuk placeholder).
        private SpriteRenderer pixelSprite;
        private Sprite[] pixelFrames;
        private float blinkOffset;
        private PixelDynamicLight2D beaconLight;

        private void Awake()
        {
            col = GetComponent<CircleCollider2D>();
            col.isTrigger = true;
            basePosition = transform.localPosition;
            if (visual == null && transform.childCount > 0) visual = transform.GetChild(0).gameObject;
            ApplyPixelVisual();
            EnsureBeaconLight();
        }

        private void EnsureBeaconLight()
        {
            beaconLight = GetComponent<PixelDynamicLight2D>();
            if (beaconLight == null) beaconLight = gameObject.AddComponent<PixelDynamicLight2D>();
            beaconLight.source = PixelDynamicLight2D.Source.Flora;
            beaconLight.innerRadius = 0.25f;
            beaconLight.radius = 3.2f;
            beaconLight.intensity = 0.35f;
            beaconLight.rimStrength = 1.0f;
        }

        private void ApplyPixelVisual()
        {
            TrenchPixelFx fx = TrenchPixelFx.Instance;
            if (fx == null || visual == null || fx.floatingMine == null || fx.floatingMine.Length < 2 || fx.floatingMine[0] == null) return;

            SpriteRenderer reference = visual.GetComponentInChildren<SpriteRenderer>(true);
            foreach (SpriteRenderer r in visual.GetComponentsInChildren<SpriteRenderer>(true)) r.enabled = false;

            GameObject go = new GameObject("PixelMine");
            go.transform.SetParent(visual.transform, false);
            pixelSprite = go.AddComponent<SpriteRenderer>();
            PixelLight2DManager.ApplyToSprite(pixelSprite);
            pixelSprite.sprite = fx.floatingMine[0];
            if (reference != null)
            {
                pixelSprite.sortingLayerID = reference.sortingLayerID;
                pixelSprite.sortingOrder = reference.sortingOrder;
            }
            pixelFrames = fx.floatingMine;
            blinkOffset = phase * 0.37f;
        }

        private void Update()
        {
            if (exploded) return;
            transform.localPosition = basePosition + Vector3.up * Mathf.Sin((Time.time + phase) * bobSpeed) * bobAmplitude;
            bool lit = Mathf.Repeat(Time.time + blinkOffset, 1.4f) < 0.15f;
            if (pixelSprite != null)
            {
                // Pixel art tidak diputar (piksel jadi pecah); cukup bobbing + lampu kedip 0.15 dtk tiap 1.4 dtk.
                visual.transform.localRotation = Quaternion.identity;
                pixelSprite.sprite = pixelFrames[lit ? 1 : 0];
            }
            else if (visual != null) visual.transform.localRotation = Quaternion.Euler(0f, 0f, Time.time * 20f);
            if (beaconLight != null)
            {
                beaconLight.intensity = lit ? 1.15f : 0.32f;
            }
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
            if (beaconLight != null) beaconLight.enabled = false;
            col.enabled = false;
        }

        public void ResetHazard()
        {
            // Ruangan yang belum pernah aktif belum menjalankan Awake: ranjaunya masih utuh, jangan disentuh.
            if (col == null) return;
            exploded = false;
            transform.localPosition = basePosition;
            if (visual != null) visual.SetActive(true);
            if (beaconLight != null) beaconLight.enabled = true;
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
