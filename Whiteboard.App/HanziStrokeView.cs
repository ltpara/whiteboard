using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Whiteboard.App
{
    internal sealed class HanziStrokeView : FrameworkElement
    {
        private HanziCharacterData _data;
        private Geometry[] _strokeGeometries;
        private int _completedStrokeCount;

        public HanziCharacterData CharacterData
        {
            get => _data;
            set
            {
                _data = value;
                _completedStrokeCount = 0;
                _strokeGeometries = value?.Strokes?.Select(ParseStroke).ToArray();
                InvalidateVisual();
            }
        }

        public int CompletedStrokeCount
        {
            get => _completedStrokeCount;
            set
            {
                int strokeCount = _data?.Strokes?.Count ?? 0;
                _completedStrokeCount = Math.Max(0, Math.Min(strokeCount, value));
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            drawingContext.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
            DrawWritingGrid(drawingContext);
            if (_strokeGeometries == null || _strokeGeometries.Length == 0) return;

            double size = Math.Max(1, Math.Min(ActualWidth, ActualHeight) - 32);
            double scale = size / 1024;
            double offsetX = (ActualWidth - size) / 2;
            double offsetY = (ActualHeight - size) / 2;
            var transform = new Matrix(scale, 0, 0, -scale, offsetX, offsetY + 900 * scale);

            drawingContext.PushTransform(new MatrixTransform(transform));
            for (int index = 0; index < _strokeGeometries.Length; index++)
            {
                Geometry geometry = _strokeGeometries[index];
                if (geometry == null) continue;
                Brush fill = index < _completedStrokeCount ? StrokeBrush("#FF26364B") :
                    index == _completedStrokeCount ? StrokeBrush("#FFE34D5D") : StrokeBrush("#FFDDE2E8");
                drawingContext.DrawGeometry(fill, null, geometry);
            }
            drawingContext.Pop();

            DrawStrokeNumbers(drawingContext, transform);
        }

        private void DrawWritingGrid(DrawingContext drawingContext)
        {
            double size = Math.Max(1, Math.Min(ActualWidth, ActualHeight) - 32);
            double left = (ActualWidth - size) / 2;
            double top = (ActualHeight - size) / 2;
            var framePen = new Pen(StrokeBrush("#FFB9C1CC"), 1);
            var guidePen = new Pen(StrokeBrush("#557E8CA0"), 1) { DashStyle = DashStyles.Dash };
            var bounds = new Rect(left, top, size, size);
            drawingContext.DrawRectangle(null, framePen, bounds);
            drawingContext.DrawLine(guidePen, new Point(left + size / 2, top), new Point(left + size / 2, top + size));
            drawingContext.DrawLine(guidePen, new Point(left, top + size / 2), new Point(left + size, top + size / 2));
            drawingContext.DrawLine(guidePen, new Point(left, top), new Point(left + size, top + size));
            drawingContext.DrawLine(guidePen, new Point(left, top + size), new Point(left + size, top));
        }

        private void DrawStrokeNumbers(DrawingContext drawingContext, Matrix transform)
        {
            if (_data.Medians == null) return;
            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            for (int index = 0; index < _data.Medians.Count; index++)
            {
                double[] firstPoint = _data.Medians[index]?.FirstOrDefault();
                if (firstPoint == null || firstPoint.Length < 2) continue;
                Point point = transform.Transform(new Point(firstPoint[0], firstPoint[1]));
                const double radius = 10;
                drawingContext.DrawEllipse(Brushes.White, new Pen(StrokeBrush("#BBFFFFFF"), 1), point, radius, radius);
                var label = new FormattedText((index + 1).ToString(CultureInfo.InvariantCulture),
                    CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Microsoft YaHei UI"), 11, StrokeBrush("#FF35445A"), pixelsPerDip)
                {
                    TextAlignment = TextAlignment.Center
                };
                drawingContext.DrawText(label, new Point(point.X, point.Y - label.Height / 2));
            }
        }

        private static Brush StrokeBrush(string value) =>
            (Brush)new BrushConverter().ConvertFromString(value);

        private static Geometry ParseStroke(string path)
        {
            try { return Geometry.Parse(path); }
            catch (FormatException) { return null; }
        }
    }
}
