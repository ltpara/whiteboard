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
        private readonly ClassroomActivityUiTimer _timer;
        private readonly Dictionary<string, Button> _promptButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        private readonly Dictionary<string, Button> _answerButtons = new Dictionary<string, Button>(StringComparer.Ordinal);
        private string _selectedPromptId;
        private string _selectedAnswerId;

        public MatchActivityWindow(BoardMatchActivity activity)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _session = new MatchActivitySession(activity);
            _timer = new ClassroomActivityUiTimer(UpdateStatus);
            Closed += (sender, args) => _timer.Dispose();
            BuildRound();
            _timer.Start();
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
                ClassroomActivityDragDrop.EnableSource(button, this, new MatchCardDrag(pairId, true));
                ClassroomActivityDragDrop.EnableTarget(button, payload => HandleCardDrop(pairId, true, payload));
                _promptButtons.Add(pairId, button);
                PromptCardsPanel.Children.Add(button);
            }

            foreach (BoardMatchPair pair in _session.ShuffledAnswers)
            {
                Button button = CreateCard(pair.Answer);
                string pairId = pair.Id;
                button.Click += (sender, args) => SelectAnswer(pairId);
                ClassroomActivityDragDrop.EnableSource(button, this, new MatchCardDrag(pairId, false));
                ClassroomActivityDragDrop.EnableTarget(button, payload => HandleCardDrop(pairId, false, payload));
                _answerButtons.Add(pairId, button);
                AnswerCardsPanel.Children.Add(button);
            }

            RefreshCards();
            UpdateStatus();
        }

        private Button CreateCard(string text)
        {
            var button = new Button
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
                MinHeight = 72,
                Padding = new Thickness(14, 10, 14, 10),
                Margin = new Thickness(5),
                FontSize = 18,
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "MatchCardButton");
            return button;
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
            AttemptMatch(_selectedPromptId, _selectedAnswerId);
        }

        private void HandleCardDrop(string targetPairId, bool targetIsPrompt, object payload)
        {
            if (!(payload is MatchCardDrag dragged)) return;
            if (targetIsPrompt && !dragged.IsPrompt)
                AttemptMatch(targetPairId, dragged.PairId);
            else if (!targetIsPrompt && dragged.IsPrompt)
                AttemptMatch(dragged.PairId, targetPairId);
        }

        private void AttemptMatch(string promptId, string answerId)
        {
            MatchAttemptResult result = _session.TryMatch(promptId, answerId);
            if (result == MatchAttemptResult.AlreadyMatched) return;
            _selectedPromptId = null;
            _selectedAnswerId = null;
            RefreshCards();
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            ClassroomActivityPresentation.ApplyTheme(HeaderPanel, _session.Activity.Theme);
            bool hasFeedback = !string.IsNullOrEmpty(_session.Feedback);
            string status = hasFeedback ? _session.Feedback :
                "已完成 " + _session.CompletedPairCount + " / " + _session.Total + " 组。可点击配对或拖动题目到对应内容。";
            ClassroomActivityPresentation.SetFeedback(StatusText, status, hasFeedback ? _session.Correct : null, true);
            ScoreText.Text = "得分 " + _session.Score + " / " + _session.Total;
            ClockText.Visibility = _session.Activity.ShowTime ? Visibility.Visible : Visibility.Collapsed;
            ClockText.Text = "用时 " + _session.Elapsed.ToString(@"mm\:ss");
            if (_session.Complete) _timer.Stop(); else _timer.Start();
        }

        private void RefreshCards()
        {
            RefreshCardColumn(_promptButtons, _selectedPromptId);
            RefreshCardColumn(_answerButtons, _selectedAnswerId);
        }

        private void RefreshCardColumn(IDictionary<string, Button> buttons, string selectedId)
        {
            foreach (KeyValuePair<string, Button> item in buttons)
            {
                bool matched = _session.IsMatched(item.Key);
                bool selected = item.Key == selectedId;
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

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            Close();
            e.Handled = true;
        }

        internal sealed class MatchCardDrag
        {
            public string PairId { get; }
            public bool IsPrompt { get; }
            public MatchCardDrag(string pairId, bool isPrompt) { PairId = pairId; IsPrompt = isPrompt; }
        }
    }
}
