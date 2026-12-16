using ClassroomAi.Core.Conversation;
using ClassroomAi.Core.Speech;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private bool _orbPointerDown;
        private bool _orbDragged;
        private Point _orbDragStartPoint;
        private double _orbStartOffsetX;
        private double _orbStartOffsetY;
        private CancellationTokenSource _canvasSpeakCts;

        // ==================== Floating AI English Companion Orb ====================

        private void AiOrbButton_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (AiCompanionDock == null || BoardLayoutGrid == null) return;
            _orbPointerDown = true;
            _orbDragged = false;
            _orbDragStartPoint = e.GetPosition(BoardLayoutGrid);
            _orbStartOffsetX = AiCompanionTranslate.X;
            _orbStartOffsetY = AiCompanionTranslate.Y;
            AiOrbButton.CaptureMouse();
        }

        private void AiOrbButton_PreviewMouseMove(object sender, MouseEventArgs e)
        {
            if (!_orbPointerDown || BoardLayoutGrid == null) return;
            Point current = e.GetPosition(BoardLayoutGrid);
            double dx = current.X - _orbDragStartPoint.X;
            double dy = current.Y - _orbDragStartPoint.Y;
            if (!_orbDragged && (Math.Abs(dx) > 6 || Math.Abs(dy) > 6))
            {
                _orbDragged = true;
                AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            }
            if (!_orbDragged) return;

            double maxLeft = -(Math.Max(0, BoardLayoutGrid.ActualWidth - 96));
            double maxUp = -(Math.Max(0, BoardLayoutGrid.ActualHeight - 120));
            AiCompanionTranslate.X = Math.Max(maxLeft, Math.Min(0, _orbStartOffsetX + dx));
            AiCompanionTranslate.Y = Math.Max(maxUp, Math.Min(60, _orbStartOffsetY + dy));
        }

        private void AiOrbButton_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_orbPointerDown) return;
            _orbPointerDown = false;
            if (AiOrbButton.IsMouseCaptured) AiOrbButton.ReleaseMouseCapture();

            if (_orbDragged)
            {
                // Snap gently to nearest vertical edge (left or right) like iFlytek floating orb
                if (BoardLayoutGrid != null && BoardLayoutGrid.ActualWidth > 200)
                {
                    double half = -(BoardLayoutGrid.ActualWidth - 96) * 0.5;
                    AiCompanionTranslate.X = AiCompanionTranslate.X < half
                        ? -(BoardLayoutGrid.ActualWidth - 96)
                        : 0;
                }
                _orbDragged = false;
                e.Handled = true;
                return;
            }

            ToggleAiCompanionMenu();
            e.Handled = true;
        }

        internal void ToggleAiCompanionMenu()
        {
            if (AiCompanionMenuPanel == null) return;
            bool nextVisible = AiCompanionMenuPanel.Visibility != Visibility.Visible;
            AiCompanionMenuPanel.Visibility = nextVisible ? Visibility.Visible : Visibility.Collapsed;
            UpdateAiOrbSelectedPracticeState();
        }

        internal void RefreshAiCompanionOrbState()
        {
            if (AiCompanionDock == null) return;
            AiCompanionDock.Visibility = _isPreviewMode ? Visibility.Collapsed : Visibility.Visible;

            bool tutorAlive = _tutorWindow != null;
            bool transAlive = _translationWindow != null;
            bool anyMinimized = (_tutorWindow != null && !_tutorWindow.IsVisible) ||
                                (_translationWindow != null && !_translationWindow.IsVisible);

            if (AiOrbActiveDot != null)
                AiOrbActiveDot.Visibility = (tutorAlive || transAlive) ? Visibility.Visible : Visibility.Collapsed;

            if (AiOrbStatusTag != null && AiOrbStatusTagText != null)
            {
                if (_tutorWindow != null && !_tutorWindow.IsVisible)
                {
                    AiOrbStatusTagText.Text = "外教已收起";
                    AiOrbStatusTag.Visibility = Visibility.Visible;
                }
                else if (_translationWindow != null && !_translationWindow.IsVisible)
                {
                    AiOrbStatusTagText.Text = "互译已收起";
                    AiOrbStatusTag.Visibility = Visibility.Visible;
                }
                else
                {
                    AiOrbStatusTag.Visibility = Visibility.Collapsed;
                }
            }
            UpdateAiOrbSelectedPracticeState();
        }

        private void UpdateAiOrbSelectedPracticeState()
        {
            if (AiOrbPracticeSelectedButton == null) return;
            BoardElement selected = GetSelectedElements().Count == 1 ? FindElement(_selectedElementId) : null;
            AiOrbPracticeSelectedButton.IsEnabled = CanTranslateElement(selected);
        }

        private void AiOrbTutorSplit_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTutorFromCompanion(dockRight: true);
        }

        private void AiOrbTranslateSplit_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTranslationFromCompanion(dockRight: true);
        }

        private void AiOrbPracticeSelected_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            BoardElement selected = GetSelectedElements().Count == 1 ? FindElement(_selectedElementId) : null;
            if (CanTranslateElement(selected))
                OpenTutorForPracticeSentence(selected.Content, dockRight: true);
            else
                OpenTutorFromCompanion(dockRight: true);
        }

        private void AiOrbReview_Click(object sender, RoutedEventArgs e)
        {
            AiCompanionMenuPanel.Visibility = Visibility.Collapsed;
            OpenTutorFromCompanion(dockRight: true);
            _tutorWindow?.OpenClassroomReviewIfReady();
        }

        internal void OpenTutorFromCompanion(bool dockRight = true)
        {
            if (_isPreviewMode) return;
            OpenTutorWindowCore(dockRight: dockRight);
            RefreshAiCompanionOrbState();
        }

        internal void OpenTranslationFromCompanion(bool dockRight = true)
        {
            if (_isPreviewMode) return;
            OpenTranslationWindowCore(dockRight: dockRight);
            RefreshAiCompanionOrbState();
        }

        internal void OpenTutorForPracticeSentence(string sentence, bool dockRight = true)
        {
            if (_isPreviewMode) return;
            string cleaned = (sentence ?? string.Empty).Trim();
            OpenTutorWindowCore(dockRight: dockRight);
            if (_tutorWindow != null && !string.IsNullOrEmpty(cleaned))
                _tutorWindow.EnterPracticeModeFromExternal(cleaned);
            RefreshAiCompanionOrbState();
        }

        // ==================== Canvas Selected-Text Following Capsule Bar ====================

        internal void UpdateCanvasTextQuickBar()
        {
            if (CanvasTextQuickBar == null) return;
            if (_isPreviewMode || _canvasTextEditor != null)
            {
                CanvasTextQuickBar.Visibility = Visibility.Collapsed;
                return;
            }

            List<BoardElement> selection = GetSelectedElements();
            BoardElement element = selection.Count == 1 ? selection[0] : null;
            if (!CanTranslateElement(element))
            {
                CanvasTextQuickBar.Visibility = Visibility.Collapsed;
                UpdateAiOrbSelectedPracticeState();
                return;
            }

            CanvasTextQuickBar.Visibility = Visibility.Visible;
            UpdateAiOrbSelectedPracticeState();

            // Position capsule directly above (or below if near top edge) the selected canvas element
            FrameworkElement visual = BoardCanvas?.Children.OfType<FrameworkElement>()
                .FirstOrDefault(v => v.Tag as string == element.Id);
            if (visual != null && BoardLayoutGrid != null && BoardLayoutGrid.ActualWidth > 100 &&
                PresentationSource.FromVisual(visual) != null && PresentationSource.FromVisual(BoardLayoutGrid) != null)
            {
                try
                {
                    Point topLeft = visual.TransformToAncestor(BoardLayoutGrid).Transform(new Point(0, 0));
                    Point bottomRight = visual.TransformToAncestor(BoardLayoutGrid)
                        .Transform(new Point(visual.ActualWidth > 0 ? visual.ActualWidth : element.Width,
                                             visual.ActualHeight > 0 ? visual.ActualHeight : element.Height));
                    double barWidth = 276;
                    double barHeight = 38;
                    double left = (topLeft.X + bottomRight.X - barWidth) * 0.5;
                    double top = topLeft.Y - barHeight - 10;
                    if (top < 10) top = bottomRight.Y + 10;

                    left = Math.Max(12, Math.Min(Math.Max(12, BoardLayoutGrid.ActualWidth - barWidth - 12), left));
                    top = Math.Max(10, Math.Min(Math.Max(10, BoardLayoutGrid.ActualHeight - barHeight - 70), top));
                    CanvasTextQuickBar.Margin = new Thickness(left, top, 0, 0);
                    CanvasTextQuickBar.HorizontalAlignment = HorizontalAlignment.Left;
                    CanvasTextQuickBar.VerticalAlignment = VerticalAlignment.Top;
                    return;
                }
                catch
                {
                }
            }

            CanvasTextQuickBar.Margin = new Thickness(0, 14, 0, 0);
            CanvasTextQuickBar.HorizontalAlignment = HorizontalAlignment.Center;
            CanvasTextQuickBar.VerticalAlignment = VerticalAlignment.Top;
        }

        private void CanvasQuickTranslate_Click(object sender, RoutedEventArgs e)
        {
            TranslateSelectedElement_Click(sender, e);
        }

        private void CanvasQuickPractice_Click(object sender, RoutedEventArgs e)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (!CanTranslateElement(element)) return;
            OpenTutorForPracticeSentence(element.Content, dockRight: true);
        }

        private async void CanvasQuickSpeak_Click(object sender, RoutedEventArgs e)
        {
            BoardElement element = FindElement(_selectedElementId);
            if (!CanTranslateElement(element)) return;
            string text = element.Content.Trim();

            if (_quickTranslatePlayback != null && _quickTranslatePlayback.IsPlaying)
            {
                _canvasSpeakCts?.Cancel();
                _quickTranslatePlayback.Stop();
                CanvasQuickSpeakButton.Content = "🔊 朗读";
                return;
            }

            EnsureQuickSpeechServices();
            if (_quickTranslateSpeech == null || _quickTranslatePlayback == null) return;

            _canvasSpeakCts?.Cancel();
            _canvasSpeakCts?.Dispose();
            var cts = new CancellationTokenSource();
            _canvasSpeakCts = cts;
            CanvasQuickSpeakButton.Content = "⏹ 停止";

            try
            {
                SpeechSynthesisResult speech = await _quickTranslateSpeech.SynthesizeAsync(text, cts.Token);
                if (cts.IsCancellationRequested || speech?.Audio == null) return;
                await _quickTranslatePlayback.PlayAsync(speech.Audio, cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Canvas quick speak failed.", ex);
            }
            finally
            {
                CanvasQuickSpeakButton.Content = "🔊 朗读";
                if (ReferenceEquals(_canvasSpeakCts, cts))
                    _canvasSpeakCts = null;
                cts.Dispose();
            }
        }
    }
}
