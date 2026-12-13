using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class DynamicGeometryChangedEventArgs : EventArgs
    {
        public DynamicGeometryChangedEventArgs(BoardDynamicGeometry previous, BoardDynamicGeometry current, string operation)
        { Previous = previous.Clone(); Current = current.Clone(); Operation = operation; }
        public BoardDynamicGeometry Previous { get; }
        public BoardDynamicGeometry Current { get; }
        public string Operation { get; }
    }

    internal sealed class DynamicGeometryControl : Grid
    {
        private readonly DynamicGeometryCanvas _drawing;
        private readonly ComboBox _constraintSelector;
        private BoardDynamicGeometry _geometry;
        private bool _initializing = true;

        public DynamicGeometryControl(BoardDynamicGeometry geometry, bool interactive)
        {
            _geometry = (geometry ?? new BoardDynamicGeometry()).Clone();
            Width = BoardDynamicGeometry.DrawingWidth;
            Height = BoardDynamicGeometry.DefaultElementHeight;
            Background = Brushes.Transparent;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardDynamicGeometry.HeaderHeight) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardDynamicGeometry.DrawingHeight) });

            var header = new DockPanel { Margin = new Thickness(7, 2, 7, 2), LastChildFill = false };
            var caption = new TextBlock
            {
                Text = "动态三角形 · 长度单位：画布单位",
                FontSize = 11,
                Foreground = Brushes.DimGray,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(caption, Dock.Left);
            header.Children.Add(caption);
            _constraintSelector = new ComboBox
            {
                Width = 138,
                Height = 28,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = interactive,
                ItemsSource = new[] { "自由三角形", "A 点直角", "AB = AC" },
                SelectedIndex = (int)_geometry.Constraint,
                ToolTip = "设置几何约束；拖动 A、B、C 控制点观察长度和角度联动"
            };
            _constraintSelector.SelectionChanged += ConstraintSelector_SelectionChanged;
            header.Children.Add(_constraintSelector);
            header.MouseLeftButtonDown += (sender, e) => e.Handled = true;
            Children.Add(header);

            _drawing = new DynamicGeometryCanvas(_geometry, interactive);
            _drawing.PreviewChanged += Drawing_PreviewChanged;
            _drawing.Committed += Drawing_Committed;
            Grid.SetRow(_drawing, 1);
            Children.Add(_drawing);
            _initializing = false;
        }

        public event EventHandler<DynamicGeometryChangedEventArgs> PreviewChanged;
        public event EventHandler<DynamicGeometryChangedEventArgs> Committed;
        public BoardDynamicGeometry Geometry => _geometry.Clone();

        public void SetGeometry(BoardDynamicGeometry geometry)
        {
            _geometry = geometry.Clone();
            _drawing.SetGeometry(_geometry);
            _initializing = true;
            _constraintSelector.SelectedIndex = (int)_geometry.Constraint;
            _initializing = false;
        }

        internal void BeginPointEdit(string pointName) => _drawing.BeginPointEdit(pointName);
        internal void UpdatePointEdit(double x, double y) => _drawing.UpdatePointEdit(x, y);
        internal void EndPointEdit() => _drawing.EndPointEdit();

        private void ConstraintSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing || _geometry == null || _constraintSelector.SelectedIndex < 0) return;
            var previous = _geometry.Clone();
            _geometry.SetConstraint((DynamicGeometryConstraint)_constraintSelector.SelectedIndex);
            _drawing.SetGeometry(_geometry);
            var change = new DynamicGeometryChangedEventArgs(previous, _geometry, "更改动态几何约束");
            PreviewChanged?.Invoke(this, change);
            Committed?.Invoke(this, change);
        }

        private void Drawing_PreviewChanged(object sender, DynamicGeometryChangedEventArgs e)
        {
            _geometry = e.Current.Clone();
            PreviewChanged?.Invoke(this, e);
        }

        private void Drawing_Committed(object sender, DynamicGeometryChangedEventArgs e)
        {
            _geometry = e.Current.Clone();
            Committed?.Invoke(this, e);
        }
    }

    internal sealed class DynamicGeometryCanvas : FrameworkElement
    {
        private BoardDynamicGeometry _geometry;
        private readonly bool _interactive;
        private string _editingPoint;
        private BoardDynamicGeometry _editStart;

        public DynamicGeometryCanvas(BoardDynamicGeometry geometry, bool interactive)
        {
            _geometry = geometry.Clone();
            _interactive = interactive;
            Width = BoardDynamicGeometry.DrawingWidth;
            Height = BoardDynamicGeometry.DrawingHeight;
            Focusable = interactive;
            Cursor = interactive ? Cursors.Hand : Cursors.Arrow;
            SnapsToDevicePixels = true;
        }

        public event EventHandler<DynamicGeometryChangedEventArgs> PreviewChanged;
        public event EventHandler<DynamicGeometryChangedEventArgs> Committed;

        public void SetGeometry(BoardDynamicGeometry geometry)
        {
            _geometry = geometry.Clone();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            DynamicGeometryView.Draw(drawingContext, _geometry,
                new Rect(0, 0, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height), _interactive);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (_interactive)
            {
                Point point = e.GetPosition(this);
                string hit = NearestPoint(point);
                if (hit != null)
                {
                    BeginPointEdit(hit);
                    CaptureMouse();
                    Focus();
                    e.Handled = true;
                }
            }
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_editingPoint != null && e.LeftButton == MouseButtonState.Pressed)
            {
                Point point = e.GetPosition(this);
                UpdatePointEdit(point.X, point.Y);
                e.Handled = true;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_editingPoint != null)
            {
                EndPointEdit();
                ReleaseMouseCapture();
                e.Handled = true;
            }
            base.OnMouseLeftButtonUp(e);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_editingPoint != null) EndPointEdit();
            base.OnLostMouseCapture(e);
        }

        internal void BeginPointEdit(string pointName)
        {
            if (!_interactive) return;
            if (pointName != "A" && pointName != "B" && pointName != "C") throw new ArgumentOutOfRangeException(nameof(pointName));
            _editingPoint = pointName;
            _editStart = _geometry.Clone();
        }

        internal void UpdatePointEdit(double x, double y)
        {
            if (_editingPoint == null) return;
            _geometry.MovePoint(_editingPoint, x, y);
            InvalidateVisual();
            PreviewChanged?.Invoke(this, new DynamicGeometryChangedEventArgs(_editStart, _geometry, "移动动态几何控制点"));
        }

        internal void EndPointEdit()
        {
            if (_editingPoint == null) return;
            BoardDynamicGeometry previous = _editStart;
            BoardDynamicGeometry current = _geometry.Clone();
            _editingPoint = null;
            _editStart = null;
            if (!Same(previous, current))
                Committed?.Invoke(this, new DynamicGeometryChangedEventArgs(previous, current, "移动动态几何控制点"));
        }

        private string NearestPoint(Point point)
        {
            double best = 18 * 18;
            string result = null;
            foreach (string name in new[] { "A", "B", "C" })
            {
                MotionPoint candidate = name == "A" ? _geometry.A : name == "B" ? _geometry.B : _geometry.C;
                double dx = candidate.X - point.X, dy = candidate.Y - point.Y;
                double distance = dx * dx + dy * dy;
                if (distance <= best) { result = name; best = distance; }
            }
            return result;
        }

        private static bool Same(BoardDynamicGeometry first, BoardDynamicGeometry second) =>
            first.Constraint == second.Constraint && first.A.X == second.A.X && first.A.Y == second.A.Y &&
            first.B.X == second.B.X && first.B.Y == second.B.Y && first.C.X == second.C.X && first.C.Y == second.C.Y;
    }

    internal sealed class DynamicGeometryThumbnailView : FrameworkElement
    {
        private readonly BoardDynamicGeometry _geometry;

        public DynamicGeometryThumbnailView(BoardDynamicGeometry geometry)
        {
            _geometry = geometry.Clone();
            Width = BoardDynamicGeometry.DrawingWidth;
            Height = BoardDynamicGeometry.DefaultElementHeight;
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            var bounds = new Rect(0, BoardDynamicGeometry.HeaderHeight, Width,
                BoardDynamicGeometry.DrawingHeight);
            DynamicGeometryView.Draw(drawingContext, _geometry, bounds, false);
        }
    }

    internal static class DynamicGeometryView
    {
        private static readonly Brush ShapeBrush = new SolidColorBrush(Color.FromRgb(38, 101, 168));
        private static readonly Brush HandleBrush = new SolidColorBrush(Color.FromRgb(244, 161, 53));
        private static readonly Brush LabelBrush = new SolidColorBrush(Color.FromRgb(41, 52, 66));
        private static readonly Typeface Typeface = new Typeface("Microsoft YaHei UI");

        public static void Draw(DrawingContext drawing, BoardDynamicGeometry geometry, Rect bounds, bool interactive)
        {
            if (geometry == null || bounds.Width <= 0 || bounds.Height <= 0) return;
            double sx = bounds.Width / BoardDynamicGeometry.DrawingWidth;
            double sy = bounds.Height / BoardDynamicGeometry.DrawingHeight;
            Point a = Map(geometry.A, bounds, sx, sy), b = Map(geometry.B, bounds, sx, sy), c = Map(geometry.C, bounds, sx, sy);
            var pen = new Pen(ShapeBrush, 2.2) { LineJoin = PenLineJoin.Round };
            drawing.DrawLine(pen, a, b);
            drawing.DrawLine(pen, b, c);
            drawing.DrawLine(pen, c, a);

            DynamicGeometryMeasurements measures = geometry.Measure();
            DrawLength(drawing, "AB " + measures.AB.ToString("0.0", CultureInfo.InvariantCulture), Mid(a, b), a, b);
            DrawLength(drawing, "BC " + measures.BC.ToString("0.0", CultureInfo.InvariantCulture), Mid(b, c), b, c);
            DrawLength(drawing, "CA " + measures.CA.ToString("0.0", CultureInfo.InvariantCulture), Mid(c, a), c, a);
            DrawAngle(drawing, measures.AngleA, a, b, c);
            DrawAngle(drawing, measures.AngleB, b, c, a);
            DrawAngle(drawing, measures.AngleC, c, a, b);
            if (geometry.Constraint == DynamicGeometryConstraint.RightAngleAtA)
                DrawRightAngleMarker(drawing, a, b, c);
            else if (geometry.Constraint == DynamicGeometryConstraint.IsoscelesAtA)
            {
                DrawEqualSideTick(drawing, a, b);
                DrawEqualSideTick(drawing, a, c);
            }
            DrawVertex(drawing, "A", a, interactive);
            DrawVertex(drawing, "B", b, interactive);
            DrawVertex(drawing, "C", c, interactive);
        }

        private static Point Map(MotionPoint point, Rect bounds, double sx, double sy) =>
            new Point(bounds.Left + point.X * sx, bounds.Top + point.Y * sy);

        private static Point Mid(Point first, Point second) => new Point((first.X + second.X) / 2, (first.Y + second.Y) / 2);

        private static void DrawLength(DrawingContext drawing, string text, Point middle, Point first, Point second)
        {
            Vector side = second - first;
            Vector normal = new Vector(-side.Y, side.X);
            if (normal.Length > 0) normal.Normalize();
            Point position = middle + normal * 12;
            DrawText(drawing, text, position, Brushes.White, 10, true);
        }

        private static void DrawAngle(DrawingContext drawing, double angle, Point vertex, Point first, Point second)
        {
            Vector one = first - vertex, two = second - vertex;
            if (one.Length < 1 || two.Length < 1) return;
            one.Normalize(); two.Normalize();
            const double radius = 22;
            Point start = vertex + one * radius;
            Point end = vertex + two * radius;
            bool clockwise = (one.X * two.Y - one.Y * two.X) > 0;
            var arc = new StreamGeometry();
            using (StreamGeometryContext context = arc.Open())
            {
                context.BeginFigure(start, false, false);
                context.ArcTo(end, new Size(radius, radius), 0, angle > 180, clockwise ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
            }
            arc.Freeze();
            drawing.DrawGeometry(null, new Pen(ShapeBrush, 1.2), arc);
            Vector bisector = one + two;
            if (bisector.Length < .01) bisector = new Vector(-one.Y, one.X);
            bisector.Normalize();
            DrawText(drawing, angle.ToString("0.0", CultureInfo.InvariantCulture) + "°", vertex + bisector * 36, Brushes.White, 10, true);
        }

        private static void DrawRightAngleMarker(DrawingContext drawing, Point vertex, Point first, Point second)
        {
            Vector one = first - vertex, two = second - vertex;
            if (one.Length < 1 || two.Length < 1) return;
            one.Normalize(); two.Normalize();
            const double size = 15;
            var marker = new StreamGeometry();
            using (StreamGeometryContext context = marker.Open())
            {
                context.BeginFigure(vertex + one * size, false, false);
                context.LineTo(vertex + one * size + two * size, true, false);
                context.LineTo(vertex + two * size, true, false);
            }
            marker.Freeze();
            drawing.DrawGeometry(null, new Pen(ShapeBrush, 1.8), marker);
        }

        private static void DrawEqualSideTick(DrawingContext drawing, Point first, Point second)
        {
            Point middle = Mid(first, second);
            Vector side = second - first;
            if (side.Length < 1) return;
            side.Normalize();
            Vector normal = new Vector(-side.Y, side.X) * 5;
            drawing.DrawLine(new Pen(ShapeBrush, 2), middle - normal, middle + normal);
        }

        private static void DrawVertex(DrawingContext drawing, string name, Point point, bool interactive)
        {
            double radius = interactive ? 7 : 4;
            drawing.DrawEllipse(HandleBrush, new Pen(Brushes.White, 1.3), point, radius, radius);
            Vector labelDirection = name == "A" ? new Vector(-1, 1) : name == "B" ? new Vector(1, 1) : new Vector(0, -1);
            labelDirection.Normalize();
            DrawText(drawing, name, point + labelDirection * (radius + 10), Brushes.White, 11, true);
        }

        private static void DrawText(DrawingContext drawing, string text, Point anchor, Brush background, double fontSize, bool centered)
        {
            var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Typeface, fontSize, LabelBrush, 1.0);
            double x = centered ? anchor.X - formatted.Width / 2 : anchor.X;
            double y = centered ? anchor.Y - formatted.Height / 2 : anchor.Y;
            var rect = new Rect(x - 3, y - 1, formatted.Width + 6, formatted.Height + 2);
            drawing.DrawRoundedRectangle(background, null, rect, 3, 3);
            drawing.DrawText(formatted, new Point(x, y));
        }
    }
}
