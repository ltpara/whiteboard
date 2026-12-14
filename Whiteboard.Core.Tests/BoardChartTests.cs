using System;
using System.IO;
using System.Linq;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.Core.Tests
{
    internal static partial class Program
    {
        private static void BoardChartsConvertValidateAndRoundTrip()
        {
            BoardTable table = BoardTable.FromClipboard(
                "类别\t一班\t二班\t空系列\r\n一年级\t10\t4\t\r\n\"二\t年级\"\t\t7\t");
            BoardChart chart = BoardChart.FromTable(table);
            Assert(chart.Categories.SequenceEqual(new[] { "一年级", "二\t年级" }) &&
                chart.Series.Count == 2 && chart.Series[0].Name == "一班" &&
                chart.Series[0].Values.SequenceEqual(new[] { 10d, 0d }) &&
                chart.Series[1].Values.SequenceEqual(new[] { 4d, 7d }),
                "Table conversion did not preserve labels, numeric values, or blank cells.");

            BoardChart clipboardRoundTrip = BoardChart.FromTable(BoardTable.FromClipboard(chart.ToClipboardText()));
            Assert(clipboardRoundTrip.Categories.SequenceEqual(chart.Categories) &&
                clipboardRoundTrip.Series.SelectMany(item => item.Values)
                    .SequenceEqual(chart.Series.SelectMany(item => item.Values)),
                "Chart data did not survive TSV editor round-trip.");

            BoardChart clone = chart.Clone();
            clone.Categories[0] = "新分类";
            clone.Series[0].Values[0] = 99;
            Assert(chart.Categories[0] == "一年级" && chart.Series[0].Values[0] == 10,
                "Cloning a chart shared mutable category or series data.");

            BoardTable invalidNumber = BoardTable.FromClipboard("类别\t人数\r\n一班\t很多");
            AssertThrows<InvalidOperationException>(() => BoardChart.FromTable(invalidNumber),
                "A nonnumeric table cell was accepted as a chart value.");

            BoardTable merged = BoardTable.FromClipboard("类别\t人数\r\n一班\t10");
            merged.Merge(0, 0, 1, 2);
            AssertThrows<InvalidOperationException>(() => BoardChart.FromTable(merged),
                "A table with merged cells was accepted for chart conversion.");

            BoardChart invalidPie = BoardChart.FromTable(
                BoardTable.FromClipboard("类别\t人数\r\n一班\t-1"));
            invalidPie.Type = BoardChartType.Pie;
            AssertThrows<InvalidOperationException>(() => invalidPie.Validate(),
                "A pie chart accepted negative values.");

            string path = NewTemporaryPath();
            try
            {
                BoardDocument document = BoardDocument.CreateNew("统计图表往返");
                BoardElement element = BoardElement.CreateChart(80, 90);
                element.Chart = chart.Clone();
                document.Pages[0].Elements.Add(element);

                var store = new BoardDocumentStore();
                store.Save(path, document);
                using (BoardDocument reopened = store.Open(path))
                {
                    BoardElement restored = reopened.Pages[0].Elements.Single(item => item.Type == BoardElementType.Chart);
                    Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion &&
                        restored.Chart.Categories.SequenceEqual(chart.Categories) &&
                        restored.Chart.Series[1].Values.SequenceEqual(new[] { 4d, 7d }),
                        "Chart data did not survive document save and reopen.");
                }
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
