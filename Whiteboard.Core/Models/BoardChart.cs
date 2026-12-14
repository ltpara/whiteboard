using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;

namespace Whiteboard.Core.Models
{
    [DataContract]
    public enum BoardChartType
    {
        [EnumMember] Column,
        [EnumMember] Line,
        [EnumMember] Pie
    }

    [DataContract]
    public sealed class BoardChartSeries
    {
        [DataMember(Order = 0)] public string Name { get; set; }
        [DataMember(Order = 1)] public List<double> Values { get; set; }

        public BoardChartSeries Clone() => new BoardChartSeries
        {
            Name = Name,
            Values = Values?.ToList()
        };
    }

    [DataContract]
    public sealed class BoardChart
    {
        public const int MaximumSeries = 8;
        public const int MaximumPieCategories = 20;

        [DataMember(Order = 0)] public string Title { get; set; } = "统计图表";
        [DataMember(Order = 1)] public BoardChartType Type { get; set; } = BoardChartType.Column;
        [DataMember(Order = 2)] public List<string> Categories { get; set; } = new List<string>();
        [DataMember(Order = 3)] public List<BoardChartSeries> Series { get; set; } = new List<BoardChartSeries>();

        public BoardChart Clone() => new BoardChart
        {
            Title = Title,
            Type = Type,
            Categories = Categories?.ToList(),
            Series = Series?.Select(item => item?.Clone()).ToList()
        };

        public static BoardChart FromTable(BoardTable table, BoardChartType type = BoardChartType.Column)
        {
            if (table == null) throw new InvalidOperationException("没有可用于生成图表的表格数据。");
            table.Validate();
            if (!Enum.IsDefined(typeof(BoardChartType), type))
                throw new InvalidOperationException("图表类型无效。");
            if (table.Rows < 2 || table.Columns < 2)
                throw new InvalidOperationException("表格至少需要一行表头、一行数据和两列。");
            if (table.Cells.Any(cell => cell.Rows != 1 || cell.Columns != 1))
                throw new InvalidOperationException("请先拆分合并单元格，再从表格生成图表。");

            var chart = new BoardChart { Type = type };
            for (int row = 1; row < table.Rows; row++)
            {
                string category = table.At(row, 0).Text?.Trim();
                chart.Categories.Add(string.IsNullOrEmpty(category) ? "项目 " + row.ToString(CultureInfo.InvariantCulture) : category);
            }

            for (int column = 1; column < table.Columns; column++)
            {
                string[] cells = Enumerable.Range(1, table.Rows - 1).Select(row => table.At(row, column).Text?.Trim() ?? "").ToArray();
                if (cells.All(string.IsNullOrWhiteSpace)) continue;

                var values = new List<double>(cells.Length);
                for (int row = 0; row < cells.Length; row++)
                {
                    if (string.IsNullOrWhiteSpace(cells[row]))
                    {
                        values.Add(0);
                        continue;
                    }

                    double value;
                    if (!TryReadNumber(cells[row], out value) || !Finite(value) || Math.Abs(value) > 1000000000000d)
                        throw new InvalidOperationException("第 " + (row + 2).ToString(CultureInfo.CurrentCulture) + " 行、第 " +
                            (column + 1).ToString(CultureInfo.CurrentCulture) + " 列不是有效数值。");
                    values.Add(value);
                }

                string name = table.At(0, column).Text?.Trim();
                chart.Series.Add(new BoardChartSeries
                {
                    Name = string.IsNullOrEmpty(name) ? "系列 " + column.ToString(CultureInfo.CurrentCulture) : name,
                    Values = values
                });
            }

            if (chart.Series.Count == 0)
                throw new InvalidOperationException("表格中没有可用的数值系列。");
            chart.Validate();
            return chart;
        }

        public string ToClipboardText()
        {
            Validate();
            var rows = new List<string> { JoinCells(new[] { "类别" }.Concat(Series.Select(item => item.Name))) };
            for (int row = 0; row < Categories.Count; row++)
                rows.Add(JoinCells(new[] { Categories[row] }.Concat(Series.Select(item => item.Values[row].ToString("R", CultureInfo.InvariantCulture)))));
            return string.Join("\r\n", rows);
        }

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Title) || Title.Length > 120 ||
                !Enum.IsDefined(typeof(BoardChartType), Type) || Categories == null || Categories.Count < 1 || Categories.Count > 50 ||
                Categories.Any(item => string.IsNullOrWhiteSpace(item) || item.Length > 120) ||
                Series == null || Series.Count < 1 || Series.Count > MaximumSeries ||
                Series.Any(item => item == null || string.IsNullOrWhiteSpace(item.Name) || item.Name.Length > 80 ||
                    item.Values == null || item.Values.Count != Categories.Count ||
                    item.Values.Any(value => !Finite(value) || Math.Abs(value) > 1000000000000d)))
                throw new InvalidOperationException("图表标题、分类或系列数据无效。");

            if (Type == BoardChartType.Pie && (Series.Count != 1 || Categories.Count > MaximumPieCategories ||
                Series[0].Values.Any(value => value < 0) || Series[0].Values.Sum() <= 0))
                throw new InvalidOperationException("饼图需要一个数值系列，最多 20 个分类，且数值不能为负数或全部为零。");
        }

        private static bool TryReadNumber(string text, out double value)
        {
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        }

        private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static string JoinCells(IEnumerable<string> cells) => string.Join("\t", cells.Select(EscapeCell));

        private static string EscapeCell(string value)
        {
            if (value.IndexOfAny(new[] { '\t', '\r', '\n', '"' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
