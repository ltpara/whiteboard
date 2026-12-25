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
    /// Unclipped, canvas-native selectable/movable/resizable host for interactive elements
    /// (SolidGeometryWorkspace, FunctionGraph, 2D recognized vector shapes).
    /// Critically sets ClipToBounds=false so floating toolbars (e.g. SolidGeometryToolbar)
    /// render cleanly below/above the element without ever being clipped.
    /// </summary>
    internal sealed class MiniBoardCanvasItem : Grid
    {
        private readonly Border _selectionOutline;
        private readonly Border _dragHandlePill;
        private readonly Thumb _resizeThumb;
        private readonly Border _simpleActionBar;
        private readonly StackPanel _simpleActionStack;
        private bool _isSelected;
        private bool _isDragging;
        private Point _dragStartOnCanvas;
        private double _startLeft;
        private double _startTop;

        public UIElement ContentElement { get; }
        public double MinItemWidth { get; set; } = 120;
        public double MinItemHeight { get; set; } = 100;

        public event Action<MiniBoardCanvasItem> Selected;
        public event Action<MiniBoardCanvasItem> BoundsChanged;
        public event Action<MiniBoardCanvasItem> BringToFrontRequested;
        public event Action<MiniBoardCanvasItem> CloneRequested;
        public event Action<MiniBoardCanvasItem> DeleteRequested;

        public MiniBoardCanvasItem(
            UIElement content,
            double width,
            double height,
            bool showBuiltInActionBar = false,
            string dragLabel = "拖动移动")
        {
            ContentElement = content ?? throw new ArgumentNullException(nameof(content));
            Width = Math.Max(MinItemWidth, width);
            Height = Math.Max(MinItemHeight, height);
            Background = Brushes.Transparent;
            ClipToBounds = false;
            SnapsToDevicePixels = true;

            // Main content (unclipped so SolidGeometryWorkspace's floating toolbar renders outside bounds)
            Children.Add(content);

            // Selection frame (hit-test transparent so clicks pass through to 3D viewport / sliders)
            _selectionOutline = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
                BorderThickness = new Thickness(1.5),
                CornerRadius = new CornerRadius(10),
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            Children.Add(_selectionOutline);

            // Compact top-left drag pill (visible when selected so dragging doesn't conflict with 3D orbit)
            _dragHandlePill = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(6, -26, 0, 0),
                Padding = new Thickness(8, 3, 8, 3),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(235, 37, 99, 235)),
                Cursor = Cursors.SizeAll,
                Visibility = Visibility.Collapsed,
                ToolTip = "按住拖动移动位置",
                Child = new TextBlock
                {
                    Text = "⠿ " + dragLabel,
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                }
            };
            _dragHandlePill.MouseLeftButtonDown += DragHandle_MouseLeftButtonDown;
            _dragHandlePill.MouseMove += DragHandle_MouseMove;
            _dragHandlePill.MouseLeftButtonUp += DragHandle_MouseLeftButtonUp;
            _dragHandlePill.LostMouseCapture += DragHandle_LostMouseCapture;
            Children.Add(_dragHandlePill);

            // Bottom-right resize handle (visible when selected)
            _resizeThumb = new Thumb
            {
                Width = 16,
                Height = 16,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -6, -6),
                Cursor = Cursors.SizeNWSE,
                Visibility = Visibility.Collapsed,
                ToolTip = "拖动调整大小",
                Template = CreateResizeHandleTemplate()
            };
            _resizeThumb.DragDelta += (s, e) =>
            {
                Width = Math.Max(MinItemWidth, Width + e.HorizontalChange);
                Height = Math.Max(MinItemHeight, Height + e.VerticalChange);
                BoundsChanged?.Invoke(this);
            };
            Children.Add(_resizeThumb);

            // Optional floating bottom action bar for items that don't bring their own (e.g. 2D shapes, Function cards)
            _simpleActionStack = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _simpleActionBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, -46),
                Padding = new Thickness(6, 4, 6, 4),
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 16,
                    ShadowDepth = 4,
                    Direction = 270,
                    Opacity = 0.16,
                    Color = Color.FromRgb(15, 23, 42)
                },
                Child = _simpleActionStack
            };

            if (showBuiltInActionBar)
            {
                AddActionButton("置顶", "置于最前", () => BringToFrontRequested?.Invoke(this));
                AddActionButton("克隆", "复制一份", () => CloneRequested?.Invoke(this));
                AddActionButton("删除", "从画布移除", () => DeleteRequested?.Invoke(this), isDanger: true);
                Children.Add(_simpleActionBar);
            }

            PreviewMouseDown += (s, e) =>
            {
                Selected?.Invoke(this);
            };
        }

        public bool IsSelected => _isSelected;

        public void SetSelected(bool selected)
        {
            _isSelected = selected;
            Visibility vis = selected ? Visibility.Visible : Visibility.Collapsed;
            _selectionOutline.Visibility = vis;
            _dragHandlePill.Visibility = vis;
            _resizeThumb.Visibility = vis;
            if (Children.Contains(_simpleActionBar))
                _simpleActionBar.Visibility = vis;
        }

        public void AddActionButton(string label, string toolTip, Action onClick, bool isPrimary = false, bool isDanger = false, bool insertFirst = false)
        {
            var btn = new Button
            {
                Content = label,
                ToolTip = toolTip,
                Height = 28,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(2, 0, 2, 0),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand,
                Background = isPrimary
                    ? new SolidColorBrush(Color.FromRgb(37, 99, 235))
                    : (isDanger ? new SolidColorBrush(Color.FromRgb(254, 242, 242)) : Brushes.Transparent),
                Foreground = isPrimary
                    ? Brushes.White
                    : (isDanger ? new SolidColorBrush(Color.FromRgb(220, 38, 38)) : new SolidColorBrush(Color.FromRgb(30, 41, 59))),
                BorderBrush = isDanger ? new SolidColorBrush(Color.FromRgb(254, 202, 202)) : Brushes.Transparent,
                BorderThickness = new Thickness(1)
            };
            btn.Click += (s, e) =>
            {
                e.Handled = true;
                onClick?.Invoke();
            };

            if (insertFirst)
                _simpleActionStack.Children.Insert(0, btn);
            else
                _simpleActionStack.Children.Add(btn);
        }

        public void EnableBodyDrag()
        {
            MouseLeftButtonDown += DragHandle_MouseLeftButtonDown;
            MouseMove += DragHandle_MouseMove;
            MouseLeftButtonUp += DragHandle_MouseLeftButtonUp;
            LostMouseCapture += DragHandle_LostMouseCapture;
            Cursor = Cursors.SizeAll;
        }

        private bool IsInteractiveChromeSource(DependencyObject source)
        {
            DependencyObject current = source;
            while (current != null && !ReferenceEquals(current, this))
            {
                if (current is ButtonBase || current is Thumb || ReferenceEquals(current, _simpleActionBar))
                    return true;
                current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        private void DragHandle_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInteractiveChromeSource(e.OriginalSource as DependencyObject)) return;
            if (Parent is Canvas canvas)
            {
                Selected?.Invoke(this);
                var handle = (UIElement)sender;
                if (!handle.CaptureMouse()) return;
                _isDragging = true;
                _dragStartOnCanvas = e.GetPosition(canvas);
                _startLeft = Canvas.GetLeft(this);
                _startTop = Canvas.GetTop(this);
                if (double.IsNaN(_startLeft)) _startLeft = 0;
                if (double.IsNaN(_startTop)) _startTop = 0;
                e.Handled = true;
            }
        }

        private void DragHandle_MouseMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging || !(Parent is Canvas canvas)) return;
            if (e.LeftButton != MouseButtonState.Pressed)
            {
                _isDragging = false;
                if (sender is UIElement handle && handle.IsMouseCaptured)
                    handle.ReleaseMouseCapture();
                return;
            }
            Point pos = e.GetPosition(canvas);
            double dx = pos.X - _dragStartOnCanvas.X;
            double dy = pos.Y - _dragStartOnCanvas.Y;

            // Allow cards to be dragged freely across the board and partially tucked toward edges
            // while always keeping a generous visible grab region and the top drag handle reachable.
            double canvasW = Math.Max(320, canvas.ActualWidth);
            double canvasH = Math.Max(240, canvas.ActualHeight);
            double keepVisibleX = Math.Min(Math.Max(140, Width * 0.35), Width);
            double keepVisibleY = Math.Min(Math.Max(110, Height * 0.30), Height);

            double minLeft = -(Width - keepVisibleX);
            double maxLeft = Math.Max(minLeft, canvasW - keepVisibleX);
            double minTop = 34; // Keeps top-left drag pill (-26px) safely inside the top edge
            double maxTop = Math.Max(minTop, canvasH - keepVisibleY);

            double nextLeft = Math.Max(minLeft, Math.Min(maxLeft, _startLeft + dx));
            double nextTop = Math.Max(minTop, Math.Min(maxTop, _startTop + dy));
            Canvas.SetLeft(this, nextLeft);
            Canvas.SetTop(this, nextTop);

            // When card is tucked past the left edge, slide the drag pill rightward so it stays visible
            double pillOffsetX = nextLeft < 8 ? Math.Min(Width - 110, 8 - nextLeft) : 6;
            _dragHandlePill.Margin = new Thickness(Math.Max(6, pillOffsetX), -26, 0, 0);

            BoundsChanged?.Invoke(this);
        }

        private void DragHandle_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            if (sender is UIElement handle && handle.IsMouseCaptured)
                handle.ReleaseMouseCapture();
            e.Handled = true;
        }

        private void DragHandle_LostMouseCapture(object sender, MouseEventArgs e)
        {
            _isDragging = false;
        }

        private static ControlTemplate CreateResizeHandleTemplate()
        {
            var template = new ControlTemplate(typeof(Thumb));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.BackgroundProperty, Brushes.White);
            border.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(37, 99, 235)));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            template.VisualTree = border;
            return template;
        }
    }
}
