using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public sealed class BoardCell
    {
        [DataMember(Order = 0)] public string Text { get; set; } = "";
        [DataMember(Order = 1)] public int Rows { get; set; } = 1;
        [DataMember(Order = 2)] public int Columns { get; set; } = 1;
        [DataMember(Order = 3, EmitDefaultValue = false)] public string Fill { get; set; }
        [DataMember(Order = 4, EmitDefaultValue = false)] public string Border { get; set; }
        [DataMember(Order = 5, EmitDefaultValue = false)] public int Alignment { get; set; }
        public BoardCell Clone() => (BoardCell)MemberwiseClone();
    }

    [DataContract]
    public sealed class BoardTable
    {
        [DataMember(Order = 0)] public List<double> Heights { get; set; }
        [DataMember(Order = 1)] public List<double> Widths { get; set; }
        [DataMember(Order = 2)] public List<BoardCell> Cells { get; set; }
        [DataMember(Order = 3, EmitDefaultValue = false)] public int Theme { get; set; }
        public int Rows => Heights.Count;
        public int Columns => Widths.Count;
        public BoardCell At(int row, int column) => Cells[row * Columns + column];

        public BoardTable Clone() => new BoardTable { Heights = Heights.ToList(), Widths = Widths.ToList(),
            Cells = Cells.Select(c => c.Clone()).ToList(), Theme = Theme };

        public static BoardTable FromLegacy(string text)
        {
            var rows = (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').Select(r => r.Split('|')).ToArray();
            return FromRows(rows);
        }

        private static BoardTable FromRows(string[][] rows)
        {
            int count = rows.Max(r => r.Length);
            if (rows.Length > 50 || count > 50) throw new InvalidOperationException("表格最多支持 50 行、50 列。");
            var table = new BoardTable { Heights = Enumerable.Repeat(1d, rows.Length).ToList(), Widths = Enumerable.Repeat(1d, count).ToList(),
                Cells = new List<BoardCell>(rows.Length * count) };
            foreach (var row in rows)
                for (int c = 0; c < count; c++) table.Cells.Add(new BoardCell { Text = c < row.Length ? row[c] : "" });
            table.Validate();
            return table;
        }

        // Spreadsheet clipboard text uses tabs and quotes for embedded line breaks and tabs.
        public static BoardTable FromClipboard(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 220000) throw new InvalidOperationException("复制的数据为空或超出表格容量。");
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            var rows = new List<string[]>();
            var row = new List<string>();
            var value = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i <= text.Length; i++)
            {
                bool end = i == text.Length;
                if (end && quoted) throw new InvalidOperationException("表格内容的引号不完整。");
                if (end && row.Count == 0 && text[i - 1] == '\n') break;
                char ch = end ? '\n' : text[i];
                if (quoted)
                {
                    if (ch != '"') value.Append(ch);
                    else if (i + 1 < text.Length && text[i + 1] == '"') { value.Append('"'); i++; }
                    else quoted = false;
                }
                else if (ch == '"' && value.Length == 0) quoted = true;
                else if (ch == '\t' || ch == '\n')
                {
                    row.Add(value.ToString());
                    value.Clear();
                    if (row.Count > 50 || rows.Count >= 50) throw new InvalidOperationException("表格最多支持 50 行、50 列。");
                    if (ch == '\n') { rows.Add(row.ToArray()); row.Clear(); }
                }
                else value.Append(ch);
            }
            return FromRows(rows.ToArray());
        }

        private static bool ValidSizes(List<double> values) => values != null && values.Count >= 1 && values.Count <= 50 &&
            values.All(v => v >= .000001 && v <= 1000000);

        public void Validate()
        {
            if (!ValidSizes(Widths) || !ValidSizes(Heights) || Cells == null || Cells.Count != Rows * Columns || Theme < 0 || Theme > 3)
                throw new InvalidOperationException("表格尺寸或主题无效。");
            long length = 0;
            for (int i = 0; i < Cells.Count; i++)
            {
                var cell = Cells[i];
                if (cell?.Text == null || cell.Rows < 1 || cell.Columns < 1 || cell.Rows > Rows - i / Columns ||
                    cell.Columns > Columns - i % Columns || cell.Alignment < 0 || cell.Alignment > 2 ||
                    cell.Fill != null && !BoardDocument.IsValidColor(cell.Fill) || cell.Border != null && !BoardDocument.IsValidColor(cell.Border))
                    throw new InvalidOperationException("表格单元格设置无效。");
                length += cell.Text.Length;
            }
            if (length > 100000) throw new InvalidOperationException("表格最多支持 100000 个字符。");
            Owners();
        }

        // A merged range only changes the top-left span. Covered cells keep their own text and styling.
        public int[] Owners()
        {
            var owners = Enumerable.Range(0, Cells.Count).ToArray();
            for (int i = 0; i < Cells.Count; i++)
            {
                var cell = Cells[i];
                if (cell.Rows == 1 && cell.Columns == 1) continue;
                for (int r = 0; r < cell.Rows; r++)
                    for (int c = 0; c < cell.Columns; c++)
                    {
                        int index = i + r * Columns + c;
                        if (owners[index] != index) throw new InvalidOperationException("合并区域重叠，请先拆分单元格。");
                        owners[index] = i;
                    }
            }
            return owners;
        }

        public void Merge(int row, int column, int height, int width)
        {
            if (row < 0 || column < 0 || height < 1 || width < 1 || height > Rows - row || width > Columns - column)
                throw new InvalidOperationException("合并范围超出表格。");
            var owners = Owners();
            for (int r = row; r < row + height; r++)
                for (int c = column; c < column + width; c++)
                {
                    var current = At(r, c);
                    if (owners[r * Columns + c] != r * Columns + c || current.Rows > 1 || current.Columns > 1)
                        throw new InvalidOperationException("选区包含已合并的单元格，请先拆分。");
                }
            At(row, column).Rows = height;
            At(row, column).Columns = width;
        }

        public void Split(int row, int column)
        {
            var owner = Cells[Owners()[row * Columns + column]];
            owner.Rows = owner.Columns = 1;
        }

        public void ChangeAxis(bool rows, int index, bool insert)
        {
            var sizes = rows ? Heights : Widths;
            if (index < 0 || index >= sizes.Count + (insert ? 1 : 0) || (insert ? sizes.Count >= 50 : sizes.Count <= 1))
                throw new InvalidOperationException("表格需保留 1 到 50 行、1 到 50 列。");
            for (int i = 0; i < Cells.Count; i++)
            {
                var cell = Cells[i];
                if (cell.Rows == 1 && cell.Columns == 1) continue;
                int start = rows ? i / Columns : i % Columns;
                int end = start + (rows ? cell.Rows : cell.Columns);
                if (index >= start && index < end && (!insert || index > start))
                    throw new InvalidOperationException("请先拆分受影响的合并单元格。");
            }
            int oldWidth = Columns;
            if (rows)
            {
                if (insert) Cells.InsertRange(index * oldWidth, Enumerable.Range(0, oldWidth).Select(_ => new BoardCell()));
                else Cells.RemoveRange(index * oldWidth, oldWidth);
            }
            else for (int r = Rows - 1; r >= 0; r--)
            {
                if (insert) Cells.Insert(r * oldWidth + index, new BoardCell());
                else Cells.RemoveAt(r * oldWidth + index);
            }
            if (insert) sizes.Insert(index, sizes[Math.Max(0, index - 1)]);
            else sizes.RemoveAt(index);
        }

        public void Paste(int row, int column, BoardTable source)
        {
            int bottom = row + source.Rows, right = column + source.Columns;
            if (row < 0 || column < 0 || bottom > 50 || right > 50) throw new InvalidOperationException("粘贴后超出 50 行或 50 列，请缩小范围。");
            var owners = Owners();
            long length = Cells.Sum(cell => (long)cell.Text.Length) + source.Cells.Sum(cell => (long)cell.Text.Length);
            for (int r = row; r < Math.Min(Rows, bottom); r++)
                for (int c = column; c < Math.Min(Columns, right); c++)
                {
                    var cell = At(r, c);
                    if (cell.Rows > 1 || cell.Columns > 1 || owners[r * Columns + c] != r * Columns + c)
                        throw new InvalidOperationException("粘贴区域包含合并单元格，请先拆分。");
                    length -= cell.Text.Length;
                }
            if (length > 100000) throw new InvalidOperationException("粘贴后将超过 100000 个字符。");
            while (Rows < bottom) ChangeAxis(true, Rows, true);
            while (Columns < right) ChangeAxis(false, Columns, true);
            for (int r = 0; r < source.Rows; r++)
                for (int c = 0; c < source.Columns; c++) At(row + r, column + c).Text = source.At(r, c).Text;
        }
    }
}
