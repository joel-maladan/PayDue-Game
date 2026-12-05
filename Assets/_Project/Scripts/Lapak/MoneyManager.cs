using System;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Singleton penyimpan uang pemain dan pengelola bar progres target sewa di scene Lapak.
    /// Memperbarui UI bar sewa setiap kali ada uang masuk.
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

        [Header("UI Bar Progres Sewa")]
        [Tooltip("RectTransform fill bar (anchor horizontal 0..1)")]
        [SerializeField] private RectTransform rentProgressFill;
        [Tooltip("Teks penampil uang dan target sewa (opsional)")]
        [SerializeField] private Text moneyText;

        public event Action<int, int> OnMoneyChanged;

        public int CurrentMoney => currentMoney;
        public int RentTarget => rentTarget;
        public float RentProgress => rentTarget > 0 ? Mathf.Clamp01((float)currentMoney / rentTarget) : 1f;

        private void Awake()
        {
            if (Instance == null)
            {
                Instance = this;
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
        /// Menambahkan uang masuk dan langsung memperbarui bar progres sewa.
        /// </summary>
        public void AddMoney(int amount)
        {
            if (amount <= 0) return;

            currentMoney += amount;
            if (persistAcrossScenes)
            {
                persistedMoney = currentMoney;
                hasPersistedMoney = true;
            }
            UpdateRentUI();
            OnMoneyChanged?.Invoke(currentMoney, rentTarget);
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
                moneyText.text = $"Sewa: Rp{currentMoney} / Rp{rentTarget}";
            }
        }
    }
}
