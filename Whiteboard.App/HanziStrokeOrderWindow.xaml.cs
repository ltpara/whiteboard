using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Whiteboard.App
{
    public partial class HanziStrokeOrderWindow : Window
    {
        private readonly DispatcherTimer _playbackTimer;
        private HanziCharacterData _characterData;
        private int _completedStrokeCount;
        private int _searchRequestId;

        public HanziStrokeOrderWindow()
        {
            InitializeComponent();
            _playbackTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(650) };
            _playbackTimer.Tick += PlaybackTimer_Tick;
            Loaded += async (sender, args) => await SearchCharacterAsync(CharacterTextBox.Text);
            Closed += (sender, args) => _playbackTimer.Stop();
        }

        internal async Task SearchCharacterAsync(string value)
        {
            int requestId = ++_searchRequestId;
            _playbackTimer.Stop();
            SearchButton.IsEnabled = false;
            StatusText.Text = string.Empty;
            ProgressText.Text = "正在读取内置离线字库…";
            ClearCharacter();

            try
            {
                string character = ReadOneCharacter(value);
                CharacterTextBox.Text = character;
                HanziCharacterData data = await Task.Run(() => HanziCharacterDataStore.Find(character));
                if (requestId != _searchRequestId) return;
                if (data?.Strokes == null || data.Strokes.Count == 0 || data.Medians == null ||
                    data.Medians.Count != data.Strokes.Count)
                    throw new InvalidOperationException("离线字库中没有该字的完整笔顺数据。");

                _characterData = data;
                StrokePreview.CharacterData = data;
                PinyinText.Text = data.Pinyin == null || data.Pinyin.Count == 0
                    ? "暂无拼音" : string.Join(" / ", data.Pinyin.Where(item => !string.IsNullOrWhiteSpace(item)));
                RadicalText.Text = string.IsNullOrWhiteSpace(data.Radical) ? "暂无" : data.Radical;
                StrokeCountText.Text = data.Strokes.Count + " 画";
                ProgressText.Text = "当前示范第 1 画，共 " + data.Strokes.Count + " 画。";
                DataSourceText.Text = "离线字库数据共 " + HanziCharacterDataStore.CharacterCount + " 个汉字。";
                UpdatePlaybackControls();
            }
            catch (Exception error) when (error is FormatException || error is InvalidOperationException ||
                error is System.Runtime.Serialization.SerializationException || error is System.IO.IOException)
            {
                if (requestId != _searchRequestId) return;
                StatusText.Text = error.Message;
                ProgressText.Text = "请输入一个汉字开始演示。";
                UpdatePlaybackControls();
            }
            finally
            {
                if (requestId == _searchRequestId) SearchButton.IsEnabled = true;
            }
        }

        private async void Search_Click(object sender, RoutedEventArgs e)
        {
            await SearchCharacterAsync(CharacterTextBox.Text);
        }

        private async void CharacterTextBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await SearchCharacterAsync(CharacterTextBox.Text);
        }

        private void PreviousStroke_Click(object sender, RoutedEventArgs e)
        {
            _playbackTimer.Stop();
            if (_completedStrokeCount == 0) return;
            _completedStrokeCount--;
            RefreshStrokeStep();
        }

        private void NextStroke_Click(object sender, RoutedEventArgs e)
        {
            _playbackTimer.Stop();
            if (_characterData == null || _completedStrokeCount >= _characterData.Strokes.Count) return;
            _completedStrokeCount++;
            RefreshStrokeStep();
        }

        private void PlayStrokes_Click(object sender, RoutedEventArgs e)
        {
            if (_characterData == null) return;
            if (_playbackTimer.IsEnabled)
            {
                _playbackTimer.Stop();
                UpdatePlaybackControls();
                return;
            }
            if (_completedStrokeCount >= _characterData.Strokes.Count)
            {
                _completedStrokeCount = 0;
                StrokePreview.CompletedStrokeCount = 0;
            }
            _playbackTimer.Start();
            UpdatePlaybackControls();
        }

        private void ResetStrokes_Click(object sender, RoutedEventArgs e)
        {
            _playbackTimer.Stop();
            _completedStrokeCount = 0;
            RefreshStrokeStep();
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            if (_characterData == null || _completedStrokeCount >= _characterData.Strokes.Count)
            {
                _playbackTimer.Stop();
                PlayStrokesButton.Content = "重播";
                return;
            }

            _completedStrokeCount++;
            RefreshStrokeStep();
            if (_completedStrokeCount >= _characterData.Strokes.Count)
            {
                _playbackTimer.Stop();
                PlayStrokesButton.Content = "重播";
                UpdatePlaybackControls();
            }
        }

        private void RefreshStrokeStep()
        {
            StrokePreview.CompletedStrokeCount = _completedStrokeCount;
            int total = _characterData?.Strokes?.Count ?? 0;
            ProgressText.Text = _completedStrokeCount == total
                ? "笔顺演示完成，共 " + total + " 画。"
                : "已完成 " + _completedStrokeCount + " / " + total + " 画，红色标出下一画。";
            UpdatePlaybackControls();
        }

        private void UpdatePlaybackControls()
        {
            int total = _characterData?.Strokes?.Count ?? 0;
            bool hasCharacter = total > 0;
            PreviousStrokeButton.IsEnabled = hasCharacter && _completedStrokeCount > 0 && !_playbackTimer.IsEnabled;
            NextStrokeButton.IsEnabled = hasCharacter && _completedStrokeCount < total && !_playbackTimer.IsEnabled;
            PlayStrokesButton.IsEnabled = hasCharacter;
            ResetStrokesButton.IsEnabled = hasCharacter && (_completedStrokeCount > 0 || _playbackTimer.IsEnabled);
            PlayStrokesButton.Content = _playbackTimer.IsEnabled ? "暂停" :
                _completedStrokeCount >= total && hasCharacter ? "重播" :
                _completedStrokeCount > 0 ? "继续" : "播放";
        }

        private void ClearCharacter()
        {
            _characterData = null;
            _completedStrokeCount = 0;
            StrokePreview.CharacterData = null;
            PinyinText.Text = "—";
            RadicalText.Text = "—";
            StrokeCountText.Text = "—";
            PlayStrokesButton.Content = "播放";
        }

        private static string ReadOneCharacter(string value)
        {
            string text = (value ?? string.Empty).Trim();
            TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text);
            if (!enumerator.MoveNext()) throw new FormatException("请输入一个汉字。");
            string character = enumerator.GetTextElement();
            if (enumerator.MoveNext()) throw new FormatException("一次查询一个汉字。");
            return character;
        }
    }
}
