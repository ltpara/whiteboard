using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, BoardMedia> _clipboardMedia = new Dictionary<string, BoardMedia>();

        private void ChooseMedia_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode) return;
            var replace = sender == ReplaceAudio ? SingleTarget : null;
            bool video = sender == AddVideoButton || replace?.Type == BoardElementType.Video;
            string kind = video ? "视频" : "音频";
            var dialog = new OpenFileDialog
            {
                Title = (replace == null ? "插入" : "替换") + kind,
                Filter = video ? "视频文件 (*.mp4)|*.mp4" : "音频文件 (*.mp3;*.wav)|*.mp3;*.wav", CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try { InsertMedia(dialog.FileName, replace, video ? BoardElementType.Video : BoardElementType.Audio); }
            catch (Exception error) { ShowMediaError("无法插入" + kind + "。" + error.Message); }
        }

        private void InsertMedia(string path, BoardElement replace, BoardElementType type)
        {
            bool video = type == BoardElementType.Video, attachment = type == BoardElementType.Attachment;
            if (_isTeachingMode || replace != null && (replace.Type != type || replace.IsLocked)) return;
            string extension = Path.GetExtension(path).ToLowerInvariant();
            if (attachment)
            {
                if (!BoardMedia.IsAttachmentName(path)) throw new InvalidDataException("请选择 PDF、TXT、DOCX、XLSX 或 PPTX 文件。");
            }
            else if (video ? extension != ".mp4" : extension != ".mp3" && extension != ".wav")
                throw new InvalidDataException(video ? "请选择 MP4 文件。" : "请选择 MP3 或 WAV 文件。");
            EndCanvasTextEdit();
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            SetActiveTool(BoardTool.Select);
            CloseMediaPlayer();
            var page = ActivePage;
            var library = _document.Media;
            BoardMedia media = library.Import(path);
            if (replace?.AssetId == media.Id) return;
            BoardMedia old = library.Find(replace?.AssetId);
            string previousId = replace?.AssetId, previousName = replace?.Content;
            var previousSettings = replace?.MediaSettings;
            double width = video ? 480 : 236, height = video ? 270 : 58;
            var item = replace ?? new BoardElement
            {
                Id = Guid.NewGuid().ToString("N"), Type = type,
                Width = width, Height = height, Left = Math.Max(0, (_document.CanvasWidth - width) / 2),
                Top = Math.Max(0, (_document.CanvasHeight - height) / 2), FillColor = "#FFE7F4FF", TextColor = "#FF18569A"
            };
            // Keep the author's poster, but never apply the old clip range to a new file.
            var defaults = attachment ? null : new MediaSettings { CoverAssetId = previousSettings?.CoverAssetId };
            string command = (replace == null ? "插入" : "替换") + (attachment ? "附件" : video ? "视频" : "音频");
            if (_history.Execute(new UndoableCommand(command, () =>
            {
                if (replace == null) page.Elements.Add(item);
                item.AssetId = media.Id;
                item.Content = media.FileName;
                item.MediaSettings = defaults;
                ReleaseUnusedMedia(old);
                RestoreMedia(media);
                SelectOnly(item.Id);
            }, () =>
            {
                if (replace == null) page.Elements.Remove(item);
                item.AssetId = previousId;
                item.Content = previousName;
                item.MediaSettings = previousSettings;
                ReleaseUnusedMedia(media);
                RestoreMedia(old);
                SelectOnly(replace?.Id);
            }))) ShowInspector(PropertiesTab);
        }

        private void ReleaseUnusedMedia(BoardMedia item)
        {
            if (item != null && !_document.Pages.Any(p => p.Elements.Any(e => e.HasEmbeddedFile && e.AssetId == item.Id)))
                _document.Media.Remove(item.Id);
        }

        private void RestoreMedia(BoardMedia item)
        {
            if (item != null && _document.Media.Find(item.Id) == null) _document.Media.Restore(item);
        }

        private BoardMedia[] ReferencedMedia(IEnumerable<BoardElement> items) => items.Where(e => e.HasEmbeddedFile)
            .Select(e => _document.Media.Find(e.AssetId)).Where(item => item != null).Distinct().ToArray();

        private static Border ResourceVisual(BoardElement element)
        {
            var row = new DockPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
            string icon = element.Type == BoardElementType.Audio ? "▶" : element.Type == BoardElementType.Attachment ? "附件" : "网页";
            row.Children.Add(new TextBlock { Text = icon, FontSize = 16, Margin = new Thickness(0, 0, 12, 0), Foreground = Brushes.SteelBlue });
            row.Children.Add(new TextBlock { Text = element.Content, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 16,
                VerticalAlignment = VerticalAlignment.Center, Foreground = Brushes.MidnightBlue });
            return new Border { Width = element.Width, Height = element.Height, Background = new SolidColorBrush(Color.FromRgb(231, 244, 255)),
                CornerRadius = new CornerRadius(10), ClipToBounds = true, Child = row, ToolTip = element.Content };
        }

        private void RefreshMediaSettings()
        {
            var item = SingleTarget;
            bool show = item?.IsMedia == true && !_isTeachingMode;
            AudioCard.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show) return;
            var settings = item.MediaSettings;
            bool video = item.Type == BoardElementType.Video;
            ListenAudio.Content = video ? "试播" : "试听";
            ReplaceAudio.Content = video ? "替换视频" : "替换音频";
            VideoSettings.Visibility = video ? Visibility.Visible : Visibility.Collapsed;
            VideoSettings.IsEnabled = !item.IsLocked;
            ClearVideoCover.IsEnabled = settings.CoverAssetId != null;
            AudioAcrossPages.Visibility = video ? Visibility.Collapsed : Visibility.Visible;
            VideoSpeed.SelectedItem = settings.Speed;
            KeepVideoInk.IsChecked = settings.KeepVideoInk;
            AudioFileName.Text = item.Content;
            AudioFileName.ToolTip = item.Content;
            AudioStart.Text = (settings.StartMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            AudioEnd.Text = settings.EndMs == 0 ? "" : (settings.EndMs / 1000.0).ToString("0.###", CultureInfo.InvariantCulture);
            AudioAuto.IsChecked = settings.AutoPlay;
            AudioLoop.IsChecked = settings.Loop;
            AudioAcrossPages.IsChecked = settings.AcrossPages;
            ReplaceAudio.IsEnabled = ApplyAudioSettings.IsEnabled = !item.IsLocked;
            AudioSettingsError.Text = "";
        }

        private static int AudioMilliseconds(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return 0;
            double value = AnimationNumber(text);
            if (value < 0 || value > int.MaxValue / 1000.0) throw new FormatException("请输入有效的非负秒数。");
            return (int)Math.Round(value * 1000);
        }

        private MediaSettings ReadMediaSettings()
        {
            try
            {
                bool video = SingleTarget?.Type == BoardElementType.Video;
                var settings = new MediaSettings
                {
                    StartMs = AudioMilliseconds(AudioStart.Text), EndMs = AudioMilliseconds(AudioEnd.Text),
                    Loop = AudioLoop.IsChecked == true, AutoPlay = AudioAuto.IsChecked == true,
                    AcrossPages = !video && AudioAcrossPages.IsChecked == true,
                    CoverAssetId = video ? SingleTarget.ImageAssetId : null,
                    Speed = video && VideoSpeed.SelectedItem is double speed ? speed : 1,
                    KeepVideoInk = video && KeepVideoInk.IsChecked == true
                };
                settings.Validate();
                AudioSettingsError.Text = "";
                return settings;
            }
            catch (Exception error) when (error is InvalidOperationException || error is FormatException || error is OverflowException)
            {
                AudioSettingsError.Text = error.Message;
                return null;
            }
        }

        private void ApplyAudioSettings_Click(object sender, RoutedEventArgs e)
        {
            var item = SingleTarget;
            if (item?.IsMedia != true || item.IsLocked || _isTeachingMode) return;
            var after = ReadMediaSettings();
            if (after == null) return;
            var before = item.MediaSettings;
            var otherAuto = ActivePage.Elements.Where(el => el != item && el.MediaSettings?.AutoPlay == true && after.AutoPlay).ToList();
            _history.Execute(new UndoableCommand("设置播放片段", () =>
            {
                item.MediaSettings = after;
                foreach (var other in otherAuto) other.MediaSettings.AutoPlay = false;
            }, () =>
            {
                item.MediaSettings = before;
                foreach (var other in otherAuto) other.MediaSettings.AutoPlay = true;
            }));
        }

        private void ListenAudio_Click(object sender, RoutedEventArgs e)
        {
            var settings = ReadMediaSettings();
            if (settings != null && SingleTarget?.IsMedia == true) PlayMedia(SingleTarget, settings);
        }
    }
}
