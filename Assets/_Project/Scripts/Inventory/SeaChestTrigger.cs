using UnityEngine;
using UnityEngine.InputSystem;

namespace PayDue
{
    /// <summary>
    /// Trigger interaksi Chest di scene laut.
    /// Saat Acep berada di dekat chest dan menekan tombol interaksi, membuka BagChestUI.
    /// </summary>
    [RequireComponent(typeof(Collider2D))]
    public class SeaChestTrigger : MonoBehaviour
    {
        [Header("Referensi UI")]
        [SerializeField] private BagChestUI bagChestUI;

        [Tooltip("Objek UI prompt saat Acep dekat chest (misal: 'Tekan [E] Buka Chest')")]
        [SerializeField] private GameObject interactionPrompt;

        [Header("Pengaturan Interaksi")]
        [SerializeField] private Key interactKey = Key.E;
        [SerializeField] private string playerTag = "Player";

        private bool isPlayerInside;
        private PixelDynamicLight2D glow;

        private void Awake()
        {
            glow = GetComponentInChildren<PixelDynamicLight2D>();
            Collider2D col = GetComponent<Collider2D>();
            if (col != null)
            {
                col.isTrigger = true;
            }

            if (interactionPrompt != null)
            {
                interactionPrompt.SetActive(false);
            }
        }

        private void Update()
        {
            if (!isPlayerInside || bagChestUI == null) return;
            if (bagChestUI.IsOpen) return;

            if (Keyboard.current != null && Keyboard.current[interactKey].wasPressedThisFrame)
            {
                bagChestUI.Open();
                if (interactionPrompt != null)
                {
                    interactionPrompt.SetActive(false);
                }
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = true;
            if (glow) glow.SetInReach(true);
            if (interactionPrompt != null && (bagChestUI == null || !bagChestUI.IsOpen))
            {
                interactionPrompt.SetActive(true);
            }
        }

        private void OnTriggerExit2D(Collider2D other)
        {
            if (!IsPlayer(other)) return;

            isPlayerInside = false;
            if (glow) glow.SetInReach(false);
            if (interactionPrompt != null)
            {
                interactionPrompt.SetActive(false);
            }

            if (bagChestUI != null && bagChestUI.IsOpen)
            {
                bagChestUI.Close();
            }
        }

        private bool IsPlayer(Collider2D other)
        {
            return other.CompareTag(playerTag) || other.GetComponent<PlayerMovement>() != null;
        }
    }
}
