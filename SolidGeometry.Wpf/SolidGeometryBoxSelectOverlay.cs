using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SolidGeometry.Wpf
{
    /// <summary>
    /// Full-board marquee selection overlay for "draw first -> click AI Recognize -> drag box to recognize".
    /// Works seamlessly with mouse, stylus, and touch on smart blackboards.
    /// </summary>
    public sealed class SolidGeometryBoxSelectOverlay : Grid
    {
        private readonly BoxSurface _surface;
        private readonly TextBlock _statusLabel;
        private readonly Button _cancelBtn;
        private Point _dragStart;
        private Point _dragEnd;
        private bool _isDragging;
        private bool _isBusy;

        public SolidGeometryBoxSelectOverlay()
        {
            Background = Brushes.Transparent;
            Cursor = Cursors.Cross;
            Stylus.SetIsPressAndHoldEnabled(this, false);
            Stylus.SetIsFlicksEnabled(this, false);

            _surface = new BoxSurface();
            Children.Add(_surface);

            var bar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 12, 0, 0),
                Background = new SolidColorBrush(Color.FromArgb(248, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(147, 197, 253)),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 7, 12, 7)
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusLabel = new TextBlock
            {
                Text = "AI 识别：按住拖动框选页面上手绘的平面或立体图形，松手自动识别",
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 58, 138)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            stack.Children.Add(_statusLabel);

            _cancelBtn = new Button
            {
                Content = "退出框选",
                Height = 30,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromRgb(241, 245, 249)),
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1)
            };
            _cancelBtn.Click += (s, e) =>
            {
                Reset();
                ExitRequested?.Invoke(this, EventArgs.Empty);
            };
            stack.Children.Add(_cancelBtn);

            bar.Child = stack;
            Children.Add(bar);
        }

        public event EventHandler<Rect> BoxSelected;
        public event EventHandler ExitRequested;

        public void Reset()
        {
            _isDragging = false;
            _isBusy = false;
            _cancelBtn.IsEnabled = true;
            Cursor = Cursors.Cross;
            _surface.SelectionRect = Rect.Empty;
            SetStatus("AI 识别：按住拖动框选页面上手绘的平面或立体图形，松手自动识别", isWarning: false);
        }

        public void SetBusy(bool busy, string message = null)
        {
            _isBusy = busy;
            _cancelBtn.IsEnabled = !busy;
            Cursor = busy ? Cursors.Wait : Cursors.Cross;
            if (!busy) _surface.SelectionRect = Rect.Empty;
            if (!string.IsNullOrWhiteSpace(message))
                SetStatus(message, isWarning: false);
        }

        public void SetStatus(string message, bool isWarning = false)
        {
            _statusLabel.Text = message ?? string.Empty;
            _statusLabel.Foreground = isWarning
                ? new SolidColorBrush(Color.FromRgb(180, 83, 9))
                : new SolidColorBrush(Color.FromRgb(30, 58, 138));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (_isBusy || e.OriginalSource != _surface)
            {
                base.OnMouseLeftButtonDown(e);
                return;
            }
            _dragStart = e.GetPosition(_surface);
            _dragEnd = _dragStart;
            _isDragging = true;
            _surface.SelectionRect = new Rect(_dragStart, _dragEnd);
            _surface.CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_isDragging || _isBusy || e.LeftButton != MouseButtonState.Pressed)
            {
                base.OnMouseMove(e);
                return;
            }
            _dragEnd = e.GetPosition(_surface);
            _surface.SelectionRect = new Rect(_dragStart, _dragEnd);
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (!_isDragging)
            {
                base.OnMouseLeftButtonUp(e);
                return;
            }
            _isDragging = false;
            _dragEnd = e.GetPosition(_surface);
            if (_surface.IsMouseCaptured) _surface.ReleaseMouseCapture();

            Rect rect = new Rect(_dragStart, _dragEnd);
            if (rect.Width < 16 || rect.Height < 16)
            {
                _surface.SelectionRect = Rect.Empty;
                SetStatus("框选区域太小，请按住拖动框选完整的手绘图形", isWarning: true);
                e.Handled = true;
                return;
            }

            _surface.SelectionRect = rect;
            BoxSelected?.Invoke(this, rect);
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            _isDragging = false;
            if (!_isBusy) _surface.SelectionRect = Rect.Empty;
            base.OnLostMouseCapture(e);
        }

        private sealed class BoxSurface : FrameworkElement
        {
            private Rect _selectionRect = Rect.Empty;
            private static readonly DashStyle MarqueeDash = new DashStyle(new double[] { 6, 4 }, 0);

            public Rect SelectionRect
            {
                get => _selectionRect;
                set
                {
                    _selectionRect = value;
                    InvalidateVisual();
                }
            }

            protected override void OnRender(DrawingContext dc)
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(18, 15, 23, 42)), null,
                    new Rect(0, 0, ActualWidth, ActualHeight));

                if (_selectionRect.IsEmpty || _selectionRect.Width < 2 || _selectionRect.Height < 2)
                    return;

                var fill = new SolidColorBrush(Color.FromArgb(36, 37, 99, 235));
                var pen = new Pen(new SolidColorBrush(Color.FromRgb(37, 99, 235)), 2.2) { DashStyle = MarqueeDash };
                dc.DrawRoundedRectangle(fill, pen, _selectionRect, 4, 4);

                var dotBrush = new SolidColorBrush(Color.FromRgb(37, 99, 235));
                var dotPen = new Pen(Brushes.White, 1.5);
                Point[] corners =
                {
                    _selectionRect.TopLeft, _selectionRect.TopRight,
                    _selectionRect.BottomLeft, _selectionRect.BottomRight
                };
                foreach (Point c in corners)
                    dc.DrawEllipse(dotBrush, dotPen, c, 4.0, 4.0);
            }
        }
    }
}
