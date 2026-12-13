using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class TableSurface : Canvas
    {
        private readonly BoardElement _element;
        private readonly double _scale;
        internal BoardTable Data { get; private set; }
        internal int SelectedIndex = -1;
        internal int[] Owners { get; private set; }
        private static readonly Color[] Header = { Color.FromRgb(239,244,250), Color.FromRgb(186,222,255), Color.FromRgb(174,232,212), Color.FromRgb(255,220,162) };
        private static readonly Color[] Stripe = { Colors.White, Color.FromRgb(234,246,255), Color.FromRgb(232,249,243), Color.FromRgb(255,247,228) };
        internal TableSurface(BoardElement element, double scale = 1)
        {
            _element = element;
            _scale = scale;
            Width = element.Width * scale;
            Height = element.Height * scale;
            ClipToBounds = true;
            SetTable(element.Table ?? BoardTable.FromLegacy(element.Content));
        }

        internal void SetTable(BoardTable data)
        {
            Data = data;
            Owners = Data.Owners();
            InvalidateVisual();
        }

        internal static double[] Stops(List<double> sizes, double length)
        {
            var stops = new double[sizes.Count + 1];
            double factor = length / sizes.Sum();
            for (int i = 0; i < sizes.Count; i++) stops[i + 1] = stops[i] + sizes[i] * factor;
            stops[sizes.Count] = length;
            return stops;
        }

        private static Rect Bounds(BoardTable data, int index, double[] x, double[] y)
        {
            int r = index / data.Columns, c = index % data.Columns;
            var cell = data.Cells[index];
            return new Rect(new Point(x[c], y[r]), new Point(x[c + cell.Columns], y[r + cell.Rows]));
        }

        internal Rect CellBounds(int index) => Bounds(Data, Owners[index], Stops(Data.Widths, Width), Stops(Data.Heights, Height));

        internal int HitCell(Point point)
        {
            int c = Array.FindIndex(Stops(Data.Widths, Width), 1, v => point.X < v) - 1;
            int r = Array.FindIndex(Stops(Data.Heights, Height), 1, v => point.Y < v) - 1;
            return Owners[(r < 0 ? Data.Rows - 1 : r) * Data.Columns + (c < 0 ? Data.Columns - 1 : c)];
        }

        internal int Divider(Point point, bool rows, double tolerance)
        {
            int index = HitCell(point);
            var area = CellBounds(index);
            int start = rows ? index / Data.Columns : index % Data.Columns;
            int end = start + (rows ? Data.Cells[index].Rows : Data.Cells[index].Columns);
            double value = rows ? point.Y : point.X;
            if (start > 0 && Math.Abs(value - (rows ? area.Top : area.Left)) <= tolerance) return start;
            if (end < (rows ? Data.Rows : Data.Columns) && Math.Abs(value - (rows ? area.Bottom : area.Right)) <= tolerance) return end;
            return -1;
        }

        protected override void OnRender(DrawingContext dc)
        {
            Draw(dc, _element, Data, new Rect(RenderSize), _scale, Owners);
            if (SelectedIndex >= 0 && SelectedIndex < Data.Cells.Count)
                dc.DrawRectangle(null, new Pen(Brushes.DodgerBlue, 2), CellBounds(SelectedIndex));
        }

        internal static void Draw(DrawingContext dc, BoardElement element, BoardTable data, Rect bounds, double scale, int[] owners = null)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            owners = owners ?? data.Owners();
            var x = Stops(data.Widths, bounds.Width);
            var y = Stops(data.Heights, bounds.Height);
            double fontSize = Math.Max(.5, Math.Min(1000, element.FontSize > 0 ? element.FontSize : 14) * scale);
            double padding = fontSize * .25;
            var textBrush = Brushes.Black;
            if (!string.IsNullOrWhiteSpace(element.TextColor))
            {
                try { textBrush = (SolidColorBrush)RichTextAdapter.Brush(element.TextColor); }
                catch (FormatException) { }
            }
            var gridPen = new Pen(new SolidColorBrush(Color.FromRgb(171, 187, 205)), Math.Max(.4, scale));
            var header = new SolidColorBrush(Header[data.Theme]);
            var stripe = new SolidColorBrush(Stripe[data.Theme]);
            var normal = new Typeface("Microsoft YaHei UI");
            var bold = new Typeface(normal.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            dc.PushTransform(new TranslateTransform(bounds.X, bounds.Y));
            for (int i = 0; i < data.Cells.Count; i++)
            {
                if (owners[i] != i) continue;
                int r = i / data.Columns;
                var cell = data.Cells[i];
                Rect area = Bounds(data, i, x, y);
                Brush fill = cell.Fill != null ? RichTextAdapter.Brush(cell.Fill) : r == 0 ? header : r % 2 == 0 ? stripe : Brushes.White;
                dc.DrawRectangle(fill, gridPen, area);
                if (cell.Text.Length == 0 || area.Width <= padding * 2 + 1 || area.Height < 1) continue;
                var text = new FormattedText(cell.Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    r == 0 ? bold : normal, fontSize, textBrush, 1)
                {
                    MaxTextWidth = area.Width - 2 * padding, MaxTextHeight = area.Height,
                    Trimming = TextTrimming.CharacterEllipsis,
                    TextAlignment = cell.Alignment == 1 ? TextAlignment.Center : cell.Alignment == 2 ? TextAlignment.Right : TextAlignment.Left
                };
                dc.PushClip(new RectangleGeometry(area));
                dc.DrawText(text, new Point(area.X + padding, area.Y + (area.Height - text.Height) / 2));
                dc.Pop();
            }
            // Paint emphasized borders last so adjacent cell backgrounds do not cover them.
            for (int i = 0; i < data.Cells.Count; i++)
                if (owners[i] == i && data.Cells[i].Border != null)
                    dc.DrawRectangle(null, new Pen(RichTextAdapter.Brush(data.Cells[i].Border), Math.Max(.6, scale * 2)), Bounds(data, i, x, y));
            dc.Pop();
        }
    }
}
