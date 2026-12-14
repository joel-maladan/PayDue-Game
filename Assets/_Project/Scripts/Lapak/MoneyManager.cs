using System;
using System.Collections;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Singleton penyimpan uang pemain dan pengelola bar progres target sewa di scene Lapak.
    /// Mendukung penambahan uang, pengurangan denda (minimal Rp0), serta animasi pulse HUD.
    /// </summary>
    public class MoneyManager : MonoBehaviour
    {
        public static MoneyManager Instance { get; private set; }

        [Header("Pengaturan Uang & Target Sewa")]
        [SerializeField, Min(0)] private int currentMoney = 0;
        [Tooltip("Target uang sewa yang harus dicapai")]
        [SerializeField, Min(1)] private int rentTarget = 500;
        [Tooltip("Pertahankan jumlah uang saat berpindah antar scene/hari")]
        [SerializeField] private bool persistAcrossScenes = true;

        private static bool hasPersistedMoney;
        private static int persistedMoney;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            hasPersistedMoney = false;
            persistedMoney = 0;
        }

        // ─────────── Akses uang sesi dari scene tanpa MoneyManager (boss, ending) ───────────
        /// <summary>Uang pemain saat ini, walau scene aktif tidak punya MoneyManager.</summary>
        public static int SessionMoney => Instance != null ? Instance.currentMoney : persistedMoney;

        /// <summary>True jika uang sudah pernah tercatat di sesi ini (pemain sudah lewat Lapak).</summary>
        public static bool HasSessionMoney => Instance != null || hasPersistedMoney;

        /// <summary>Tambah uang sesi (misal hasil ikan langka boss) dari scene mana pun.</summary>
        public static void AddSessionMoney(int amount)
        {
            if (amount <= 0) return;
            if (Instance != null)
            {
                Instance.AddMoney(amount);
                return;
            }
            persistedMoney += amount;
            hasPersistedMoney = true;
        }

        /// <summary>Set uang sesi langsung (dipakai debug uang awal saat scene boss dites sendiri).</summary>
        public static void SetSessionMoney(int amount)
        {
            persistedMoney = Mathf.Max(0, amount);
            hasPersistedMoney = true;
            if (Instance != null)
            {
                Instance.currentMoney = persistedMoney;
                Instance.UpdateRentUI();
            }
        }

        /// <summary>Hapus uang sesi (Main Lagi dari Day 1).</summary>
        public static void ResetSession()
        {
            hasPersistedMoney = false;
            persistedMoney = 0;
        }

        [Header("UI Bar Progres Sewa")]
        [Tooltip("RectTransform fill bar (anchor horizontal 0..1)")]
        [SerializeField] private RectTransform rentProgressFill;
        [Tooltip("Teks penampil uang dan target sewa (opsional)")]
        [SerializeField] private UnityEngine.UI.Text moneyText;

        private Coroutine pulseCoroutine;
        private RectTransform pulseTarget;

        public event Action<int, int> OnMoneyChanged;
        public event Action<int> OnMoneyDelta;

        public int CurrentMoney => currentMoney;
        public int RentTarget => rentTarget;
        public float RentProgress => rentTarget > 0 ? Mathf.Clamp01((float)currentMoney / rentTarget) : 1f;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
                if (persistAcrossScenes && hasPersistedMoney)
                {
                    currentMoney = persistedMoney;
                }
            }
            else if (Instance != this)
            {
                Destroy(gameObject);
            }
        }

        private void Start()
        {
            if (persistAcrossScenes)
            {
                if (hasPersistedMoney)
                {
                    currentMoney = persistedMoney;
                }
                else
                {
                    persistedMoney = currentMoney;
                    hasPersistedMoney = true;
                }
            }

            UpdateRentUI();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Mengikat referensi UI bar sewa dari HUD baru secara dinamis.
        /// </summary>
        public void BindRentHUD(RectTransform fillRect, UnityEngine.UI.Text labelText, RectTransform pulseContainer = null)
        {
            rentProgressFill = fillRect;
            moneyText = labelText;
            pulseTarget = pulseContainer;
            UpdateRentUI();
        }

        /// <summary>
        /// Menambahkan uang masuk dan langsung memperbarui bar progres sewa.
        /// </summary>
        public void AddMoney(int amount)
        {
            if (amount <= 0) return;

            currentMoney += amount;
            SyncPersistedMoney();
            UpdateRentUI();
            TriggerPulse(true);
            OnMoneyDelta?.Invoke(amount);
            OnMoneyChanged?.Invoke(currentMoney, rentTarget);
        }

        /// <summary>
        /// Memotong uang (misalnya denda pelanggan kabur), tidak akan pernah turun di bawah Rp0.
        /// Mengembalikan nominal aktual yang terpotong.
        /// </summary>
        public int DeductMoney(int amount)
        {
            if (amount <= 0) return 0;

            int actualDeduction = Mathf.Min(currentMoney, amount);
            currentMoney = Mathf.Max(0, currentMoney - amount);
            SyncPersistedMoney();
            UpdateRentUI();
            TriggerPulse(false);
            OnMoneyDelta?.Invoke(-actualDeduction);
            OnMoneyChanged?.Invoke(currentMoney, rentTarget);
            return actualDeduction;
        }

        private void SyncPersistedMoney()
        {
            if (!persistAcrossScenes) return;
            persistedMoney = currentMoney;
            hasPersistedMoney = true;
        }

        private void UpdateRentUI()
        {
            if (rentProgressFill != null)
            {
                Vector2 anchorMax = rentProgressFill.anchorMax;
                anchorMax.x = RentProgress;
                rentProgressFill.anchorMax = anchorMax;
            }

            if (moneyText != null)
            {
                moneyText.text = $"Sewa: Rp{currentMoney:N0} / Rp{rentTarget:N0}";
            }
        }

        private void TriggerPulse(bool positive)
        {
            RectTransform target = pulseTarget != null
                ? pulseTarget
                : (moneyText != null ? moneyText.rectTransform : rentProgressFill);

            if (target == null || !gameObject.activeInHierarchy) return;

            if (pulseCoroutine != null)
            {
                StopCoroutine(pulseCoroutine);
            }
            pulseCoroutine = StartCoroutine(PulseRoutine(target, positive));
        }

        private IEnumerator PulseRoutine(RectTransform target, bool positive)
        {
            float duration = 0.24f;
            float elapsed = 0f;
            float peakScale = positive ? 1.12f : 0.94f;
            float tiltAngle = positive ? 2.5f : -3.5f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                float wave = Mathf.Sin(t * Mathf.PI);
                float scale = Mathf.Lerp(1f, peakScale, wave);
                target.localScale = new Vector3(scale, scale, 1f);
                target.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(0f, tiltAngle, wave));
                yield return null;
            }

            target.localScale = Vector3.one;
            target.localRotation = Quaternion.identity;
            pulseCoroutine = null;
        }
    }
}
