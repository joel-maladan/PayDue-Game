using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Sistem utama untuk mekanik harpoon ala Dave the Diver.
    /// Menangani mode membidik (slow-motion + aiming line), menembak proyektil,
    /// dan mengembalikan waktu ke normal.
    ///
    /// Setup:
    /// 1. Pasang script ini ke GameObject Player.
    /// 2. Buat child GameObject kosong bernama "FirePoint" sebagai titik tembak.
    /// 3. Assign prefab harpoon ke field harpoonPrefab di Inspector.
    /// 4. LineRenderer untuk garis bidik otomatis dibuat jika belum ada.
    /// </summary>
    public class HarpoonSystem : MonoBehaviour
    {
        // ─────────────────────── INSPECTOR FIELDS ───────────────────────
        [Header("Referensi")]
        [Tooltip("Titik asal tembakan harpoon (child object di dekat tangan/senjata karakter)")]
        [SerializeField] private Transform firePoint;

        [Tooltip("Prefab proyektil harpoon. Harus punya script HarpoonProjectile.")]
        [SerializeField] private GameObject harpoonPrefab;

        [Header("Slow Motion")]
        [Tooltip("TimeScale saat mode membidik aktif (0.3 = 30% kecepatan normal)")]
        [SerializeField, Range(0.05f, 1f)] private float aimTimeScale = 0.3f;

        [Tooltip("Seberapa cepat transisi masuk/keluar slow motion")]
        [SerializeField] private float timeScaleLerpSpeed = 10f;

        [Tooltip("Batasi durasi slow-mo bidik + cooldown. Mati di Stage 1; dinyalakan BossBrainRunner di scene boss.")]
        [SerializeField] private bool limitSlowMo = false;
        [SerializeField] private float slowMoMaxDuration = 1.5f;
        [SerializeField] private float slowMoCooldown = 3f;

        [Tooltip("Warna garis bidik saat slow-mo habis/cooldown (bidik tetap bisa, waktu normal).")]
        [SerializeField] private Color aimLineNoSlowMoColor = new Color(0.75f, 0.85f, 0.9f, 0.55f);

        [Header("Garis Bidik (Aiming Line)")]
        [Tooltip("Panjang maksimal garis bidik yang terlihat")]
        [SerializeField] private float aimLineLength = 10f;

        [Tooltip("Lebar garis bidik")]
        [SerializeField] private float aimLineWidth = 0.04f;

        [Tooltip("Warna garis bidik")]
        [SerializeField] private Color aimLineColor = new Color(1f, 0.3f, 0.3f, 0.7f);

        [Header("Batasan Tembakan")]
        [Tooltip("Jeda antar tembakan (dalam detik, menggunakan unscaled time)")]
        [SerializeField] private float fireCooldown = 0.5f;

        [Tooltip("Jumlah maksimal harpoon yang aktif secara bersamaan di scene")]
        [SerializeField] private int maxActiveHarpoons = 1;

        // ─────────────────────── INTERNAL STATE ────────────────────────
        private LineRenderer aimLine;
        private Camera mainCamera;
        private bool isAiming;
        // Setelah gauge memancing selesai, klik kanan yang masih ditahan harus dilepas dulu sebelum bisa membidik lagi.
        private bool aimNeedsRelease;
        private float lastFireTime = -999f;
        private float targetTimeScale = 1f;
        private float smoothedTimeScale = 1f; // skala slow-mo sebelum hit-stop diterapkan
        private int activeHarpoonCount;
        private bool slowMoActive;
        private float slowMoElapsed;
        private float slowMoCooldownUntil = -999f;

        // Properti publik (dapat diakses untuk animasi/UI)
        public bool IsAiming => isAiming;
        public Vector2 AimDirection { get; private set; }
        public bool HasActiveHarpoon => activeHarpoonCount > 0;
        public HarpoonProjectile LastActiveProjectile { get; private set; }
        public Transform FirePoint => firePoint;
        public bool IsSlowMoActive => slowMoActive;
        /// <summary>Sisa cooldown slow-mo (detik nyata). 0 = siap dipakai.</summary>
        public float SlowMoCooldownRemaining => limitSlowMo ? Mathf.Max(0f, slowMoCooldownUntil - Time.unscaledTime) : 0f;

        /// <summary>Nyalakan batas slow-mo (dipakai scene boss). Stage 1 tidak memanggil ini.</summary>
        public void ConfigureSlowMoLimit(float maxDuration, float cooldown)
        {
            limitSlowMo = true;
            slowMoMaxDuration = Mathf.Max(0.1f, maxDuration);
            slowMoCooldown = Mathf.Max(0f, cooldown);
        }

        /// <summary>
        /// Dipanggil setiap kali harpoon ditembakkan (mengirimkan arah tembak ternormalisasi).
        /// </summary>
        public event Action<Vector2> OnHarpoonFired;

        // ─────────────────────── LIFECYCLE ──────────────────────────────
        private void Awake()
        {
            mainCamera = Camera.main;
            SetupAimLine();
            SetupFirePoint();
        }

        private void Update()
        {
            bool gaugeActive = (FishingGaugeUI.Instance != null && FishingGaugeUI.Instance.IsActive)
                               || BossLatchClickerUI.IsActive;
            if (DialogBox.IsAnyOpen || gaugeActive)
            {
                // Harpoon dikunci selama dialog, clicker tancapan, dan gauge memancing.
                // Keluar karena gauge/clicker tidak dihitung sebagai pemakaian slow-mo (tanpa cooldown).
                if (isAiming) ExitAimMode(countCooldown: !gaugeActive);
                if (gaugeActive) aimNeedsRelease = true;
            }
            else
            {
                if (aimNeedsRelease && (Mouse.current == null || !Mouse.current.rightButton.isPressed)) aimNeedsRelease = false;
                if (!aimNeedsRelease) HandleAimInput();
                HandleFireInput();
            }
            UpdateSlowMoLimit();
            UpdateTimeScale();
        }

        private void LateUpdate()
        {
            if (isAiming)
            {
                UpdateAimDirection();
                DrawAimLine();
            }
        }

        private void OnDisable()
        {
            // Pastikan waktu kembali normal jika script dinonaktifkan
            RestoreTimeScale();
            HideAimLine();
        }

        private void OnDestroy()
        {
            RestoreTimeScale();
        }

        // ─────────────────────── INPUT HANDLING ────────────────────────
        /// <summary>
        /// Mengelola input klik kanan untuk mode membidik.
        /// </summary>
        private void HandleAimInput()
        {
            if (Mouse.current == null) return;

            // Klik kanan ditekan → masuk mode bidik
            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                EnterAimMode();
            }

            // Klik kanan dilepas → keluar mode bidik
            if (Mouse.current.rightButton.wasReleasedThisFrame)
            {
                ExitAimMode();
            }
        }

        /// <summary>
        /// Mengelola input klik kiri untuk menembak (hanya saat sedang membidik).
        /// </summary>
        private void HandleFireInput()
        {
            if (!isAiming) return;
            if (Mouse.current == null) return;

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                TryFire();
            }
        }

        // ─────────────────────── AIM MODE ──────────────────────────────
        private void EnterAimMode()
        {
            isAiming = true;
            // Selama cooldown bidik tetap bisa, hanya tanpa slow-mo.
            if (!limitSlowMo || Time.unscaledTime >= slowMoCooldownUntil)
            {
                slowMoActive = true;
                slowMoElapsed = 0f;
                targetTimeScale = aimTimeScale;
            }
            ShowAimLine();
        }

        private void ExitAimMode(bool countCooldown = true)
        {
            isAiming = false;
            EndSlowMo(countCooldown);
            HideAimLine();
        }

        private void EndSlowMo(bool countCooldown = true)
        {
            if (slowMoActive && limitSlowMo && countCooldown)
            {
                slowMoCooldownUntil = Time.unscaledTime + slowMoCooldown;
            }
            slowMoActive = false;
            targetTimeScale = 1f;
        }

        private void UpdateSlowMoLimit()
        {
            if (!slowMoActive || !limitSlowMo) return;
            slowMoElapsed += Time.unscaledDeltaTime;
            if (slowMoElapsed >= slowMoMaxDuration) EndSlowMo();
        }

        /// <summary>
        /// Menghitung arah bidik dari firePoint ke posisi kursor mouse di world space.
        /// </summary>
        private void UpdateAimDirection()
        {
            if (mainCamera == null) return;

            Vector2 mouseWorldPos = mainCamera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            // Gunakan pivot induk (jika FirePoint adalah child dari HarpoonPivot) agar arah bidik stabil dekat tubuh karakter
            Vector2 origin = (firePoint != null && firePoint.parent != null && firePoint.parent != transform)
                ? (Vector2)firePoint.parent.position
                : (firePoint != null ? (Vector2)firePoint.position : (Vector2)transform.position);
            Vector2 delta = mouseWorldPos - origin;
            if (delta.sqrMagnitude > 0.0001f)
            {
                AimDirection = delta.normalized;
            }

            // Rotasi firePoint mengikuti arah bidik
            if (firePoint != null && AimDirection.sqrMagnitude > 0.001f)
            {
                float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
                firePoint.rotation = Quaternion.Euler(0f, 0f, angle);
            }
        }

        // ─────────────────────── FIRING ────────────────────────────────
        private void TryFire()
        {
            // Cek cooldown (menggunakan unscaled time agar tidak terpengaruh slow-motion)
            if (Time.unscaledTime - lastFireTime < fireCooldown) return;

            // Cek batas harpoon aktif
            if (activeHarpoonCount >= maxActiveHarpoons) return;

            // Cek prefab
            if (harpoonPrefab == null)
            {
                Debug.LogWarning("[HarpoonSystem] harpoonPrefab belum di-assign di Inspector!", this);
                return;
            }

            Fire();
        }

        private void Fire()
        {
            lastFireTime = Time.unscaledTime;

            Vector2 origin = firePoint != null ? (Vector2)firePoint.position : (Vector2)transform.position;
            float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;

            // Instansiasi proyektil harpoon
            GameObject harpoonObj = Instantiate(harpoonPrefab, origin, Quaternion.Euler(0, 0, angle));
            HarpoonProjectile projectile = harpoonObj.GetComponent<HarpoonProjectile>();

            if (projectile != null)
            {
                LastActiveProjectile = projectile;
                projectile.Launch(AimDirection, transform, () => OnHarpoonFinished(projectile), firePoint);
                activeHarpoonCount++;
                OnHarpoonFired?.Invoke(AimDirection);
            }
            else
            {
                Debug.LogError("[HarpoonSystem] Prefab harpoon tidak memiliki komponen HarpoonProjectile!", harpoonPrefab);
                Destroy(harpoonObj);
            }

            // Langsung keluar mode bidik setelah menembak
            ExitAimMode();
        }

        /// <summary>
        /// Callback saat harpoon selesai (kembali ke pemain atau dihancurkan).
        /// </summary>
        private void OnHarpoonFinished(HarpoonProjectile finishedProjectile)
        {
            activeHarpoonCount = Mathf.Max(0, activeHarpoonCount - 1);
            if (LastActiveProjectile == finishedProjectile)
            {
                LastActiveProjectile = null;
            }
        }

        // ─────────────────────── TIME SCALE ────────────────────────────
        private void UpdateTimeScale()
        {
            if (Mathf.Abs(smoothedTimeScale - targetTimeScale) > 0.01f)
            {
                // Lerp menggunakan unscaledDeltaTime agar smooth meski time scale berubah
                smoothedTimeScale = Mathf.Lerp(smoothedTimeScale, targetTimeScale, timeScaleLerpSpeed * Time.unscaledDeltaTime);
            }
            else
            {
                smoothedTimeScale = targetTimeScale;
            }

            // Hit-stop membekukan game sesaat; fixed timestep tetap mengikuti skala slow-mo (tidak boleh 0).
            Time.timeScale = HitStop.IsActive ? 0f : smoothedTimeScale;
            Time.fixedDeltaTime = 0.02f * smoothedTimeScale;
        }

        private void RestoreTimeScale()
        {
            targetTimeScale = 1f;
            smoothedTimeScale = 1f;
            slowMoActive = false;
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
        }

        // ─────────────────────── AIM LINE (LineRenderer) ───────────────
        private void SetupAimLine()
        {
            aimLine = GetComponent<LineRenderer>();
            if (aimLine == null)
            {
                aimLine = gameObject.AddComponent<LineRenderer>();
            }

            aimLine.positionCount = 2;
            aimLine.startWidth = aimLineWidth;
            aimLine.endWidth = aimLineWidth * 0.5f;
            aimLine.material = new Material(Shader.Find("Sprites/Default"));
            aimLine.startColor = aimLineColor;
            aimLine.endColor = new Color(aimLineColor.r, aimLineColor.g, aimLineColor.b, 0.1f);
            aimLine.sortingOrder = 100;
            aimLine.useWorldSpace = true;
            aimLine.enabled = false;
        }

        private void SetupFirePoint()
        {
            if (firePoint != null) return;

            Transform found = transform.Find("FirePoint");
            if (found != null)
            {
                firePoint = found;
            }
            else
            {
                GameObject fp = new GameObject("FirePoint");
                fp.transform.SetParent(transform);
                fp.transform.localPosition = new Vector3(0.5f, 0f, 0f);
                firePoint = fp.transform;
            }
        }

        private void ShowAimLine()
        {
            if (aimLine != null)
                aimLine.enabled = true;
        }

        private void HideAimLine()
        {
            if (aimLine != null)
                aimLine.enabled = false;
        }

        private void DrawAimLine()
        {
            if (aimLine == null || !aimLine.enabled) return;

            Vector2 origin = firePoint != null ? (Vector2)firePoint.position : (Vector2)transform.position;
            Vector2 endPoint = origin + AimDirection * aimLineLength;

            // RaycastAll agar garis bidik menembus trigger non-ikan (MapCameraBounds, OxygenVent, SeaHazard, dll.)
            RaycastHit2D[] hits = Physics2D.RaycastAll(origin, AimDirection, aimLineLength);
            float closestDist = aimLineLength;

            for (int i = 0; i < hits.Length; i++)
            {
                Collider2D col = hits[i].collider;
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;

                if (col.isTrigger)
                {
                    FishNPC fish = col.GetComponent<FishNPC>() ?? col.GetComponentInParent<FishNPC>();
                    if (fish == null) continue;
                }

                if (hits[i].distance < closestDist)
                {
                    closestDist = hits[i].distance;
                    endPoint = hits[i].point;
                }
            }

            Color lineColor = slowMoActive || !limitSlowMo ? aimLineColor : aimLineNoSlowMoColor;
            aimLine.startColor = lineColor;
            aimLine.endColor = new Color(lineColor.r, lineColor.g, lineColor.b, 0.1f);
            aimLine.SetPosition(0, origin);
            aimLine.SetPosition(1, endPoint);
        }

        // ─────────────────────── GIZMOS (Editor) ───────────────────────
        private void OnDrawGizmosSelected()
        {
            if (firePoint != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(firePoint.position, 0.1f);
                Gizmos.DrawRay(firePoint.position, firePoint.right * 2f);
            }
        }
    }
}
