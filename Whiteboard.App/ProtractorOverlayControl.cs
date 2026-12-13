using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Whiteboard.App
{
    /// <summary>Temporary 180-degree protractor overlay for aligning and reading angles.</summary>
    internal sealed class ProtractorOverlayControl : Grid
    {
        private readonly Canvas _boardCanvas;
        private readonly Button _closeButton;
        private readonly FrameworkElement _rotationGrip;
        private bool _moving, _rotating;
        private Point _start;
        private double _leftStart, _topStart, _rotationStart, _pointerAngleStart;
        private double _rotation;

        public ProtractorOverlayControl(Canvas boardCanvas)
        {
            _boardCanvas = boardCanvas ?? throw new ArgumentNullException(nameof(boardCanvas));
            Width = 390;
            Height = 232;
            Background = Brushes.Transparent;
            IsManipulationEnabled = true;
            RenderTransformOrigin = new Point(.5, .5);
            Children.Add(new ProtractorFace(Width, Height) { IsHitTestVisible = false });
            _rotationGrip = new Ellipse
            {
                Width = 22, Height = 22, Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(37, 109, 186)), StrokeThickness = 1.5,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 0, 0), ToolTip = "拖动旋转柄旋转量角器"
            };
            Children.Add(_rotationGrip);
            _closeButton = new Button
            {
                Content = "×", Width = 25, Height = 25, Padding = new Thickness(0), FontSize = 17,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 3, 4, 0), ToolTip = "移除量角器"
            };
            _closeButton.Click += (sender, args) => CloseRequested?.Invoke(this, EventArgs.Empty);
            Children.Add(_closeButton);
            PreviewMouseLeftButtonDown += Protractor_MouseDown;
            PreviewMouseMove += Protractor_MouseMove;
            PreviewMouseLeftButtonUp += Protractor_MouseUp;
            PreviewMouseWheel += Protractor_MouseWheel;
            LostMouseCapture += MouseCaptureLost;
            ManipulationStarting += ManipulationStart;
            ManipulationDelta += ManipulationChange;
            ManipulationCompleted += ManipulationEnd;
        }

        public event EventHandler CloseRequested;
        public bool IsInteractive => IsHitTestVisible;
        public double RotationDegrees => _rotation;

        public void SetInteractive(bool enabled)
        {
            IsHitTestVisible = enabled;
            Cursor = enabled ? Cursors.SizeAll : Cursors.Arrow;
        }

        public void MoveBy(Vector delta) => SetPosition(Left + delta.X, Top + delta.Y);

        public void RotateBy(double delta)
        {
            if (double.IsNaN(delta) || double.IsInfinity(delta)) return;
            _rotation = Normalize(_rotation + delta);
            RenderTransform = new RotateTransform(_rotation);
        }

        public Point GetBoardPointAtDegree(double degrees)
        {
            double radians = degrees * Math.PI / 180;
            return ToBoard(new Point(Width / 2 + 170 * Math.Cos(radians), Height - 24 - 170 * Math.Sin(radians)));
        }

        public double MeasureDegreeAt(Point boardPoint)
        {
            Point local = ToLocal(boardPoint);
            double angle = Math.Atan2(Height - 24 - local.Y, local.X - Width / 2) * 180 / Math.PI;
            return Math.Max(0, Math.Min(180, angle));
        }

        private void Protractor_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsChildOf(e.OriginalSource as DependencyObject, _closeButton)) return;
            Point point = e.GetPosition(_boardCanvas);
            _start = point;
            _leftStart = Left;
            _topStart = Top;
            if (IsChildOf(e.OriginalSource as DependencyObject, _rotationGrip))
            {
                _rotating = true;
                _rotationStart = _rotation;
                _pointerAngleStart = PointerAngle(point);
            }
            else _moving = true;
            CaptureMouse();
            e.Handled = true;
        }

        private void Protractor_MouseMove(object sender, MouseEventArgs e)
        {
            if ((!_moving && !_rotating) || e.LeftButton != MouseButtonState.Pressed) return;
            Point point = e.GetPosition(_boardCanvas);
            if (_moving) SetPosition(_leftStart + point.X - _start.X, _topStart + point.Y - _start.Y);
            else RotateTo(_rotationStart + Normalize(PointerAngle(point) - _pointerAngleStart));
            e.Handled = true;
        }

        private void Protractor_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_moving && !_rotating) return;
            _moving = _rotating = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }

        private void Protractor_MouseWheel(object sender, MouseWheelEventArgs e)
        {
            RotateBy(e.Delta > 0 ? 5 : -5);
            e.Handled = true;
        }

        private void MouseCaptureLost(object sender, MouseEventArgs e) => _moving = _rotating = false;

        private void ManipulationStart(object sender, ManipulationStartingEventArgs e)
        {
            e.ManipulationContainer = _boardCanvas;
            e.Mode = ManipulationModes.Translate | ManipulationModes.Rotate;
            e.Handled = true;
        }

        private void ManipulationChange(object sender, ManipulationDeltaEventArgs e)
        {
            MoveBy(e.DeltaManipulation.Translation);
            RotateBy(e.DeltaManipulation.Rotation);
            e.Handled = true;
        }

        private void ManipulationEnd(object sender, ManipulationCompletedEventArgs e) => e.Handled = true;

        private double PointerAngle(Point point)
        {
            Point center = ToBoard(new Point(Width / 2, Height / 2));
            return Math.Atan2(point.Y - center.Y, point.X - center.X) * 180 / Math.PI;
        }

        private void RotateTo(double degrees)
        {
            _rotation = Normalize(degrees);
            RenderTransform = new RotateTransform(_rotation);
        }

        private void SetPosition(double left, double top)
        {
            Canvas.SetLeft(this, Math.Max(-Width + 24, Math.Min(_boardCanvas.Width - 24, left)));
            Canvas.SetTop(this, Math.Max(-Height + 24, Math.Min(_boardCanvas.Height - 24, top)));
        }

        private double Left => double.IsNaN(Canvas.GetLeft(this)) ? 0 : Canvas.GetLeft(this);
        private double Top => double.IsNaN(Canvas.GetTop(this)) ? 0 : Canvas.GetTop(this);

        private Point ToBoard(Point local)
        {
            Point rotated = new RotateTransform(_rotation, Width / 2, Height / 2).Transform(local);
            return new Point(Left + rotated.X, Top + rotated.Y);
        }

        private Point ToLocal(Point board)
        {
            Point position = new Point(board.X - Left, board.Y - Top);
            return new RotateTransform(-_rotation, Width / 2, Height / 2).Transform(position);
        }

        private static bool IsChildOf(DependencyObject source, DependencyObject ancestor)
        {
            for (DependencyObject current = source; current != null; current = VisualTreeHelper.GetParent(current))
                if (current == ancestor) return true;
            return false;
        }

        private static double Normalize(double degrees)
        {
            degrees %= 360;
            if (degrees > 180) degrees -= 360;
            if (degrees < -180) degrees += 360;
            return degrees;
        }

        private sealed class ProtractorFace : FrameworkElement
        {
            private readonly double _width, _height;
            private readonly Brush _fill = new SolidColorBrush(Color.FromArgb(238, 238, 247, 255));
            private readonly Brush _edge = new SolidColorBrush(Color.FromRgb(46, 112, 184));
            public ProtractorFace(double width, double height) { _width = width; _height = height; }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                double centerX = _width / 2, baseline = _height - 24, radius = 170;
                var outline = new Pen(_edge, 1.5);
                Point start = new Point(centerX - radius, baseline);
                var body = new StreamGeometry();
                using (StreamGeometryContext context = body.Open())
                {
                    context.BeginFigure(start, true, true);
                    for (int degree = 179; degree >= 0; degree--)
                    {
                        double radians = degree * Math.PI / 180;
                        context.LineTo(new Point(centerX + radius * Math.Cos(radians),
                            baseline - radius * Math.Sin(radians)), true, false);
                    }
                }
                body.Freeze();
                dc.DrawGeometry(_fill, outline, body);
                dc.DrawLine(outline, new Point(centerX - radius, baseline), new Point(centerX + radius, baseline));
                for (int degree = 0; degree <= 180; degree++)
                {
                    double radians = degree * Math.PI / 180;
                    double length = degree % 10 == 0 ? 14 : degree % 5 == 0 ? 9 : 4;
                    Point outer = new Point(centerX + radius * Math.Cos(radians), baseline - radius * Math.Sin(radians));
                    Point inner = new Point(centerX + (radius - length) * Math.Cos(radians), baseline - (radius - length) * Math.Sin(radians));
                    dc.DrawLine(new Pen(_edge, degree % 10 == 0 ? 1.15 : .7), outer, inner);
                    if (degree % 10 == 0)
                    {
                        var text = new FormattedText(degree.ToString(), System.Globalization.CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9, _edge, 1);
                        Point label = new Point(centerX + (radius - 29) * Math.Cos(radians), baseline - (radius - 29) * Math.Sin(radians));
                        dc.DrawText(text, new Point(label.X - text.Width / 2, label.Y - text.Height / 2));
                    }
                }
                dc.DrawEllipse(Brushes.White, outline, new Point(centerX, baseline), 4, 4);
            }
        }
    }
}
