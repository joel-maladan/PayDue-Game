using UnityEngine;
using UnityEngine.SceneManagement;

namespace PayDue
{
    /// <summary>
    /// Mengosongkan semua status sesi (uang, hari, tas/peti, status boss) lalu memulai lagi dari Day 1.
    /// Dipakai tombol "Main Lagi" di scene Ending.
    /// </summary>
    public static class GameSessionReset
    {
        /// <summary>Index scene pertama game di Build Settings (awal Day 1).</summary>
        public const int FirstSceneBuildIndex = 0;

        public static void ResetAndStartDayOne()
        {
            MoneyManager.ResetSession();
            BossSession.Reset();

            // Singleton DontDestroyOnLoad: dihancurkan supaya dibuat ulang bersih di scene Day 1.
            if (DayManager.Instance != null) Object.Destroy(DayManager.Instance.gameObject);
            if (PlayerInventoryManager.Instance != null) Object.Destroy(PlayerInventoryManager.Instance.gameObject);

            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
            SceneManager.LoadScene(FirstSceneBuildIndex);
        }

        public static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
