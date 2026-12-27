using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICCNBLab.Core;

namespace ICCNBLab.UI
{
    /// <summary>
    /// 第一次点开 NB 实验室时的选择弹窗：选学段（初中 / 高中）与学科，
    /// 确认后由插件写入配置，以后不再询问；设置里随时可以改。
    /// </summary>
    public partial class FirstRunDialog : Window
    {
        private bool _loading = true;

        public string SelectedStage { get; private set; } = NBLabLinks.StageJunior;

        public string SelectedSubject { get; private set; } = NBLabLinks.SubjectChemistry;

        public FirstRunDialog(Palette palette) : this(palette, null, null)
        {
        }

        public FirstRunDialog(Palette palette, string initialStage, string initialSubject)
        {
            InitializeComponent();

            PaletteApplier.ApplyTo(this, palette ?? Palette.Light());

            if (initialStage == NBLabLinks.StageJunior || initialStage == NBLabLinks.StageSenior)
                SelectedStage = initialStage;

            if (Array.IndexOf(NBLabLinks.Subjects, initialSubject) >= 0)
                SelectedSubject = initialSubject;

            _loading = true;

            JuniorRadio.IsChecked = SelectedStage == NBLabLinks.StageJunior;
            SeniorRadio.IsChecked = SelectedStage == NBLabLinks.StageSenior;

            ChemRadio.IsChecked = SelectedSubject == NBLabLinks.SubjectChemistry;
            PhyRadio.IsChecked = SelectedSubject == NBLabLinks.SubjectPhysics;
            BioRadio.IsChecked = SelectedSubject == NBLabLinks.SubjectBiology;

            _loading = false;
            UpdateSummary();
        }

        private void OnStageChecked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            if (ReferenceEquals(sender, JuniorRadio))
                SelectedStage = NBLabLinks.StageJunior;
            else if (ReferenceEquals(sender, SeniorRadio))
                SelectedStage = NBLabLinks.StageSenior;

            UpdateSummary();
        }

        private void OnSubjectChecked(object sender, RoutedEventArgs e)
        {
            if (_loading) return;

            if (ReferenceEquals(sender, PhyRadio))
                SelectedSubject = NBLabLinks.SubjectPhysics;
            else if (ReferenceEquals(sender, BioRadio))
                SelectedSubject = NBLabLinks.SubjectBiology;
            else
                SelectedSubject = NBLabLinks.SubjectChemistry;

            UpdateSummary();
        }

        private void UpdateSummary()
        {
            SelectionSummary.Text = "已选择：" + NBLabLinks.StageLabel(SelectedStage) + " · " + NBLabLinks.SubjectLabel(SelectedSubject);
        }

        private void OnEnterClick(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
            {
                try { DragMove(); }
                catch { /* 鼠标已松开时 DragMove 会抛异常，忽略即可 */ }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                e.Handled = true;
            }
        }
    }
}
