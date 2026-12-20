using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class EnglishWordPracticeWindow : Window
    {
        private readonly BoardEnglishPractice _practice;
        private readonly SpeechSynthesizer _speech;
        private readonly VoiceInfo _englishVoice;
        private readonly ILocalSpeechSynthesisService _sharedSpeechSynthesis;
        private readonly IAudioPlaybackService _audioPlayback;
        private readonly bool _useNeuralOrSharedSpeech;
        private CancellationTokenSource _speakCts;
        private bool _closing;
        private int _cardIndex;
        private int _dictationIndex;
        private int _correct;
        private bool _answered;
        private bool _showMeaning;

        public EnglishWordPracticeWindow(BoardEnglishPractice practice)
            : this(practice, null, null, false)
        {
        }

        internal EnglishWordPracticeWindow(
            BoardEnglishPractice practice,
            ILocalSpeechSynthesisService sharedSpeechSynthesis,
            IAudioPlaybackService audioPlayback,
            bool hasNeuralSpeechModel)
        {
            InitializeComponent();
            _practice = practice ?? throw new ArgumentNullException(nameof(practice));
            _practice.Validate();
            _sharedSpeechSynthesis = sharedSpeechSynthesis;
            _audioPlayback = audioPlayback;
            _useNeuralOrSharedSpeech = sharedSpeechSynthesis != null && audioPlayback != null && hasNeuralSpeechModel;

            _speech = new SpeechSynthesizer();
            _englishVoice = _speech.GetInstalledVoices().Where(voice => voice.Enabled &&
                    voice.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                .Select(voice => voice.VoiceInfo).FirstOrDefault();

            bool canSpeak = _useNeuralOrSharedSpeech || _englishVoice != null;
            VoiceStatusText.Text = _useNeuralOrSharedSpeech
                ? "使用离线英语神经语音清晰朗读。"
                : (_englishVoice != null
                    ? "使用本机英语语音离线朗读。"
                    : "本机没有英语语音，可以由教师读出单词。");
            DictationVoiceStatusText.Text = VoiceStatusText.Text;
            CardSpeakButton.IsEnabled = canSpeak;
            DictationSpeakButton.IsEnabled = canSpeak;
            HeadingText.Text = _practice.Title;
            Closed += (sender, args) =>
            {
                _closing = true;
                CancelActiveSharedSpeech();
                try { _audioPlayback?.Dispose(); } catch { }
                _speech.SpeakAsyncCancelAll();
                _speech.Dispose();
            };
            UpdateCard();
            UpdateDictation();
            ShowCards();
        }

        private void CardsMode_Click(object sender, RoutedEventArgs e) => ShowCards();

        private void DictationMode_Click(object sender, RoutedEventArgs e) => ShowDictation();

        private void PreviousCard_Click(object sender, RoutedEventArgs e)
        {
            if (_cardIndex == 0) return;
            _cardIndex--;
            UpdateCard();
        }

        private void NextCard_Click(object sender, RoutedEventArgs e)
        {
            if (_cardIndex + 1 >= _practice.Words.Count) return;
            _cardIndex++;
            UpdateCard();
        }

        private void RevealCard_Click(object sender, RoutedEventArgs e)
        {
            _showMeaning = !_showMeaning;
            UpdateCardMeaning();
        }

        private void CardSpeak_Click(object sender, RoutedEventArgs e) => Speak(_practice.Words[_cardIndex].Word);

        private void DictationSpeak_Click(object sender, RoutedEventArgs e)
        {
            if (_dictationIndex < _practice.Words.Count)
                Speak(_practice.Words[_dictationIndex].Word);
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

            string expected = _practice.Words[_dictationIndex].Word;
            bool matches = string.Equals(answer, expected, StringComparison.OrdinalIgnoreCase);
            if (matches) _correct++;
            _answered = true;
            FeedbackText.Text = matches ? "正确" : "正确单词是 “" + expected + "”";
            FeedbackText.Foreground = Brush(matches ? "#FF298A52" : "#FFC04444");
            ScoreText.Text = "已答对 " + _correct + " / " + _practice.Words.Count;
            CheckAnswerButton.IsEnabled = false;
            AnswerTextBox.IsEnabled = false;
            NextWordButton.IsEnabled = true;
            NextWordButton.Content = _dictationIndex + 1 == _practice.Words.Count ? "完成" : "下一词";
        }

        private void NextWord_Click(object sender, RoutedEventArgs e)
        {
            if (!_answered) return;
            if (_dictationIndex + 1 >= _practice.Words.Count)
            {
                FeedbackText.Text = "听写完成，答对 " + _correct + " / " + _practice.Words.Count + " 个单词。";
                NextWordButton.IsEnabled = false;
                NextWordButton.Content = "完成";
                return;
            }

            _dictationIndex++;
            _answered = false;
            UpdateDictation();
        }

        private void Answer_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (_answered) NextWord_Click(sender, e);
            else CheckAnswer_Click(sender, e);
        }

        private void UpdateCard()
        {
            BoardEnglishWord word = _practice.Words[_cardIndex];
            CardWordText.Text = word.Word;
            CardPhoneticText.Text = "/" + EnglishDictionaryStore.NormalizePhoneticToIpa(word.Phonetic) + "/";
            CardTranslationText.Text = word.Translation;
            CardDefinitionText.Text = word.Definition;
            ProgressText.Text = (_cardIndex + 1) + " / " + _practice.Words.Count;
            PreviousCardButton.IsEnabled = _cardIndex > 0;
            NextCardButton.IsEnabled = _cardIndex + 1 < _practice.Words.Count;
            _showMeaning = false;
            UpdateCardMeaning();
        }

        private void UpdateCardMeaning()
        {
            CardMeaningPanel.Visibility = _showMeaning ? Visibility.Visible : Visibility.Collapsed;
            RevealCardButton.Content = _showMeaning ? "隐藏释义" : "显示释义";
        }

        private void UpdateDictation()
        {
            DictationPromptText.Text = "请听写第 " + (_dictationIndex + 1) + " 个单词";
            if (DictationPanel.Visibility == Visibility.Visible)
                ProgressText.Text = (_dictationIndex + 1) + " / " + _practice.Words.Count;
            AnswerTextBox.Clear();
            AnswerTextBox.IsEnabled = true;
            CheckAnswerButton.IsEnabled = true;
            NextWordButton.IsEnabled = false;
            NextWordButton.Content = "下一词";
            FeedbackText.Text = string.Empty;
            ScoreText.Text = "当前正确 " + _correct + " 个";
        }

        private void ShowCards()
        {
            CardsPanel.Visibility = Visibility.Visible;
            DictationPanel.Visibility = Visibility.Collapsed;
            PreviousCardButton.Visibility = Visibility.Visible;
            NextCardButton.Visibility = Visibility.Visible;
            ProgressText.Text = (_cardIndex + 1) + " / " + _practice.Words.Count;
            CardsModeButton.IsEnabled = false;
            DictationModeButton.IsEnabled = true;
        }

        private void ShowDictation()
        {
            CardsPanel.Visibility = Visibility.Collapsed;
            DictationPanel.Visibility = Visibility.Visible;
            PreviousCardButton.Visibility = Visibility.Collapsed;
            NextCardButton.Visibility = Visibility.Collapsed;
            ProgressText.Text = (_dictationIndex + 1) + " / " + _practice.Words.Count;
            CardsModeButton.IsEnabled = true;
            DictationModeButton.IsEnabled = false;
            if (!_answered) AnswerTextBox.Focus();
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

        private void Speak(string word)
        {
            if (string.IsNullOrWhiteSpace(word) || _closing) return;
            if (_useNeuralOrSharedSpeech)
            {
                _ = SpeakWithSharedTtsAsync(word.Trim());
                return;
            }
            if (_englishVoice == null) return;
            _speech.SpeakAsyncCancelAll();
            _speech.SelectVoice(_englishVoice.Name);
            _speech.SpeakAsync(word);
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
                ApplicationLog.Error("Offline neural TTS failed in EnglishWordPracticeWindow; falling back to SAPI.", ex);
                if (_englishVoice != null)
                {
                    _speech.SpeakAsyncCancelAll();
                    _speech.SelectVoice(_englishVoice.Name);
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

        private static Brush Brush(string value) => new SolidColorBrush((Color)
            ColorConverter.ConvertFromString(value));
    }
}
