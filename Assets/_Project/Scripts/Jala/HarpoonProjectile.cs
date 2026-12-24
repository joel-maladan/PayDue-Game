using System;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Proyektil harpoon yang ditembakkan oleh HarpoonSystem.
    /// Dilengkapi animasi tali dinamis per fase ala Dave the Diver:
    /// - Flying: gelombang cambuk (whip wave) merambat dari moncong ke ekor harpoon + semburan gelembung tembak.
    /// - Stuck: sentakan "twang" saat menancap + getaran tegang halus saat ikan melawan (minigame gauge).
    /// - Retracting: akselerasi gulungan reel, tali kendor lembut terkena arus jika kosong atau tegang jika menarik ikan.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public class HarpoonProjectile : MonoBehaviour
    {
        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Kecepatan")]
        [Tooltip("Kecepatan proyektil saat meluncur ke arah target")]
        [SerializeField] private float projectileSpeed = 25f;

        [Tooltip("Kecepatan dasar penarikan harpoon kembali ke pemain")]
        [SerializeField] private float retractSpeed = 18f;

        [Tooltip("Durasi akselerasi awal gulungan reel saat mulai retract (detik)")]
        [SerializeField, Min(0.01f)] private float reelAccelDuration = 0.2f;

        [Header("Jarak")]
        [Tooltip("Jarak maksimal harpoon sebelum otomatis ditarik kembali")]
        [SerializeField] private float maxDistance = 12f;

        [Header("Tali / Rope (LineRenderer Pixel-Art)")]
        [Tooltip("Lebar tali di ujung pemain")]
        [SerializeField] private float ropeStartWidth = 0.08f;

        [Tooltip("Lebar tali di ujung ekor harpoon")]
        [SerializeField] private float ropeEndWidth = 0.055f;

        [Tooltip("Warna tali krem hangat yang jelas di laut dangkal maupun gelap")]
        [SerializeField] private Color ropeColor = new Color(0.95f, 0.87f, 0.68f, 1f);

        [Tooltip("Jumlah titik segmen kurva tali (24-32 ideal untuk liukan mulus)")]
        [SerializeField, Range(8, 48)] private int ropeSegments = 28;

        [Tooltip("Jarak mundur titik kait tali dari pusat sprite ke ekor harpoon")]
        [SerializeField, Min(0f)] private float ropeTailOffset = 0.65f;

        [Tooltip("Skala pengulangan (tile) tekstur tali tambang per satuan panjang")]
        [SerializeField, Min(0.2f)] private float ropeTextureTileScale = 2.8f;

        [Header("Animasi Liukan & Tegangan Tali")]
        [Tooltip("Amplitudo gelombang cambuk saat harpoon melesat (sedang-tegas)")]
        [SerializeField, Min(0f)] private float whipAmplitude = 0.55f;

        [Tooltip("Jumlah siklus gelombang sepanjang tali saat ditembak")]
        [SerializeField, Range(0.5f, 5f)] private float whipWaves = 2.4f;

        [Tooltip("Kecepatan rambat gelombang cambuk dari moncong menuju ekor harpoon")]
        [SerializeField, Min(1f)] private float whipSpeed = 24f;

        [Tooltip("Amplitudo sentakan 'twang' sesaat saat harpoon menancap")]
        [SerializeField, Min(0f)] private float twangAmplitude = 0.22f;

        [Tooltip("Durasi redaman efek sentakan 'twang' (detik)")]
        [SerializeField, Min(0.05f)] private float twangDuration = 0.24f;

        [Tooltip("Getaran halus saat tali menegang melawan ikan di minigame gauge")]
        [SerializeField, Min(0f)] private float struggleVibration = 0.038f;

        [Tooltip("Kelengkungan kendor lembut saat harpoon ditarik balik tanpa ikan")]
        [SerializeField, Min(0f)] private float emptyRetractSlack = 0.36f;

        [Header("Layer Tabrakan")]
        [Tooltip("Tag yang dianggap sebagai target yang bisa ditangkap (misal: 'Fish')")]
        [SerializeField] private string[] hitTags = { "Fish", "Enemy" };

        [Tooltip("Tag untuk dinding/tembok yang menghentikan harpoon")]
        [SerializeField] private string[] wallTags = { "Wall", "Ground", "Obstacle" };

        [Header("Efek Tabrakan & Gelembung")]
        [Tooltip("Prefab partikel cipratan gelembung saat mengenai ikan (opsional, jika kosong otomatis dibuat)")]
        [SerializeField] private GameObject hitBubblePrefab;

        [Tooltip("Aktifkan semburan gelembung kecil di moncong saat harpoon ditembak")]
        [SerializeField] private bool enableMuzzleBubbles = true;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private enum HarpoonState { Flying, Stuck, Retracting, Finished }
        private HarpoonState state = HarpoonState.Flying;

        private Rigidbody2D rb;
        private LineRenderer ropeLine;
        private Material ropeMaterial;
        private Texture2D ropeTexture;
        private Vector3[] ropePoints;

        private Transform ownerTransform;
        private Transform ropeOriginTransform;
        private Vector2 flyDirection;
        private Vector2 launchOrigin;
        private Action onFinishedCallback;

        // Object yang tertancap (jika mengenai ikan)
        private Transform stuckTarget;
        private Vector3 stuckLocalOffset;

        // Timer & animasi fase tali
        private float stuckTimer;
        private const float STUCK_DURATION = 0.3f;
        private float ropeAnimTime;
        private float twangTimer;
        private float retractElapsed;
        private float whipPhaseSeed;

        // Status minigame & ikan tertangkap
        private bool holdForMinigame;
        private bool isPullingCaughtFish;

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

            ropeAnimTime = 0f;
            twangTimer = 0f;
            retractElapsed = 0f;
            isPullingCaughtFish = false;
            holdForMinigame = false;
            // Acak tanda fase sedikit agar tiap tembakan terasa organik
            whipPhaseSeed = UnityEngine.Random.value < 0.5f ? 0f : Mathf.PI;

            // Setup Rigidbody2D
            rb = GetComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            // Setup tali pixel-art multi-segmen
            SetupRopeLine();
            UpdateRopeLine();

            if (enableMuzzleBubbles)
            {
                SpawnMuzzleBubbles(launchOrigin, flyDirection);
            }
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

            ropeAnimTime += BossLatchClickerUI.IsActive ? Time.unscaledDeltaTime : Time.deltaTime;
            if (twangTimer > 0f)
            {
                twangTimer = Mathf.Max(0f, twangTimer - (BossLatchClickerUI.IsActive ? Time.unscaledDeltaTime : Time.deltaTime));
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
        }

        private void LateUpdate()
        {
            if (state == HarpoonState.Finished || ownerTransform == null) return;
            UpdateRopeLine();
        }

        private void OnDestroy()
        {
            if (ropeMaterial != null)
            {
                Destroy(ropeMaterial);
                ropeMaterial = null;
            }

            if (ropeTexture != null)
            {
                Destroy(ropeTexture);
                ropeTexture = null;
            }
        }

        // ─────────────────────── STATE: FLYING ─────────────────────────
        private void UpdateFlying()
        {
            // Jalur kepala harpoon tetap 100% lurus akurat agar bidikan tidak meleset
            Vector3 movement = (Vector3)(flyDirection * projectileSpeed * Time.deltaTime);
            transform.position += movement;

            float distFromOrigin = Vector2.Distance(launchOrigin, transform.position);
            if (distFromOrigin >= maxDistance)
            {
                isPullingCaughtFish = false;
                StartRetract();
            }
        }

        // ─────────────────────── STATE: STUCK ──────────────────────────
        private void UpdateStuck()
        {
            if (stuckTarget != null)
            {
                transform.position = stuckTarget.TransformPoint(stuckLocalOffset);
            }

            if (holdForMinigame)
            {
                bool minigameActive = (FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive)
                                      || BossLatchClickerUI.IsActive;
                if (!minigameActive)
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

            retractElapsed += Time.deltaTime;
            float accelT = Mathf.Clamp01(retractElapsed / Mathf.Max(0.01f, reelAccelDuration));
            float easeOut = 1f - Mathf.Pow(1f - accelT, 3f);
            float reelMultiplier = Mathf.Lerp(0.45f, 1.18f, easeOut);

            Vector2 toOwner = (Vector2)ownerTransform.position - (Vector2)transform.position;
            float distToOwner = toOwner.magnitude;
            float step = retractSpeed * reelMultiplier * Time.deltaTime;

            if (distToOwner <= Mathf.Max(0.5f, step))
            {
                Finish();
                return;
            }

            Vector2 dirToOwner = toOwner / distToOwner;
            transform.position += (Vector3)(dirToOwner * step);

            // Tetap menghadap menjauhi pemain (+180) agar ekor tetap mengarah ke moncong
            float angle = Mathf.Atan2(dirToOwner.y, dirToOwner.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle + 180f);
        }

        // ─────────────────────── COLLISION ──────────────────────────────
        private void OnTriggerEnter2D(Collider2D other)
        {
            if (state != HarpoonState.Flying) return;

            if (other.transform == ownerTransform || other.transform.IsChildOf(ownerTransform))
                return;

            if (TryHitCustomTarget(other, transform.position))
                return;

            FishNPC fish = other.GetComponent<FishNPC>() ?? other.GetComponentInParent<FishNPC>();
            if (fish != null)
            {
                if (fish.IsCaught) return;
                isPullingCaughtFish = true;
                SpawnHitSplash(transform.position);
                fish.Catch(this);
                StickTo(other.transform);
                return;
            }

            if (HasTag(other, hitTags))
            {
                isPullingCaughtFish = true;
                SpawnHitSplash(transform.position);
                StickTo(other.transform);
                return;
            }

            if (other.isTrigger)
                return;

            isPullingCaughtFish = false;
            if (HasTag(other, wallTags))
            {
                StickTo(null);
                return;
            }

            StickTo(null);
        }

        private void OnCollisionEnter2D(Collision2D collision)
        {
            if (state != HarpoonState.Flying) return;

            if (collision.transform == ownerTransform || collision.transform.IsChildOf(ownerTransform))
                return;

            if (TryHitCustomTarget(collision.collider, collision.GetContact(0).point))
                return;

            FishNPC fish = collision.gameObject.GetComponent<FishNPC>() ?? collision.gameObject.GetComponentInParent<FishNPC>();
            if (fish != null)
            {
                isPullingCaughtFish = true;
                SpawnHitSplash(collision.GetContact(0).point);
                fish.Catch(this);
                StickTo(collision.transform);
                return;
            }

            if (HasTag(collision.collider, hitTags))
            {
                isPullingCaughtFish = true;
                SpawnHitSplash(collision.GetContact(0).point);
                StickTo(collision.transform);
                return;
            }

            isPullingCaughtFish = false;
            StickTo(null);
        }

        /// <summary>
        /// Target khusus (IHarpoonTarget, misalnya bagian tubuh boss) memutuskan menancap atau memantul.
        /// Return true jika collider ini sudah ditangani.
        /// </summary>
        private bool TryHitCustomTarget(Collider2D other, Vector2 hitPoint)
        {
            IHarpoonTarget target = other.GetComponentInParent<IHarpoonTarget>();
            if (target == null) return false;
            if (target is BossBodyPart body && body.AllowsPassThrough(hitPoint, flyDirection))
                return true;

            SpawnHitSplash(hitPoint);
            if (target.OnHarpoonHit(this, hitPoint))
            {
                isPullingCaughtFish = true;
                StickTo(other.transform);
            }
            else
            {
                // Memantul ("clink"): langsung ditarik kembali.
                isPullingCaughtFish = false;
                StartRetract();
            }
            return true;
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
        public void ResumeRetract(bool pullingCaughtFish = true)
        {
            holdForMinigame = false;
            isPullingCaughtFish = pullingCaughtFish;
            if (state == HarpoonState.Stuck)
            {
                StartRetract();
            }
        }

        private void StickTo(Transform target)
        {
            state = HarpoonState.Stuck;
            stuckTimer = 0f;
            twangTimer = twangDuration; // Picu sentakan "twang!" saat menancap

            if (target != null)
            {
                stuckTarget = target;
                stuckLocalOffset = target.InverseTransformPoint(transform.position);
            }
        }

        private void StartRetract()
        {
            state = HarpoonState.Retracting;
            retractElapsed = 0f;
            stuckTarget = null;
        }

        private void Finish()
        {
            if (state == HarpoonState.Finished) return;
            state = HarpoonState.Finished;

            onFinishedCallback?.Invoke();
            Destroy(gameObject);
        }

        // ─────────────────────── ROPE (MULTI-SEGMENT PIXEL-ART) ────────
        private void SetupRopeLine()
        {
            ropeLine = GetComponent<LineRenderer>();
            if (ropeLine == null)
            {
                ropeLine = gameObject.AddComponent<LineRenderer>();
            }

            int segCount = Mathf.Clamp(ropeSegments, 8, 48);
            ropePoints = new Vector3[segCount];

            ropeTexture = CreatePixelBraidedRopeTexture();
            ropeMaterial = CreateSafe2DMaterial();
            ropeMaterial.mainTexture = ropeTexture;

            SpriteRenderer harpoonSr = GetComponentInChildren<SpriteRenderer>();
            int targetSortingLayerId = harpoonSr != null ? harpoonSr.sortingLayerID : SortingLayer.NameToID("Entities");
            int targetSortingOrder = harpoonSr != null ? harpoonSr.sortingOrder - 1 : 4;

            ropeLine.positionCount = segCount;
            ropeLine.startWidth = ropeStartWidth;
            ropeLine.endWidth = ropeEndWidth;
            ropeLine.material = ropeMaterial;
            ropeLine.textureMode = LineTextureMode.Tile;
            ropeLine.textureScale = new Vector2(ropeTextureTileScale, 1f);
            ropeLine.startColor = ropeColor;
            ropeLine.endColor = ropeColor;
            ropeLine.numCornerVertices = 2;
            ropeLine.numCapVertices = 2;
            ropeLine.sortingLayerID = targetSortingLayerId;
            ropeLine.sortingOrder = targetSortingOrder;
            ropeLine.useWorldSpace = true;
            ropeLine.enabled = true;
        }

        private void UpdateRopeLine()
        {
            if (ropeLine == null || ownerTransform == null || ropePoints == null) return;

            Vector3 startPos = ropeOriginTransform != null ? ropeOriginTransform.position : ownerTransform.position;
            Vector3 endPos = GetHarpoonTailPosition();
            startPos.z = 0f;
            endPos.z = 0f;

            Vector3 delta = endPos - startPos;
            float dist = delta.magnitude;
            int count = ropePoints.Length;

            if (dist <= 0.001f)
            {
                for (int i = 0; i < count; i++) ropePoints[i] = startPos;
                ropeLine.SetPositions(ropePoints);
                return;
            }

            Vector3 dir = delta / dist;
            Vector3 perp = new Vector3(-dir.y, dir.x, 0f);
            float distScale = Mathf.Clamp01(dist / 0.85f);

            // Faktor spesifik per fase
            float flightProgress = Mathf.Clamp01(dist / Mathf.Max(0.1f, maxDistance));
            float flyingDecay = Mathf.Lerp(1f, 0.28f, flightProgress * flightProgress);
            float twangFactor = twangDuration > 0f ? (twangTimer / twangDuration) : 0f;
            float slackBlend = Mathf.Clamp01(retractElapsed / 0.14f);

            for (int i = 0; i < count; i++)
            {
                float u = i / (float)(count - 1);
                Vector3 pos = Vector3.Lerp(startPos, endPos, u);
                float envelope = Mathf.Sin(u * Mathf.PI);

                if (i > 0 && i < count - 1)
                {
                    Vector3 offset = Vector3.zero;

                    switch (state)
                    {
                        case HarpoonState.Flying:
                        {
                            // Gelombang cambuk merambat dari moncong (u=0) menuju ekor harpoon (u=1)
                            float primary = Mathf.Sin(u * whipWaves * Mathf.PI * 2f - ropeAnimTime * whipSpeed + whipPhaseSeed);
                            float harmonic = 0.24f * Mathf.Sin(u * (whipWaves * 1.85f) * Mathf.PI * 2f - ropeAnimTime * (whipSpeed * 1.38f));
                            float amp = whipAmplitude * flyingDecay * envelope * distScale;
                            offset += perp * ((primary + harmonic) * amp);
                            break;
                        }

                        case HarpoonState.Stuck:
                        {
                            // Sentakan "twang!" sesaat begitu menancap
                            if (twangFactor > 0.001f)
                            {
                                float twangWave = Mathf.Sin(twangTimer * 54f) * (twangFactor * twangFactor);
                                offset += perp * (twangWave * twangAmplitude * envelope * distScale);
                            }

                            // Getaran tegang halus saat ikan melawan di minigame gauge
                            if (holdForMinigame)
                            {
                                float buzz = Mathf.Sin(ropeAnimTime * 48f + u * 10f) * 0.7f
                                           + Mathf.Sin(ropeAnimTime * 73f - u * 16f) * 0.3f;
                                offset += perp * (buzz * struggleVibration * envelope * distScale);
                            }
                            break;
                        }

                        case HarpoonState.Retracting:
                        {
                            if (isPullingCaughtFish)
                            {
                                // Menarik ikan: tali tegang dengan getaran gulungan halus
                                float pullHum = Mathf.Sin(ropeAnimTime * 36f + u * 8f) * (struggleVibration * 0.65f);
                                offset += perp * (pullHum * envelope * distScale);
                            }
                            else
                            {
                                // Tarik balik kosong: melengkung kendor lembut terbawa arus air
                                float driftWave = Mathf.Sin(u * 1.65f * Mathf.PI * 2f + ropeAnimTime * 5.8f + whipPhaseSeed);
                                float slackAmt = emptyRetractSlack * envelope * distScale * slackBlend;
                                offset += perp * (driftWave * slackAmt * 0.55f);
                                offset += Vector3.down * (slackAmt * 0.68f);
                            }
                            break;
                        }
                    }

                    pos += offset;
                }

                ropePoints[i] = pos;
            }

            ropeLine.SetPositions(ropePoints);
        }

        private Vector3 GetHarpoonTailPosition()
        {
            return transform.position - transform.right * ropeTailOffset;
        }

        private static Material CreateSafe2DMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }
            return new Material(shader);
        }

        private int ResolveVfxSortingLayerId()
        {
            int fgId = SortingLayer.NameToID("ForegroundVFX");
            if (fgId != 0) return fgId;

            SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>();
            return sr != null ? sr.sortingLayerID : 0;
        }

        /// <summary>
        /// Membuat tekstur tali tambang pixel-art berpola kepang diagonal untuk di-tile sepanjang LineRenderer.
        /// </summary>
        private static Texture2D CreatePixelBraidedRopeTexture()
        {
            const int w = 16;
            const int h = 4;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Repeat
            };

            Color edgeDark = new Color(0.54f, 0.44f, 0.30f, 1f);
            Color ropeMid = new Color(0.86f, 0.77f, 0.58f, 1f);
            Color ropeHighlight = new Color(1f, 0.96f, 0.84f, 1f);
            Color ropeGroove = new Color(0.68f, 0.57f, 0.40f, 1f);

            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (y == 0 || y == h - 1)
                    {
                        // Tepi gelap tipis agar kontras di air terang maupun gelap
                        pixels[y * w + x] = ((x + y) % 4 == 0) ? ropeGroove : edgeDark;
                    }
                    else
                    {
                        int pattern = (x + y * 2) % 4;
                        if (pattern == 0) pixels[y * w + x] = ropeHighlight;
                        else if (pattern == 3) pixels[y * w + x] = ropeGroove;
                        else pixels[y * w + x] = ropeMid;
                    }
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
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

        // ─────────────────────── PARTICLE EFFECTS ──────────────────────
        private void SpawnMuzzleBubbles(Vector3 origin, Vector2 direction)
        {
            GameObject burstObj = new GameObject("HarpoonMuzzleBubbles");
            burstObj.transform.position = origin;
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            burstObj.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            ParticleSystem ps = burstObj.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // AddComponent langsung memutar; stop dulu agar duration boleh diubah
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.duration = 0.35f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.4f, 3.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startColor = new Color(0.86f, 0.97f, 1f, 0.85f);
            main.gravityModifier = -0.10f;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 9) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 26f;
            shape.radius = 0.06f;
            shape.rotation = new Vector3(0f, 90f, 0f);

            var renderer = burstObj.GetComponent<ParticleSystemRenderer>();
            renderer.sortingLayerID = ResolveVfxSortingLayerId();
            renderer.sortingOrder = 12;
            renderer.material = CreateSafe2DMaterial();

            ps.Play();
            Destroy(burstObj, 0.9f);
        }

        private void SpawnHitSplash(Vector3 position)
        {
            if (hitBubblePrefab != null)
            {
                Instantiate(hitBubblePrefab, position, Quaternion.identity);
                return;
            }

            GameObject splashObj = new GameObject("HitBubbleSplash");
            splashObj.transform.position = position;

            ParticleSystem ps = splashObj.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // AddComponent langsung memutar; stop dulu agar duration boleh diubah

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
            renderer.sortingLayerID = ResolveVfxSortingLayerId();
            renderer.sortingOrder = 12;
            renderer.material = CreateSafe2DMaterial();

            ps.Play();
            Destroy(splashObj, 1.2f);
        }
    }
}
