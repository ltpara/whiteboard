using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Whiteboard.App.Controls;
using Whiteboard.Core.Commands;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private bool CanUseTeachingTools => _isTeachingMode && !_isPreviewMode && _teachingSession != null;

        private void TeachingTools_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingMenuPopup.IsOpen = TeachingPenOptionsPopup.IsOpen = TeachingPageNavigationPopup.IsOpen = false;
            TeachingMapTools.Visibility = ActiveTeachingMap() == null ? Visibility.Collapsed : Visibility.Visible;
            TeachingToolsPopup.IsOpen = !TeachingToolsPopup.IsOpen;
        }

        private void ClassroomOverlay_SizeChanged(object sender, SizeChangedEventArgs e) => Scratch?.Fit();

        private void OpenScratch_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            RestoreScratch.Visibility = Visibility.Collapsed;
            Scratch.Expand();
        }

        private void Scratch_Folded(object sender, EventArgs e) => RestoreScratch.Visibility = Visibility.Visible;

        private Task _teachingToolsCleanupTask = Task.CompletedTask;

        private Task ResetTeachingTools()
        {
            Task previousCleanup = _teachingToolsCleanupTask;
            Task tutorCleanup = ResetTutorTool();
            Task translationCleanup = ResetTranslationToolAfterTutorCleanup(tutorCleanup);
            CaptureTool.Dismiss();
            FocusTool.Dismiss();
            LessonClock.CloseTimer();
            Roster.ResetSession();
            Scratch.Reset();
            RestoreScratch.Visibility = Visibility.Collapsed;
            CloseSolidGeometrySketchMode();
            CloseSolidBoxRecognizeMode();

            _teachingToolsCleanupTask = Task.WhenAll(previousCleanup, tutorCleanup, translationCleanup);
            return _teachingToolsCleanupTask;
        }

        private void FocusTool_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            var mode = sender == TeachingMagnifier ? FocusMode.Magnifier :
                sender == TeachingCurtain ? FocusMode.Curtain : FocusMode.Spotlight;
            FocusTool.Open(mode, BoardViewportFrame);
        }

        private void TeachingTimer_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            LessonClock.Visibility = Visibility.Visible;
        }

        private void TeachingNames_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            Roster.Visibility = Visibility.Visible;
        }

        private void TeachingInsertImage_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            AddImage_Click(sender, e);
        }

        private void TeachingBlankPage_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            if (_document.Pages.Count >= DocumentCapacity.MaximumPages)
            {
                ResourceMessage("课件已达到页数上限，无法继续添加临时页。");
                return;
            }
            var pages = _document.Pages;
            var previous = ActivePage;
            int index = pages.IndexOf(previous) + 1;
            var page = BoardPage.Create("临时演算 " + (pages.Count - _teachingSession.Original.Pages.Count + 1));
            bool accepted = false;
            var command = new UndoableCommand("插入临时空白页", () =>
            {
                pages.Insert(index, page);
                if (accepted) SelectPage(page.Id);
            }, () =>
            {
                if (_activePageId == page.Id) SelectPage(previous.Id);
                pages.Remove(page);
                _pagePlaybacks.Remove(page.Id);
            });
            // First navigation happens only after capacity validation. Redo navigates in the command.
            accepted = _history.Execute(command);
            if (!accepted) return;
            SelectPage(page.Id);
            SetActiveTool(BoardTool.Pen);
        }

        private bool HasTemporaryResources()
        {
            var original = _teachingSession.Original;
            if (original.Pages.Count != _document.Pages.Count) return true;
            var originalIds = new HashSet<string>(original.Pages.SelectMany(p => p.Elements).Select(e => e.Id));
            return _document.Pages.Any(p => p.Elements.Any(e => !originalIds.Contains(e.Id)));
        }

        private void TeachingClearInk_Click(object sender, RoutedEventArgs e)
        {
            if (!CanUseTeachingTools) return;
            TeachingToolsPopup.IsOpen = false;
            FinishCanvasInteraction();
            var page = ActivePage;
            var prepared = _teachingSession.PreparedStrokeIds;
            var before = page.Strokes.ToArray();
            if (before.All(s => prepared.Contains(s.Id))) return;
            SelectOnly(null);
            _history.Execute(new UndoableCommand("清除本页课堂批注",
                () => page.Strokes.RemoveAll(s => !prepared.Contains(s.Id)),
                () => { page.Strokes.Clear(); page.Strokes.AddRange(before); }));
        }
    }
}
