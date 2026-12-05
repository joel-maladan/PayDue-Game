using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Komponen UI untuk menampilkan satu jenis ikan (ikon dan jumlah) di akuarium Lapak.
    /// </summary>
    public class AquariumFishItemUI : MonoBehaviour
    {
        [Header("Komponen Visual")]
        [SerializeField] private Image iconImage;
        [SerializeField] private Text countText;
        [SerializeField] private Text nameText;

        /// <summary>
        /// Mengatur referensi komponen UI saat item dibuat secara dinamis.
        /// </summary>
        public void InitializeComponents(Image icon, Text count, Text label = null)
        {
            iconImage = icon;
            countText = count;
            nameText = label;
        }

        /// <summary>
        /// Mengisi ikon ikan (atau placeholder jika sprite belum ada) serta jumlahnya.
        /// </summary>
        public void Setup(string fishType, int count, FishData fishData, Sprite placeholderSprite)
        {
            if (iconImage != null)
            {
                Sprite spriteToUse = (fishData != null && fishData.icon != null)
                    ? fishData.icon
                    : placeholderSprite;

                iconImage.sprite = spriteToUse;
                iconImage.enabled = spriteToUse != null;
            }

            if (countText != null)
            {
                countText.text = $"x{count}";
            }

            if (nameText != null)
            {
                nameText.text = (fishData != null && !string.IsNullOrWhiteSpace(fishData.fishName))
                    ? fishData.fishName
                    : fishType;
            }
        }
    }
}
