using System.Windows;

namespace ICCNBLab.UI
{
    /// <summary>把 Palette 里的画刷注入到界面元素的资源字典，供 XAML 里的 DynamicResource 使用。</summary>
    public static class PaletteApplier
    {
        public static void ApplyTo(FrameworkElement target, Palette palette)
        {
            if (target == null || palette == null) return;

            ResourceDictionary r = target.Resources;

            r["CardBgBrush"] = palette.CardBackground;
            r["CardBorderBrush"] = palette.CardBorder;
            r["TitleFgBrush"] = palette.TitleForeground;
            r["SubtleFgBrush"] = palette.SubtleForeground;

            r["SectionBgBrush"] = palette.SectionBackground;
            r["SectionBorderBrush"] = palette.SectionBorder;
            r["InputBgBrush"] = palette.InputBackground;
            r["InputBorderBrush"] = palette.InputBorder;

            r["AccentBrush"] = palette.Accent;
            r["AccentHoverBrush"] = palette.AccentHover;
            r["AccentSoftBrush"] = palette.AccentSoft;
            r["AccentTextBrush"] = palette.AccentText;
            r["OnAccentBrush"] = palette.OnAccent;

            r["DangerBrush"] = palette.Danger;
            r["DangerHoverBrush"] = palette.DangerHover;
            r["DangerSoftBrush"] = palette.DangerSoft;
            r["SuccessBrush"] = palette.Success;

            r["HoverOverlayBrush"] = palette.HoverOverlay;
            r["PressOverlayBrush"] = palette.PressOverlay;

            r["ViewerBgBrush"] = palette.ViewerBackground;
            r["RingTrackBrush"] = palette.RingTrack;

            r["TopBarBgBrush"] = palette.TopBarBackground;
            r["TopBarForegroundBrush"] = palette.TopBarForeground;
            r["TopBarMutedBrush"] = palette.TopBarMuted;
            r["TopBarHoverBrush"] = palette.TopBarHover;
            r["TopBarActiveBrush"] = palette.TopBarActive;
        }
    }
}
