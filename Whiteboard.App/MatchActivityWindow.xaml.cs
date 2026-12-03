using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MatchActivityWindow : Window
    {
        private readonly MatchActivitySession _session;
        private readonly Dictionary<string, Button> _promptButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly Dictionary<string, Button> _answerButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        private string _selectedPromptId;
        private string _selectedAnswerId;

        public MatchActivityWindow(BoardMatchActivity activity)
        {
            InitializeComponent();
            _session = new MatchActivitySession(activity);
            BuildRound();
        }

        private void BuildRound()
        {
            PromptCardsPanel.Children.Clear();
            AnswerCardsPanel.Children.Clear();
            _promptButtons.Clear();
            _answerButtons.Clear();
            _selectedPromptId = null;
            _selectedAnswerId = null;

            foreach (BoardMatchPair pair in _session.Pairs)
            {
                Button button = CreateCard(pair.Prompt);
                string pairId = pair.Id;
                button.Click += (sender, args) => SelectPrompt(pairId);
                _promptButtons.Add(pairId, button);
                PromptCardsPanel.Children.Add(button);
            }

            foreach (BoardMatchPair pair in _session.ShuffledAnswers)
            {
                Button button = CreateCard(pair.Answer);
                string pairId = pair.Id;
                button.Click += (sender, args) => SelectAnswer(pairId);
                _answerButtons.Add(pairId, button);
                AnswerCardsPanel.Children.Add(button);
            }

            StatusText.Text = "已完成 " + _session.CompletedPairCount + " / " + _session.Pairs.Count +
                " 组。选择一项题目，再选右侧对应内容。";
            RefreshCards();
        }

        private static Button CreateCard(string text)
        {
            return new Button
            {
                Content = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4)
                },
                MinHeight = 66,
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(5),
                FontSize = 18,
                Background = Brushes.White,
                Foreground = new SolidColorBrush(Color.FromRgb(32, 39, 51)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(219, 226, 235)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
        }

        private void SelectPrompt(string pairId)
        {
            if (_session.IsMatched(pairId)) return;
            _selectedPromptId = pairId;
            EvaluateSelection();
        }

        private void SelectAnswer(string pairId)
        {
            if (_session.IsMatched(pairId)) return;
            _selectedAnswerId = pairId;
            EvaluateSelection();
        }

        private void EvaluateSelection()
        {
            RefreshCards();
            if (_selectedPromptId == null || _selectedAnswerId == null) return;

            MatchAttemptResult result = _session.TryMatch(_selectedPromptId, _selectedAnswerId);
            if (result == MatchAttemptResult.Correct || result == MatchAttemptResult.Completed)
            {
                if (result == MatchAttemptResult.Completed)
                    StatusText.Text = "全部配对完成！可以重新开始再玩一次。";
                else
                    StatusText.Text = "匹配正确。已完成 " + _session.CompletedPairCount + " / " +
                        _session.Pairs.Count + " 组。";
            }
            else
            {
                StatusText.Text = "这两项不对应，再试一次。已完成 " + _session.CompletedPairCount + " / " +
                    _session.Pairs.Count + " 组。";
            }

            _selectedPromptId = null;
            _selectedAnswerId = null;
            RefreshCards();
        }

        private void RefreshCards()
        {
            RefreshCardColumn(_promptButtons);
            RefreshCardColumn(_answerButtons);
        }

        private void RefreshCardColumn(IDictionary<string, Button> buttons)
        {
            foreach (KeyValuePair<string, Button> item in buttons)
            {
                bool matched = _session.IsMatched(item.Key);
                bool selected = item.Key == _selectedPromptId || item.Key == _selectedAnswerId;
                item.Value.IsEnabled = !matched;
                item.Value.Background = matched
                    ? new SolidColorBrush(Color.FromRgb(218, 242, 226))
                    : selected
                        ? new SolidColorBrush(Color.FromRgb(220, 237, 255))
                        : Brushes.White;
                item.Value.BorderBrush = matched
                    ? new SolidColorBrush(Color.FromRgb(120, 194, 145))
                    : selected
                        ? new SolidColorBrush(Color.FromRgb(40, 120, 208))
                        : new SolidColorBrush(Color.FromRgb(219, 226, 235));
                item.Value.Foreground = matched
                    ? new SolidColorBrush(Color.FromRgb(35, 112, 63))
                    : new SolidColorBrush(Color.FromRgb(32, 39, 51));
            }
        }

        private void Restart_Click(object sender, RoutedEventArgs e)
        {
            _session.Restart();
            BuildRound();
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            Close();
            e.Handled = true;
        }
    }
}
