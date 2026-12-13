using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void TeachingCapture_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            FocusTool.Dismiss();
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            try
            {
                BoardViewportFrame.UpdateLayout();
                double width = BoardViewportFrame.ActualWidth, height = BoardViewportFrame.ActualHeight;
                if (width < 1 || height < 1) throw new InvalidOperationException("请先展开授课窗口。");
                var dpi = VisualTreeHelper.GetDpi(BoardViewportFrame);
                double scale = Math.Min(dpi.DpiScaleX, 4800 / Math.Max(width, height));
                var snapshot = new RenderTargetBitmap((int)Math.Ceiling(width * scale), (int)Math.Ceiling(height * scale),
                    96 * scale, 96 * scale, PixelFormats.Pbgra32);
                snapshot.Render(BoardViewportFrame);
                snapshot.Freeze();
                CaptureTool.Begin(snapshot);
            }
            catch (Exception error) { ResourceMessage("无法截取当前页面。" + error.Message); }
        }

        private void InsertCapturedImage(BitmapSource image)
        {
            if (!CanUseTeachingTools) return;
            try
            {
                var asset = PngAsset(image, "课堂截图.png");
                double scale = Math.Min(1, Math.Min(_document.CanvasWidth * .65 / image.PixelWidth, _document.CanvasHeight * .65 / image.PixelHeight));
                double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
                var element = BoardElement.CreateImage(asset.Id, (_document.CanvasWidth - w) / 2, (_document.CanvasHeight - h) / 2, w, h);
                AddImageElement(asset, element, DecodeImage(asset.Data));
            }
            catch (Exception error) { ResourceMessage("无法插入截图。" + error.Message); }
        }

        private void TeachingDesktop_Click(object sender, RoutedEventArgs e) => RunDesktopSession(ShowDesktopInk);

        private BitmapSource ShowDesktopInk()
        {
            var desktop = new DesktopInkWindow();
            desktop.Locate(this);
            Hide();
            try
            {
                desktop.ShowDialog();
                return desktop.Captured;
            }
            finally
            {
                if (CanUseTeachingTools) { Show(); Activate(); }
            }
        }

        private bool _desktopActive;

        internal void RunDesktopSession(Func<BitmapSource> showOverlay)
        {
            if (!CanUseTeachingTools || _desktopActive) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            int generation = _mediaGeneration;
            bool resumeMedia = _mediaPlaying || (_playingId != null && MediaControls.Visibility != Visibility.Visible);
            if (_mediaPlaying) SetMediaPlaying(false);
            _desktopActive = true;
            _playbackTimer.Stop();
            _playbackClock.Stop();
            _gifTimer.Stop();
            _gifClock.Stop();
            BitmapSource captured = null;
            try
            {
                captured = showOverlay();
            }
            catch (Exception error) { ResourceMessage("无法启动桌面批注。" + error.Message); }
            finally
            {
                _desktopActive = false;
                if (CanUseTeachingTools)
                {
                    StartPlaybackClock();
                    RefreshGifTimer();
                    if (resumeMedia && generation == _mediaGeneration && _mediaPlayer != null &&
                        MediaControls.Visibility == Visibility.Visible) SetMediaPlaying(true);
                }
            }
            if (captured != null && CanUseTeachingTools) CaptureTool.Begin(captured);
        }
    }
}
