using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ChoiceActivityWindow : Window
    {
        private readonly ChoiceActivitySession _session;
        private readonly ClassroomActivityUiTimer _timer;
        private readonly Random _random = new Random();
        private readonly List<Button> _optionButtons = new List<Button>();

        public ChoiceActivityWindow(BoardChoiceActivity activity)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _session = new ChoiceActivitySession(activity ?? throw new ArgumentNullException(nameof(activity)), _random);
            _timer = new ClassroomActivityUiTimer(UpdateStatus);
            Closed += (sender, args) => _timer.Dispose();
            ShowQuestion();
            _timer.Start();
        }

        private BoardChoiceQuestion CurrentQuestion => _session.CurrentQuestion;

        private void ShowQuestion()
        {
            _optionButtons.Clear();
            OptionsPanel.Children.Clear();
            QuestionText.Text = CurrentQuestion.Prompt;
            foreach (BoardChoiceOption option in _session.ShuffledOptions)
            {
                string optionId = option.Id;
                var button = new Button
                {
                    Content = option.Text,
                    Tag = option.Id,
                    MinHeight = 64,
                    Margin = new Thickness(5),
                    Padding = new Thickness(16, 12, 16, 12),
                    FontSize = 17,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                };
                button.SetResourceReference(FrameworkElement.StyleProperty, "MatchCardButton");
                button.Click += (sender, args) => ChooseOption(optionId);
                _optionButtons.Add(button);
                OptionsPanel.Children.Add(button);
            }
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            ClassroomActivityPresentation.ApplyTheme(HeaderPanel, _session.Activity.Theme);
            ProgressText.Text = _session.Complete ? "活动已完成" :
                "第 " + (_session.Index + 1) + " / " + _session.Total + " 题";
            ScoreText.Text = "答对 " + _session.Score + " / " + _session.Total + " 题";
            ClockText.Visibility = _session.Activity.ShowTime ? Visibility.Visible : Visibility.Collapsed;
            ClockText.Text = "用时 " + _session.Elapsed.ToString(@"mm\:ss");
            NextButton.Content = _session.Index == _session.Total - 1 ? "完成" : "下一题";
            NextButton.IsEnabled = _session.Answered && !_session.Complete;
            UpdateTimerState();
            ClassroomActivityPresentation.SetFeedback(FeedbackText, _session.Feedback, _session.Correct);
        }

        private void UpdateTimerState()
        {
            if (_session.Answered || _session.Complete) _timer.Stop(); else _timer.Start();
        }

        private void ChooseOption(string optionId)
        {
            if (!_session.Choose(optionId)) return;
            bool correct = _session.Correct == true;
            foreach (Button button in _optionButtons)
            {
                button.IsEnabled = false;
                string buttonOptionId = button.Tag as string;
                BoardChoiceOption option = CurrentQuestion.Options.FirstOrDefault(item => item.Id == buttonOptionId);
                if (option?.Id == CurrentQuestion.CorrectOptionId)
                {
                    button.Background = new SolidColorBrush(Color.FromRgb(218, 242, 226));
                    button.BorderBrush = new SolidColorBrush(Color.FromRgb(120, 194, 145));
                }
                else if (buttonOptionId == optionId && !correct)
                {
                    button.Background = new SolidColorBrush(Color.FromRgb(255, 231, 231));
                    button.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 154, 154));
                }
            }
            UpdateStatus();
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (!_session.Next()) return;
            if (_session.Complete)
            {
                QuestionText.Text = "本次答对 " + _session.Score + " / " + _session.Total + " 题";
                OptionsPanel.Children.Clear();
                _optionButtons.Clear();
                ClassroomActivityPresentation.SetFeedback(FeedbackText, "可以重新开始，再挑战一次。", null);
                UpdateStatus();
                return;
            }
            ShowQuestion();
        }

        private void Restart_Click(object sender, RoutedEventArgs e)
        {
            _session.Restart();
            ShowQuestion();
        }

        private void Window_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Escape) return;
            Close();
            e.Handled = true;
        }
    }
}
