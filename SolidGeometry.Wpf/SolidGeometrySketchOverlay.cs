using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Standalone multi-stroke 3D sketch capture overlay with automatic pause aggregation
    /// and offline recognition into standard SolidGeometryState models.
    /// </summary>
    public sealed class SolidGeometrySketchOverlay : Grid
    {
        private readonly SketchSurface _surface;
        private readonly DispatcherTimer _autoRecognizeTimer;
        private readonly List<SketchStroke2D> _strokes = new List<SketchStroke2D>();
        private readonly TextBlock _statusLabel;
        private SketchStroke2D _activeStroke;
        private bool _isDrawing;

        public SolidGeometrySketchOverlay()
        {
            Background = Brushes.Transparent;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);
            _surface = new SketchSurface(_strokes);
            Children.Add(_surface);

            // Floating compact action bar at top-center
            var bar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254)),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 6, 12, 6)
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusLabel = new TextBlock
            {
                Text = "手绘识别：直接绘制正方体/长方体/圆柱/圆锥/球/三棱柱或正方形/圆/三角形，停笔自动成型",
                FontSize = 12,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 58, 138)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            stack.Children.Add(_statusLabel);

            var recognizeNowBtn = MakeActionBtn("立即识别", true);
            recognizeNowBtn.Click += (s, e) => RecognizeNow();
            stack.Children.Add(recognizeNowBtn);

            var insertCubeBtn = MakeActionBtn("插入正方体", false);
            insertCubeBtn.Click += (s, e) => InsertPresetRequested?.Invoke(this, SolidGeometryKind.Cube);
            stack.Children.Add(insertCubeBtn);

            var undoBtn = MakeActionBtn("撤销一笔", false);
            undoBtn.Click += (s, e) => UndoLastStroke();
            stack.Children.Add(undoBtn);

            var clearBtn = MakeActionBtn("清空", false);
            clearBtn.Click += (s, e) => ClearStrokes();
            stack.Children.Add(clearBtn);

            var closeBtn = MakeActionBtn("退出手绘", false);
            closeBtn.Click += (s, e) =>
            {
                ClearStrokes();
                ExitRequested?.Invoke(this, EventArgs.Empty);
            };
            stack.Children.Add(closeBtn);

            bar.Child = stack;
            Children.Add(bar);

            _autoRecognizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2400) };
            _autoRecognizeTimer.Tick += (s, e) =>
            {
                _autoRecognizeTimer.Stop();
                RecognizeNow();
            };

            Unloaded += (s, e) => StopActiveDrawingAndTimer();
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) StopActiveDrawingAndTimer();
            };
            _surface.LostMouseCapture += (s, e) =>
            {
                _isDrawing = false;
                _activeStroke = null;
            };
        }

        private void StopActiveDrawingAndTimer()
        {
            _autoRecognizeTimer.Stop();
            _isDrawing = false;
            _activeStroke = null;
            if (_surface.IsMouseCaptured) _surface.ReleaseMouseCapture();
        }

        public event EventHandler<SolidSketchRecognizedEventArgs> SketchRecognized;
        public event EventHandler<SolidSketchFallbackEventArgs> SketchFallbackRequested;
        public event EventHandler<IReadOnlyList<SketchStroke2D>> StrokesSubmitted;
        public event EventHandler<SolidGeometryKind> InsertPresetRequested;
        public event EventHandler ExitRequested;

        public void SetStatus(string text)
        {
            if (_statusLabel != null && !string.IsNullOrWhiteSpace(text))
                _statusLabel.Text = text;
        }

        public TimeSpan AutoRecognizeDelay
        {
            get => _autoRecognizeTimer.Interval;
            set => _autoRecognizeTimer.Interval = value;
        }

        public void UndoLastStroke()
        {
            _autoRecognizeTimer.Stop();
            if (_strokes.Count == 0) return;
            _strokes.RemoveAt(_strokes.Count - 1);
            _statusLabel.Text = "已撤销上一笔，可继续绘制或点击【立即识别】";
            _surface.InvalidateVisual();
        }

        public void ClearStrokes()
        {
            StopActiveDrawingAndTimer();
            _strokes.Clear();
            _statusLabel.Text = "手绘识别：直接绘制正方体/长方体/圆柱/圆锥/球/三棱柱或正方形/圆/三角形，停笔自动成型";
            _surface.InvalidateVisual();
        }

        /// <summary>
        /// Programmatic entry point for automated tests or external stylus pipelines.
        /// </summary>
        public SolidRecognitionResult RecognizeStrokes(IReadOnlyList<SketchStroke2D> strokes)
        {
            var copy = strokes?.Select(s => new SketchStroke2D(s.Points)).ToList() ?? new List<SketchStroke2D>();
            SolidRecognitionResult res = SolidSketchRecognizer.Recognize(copy);
            if (res.IsRecognized)
            {
                var state = SolidGeometryState.CreateDefault(res.BestKind);
                var bounds = new Rect(res.BoundingBox.X, res.BoundingBox.Y, res.BoundingBox.Width, res.BoundingBox.Height);
                SketchRecognized?.Invoke(this, new SolidSketchRecognizedEventArgs(state, bounds, res.Candidates, copy));
            }
            else if (copy.Count > 0)
            {
                _statusLabel.Text = "未识别为标准立体图形，已保留笔迹，可重新绘制";
                SketchFallbackRequested?.Invoke(this, new SolidSketchFallbackEventArgs(copy, "未识别为标准立体图形"));
            }
            return res;
        }

        public void RecognizeNow()
        {
            _autoRecognizeTimer.Stop();
            if (_strokes.Count == 0) return;
            var batch = _strokes.Select(s => new SketchStroke2D(s.Points)).ToList();

            if (StrokesSubmitted != null)
            {
                StrokesSubmitted.Invoke(this, batch);
                return;
            }

            SolidRecognitionResult res = RecognizeStrokes(batch);
            if (res.IsRecognized)
            {
                _strokes.Clear();
                _surface.InvalidateVisual();
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (e.OriginalSource != _surface)
            {
                base.OnMouseLeftButtonDown(e);
                return;
            }

            Point pos = e.GetPosition(_surface);
            // If pointer starts far outside current group's expanded bounding box, flush current group first
            if (_strokes.Count > 0 && IsFarFromCurrentGroup(pos, 56.0))
            {
                RecognizeNow();
            }

            _autoRecognizeTimer.Stop();
            _isDrawing = true;
            _activeStroke = new SketchStroke2D();
            _activeStroke.Points.Add(new Vec2(pos.X, pos.Y));
            _strokes.Add(_activeStroke);
            _surface.CaptureMouse();
            _surface.InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_isDrawing || _activeStroke == null || e.LeftButton != MouseButtonState.Pressed)
            {
                base.OnMouseMove(e);
                return;
            }
            Point pos = e.GetPosition(_surface);
            Vec2 pt = new Vec2(pos.X, pos.Y);
            if (_activeStroke.Points.Count == 0 || Vec2.Distance(_activeStroke.Points[_activeStroke.Points.Count - 1], pt) >= 2.0)
            {
                _activeStroke.Points.Add(pt);
                _surface.InvalidateVisual();
            }
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_isDrawing)
            {
                base.OnMouseLeftButtonUp(e);
                return;
            }
            _isDrawing = false;
            _activeStroke = null;
            if (_surface.IsMouseCaptured) _surface.ReleaseMouseCapture();
            _autoRecognizeTimer.Stop();
            _autoRecognizeTimer.Start();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            _isDrawing = false;
            _activeStroke = null;
        }

        private bool IsFarFromCurrentGroup(Point pt, double margin)
        {
            var pts = _strokes.SelectMany(s => s.Points).ToList();
            if (pts.Count == 0) return false;
            double minX = pts.Min(p => p.X) - margin;
            double maxX = pts.Max(p => p.X) + margin;
            double minY = pts.Min(p => p.Y) - margin;
            double maxY = pts.Max(p => p.Y) + margin;
            return pt.X < minX || pt.X > maxX || pt.Y < minY || pt.Y > maxY;
        }

        private static Button MakeActionBtn(string text, bool primary) => new Button
        {
            Content = text,
            Height = 28,
            Padding = new Thickness(10, 0, 10, 0),
            Margin = new Thickness(3, 0, 0, 0),
            FontSize = 11.5,
            Cursor = Cursors.Hand,
            Background = primary
                ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                : new SolidColorBrush(Color.FromRgb(241, 245, 249)),
            Foreground = primary ? Brushes.White : new SolidColorBrush(Color.FromRgb(30, 41, 59)),
            BorderBrush = primary
                ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                : new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(1)
        };

        private sealed class SketchSurface : FrameworkElement
        {
            private readonly List<SketchStroke2D> _strokes;
            public SketchSurface(List<SketchStroke2D> strokes) { _strokes = strokes; }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(14, 37, 99, 235)), null,
                    new Rect(0, 0, ActualWidth, ActualHeight));
                var pen = new Pen(new SolidColorBrush(Color.FromArgb(220, 37, 99, 235)), 3.0)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                foreach (SketchStroke2D stroke in _strokes)
                {
                    if (stroke.Points.Count < 2) continue;
                    var geo = new StreamGeometry();
                    using (StreamGeometryContext ctx = geo.Open())
                    {
                        ctx.BeginFigure(new Point(stroke.Points[0].X, stroke.Points[0].Y), false, false);
                        for (int i = 1; i < stroke.Points.Count; i++)
                            ctx.LineTo(new Point(stroke.Points[i].X, stroke.Points[i].Y), true, true);
                    }
                    geo.Freeze();
                    dc.DrawGeometry(null, pen, geo);
                }
            }
        }
    }

    /// <summary>
    /// Floating candidate correction bar shown briefly after sketch recognition
    /// so teachers can switch recognized solid kind in one tap or revert to raw ink.
    /// </summary>
    public sealed class SolidCandidateBar : Border
    {
        private readonly StackPanel _panel;
        private readonly DispatcherTimer _autoHideTimer;

        public SolidCandidateBar()
        {
            Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255));
            BorderBrush = new SolidColorBrush(Color.FromRgb(191, 219, 254));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(10);
            Padding = new Thickness(10, 5, 10, 5);
            Visibility = Visibility.Collapsed;

            _panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            Child = _panel;

            _autoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _autoHideTimer.Tick += (s, e) => Hide();
            Unloaded += (s, e) => _autoHideTimer.Stop();
            IsVisibleChanged += (s, e) =>
            {
                if (!IsVisible) _autoHideTimer.Stop();
            };
        }

        public event EventHandler<SolidGeometryKind> CandidateSelected;
        public event EventHandler<string> UnifiedCandidateSelected;
        public event EventHandler RevertToInkRequested;

        public void Show(SolidGeometryKind activeKind, IReadOnlyList<SolidRecognitionCandidate> candidates)
        {
            IEnumerable<SolidGeometryKind> options = candidates != null && candidates.Count > 0
                ? candidates.Take(4).Select(c => c.Kind)
                : new[] { SolidGeometryKind.Cube, SolidGeometryKind.Cuboid, SolidGeometryKind.Cylinder, SolidGeometryKind.TriangularPrism };
            var items = options.Select(k => (k.ToString(), SolidSketchRecognizer.GetKindDisplayName(k))).ToList();
            ShowInternal(SolidSketchRecognizer.GetKindDisplayName(activeKind), activeKind.ToString(), items, invokeSolidEvent: true);
        }

        public void ShowUnified(string activeDisplayName, string activeKey, IReadOnlyList<(string Key, string DisplayName)> candidates)
        {
            ShowInternal(activeDisplayName, activeKey, candidates, invokeSolidEvent: false);
        }

        private void ShowInternal(string activeDisplayName, string activeKey,
            IReadOnlyList<(string Key, string DisplayName)> candidates, bool invokeSolidEvent)
        {
            _panel.Children.Clear();
            _panel.Children.Add(new TextBlock
            {
                Text = $"已识别：{activeDisplayName}  切换：",
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            });

            if (candidates != null)
            {
                foreach (var item in candidates.Take(4))
                {
                    string capturedKey = item.Key;
                    bool isCurrent = string.Equals(item.Key, activeKey, StringComparison.OrdinalIgnoreCase);
                    var btn = new Button
                    {
                        Content = item.DisplayName,
                        Height = 26,
                        Padding = new Thickness(8, 0, 8, 0),
                        Margin = new Thickness(2, 0, 2, 0),
                        FontSize = 11,
                        Cursor = Cursors.Hand,
                        Background = isCurrent
                            ? new SolidColorBrush(Color.FromRgb(219, 234, 254))
                            : new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                        BorderBrush = isCurrent
                            ? new SolidColorBrush(Color.FromRgb(59, 130, 246))
                            : new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                        BorderThickness = new Thickness(1)
                    };
                    btn.Click += (s, e) =>
                    {
                        if (invokeSolidEvent && SolidSketchRecognizer.TryParseSolidKindName(capturedKey, out SolidGeometryKind sk))
                            CandidateSelected?.Invoke(this, sk);
                        else
                            UnifiedCandidateSelected?.Invoke(this, capturedKey);
                        Hide();
                    };
                    _panel.Children.Add(btn);
                }
            }

            var revertBtn = new Button
            {
                Content = "还原笔迹",
                Height = 26,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(6, 0, 0, 0),
                FontSize = 11,
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(254, 242, 242)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(252, 165, 165)),
                Foreground = new SolidColorBrush(Color.FromRgb(185, 28, 28)),
                BorderThickness = new Thickness(1)
            };
            revertBtn.Click += (s, e) =>
            {
                RevertToInkRequested?.Invoke(this, EventArgs.Empty);
                Hide();
            };
            _panel.Children.Add(revertBtn);

            Visibility = Visibility.Visible;
            _autoHideTimer.Stop();
            _autoHideTimer.Start();
        }

        public void Hide()
        {
            _autoHideTimer.Stop();
            Visibility = Visibility.Collapsed;
        }
    }
}
