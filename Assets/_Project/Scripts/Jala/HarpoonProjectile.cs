using System;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Proyektil harpoon yang ditembakkan oleh HarpoonSystem.
    /// Menangani pergerakan maju, tali penghubung (LineRenderer),
    /// deteksi tabrakan, dan mekanik penarikan kembali (retract).
    ///
    /// Setup Prefab Harpoon:
    /// 1. Buat GameObject 2D baru (misalnya Sprite panah/tombak).
    /// 2. Tambahkan Rigidbody2D (Kinematic).
    /// 3. Tambahkan Collider2D (BoxCollider2D atau CircleCollider2D) → isTrigger = true.
    /// 4. Tambahkan script ini.
    /// 5. LineRenderer otomatis dibuat untuk tali.
    /// 6. Simpan sebagai Prefab, lalu assign ke HarpoonSystem.harpoonPrefab.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class HarpoonProjectile : MonoBehaviour
    {
        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Kecepatan")]
        [Tooltip("Kecepatan proyektil saat meluncur ke arah target")]
        [SerializeField] private float projectileSpeed = 25f;

        [Tooltip("Kecepatan penarikan harpoon kembali ke pemain")]
        [SerializeField] private float retractSpeed = 18f;

        [Header("Jarak")]
        [Tooltip("Jarak maksimal harpoon sebelum otomatis ditarik kembali")]
        [SerializeField] private float maxDistance = 12f;

        [Header("Tali / Rope (LineRenderer)")]
        [Tooltip("Lebar tali di ujung pemain")]
        [SerializeField] private float ropeStartWidth = 0.06f;

        [Tooltip("Lebar tali di ujung harpoon")]
        [SerializeField] private float ropeEndWidth = 0.03f;

        [Tooltip("Warna tali")]
        [SerializeField] private Color ropeColor = new Color(0.85f, 0.75f, 0.55f, 1f);

        [Header("Layer Tabrakan")]
        [Tooltip("Tag yang dianggap sebagai target yang bisa ditangkap (misal: 'Fish')")]
        [SerializeField] private string[] hitTags = { "Fish", "Enemy" };

        [Tooltip("Tag untuk dinding/tembok yang menghentikan harpoon")]
        [SerializeField] private string[] wallTags = { "Wall", "Ground", "Obstacle" };

        [Header("Efek Tabrakan / Gelembung")]
        [Tooltip("Prefab partikel cipratan gelembung saat mengenai ikan (opsional, jika kosong otomatis dibuat)")]
        [SerializeField] private GameObject hitBubblePrefab;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private enum HarpoonState { Flying, Stuck, Retracting, Finished }
        private HarpoonState state = HarpoonState.Flying;

        private Rigidbody2D rb;
        private LineRenderer ropeLine;
        private Transform ownerTransform; // Transform pemain yang menembak
        private Transform ropeOriginTransform; // Titik pangkal tali (moncong harpoon gun jika ada)
        private Vector2 flyDirection;
        private Vector2 launchOrigin;
        private Action onFinishedCallback;

        // Object yang tertancap (jika mengenai ikan)
        private Transform stuckTarget;
        private Vector3 stuckLocalOffset;

        // Timer untuk stuck state sebelum ditarik kembali
        private float stuckTimer;
        private const float STUCK_DURATION = 0.3f; // Jeda visual sebelum retract

        // True selama minigame gauge meter berjalan: harpoon diam, tidak ditarik
        private bool holdForMinigame;

        // Properti publik
        public bool IsFinished => state == HarpoonState.Finished;
        public Transform OwnerTransform => ownerTransform;

        // ─────────────────────── INITIALIZATION ────────────────────────
        /// <summary>
        /// Dipanggil oleh HarpoonSystem untuk meluncurkan harpoon.
        /// </summary>
        public void Launch(Vector2 direction, Transform owner, Action onFinished = null, Transform ropeOrigin = null)
        {
            ownerTransform = owner;
            ropeOriginTransform = ropeOrigin;
            flyDirection = direction.normalized;
            launchOrigin = transform.position;
            onFinishedCallback = onFinished;
            state = HarpoonState.Flying;

            // Setup Rigidbody2D
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            // Setup tali
            SetupRopeLine();
        }

        // ─────────────────────── UPDATE LOOP ───────────────────────────
        private void Update()
        {
            if (state == HarpoonState.Finished) return;
            if (ownerTransform == null)
            {
                Finish();
                return;
            }

            switch (state)
            {
                case HarpoonState.Flying:
                    UpdateFlying();
                    break;
                case HarpoonState.Stuck:
                    UpdateStuck();
                    break;
                case HarpoonState.Retracting:
                    UpdateRetracting();
                    break;
            }

            UpdateRopeLine();
        }

        // ─────────────────────── STATE: FLYING ─────────────────────────
        private void UpdateFlying()
        {
            // Gerakkan proyektil maju
            Vector3 movement = (Vector3)(flyDirection * projectileSpeed * Time.deltaTime);
            transform.position += movement;

            // Cek apakah sudah melewati jarak maksimal
            float distFromOrigin = Vector2.Distance(launchOrigin, transform.position);
            if (distFromOrigin >= maxDistance)
            {
                StartRetract();
            }
        }

        // ─────────────────────── STATE: STUCK ──────────────────────────
        private void UpdateStuck()
        {
            // Ikuti target yang tertancap (jika masih ada)
            if (stuckTarget != null)
            {
                transform.position = stuckTarget.TransformPoint(stuckLocalOffset);
            }

            // Tahan di tempat selama gauge meter berjalan (dengan guard pengaman jika minigame sudah selesai)
            if (holdForMinigame)
            {
                if (FishingGaugeUI.Instance == null || !FishingGaugeUI.Instance.IsActive)
                {
                    holdForMinigame = false;
                    StartRetract();
                }
                return;
            }

            stuckTimer += Time.deltaTime;
            if (stuckTimer >= STUCK_DURATION)
            {
                StartRetract();
            }
        }

        // ─────────────────────── STATE: RETRACTING ─────────────────────
        private void UpdateRetracting()
        {
            if (ownerTransform == null)
            {
                Finish();
                return;
            }

            Vector2 toOwner = (Vector2)ownerTransform.position - (Vector2)transform.position;
            float distToOwner = toOwner.magnitude;
            float step = retractSpeed * Time.deltaTime;

            // Cek jarak sebelum melangkah agar retract cepat / frame lag tidak overshoot melewati pemain
            if (distToOwner <= Mathf.Max(0.5f, step))
            {
                Finish();
                return;
            }

            // Gerak kembali ke pemain
            Vector2 dirToOwner = toOwner / distToOwner;
            transform.position += (Vector3)(dirToOwner * step);

            // Rotasi menghadap arah kembali
            float angle = Mathf.Atan2(dirToOwner.y, dirToOwner.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0, 0, angle + 180f); // +180 karena kembali
        }

        // ─────────────────────── COLLISION ──────────────────────────────
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (state != HarpoonState.Flying) return;

            // Jangan menabrak pemilik sendiri
            if (other.transform == ownerTransform || other.transform.IsChildOf(ownerTransform))
                return;

            // Cek apakah objek memiliki komponen FishNPC
            FishNPC fish = other.GetComponent<FishNPC>() ?? other.GetComponentInParent<FishNPC>();
            if (fish != null)
            {
                if (fish.IsCaught) return;
                SpawnHitSplash(transform.position);
                fish.Catch(this);
                // Harpoon menancap di ikan dan mengikuti gerakan ikan
                StickTo(other.transform);
                return;
            }

            // Cek apakah mengenai ikan/musuh bertag khusus
            if (HasTag(other, hitTags))
            {
                SpawnHitSplash(transform.position);
                StickTo(other.transform);
                return;
            }

            // Abaikan semua trigger non-ikan (MapCameraBounds, OxygenVent, SubmarineSpot, SeaHazard, Chest, dll.)
            if (other.isTrigger)
                return;

            // Cek apakah mengenai dinding
            if (HasTag(other, wallTags))
            {
                StickTo(null); // Stuck di tempat, tanpa ikut bergerak
                return;
            }

            // Default: harpoon menancap di collider solid (misal Tilemap_Terrain)
            StickTo(null);
        }

        /// <summary>
        /// Versi untuk Collider2D non-trigger.
        /// </summary>
        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (state != HarpoonState.Flying) return;

            if (collision.transform == ownerTransform || collision.transform.IsChildOf(ownerTransform))
                return;

            // Cek apakah objek memiliki komponen FishNPC
            FishNPC fish = collision.gameObject.GetComponent<FishNPC>() ?? collision.gameObject.GetComponentInParent<FishNPC>();
            if (fish != null)
            {
                SpawnHitSplash(collision.GetContact(0).point);
                fish.Catch(this);
                StickTo(collision.transform);
                return;
            }

            if (HasTag(collision.collider, hitTags))
            {
                SpawnHitSplash(collision.GetContact(0).point);
                StickTo(collision.transform);
                return;
            }

            StickTo(null);
        }

        // ─────────────────────── STATE TRANSITIONS ─────────────────────
        /// <summary>
        /// Dipanggil FishNPC saat gauge meter mulai: harpoon diam di tempat.
        /// </summary>
        public void HoldForMinigame()
        {
            holdForMinigame = true;
        }

        /// <summary>
        /// Dipanggil FishNPC saat gauge selesai (sukses/gagal): harpoon mulai ditarik kembali.
        /// </summary>
        public void ResumeRetract()
        {
            holdForMinigame = false;
            if (state == HarpoonState.Stuck)
            {
                StartRetract();
            }
        }

        private void StickTo(Transform target)
        {
            state = HarpoonState.Stuck;
            stuckTimer = 0f;

            if (target != null)
            {
                stuckTarget = target;
                stuckLocalOffset = target.InverseTransformPoint(transform.position);
            }
        }

        private void StartRetract()
        {
            state = HarpoonState.Retracting;
            stuckTarget = null;
        }

        private void Finish()
        {
            if (state == HarpoonState.Finished) return;
            state = HarpoonState.Finished;

            onFinishedCallback?.Invoke();
            Destroy(gameObject);
        }

        // ─────────────────────── ROPE (LineRenderer) ───────────────────
        private void SetupRopeLine()
        {
            ropeLine = GetComponent<LineRenderer>();
            if (ropeLine == null)
            {
                ropeLine = gameObject.AddComponent<LineRenderer>();
            }

            ropeLine.positionCount = 2;
            ropeLine.startWidth = ropeStartWidth;
            ropeLine.endWidth = ropeEndWidth;
            ropeLine.material = new Material(Shader.Find("Sprites/Default"));
            ropeLine.startColor = ropeColor;
            ropeLine.endColor = ropeColor;
            ropeLine.sortingOrder = 99;
            ropeLine.useWorldSpace = true;
            ropeLine.enabled = true;
        }

        private void UpdateRopeLine()
        {
            if (ropeLine == null || ownerTransform == null) return;

            Vector3 startPos = ropeOriginTransform != null ? ropeOriginTransform.position : ownerTransform.position;
            ropeLine.SetPosition(0, startPos);
            ropeLine.SetPosition(1, transform.position);
        }

        // ─────────────────────── HELPER ────────────────────────────────
        private bool HasTag(Collider2D col, string[] tags)
        {
            if (col == null || tags == null) return false;
            foreach (string tag in tags)
            {
                if (!string.IsNullOrEmpty(tag) && string.Equals(col.tag, tag, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private bool HasTag(Component comp, string[] tags)
        {
            if (comp == null || tags == null) return false;
            foreach (string tag in tags)
            {
                if (!string.IsNullOrEmpty(tag) && string.Equals(comp.tag, tag, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        // ─────────────────────── HIT SPLASH EFFECT ─────────────────────
        private void SpawnHitSplash(Vector3 position)
        {
            if (hitBubblePrefab != null)
            {
                Instantiate(hitBubblePrefab, position, Quaternion.identity);
                return;
            }

            // Buat efek cipratan gelembung air prosedural jika prefab kosong
            GameObject splashObj = new GameObject("HitBubbleSplash");
            splashObj.transform.position = position;

            ParticleSystem ps = splashObj.AddComponent<ParticleSystem>();

            var main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.duration = 0.5f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.25f);
            main.startColor = new Color(0.8f, 0.95f, 1f, 0.9f);
            main.gravityModifier = -0.08f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0.0f, 16) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.12f;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0.0f), new GradientColorKey(new Color(0.5f, 0.85f, 1f), 1.0f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1.0f, 0.0f), new GradientAlphaKey(0.0f, 1.0f) }
            );
            colorOverLifetime.color = grad;

            var renderer = splashObj.GetComponent<ParticleSystemRenderer>();
            renderer.sortingOrder = 10;
            renderer.material = new Material(Shader.Find("Sprites/Default"));

            ps.Play();
            Destroy(splashObj, 1.2f);
        }
    }
}