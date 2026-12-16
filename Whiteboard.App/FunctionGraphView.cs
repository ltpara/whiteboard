using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    /// <summary>Vector function plot shared by the canvas, editor preview and courseware thumbnails.</summary>
    internal sealed class FunctionGraphView : FrameworkElement
    {
        private static readonly Brush GridBrush = Brush("#FFE4E9F0");
        private static readonly Brush AxisBrush = Brush("#FF46556A");
        private static readonly Brush CurveBrush = Brush("#FF2672CE");
        private static readonly Brush BorderBrushValue = Brush("#FFB9C3D1");
        private BoardFunctionGraph _graph;
        private BoardFunctionExpression _expression;
        private FunctionCurveState _curveState;
        private readonly Typeface _typeface = new Typeface(new FontFamily("Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private readonly Typeface _mathTypeface = new Typeface(new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public FunctionGraphView(BoardFunctionGraph graph, double width = 480, double height = 320)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            SetGraph(graph);
            Width = width;
            Height = height;
            SnapsToDevicePixels = true;
        }

        public static FunctionGraphView ForElement(BoardElement element)
        {
            return new FunctionGraphView(element.FunctionGraph, Math.Max(1, element.Width), Math.Max(1, element.Height));
        }

        public IReadOnlyList<string> ParametersUsed => _expression.ParametersUsed;
        public FunctionCurveState CurveState => _curveState;

        public void SetGraph(BoardFunctionGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            BoardFunctionGraph next = graph.Clone();
            next.Validate();
            if (_expression == null || !string.Equals(_graph?.Expression, next.Expression, StringComparison.Ordinal))
                _expression = BoardFunctionExpression.Parse(next.Expression);
            _curveState = !string.IsNullOrWhiteSpace(next.CurveStateJson)
                ? FunctionCurveState.FromJson(next.CurveStateJson)
                : null;
            _graph = next;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            Rect bounds = new Rect(0, 0, ActualWidth > 0 ? ActualWidth : Width, ActualHeight > 0 ? ActualHeight : Height);
            dc.DrawRectangle(Brushes.White, new Pen(BorderBrushValue, 1), bounds);
            double left = 44, top = 16, right = 14, bottom = 30;
            var plot = new Rect(left, top, Math.Max(1, bounds.Width - left - right), Math.Max(1, bounds.Height - top - bottom));
            dc.DrawRectangle(Brushes.White, null, plot);
            var clip = new RectangleGeometry(plot);
            dc.PushClip(clip);

            bool usePiTicks = _curveState != null && _curveState.Family == FunctionFamily.Trigonometric;
            double xZero = MapX(0, plot), yZero = MapY(0, plot);
            double xStart = Math.Ceiling(_graph.XMinimum / _graph.XTick - 1e-10) * _graph.XTick;
            for (int index = 0; index <= 200; index++)
            {
                double x = xStart + index * _graph.XTick;
                if (x > _graph.XMaximum + _graph.XTick * 1e-8) break;
                double px = MapX(x, plot);
                dc.DrawLine(new Pen(GridBrush, 1), new Point(px, plot.Top), new Point(px, plot.Bottom));
                double axisY = InRange(0, _graph.YMinimum, _graph.YMaximum) ? yZero : plot.Bottom;
                dc.DrawLine(new Pen(AxisBrush, 1), new Point(px, axisY - 3), new Point(px, axisY + 3));
                if (Math.Abs(x) > _graph.XTick * 1e-8)
                {
                    string lbl = usePiTicks ? FormatPiTick(x) : FormatTick(x);
                    DrawLabel(dc, lbl, new Point(px, Math.Min(plot.Bottom - 13, axisY + 5)), 10, true);
                }
            }

            double yStart = Math.Ceiling(_graph.YMinimum / _graph.YTick - 1e-10) * _graph.YTick;
            for (int index = 0; index <= 200; index++)
            {
                double y = yStart + index * _graph.YTick;
                if (y > _graph.YMaximum + _graph.YTick * 1e-8) break;
                double py = MapY(y, plot);
                dc.DrawLine(new Pen(GridBrush, 1), new Point(plot.Left, py), new Point(plot.Right, py));
                double axisX = InRange(0, _graph.XMinimum, _graph.XMaximum) ? xZero : plot.Left;
                dc.DrawLine(new Pen(AxisBrush, 1), new Point(axisX - 3, py), new Point(axisX + 3, py));
                if (Math.Abs(y) > _graph.YTick * 1e-8)
                    DrawLabel(dc, FormatTick(y), new Point(Math.Min(plot.Right - 28, axisX + 5), py - 7), 10, false);
            }

            if (InRange(0, _graph.YMinimum, _graph.YMaximum))
                dc.DrawLine(new Pen(AxisBrush, 1.6), new Point(plot.Left, yZero), new Point(plot.Right, yZero));
            if (InRange(0, _graph.XMinimum, _graph.XMaximum))
                dc.DrawLine(new Pen(AxisBrush, 1.6), new Point(xZero, plot.Top), new Point(xZero, plot.Bottom));

            DrawCurve(dc, plot);
            if (_curveState != null)
                DrawKeyPoints(dc, plot);

            dc.Pop();
            dc.DrawRectangle(null, new Pen(BorderBrushValue, 1), plot);
            DrawLabel(dc, "x", new Point(plot.Right - 7, plot.Bottom + 7), 11, true);
            string formulaLabel = _curveState != null
                ? FunctionFamilyAnalyzer.FormatPrintedFormula(_curveState)
                : "y = " + _graph.Expression;
            DrawFormulaLabel(dc, formulaLabel, new Point(left, bounds.Bottom - 21), 12.5);
        }

        internal static void DrawGraph(DrawingContext context, BoardElement element, Rect bounds)
        {
            var view = ForElement(element);
            view.Measure(bounds.Size);
            view.Arrange(new Rect(0, 0, bounds.Width, bounds.Height));
            view.UpdateLayout();
            context.DrawRectangle(new VisualBrush(view) { Stretch = Stretch.Fill }, null, bounds);
        }

        private void DrawCurve(DrawingContext dc, Rect plot)
        {
            int count = Math.Max(256, Math.Min(2048, (int)Math.Ceiling(plot.Width * 2)));
            double xSpan = _graph.XMaximum - _graph.XMinimum;
            bool hasPrevious = false;
            Point previous = new Point();
            Brush strokeBrush = _curveState != null ? TryParseBrush(_curveState.ColorHex, CurveBrush) : CurveBrush;
            var pen = new Pen(strokeBrush, 2.4) { LineJoin = PenLineJoin.Round };
            for (int index = 0; index <= count; index++)
            {
                double x = _graph.XMinimum + xSpan * index / count;
                double y = _curveState != null
                    ? FunctionFamilyAnalyzer.EvaluateCurve(_curveState, x)
                    : _expression.Evaluate(x, _graph);
                bool valid = !double.IsNaN(y) && !double.IsInfinity(y) && y >= _graph.YMinimum && y <= _graph.YMaximum;
                if (!valid) { hasPrevious = false; continue; }
                var current = new Point(MapX(x, plot), MapY(y, plot));
                if (hasPrevious && Math.Abs(current.Y - previous.Y) <= plot.Height * .65)
                    dc.DrawLine(pen, previous, current);
                previous = current;
                hasPrevious = true;
            }
        }

        private void DrawKeyPoints(DrawingContext dc, Rect plot)
        {
            var vp = new FunctionViewportState
            {
                XMin = _graph.XMinimum,
                XMax = _graph.XMaximum,
                YMin = _graph.YMinimum,
                YMax = _graph.YMaximum
            };
            List<FunctionKeyPoint> points = FunctionFamilyAnalyzer.ComputeKeyPoints(_curveState, vp);
            Brush dotBrush = TryParseBrush(_curveState.ColorHex, CurveBrush);
            var ring = new Pen(Brushes.White, 1.5);
            foreach (FunctionKeyPoint kp in points)
            {
                if (kp.Kind == FunctionKeyPointKind.AxisOfSymmetry)
                {
                    if (!InRange(kp.X, _graph.XMinimum, _graph.XMaximum)) continue;
                    double sx = MapX(kp.X, plot);
                    var dash = new Pen(dotBrush, 1.0) { DashStyle = new DashStyle(new[] { 4.0, 4.0 }, 0) };
                    dc.DrawLine(dash, new Point(sx, plot.Top), new Point(sx, plot.Bottom));
                    continue;
                }
                if (!InRange(kp.X, _graph.XMinimum, _graph.XMaximum) || !InRange(kp.Y, _graph.YMinimum, _graph.YMaximum))
                    continue;
                Point p = new Point(MapX(kp.X, plot), MapY(kp.Y, plot));
                dc.DrawEllipse(dotBrush, ring, p, 4.0, 4.0);
            }
        }

        private void DrawLabel(DrawingContext dc, string value, Point point, double size, bool centered)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                _typeface, size, AxisBrush, dpi);
            dc.DrawText(text, new Point(centered ? point.X - text.Width / 2 : point.X, point.Y));
        }

        private void DrawFormulaLabel(DrawingContext dc, string value, Point point, double size)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            Brush fg = _curveState != null ? TryParseBrush(_curveState.ColorHex, AxisBrush) : AxisBrush;
            var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                _mathTypeface, size, fg, dpi);
            dc.DrawText(text, point);
        }

        private double MapX(double x, Rect plot) => plot.Left +
            (x - _graph.XMinimum) / (_graph.XMaximum - _graph.XMinimum) * plot.Width;

        private double MapY(double y, Rect plot) => plot.Bottom -
            (y - _graph.YMinimum) / (_graph.YMaximum - _graph.YMinimum) * plot.Height;

        private static bool InRange(double value, double minimum, double maximum) => value >= minimum && value <= maximum;
        private static string FormatTick(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private static string FormatPiTick(double x)
        {
            double ratio = x / Math.PI;
            double halves = Math.Round(ratio * 2.0);
            if (Math.Abs(ratio * 2.0 - halves) < 0.08)
            {
                int h = (int)halves;
                if (h == 0) return "0";
                string sign = h < 0 ? "−" : "";
                int ah = Math.Abs(h);
                if (ah % 2 == 0)
                {
                    int n = ah / 2;
                    return sign + (n == 1 ? "π" : n + "π");
                }
                return sign + (ah == 1 ? "π/2" : ah + "π/2");
            }
            return FormatTick(x);
        }

        private static Brush TryParseBrush(string hex, Brush fallback)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex) is Color c)
                    return new SolidColorBrush(c);
            }
            catch
            {
            }
            return fallback;
        }

        private static Brush Brush(string color) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
}
