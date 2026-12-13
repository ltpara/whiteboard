using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        [DllImport("user32.dll")]
        private static extern IntPtr WindowFromPoint(NativePoint point);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativePoint { public int X, Y; }

        private static void DesktopOverlayHitTesting()
        {
            // Only query the window under one point of our test card. Never capture screen pixels or inject input.
            var card = new Window { Background = Brushes.DarkSlateBlue, WindowStyle = WindowStyle.None,
                ShowInTaskbar = false, ShowActivated = false, Topmost = true,
                Left = 64, Top = 64, Width = 340, Height = 170 };
            var overlay = new DesktopInkWindow { Left = 64, Top = 64, Width = 340, Height = 170,
                ShowActivated = false, ShowInTaskbar = false };
            try
            {
                card.Show();
                overlay.Show();
                var pixel = card.PointToScreen(new Point(50, 35));
                var point = new NativePoint { X = (int)pixel.X, Y = (int)pixel.Y };
                var top = new WindowInteropHelper(overlay).Handle;
                var bottom = new WindowInteropHelper(card).Handle;
                WaitForTask(Task.Delay(180));
                Assert(overlay.Topmost && WindowFromPoint(point) == top, "Ink overlay is not the input target.");
                ClickInspector(overlay.Interact);
                WaitForTask(Task.Delay(120));
                Assert(WindowFromPoint(point) == bottom, "Desktop interaction failed to pass through to the test card.");
                ClickInspector(overlay.Blue);
                WaitForTask(Task.Delay(120));
                Assert(WindowFromPoint(point) == top, "Selecting the pen did not restore the ink target.");
                ClickInspector(overlay.Back);
                Assert(!overlay.IsVisible && WindowFromPoint(point) == bottom, "Return did not close the top-level window.");
            }
            finally { if (overlay.IsVisible) overlay.Close(); card.Close(); }
        }

        private static void CaptureAndDesktopInkPreserveLesson()
        {
            var doc = BoardDocument.CreateNew();
            var shape = BoardElement.CreateShape(BoardElementType.Rectangle, 60, 40);
            doc.Pages[0].Elements.Add(shape);
            doc.Pages[0].Animations.Add(CueFor(shape, AnimationEffect.Move, 2000));
            var window = CreateWindow(doc, new RecoveryStore(Path.Combine(_directory, "capture")), () => MessageBoxResult.Cancel);
            Call(window, "EnterTeachingMode");
            var live = Get<BoardDocument>(window, "_document");
            var history = Get<CommandHistory>(window, "_history");
            var capture = window.CaptureTool;
            var size = new Size(640, 360);
            window.BoardViewportFrame.Measure(size);
            window.BoardViewportFrame.Arrange(new Rect(size));
            ClickInspector(window.TeachingCapture);
            Assert(capture.Frame.Source != null, "Classroom screenshot did not capture viewport.");
            ClickInspector(capture.Cancel);
            Assert(!history.CanUndo && capture.Frame.Source == null, "Canceled screenshot wrote to the lesson.");
            var art = new DrawingVisual();
            using (var dc = art.RenderOpen()) dc.DrawRectangle(Brushes.LimeGreen, null, new Rect(0, 0, 1280, 720));
            var pixels = new RenderTargetBitmap(1280, 720, 96, 96, PixelFormats.Pbgra32);
            pixels.Render(art);
            pixels.Freeze();
            capture.Begin(pixels);
            var square = new Size(640, 640);
            capture.Measure(square);
            capture.Arrange(new Rect(square));
            capture.UpdateLayout();
            Assert(capture.Surface.RenderSize == size, "Letterboxing must keep the original image proportions.");
            capture.Extend(new Point(260, 180));
            capture.Extend(new Point(60, 80));
            ClickInspector(capture.Insert);
            var asset = live.Assets.Single();
            BitmapSource image = (BitmapImage)Call(window, "GetImageSource", asset.Id);
            Assert(image.PixelWidth == 400 && image.PixelHeight == 200 && live.Pages[0].Elements.Last().AssetId == asset.Id,
                "Rectangle capture missed the device scale or reverse drag.");
            history.Undo();
            Assert(live.Assets.Count == 0 && live.Pages[0].Elements.Count == 1, "Screenshot undo left material behind.");
            ClickInspector(window.TeachingNextButton);
            Call(window, "TickPlayback", 500);
            var playback = Get<PagePlayback>(window, "_playback");
            var timer = Get<DispatcherTimer>(window, "_playbackTimer");
            var before = playback.Elapsed;
            bool paused = false;
            BitmapSource annotated = null;
            window.RunDesktopSession(() =>
            {
                var desktop = new DesktopInkWindow();
                desktop.Ink.Strokes.Add(new Stroke(new StylusPointCollection { new StylusPoint(40, 60), new StylusPoint(120, 60) },
                    new DrawingAttributes { Width = 6, Height = 6, Color = Colors.Red }));
                ClickInspector(desktop.Interact);
                bool hidden = desktop.Ink.Visibility == Visibility.Collapsed;
                ClickInspector(desktop.Blue);
                WaitForTask(Task.Delay(130));
                paused = hidden && desktop.Ink.Visibility == Visibility.Visible && desktop.Ink.Strokes.Count == 1 &&
                    !timer.IsEnabled && playback.Elapsed == before;
                annotated = DesktopInkWindow.DrawAnnotations(pixels, desktop.Ink.Strokes, size);
                ClickInspector(desktop.Clear);
                desktop.Close();
                return annotated;
            });
            Assert(paused && timer.IsEnabled && playback.Elapsed == before && Get<PagePlayback>(window, "_playback") == playback &&
                Get<string>(window, "_activePageId") == doc.Pages[0].Id && capture.Frame.Source == annotated && annotated != null,
                "Leaving and returning from desktop changed classroom progress.");
            int Sample(BitmapSource bitmap, int x, int y)
            {
                var value = new int[1];
                var rgba = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
                rgba.CopyPixels(new Int32Rect(x, y, 1, 1), value, 4, 0);
                return value[0];
            }
            Assert((Sample(annotated, 150, 120) & 0xffffff) == 0xff0000, "Desktop ink was not scaled onto the synthetic screen.");
            capture.Measure(size);
            capture.Arrange(new Rect(size));
            capture.UpdateLayout();
            Assert(capture.Surface.RenderSize == size, "Restoring screen capture did not size the drawing area.");
            capture.FreeMode.IsChecked = true;
            capture.Extend(new Point(30, 30));
            capture.Extend(new Point(230, 30));
            capture.Extend(new Point(30, 230));
            ClickInspector(capture.Insert);
            var crop = (BitmapSource)Call(window, "GetImageSource", live.Assets.Single().Id);
            Assert(Sample(crop, 320, 320) == 0 && (Sample(crop, 90, 60) & 0x00ffffff) == 0xff0000,
                "Freehand capture included outside pixels or lost ink.");
            history.Undo();
            Call(window, "ExitTeachingMode");
            Assert(doc.Assets.Count == 0 && doc.Pages[0].Elements.Count == 1 && !Get<bool>(window, "_isDirty"), "Capture affected preparation.");
        }
    }
}
