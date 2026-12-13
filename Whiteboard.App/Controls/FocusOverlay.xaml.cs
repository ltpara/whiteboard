using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Whiteboard.App.Controls
{
    internal enum FocusMode { Spotlight, Curtain, Magnifier }

    public partial class FocusOverlay : UserControl
    {
        private FocusMode _mode;
        private Point _position;
        private bool _horizontal;
        private VisualBrush _view;

        public FocusOverlay() { InitializeComponent(); }

        internal void Open(FocusMode mode, FrameworkElement source)
        {
            Dismiss();
            _mode = mode;
            _horizontal = false;
            _position = new Point(.5, mode == FocusMode.Curtain ? .08 : .5);
            Toolbar.VerticalAlignment = VerticalAlignment.Bottom;
            Pin.Content = "移到上方";
            Direction.Content = "切为左右拖动";
            Title.Text = mode == FocusMode.Spotlight ? "聚光灯范围" : mode == FocusMode.Curtain ? "遮幕" : "放大镜倍率";
            Adjustment.Visibility = ValueLabel.Visibility = mode == FocusMode.Curtain ? Visibility.Collapsed : Visibility.Visible;
            Direction.Visibility = mode == FocusMode.Curtain ? Visibility.Visible : Visibility.Collapsed;
            Curtain.Visibility = Hem.Visibility = Direction.Visibility;
            Shade.Visibility = mode == FocusMode.Spotlight ? Visibility.Visible : Visibility.Collapsed;
            Lens.Visibility = mode == FocusMode.Curtain ? Visibility.Collapsed : Visibility.Visible;
            Adjustment.Minimum = mode == FocusMode.Magnifier ? 1.25 : 5;
            Adjustment.Maximum = mode == FocusMode.Magnifier ? 5 : 50;
            Adjustment.TickFrequency = mode == FocusMode.Magnifier ? .25 : 1;
            Adjustment.IsSnapToTickEnabled = true;
            Adjustment.Value = mode == FocusMode.Magnifier ? 2 : 22;
            if (mode == FocusMode.Magnifier)
            {
                _view = new VisualBrush(source) { ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill, AutoLayoutContent = false };
                Lens.Fill = _view;
            }
            Visibility = Visibility.Visible;
            Redraw();
        }

        public void Dismiss()
        {
            if (Surface.IsMouseCaptured) Surface.ReleaseMouseCapture();
            Visibility = Visibility.Collapsed;
            Lens.Fill = null;
            if (_view != null) _view.Visual = null;
            _view = null;
        }

        private void Surface_Down(object sender, MouseButtonEventArgs e)
        {
            Surface.CaptureMouse();
            MoveTo(e.GetPosition(Surface));
            e.Handled = true;
        }

        private void Surface_Move(object sender, MouseEventArgs e)
        {
            if (Surface.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) MoveTo(e.GetPosition(Surface));
        }

        private void Surface_Up(object sender, MouseButtonEventArgs e)
        {
            if (!Surface.IsMouseCaptured) return;
            MoveTo(e.GetPosition(Surface));
            Surface.ReleaseMouseCapture();
            e.Handled = true;
        }

        internal void MoveTo(Point point)
        {
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            _position = new Point(Math.Max(0, Math.Min(1, point.X / ActualWidth)), Math.Max(0, Math.Min(1, point.Y / ActualHeight)));
            Redraw();
        }

        private void Overlay_SizeChanged(object sender, SizeChangedEventArgs e) => Redraw();
        private void Adjustment_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => Redraw();
        private void Close_Click(object sender, RoutedEventArgs e) => Dismiss();

        private void Pin_Click(object sender, RoutedEventArgs e)
        {
            bool toTop = Toolbar.VerticalAlignment == VerticalAlignment.Bottom;
            Toolbar.VerticalAlignment = toTop ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            Pin.Content = toTop ? "移到底部" : "移到上方";
        }

        private void Direction_Click(object sender, RoutedEventArgs e)
        {
            _horizontal = !_horizontal;
            _position = new Point(_position.Y, _position.X);
            Direction.Content = _horizontal ? "切为上下拖动" : "切为左右拖动";
            Redraw();
        }

        private void Redraw()
        {
            if (Visibility != Visibility.Visible || ActualWidth <= 0 || ActualHeight <= 0) return;
            double w = ActualWidth, h = ActualHeight;
            var center = new Point(w * _position.X, h * _position.Y);
            if (_mode == FocusMode.Curtain)
            {
                Surface.Cursor = _horizontal ? Cursors.SizeWE : Cursors.SizeNS;
                double left = _horizontal ? center.X : 0, top = _horizontal ? 0 : center.Y;
                Canvas.SetLeft(Curtain, left);
                Canvas.SetTop(Curtain, top);
                Curtain.Width = w - left;
                Curtain.Height = h - top;
                Hem.Width = _horizontal ? 8 : Math.Min(w, 100);
                Hem.Height = _horizontal ? Math.Min(h, 100) : 8;
                Canvas.SetLeft(Hem, _horizontal ? Math.Max(0, Math.Min(w - 8, left - 4)) : (w - Hem.Width) / 2);
                Canvas.SetTop(Hem, _horizontal ? (h - Hem.Height) / 2 : Math.Max(0, Math.Min(h - 8, top - 4)));
                return;
            }
            Surface.Cursor = Cursors.SizeAll;
            double radius = Math.Min(w, h) * (_mode == FocusMode.Spotlight ? Adjustment.Value / 100 : .21);
            Lens.Width = Lens.Height = 2 * radius;
            Canvas.SetLeft(Lens, center.X - radius);
            Canvas.SetTop(Lens, center.Y - radius);
            if (_mode == FocusMode.Spotlight)
            {
                Shade.Data = new CombinedGeometry(GeometryCombineMode.Exclude,
                    new RectangleGeometry(new Rect(0, 0, w, h)), new EllipseGeometry(center, radius, radius));
                ValueLabel.Text = Adjustment.Value.ToString("0") + "%";
            }
            else if (_view != null)
            {
                double sample = radius / Adjustment.Value;
                _view.Viewbox = new Rect(center.X - sample, center.Y - sample, sample * 2, sample * 2);
                ValueLabel.Text = Adjustment.Value.ToString("0.##") + "×";
            }
        }
    }
}
