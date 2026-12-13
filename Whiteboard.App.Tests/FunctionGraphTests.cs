using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Infrastructure;
using Whiteboard.Core.Models;

namespace Whiteboard.App.Tests
{
    internal static partial class Program
    {
        private static void FunctionGraphEditorPreviewsAndValidates()
        {
            var editor = new FunctionGraphEditorWindow();
            Assert(editor.SaveGraphButton.IsEnabled && editor.FunctionPreviewHost.Children.OfType<FunctionGraphControl>().Any(),
                "Function graph editor did not render its initial live preview.");
            editor.FunctionExpressionTextBox.Text = "sin(x)";
            editor.XMinimumTextBox.Text = "-6.28";
            editor.XMaximumTextBox.Text = "6.28";
            editor.YMinimumTextBox.Text = "-1.5";
            editor.YMaximumTextBox.Text = "1.5";
            editor.XTickTextBox.Text = "1.57";
            Assert(editor.SaveGraphButton.IsEnabled && string.IsNullOrEmpty(editor.GraphErrorText.Text),
                "A valid trigonometric function and custom axis settings were rejected.");
            editor.FunctionExpressionTextBox.Text = "sin x";
            Assert(!editor.SaveGraphButton.IsEnabled && !string.IsNullOrWhiteSpace(editor.GraphErrorText.Text),
                "Malformed function syntax did not disable saving and show an error.");

            editor.FunctionExpressionTextBox.Text = "a*x^2+b*x+c";
            var editorControl = editor.FunctionPreviewHost.Children.OfType<FunctionGraphControl>().Single();
            var editorASlider = LogicalDescendants(editorControl).OfType<Slider>().Single(slider => (string)slider.Tag == "a");
            editorControl.BeginParameterAdjustment("a");
            editorASlider.Value = 2;
            editorControl.EndParameterAdjustment();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => editor.SaveGraphButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
            Assert(editor.ShowDialog() == true && editor.ResultGraph.Expression == "a*x^2+b*x+c" &&
                editor.ResultGraph.CoefficientA == 2 && editor.ResultGraph.XMinimum == -6.28 &&
                editor.ResultGraph.XTick == 1.57,
                "Function editor did not retain adjustable coefficient values.");
        }

        private static void FunctionGraphObjectsEditCopyRenderAndUndo()
        {
            var document = BoardDocument.CreateNew("函数图像课件");
            BoardPage page = document.Pages[0];
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "function-graph")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");

            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                FunctionGraphEditorWindow dialog = Application.Current.Windows.OfType<FunctionGraphEditorWindow>().LastOrDefault();
                Assert(dialog != null, "Insert function graph did not open its editor.");
                dialog.FunctionExpressionTextBox.Text = "a*x^2+b*x+c";
                dialog.XMinimumTextBox.Text = "-6.28";
                dialog.XMaximumTextBox.Text = "6.28";
                dialog.YMinimumTextBox.Text = "-1.5";
                dialog.YMaximumTextBox.Text = "1.5";
                dialog.XTickTextBox.Text = "1.57";
                dialog.SaveGraphButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "AddFunctionGraph_Click", null, new RoutedEventArgs());
            BoardElement graph = page.Elements.Single(item => item.Type == BoardElementType.FunctionGraph);
            Assert(graph.FunctionGraph.Expression == "a*x^2+b*x+c" && graph.FunctionGraph.XMinimum == -6.28 &&
                graph.FunctionGraph.XTick == 1.57, "Function insertion lost editor settings.");
            FrameworkElement visual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == graph.Id);
            Assert(visual is Border && ((Border)visual).Child is FunctionGraphControl,
                "Function graph was not rendered in the editable canvas.");
            var graphControl = (FunctionGraphControl)((Border)visual).Child;
            var graphASlider = LogicalDescendants(graphControl).OfType<Slider>().Single(slider => (string)slider.Tag == "a");
            graphControl.BeginParameterAdjustment("a");
            graphASlider.Value = 2;
            graphControl.EndParameterAdjustment();
            Assert(graph.FunctionGraph.CoefficientA == 2 &&
                Math.Abs(BoardFunctionExpression.Parse(graph.FunctionGraph.Expression).Evaluate(2, graph.FunctionGraph) - 8) < .00001,
                "Changing the quadratic a slider did not update the live curve and saved model.");
            history.Undo();
            Assert(graph.FunctionGraph.CoefficientA == 1, "Coefficient slider change was not undoable.");
            history.Redo();
            Assert(graph.FunctionGraph.CoefficientA == 2, "Coefficient slider change was not redoable.");

            Call(main, "UpdateSelectionPanel");
            var edit = (Button)main.FindName("EditCanvasTextButton");
            Assert(edit.Visibility == Visibility.Visible && (string)edit.Content == "编辑函数图像",
                "Selected function graph did not expose its edit command.");
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                FunctionGraphEditorWindow dialog = Application.Current.Windows.OfType<FunctionGraphEditorWindow>().LastOrDefault();
                Assert(dialog != null, "Editing function graph did not open its editor.");
                dialog.FunctionExpressionTextBox.Text = "x^2";
                dialog.XMinimumTextBox.Text = "-4";
                dialog.XMaximumTextBox.Text = "4";
                dialog.YMinimumTextBox.Text = "-1";
                dialog.YMaximumTextBox.Text = "16";
                dialog.SaveGraphButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }));
            Call(main, "EditCanvasText_Click", edit, new RoutedEventArgs());
            Assert(graph.FunctionGraph.Expression == "x^2" && graph.FunctionGraph.XMaximum == 4,
                "Function graph edit did not update the persisted function and bounds.");
            history.Undo();
            Assert(graph.FunctionGraph.Expression == "a*x^2+b*x+c", "Function graph editing was not undoable.");
            history.Redo();
            Assert(graph.FunctionGraph.Expression == "x^2", "Function graph editing was not redoable.");

            Call(main, "CopySelected_Click", null, new RoutedEventArgs());
            Call(main, "PasteElement_Click", null, new RoutedEventArgs());
            var graphs = page.Elements.Where(item => item.Type == BoardElementType.FunctionGraph).ToList();
            Assert(graphs.Count == 2 && graphs[0].Id != graphs[1].Id && graphs[0].FunctionGraph.Expression == "x^2" &&
                graphs[1].FunctionGraph.Expression == "x^2", "Copy/paste did not clone graph configuration independently.");
            Call(main, "RenderAll");
            byte[] pagePixels = ExportPixels(main);
            Assert(BlueCurvePixels(pagePixels) > 50, "Page PNG export omitted the function curve.");
            var bitmap = (BitmapSource)CoursewareThumbnailRenderer.Render(document, page, 960, 540);
            var thumbnailPixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
            bitmap.CopyPixels(thumbnailPixels, bitmap.PixelWidth * 4, 0);
            Assert(BlueCurvePixels(thumbnailPixels) > 50, "Courseware thumbnail omitted the function curve.");

            string path = Path.Combine(_directory, "function-graph.wboard");
            new BoardDocumentStore().Save(path, document);
            using (BoardDocument reopened = new BoardDocumentStore().Open(path))
                Assert(reopened.Pages[0].Elements.Where(item => item.Type == BoardElementType.FunctionGraph)
                    .Select(item => item.FunctionGraph.Expression).SequenceEqual(new[] { "x^2", "x^2" }),
                    "Function graph objects did not survive save/reopen.");
        }

        private static int BlueCurvePixels(byte[] pixels)
        {
            int count = 0;
            for (int i = 0; i + 3 < pixels.Length; i += 4)
                if (pixels[i] > 170 && pixels[i + 1] > 60 && pixels[i + 1] < 170 && pixels[i + 2] < 110 && pixels[i + 3] > 0)
                    count++;
            return count;
        }
    }
}