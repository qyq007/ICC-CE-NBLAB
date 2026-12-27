using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICCNBLab.Core;

namespace ICCNBLab.UI
{
    /// <summary>
    /// NB 实验室设置页：学段（初中 / 高中）、学科、登录状态。
    /// 宿主「设置 → 插件 → NB 实验室」和独立设置窗口共用这一个视图。
    /// 所有改动即时保存并通知全屏窗口同步切换。
    /// </summary>
    public partial class SettingsView : UserControl
    {
        private readonly NBLabPlugin _plugin;
        private readonly Palette _palette;

        private bool _loading = true;
        private bool _confirmClear;
        private DispatcherTimer _confirmTimer;

        public SettingsView(Palette palette, NBLabPlugin plugin)
        {
            InitializeComponent();

            _palette = palette ?? Palette.Light();
            _plugin = plugin;

            PaletteApplier.ApplyTo(this, _palette);
            ReloadFromConfig();

            Loaded += (s, e) => ReloadFromConfig();
        }

        /// <summary>从配置同步控件状态（外部改动了学段 / 学科时调用）。</summary>
        public void ReloadFromConfig()
        {
            _loading = true;

            NBLabConfig config = ConfigStore.Current;

            JuniorRadio.IsChecked = config.Stage == NBLabLinks.StageJunior;
            SeniorRadio.IsChecked = config.Stage == NBLabLinks.StageSenior;

            ChemRadio.IsChecked = config.Subject == NBLabLinks.SubjectChemistry;
            PhyRadio.IsChecked = config.Subject == NBLabLinks.SubjectPhysics;
            BioRadio.IsChecked = config.Subject == NBLabLinks.SubjectBiology;

            ProfilePathText.Text = "数据目录：" + ConfigStore.ProfileFolder;
            ProfilePathText.ToolTip = ConfigStore.ProfileFolder;

            _loading = false;
        }

        private string SelectedStage()
        {
            return SeniorRadio.IsChecked == true ? NBLabLinks.StageSenior : NBLabLinks.StageJunior;
        }

        private string SelectedSubject()
        {
            if (PhyRadio.IsChecked == true) return NBLabLinks.SubjectPhysics;
            if (BioRadio.IsChecked == true) return NBLabLinks.SubjectBiology;
            return NBLabLinks.SubjectChemistry;
        }

        private void OnStageChecked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            ApplySelection();
        }

        private void OnSubjectChecked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;
            ApplySelection();
        }

        private void ApplySelection()
        {
            DisarmClear();

            string stage = SelectedStage();
            string subject = SelectedSubject();

            _plugin.ApplySelectionFromSettings(stage, subject);

            SavedStatus.Text = "已保存：" + NBLabLinks.StageLabel(stage) + " · " + NBLabLinks.SubjectLabel(subject);
        }

        private void OnOpenClick(object sender, RoutedEventArgs e)
        {
            SavedStatus.Text = "正在打开 NB 实验室…";
            _plugin.OpenFromSettings();
            SavedStatus.Text = "更改会自动保存";
        }

        // ───────────────────────── 清除登录状态（两步确认） ─────────────────────────

        private void OnClearClick(object sender, RoutedEventArgs e)
        {
            if (!_confirmClear)
            {
                _confirmClear = true;
                ClearButton.Content = "再次点击确认清除";
                ClearStatusText.Text = "将退出当前登录并清除本机缓存，下次打开需要重新登录。";

                _confirmTimer?.Stop();
                _confirmTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
                _confirmTimer.Tick += (s, args) =>
                {
                    _confirmTimer?.Stop();
                    DisarmClear();
                };
                _confirmTimer.Start();
                return;
            }

            DisarmClear();

            bool ok = _plugin.ClearLoginDataFromSettings(out string message);
            ClearStatusText.Text = message;
            ClearStatusText.Foreground = ok
                ? (System.Windows.Media.Brush)Resources["SuccessBrush"]
                : (System.Windows.Media.Brush)Resources["DangerBrush"];
        }

        private void DisarmClear()
        {
            _confirmTimer?.Stop();
            _confirmTimer = null;

            if (!_confirmClear) return;
            _confirmClear = false;
            ClearButton.Content = "清除登录状态";
        }
    }
}
