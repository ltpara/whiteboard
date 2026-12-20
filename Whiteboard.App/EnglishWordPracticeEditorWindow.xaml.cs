using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class EnglishWordPracticeEditorWindow : Window
    {
        private readonly BoardEnglishPractice _existing;
        private readonly ObservableCollection<BoardEnglishWord> _practiceWords = new ObservableCollection<BoardEnglishWord>();
        private readonly SpeechSynthesizer _speech;
        private readonly VoiceInfo _englishVoice;
        private readonly ILocalSpeechSynthesisService _sharedSpeechSynthesis;
        private readonly IAudioPlaybackService _audioPlayback;
        private readonly bool _useNeuralOrSharedSpeech;
        private readonly bool _canSpeak;
        private CancellationTokenSource _speakCts;
        private bool _closing;
        private int _searchRequestId;

        public BoardEnglishPractice Result { get; private set; }

        public EnglishWordPracticeEditorWindow(BoardEnglishPractice existing = null)
            : this(existing, null, null, false)
        {
        }

        internal EnglishWordPracticeEditorWindow(
            BoardEnglishPractice existing,
            ILocalSpeechSynthesisService sharedSpeechSynthesis,
            IAudioPlaybackService audioPlayback,
            bool hasNeuralSpeechModel)
        {
            InitializeComponent();
            _existing = existing?.Clone();
            _sharedSpeechSynthesis = sharedSpeechSynthesis;
            _audioPlayback = audioPlayback;
            _useNeuralOrSharedSpeech = sharedSpeechSynthesis != null && audioPlayback != null && hasNeuralSpeechModel;
            TitleTextBox.Text = _existing?.Title ?? "英语单词练习";
            foreach (BoardEnglishWord word in _existing?.Words ?? Enumerable.Empty<BoardEnglishWord>())
                _practiceWords.Add(word.Clone());
            PracticeWordsListBox.ItemsSource = _practiceWords;
            UpdateWordCount();

            _speech = new SpeechSynthesizer();
            _englishVoice = _speech.GetInstalledVoices().Where(voice => voice.Enabled &&
                    voice.VoiceInfo.Culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                .Select(voice => voice.VoiceInfo).FirstOrDefault();
            _canSpeak = _useNeuralOrSharedSpeech || _englishVoice != null;
            SpeakButton.IsEnabled = _canSpeak;
            DictionaryStatusText.Text = _useNeuralOrSharedSpeech
                ? "离线词典可用，发音使用离线英语神经语音。"
                : (_englishVoice == null
                    ? "离线词典可用。本机没有英语语音，安装离线英语语音包后即可发音。"
                    : "离线词典可用，发音使用本机英语语音。");
            Closed += (sender, args) =>
            {
                _closing = true;
                CancelActiveSharedSpeech();
                try { _audioPlayback?.Dispose(); } catch { }
                _speech.SpeakAsyncCancelAll();
                _speech.Dispose();
            };
        }

        internal async Task SearchAsync(string query)
        {
            int requestId = ++_searchRequestId;
            string text = (query ?? string.Empty).Trim();
            if (!EnglishDictionaryStore.IsValidQuery(text))
            {
                ResultsListBox.ItemsSource = null;
                ClearSelectedWord();
                DictionaryStatusText.Text = "请输入一个只含英文字母、连字符或撇号的单词。";
                return;
            }

            SearchButton.IsEnabled = false;
            DictionaryStatusText.Text = "正在查询内置离线词典…";
            try
            {
                var matches = await Task.Run(() => EnglishDictionaryStore.Search(text));
                if (requestId != _searchRequestId) return;
                ResultsListBox.ItemsSource = matches;
                if (matches.Count > 0)
                {
                    ResultsListBox.SelectedIndex = 0;
                    DictionaryStatusText.Text = "离线词典共 " + EnglishDictionaryStore.EntryCount.ToString("N0") +
                        " 个词条，当前显示最多 60 条结果。";
                }
                else
                {
                    ClearSelectedWord();
                    DictionaryStatusText.Text = "离线词典没有找到“" + text + "”，可添加自定义词条。";
                }
            }
            catch (Exception error) when (error is InvalidOperationException ||
                error is System.Runtime.Serialization.SerializationException || error is System.IO.IOException)
            {
                if (requestId == _searchRequestId)
                    DictionaryStatusText.Text = "读取离线词典失败：" + error.Message;
            }
            finally
            {
                if (requestId == _searchRequestId) SearchButton.IsEnabled = true;
            }
        }

        private async void Search_Click(object sender, RoutedEventArgs e)
        {
            await SearchAsync(SearchTextBox.Text);
        }

        private async void SearchTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SearchAsync(SearchTextBox.Text);
        }

        private void Results_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            BoardEnglishWord word = ResultsListBox.SelectedItem as BoardEnglishWord;
            if (word == null)
            {
                ClearSelectedWord();
                return;
            }
            SelectedWordText.Text = word.Word;
            SelectedPhoneticText.Text = "/" + EnglishDictionaryStore.NormalizePhoneticToIpa(word.Phonetic) + "/";
            SelectedTranslationText.Text = word.Translation;
            SelectedDefinitionText.Text = word.Definition;
            SpeakButton.IsEnabled = _canSpeak;
            AddWordButton.IsEnabled = true;
        }

        private void Speak_Click(object sender, RoutedEventArgs e)
        {
            if (!_canSpeak || ResultsListBox.SelectedItem is not BoardEnglishWord word) return;
            Speak(word.Word);
        }

        private void AddWord_Click(object sender, RoutedEventArgs e)
        {
            if (ResultsListBox.SelectedItem is BoardEnglishWord word)
                AddPracticeWord(word);
        }

        private void AddCustomWord_Click(object sender, RoutedEventArgs e)
        {
            var editor = new EnglishWordEntryEditorWindow();
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() == true && editor.Result != null)
                AddPracticeWord(editor.Result);
        }

        private void RemoveWord_Click(object sender, RoutedEventArgs e)
        {
            if (PracticeWordsListBox.SelectedItem is BoardEnglishWord word)
                _practiceWords.Remove(word);
            UpdateWordCount();
        }

        private void CreatePractice_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Result = new BoardEnglishPractice
                {
                    Title = TitleTextBox.Text.Trim(),
                    Words = _practiceWords.Select(word => word.Clone()).ToList(),
                    GroupId = _existing?.GroupId
                };
                Result.Validate();
                DialogResult = true;
            }
            catch (InvalidOperationException error)
            {
                ErrorText.Text = error.Message;
            }
        }

        private void AddPracticeWord(BoardEnglishWord word)
        {
            ErrorText.Text = string.Empty;
            if (_practiceWords.Any(existing => string.Equals(existing.Word, word.Word,
                StringComparison.OrdinalIgnoreCase)))
            {
                ErrorText.Text = "这个单词已经在本页词卡中。";
                return;
            }
            if (_practiceWords.Count >= BoardEnglishPractice.MaximumWords)
            {
                ErrorText.Text = "每页最多添加 24 个单词。";
                return;
            }
            _practiceWords.Add(word.Clone());
            PracticeWordsListBox.SelectedIndex = _practiceWords.Count - 1;
            UpdateWordCount();
        }

        private void UpdateWordCount()
        {
            WordCountText.Text = "词卡 " + _practiceWords.Count + " / " + BoardEnglishPractice.MaximumWords;
        }

        private void ClearSelectedWord()
        {
            SelectedWordText.Text = "选择词典结果查看释义";
            SelectedPhoneticText.Text = string.Empty;
            SelectedTranslationText.Text = string.Empty;
            SelectedDefinitionText.Text = string.Empty;
            SpeakButton.IsEnabled = false;
            AddWordButton.IsEnabled = false;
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

        internal void Speak(string word)
        {
            if (string.IsNullOrWhiteSpace(word) || _closing) return;
            if (_useNeuralOrSharedSpeech)
            {
                _ = SpeakWithSharedTtsAsync(word.Trim());
                return;
            }
            SpeakWithSystemVoice(word);
        }

        private void SpeakWithSystemVoice(string word)
        {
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
                ApplicationLog.Error("Offline neural TTS failed in EnglishWordPracticeEditorWindow; falling back to SAPI.", ex);
                if (_englishVoice != null)
                    SpeakWithSystemVoice(word);
            }
            finally
            {
                if (ReferenceEquals(_speakCts, cts))
                    _speakCts = null;
                try { cts.Dispose(); } catch { }
            }
        }
    }
}
