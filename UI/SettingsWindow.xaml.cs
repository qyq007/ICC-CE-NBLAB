using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ICCNBLab.UI
{
    /// <summary>独立设置窗口：内容与宿主设置页里的 SettingsView 完全一致。</summary>
    public partial class SettingsWindow : Window
    {
        private readonly bool _dark;

        public SettingsWindow(Palette palette, NBLabPlugin plugin, bool topmost = false)
        {
            InitializeComponent();

            Palette resolved = palette ?? Palette.Light();
            _dark = ReferenceEquals(resolved, palette) && resolved.CardBackground != null && IsDark(resolved);

            PaletteApplier.ApplyTo(this, resolved);
            Background = resolved.SectionBackground;
            Topmost = topmost;

            Host.Content = new SettingsView(resolved, plugin);
        }

        private static bool IsDark(Palette palette)
        {
            // 用背景亮度粗判深浅，仅用于标题栏着色
            if (palette.SectionBackground is System.Windows.Media.SolidColorBrush brush)
            {
                System.Windows.Media.Color c = brush.Color;
                return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) < 128;
            }
            return false;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            TryApplyTitleBarTheme();
        }

        private void TryApplyTitleBarTheme()
        {
            try
            {
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;

                int useDark = _dark ? 1 : 0;
                // DWMWA_USE_IMMERSIVE_DARK_MODE = 20（Win10 20H1+），旧版本用 19
                if (DwmSetWindowAttribute(hwnd, 20, ref useDark, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref useDark, sizeof(int));
            }
            catch
            {
                // 标题栏着色失败不影响功能
            }
        }

        [DllImport("dwmapi.dll", CharSet = CharSet.Unicode)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
    }
}
