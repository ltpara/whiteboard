using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MatchActivityEditorWindow : Window
    {
        private const int MaximumPairCount = 12;
        private readonly List<PairInput> _inputs = new List<PairInput>();
        private readonly bool _hasExistingActivity;

        public MatchActivityEditorWindow(BoardMatchActivity activity)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _hasExistingActivity = activity != null;
            ClassroomActivitySettings.Load(Theme, ShowTime, activity?.Theme ?? 0, activity?.ShowTime ?? true);
            if (activity != null && activity.Pairs != null)
            {
                foreach (BoardMatchPair pair in activity.Pairs)
                    AddPair(pair.Id, pair.Prompt, pair.Answer);
            }

            while (_inputs.Count < 2)
                AddPair(null, string.Empty, string.Empty);
            RefreshRows();
        }

        public BoardMatchActivity ResultActivity { get; private set; }
        public bool RemoveActivityRequested { get; private set; }

        private void AddPair_Click(object sender, RoutedEventArgs e)
        {
            if (_inputs.Count >= MaximumPairCount) return;
            AddPair(null, string.Empty, string.Empty);
            RefreshRows();
            _inputs.Last().PromptBox.Focus();
        }

        private void AddPair(string id, string prompt, string answer)
        {
            var promptBox = new TextBox
            {
                Text = prompt ?? string.Empty,
                Padding = new Thickness(8),
                Margin = new Thickness(4),
                VerticalContentAlignment = VerticalAlignment.Center,
                MaxLength = 200
            };
            var answerBox = new TextBox
            {
                Text = answer ?? string.Empty,
                Padding = new Thickness(8),
                Margin = new Thickness(4),
                VerticalContentAlignment = VerticalAlignment.Center,
                MaxLength = 200
            };
            promptBox.SetResourceReference(FrameworkElement.StyleProperty, "PairTextBox");
            answerBox.SetResourceReference(FrameworkElement.StyleProperty, "PairTextBox");
            var input = new PairInput { Id = id, PromptBox = promptBox, AnswerBox = answerBox };
            _inputs.Add(input);
            PairRowsPanel.Children.Add(CreatePairRow(input));
        }

        private UIElement CreatePairRow(PairInput input)
        {
            var row = new Grid { MinHeight = 52 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) });

            var index = new TextBlock
            {
                Text = (_inputs.IndexOf(input) + 1).ToString(),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = (Brush)FindResource("SecondaryTextBrush")
            };
            input.IndexText = index;
            input.Row = row;
            Grid.SetColumn(index, 0);
            row.Children.Add(index);
            Grid.SetColumn(input.PromptBox, 1);
            row.Children.Add(input.PromptBox);
            Grid.SetColumn(input.AnswerBox, 2);
            row.Children.Add(input.AnswerBox);

            var remove = new Button
            {
                Content = "×",
                FontSize = 20,
                Width = 34,
                Height = 34,
                Margin = new Thickness(4),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)FindResource("SecondaryTextBrush"),
                ToolTip = "删除这一组"
            };
            remove.SetResourceReference(FrameworkElement.StyleProperty, "ToolbarButton");
            remove.Click += (sender, args) =>
            {
                _inputs.Remove(input);
                PairRowsPanel.Children.Remove(input.Row);
                RefreshRows();
            };
            Grid.SetColumn(remove, 3);
            row.Children.Add(remove);
            return row;
        }

        private void RefreshRows()
        {
            for (int index = 0; index < _inputs.Count; index++)
                _inputs[index].IndexText.Text = (index + 1).ToString();
            AddPairButton.IsEnabled = _inputs.Count < MaximumPairCount;
            RemoveActivityButton.IsEnabled = _hasExistingActivity;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var pairs = new List<BoardMatchPair>();
            foreach (PairInput input in _inputs)
            {
                string prompt = (input.PromptBox.Text ?? string.Empty).Trim();
                string answer = (input.AnswerBox.Text ?? string.Empty).Trim();
                if (prompt.Length == 0 && answer.Length == 0) continue;
                if (prompt.Length == 0 || answer.Length == 0)
                {
                    MessageBox.Show(this, "每一组都需要填写题目和对应内容。", "内容不完整",
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                pairs.Add(new BoardMatchPair
                {
                    Id = string.IsNullOrWhiteSpace(input.Id) ? Guid.NewGuid().ToString("N") : input.Id,
                    Prompt = prompt,
                    Answer = answer
                });
            }

            if (pairs.Count < 2)
            {
                MessageBox.Show(this, "请至少填写两组配对内容。", "内容不足",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (pairs.Count > MaximumPairCount)
            {
                MessageBox.Show(this, "一个活动最多可以添加 12 组内容。", "数量超限",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            ResultActivity = new BoardMatchActivity
            {
                Pairs = pairs,
                Theme = ClassroomActivitySettings.ReadTheme(Theme),
                ShowTime = ClassroomActivitySettings.ReadShowTime(ShowTime)
            };
            DialogResult = true;
        }

        private void RemoveActivity_Click(object sender, RoutedEventArgs e)
        {
            RemoveActivityRequested = true;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }

        private sealed class PairInput
        {
            public string Id { get; set; }
            public TextBox PromptBox { get; set; }
            public TextBox AnswerBox { get; set; }
            public TextBlock IndexText { get; set; }
            public Grid Row { get; set; }
        }
    }
}
