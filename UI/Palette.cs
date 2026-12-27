using System.Windows.Media;

namespace ICCNBLab.UI
{
    /// <summary>界面配色，跟随宿主深浅色主题，避免在白板 / 暗色界面里刺眼。</summary>
    public sealed class Palette
    {
        public Brush CardBackground { get; set; }
        public Brush CardBorder { get; set; }
        public Brush TitleForeground { get; set; }
        public Brush SubtleForeground { get; set; }

        public Brush SectionBackground { get; set; }
        public Brush SectionBorder { get; set; }
        public Brush InputBackground { get; set; }
        public Brush InputBorder { get; set; }

        public Brush Accent { get; set; }
        public Brush AccentHover { get; set; }
        public Brush AccentSoft { get; set; }
        public Brush AccentText { get; set; }
        public Brush OnAccent { get; set; }

        public Brush Danger { get; set; }
        public Brush DangerHover { get; set; }
        public Brush DangerSoft { get; set; }
        public Brush Success { get; set; }

        public Brush HoverOverlay { get; set; }
        public Brush PressOverlay { get; set; }

        public Brush ViewerBackground { get; set; }
        public Brush RingTrack { get; set; }

        public Brush TopBarBackground { get; set; }
        public Brush TopBarForeground { get; set; }
        public Brush TopBarMuted { get; set; }
        public Brush TopBarHover { get; set; }
        public Brush TopBarActive { get; set; }

        private static Brush B(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public static Palette Light()
        {
            return new Palette
            {
                CardBackground = B("#FFFFFF"),
                CardBorder = B("#E3E6EB"),
                TitleForeground = B("#1F2328"),
                SubtleForeground = B("#7C848E"),

                SectionBackground = B("#F7F8FA"),
                SectionBorder = B("#E4E8ED"),
                InputBackground = B("#FFFFFF"),
                InputBorder = B("#D6DBE2"),

                Accent = B("#2563EB"),
                AccentHover = B("#1D4FD7"),
                AccentSoft = B("#E8F0FE"),
                AccentText = B("#1D4FD7"),
                OnAccent = B("#FFFFFF"),

                Danger = B("#D93025"),
                DangerHover = B("#B3261E"),
                DangerSoft = B("#FDECEA"),
                Success = B("#188038"),

                HoverOverlay = B("#0F000000"),
                PressOverlay = B("#1F000000"),

                ViewerBackground = B("#F5F6F8"),
                RingTrack = B("#E1E6EE"),

                TopBarBackground = B("#F01B1F24"),
                TopBarForeground = B("#F3F4F6"),
                TopBarMuted = B("#AEB6C2"),
                TopBarHover = B("#26FFFFFF"),
                TopBarActive = B("#3B82F6")
            };
        }

        public static Palette Dark()
        {
            return new Palette
            {
                CardBackground = B("#24272C"),
                CardBorder = B("#363B43"),
                TitleForeground = B("#F2F4F7"),
                SubtleForeground = B("#9AA2AD"),

                SectionBackground = B("#1B1D21"),
                SectionBorder = B("#2E3238"),
                InputBackground = B("#2A2E34"),
                InputBorder = B("#3C424B"),

                Accent = B("#4F8DF5"),
                AccentHover = B("#6BA0F8"),
                AccentSoft = B("#20304A"),
                AccentText = B("#8FB8FF"),
                OnAccent = B("#FFFFFF"),

                Danger = B("#F0645A"),
                DangerHover = B("#F57E75"),
                DangerSoft = B("#3A2323"),
                Success = B("#4CC38A"),

                HoverOverlay = B("#14FFFFFF"),
                PressOverlay = B("#24FFFFFF"),

                ViewerBackground = B("#17191D"),
                RingTrack = B("#2D323A"),

                TopBarBackground = B("#F01B1F24"),
                TopBarForeground = B("#F3F4F6"),
                TopBarMuted = B("#AEB6C2"),
                TopBarHover = B("#26FFFFFF"),
                TopBarActive = B("#3B82F6")
            };
        }
    }
}
