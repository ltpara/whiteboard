using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private Line _verticalGuide, _horizontalGuide;

        private static Point PivotPoint(BoardElement element) => new Point(element.PivotX, element.PivotY);

        private void RotationPivot_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_synchronizingProperties || _document == null || _isTeachingMode || RotationPivot.SelectedIndex < 0) return;
            var item = SingleTarget;
            if (item == null || item.IsLocked) return;
            var old = item.Pivot;
            var next = (RotationAnchor)RotationPivot.SelectedIndex;
            if (old != next) _history.Execute(new UndoableCommand("调整旋转中心", () => item.Pivot = next, () => item.Pivot = old));
        }

        private void Element_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (ReferenceEquals(sender, _movingMap)) EndNodeDrag(false);
            if (ReferenceEquals(sender, _resizingTable)) EndDivider(true);
            if (ReferenceEquals(sender, _draggingElement) && !(_draggingElement?.IsMouseCaptured ?? false)) FinishElementDrag();
        }

        private void HideGuides()
        {
            if (_verticalGuide != null) BoardCanvas.Children.Remove(_verticalGuide);
            if (_horizontalGuide != null) BoardCanvas.Children.Remove(_horizontalGuide);
            _verticalGuide = _horizontalGuide = null;
        }

        private Line Guide(double position, bool vertical, double scale)
        {
            var line = new Line { X1 = vertical ? position : 0, X2 = vertical ? position : BoardCanvas.Width,
                Y1 = vertical ? 0 : position, Y2 = vertical ? BoardCanvas.Height : position,
                StrokeThickness = 1.3 / scale, Stroke = Brushes.DeepPink, StrokeDashArray = new DoubleCollection { 5, 3 },
                IsHitTestVisible = false };
            Panel.SetZIndex(line, int.MaxValue);
            BoardCanvas.Children.Add(line);
            return line;
        }

        private struct SnapAxis
        {
            public double Start, End, MinDelta, MaxDelta, Distance;
            public double? Target;
            public double Adjustment;
            public void Consider(double guide)
            {
                Consider(guide, Start);
                Consider(guide, (Start + End) / 2);
                Consider(guide, End);
            }
            private void Consider(double guide, double edge)
            {
                double offset = guide - edge;
                if (offset < MinDelta || offset > MaxDelta || Math.Abs(offset) >= Distance) return;
                Target = guide;
                Distance = Math.Abs(offset);
                Adjustment = offset;
            }
        }

        private void AlignDrag(ref double dx, ref double dy, double minX, double minY, double maxX, double maxY)
        {
            var bounds = Rect.Empty;
            foreach (var item in ActivePage.Elements)
                if (_draggingVisuals.ContainsKey(item.Id)) bounds.Union(GetElementMarqueeBounds(item));
            if (bounds.IsEmpty) return;
            double scale = Math.Max(.1, _fitScale * _zoom);
            double tolerance = 5 / scale;
            var x = new SnapAxis { Start = bounds.Left + dx, End = bounds.Right + dx, MinDelta = minX - dx, MaxDelta = maxX - dx, Distance = tolerance };
            var y = new SnapAxis { Start = bounds.Top + dy, End = bounds.Bottom + dy, MinDelta = minY - dy, MaxDelta = maxY - dy, Distance = tolerance };
            x.Consider(BoardCanvas.Width / 2); x.Consider(0); x.Consider(BoardCanvas.Width);
            y.Consider(BoardCanvas.Height / 2); y.Consider(0); y.Consider(BoardCanvas.Height);
            foreach (var item in ActivePage.Elements)
            {
                if (_draggingVisuals.ContainsKey(item.Id) || item.Opacity == 0) continue;
                Rect target = GetElementMarqueeBounds(item);
                x.Consider(target.Left); x.Consider(target.Right); x.Consider(target.Left + target.Width / 2);
                y.Consider(target.Top); y.Consider(target.Bottom); y.Consider(target.Top + target.Height / 2);
            }
            dx += x.Adjustment;
            dy += y.Adjustment;
            if (x.Target.HasValue) _verticalGuide = Guide(x.Target.Value, true, scale);
            if (y.Target.HasValue) _horizontalGuide = Guide(y.Target.Value, false, scale);
        }
    }
}
