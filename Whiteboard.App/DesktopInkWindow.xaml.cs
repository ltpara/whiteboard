using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Drawing = System.Drawing;
using System.Drawing.Imaging;
using Screen = System.Windows.Forms.Screen;

namespace Whiteboard.App
{
    internal partial class DesktopInkWindow : Window
    {
        private bool _closed;
        internal BitmapSource Captured { get; private set; }

        internal DesktopInkWindow()
        {
            InitializeComponent();
            Closed += (sender, e) => _closed = true;
            Pen_Click(Red, null);
        }

        internal void Locate(Window lesson)
        {
            var handle = new WindowInteropHelper(lesson).Handle;
            var screen = Screen.FromHandle(handle).Bounds;
            var transform = HwndSource.FromHwnd(handle).CompositionTarget.TransformFromDevice;
            var area = Rect.Transform(new Rect(screen.X, screen.Y, screen.Width, screen.Height), transform);
            Left = area.Left;
            Top = area.Top;
            Width = area.Width;
            Height = area.Height;
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
        }

        private void Interact_Click(object sender, RoutedEventArgs e)
        {
            bool show = Ink.Visibility != Visibility.Visible;
            Ink.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            Interact.Content = show ? "操作桌面" : "继续批注";
        }

        private void Pen_Click(object sender, RoutedEventArgs e)
        {
            Ink.Visibility = Visibility.Visible;
            Interact.Content = "操作桌面";
            Ink.EditingMode = InkCanvasEditingMode.Ink;
            Ink.DefaultDrawingAttributes = new DrawingAttributes { Color = sender == Red ? Colors.OrangeRed : Colors.DodgerBlue,
                Width = 4, Height = 4, FitToCurve = true };
        }

        private void Eraser_Click(object sender, RoutedEventArgs e)
        {
            Ink.Visibility = Visibility.Visible;
            Interact.Content = "操作桌面";
            Ink.EditingMode = InkCanvasEditingMode.EraseByStroke;
        }

        private void MoveBar_Click(object sender, RoutedEventArgs e)
        {
            bool toTop = Bar.VerticalAlignment == VerticalAlignment.Bottom;
            Bar.VerticalAlignment = toTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            MoveBar.Content = toTop ? "移到底部" : "移到上方";
        }

        private void Clear_Click(object sender, RoutedEventArgs e) => Ink.Strokes.Clear();
        private void Back_Click(object sender, RoutedEventArgs e) => Close();

        internal static BitmapSource DrawAnnotations(BitmapSource screen, StrokeCollection strokes, Size logicalSize)
        {
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.DrawImage(screen, new Rect(0, 0, screen.PixelWidth, screen.PixelHeight));
                dc.PushTransform(new ScaleTransform(screen.PixelWidth / logicalSize.Width, screen.PixelHeight / logicalSize.Height));
                strokes.Draw(dc);
                dc.Pop();
            }
            var result = new RenderTargetBitmap(screen.PixelWidth, screen.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            result.Render(drawing);
            result.Freeze();
            return result;
        }

        private async void Capture_Click(object sender, RoutedEventArgs e)
        {
            bool includeInk = Ink.Visibility == Visibility.Visible;
            Bar.Visibility = Visibility.Hidden;
            Ink.Visibility = Visibility.Hidden;
            try
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                await Task.Delay(120);
                if (_closed) return;
                var area = Screen.FromHandle(new WindowInteropHelper(this).Handle).Bounds;
                if ((long)area.Width * area.Height > 25000000) throw new InvalidOperationException("屏幕分辨率超出截图上限。");
                using (var image = new Drawing.Bitmap(area.Width, area.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb))
                {
                    using (var graphics = Drawing.Graphics.FromImage(image))
                        graphics.CopyFromScreen(area.Location, Drawing.Point.Empty, area.Size,
                            Drawing.CopyPixelOperation.SourceCopy);
                    var data = image.LockBits(new Drawing.Rectangle(Drawing.Point.Empty, area.Size), ImageLockMode.ReadOnly, image.PixelFormat);
                    try
                    {
                        Captured = BitmapSource.Create(area.Width, area.Height, 96, 96, PixelFormats.Bgr32, null,
                            data.Scan0, data.Stride * area.Height, data.Stride);
                        Captured.Freeze();
                    }
                    finally { image.UnlockBits(data); }
                }
                if (includeInk && Ink.Strokes.Count > 0)
                    Captured = DrawAnnotations(Captured, Ink.Strokes, RenderSize);
                Close();
            }
            catch (Exception error)
            {
                Bar.Visibility = Visibility.Visible;
                Ink.Visibility = includeInk ? Visibility.Visible : Visibility.Collapsed;
                MessageBox.Show(this, "无法截取屏幕。" + error.Message, "桌面批注", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}
