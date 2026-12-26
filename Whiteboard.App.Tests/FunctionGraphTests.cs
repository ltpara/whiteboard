using System;
using System.Collections.Generic;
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

            var hiddenGridDraft = new BoardFunctionGraph { Expression = "x^2", ShowGrid = false, ShowAxisTicks = false };
            var editor2 = new FunctionGraphEditorWindow(hiddenGridDraft);
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
                new Action(() => editor2.SaveGraphButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))));
            Assert(editor2.ShowDialog() == true && !editor2.ResultGraph.ShowGrid && !editor2.ResultGraph.ShowAxisTicks,
                "Function editor reset ShowGrid/ShowAxisTicks back to true.");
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

        private static void FunctionToolHandwritingPrintedPlotSlidersAndBoardIntegration()
        {
            var document = BoardDocument.CreateNew("函数工具端到端测试");
            BoardPage page = document.Pages[0];
            var main = CreateWindow(document, new RecoveryStore(Path.Combine(_directory, "function-tool-e2e")),
                () => MessageBoxResult.Cancel);
            CommandHistory history = Get<CommandHistory>(main, "_history");

            // ① Verify entry points exist in both Prep Mode (including top hero button) and Teaching Mode
            Assert(main.FindName("HeroFunctionToolButton") is Button, "Prep top toolbar missing HeroFunctionToolButton.");
            Assert(main.FindName("OpenFunctionToolButton") is Button, "Prep subject tools missing OpenFunctionToolButton.");
            Assert(main.FindName("QuickPanelFunctionToolButton") is Button, "Prep quick panel missing QuickPanelFunctionToolButton.");
            Assert(main.FindName("TeachingFunctionTool") is Button, "Teaching mode toolbox missing TeachingFunctionTool.");

            var toolWindow = new FunctionToolWindow();
            FunctionGraph.Wpf.FunctionToolWorkspace ws = toolWindow.ToolWorkspace;

            // ②-A Linear function: noisy handwriting -> auto-recognized printed formula AND immediately auto-plotted!
            var linRes = ws.RecognizeFromRawHypotheses(new[] { "y 二 2× 十 1" });
            Assert(linRes.Success && ws.CurrentRecognizedCandidate.PrintedFormula == "y = 2x + 1",
                "Linear handwriting normalization failed.");
            Assert(ws.ActiveCurve != null &&
                   ws.ActiveCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Linear &&
                   ws.PlotCanvas.Curves.Count == 1,
                "Handwriting recognition did not immediately auto-plot Linear curve.");
            var linCurve = ws.ClickPrintedFormulaToPlot();
            Assert(linCurve != null && linCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Linear,
                "Clicking printed linear formula did not plot a Linear curve.");
            Assert(ws.PlotCanvas.Curves.Count == 1,
                "Plotting a new Linear curve should replace any initial/previous curve.");
            ws.SetActiveParameter("k", -1.5);
            ws.SetActiveParameter("b", 3.0);
            Assert(Math.Abs(ws.ActiveCurve.GetParam("k") + 1.5) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("b") - 3.0) < 1e-6,
                "Linear parameter adjustment (k, b) did not update active curve.");

            // Direct curve-dragging reverse-sync test on Linear: shift line up by +1.0 and tilt slope to k=2
            ws.PlotCanvas.IsCurveEditMode = true;
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.LinearIntercept, 0, 3.0, 0, 4.0),
                "Linear intercept drag did not update curve.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("b") - 4.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = −1.5x + 4",
                "Linear intercept drag did not reverse-sync printed formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.LinearSlope, 2.0, 1.0, 2.0, 8.0),
                "Linear slope drag did not update curve.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("k") - 2.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 2x + 4",
                "Linear slope drag did not reverse-sync printed formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            // Dragging Linear curve body directly on right wing (x=2) must also tilt slope coefficient k!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 2.0, 8.0, 2.0, 10.0),
                "Linear wing CurveBody drag did not update slope k.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("k") - 3.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 3x + 4",
                "Linear wing CurveBody drag did not change x-coefficient k: " + ws.CurrentRecognizedCandidate?.PrintedFormula);

            // ②-B Quadratic function with spatial superscript stroke hint -> click to plot -> adjust a, b, c
            var strokeX1 = new FunctionGraph.Core.Models.HandwritingStroke2D(new[]
            {
                new FunctionGraph.Core.Models.HandwritingPoint2D(100, 100),
                new FunctionGraph.Core.Models.HandwritingPoint2D(150, 160)
            });
            var strokeX2 = new FunctionGraph.Core.Models.HandwritingStroke2D(new[]
            {
                new FunctionGraph.Core.Models.HandwritingPoint2D(150, 100),
                new FunctionGraph.Core.Models.HandwritingPoint2D(100, 160)
            });
            var strokeSup2 = new FunctionGraph.Core.Models.HandwritingStroke2D(new[]
            {
                new FunctionGraph.Core.Models.HandwritingPoint2D(158, 76),
                new FunctionGraph.Core.Models.HandwritingPoint2D(184, 76),
                new FunctionGraph.Core.Models.HandwritingPoint2D(160, 106),
                new FunctionGraph.Core.Models.HandwritingPoint2D(184, 106)
            });
            var quadRes = ws.RecognizeFromRawHypotheses(new[] { "y = x2 - 2x - 3" }, new[] { strokeX1, strokeX2, strokeSup2 });
            Assert(quadRes.Success && ws.CurrentRecognizedCandidate.PrintedFormula == "y = x² − 2x − 3",
                "Quadratic superscript handwriting normalization failed: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            var quadCurve = ws.ClickPrintedFormulaToPlot();
            Assert(quadCurve != null && quadCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Quadratic,
                "Clicking printed quadratic formula did not plot a Quadratic curve.");
            Assert(ws.PlotCanvas.Curves.Count == 1,
                "Plotting a new Quadratic curve should replace the previous Linear curve.");
            ws.SetActiveParameter("a", -0.5);
            ws.SetActiveParameter("c", 2.0);
            Assert(Math.Abs(ws.ActiveCurve.GetParam("a") + 0.5) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("c") - 2.0) < 1e-6,
                "Quadratic parameter adjustment (a, b, c) did not update active curve.");

            // Direct curve-dragging reverse-sync test on Quadratic: translate vertex of y = x^2 to (1, 2) -> y = x^2 - 2x + 3
            ws.LoadFormula("y = x^2", autoPlot: true);
            Assert(ws.PlotCanvas.Curves.Count == 1, "LoadFormula should replace previous curve.");
            ws.PlotCanvas.IsCurveEditMode = true;
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticVertex, 0, 0, 1.0, 2.0),
                "Quadratic vertex drag did not update curve.");
            Assert(ws.CurrentRecognizedCandidate.PrintedFormula == "y = x² − 2x + 3",
                "Quadratic vertex drag did not reverse-sync formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            // Drag opening arm at x=2 (dx=1 from vx=1) from y=3 to y=4 -> a = (4-2)/1^2 = 2, vertex stays at (1, 2) -> y = 2x^2 - 4x + 4
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticOpening, 2.0, 3.0, 2.0, 4.0),
                "Quadratic opening drag did not update curve.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("a") - 2.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 2x² − 4x + 4",
                "Quadratic opening drag did not reverse-sync formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            // Dragging Quadratic curve body directly on right arm (x=3, dx=2 from vx=1) must also adjust x^2 coefficient a!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 3.0, 10.0, 3.0, 6.0),
                "Quadratic arm CurveBody drag did not update opening a.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("a") - 1.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = x² − 2x + 3",
                "Quadratic arm CurveBody drag did not change x^2 coefficient a: " + ws.CurrentRecognizedCandidate?.PrintedFormula);

            // Re-grabbing the opening handle must keep working as a grows. Previously its
            // 0.8-unit minimum offset moved the handle above the plot around a=14.
            var highQuadratic = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildQuadraticCurve(1.0, 0.0, 0.0);
            var highQuadraticViewport = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildRecommendedViewport(highQuadratic);
            var highQuadraticPlot = new FunctionGraph.Wpf.FunctionPlotCanvas();
            highQuadraticPlot.SetCurves(new[] { highQuadratic }, highQuadratic.Id);
            highQuadraticPlot.Viewport = highQuadraticViewport;
            highQuadraticPlot.IsCurveEditMode = true;

            foreach (double targetA in new[] { 2.5, 6.3, 14.0, 20.0, 50.0 })
            {
                var openingHandle = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(
                        highQuadratic, highQuadraticViewport)
                    .Single(handle => handle.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticOpening);
                Assert(openingHandle.X >= highQuadraticViewport.XMin && openingHandle.X <= highQuadraticViewport.XMax &&
                       openingHandle.Y >= highQuadraticViewport.YMin && openingHandle.Y <= highQuadraticViewport.YMax,
                    "Quadratic opening handle disappeared from the viewport at a=" + highQuadratic.GetParam("a"));

                double vertexX = -highQuadratic.GetParam("b") / (2.0 * highQuadratic.GetParam("a"));
                double handleOffset = openingHandle.X - vertexX;
                double targetY = targetA * handleOffset * handleOffset;
                Assert(targetY >= highQuadraticViewport.YMin && targetY <= highQuadraticViewport.YMax,
                    "Quadratic test drag target unexpectedly left the viewport at a=" + targetA);
                Assert(highQuadraticPlot.DragActiveCurve(
                        FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticOpening,
                        openingHandle.X, openingHandle.Y,
                        openingHandle.X, targetY),
                    "Quadratic opening handle could not drag to a=" + targetA);
                Assert(Math.Abs(highQuadratic.GetParam("a") - targetA) < 0.051,
                    "Quadratic opening drag did not reach a=" + targetA + ". Actual=" + highQuadratic.GetParam("a") +
                    ", handleX=" + openingHandle.X + ", handleY=" + openingHandle.Y + ", targetY=" + targetY);
            }
            var finalOpeningHandle = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(
                    highQuadratic, highQuadraticViewport)
                .Single(handle => handle.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticOpening);
            Assert(finalOpeningHandle.X >= highQuadraticViewport.XMin && finalOpeningHandle.X <= highQuadraticViewport.XMax &&
                   finalOpeningHandle.Y >= highQuadraticViewport.YMin && finalOpeningHandle.Y <= highQuadraticViewport.YMax,
                "Quadratic opening handle disappeared from the viewport at a=50.");

            var downwardQuadratic = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildQuadraticCurve(-50.0, 0.0, 0.0);
            var downwardViewport = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildRecommendedViewport(downwardQuadratic);
            var downwardOpeningHandle = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(
                    downwardQuadratic, downwardViewport)
                .Single(handle => handle.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.QuadraticOpening);
            Assert(downwardOpeningHandle.X >= downwardViewport.XMin && downwardOpeningHandle.X <= downwardViewport.XMax &&
                   downwardOpeningHandle.Y >= downwardViewport.YMin && downwardOpeningHandle.Y <= downwardViewport.YMax,
                "Downward-opening quadratic control handle disappeared from the viewport at a=-50.");

            // Direct curve-dragging & term-matching parameter tests on Cubic polynomials:
            // (1) 2-term cubic y = x^3 + 1 must expose ONLY 2 parameters (a, d) and ONLY 2 handles (d, a)!
            ws.LoadFormula("y = x^3 + 1", autoPlot: true);
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.IsParameterizedCubic(ws.ActiveCurve) &&
                   ws.ActiveCurve.Parameters.Count == 2 &&
                   ws.ActiveCurve.Parameters.Select(p => p.Name).SequenceEqual(new[] { "a", "d" }),
                "2-term cubic y = x^3 + 1 should expose ONLY 2 parameters (a, d), got: " +
                string.Join(",", ws.ActiveCurve.Parameters.Select(p => p.Name)));
            var twoTermHandles = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(ws.ActiveCurve, ws.PlotCanvas.Viewport);
            Assert(twoTermHandles.Count == 2 &&
                   twoTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.GeneralIntercept) &&
                   twoTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.GeneralScale),
                "2-term cubic y = x^3 + 1 should expose only d and a handles.");

            // (2) 3-term cubic y = x^3 + x^2 + 1 exposes ONLY 3 parameters (a, b, d) and 3 handles (d, b, a):
            ws.LoadFormula("y = x^3 + x^2 + 1", autoPlot: true);
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.IsParameterizedCubic(ws.ActiveCurve) &&
                   ws.ActiveCurve.Parameters.Count == 3 &&
                   ws.ActiveCurve.Parameters.Select(p => p.Name).SequenceEqual(new[] { "a", "b", "d" }),
                "3-term cubic y = x^3 + x^2 + 1 should expose ONLY 3 parameters (a, b, d), got: " +
                string.Join(",", ws.ActiveCurve.Parameters.Select(p => p.Name)));
            var cubicHandles = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(ws.ActiveCurve, ws.PlotCanvas.Viewport);
            Assert(cubicHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.GeneralIntercept) &&
                   cubicHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.CubicQuadratic) &&
                   cubicHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.GeneralScale),
                "3-term cubic curve did not expose d, quadratic-b, and cubic-a control handles.");

            ws.PlotCanvas.IsCurveEditMode = true;
            // Center vertical drag -> d = 2.5
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 0, 1.0, 0, 2.5),
                "Cubic center vertical drag did not update constant d.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("d") - 2.5) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = x³ + x² + 2.5",
                "Cubic center vertical drag did not reverse-sync formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);

            // Inner shoulder drag at x=0.8 -> directly updates x^2 coefficient b!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 0.8, 3.652, 0.8, 4.932),
                "Cubic shoulder drag did not update x^2 coefficient b.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("b") - 3.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = x³ + 3x² + 2.5",
                "Cubic shoulder drag did not change x^2 coefficient b: " + ws.CurrentRecognizedCandidate?.PrintedFormula);

            // Explicit CubicQuadratic handle drag at x=1.0 -> b = 1.0
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CubicQuadratic, 1.0, 6.5, 1.0, 4.5),
                "CubicQuadratic handle drag did not update b.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("b") - 1.0) < 1e-6,
                "CubicQuadratic handle drag did not set b=1: got " + ws.ActiveCurve.GetParam("b"));

            // Outer wing drag at x=-2.0 -> directly updates x^3 coefficient a!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, -2.0, -1.5, -2.0, -9.5),
                "Cubic outer wing drag did not update leading x^3 coefficient a.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("a") - 2.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 2x³ + x² + 2.5",
                "Cubic outer wing drag did not change x^3 coefficient a: " + ws.CurrentRecognizedCandidate?.PrintedFormula);

            ws.ActiveCurve.ResetParameters();
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve) == "y = x³ + x² + 1",
                "Resetting 3-term cubic parameters did not restore original formula.");

            // (3) 4-term cubic y = x^3 + x^2 + x + 1 exposes 4 parameters (a, b, c, d), 4 handles, and supports 2D rigid translation updating b, c, d together!
            ws.LoadFormula("y = x^3 + x^2 + x + 1", autoPlot: true);
            Assert(ws.ActiveCurve.Parameters.Count == 4, "4-term cubic should expose all 4 parameters (a, b, c, d).");
            var fourTermHandles = FunctionGraph.Core.MathEngine.FunctionCurveDragEngine.GetControlHandles(ws.ActiveCurve, ws.PlotCanvas.Viewport);
            Assert(fourTermHandles.Count == 4 &&
                   fourTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.CubicTranslate) &&
                   fourTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.CubicQuadratic) &&
                   fourTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.CubicLinear) &&
                   fourTermHandles.Any(h => h.Kind == FunctionGraph.Core.MathEngine.CurveDragHandleKind.GeneralScale),
                "4-term cubic curve should expose all 4 control handles (translate, b, c, a), got: " +
                string.Join(",", fourTermHandles.Select(h => h.Kind.ToString())));
            ws.PlotCanvas.IsCurveEditMode = true;
            // Shift right dx=+1.0, up dy=+1.0: f(x-1)+1 = (x-1)^3 + (x-1)^2 + (x-1) + 2 = x^3 - 2x^2 + 2x + 1
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 0, 1.0, 1.0, 2.0),
                "4-term cubic 2D translation did not update curve.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("a") - 1.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("b") + 2.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("c") - 2.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("d") - 1.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = x³ − 2x² + 2x + 1",
                "4-term cubic 2D translation did not reverse-sync b, c, d: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            ws.ActiveCurve.ResetParameters();
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve) == "y = x³ + x² + x + 1",
                "Resetting 4-term cubic parameters did not restore original formula.");

            // Non-cubic general function (y = x^4 + 1) drag + reset restores InitialTemplateExpression
            ws.LoadFormula("y = x^4 + 1", autoPlot: true);
            ws.PlotCanvas.IsCurveEditMode = true;
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, 0, 1.0, 0, 3.0),
                "Quartic general center drag did not update constant.");
            Assert(ws.CurrentRecognizedCandidate.PrintedFormula == "y = x⁴ + 3",
                "Quartic general center drag did not reverse-sync formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            ws.ActiveCurve.ResetParameters();
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve) == "y = x⁴ + 1",
                "Resetting non-cubic general curve did not restore InitialTemplateExpression.");

            // ②-C Trigonometric function -> click to plot -> adjust A, w, p, k
            var trigRes = ws.RecognizeFromRawHypotheses(new[] { "y 二 2 5in x 十 1" });
            Assert(trigRes.Success && ws.CurrentRecognizedCandidate.PrintedFormula == "y = 2sin(x) + 1",
                "Trigonometric handwriting normalization failed: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            var trigCurve = ws.ClickPrintedFormulaToPlot();
            Assert(trigCurve != null && trigCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Trigonometric,
                "Clicking printed trig formula did not plot a Trigonometric curve.");
            Assert(ws.PlotCanvas.Curves.Count == 1,
                "Plotting a new Trigonometric curve should replace the previous curve.");
            // Direct curve-dragging reverse-sync test on Trig: drag amplitude crest from y=3 to y=4 (k=1 -> A=3)
            ws.PlotCanvas.IsCurveEditMode = true;
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.TrigAmplitude, Math.PI / 2.0, 3.0, Math.PI / 2.0, 4.0),
                "Trig amplitude drag did not update curve.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("A") - 3.0) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 3sin(x) + 1",
                "Trig amplitude drag did not reverse-sync formula: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            // Dragging Trig curve body near crest must directly adjust amplitude coefficient A!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.CurveBody, Math.PI / 2.0, 4.0, Math.PI / 2.0, 2.5),
                "Trig crest CurveBody drag did not update amplitude A.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("A") - 1.5) < 1e-6 &&
                   ws.CurrentRecognizedCandidate.PrintedFormula == "y = 1.5sin(x) + 1",
                "Trig crest CurveBody drag did not change A: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            // Dragging Trig frequency handle compresses period and increases x-coefficient ω!
            Assert(ws.PlotCanvas.DragActiveCurve(FunctionGraph.Core.MathEngine.CurveDragHandleKind.TrigFrequency, Math.PI, 1.0, Math.PI * 0.75, 1.0),
                "Trig frequency handle drag did not update ω.");
            Assert(Math.Abs(ws.ActiveCurve.GetParam("w") - 2.0) < 1e-6,
                "Trig frequency handle drag did not set ω=2: got " + ws.ActiveCurve.GetParam("w"));
            ws.PlotCanvas.IsCurveEditMode = false;
            ws.SetActiveParameter("A", 3.0);
            ws.SetActiveParameter("w", 2.0);
            ws.SetActiveParameter("p", Math.PI / 2.0);
            ws.SetActiveParameter("k", -0.5);
            Assert(Math.Abs(ws.ActiveCurve.GetParam("A") - 3.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("w") - 2.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("p") - Math.PI / 2.0) < 1e-6 &&
                   Math.Abs(ws.ActiveCurve.GetParam("k") + 0.5) < 1e-6,
                "Trigonometric parameter adjustment (A, w, p, k) did not update active curve.");
            string trigPrintedWithPi = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve);
            Assert(trigPrintedWithPi.Contains("π/2"),
                "Trigonometric printed formula did not format π/2 cleanly: " + trigPrintedWithPi);
            TextBlock mathInsightText = Get<TextBlock>(ws, "_mathInsightText");
            Assert(mathInsightText != null && mathInsightText.Text.Contains("初相 φ = π/2"),
                "Trigonometric insight summary did not format phase φ as π/2: " + mathInsightText?.Text);

            // Verify tightened π tolerance (0.006): 0.5 / 0.8 / 1.6 must stay decimal, while 0.79 / 1.57 / π still format as π multiples
            foreach (double nonPi in new[] { 0.5, 0.8, 1.6 })
            {
                ws.SetActiveParameter("p", nonPi);
                string decPrinted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve);
                Assert(!decPrinted.Contains("π"),
                    $"Slider phase {nonPi} was falsely snapped to π in printed formula: {decPrinted}");
            }
            ws.SetActiveParameter("p", 0.79);
            Assert(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(ws.ActiveCurve).Contains("π/4"),
                "Rounded π/4 (0.79) should still format as π/4.");
            ws.SetActiveParameter("p", Math.PI / 2.0);

            const string tinyScientificTrigSource = "sin(1e-300*x)+cos(1e-300*x)";
            ws.LoadFormula(tinyScientificTrigSource, autoPlot: true);
            string tinyScientificTrigPrinted = ws.CurrentRecognizedCandidate.PrintedFormula;
            Assert(FunctionGraph.Core.MathEngine.MathFunctionExpression.TryParse(tinyScientificTrigPrinted, out _),
                "The printed tiny scientific-notation formula could not be parsed again.");
            ws.LoadFormula("y = x + 1", autoPlot: true);
            Call(ws, "RebuildHistoryPopup");
            StackPanel historyPanel = Get<StackPanel>(ws, "_historyListPanel");
            Button tinyScientificHistoryButton = historyPanel.Children.OfType<Button>().SingleOrDefault(button =>
                string.Equals(button.Content as string, tinyScientificTrigPrinted, StringComparison.Ordinal));
            Assert(tinyScientificHistoryButton != null,
                "The tiny scientific-notation formula was missing from formula history.");
            tinyScientificHistoryButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(ws.ActiveCurve.TemplateExpression == tinyScientificTrigSource &&
                   Math.Abs(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.EvaluateCurve(ws.ActiveCurve, 1.25) -
                            FunctionGraph.Core.MathEngine.MathFunctionExpression.Parse(tinyScientificTrigSource).Evaluate(1.25)) < 1e-12,
                "Reloading a scientific-notation formula from history changed or lost its original curve.");

            // ②-D Verify exact formula loading, MathPrintedFormulaView non-numeric exponents, and large-span zoom
            ws.LoadFormula("y = 2 × x", autoPlot: true);
            Assert(ws.ActiveCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Linear &&
                   Math.Abs(ws.ActiveCurve.GetParam("k") - 2.0) < 1e-6,
                "Exact formula with multiplication symbol '×' was corrupted: " + ws.CurrentRecognizedCandidate?.PrintedFormula);
            ws.LoadFormula("y = | x - 1 |", autoPlot: true);
            Assert(ws.ActiveCurve.Family == FunctionGraph.Core.Models.FunctionFamily.General &&
                   Math.Abs(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.EvaluateCurve(ws.ActiveCurve, -2.0) - 3.0) < 1e-6,
                "Exact formula with spaced pipe absolute value was corrupted.");
            ws.LoadFormula("y = 1000sin(x)", autoPlot: true);
            double largeSpanBefore = ws.PlotCanvas.Viewport.YMax - ws.PlotCanvas.Viewport.YMin;
            ws.PlotCanvas.ZoomBy(1.2);
            double largeSpanAfter = ws.PlotCanvas.Viewport.YMax - ws.PlotCanvas.Viewport.YMin;
            Assert(largeSpanAfter > largeSpanBefore * 1.1,
                $"Zooming out on large-amplitude curve collapsed span from {largeSpanBefore} to {largeSpanAfter}.");

            var formulaView = new FunctionGraph.Wpf.MathPrintedFormulaView { Formula = "y = 2^x" };
            var tb = (TextBlock)formulaView.Content;
            string renderedText = string.Concat(tb.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
            Assert(renderedText == "y = 2x", "MathPrintedFormulaView duplicated exponent character for 2^x: " + renderedText);
            formulaView.Formula = "y = e^(−x)";
            renderedText = string.Concat(tb.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
            Assert(renderedText == "y = e−x", "MathPrintedFormulaView failed parenthesized exponent for e^(−x): " + renderedText);

            formulaView.Formula = "y = x^sin(x)";
            var exponentRuns = tb.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
            renderedText = string.Concat(exponentRuns.Select(r => r.Text));
            var functionExponentRun = exponentRuns.SingleOrDefault(r => r.Text == "sin(x)");
            Assert(renderedText == "y = xsin(x)" && functionExponentRun != null &&
                   functionExponentRun.BaselineAlignment == BaselineAlignment.Superscript &&
                   functionExponentRun.FontSize < formulaView.FormulaFontSize,
                "MathPrintedFormulaView did not render the complete function call as a raised, smaller exponent: " + renderedText);

            formulaView.Formula = "y = e^−(x + 1)";
            var signedParenRuns = tb.Inlines.OfType<System.Windows.Documents.Run>().ToArray();
            renderedText = string.Concat(signedParenRuns.Select(r => r.Text));
            var signedParenExpRun = signedParenRuns.SingleOrDefault(r => r.Text == "−(x + 1)");
            Assert(renderedText == "y = e−(x + 1)" && signedParenExpRun != null &&
                   signedParenExpRun.BaselineAlignment == BaselineAlignment.Superscript &&
                   signedParenExpRun.FontSize < formulaView.FormulaFontSize,
                "MathPrintedFormulaView did not render the full signed parenthesized exponent as superscript: " + renderedText);

            var negBaseSumCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x + a^2");
            negBaseSumCurve.SetParam("a", -2);
            string negBaseSumFormatted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(negBaseSumCurve);
            Assert(negBaseSumFormatted == "y = x + (−2)²",
                "General parameter formatting dropped parentheses before exponent in x + a^2: " + negBaseSumFormatted);

            var negBasePowCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = a^x");
            negBasePowCurve.SetParam("a", -2);
            string negBasePowFormatted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(negBasePowCurve);
            Assert(negBasePowFormatted == "y = (−2)^x",
                "General parameter formatting dropped parentheses for negative base in a^x: " + negBasePowFormatted);

            var negUnitSubCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x - a(x+1)");
            negUnitSubCurve.SetParam("a", -1);
            string negUnitSubFormatted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(negUnitSubCurve);
            Assert(negUnitSubFormatted == "y = x + (x + 1)",
                "General parameter formatting emitted malformed double signs in x - a(x+1): " + negUnitSubFormatted);

            var negUnitAddCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x + a(x+1)");
            negUnitAddCurve.SetParam("a", -1);
            string negUnitAddFormatted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(negUnitAddCurve);
            Assert(negUnitAddFormatted == "y = x − (x + 1)",
                "General parameter formatting emitted malformed double signs in x + a(x+1): " + negUnitAddFormatted);

            // Reload trig curve for subsequent whiteboard insertion checks
            ws.LoadFormula("y = 3sin(x + pi/2) + 1", autoPlot: true);

            // ③ Insert interactive trigonometric curve onto whiteboard canvas & test on-canvas sliders, zoom, grid/ticks toggles + Undo/Redo + .wboard persistence
            BoardElement inserted = main.InsertFunctionCurveToBoard(ws.ActiveCurve.Clone());
            Assert(inserted != null && !string.IsNullOrWhiteSpace(inserted.FunctionGraph.CurveStateJson),
                "Inserting FunctionCurveState to whiteboard did not persist CurveStateJson.");
            Assert(inserted.FunctionGraph.ShowGrid && inserted.FunctionGraph.ShowAxisTicks,
                "Newly inserted BoardFunctionGraph should default to ShowGrid=true and ShowAxisTicks=true.");

            FrameworkElement visual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == inserted.Id);
            var graphControl = (FunctionGraphControl)((Border)visual).Child;
            var ampSlider = LogicalDescendants(graphControl).OfType<Slider>().Single(s => (string)s.Tag == "A");
            graphControl.BeginParameterAdjustment("A");
            ampSlider.Value = 4.0;
            graphControl.EndParameterAdjustment();
            var updatedState = FunctionGraph.Core.Models.FunctionCurveState.FromJson(inserted.FunctionGraph.CurveStateJson);
            Assert(updatedState != null && Math.Abs(updatedState.GetParam("A") - 4.0) < 1e-6,
                "On-canvas trigonometric amplitude slider did not update CurveStateJson.");
            history.Undo();
            var undoneState = FunctionGraph.Core.Models.FunctionCurveState.FromJson(inserted.FunctionGraph.CurveStateJson);
            Assert(undoneState != null && Math.Abs(undoneState.GetParam("A") - 3.0) < 1e-6,
                "Undo did not restore previous CurveStateJson amplitude.");
            history.Redo();
            var redoneState = FunctionGraph.Core.Models.FunctionCurveState.FromJson(inserted.FunctionGraph.CurveStateJson);
            Assert(redoneState != null && Math.Abs(redoneState.GetParam("A") - 4.0) < 1e-6,
                "Redo did not re-apply CurveStateJson amplitude.");

            // On-canvas zoom in/out/reset and Grid / AxisTicks toggles + Undo/Redo
            double initialSpanX = inserted.FunctionGraph.XMaximum - inserted.FunctionGraph.XMinimum;
            graphControl.ZoomBy(0.8);
            double zoomedInSpanX = inserted.FunctionGraph.XMaximum - inserted.FunctionGraph.XMinimum;
            Assert(zoomedInSpanX < initialSpanX * 0.9,
                "On-canvas ZoomBy(0.8) did not zoom in coordinate span.");
            graphControl.ZoomBy(1.5);
            double zoomedOutSpanX = inserted.FunctionGraph.XMaximum - inserted.FunctionGraph.XMinimum;
            Assert(zoomedOutSpanX > zoomedInSpanX * 1.2,
                "On-canvas ZoomBy(1.5) did not zoom out coordinate span.");
            graphControl.ToggleGrid();
            Assert(!inserted.FunctionGraph.ShowGrid, "On-canvas ToggleGrid did not turn off grid.");
            graphControl.ToggleAxisTicks();
            Assert(!inserted.FunctionGraph.ShowAxisTicks, "On-canvas ToggleAxisTicks did not turn off axis ticks.");
            history.Undo();
            Assert(inserted.FunctionGraph.ShowAxisTicks, "Undo did not restore ShowAxisTicks.");
            history.Redo();
            Assert(!inserted.FunctionGraph.ShowAxisTicks, "Redo did not re-apply ShowAxisTicks.");

            // Re-fetch live visual after Undo/Redo RenderAll and test selected-only bottom Seewo toolbar (编辑 / 置顶 / 克隆 / 删除)
            visual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == inserted.Id);
            graphControl = (FunctionGraphControl)((Border)visual).Child;
            Assert(graphControl.IsActionToolbarVisible,
                "Selected FunctionGraphControl should show its bottom action toolbar.");
            Call(main, "SelectOnly", (object)null);
            Call(main, "UpdateElementSelectionVisuals");
            Assert(!graphControl.IsActionToolbarVisible,
                "Unselected FunctionGraphControl must hide its bottom action toolbar.");
            Call(main, "SelectOnly", inserted.Id);
            Call(main, "UpdateElementSelectionVisuals");
            Assert(graphControl.IsActionToolbarVisible,
                "Re-selected FunctionGraphControl must show its bottom action toolbar.");

            var cloneBtn = LogicalDescendants(graphControl).OfType<Button>().Single(b => (b.Tag as string) == "ActionClone");
            cloneBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(page.Elements.Count(el => el.Type == BoardElementType.FunctionGraph) == 2,
                "Clicking FunctionGraph toolbar Clone button did not duplicate the function graph.");
            BoardElement clonedGraph = page.Elements.Last(el => el.Type == BoardElementType.FunctionGraph);
            FrameworkElement clonedVisual = Get<Canvas>(main, "BoardCanvas").Children.OfType<FrameworkElement>()
                .Single(item => item.Tag as string == clonedGraph.Id);
            var clonedControl = (FunctionGraphControl)((Border)clonedVisual).Child;
            var deleteBtn = LogicalDescendants(clonedControl).OfType<Button>().Single(b => (b.Tag as string) == "ActionDelete");
            deleteBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert(page.Elements.Count(el => el.Type == BoardElementType.FunctionGraph) == 1,
                "Clicking FunctionGraph toolbar Delete button did not delete the function graph.");
            history.Undo();
            Assert(page.Elements.Count(el => el.Type == BoardElementType.FunctionGraph) == 2,
                "Undo did not restore deleted FunctionGraph.");
            history.Redo();
            Assert(page.Elements.Count(el => el.Type == BoardElementType.FunctionGraph) == 1,
                "Redo did not re-delete FunctionGraph.");

            // ④ Snapshot PNG export + board insertion + undo
            byte[] png = ws.RenderPlotSnapshotPng(2.0);
            Assert(png != null && png.Length > 1024, "Function plot 2x PNG snapshot was empty.");
            BoardElement snapElem = main.InsertFunctionSnapshotToBoard(png, "y = 3sin(2x) - 0.5");
            Assert(snapElem != null && snapElem.Type == BoardElementType.Image,
                "Function snapshot insertion did not add an Image element to the whiteboard.");
            history.Undo();
            Assert(!page.Elements.Any(el => el.Id == snapElem.Id),
                "Undo did not remove inserted function snapshot.");

            // ⑤ .wboard save & reopen preserves CurveStateJson, ShowGrid, ShowAxisTicks, and zoomed bounds
            string filePath = Path.Combine(_directory, "function-tool-e2e.wboard");
            new BoardDocumentStore().Save(filePath, document);
            using (BoardDocument reopened = new BoardDocumentStore().Open(filePath))
            {
                BoardElement loaded = reopened.Pages[0].Elements.Single(el => el.Id == inserted.Id);
                var loadedCurve = FunctionGraph.Core.Models.FunctionCurveState.FromJson(loaded.FunctionGraph.CurveStateJson);
                Assert(loadedCurve != null && loadedCurve.Family == FunctionGraph.Core.Models.FunctionFamily.Trigonometric &&
                       Math.Abs(loadedCurve.GetParam("A") - 4.0) < 1e-6,
                    "CurveStateJson did not survive .wboard save/reopen.");
                Assert(!loaded.FunctionGraph.ShowGrid && !loaded.FunctionGraph.ShowAxisTicks,
                    "ShowGrid / ShowAxisTicks toggles did not survive .wboard save/reopen.");
                Assert(Math.Abs((loaded.FunctionGraph.XMaximum - loaded.FunctionGraph.XMinimum) - zoomedOutSpanX) < 1e-3,
                    "Zoomed coordinate viewport did not survive .wboard save/reopen.");
            }

            // ⑥ Large-coefficient quadratic (vy = -400) must build a valid BoardFunctionGraph without Validate() throwing
            var hugeQuadCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2 - 40x");
            BoardFunctionGraph hugeBoardGraph = MainWindow.BuildBoardFunctionGraphFromCurve(hugeQuadCurve);
            Assert(hugeBoardGraph != null && (hugeBoardGraph.YMaximum - hugeBoardGraph.YMinimum) / hugeBoardGraph.YTick <= 45,
                "Large quadratic curve did not produce safe validated axis ticks for whiteboard insertion.");

            // ⑦ LaTeX formula normalization (Pix2Text-MFR output compatibility)
            var latexCases = new (string Latex, string ExpectedPrinted)[]
            {
                (@"y = x ^ { 2 } + x + 1", "y = x² + x + 1"),
                (@"y = - 0 . 5 x ^ { 2 } + 2 x - 3", "y = −0.5x² + 2x − 3"),
                (@"y = 2 \sin ( x ) + I", "y = 2sin(x) + 1"),
                (@"y = \operatorname { c o s } ( 2 x )", "y = cos(2x)"),
                (@"y = \operatorname { t a n } ( x )", "y = tan(x)"),
                (@"y = \sin \left( x + \pi / 2 \right)", "y = sin(x + π/2)"),
                (@"y = \frac { 1 } { 2 } x ^ { 2 } + 1", "y = 0.5x² + 1"),
                (@"y = { \varsigma } \, \mathrm { i n } \, \langle \, X \, \rangle", "y = sin(x)"),
                (@"y = \chi ^ { 2 } + 2 \times - 1", "y = x² + 2x − 1"),
                (@"y = x ^ { 3 } + x ^ { 2 } + 1", "y = x³ + x² + 1")
            };
            foreach (var tc in latexCases)
            {
                var r = FunctionGraph.Core.Recognition.MathHandwritingNormalizer.BuildCandidates(new[] { tc.Latex });
                Assert(r.Success && r.Best.PrintedFormula == tc.ExpectedPrinted,
                    $"LaTeX normalization failed for '{tc.Latex}': expected '{tc.ExpectedPrinted}', got '{r.Best?.PrintedFormula ?? r.ErrorMessage}'");
            }

            // ⑧ Real end-to-end Pix2Text-MFR 1.5 ONNX recognition verification (when local model is installed)
            using (var mathOnnx = new OnnxMathFormulaRecognizer())
            {
                if (mathOnnx.IsModelAvailable)
                {
                    var prevRec = FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer;
                    FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer = mathOnnx.RecognizeStrokes;
                    try
                    {
                        var rec = new FunctionGraph.Wpf.WindowsInkMathRecognizer();
                        FunctionGraph.Core.Models.HandwritingStroke2D Mk(params double[] xy)
                        {
                            var pts = new System.Collections.Generic.List<FunctionGraph.Core.Models.HandwritingPoint2D>();
                            for (int i = 0; i < xy.Length; i += 2)
                                pts.Add(new FunctionGraph.Core.Models.HandwritingPoint2D(xy[i], xy[i + 1]));
                            return new FunctionGraph.Core.Models.HandwritingStroke2D(pts);
                        }

                        // Linear: y = 2x + 1
                        var linStrokes = new[]
                        {
                            Mk(20,40, 30,65), Mk(42,40, 22,88),
                            Mk(65,54, 92,54), Mk(65,66, 92,66),
                            Mk(115,44, 128,36, 140,42, 138,54, 114,76, 144,76),
                            Mk(162,44, 186,76), Mk(186,44, 162,76),
                            Mk(206,60, 232,60), Mk(219,46, 219,74),
                            Mk(256,40, 256,76)
                        };
                        var onnxLin = rec.RecognizeStrokesAsync(linStrokes).GetAwaiter().GetResult();
                        Assert(onnxLin.Success && onnxLin.Best.PrintedFormula == "y = 2x + 1",
                            "Pix2Text-MFR ONNX failed on y=2x+1: got=" + (onnxLin.Best?.PrintedFormula ?? onnxLin.ErrorMessage) +
                            " raw=[" + onnxLin.RawRecognizerOutput + "] err=[" + mathOnnx.LastError + "]");

                        // Quadratic with '+' tucked right under superscript '²' and Chinese cursive 'x': y = x² + x + 1
                        var trickyQuadStrokes = new[]
                        {
                            // y
                            Mk(20,45, 30,72), Mk(44,45, 22,96),
                            // =
                            Mk(62,58, 88,58), Mk(62,70, 88,70),
                            // cursive Chinese x (curved hook + diagonal)
                            Mk(104,54, 116,46, 128,50, 132,64, 142,84), Mk(140,48, 108,84),
                            // superscript 2
                            Mk(148,30, 158,25, 166,31, 162,40, 148,48, 168,48),
                            // '+' tucked right below the right side of '²'
                            Mk(158,72, 184,72), Mk(171,58, 171,86),
                            // second cursive x
                            Mk(200,54, 212,46, 224,50, 228,64, 238,84), Mk(236,48, 204,84),
                            // '+'
                            Mk(254,68, 280,68), Mk(267,54, 267,82),
                            // '1'
                            Mk(302,46, 302,84)
                        };
                        var onnxTrickyQuad = rec.RecognizeStrokesAsync(trickyQuadStrokes).GetAwaiter().GetResult();
                        Assert(onnxTrickyQuad.Success && onnxTrickyQuad.Best.PrintedFormula == "y = x² + x + 1",
                            "Pix2Text-MFR ONNX failed on tricky y=x^2+x+1: got=" + (onnxTrickyQuad.Best?.PrintedFormula ?? onnxTrickyQuad.ErrorMessage) +
                            " raw=[" + onnxTrickyQuad.RawRecognizerOutput + "]");

                        // Quadratic: y = x² - 1
                        var quadStrokes = new[]
                        {
                            Mk(20,45, 30,70), Mk(42,45, 22,92),
                            Mk(65,58, 92,58), Mk(65,70, 92,70),
                            Mk(115,48, 145,84), Mk(145,48, 115,84),
                            Mk(152,32, 162,28, 168,34, 164,42, 152,50, 170,50),
                            Mk(188,64, 214,64),
                            Mk(236,48, 236,84)
                        };
                        var onnxQuad = rec.RecognizeStrokesAsync(quadStrokes).GetAwaiter().GetResult();
                        Assert(onnxQuad.Success && onnxQuad.Best.PrintedFormula == "y = x² − 1",
                            "Pix2Text-MFR ONNX failed on y=x^2-1: got=" + (onnxQuad.Best?.PrintedFormula ?? onnxQuad.ErrorMessage) +
                            " raw=[" + onnxQuad.RawRecognizerOutput + "]");

                        // Trig: y = sin(x)
                        var trigStrokes = new[]
                        {
                            Mk(16,45, 24,68), Mk(36,45, 18,90),
                            Mk(56,58, 80,58), Mk(56,70, 80,70),
                            Mk(118,50, 102,48, 98,56, 110,64, 120,72, 112,82, 96,80),
                            Mk(138,54, 138,82), Mk(138,40, 139,42),
                            Mk(158,52, 158,82), Mk(158,58, 168,50, 178,56, 178,82),
                            Mk(204,44, 196,64, 204,84),
                            Mk(218,50, 242,80), Mk(242,50, 218,80),
                            Mk(256,44, 264,64, 256,84)
                        };
                        var onnxTrig = rec.RecognizeStrokesAsync(trigStrokes).GetAwaiter().GetResult();
                        Assert(onnxTrig.Success && onnxTrig.Best.PrintedFormula == "y = sin(x)",
                            "Pix2Text-MFR ONNX failed on y=sin(x): got=" + (onnxTrig.Best?.PrintedFormula ?? onnxTrig.ErrorMessage) +
                            " raw=[" + onnxTrig.RawRecognizerOutput + "]");

                        // Concurrent warmup + immediate recognize race guard check
                        using (var concurrentRec = new OnnxMathFormulaRecognizer())
                        {
                            concurrentRec.WarmUpInBackground();
                            var parallelTasks = Enumerable.Range(0, 3)
                                .Select(_ => System.Threading.Tasks.Task.Run(() => concurrentRec.RecognizeStrokes(linStrokes)))
                                .ToArray();
                            System.Threading.Tasks.Task.WaitAll(parallelTasks);
                            foreach (var t in parallelTasks)
                                Assert(t.Result != null && t.Result.Count > 0, "Concurrent warmup + recognize returned empty output.");
                        }
                    }
                    finally
                    {
                        FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer = prevRec;
                    }
                }
            }

            // Verify MainWindow disposal clears static WindowsInkMathRecognizer.CustomFormulaRecognizer when owned by it
            {
                var prevRec = FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer;
                try
                {
                    Call(main, "EnsureOnnxMathFormulaRecognizerRegistered");
                    var reg = Get<OnnxMathFormulaRecognizer>(main, "_onnxMathFormulaRecognizer");
                    if (reg != null && reg.IsModelAvailable)
                    {
                        Assert(ReferenceEquals(FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer?.Target, reg),
                            "MainWindow did not register OnnxMathFormulaRecognizer on static CustomFormulaRecognizer.");
                        Call(main, "ResetTranslationTool");
                        Assert(FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer == null,
                            "Disposing MainWindow did not clear static WindowsInkMathRecognizer.CustomFormulaRecognizer.");
                    }
                }
                finally
                {
                    FunctionGraph.Wpf.WindowsInkMathRecognizer.CustomFormulaRecognizer = prevRec;
                }
            }

            // ⑨ Live Windows Ink Recognizer smoke check when available on host Windows 10/11
            if (FunctionGraph.Wpf.WindowsInkMathRecognizer.IsInkRecognizerAvailable(out _))
            {
                var inkRec = new FunctionGraph.Wpf.WindowsInkMathRecognizer();
                var linearStrokes = new[]
                {
                    MakeDensifiedStroke((20, 50), (32, 82)),
                    MakeDensifiedStroke((46, 50), (30, 90), (22, 112)),
                    MakeDensifiedStroke((72, 66), (106, 66)),
                    MakeDensifiedStroke((72, 82), (106, 82)),
                    MakeDensifiedStroke((132, 54), (146, 44), (162, 52), (158, 68), (132, 94), (166, 94)),
                    MakeDensifiedStroke((184, 56), (216, 94)),
                    MakeDensifiedStroke((216, 56), (184, 94)),
                    MakeDensifiedStroke((248, 54), (248, 94)),
                    MakeDensifiedStroke((230, 74), (266, 74)),
                    MakeDensifiedStroke((294, 48), (294, 94))
                };
                var liveRes = inkRec.RecognizeStrokesAsync(linearStrokes).GetAwaiter().GetResult();
                Assert(liveRes.Success && liveRes.Best.PrintedFormula == "y = 2x + 1",
                    "Live Windows Ink recognition did not recognize handwritten 'y = 2x + 1', got: " + liveRes.Best?.PrintedFormula);
            }
        }

        private static void FunctionParameterTextFormattingPreservesPrecision()
        {
            var smallCubic = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildCubicCurve(-0.1, 0, 0, 0);
            var smallCubicWorkspace = new FunctionGraph.Wpf.FunctionToolWorkspace();
            smallCubicWorkspace.LoadCurveState(smallCubic);
            var workspaceSliders = Get<Dictionary<string, Slider>>(smallCubicWorkspace, "_paramSliders");
            workspaceSliders["a"].Value = -0.04;
            Assert(Math.Abs(smallCubicWorkspace.ActiveCurve.GetParam("a") + 0.04) < 1e-9,
                "Function tool slider snapped a small cubic coefficient to a tenth or to zero.");

            BoardFunctionGraph smallCubicGraph = MainWindow.BuildBoardFunctionGraphFromCurve(smallCubic);
            var smallCubicControl = new FunctionGraphControl(smallCubicGraph, 620, 360, slidersEnabled: true);
            var boardSliders = LogicalDescendants(smallCubicControl).OfType<Slider>();
            Slider boardASlider = boardSliders.Single(slider => (string)slider.Tag == "a");
            boardASlider.Value = -0.04;
            BoardFunctionGraph editedSmallCubic = Get<BoardFunctionGraph>(smallCubicControl, "_graph");
            FunctionGraph.Core.Models.FunctionCurveState editedCurve =
                FunctionGraph.Core.Models.FunctionCurveState.FromJson(editedSmallCubic.CurveStateJson);
            Assert(editedCurve != null && Math.Abs(editedCurve.GetParam("a") + 0.04) < 1e-9,
                "Board function slider snapped a small cubic coefficient to a tenth or to zero.");

            // Large slider ranges must not leak IEEE-754 trailing 9s into the stored coefficient or printed formula.
            smallCubicWorkspace.SetActiveParameter("a", 500.0);
            workspaceSliders["a"].Value = 100.19999999999999;
            string wsLargePrinted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(smallCubicWorkspace.ActiveCurve);
            Assert(Math.Abs(smallCubicWorkspace.ActiveCurve.GetParam("a") - 100.2) < 1e-12 &&
                   wsLargePrinted == "y = 100.2x³",
                "Function tool slider leaked trailing 9s at large values: " + wsLargePrinted);

            boardASlider.Maximum = 2000;
            boardASlider.Value = 1010.9999999999999;
            BoardFunctionGraph largeBoardGraph = Get<BoardFunctionGraph>(smallCubicControl, "_graph");
            FunctionGraph.Core.Models.FunctionCurveState largeBoardCurve =
                FunctionGraph.Core.Models.FunctionCurveState.FromJson(largeBoardGraph.CurveStateJson);
            string boardLargePrinted = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.FormatPrintedFormula(largeBoardCurve);
            Assert(largeBoardCurve != null && Math.Abs(largeBoardCurve.GetParam("a") - 1011.0) < 1e-12 &&
                   boardLargePrinted == "y = 1011x³",
                "Board function slider leaked trailing 9s at large values: " + boardLargePrinted);

            var workspace = new FunctionGraph.Wpf.FunctionToolWorkspace();
            workspace.LoadCurveState(FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.BuildLinearCurve(1.0, 0));
            workspace.ActiveCurve.SetParamExpanding("k", 1.234);
            var boxes = Get<Dictionary<string, TextBox>>(workspace, "_paramValueBoxes");
            TextBox slopeBox = boxes["k"];

            slopeBox.Text = "1.24";
            slopeBox.Text = "1.23";
            slopeBox.RaiseEvent(new RoutedEventArgs(UIElement.LostFocusEvent, slopeBox));

            Assert(Math.Abs(workspace.ActiveCurve.GetParam("k") - 1.234) < 1e-9,
                "A formatted two-decimal value overwrote the underlying higher-precision parameter on blur.");
        }

        private static void FunctionGraphLegacyFallbackAndCorruptionGuard()
        {
            var linear = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 2x + 3");
            BoardFunctionGraph linearGraph = MainWindow.BuildBoardFunctionGraphFromCurve(linear);
            linearGraph.CurveStateJson = null;
            double linearValue = BoardFunctionExpression.Parse(linearGraph.Expression).Evaluate(2, linearGraph);
            Assert(Math.Abs(linearValue - 7) < 1e-6,
                "Linear graph lost its slope/intercept when CurveStateJson was missing.");

            var trig = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = 3sin(2x) - 0.5");
            BoardFunctionGraph trigGraph = MainWindow.BuildBoardFunctionGraphFromCurve(trig);
            trigGraph.CurveStateJson = null;
            double trigValue = BoardFunctionExpression.Parse(trigGraph.Expression).Evaluate(0.37, trigGraph);
            double expected = 3 * Math.Sin(2 * 0.37) - 0.5;
            Assert(Math.Abs(trigValue - expected) < 1e-6,
                "Trigonometric graph lost amplitude/frequency/phase when CurveStateJson was missing.");

            BoardFunctionGraph damaged = linearGraph.Clone();
            damaged.CurveStateJson = "{ damaged curve state";
            var view = new FunctionGraphView(damaged);
            Assert(view.CurveStateLoadFailed,
                "A damaged CurveStateJson was silently accepted by the graph view.");
            var control = new FunctionGraphControl(damaged, 480, 300, slidersEnabled: true);
            Assert(control.CurveStateLoadFailed,
                "A damaged CurveStateJson was silently accepted by the graph control.");
        }

        private static void AllSupportedFunctionExpressionsRender()
        {
            string[] expressions =
            {
                "y = 2x + 1",
                "y = x^2 - 2x - 3",
                "y = x^3 + x^2 - x + 1",
                "y = 2sin(3x - 1) + 0.5",
                "y = cos(x)",
                "y = tan(x)",
                "y = asin(x/2)",
                "y = acos(x/2)",
                "y = atan(x)",
                "y = sqrt(abs(x))",
                "y = abs(x - 1)",
                "y = exp(x/4)",
                "y = ln(abs(x) + 1)",
                "y = log(abs(x) + 1)",
                "y = floor(x)",
                "y = ceil(x)",
                "y = 1/x",
                "y = sin(x) + cos(x)",
                "y = x*sin(x)",
                "y = x^(1/3)",
                "y = x^(2/3)",
                "y = x^4 + 1"
            };

            foreach (string expression in expressions)
            {
                var curve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve(expression);
                BoardFunctionGraph graph = MainWindow.BuildBoardFunctionGraphFromCurve(curve);
                graph.Validate();

                var view = new FunctionGraphView(graph, 480, 320, showFormulaFooter: true);
                view.Measure(new Size(480, 320));
                view.Arrange(new Rect(0, 0, 480, 320));
                view.UpdateLayout();
                var bitmap = new RenderTargetBitmap(480, 320, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(view);
                byte[] pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
                bitmap.CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
                Assert(pixels.Any(value => value != 0),
                    "Function graph rendered no pixels for " + expression);
                Assert(pixels.Distinct().Count() > 4,
                    "Function graph rendered a visually empty image for " + expression);
            }

            // Tight zoom (< 0.5 span) and near-boundary viewports must preserve their exact span when inserted onto the board.
            var tightCurve = FunctionGraph.Core.MathEngine.FunctionFamilyAnalyzer.AnalyzeAndBuildCurve("y = x^2");
            var tightViewport = new FunctionGraph.Core.Models.FunctionViewportState
            {
                XMin = -0.15,
                XMax = 0.15,
                YMin = -0.1,
                YMax = 0.2,
                XTick = 0.05,
                YTick = 0.05
            };
            BoardFunctionGraph tightGraph = MainWindow.BuildBoardFunctionGraphFromCurve(tightCurve, tightViewport);
            Assert(Math.Abs((tightGraph.XMaximum - tightGraph.XMinimum) - 0.3) < 1e-6 &&
                   Math.Abs((tightGraph.YMaximum - tightGraph.YMinimum) - 0.3) < 1e-6,
                "Tight zoom span (< 0.5) should be preserved when building a board function graph.");
            tightViewport.XMin = -0.01;
            tightViewport.XMax = 0.01;
            tightViewport.YMin = -0.01;
            tightViewport.YMax = 0.01;
            BoardFunctionGraph closestGraph = MainWindow.BuildBoardFunctionGraphFromCurve(tightCurve, tightViewport);
            Assert(Math.Abs(closestGraph.XMaximum - closestGraph.XMinimum - 0.02) < 1e-8 &&
                Math.Abs(closestGraph.YMaximum - closestGraph.YMinimum - 0.02) < 1e-8,
                "Inserting the closest workspace zoom changed its span.");

            var edgeViewport = new FunctionGraph.Core.Models.FunctionViewportState
            {
                XMin = 899990.0,
                XMax = 900010.0,
                YMin = -10.0,
                YMax = 10.0,
                XTick = 2.0,
                YTick = 2.0
            };
            BoardFunctionGraph edgeGraph = MainWindow.BuildBoardFunctionGraphFromCurve(tightCurve, edgeViewport);
            Assert(Math.Abs((edgeGraph.XMaximum - edgeGraph.XMinimum) - 20.0) < 1e-6 &&
                   edgeGraph.XMaximum <= 900000.0,
                "Near-boundary viewport should clamp without collapsing its span.");
        }

        private static FunctionGraph.Core.Models.HandwritingStroke2D MakeDensifiedStroke(params (double X, double Y)[] pts)
        {
            var list = new System.Collections.Generic.List<FunctionGraph.Core.Models.HandwritingPoint2D>();
            for (int i = 0; i < pts.Length - 1; i++)
            {
                double x0 = pts[i].X, y0 = pts[i].Y, x1 = pts[i + 1].X, y1 = pts[i + 1].Y;
                double dist = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
                int steps = Math.Max(2, (int)Math.Ceiling(dist / 4.0));
                for (int k = 0; k < steps; k++)
                {
                    double t = k / (double)steps;
                    list.Add(new FunctionGraph.Core.Models.HandwritingPoint2D(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t));
                }
            }
            if (pts.Length > 0)
                list.Add(new FunctionGraph.Core.Models.HandwritingPoint2D(pts[pts.Length - 1].X, pts[pts.Length - 1].Y));
            return new FunctionGraph.Core.Models.HandwritingStroke2D(list);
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
