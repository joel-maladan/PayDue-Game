using System;
using UnityEngine;
using UnityEngine.UI;

namespace PayDue
{
    /// <summary>
    /// Menerapkan warna dan opacity dari UIThemeSettings ke elemen UI (hanya Image.color, Text.color, Outline, CanvasGroup.alpha).
    /// Tidak mengubah sprite, layout, atau logika gameplay.
    /// </summary>
    [ExecuteAlways]
    public class UIThemeApplier : MonoBehaviour
    {
        public enum ColorRole
        {
            FrameTint,
            PanelBackground,
            GaugeArcBg,
            GaugeSweetSpot,
            GaugeNeedle,
            GaugeMashFill,
            GaugeTimerBar,
            SlotEmpty,
            SlotFilled,
            CloseButton,
            TextPrimary,
            TextSecondary,
            TextAccent
        }

        [Serializable]
        public struct GraphicBinding
        {
            public Graphic graphic;
            public ColorRole role;
        }

        [SerializeField] private UIThemeSettings theme;
        [SerializeField] private CanvasGroup targetCanvasGroup;
        [SerializeField] private bool applyPanelAlphaToCanvasGroup = false;
        [SerializeField] private GraphicBinding[] graphicBindings = Array.Empty<GraphicBinding>();
        [SerializeField] private Outline[] textOutlines = Array.Empty<Outline>();
        [SerializeField] private OxygenSystem targetOxygenSystem;

        public UIThemeSettings Theme => theme;

        private void Awake()
        {
            ApplyTheme();
        }

        private void OnEnable()
        {
            ApplyTheme();
        }

        private void OnValidate()
        {
            ApplyTheme();
        }

        public void SetTheme(UIThemeSettings newTheme)
        {
            theme = newTheme;
            ApplyTheme();
        }

        public void ApplyTheme()
        {
            if (theme == null) return;

            if (applyPanelAlphaToCanvasGroup && targetCanvasGroup != null)
            {
                targetCanvasGroup.alpha = theme.panelAlpha;
            }

            if (graphicBindings != null)
            {
                for (int i = 0; i < graphicBindings.Length; i++)
                {
                    Graphic g = graphicBindings[i].graphic;
                    if (g == null) continue;
                    g.color = ResolveColor(graphicBindings[i].role);
                }
            }

            if (textOutlines != null)
            {
                for (int i = 0; i < textOutlines.Length; i++)
                {
                    if (textOutlines[i] != null)
                    {
                        textOutlines[i].effectColor = theme.textOutlineColor;
                    }
                }
            }

            if (targetOxygenSystem != null)
            {
                targetOxygenSystem.ApplyBarColors(
                    theme.oxygenFillNormal,
                    theme.oxygenFillWarning,
                    theme.oxygenFillCritical
                );
            }
        }

        private Color ResolveColor(ColorRole role)
        {
            switch (role)
            {
                case ColorRole.FrameTint:
                    return theme.frameTint;
                case ColorRole.PanelBackground:
                    return theme.panelBackgroundColor;
                case ColorRole.GaugeArcBg:
                    return theme.gaugeArcBgColor;
                case ColorRole.GaugeSweetSpot:
                    return theme.gaugeSweetSpotColor;
                case ColorRole.GaugeNeedle:
                    return theme.gaugeNeedleColor;
                case ColorRole.GaugeMashFill:
                    return theme.gaugeMashFillColor;
                case ColorRole.GaugeTimerBar:
                    return theme.gaugeTimerBarColor;
                case ColorRole.SlotEmpty:
                    return new Color(theme.slotEmptyTint.r, theme.slotEmptyTint.g, theme.slotEmptyTint.b, theme.emptySlotAlpha);
                case ColorRole.SlotFilled:
                    return new Color(theme.slotFilledTint.r, theme.slotFilledTint.g, theme.slotFilledTint.b, theme.filledSlotAlpha);
                case ColorRole.CloseButton:
                    return theme.closeButtonTint;
                case ColorRole.TextPrimary:
                    return theme.textPrimaryColor;
                case ColorRole.TextSecondary:
                    return theme.textSecondaryColor;
                case ColorRole.TextAccent:
                    return theme.textAccentColor;
                default:
                    return Color.white;
            }
        }
    }
}
