using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Menangani tampilan visual untuk 1 kotak slot di Inventory Bar.
    /// Mirip slot hotbar Minecraft: menampilkan icon item dan border seleksi saat aktif.
    /// </summary>
    public class InventorySlotUI : MonoBehaviour
    {
        [Header("Komponen Visual")]
        [Tooltip("Gambar icon ikan di dalam slot")]
        [SerializeField] private Image iconImage;

        [Tooltip("Border putih penanda slot yang sedang dipilih (seperti highlight hotbar Minecraft)")]
        [SerializeField] private GameObject selectionBorder;

        [Tooltip("Latar belakang kotak slot")]
        [SerializeField] private Image slotBackground;

        [Header("Badge Rank Ikan (Opsional)")]
        [Tooltip("Teks untuk menampilkan Rank: A / B / C")]
        [SerializeField] private Text rankText;

        [Tooltip("Garis/Border warna sesuai rank")]
        [SerializeField] private Image rankBorder;

        /// <summary>
        /// Update visual slot berdasarkan data ikan dan status seleksi slot.
        /// </summary>
        public void UpdateSlotVisual(FishData fish, bool isSelected)
        {
            // Update status seleksi
            if (selectionBorder != null)
            {
                selectionBorder.SetActive(isSelected);
            }

            // Jika slot kosong
            if (fish == null)
            {
                if (iconImage != null)
                {
                    iconImage.sprite = null;
                    iconImage.enabled = false;
                }

                if (rankText != null) rankText.text = "";
                if (rankBorder != null) rankBorder.enabled = false;
                return;
            }

            // Jika slot terisi ikan
            if (iconImage != null)
            {
                iconImage.sprite = fish.icon;
                iconImage.enabled = fish.icon != null;
            }

            if (rankText != null)
            {
                rankText.text = fish.rank.ToString();
                rankText.color = fish.GetRankColor();
            }

            if (rankBorder != null)
            {
                rankBorder.enabled = true;
                rankBorder.color = fish.GetRankColor();
            }
        }
    }
}
