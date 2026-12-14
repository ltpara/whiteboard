using System;
using System.Windows;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private PeriodicTableWindow _periodicTableWindow;

        private void AddChemicalEquation_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var editor = new ChemicalEquationEditorWindow();
            if (IsVisible) editor.Owner = this;
            if (editor.ShowDialog() != true || editor.Result == null) return;

            double width = Math.Max(120, _document.CanvasWidth - 80);
            var element = ChemicalEquationBuilder.Create(editor.Result,
                Math.Max(0, (_document.CanvasWidth - width) / 2),
                Math.Max(0, (_document.CanvasHeight - 82) / 3), width);
            AddElement(element, "插入化学方程式");
        }

        private void ShowPeriodicTable_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_periodicTableWindow?.IsVisible == true)
            {
                _periodicTableWindow.Activate();
                return;
            }

            var window = new PeriodicTableWindow();
            _periodicTableWindow = window;
            if (IsVisible) window.Owner = this;
            window.Closed += (closedSender, closedArgs) =>
            {
                if (ReferenceEquals(_periodicTableWindow, window))
                    _periodicTableWindow = null;
            };
            window.Show();
        }

        private void ShowScienceDiagrams_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var window = new ScienceDiagramWindow();
            if (IsVisible) window.Owner = this;
            if (window.ShowDialog() != true || window.SelectedDiagramId == null) return;

            var elements = ScienceDiagramBuilder.Create(window.SelectedDiagramId,
                _document.CanvasWidth, _document.CanvasHeight, window.GroupElements);
            string title = ScienceDiagramCatalog.Find(window.SelectedDiagramId).Name;
            AddSubjectToolElements(elements, "插入" + title);
        }

        private void ShowGeography_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var window = new GeographyWindow();
            if (IsVisible) window.Owner = this;
            if (window.ShowDialog() != true) return;

            var elements = GeographyProjection.CreateElements(GeographyMapStore.All,
                window.SelectedView, window.CentralLongitude, _document.CanvasWidth, _document.CanvasHeight);
            AddSubjectToolElements(elements, window.SelectedView == GeographyView.Globe
                ? "插入地球仪" : "插入世界地图");
        }

        private void ShowMusicTool_Click(object sender, RoutedEventArgs e)
        {
            SubjectToolsPopup.IsOpen = false;
            if (_isTeachingMode || _isPreviewMode) return;
            CommitSelectedTextEdit();
            CommitPageTitleEdit();
            CommitSelectedElementGeometry();

            var window = new MusicToolWindow();
            if (IsVisible) window.Owner = this;
            if (window.ShowDialog() != true) return;

            var elements = MusicNotationBuilder.Create(window.Notes, _document.CanvasWidth,
                _document.CanvasHeight, window.ScoreTitle);
            AddSubjectToolElements(elements, "插入五线谱");
        }
    }
}
