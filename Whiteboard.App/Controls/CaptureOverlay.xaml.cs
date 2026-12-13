using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Whiteboard.App.Controls
{
    public partial class CaptureOverlay : UserControl
    {
        private readonly List<Point> _points = new List<Point>();
        private Geometry _selection;
        public event Action<BitmapSource> Completed;

        public CaptureOverlay() { InitializeComponent(); }

        public void Begin(BitmapSource image)
        {
            Frame.Source = image;
            Options.VerticalAlignment = VerticalAlignment.Top;
            Relocate.Content = "移到底部";
            Visibility = Visibility.Visible;
            ClearArea();
        }

        public void Dismiss()
        {
            if (Surface.IsMouseCaptured) Surface.ReleaseMouseCapture();
            Visibility = Visibility.Collapsed;
            Frame.Source = null;
            ClearArea();
        }

        private void ClearArea()
        {
            _points.Clear();
            _selection = null;
            Outline.Data = Mask.Data = null;
            Insert.IsEnabled = false;
        }

        private void Surface_SizeChanged(object sender, SizeChangedEventArgs e) => ClearArea();
        private void ChangeMode(object sender, RoutedEventArgs e) => ClearArea();
        private void Cancel_Click(object sender, RoutedEventArgs e) => Dismiss();
        private void Relocate_Click(object sender, RoutedEventArgs e)
        {
            bool top = Options.VerticalAlignment == VerticalAlignment.Top;
            Options.VerticalAlignment = top ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            Relocate.Content = top ? "移到上方" : "移到底部";
        }

        private void PointerDown(object sender, MouseButtonEventArgs e)
        {
            ClearArea();
            Surface.CaptureMouse();
            Extend(e.GetPosition(Surface));
            e.Handled = true;
        }

        private void PointerMove(object sender, MouseEventArgs e)
        {
            if (Surface.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) Extend(e.GetPosition(Surface));
        }

        private void PointerUp(object sender, MouseButtonEventArgs e)
        {
            if (!Surface.IsMouseCaptured) return;
            Extend(e.GetPosition(Surface));
            Surface.ReleaseMouseCapture();
            if (_selection == null || _selection.GetArea() < 4) ClearArea();
            e.Handled = true;
        }

        internal void Extend(Point point)
        {
            point.X = Math.Min(Surface.ActualWidth, Math.Max(0, point.X));
            point.Y = Math.Min(Surface.ActualHeight, Math.Max(0, point.Y));
            if (_points.Count == 0) { _points.Add(point); return; }
            if (FreeMode.IsChecked == true)
            {
                if ((point - _points[_points.Count - 1]).LengthSquared < 1 || _points.Count >= 4096) return;
                _points.Add(point);
                var region = new StreamGeometry();
                using (var path = region.Open())
                {
                    path.BeginFigure(_points[0], true, true);
                    path.PolyLineTo(_points, true, true);
                }
                region.Freeze();
                _selection = region;
            }
            else _selection = new RectangleGeometry(new Rect(_points[0], point));
            Outline.Data = _selection;
            Mask.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(Surface.RenderSize)), _selection);
            Insert.IsEnabled = _selection.Bounds.Width >= 2 && _selection.Bounds.Height >= 2;
        }

        private void Insert_Click(object sender, RoutedEventArgs e)
        {
            if (_selection == null || _selection.GetArea() < 4 || !(Frame.Source is BitmapSource source)) return;
            double scaleX = source.PixelWidth / Surface.ActualWidth, scaleY = source.PixelHeight / Surface.ActualHeight;
            var bounds = _selection.Bounds;
            int x = (int)Math.Floor(bounds.Left * scaleX), y = (int)Math.Floor(bounds.Top * scaleY);
            int width = Math.Min(source.PixelWidth, (int)Math.Ceiling(bounds.Right * scaleX)) - x;
            int height = Math.Min(source.PixelHeight, (int)Math.Ceiling(bounds.Bottom * scaleY)) - y;
            if (width <= 0 || height <= 0) return;
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen())
            {
                dc.PushTransform(new MatrixTransform(scaleX, 0, 0, scaleY, -x, -y));
                dc.PushClip(_selection);
                dc.DrawImage(source, new Rect(Surface.RenderSize));
                dc.Pop();
                dc.Pop();
            }
            var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            result.Render(drawing);
            result.Freeze();
            Dismiss();
            Completed?.Invoke(result);
        }
    }
}
