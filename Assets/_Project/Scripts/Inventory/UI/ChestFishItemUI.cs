using System;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Komponen UI untuk satu baris/tombol ikan di dalam panel Bag atau Chest.
    /// </summary>
    public class ChestFishItemUI : MonoBehaviour
    {
        [Header("Komponen Visual")]
        [SerializeField] private Button button;
        [SerializeField] private Image iconImage;
        [SerializeField] private Text nameText;
        [SerializeField] private Text countText;

        private string fishId;
        private Action<string> onClickCallback;

        private void Awake()
        {
            if (button == null)
            {
                button = GetComponent<Button>();
            }

            if (button != null)
            {
                button.onClick.AddListener(HandleClick);
            }
        }

        private void OnDestroy()
        {
            if (button != null)
            {
                button.onClick.RemoveListener(HandleClick);
            }
        }

        /// <summary>
        /// Mengisi tampilan item ikan dan callback saat tombol diklik.
        /// </summary>
        public void Setup(string idIkan, int jumlah, FishData fishData, Action<string> onClick)
        {
            fishId = idIkan;
            onClickCallback = onClick;

            string displayName = (fishData != null && !string.IsNullOrWhiteSpace(fishData.fishName))
                ? fishData.fishName
                : idIkan;

            if (nameText != null)
            {
                nameText.text = displayName;
            }

            if (countText != null)
            {
                countText.text = $"x{jumlah}";
            }

            if (iconImage != null)
            {
                if (fishData != null && fishData.icon != null)
                {
                    iconImage.sprite = fishData.icon;
                    iconImage.enabled = true;
                }
                else
                {
                    iconImage.sprite = null;
                    iconImage.enabled = false;
                }
            }
        }

        private void HandleClick()
        {
            if (!string.IsNullOrEmpty(fishId))
            {
                onClickCallback?.Invoke(fishId);
            }
        }
    }
}
