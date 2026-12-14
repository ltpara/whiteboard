using System;
using System.Windows;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private void AddSolidGeometry_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            BoardElement element = BoardElement.CreateSolidGeometry(
                Math.Max(0, (_document.CanvasWidth - BoardSolidGeometry.DrawingWidth) / 2),
                Math.Max(0, (_document.CanvasHeight - BoardSolidGeometry.DefaultElementHeight) / 2));
            AddElement(element, "插入立体几何");
        }

        private void SolidGeometry_RotationStarted(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry) return;
            if (!_selectedElementIds.Contains(element.Id)) SelectOnly(element.Id);
            else _selectedElementId = element.Id;
            UpdateSelectionPanel();
            UpdateElementSelectionVisuals();
        }

        private void SolidGeometry_PreviewChanged(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry || e?.Current == null) return;
            element.SolidGeometry = e.Current.Clone();
            _pagePreviewKeys.Remove(ActivePage.Id);
            if (!_isTeachingMode)
            {
                _isDirty = true;
                _editRevision++;
                UpdateHeader();
            }
        }

        private void SolidGeometry_Committed(object sender, SolidGeometryChangedEventArgs e)
        {
            string elementId = (sender as SolidGeometryControl)?.Tag as string;
            BoardElement element = FindElement(elementId);
            if (element?.Type != BoardElementType.SolidGeometry || e?.Previous == null || e.Current == null) return;
            BoardPage page = ActivePage;
            _history.Execute(new UndoableCommand(e.Operation ?? "编辑立体几何",
                () => SetSolidGeometryState(page, elementId, e.Current),
                () => SetSolidGeometryState(page, elementId, e.Previous)));
        }

        private static void SetSolidGeometryState(BoardPage page, string elementId, BoardSolidGeometry state)
        {
            BoardElement element = page.Elements.Find(item => item.Id == elementId);
            if (element?.Type == BoardElementType.SolidGeometry)
                element.SolidGeometry = state.Clone();
        }
    }
}
