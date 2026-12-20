using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class WordDictationWindow : Window
    {
        private readonly BoardPoemPractice _practice;
        private readonly SpeechSynthesizer _speech;
        private readonly VoiceInfo _chineseVoice;
        private readonly ILocalSpeechSynthesisService _sharedSpeechSynthesis;
        private readonly IAudioPlaybackService _audioPlayback;
        private readonly bool _useNeuralChineseSpeech;
        private readonly bool _canSpeak;
        private CancellationTokenSource _speakCts;
        private bool _closing;
        private int _index;
        private int _correct;
        private bool _answered;

        public WordDictationWindow(BoardPoemPractice practice)
            : this(practice, null, null, false)
        {
        }

        internal WordDictationWindow(
            BoardPoemPractice practice,
            ILocalSpeechSynthesisService sharedSpeechSynthesis,
            IAudioPlaybackService audioPlayback,
            bool hasNeuralChineseSpeech)
        {
            InitializeComponent();
            _practice = practice ?? throw new ArgumentNullException(nameof(practice));
            _practice.Validate();
            _sharedSpeechSynthesis = sharedSpeechSynthesis;
            _audioPlayback = audioPlayback;
            _useNeuralChineseSpeech = sharedSpeechSynthesis != null && audioPlayback != null && hasNeuralChineseSpeech;
            _speech = new SpeechSynthesizer();
            _chineseVoice = _speech.GetInstalledVoices().Where(voice => voice.Enabled &&
                    voice.VoiceInfo.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
                .Select(voice => voice.VoiceInfo).FirstOrDefault();
            _canSpeak = _useNeuralChineseSpeech || _chineseVoice != null;
            VoiceStatusText.Text = _useNeuralChineseSpeech
                ? "使用离线中文神经语音朗读。也可由教师读出词语。"
                : (_chineseVoice != null
                    ? "使用本机中文语音离线朗读。也可由教师读出词语。"
                    : "本机没有可用中文语音，请由教师朗读词语。");
            ReadWordButton.IsEnabled = _canSpeak;
            HeadingText.Text = string.IsNullOrWhiteSpace(_practice.Title)
                ? "词语听写" : _practice.Title + " · 词语听写";
            Closed += (sender, args) =>
            {
                _closing = true;
                CancelActiveSharedSpeech();
                try { _audioPlayback?.Dispose(); } catch { }
                _speech.SpeakAsyncCancelAll();
                _speech.Dispose();
            };
            UpdateQuestion();
        }

        private void ReadWord_Click(object sender, RoutedEventArgs e)
        {
            if (_closing || _index >= _practice.DictationWords.Count) return;
            string word = _practice.DictationWords[_index];
            if (string.IsNullOrWhiteSpace(word)) return;
            if (_useNeuralChineseSpeech)
            {
                _ = SpeakWithSharedTtsAsync(word);
                return;
            }
            if (_chineseVoice == null) return;
            _speech.SpeakAsyncCancelAll();
            _speech.SelectVoice(_chineseVoice.Name);
            _speech.SpeakAsync(word);
        }

        private void CancelActiveSharedSpeech()
        {
            CancellationTokenSource cts = _speakCts;
            _speakCts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }
            try { _audioPlayback?.Stop(); } catch { }
        }

        private async Task SpeakWithSharedTtsAsync(string word)
        {
            CancelActiveSharedSpeech();
            var cts = new CancellationTokenSource();
            CancellationToken token = cts.Token;
            _speakCts = cts;
            try
            {
                SpeechSynthesisResult result = await _sharedSpeechSynthesis.SynthesizeAsync(word, token);
                if (_closing || token.IsCancellationRequested || result?.Audio == null) return;
                await _audioPlayback.PlayAsync(result.Audio, token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                if (_closing || token.IsCancellationRequested || !ReferenceEquals(_speakCts, cts))
                    return;
                ApplicationLog.Error("Offline neural Chinese TTS failed in WordDictationWindow; falling back to SAPI.", ex);
                if (_chineseVoice != null)
                {
                    _speech.SpeakAsyncCancelAll();
                    _speech.SelectVoice(_chineseVoice.Name);
                    _speech.SpeakAsync(word);
                }
            }
            finally
            {
                if (ReferenceEquals(_speakCts, cts))
                    _speakCts = null;
                try { cts.Dispose(); } catch { }
            }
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
