using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Whiteboard.App
{
    internal sealed class BoardChartView : FrameworkElement
    {
        private static readonly string[] SeriesColors =
        {
            "#FF3977D5", "#FFEF8B2C", "#FF2F9B73", "#FFE05B5B",
            "#FF8A63C7", "#FF24A5B5", "#FFCA5C93", "#FF788796"
        };

        private static readonly string[] PieColors =
        {
            "#FF3977D5", "#FFEF8B2C", "#FF2F9B73", "#FFE05B5B", "#FF8A63C7",
            "#FF24A5B5", "#FFCA5C93", "#FF788796", "#FF9BBD43", "#FFB9784B",
            "#FF5277A8", "#FFB956A3", "#FF4EAA9C", "#FFCE6957", "#FF8176B5",
            "#FFA0A8B1", "#FFDCB342", "#FF5790B4", "#FFA56E6E", "#FF6F9C5F"
        };

        public BoardChartView(Whiteboard.Core.Models.BoardChart chart)
        {
            Chart = chart;
            SnapsToDevicePixels = true;
        }

        public Whiteboard.Core.Models.BoardChart Chart { get; }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            Draw(drawingContext, Chart, new Rect(0, 0, ActualWidth, ActualHeight));
        }

        internal static void Draw(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart, Rect bounds)
        {
            if (drawing == null || chart == null || bounds.Width <= 0 || bounds.Height <= 0) return;
            double scale = Math.Max(.62, Math.Min(1.35, Math.Min(bounds.Width / 420, bounds.Height / 280)));
            double inset = 5 * scale;
            var frame = new Rect(bounds.X + inset, bounds.Y + inset,
                Math.Max(1, bounds.Width - inset * 2), Math.Max(1, bounds.Height - inset * 2));
            drawing.DrawRoundedRectangle(Brushes.White, new Pen(Brush("#FFD9E0E8"), Math.Max(.7, scale)), frame, 5 * scale, 5 * scale);
            DrawCenteredText(drawing, chart.Title, new Rect(frame.X + 12 * scale, frame.Y + 6 * scale,
                frame.Width - 24 * scale, 23 * scale), 14 * scale, Brush("#FF26364A"), 24);

            if (chart.Type == Whiteboard.Core.Models.BoardChartType.Pie)
                DrawPie(drawing, chart, frame, scale);
            else
                DrawAxesChart(drawing, chart, frame, scale);
        }

        private static void DrawAxesChart(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart, Rect frame, double scale)
        {
            double legendY = frame.Y + 34 * scale;
            DrawSeriesLegend(drawing, chart, frame, legendY, scale);
            double left = frame.X + 49 * scale;
            double top = frame.Y + 54 * scale;
            double width = Math.Max(20, frame.Width - 62 * scale);
            double height = Math.Max(20, frame.Height - 88 * scale);
            var plot = new Rect(left, top, width, height);

            double minimum = Math.Min(0, chart.Series.SelectMany(item => item.Values).Min());
            double maximum = Math.Max(0, chart.Series.SelectMany(item => item.Values).Max());
            if (Math.Abs(maximum - minimum) < 1e-12) maximum = minimum + 1;
            double padding = (maximum - minimum) * .08;
            minimum = minimum < 0 ? minimum - padding : 0;
            maximum = maximum > 0 ? maximum + padding : 0;
            if (Math.Abs(maximum - minimum) < 1e-12) maximum = minimum + 1;

            for (int tick = 0; tick <= 4; tick++)
            {
                double value = minimum + (maximum - minimum) * tick / 4;
                double y = plot.Bottom - (value - minimum) / (maximum - minimum) * plot.Height;
                drawing.DrawLine(new Pen(Brush("#FFE8ECF1"), Math.Max(.5, .7 * scale)),
                    new Point(plot.Left, y), new Point(plot.Right, y));
                DrawRightText(drawing, value.ToString("0.##", CultureInfo.CurrentCulture),
                    new Rect(frame.X + 2 * scale, y - 7 * scale, 42 * scale, 14 * scale), 9 * scale, Brush("#FF697586"));
            }

            drawing.DrawLine(new Pen(Brush("#FF778394"), Math.Max(.7, scale)),
                new Point(plot.Left, plot.Top), new Point(plot.Left, plot.Bottom));
            drawing.DrawLine(new Pen(Brush("#FF778394"), Math.Max(.7, scale)),
                new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

            double zeroY = plot.Bottom - (0 - minimum) / (maximum - minimum) * plot.Height;
            drawing.DrawLine(new Pen(Brush("#FF8B96A4"), Math.Max(.7, scale)),
                new Point(plot.Left, zeroY), new Point(plot.Right, zeroY));

            if (chart.Type == Whiteboard.Core.Models.BoardChartType.Column)
                DrawColumns(drawing, chart, plot, minimum, maximum, zeroY, scale);
            else
                DrawLines(drawing, chart, plot, minimum, maximum, scale);

            int labelStep = Math.Max(1, (int)Math.Ceiling(chart.Categories.Count / Math.Max(1, plot.Width / (48 * scale))));
            for (int index = 0; index < chart.Categories.Count; index += labelStep)
            {
                double x = plot.Left + (index + .5) * plot.Width / chart.Categories.Count;
                DrawCenteredText(drawing, Shorten(chart.Categories[index], 8),
                    new Rect(x - 27 * scale, plot.Bottom + 4 * scale, 54 * scale, 17 * scale),
                    8.5 * scale, Brush("#FF566273"), 8);
            }
        }

        private static void DrawColumns(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart,
            Rect plot, double minimum, double maximum, double zeroY, double scale)
        {
            double categoryWidth = plot.Width / chart.Categories.Count;
            double groupWidth = categoryWidth * .76;
            double barWidth = groupWidth / chart.Series.Count;
            double minimumY = Math.Min(plot.Top, plot.Bottom);
            foreach (int categoryIndex in Enumerable.Range(0, chart.Categories.Count))
            {
                for (int seriesIndex = 0; seriesIndex < chart.Series.Count; seriesIndex++)
                {
                    double value = chart.Series[seriesIndex].Values[categoryIndex];
                    double valueY = plot.Bottom - (value - minimum) / (maximum - minimum) * plot.Height;
                    double x = plot.Left + categoryIndex * categoryWidth + (categoryWidth - groupWidth) / 2 + seriesIndex * barWidth;
                    double y = Math.Min(valueY, zeroY);
                    double height = Math.Max(.8, Math.Abs(zeroY - valueY));
                    var bar = new Rect(x + .5 * scale, Math.Max(minimumY, y), Math.Max(.8, barWidth - scale), height);
                    drawing.DrawRoundedRectangle(Brush(SeriesColors[seriesIndex % SeriesColors.Length]), null,
                        bar, Math.Min(2 * scale, bar.Width / 2), Math.Min(2 * scale, bar.Width / 2));
                }
            }
        }

        private static void DrawLines(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart,
            Rect plot, double minimum, double maximum, double scale)
        {
            for (int seriesIndex = 0; seriesIndex < chart.Series.Count; seriesIndex++)
            {
                var series = chart.Series[seriesIndex];
                Brush color = Brush(SeriesColors[seriesIndex % SeriesColors.Length]);
                var pen = new Pen(color, Math.Max(1.3, 2 * scale)) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                Point? previous = null;
                for (int index = 0; index < series.Values.Count; index++)
                {
                    double x = chart.Categories.Count == 1
                        ? plot.Left + plot.Width / 2
                        : plot.Left + index * plot.Width / (chart.Categories.Count - 1);
                    double y = plot.Bottom - (series.Values[index] - minimum) / (maximum - minimum) * plot.Height;
                    var point = new Point(x, y);
                    if (previous.HasValue) drawing.DrawLine(pen, previous.Value, point);
                    drawing.DrawEllipse(Brushes.White, pen, point, 3 * scale, 3 * scale);
                    previous = point;
                }
            }
        }

        private static void DrawPie(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart, Rect frame, double scale)
        {
            var values = chart.Series[0].Values;
            double total = values.Sum();
            double centerX = frame.X + frame.Width * .31;
            double centerY = frame.Y + frame.Height * .56;
            double radius = Math.Max(8 * scale, Math.Min(frame.Height * .39, frame.Width * .27));
            double angle = -Math.PI / 2;
            for (int index = 0; index < values.Count; index++)
            {
                double sweep = values[index] / total * Math.PI * 2;
                if (sweep > 0)
                {
                    if (sweep >= Math.PI * 2 - 1e-8)
                        drawing.DrawEllipse(Brush(PieColors[index % PieColors.Length]), new Pen(Brushes.White, Math.Max(.7, scale)),
                            new Point(centerX, centerY), radius, radius);
                    else
                    {
                        var start = new Point(centerX + Math.Cos(angle) * radius, centerY + Math.Sin(angle) * radius);
                        double endAngle = angle + sweep;
                        var end = new Point(centerX + Math.Cos(endAngle) * radius, centerY + Math.Sin(endAngle) * radius);
                        var figure = new PathFigure { StartPoint = new Point(centerX, centerY), IsClosed = true, IsFilled = true };
                        figure.Segments.Add(new LineSegment(start, true));
                        figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, sweep > Math.PI,
                            SweepDirection.Clockwise, true));
                        var geometry = new PathGeometry();
                        geometry.Figures.Add(figure);
                        drawing.DrawGeometry(Brush(PieColors[index % PieColors.Length]), new Pen(Brushes.White, Math.Max(.7, scale)), geometry);
                    }
                }
                angle += sweep;
            }

            int columns = chart.Categories.Count > 12 ? 2 : 1;
            int rows = (int)Math.Ceiling(chart.Categories.Count / (double)columns);
            double legendLeft = frame.X + frame.Width * .59;
            double columnWidth = (frame.Right - legendLeft - 6 * scale) / columns;
            double rowHeight = Math.Min(15 * scale, (frame.Height - 44 * scale) / Math.Max(1, rows));
            for (int index = 0; index < chart.Categories.Count; index++)
            {
                int column = index / rows;
                int row = index % rows;
                double x = legendLeft + column * columnWidth;
                double y = frame.Y + 38 * scale + row * rowHeight;
                drawing.DrawRoundedRectangle(Brush(PieColors[index % PieColors.Length]), null,
                    new Rect(x, y + 2 * scale, 8 * scale, 8 * scale), 2 * scale, 2 * scale);
                double percent = values[index] / total * 100;
                string label = Shorten(chart.Categories[index], 10) + "  " + percent.ToString("0.#", CultureInfo.CurrentCulture) + "%";
                DrawText(drawing, label, new Point(x + 12 * scale, y), 8.5 * scale, Brush("#FF566273"),
                    Math.Max(15, (int)(columnWidth / (5 * scale))));
            }
        }

        private static void DrawSeriesLegend(DrawingContext drawing, Whiteboard.Core.Models.BoardChart chart,
            Rect frame, double y, double scale)
        {
            double itemWidth = (frame.Width - 20 * scale) / chart.Series.Count;
            for (int index = 0; index < chart.Series.Count; index++)
            {
                double x = frame.X + 11 * scale + index * itemWidth;
                drawing.DrawRoundedRectangle(Brush(SeriesColors[index % SeriesColors.Length]), null,
                    new Rect(x, y + 2 * scale, 9 * scale, 9 * scale), 2 * scale, 2 * scale);
                DrawText(drawing, chart.Series[index].Name, new Point(x + 14 * scale, y), 9 * scale,
                    Brush("#FF566273"), Math.Max(2, (int)(itemWidth / (5 * scale)) - 3));
            }
        }

        private static void DrawCenteredText(DrawingContext drawing, string value, Rect bounds,
            double size, Brush brush, int maxCharacters)
        {
            string text = Shorten(value, maxCharacters);
            var formatted = FormatText(text, size, brush);
            drawing.DrawText(formatted, new Point(bounds.X + Math.Max(0, (bounds.Width - formatted.Width) / 2),
                bounds.Y + Math.Max(0, (bounds.Height - formatted.Height) / 2)));
        }

        private static void DrawRightText(DrawingContext drawing, string value, Rect bounds, double size, Brush brush)
        {
            var formatted = FormatText(value, size, brush);
            drawing.DrawText(formatted, new Point(bounds.Right - formatted.Width, bounds.Y + Math.Max(0, (bounds.Height - formatted.Height) / 2)));
        }

        private static void DrawText(DrawingContext drawing, string value, Point origin,
            double size, Brush brush, int maxCharacters)
        {
            drawing.DrawText(FormatText(Shorten(value, maxCharacters), size, brush), origin);
        }

        private static FormattedText FormatText(string text, double size, Brush brush) =>
            new FormattedText(text ?? "", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface("Microsoft YaHei UI"), Math.Max(6, size), brush, 1.0);

        private static string Shorten(string value, int maxCharacters)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxCharacters) return value ?? "";
            return value.Substring(0, Math.Max(1, maxCharacters - 1)) + "…";
        }

        private static Brush Brush(string color) => (Brush)new BrushConverter().ConvertFromString(color);
    }
}
