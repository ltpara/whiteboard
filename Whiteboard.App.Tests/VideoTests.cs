using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static readonly byte[] PixelPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO5qU1cAAAAASUVORK5CYII=");

        private static BoardElement AddTestPicture(BoardDocument doc)
        {
            var asset = new BoardAsset { Id = Guid.NewGuid().ToString("N"), ContentType = "image/png", FileName = "pixel.png", Data = PixelPng };
            doc.Assets.Add(asset);
            var picture = BoardElement.CreateImage(asset.Id, 320, 20, 100, 100);
            doc.Pages[0].Elements.Add(picture);
            return picture;
        }

        private static void VideoEditingAndStorage()
        {
            var doc = BoardDocument.CreateNew();
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "video-edit")), () => MessageBoxResult.Cancel);
            var history = Get<CommandHistory>(window, "_history");
            string poster = Path.Combine(_directory, "封面.png"), file = Path.Combine(_directory, "演示.mp4");
            File.WriteAllBytes(poster, PixelPng);
            File.WriteAllText(file, "placeholder A");
            Call(window, "InsertMedia", file, null, BoardElementType.Video);
            var video = doc.Pages[0].Elements.Single();
            string mediaId = video.AssetId;
            Assert(video.Type == BoardElementType.Video && window.VideoSettings.Visibility == Visibility.Visible &&
                window.AudioAcrossPages.Visibility == Visibility.Collapsed, "Missing video settings.");
            Call(window, "ChangeVideoCover", poster);
            string coverId = video.ImageAssetId;
            Assert(doc.Assets.Single().Id == coverId && ((Border)PlaybackVisual(window, video)).Child is Grid, "No video poster.");
            ClickInspector(window.ClearVideoCover);
            Assert(doc.Assets.Count == 0 && video.ImageAssetId == null, "Clear left an unused poster.");
            history.Undo();
            window.VideoSpeed.SelectedItem = 1.5;
            window.KeepVideoInk.IsChecked = true;
            window.AudioStart.Text = "0.25";
            window.AudioEnd.Text = "3.6";
            ClickInspector(window.ApplyAudioSettings);
            File.WriteAllText(file, "placeholder B");
            Call(window, "InsertMedia", file, video, BoardElementType.Video);
            Assert(doc.Media.Items.Count == 1 && video.AssetId != mediaId && video.ImageAssetId == coverId &&
                video.MediaSettings.StartMs == 0 && video.MediaSettings.Speed == 1, "Replace did not reset the clip and retain its poster.");
            history.Undo();
            Assert(video.MediaSettings.StartMs == 250 && video.MediaSettings.EndMs == 3600 && video.MediaSettings.Speed == 1.5 &&
                video.MediaSettings.KeepVideoInk && video.AssetId == mediaId, "Undo did not restore playback settings.");
            Call(window, "CopySelectedElement");
            Call(window, "DeleteSelectedElement");
            Assert(doc.Assets.Count == 0 && doc.Media.Items.Count == 0, "Deleting video leaked resources.");
            Call(window, "PasteClipboardElement");
            var copy = doc.Pages[0].Elements.Single();
            Assert(copy.Id != video.Id && copy.ImageAssetId == doc.Assets.Single().Id && copy.AssetId == doc.Media.Items.Single().Id,
                "Pasting video lost its poster or clip.");
            Call(window, "DuplicatePage", doc.Pages[0].Id);
            Call(window, "DeletePage", doc.Pages[0].Id);
            Assert(doc.Assets.Count == 1 && doc.Media.Items.Count == 1, "Deleting one page broke a shared poster or clip.");
            File.Delete(file);
            File.Delete(poster);
            string lesson = Path.Combine(_directory, "video-edit.wboard");
            var store = new BoardDocumentStore();
            store.Save(lesson, doc);
            using (var reopened = store.Open(lesson))
            {
                var restored = reopened.Pages[0].Elements.Single();
                Assert(restored.MediaSettings.Speed == 1.5 && restored.MediaSettings.KeepVideoInk && restored.MediaSettings.EndMs == 3600 &&
                    restored.ImageAssetId == reopened.Assets.Single().Id && restored.AssetId == reopened.Media.Items.Single().Id,
                    "Video settings or poster did not survive save and reopen.");
            }
        }

        private static Color VideoPixel(FrameworkElement surface)
        {
            var size = new Size(320, 180);
            surface.Measure(size);
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            var pixels = new RenderTargetBitmap(320, 180, 96, 96, PixelFormats.Pbgra32);
            pixels.Render(surface);
            byte[] sample = new byte[4];
            pixels.CopyPixels(new Int32Rect(160, 90, 1, 1), sample, 4, 0);
            return Color.FromArgb(sample[3], sample[2], sample[1], sample[0]);
        }

        private static void VideoPlaybackAndInk(string fixture)
        {
            string original = Path.Combine(_directory, "实验演示.mp4");
            File.Copy(fixture, original);
            var doc = BoardDocument.CreateNew();
            doc.Pages.Add(BoardPage.Create("下一页"));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "video-real")), () => MessageBoxResult.Cancel);
            Call(window, "InsertMedia", original, null, BoardElementType.Video);
            File.Delete(original);
            var video = doc.Pages[0].Elements.Single();
            window.AudioStart.Text = "0.15";
            window.AudioEnd.Text = "4.4";
            window.VideoSpeed.SelectedItem = .75;
            window.KeepVideoInk.IsChecked = true;
            ClickInspector(window.ApplyAudioSettings);
            Call(window, "EnterTeachingMode");
            Call(window, "TriggerPlaybackLink", video.Id);
            bool openedPaused = false;
            window.RunDesktopSession(() =>
            {
                WaitForMedia(() => window.MediaControls.Visibility == Visibility.Visible, window, "Video failed to prepare on desktop.");
                openedPaused = !Get<bool>(window, "_mediaPlaying");
                return null;
            });
            Assert(openedPaused, "Opening video began playing during desktop ink.");
            WaitForMedia(() => Get<bool>(window, "_mediaPlaying"), window, "MP4 failed to open.");
            var player = Get<MediaPlayer>(window, "_mediaPlayer");
            var surface = Get<Viewbox>(window, "_videoSurface");
            Assert(player.HasVideo && player.SpeedRatio == .75 && window.VideoControls.Visibility == Visibility.Visible &&
                Math.Abs(window.MediaPosition.Minimum - .15) < .001 && Math.Abs(window.MediaPosition.Maximum - 4.4) < .001,
                "Incorrect MP4 controls, speed or trim.");
            Assert(surface.Parent == PlaybackVisual(window, video), "Decoder is not on the canvas.");
            WaitForMedia(() => window.MediaPosition.Value > .45, window, "MP4 did not advance.");
            ClickInspector(window.AnnotateVideo);
            var ink = Get<InkCanvas>(window, "_videoInk");
            var paused = player.Position;
            WaitForTask(Task.Delay(150));
            Color red = VideoPixel(surface);
            Assert(red.R > 160 && red.B < 80 && red.G < 80, "Expected first red frame on the canvas, got " + red);
            Assert(!Get<bool>(window, "_mediaPlaying") && ink.IsHitTestVisible && Math.Abs((player.Position - paused).TotalSeconds) < .1,
                "Video was not paused for annotation.");
            var stroke = new Stroke(new StylusPointCollection { new StylusPoint(50, 40), new StylusPoint(125, 160) });
            ink.Strokes.Add(stroke);
            Call(window, "RenderCanvas");
            ClickInspector(window.VideoFullscreen);
            Assert(window.FullscreenVideoHost.Child == surface && window.MediaBar.Parent == window.FullscreenMediaBarHost &&
                Get<MediaPlayer>(window, "_mediaPlayer") == player && ink.Strokes.Count == 1 && Math.Abs((player.Position - paused).TotalSeconds) < .1,
                "Fullscreen reset the decoder or annotations.");
            window.MediaPosition.Value = 2.25;
            window.MediaVolume.Value = .31;
            window.PlaybackSpeed.SelectedItem = 1.5;
            WaitForMedia(() =>
            {
                var blue = VideoPixel(surface);
                return blue.B > 160 && blue.G < 80 && blue.R < 80;
            }, window, "Expected a paused blue frame after the fullscreen seek.", 1800);
            Assert(player.SpeedRatio == 1.5 && Math.Abs(player.Volume - .31) < .001 && Math.Abs(player.Position.TotalSeconds - 2.25) < .1,
                "Live MP4 controls did not reach the decoder.");
            ClickInspector(window.ToggleMedia);
            WaitForMedia(() => window.MediaPosition.Value > 2.6, window, "Video did not resume.");
            Assert(!ink.IsHitTestVisible && ink.Strokes.Count == 1, "Resume did not retain video ink.");
            ClickInspector(window.AnnotateVideo);
            ink.Strokes.Add(stroke.Clone());
            ClickInspector(window.UndoVideoInk);
            Assert(ink.Strokes.Count == 1, "Video ink undo failed.");
            using (var source = new HwndSource(new HwndSourceParameters("Video keys") { Width = 50, Height = 50, WindowStyle = unchecked((int)0x80000000) }))
            {
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                Call(window, "Window_PreviewKeyDown", window, key);
                Assert(key.Handled && Get<bool>(window, "_isTeachingMode") && surface.Parent == PlaybackVisual(window, video) &&
                    window.MediaBar.Parent == window.BoardLayoutGrid, "Escape did not restore inline video before leaving teaching mode.");
            }
            window.RetainVideoInk.IsChecked = false;
            ClickInspector(window.ToggleMedia);
            Assert(ink.Strokes.Count == 0 && Get<BoardDocument>(window, "_document").Pages[0].Strokes.Count == 0, "Resume leaked video annotations.");
            WaitForMedia(() => !Get<bool>(window, "_mediaPlaying"), window, "Trim did not stop video.");
            Assert(Math.Abs(window.MediaPosition.Value - .15) < .01 && window.MediaControls.Visibility == Visibility.Visible, "Clip did not return to its start.");
            Call(window, "NavigateTeachingPage", 1);
            Assert(Get<Viewbox>(window, "_videoSurface") == null && Get<MediaPlayer>(window, "_mediaPlayer") == null,
                "Video did not close when navigating.");
            Call(window, "ExitTeachingMode");
            Assert(video.MediaSettings.Speed == .75 && video.MediaSettings.KeepVideoInk && doc.Pages[0].Strokes.Count == 0,
                "Temporary video controls changed the original document.");
        }
    }
}
