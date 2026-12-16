using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Whiteboard.App
{
    public partial class TutorClassroomReviewWindow : Window
    {
        private readonly TutorTranscriptDocument _document;
        private readonly Action<TutorTranscriptDocument> _insertToWhiteboard;
        private readonly string _customTitle;

        internal TutorClassroomReviewWindow(
            TutorTranscriptDocument document,
            Action<TutorTranscriptDocument> insertToWhiteboard = null,
            string customTitle = null)
        {
            _document = document ?? throw new ArgumentNullException(nameof(document));
            _insertToWhiteboard = insertToWhiteboard;
            _customTitle = customTitle;
            InitializeComponent();
            Loaded += (s, e) => WindowDockLayoutHelper.ClampDialogToWorkArea(this, Owner);
            PinToBoardButton.Visibility = _insertToWhiteboard != null ? Visibility.Visible : Visibility.Collapsed;
            PopulateDashboard();
        }

        private void PopulateDashboard()
        {
            if (!string.IsNullOrWhiteSpace(_customTitle))
            {
                Title = _customTitle;
                ReviewTitleText.Text = _customTitle;
            }
            ReviewMetaText.Text = $"场景：{_document.ScenarioLabel}   |   难度：{_document.DifficultyLabel}   |   外教：{_document.TutorName}";
            ReviewDateText.Text = _document.ExportedAt.ToString("yyyy-MM-dd HH:mm");

            KpiTurnsText.Text = $"{_document.Turns.Count} 轮";
            KpiStarsText.Text = $"{_document.EnergyStars} ⭐";
            KpiAvgScoreText.Text = _document.AveragePronunciationScore.HasValue
                ? $"{_document.AveragePronunciationScore.Value:F1} 分"
                : "暂无";
            KpiGrammarText.Text = $"{_document.GrammarCorrectionCount} 处";

            PopulateStudentLeaderboard();
            PopulateGrammarAnalysis();
            PopulateWeakWords();
        }

        private void PopulateStudentLeaderboard()
        {
            PodiumTopThreeGrid.Children.Clear();
            StudentRankingPanel.Children.Clear();

            List<TutorStudentAnalytics> students = _document.BuildStudentLeaderboard();
            if (students.Count == 0)
            {
                PodiumTopThreeGrid.Visibility = Visibility.Collapsed;
                StudentRankingPanel.Children.Add(new TextBlock
                {
                    Text = "本节课暂无学生发言或跟读评分记录。",
                    FontSize = 13,
                    Foreground = Brushes.SlateGray
                });
                return;
            }

            if (students.Count >= 2)
            {
                PodiumTopThreeGrid.Visibility = Visibility.Visible;
                var topThree = students.Take(3).ToList();
                string[] medals = { "🥇 冠军", "🥈 亚军", "🥉 季军" };
                Color[] bgColors =
                {
                    Color.FromRgb(254, 249, 195),
                    Color.FromRgb(241, 245, 249),
                    Color.FromRgb(255, 237, 213)
                };
                Color[] borderColors =
                {
                    Color.FromRgb(250, 204, 21),
                    Color.FromRgb(203, 213, 225),
                    Color.FromRgb(253, 186, 116)
                };
                Color[] accentColors =
                {
                    Color.FromRgb(161, 98, 7),
                    Color.FromRgb(51, 65, 85),
                    Color.FromRgb(194, 65, 12)
                };

                for (int i = 0; i < topThree.Count; i++)
                {
                    TutorStudentAnalytics s = topThree[i];
                    string scoreText = s.AveragePronunciationScore.HasValue
                        ? $"{s.AveragePronunciationScore.Value:F1} 分"
                        : $"{s.TurnCount} 轮发言";
                    var card = new Border
                    {
                        Background = new SolidColorBrush(bgColors[i]),
                        BorderBrush = new SolidColorBrush(borderColors[i]),
                        BorderThickness = new Thickness(1.6),
                        CornerRadius = new CornerRadius(14),
                        Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(4, 0, 4, 0)
                    };
                    var st = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
                    st.Children.Add(new TextBlock
                    {
                        Text = medals[i],
                        FontSize = 13,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(accentColors[i]),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    st.Children.Add(new TextBlock
                    {
                        Text = s.StudentName,
                        FontSize = 17,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                        HorizontalAlignment = HorizontalAlignment.Center,
                        Margin = new Thickness(0, 4, 0, 2)
                    });
                    st.Children.Add(new TextBlock
                    {
                        Text = scoreText,
                        FontSize = 15,
                        FontWeight = FontWeights.Bold,
                        Foreground = new SolidColorBrush(accentColors[i]),
                        HorizontalAlignment = HorizontalAlignment.Center
                    });
                    card.Child = st;
                    PodiumTopThreeGrid.Children.Add(card);
                }
            }
            else
            {
                PodiumTopThreeGrid.Visibility = Visibility.Collapsed;
            }

            int rank = 1;
            foreach (TutorStudentAnalytics s in students)
            {
                double scoreBarVal = s.AveragePronunciationScore ?? Math.Min(100.0, s.TurnCount * 20.0);
                string detail = s.AveragePronunciationScore.HasValue
                    ? $"发言 {s.TurnCount} 轮 · 跟读 {s.PracticeCount} 次 · 平均 {s.AveragePronunciationScore.Value:F1} 分"
                    : $"发言 {s.TurnCount} 轮 · 语法润色 {s.GrammarMistakeCount} 处";
                StudentRankingPanel.Children.Add(BuildProgressRow(
                    $"#{rank} {s.StudentName}",
                    scoreBarVal,
                    detail,
                    s.AveragePronunciationScore >= 85 ? Color.FromRgb(22, 163, 74)
                        : (s.AveragePronunciationScore >= 60 ? Color.FromRgb(37, 99, 235) : Color.FromRgb(217, 119, 6))));
                rank++;
            }
        }

        private void PopulateGrammarAnalysis()
        {
            GrammarBarsPanel.Children.Clear();
            GrammarExamplesPanel.Children.Clear();

            Dictionary<string, int> cats = _document.BuildGrammarCategoryCounts();
            if (cats.Count == 0)
            {
                GrammarBarsPanel.Children.Add(new TextBlock
                {
                    Text = "🌟 本节课语法表达准确流畅，没有高频语法错句！",
                    FontSize = 13.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61))
                });
                return;
            }

            int maxCount = Math.Max(1, cats.Values.Max());
            foreach (KeyValuePair<string, int> kv in cats.OrderByDescending(k => k.Value))
            {
                double pct = (double)kv.Value / maxCount * 100.0;
                GrammarBarsPanel.Children.Add(BuildProgressRow(
                    kv.Key, pct, $"{kv.Value} 次", Color.FromRgb(217, 119, 6)));
            }

            var examples = _document.Turns
                .Where(t => t.GrammarCorrections != null && t.GrammarCorrections.Count > 0)
                .Take(5)
                .ToList();
            foreach (TutorTranscriptTurn t in examples)
            {
                var box = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(255, 251, 235)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(253, 230, 138)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(10, 6, 10, 6),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                var st = new StackPanel();
                st.Children.Add(new TextBlock
                {
                    Text = $"原句：{t.Text}   →   地道建议：{t.GrammarCorrectedText}",
                    FontSize = 13,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Color.FromRgb(146, 64, 14)),
                    TextWrapping = TextWrapping.Wrap
                });
                TutorTranscriptGrammarItem first = t.GrammarCorrections[0];
                if (!string.IsNullOrWhiteSpace(first.Explanation))
                {
                    st.Children.Add(new TextBlock
                    {
                        Text = $"[{first.Category}] {first.Explanation}",
                        FontSize = 12,
                        Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139)),
                        TextWrapping = TextWrapping.Wrap,
                        Margin = new Thickness(0, 2, 0, 0)
                    });
                }
                box.Child = st;
                GrammarExamplesPanel.Children.Add(box);
            }
        }

        private void PopulateWeakWords()
        {
            WeakWordsWrapPanel.Children.Clear();
            List<string> weakWords = _document.CollectAllWeakWords();
            if (weakWords.Count == 0)
            {
                WeakWordsWrapPanel.Children.Add(new TextBlock
                {
                    Text = "🌟 本节课暂无明显发音薄弱词，全班发音都很棒！",
                    FontSize = 13.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(21, 128, 61))
                });
                return;
            }

            foreach (string word in weakWords.Take(20))
            {
                WeakWordsWrapPanel.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(255, 241, 242)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(253, 164, 175)),
                    BorderThickness = new Thickness(1.2),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(10, 4, 10, 4),
                    Margin = new Thickness(0, 0, 8, 8),
                    Child = new TextBlock
                    {
                        Text = word,
                        FontSize = 13.5,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = new SolidColorBrush(Color.FromRgb(190, 18, 60))
                    }
                });
            }
        }

        private static UIElement BuildProgressRow(string leftLabel, double percent, string rightText, Color fillColor)
        {
            double clamped = Math.Max(2.0, Math.Min(100.0, percent));
            var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var name = new TextBlock
            {
                Text = leftLabel,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(name, 0);
            grid.Children.Add(name);

            var track = new Border
            {
                Height = 10,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                Margin = new Thickness(8, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            var fillGrid = new Grid();
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(clamped, GridUnitType.Star) });
            fillGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 100.0 - clamped), GridUnitType.Star) });
            var fill = new Border
            {
                Background = new SolidColorBrush(fillColor),
                CornerRadius = new CornerRadius(5)
            };
            Grid.SetColumn(fill, 0);
            fillGrid.Children.Add(fill);
            track.Child = fillGrid;
            Grid.SetColumn(track, 1);
            grid.Children.Add(track);

            var detail = new TextBlock
            {
                Text = rightText,
                FontSize = 12.5,
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(detail, 2);
            grid.Children.Add(detail);

            return grid;
        }

        private void PinToBoardButton_Click(object sender, RoutedEventArgs e)
        {
            if (_insertToWhiteboard == null) return;
            _insertToWhiteboard(_document);
            FooterStatusText.Text = "📌 已汇总学情复盘卡片到当前白板页！";
        }

        private void ExportWorksheetButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出可打印课后巩固练习单（Word .docx）",
                FileName = $"英语课后巩固练习单_{DateTime.Now:yyyyMMdd}.docx",
                DefaultExt = ".docx",
                Filter = "Word 练习单 (*.docx)|*.docx"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                TutorTranscriptCodec.ExportPrintableWorksheetDocx(_document, dialog.FileName);
                FooterStatusText.Text = $"📝 已生成练习单：{Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                FooterStatusText.Text = "导出失败：" + ex.Message;
            }
        }

        private void ExportReportButton_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog
            {
                Title = "导出完整课堂学情报告（Word .docx）",
                FileName = $"AI英语外教报告_{DateTime.Now:yyyyMMdd_HHmm}.docx",
                DefaultExt = ".docx",
                Filter = "Word 报告 (*.docx)|*.docx|纯文本 (*.txt)|*.txt|结构化归档 (*.json)|*.json"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                TutorTranscriptCodec.ExportToFile(_document, dialog.FileName);
                FooterStatusText.Text = $"💾 已导出完整报告：{Path.GetFileName(dialog.FileName)}";
            }
            catch (Exception ex)
            {
                FooterStatusText.Text = "导出失败：" + ex.Message;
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
