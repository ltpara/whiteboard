using System.Windows;

namespace Whiteboard.App
{
    internal enum TeachingExitChoice { Cancel, Discard, KeepInk, KeepTransforms, KeepAll, SaveCopy }

    internal partial class TeachingExitDialog : Window
    {
        internal TeachingExitChoice Choice { get; private set; }

        internal TeachingExitDialog(int inkCount, int transformCount, bool temporaryResources = false)
        {
            InitializeComponent();
            if (temporaryResources)
            {
                Height = 355;
                SaveCopyHint.Text = "临时页、临时页笔迹、课堂插图和教具副本只会保存在另存的课堂记录中。应用到原稿时会跳过这些内容。";
            }
            WindowSizing.FitOnFirstShow(this);
            InkCheck.Content = $"课堂批注（{inkCount} 笔）";
            TransformCheck.Content = $"对象位置、尺寸及旋转（{transformCount} 个）";
            InkCheck.IsChecked = InkCheck.IsEnabled = inkCount > 0;
            TransformCheck.IsChecked = TransformCheck.IsEnabled = transformCount > 0;
            UpdateApplyButton();
        }

        private void Selection_Click(object sender, RoutedEventArgs e) => UpdateApplyButton();

        private void UpdateApplyButton()
        {
            ApplyButton.IsEnabled = InkCheck.IsChecked == true || TransformCheck.IsChecked == true;
        }

        private void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (!ApplyButton.IsEnabled) return;
            Choice = InkCheck.IsChecked == true
                ? (TransformCheck.IsChecked == true ? TeachingExitChoice.KeepAll : TeachingExitChoice.KeepInk)
                : TeachingExitChoice.KeepTransforms;
            DialogResult = true;
        }

        private void Discard_Click(object sender, RoutedEventArgs e)
        {
            Choice = TeachingExitChoice.Discard;
            DialogResult = true;
        }

        private void SaveCopy_Click(object sender, RoutedEventArgs e)
        {
            Choice = TeachingExitChoice.SaveCopy;
            DialogResult = true;
        }
    }
}
