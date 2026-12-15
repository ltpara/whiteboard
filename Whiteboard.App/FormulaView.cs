using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    /// <summary>Shared, vector-based formula layout used by the canvas, previews and exports.</summary>
    internal sealed class FormulaView : FrameworkElement
    {
        private const double HorizontalPadding = 3;
        private readonly BoardFormulaNode _root;
        private readonly double _fontSize;
        private readonly Brush _brush;
        private readonly FormulaMetrics _metrics;
        private readonly Typeface _typeface;

        public FormulaView(string markup, double fontSize, string color)
        {
            _root = BoardFormula.Parse(markup);
            _fontSize = Math.Max(1, Math.Min(1000, fontSize));
            _brush = RichTextAdapter.Brush(color);
            _typeface = new Typeface(new FontFamily(BoardElement.DefaultFontFamily), FontStyles.Normal,
                FontWeights.Normal, FontStretches.Normal);
            _metrics = Measure(_root, _fontSize);
            Width = NaturalSize.Width;
            Height = NaturalSize.Height;
            SnapsToDevicePixels = true;
        }

        public Size NaturalSize => new Size(Math.Max(1, Math.Ceiling(_metrics.Width + HorizontalPadding * 2)),
            Math.Max(1, Math.Ceiling(_metrics.Ascent + _metrics.Descent + HorizontalPadding * 2)));

        public static FormulaView ForElement(BoardElement element)
        {
            return new FormulaView(element.Content, element.FontSize, element.TextColor)
            {
                Width = Math.Max(element.Width, 1),
                Height = Math.Max(element.Height, 1)
            };
        }

        protected override Size MeasureOverride(Size availableSize) => NaturalSize;

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            Draw(drawingContext, _root, HorizontalPadding, HorizontalPadding + _metrics.Ascent, _fontSize);
        }

        internal static void DrawFormula(DrawingContext context, BoardElement element, Rect bounds)
        {
            var view = ForElement(element);
            view.Measure(bounds.Size);
            view.Arrange(new Rect(0, 0, Math.Max(bounds.Width, view.NaturalSize.Width),
                Math.Max(bounds.Height, view.NaturalSize.Height)));
            view.UpdateLayout();
            context.DrawRectangle(new VisualBrush(view) { Stretch = Stretch.None }, null,
                new Rect(bounds.X, bounds.Y, view.NaturalSize.Width, view.NaturalSize.Height));
        }

        private FormattedText Format(string text, double size)
        {
            return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                _typeface, Math.Max(1, size), _brush, 1);
        }

        private FormulaMetrics Measure(BoardFormulaNode node, double size)
        {
            if (node is BoardFormulaText text)
            {
                FormattedText formatted = Format(text.Text, size);
                return new FormulaMetrics(formatted.WidthIncludingTrailingWhitespace, formatted.Baseline,
                    Math.Max(0, formatted.Height - formatted.Baseline));
            }
            if (node is BoardFormulaSequence sequence)
            {
                double width = 0, ascent = 0, descent = 0;
                foreach (BoardFormulaNode item in sequence.Items)
                {
                    FormulaMetrics itemMetrics = Measure(item, size);
                    width += itemMetrics.Width;
                    ascent = Math.Max(ascent, itemMetrics.Ascent);
                    descent = Math.Max(descent, itemMetrics.Descent);
                }
                return new FormulaMetrics(width, ascent, descent);
            }
            if (node is BoardFormulaFraction fraction)
            {
                double childSize = size * .84;
                FormulaMetrics numerator = Measure(fraction.Numerator, childSize);
                FormulaMetrics denominator = Measure(fraction.Denominator, childSize);
                double gap = Math.Max(2, size * .08);
                double line = Math.Max(1, size * .055);
                return new FormulaMetrics(Math.Max(numerator.Width, denominator.Width) + size * .3,
                    numerator.Ascent + numerator.Descent + gap + line / 2,
                    denominator.Ascent + denominator.Descent + gap + line / 2);
            }
            if (node is BoardFormulaRadical radical)
            {
                FormulaMetrics content = Measure(radical.Radicand, size);
                FormulaMetrics symbol = Measure(new BoardFormulaText("√"), size * 1.12);
                return new FormulaMetrics(symbol.Width + 1 + content.Width,
                    Math.Max(content.Ascent + size * .08, symbol.Ascent), Math.Max(content.Descent, symbol.Descent));
            }
            if (node is BoardFormulaScript script)
            {
                FormulaMetrics basis = Measure(script.Base, size);
                FormulaMetrics sup = script.Superscript == null ? default(FormulaMetrics) : Measure(script.Superscript, size * .62);
                FormulaMetrics sub = script.Subscript == null ? default(FormulaMetrics) : Measure(script.Subscript, size * .62);
                double upperOffset = Math.Max(size * .42, basis.Ascent * .5);
                double lowerOffset = Math.Max(size * .38, basis.Descent * .7);
                return new FormulaMetrics(basis.Width + Math.Max(sup.Width, sub.Width),
                    Math.Max(basis.Ascent, script.Superscript == null ? 0 : upperOffset + sup.Ascent),
                    Math.Max(basis.Descent, script.Subscript == null ? 0 : lowerOffset + sub.Descent));
            }
            if (node is BoardFormulaMatrix matrix)
            {
                MatrixLayout layout = LayoutMatrix(matrix, size);
                return new FormulaMetrics(layout.Width, layout.Height / 2, layout.Height / 2);
            }
            throw new InvalidOperationException("公式结构不受支持。");
        }

        private void Draw(DrawingContext context, BoardFormulaNode node, double x, double baseline, double size)
        {
            if (node is BoardFormulaText text)
            {
                FormattedText formatted = Format(text.Text, size);
                context.DrawText(formatted, new Point(x, baseline - formatted.Baseline));
                return;
            }
            if (node is BoardFormulaSequence sequence)
            {
                foreach (BoardFormulaNode item in sequence.Items)
                {
                    FormulaMetrics metrics = Measure(item, size);
                    Draw(context, item, x, baseline, size);
                    x += metrics.Width;
                }
                return;
            }
            if (node is BoardFormulaFraction fraction)
            {
                double childSize = size * .84;
                FormulaMetrics numerator = Measure(fraction.Numerator, childSize);
                FormulaMetrics denominator = Measure(fraction.Denominator, childSize);
                double width = Math.Max(numerator.Width, denominator.Width) + size * .3;
                double left = x + (width - numerator.Width) / 2;
                double gap = Math.Max(2, size * .08);
                double line = Math.Max(1, size * .055);
                double topBaseline = baseline - gap - line / 2 - numerator.Descent;
                double bottomBaseline = baseline + gap + line / 2 + denominator.Ascent;
                Draw(context, fraction.Numerator, left, topBaseline, childSize);
                Draw(context, fraction.Denominator, x + (width - denominator.Width) / 2, bottomBaseline, childSize);
                context.DrawLine(new Pen(_brush, line), new Point(x + size * .05, baseline),
                    new Point(x + width - size * .05, baseline));
                return;
            }
            if (node is BoardFormulaRadical radical)
            {
                FormulaMetrics symbolMetrics = Measure(new BoardFormulaText("√"), size * 1.12);
                FormulaMetrics content = Measure(radical.Radicand, size);
                FormattedText sign = Format("√", size * 1.12);
                context.DrawText(sign, new Point(x, baseline - sign.Baseline));
                double contentX = x + symbolMetrics.Width + 1;
                double overbarY = baseline - content.Ascent - size * .04;
                context.DrawLine(new Pen(_brush, Math.Max(1, size * .055)), new Point(contentX, overbarY),
                    new Point(contentX + content.Width, overbarY));
                Draw(context, radical.Radicand, contentX, baseline, size);
                return;
            }
            if (node is BoardFormulaScript script)
            {
                FormulaMetrics basis = Measure(script.Base, size);
                Draw(context, script.Base, x, baseline, size);
                double upperOffset = Math.Max(size * .42, basis.Ascent * .5);
                double lowerOffset = Math.Max(size * .38, basis.Descent * .7);
                if (script.Superscript != null)
                    Draw(context, script.Superscript, x + basis.Width, baseline - upperOffset, size * .62);
                if (script.Subscript != null)
                    Draw(context, script.Subscript, x + basis.Width, baseline + lowerOffset, size * .62);
                return;
            }
            if (node is BoardFormulaMatrix matrix)
            {
                DrawMatrix(context, matrix, x, baseline, size);
                return;
            }
            throw new InvalidOperationException("公式结构不受支持。");
        }

        private void DrawMatrix(DrawingContext context, BoardFormulaMatrix matrix, double x, double baseline, double size)
        {
            MatrixLayout layout = LayoutMatrix(matrix, size);
            double childSize = size * .82;
            double top = baseline - layout.Height / 2;
            double rowTop = top;
            for (int row = 0; row < matrix.Rows.Count; row++)
            {
                double rowBaseline = rowTop + layout.RowAscents[row];
                double cellX = x + layout.BracketWidth;
                for (int column = 0; column < matrix.Rows[row].Count; column++)
                {
                    BoardFormulaNode cell = matrix.Rows[row][column];
                    FormulaMetrics metrics = Measure(cell, childSize);
                    Draw(context, cell, cellX + (layout.ColumnWidths[column] - metrics.Width) / 2,
                        rowBaseline, childSize);
                    cellX += layout.ColumnWidths[column] + layout.ColumnGap;
                }
                rowTop += layout.RowAscents[row] + layout.RowDescents[row] + layout.RowGap;
            }

            double left = x + layout.BracketWidth * .7;
            double right = x + layout.Width - layout.BracketWidth * .7;
            double bottom = top + layout.Height;
            double hook = layout.BracketWidth * .3;
            var pen = new Pen(_brush, Math.Max(1, size * .055));
            context.DrawLine(pen, new Point(left + hook, top), new Point(left, top));
            context.DrawLine(pen, new Point(left, top), new Point(left, bottom));
            context.DrawLine(pen, new Point(left, bottom), new Point(left + hook, bottom));
            context.DrawLine(pen, new Point(right - hook, top), new Point(right, top));
            context.DrawLine(pen, new Point(right, top), new Point(right, bottom));
            context.DrawLine(pen, new Point(right, bottom), new Point(right - hook, bottom));
        }

        private MatrixLayout LayoutMatrix(BoardFormulaMatrix matrix, double size)
        {
            int columnCount = matrix.Rows[0].Count;
            double childSize = size * .82;
            var columns = new double[columnCount];
            var ascents = new double[matrix.Rows.Count];
            var descents = new double[matrix.Rows.Count];
            for (int row = 0; row < matrix.Rows.Count; row++)
            {
                for (int column = 0; column < columnCount; column++)
                {
                    FormulaMetrics cell = Measure(matrix.Rows[row][column], childSize);
                    columns[column] = Math.Max(columns[column], cell.Width);
                    ascents[row] = Math.Max(ascents[row], cell.Ascent);
                    descents[row] = Math.Max(descents[row], cell.Descent);
                }
            }

            double columnGap = size * .3;
            double rowGap = size * .2;
            double height = ascents.Zip(descents, (ascent, descent) => ascent + descent).Sum() +
                rowGap * (matrix.Rows.Count - 1);
            double bracketWidth = size * .42;
            double width = columns.Sum() + columnGap * (columnCount - 1) + bracketWidth * 2;
            return new MatrixLayout(columns, ascents, descents, columnGap, rowGap, bracketWidth, width, height);
        }

        private sealed class MatrixLayout
        {
            public MatrixLayout(double[] columnWidths, double[] rowAscents, double[] rowDescents,
                double columnGap, double rowGap, double bracketWidth, double width, double height)
            {
                ColumnWidths = columnWidths;
                RowAscents = rowAscents;
                RowDescents = rowDescents;
                ColumnGap = columnGap;
                RowGap = rowGap;
                BracketWidth = bracketWidth;
                Width = width;
                Height = height;
            }

            public double[] ColumnWidths { get; }
            public double[] RowAscents { get; }
            public double[] RowDescents { get; }
            public double ColumnGap { get; }
            public double RowGap { get; }
            public double BracketWidth { get; }
            public double Width { get; }
            public double Height { get; }
        }

        private struct FormulaMetrics
        {
            public FormulaMetrics(double width, double ascent, double descent)
            { Width = width; Ascent = ascent; Descent = descent; }
            public double Width { get; }
            public double Ascent { get; }
            public double Descent { get; }
        }
    }
}
