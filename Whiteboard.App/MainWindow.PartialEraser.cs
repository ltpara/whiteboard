using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private BoardStroke[] _beforePartialErase;

        private void TeachingPartialEraser_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            TeachingEraserPopup.IsOpen = false;
            SetActiveTool(BoardTool.PartialEraser);
        }

        private void SlideToClearInk_Cleared(object sender, EventArgs e)
        {
            if (PrepEraserPopup != null) PrepEraserPopup.IsOpen = false;
            if (TeachingEraserPopup != null) TeachingEraserPopup.IsOpen = false;
            if (_isPreviewMode || ActivePage == null) return;

            FinishCanvasInteraction();
            BoardPage page = ActivePage;
            BoardStroke[] before = page.Strokes.ToArray();
            if (before.Length == 0) return;

            bool clearOnlyClassroomInk = _teachingSession != null &&
                before.Any(s => !_teachingSession.PreparedStrokeIds.Contains(s.Id));
            HashSet<string> prepared = clearOnlyClassroomInk ? _teachingSession.PreparedStrokeIds : null;

            SelectOnly(null);
            _history.Execute(new UndoableCommand("滑动清屏",
                () =>
                {
                    if (prepared != null) page.Strokes.RemoveAll(s => !prepared.Contains(s.Id));
                    else page.Strokes.Clear();
                },
                () =>
                {
                    page.Strokes.Clear();
                    page.Strokes.AddRange(before);
                }));
        }

        private void ErasePortion(int index, BoardStroke stroke, Point start, Point end, double radius)
        {
            var pieces = CutStroke(stroke, start, end, radius);
            if (pieces == null) return;
            if (_beforePartialErase == null) _beforePartialErase = _gesturePage.Strokes.ToArray();
            _gesturePage.Strokes.RemoveAt(index);
            _gesturePage.Strokes.InsertRange(index, pieces);
            if (!_strokeVisuals.TryGetValue(stroke.Id, out var previous)) return;
            int visualIndex = BoardCanvas.Children.IndexOf(previous);
            BoardCanvas.Children.Remove(previous);
            _strokeVisuals.Remove(stroke.Id);
            foreach (var piece in pieces)
            {
                var visual = CreateStrokeVisual(piece);
                Panel.SetZIndex(visual, int.MaxValue);
                _strokeVisuals.Add(piece.Id, visual);
                BoardCanvas.Children.Insert(visualIndex++, visual);
            }
        }

        // The swept eraser is a capsule. Clip each ink segment against its two caps and rectangular middle.
        private static bool CutInterval(Point a, Point b, Point start, Point end, double radius, out double from, out double to)
        {
            Vector direction = b - a;
            double square = direction.LengthSquared;
            double low = 1, high = 0;
            void Include(double left, double right)
            {
                if (right <= 0 || left >= 1 || right <= left) return;
                low = Math.Min(low, Math.Max(0, left));
                high = Math.Max(high, Math.Min(1, right));
            }
            void Cap(Point center)
            {
                Vector offset = a - center;
                double dot = Vector.Multiply(offset, direction);
                double discriminant = dot * dot - square * (offset.LengthSquared - radius * radius);
                if (discriminant <= 0) return;
                double delta = Math.Sqrt(discriminant);
                Include((-dot - delta) / square, (-dot + delta) / square);
            }
            if (square < 1e-12)
            {
                from = 0;
                to = 1;
                return DistanceToSegmentSquared(a, start, end) < radius * radius;
            }
            Cap(start);
            Vector axis = end - start;
            double length = axis.Length;
            if (length > 1e-6)
            {
                Cap(end);
                axis /= length;
                Vector normal = new Vector(-axis.Y, axis.X);
                double left = 0, right = 1;
                bool Slab(Vector unit, double min, double max)
                {
                    double origin = Vector.Multiply(a - start, unit), slope = Vector.Multiply(direction, unit);
                    if (Math.Abs(slope) < 1e-10) return origin >= min && origin <= max;
                    double t0 = (min - origin) / slope, t1 = (max - origin) / slope;
                    left = Math.Max(left, Math.Min(t0, t1));
                    right = Math.Min(right, Math.Max(t0, t1));
                    return left < right;
                }
                if (Slab(axis, 0, length) && Slab(normal, -radius, radius)) Include(left, right);
            }
            from = low;
            to = high;
            return high - low > 1e-8;
        }

        private static BoardStrokePoint InterpolateInk(BoardStrokePoint a, BoardStrokePoint b, double t) => new BoardStrokePoint
        {
            X = a.X + (b.X - a.X) * t, Y = a.Y + (b.Y - a.Y) * t,
            Pressure = a.Pressure + (b.Pressure - a.Pressure) * t
        };

        internal static List<BoardStroke> CutStroke(BoardStroke stroke, Point start, Point end, double radius)
        {
            var parts = new List<BoardStroke>();
            if (stroke.Points.Count == 1)
            {
                var dot = stroke.Points[0];
                return DistanceToSegmentSquared(new Point(dot.X, dot.Y), start, end) < radius * radius ? parts : null;
            }
            bool changed = false;
            BoardStroke current = null;
            void Append(BoardStrokePoint a, BoardStrokePoint b, double left, double right)
            {
                if (right - left < 1e-8) return;
                if (current == null)
                {
                    current = BoardStroke.Create(stroke.Color, stroke.Thickness);
                    current.PressureSensitive = stroke.PressureSensitive;
                    current.Points.Add(InterpolateInk(a, b, left));
                    parts.Add(current);
                }
                current.Points.Add(InterpolateInk(a, b, right));
            }
            for (int i = 1; i < stroke.Points.Count; i++)
            {
                var a = stroke.Points[i - 1];
                var b = stroke.Points[i];
                if (!CutInterval(new Point(a.X, a.Y), new Point(b.X, b.Y), start, end, radius, out double from, out double to))
                {
                    Append(a, b, 0, 1);
                    continue;
                }
                changed = true;
                Append(a, b, 0, from);
                current = null;
                Append(a, b, to, 1);
            }
            return changed ? parts : null;
        }
    }
}
