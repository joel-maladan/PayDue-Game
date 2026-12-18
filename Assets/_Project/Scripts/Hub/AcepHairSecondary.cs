using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Gerak sekunder rambut Acep di Hub (layer rambut terpisah).
    /// - Condong (lean) dihitung pegas teredam dalam satuan pixel, lalu dipetakan ke varian sprite rambut
    ///   (sheet: k = -3..+2 px, negatif = ke belakang). Semua perubahan bergerak per 1 px.
    /// - Jalan: condong ke belakang + kibas kecil tiap langkah. Berhenti: impuls ke depan (overshoot) lalu kembali.
    /// - Idle: goyang pelan karena angin laut.
    /// - Vertikal: rambut sedikit telat mengikuti HeadAnchor (parent) saat kepala naik-turun -> memantul 1 px.
    /// Pasang di child "Hair" di bawah HeadAnchor (HeadAnchor dianimasikan oleh clip Idle/Walk).
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class AcepHairSecondary : MonoBehaviour
    {
        [Header("Referensi")]
        [Tooltip("Varian rambut urut dari paling ke belakang (k=-3) sampai paling ke depan (k=+2).")]
        [SerializeField] private Sprite[] leanSprites;
        [Tooltip("Index varian netral (k=0) di dalam leanSprites.")]
        [SerializeField] private int restIndex = 3;
        [SerializeField] private PlayerHubMovement movement;
        [SerializeField] private float pixelsPerUnit = 32f;

        [Header("Pegas Condong (px)")]
        [SerializeField, Range(0.5f, 8f)] private float leanFrequency = 3.0f;
        [SerializeField, Range(0.05f, 1.2f)] private float leanDamping = 0.38f;

        [Header("Jalan")]
        [Tooltip("Target condong saat jalan (negatif = ke belakang).")]
        [SerializeField] private float walkLean = -1.7f;
        [Tooltip("Amplitudo kibas tiap langkah (px).")]
        [SerializeField] private float walkFlutterAmplitude = 0.55f;
        [Tooltip("Frekuensi kibas (Hz); idealnya 2x siklus jalan (siklus 0.6 s -> 3.33 Hz).")]
        [SerializeField] private float walkFlutterFrequency = 3.33f;
        [Tooltip("Impuls kecepatan ke depan saat berhenti (px/s) -> overshoot.")]
        [SerializeField] private float stopImpulse = 11f;

        [Header("Angin Idle")]
        [SerializeField] private float windCenter = -0.45f;
        [SerializeField] private float windAmplitude = 0.6f;
        [SerializeField] private float windFrequency = 0.42f;
        [Tooltip("Porsi hembusan acak (Perlin) dibanding ayunan sinus.")]
        [SerializeField, Range(0f, 1f)] private float windGustiness = 0.4f;

        [Header("Pantulan Vertikal")]
        [SerializeField, Range(1f, 15f)] private float bounceFrequency = 6.5f;
        [SerializeField, Range(0.05f, 1.2f)] private float bounceDamping = 0.3f;
        [SerializeField, Range(0, 2)] private int maxBouncePixels = 1;

        private SpriteRenderer sr;
        private Transform anchor;
        private Transform facingRoot;
        private float lean, leanVel;
        private float bounceY, bounceVel;
        private bool wasMoving;
        private float lastFacingSign = 1f;
        private float noiseSeed;

        public float CurrentLeanPixels => lean;

        private void Awake()
        {
            sr = GetComponent<SpriteRenderer>();
            anchor = transform.parent;
            if (movement == null) movement = GetComponentInParent<PlayerHubMovement>();
            facingRoot = movement != null ? movement.transform : transform.root;
            lastFacingSign = Mathf.Sign(facingRoot.lossyScale.x);
            noiseSeed = Random.Range(0f, 100f);
            if (anchor != null) bounceY = anchor.localPosition.y * pixelsPerUnit;
            lean = windCenter;
        }

        private void LateUpdate()
        {
            float dt = Mathf.Min(Time.deltaTime, 1f / 20f);
            if (dt <= 0f) return;
            float t = Time.time;
            bool moving = movement != null && movement.IsMoving;

            // Balik arah: rambut yang tadinya di belakang kini ada di depan.
            float facingSign = Mathf.Sign(facingRoot.lossyScale.x);
            if (facingSign != lastFacingSign)
            {
                lean = -lean;
                leanVel = -leanVel;
                lastFacingSign = facingSign;
            }

            if (wasMoving && !moving) leanVel += stopImpulse;
            wasMoving = moving;

            float target;
            if (moving)
            {
                target = walkLean + walkFlutterAmplitude * Mathf.Sin(t * Mathf.PI * 2f * walkFlutterFrequency);
            }
            else
            {
                float sine = Mathf.Sin(t * Mathf.PI * 2f * windFrequency);
                float gust = Mathf.PerlinNoise(t * 0.55f, noiseSeed) * 2f - 1f;
                target = windCenter + windAmplitude * Mathf.Lerp(sine, gust, windGustiness);
            }

            // Pegas condong (2 substep supaya stabil).
            for (int i = 0; i < 2; i++)
            {
                Spring(ref lean, ref leanVel, target, leanFrequency, leanDamping, dt * 0.5f);
            }

            // Pantulan vertikal: mengejar posisi HeadAnchor dengan telat.
            float anchorPx = anchor != null ? anchor.localPosition.y * pixelsPerUnit : 0f;
            for (int i = 0; i < 2; i++)
            {
                Spring(ref bounceY, ref bounceVel, anchorPx, bounceFrequency, bounceDamping, dt * 0.5f);
            }

            // Terapkan: varian sprite + offset per 1 px.
            if (leanSprites != null && leanSprites.Length > 0)
            {
                int minK = -restIndex;
                int maxK = leanSprites.Length - 1 - restIndex;
                int k = Mathf.Clamp(Mathf.RoundToInt(lean), minK, maxK);
                Sprite s = leanSprites[restIndex + k];
                if (s != null && sr.sprite != s) sr.sprite = s;
            }

            int yPx = Mathf.Clamp(Mathf.RoundToInt(bounceY - anchorPx), -maxBouncePixels, maxBouncePixels);
            transform.localPosition = new Vector3(0f, yPx / pixelsPerUnit, 0f);
        }

        private static void Spring(ref float x, ref float v, float target, float freqHz, float zeta, float dt)
        {
            float w = Mathf.PI * 2f * freqHz;
            float a = -w * w * (x - target) - 2f * zeta * w * v;
            v += a * dt;
            x += v * dt;
        }
    }
}
