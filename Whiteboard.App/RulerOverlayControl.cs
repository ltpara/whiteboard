using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Whiteboard.App
{
    /// <summary>A temporary, movable on-canvas straightedge or 45-degree set square.</summary>
    internal sealed class RulerOverlayControl : Grid
    {
        private readonly Canvas _boardCanvas;
        private readonly bool _triangle;
        private readonly RulerFace _face;
        private readonly Button _closeButton;
        private readonly FrameworkElement _rotationGrip;
        private MouseDragMode _mouseDragMode;
        private Point _mouseStart;
        private double _leftStart, _topStart, _rotationStart, _pointerAngleStart;
        private double _rotationDegrees;

        public RulerOverlayControl(Canvas boardCanvas, bool triangle)
        {
            _boardCanvas = boardCanvas ?? throw new ArgumentNullException(nameof(boardCanvas));
            _triangle = triangle;
            Width = triangle ? 286 : 444;
            Height = triangle ? 286 : 86;
            Background = Brushes.Transparent;
            ClipToBounds = false;
            IsManipulationEnabled = true;
            RenderTransformOrigin = new Point(.5, .5);
            _face = new RulerFace(triangle, Width, Height);
            Children.Add(_face);

            _rotationGrip = new Ellipse
            {
                Width = 24,
                Height = 24,
                Fill = new SolidColorBrush(Color.FromArgb(238, 255, 255, 255)),
                Stroke = new SolidColorBrush(Color.FromRgb(49, 112, 190)),
                StrokeThickness = 1.4,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 5, 35, 0),
                ToolTip = "拖动旋转柄旋转；滚轮也可旋转"
            };
            Children.Add(_rotationGrip);
            _closeButton = new Button
            {
                Content = "×",
                Width = 25,
                Height = 25,
                Padding = new Thickness(0),
                FontSize = 17,
                FontWeight = FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 4, 4, 0),
                ToolTip = "移除尺具"
            };
            _closeButton.Click += (sender, args) => CloseRequested?.Invoke(this, EventArgs.Empty);
            Children.Add(_closeButton);

            PreviewMouseLeftButtonDown += Ruler_PreviewMouseLeftButtonDown;
            PreviewMouseMove += Ruler_PreviewMouseMove;
            PreviewMouseLeftButtonUp += Ruler_PreviewMouseLeftButtonUp;
            PreviewMouseWheel += Ruler_PreviewMouseWheel;
            LostMouseCapture += Ruler_LostMouseCapture;
            ManipulationStarting += Ruler_ManipulationStarting;
            ManipulationDelta += Ruler_ManipulationDelta;
            ManipulationCompleted += Ruler_ManipulationCompleted;
            RefreshRotation();
        }

        public event EventHandler CloseRequested;
        public bool IsTriangle => _triangle;
        public double RotationDegrees => _rotationDegrees;
        public int EdgeCount => GetLocalEdges().Count;

        public void SetInteractive(bool interactive)
        {
            IsHitTestVisible = interactive;
            Cursor = interactive ? Cursors.SizeAll : Cursors.Arrow;
        }

        public void MoveBy(Vector delta)
        {
            SetPosition(CurrentLeft + delta.X, CurrentTop + delta.Y);
        }

        public void RotateBy(double degrees)
        {
            if (double.IsNaN(degrees) || double.IsInfinity(degrees)) return;
            _rotationDegrees = NormalizeAngle(_rotationDegrees + degrees);
            RefreshRotation();
        }

        public Point GetBoardEdgePoint(int edgeIndex, double fraction)
        {
            List<(Point Start, Point End)> edges = GetLocalEdges();
            if (edgeIndex < 0 || edgeIndex >= edges.Count) throw new ArgumentOutOfRangeException(nameof(edgeIndex));
            fraction = Math.Max(0, Math.Min(1, fraction));
            var edge = edges[edgeIndex];
            return ToBoard(new Point(edge.Start.X + (edge.End.X - edge.Start.X) * fraction,
                edge.Start.Y + (edge.End.Y - edge.Start.Y) * fraction));
        }

        public bool TryProjectNearestEdge(Point boardPoint, double maximumDistance, out int edgeIndex, out Point projected)
        {
            double bestDistance = double.PositiveInfinity;
            Point bestPoint = boardPoint;
            int bestEdge = -1;
            List<(Point Start, Point End)> edges = GetLocalEdges();
            for (int index = 0; index < edges.Count; index++)
            {
                Point start = ToBoard(edges[index].Start);
                Point end = ToBoard(edges[index].End);
                Point candidate = Project(boardPoint, start, end);
                double distance = (candidate - boardPoint).Length;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    bestPoint = candidate;
                    bestEdge = index;
                }
            }
            edgeIndex = bestEdge;
            projected = bestPoint;
            return bestEdge >= 0 && bestDistance <= maximumDistance;
        }

        public Point ProjectToEdge(int edgeIndex, Point boardPoint)
        {
            List<(Point Start, Point End)> edges = GetLocalEdges();
            if (edgeIndex < 0 || edgeIndex >= edges.Count) throw new ArgumentOutOfRangeException(nameof(edgeIndex));
            return Project(boardPoint, ToBoard(edges[edgeIndex].Start), ToBoard(edges[edgeIndex].End));
        }

        private void Ruler_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsDescendantOf(e.OriginalSource as DependencyObject, _closeButton)) return;
            Point position = e.GetPosition(_boardCanvas);
            _mouseStart = position;
            _leftStart = CurrentLeft;
            _topStart = CurrentTop;
            if (IsDescendantOf(e.OriginalSource as DependencyObject, _rotationGrip))
            {
                _mouseDragMode = MouseDragMode.Rotate;
                _rotationStart = _rotationDegrees;
                _pointerAngleStart = PointerAngle(position);
            }
            else
            {
                _mouseDragMode = MouseDragMode.Move;
            }
            CaptureMouse();
            e.Handled = true;
        }

        private void Ruler_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (_mouseDragMode == MouseDragMode.None || e.LeftButton != MouseButtonState.Pressed) return;
            Point position = e.GetPosition(_boardCanvas);
            if (_mouseDragMode == MouseDragMode.Move)
                SetPosition(_leftStart + position.X - _mouseStart.X, _topStart + position.Y - _mouseStart.Y);
            else
                SetRotation(_rotationStart + PointerAngle(position) - _pointerAngleStart);
            e.Handled = true;
        }

        private void Ruler_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_mouseDragMode == MouseDragMode.None) return;
            _mouseDragMode = MouseDragMode.None;
            if (IsMouseCaptured) ReleaseMouseCapture();
            e.Handled = true;
        }

        private void Ruler_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            RotateBy(e.Delta > 0 ? 5 : -5);
            e.Handled = true;
        }

        private void Ruler_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _mouseDragMode = MouseDragMode.None;
        }

        private void Ruler_ManipulationStarting(object sender, ManipulationStartingEventArgs e)
        {
            e.ManipulationContainer = _boardCanvas;
            e.Mode = ManipulationModes.Translate | ManipulationModes.Rotate;
            e.Handled = true;
        }

        private void Ruler_ManipulationDelta(object sender, ManipulationDeltaEventArgs e)
        {
            MoveBy(e.DeltaManipulation.Translation);
            RotateBy(e.DeltaManipulation.Rotation);
            e.Handled = true;
        }

        private void Ruler_ManipulationCompleted(object sender, ManipulationCompletedEventArgs e)
        {
            e.Handled = true;
        }

        private double PointerAngle(Point boardPoint)
        {
            Point center = ToBoard(new Point(Width / 2, Height / 2));
            return Math.Atan2(boardPoint.Y - center.Y, boardPoint.X - center.X) * 180 / Math.PI;
        }

        private void SetRotation(double degrees)
        {
            _rotationDegrees = NormalizeAngle(degrees);
            RefreshRotation();
        }

        private void RefreshRotation()
        {
            RenderTransform = new RotateTransform(_rotationDegrees);
        }

        private void SetPosition(double left, double top)
        {
            double canvasWidth = _boardCanvas.Width;
            double canvasHeight = _boardCanvas.Height;
            Canvas.SetLeft(this, Math.Max(-Width + 24, Math.Min(canvasWidth - 24, left)));
            Canvas.SetTop(this, Math.Max(-Height + 24, Math.Min(canvasHeight - 24, top)));
        }

        private double CurrentLeft => double.IsNaN(Canvas.GetLeft(this)) ? 0 : Canvas.GetLeft(this);
        private double CurrentTop => double.IsNaN(Canvas.GetTop(this)) ? 0 : Canvas.GetTop(this);

        private Point ToBoard(Point localPoint)
        {
            Point rotated = new RotateTransform(_rotationDegrees, Width / 2, Height / 2).Transform(localPoint);
            return new Point(CurrentLeft + rotated.X, CurrentTop + rotated.Y);
        }

        private List<(Point Start, Point End)> GetLocalEdges()
        {
            double inset = _triangle ? 15 : 12;
            if (_triangle)
            {
                Point topLeft = new Point(inset, inset);
                Point topRight = new Point(Width - inset, inset);
                Point bottomLeft = new Point(inset, Height - inset);
                return new List<(Point, Point)> { (topLeft, topRight), (topLeft, bottomLeft), (bottomLeft, topRight) };
            }
            return new List<(Point, Point)>
            {
                (new Point(inset, 17), new Point(Width - inset, 17)),
                (new Point(inset, Height - 17), new Point(Width - inset, Height - 17))
            };
        }

        private static Point Project(Point point, Point start, Point end)
        {
            Vector segment = end - start;
            double lengthSquared = segment.LengthSquared;
            if (lengthSquared < 0.000001) return start;
            double fraction = Math.Max(0, Math.Min(1, Vector.Multiply(point - start, segment) / lengthSquared));
            return start + segment * fraction;
        }

        private static bool IsDescendantOf(DependencyObject source, DependencyObject ancestor)
        {
            for (DependencyObject current = source; current != null; current = VisualTreeHelper.GetParent(current))
                if (current == ancestor) return true;
            return false;
        }

        private static double NormalizeAngle(double angle)
        {
            angle %= 360;
            if (angle > 180) angle -= 360;
            if (angle < -180) angle += 360;
            return angle;
        }

        private enum MouseDragMode { None, Move, Rotate }

        private sealed class RulerFace : FrameworkElement
        {
            private readonly bool _triangle;
            private readonly double _width, _height;
            private readonly Brush _fill = new SolidColorBrush(Color.FromArgb(236, 235, 245, 255));
            private readonly Brush _edge = new SolidColorBrush(Color.FromRgb(39, 104, 184));
            private readonly Brush _tick = new SolidColorBrush(Color.FromRgb(45, 99, 158));

            public RulerFace(bool triangle, double width, double height)
            { _triangle = triangle; _width = width; _height = height; IsHitTestVisible = false; }

            protected override void OnRender(DrawingContext dc)
            {
                base.OnRender(dc);
                var edgePen = new Pen(_edge, 1.6);
                var tickPen = new Pen(_tick, 1);
                if (!_triangle)
                {
                    var body = new Rect(3, 5, _width - 6, _height - 10);
                    dc.DrawRoundedRectangle(_fill, edgePen, body, 9, 9);
                    DrawScale(dc, tickPen, new Point(12, 17), new Point(_width - 12, 17), new Vector(0, 1), true);
                    DrawScale(dc, tickPen, new Point(12, _height - 17), new Point(_width - 12, _height - 17), new Vector(0, -1), false);
                }
                else
                {
                    Point a = new Point(15, 15), b = new Point(_width - 15, 15), c = new Point(15, _height - 15);
                    var triangle = new StreamGeometry();
                    using (StreamGeometryContext context = triangle.Open())
                    {
                        context.BeginFigure(a, true, true);
                        context.LineTo(b, true, false);
                        context.LineTo(c, true, false);
                    }
                    triangle.Freeze();
                    dc.DrawGeometry(_fill, edgePen, triangle);
                    Point centroid = new Point((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3);
                    DrawScale(dc, tickPen, a, b, Toward(a, b, centroid), true);
                    DrawScale(dc, tickPen, a, c, Toward(a, c, centroid), false);
                    DrawScale(dc, tickPen, c, b, Toward(c, b, centroid), false);
                }
            }

            private static Vector Toward(Point start, Point end, Point target)
            {
                Vector direction = end - start;
                Vector normal = new Vector(-direction.Y, direction.X);
                if (Vector.Multiply(normal, target - start) < 0) normal = -normal;
                normal.Normalize();
                return normal;
            }

            private static void DrawScale(DrawingContext dc, Pen pen, Point start, Point end, Vector inward, bool labels)
            {
                Vector edge = end - start;
                double length = edge.Length;
                if (length < 1) return;
                for (int step = 0; step * 10 <= length; step++)
                {
                    double distance = step * 10;
                    Point point = start + edge * (distance / length);
                    double tickLength = step % 5 == 0 ? 12 : step % 2 == 0 ? 8 : 4;
                    dc.DrawLine(pen, point, point + inward * tickLength);
                    if (labels && step > 0 && step % 5 == 0)
                    {
                        Point labelPoint = point + inward * 13;
                        var text = new FormattedText((step / 5).ToString(CultureInfo.InvariantCulture),
                            CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"),
                            8, pen.Brush, 1);
                        dc.DrawText(text, new Point(labelPoint.X - text.Width / 2, labelPoint.Y - text.Height / 2));
                    }
                }
            }
        }
    }
}
