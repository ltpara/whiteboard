using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private MediaPlaybackCache _mediaCache;
        private MediaPlayer _mediaPlayer;
        private readonly DispatcherTimer _mediaTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
        private MediaSettings _playingSettings;
        private string _playingId;
        private bool _playingVideo;
        private string MediaKind => _playingVideo ? "视频" : "音频";
        private string _mediaName;
        private bool _mediaPlaying, _syncingMedia;
        private int _mediaGeneration;
        private TimeSpan _clipStart, _clipEnd;
        private TimeSpan _lastMediaPosition;
        private readonly Stopwatch _mediaProgressClock = new Stopwatch();

        private void InitializeMedia()
        {
            _mediaTimer.Tick += MediaTimer_Tick;
            VideoSpeed.ItemsSource = PlaybackSpeed.ItemsSource = new[] { .5, .75, 1, 1.25, 1.5, 2 };
            MediaPlaybackCache.CleanExpired();
        }

        private void ReleaseDocumentMedia()
        {
            CancelResourceRequest();
            StopPageGifs();
            CloseMediaPlayer();
            _mediaCache?.Dispose();
            _mediaCache = null;
            if (_clipboardMedia.Count > 0)
            {
                _clipboardElements.Clear();
                _clipboardAnimations.Clear();
                _clipboardMedia.Clear();
            }
            (_teachingSession?.Original ?? _document).Dispose();
        }

        private void StartPageMedia()
        {
            if (!_isTeachingMode) return;
            if (!_playingVideo && _playingSettings?.AcrossPages == true && (_mediaPlaying || MediaControls.Visibility != Visibility.Visible)) return;
            CloseMediaPlayer();
            var item = ActivePage.Elements.FirstOrDefault(e => e.IsMedia && e.MediaSettings?.AutoPlay == true && !_playback.Pose(e.Id).Hidden);
            if (item != null) PlayMedia(item, item.MediaSettings);
        }

        private async void PlayMedia(BoardElement item, MediaSettings settings)
        {
            CloseMediaPlayer();
            int generation = _mediaGeneration;
            _playingId = item.Id;
            _playingVideo = item.Type == BoardElementType.Video;
            _playingSettings = settings.Clone();
            _mediaName = item.Content;
            var media = _document.Media.Find(item.AssetId);
            MediaBar.Visibility = Visibility.Visible;
            MediaControls.Visibility = Visibility.Collapsed;
            MediaStatus.Text = "正在准备" + MediaKind + " · " + _mediaName;
            try
            {
                if (media == null || !media.ContentType.StartsWith(_playingVideo ? "video/" : "audio/", StringComparison.Ordinal))
                    throw new InvalidDataException("找不到" + MediaKind + "，请重新插入素材。");
                var cache = _mediaCache ?? (_mediaCache = new MediaPlaybackCache());
                string path = await Task.Run(() => cache.Prepare(media));
                if (generation != _mediaGeneration) return;
                var player = new MediaPlayer { Volume = MediaVolume.Value, ScrubbingEnabled = _playingVideo };
                _mediaPlayer = player;
                player.MediaOpened += MediaPlayer_Opened;
                player.MediaEnded += MediaPlayer_Ended;
                player.MediaFailed += MediaPlayer_Failed;
                _mediaProgressClock.Restart();
                _mediaTimer.Start();
                player.Open(new Uri(path));
            }
            catch (Exception error)
            {
                if (generation == _mediaGeneration) ShowMediaError(MediaKind + "无法打开。" + error.Message);
            }
        }

        private void MediaPlayer_Opened(object sender, EventArgs e)
        {
            if (!ReferenceEquals(sender, _mediaPlayer)) return;
            var player = _mediaPlayer;
            if (!player.NaturalDuration.HasTimeSpan || player.NaturalDuration.TimeSpan <= TimeSpan.Zero ||
                (_playingVideo ? !player.HasVideo || player.NaturalVideoWidth < 1 || player.NaturalVideoHeight < 1 : !player.HasAudio))
            {
                ShowMediaError("无法读取" + MediaKind + "时长或内容，请检查文件和系统解码支持。");
                return;
            }
            var duration = player.NaturalDuration.TimeSpan;
            _clipStart = TimeSpan.FromMilliseconds(_playingSettings.StartMs);
            _clipEnd = _playingSettings.EndMs == 0 ? duration : TimeSpan.FromMilliseconds(_playingSettings.EndMs);
            if (_clipEnd > duration) _clipEnd = duration;
            if (_clipStart >= _clipEnd)
            {
                ShowMediaError(MediaKind + "起点超过文件时长，请在备课时调整片段。");
                return;
            }
            _syncingMedia = true;
            MediaPosition.Minimum = 0;
            MediaPosition.Maximum = _clipEnd.TotalSeconds;
            MediaPosition.Minimum = _clipStart.TotalSeconds;
            MediaPosition.Value = _clipStart.TotalSeconds;
            _syncingMedia = false;
            MediaControls.Visibility = Visibility.Visible;
            if (_playingVideo)
            {
                try { OpenVideoSurface(player); }
                catch (Exception error) { ShowMediaError("视频画面无法打开。" + error.Message); return; }
            }
            player.Position = _clipStart;
            SetMediaPlaying(!_desktopActive);
        }

        private void MediaPlayer_Ended(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _mediaPlayer) && _mediaPlaying) EndClip();
        }

        private void MediaPlayer_Failed(object sender, ExceptionEventArgs e)
        {
            if (!ReferenceEquals(sender, _mediaPlayer)) return;
            ApplicationLog.Error("Media playback failed.", e.ErrorException);
            ShowMediaError("播放失败，请检查素材、音频输出和系统解码支持。可关闭提示继续授课。");
        }

        private void MediaTimer_Tick(object sender, EventArgs e)
        {
            if (_mediaPlayer == null) return;
            if (MediaControls.Visibility != Visibility.Visible)
            {
                if (_mediaProgressClock.ElapsedMilliseconds > 12000) ShowMediaError(MediaKind + "打开超时，请检查素材或系统解码支持。");
                return;
            }
            if (!_mediaPlaying) return;
            var position = _mediaPlayer.Position;
            if (position != _lastMediaPosition || MediaPosition.IsMouseCaptureWithin)
            {
                _lastMediaPosition = position;
                _mediaProgressClock.Restart();
            }
            else if (_mediaProgressClock.ElapsedMilliseconds > 5000)
            {
                ShowMediaError("播放进度停滞，请检查系统解码和音频输出设备。可关闭提示继续授课。");
                return;
            }
            if (position >= _clipEnd) EndClip();
            else if (!MediaPosition.IsMouseCaptureWithin) SyncMediaPosition(position);
        }

        private void EndClip()
        {
            if (!_playingSettings.Loop) SetMediaPlaying(false);
            _mediaPlayer.Position = _clipStart;
            SyncMediaPosition(_clipStart);
            if (_playingSettings.Loop)
            {
                _mediaProgressClock.Restart();
                _mediaPlayer.Play();
            }
        }

        private void SetMediaPlaying(bool playing)
        {
            if (playing && _playingVideo) ResumeVideoInk();
            _mediaPlaying = playing;
            if (playing)
            {
                if (_mediaPlayer.Position >= _clipEnd) _mediaPlayer.Position = _clipStart;
                _mediaProgressClock.Restart();
                _mediaPlayer.Play();
                _mediaTimer.Start();
            }
            else
            {
                _mediaPlayer.Pause();
                _mediaTimer.Stop();
            }
            ToggleMedia.Content = playing ? "暂停" : "播放";
            SyncMediaPosition(_mediaPlayer.Position);
        }

        private void SyncMediaPosition(TimeSpan position)
        {
            _syncingMedia = true;
            MediaPosition.Value = position.TotalSeconds;
            _syncingMedia = false;
            MediaStatus.Text = FormatMediaTime(position) + " / " + FormatMediaTime(_clipEnd) +
                (_playingSettings.Loop ? " · 循环" : "") + "   " + _mediaName;
            MediaStatus.ToolTip = MediaStatus.Text;
        }

        private static string FormatMediaTime(TimeSpan time) => ((int)time.TotalMinutes).ToString("00") + ":" + time.Seconds.ToString("00");

        private void ToggleMedia_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer != null) SetMediaPlaying(!_mediaPlaying);
        }

        private void StopMedia_Click(object sender, RoutedEventArgs e)
        {
            if (_mediaPlayer == null) return;
            SetMediaPlaying(false);
            _mediaPlayer.Position = _clipStart;
            SyncMediaPosition(_clipStart);
        }

        private void MediaPosition_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_syncingMedia || _mediaPlayer == null || MediaControls.Visibility != Visibility.Visible) return;
            var position = TimeSpan.FromSeconds(e.NewValue);
            _mediaPlayer.Position = position;
            SyncMediaPosition(position);
        }

        private void MediaVolume_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_mediaPlayer != null) _mediaPlayer.Volume = e.NewValue;
        }

        private void CloseMedia_Click(object sender, RoutedEventArgs e) => CloseMediaPlayer();

        private void CloseMediaPlayer()
        {
            _mediaGeneration++;
            _mediaProgressClock.Reset();
            _mediaTimer.Stop();
            if (_playingVideo) CloseVideoSurface();
            _playingVideo = false;
            var player = _mediaPlayer;
            _mediaPlayer = null;
            if (player != null)
            {
                player.MediaOpened -= MediaPlayer_Opened;
                player.MediaEnded -= MediaPlayer_Ended;
                player.MediaFailed -= MediaPlayer_Failed;
                player.Close();
            }
            _mediaPlaying = false;
            _playingId = null;
            _playingSettings = null;
            MediaBar.Visibility = Visibility.Collapsed;
            MediaControls.Visibility = Visibility.Collapsed;
        }

        private void ShowMediaError(string message)
        {
            CloseMediaPlayer();
            MediaStatus.Text = message;
            MediaStatus.ToolTip = message;
            MediaBar.Visibility = Visibility.Visible;
        }
    }
}
