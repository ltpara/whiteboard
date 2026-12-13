using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, GifPlayer> _gifs = new Dictionary<string, GifPlayer>();
        private readonly Dictionary<string, List<Border>> _gifViews = new Dictionary<string, List<Border>>();
        private readonly DispatcherTimer _gifTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
        private readonly Stopwatch _gifClock = new Stopwatch();
        private string _gifPage;

        private void StopPageGifs()
        {
            _gifTimer.Stop();
            _gifClock.Reset();
            foreach (var gif in _gifs.Values) gif?.Dispose();
            _gifs.Clear();
            _gifViews.Clear();
            _gifPage = null;
        }

        private void BeginGifRender(BoardPage page)
        {
            if (_gifPage != page.Id || !_isTeachingMode) StopPageGifs();
            _gifViews.Clear();
            if (!_isTeachingMode) return;
            _gifPage = page.Id;
            if (_gifs.Count == 0) return;
            var keys = new HashSet<string>(page.Elements.Where(e => e.Type == BoardElementType.Image).Select(GifKey));
            foreach (var unused in _gifs.Keys.Where(key => !keys.Contains(key)).ToArray())
            {
                _gifs[unused]?.Dispose();
                _gifs.Remove(unused);
            }
        }

        private static string GifKey(BoardElement element) => element.Picture?.TransparentColor == null
            ? element.AssetId : element.AssetId + ":" + element.Picture.TransparentColor + ":" + element.Picture.Tolerance;

        private void BindGif(BoardElement element, Border host)
        {
            if (!_isTeachingMode) return;
            string id = GifKey(element);
            if (!_gifs.TryGetValue(id, out var player))
            {
                var asset = FindAsset(element.AssetId);
                if (asset?.ContentType != "image/gif") return;
                try
                {
                    long available = 8000000L - _gifs.Values.Sum(g => g?.Pixels ?? 0);
                    Color? key = element.Picture?.TransparentColor == null ? (Color?)null : PictureView.Parse(element.Picture.TransparentColor);
                    player = GifPlayer.Open(asset.Data, available, key, element.Picture?.Tolerance ?? 0);
                }
                catch (Exception error) { GifFallback(host, error); }
                _gifs[id] = player;
            }
            if (player == null) return;
            ((Image)host.Child).Source = player.Image;
            if (!_gifViews.TryGetValue(id, out var hosts)) _gifViews[id] = hosts = new List<Border>();
            hosts.Add(host);
        }

        private static void GifFallback(Border host, Exception error)
        {
            ApplicationLog.Error("Animated GIF unavailable. Showing the static image.", error);
            host.ToolTip = "动图暂时无法播放，已显示静态图片。" + error.Message;
        }

        private void RefreshGifTimer()
        {
            if (!_desktopActive && _gifViews.Any(pair => _gifs[pair.Key]?.Finished == false && pair.Value.Any(IsGifVisible)))
            {
                if (!_gifTimer.IsEnabled) { _gifClock.Restart(); _gifTimer.Start(); }
            }
            else { _gifTimer.Stop(); _gifClock.Reset(); }
        }

        private static bool IsGifVisible(Border host) => host.Visibility == Visibility.Visible && host.Opacity > 0 &&
            (!(host.Parent is ObjectMaskView mask) || (mask.Visibility == Visibility.Visible && mask.Opacity > 0 && !host.Clip.IsEmpty()));

        private void GifTimer_Tick(object sender, EventArgs e)
        {
            int elapsed = (int)Math.Min(250, _gifClock.ElapsedMilliseconds);
            _gifClock.Restart();
            foreach (var pair in _gifViews)
            {
                var player = _gifs[pair.Key];
                if (player == null || player.Finished || !pair.Value.Any(IsGifVisible)) continue;
                try { player.Advance(elapsed); }
                catch (Exception error)
                {
                    player.Dispose();
                    _gifs[pair.Key] = null;
                    foreach (var host in pair.Value)
                    {
                        var element = FindElement((host.Parent as ObjectMaskView)?.Tag as string ?? host.Tag as string);
                        if (element != null) ((Image)host.Child).Source = PictureView.KeyColor(GetImageSource(element.AssetId), element.Picture);
                        GifFallback(host, error);
                    }
                }
            }
            RefreshGifTimer();
        }
    }
}
