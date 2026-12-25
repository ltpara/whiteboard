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
        private static readonly Brush MinorGridBrush = Brush("#FFEAEFF5");
        private static readonly Brush MajorGridBrush = Brush("#FFC6CFD9");
        private static readonly Brush AxisBrush = Brush("#FF2D3748");
        private static readonly Brush TickTextBrush = Brush("#FF374151");
        private static readonly Brush CurveBrush = Brush("#FF2672CE");
        private static readonly Brush BorderBrushValue = Brush("#FFCBD5E1");

        private BoardFunctionGraph _graph;
        private BoardFunctionExpression _expression;
        private FunctionCurveState _curveState;
        private bool _curveStateLoadFailed;
        private readonly Typeface _typeface = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        private readonly Typeface _mathTypeface = new Typeface(new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI"),
            FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

        public FunctionGraphView(BoardFunctionGraph graph, double width = 480, double height = 320, bool showFormulaFooter = true)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            ShowFormulaFooter = showFormulaFooter;
            SetGraph(graph);
            Width = width;
            Height = height;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Animated);
        }

        public static FunctionGraphView ForElement(BoardElement element)
        {
            return new FunctionGraphView(element.FunctionGraph, Math.Max(1, element.Width), Math.Max(1, element.Height), showFormulaFooter: true);
        }

        public bool ShowFormulaFooter { get; set; }
        public IReadOnlyList<string> ParametersUsed => _expression.ParametersUsed;
        public FunctionCurveState CurveState => _curveState;
        internal bool CurveStateLoadFailed => _curveStateLoadFailed;

        public void SetGraph(BoardFunctionGraph graph)
        {
            if (graph == null) throw new ArgumentNullException(nameof(graph));
            BoardFunctionGraph next = graph.Clone();
            next.Validate();
            if (_expression == null || !string.Equals(_graph?.Expression, next.Expression, StringComparison.Ordinal))
                _expression = BoardFunctionExpression.Parse(next.Expression);
            bool hasCurveStatePayload = !string.IsNullOrWhiteSpace(next.CurveStateJson);
            _curveState = hasCurveStatePayload ? FunctionCurveState.FromJson(next.CurveStateJson) : null;
            _curveStateLoadFailed = hasCurveStatePayload &&
                (_curveState == null || !FunctionFamilyAnalyzer.IsCurveStateUsable(_curveState));
            if (_curveStateLoadFailed) _curveState = null;
            _graph = next;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            double w = ActualWidth > 0 ? ActualWidth : Width;
            double h = ActualHeight > 0 ? ActualHeight : Height;
            if (w <= 4 || h <= 4) return;

            Rect bounds = new Rect(0, 0, w, h);
            dc.DrawRectangle(Brushes.White, new Pen(BorderBrushValue, 1), bounds);

            double padLeft = ShowFormulaFooter ? 10 : 1;
            double padTop = ShowFormulaFooter ? 10 : 1;
            double padRight = ShowFormulaFooter ? 10 : 1;
            double padBottom = ShowFormulaFooter ? 28 : 1;
            var plot = new Rect(padLeft, padTop, Math.Max(1, w - padLeft - padRight), Math.Max(1, h - padTop - padBottom));
            dc.DrawRectangle(Brushes.White, null, plot);

            var clip = new RectangleGeometry(plot);
            dc.PushClip(clip);

            bool usePiTicks = _graph.UsePiTicks ?? (_curveState != null && _curveState.Family == FunctionFamily.Trigonometric);
            double xSpan = Math.Max(1e-6, _graph.XMaximum - _graph.XMinimum);
            double ySpan = Math.Max(1e-6, _graph.YMaximum - _graph.YMinimum);
            double xStep = usePiTicks ? ChoosePiStep(xSpan) : ChooseNiceStep(xSpan, 5);
            double yStep = ChooseNiceStep(ySpan, 5);
            int subDivs = usePiTicks ? 2 : 5;

            double xZero = MapX(0, plot);
            double yZero = MapY(0, plot);

            // 1. Grid lines (crisp device-snapped 5 minor subdivisions per major grid line)
            if (_graph.ShowGrid)
            {
                var minorPen = new Pen(MinorGridBrush, 0.85);
                var majorPen = new Pen(MajorGridBrush, 1.0);
                minorPen.Freeze();
                majorPen.Freeze();

                double xStart = Math.Floor(_graph.XMinimum / xStep) * xStep;
                for (int i = 0; i <= 120; i++)
                {
                    double x = xStart + i * xStep;
                    if (x > _graph.XMaximum + xStep * 0.5) break;
                    double px = Math.Floor(MapX(x, plot)) + 0.5;
                    if (px >= plot.Left && px <= plot.Right)
                        dc.DrawLine(majorPen, new Point(px, plot.Top), new Point(px, plot.Bottom));
                    for (int s = 1; s < subDivs; s++)
                    {
                        double spx = Math.Floor(MapX(x + xStep * s / subDivs, plot)) + 0.5;
                        if (spx >= plot.Left && spx <= plot.Right)
                            dc.DrawLine(minorPen, new Point(spx, plot.Top), new Point(spx, plot.Bottom));
                    }
                }

                double yStart = Math.Floor(_graph.YMinimum / yStep) * yStep;
                for (int i = 0; i <= 120; i++)
                {
                    double y = yStart + i * yStep;
                    if (y > _graph.YMaximum + yStep * 0.5) break;
                    double py = Math.Floor(MapY(y, plot)) + 0.5;
                    if (py >= plot.Top && py <= plot.Bottom)
                        dc.DrawLine(majorPen, new Point(plot.Left, py), new Point(plot.Right, py));
                    for (int s = 1; s < subDivs; s++)
                    {
                        double spy = Math.Floor(MapY(y + yStep * s / subDivs, plot)) + 0.5;
                        if (spy >= plot.Top && spy <= plot.Bottom)
                            dc.DrawLine(minorPen, new Point(plot.Left, spy), new Point(plot.Right, spy));
                    }
                }
            }

            // 2. Axes with arrowheads and x / y labels (placed cleanly so y never overlaps top tick number)
            var axisPen = new Pen(AxisBrush, 1.4);
            axisPen.Freeze();
            bool hasXAxis = InRange(0, _graph.YMinimum, _graph.YMaximum);
            bool hasYAxis = InRange(0, _graph.XMinimum, _graph.XMaximum);
            double xZeroSnapped = Math.Floor(xZero) + 0.5;
            double yZeroSnapped = Math.Floor(yZero) + 0.5;

            if (hasXAxis)
            {
                dc.DrawLine(axisPen, new Point(plot.Left, yZeroSnapped), new Point(plot.Right - 4, yZeroSnapped));
                DrawArrowHead(dc, AxisBrush, new Point(plot.Right - 3, yZeroSnapped), 1, 0);
                DrawLabel(dc, "x", new Point(plot.Right - 14, Math.Max(plot.Top + 2, yZeroSnapped - 19)), 12.5, false, _mathTypeface, AxisBrush);
            }
            if (hasYAxis)
            {
                dc.DrawLine(axisPen, new Point(xZeroSnapped, plot.Bottom), new Point(xZeroSnapped, plot.Top + 4));
                DrawArrowHead(dc, AxisBrush, new Point(xZeroSnapped, plot.Top + 3), 0, -1);
                double yLabelX = xZeroSnapped + 7 <= plot.Right - 14 ? xZeroSnapped + 7 : xZeroSnapped - 16;
                DrawLabel(dc, "y", new Point(yLabelX, plot.Top + 2), 12.5, false, _mathTypeface, AxisBrush);
            }

            // 3. Coordinate tick marks and numeric labels (controlled by ShowAxisTicks)
            if (_graph.ShowAxisTicks)
            {
                double clampedAxisY = Math.Max(plot.Top + 16, Math.Min(plot.Bottom - 20, yZeroSnapped));
                double clampedAxisX = Math.Max(plot.Left + 30, Math.Min(plot.Right - 16, xZeroSnapped));

                if (hasXAxis && hasYAxis)
                    DrawLabel(dc, "0", new Point(xZeroSnapped - 11, yZeroSnapped + 3), 10.5, false, _typeface, TickTextBrush);

                double xStart = Math.Floor(_graph.XMinimum / xStep) * xStep;
                for (int i = 0; i <= 120; i++)
                {
                    double x = xStart + i * xStep;
                    if (x > _graph.XMaximum + xStep * 0.5) break;

                    if (hasXAxis)
                    {
                        for (int s = 1; s < subDivs; s++)
                        {
                            double spx = Math.Floor(MapX(x + xStep * s / subDivs, plot)) + 0.5;
                            if (spx >= plot.Left + 4 && spx <= plot.Right - 14)
                                dc.DrawLine(axisPen, new Point(spx, yZeroSnapped), new Point(spx, yZeroSnapped + 2.5));
                        }
                    }

                    if (Math.Abs(x) < xStep * 0.15) continue;
                    double px = Math.Floor(MapX(x, plot)) + 0.5;
                    if (px < plot.Left + 16 || px > plot.Right - 24) continue;
                    if (hasXAxis)
                        dc.DrawLine(axisPen, new Point(px, yZeroSnapped), new Point(px, yZeroSnapped + 4.5));

                    string lbl = usePiTicks ? FormatPiTick(x) : FormatTick(x);
                    DrawLabel(dc, lbl, new Point(px, clampedAxisY + 5), 10.5, true, _typeface, TickTextBrush);
                }

                double yStart = Math.Floor(_graph.YMinimum / yStep) * yStep;
                for (int i = 0; i <= 120; i++)
                {
                    double y = yStart + i * yStep;
                    if (y > _graph.YMaximum + yStep * 0.5) break;

                    if (hasYAxis)
                    {
                        for (int s = 1; s < subDivs; s++)
                        {
                            double spy = Math.Floor(MapY(y + yStep * s / subDivs, plot)) + 0.5;
                            if (spy >= plot.Top + 14 && spy <= plot.Bottom - 4)
                                dc.DrawLine(axisPen, new Point(xZeroSnapped, spy), new Point(xZeroSnapped + 2.5, spy));
                        }
                    }

                    if (Math.Abs(y) < yStep * 0.15) continue;
                    double py = Math.Floor(MapY(y, plot)) + 0.5;
                    if (py < plot.Top + 20 || py > plot.Bottom - 16) continue;
                    if (hasYAxis)
                        dc.DrawLine(axisPen, new Point(xZeroSnapped, py), new Point(xZeroSnapped + 4.5, py));

                    string lbl = FormatTick(y);
                    double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
                    var ft = new FormattedText(lbl, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        _typeface, 10.5, TickTextBrush, dpi);
                    double tx = Math.Max(plot.Left + 3, clampedAxisX - ft.Width - 6);
                    dc.DrawText(ft, new Point(tx, py - ft.Height * 0.5));
                }
            }

            // 4. Curve and key points
            if (_curveStateLoadFailed)
                DrawCurveStateWarning(dc, plot);
            else
                DrawCurve(dc, plot);
            if (!_curveStateLoadFailed && _curveState != null && _curveState.ShowKeyPoints)
                DrawKeyPoints(dc, plot);

            dc.Pop();

            if (ShowFormulaFooter)
            {
                dc.DrawRectangle(null, new Pen(BorderBrushValue, 1), plot);
                string formulaLabel = _curveStateLoadFailed
                    ? "函数状态损坏，请重新编辑"
                    : _curveState != null
                    ? FunctionFamilyAnalyzer.FormatPrintedFormula(_curveState)
                    : "y = " + _graph.Expression;
                DrawFormulaLabel(dc, formulaLabel, new Point(padLeft, bounds.Bottom - 22), 12.5);
            }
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
            double ySpan = Math.Max(1.0, _graph.YMaximum - _graph.YMinimum);
            double jumpLimit = ySpan * 1.8;
            double yLower = _graph.YMinimum - ySpan * 3.0;
            double yUpper = _graph.YMaximum + ySpan * 3.0;

            Func<double, double> evaluate = _curveState != null
                ? FunctionFamilyAnalyzer.CompileCurveEvaluator(_curveState)
                : (Func<double, double>)(x => _expression.Evaluate(x, _graph));

            Brush strokeBrush = _curveState != null ? TryParseBrush(_curveState.ColorHex, CurveBrush) : CurveBrush;
            var pen = new Pen(strokeBrush, 2.6)
            {
                LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                bool hasOpenFigure = false;
                double prevY = double.NaN;

                double maxAbsY = Math.Max(1e6, ySpan * 100.0);
                for (int index = 0; index <= count; index++)
                {
                    double x = _graph.XMinimum + xSpan * index / count;
                    double y = evaluate(x);
                    bool valid = !double.IsNaN(y) && !double.IsInfinity(y) && Math.Abs(y) < maxAbsY;
                    if (valid && hasOpenFigure && Math.Abs(y - prevY) > jumpLimit)
                        hasOpenFigure = false;

                    if (!valid || y < yLower || y > yUpper)
                    {
                        hasOpenFigure = false;
                        prevY = double.NaN;
                        continue;
                    }

                    var current = new Point(MapX(x, plot), MapY(y, plot));
                    if (!hasOpenFigure)
                    {
                        ctx.BeginFigure(current, false, false);
                        hasOpenFigure = true;
                    }
                    else
                    {
                        ctx.LineTo(current, true, true);
                    }
                    prevY = y;
                }
            }
            geometry.Freeze();
            dc.DrawGeometry(null, pen, geometry);
        }

        private void DrawCurveStateWarning(DrawingContext dc, Rect plot)
        {
            var background = new SolidColorBrush(Color.FromArgb(245, 255, 247, 237));
            var border = new Pen(new SolidColorBrush(Color.FromRgb(234, 179, 8)), 1.2);
            dc.DrawRoundedRectangle(background, border, new Rect(plot.Left + 14, plot.Top + 14,
                Math.Max(80, plot.Width - 28), 54), 8, 8);
            DrawLabel(dc, "函数曲线数据损坏", new Point(plot.Left + plot.Width / 2, plot.Top + 24),
                13, true, _typeface, new SolidColorBrush(Color.FromRgb(146, 64, 14)));
            DrawLabel(dc, "请打开编辑器重新保存此函数", new Point(plot.Left + plot.Width / 2, plot.Top + 44),
                11, true, _typeface, new SolidColorBrush(Color.FromRgb(120, 53, 15)));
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
                dc.DrawEllipse(dotBrush, ring, p, 3.8, 3.8);
            }
        }

        private static void DrawArrowHead(DrawingContext dc, Brush brush, Point tip, double dx, double dy)
        {
            double len = 7.5;
            double halfW = 3.8;
            Point back = new Point(tip.X - dx * len, tip.Y - dy * len);
            Point left = new Point(back.X - dy * halfW, back.Y + dx * halfW);
            Point right = new Point(back.X + dy * halfW, back.Y - dx * halfW);
            var geo = new StreamGeometry();
            using (StreamGeometryContext ctx = geo.Open())
            {
                ctx.BeginFigure(tip, true, true);
                ctx.LineTo(left, true, false);
                ctx.LineTo(right, true, false);
            }
            geo.Freeze();
            dc.DrawGeometry(brush, null, geo);
        }

        private void DrawLabel(DrawingContext dc, string value, Point point, double size, bool centered, Typeface typeface, Brush brush)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var text = new FormattedText(value, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                typeface, size, brush, dpi);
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

        private static double ChooseNiceStep(double span, int targetCount)
        {
            double raw = Math.Max(1e-6, span) / Math.Max(2, targetCount);
            double exp = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double frac = raw / exp;
            if (frac <= 1.5) return 1 * exp;
            if (frac <= 3.5) return 2 * exp;
            if (frac <= 7.5) return 5 * exp;
            return 10 * exp;
        }

        private static double ChoosePiStep(double span)
        {
            double[] steps = { Math.PI / 4, Math.PI / 2, Math.PI, 2 * Math.PI, 4 * Math.PI };
            foreach (double s in steps)
            {
                if (span / s <= 8) return s;
            }
            double piSpan = span / Math.PI;
            double nicePiMultiple = ChooseNiceStep(piSpan, 6);
            return Math.Max(4.0, Math.Round(nicePiMultiple)) * Math.PI;
        }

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
