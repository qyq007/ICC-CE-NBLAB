using System;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ICCNBLab.Core;
using ICCNBLab.UI;
using Ink_Canvas.Controls;
using Ink_Canvas.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace ICCNBLab
{
    /// <summary>
    /// ICC-CE「NB 实验室」插件入口。
    ///
    /// 1. 往悬浮工具栏注册「NB实验」按钮，点击直接打开全屏网页（WebView2）。
    /// 2. 第一次打开时弹出学段 / 学科选择（初中 / 高中），保存后不再询问。
    /// 3. 设置页（设置 → 插件 → NB实验室）里随时可以改学段、学科，清除登录状态。
    /// 4. 登录状态保存在插件自己的 WebView2 用户数据目录中，重启后自动保持。
    /// 5. 全屏底部有常驻停靠栏（后退 / 刷新 / 学段 / 设置 / 退出）；「退出」只收起全屏，
    ///    网页内容原样保留在内存里，下次打开继续；软件退出后才释放（下次启动从首页重新开始）。
    /// </summary>
    [PluginEntrance]
    public class NBLabPlugin : PluginBase
    {
        /// <summary>工具栏组件 Id。会写进用户的工具栏布局配置，发布后不要再改。</summary>
        private const string ToolbarItemId = "com.iccce.nblab.button";

        private const string PluginId = "com.iccce.nblab";

        /// <summary>锥形瓶图标（24×24 视图框，实心瓶身 + EvenOdd 挖出气泡）。</summary>
        private const string FlaskIcon =
            "M9,2 H15 V4.2 H13.8 V9 L19.4,18.2 C20.4,19.9 19.2,22 17.2,22 H6.8 " +
            "C4.8,22 3.6,19.9 4.6,18.2 L10.2,9 V4.2 H9 Z " +
            "M9.2,16.2 A1.2,1.2 0 1 0 11.6,16.2 A1.2,1.2 0 1 0 9.2,16.2 Z " +
            "M13,18.6 A0.9,0.9 0 1 0 14.8,18.6 A0.9,0.9 0 1 0 13,18.6 Z " +
            "M12,14 A0.7,0.7 0 1 0 13.4,14 A0.7,0.7 0 1 0 12,14 Z";

        private ViewerWindow _viewer;
        private SettingsWindow _settingsWindow;
        private bool _opening;
        private bool _closing;

        // ───────────────────────────── 日志（不依赖宿主也能用于独立测试） ─────────────────────────────

        /// <summary>脱离宿主运行（测试 / 调试）时的日志落点，宿主环境下不使用。</summary>
        public static Action<string> FallbackLog { get; set; }

        public new void Log(string message)
        {
            try
            {
                if (Host != null)
                {
                    base.Log(message);
                }
                else
                {
                    Debug.WriteLine("[NBLab] " + message);
                    FallbackLog?.Invoke("[INFO] " + message);
                }
            }
            catch
            {
                // 日志失败不影响功能
            }
        }

        public new void LogError(string message, Exception ex)
        {
            try
            {
                if (Host != null)
                {
                    base.LogError(message, ex);
                }
                else
                {
                    Debug.WriteLine("[NBLab] " + message + " " + ex);
                    FallbackLog?.Invoke("[ERROR] " + message + " " + ex);
                }
            }
            catch
            {
                // 日志失败不影响功能
            }
        }

        // ───────────────────────────── 生命周期 ─────────────────────────────

        public override void Initialize(IPluginHost host, IServiceCollection services)
        {
            // 必须先调 base：Host 属性、Log()、GetService<T>() 都依赖它
            base.Initialize(host, services);

            ConfigStore.Logger = Log;
            ConfigStore.Initialize(PluginConfigFolder);

            host.RegisterToolbarItem(new PluginToolbarItemInfo
            {
                Id = ToolbarItemId,
                DisplayName = "NB实验室",
                Description = "全屏打开 NOBOOK NB 实验室网页版，保持登录状态；首次使用选择初中 / 高中，可在设置中更改",
                IconGeometry = FlaskIcon,
                ViewFactory = CreateToolbarButton,
                ApplyOrientation = ApplyOrientation
            });

            Log("NB 实验室插件初始化完成，工具栏组件 " + ToolbarItemId + "，配置文件：" + ConfigStore.FilePath);

            // 宿主启动时先解析工具栏布局、插件后注册，注册完主动请宿主重建一次，避免按钮丢失
            Application.Current?.Dispatcher.BeginInvoke(new Action(RequestToolbarRebuild),
                DispatcherPriority.ApplicationIdle);
        }

        public override void Shutdown()
        {
            _closing = true;

            try { _viewer?.CloseViewer(); } catch { /* 宿主退出时窗口可能已经关了 */ }
            try { _settingsWindow?.Close(); } catch { /* 同上 */ }

            _viewer = null;
            _settingsWindow = null;

            Log("NB 实验室插件已卸载");
        }

        /// <summary>宿主设置页（设置 → 插件 → NB实验室）调用，返回设置视图。</summary>
        public override object GetSettingsView()
        {
            return new SettingsView(ResolvePalette(), this);
        }

        private void RequestToolbarRebuild()
        {
            try
            {
                Window main = Application.Current?.MainWindow;
                if (main == null) return;

                MethodInfo rebuild = main.GetType().GetMethod(
                    "RebuildPluginToolbars",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (rebuild == null) return;

                rebuild.Invoke(main, null);
                Log("已请宿主重建插件工具栏，确保 NB实验室 按钮在位");
            }
            catch (Exception ex)
            {
                LogError("请求重建插件工具栏失败", ex);
            }
        }

        // ───────────────────────────── 工具栏按钮 ─────────────────────────────

        private FrameworkElement CreateToolbarButton()
        {
            Palette palette = ResolvePalette();
            Brush iconBrush = palette.TitleForeground;

            var drawing = new GeometryDrawing
            {
                Geometry = Geometry.Parse(FlaskIcon),
                Brush = iconBrush
            };
            drawing.Freeze();

            var button = new ToolbarImageButton
            {
                Label = "NB实验",
                IconGeometryDrawing = drawing,
                IconBrush = iconBrush,
                LabelBrush = palette.TitleForeground,
                LabelFontSize = 9.5,
                IconHeight = 21
            };

            // 没有提供 PopupContentFactory，按钮自己的鼠标事件由插件接管：单击直接进全屏
            button.ButtonMouseUp += (s, e) =>
            {
                if (e.ChangedButton != MouseButton.Left) return;
                button.Dispatcher.BeginInvoke(new Action(OpenFromToolbar), DispatcherPriority.Normal);
            };

            return button;
        }

        private static void ApplyOrientation(FrameworkElement view, Orientation orientation)
        {
            if (view is ToolbarImageButton button)
                button.ApplyOrientation(orientation == Orientation.Vertical);
        }

        /// <summary>点工具栏按钮：没选过学段先弹选择框，选过直接进全屏。</summary>
        private void OpenFromToolbar()
        {
            if (_closing || _opening) return;

            if (!ConfigStore.HasStage)
            {
                _opening = true;
                try
                {
                    if (!ShowFirstRunDialog()) return;
                }
                finally
                {
                    _opening = false;
                }
            }

            OpenViewer();
        }

        private bool ShowFirstRunDialog()
        {
            Application app = Application.Current;
            if (app == null) return false;

            if (!app.Dispatcher.CheckAccess())
                return (bool)app.Dispatcher.Invoke(new Func<bool>(ShowFirstRunDialog));

            Palette palette = ResolvePalette();

            var dialog = new FirstRunDialog(palette, ConfigStore.Current.Stage, ConfigStore.Current.Subject);

            Window owner = app.MainWindow;
            if (owner != null && owner.IsVisible && !ReferenceEquals(owner, dialog))
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }

            bool? result = dialog.ShowDialog();
            if (result != true) return false;

            ConfigStore.SetSelection(dialog.SelectedStage, dialog.SelectedSubject);
            Log("首次选择已保存：" + NBLabLinks.StageLabel(dialog.SelectedStage) + " · " + NBLabLinks.SubjectLabel(dialog.SelectedSubject));
            return true;
        }

        private void OpenViewer()
        {
            if (_closing) return;

            if (_viewer != null)
            {
                _viewer.ActivateViewer();
                return;
            }

            var viewer = new ViewerWindow(this, ResolvePalette(), GetHostWindowHandle());
            _viewer = viewer;

            viewer.Closed += (s, e) =>
            {
                if (ReferenceEquals(_viewer, viewer)) _viewer = null;
            };

            viewer.Show();
            viewer.ActivateViewer();
        }

        private static IntPtr GetHostWindowHandle()
        {
            try
            {
                Window main = Application.Current?.MainWindow;
                if (main == null) return IntPtr.Zero;
                return new WindowInteropHelper(main).Handle;
            }
            catch
            {
                return IntPtr.Zero;
            }
        }

        // ───────────────────────────── 设置页 / 全屏窗口 回调 ─────────────────────────────

        /// <summary>设置页里改了学段 / 学科：保存并通知全屏窗口立即切换。</summary>
        public void ApplySelectionFromSettings(string stage, string subject)
        {
            ConfigStore.SetSelection(stage, subject);
            Log("设置已更新：" + NBLabLinks.StageLabel(ConfigStore.Current.Stage) + " · " + NBLabLinks.SubjectLabel(ConfigStore.Current.Subject));
        }

        /// <summary>设置页里点「打开 NB 实验室（全屏）」。</summary>
        public void OpenFromSettings()
        {
            if (_closing) return;

            if (!ConfigStore.HasStage)
            {
                if (!ShowFirstRunDialog()) return;
            }

            OpenViewer();
        }

        /// <summary>设置页里清除登录状态：先关闭全屏窗口释放用户数据目录，再删除目录。</summary>
        public bool ClearLoginDataFromSettings(out string message)
        {
            ViewerWindow viewer = _viewer;
            if (viewer != null)
            {
                try { viewer.CloseViewer(); } catch { /* 忽略 */ }
                _viewer = null;

                // 等 WebView2 控制器把文件句柄放掉
                System.Threading.Thread.Sleep(300);
            }

            bool ok = ConfigStore.TryClearLoginData(out message);
            Log("清除登录状态：" + (ok ? "成功" : "失败") + " - " + message);
            return ok;
        }

        /// <summary>全屏窗口控制栏上的「设置」：打开独立设置窗口（置顶，盖在全屏网页上）。</summary>
        public void ShowViewerSettings(ViewerWindow viewer)
        {
            ShowSettingsWindow(topmost: true, returnTo: viewer);
        }

        private void ShowSettingsWindow(bool topmost, ViewerWindow returnTo)
        {
            Application app = Application.Current;
            if (app == null) return;

            if (!app.Dispatcher.CheckAccess())
            {
                app.Dispatcher.BeginInvoke(new Action(() => ShowSettingsWindow(topmost, returnTo)));
                return;
            }

            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                    _settingsWindow.WindowState = WindowState.Normal;
                _settingsWindow.Activate();
                return;
            }

            var window = new SettingsWindow(ResolvePalette(), this, topmost);

            if (!topmost)
            {
                Window owner = app.MainWindow;
                if (owner != null && owner.IsVisible && !ReferenceEquals(owner, window))
                {
                    window.Owner = owner;
                    window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
                }
            }

            window.Closed += (s, e) =>
            {
                if (ReferenceEquals(_settingsWindow, window)) _settingsWindow = null;
                returnTo?.ActivateViewer();
            };

            _settingsWindow = window;
            window.Show();
            window.Activate();
        }

        // ───────────────────────────── 主题 ─────────────────────────────

        private Palette ResolvePalette()
        {
            try
            {
                var theme = GetService<IThemeService>();
                if (theme != null && theme.GetEffectiveTheme() == PluginTheme.Dark)
                    return Palette.Dark();
            }
            catch
            {
                // 旧版宿主或独立测试时没有 IThemeService，按浅色处理
            }

            return Palette.Light();
        }
    }
}
