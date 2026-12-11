using System;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class BoardLineGeometryBuilder
    {
        private const double ArrowHeadLength = 12;

        public static Point GetStart(BoardElement element, double width, double height)
        {
            return new Point(width * element.LineStartX, height * element.LineStartY);
        }

        public static Point GetEnd(BoardElement element, double width, double height)
        {
            return new Point(width * element.LineEndX, height * element.LineEndY);
        }

        public static PointCollection GetArrowHead(Point start, Point end, double scale)
        {
            return GetArrowHead(start, end, scale, BoardLineHeadStyle.Triangle);
        }

        public static PointCollection GetArrowHead(Point start, Point end, double scale, BoardLineHeadStyle style)
        {
            if (style == BoardLineHeadStyle.None) return new PointCollection();
            Vector direction = end - start;
            double length = direction.Length;
            if (length < 0.001) return new PointCollection();

            direction.Normalize();
            double headLength = Math.Min(ArrowHeadLength * scale, length * 0.35);
            double halfWidth = headLength * 0.48;
            Point basePoint = end - direction * headLength;
            Vector perpendicular = new Vector(-direction.Y, direction.X) * halfWidth;
            Point left = basePoint + perpendicular;
            Point right = basePoint - perpendicular;
            if (style == BoardLineHeadStyle.Open)
                return new PointCollection { left, end, right };
            if (style == BoardLineHeadStyle.Diamond)
                return new PointCollection
                {
                    end,
                    left,
                    basePoint - direction * (headLength * 0.4),
                    right
                };
            if (style == BoardLineHeadStyle.Stealth)
                return new PointCollection
                {
                    end,
                    left,
                    basePoint + direction * (headLength * 0.4),
                    right
                };
            return new PointCollection
            {
                end,
                left,
                right
            };
        }

        public static Geometry CreateArrowHeadGeometry(BoardElement element, Rect bounds)
        {
            Point start = GetStart(element, bounds.Width, bounds.Height);
            Point end = GetEnd(element, bounds.Width, bounds.Height);
            return Offset(CreateArrowHeadGeometry(start, end, 1, element.LineEndHead), bounds.X, bounds.Y);
        }

        public static Geometry CreateArrowHeadGeometry(BoardElement element, Rect bounds, bool atStart)
        {
            Point start = GetStart(element, bounds.Width, bounds.Height);
            Point end = GetEnd(element, bounds.Width, bounds.Height);
            Geometry geometry = atStart
                ? CreateArrowHeadGeometry(end, start, 1, element.LineStartHead)
                : CreateArrowHeadGeometry(start, end, 1, element.LineEndHead);
            return Offset(geometry, bounds.X, bounds.Y);
        }

        public static DashStyle GetDashStyle(BoardLineDashStyle style)
        {
            DoubleCollection dashes = GetDashArray(style);
            return dashes == null ? DashStyles.Solid : new DashStyle(dashes, 0);
        }

        public static DoubleCollection GetDashArray(BoardLineDashStyle style)
        {
            switch (style)
            {
                case BoardLineDashStyle.Dashed: return new DoubleCollection { 4, 2 };
                case BoardLineDashStyle.Dotted: return new DoubleCollection { 1, 2 };
                case BoardLineDashStyle.DashDot: return new DoubleCollection { 4, 2, 1, 2 };
                case BoardLineDashStyle.DashDotDot: return new DoubleCollection { 4, 2, 1, 2, 1, 2 };
                case BoardLineDashStyle.LongDash: return new DoubleCollection { 8, 2 };
                case BoardLineDashStyle.LongDashDot: return new DoubleCollection { 8, 2, 1, 2 };
                case BoardLineDashStyle.LongDashDotDot: return new DoubleCollection { 8, 2, 1, 2, 1, 2 };
                default: return null;
            }
        }

        public static Geometry CreateArrowHeadGeometry(Point start, Point end, double scale,
            BoardLineHeadStyle style)
        {
            if (style == BoardLineHeadStyle.Oval)
            {
                Vector direction = end - start;
                double length = direction.Length;
                if (length < 0.001) return Geometry.Empty;
                direction.Normalize();
                double headLength = Math.Min(ArrowHeadLength * scale, length * 0.35);
                double halfWidth = headLength * 0.48;
                Point center = end - direction * (headLength * 0.5);
                var oval = new EllipseGeometry(new Rect(center.X - headLength / 2,
                    center.Y - halfWidth, headLength, halfWidth * 2));
                double angle = Math.Atan2(direction.Y, direction.X) * 180 / Math.PI;
                oval.Transform = new RotateTransform(angle, center.X, center.Y);
                oval.Freeze();
                return oval;
            }

            PointCollection points = GetArrowHead(start, end, scale, style);
            if (points.Count < 3) return Geometry.Empty;

            var geometry = new StreamGeometry();
            using (StreamGeometryContext context = geometry.Open())
            {
                bool isFilled = style != BoardLineHeadStyle.Open && style != BoardLineHeadStyle.None;
                context.BeginFigure(points[0], isFilled, isFilled);
                for (int index = 1; index < points.Count; index++)
                    context.LineTo(points[index], true, true);
            }
            geometry.Freeze();
            return geometry;
        }

        private static Geometry Offset(Geometry geometry, double x, double y)
        {
            if (geometry == Geometry.Empty || (Math.Abs(x) < 0.001 && Math.Abs(y) < 0.001)) return geometry;
            var group = new GeometryGroup { Transform = new TranslateTransform(x, y) };
            group.Children.Add(geometry);
            group.Freeze();
            return group;
        }
    }
}
