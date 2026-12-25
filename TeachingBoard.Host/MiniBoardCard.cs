using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace TeachingBoard.Host
{
    /// <summary>
    /// Canvas-native floating interactive card (sleek rounded chrome matching Whiteboard.App).
    /// </summary>
    internal sealed class MiniBoardCard : Border
    {
        private readonly Border _headerBorder;
        private readonly TextBlock _titleText;
        private readonly StackPanel _actionsPanel;
        private readonly ContentPresenter _bodyHost;
        private Point _dragStartOnCanvas;
        private double _startLeft;
        private double _startTop;
        private bool _isDragging;
        private bool _isDark;

        public event Action<MiniBoardCard> DeleteRequested;
        public event Action<MiniBoardCard> BringToFrontRequested;

        public MiniBoardCard(string title, UIElement content, double width, double height)
        {
            Width = Math.Max(260, width);
            Height = Math.Max(180, height);
            CornerRadius = new CornerRadius(16);
            BorderThickness = new Thickness(1.25);
            Background = Brushes.White;
            BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240));
            SnapsToDevicePixels = true;
            Effect = new DropShadowEffect
            {
                BlurRadius = 24,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.14,
                Color = Color.FromRgb(15, 23, 42)
            };

            var rootGrid = new Grid();
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            rootGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _headerBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(238, 248, 250, 252)),
                CornerRadius = new CornerRadius(15, 15, 0, 0),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 0, 8, 0),
                Cursor = Cursors.SizeAll
            };

            var headerDock = new DockPanel { LastChildFill = true };

            _actionsPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(_actionsPanel, Dock.Right);

            var closeBtn = CreateMiniPillButton("×", "移除卡片", isDanger: true);
            closeBtn.Tag = "danger";
            closeBtn.Click += (s, e) => DeleteRequested?.Invoke(this);
            _actionsPanel.Children.Add(closeBtn);
            headerDock.Children.Add(_actionsPanel);

            var titleStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            titleStack.Children.Add(new Border
            {
                Width = 6,
                Height = 6,
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            _titleText = new TextBlock
            {
                Text = title ?? string.Empty,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            titleStack.Children.Add(_titleText);
            headerDock.Children.Add(titleStack);

            _headerBorder.Child = headerDock;
            _headerBorder.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            _headerBorder.MouseMove += Header_MouseMove;
            _headerBorder.MouseLeftButtonUp += Header_MouseLeftButtonUp;
            _headerBorder.LostMouseCapture += Header_LostMouseCapture;
            Grid.SetRow(_headerBorder, 0);
            rootGrid.Children.Add(_headerBorder);

            var bodyContainer = new Grid { ClipToBounds = true };
            _bodyHost = new ContentPresenter
            {
                Content = content,
                Margin = new Thickness(4)
            };
            bodyContainer.Children.Add(_bodyHost);

            var resizeThumb = new Thumb
            {
                Width = 18,
                Height = 18,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Cursor = Cursors.SizeNWSE,
                Opacity = 0.6,
                ToolTip = "拖动调整大小"
            };
            resizeThumb.DragDelta += (s, e) =>
            {
                Width = Math.Max(260, Width + e.HorizontalChange);
                Height = Math.Max(180, Height + e.VerticalChange);
            };
            bodyContainer.Children.Add(resizeThumb);

            Grid.SetRow(bodyContainer, 1);
            rootGrid.Children.Add(bodyContainer);

            Child = rootGrid;
            PreviewMouseDown += (s, e) => BringToFrontRequested?.Invoke(this);
            MouseEnter += (s, e) => BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246));
            MouseLeave += (s, e) => ApplyBorderColor();
        }

        public void AddHeaderAction(string text, string toolTip, Action onClick)
        {
            Button btn = CreateMiniPillButton(text, toolTip, isDanger: false);
            btn.Tag = "action";
            ApplyActionButtonTheme(btn, _isDark);
            btn.Click += (s, e) => onClick?.Invoke();
            _actionsPanel.Children.Insert(Math.Max(0, _actionsPanel.Children.Count - 1), btn);
        }

        public void SetDarkTheme(bool isDark)
        {
            _isDark = isDark;
            Background = isDark
                ? new SolidColorBrush(Color.FromArgb(235, 17, 36, 28))
                : Brushes.White;
            ApplyBorderColor();
            _headerBorder.Background = isDark
                ? new SolidColorBrush(Color.FromArgb(240, 22, 46, 36))
                : new SolidColorBrush(Color.FromArgb(238, 248, 250, 252));
            _headerBorder.BorderBrush = isDark
                ? new SolidColorBrush(Color.FromArgb(48, 255, 255, 255))
                : new SolidColorBrush(Color.FromRgb(226, 232, 240));
            _titleText.Foreground = isDark
                ? new SolidColorBrush(Color.FromRgb(226, 232, 240))
                : new SolidColorBrush(Color.FromRgb(30, 41, 59));
            foreach (UIElement child in _actionsPanel.Children)
            {
                if (child is Button btn)
                    ApplyActionButtonTheme(btn, isDark);
            }
        }

        private static void ApplyActionButtonTheme(Button btn, bool isDark)
        {
            bool isDanger = string.Equals(btn.Tag as string, "danger", StringComparison.Ordinal);
            if (isDanger)
            {
                btn.Foreground = isDark
                    ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
                    : new SolidColorBrush(Color.FromRgb(220, 38, 38));
            }
            else
            {
                btn.Foreground = isDark
                    ? new SolidColorBrush(Color.FromRgb(203, 213, 225))
                    : new SolidColorBrush(Color.FromRgb(71, 85, 105));
            }
        }

        private void ApplyBorderColor()
        {
            BorderBrush = _isDark
                ? new SolidColorBrush(Color.FromArgb(56, 255, 255, 255))
                : new SolidColorBrush(Color.FromRgb(226, 232, 240));
        }

        private static Button CreateMiniPillButton(string text, string toolTip, bool isDanger)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = toolTip,
                Height = 24,
                MinWidth = 24,
                Padding = new Thickness(7, 0, 7, 0),
                Margin = new Thickness(4, 0, 0, 0),
                FontSize = 11.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = isDanger
                    ? new SolidColorBrush(Color.FromRgb(220, 38, 38))
                    : new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            return btn;
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            BringToFrontRequested?.Invoke(this);
            if (!(Parent is Canvas canvas)) return;
            if (!_headerBorder.CaptureMouse()) return;
            _isDragging = true;
            _dragStartOnCanvas = e.GetPosition(canvas);
            _startLeft = Canvas.GetLeft(this);
            if (double.IsNaN(_startLeft)) _startLeft = 0;
            _startTop = Canvas.GetTop(this);
            if (double.IsNaN(_startTop)) _startTop = 0;
            e.Handled = true;
        }

        private void Header_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || !(Parent is Canvas canvas)) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _isDragging = false;
                if (_headerBorder.IsMouseCaptured) _headerBorder.ReleaseMouseCapture();
                return;
            }
            Point current = e.GetPosition(canvas);
            double canvasW = Math.Max(320, canvas.ActualWidth);
            double canvasH = Math.Max(240, canvas.ActualHeight);
            double maxLeft = Math.Max(0, canvasW - 120);
            double maxTop = Math.Max(56, canvasH - 80);
            double nextLeft = Math.Max(0, Math.Min(maxLeft, _startLeft + (current.X - _dragStartOnCanvas.X)));
            double nextTop = Math.Max(56, Math.Min(maxTop, _startTop + (current.Y - _dragStartOnCanvas.Y)));
            Canvas.SetLeft(this, nextLeft);
            Canvas.SetTop(this, nextTop);
        }

        private void Header_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            _headerBorder.ReleaseMouseCapture();
        }

        private void Header_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _isDragging = false;
        }
    }
}
