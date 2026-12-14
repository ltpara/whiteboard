using System;
using System.Linq;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private BoardElement SelectedChart => !_isTeachingMode && SingleTarget?.Type == BoardElementType.Chart ? SingleTarget : null;

        private void UpdateChartPanel()
        {
            BoardElement chart = SelectedChart;
            ChartCard.Visibility = chart == null ? Visibility.Collapsed : Visibility.Visible;
            if (chart == null) return;

            string type = chart.Chart.Type == BoardChartType.Column ? "柱形图" :
                chart.Chart.Type == BoardChartType.Line ? "折线图" : "饼图";
            ChartSummary.Text = type + " · " + chart.Chart.Categories.Count + " 个分类 · " +
                chart.Chart.Series.Count + " 个系列";
            EditChartButton.IsEnabled = !chart.IsLocked && !_isPreviewMode;
        }

        private void CreateChartFromTable_Click(object sender, RoutedEventArgs e)
        {
            BoardElement tableElement = SelectedTable;
            if (tableElement == null || tableElement.IsLocked || _isPreviewMode || _isTeachingMode) return;

            BoardTable table = FindTable(tableElement)?.Data ?? tableElement.Table ?? BoardTable.FromLegacy(tableElement.Content);
            BoardChart chart;
            try { chart = BoardChart.FromTable(table); }
            catch (InvalidOperationException error) { ResourceMessage(error.Message); return; }

            var editor = new ChartEditorWindow(chart);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.ResultChart == null) return;

            BoardElement element = BoardElement.CreateChart(0, 0);
            element.Chart = editor.ResultChart;
            element.Left = FindChartLeft(tableElement, element.Width);
            element.Top = Math.Min(tableElement.Top, Math.Max(0, _document.CanvasHeight - element.Height));
            AddElement(element, "根据表格生成图表");
        }

        private double FindChartLeft(BoardElement table, double chartWidth)
        {
            double canvasWidth = _document?.CanvasWidth ?? 960;
            double right = table.Left + table.Width + 16;
            if (right + chartWidth <= canvasWidth) return right;
            double left = table.Left - chartWidth - 16;
            return left >= 0 ? left : Math.Max(0, canvasWidth - chartWidth);
        }

        private void EditChart_Click(object sender, RoutedEventArgs e)
        {
            EditChart(SelectedChart);
        }

        private void EditChart(BoardElement element)
        {
            if (element == null || element.Type != BoardElementType.Chart || element.Chart == null || element.IsLocked ||
                _isTeachingMode || _isPreviewMode) return;
            var editor = new ChartEditorWindow(element.Chart);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.ResultChart == null) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            BoardChart oldChart = element.Chart.Clone();
            BoardChart newChart = editor.ResultChart;
            _history.Execute(new UndoableCommand("编辑统计图表",
                () => SetChartState(page, elementId, newChart),
                () => SetChartState(page, elementId, oldChart)));
        }

        private static void SetChartState(BoardPage page, string elementId, BoardChart chart)
        {
            BoardElement element = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (element == null || element.Type != BoardElementType.Chart) return;
            element.Chart = chart.Clone();
        }
    }
}
