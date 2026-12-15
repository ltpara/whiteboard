using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class MainWindow
    {
        private readonly Dictionary<string, PagePlayback> _pagePlaybacks = new Dictionary<string, PagePlayback>();
        private readonly Dictionary<string, FrameworkElement> _playbackVisuals = new Dictionary<string, FrameworkElement>();
        private readonly Dictionary<string, BoardElement> _playbackObjects = new Dictionary<string, BoardElement>();
        private readonly Stack<string> _returnPages = new Stack<string>();
        private readonly Stopwatch _playbackClock = new Stopwatch();
        private readonly DispatcherTimer _playbackTimer = new DispatcherTimer(DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(16) };
        private PagePlayback _playback;
        private bool _previewingAnimation;
        private int _previewPause;
        private const int TransitionDuration = 320;
        private int _transitionTime;
        private BoardTransition _transition;
        private string _pressedLink;
        private Point _pressPosition;

        private void PreviewAnimation_Click(object sender, RoutedEventArgs e)
        {
            if (_isTeachingMode || _previewingAnimation) return;
            bool single = sender == PreviewAnimationStep;
            BoardAnimation draft = null;
            if (single)
            {
                try { draft = ReadAnimation(); }
                catch (Exception error) when (error is FormatException || error is InvalidOperationException || error is OverflowException)
                {
                    AnimationError.Text = error.Message;
                    return;
                }
            }
            AnimationError.Text = "";
            CloseMediaPlayer();
            _previewingAnimation = true;
            _playback = new PagePlayback(ActivePage, _document.CanvasWidth, draft, preview: true,
                canvasHeight: _document.CanvasHeight);
            AnimationPreviewLabel.Text = single ? "正在预览此效果" : "正在预览整页动画";
            AnimationPreviewOverlay.Visibility = Visibility.Visible;
            StopAnimationPreview.Focus();
            RenderCanvas();
            StartPlaybackClock();
        }

        private void StopAnimationPreview_Click(object sender, RoutedEventArgs e) => EndAnimationPreview();

        private void EndAnimationPreview()
        {
            ResetPlayback();
            RenderCanvas();
            UpdateElementSelectionVisuals();
        }

        private void ResetPlayback()
        {
            StopPageGifs();
            _playbackTimer.Stop();
            _playbackClock.Reset();
            CancelPlaybackPress();
            ClearTransition();
            _playback = null;
            _playbackVisuals.Clear();
            _playbackObjects.Clear();
            _pagePlaybacks.Clear();
            _mapVisibility.Clear();
            _returnPages.Clear();
            _previewingAnimation = false;
            _previewPause = 0;
            AnimationPreviewOverlay.Visibility = Visibility.Collapsed;
        }

        private void OpenPlaybackPage()
        {
            if (!_pagePlaybacks.TryGetValue(_activePageId, out _playback))
            {
                _playback = new PagePlayback(ActivePage, _document.CanvasWidth, canvasHeight: _document.CanvasHeight);
                _pagePlaybacks.Add(_activePageId, _playback);
            }
            StartPlaybackClock();
        }

        private void StartPlaybackClock()
        {
            _playbackClock.Restart();
            if (_previewingAnimation || _transition != BoardTransition.None || _playback.IsRunning) _playbackTimer.Start();
            else _playbackTimer.Stop();
        }

        private void PlaybackTimer_Tick(object sender, EventArgs e)
        {
            int delta = (int)Math.Min(int.MaxValue / 2, _playbackClock.ElapsedMilliseconds);
            _playbackClock.Restart();
            TickPlayback(delta);
        }

        private void TickPlayback(int milliseconds)
        {
            if (_playback == null) return;
            if (_transition != BoardTransition.None)
            {
                _transitionTime += milliseconds;
                if (_transitionTime < TransitionDuration)
                {
                    RenderTransition(_transitionTime / (double)TransitionDuration);
                    return;
                }
                milliseconds = _transitionTime - TransitionDuration;
                ClearTransition();
            }
            if (_playback.IsRunning)
            {
                _playback.Seek(_playback.Elapsed + milliseconds);
                ApplyPlaybackFrame();
                if (_playback.IsRunning) return;
                if (_isTeachingMode) UpdateTeachingToolbarState();
                milliseconds = 0;
            }
            if (!_previewingAnimation) { _playbackTimer.Stop(); return; }
            _previewPause += milliseconds;
            if (_previewPause < (_playback.HasNext ? 350 : 700)) return;
            _previewPause = 0;
            if (!_playback.HasNext) { EndAnimationPreview(); return; }
            _playback.Advance();
            ApplyPlaybackFrame();
        }

        private bool AdvancePlayback()
        {
            if (_playback == null || (!_playback.IsRunning && !_playback.HasNext)) return false;
            ClearTransition();
            SelectOnly(null);
            UpdateElementSelectionVisuals();
            _playback.Advance();
            ApplyPlaybackFrame();
            UpdateTeachingToolbarState();
            StartPlaybackClock();
            return true;
        }

        private bool HasPlaybackTransform(string id)
        {
            if (_playback == null) return false;
            var pose = _playback.Pose(id);
            return pose.X != 0 || pose.Y != 0 || pose.Scale != 1 || pose.Rotation != 0 || _playback.IsRunning;
        }

        private void ApplyPlaybackFrame()
        {
            foreach (string id in _playback.IsRunning ? _playback.PlayingTargets : _playback.Targets)
                if (_playbackVisuals.TryGetValue(id, out FrameworkElement visual))
                {
                    ApplyPlaybackPose(_playbackObjects[id], visual, _playback.Pose(id));
                    if (_selectionAdorner != null && _selectedElementId == id)
                    {
                        _selectionAdorner.RenderTransform = visual.RenderTransform;
                        _selectionAdorner.Visibility = visual.Visibility;
                    }
                }
            if (_gifViews.Count != 0) RefreshGifTimer();
        }

        private static void ApplyPlaybackPose(BoardElement element, FrameworkElement visual, PlaybackPose pose)
        {
            visual.Visibility = pose.Hidden ? Visibility.Hidden : Visibility.Visible;
            visual.Opacity = element.Opacity * pose.Opacity;
            var matrix = Matrix.Identity;
            matrix.Scale(pose.Scale, pose.Scale);
            matrix.Rotate(element.Rotation + pose.Rotation);
            matrix.Translate(pose.X, pose.Y);
            visual.RenderTransformOrigin = PivotPoint(element);
            visual.RenderTransform = new MatrixTransform(matrix);
            visual.Clip = pose.Reveal >= 1 ? null : WipeClip(element, pose);
            if (visual is VectorView vector) vector.SetAnimatedColors(pose.FillColor, pose.TextColor);
            if (visual is Border textBorder && textBorder.Child is TextPresentationView textPresentation)
                textPresentation.SetAnimatedColors(pose.TextColor, pose.FillColor);
            else TextPresentation.FindView(visual)?.SetAnimatedColors(pose.TextColor, pose.FillColor);
            if (visual is Border border && border.Child is Path path && !string.IsNullOrWhiteSpace(pose.FillColor))
            {
                Brush color = RichTextAdapter.Brush(pose.FillColor);
                path.Stroke = color;
                if (element.Type != BoardElementType.Line && element.Type != BoardElementType.Arrow) path.Fill = color;
            }
        }

        private static Geometry WipeClip(BoardElement element, PlaybackPose pose)
        {
            double progress = Math.Max(0, Math.Min(1, pose.WipeProgress));
            double width = element.Width, height = element.Height;
            if (progress >= 1) return new RectangleGeometry(new Rect(0, 0, width, height));
            if (progress <= 0) return Geometry.Empty;
            var pieces = new GeometryGroup { FillRule = FillRule.Nonzero };
            switch (pose.WipePattern)
            {
                case AnimationWipePattern.BlindsHorizontal:
                    AddBlinds(pieces, width, height, progress, true);
                    break;
                case AnimationWipePattern.BlindsVertical:
                    AddBlinds(pieces, width, height, progress, false);
                    break;
                case AnimationWipePattern.CheckerboardAcross:
                    AddCheckerboard(pieces, width, height, progress, true);
                    break;
                case AnimationWipePattern.CheckerboardDown:
                    AddCheckerboard(pieces, width, height, progress, false);
                    break;
                case AnimationWipePattern.BarnVertical:
                    pieces.Children.Add(new RectangleGeometry(new Rect(0, 0, width * progress / 2, height)));
                    pieces.Children.Add(new RectangleGeometry(new Rect(width * (1 - progress / 2), 0, width * progress / 2, height)));
                    break;
                case AnimationWipePattern.BarnHorizontal:
                    pieces.Children.Add(new RectangleGeometry(new Rect(0, 0, width, height * progress / 2)));
                    pieces.Children.Add(new RectangleGeometry(new Rect(0, height * (1 - progress / 2), width, height * progress / 2)));
                    break;
                case AnimationWipePattern.BoxIn:
                    pieces.Children.Add(new RectangleGeometry(new Rect(width * (1 - progress) / 2,
                        height * (1 - progress) / 2, width * progress, height * progress)));
                    break;
                case AnimationWipePattern.BoxOut:
                    AddBoxFrame(pieces, width, height, 1 - progress);
                    break;
                case AnimationWipePattern.DiamondIn:
                case AnimationWipePattern.DiamondOut:
                    AddDiamond(pieces, width, height, progress);
                    break;
                case AnimationWipePattern.Wheel:
                    AddWheel(pieces, width, height, progress, pose.WipeSpokes);
                    break;
                default:
                    Rect bounds;
                    switch (pose.WipeDirection)
                    {
                        case AnimationWipeDirection.RightToLeft:
                            bounds = new Rect(width * (1 - progress), 0, width * progress, height);
                            break;
                        case AnimationWipeDirection.TopToBottom:
                            bounds = new Rect(0, 0, width, height * progress);
                            break;
                        case AnimationWipeDirection.BottomToTop:
                            bounds = new Rect(0, height * (1 - progress), width, height * progress);
                            break;
                        default:
                            bounds = new Rect(0, 0, width * progress, height);
                            break;
                    }
                    pieces.Children.Add(new RectangleGeometry(bounds));
                    break;
            }
            pieces.Freeze();
            return pieces;
        }

        private static void AddBlinds(GeometryGroup geometry, double width, double height, double progress, bool horizontal)
        {
            const int count = 8;
            for (int index = 0; index < count; index++)
            {
                if (horizontal)
                {
                    double bandHeight = height / count;
                    double visibleHeight = bandHeight * progress;
                    geometry.Children.Add(new RectangleGeometry(new Rect(0,
                        index * bandHeight + (bandHeight - visibleHeight) / 2, width, visibleHeight)));
                }
                else
                {
                    double bandWidth = width / count;
                    double visibleWidth = bandWidth * progress;
                    geometry.Children.Add(new RectangleGeometry(new Rect(
                        index * bandWidth + (bandWidth - visibleWidth) / 2, 0, visibleWidth, height)));
                }
            }
        }

        private static void AddCheckerboard(GeometryGroup geometry, double width, double height, double progress, bool across)
        {
            int columns = across ? 8 : 6, rows = across ? 6 : 8;
            double cellWidth = width / columns, cellHeight = height / rows;
            for (int row = 0; row < rows; row++)
            for (int column = 0; column < columns; column++)
            {
                if ((row + column) % 2 != 0) continue;
                double visibleWidth = cellWidth * progress, visibleHeight = cellHeight * progress;
                geometry.Children.Add(new RectangleGeometry(new Rect(column * cellWidth + (cellWidth - visibleWidth) / 2,
                    row * cellHeight + (cellHeight - visibleHeight) / 2, visibleWidth, visibleHeight)));
            }
        }

        private static void AddBoxFrame(GeometryGroup geometry, double width, double height, double holeScale)
        {
            if (holeScale <= 0) return;
            double innerWidth = width * holeScale, innerHeight = height * holeScale;
            double left = (width - innerWidth) / 2, top = (height - innerHeight) / 2;
            geometry.Children.Add(new RectangleGeometry(new Rect(0, 0, width, top)));
            geometry.Children.Add(new RectangleGeometry(new Rect(0, top + innerHeight, width, height - top - innerHeight)));
            geometry.Children.Add(new RectangleGeometry(new Rect(0, top, left, innerHeight)));
            geometry.Children.Add(new RectangleGeometry(new Rect(left + innerWidth, top, width - left - innerWidth, innerHeight)));
        }

        private static void AddDiamond(GeometryGroup geometry, double width, double height, double progress)
        {
            var points = new[] { new Point(width / 2, 0), new Point(width, height / 2),
                new Point(width / 2, height), new Point(0, height / 2) };
            Point center = new Point(width / 2, height / 2);
            var polygon = new System.Windows.Media.StreamGeometry();
            using (var context = polygon.Open())
            {
                Point first = center + (points[0] - center) * progress;
                context.BeginFigure(first, true, true);
                for (int index = 1; index < points.Length; index++)
                    context.LineTo(center + (points[index] - center) * progress, true, false);
            }
            polygon.Freeze();
            geometry.Children.Add(polygon);
        }

        private static void AddWheel(GeometryGroup geometry, double width, double height, double progress, int spokes)
        {
            Point center = new Point(width / 2, height / 2);
            double radius = Math.Sqrt(width * width + height * height) * 1.1;
            double fullAngle = 2 * Math.PI / spokes;
            double sweep = fullAngle * progress;
            for (int index = 0; index < spokes; index++)
            {
                double startAngle = -Math.PI / 2 + fullAngle * index;
                Point start = new Point(center.X + radius * Math.Cos(startAngle), center.Y + radius * Math.Sin(startAngle));
                double endAngle = startAngle + sweep;
                Point end = new Point(center.X + radius * Math.Cos(endAngle), center.Y + radius * Math.Sin(endAngle));
                var figure = new PathFigure { StartPoint = center, IsClosed = true, IsFilled = true };
                figure.Segments.Add(new LineSegment(start, true));
                figure.Segments.Add(new ArcSegment(end, new Size(radius, radius), 0, sweep > Math.PI,
                    SweepDirection.Clockwise, true));
                figure.Segments.Add(new LineSegment(center, true));
                var path = new PathGeometry();
                path.Figures.Add(figure);
                path.Freeze();
                geometry.Children.Add(path);
            }
        }

        private BoardPage NavigationPreview(BoardPage page)
        {
            if (!_pagePlaybacks.TryGetValue(page.Id, out var state))
                state = new PagePlayback(page, _document.CanvasWidth, canvasHeight: _document.CanvasHeight);
            // Never show an unrevealed answer in the presentation's page picker.
            return new BoardPage
            {
                BackgroundColor = page.BackgroundColor, BackgroundAssetId = page.BackgroundAssetId, Strokes = page.Strokes,
                Elements = page.Elements.Where(element =>
                {
                    PlaybackPose pose = state.Pose(element.Id);
                    return !pose.Hidden && pose.Opacity >= 1 && pose.Reveal >= 1 && element.Opacity > 0 && !element.IsMasked;
                }).ToList()
            };
        }

        private void PrepareTransition(BoardTransition transition)
        {
            ClearTransition();
            if (transition == BoardTransition.None) return;
            // Keep just one bounded snapshot. Replacing a page cancels any unfinished transition.
            if (BoardCanvas.IsArrangeValid && BoardCanvas.ActualWidth > 0 && BoardCanvas.ActualHeight > 0)
            {
                double scale = Math.Min(1, 1920 / Math.Max(BoardCanvas.Width, BoardCanvas.Height));
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(BoardCanvas.Width * scale),
                    (int)Math.Ceiling(BoardCanvas.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                bitmap.Render(BoardCanvas);
                bitmap.Freeze();
                OutgoingPage.Source = bitmap;
                OutgoingPage.Visibility = Visibility.Visible;
            }
            _transition = transition;
            RenderTransition(0);
        }

        private void RenderTransition(double progress)
        {
            double p = progress * progress * (3 - 2 * progress);
            switch (_transition)
            {
                case BoardTransition.Fade: BoardCanvas.Opacity = p; break;
                case BoardTransition.Wipe:
                    BoardCanvas.Clip = new RectangleGeometry(new Rect(0, 0, BoardCanvas.Width * p, BoardCanvas.Height));
                    break;
                case BoardTransition.Push:
                    BoardCanvas.RenderTransform = new TranslateTransform(BoardCanvas.Width * (1 - p), 0);
                    OutgoingPage.RenderTransform = new TranslateTransform(-BoardCanvas.Width * p, 0);
                    break;
            }
        }

        private void ClearTransition()
        {
            if (_transition == BoardTransition.None) return;
            _transition = BoardTransition.None;
            _transitionTime = 0;
            BoardCanvas.Opacity = 1;
            BoardCanvas.Clip = null;
            BoardCanvas.RenderTransform = Transform.Identity;
            OutgoingPage.Visibility = Visibility.Collapsed;
            OutgoingPage.RenderTransform = Transform.Identity;
            OutgoingPage.Source = null;
        }
    }
}
