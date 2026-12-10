using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class VerticalTextLayout
    {
        internal sealed class Cell
        {
            public int Start;
            public int Length;
            public Rect Bounds;
            public FormattedText Text;
            public bool Rotate;
            public double ScriptOffset;
            public bool IsMarker;
            public bool MatchesEffectLayer;
            public int Column;
        }

        public List<Cell> Cells { get; } = new List<Cell>();
        public double RequiredWidth { get; }
        private readonly BoardTextEffects _defaultEffects;
        private readonly BoardTextEffects _effectLayer;

        public VerticalTextLayout(BoardRichText rich, double width, double height, BoardTextDirection direction,
            BoardTextVerticalAlignment alignment, double pixelsPerDip, BoardTextEffects defaultEffects, BoardTextEffects effectLayer)
        {
            _defaultEffects = defaultEffects;
            _effectLayer = effectLayer;
            var columns = new List<List<Cell>>();
            var columnWidths = new List<double>();
            double available = Math.Max(1, height - 12);
            int offset = 0;
            int number = 0;
            foreach (BoardTextParagraph paragraph in rich.Paragraphs)
            {
                var current = new List<Cell>();
                double y = paragraph.LeftIndent + paragraph.FirstLineIndent;
                double columnWidth = paragraph.Runs.Max(r => r.FontSize) * paragraph.LineSpacing * 1.2;
                if (paragraph.Marker != BoardTextMarker.None)
                {
                    number++;
                    string marker = BoardRichTextBox.MarkerLabel(paragraph.Marker, number);
                    if (marker.Length == 0)
                        marker = paragraph.Marker == BoardTextMarker.Disc ? "●" : paragraph.Marker == BoardTextMarker.Square ? "■" :
                            paragraph.Marker == BoardTextMarker.UpperLatin ? LatinNumber(number, true) + "." :
                            paragraph.Marker == BoardTextMarker.LowerLatin ? LatinNumber(number, false) + "." : number.ToString(CultureInfo.InvariantCulture) + ".";
                    Cell cell = MakeCell(marker, paragraph.Runs[0], offset, 0, pixelsPerDip);
                    cell.IsMarker = true;
                    cell.Bounds = new Rect(0, y, cell.Bounds.Width, cell.Bounds.Height);
                    current.Add(cell);
                    y += cell.Bounds.Height + 4;
                }
                else number = 0;
                foreach (BoardTextRun run in paragraph.Runs)
                {
                    TextElementEnumerator characters = StringInfo.GetTextElementEnumerator(run.Text);
                    while (characters.MoveNext())
                    {
                        string character = characters.GetTextElement();
                        Cell cell = MakeCell(character, run, offset, character.Length, pixelsPerDip);
                        if (character == "\n" || current.Count > 0 && y + cell.Bounds.Height > available)
                        {
                            if (character == "\n")
                            {
                                cell = MakeCell(" ", run, offset, character.Length, pixelsPerDip);
                                cell.Bounds = new Rect(0, y, cell.Bounds.Width, cell.Bounds.Height);
                                current.Add(cell);
                            }
                            AddColumn(columns, columnWidths, current, columnWidth, available, paragraph.Alignment);
                            current = new List<Cell>();
                            y = paragraph.LeftIndent;
                            if (character == "\n") { offset += character.Length; continue; }
                        }
                        cell.Bounds = new Rect(0, y, cell.Bounds.Width, cell.Bounds.Height);
                        current.Add(cell);
                        y += cell.Bounds.Height;
                        offset += character.Length;
                    }
                }
                if (!current.Any(cell => !cell.IsMarker))
                {
                    Cell empty = MakeCell(" ", paragraph.Runs.Last(), offset, 0, pixelsPerDip);
                    empty.Bounds = new Rect(0, y, empty.Bounds.Width, empty.Bounds.Height);
                    current.Add(empty);
                }
                AddColumn(columns, columnWidths, current, columnWidth, available, paragraph.Alignment);
                offset++;
            }
            double totalWidth = columnWidths.Sum();
            RequiredWidth = totalWidth + 12;
            double free = Math.Max(0, width - 12 - totalWidth);
            double inset = alignment == BoardTextVerticalAlignment.Top ? 0 : alignment == BoardTextVerticalAlignment.Bottom ? free : free / 2;
            double x = direction == BoardTextDirection.VerticalRightToLeft ? width - 6 - inset : 6 + inset;
            for (int i = 0; i < columns.Count; i++)
            {
                double columnWidth = columnWidths[i];
                if (direction == BoardTextDirection.VerticalRightToLeft) x -= columnWidth;
                foreach (Cell cell in columns[i])
                {
                    cell.Column = i;
                    cell.Bounds = new Rect(x + (columnWidth - cell.Bounds.Width) / 2, cell.Bounds.Y + 6, cell.Bounds.Width, cell.Bounds.Height);
                    Cells.Add(cell);
                }
                if (direction == BoardTextDirection.VerticalLeftToRight) x += columnWidth;
            }
        }

        private static string LatinNumber(int number, bool upper)
        {
            string value = string.Empty;
            while (number > 0) { number--; value = (char)((upper ? 'A' : 'a') + number % 26) + value; number /= 26; }
            return value;
        }

        private static void AddColumn(List<List<Cell>> columns, List<double> widths, List<Cell> cells,
            double width, double available, BoardTextAlignment alignment)
        {
            double used = cells.Count == 0 ? 0 : cells[cells.Count - 1].Bounds.Bottom;
            double extra = Math.Max(0, available - used);
            double offset = alignment == BoardTextAlignment.Center ? extra / 2 : alignment == BoardTextAlignment.Right ? extra : 0;
            for (int i = 0; i < cells.Count; i++)
            {
                Cell cell = cells[i];
                double spacing = alignment == BoardTextAlignment.Justify && cells.Count > 1 ? extra * i / (cells.Count - 1) : offset;
                cell.Bounds = new Rect(cell.Bounds.X, cell.Bounds.Y + spacing, cell.Bounds.Width, cell.Bounds.Height);
            }
            columns.Add(cells);
            widths.Add(Math.Max(1, width));
        }

        private Cell MakeCell(string value, BoardTextRun style, int start, int length, double pixelsPerDip)
        {
            bool rotate = value.All(c => c < 0x2e80 && !char.IsWhiteSpace(c));
            double size = style.FontSize * (style.Script == BoardTextScript.Normal ? 1 : 0.65);
            BoardTextEffects effects = style.Effects ?? _defaultEffects;
            Brush foreground = RichTextAdapter.RenderingBrush(style, effects, _effectLayer);
            if (_effectLayer == null && effects?.HasDecoration == true || _effectLayer != null && length == 0)
                foreground = Brushes.Transparent;
            var text = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily(style.FontFamily), style.Italic ? FontStyles.Italic : FontStyles.Normal,
                    style.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
                size, foreground, pixelsPerDip);
            text.SetTextDecorations(RichTextAdapter.Decorations(style.Underline, style.Strikethrough));
            return new Cell { Start = start, Length = length, Text = text, Rotate = rotate,
                MatchesEffectLayer = _effectLayer != null && _effectLayer.Equals(effects) && length > 0 && !string.IsNullOrWhiteSpace(value),
                ScriptOffset = style.Script == BoardTextScript.Superscript ? style.FontSize * 0.2 :
                    style.Script == BoardTextScript.Subscript ? -style.FontSize * 0.2 : 0,
                Bounds = new Rect(0, 0, Math.Max(style.FontSize, rotate ? text.Height : text.WidthIncludingTrailingWhitespace),
                    Math.Max(style.FontSize * 1.2, rotate ? text.WidthIncludingTrailingWhitespace : text.Height)) };
        }

        public int HitTest(Point point)
        {
            Cell closest = Cells.Where(c => !c.IsMarker).OrderBy(c => Distance(c.Bounds, point)).FirstOrDefault();
            return closest == null ? 0 : closest.Start + (point.Y > closest.Bounds.Top + closest.Bounds.Height / 2 ? closest.Length : 0);
        }

        public int MoveAcrossColumns(int offset, int direction)
        {
            Cell current = CaretCell(offset);
            if (current == null) return offset;
            double y = offset <= current.Start ? current.Bounds.Top : current.Bounds.Bottom;
            var columns = Cells.Where(cell => !cell.IsMarker).GroupBy(cell => cell.Column)
                .OrderBy(group => group.First().Bounds.X).ToList();
            int next = columns.FindIndex(group => group.Key == current.Column) + direction;
            if (next < 0 || next >= columns.Count) return offset;
            Cell target = columns[next].OrderBy(cell => Math.Min(Math.Abs(cell.Bounds.Top - y), Math.Abs(cell.Bounds.Bottom - y))).First();
            return target.Start + (y > target.Bounds.Top + target.Bounds.Height / 2 ? target.Length : 0);
        }

        public Rect CaretBounds(int offset)
        {
            Cell next = Cells.FirstOrDefault(cell => !cell.IsMarker && cell.Start >= offset);
            if (next != null) return new Rect(next.Bounds.Left, next.Bounds.Top, Math.Max(1, next.Bounds.Width), 1);
            Cell previous = Cells.LastOrDefault(cell => !cell.IsMarker && cell.Start + cell.Length <= offset);
            if (previous != null) return new Rect(previous.Bounds.Left, previous.Bounds.Bottom, Math.Max(1, previous.Bounds.Width), 1);
            return new Rect(6, 6, 20, 1);
        }

        private Cell CaretCell(int offset) => Cells.FirstOrDefault(cell => !cell.IsMarker && cell.Start >= offset) ??
            Cells.LastOrDefault(cell => !cell.IsMarker);

        private static double Distance(Rect rect, Point point)
        {
            double dx = Math.Max(0, Math.Max(rect.Left - point.X, point.X - rect.Right));
            double dy = Math.Max(0, Math.Max(rect.Top - point.Y, point.Y - rect.Bottom));
            return dx * dx + dy * dy;
        }

        public void Draw(DrawingContext drawing, int selectionStart, int selectionEnd, bool showCaret, Brush selectionBrush)
        {
            foreach (Cell cell in Cells)
            {
                if (cell.Start < selectionEnd && cell.Start + cell.Length > selectionStart)
                    drawing.DrawRectangle(selectionBrush, null, cell.Bounds);
                if (cell.Rotate)
                {
                    drawing.PushTransform(new TranslateTransform(cell.ScriptOffset, 0));
                    drawing.PushTransform(new RotateTransform(90, cell.Bounds.X + cell.Bounds.Width / 2, cell.Bounds.Y + cell.Bounds.Height / 2));
                    drawing.DrawText(cell.Text, new Point(cell.Bounds.X + (cell.Bounds.Width - cell.Text.Width) / 2,
                        cell.Bounds.Y + (cell.Bounds.Height - cell.Text.Height) / 2));
                    drawing.Pop();
                    drawing.Pop();
                }
                else drawing.DrawText(cell.Text, new Point(cell.Bounds.X + (cell.Bounds.Width - cell.Text.Width) / 2 + cell.ScriptOffset, cell.Bounds.Y));
            }
            if (!showCaret || selectionStart != selectionEnd) return;
            Cell caret = CaretCell(selectionStart);
            double x = caret?.Bounds.X ?? 6;
            double y = caret == null ? 6 : selectionStart <= caret.Start ? caret.Bounds.Top : caret.Bounds.Bottom;
            double width = caret?.Bounds.Width ?? 20;
            drawing.DrawLine(new Pen(Brushes.Black, 1), new Point(x, y), new Point(x + width, y));
        }
    }
}
