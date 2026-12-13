using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Whiteboard.App
{
    internal sealed class CompassOverlayControl : Grid
    {
        private const double CenterX = 170;
        private const double CenterY = 150;
        private readonly Canvas _boardCanvas;
        private readonly CompassFace _face;
        private readonly Slider _radiusSlider;
        private readonly TextBlock _radiusLabel;
        private readonly Button _closeButton, _circleButton, _arcButton;
        private bool _moving, _drawingArc, _arcArmed;
        private Point _moveStart;
        private double _leftStart, _topStart, _arcStartAngle, _arcEndAngle, _arcLastAngle, _arcSweep;

        public CompassOverlayControl(Canvas boardCanvas)
        {
            _boardCanvas = boardCanvas ?? throw new ArgumentNullException(nameof(boardCanvas));
            Width = 340;
            Height = 350;
            Background = Brushes.Transparent;
            IsManipulationEnabled = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(300) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _face = new CompassFace(CenterX, CenterY);
            Children.Add(_face);

            var controls = new DockPanel
            {
                Height = 48,
                Margin = new Thickness(4, 1, 4, 1),
                LastChildFill = true,
                Background = new SolidColorBrush(Color.FromArgb(245, 248, 250, 253))
            };
            Grid.SetRow(controls, 1);
            Children.Add(controls);

            _closeButton = new Button { Content = "×", Width = 25, Height = 25, Padding = new Thickness(0), FontSize = 17, ToolTip = "移除圆规" };
            _closeButton.Click += (sender, args) => CloseRequested?.Invoke(this, EventArgs.Empty);
            DockPanel.SetDock(_closeButton, Dock.Right);
            controls.Children.Add(_closeButton);
            _circleButton = new Button { Content = "画圆", MinWidth = 48, Height = 30, Margin = new Thickness(2), Padding = new Thickness(5, 2, 5, 2) };
            _circleButton.Click += (sender, args) => CircleRequested?.Invoke(this,
                new CompassCircleEventArgs(ToBoard(new Point(CenterX, CenterY)), Radius));
            DockPanel.SetDock(_circleButton, Dock.Right);
            controls.Children.Add(_circleButton);
            _arcButton = new Button { Content = "画弧", MinWidth = 48, Height = 30, Margin = new Thickness(2), Padding = new Thickness(5, 2, 5, 2), ToolTip = "点击后沿圆周拖动，确定弧的起点和终点" };
            _arcButton.Click += (sender, args) => { _arcArmed = true; _arcButton.Content = "拖动圆周…"; };
            DockPanel.SetDock(_arcButton, Dock.Right);
            controls.Children.Add(_arcButton);
            var radiusPanel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(radiusPanel, Dock.Left);
            radiusPanel.Children.Add(new TextBlock { Text = "半径", FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0, 4, 0) });
            _radiusSlider = new Slider { Minimum = 24, Maximum = 130, Value = 80, Width = 112, SmallChange = 1, LargeChange = 10, VerticalAlignment = VerticalAlignment.Center };
            _radiusSlider.ValueChanged += (sender, args) => RefreshRadius();
            radiusPanel.Children.Add(_radiusSlider);
            _radiusLabel = new TextBlock { Width = 32, FontSize = 11, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 0, 0) };
            radiusPanel.Children.Add(_radiusLabel);
            controls.Children.Add(radiusPanel);

            PreviewMouseLeftButtonDown += Compass_MouseDown;
            PreviewMouseMove += Compass_MouseMove;
            PreviewMouseLeftButtonUp += Compass_MouseUp;
            LostMouseCapture += MouseCaptureLost;
            ManipulationStarting += ManipulationStart;
            ManipulationDelta += ManipulationChange;
            ManipulationCompleted += ManipulationEnd;
            RefreshRadius();
        }

        public event EventHandler CloseRequested;
        public event EventHandler<CompassCircleEventArgs> CircleRequested;
        public event EventHandler<CompassArcEventArgs> ArcRequested;
        public double Radius => _radiusSlider.Value;
        public Point BoardCenter => ToBoard(new Point(CenterX, CenterY));
        public bool IsInteractive => IsHitTestVisible;

        public void SetInteractive(bool enabled)
        {
            IsHitTestVisible = enabled;
            if (!enabled && (_drawingArc || _arcArmed)) CancelArc();
        }
        public void MoveBy(Vector delta) => SetPosition(Left + delta.X, Top + delta.Y);

        internal void SetRadius(double radius)
        {
            _radiusSlider.Value = Math.Max(_radiusSlider.Minimum, Math.Min(_radiusSlider.Maximum, radius));
        }

        internal void BeginArc(double startDegrees)
        {
            _arcArmed = false;
            _drawingArc = true;
            _arcStartAngle = NormalizePositive(startDegrees);
            _arcEndAngle = _arcStartAngle;
            _arcLastAngle = _arcStartAngle;
            _arcSweep = 0;
            _arcButton.Content = "拖动圆周…";
            _face.SetArcPreview(_arcStartAngle, _arcSweep, true);
        }

        internal void UpdateArc(double endDegrees)
        {
            if (!_drawingArc) return;
            double angle = NormalizePositive(endDegrees);
            double delta = angle - _arcLastAngle;
            if (delta > 180) delta -= 360;
            else if (delta < -180) delta += 360;
            _arcSweep += delta;
            _arcLastAngle = angle;
            _arcEndAngle = NormalizePositive(_arcStartAngle + _arcSweep);
            _face.SetArcPreview(_arcStartAngle, _arcSweep, true);
        }

        internal void EndArc()
        {
            if (!_drawingArc) return;
            _drawingArc = false;
            _face.SetArcPreview(_arcStartAngle, _arcSweep, false);
            if (Math.Abs(_arcSweep) >= 2 && Math.Abs(_arcSweep) <= 358)
                ArcRequested?.Invoke(this, new CompassArcEventArgs(BoardCenter, Radius, _arcStartAngle, _arcEndAngle, _arcSweep));
            _arcButton.Content = "画弧";
        }

        private void RefreshRadius()
        {
            _radiusLabel.Text = Radius.ToString("0", CultureInfo.InvariantCulture);
            _face.SetRadius(Radius);
        }

        private void Compass_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsChildOf(e.OriginalSource as DependencyObject, _closeButton) ||
                IsChildOf(e.OriginalSource as DependencyObject, _circleButton) ||
                IsChildOf(e.OriginalSource as DependencyObject, _arcButton) ||
                IsChildOf(e.OriginalSource as DependencyObject, _radiusSlider)) return;
            Point local = e.GetPosition(this);
            if (_arcArmed)
            {
                Vector fromCenter = local - new Point(CenterX, CenterY);
                if (Math.Abs(fromCenter.Length - Radius) > 28) return;
                BeginArc(Math.Atan2(fromCenter.Y, fromCenter.X) * 180 / Math.PI);
                CaptureMouse();
                e.Handled = true;
                return;
            }
            _moving = true;
            _moveStart = e.GetPosition(_boardCanvas);
            _leftStart = Left;
            _topStart = Top;
            CaptureMouse();
            e.Handled = true;
        }

        private void Compass_MouseMove(object sender, MouseEventArgs e)
        {
            if (_drawingArc)
            {
                Vector fromCenter = e.GetPosition(this) - new Point(CenterX, CenterY);
                if (fromCenter.Length > 4) UpdateArc(Math.Atan2(fromCenter.Y, fromCenter.X) * 180 / Math.PI);
                e.Handled = true;
                return;
            }
            if (!_moving || e.LeftButton != MouseButtonState.Pressed) return;
            Point point = e.GetPosition(_boardCanvas);
            SetPosition(_leftStart + point.X - _moveStart.X, _topStart + point.Y - _moveStart.Y);
            e.Handled = true;
        }

        private void Compass_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (_drawingArc)
            {
                EndArc();
                if (IsMouseCaptured) ReleaseMouseCapture();
                e.Handled = true;
                return;
            }
            if (!_moving) return;
            _moving = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }

        private void MouseCaptureLost(object sender, MouseEventArgs e)
        {
            _moving = false;
            if (_drawingArc || _arcArmed) CancelArc();
        }

        private void CancelArc()
        {
            _drawingArc = false;
            _arcArmed = false;
            _face.SetArcPreview(_arcStartAngle, 0, false);
            _arcButton.Content = "画弧";
        }

        private void ManipulationStart(object sender, ManipulationStartingEventArgs e)
        {
            e.ManipulationContainer = _boardCanvas;
            e.Mode = ManipulationModes.Translate;
            e.Handled = true;
        }

        private void ManipulationChange(object sender, ManipulationDeltaEventArgs e)
        {
            MoveBy(e.DeltaManipulation.Translation);
            e.Handled = true;
        }

        private void ManipulationEnd(object sender, ManipulationCompletedEventArgs e) => e.Handled = true;

        private Point ToBoard(Point local) => new Point(Left + local.X, Top + local.Y);
        private double Left => double.IsNaN(Canvas.GetLeft(this)) ? 0 : Canvas.GetLeft(this);
        private double Top => double.IsNaN(Canvas.GetTop(this)) ? 0 : Canvas.GetTop(this);
        private void SetPosition(double left, double top)
        {
            Canvas.SetLeft(this, Math.Max(-Width + 24, Math.Min(_boardCanvas.Width - 24, left)));
            Canvas.SetTop(this, Math.Max(-Height + 24, Math.Min(_boardCanvas.Height - 24, top)));
        }
        private static double NormalizePositive(double degrees)
        {
            degrees %= 360;
            return degrees < 0 ? degrees + 360 : degrees;
        }
        private static bool IsChildOf(DependencyObject source, DependencyObject ancestor)
        {
            for (DependencyObject current = source; current != null; current = VisualTreeHelper.GetParent(current))
                if (current == ancestor) return true;
            return false;
        }

        private sealed class CompassFace : FrameworkElement
        {
            private readonly double _centerX, _centerY;
            private readonly Brush _glass = new SolidColorBrush(Color.FromArgb(72, 70, 127, 194));
            private readonly Brush _edge = new SolidColorBrush(Color.FromRgb(52, 108, 174));
            private double _radius;
            private bool _showArc;
            private double _arcStart, _arcSweep;
            public CompassFace(double centerX, double centerY) { _centerX = centerX; _centerY = centerY; IsHitTestVisible = false; }
            public void SetRadius(double value) { _radius = value; InvalidateVisual(); }
            public void SetArcPreview(double start, double sweep, bool visible) { _arcStart = start; _arcSweep = sweep; _showArc = visible; InvalidateVisual(); }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                var pen = new Pen(_edge, 2);
                dc.DrawEllipse(null, new Pen(_glass, 1), new Point(_centerX, _centerY), _radius, _radius);
                dc.DrawLine(pen, new Point(_centerX, _centerY), new Point(_centerX, _centerY - _radius));
                dc.DrawLine(pen, new Point(_centerX, _centerY), new Point(_centerX + _radius, _centerY));
                dc.DrawEllipse(Brushes.White, pen, new Point(_centerX, _centerY), 5, 5);
                Point pencil = new Point(_centerX + _radius, _centerY);
                dc.DrawEllipse(Brushes.White, pen, pencil, 5, 5);
                if (_showArc)
                {
                    double start = _arcStart * Math.PI / 180;
                    Point a = new Point(_centerX + _radius * Math.Cos(start), _centerY + _radius * Math.Sin(start));
                    double end = (_arcStart + _arcSweep) * Math.PI / 180;
                    Point b = new Point(_centerX + _radius * Math.Cos(end), _centerY + _radius * Math.Sin(end));
                    var arc = new StreamGeometry();
                    using (StreamGeometryContext context = arc.Open())
                    {
                        context.BeginFigure(a, false, false);
                        context.ArcTo(b, new Size(_radius, _radius), 0, Math.Abs(_arcSweep) > 180,
                            _arcSweep >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
                    }
                    arc.Freeze();
                    dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(222, 93, 73)), 2.4), arc);
                }
            }
        }
    }

    internal class CompassCircleEventArgs : EventArgs
    {
        public CompassCircleEventArgs(Point center, double radius) { Center = center; Radius = radius; }
        public Point Center { get; }
        public double Radius { get; }
    }

    internal sealed class CompassArcEventArgs : CompassCircleEventArgs
    {
        public CompassArcEventArgs(Point center, double radius, double startDegrees, double endDegrees, double sweepDegrees)
            : base(center, radius) { StartDegrees = startDegrees; EndDegrees = endDegrees; SweepDegrees = sweepDegrees; }
        public double StartDegrees { get; }
        public double EndDegrees { get; }
        public double SweepDegrees { get; }
    }
}
