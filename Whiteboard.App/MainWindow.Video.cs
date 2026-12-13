using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private Viewbox _videoSurface;
        private InkCanvas _videoInk;
        private WindowState _videoWindowState;
        private WindowStyle _videoWindowStyle;
        private ResizeMode _videoResizeMode;
        private bool IsVideoFullscreen => VideoOverlay.Visibility == Visibility.Visible;
        private bool IsAnnotatingVideo => _videoInk?.IsHitTestVisible == true;

        private void VideoCover_Click(object sender, RoutedEventArgs e)
        {
            if (sender == ClearVideoCover) { ChangeVideoCover(null); return; }
            var dialog = new OpenFileDialog
            {
                Title = "选择视频封面", Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp;*.gif", CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true) return;
            try { ChangeVideoCover(dialog.FileName); }
            catch (Exception error) { ShowMediaError("无法设置视频封面。" + error.Message); }
        }

        private void ChangeVideoCover(string path)
        {
            var item = SingleTarget;
            if (_isTeachingMode || item?.Type != BoardElementType.Video || item.IsLocked) return;
            var previous = FindAsset(item.ImageAssetId);
            BoardAsset next = null;
            if (path != null)
            {
                var file = new FileInfo(path);
                if (file.Length < 1 || file.Length > BoardAsset.MaximumContentLength)
                    throw new InvalidDataException("图片文件必须小于 20 MB。");
                next = new BoardAsset
                {
                    Id = Guid.NewGuid().ToString("N"), FileName = file.Name,
                    ContentType = GetImageContentType(file.Extension), Data = File.ReadAllBytes(path)
                };
                DecodeImage(next.Data);
            }
            else if (previous == null) return;

            void SetCover(BoardAsset cover)
            {
                string oldId = item.ImageAssetId;
                RestorePicture(cover);
                item.MediaSettings.CoverAssetId = cover?.Id;
                RemoveAssetIfUnused(oldId);
            }
            _history.Execute(new UndoableCommand("更改视频封面", () => SetCover(next), () => SetCover(previous)));
        }

        private Grid VideoPoster(BoardElement item)
        {
            var poster = new Grid { Width = item.Width, Height = item.Height, Background = Brushes.Black, ClipToBounds = true };
            if (item.ImageAssetId != null) poster.Children.Add(new Image { Source = GetImageSource(item.ImageAssetId), Stretch = Stretch.Uniform });
            poster.Children.Add(new Border
            {
                Width = 54, Height = 54, CornerRadius = new CornerRadius(27), Background = new SolidColorBrush(Color.FromArgb(195, 22, 44, 69)),
                Child = new TextBlock { Text = "▶", Foreground = Brushes.White, FontSize = 24, Margin = new Thickness(3, 0, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            poster.Children.Add(new TextBlock { Text = item.Content, Foreground = Brushes.White, FontSize = 14,
                VerticalAlignment = VerticalAlignment.Bottom, TextTrimming = TextTrimming.CharacterEllipsis,
                Background = new SolidColorBrush(Color.FromArgb(152, 0, 0, 0)), Padding = new Thickness(10, 5, 10, 5) });
            return poster;
        }

        private Border VideoVisual(BoardElement item)
        {
            return new Border
            {
                Width = item.Width, Height = item.Height, Background = Brushes.Black, ClipToBounds = true,
                Child = item.Id == _playingId && _videoSurface != null && !IsVideoFullscreen ? (UIElement)_videoSurface : VideoPoster(item)
            };
        }

        private Border InlineVideoHost() => BoardCanvas.Children.OfType<Border>().FirstOrDefault(b => (b.Tag as string) == _playingId);

        private void DetachInlineVideo()
        {
            if (_videoSurface?.Parent is Border host && host != FullscreenVideoHost) host.Child = null;
        }

        private void OpenVideoSurface(MediaPlayer player)
        {
            // A single viewbox keeps the ink and decoder in identical coordinates across both hosts.
            var host = InlineVideoHost();
            if (host == null) throw new InvalidOperationException("当前页面没有此视频。");
            double width = 960, height = width * player.NaturalVideoHeight / player.NaturalVideoWidth;
            var drawing = new VideoDrawing { Player = player, Rect = new Rect(0, 0, width, height) };
            var layer = new Grid { Width = width, Height = height, ClipToBounds = true };
            layer.Children.Add(new Image { Source = new DrawingImage(drawing), Stretch = Stretch.Fill });
            _videoInk = new InkCanvas
            {
                Background = Brushes.Transparent, IsHitTestVisible = false, EditingMode = InkCanvasEditingMode.Ink,
                DefaultDrawingAttributes = new DrawingAttributes { Color = Colors.OrangeRed, Width = 5, Height = 5, FitToCurve = true }
            };
            _videoInk.Strokes.StrokesChanged += VideoStrokesChanged;
            layer.Children.Add(_videoInk);
            _videoSurface = new Viewbox { Stretch = Stretch.Uniform, Child = layer };
            host.Child = _videoSurface;
            PlaybackSpeed.SelectedItem = _playingSettings.Speed;
            player.SpeedRatio = _playingSettings.Speed;
            RetainVideoInk.IsChecked = _playingSettings.KeepVideoInk;
            AnnotateVideo.IsEnabled = !_isPreviewMode;
            VideoControls.Visibility = Visibility.Visible;
            UpdateVideoButtons();
        }

        private void VideoFullscreen_Click(object sender, RoutedEventArgs e) => SetVideoFullscreen(!IsVideoFullscreen);

        private void SetVideoFullscreen(bool fullscreen)
        {
            if (_videoSurface == null || fullscreen == IsVideoFullscreen) return;
            if (fullscreen)
            {
                FinishCanvasInteraction();
                DetachInlineVideo();
                FullscreenVideoHost.Child = _videoSurface;
                BoardLayoutGrid.Children.Remove(MediaBar);
                FullscreenMediaBarHost.Children.Add(MediaBar);
                VideoOverlay.Visibility = Visibility.Visible;
                if (!_isTeachingMode)
                {
                    _videoWindowState = WindowState;
                    _videoWindowStyle = WindowStyle;
                    _videoResizeMode = ResizeMode;
                    WindowStyle = WindowStyle.None;
                    ResizeMode = ResizeMode.NoResize;
                    WindowState = WindowState.Maximized;
                }
            }
            else
            {
                FullscreenVideoHost.Child = null;
                FullscreenMediaBarHost.Children.Remove(MediaBar);
                BoardLayoutGrid.Children.Add(MediaBar);
                VideoOverlay.Visibility = Visibility.Collapsed;
                var host = InlineVideoHost();
                if (host != null) host.Child = _videoSurface;
                if (!_isTeachingMode)
                {
                    WindowStyle = _videoWindowStyle;
                    ResizeMode = _videoResizeMode;
                    WindowState = _videoWindowState;
                }
            }
            VideoFullscreen.Content = fullscreen ? "退出全屏" : "全屏";
        }

        private bool HandleVideoKey(KeyEventArgs e)
        {
            if (_videoSurface == null) return false;
            if (e.Key == Key.Escape && IsVideoFullscreen) SetVideoFullscreen(false);
            else if (e.Key == Key.Escape && IsAnnotatingVideo) SetVideoInkMode(false);
            else if (IsVideoFullscreen && e.Key == Key.Space)
            {
                if (!e.IsRepeat) SetMediaPlaying(!_mediaPlaying);
            }
            else if (IsVideoFullscreen && e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
                UndoVideoInk_Click(null, null);
            else if (!IsVideoFullscreen || e.Key == Key.Tab || e.Key == Key.Enter ||
                e.OriginalSource is System.Windows.Controls.Primitives.RangeBase || PlaybackSpeed.IsKeyboardFocusWithin) return false;
            e.Handled = true;
            return true;
        }

        private void PlaybackSpeed_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_playingVideo && _mediaPlayer != null && PlaybackSpeed.SelectedItem is double speed)
                _mediaPlayer.SpeedRatio = speed;
        }

        private void AnnotateVideo_Click(object sender, RoutedEventArgs e)
        {
            if (_videoInk == null || _isPreviewMode) return;
            if (_mediaPlaying) SetMediaPlaying(false);
            SetVideoInkMode(!IsAnnotatingVideo);
        }

        private void SetVideoInkMode(bool active)
        {
            _videoInk.IsHitTestVisible = active;
            AnnotateVideo.Content = active ? "结束批注" : "暂停批注";
        }

        private void VideoStrokesChanged(object sender, StrokeCollectionChangedEventArgs e) => UpdateVideoButtons();

        private void UpdateVideoButtons()
        {
            UndoVideoInk.IsEnabled = ClearVideoInk.IsEnabled = _videoInk.Strokes.Count > 0;
        }

        private void UndoVideoInk_Click(object sender, RoutedEventArgs e)
        {
            if (_videoInk?.Strokes.Count > 0) _videoInk.Strokes.RemoveAt(_videoInk.Strokes.Count - 1);
        }

        private void ClearVideoInk_Click(object sender, RoutedEventArgs e) => _videoInk?.Strokes.Clear();

        private void ResumeVideoInk()
        {
            SetVideoInkMode(false);
            if (RetainVideoInk.IsChecked != true) _videoInk.Strokes.Clear();
        }

        private void CloseVideoSurface()
        {
            if (_videoSurface == null) return;
            SetVideoFullscreen(false);
            SetVideoInkMode(false);
            _videoInk.Strokes.StrokesChanged -= VideoStrokesChanged;
            var item = ActivePage.Elements.FirstOrDefault(e => e.Id == _playingId);
            var host = InlineVideoHost();
            if (host != null) host.Child = item == null ? null : VideoPoster(item);
            _videoInk = null;
            _videoSurface = null;
            VideoControls.Visibility = Visibility.Collapsed;
        }
    }
}
