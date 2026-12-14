using System;
using System.Linq;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Input;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class WordDictationWindow : Window
    {
        private readonly BoardPoemPractice _practice;
        private readonly SpeechSynthesizer _speech;
        private readonly bool _hasChineseVoice;
        private int _index;
        private int _correct;
        private bool _answered;

        public WordDictationWindow(BoardPoemPractice practice)
        {
            InitializeComponent();
            _practice = practice ?? throw new ArgumentNullException(nameof(practice));
            _practice.Validate();
            _speech = new SpeechSynthesizer();
            _hasChineseVoice = _speech.GetInstalledVoices().Any(voice => voice.Enabled &&
                voice.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
            VoiceStatusText.Text = _hasChineseVoice
                ? "使用本机中文语音离线朗读。也可由教师读出词语。"
                : "本机没有可用中文语音，请由教师朗读词语。";
            ReadWordButton.IsEnabled = _hasChineseVoice;
            HeadingText.Text = string.IsNullOrWhiteSpace(_practice.Title)
                ? "词语听写" : _practice.Title + " · 词语听写";
            Closed += (sender, args) =>
            {
                _speech.SpeakAsyncCancelAll();
                _speech.Dispose();
            };
            UpdateQuestion();
        }

        private void ReadWord_Click(object sender, RoutedEventArgs e)
        {
            if (!_hasChineseVoice || _index >= _practice.DictationWords.Count) return;
            _speech.SpeakAsyncCancelAll();
            _speech.SelectVoiceByHints(VoiceGender.NotSet, VoiceAge.NotSet, 0,
                _speech.GetInstalledVoices().First(voice => voice.Enabled &&
                    voice.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)).VoiceInfo.Culture);
            _speech.SpeakAsync(_practice.DictationWords[_index]);
        }

        private void CheckAnswer_Click(object sender, RoutedEventArgs e)
        {
            if (_answered) return;
            string answer = AnswerTextBox.Text.Trim();
            if (string.IsNullOrWhiteSpace(answer))
            {
                FeedbackText.Text = "请先输入听写内容。";
                FeedbackText.Foreground = Brush("#FFC07A20");
                return;
            }

            string expected = _practice.DictationWords[_index];
            bool matches = string.Equals(answer, expected, StringComparison.Ordinal);
            if (matches) _correct++;
            _answered = true;
            FeedbackText.Text = matches ? "正确" : "正确词语是“" + expected + "”";
            FeedbackText.Foreground = Brush(matches ? "#FF298A52" : "#FFC04444");
            ScoreText.Text = "已答对 " + _correct + " / " + _practice.DictationWords.Count;
            CheckAnswerButton.IsEnabled = false;
            AnswerTextBox.IsEnabled = false;
            NextWordButton.IsEnabled = true;
            NextWordButton.Content = _index + 1 == _practice.DictationWords.Count ? "完成" : "下一词";
        }

        private void NextWord_Click(object sender, RoutedEventArgs e)
        {
            if (!_answered) return;
            if (_index + 1 >= _practice.DictationWords.Count)
            {
                FeedbackText.Text = "听写完成，答对 " + _correct + " / " + _practice.DictationWords.Count + " 个词语。";
                NextWordButton.IsEnabled = false;
                NextWordButton.Content = "完成";
                return;
            }

            _index++;
            _answered = false;
            UpdateQuestion();
        }

        private void Answer_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (_answered) NextWord_Click(sender, e);
            else CheckAnswer_Click(sender, e);
        }

        private void UpdateQuestion()
        {
            PromptText.Text = "请听写第 " + (_index + 1) + " 个词语";
            ProgressText.Text = (_index + 1) + " / " + _practice.DictationWords.Count;
            AnswerTextBox.Clear();
            AnswerTextBox.IsEnabled = true;
            CheckAnswerButton.IsEnabled = true;
            NextWordButton.IsEnabled = false;
            NextWordButton.Content = "下一词";
            FeedbackText.Text = string.Empty;
            ScoreText.Text = "当前正确 " + _correct + " 个";
            AnswerTextBox.Focus();
        }

        private static System.Windows.Media.Brush Brush(string value) =>
            new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)
                System.Windows.Media.ColorConverter.ConvertFromString(value));
    }
}
