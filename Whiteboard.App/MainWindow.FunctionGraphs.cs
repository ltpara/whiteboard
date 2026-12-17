using System;
using System.IO;
using System.Linq;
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

        internal void OpenFunctionToolWindow(FunctionCurveState initialCurve = null, string editingElementId = null)
        {
            if (_isPreviewMode) return;
            EnsureOnnxMathFormulaRecognizerRegistered();
            var toolWindow = new FunctionToolWindow(initialCurve);
            if (IsVisible) toolWindow.Owner = this;

            toolWindow.InsertCurveRequested += curve =>
            {
                InsertFunctionCurveToBoard(curve, editingElementId);
            };
            toolWindow.SnapshotRequested += (pngBytes, title) =>
            {
                InsertFunctionSnapshotToBoard(pngBytes, title);
            };

            toolWindow.ShowDialog();
        }

        internal BoardElement InsertFunctionCurveToBoard(FunctionCurveState curve, string editingElementId = null)
        {
            if (curve == null || ActivePage == null) return null;
            BoardFunctionGraph boardGraph = BuildBoardFunctionGraphFromCurve(curve);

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

            double width = 520;
            double height = curve.Family == FunctionFamily.Trigonometric ? 420 : 390;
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

        internal static BoardFunctionGraph BuildBoardFunctionGraphFromCurve(FunctionCurveState curve)
        {
            FunctionViewportState vp = FunctionFamilyAnalyzer.BuildRecommendedViewport(curve);
            string safeExpr = BuildLegacySafeExpression(curve);
            double a = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("a", 1)) : 1;
            double b = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("b", 0)) : 0;
            double c = curve.Family == FunctionFamily.Quadratic ? ClampLegacy(curve.GetParam("c", 0)) : 0;

            double xMin = Math.Max(-500000, Math.Min(500000, vp.XMin));
            double xMax = Math.Max(xMin + 0.5, Math.Min(500000, vp.XMax));
            double yMin = Math.Max(-500000, Math.Min(500000, vp.YMin));
            double yMax = Math.Max(yMin + 0.5, Math.Min(500000, vp.YMax));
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
                CurveStateJson = curve.ToJson()
            };
            graph.Validate();
            return graph;
        }

        private static string BuildLegacySafeExpression(FunctionCurveState curve)
        {
            switch (curve.Family)
            {
                case FunctionFamily.Linear: return "x";
                case FunctionFamily.Quadratic: return "a*x^2+b*x+c";
                case FunctionFamily.Trigonometric:
                    return (curve.TrigKind == "cos" || curve.TrigKind == "tan") ? curve.TrigKind + "(x)" : "sin(x)";
                default: return "x";
            }
        }

        private static double ClampLegacy(double v) => Math.Max(-5, Math.Min(5, v));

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
                if (curve != null)
                {
                    OpenFunctionToolWindow(curve, element.Id);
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
    }
}
