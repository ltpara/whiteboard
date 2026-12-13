using System;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void AddDynamicGeometry_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            BoardElement element = BoardElement.CreateDynamicGeometry(
                Math.Max(0, (_document.CanvasWidth - BoardDynamicGeometry.DrawingWidth) / 2),
                Math.Max(0, (_document.CanvasHeight - BoardDynamicGeometry.DefaultElementHeight) / 2));
            AddElement(element, "插入动态几何");
        }

        private void DynamicGeometry_PreviewChanged(object sender, DynamicGeometryChangedEventArgs e)
        {
            string elementId = (sender as DynamicGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.DynamicGeometry) return;
            element.DynamicGeometry = e.Current.Clone();
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (!_isTeachingMode)
            {
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
        }

        private void DynamicGeometry_Committed(object sender, DynamicGeometryChangedEventArgs e)
        {
            string elementId = (sender as DynamicGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.DynamicGeometry || e?.Previous == null || e.Current == null) return;
            BoardPage page = ActivePage;
            string operation = e.Operation ?? "编辑动态几何";
            _history.Execute(new UndoableCommand(operation,
                () => SetDynamicGeometryState(page, elementId, e.Current),
                () => SetDynamicGeometryState(page, elementId, e.Previous)));
        }

        private static void SetDynamicGeometryState(BoardPage page, string elementId, BoardDynamicGeometry state)
        {
            BoardElement element = page.Elements.Find(item => item.Id == elementId);
            if (element?.Type == BoardElementType.DynamicGeometry)
                element.DynamicGeometry = state.Clone();
        }
    }
}
