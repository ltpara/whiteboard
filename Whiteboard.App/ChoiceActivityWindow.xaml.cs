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
        private readonly BoardChoiceActivity _activity;
        private readonly Random _random = new Random();
        private readonly List<Button> _optionButtons = new List<Button>();
        private int _questionIndex;
        private int _correctCount;
        private bool _answered;

        public ChoiceActivityWindow(BoardChoiceActivity activity)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _activity = activity ?? throw new ArgumentNullException(nameof(activity));
            ShowQuestion();
        }

        private BoardChoiceQuestion CurrentQuestion => _activity.Questions[_questionIndex];

        private void ShowQuestion()
        {
            _answered = false;
            _optionButtons.Clear();
            OptionsPanel.Children.Clear();
            FeedbackText.Text = string.Empty;
            FeedbackText.Foreground = (Brush)FindResource("SecondaryTextBrush");
            QuestionText.Text = CurrentQuestion.Prompt;
            ProgressText.Text = "第 " + (_questionIndex + 1) + " / " + _activity.Questions.Count + " 题";
            ScoreText.Text = "答对 " + _correctCount + " 题";
            NextButton.Content = _questionIndex == _activity.Questions.Count - 1 ? "完成" : "下一题";
            NextButton.IsEnabled = false;

            foreach (BoardChoiceOption option in CurrentQuestion.Options.OrderBy(_ => _random.Next()))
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
        }

        private void ChooseOption(string optionId)
        {
            if (_answered) return;
            _answered = true;
            bool correct = optionId == CurrentQuestion.CorrectOptionId;
            if (correct) _correctCount++;
            FeedbackText.Text = correct ? "回答正确" : "再接再厉。正确答案是：" +
                CurrentQuestion.Options.First(option => option.Id == CurrentQuestion.CorrectOptionId).Text;
            FeedbackText.Foreground = correct
                ? new SolidColorBrush(Color.FromRgb(31, 143, 93))
                : new SolidColorBrush(Color.FromRgb(196, 78, 78));

            foreach (Button button in _optionButtons)
            {
                button.IsEnabled = false;
                string buttonOptionId = button.Tag as string;
                BoardChoiceOption selectedOption = CurrentQuestion.Options.FirstOrDefault(option => option.Id == buttonOptionId);
                if (selectedOption?.Id == CurrentQuestion.CorrectOptionId)
                {
                    button.Background = new SolidColorBrush(Color.FromRgb(218, 242, 226));
                    button.BorderBrush = new SolidColorBrush(Color.FromRgb(120, 194, 145));
                }
                else if (selectedOption?.Id == optionId && !correct)
                {
                    button.Background = new SolidColorBrush(Color.FromRgb(255, 231, 231));
                    button.BorderBrush = new SolidColorBrush(Color.FromRgb(226, 154, 154));
                }
            }
            ScoreText.Text = "答对 " + _correctCount + " 题";
            NextButton.IsEnabled = true;
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (!_answered) return;
            if (_questionIndex + 1 < _activity.Questions.Count)
            {
                _questionIndex++;
                ShowQuestion();
                return;
            }

            ProgressText.Text = "活动已完成";
            QuestionText.Text = "本次答对 " + _correctCount + " / " + _activity.Questions.Count + " 题";
            OptionsPanel.Children.Clear();
            FeedbackText.Text = "可以重新开始，再挑战一次。";
            NextButton.IsEnabled = false;
        }

        private void Restart_Click(object sender, RoutedEventArgs e)
        {
            _questionIndex = 0;
            _correctCount = 0;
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
