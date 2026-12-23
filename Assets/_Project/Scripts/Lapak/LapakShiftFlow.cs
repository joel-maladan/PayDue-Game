using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Mengelola penutupan shift di scene Lapak saat semua ikan habis terjual (OnShiftFinished):
    /// menampilkan Recap Penjualan (LapakRecapPanel) dengan tombol LANJUTKAN.
    /// </summary>
    public class LapakShiftFlow : MonoBehaviour
    {
        [Header("Konfigurasi Transisi")]
        [SerializeField] private string outsideShopSceneName = "OutsideShop";
        [Tooltip("Jeda singkat (detik) setelah pelanggan terakhir keluar sebelum panel ringkasan muncul")]
        [SerializeField, Min(0f)] private float summaryShowDelay = 0.55f;

        private bool isSummaryShown;
        private bool isLoadingNextScene;

        private void Start()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnShiftFinished += HandleShiftFinished;
            }
        }

        private void OnDestroy()
        {
            if (CustomerManager.Instance != null)
            {
                CustomerManager.Instance.OnShiftFinished -= HandleShiftFinished;
            }
        }

        private void HandleShiftFinished()
        {
            if (isSummaryShown) return;
            isSummaryShown = true;
            DayManager.Instance?.MarkSoldToday();
            StartCoroutine(ShowSummaryAfterDelayRoutine());
        }

        private IEnumerator ShowSummaryAfterDelayRoutine()
        {
            if (summaryShowDelay > 0f)
            {
                yield return new WaitForSeconds(summaryShowDelay);
            }

            ShowEndOfShiftSummaryPanel();
        }

        private void ShowEndOfShiftSummaryPanel()
        {
            Canvas canvas = FindRootOverlayCanvas();
            if (canvas == null)
            {
                ProceedToOutsideShop();
                return;
            }

            ShiftStats stats = CustomerManager.Instance != null ? CustomerManager.Instance.Stats : new ShiftStats();
            LapakRecapPanel.Data data = new LapakRecapPanel.Data
            {
                stats = stats,
                currentDay = DayManager.Instance != null ? DayManager.Instance.CurrentDay : 1,
                maxDays = DayManager.Instance != null ? DayManager.Instance.MaxDays : 3,
                finalMoney = MoneyManager.Instance != null ? MoneyManager.Instance.CurrentMoney : stats.startMoney + stats.NetDayEarnings,
                rentTarget = MoneyManager.Instance != null ? MoneyManager.Instance.RentTarget : 500
            };

            // Bubble pesanan tidak perlu terlihat di balik recap
            Transform bubbles = canvas.transform.Find("OrderBubbleLayer");
            if (bubbles != null) bubbles.gameObject.SetActive(false);

            LapakRecapPanel.Show(canvas, data, ProceedToOutsideShop);
        }

        private static Canvas FindRootOverlayCanvas()
        {
            Canvas[] canvases = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            Canvas fallback = null;
            for (int i = 0; i < canvases.Length; i++)
            {
                if (!canvases[i].isRootCanvas) continue;
                if (canvases[i].renderMode == RenderMode.ScreenSpaceOverlay) return canvases[i];
                if (fallback == null) fallback = canvases[i];
            }
            return fallback;
        }

        public void ProceedToOutsideShop()
        {
            if (isLoadingNextScene) return;
            isLoadingNextScene = true;

            if (DayManager.Instance != null && DayManager.Instance.CurrentDay < DayManager.Instance.MaxDays)
            {
                DayManager.Instance.StartNextDay();
            }

            if (!string.IsNullOrWhiteSpace(outsideShopSceneName))
            {
                SceneManager.LoadScene(outsideShopSceneName);
            }
        }

    }
}
