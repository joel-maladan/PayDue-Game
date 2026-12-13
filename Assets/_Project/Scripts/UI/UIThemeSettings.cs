using UnityEngine;

namespace PayDue
{
    /// <summary>
    /// Pengaturan tema warna dan opacity terpusat untuk UI PayDue (tanpa mengubah sprite asli).
    /// Semua gaya visual diterapkan melalui Image.color, Text.color, Outline.effectColor, dan CanvasGroup.alpha.
    /// </summary>
    [CreateAssetMenu(fileName = "UIThemeSettings", menuName = "PayDue/UI Theme Settings")]
    public class UIThemeSettings : ScriptableObject
    {
        [Header("Frame & Panel")]
        [Tooltip("Tint multiplikatif untuk frame sprite (jaga terang/netral agar outline gelap tetap tajam).")]
        public Color frameTint = Color.white;

        [Tooltip("Warna latar belakang dalam bar oksigen, busur gauge, dan backdrop.")]
        public Color panelBackgroundColor = new Color(0.086f, 0.118f, 0.169f, 0.92f);

        [Tooltip("Alpha keseluruhan panel storage melalui CanvasGroup.")]
        [Range(0.2f, 1f)]
        public float panelAlpha = 1f;

        [Header("Oxygen Bar Fill")]
        public Color oxygenFillNormal = new Color(0.36f, 0.93f, 0.88f, 1f);
        public Color oxygenFillWarning = new Color(1f, 0.75f, 0.15f, 1f);
        public Color oxygenFillCritical = new Color(1f, 0.25f, 0.25f, 1f);

        [Header("Gauge Meter")]
        public Color gaugeArcBgColor = new Color(0.08f, 0.11f, 0.16f, 0.82f);
        public Color gaugeSweetSpotColor = new Color(0.15f, 0.85f, 0.35f, 0.90f);
        public Color gaugeNeedleColor = new Color(1f, 0.90f, 0.20f, 1f);
        public Color gaugeMashFillColor = new Color(1f, 0.60f, 0.15f, 0.95f);
        public Color gaugeTimerBarColor = new Color(0.90f, 0.95f, 1f, 0.92f);

        [Header("Storage Slots")]
        public Color slotEmptyTint = Color.white;
        [Range(0f, 1f)]
        public float emptySlotAlpha = 0.22f;

        public Color slotFilledTint = Color.white;
        [Range(0f, 1f)]
        public float filledSlotAlpha = 1f;

        public Color closeButtonTint = new Color(0.62f, 0.22f, 0.24f, 0.95f);

        [Header("Teks & Outline")]
        public Color textPrimaryColor = Color.white;
        public Color textSecondaryColor = new Color(0.82f, 0.92f, 0.96f, 1f);
        public Color textAccentColor = new Color(0.55f, 0.90f, 1f, 1f);
        public Color textOutlineColor = new Color(0.03f, 0.06f, 0.10f, 0.92f);
    }
}
