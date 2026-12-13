using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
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
                _isTeachingMode || _isPreviewMode) return;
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