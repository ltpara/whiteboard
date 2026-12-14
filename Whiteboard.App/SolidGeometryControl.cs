using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal sealed class SolidGeometryChangedEventArgs : EventArgs
    {
        public SolidGeometryChangedEventArgs(BoardSolidGeometry previous, BoardSolidGeometry current, string operation)
        {
            Previous = previous.Clone();
            Current = current.Clone();
            Operation = operation;
        }

        public BoardSolidGeometry Previous { get; }
        public BoardSolidGeometry Current { get; }
        public string Operation { get; }
    }

    internal sealed class SolidGeometryControl : Grid
    {
        private readonly ComboBox _kindSelector;
        private readonly CheckBox _sectionToggle;
        private readonly Slider _sectionSlider;
        private readonly ComboBox _columnsSelector;
        private readonly ComboBox _rowsSelector;
        private readonly ComboBox _layersSelector;
        private readonly StackPanel _stackDimensions;
        private readonly SolidGeometryCanvas _drawing;
        private BoardSolidGeometry _geometry;
        private BoardSolidGeometry _controlEditStart;
        private string _controlEditOperation;
        private bool _initializing = true;

        public SolidGeometryControl(BoardSolidGeometry geometry, bool interactive)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            Width = BoardSolidGeometry.DrawingWidth;
            Height = BoardSolidGeometry.DefaultElementHeight;
            Background = Brushes.Transparent;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(38) });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardSolidGeometry.DrawingHeight) });

            var header = new DockPanel { Margin = new Thickness(7, 2, 7, 2), LastChildFill = true };
            _kindSelector = new ComboBox
            {
                Width = 132,
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = interactive,
                ItemsSource = new[] { "立方体", "长方体", "圆柱", "三棱柱", "单位立方体堆叠" },
                SelectedIndex = (int)_geometry.Kind
            };
            _kindSelector.SelectionChanged += KindSelector_SelectionChanged;
            DockPanel.SetDock(_kindSelector, Dock.Left);
            header.Children.Add(_kindSelector);
            header.Children.Add(new TextBlock
            {
                Text = "Shift + 拖动可旋转立体",
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.FromRgb(82, 94, 112)),
                VerticalAlignment = VerticalAlignment.Center
            });
            Children.Add(header);

            var controls = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(7, 1, 7, 1),
                VerticalAlignment = VerticalAlignment.Center
            };
            _sectionToggle = new CheckBox
            {
                Content = "截面",
                Width = 52,
                VerticalAlignment = VerticalAlignment.Center,
                IsEnabled = interactive,
                IsChecked = _geometry.SectionEnabled,
                ToolTip = "显示立体的水平截面"
            };
            _sectionToggle.Click += SectionToggle_Click;
            controls.Children.Add(_sectionToggle);
            controls.Children.Add(new TextBlock
            {
                Text = "高度",
                Width = 34,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(82, 94, 112))
            });
            _sectionSlider = new Slider
            {
                Minimum = 0.1,
                Maximum = 0.9,
                Value = _geometry.SectionPosition,
                Width = 82,
                Height = 24,
                IsEnabled = interactive && _geometry.SectionEnabled,
                ToolTip = "调整水平截面在立体中的高度"
            };
            _sectionSlider.ValueChanged += SectionSlider_ValueChanged;
            _sectionSlider.PreviewMouseLeftButtonDown += (sender, args) => BeginControlEdit("调整截面高度");
            _sectionSlider.PreviewMouseLeftButtonUp += (sender, args) => EndControlEdit();
            _sectionSlider.PreviewKeyDown += (sender, args) => BeginControlEdit("调整截面高度");
            _sectionSlider.PreviewKeyUp += (sender, args) => EndControlEdit();
            controls.Children.Add(_sectionSlider);

            _stackDimensions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            _stackDimensions.Children.Add(new TextBlock
            {
                Text = "列 × 行 × 层",
                Margin = new Thickness(0, 0, 3, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(82, 94, 112))
            });
            _columnsSelector = CreateDimensionSelector("堆叠列数");
            _rowsSelector = CreateDimensionSelector("堆叠行数");
            _layersSelector = CreateDimensionSelector("堆叠层数");
            _columnsSelector.SelectedIndex = _geometry.StackColumns - 1;
            _rowsSelector.SelectedIndex = _geometry.StackRows - 1;
            _layersSelector.SelectedIndex = _geometry.StackLayers - 1;
            _columnsSelector.SelectionChanged += StackDimension_SelectionChanged;
            _rowsSelector.SelectionChanged += StackDimension_SelectionChanged;
            _layersSelector.SelectionChanged += StackDimension_SelectionChanged;
            _stackDimensions.Children.Add(_columnsSelector);
            _stackDimensions.Children.Add(_rowsSelector);
            _stackDimensions.Children.Add(_layersSelector);
            controls.Children.Add(_stackDimensions);
            Grid.SetRow(controls, 1);
            Children.Add(controls);

            _drawing = new SolidGeometryCanvas(_geometry, interactive);
            _drawing.RotationStarted += Drawing_RotationStarted;
            _drawing.PreviewChanged += Drawing_PreviewChanged;
            _drawing.Committed += Drawing_Committed;
            Grid.SetRow(_drawing, 2);
            Children.Add(_drawing);
            RefreshControlVisibility();
            _initializing = false;
        }

        public event EventHandler<SolidGeometryChangedEventArgs> RotationStarted;
        public event EventHandler<SolidGeometryChangedEventArgs> PreviewChanged;
        public event EventHandler<SolidGeometryChangedEventArgs> Committed;

        public BoardSolidGeometry Geometry => _geometry.Clone();

        public void SetGeometry(BoardSolidGeometry geometry)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            _initializing = true;
            _kindSelector.SelectedIndex = (int)_geometry.Kind;
            _sectionToggle.IsChecked = _geometry.SectionEnabled;
            _sectionSlider.Value = _geometry.SectionPosition;
            _columnsSelector.SelectedIndex = _geometry.StackColumns - 1;
            _rowsSelector.SelectedIndex = _geometry.StackRows - 1;
            _layersSelector.SelectedIndex = _geometry.StackLayers - 1;
            _drawing.SetGeometry(_geometry);
            RefreshControlVisibility();
            _initializing = false;
        }

        internal void BeginRotationEdit() => _drawing.BeginRotationEdit();
        internal void UpdateRotationEdit(double horizontalDelta, double verticalDelta) =>
            _drawing.UpdateRotationEdit(horizontalDelta, verticalDelta);
        internal void EndRotationEdit() => _drawing.EndRotationEdit();

        private static ComboBox CreateDimensionSelector(string toolTip) => new ComboBox
        {
            Width = 34,
            Height = 24,
            Margin = new Thickness(1, 0, 1, 0),
            IsEnabled = true,
            ItemsSource = new[] { "1", "2", "3", "4", "5" },
            ToolTip = toolTip
        };

        private void KindSelector_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing || !_kindSelector.IsEnabled || _kindSelector.SelectedIndex < 0) return;
            ApplyDiscreteEdit("更改立体类型", geometry => geometry.SetKind((SolidGeometryKind)_kindSelector.SelectedIndex));
            RefreshControlVisibility();
        }

        private void SectionToggle_Click(object sender, RoutedEventArgs e)
        {
            if (_initializing || !_sectionToggle.IsEnabled) return;
            ApplyDiscreteEdit("切换截面显示", geometry => geometry.SetSectionEnabled(_sectionToggle.IsChecked == true));
            _sectionSlider.IsEnabled = _sectionToggle.IsEnabled && _geometry.SectionEnabled;
        }

        private void SectionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_initializing || !_sectionSlider.IsEnabled) return;
            if (_controlEditStart == null) BeginControlEdit("调整截面高度");
            _geometry.SetSectionPosition(_sectionSlider.Value);
            UpdateDrawing();
            RaisePreview(_controlEditStart, _controlEditOperation);
        }

        private void StackDimension_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_initializing || !_columnsSelector.IsEnabled || _columnsSelector.SelectedIndex < 0 ||
                _rowsSelector.SelectedIndex < 0 || _layersSelector.SelectedIndex < 0) return;
            ApplyDiscreteEdit("调整单位立方体堆叠", geometry => geometry.SetStackDimensions(
                _columnsSelector.SelectedIndex + 1, _rowsSelector.SelectedIndex + 1, _layersSelector.SelectedIndex + 1));
        }

        private void ApplyDiscreteEdit(string operation, Action<BoardSolidGeometry> edit)
        {
            BoardSolidGeometry previous = _geometry.Clone();
            edit(_geometry);
            if (SameState(previous, _geometry)) return;
            UpdateDrawing();
            var change = new SolidGeometryChangedEventArgs(previous, _geometry, operation);
            PreviewChanged?.Invoke(this, change);
            Committed?.Invoke(this, change);
        }

        private void BeginControlEdit(string operation)
        {
            if (_controlEditStart != null) return;
            _controlEditStart = _geometry.Clone();
            _controlEditOperation = operation;
        }

        private void EndControlEdit()
        {
            if (_controlEditStart == null) return;
            BoardSolidGeometry previous = _controlEditStart;
            string operation = _controlEditOperation;
            _controlEditStart = null;
            _controlEditOperation = null;
            if (!SameState(previous, _geometry))
                Committed?.Invoke(this, new SolidGeometryChangedEventArgs(previous, _geometry, operation));
        }

        private void Drawing_RotationStarted(object sender, SolidGeometryChangedEventArgs e) =>
            RotationStarted?.Invoke(this, e);

        private void Drawing_PreviewChanged(object sender, SolidGeometryChangedEventArgs e)
        {
            _geometry = e.Current.Clone();
            UpdateControlValues();
            PreviewChanged?.Invoke(this, e);
        }

        private void Drawing_Committed(object sender, SolidGeometryChangedEventArgs e)
        {
            _geometry = e.Current.Clone();
            UpdateControlValues();
            Committed?.Invoke(this, e);
        }

        private void UpdateDrawing() => _drawing.SetGeometry(_geometry);

        private void UpdateControlValues()
        {
            _initializing = true;
            _kindSelector.SelectedIndex = (int)_geometry.Kind;
            _sectionToggle.IsChecked = _geometry.SectionEnabled;
            _sectionSlider.Value = _geometry.SectionPosition;
            _columnsSelector.SelectedIndex = _geometry.StackColumns - 1;
            _rowsSelector.SelectedIndex = _geometry.StackRows - 1;
            _layersSelector.SelectedIndex = _geometry.StackLayers - 1;
            RefreshControlVisibility();
            _initializing = false;
        }

        private void RefreshControlVisibility()
        {
            _stackDimensions.Visibility = _geometry.Kind == SolidGeometryKind.StackedCubes
                ? Visibility.Visible : Visibility.Collapsed;
            _sectionSlider.IsEnabled = _sectionToggle.IsEnabled && _geometry.SectionEnabled;
            bool stackEnabled = _kindSelector.IsEnabled && _geometry.Kind == SolidGeometryKind.StackedCubes;
            _columnsSelector.IsEnabled = stackEnabled;
            _rowsSelector.IsEnabled = stackEnabled;
            _layersSelector.IsEnabled = stackEnabled;
        }

        private void RaisePreview(BoardSolidGeometry previous, string operation)
        {
            if (previous == null) return;
            PreviewChanged?.Invoke(this, new SolidGeometryChangedEventArgs(previous, _geometry, operation));
        }

        private static bool SameState(BoardSolidGeometry first, BoardSolidGeometry second) =>
            first.Kind == second.Kind && first.YawDegrees == second.YawDegrees &&
            first.PitchDegrees == second.PitchDegrees && first.SectionEnabled == second.SectionEnabled &&
            first.SectionPosition == second.SectionPosition && first.StackColumns == second.StackColumns &&
            first.StackRows == second.StackRows && first.StackLayers == second.StackLayers;
    }

    internal sealed class SolidGeometryCanvas : FrameworkElement
    {
        private BoardSolidGeometry _geometry;
        private readonly bool _interactive;
        private BoardSolidGeometry _rotationStart;
        private Point _lastPointer;

        public SolidGeometryCanvas(BoardSolidGeometry geometry, bool interactive)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            _interactive = interactive;
            Width = BoardSolidGeometry.DrawingWidth;
            Height = BoardSolidGeometry.DrawingHeight;
            Focusable = interactive;
            Cursor = interactive ? Cursors.Arrow : Cursors.Arrow;
            SnapsToDevicePixels = true;
        }

        public event EventHandler<SolidGeometryChangedEventArgs> RotationStarted;
        public event EventHandler<SolidGeometryChangedEventArgs> PreviewChanged;
        public event EventHandler<SolidGeometryChangedEventArgs> Committed;

        public void SetGeometry(BoardSolidGeometry geometry)
        {
            _geometry = (geometry ?? new BoardSolidGeometry()).Clone();
            InvalidateVisual();
        }

        internal void BeginRotationEdit()
        {
            if (!_interactive || _rotationStart != null) return;
            _rotationStart = _geometry.Clone();
            RotationStarted?.Invoke(this, new SolidGeometryChangedEventArgs(_rotationStart, _geometry, "旋转立体"));
        }

        internal void UpdateRotationEdit(double horizontalDelta, double verticalDelta)
        {
            if (_rotationStart == null) return;
            _geometry.Rotate(horizontalDelta * 0.8, verticalDelta * 0.55);
            InvalidateVisual();
            PreviewChanged?.Invoke(this, new SolidGeometryChangedEventArgs(_rotationStart, _geometry, "旋转立体"));
        }

        internal void EndRotationEdit()
        {
            if (_rotationStart == null) return;
            BoardSolidGeometry previous = _rotationStart;
            _rotationStart = null;
            if (!SameRotation(previous, _geometry))
                Committed?.Invoke(this, new SolidGeometryChangedEventArgs(previous, _geometry, "旋转立体"));
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (!_interactive || (Keyboard.Modifiers & ModifierKeys.Shift) == 0)
            {
                base.OnMouseLeftButtonDown(e);
                return;
            }
            _lastPointer = e.GetPosition(this);
            BeginRotationEdit();
            CaptureMouse();
            Cursor = Cursors.SizeAll;
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_rotationStart != null && e.LeftButton == MouseButtonState.Pressed)
            {
                Point current = e.GetPosition(this);
                UpdateRotationEdit(current.X - _lastPointer.X, current.Y - _lastPointer.Y);
                _lastPointer = current;
                e.Handled = true;
                return;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            if (_rotationStart == null)
            {
                base.OnMouseLeftButtonUp(e);
                return;
            }
            EndRotationEdit();
            ReleaseMouseCapture();
            Cursor = Cursors.Arrow;
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            if (_rotationStart != null) EndRotationEdit();
            Cursor = Cursors.Arrow;
            base.OnLostMouseCapture(e);
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            SolidGeometryView.Draw(drawingContext, _geometry, new Rect(0, 0, ActualWidth, ActualHeight));
        }

        private static bool SameRotation(BoardSolidGeometry first, BoardSolidGeometry second) =>
            first.YawDegrees == second.YawDegrees && first.PitchDegrees == second.PitchDegrees;
    }
}
