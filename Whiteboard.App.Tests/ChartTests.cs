using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void ChartsCreateEditCopyRenderAndPersist()
        {
            var document = BoardDocument.CreateNew("统计图表编辑验收");
            BoardPage page = document.Pages[0];
            BoardElement table = BoardElement.CreateTable(60, 80);
            table.Content = "类别|一班|二班\r\n一年级|10|4\r\n二年级|6|8";
            page.Elements.Add(table);
            MainWindow main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "charts")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");

            Call(main, "SelectOnly", table.Id);
            Call(main, "UpdateSelectionPanel");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                ChartEditorWindow dialog = Application.Current.Windows.OfType<ChartEditorWindow>().LastOrDefault();
                Assert(dialog != null && dialog.SaveChartButton.IsEnabled &&
                    dialog.ChartPreviewHost.Children.OfType<BoardChartView>().Any(),
                    "Table conversion did not open a valid editor with a live chart preview.");
                dialog.ChartTitleTextBox.Text = "班级统计";
                dialog.ChartDataTextBox.Text = "类别\t一班\t二班\r\n一年级\t10\t4\r\n二年级\t6\t8";
                dialog.ChartDataTextBox.Text = "类别\t一班\r\n一年级\t不是数值";
                Assert(!dialog.SaveChartButton.IsEnabled && !string.IsNullOrWhiteSpace(dialog.ChartErrorText.Text),
                    "Invalid chart data did not disable saving and show a validation message.");
                dialog.ChartDataTextBox.Text = "类别\t一班\t二班\r\n一年级\t10\t4\r\n二年级\t6\t8";
                dialog.SaveChartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "CreateChartFromTable_Click", main.FindName("CreateChartFromTableButton"), new RoutedEventArgs());

            BoardElement chart = page.Elements.Single(item => item.Type == BoardElementType.Chart);
            Assert(chart.Chart.Title == "班级统计" && chart.Chart.Categories.Count == 2 &&
                chart.Chart.Series[0].Values.SequenceEqual(new[] { 10d, 6d }),
                "Creating a chart from a selected table lost its data or title.");
            FrameworkElement chartVisual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == chart.Id);
            Assert(chartVisual is BoardChartView, "The chart was not rendered as an editable canvas object.");
            string originalPreviewKey = (string)Call(main, "GetPagePreviewKey", page);
            byte[] originalPagePixels = ExportPixels(main);
            byte[] originalThumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(
                document, page, 960, 540));

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                ChartEditorWindow dialog = Application.Current.Windows.OfType<ChartEditorWindow>().LastOrDefault();
                Assert(dialog != null, "Editing a chart did not open the chart editor.");
                dialog.ChartTitleTextBox.Text = "期末统计";
                dialog.ChartDataTextBox.Text = "类别\t一班\t二班\r\n一年级\t12\t5\r\n二年级\t3\t11";
                dialog.SaveChartButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "EditChart", chart);
            string editedPreviewKey = (string)Call(main, "GetPagePreviewKey", page);
            byte[] editedPagePixels = ExportPixels(main);
            byte[] editedThumbnailPixels = CopyPixels((BitmapSource)CoursewareThumbnailRenderer.Render(
                document, page, 960, 540));
            Assert(chart.Chart.Title == "期末统计" && chart.Chart.Series[0].Values[0] == 12 &&
                editedPreviewKey != originalPreviewKey && !editedPagePixels.SequenceEqual(originalPagePixels) &&
                !editedThumbnailPixels.SequenceEqual(originalThumbnailPixels),
                "Editing chart data did not refresh the canvas, PNG, or page thumbnail.");

            history.Undo();
            Assert(chart.Chart.Title == "班级统计" && chart.Chart.Series[0].Values[0] == 10 &&
                (string)Call(main, "GetPagePreviewKey", page) == originalPreviewKey,
                "Chart editing did not undo its data or refresh the thumbnail cache key.");
            history.Redo();
            Assert(chart.Chart.Title == "期末统计" && chart.Chart.Series[0].Values[0] == 12 &&
                (string)Call(main, "GetPagePreviewKey", page) == editedPreviewKey,
                "Chart editing did not redo its data or refresh the thumbnail cache key.");

            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            BoardElement[] charts = page.Elements.Where(item => item.Type == BoardElementType.Chart).ToArray();
            Assert(charts.Length == 2 && charts[0].Id != charts[1].Id &&
                !ReferenceEquals(charts[0].Chart, charts[1].Chart) &&
                !ReferenceEquals(charts[0].Chart.Series[0].Values, charts[1].Chart.Series[0].Values),
                "Copy and paste did not create an independent chart object.");
            charts[1].Chart.Series[0].Values[0] = 99;
            Assert(charts[0].Chart.Series[0].Values[0] == 12,
                "Changing a copied chart modified the original chart.");

            Call(main, "RenderAll");
            Assert(!ExportPixels(main).SequenceEqual(originalPagePixels), "PNG export omitted chart objects.");
            BitmapSource thumbnail = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            Assert(!CopyPixels(thumbnail).SequenceEqual(originalThumbnailPixels),
                "Courseware thumbnail omitted chart objects.");

            string path = Path.Combine(_directory, "charts.wboard");
            var store = new BoardDocumentStore();
            store.Save(path, document);
            using (BoardDocument reopened = store.Open(path))
            {
                BoardElement[] restored = reopened.Pages[0].Elements.Where(item => item.Type == BoardElementType.Chart).ToArray();
                Assert(reopened.SchemaVersion == BoardDocument.CurrentSchemaVersion && restored.Length == 2 &&
                    restored[0].Chart.Title == "期末统计" && restored[0].Chart.Series[0].Values[0] == 12 &&
                    restored[1].Chart.Series[0].Values[0] == 99,
                    "Chart objects did not survive document save and reopen.");
            }
        }
    }
}
