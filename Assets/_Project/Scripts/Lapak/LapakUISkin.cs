using TMPro;
using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Semua aset & ukuran UI desain Radja untuk bubble pesanan, bar kesabaran, dan Recap Penjualan.
    /// Diletakkan di Resources/Lapak/LapakUISkin. Ganti sprite di sini saat aset ekspor final datang;
    /// skala tampilan dihitung dari ukuran sprite, jadi ekspor 1x/2x sama-sama pas.
    /// </summary>
    [CreateAssetMenu(menuName = "PayDue/Lapak UI Skin", fileName = "LapakUISkin")]
    public class LapakUISkin : ScriptableObject
    {
        private const string ResourcePath = "Lapak/LapakUISkin";
        private static LapakUISkin cached;

        [Header("Font (TextMeshPro)")]
        public TMP_FontAsset fontRegular;
        public TMP_FontAsset fontBold;
        public TMP_FontAsset fontExtraBold;

        [Header("Bubble Pesanan")]
        [Tooltip("Badan bubble tanpa ekor. 9-slice border = margin area aman ikon.")]
        public Sprite bubbleBody;
        [Tooltip("Ekor bubble (termasuk potongan tepi bawah tempat ekor menempel).")]
        public Sprite bubbleTail;
        [Tooltip("Berapa px (skala sumber) bagian atas sprite ekor menumpuk di atas tepi bawah badan bubble.")]
        public float bubbleTailOverlapPx = 43f;
        [Tooltip("Tinggi badan bubble di layar (unit canvas 1080p).")]
        public float bubbleDisplayHeight = 96f;
        public Vector2 bubbleSlotSize = new Vector2(66f, 44f);
        public float bubbleSlotGap = 6f;
        public float bubbleSlotPaddingX = 6f;
        [Tooltip("Titik ujung ekor bubble relatif posisi pelanggan (unit dunia) — kira-kira di atas kepala.")]
        public Vector2 bubbleAnchorWorldOffset = new Vector2(0f, 0.9f);
        [Tooltip("Skala saat kresek diseret di atas pelanggan.")]
        public float bubbleHighlightScale = 1.15f;

        [Header("Bar Kesabaran")]
        [Tooltip("Frame bar, bagian dalam (track) transparan.")]
        public Sprite patienceFrame;
        [Tooltip("Inset track di dalam frame, px skala sumber (kiri, bawah, kanan, atas).")]
        public Vector4 patienceTrackInsetPx = new Vector4(65f, 65f, 65f, 64f);
        [Tooltip("Jarak bar ke bubble, px skala sumber.")]
        public float patienceGapPx = 42f;
        public Color patienceTrackColor = Color.white;
        public Color patienceHigh = new Color(0.24f, 0.80f, 0.40f, 1f);
        public Color patienceMid = new Color(0.98f, 0.76f, 0.18f, 1f);
        public Color patienceLow = new Color(0.64f, 0.00f, 0.01f, 1f);
        [Range(0f, 1f)] public float patienceWarningRatio = 0.28f;

        [Header("Recap Penjualan")]
        [Tooltip("Frame recap kosong. 9-slice: atas = pita judul, bawah = pita tombol.")]
        public Sprite recapFrame;
        public Sprite buttonBlank;
        public Sprite coin;
        [Tooltip("Skala tampilan panel relatif ukuran mockup (1 px mockup = 1 unit canvas 1080p).")]
        public float recapScale = 0.75f;
        [Tooltip("Tinggi maksimum panel terhadap tinggi layar sebelum baris memadat.")]
        [Range(0.5f, 1f)] public float recapMaxScreenFraction = 0.92f;
        [Tooltip("Lebar frame recap dalam unit mockup (ekspor 1x).")]
        public float recapMockupWidth = 605f;
        public float recapRowHeight = 102f;
        public float recapMinRowHeight = 56f;

        [Header("Warna Recap")]
        public Color textDark = new Color32(61, 72, 84, 255);
        public Color textMuted = new Color32(112, 120, 130, 255);
        public Color amountGold = new Color32(232, 176, 48, 255);
        public Color amountRed = new Color32(217, 71, 63, 255);
        public Color lineColor = new Color32(140, 148, 158, 255);
        public Color titleOutline = new Color32(52, 58, 64, 255);
        public Color buttonTextOutline = new Color32(55, 120, 115, 255);
        public Color rentFill = new Color32(94, 234, 212, 255);
        public Color rentTrack = new Color32(187, 195, 203, 255);

        public static LapakUISkin Instance
        {
            get
            {
                if (cached == null)
                {
                    cached = Resources.Load<LapakUISkin>(ResourcePath);
                    if (cached == null)
                    {
                        Debug.LogWarning("[LapakUISkin] Resources/" + ResourcePath + " tidak ditemukan; memakai bawaan kosong.");
                        cached = CreateInstance<LapakUISkin>();
                    }
                }
                return cached;
            }
        }

        public TMP_FontAsset Regular => fontRegular != null ? fontRegular : TMP_Settings.defaultFontAsset;
        public TMP_FontAsset Bold => fontBold != null ? fontBold : Regular;
        public TMP_FontAsset ExtraBold => fontExtraBold != null ? fontExtraBold : Bold;

        /// <summary>Rasio px sumber per unit canvas untuk bubble & bar (keduanya dari desain yang sama).</summary>
        public float BubbleSourcePerUnit =>
            bubbleBody != null ? bubbleBody.rect.height / Mathf.Max(1f, bubbleDisplayHeight) : 7.7f;

        /// <summary>Rasio px sumber per unit mockup recap (1 untuk ekspor 1x, 2 untuk ekspor 2x).</summary>
        public float RecapSourcePerMockup =>
            recapFrame != null ? recapFrame.rect.width / Mathf.Max(1f, recapMockupWidth) : 1f;
    }
}
