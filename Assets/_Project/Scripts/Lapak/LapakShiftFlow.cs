using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Mengatur transisi otomatis dari scene Lapak kembali ke OutsideShop
    /// setelah semua pelanggan hari ini selesai (OnShiftFinished).
    /// </summary>
    public class LapakShiftFlow : MonoBehaviour
    {
        [Header("Konfigurasi Transisi")]
        [SerializeField] private string outsideShopSceneName = "OutsideShop";
        [Tooltip("Jeda (detik) setelah pelanggan terakhir pergi sebelum kembali ke OutsideShop")]
        [SerializeField, Min(0f)] private float returnDelay = 1.5f;

        private bool isReturning;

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
            if (isReturning) return;
            isReturning = true;
            StartCoroutine(ReturnToOutsideShopRoutine());
        }

        private IEnumerator ReturnToOutsideShopRoutine()
        {
            if (returnDelay > 0f)
            {
                yield return new WaitForSeconds(returnDelay);
            }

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
