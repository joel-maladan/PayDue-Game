using UnityEngine;

namespace PayDue
{
    public enum FishRank
    {
        A,  // Ikan Buntal, Ikan Anglerfish, Ikan Marlin (Rare / bernilai tinggi)
        B,  // Ubur-ubur, Bulu Babi, Cumi-cumi (Medium)
        C   // Ikan Kroco Abu, Ikan Badut, Bintang Laut / Udang (Common)
    }

    /// <summary>
    /// ScriptableObject untuk mendefinisikan jenis ikan, rank/tier, icon, dan nilainya.
    /// Tidak menggunakan Tag agar data terstruktur, mudah diatur di Inspector, dan scalable.
    /// </summary>
    [CreateAssetMenu(fileName = "NewFishData", menuName = "PayDue/Inventory/Fish Data")]
    public class FishData : ScriptableObject
    {
        [Header("Identitas Ikan")]
        public string fishId;           // Contoh: "anglerfish", "buntal", "cumi_cumi"
        public string fishName;         // Nama tampilan, contoh: "Ikan Anglerfish"
        public FishRank rank = FishRank.C;

        [Header("Visual & UI")]
        public Sprite icon;             // Sprite icon untuk slot inventory bar
        [TextArea(2, 3)]
        public string description;

        [Header("Ekonomi (Opsional)")]
        [Tooltip("Nilai jual dasar ke restoran/toko")]
        public int sellPrice = 100;

        /// <summary>
        /// Warna badge/indikator berdasarkan rank (berguna untuk UI glow/border)
        /// </summary>
        public Color GetRankColor()
        {
            switch (rank)
            {
                case FishRank.A:
                    return new Color(1f, 0.75f, 0.2f, 1f); // Emas / Gold
                case FishRank.B:
                    return new Color(0.4f, 0.7f, 1f, 1f);  // Biru Muda / Diamond
                case FishRank.C:
                default:
                    return new Color(0.7f, 0.7f, 0.7f, 1f); // Abu-abu / Silver
            }
        }
    }
}
