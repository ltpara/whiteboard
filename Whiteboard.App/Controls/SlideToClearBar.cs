using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Whiteboard.App.Controls
{
    /// <summary>
    /// Flagship smart-blackboard "滑动清屏" slide-to-clear progress bar control.
    /// Drag the white chevron handle from left to right across the light-blue track to clear ink.
    /// </summary>
    public sealed class SlideToClearBar : Border
    {
        private const double TrackWidth = 212;
        private const double TrackHeight = 46;
        private const double ThumbInset = 4;
        private const double ThumbWidth = 42;
        private const double ThumbHeight = 38;
        private const double ClearThreshold = 0.82;
        private static readonly Brush PromptBlueBrush = FreezeBrush(new SolidColorBrush(Color.FromRgb(59, 130, 246)));

        private static Brush FreezeBrush(SolidColorBrush brush)
        {
            brush.Freeze();
            return brush;
        }

        private readonly Grid _trackGrid;
        private readonly Border _fillBar;
        private readonly TextBlock _promptText;
        private readonly Border _thumb;
        private readonly TranslateTransform _thumbTransform;

        private bool _dragging;
        private double _dragStartX;
        private double _thumbStartOffset;
        private double _currentOffset;

        public SlideToClearBar()
        {
            Background = new SolidColorBrush(Color.FromRgb(250, 252, 255));
            BorderBrush = new SolidColorBrush(Color.FromRgb(219, 231, 246));
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(16);
            Padding = new Thickness(7);
            SnapsToDevicePixels = true;
            UseLayoutRounding = true;
            Effect = new DropShadowEffect
            {
                Color = Color.FromRgb(15, 23, 42),
                BlurRadius = 22,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.22
            };

            _trackGrid = new Grid
            {
                Width = TrackWidth,
                Height = TrackHeight,
                ClipToBounds = true
            };

            var trackBg = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromRgb(214, 232, 255))
            };
            _trackGrid.Children.Add(trackBg);

            _fillBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Width = 0,
                CornerRadius = new CornerRadius(12),
                IsHitTestVisible = false,
                Background = new LinearGradientBrush(
                    Color.FromRgb(96, 165, 250),
                    Color.FromRgb(59, 130, 246),
                    0)
            };
            _trackGrid.Children.Add(_fillBar);

            _promptText = new TextBlock
            {
                Text = "滑动清屏",
                FontSize = 15,
                FontWeight = FontWeights.Medium,
                Foreground = PromptBlueBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(24, 0, 0, 0),
                IsHitTestVisible = false
            };
            _trackGrid.Children.Add(_promptText);

            _thumbTransform = new TranslateTransform(0, 0);
            var chevron = new Path
            {
                Data = Geometry.Parse("M 0 0 L 6 6 L 0 12"),
                Stroke = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                StrokeThickness = 2.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            _thumb = new Border
            {
                Width = ThumbWidth,
                Height = ThumbHeight,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(ThumbInset, 0, 0, 0),
                CornerRadius = new CornerRadius(10),
                Background = Brushes.White,
                Cursor = Cursors.Hand,
                RenderTransform = _thumbTransform,
                Child = chevron,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(30, 64, 175),
                    BlurRadius = 8,
                    ShadowDepth = 1.5,
                    Opacity = 0.14
                }
            };
            _trackGrid.Children.Add(_thumb);

            Child = _trackGrid;

            _trackGrid.PreviewMouseLeftButtonDown += Track_MouseLeftButtonDown;
            _trackGrid.PreviewMouseMove += Track_MouseMove;
            _trackGrid.PreviewMouseLeftButtonUp += Track_MouseLeftButtonUp;
            _trackGrid.LostMouseCapture += Track_LostMouseCapture;
            Stylus.SetIsPressAndHoldEnabled(_trackGrid, false);
            Stylus.SetIsFlicksEnabled(_trackGrid, false);
        }

        public event EventHandler Cleared;

        private static double MaxTravel => TrackWidth - ThumbWidth - ThumbInset * 2;

        public void Reset()
        {
            _dragging = false;
            _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
            SetOffset(0);
        }

        internal void TriggerClearForTest()
        {
            SetOffset(MaxTravel);
            Cleared?.Invoke(this, EventArgs.Empty);
            Reset();
        }

        private void Track_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            Point p = e.GetPosition(_trackGrid);
            if (p.X > ThumbInset + ThumbWidth + 24) return;
            _thumbTransform.BeginAnimation(TranslateTransform.XProperty, null);
            _dragging = true;
            _dragStartX = p.X;
            _thumbStartOffset = _currentOffset;
            _trackGrid.CaptureMouse();
            e.Handled = true;
        }

        private void Track_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragging || e.LeftButton != MouseButtonState.Pressed) return;
            Point p = e.GetPosition(_trackGrid);
            double next = Math.Max(0, Math.Min(MaxTravel, _thumbStartOffset + (p.X - _dragStartX)));
            SetOffset(next);
            if (next >= MaxTravel * 0.96)
            {
                CompleteClear();
            }
            e.Handled = true;
        }

        private void Track_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            if (_trackGrid.IsMouseCaptured) _trackGrid.ReleaseMouseCapture();

            if (_currentOffset >= MaxTravel * ClearThreshold)
            {
                CompleteClear();
            }
            else
            {
                SpringBack();
            }
            e.Handled = true;
        }

        private void Track_LostMouseCapture(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            SpringBack();
        }

        private void CompleteClear()
        {
            _dragging = false;
            if (_trackGrid.IsMouseCaptured) _trackGrid.ReleaseMouseCapture();
            Cleared?.Invoke(this, EventArgs.Empty);
            Reset();
        }

        private void SetOffset(double offset)
        {
            _currentOffset = Math.Max(0, Math.Min(MaxTravel, offset));
            _thumbTransform.X = _currentOffset;
            double ratio = MaxTravel > 0 ? _currentOffset / MaxTravel : 0;
            _fillBar.Width = _currentOffset > 1 ? Math.Min(TrackWidth, ThumbInset + ThumbWidth + _currentOffset) : 0;

            if (ratio >= ClearThreshold)
            {
                _promptText.Text = "松手清屏";
                _promptText.Foreground = Brushes.White;
                _promptText.Margin = new Thickness(0, 0, 24, 0);
            }
            else
            {
                _promptText.Text = "滑动清屏";
                _promptText.Foreground = PromptBlueBrush;
                _promptText.Margin = new Thickness(24, 0, 0, 0);
            }
        }

        private void SpringBack()
        {
            double from = _currentOffset;
            _currentOffset = 0;
            _fillBar.Width = 0;
            _promptText.Text = "滑动清屏";
            _promptText.Foreground = PromptBlueBrush;
            _promptText.Margin = new Thickness(24, 0, 0, 0);

            var anim = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            _thumbTransform.BeginAnimation(TranslateTransform.XProperty, anim);
        }
    }
}
