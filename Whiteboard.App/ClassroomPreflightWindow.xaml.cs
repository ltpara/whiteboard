using ClassroomAi.Core.Feedback;
using ClassroomAi.Core.Translation;
using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Whiteboard.App
{
    public partial class ClassroomPreflightWindow : Window
    {
        private readonly string _modelRoot;
        private readonly string _appBaseDirectory;
        private readonly Func<OpenAiCompatibleTranslationOptions> _onlineApiProvider;
        private readonly Func<AzurePronunciationOptions> _azurePronunciationProvider;
        private readonly Func<bool> _useDedicatedHunyuanProvider;
        private CancellationTokenSource _cts;
        private ClassroomPreflightReport _lastReport;

        internal ClassroomPreflightWindow(
            string modelRoot,
            string appBaseDirectory,
            Func<OpenAiCompatibleTranslationOptions> onlineApiProvider = null,
            Func<AzurePronunciationOptions> azurePronunciationProvider = null,
            Func<bool> useDedicatedHunyuanProvider = null)
        {
            _modelRoot = modelRoot ?? string.Empty;
            _appBaseDirectory = string.IsNullOrWhiteSpace(appBaseDirectory)
                ? AppDomain.CurrentDomain.BaseDirectory
                : appBaseDirectory;
            _onlineApiProvider = onlineApiProvider;
            _azurePronunciationProvider = azurePronunciationProvider;
            _useDedicatedHunyuanProvider = useDedicatedHunyuanProvider;
            InitializeComponent();
            Loaded += (s, e) =>
            {
                WindowDockLayoutHelper.ClampDialogToWorkArea(this, Owner);
                _ = RunCheckAsync();
            };
            Closed += (s, e) =>
            {
                _cts?.Cancel();
                _cts?.Dispose();
            };
        }

        internal async Task RunCheckAsync(bool skipNetworkProbe = false)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            var cts = new CancellationTokenSource();
            _cts = cts;

            RerunButton.IsEnabled = false;
            CopyReportButton.IsEnabled = false;
            SummaryTitleText.Text = "🩺 正在进行一键课堂体检…";
            SummarySubtitleText.Text = "正在检测麦克风、语音识别/合成、外教引擎、发音模型与图片 OCR…";
            SummaryBanner.Background = new SolidColorBrush(Color.FromRgb(29, 78, 216));
            CheckItemsPanel.Children.Clear();

            try
            {
                ClassroomPreflightReport report = await ClassroomPreflightService.RunAsync(
                    _modelRoot,
                    _appBaseDirectory,
                    _onlineApiProvider?.Invoke(),
                    _azurePronunciationProvider?.Invoke(),
                    cts.Token,
                    skipNetworkProbe,
                    _useDedicatedHunyuanProvider?.Invoke() ?? false);

                if (cts.IsCancellationRequested) return;
                _lastReport = report;
                RenderReport(report);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                SummaryTitleText.Text = "⚠️ 体检执行异常";
                SummarySubtitleText.Text = ex.Message;
                SummaryBanner.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
            }
            finally
            {
                RerunButton.IsEnabled = true;
                CopyReportButton.IsEnabled = _lastReport != null;
            }
        }

        private void RenderReport(ClassroomPreflightReport report)
        {
            SummaryTimeText.Text = $"耗时 {report.Elapsed.TotalMilliseconds:F0} ms";
            switch (report.OverallSeverity)
            {
                case PreflightSeverity.Ready:
                    SummaryBanner.Background = new SolidColorBrush(Color.FromRgb(22, 163, 74));
                    SummaryTitleText.Text = "🎉 课堂全部就绪，可以安心上台！";
                    SummarySubtitleText.Text = $"全部 {report.ReadyCount} 项核心设备、离线模型与教学组件均通过检测。";
                    break;
                case PreflightSeverity.Degraded:
                    SummaryBanner.Background = new SolidColorBrush(Color.FromRgb(217, 119, 6));
                    SummaryTitleText.Text = "⚡ 核心可用（部分组件处于降级或在线模式）";
                    SummarySubtitleText.Text = $"就绪 {report.ReadyCount} 项 · 降级可用 {report.DegradedCount} 项 · 缺失 {report.MissingCount} 项";
                    break;
                default:
                    SummaryBanner.Background = new SolidColorBrush(Color.FromRgb(225, 29, 72));
                    SummaryTitleText.Text = "⚠️ 发现缺失项，建议按提示补齐后再离线演示";
                    SummarySubtitleText.Text = $"就绪 {report.ReadyCount} 项 · 降级可用 {report.DegradedCount} 项 · 缺失 {report.MissingCount} 项";
                    break;
            }

            CheckItemsPanel.Children.Clear();
            foreach (PreflightCheckItem item in report.Items)
            {
                Color bg;
                Color border;
                Color badgeBg;
                string badgeText;
                switch (item.Severity)
                {
                    case PreflightSeverity.Ready:
                        bg = Color.FromRgb(240, 253, 244);
                        border = Color.FromRgb(187, 247, 208);
                        badgeBg = Color.FromRgb(22, 163, 74);
                        badgeText = "✅ 就绪";
                        break;
                    case PreflightSeverity.Degraded:
                        bg = Color.FromRgb(255, 251, 235);
                        border = Color.FromRgb(253, 230, 138);
                        badgeBg = Color.FromRgb(217, 119, 6);
                        badgeText = "⚠️ 降级";
                        break;
                    default:
                        bg = Color.FromRgb(255, 241, 242);
                        border = Color.FromRgb(254, 205, 211);
                        badgeBg = Color.FromRgb(225, 29, 72);
                        badgeText = "❌ 缺失";
                        break;
                }

                var card = new Border
                {
                    Background = new SolidColorBrush(bg),
                    BorderBrush = new SolidColorBrush(border),
                    BorderThickness = new Thickness(1.3),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 10, 14, 10),
                    Margin = new Thickness(0, 0, 0, 9)
                };
                var stack = new StackPanel();
                var header = new DockPanel { LastChildFill = true };
                var badge = new Border
                {
                    Background = new SolidColorBrush(badgeBg),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(8, 2, 8, 2),
                    VerticalAlignment = VerticalAlignment.Center
                };
                badge.Child = new TextBlock
                {
                    Text = badgeText,
                    FontSize = 11.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                };
                DockPanel.SetDock(badge, Dock.Right);
                header.Children.Add(badge);
                header.Children.Add(new TextBlock
                {
                    Text = item.Name,
                    FontSize = 14,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                    VerticalAlignment = VerticalAlignment.Center
                });
                stack.Children.Add(header);

                stack.Children.Add(new TextBlock
                {
                    Text = item.Summary,
                    FontSize = 12.8,
                    Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 4, 0, 0)
                });
                if (!string.IsNullOrWhiteSpace(item.ActionHint))
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = "💡 " + item.ActionHint,
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 3, 0, 0)
                    });
                }

                card.Child = stack;
                CheckItemsPanel.Children.Add(card);
            }
        }

        private void RerunButton_Click(object sender, RoutedEventArgs e)
        {
            _ = RunCheckAsync();
        }

        private void CopyReportButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lastReport == null) return;
            try
            {
                Clipboard.SetText(_lastReport.FormatReportText());
                FooterHintText.Text = "✅ 已复制课堂体检报告到剪贴板。";
            }
            catch
            {
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        }
    }
}
