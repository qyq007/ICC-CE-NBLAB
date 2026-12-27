using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ICCNBLab.Core;
using Microsoft.Web.WebView2.Core;

namespace ICCNBLab.UI
{
    /// <summary>
    /// NB 实验室全屏查看窗口：无边框、置顶、铺满宿主所在的显示器。
    /// 内嵌 WebView2，使用插件自己的用户数据目录（Cookie / localStorage 持久化，重启后仍保持登录）。
    /// 屏幕底部是常驻停靠区（后退 / 刷新 / 学段 / 设置 / 退出），不遮挡网页，永远可点。
    /// 点「退出」只是收起全屏，网页内容原样保留在内存里，下次打开继续；软件退出后才真正释放。
    /// </summary>
    public partial class ViewerWindow : Window
    {
        /// <summary>注入到每个页面的脚本：Esc 退出全屏（收起窗口，内容保留）。</summary>
        private const string ShellScript = @"
(function () {
  if (window.__nblabShellInstalled) return;
  window.__nblabShellInstalled = true;

  window.addEventListener('keydown', function (e) {
    if (e.key === 'Escape' && !e.defaultPrevented) {
      var t = e.target, tag = t && t.tagName;
      if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT' || (t && t.isContentEditable)) return;
      try { window.chrome.webview.postMessage('nblab:escape'); } catch (e) { }
    }
  }, false);
})();
";

        private readonly NBLabPlugin _plugin;
        private readonly Palette _palette;
        private readonly IntPtr _hostWindowHandle;
        private readonly string _browserArguments;

        private MonitorBounds _monitor;

        private bool _loadedOnce;
        private bool _closing;
        private bool _forceClose;
        private bool _webReady;
        private bool _awaitingReveal;

        private string _configUrl;
        private string _lastNavigatedUrl;
        private string _lastFailedUrl;

        /// <param name="browserArgs">可选的 WebView2 额外启动参数（仅独立调试 / 测试时使用，宿主内传 null）。</param>
        public ViewerWindow(NBLabPlugin plugin, Palette palette, IntPtr hostWindowHandle, string browserArgs = null)
        {
            InitializeComponent();

            _plugin = plugin;
            _palette = palette ?? Palette.Light();
            _hostWindowHandle = hostWindowHandle;
            _browserArguments = browserArgs;

            PaletteApplier.ApplyTo(this, _palette);
            Background = _palette.ViewerBackground;

            SyncStageToggles(ConfigStore.Current.Stage);

            ConfigStore.Changed += OnConfigChanged;
        }

        // ───────────────────────────── 生命周期 ─────────────────────────────

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            ApplyFullscreenBounds();
        }

        /// <summary>铺满宿主所在显示器（物理像素，避免高 DPI 下的坐标换算误差）。</summary>
        private void ApplyFullscreenBounds()
        {
            try
            {
                _monitor = Native.GetMonitorForWindowOrCursor(_hostWindowHandle);
                IntPtr hwnd = new WindowInteropHelper(this).Handle;
                if (hwnd == IntPtr.Zero) return;

                Topmost = true;
                Native.SetWindowPos(hwnd, Native.HWND_TOPMOST,
                    _monitor.Left, _monitor.Top, _monitor.Width, _monitor.Height,
                    Native.SWP_SHOWWINDOW);
            }
            catch (Exception ex)
            {
                _plugin.LogError("设置全屏窗口边界失败", ex);
            }
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            if (_loadedOnce) return;
            _loadedOnce = true;

            ApplyFullscreenBounds();
            StartSpinner();
            await InitializeAsync();
        }

        private void StartSpinner()
        {
            var animation = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.95))
            {
                RepeatBehavior = RepeatBehavior.Forever
            };
            SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, animation);
        }

        // ───────────────────────────── WebView2 初始化 ─────────────────────────────

        /// <summary>
        /// 降级启动参数：某些机器上（安全软件 / 系统策略限制子进程）Chromium 的
        /// GPU / 网络子进程会反复挂掉，页面一直空白。先正常启动，失败或超时后
        /// 自动带这组兼容参数重建浏览器，保证一定能打开。
        /// </summary>
        private const string FallbackBrowserArguments = "--disable-gpu --no-sandbox";

        /// <summary>单次初始化的等待上限（毫秒）：子进程起不来时 EnsureCoreWebView2Async 会一直挂着。</summary>
        private const int InitTimeoutMs = 12000;

        /// <summary>初始化期间浏览器子进程反复挂掉的次数阈值，达到即放弃本次尝试。</summary>
        private const int InitProcessFailThreshold = 3;

        private int _initProcessFails;
        private bool _initRunning;

        private async Task InitializeAsync()
        {
            if (_closing || _initRunning) return;
            _initRunning = true;

            try
            {
                // 关键：WPF 的 WebView2 只有在可见、已进入视觉树时才会创建底层 HWND。
                // 如果一开始就 Collapsed，EnsureCoreWebView2Async 会一直等下去。
                // 所以初始化阶段先让它显示（纯色背景，无内容），初始化完成后再切换到加载遮罩并导航。
                ErrorPanel.Visibility = Visibility.Collapsed;
                LoadingOverlay.Visibility = Visibility.Collapsed;
                Web.Visibility = Visibility.Visible;

                // 让可见性变更先经过一次布局（创建 HwndHost 的 HWND），再初始化 WebView2
                UpdateLayout();
                await Dispatcher.Yield(DispatcherPriority.Loaded);
                if (_closing) return;

                if (_palette.ViewerBackground is SolidColorBrush background)
                {
                    System.Windows.Media.Color c = background.Color;
                    Web.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, c.R, c.G, c.B);
                }

                if (Web.CoreWebView2 != null)
                {
                    _webReady = true;
                    NavigateTo(_lastFailedUrl ?? _configUrl ?? NBLabLinks.CurrentHomeUrl(), true);
                    return;
                }

                // 运行时缺失时这里会抛 WebView2RuntimeNotFoundException
                string runtimeVersion = CoreWebView2Environment.GetAvailableBrowserVersionString();
                _plugin.Log("WebView2 运行时版本：" + runtimeVersion);

                // 固定使用插件自己的用户数据目录：Cookie、localStorage（登录 token）都会持久化在这里
                Directory.CreateDirectory(ConfigStore.ProfileFolder);

                // 记住过兼容模式就直接用兼容参数启动；否则先常规参数，失败后降级重建
                bool compatMode = ConfigStore.Current.WebView2CompatMode;
                string firstArgs = compatMode ? FallbackBrowserArguments : _browserArguments;

                bool ok = await TryInitializeWebAsync(firstArgs);
                if (!ok && !_closing && string.IsNullOrWhiteSpace(_browserArguments) && !compatMode)
                {
                    _plugin.Log("WebView2 首次初始化未成功，清理残留浏览器进程后改用兼容参数重建：" + FallbackBrowserArguments);

                    // 残留的浏览器子进程会占着用户数据目录，不清理会导致重建时状态冲突
                    Native.KillWebView2Children();
                    await Task.Delay(600);
                    if (_closing) return;

                    RecreateWebControl();
                    ok = await TryInitializeWebAsync(FallbackBrowserArguments);

                    if (ok)
                    {
                        ConfigStore.SetWebView2CompatMode(true);
                        _plugin.Log("兼容模式启动成功，已记住该标记，下次直接使用兼容参数");
                    }
                }

                if (_closing) return;

                if (!ok)
                {
                    _webReady = false;
                    ShowError("浏览器组件初始化失败",
                        "内置浏览器启动超时或反复崩溃，可能是安全软件拦截了浏览器子进程。\n" +
                        "可以点「重试」，或先「用系统浏览器打开」。",
                        runtimeMissing: false, canOpenInBrowser: true);
                    return;
                }

                _webReady = true;
                _plugin.Log("WebView2 已就绪，用户数据目录：" + ConfigStore.ProfileFolder);

                NavigateHome(true);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                _webReady = false;
                _plugin.Log("未检测到 WebView2 运行时");
                ShowRuntimeMissing();
            }
            catch (Exception ex)
            {
                _webReady = false;
                if (_closing) return;

                _plugin.LogError("WebView2 初始化失败", ex);
                ShowError("浏览器组件初始化失败",
                    "无法启动内置浏览器：" + ex.Message + "\n请确认 WebView2 运行时已安装、用户数据目录可写，然后重试。",
                    runtimeMissing: false, canOpenInBrowser: true);
            }
            finally
            {
                _initRunning = false;
            }
        }

        /// <summary>单次 WebView2 初始化尝试：控制创建 + 脚本注入，全程带超时和子进程崩溃计数。失败返回 false（运行时缺失除外，向上抛）。</summary>
        private async Task<bool> TryInitializeWebAsync(string browserArguments)
        {
            _initProcessFails = 0;

            try
            {
                CoreWebView2EnvironmentOptions options = string.IsNullOrWhiteSpace(browserArguments)
                    ? null
                    : new CoreWebView2EnvironmentOptions(browserArguments);

                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                    null, ConfigStore.ProfileFolder, options);

                if (_closing) return false;

                // 1) 创建控制器（子进程起不来时这里会一直挂着）
                Task ensure = Web.EnsureCoreWebView2Async(environment);
                if (!await WaitAttemptAsync(ensure, "EnsureCoreWebView2")) return false;
                await ensure; // 把异常抛给 catch

                CoreWebView2 core = Web.CoreWebView2;
                if (core == null) return false;

                // 2) 脚本注入（浏览器子进程反复挂掉时这一步同样会卡住）
                ConfigureCore(core);
                Task script = core.AddScriptToExecuteOnDocumentCreatedAsync(ShellScript);
                if (!await WaitAttemptAsync(script, "AddScriptToExecuteOnDocumentCreated")) return false;
                await script;

                return _initProcessFails < InitProcessFailThreshold;
            }
            catch (WebView2RuntimeNotFoundException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _plugin.LogError("WebView2 初始化尝试失败（args=" + (browserArguments ?? "<默认>") + "）", ex);
                return false;
            }
        }

        /// <summary>等待单个初始化步骤：超时 / 窗口关闭 / 子进程连续退出都视为失败。</summary>
        private async Task<bool> WaitAttemptAsync(Task task, string what)
        {
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(InitTimeoutMs);

            while (!task.IsCompleted)
            {
                if (_closing) return false;
                if (DateTime.UtcNow > deadline)
                {
                    _plugin.Log("WebView2 " + what + " 超时（" + InitTimeoutMs + "ms），浏览器子进程可能无法启动");
                    return false;
                }
                if (_initProcessFails >= InitProcessFailThreshold)
                {
                    _plugin.Log("WebView2 " + what + " 期间浏览器子进程连续退出 " + _initProcessFails + " 次，放弃本次尝试");
                    return false;
                }
                await Task.Delay(250);
            }

            return true;
        }

        /// <summary>丢弃卡在初始化中的 WebView2 控件，换一个全新的（旧的不 Dispose，避免中途释放卡死）。</summary>
        private void RecreateWebControl()
        {
            try
            {
                int index = Root.Children.IndexOf(Web);
                if (index < 0) index = 0;

                Microsoft.Web.WebView2.Wpf.WebView2 old = Web;
                Web = new Microsoft.Web.WebView2.Wpf.WebView2
                {
                    Visibility = Visibility.Visible,
                    DefaultBackgroundColor = old.DefaultBackgroundColor
                };
                System.Windows.Controls.Grid.SetRow(Web, 0);

                Root.Children.RemoveAt(index);
                Root.Children.Insert(index, Web);
            }
            catch (Exception ex)
            {
                _plugin.LogError("重建 WebView2 控件失败", ex);
            }
        }

        private void ConfigureCore(CoreWebView2 core)
        {
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;
            core.Settings.IsZoomControlEnabled = true;
            core.Settings.IsBuiltInErrorPageEnabled = false;

            core.NewWindowRequested += OnNewWindowRequested;
            core.NavigationStarting += OnNavigationStarting;
            core.NavigationCompleted += OnNavigationCompleted;
            core.HistoryChanged += OnHistoryChanged;
            core.WebMessageReceived += OnWebMessageReceived;
            core.ProcessFailed += OnProcessFailed;
        }

        // ───────────────────────────── 页面导航 ─────────────────────────────

        private string BuildSubTitle()
        {
            return NBLabLinks.StageLabel(ConfigStore.Current.Stage) + " · " + NBLabLinks.SubjectLabel(ConfigStore.Current.Subject);
        }

        private void NavigateHome(bool showLoading)
        {
            string url = NBLabLinks.CurrentHomeUrl();
            if (string.IsNullOrEmpty(url))
            {
                ShowError("还没有选择学段", "请先去设置里选择「初中」或「高中」，再打开 NB 实验室。", false, false);
                return;
            }

            _configUrl = url;
            NavigateTo(url, showLoading);
        }

        private void NavigateTo(string url, bool showLoading)
        {
            if (string.IsNullOrEmpty(url) || !_webReady || _closing) return;

            _lastFailedUrl = url;

            if (showLoading)
            {
                _awaitingReveal = true;
                ShowLoading();
            }

            try
            {
                Web.CoreWebView2.Navigate(url);
            }
            catch (Exception ex)
            {
                _awaitingReveal = false;
                _plugin.LogError("打开网页失败", ex);
                ShowError("无法打开 NB 实验室", "导航到网页时出错：" + ex.Message, false, true);
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            _lastNavigatedUrl = e.Uri;
        }

        private void OnNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_closing) return;

            if (e.IsSuccess)
            {
                string source = SafeSource();
                if (!string.IsNullOrEmpty(source)) _lastFailedUrl = source;
                _lastNavigatedUrl = source;

                if (_awaitingReveal)
                {
                    _awaitingReveal = false;
                    RevealWeb();
                }

                UpdateBackState();

                if (IsActive) FocusPage();
                return;
            }

            if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled)
                return; // 被新的导航打断，不是错误

            _awaitingReveal = false;

            string failedUrl = _lastNavigatedUrl ?? _lastFailedUrl ?? _configUrl;
            if (!string.IsNullOrEmpty(failedUrl)) _lastFailedUrl = failedUrl;

            _plugin.Log("页面加载失败：" + e.WebErrorStatus + " " + (failedUrl ?? string.Empty));
            ShowError("网页打开失败", DescribeError(e.WebErrorStatus, failedUrl), false, true);
        }

        private string SafeSource()
        {
            try
            {
                return Web.CoreWebView2?.Source ?? Web.Source?.ToString();
            }
            catch
            {
                return null;
            }
        }

        private static string DescribeError(CoreWebView2WebErrorStatus status, string url)
        {
            switch (status)
            {
                case CoreWebView2WebErrorStatus.HostNameNotResolved:
                    return "无法解析域名，请检查网络连接或 DNS 设置后重试。";
                case CoreWebView2WebErrorStatus.Disconnected:
                    return "网络已断开，请连接网络后重试。";
                case CoreWebView2WebErrorStatus.ServerUnreachable:
                    return "无法连接到 NB 实验室服务器，请稍后重试。";
                case CoreWebView2WebErrorStatus.Timeout:
                    return "连接超时，请检查网络后重试。";
                case CoreWebView2WebErrorStatus.ConnectionAborted:
                case CoreWebView2WebErrorStatus.ConnectionReset:
                    return "网络连接被中断，请重试。";
                case CoreWebView2WebErrorStatus.CannotConnect:
                    return "无法建立网络连接，请检查网络或代理设置后重试。";
                default:
                    return "加载网页失败（" + status + "）" + (string.IsNullOrEmpty(url) ? "" : "\n" + url) + "\n请检查网络连接后重试。";
            }
        }

        private void OnHistoryChanged(object sender, object e)
        {
            UpdateBackState();
        }

        private void UpdateBackState()
        {
            bool canGoBack = false;
            try
            {
                canGoBack = Web.CoreWebView2 != null && Web.CoreWebView2.CanGoBack;
            }
            catch
            {
                // 忽略
            }

            BackButton.IsEnabled = canGoBack;
        }

        private void OnNewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            try
            {
                string uri = e.Uri ?? string.Empty;

                if (!uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                    !uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    // about:blank 等交给 WebView2 默认弹窗处理
                    return;
                }

                if (IsNobookHost(uri))
                {
                    // NOBOOK 站内新窗口（打开实验等）：留在同一个全屏视图里，登录状态和全屏都不丢
                    e.Handled = true;
                    NavigateInView(uri);
                }
                else
                {
                    // 站外链接（帮助文档、下载等）交给系统浏览器
                    e.Handled = true;
                    OpenExternal(uri);
                }
            }
            catch (Exception ex)
            {
                _plugin.LogError("处理新窗口请求失败", ex);
            }
        }

        private void NavigateInView(string uri)
        {
            if (!_webReady) return;

            _lastFailedUrl = uri;
            _awaitingReveal = false;

            try
            {
                Web.CoreWebView2.Navigate(uri);
            }
            catch (Exception ex)
            {
                _plugin.LogError("站内跳转失败", ex);
            }
        }

        private static bool IsNobookHost(string uri)
        {
            try
            {
                string host = new Uri(uri).Host;
                return host.Equals("nobook.com", StringComparison.OrdinalIgnoreCase)
                       || host.EndsWith(".nobook.com", StringComparison.OrdinalIgnoreCase)
                       || host.Equals("nobook.com.cn", StringComparison.OrdinalIgnoreCase)
                       || host.EndsWith(".nobook.com.cn", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void OnProcessFailed(object sender, CoreWebView2ProcessFailedEventArgs e)
        {
            _plugin.Log("WebView2 进程事件：" + e.ProcessFailedKind);

            // 初始化期间子进程反复退出 = 浏览器起不来，计数触发降级重建
            if (!_webReady) _initProcessFails++;
        }

        // ───────────────────────────── 页面脚本消息 ─────────────────────────────

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string message;
            try
            {
                message = e.TryGetWebMessageAsString();
            }
            catch
            {
                return;
            }

            if (string.IsNullOrEmpty(message)) return;

            if (message == "nblab:escape")
            {
                ExitViewer();
            }
        }

        // ───────────────────────────── 遮罩与出错面板 ─────────────────────────────

        private void ShowLoading()
        {
            LoadingTitle.Text = "正在打开 NB 实验室";
            LoadingSubText.Text = BuildSubTitle();

            ErrorPanel.Visibility = Visibility.Collapsed;
            LoadingOverlay.Visibility = Visibility.Visible;
            Web.Visibility = Visibility.Collapsed;
        }

        private void RevealWeb()
        {
            ErrorPanel.Visibility = Visibility.Collapsed;
            LoadingOverlay.Visibility = Visibility.Collapsed;
            Web.Visibility = Visibility.Visible;
        }

        private void ShowRuntimeMissing()
        {
            ShowError("未检测到 WebView2 运行时",
                "NB 实验室需要 Microsoft Edge WebView2 运行时才能显示网页（Windows 11 通常自带）。\n" +
                "可以点击「下载 WebView2 运行时」安装后重试，或先用系统浏览器打开。",
                runtimeMissing: true, canOpenInBrowser: true);
        }

        private void ShowError(string title, string detail, bool runtimeMissing, bool canOpenInBrowser)
        {
            _awaitingReveal = false;

            ErrorTitle.Text = title;
            ErrorDetail.Text = detail ?? string.Empty;

            ErrorRuntimeButton.Visibility = runtimeMissing ? Visibility.Visible : Visibility.Collapsed;
            ErrorBrowserButton.Visibility = canOpenInBrowser && !string.IsNullOrEmpty(CurrentFallbackUrl())
                ? Visibility.Visible
                : Visibility.Collapsed;

            LoadingOverlay.Visibility = Visibility.Collapsed;
            Web.Visibility = Visibility.Collapsed;
            ErrorPanel.Visibility = Visibility.Visible;
        }

        private string CurrentFallbackUrl()
        {
            return !string.IsNullOrEmpty(_lastFailedUrl) ? _lastFailedUrl : (_configUrl ?? NBLabLinks.CurrentHomeUrl());
        }

        private void OnRetryClick(object sender, RoutedEventArgs e)
        {
            if (!_webReady || Web.CoreWebView2 == null)
            {
                _ = InitializeAsync();
                return;
            }

            string url = _lastFailedUrl ?? _configUrl ?? NBLabLinks.CurrentHomeUrl();
            if (!string.IsNullOrEmpty(url))
                NavigateTo(url, true);
        }

        private void OnOpenInBrowserClick(object sender, RoutedEventArgs e)
        {
            OpenExternal(CurrentFallbackUrl());
            ExitViewer();
        }

        private void OnDownloadRuntimeClick(object sender, RoutedEventArgs e)
        {
            OpenExternal("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
        }

        /// <summary>出错面板 / 停靠栏上的「退出」：收起全屏回到宿主，网页内容保留在内存里。</summary>
        private void OnExitClick(object sender, RoutedEventArgs e)
        {
            ExitViewer();
        }

        /// <summary>
        /// Esc：收起全屏（内容保留）。焦点在网页里时由注入脚本发 nblab:escape，
        /// 焦点在停靠栏按钮上时走这里——WebView2 是子 HWND，两种情况不会重复触发。
        /// </summary>
        private void OnWindowKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape) return;

            e.Handled = true;
            ExitViewer();
        }

        private void OpenExternal(string url)
        {
            if (string.IsNullOrEmpty(url)) return;

            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                _plugin.LogError("打开系统浏览器失败", ex);
            }
        }

        // ───────────────────────────── 底部停靠栏 ─────────────────────────────

        private void OnBackClick(object sender, RoutedEventArgs e)
        {
            GoBack();
        }

        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            ReloadPage();
        }

        /// <summary>停靠栏上点「初中 / 高中」：立即保存配置并切换网页。</summary>
        private void OnStageClick(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement element) return;
            string stage = element.Tag as string;
            if (stage != NBLabLinks.StageJunior && stage != NBLabLinks.StageSenior)
            {
                SyncStageToggles(ConfigStore.Current.Stage);
                return;
            }

            if (ConfigStore.Current.Stage == stage)
            {
                SyncStageToggles(stage);
                FocusPage();
                return;
            }

            _plugin.Log("通过控制栏切换学段：" + NBLabLinks.StageLabel(stage));
            ConfigStore.SetStage(stage);
            SyncStageToggles(stage);
            FocusPage();
        }

        private void SyncStageToggles(string stage)
        {
            JuniorToggle.IsChecked = stage == NBLabLinks.StageJunior;
            SeniorToggle.IsChecked = stage == NBLabLinks.StageSenior;
        }

        private void OnSettingsClick(object sender, RoutedEventArgs e)
        {
            _plugin.ShowViewerSettings(this);
        }

        // ───────────────────────────── 对外操作 ─────────────────────────────

        /// <summary>从设置窗口返回 / 再次点工具栏按钮时回到全屏。窗口只是被收起时原样恢复，内容不重载。</summary>
        public void ActivateViewer()
        {
            if (_closing) return;

            try
            {
                if (!IsVisible)
                {
                    Show();
                    ApplyFullscreenBounds();
                }

                Activate();
                Topmost = true;

                // 上次是初始化失败收起的：重新打开时自动再试一次
                if (_loadedOnce && !_webReady && !_initRunning)
                {
                    _ = InitializeAsync();
                }
                else
                {
                    FocusPage();
                }
            }
            catch
            {
                // 忽略
            }
        }

        public void FocusPage()
        {
            try
            {
                if (IsActive) Activate();
                Web.Focus();
            }
            catch
            {
                // 忽略
            }
        }

        public void GoBack()
        {
            try
            {
                if (_webReady && Web.CoreWebView2 != null && Web.CoreWebView2.CanGoBack)
                {
                    Web.CoreWebView2.GoBack();
                    FocusPage();
                }
            }
            catch (Exception ex)
            {
                _plugin.LogError("后退失败", ex);
            }
        }

        public void ReloadPage()
        {
            if (_closing) return;

            try
            {
                if (!_webReady || Web.CoreWebView2 == null)
                {
                    _ = InitializeAsync();
                    return;
                }

                if (ErrorPanel.Visibility == Visibility.Visible)
                {
                    OnRetryClick(this, null);
                    return;
                }

                Web.CoreWebView2.Reload();
                FocusPage();
            }
            catch (Exception ex)
            {
                _plugin.LogError("刷新失败", ex);
            }
        }

        /// <summary>
        /// 「退出」：只收起全屏窗口，网页内容（实验进度、页面状态）原样保留在内存里，
        /// 下次打开继续刚才的位置。软件退出（Shutdown）时才真正释放。
        /// </summary>
        public void ExitViewer()
        {
            if (_closing) return;

            try
            {
                _plugin.Log("退出全屏（网页内容保留，下次打开继续）");
                Hide();
            }
            catch (Exception ex)
            {
                _plugin.LogError("收起全屏失败", ex);
            }
        }

        /// <summary>真正关闭并释放 WebView2（软件退出、清除登录状态前调用）。</summary>
        public void CloseViewer()
        {
            try
            {
                _forceClose = true;
                Close();
            }
            catch
            {
                // 忽略
            }
        }

        /// <summary>配置变化（在设置页改了学段 / 学科，或在停靠栏切换了学段）时立即生效。</summary>
        private void OnConfigChanged()
        {
            if (_closing) return;

            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.BeginInvoke(new Action(OnConfigChanged));
                return;
            }

            SyncStageToggles(ConfigStore.Current.Stage);

            string url = NBLabLinks.CurrentHomeUrl();
            if (string.IsNullOrEmpty(url) || url == _configUrl) return;
            if (!_webReady) return;

            _configUrl = url;
            NavigateTo(url, true);
        }

        // ───────────────────────────── 关闭清理 ─────────────────────────────

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            // 任何关闭请求（Alt+F4、任务栏关闭等）都只收起全屏，网页内容保留在内存里；
            // 只有 CloseViewer()（软件退出 / 清除登录状态）才真正释放。
            if (!_forceClose)
            {
                e.Cancel = true;
                ExitViewer();
                return;
            }

            _closing = true;

            ConfigStore.Changed -= OnConfigChanged;

            // 初始化还没完成时不要调 Dispose：WPF WebView2 在初始化中途被释放可能卡住关闭流程
            if (_webReady)
            {
                try
                {
                    // 释放 WebView2 控件：关闭控制器并让浏览器进程把 Cookie / localStorage 落盘
                    Web.Dispose();
                }
                catch
                {
                    // 忽略
                }
            }
        }
    }
}
