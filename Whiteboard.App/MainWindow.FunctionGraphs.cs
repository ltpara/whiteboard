using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private OnnxMathFormulaRecognizer _onnxMathFormulaRecognizer;

        private void EnsureOnnxMathFormulaRecognizerRegistered()
        {
            if (_onnxMathFormulaRecognizer == null)
                _onnxMathFormulaRecognizer = new OnnxMathFormulaRecognizer();
            if (_onnxMathFormulaRecognizer.IsModelAvailable)
            {
                WindowsInkMathRecognizer.CustomFormulaRecognizer = _onnxMathFormulaRecognizer.RecognizeStrokes;
                _onnxMathFormulaRecognizer.WarmUpInBackground();
            }
        }

        private void OpenFunctionTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            OpenFunctionToolWindow();
        }

        private void TeachingFunctionTool_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            OpenFunctionToolWindow();
        }

        internal void OpenFunctionToolWindow(
            FunctionCurveState initialCurve = null,
            string editingElementId = null,
            FunctionViewportState initialViewport = null)
        {
            if (_isPreviewMode) return;
            EnsureOnnxMathFormulaRecognizerRegistered();
            var toolWindow = new FunctionToolWindow(initialCurve, initialViewport);
            if (IsVisible) toolWindow.Owner = this;

            toolWindow.InsertCurveRequested += curve =>
            {
                InsertFunctionCurveToBoard(curve, editingElementId, toolWindow.ToolWorkspace?.PlotCanvas?.Viewport);
            };
            toolWindow.SnapshotRequested += (pngBytes, title) =>
            {
                InsertFunctionSnapshotToBoard(pngBytes, title);
            };

            toolWindow.ShowDialog();
        }

        internal BoardElement InsertFunctionCurveToBoard(
            FunctionCurveState curve,
            string editingElementId = null,
            FunctionViewportState viewportOverride = null)
        {
            if (curve == null || ActivePage == null) return null;
            BoardFunctionGraph boardGraph = BuildBoardFunctionGraphFromCurve(curve, viewportOverride);

            if (!string.IsNullOrWhiteSpace(editingElementId))
            {
                BoardElement existing = FindElement(editingElementId);
                if (existing != null && existing.Type == BoardElementType.FunctionGraph && !existing.IsLocked)
                {
                    BoardPage page = ActivePage;
                    var oldState = new FunctionGraphEditState(existing.FunctionGraph, existing.Width, existing.Height);
                    var newState = new FunctionGraphEditState(boardGraph, existing.Width, existing.Height);
                    _history.Execute(new UndoableCommand("更新函数图像",
                        () => SetFunctionGraphState(page, editingElementId, newState),
                        () => SetFunctionGraphState(page, editingElementId, oldState)));
                    return existing;
                }
            }

            double width = 480;
            double height = curve.Family == FunctionFamily.Trigonometric ? 320 : 300;
            double left = Math.Max(16, ((_document?.CanvasWidth ?? 960) - width) * 0.5);
            double top = Math.Max(16, ((_document?.CanvasHeight ?? 540) - height) * 0.5);

            BoardElement element = BoardElement.CreateFunctionGraph(left, top);
            element.Width = width;
            element.Height = height;
            element.FunctionGraph = boardGraph;
            SetActiveTool(BoardTool.Select);
            AddElement(element, "插入函数图像");
            return ActivePage.Elements.FirstOrDefault(item => item.Id == element.Id);
        }

        internal BoardElement InsertFunctionSnapshotToBoard(byte[] pngBytes, string suggestedTitle)
        {
            if (pngBytes == null || pngBytes.Length == 0 || ActivePage == null) return null;
            try
            {
                BitmapSource bitmap;
                using (var ms = new MemoryStream(pngBytes))
                {
                    var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    bitmap = decoder.Frames[0];
                    bitmap.Freeze();
                }

                string cleanName = string.IsNullOrWhiteSpace(suggestedTitle) ? "函数图像" : suggestedTitle.Trim();
                if (!cleanName.Contains("函数图像"))
                    cleanName = "函数图像_" + cleanName;
                BoardAsset asset = PngAsset(bitmap, cleanName + ".png");

                double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
                double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
                double maxW = canvasW * 0.56;
                double maxH = canvasH * 0.66;
                double scale = Math.Min(1.0, Math.Min(maxW / Math.Max(1, bitmap.PixelWidth), maxH / Math.Max(1, bitmap.PixelHeight)));
                double w = Math.Max(220, Math.Round(bitmap.PixelWidth * scale));
                double h = Math.Max(150, Math.Round(bitmap.PixelHeight * scale));
                double left = Math.Max(12, (canvasW - w) * 0.5);
                double top = Math.Max(12, (canvasH - h) * 0.5);

                BoardElement imageElement = BoardElement.CreateImage(asset.Id, left, top, w, h);
                AddImageElement(asset, imageElement, DecodeImage(asset.Data));
                return ActivePage.Elements.FirstOrDefault(item => item.Id == imageElement.Id);
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to insert function snapshot to whiteboard.", ex);
                ResourceMessage("无法插入函数贴图到白板：" + ex.Message);
                return null;
            }
        }

        internal static BoardFunctionGraph BuildBoardFunctionGraphFromCurve(
            FunctionCurveState curve,
            FunctionViewportState viewportOverride = null)
        {
            FunctionViewportState vp = viewportOverride != null
                ? viewportOverride.Clone()
                : FunctionFamilyAnalyzer.BuildRecommendedViewport(curve);
            // Preserve the established quadratic legacy schema because its a/b/c fields are
            // explicitly persisted. Other families receive a numeric expression so the graph
            // remains faithful if CurveStateJson is unavailable during legacy rendering.
            string safeExpr = curve.Family == FunctionFamily.Quadratic
                ? "a*x^2+b*x+c"
                : BuildLegacySafeExpression(curve);
            double a = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("a", 1)) : 1;
            double b = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("b", 0)) : 0;
            double c = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("c", 0)) : 0;

            double spanX = Math.Max(0.02, Math.Min(1800000.0, vp.XMax - vp.XMin));
            double spanY = Math.Max(0.02, Math.Min(1800000.0, vp.YMax - vp.YMin));
            double xMin = Math.Max(-900000.0, Math.Min(900000.0 - spanX, vp.XMin));
            double xMax = xMin + spanX;
            double yMin = Math.Max(-900000.0, Math.Min(900000.0 - spanY, vp.YMin));
            double yMax = yMin + spanY;
            double xTick = Math.Max(vp.XTick > 0 ? vp.XTick : 1, (xMax - xMin) / 40.0);
            double yTick = Math.Max(vp.YTick > 0 ? vp.YTick : 1, (yMax - yMin) / 40.0);

            var graph = new BoardFunctionGraph
            {
                Expression = safeExpr,
                XMinimum = xMin,
                XMaximum = xMax,
                YMinimum = yMin,
                YMaximum = yMax,
                XTick = xTick,
                YTick = yTick,
                CoefficientA = a,
                CoefficientB = b,
                CoefficientC = c,
                CurveStateJson = curve.ToJson(),
                ShowGrid = vp.ShowGrid,
                ShowAxisTicks = vp.ShowAxisTicks,
                UsePiTicks = vp.UsePiTicks
            };
            graph.Validate();
            return graph;
        }

        private static string BuildLegacySafeExpression(FunctionCurveState curve)
        {
            if (curve == null) return "0";

            string template = curve.TemplateExpression;
            if (string.IsNullOrWhiteSpace(template))
            {
                template = curve.Family == FunctionFamily.Quadratic
                    ? "a*x^2+b*x+c"
                    : curve.Family == FunctionFamily.Trigonometric
                        ? $"A*{(string.IsNullOrWhiteSpace(curve.TrigKind) ? "sin" : curve.TrigKind)}(w*x+p)+k"
                        : curve.Family == FunctionFamily.Linear ? "k*x+b" : "0";
            }

            var values = curve.BuildParameterMap();
            string substituted = Regex.Replace(template, @"(?<![A-Za-z0-9_])([A-Za-z][A-Za-z0-9_]*)(?![A-Za-z0-9_])",
                match =>
                {
                    string name = match.Groups[1].Value;
                    if (name.Equals("x", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("pi", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("e", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("sin", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("cos", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("tan", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("abs", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("sqrt", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("asin", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("acos", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("atan", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("exp", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("ln", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("log", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("lg", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("floor", StringComparison.OrdinalIgnoreCase) ||
                        name.Equals("ceil", StringComparison.OrdinalIgnoreCase))
                        return name;
                    return values.TryGetValue(name, out double value)
                        ? "(" + value.ToString("R", CultureInfo.InvariantCulture) + ")"
                        : name;
                });

            try
            {
                BoardFunctionExpression.Parse(substituted);
                return substituted;
            }
            catch
            {
                // Keep the legacy field valid even when a future curve template is unsupported.
                string Number(double value) => ClampLegacy(value).ToString("R", CultureInfo.InvariantCulture);
                if (curve.Family == FunctionFamily.Linear)
                    return "(" + Number(curve.GetParam("k", 1)) + ")*x+(" + Number(curve.GetParam("b", 0)) + ")";
                if (curve.Family == FunctionFamily.Trigonometric)
                {
                    string fn = curve.TrigKind == "cos" || curve.TrigKind == "tan" ? curve.TrigKind : "sin";
                    return "(" + Number(curve.GetParam("A", 1)) + ")*" + fn + "((" +
                        Number(curve.GetParam("w", 1)) + ")*x+(" + Number(curve.GetParam("p", 0)) + "))+(" +
                        Number(curve.GetParam("k", 0)) + ")";
                }
                if (curve.Family == FunctionFamily.Quadratic)
                    return "(" + Number(curve.GetParam("a", 1)) + ")*x^2+(" + Number(curve.GetParam("b", 0)) + ")*x+(" +
                        Number(curve.GetParam("c", 0)) + ")";
                return "0";
            }
        }

        private static double ClampLegacy(double v) => Math.Max(-BoardFunctionGraph.MaximumCoefficientMagnitude, Math.Min(BoardFunctionGraph.MaximumCoefficientMagnitude, v));

        private void AddFunctionGraph_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            var editor = new FunctionGraphEditorWindow();
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.ResultGraph == null) return;

            BoardElement element = BoardElement.CreateFunctionGraph(100, 90);
            element.FunctionGraph = editor.ResultGraph;
            AddElement(element, "插入函数图像");
        }

        private void EditFunctionGraph(BoardElement element)
        {
            if (element == null || element.Type != BoardElementType.FunctionGraph || element.IsLocked ||
                _isPreviewMode) return;

            if (!string.IsNullOrWhiteSpace(element.FunctionGraph?.CurveStateJson))
            {
                FunctionCurveState curve = FunctionCurveState.FromJson(element.FunctionGraph.CurveStateJson);
                if (curve != null && FunctionFamilyAnalyzer.IsCurveStateUsable(curve))
                {
                    var savedViewport = new FunctionViewportState
                    {
                        XMin = element.FunctionGraph.XMinimum,
                        XMax = element.FunctionGraph.XMaximum,
                        YMin = element.FunctionGraph.YMinimum,
                        YMax = element.FunctionGraph.YMaximum,
                        XTick = element.FunctionGraph.XTick,
                        YTick = element.FunctionGraph.YTick,
                        ShowGrid = element.FunctionGraph.ShowGrid,
                        ShowAxisTicks = element.FunctionGraph.ShowAxisTicks,
                        UsePiTicks = element.FunctionGraph.UsePiTicks ?? (curve.Family == FunctionFamily.Trigonometric)
                    };
                    OpenFunctionToolWindow(curve, element.Id, savedViewport);
                    return;
                }
            }

            var editor = new FunctionGraphEditorWindow(element.FunctionGraph);
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.ResultGraph == null) return;

            BoardPage page = ActivePage;
            string elementId = element.Id;
            var oldState = new FunctionGraphEditState(element.FunctionGraph, element.Width, element.Height);
            var newState = new FunctionGraphEditState(editor.ResultGraph, element.Width, element.Height);
            _history.Execute(new UndoableCommand("编辑函数图像",
                () => SetFunctionGraphState(page, elementId, newState),
                () => SetFunctionGraphState(page, elementId, oldState)));
        }

        private void FunctionGraphParameters_PreviewChanged(object sender, FunctionGraphParameterChangedEventArgs e)
        {
            string graphId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement graph = FindElement(graphId);
            if (graph?.FunctionGraph == null || e?.Current == null) return;
            CopyCoefficients(graph.FunctionGraph, e.Current);
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (!_isTeachingMode)
            {
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
        }

        private void FunctionGraphParameters_Committed(object sender, FunctionGraphParameterChangedEventArgs e)
        {
            string graphId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement graph = FindElement(graphId);
            if (graph?.FunctionGraph == null || e?.Previous == null || e.Current == null) return;
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand("调整函数参数 " + e.Name,
                () => SetFunctionGraphParameters(page, graphId, e.Current),
                () => SetFunctionGraphParameters(page, graphId, e.Previous)));
        }

        private static void SetFunctionGraphParameters(BoardPage page, string graphId, BoardFunctionGraph parameters)
        {
            BoardElement graph = page.Elements.FirstOrDefault(item => item.Id == graphId);
            if (graph?.FunctionGraph == null) return;
            CopyCoefficients(graph.FunctionGraph, parameters);
        }

        private static void CopyCoefficients(BoardFunctionGraph destination, BoardFunctionGraph source)
        {
            destination.CoefficientA = source.CoefficientA;
            destination.CoefficientB = source.CoefficientB;
            destination.CoefficientC = source.CoefficientC;
            destination.CurveStateJson = source.CurveStateJson;
            destination.UsePiTicks = source.UsePiTicks;
            destination.XMinimum = source.XMinimum;
            destination.XMaximum = source.XMaximum;
            destination.YMinimum = source.YMinimum;
            destination.YMaximum = source.YMaximum;
            destination.XTick = source.XTick;
            destination.YTick = source.YTick;
            destination.ShowGrid = source.ShowGrid;
            destination.ShowAxisTicks = source.ShowAxisTicks;
        }

        private sealed class FunctionGraphEditState
        {
            public FunctionGraphEditState(BoardFunctionGraph graph, double width, double height)
            { Graph = graph.Clone(); Width = width; Height = height; }
            public BoardFunctionGraph Graph { get; }
            public double Width { get; }
            public double Height { get; }
        }

        private static void SetFunctionGraphState(BoardPage page, string elementId, FunctionGraphEditState state)
        {
            BoardElement graph = page.Elements.FirstOrDefault(item => item.Id == elementId);
            if (graph == null || graph.Type != BoardElementType.FunctionGraph) return;
            graph.FunctionGraph = state.Graph.Clone();
            graph.Width = state.Width;
            graph.Height = state.Height;
        }

        private void FunctionGraph_EditRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode) return;
            string elementId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element != null)
                EditFunctionGraph(element);
        }

        private void FunctionGraph_BringToFrontRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode) return;
            string elementId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element == null) return;
            SelectOnly(element.Id);
            MoveLayerToFront_Click(this, new RoutedEventArgs());
        }

        private void FunctionGraph_CloneRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode || ActivePage == null) return;
            string elementId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement source = FindElement(elementId);
            if (source == null) return;

            BoardElement clone = CloneElement(source, Guid.NewGuid().ToString("N"));
            double canvasW = _document?.CanvasWidth > 100 ? _document.CanvasWidth : 960;
            double canvasH = _document?.CanvasHeight > 100 ? _document.CanvasHeight : 540;
            clone.Left = Math.Max(0, Math.Min(canvasW - clone.Width, source.Left + 24));
            clone.Top = Math.Max(0, Math.Min(canvasH - clone.Height, source.Top + 24));
            AddElement(clone, "克隆函数图像");
        }

        private void FunctionGraph_DeleteRequested(object sender, EventArgs e)
        {
            if (_isPreviewMode) return;
            string elementId = (sender as FunctionGraphControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element == null) return;
            SelectOnly(element.Id);
            DeleteSelectedElement();
        }
    }
}
