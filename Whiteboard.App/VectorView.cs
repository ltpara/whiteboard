using System;
using System.Linq;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class VectorView : FrameworkElement
    {
        private readonly BoardElement _item;
        private readonly double _scale;
        private string _animatedFillColor;
        private string _animatedTextColor;
        public VectorView(BoardElement item, double scale = 1)
        {
            _item = item;
            _scale = scale;
            Width = item.Width * scale;
            Height = item.Height * scale;
        }

        protected override void OnRender(DrawingContext dc) => Draw(dc, _item, new Rect(RenderSize), _scale,
            _animatedFillColor, _animatedTextColor);

        internal void SetAnimatedColors(string fillColor, string textColor)
        {
            _animatedFillColor = fillColor;
            _animatedTextColor = textColor;
            InvalidateVisual();
        }

        internal static void Draw(DrawingContext dc, BoardElement item, Rect bounds, double scale = 1,
            string animatedFillColor = null, string animatedTextColor = null)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            var appearance = item.Appearance;
            bool open = item.Vector?.IsOpen == true;
            var primary = ColorOf(animatedFillColor ?? item.FillColor, Colors.LightBlue);
            Brush brush = animatedFillColor == null ? ShapeFillBrush(appearance, primary) : new SolidColorBrush(primary);
            double stroke = scale * (open ? item.StrokeThickness : appearance?.Thickness ?? (item.Vector == null ? 1 : 1.5));
            Brush outline = open ? brush : new SolidColorBrush(ColorOf(appearance?.Outline, Colors.SlateGray));
            var pen = stroke <= 0 ? null : new Pen(outline, stroke) { LineJoin = PenLineJoin.Round,
                StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (open) dc.DrawRectangle(Brushes.Transparent, null, bounds);
            Geometry geometry;
            if (item.Type == BoardElementType.Ellipse) geometry = new EllipseGeometry(bounds);
            else if (item.Type == BoardElementType.Rectangle) geometry = new RectangleGeometry(bounds, 2 * scale, 2 * scale);
            else geometry = Build(item.Vector, bounds);
            dc.DrawGeometry(open ? null : brush, pen, geometry);
            if (open || string.IsNullOrEmpty(item.Content)) return;
            double inset = 4 * scale + stroke / 2;
            double width = bounds.Width - 2 * inset;
            double height = bounds.Height * (item.Vector?.Kind == VectorKind.Balloon ? .8 : 1) - 2 * inset;
            if (width < 1 || height < 1) return;
            var label = new FormattedText(item.Content, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei"), Math.Max(.1, Math.Min(1000, item.FontSize > 0 ? item.FontSize : 22) * scale),
                new SolidColorBrush(ColorOf(animatedTextColor ?? item.TextColor, Colors.Black)), 1)
            {
                TextAlignment = TextAlignment.Center, MaxTextWidth = width, MaxTextHeight = height,
                Trimming = TextTrimming.CharacterEllipsis
            };
            dc.PushClip(geometry);
            dc.DrawText(label, new Point(bounds.X + inset, bounds.Y + inset + (height - label.Height) / 2));
            dc.Pop();
        }

        private static Brush ShapeFillBrush(ShapeAppearance appearance, Color primary)
        {
            if (appearance?.GradientStops?.Count >= 2)
            {
                var stops = new GradientStopCollection(appearance.GradientStops.Select(stop =>
                    new GradientStop(ColorOf(stop.Color, Colors.Transparent), stop.Offset)));
                if (appearance.GradientKind == ShapeGradientKind.Radial)
                    return new RadialGradientBrush(stops)
                    {
                        Center = new Point(appearance.RadialCenterX ?? .5, appearance.RadialCenterY ?? .5),
                        GradientOrigin = new Point(appearance.RadialOriginX ?? appearance.RadialCenterX ?? .5,
                            appearance.RadialOriginY ?? appearance.RadialCenterY ?? .5),
                        RadiusX = appearance.RadialRadiusX ?? .5,
                        RadiusY = appearance.RadialRadiusY ?? .5
                    };
                return new LinearGradientBrush(stops, appearance.GradientAngle ?? (appearance.Horizontal ? 0 : 90));
            }

            if (appearance?.GradientEnd != null)
                return new LinearGradientBrush(primary, ColorOf(appearance.GradientEnd, Colors.White),
                    appearance.Horizontal ? 0 : 90);
            return new SolidColorBrush(primary);
        }

        private static Color ColorOf(string value, Color fallback)
        {
            if (string.IsNullOrEmpty(value)) return fallback;
            try { return (Color)ColorConverter.ConvertFromString(value); }
            catch (FormatException) { return fallback; }
            catch (NotSupportedException) { return fallback; }
        }

        internal static Geometry Build(VectorShape shape, Rect rect)
        {
            double w = rect.Width, h = rect.Height;
            Point P(double x, double y) => new Point(rect.X + w * x, rect.Y + h * y);
            if (shape.Kind == VectorKind.RoundedRectangle || shape.Kind == VectorKind.Terminal)
            {
                double radius = Math.Min(w, h) * (shape.Kind == VectorKind.Terminal ? .5 : .15);
                return new RectangleGeometry(rect, radius, radius);
            }
            var path = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var g = path.Open())
            {
                void Start(double x, double y, bool close = true) => g.BeginFigure(P(x, y), close, close);
                void Line(double x, double y) => g.LineTo(P(x, y), true, false);
                void Bezier(double x1, double y1, double x2, double y2, double x, double y) =>
                    g.BezierTo(P(x1, y1), P(x2, y2), P(x, y), true, true);
                switch (shape.Kind)
                {
                    case VectorKind.Triangle: Start(.5, 0); Line(1, 1); Line(0, 1); break;
                    case VectorKind.Trapezoid: Start(.2, 0); Line(.8, 0); Line(1, 1); Line(0, 1); break;
                    case VectorKind.Decision:
                    case VectorKind.Diamond: Start(.5, 0); Line(1, .5); Line(.5, 1); Line(0, .5); break;
                    case VectorKind.Parallelogram: Start(.24, 0); Line(1, 0); Line(.76, 1); Line(0, 1); break;
                    case VectorKind.Process: Start(0, 0); Line(1, 0); Line(1, 1); Line(0, 1); break;
                    case VectorKind.RegularPolygon:
                    case VectorKind.Star:
                        bool star = shape.Kind == VectorKind.Star;
                        int sides = star ? 10 : shape.Sides;
                        for (int i = 0; i < sides; i++)
                        {
                            double angle = i * 2 * Math.PI / sides - Math.PI / 2;
                            double r = star && i % 2 == 1 ? .215 : .5;
                            var vertex = P(.5 + r * Math.Cos(angle), .5 + r * Math.Sin(angle));
                            if (i == 0) g.BeginFigure(vertex, true, true);
                            else g.LineTo(vertex, true, false);
                        }
                        break;
                    case VectorKind.Polygon:
                    case VectorKind.Polyline:
                    case VectorKind.FreeCurve:
                        var points = shape.Points.Select(p => P(p.X, p.Y)).ToArray();
                        g.BeginFigure(points[0], !shape.IsOpen, !shape.IsOpen);
                        for (int i = 1; i < points.Length; i++)
                        {
                            if (shape.Kind == VectorKind.FreeCurve && i + 1 < points.Length)
                                g.QuadraticBezierTo(points[i], points[i] + (points[i + 1] - points[i]) / 2, true, true);
                            else g.LineTo(points[i], true, true);
                        }
                        break;
                    case VectorKind.Curve: Start(0, .8, false); Bezier(.35, -1.3, .65, 2.3, 1, .2); break;
                    case VectorKind.Arc: Start(0, 1, false); Bezier(0, -.333, 1, -.333, 1, 1); break;
                    case VectorKind.DoubleArrow:
                        Start(0, .5, false); Line(1, .5);
                        Start(.15, .15, false); Line(0, .5); Line(.15, .85);
                        Start(.85, .15, false); Line(1, .5); Line(.85, .85); break;
                    case VectorKind.BlockArrow:
                        Start(0, .25); Line(.6, .25); Line(.6, 0); Line(1, .5); Line(.6, 1); Line(.6, .75); Line(0, .75); break;
                    case VectorKind.CurvedArrow:
                        Start(0, 1); Bezier(0, .45, .19, .18, .66, .18); Line(.66, 0); Line(1, .34); Line(.66, .68);
                        Line(.66, .49); Bezier(.33, .49, .18, .59, 0, 1); break;
                    case VectorKind.Balloon:
                        Start(.13, 0); Line(.87, 0); Bezier(1, 0, 1, .1, 1, .2); Line(1, .6); Bezier(1, .8, .94, .8, .87, .8);
                        Line(.46, .8); Line(.2, 1); Line(.25, .8); Line(.13, .8); Bezier(0, .8, 0, .7, 0, .6);
                        Line(0, .2); Bezier(0, .1, 0, 0, .13, 0); break;
                    case VectorKind.Document:
                        Start(0, 0); Line(1, 0); Line(1, .85); Bezier(.65, .4, .35, 1.3, 0, .85); break;
                    case VectorKind.Connector: Start(0, 0, false); Line(.5, 0); Line(.5, 1); Line(1, 1); break;
                    case VectorKind.Heart:
                        Start(.5, 1); Bezier(.35, .83, 0, .56, 0, .27); Bezier(0, -.06, .34, -.09, .5, .17);
                        Bezier(.66, -.09, 1, -.06, 1, .27); Bezier(1, .56, .65, .83, .5, 1); break;
                    case VectorKind.Sector: Start(0, 1); Line(0, 0); Bezier(.5523, 0, 1, .4477, 1, 1); break;
                    case VectorKind.Semicircle:
                        Start(0, 1); Bezier(0, .4477, .2239, 0, .5, 0); Bezier(.7761, 0, 1, .4477, 1, 1); break;
                    case VectorKind.Angle:
                        Start(.62, 0, false); Line(0, 1); Line(1, 1); Start(.18, .71, false); Bezier(.27, .78, .32, .88, .32, 1); break;
                    case VectorKind.RightAngle:
                        Start(0, 0, false); Line(0, 1); Line(1, 1); Start(0, .76, false); Line(.24, .76); Line(.24, 1); break;
                    default: throw new ArgumentOutOfRangeException(nameof(shape.Kind));
                }
            }
            path.Freeze();
            return path;
        }
    }
}
