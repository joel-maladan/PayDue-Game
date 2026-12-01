using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PayDue
{
    /// <summary>
    /// Zona interaksi di dermaga (pinggir laut).
    /// Menampilkan prompt interaksi "Tekan [Spasi]" saat player masuk area,
    /// dan memuat scene laut saat tombol Spasi ditekan.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class DockTrigger : MonoBehaviour
    {
        [Header("Konfigurasi Scene")]
        [Tooltip("Nama scene laut yang akan dibuka saat player menekan Spasi")]
        [SerializeField] private string seaSceneName = "Awal";

        [Header("UI Prompt")]
        [Tooltip("Objek teks TextMeshPro (misalnya prompt di atas kepala player).")]
        [SerializeField] private GameObject interactionPrompt;

        [Header("Filter Tag")]
        [Tooltip("Tag dari objek player untuk validasi trigger")]
        [SerializeField] private string playerTag = "Player";

        private bool isPlayerInside = false;

        private void Awake()
        {
            // Pastikan collider diset sebagai Trigger
            Collider2D col = GetComponent<Collider2D>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            // Sembunyikan teks prompt saat awal permainan
            if (interactionPrompt != null)
            {
                interactionPrompt.SetActive(false);
            }
        }

        private void Update()
        {
            if (isPlayerInside && WasInteractPressed())
            {
                LoadSeaScene();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                isPlayerInside = true;

                if (interactionPrompt != null)
                {
                    interactionPrompt.SetActive(true);
                }
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (IsPlayer(other))
            {
                isPlayerInside = false;

                if (interactionPrompt != null)
                {
                    interactionPrompt.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Memeriksa apakah collider yang bersentuhan adalah player.
        /// </summary>
        private bool IsPlayer(Collider2D other)
        {
            return other.CompareTag(playerTag) || other.GetComponent<PlayerHubMovement>() != null;
        }

        /// <summary>
        /// Mendeteksi apakah tombol Spasi baru saja ditekan pada frame ini.
        /// Mendukung New Input System maupun Legacy Input Manager.
        /// </summary>
        private bool WasInteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                return true;
            }
#elif ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space))
            {
                return true;
            }
#endif
            return false;
        }

        /// <summary>
        /// Berpindah ke scene laut menggunakan SceneManager.
        /// </summary>
        public void LoadSeaScene()
        {
            if (string.IsNullOrEmpty(seaSceneName))
            {
                Debug.LogError("[DockTrigger] Nama scene laut belum diisi di Inspector!");
                return;
            }

            Debug.Log($"[DockTrigger] Menuju scene laut: {seaSceneName}...");
            SceneManager.LoadScene(seaSceneName);
        }

        /// <summary>
        /// Visualisasi area trigger dermaga di Scene View.
        /// </summary>
        private void OnDrawGizmos()
        {
            Collider2D col = GetComponent<Collider2D>();
            if (col != null)
            {
                Gizmos.color = new Color(0f, 0.7f, 1f, 0.35f);
                Gizmos.DrawCube(col.bounds.center, col.bounds.size);
                Gizmos.color = new Color(0f, 0.7f, 1f, 0.9f);
                Gizmos.DrawWireCube(col.bounds.center, col.bounds.size);
            }
        }
    }
}
