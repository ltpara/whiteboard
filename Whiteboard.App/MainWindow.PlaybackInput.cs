using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private static bool IsPlaybackButton(BoardElement element) => element.Interaction != null || element.IsMedia || element.IsExternalResource;

        private bool CanUsePlaybackLink => !IsAnnotatingVideo && _isTeachingMode && _playback != null && _activeTool == BoardTool.Select &&
            !_inputGesture && !_isTransformingElement && _transition == BoardTransition.None;

        private string PlaybackLinkAt(Point point)
        {
            if (!CanUsePlaybackLink || !new Rect(0, 0, BoardCanvas.Width, BoardCanvas.Height).Contains(point)) return null;
            // Hit-test actual geometry, including the visual transform and wipe clip. The preview
            // canvas itself remains disabled for editing, so input is handled on its outer frame.
            string id = null;
            VisualTreeHelper.HitTest(BoardCanvas, child =>
            {
                if (child is UIElement visual && visual.Visibility != Visibility.Visible || child == _selectionAdorner)
                    return HitTestFilterBehavior.ContinueSkipSelfAndChildren;
                return HitTestFilterBehavior.Continue;
            }, hit =>
            {
                DependencyObject child = hit.VisualHit;
                while (child != null && child != BoardCanvas)
                {
                    if (child is FrameworkElement view && view.Tag is string key && _playbackObjects.TryGetValue(key, out var item))
                    {
                        if (IsPlaybackButton(item) && view.Opacity > 0) id = key;
                        return HitTestResultBehavior.Stop;
                    }
                    child = VisualTreeHelper.GetParent(child);
                }
                return HitTestResultBehavior.Continue;
            }, new PointHitTestParameters(point));
            return id;
        }

        private void PlaybackPointerDown(object sender, MouseButtonEventArgs e)
        {
            if (!CanUsePlaybackLink || Keyboard.Modifiers != ModifierKeys.None || IsInSelectionAdorner(e.OriginalSource as DependencyObject)) return;
            CancelPlaybackPress();
            _pressPosition = e.GetPosition(BoardCanvas);
            _pressedLink = PlaybackLinkAt(_pressPosition);
            if (_pressedLink == null) return;
            if (_isPreviewMode || _playbackObjects[_pressedLink].IsLocked ||
                _playbackObjects[_pressedLink].Interaction?.Action == InteractionAction.CloneSelf)
            {
                BoardPageFrame.CaptureMouse();
                e.Handled = true;
            }
        }

        private bool IsLinkDrag(Point position) => Math.Abs(position.X - _pressPosition.X) >= SystemParameters.MinimumHorizontalDragDistance ||
            Math.Abs(position.Y - _pressPosition.Y) >= SystemParameters.MinimumVerticalDragDistance;

        private void PlaybackPointerMove(object sender, MouseEventArgs e)
        {
            if (_pressedLink == null) return;
            if (e.LeftButton != MouseButtonState.Pressed || IsLinkDrag(e.GetPosition(BoardCanvas))) CancelPlaybackPress();
            else e.Handled = true;
        }

        private void PlaybackPointerUp(object sender, MouseButtonEventArgs e)
        {
            if (_pressedLink == null) return;
            Point position = e.GetPosition(BoardCanvas);
            string source = _pressedLink;
            CancelPlaybackPress();
            if (IsLinkDrag(position) || PlaybackLinkAt(position) != source) return;
            FinishElementDrag();
            TriggerPlaybackLink(source);
            e.Handled = true;
        }

        private void PlaybackCaptureLost(object sender, MouseEventArgs e)
        {
            _pressedLink = null;
        }

        private void CancelPlaybackPress()
        {
            _pressedLink = null;
            if (BoardPageFrame.IsMouseCaptured) BoardPageFrame.ReleaseMouseCapture();
        }

        private void TriggerPlaybackLink(string sourceId)
        {
            if (!CanUsePlaybackLink || _draggingElement != null || _playback.Pose(sourceId).Hidden ||
                !_playbackObjects.TryGetValue(sourceId, out var source) || !IsPlaybackButton(source)) return;
            BoardInteraction link = source.Interaction;
            if (link?.Action == InteractionAction.CloneSelf)
            {
                CreateTeachingClone(source);
                return;
            }
            if (link == null && source.IsExternalResource)
            {
                OpenExternalResource(source);
                return;
            }
            if (link == null || link.Action == InteractionAction.PlayAudio)
            {
                if (_playbackObjects.TryGetValue(link?.TargetId ?? sourceId, out var media) &&
                    (link == null ? media.IsMedia : media.Type == BoardElementType.Audio))
                {
                    if (media.Type == BoardElementType.Video && _playingId == media.Id && _videoSurface != null)
                        SetMediaPlaying(!_mediaPlaying);
                    else PlayMedia(media, media.MediaSettings);
                }
                return;
            }
            if (link.Action == InteractionAction.GoToPage)
            {
                if (link.TargetId == _activePageId || !_document.Pages.Any(p => p.Id == link.TargetId)) return;
                _returnPages.Push(_activePageId);
                SelectPage(link.TargetId);
                return;
            }
            if (link.Action == InteractionAction.Return)
            {
                if (_returnPages.Count != 0) SelectPage(_returnPages.Pop());
                return;
            }
            if (!_playbackObjects.TryGetValue(link.TargetId, out BoardElement target)) return;
            bool hidden = link.Action == InteractionAction.Hide ||
                link.Action == InteractionAction.Toggle && !_playback.Pose(target.Id).Hidden;
            _playback.SetHidden(target.Id, hidden);
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            ApplyPlaybackPose(target, _playbackVisuals[target.Id], _playback.Pose(target.Id));
            RefreshGifTimer();
        }
    }
}
