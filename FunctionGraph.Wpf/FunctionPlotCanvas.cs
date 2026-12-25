using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;

namespace FunctionGraph.Wpf
{
    /// <summary>
    /// High-DPI interactive mathematical coordinate plane supporting linear, quadratic,
    /// trigonometric (with π-axis ticks and tan(x) asymptote handling), multi-curve overlay,
    /// key mathematical annotations, pan/zoom, dark chalkboard & light whiteboard themes,
    /// and 2x high-DPI PNG snapshot export.
    /// </summary>
    public sealed class FunctionPlotCanvas : FrameworkElement
    {
        private readonly List<FunctionCurveState> _curves = new List<FunctionCurveState>();
        private FunctionViewportState _viewport = new FunctionViewportState();
        private string _activeCurveId;
        private bool _isDarkBoard;
        private bool _showKeyPoints = true;
        private bool _showFormulaBadge = true;
        private bool _isPanning;
        private Point _panStartPoint;
        private double _panStartXMin, _panStartXMax, _panStartYMin, _panStartYMax;
        private bool _isCurveEditMode;
        private CurveDragSession _activeDragSession;
        private Point _activeDragScreenPoint;
        private CurveDragHandleKind _hoveredHandle = CurveDragHandleKind.None;
        private bool _isHoveringCurve;
        private DateTime _lastTapUtc = DateTime.MinValue;
        private Point _lastTapPoint;

        public event Action ViewportChanged;
        public event Action<string> ActiveCurveSelected;
        public event Action<bool> CurveEditModeChanged;
        public event Action<FunctionCurveState> CurveDragged;

        public FunctionPlotCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            Cursor = Cursors.Hand;
            MouseLeftButtonDown += OnMouseLeftButtonDown;
            MouseMove += OnMouseMove;
            MouseLeftButtonUp += OnMouseLeftButtonUp;
            LostMouseCapture += OnLostMouseCapture;
            MouseWheel += OnMouseWheel;
        }

        public FunctionViewportState Viewport
        {
            get => _viewport;
            set
            {
                _viewport = value ?? new FunctionViewportState();
                InvalidateVisual();
                ViewportChanged?.Invoke();
            }
        }

        public bool IsDarkBoard
        {
            get => _isDarkBoard;
            set
            {
                if (_isDarkBoard == value) return;
                _isDarkBoard = value;
                InvalidateVisual();
            }
        }

        public bool ShowKeyPoints
        {
            get => _showKeyPoints;
            set
            {
                if (_showKeyPoints == value) return;
                _showKeyPoints = value;
                InvalidateVisual();
            }
        }

        public bool ShowFormulaBadge
        {
            get => _showFormulaBadge;
            set
            {
                if (_showFormulaBadge == value) return;
                _showFormulaBadge = value;
                InvalidateVisual();
            }
        }

        public bool IsCurveEditMode
        {
            get => _isCurveEditMode;
            set
            {
                if (_isCurveEditMode == value) return;
                _isCurveEditMode = value;
                if (!value)
                {
                    _activeDragSession = null;
                    _isPanning = false;
                    _hoveredHandle = CurveDragHandleKind.None;
                    _isHoveringCurve = false;
                    if (IsMouseCaptured) ReleaseMouseCapture();
                    Cursor = Cursors.Hand;
                }
                else
                {
                    Cursor = Cursors.Arrow;
                }
                InvalidateVisual();
                CurveEditModeChanged?.Invoke(value);
            }
        }

        /// <summary>
        /// Programmatically applies a curve-drag gesture in world coordinates (used for automated verification).
        /// </summary>
        public bool DragActiveCurve(CurveDragHandleKind handleKind, double startWorldX, double startWorldY, double endWorldX, double endWorldY)
        {
            FunctionCurveState active = GetActiveCurve();
            if (active == null) return false;
            CurveDragSession session = FunctionCurveDragEngine.BeginDrag(active, handleKind, startWorldX, startWorldY, _viewport);
            bool changed = FunctionCurveDragEngine.ApplyDrag(active, session, endWorldX, endWorldY);
            if (changed)
            {
                InvalidateVisual();
                CurveDragged?.Invoke(active);
            }
            return changed;
        }

        private FunctionCurveState GetActiveCurve() =>
            _curves.FirstOrDefault(c => c.Id == _activeCurveId) ?? _curves.LastOrDefault();

        public string ActiveCurveId
        {
            get => _activeCurveId;
            set
            {
                _activeCurveId = value;
                InvalidateVisual();
            }
        }

        public IReadOnlyList<FunctionCurveState> Curves => _curves;

        public void SetCurves(IEnumerable<FunctionCurveState> curves, string activeCurveId = null)
        {
            _activeDragSession = null;
            _isPanning = false;
            _hoveredHandle = CurveDragHandleKind.None;
            _isHoveringCurve = false;
            if (IsMouseCaptured) ReleaseMouseCapture();
            Cursor = _isCurveEditMode ? Cursors.Arrow : Cursors.Hand;
            _curves.Clear();
            if (curves != null)
                _curves.AddRange(curves.Where(c => c != null));
            _activeCurveId = activeCurveId ?? _curves.LastOrDefault()?.Id;
            InvalidateVisual();
        }

        public void RefreshPlot()
        {
            InvalidateVisual();
        }

        public void ZoomBy(double factor)
        {
            double cx = (_viewport.XMin + _viewport.XMax) * 0.5;
            double cy = (_viewport.YMin + _viewport.YMax) * 0.5;
            ZoomAround(cx, cy, factor);
        }

        public void ZoomAround(double worldX, double worldY, double factor)
        {
            double spanX = Math.Max(0.02, Math.Min(200000.0, (_viewport.XMax - _viewport.XMin) * factor));
            double spanY = Math.Max(0.02, Math.Min(200000.0, (_viewport.YMax - _viewport.YMin) * factor));
            double rx = (worldX - _viewport.XMin) / Math.Max(1e-9, _viewport.XMax - _viewport.XMin);
            double ry = (worldY - _viewport.YMin) / Math.Max(1e-9, _viewport.YMax - _viewport.YMin);
            _viewport.XMin = worldX - spanX * rx;
            _viewport.XMax = _viewport.XMin + spanX;
            _viewport.YMin = worldY - spanY * ry;
            _viewport.YMax = _viewport.YMin + spanY;
            InvalidateVisual();
            ViewportChanged?.Invoke();
        }

        public void ResetViewportForActiveCurve()
        {
            bool keepGrid = _viewport?.ShowGrid ?? true;
            bool keepTicks = _viewport?.ShowAxisTicks ?? true;
            FunctionCurveState active = _curves.FirstOrDefault(c => c.Id == _activeCurveId) ?? _curves.LastOrDefault();
            _viewport = active != null
                ? FunctionFamilyAnalyzer.BuildRecommendedViewport(active, _isDarkBoard)
                : new FunctionViewportState { DarkBoardTheme = _isDarkBoard };
            _viewport.ShowGrid = keepGrid;
            _viewport.ShowAxisTicks = keepTicks;
            InvalidateVisual();
            ViewportChanged?.Invoke();
        }

        /// <summary>
        /// Renders the current coordinate plane and plotted curves into a crisp high-DPI PNG byte array.
        /// </summary>
        public byte[] RenderSnapshot(double dpiScale = 2.0)
        {
            double w = ActualWidth > 40 ? ActualWidth : 880;
            double h = ActualHeight > 40 ? ActualHeight : 540;
            double scale = Math.Max(1.0, Math.Min(3.0, dpiScale));
            int pw = Math.Max(160, (int)Math.Round(w * scale));
            int ph = Math.Max(120, (int)Math.Round(h * scale));

            var dv = new DrawingVisual();
            using (DrawingContext dc = dv.RenderOpen())
            {
                dc.PushTransform(new ScaleTransform(scale, scale));
                DrawPlot(dc, w, h);
                dc.Pop();
            }

            var rtb = new RenderTargetBitmap(pw, ph, 96.0, 96.0, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(rtb));
            using (var ms = new MemoryStream())
            {
                encoder.Save(ms);
                return ms.ToArray();
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            if (ActualWidth <= 4 || ActualHeight <= 4) return;
            DrawPlot(dc, ActualWidth, ActualHeight);
        }

        private void DrawPlot(DrawingContext dc, double width, double height)
        {
            Color bgColor = _isDarkBoard ? Color.FromRgb(14, 38, 30) : Color.FromRgb(255, 255, 255);
            Color gridMinorColor = _isDarkBoard ? Color.FromArgb(26, 148, 210, 189) : Color.FromRgb(234, 238, 244);
            Color gridMajorColor = _isDarkBoard ? Color.FromArgb(66, 167, 243, 208) : Color.FromRgb(196, 204, 216);
            Color axisColor = _isDarkBoard ? Color.FromRgb(226, 245, 235) : Color.FromRgb(36, 44, 56);
            Color tickTextColor = _isDarkBoard ? Color.FromRgb(186, 224, 208) : Color.FromRgb(55, 65, 81);

            dc.DrawRectangle(new SolidColorBrush(bgColor), null, new Rect(0, 0, width, height));

            double xMin = _viewport.XMin;
            double xMax = _viewport.XMax;
            double yMin = _viewport.YMin;
            double yMax = _viewport.YMax;
            double spanX = Math.Max(1e-6, xMax - xMin);
            double spanY = Math.Max(1e-6, yMax - yMin);

            double ToScreenX(double wx) => (wx - xMin) / spanX * width;
            double ToScreenY(double wy) => height - (wy - yMin) / spanY * height;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var uiTypeface = new Typeface(new FontFamily("Segoe UI, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var mathTypeface = new Typeface(new FontFamily("Cambria Math, Georgia, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

            // Grid lines (Seewo-style 5 minor subdivisions per major grid interval)
            var minorPen = new Pen(new SolidColorBrush(gridMinorColor), 1.0);
            var majorPen = new Pen(new SolidColorBrush(gridMajorColor), 1.0);
            minorPen.Freeze();
            majorPen.Freeze();

            double xStep = _viewport.UsePiTicks ? ChoosePiStep(spanX) : ChooseNiceStep(spanX, 6);
            double yStep = ChooseNiceStep(spanY, 6);
            int subDivs = _viewport.UsePiTicks ? 2 : 5;
            const int MaxGridIterations = 128;

            if (_viewport.ShowGrid && xStep > 0 && yStep > 0)
            {
                double startX = Math.Floor(xMin / xStep) * xStep;
                for (int i = 0; i < MaxGridIterations; i++)
                {
                    double x = startX + i * xStep;
                    if (x > xMax + xStep * 0.5) break;
                    double sx = ToScreenX(x);
                    if (sx >= 0 && sx <= width)
                        dc.DrawLine(majorPen, new Point(sx, 0), new Point(sx, height));
                    for (int s = 1; s < subDivs; s++)
                    {
                        double subX = ToScreenX(x + xStep * s / subDivs);
                        if (subX >= 0 && subX <= width)
                            dc.DrawLine(minorPen, new Point(subX, 0), new Point(subX, height));
                    }
                }

                double startY = Math.Floor(yMin / yStep) * yStep;
                for (int i = 0; i < MaxGridIterations; i++)
                {
                    double y = startY + i * yStep;
                    if (y > yMax + yStep * 0.5) break;
                    double sy = ToScreenY(y);
                    if (sy >= 0 && sy <= height)
                        dc.DrawLine(majorPen, new Point(0, sy), new Point(width, sy));
                    for (int s = 1; s < subDivs; s++)
                    {
                        double subY = ToScreenY(y + yStep * s / subDivs);
                        if (subY >= 0 && subY <= height)
                            dc.DrawLine(minorPen, new Point(0, subY), new Point(width, subY));
                    }
                }
            }

            // Axes
            var axisBrush = new SolidColorBrush(axisColor);
            var axisPen = new Pen(axisBrush, 1.5);
            axisPen.Freeze();
            var tickBrush = new SolidColorBrush(tickTextColor);

            double originX = ToScreenX(0);
            double originY = ToScreenY(0);
            double clampedAxisY = Math.Max(18, Math.Min(height - 22, originY));
            double clampedAxisX = Math.Max(34, Math.Min(width - 22, originX));

            if (originY >= 0 && originY <= height)
            {
                dc.DrawLine(axisPen, new Point(0, originY), new Point(width - 4, originY));
                DrawArrowHead(dc, axisBrush, new Point(width - 4, originY), 1, 0);
                DrawLabel(dc, "x", mathTypeface, 14, axisBrush, new Point(width - 16, originY - 22), dpi);
            }
            if (originX >= 0 && originX <= width)
            {
                dc.DrawLine(axisPen, new Point(originX, height), new Point(originX, 4));
                DrawArrowHead(dc, axisBrush, new Point(originX, 4), 0, -1);
                double yLblX = originX + 8 <= width - 16 ? originX + 8 : originX - 18;
                DrawLabel(dc, "y", mathTypeface, 14, axisBrush, new Point(yLblX, 4), dpi);
            }
            if (_viewport.ShowAxisTicks && originX >= 0 && originX <= width && originY >= 0 && originY <= height)
            {
                DrawLabel(dc, "0", uiTypeface, 12, tickBrush, new Point(originX - 12, originY + 4), dpi);
            }

            // Tick marks and labels (controlled by ShowAxisTicks)
            if (_viewport.ShowAxisTicks && xStep > 0 && yStep > 0)
            {
                double firstTickX = Math.Floor(xMin / xStep) * xStep;
                for (int i = 0; i < MaxGridIterations; i++)
                {
                    double x = firstTickX + i * xStep;
                    if (x > xMax + xStep * 0.5) break;
                    if (originY >= 0 && originY <= height)
                    {
                        for (int s = 1; s < subDivs; s++)
                        {
                            double subSx = ToScreenX(x + xStep * s / subDivs);
                            if (subSx >= 4 && subSx <= width - 14)
                                dc.DrawLine(axisPen, new Point(subSx, originY), new Point(subSx, originY + 3.0));
                        }
                    }

                    if (Math.Abs(x) < xStep * 0.15) continue;
                    double sx = ToScreenX(x);
                    if (sx < 18 || sx > width - 26) continue;
                    if (originY >= 0 && originY <= height)
                        dc.DrawLine(axisPen, new Point(sx, originY), new Point(sx, originY + 5.0));

                    string txt = _viewport.UsePiTicks ? FormatPiTick(x) : FormatTick(x);
                    var ft = CreateFormattedText(txt, uiTypeface, 12, tickBrush, dpi);
                    dc.DrawText(ft, new Point(sx - ft.Width * 0.5, clampedAxisY + 6));
                }

                double firstTickY = Math.Floor(yMin / yStep) * yStep;
                for (int i = 0; i < MaxGridIterations; i++)
                {
                    double y = firstTickY + i * yStep;
                    if (y > yMax + yStep * 0.5) break;
                    if (originX >= 0 && originX <= width)
                    {
                        for (int s = 1; s < subDivs; s++)
                        {
                            double subSy = ToScreenY(y + yStep * s / subDivs);
                            if (subSy >= 14 && subSy <= height - 4)
                                dc.DrawLine(axisPen, new Point(originX, subSy), new Point(originX + 3.0, subSy));
                        }
                    }

                    if (Math.Abs(y) < yStep * 0.15) continue;
                    double sy = ToScreenY(y);
                    if (sy < 22 || sy > height - 18) continue;
                    if (originX >= 0 && originX <= width)
                        dc.DrawLine(axisPen, new Point(originX, sy), new Point(originX + 5.0, sy));

                    string txt = FormatTick(y);
                    var ft = CreateFormattedText(txt, uiTypeface, 12, tickBrush, dpi);
                    double tx = Math.Max(4, clampedAxisX - ft.Width - 7);
                    dc.DrawText(ft, new Point(tx, sy - ft.Height * 0.5));
                }
            }

            // Empty canvas prompt
            if (_curves.Count == 0)
            {
                var emptyBrush = new SolidColorBrush(_isDarkBoard
                    ? Color.FromArgb(145, 203, 235, 220)
                    : Color.FromRgb(148, 163, 184));
                var ft = CreateFormattedText("在左侧手写函数后，点击标准印刷体卡片即可生成图像", uiTypeface, 15, emptyBrush, dpi);
                dc.DrawText(ft, new Point((width - ft.Width) * 0.5, (height - ft.Height) * 0.5 - 24));
                return;
            }

            // Render curves (inactive first, active on top)
            var orderedCurves = _curves
                .Where(c => c.IsVisible)
                .OrderBy(c => c.Id == _activeCurveId ? 1 : 0)
                .ToList();

            foreach (FunctionCurveState curve in orderedCurves)
            {
                bool isActive = curve.Id == _activeCurveId;
                Color curveColor = ParseColor(curve.ColorHex, _isDarkBoard);
                DrawSingleCurve(dc, curve, curveColor, isActive, width, height, xMin, xMax, yMin, yMax, ToScreenX, ToScreenY);
            }

            // Render key points for active curve
            FunctionCurveState active = orderedCurves.FirstOrDefault(c => c.Id == _activeCurveId) ?? orderedCurves.LastOrDefault();
            if (_showKeyPoints && active != null)
            {
                DrawKeyPoints(dc, active, ParseColor(active.ColorHex, _isDarkBoard), width, height, ToScreenX, ToScreenY, uiTypeface, dpi);
            }

            // Render interactive curve-drag control handles when in Curve Edit Mode
            if (_isCurveEditMode && active != null)
            {
                DrawCurveEditHandles(dc, active, ParseColor(active.ColorHex, _isDarkBoard), width, height, ToScreenX, ToScreenY, uiTypeface, dpi);
                if (_activeDragSession != null)
                {
                    DrawLiveDragTooltip(dc, active, ParseColor(active.ColorHex, _isDarkBoard), width, height, uiTypeface, dpi);
                }
            }

            // Top-left floating legend pill for active curve (optional when host renders its own bottom-left card)
            if (active != null)
            {
                if (_showFormulaBadge)
                    DrawActiveFormulaBadge(dc, active, ParseColor(active.ColorHex, _isDarkBoard), dpi);
                DrawInteractionHint(dc, width, height, ParseColor(active.ColorHex, _isDarkBoard), uiTypeface, dpi);
            }
        }

        private void DrawSingleCurve(
            DrawingContext dc,
            FunctionCurveState curve,
            Color curveColor,
            bool isActive,
            double width,
            double height,
            double xMin,
            double xMax,
            double yMin,
            double yMax,
            Func<double, double> toScreenX,
            Func<double, double> toScreenY)
        {
            int samples = Math.Max(480, Math.Min(1200, (int)Math.Round(width * 1.15)));
            double dx = (xMax - xMin) / samples;
            double ySpan = Math.Max(1.0, yMax - yMin);
            double jumpLimit = ySpan * 1.8;
            Func<double, double> evaluate = FunctionFamilyAnalyzer.CompileCurveEvaluator(curve);

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                bool hasOpenFigure = false;
                double prevY = double.NaN;

                double maxAbsY = Math.Max(1e6, ySpan * 100.0);
                for (int i = 0; i <= samples; i++)
                {
                    double wx = xMin + i * dx;
                    double wy = evaluate(wx);

                    bool valid = !double.IsNaN(wy) && !double.IsInfinity(wy) && Math.Abs(wy) < maxAbsY;
                    if (valid && hasOpenFigure && Math.Abs(wy - prevY) > jumpLimit)
                    {
                        // Asymptote / steep discontinuity (e.g. tan(x)) -> break figure
                        hasOpenFigure = false;
                    }

                    if (!valid || wy < yMin - ySpan * 3.0 || wy > yMax + ySpan * 3.0)
                    {
                        hasOpenFigure = false;
                        prevY = double.NaN;
                        continue;
                    }

                    var pt = new Point(toScreenX(wx), toScreenY(wy));
                    if (!hasOpenFigure)
                    {
                        ctx.BeginFigure(pt, false, false);
                        hasOpenFigure = true;
                    }
                    else
                    {
                        ctx.LineTo(pt, true, true);
                    }

                    prevY = wy;
                }
            }
            geometry.Freeze();

            if (isActive)
            {
                double haloWidth = _isCurveEditMode ? (_isHoveringCurve || _activeDragSession != null ? 13.0 : 10.5) : 7.0;
                byte haloAlpha = (byte)(_isCurveEditMode ? (_isHoveringCurve || _activeDragSession != null ? 105 : 80) : 60);
                var glowPen = new Pen(new SolidColorBrush(Color.FromArgb(haloAlpha, curveColor.R, curveColor.G, curveColor.B)), haloWidth)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                glowPen.Freeze();
                dc.DrawGeometry(null, glowPen, geometry);
            }

            var strokePen = new Pen(new SolidColorBrush(curveColor), isActive ? (_isCurveEditMode ? 3.8 : 3.1) : 2.1)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            strokePen.Freeze();
            dc.DrawGeometry(null, strokePen, geometry);
        }

        private void DrawKeyPoints(
            DrawingContext dc,
            FunctionCurveState curve,
            Color curveColor,
            double width,
            double height,
            Func<double, double> toScreenX,
            Func<double, double> toScreenY,
            Typeface uiTypeface,
            double dpi)
        {
            List<FunctionKeyPoint> points = FunctionFamilyAnalyzer.ComputeKeyPoints(curve, _viewport);
            var dotFill = new SolidColorBrush(curveColor);
            var dotRing = new Pen(new SolidColorBrush(_isDarkBoard ? Color.FromRgb(14, 38, 30) : Colors.White), 2.0);
            dotFill.Freeze();
            dotRing.Freeze();

            var tagBg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(224, 15, 23, 42) : Color.FromArgb(236, 255, 255, 255));
            var tagBorder = new Pen(new SolidColorBrush(Color.FromArgb(145, curveColor.R, curveColor.G, curveColor.B)), 1.0);
            var tagFg = new SolidColorBrush(_isDarkBoard ? Color.FromRgb(241, 245, 249) : Color.FromRgb(30, 41, 59));

            foreach (FunctionKeyPoint kp in points)
            {
                if (kp.Kind == FunctionKeyPointKind.AxisOfSymmetry)
                {
                    double sx = toScreenX(kp.X);
                    if (sx < 0 || sx > width) continue;
                    var dashPen = new Pen(new SolidColorBrush(Color.FromArgb(150, curveColor.R, curveColor.G, curveColor.B)), 1.4)
                    {
                        DashStyle = new DashStyle(new[] { 5.0, 4.0 }, 0)
                    };
                    dashPen.Freeze();
                    dc.DrawLine(dashPen, new Point(sx, 0), new Point(sx, height));
                    var ft = CreateFormattedText(kp.Label, uiTypeface, 11, tagFg, dpi);
                    double pillX = Math.Max(8, Math.Min(width - ft.Width - 18, sx + 6));
                    dc.DrawRoundedRectangle(tagBg, tagBorder, new Rect(pillX, 14, ft.Width + 12, ft.Height + 6), 6, 6);
                    dc.DrawText(ft, new Point(pillX + 6, 17));
                    continue;
                }

                double px = toScreenX(kp.X);
                double py = toScreenY(kp.Y);
                if (px < 8 || px > width - 8 || py < 8 || py > height - 8) continue;

                dc.DrawEllipse(dotFill, dotRing, new Point(px, py), 5.2, 5.2);

                var labelText = CreateFormattedText(kp.Label, uiTypeface, 11, tagFg, dpi);
                double lx = px + 9;
                double ly = py - labelText.Height - 10;
                if (lx + labelText.Width + 14 > width) lx = px - labelText.Width - 20;
                if (ly < 8) ly = py + 10;
                dc.DrawRoundedRectangle(tagBg, tagBorder, new Rect(lx, ly, labelText.Width + 12, labelText.Height + 6), 6, 6);
                dc.DrawText(labelText, new Point(lx + 6, ly + 3));
            }
        }

        private void DrawActiveFormulaBadge(DrawingContext dc, FunctionCurveState active, Color curveColor, double dpi)
        {
            string printed = FunctionFamilyAnalyzer.FormatPrintedFormula(active);
            var typeface = new Typeface(new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            var fg = new SolidColorBrush(_isDarkBoard ? Color.FromRgb(248, 250, 252) : Color.FromRgb(15, 23, 42));
            var ft = CreateFormattedText(printed, typeface, 16, fg, dpi);

            var bg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(215, 15, 23, 42) : Color.FromArgb(235, 255, 255, 255));
            var border = new Pen(new SolidColorBrush(Color.FromArgb(140, curveColor.R, curveColor.G, curveColor.B)), 1.2);
            double rectW = ft.Width + 32;
            double rectH = ft.Height + 14;
            dc.DrawRoundedRectangle(bg, border, new Rect(14, 14, rectW, rectH), 10, 10);
            dc.DrawEllipse(new SolidColorBrush(curveColor), null, new Point(26, 14 + rectH * 0.5), 4.5, 4.5);
            dc.DrawText(ft, new Point(36, 20));
        }

        private void DrawCurveEditHandles(
            DrawingContext dc,
            FunctionCurveState active,
            Color curveColor,
            double width,
            double height,
            Func<double, double> toScreenX,
            Func<double, double> toScreenY,
            Typeface uiTypeface,
            double dpi)
        {
            List<CurveDragHandle> handles = FunctionCurveDragEngine.GetControlHandles(active, _viewport);
            var labelBg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(232, 30, 41, 59) : Color.FromArgb(242, 15, 23, 42));
            var labelFg = Brushes.White;

            foreach (CurveDragHandle h in handles)
            {
                double px = toScreenX(h.X);
                double py = toScreenY(h.Y);
                if (px < 6 || px > width - 6 || py < 6 || py > height - 6) continue;

                bool highlighted = _hoveredHandle == h.Kind || (_activeDragSession != null && _activeDragSession.HandleKind == h.Kind);
                double outerR = highlighted ? 13.5 : 11.0;
                double coreR = highlighted ? 7.5 : 6.5;

                var haloBrush = new SolidColorBrush(Color.FromArgb(highlighted ? (byte)95 : (byte)55, curveColor.R, curveColor.G, curveColor.B));
                dc.DrawEllipse(haloBrush, null, new Point(px, py), outerR, outerR);

                var ringPen = new Pen(new SolidColorBrush(curveColor), highlighted ? 3.2 : 2.6);
                dc.DrawEllipse(Brushes.White, ringPen, new Point(px, py), coreR, coreR);

                if (!string.IsNullOrEmpty(h.Label))
                {
                    var ft = CreateFormattedText("拖动" + h.Label, uiTypeface, 11, labelFg, dpi);
                    double lx = px - ft.Width * 0.5 - 6;
                    double ly = py + coreR + 6;
                    if (lx < 6) lx = 6;
                    if (lx + ft.Width + 12 > width - 6) lx = width - ft.Width - 18;
                    if (ly + ft.Height + 6 > height - 38) ly = py - coreR - ft.Height - 12;
                    dc.DrawRoundedRectangle(labelBg, null, new Rect(lx, ly, ft.Width + 12, ft.Height + 5), 6, 6);
                    dc.DrawText(ft, new Point(lx + 6, ly + 2));
                }
            }
        }

        private void DrawLiveDragTooltip(
            DrawingContext dc,
            FunctionCurveState active,
            Color curveColor,
            double width,
            double height,
            Typeface uiTypeface,
            double dpi)
        {
            string label = FunctionCurveDragEngine.GetActiveDragLabel(active, _activeDragSession.HandleKind);
            if (string.IsNullOrWhiteSpace(label)) return;

            var ft = CreateFormattedText(label, uiTypeface, 12, Brushes.White, dpi);
            double pw = ft.Width + 18;
            double ph = ft.Height + 10;
            double x = _activeDragScreenPoint.X + 16;
            double y = _activeDragScreenPoint.Y - ph - 12;
            if (x + pw > width - 8) x = _activeDragScreenPoint.X - pw - 16;
            if (x < 8) x = 8;
            if (y < 8) y = _activeDragScreenPoint.Y + 18;
            if (y + ph > height - 42) y = height - ph - 42;

            var bg = new SolidColorBrush(Color.FromArgb(238, 15, 23, 42));
            var border = new Pen(new SolidColorBrush(curveColor), 1.5);
            dc.DrawRoundedRectangle(bg, border, new Rect(x, y, pw, ph), 8, 8);
            dc.DrawText(ft, new Point(x + 9, y + 5));
        }

        private void DrawInteractionHint(
            DrawingContext dc,
            double width,
            double height,
            Color curveColor,
            Typeface uiTypeface,
            double dpi)
        {
            if (_isCurveEditMode)
            {
                string msg = "拖线改参模式：拖曲线两侧/圆点改未知数系数，拖顶点/截距平移 · 双击空白切回漫游";
                var fg = new SolidColorBrush(_isDarkBoard ? Color.FromRgb(254, 243, 199) : Color.FromRgb(30, 64, 175));
                var bg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(228, 30, 41, 59) : Color.FromArgb(242, 239, 246, 255));
                var border = new Pen(new SolidColorBrush(Color.FromArgb(190, curveColor.R, curveColor.G, curveColor.B)), 1.3);
                var ft = CreateFormattedText(msg, uiTypeface, 11.5, fg, dpi);
                double pw = ft.Width + 20;
                double ph = ft.Height + 10;
                double x = Math.Max(10, (width - pw) * 0.5);
                double y = 10;
                dc.DrawRoundedRectangle(bg, border, new Rect(x, y, pw, ph), 12, 12);
                dc.DrawText(ft, new Point(x + 10, y + 5));
            }
            else if (_showFormulaBadge)
            {
                string msg = "单击拖拽漫游 · 双击函数图进入拖线改参";
                var fg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(185, 203, 235, 220) : Color.FromRgb(100, 116, 139));
                var bg = new SolidColorBrush(_isDarkBoard ? Color.FromArgb(165, 15, 23, 42) : Color.FromArgb(210, 248, 250, 252));
                var ft = CreateFormattedText(msg, uiTypeface, 11, fg, dpi);
                double pw = ft.Width + 16;
                double ph = ft.Height + 8;
                double x = 12;
                double y = Math.Max(10, height - ph - 10);
                dc.DrawRoundedRectangle(bg, null, new Rect(x, y, pw, ph), 8, 8);
                dc.DrawText(ft, new Point(x + 8, y + 4));
            }
        }

        private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point pos = e.GetPosition(this);
            FunctionCurveState active = GetActiveCurve();

            // Support both standard mouse double-click and touch-friendly double-tap (tolerates up to 28px finger drift within 420ms)
            DateTime nowUtc = DateTime.UtcNow;
            double tapDist = (_lastTapPoint - pos).Length;
            bool isTouchDoubleTap = _lastTapUtc != DateTime.MinValue &&
                                    (nowUtc - _lastTapUtc).TotalMilliseconds <= 420 &&
                                    tapDist <= 28.0;
            bool isDoubleTap = e.ClickCount == 2 || isTouchDoubleTap;
            if (isDoubleTap)
            {
                _lastTapUtc = DateTime.MinValue;
            }
            else
            {
                _lastTapUtc = nowUtc;
                _lastTapPoint = pos;
            }

            if (isDoubleTap)
            {
                if (active != null)
                {
                    if (!_isCurveEditMode)
                    {
                        IsCurveEditMode = true;
                        // Seamless double-click-and-hold: if pointer is on a handle or near the curve, start dragging immediately
                        CurveDragHandleKind immediateHit = HitTestEditTarget(pos, active, curveTolerancePx: 26.0);
                        if (immediateHit != CurveDragHandleKind.None)
                        {
                            BeginCurveDrag(active, immediateHit, pos);
                        }
                    }
                    else
                    {
                        CurveDragHandleKind hit = HitTestEditTarget(pos, active, curveTolerancePx: 24.0);
                        if (hit == CurveDragHandleKind.None)
                        {
                            IsCurveEditMode = false;
                        }
                        else
                        {
                            BeginCurveDrag(active, hit, pos);
                        }
                    }
                }
                e.Handled = true;
                return;
            }

            if (_isCurveEditMode && active != null)
            {
                CurveDragHandleKind hit = HitTestEditTarget(pos, active, curveTolerancePx: 26.0);
                if (hit != CurveDragHandleKind.None)
                {
                    BeginCurveDrag(active, hit, pos);
                    e.Handled = true;
                    return;
                }
                // In curve-edit mode, clicking far from the curve keeps viewport steady (avoid accidental roam slip)
                e.Handled = true;
                return;
            }

            // Default Pan/Roam mode: single-click + drag pans the coordinate plane
            string hitId = HitTestCurve(pos);
            if (!string.IsNullOrEmpty(hitId) && hitId != _activeCurveId)
            {
                _activeCurveId = hitId;
                InvalidateVisual();
                ActiveCurveSelected?.Invoke(hitId);
            }

            if (!CaptureMouse()) return;
            _isPanning = true;
            _panStartPoint = pos;
            _panStartXMin = _viewport.XMin;
            _panStartXMax = _viewport.XMax;
            _panStartYMin = _viewport.YMin;
            _panStartYMax = _viewport.YMax;
            e.Handled = true;
        }

        private void BeginCurveDrag(FunctionCurveState active, CurveDragHandleKind handleKind, Point screenPos)
        {
            if (!CaptureMouse()) return;
            (double wx, double wy) = ScreenToWorld(screenPos);
            _activeDragSession = FunctionCurveDragEngine.BeginDrag(active, handleKind, wx, wy, _viewport);
            _activeDragScreenPoint = screenPos;
            _hoveredHandle = _activeDragSession.HandleKind == CurveDragHandleKind.CurveBody
                ? CurveDragHandleKind.None
                : _activeDragSession.HandleKind;
            _isHoveringCurve = _activeDragSession.HandleKind == CurveDragHandleKind.CurveBody;
            Cursor = Cursors.SizeAll;
            InvalidateVisual();
        }

        private void OnMouseMove(object sender, MouseEventArgs e)
        {
            if (ActualWidth <= 4 || ActualHeight <= 4) return;
            Point cur = e.GetPosition(this);

            if ((_activeDragSession != null || _isPanning) && e.LeftButton != MouseButtonState.Pressed)
            {
                bool hadDrag = _activeDragSession != null;
                _activeDragSession = null;
                _isPanning = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                if (hadDrag) InvalidateVisual();
                return;
            }

            if (_activeDragSession != null)
            {
                _activeDragScreenPoint = cur;
                FunctionCurveState active = GetActiveCurve();
                if (active != null)
                {
                    (double wx, double wy) = ScreenToWorld(cur);
                    if (FunctionCurveDragEngine.ApplyDrag(active, _activeDragSession, wx, wy))
                    {
                        InvalidateVisual();
                        CurveDragged?.Invoke(active);
                    }
                    else
                    {
                        InvalidateVisual();
                    }
                }
                return;
            }

            if (_isPanning)
            {
                double spanX = Math.Max(0.02, Math.Min(1800000.0, _panStartXMax - _panStartXMin));
                double spanY = Math.Max(0.02, Math.Min(1800000.0, _panStartYMax - _panStartYMin));
                double dxWorld = (cur.X - _panStartPoint.X) / ActualWidth * spanX;
                double dyWorld = (cur.Y - _panStartPoint.Y) / ActualHeight * spanY;

                double nextXMin = Math.Max(-900000.0, Math.Min(900000.0 - spanX, _panStartXMin - dxWorld));
                double nextYMin = Math.Max(-900000.0, Math.Min(900000.0 - spanY, _panStartYMin + dyWorld));
                _viewport.XMin = nextXMin;
                _viewport.XMax = nextXMin + spanX;
                _viewport.YMin = nextYMin;
                _viewport.YMax = nextYMin + spanY;
                InvalidateVisual();
                ViewportChanged?.Invoke();
                return;
            }

            if (_isCurveEditMode)
            {
                FunctionCurveState active = GetActiveCurve();
                CurveDragHandleKind hit = active != null ? HitTestEditTarget(cur, active, curveTolerancePx: 22.0) : CurveDragHandleKind.None;
                CurveDragHandleKind nextHandle = (hit != CurveDragHandleKind.None && hit != CurveDragHandleKind.CurveBody) ? hit : CurveDragHandleKind.None;
                bool nextHoverCurve = hit == CurveDragHandleKind.CurveBody;
                Cursor = hit != CurveDragHandleKind.None ? Cursors.SizeAll : Cursors.Arrow;
                if (nextHandle != _hoveredHandle || nextHoverCurve != _isHoveringCurve)
                {
                    _hoveredHandle = nextHandle;
                    _isHoveringCurve = nextHoverCurve;
                    InvalidateVisual();
                }
            }
        }

        private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (_activeDragSession != null)
            {
                _activeDragSession = null;
                _isPanning = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                InvalidateVisual();
                e.Handled = true;
                return;
            }

            if (_isPanning)
            {
                _isPanning = false;
                if (IsMouseCaptured) ReleaseMouseCapture();
                e.Handled = true;
                return;
            }

            if (IsMouseCaptured) ReleaseMouseCapture();
        }

        private void OnLostMouseCapture(object sender, MouseEventArgs e)
        {
            if (_activeDragSession != null)
            {
                _activeDragSession = null;
                InvalidateVisual();
            }
            _isPanning = false;
        }

        private (double WorldX, double WorldY) ScreenToWorld(Point p)
        {
            double wx = _viewport.XMin + (p.X / Math.Max(1.0, ActualWidth)) * (_viewport.XMax - _viewport.XMin);
            double wy = _viewport.YMax - (p.Y / Math.Max(1.0, ActualHeight)) * (_viewport.YMax - _viewport.YMin);
            return (wx, wy);
        }

        private CurveDragHandleKind HitTestEditTarget(Point screenPt, FunctionCurveState active, double curveTolerancePx)
        {
            if (active == null || ActualWidth <= 4 || ActualHeight <= 4)
                return CurveDragHandleKind.None;

            double spanX = Math.Max(1e-6, _viewport.XMax - _viewport.XMin);
            double spanY = Math.Max(1e-6, _viewport.YMax - _viewport.YMin);
            double ToScreenX(double wx) => (wx - _viewport.XMin) / spanX * ActualWidth;
            double ToScreenY(double wy) => ActualHeight - (wy - _viewport.YMin) / spanY * ActualHeight;

            // 1. Prioritize explicit control handles (22px hit radius for effortless touch/mouse grab)
            List<CurveDragHandle> handles = FunctionCurveDragEngine.GetControlHandles(active, _viewport);
            double bestHandleDist = 22.0;
            CurveDragHandleKind bestHandle = CurveDragHandleKind.None;
            foreach (CurveDragHandle h in handles)
            {
                double dx = ToScreenX(h.X) - screenPt.X;
                double dy = ToScreenY(h.Y) - screenPt.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist <= bestHandleDist)
                {
                    bestHandleDist = dist;
                    bestHandle = h.Kind;
                }
            }
            if (bestHandle != CurveDragHandleKind.None)
                return bestHandle;

            // 2. Sample curve around screenPt.X ± curveTolerancePx so even very steep curves are easy to grab
            double minDist = double.MaxValue;
            int stepPx = 2;
            int minSx = Math.Max(0, (int)Math.Floor(screenPt.X - curveTolerancePx));
            int maxSx = Math.Min((int)Math.Ceiling(ActualWidth), (int)Math.Ceiling(screenPt.X + curveTolerancePx));
            for (int sx = minSx; sx <= maxSx; sx += stepPx)
            {
                double wx = _viewport.XMin + (sx / ActualWidth) * spanX;
                double wy = FunctionFamilyAnalyzer.EvaluateCurve(active, wx);
                if (double.IsNaN(wy) || double.IsInfinity(wy)) continue;
                double sy = ToScreenY(wy);
                double dx = sx - screenPt.X;
                double dy = sy - screenPt.Y;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist < minDist) minDist = dist;
            }

            return minDist <= curveTolerancePx ? CurveDragHandleKind.CurveBody : CurveDragHandleKind.None;
        }

        private void OnMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (ActualWidth <= 4 || ActualHeight <= 4) return;
            Point pos = e.GetPosition(this);
            double wx = _viewport.XMin + (pos.X / ActualWidth) * (_viewport.XMax - _viewport.XMin);
            double wy = _viewport.YMax - (pos.Y / ActualHeight) * (_viewport.YMax - _viewport.YMin);
            double factor = e.Delta > 0 ? 0.85 : 1.18;
            ZoomAround(wx, wy, factor);
            e.Handled = true;
        }

        private string HitTestCurve(Point p)
        {
            if (ActualWidth <= 4 || ActualHeight <= 4 || _curves.Count <= 1) return null;
            double wx = _viewport.XMin + (p.X / ActualWidth) * (_viewport.XMax - _viewport.XMin);
            double bestDist = 14.0;
            string bestId = null;
            foreach (FunctionCurveState c in _curves.Where(c => c.IsVisible))
            {
                double wy = FunctionFamilyAnalyzer.EvaluateCurve(c, wx);
                if (double.IsNaN(wy) || double.IsInfinity(wy)) continue;
                double sy = ActualHeight - (wy - _viewport.YMin) / (_viewport.YMax - _viewport.YMin) * ActualHeight;
                double d = Math.Abs(sy - p.Y);
                if (d < bestDist)
                {
                    bestDist = d;
                    bestId = c.Id;
                }
            }
            return bestId;
        }

        private static double ChooseNiceStep(double span, int targetTicks)
        {
            double raw = span / Math.Max(2, targetTicks);
            double exp = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(1e-9, raw))));
            double frac = raw / exp;
            if (frac <= 1.2) return 1 * exp;
            if (frac <= 2.5) return 2 * exp;
            if (frac <= 5.5) return 5 * exp;
            return 10 * exp;
        }

        private static double ChoosePiStep(double span)
        {
            if (span <= Math.PI * 2.5) return Math.PI / 4.0;
            if (span <= Math.PI * 6.5) return Math.PI / 2.0;
            if (span <= Math.PI * 14.0) return Math.PI;
            double piSpan = span / Math.PI;
            double nicePiMultiple = ChooseNiceStep(piSpan, 6);
            return Math.Max(2.0, Math.Round(nicePiMultiple)) * Math.PI;
        }

        private static string FormatPiTick(double x)
        {
            double ratio = x / Math.PI;
            double quarters = Math.Round(ratio * 4.0);
            if (Math.Abs(ratio * 4.0 - quarters) < 0.08)
            {
                int q = (int)quarters;
                if (q == 0) return "0";
                string sign = q < 0 ? "−" : "";
                int aq = Math.Abs(q);
                if (aq % 4 == 0)
                {
                    int n = aq / 4;
                    return sign + (n == 1 ? "π" : n + "π");
                }
                if (aq % 2 == 0)
                {
                    int n = aq / 2;
                    return sign + (n == 1 ? "π/2" : n + "π/2");
                }
                return sign + (aq == 1 ? "π/4" : aq + "π/4");
            }
            return FormatTick(x);
        }

        private static string FormatTick(double v)
        {
            if (Math.Abs(v) < 1e-9) return "0";
            string s = Math.Abs(v) >= 100 || Math.Abs(v - Math.Round(v)) < 1e-6
                ? Math.Round(v).ToString("0", CultureInfo.InvariantCulture)
                : v.ToString("0.##", CultureInfo.InvariantCulture);
            return s.Replace("-", "−");
        }

        private static Color ParseColor(string hex, bool isDarkBoard)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(hex))
                {
                    object obj = ColorConverter.ConvertFromString(hex);
                    if (obj is Color c)
                    {
                        if (!isDarkBoard) return c;
                        // Lift darker curves into vivid high-contrast chalk tones on dark green chalkboard
                        double luminance = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
                        if (luminance < 145)
                        {
                            byte r = (byte)Math.Min(255, (int)Math.Round(c.R + (255 - c.R) * 0.42));
                            byte g = (byte)Math.Min(255, (int)Math.Round(c.G + (255 - c.G) * 0.48));
                            byte b = (byte)Math.Min(255, (int)Math.Round(c.B + (255 - c.B) * 0.35));
                            return Color.FromRgb(r, g, b);
                        }
                        return c;
                    }
                }
            }
            catch
            {
            }
            return isDarkBoard ? Color.FromRgb(56, 189, 248) : Color.FromRgb(37, 99, 235);
        }

        private static void DrawArrowHead(DrawingContext dc, Brush brush, Point tip, double dx, double dy)
        {
            var g = new StreamGeometry();
            using (StreamGeometryContext ctx = g.Open())
            {
                double backX = tip.X - dx * 9;
                double backY = tip.Y - dy * 9;
                double perpX = -dy * 4.2;
                double perpY = dx * 4.2;
                ctx.BeginFigure(tip, true, true);
                ctx.LineTo(new Point(backX + perpX, backY + perpY), false, false);
                ctx.LineTo(new Point(backX - perpX, backY - perpY), false, false);
            }
            g.Freeze();
            dc.DrawGeometry(brush, null, g);
        }

        private static FormattedText CreateFormattedText(string text, Typeface typeface, double size, Brush brush, double dpi)
        {
            return new FormattedText(
                text ?? string.Empty,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                typeface,
                size,
                brush,
                dpi);
        }

        private static void DrawLabel(DrawingContext dc, string text, Typeface typeface, double size, Brush brush, Point location, double dpi)
        {
            dc.DrawText(CreateFormattedText(text, typeface, size, brush, dpi), location);
        }
    }
}
