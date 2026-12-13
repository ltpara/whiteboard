using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class ChoiceActivityEditorWindow : Window
    {
        private const int MaximumQuestionCount = 50;
        private static readonly string[] OptionLabels = { "A", "B", "C", "D" };
        private readonly List<QuestionInput> _inputs = new List<QuestionInput>();
        private readonly bool _hasExistingActivity;

        public ChoiceActivityEditorWindow(BoardChoiceActivity activity)
        {
            InitializeComponent();
            WindowSizing.FitOnFirstShow(this);
            _hasExistingActivity = activity != null;
            ClassroomActivitySettings.Load(Theme, ShowTime, activity?.Theme ?? 0, activity?.ShowTime ?? true);
            foreach (BoardChoiceQuestion question in activity?.Questions ?? new List<BoardChoiceQuestion>())
                AddQuestion(question);
            if (_inputs.Count == 0) AddQuestion(null);
            RefreshRows();
        }

        public BoardChoiceActivity ResultActivity { get; private set; }
        public bool RemoveActivityRequested { get; private set; }

        private void AddQuestion_Click(object sender, RoutedEventArgs e)
        {
            if (_inputs.Count >= MaximumQuestionCount) return;
            AddQuestion(null);
            RefreshRows();
            _inputs.Last().PromptBox.Focus();
        }

        private void AddQuestion(BoardChoiceQuestion question)
        {
            var input = new QuestionInput
            {
                Id = question?.Id,
                PromptBox = CreateTextBox(question?.Prompt, 2000),
                OptionBoxes = new List<TextBox>(),
                CorrectIndex = question?.Options?.FindIndex(item => item.Id == question.CorrectOptionId) ?? 0
            };
            for (int index = 0; index < OptionLabels.Length; index++)
            {
                BoardChoiceOption option = question != null && question.Options != null && index < question.Options.Count
                    ? question.Options[index] : null;
                input.OptionIds.Add(option?.Id);
                input.OptionBoxes.Add(CreateTextBox(option?.Text, 200));
            }
            input.Card = CreateQuestionCard(input);
            _inputs.Add(input);
            QuestionsPanel.Children.Add(input.Card);
        }

        private TextBox CreateTextBox(string value, int maximumLength)
        {
            var textBox = new TextBox
            {
                Text = value ?? string.Empty,
                MaxLength = maximumLength,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            textBox.SetResourceReference(FrameworkElement.StyleProperty, "ChoiceTextBox");
            return textBox;
        }

        private Border CreateQuestionCard(QuestionInput input)
        {
            var content = new StackPanel();
            var header = new Grid { Margin = new Thickness(6, 3, 4, 5) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            input.IndexText = new TextBlock { FontWeight = FontWeights.SemiBold, FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center };
            header.Children.Add(input.IndexText);
            var remove = new Button
            {
                Content = "删除题目",
                Padding = new Thickness(8, 5, 8, 5),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            remove.SetResourceReference(FrameworkElement.StyleProperty, "ChoiceDangerButton");
            remove.Click += (sender, args) =>
            {
                _inputs.Remove(input);
                QuestionsPanel.Children.Remove(input.Card);
                RefreshRows();
            };
            Grid.SetColumn(remove, 1);
            header.Children.Add(remove);
            content.Children.Add(header);

            var promptLabel = new TextBlock { Text = "题目", Margin = new Thickness(5, 0, 5, 0),
                Foreground = (Brush)FindResource("SecondaryTextBrush"), FontSize = 11.5 };
            content.Children.Add(promptLabel);
            content.Children.Add(input.PromptBox);

            for (int index = 0; index < input.OptionBoxes.Count; index++)
            {
                var optionRow = new Grid();
                optionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38) });
                optionRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var optionLabel = new TextBlock
                {
                    Text = OptionLabels[index],
                    FontWeight = FontWeights.SemiBold,
                    Foreground = (Brush)FindResource("SecondaryTextBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center
                };
                optionRow.Children.Add(optionLabel);
                Grid.SetColumn(input.OptionBoxes[index], 1);
                optionRow.Children.Add(input.OptionBoxes[index]);
                content.Children.Add(optionRow);
            }

            var answerRow = new Grid { Margin = new Thickness(4, 3, 4, 5) };
            answerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(98) });
            answerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var answerLabel = new TextBlock
            {
                Text = "正确答案",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("SecondaryTextBrush")
            };
            answerRow.Children.Add(answerLabel);
            input.CorrectOption.ItemsSource = OptionLabels;
            input.CorrectOption.SelectedIndex = input.CorrectIndex;
            input.CorrectOption.MinHeight = 34;
            Grid.SetColumn(input.CorrectOption, 1);
            answerRow.Children.Add(input.CorrectOption);
            content.Children.Add(answerRow);

            return new Border
            {
                Margin = new Thickness(6),
                Padding = new Thickness(12, 8, 12, 6),
                Background = Brushes.White,
                BorderBrush = (Brush)FindResource("DividerBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Child = content
            };
        }

        private void RefreshRows()
        {
            for (int index = 0; index < _inputs.Count; index++)
                _inputs[index].IndexText.Text = "第 " + (index + 1) + " 题";
            AddQuestionButton.IsEnabled = _inputs.Count < MaximumQuestionCount;
            RemoveActivityButton.IsEnabled = _hasExistingActivity;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var questions = new List<BoardChoiceQuestion>();
            foreach (QuestionInput input in _inputs)
            {
                string prompt = (input.PromptBox.Text ?? string.Empty).Trim();
                string[] optionTexts = input.OptionBoxes.Select(box => (box.Text ?? string.Empty).Trim()).ToArray();
                if (prompt.Length == 0 && optionTexts.All(string.IsNullOrEmpty)) continue;
                if (prompt.Length == 0)
                {
                    ShowValidationError("每道题都需要填写题目。", "题目不完整");
                    return;
                }

                int optionCount = optionTexts.TakeWhile(text => text.Length > 0).Count();
                if (optionCount < 2 || optionTexts.Skip(optionCount).Any(text => text.Length > 0))
                {
                    ShowValidationError("每道题需按 A、B、C、D 的顺序填写 2 到 4 个选项。", "选项不完整");
                    return;
                }

                int correctIndex = input.CorrectOption.SelectedIndex;
                if (correctIndex < 0 || correctIndex >= optionCount)
                {
                    ShowValidationError("正确答案必须对应已填写的选项。", "答案无效");
                    return;
                }

                var options = new List<BoardChoiceOption>();
                for (int index = 0; index < optionCount; index++)
                    options.Add(new BoardChoiceOption
                    {
                        Id = string.IsNullOrWhiteSpace(input.OptionIds[index])
                            ? Guid.NewGuid().ToString("N") : input.OptionIds[index],
                        Text = optionTexts[index]
                    });
                questions.Add(new BoardChoiceQuestion
                {
                    Id = string.IsNullOrWhiteSpace(input.Id) ? Guid.NewGuid().ToString("N") : input.Id,
                    Prompt = prompt,
                    Options = options,
                    CorrectOptionId = options[correctIndex].Id
                });
            }

            if (questions.Count == 0)
            {
                ShowValidationError("请至少填写一道选择题。", "内容不足");
                return;
            }
            ResultActivity = new BoardChoiceActivity
            {
                Questions = questions,
                Theme = ClassroomActivitySettings.ReadTheme(Theme),
                ShowTime = ClassroomActivitySettings.ReadShowTime(ShowTime)
            };
            DialogResult = true;
        }

        private void ShowValidationError(string message, string title)
        {
            MessageBox.Show(this, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void RemoveActivity_Click(object sender, RoutedEventArgs e)
        {
            RemoveActivityRequested = true;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;

        private sealed class QuestionInput
        {
            public string Id { get; set; }
            public TextBox PromptBox { get; set; }
            public List<TextBox> OptionBoxes { get; set; }
            public List<string> OptionIds { get; } = new List<string>();
            public ComboBox CorrectOption { get; } = new ComboBox();
            public int CorrectIndex { get; set; }
            public TextBlock IndexText { get; set; }
            public Border Card { get; set; }
        }
    }
}
