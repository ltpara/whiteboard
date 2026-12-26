using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    /// <summary>
    /// Interactive Seewo-style whiteboard function card with live coordinate zoom/reset,
    /// grid & axis-tick toggles, lower-centered printed formula + parameter sliders,
    /// and a crisp 1:1 native-DPI selected-only bottom action toolbar (编辑 / 置顶 / 克隆 / 删除).
    /// </summary>
    internal sealed class FunctionGraphControl : Grid
    {
        private readonly BoardFunctionGraph _graph;
        private readonly FunctionGraphView _plot;
        private readonly FunctionCurveState _curveState;
        private readonly bool _curveStateLoadFailed;
        private readonly TextBlock _formulaText;
        private readonly Button _ticksToggleButton;
        private readonly Button _gridToggleButton;
        private readonly Button _panToggleButton;
        private readonly Path _ticksIcon;
        private readonly Path _gridIcon;
        private readonly Path _panIcon;
        private readonly Grid _plotHost;
        private readonly Grid _floatingToolbarHost;
        private readonly ScaleTransform _toolbarInverseScale;
        private readonly bool _interactive;

        private BoardFunctionGraph _gestureStart;
        private string _activeParameter;
        private bool _panModeEnabled;
        private bool _isPanningPlot;
        private Point _panStartPoint;
        private double _panStartXMin, _panStartXMax, _panStartYMin, _panStartYMax;
        private BoardFunctionGraph _panStartGraph;
        private double _canvasScale = 1.0;
        private bool _placeToolbarBelow = true;
        private bool _suppressSliderEvents;
        private readonly HashSet<TextBox> _editedValueBoxes = new HashSet<TextBox>();
        private readonly HashSet<TextBox> _programmaticValueBoxUpdates = new HashSet<TextBox>();

        internal bool CurveStateLoadFailed => _curveStateLoadFailed;

        public FunctionGraphControl(BoardFunctionGraph graph, double width, double height, bool slidersEnabled = true)
        {
            _graph = graph?.Clone() ?? throw new ArgumentNullException(nameof(graph));
            _graph.Validate();
            bool hasCurveStatePayload = !string.IsNullOrWhiteSpace(_graph.CurveStateJson);
            _curveState = hasCurveStatePayload ? FunctionCurveState.FromJson(_graph.CurveStateJson) : null;
            _curveStateLoadFailed = hasCurveStatePayload &&
                (_curveState == null || !FunctionFamilyAnalyzer.IsCurveStateUsable(_curveState));
            if (_curveStateLoadFailed) _curveState = null;
            _interactive = slidersEnabled;

            Width = width;
            Height = height;
            Background = Brushes.Transparent;
            // Allow selected-only bottom toolbar to float cleanly outside the card bounds without clipping
            ClipToBounds = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
            TextOptions.SetTextHintingMode(this, TextHintingMode.Animated);

            bool compactSide = width < 430;
            var cardRoot = new Grid
            {
                Background = Brushes.White,
                ClipToBounds = true
            };
            cardRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cardRoot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(compactSide ? 152 : 198) });

            // Left column: Coordinate plot + floating Seewo bottom-right toolbar (刻度 / 网格 / 平移 / 复位 / − / +)
            var plotHost = new Grid { ClipToBounds = true, Background = Brushes.White };
            _plotHost = plotHost;
            _plot = new FunctionGraphView(_graph, Math.Max(120, width - (compactSide ? 152 : 198)), Math.Max(100, height), showFormulaFooter: false);
            _plot.Width = double.NaN;
            _plot.Height = double.NaN;
            _plot.HorizontalAlignment = HorizontalAlignment.Stretch;
            _plot.VerticalAlignment = VerticalAlignment.Stretch;
            plotHost.Children.Add(_plot);

            if (slidersEnabled)
            {
                plotHost.MouseWheel += OnPlotHostMouseWheel;
                plotHost.MouseLeftButtonDown += OnPlotHostMouseLeftButtonDown;
                plotHost.MouseRightButtonDown += OnPlotHostMouseRightButtonDown;
                plotHost.MouseMove += OnPlotHostMouseMove;
                plotHost.MouseLeftButtonUp += OnPlotHostMouseUp;
                plotHost.MouseRightButtonUp += OnPlotHostMouseUp;
                plotHost.LostMouseCapture += (s, e) => EndPlotPan();
            }

            var overlayBar = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 8, 8),
                IsEnabled = slidersEnabled,
                Visibility = slidersEnabled ? Visibility.Visible : Visibility.Collapsed
            };

            var togglePill = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = new SolidColorBrush(Color.FromRgb(186, 206, 232)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                Margin = new Thickness(0, 0, 6, 0),
                SnapsToDevicePixels = true
            };
            var toggleRow = new StackPanel { Orientation = Orientation.Horizontal };
            _ticksIcon = CreateVectorIcon("M3,3 L13,3 L13,7 L8,7 L8,13 L3,13 Z M5,5 L5,6.5 M7.5,5 L7.5,6.5 M10,5 L10,6.5 M5,9 L6.5,9 M5,11 L6.5,11");
            _ticksToggleButton = CreateOverlayIconButton(_ticksIcon, "显示/隐藏坐标刻度", () => ToggleAxisTicks());
            _ticksToggleButton.Tag = "ToggleAxisTicks";

            _gridIcon = CreateVectorIcon("M5,2.5 L5,13.5 M11,2.5 L11,13.5 M2.5,5 L13.5,5 M2.5,11 L13.5,11");
            _gridToggleButton = CreateOverlayIconButton(_gridIcon, "显示/隐藏网格线", () => ToggleGrid());
            _gridToggleButton.Tag = "ToggleGrid";

            _panIcon = CreateVectorIcon("M8,2 L8,14 M2,8 L14,8 M6,4 L8,2 L10,4 M6,12 L8,14 L10,12 M4,6 L2,8 L4,10 M12,6 L14,8 L12,10");
            _panToggleButton = CreateOverlayIconButton(_panIcon, "拖拽平移坐标系（或右键直接拖拽）", () => TogglePanMode());
            _panToggleButton.Tag = "TogglePanMode";

            toggleRow.Children.Add(_ticksToggleButton);
            toggleRow.Children.Add(CreateVerticalDivider());
            toggleRow.Children.Add(_gridToggleButton);
            toggleRow.Children.Add(CreateVerticalDivider());
            toggleRow.Children.Add(_panToggleButton);
            togglePill.Child = toggleRow;
            overlayBar.Children.Add(togglePill);

            var zoomPill = new Border
            {
                CornerRadius = new CornerRadius(5),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1),
                Background = Brushes.White,
                SnapsToDevicePixels = true
            };
            var zoomRow = new StackPanel { Orientation = Orientation.Horizontal };
            Button resetBtn = CreateOverlayIconButton(
                CreateVectorIcon("M12.5,8 A4.5,4.5 0 1,1 11.2,4.8 M11.5,2.5 L11.5,5.3 L8.7,5.3"),
                "复位视图", () => ResetView());
            resetBtn.Tag = "ResetView";
            Button zoomOutBtn = CreateOverlayIconButton(
                CreateVectorIcon("M3.5,8 L12.5,8"),
                "缩小图像", () => ZoomBy(1.25));
            zoomOutBtn.Tag = "ZoomOut";
            Button zoomInBtn = CreateOverlayIconButton(
                CreateVectorIcon("M3.5,8 L12.5,8 M8,3.5 L8,12.5"),
                "放大图像", () => ZoomBy(0.8));
            zoomInBtn.Tag = "ZoomIn";

            zoomRow.Children.Add(resetBtn);
            zoomRow.Children.Add(CreateVerticalDivider());
            zoomRow.Children.Add(zoomOutBtn);
            zoomRow.Children.Add(CreateVerticalDivider());
            zoomRow.Children.Add(zoomInBtn);
            zoomPill.Child = zoomRow;
            overlayBar.Children.Add(zoomPill);

            plotHost.Children.Add(overlayBar);
            Grid.SetColumn(plotHost, 0);
            cardRoot.Children.Add(plotHost);

            // Right column: Clean white panel with lower-centered formula + parameter sliders (no blurry hint text!)
            var sideBorder = new Border
            {
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 12, 12, 12)
            };

            var contentBlock = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 24, 0, 0)
            };

            var formulaHeader = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            formulaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            formulaHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _formulaText = new TextBlock
            {
                Text = FormatCurrentFormula(),
                FontFamily = new FontFamily("Cambria Math, Georgia, Microsoft YaHei UI"),
                FontSize = compactSide ? 16 : 18,
                FontWeight = FontWeights.Normal,
                Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42)),
                TextWrapping = TextWrapping.NoWrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            var formulaFit = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Child = _formulaText
            };
            Grid.SetColumn(formulaFit, 0);
            formulaHeader.Children.Add(formulaFit);

            var colorDot = new Ellipse
            {
                Width = 9,
                Height = 9,
                Fill = ResolveCurveBrush(),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 2, 0)
            };
            Grid.SetColumn(colorDot, 1);
            formulaHeader.Children.Add(colorDot);
            contentBlock.Children.Add(formulaHeader);

            var paramPanel = new StackPanel { IsEnabled = slidersEnabled };
            if (!_curveStateLoadFailed && _curveState != null && _curveState.Parameters != null && _curveState.Parameters.Count > 0)
            {
                foreach (FunctionParameterSpec spec in _curveState.Parameters)
                {
                    paramPanel.Children.Add(CreateParameterRow(
                        spec.Name,
                        string.IsNullOrEmpty(spec.DisplaySymbol) ? spec.Name : spec.DisplaySymbol,
                        spec.Minimum,
                        spec.Maximum,
                        spec.Step > 0 ? spec.Step : 0.1,
                        spec.Value,
                        slidersEnabled));
                }
            }
            else if (!_curveStateLoadFailed)
            {
                string[] parameters = { "a", "b", "c" };
                foreach (string name in parameters.Where(value => _plot.ParametersUsed.Contains(value)))
                {
                    double cur = ReadCoefficient(name);
                    double bound = FunctionFamilyAnalyzer.ComputeDefaultParameterBound(cur);
                    paramPanel.Children.Add(CreateParameterRow(name, name, -bound, bound, 0.1, cur, slidersEnabled));
                }
            }
            contentBlock.Children.Add(paramPanel);

            var sideScroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalContentAlignment = VerticalAlignment.Center,
                Content = contentBlock
            };
            sideBorder.Child = sideScroller;
            Grid.SetColumn(sideBorder, 1);
            cardRoot.Children.Add(sideBorder);

            Children.Add(cardRoot);

            // Selected-only Seewo bottom action toolbar (编辑 | 置顶 | 克隆 | 删除), rendered at crisp 1:1 native DPI
            _toolbarInverseScale = new ScaleTransform(1.0, 1.0);
            _floatingToolbarHost = BuildSelectedActionToolbar();
            _floatingToolbarHost.LayoutTransform = _toolbarInverseScale;
            _floatingToolbarHost.Visibility = Visibility.Collapsed;
            Children.Add(_floatingToolbarHost);

            UpdateOverlayToggleStyles();
        }

        public event EventHandler<FunctionGraphParameterChangedEventArgs> ParametersPreviewChanged;
        public event EventHandler<FunctionGraphParameterChangedEventArgs> ParametersCommitted;
        public event EventHandler EditRequested;
        public event EventHandler BringToFrontRequested;
        public event EventHandler CloneRequested;
        public event EventHandler DeleteRequested;

        public BoardFunctionGraph CurrentGraph => _graph.Clone();
        public bool IsActionToolbarVisible => _floatingToolbarHost.Visibility == Visibility.Visible;

        public void SetSelectionChrome(bool selected, bool placeToolbarBelowBox, double canvasScale = 1.0)
        {
            _placeToolbarBelow = placeToolbarBelowBox;
            _canvasScale = Math.Max(0.25, canvasScale);
            double inv = _canvasScale > 1.001 ? 1.0 / _canvasScale : 1.0;
            _toolbarInverseScale.ScaleX = inv;
            _toolbarInverseScale.ScaleY = inv;

            _floatingToolbarHost.Visibility = (selected && _interactive) ? Visibility.Visible : Visibility.Collapsed;
            UpdateToolbarPlacement();
        }

        public void SetCanvasScale(double canvasScale)
        {
            _canvasScale = Math.Max(0.25, canvasScale);
            double inv = _canvasScale > 1.001 ? 1.0 / _canvasScale : 1.0;
            _toolbarInverseScale.ScaleX = inv;
            _toolbarInverseScale.ScaleY = inv;
            UpdateToolbarPlacement();
        }

        private void UpdateToolbarPlacement()
        {
            double inv = _canvasScale > 1.001 ? 1.0 / _canvasScale : 1.0;
            if (_placeToolbarBelow)
            {
                // Sit cleanly below the card + selection handle with 12px native clearance
                double offsetBelow = (56.0 + 12.0) * inv;
                _floatingToolbarHost.Margin = new Thickness(0, 0, 0, -offsetBelow);
            }
            else
            {
                double offsetInside = 10.0 * inv;
                _floatingToolbarHost.Margin = new Thickness(0, 0, 0, offsetInside);
            }
        }

        private Grid BuildSelectedActionToolbar()
        {
            var host = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                SnapsToDevicePixels = true,
                UseLayoutRounding = true
            };
            TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(host, TextRenderingMode.ClearType);

            // Empty sibling backdrop holds the DropShadowEffect so text & vector icons stay 100% razor-sharp!
            var shadowBackdrop = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                IsHitTestVisible = false,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(15, 23, 42),
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Direction = 270,
                    Opacity = 0.16
                }
            };
            host.Children.Add(shadowBackdrop);

            var surface = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 5, 6, 5)
            };

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(CreateToolbarActionButton(
                "编辑",
                "M3,14.5 L4,11 L11.8,3.2 C12.4,2.6 13.4,2.6 14,3.2 L14.8,4 C15.4,4.6 15.4,5.6 14.8,6.2 L7,14 Z M10.2,4.8 L13.2,7.8",
                () => EditRequested?.Invoke(this, EventArgs.Empty),
                "ActionEdit"));
            row.Children.Add(CreateToolbarActionButton(
                "置顶",
                "M2.5,4 L10.5,4 M2.5,8.5 L8.5,8.5 M2.5,13 L8.5,13 M12.5,14 L12.5,6.5 M10,9 L12.5,6.5 L15,9",
                () => BringToFrontRequested?.Invoke(this, EventArgs.Empty),
                "ActionBringToFront"));
            row.Children.Add(CreateToolbarActionButton(
                "克隆",
                "M5.5,5.5 L14,5.5 L14,14 L5.5,14 Z M3,11 L3,3 L11,3 M9.75,7.8 L9.75,11.7 M7.8,9.75 L11.7,9.75",
                () => CloneRequested?.Invoke(this, EventArgs.Empty),
                "ActionClone"));
            row.Children.Add(CreateToolbarActionButton(
                "删除",
                "M3.5,5 L14.5,5 M6.5,5 L6.5,3.2 L11.5,3.2 L11.5,5 M5,5 L5.8,14.5 L12.2,14.5 L13,5 M7.5,7.5 L7.5,12.2 M10.5,7.5 L10.5,12.2",
                () => DeleteRequested?.Invoke(this, EventArgs.Empty),
                "ActionDelete"));

            surface.Child = row;
            host.Children.Add(surface);
            return host;
        }

        private static Button CreateToolbarActionButton(string label, string iconPathData, Action onClick, string tag)
        {
            var stack = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var icon = new Path
            {
                Data = Geometry.Parse(iconPathData),
                Stroke = new SolidColorBrush(Color.FromRgb(45, 55, 72)),
                StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 17,
                Height = 17,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 4)
            };
            stack.Children.Add(icon);

            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                HorizontalAlignment = HorizontalAlignment.Center
            });

            var btn = new Button
            {
                Tag = tag,
                Content = stack,
                Width = 54,
                Height = 46,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false
            };

            var template = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border));
            bd.Name = "ActionBd";
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            template.VisualTree = bd;

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(241, 245, 249)), "ActionBd"));
            template.Triggers.Add(hover);

            var press = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            press.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(226, 232, 240)), "ActionBd"));
            template.Triggers.Add(press);

            btn.Template = template;
            btn.Click += (s, e) =>
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        public void ZoomBy(double factor)
        {
            if (factor <= 0) return;
            BoardFunctionGraph previous = _graph.Clone();

            double cx = (_graph.XMinimum + _graph.XMaximum) * 0.5;
            double cy = (_graph.YMinimum + _graph.YMaximum) * 0.5;
            double spanX = Math.Max(0.02, Math.Min(200000.0, (_graph.XMaximum - _graph.XMinimum) * factor));
            double spanY = Math.Max(0.02, Math.Min(200000.0, (_graph.YMaximum - _graph.YMinimum) * factor));

            double nextXMin = Math.Max(-900000.0, Math.Min(900000.0 - spanX, Math.Round(cx - spanX * 0.5, 4)));
            double nextYMin = Math.Max(-900000.0, Math.Min(900000.0 - spanY, Math.Round(cy - spanY * 0.5, 4)));
            _graph.XMinimum = nextXMin;
            _graph.XMaximum = Math.Round(nextXMin + spanX, 4);
            _graph.YMinimum = nextYMin;
            _graph.YMaximum = Math.Round(nextYMin + spanY, 4);
            _graph.XTick = Math.Max(ChooseSafeTick(spanX, 10), spanX / 40.0);
            _graph.YTick = Math.Max(ChooseSafeTick(spanY, 10), spanY / 40.0);
            _graph.Validate();

            _plot.SetGraph(_graph);
            CommitDirectChange(previous, factor < 1.0 ? "放大" : "缩小");
        }

        public void ResetView()
        {
            BoardFunctionGraph previous = _graph.Clone();
            FunctionViewportState vp = _curveState != null
                ? FunctionFamilyAnalyzer.BuildRecommendedViewport(_curveState)
                : new FunctionViewportState { XMin = -5, XMax = 5, YMin = -2, YMax = 10, XTick = 1, YTick = 1 };

            _graph.XMinimum = vp.XMin;
            _graph.XMaximum = vp.XMax;
            _graph.YMinimum = vp.YMin;
            _graph.YMaximum = vp.YMax;
            _graph.XTick = Math.Max(vp.XTick > 0 ? vp.XTick : 1, (vp.XMax - vp.XMin) / 40.0);
            _graph.YTick = Math.Max(vp.YTick > 0 ? vp.YTick : 1, (vp.YMax - vp.YMin) / 40.0);
            _graph.Validate();

            _plot.SetGraph(_graph);
            CommitDirectChange(previous, "复位视图");
        }

        public void ToggleGrid()
        {
            BoardFunctionGraph previous = _graph.Clone();
            _graph.ShowGrid = !_graph.ShowGrid;
            UpdateOverlayToggleStyles();
            _plot.SetGraph(_graph);
            CommitDirectChange(previous, "网格显示");
        }

        public void ToggleAxisTicks()
        {
            BoardFunctionGraph previous = _graph.Clone();
            _graph.ShowAxisTicks = !_graph.ShowAxisTicks;
            UpdateOverlayToggleStyles();
            _plot.SetGraph(_graph);
            CommitDirectChange(previous, "坐标刻度");
        }

        public void TogglePanMode()
        {
            _panModeEnabled = !_panModeEnabled;
            _plotHost.Cursor = _panModeEnabled ? Cursors.SizeAll : Cursors.Arrow;
            UpdateOverlayToggleStyles();
        }

        private void OnPlotHostMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (!_interactive) return;
            ZoomBy(e.Delta > 0 ? 0.8 : 1.25);
            e.Handled = true;
        }

        private void OnPlotHostMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_interactive || !_panModeEnabled || e.ClickCount >= 2) return;
            BeginPlotPan(e.GetPosition(_plotHost));
            e.Handled = true;
        }

        private void OnPlotHostMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!_interactive) return;
            BeginPlotPan(e.GetPosition(_plotHost));
            e.Handled = true;
        }

        private void BeginPlotPan(Point startPos)
        {
            if (!_plotHost.CaptureMouse()) return;
            _isPanningPlot = true;
            _panStartPoint = startPos;
            _panStartXMin = _graph.XMinimum;
            _panStartXMax = _graph.XMaximum;
            _panStartYMin = _graph.YMinimum;
            _panStartYMax = _graph.YMaximum;
            _panStartGraph = _graph.Clone();
            _plotHost.Cursor = Cursors.ScrollAll;
        }

        private void OnPlotHostMouseMove(object sender, MouseEventArgs e)
        {
            if (!_isPanningPlot) return;
            if (e.LeftButton != MouseButtonState.Pressed && e.RightButton != MouseButtonState.Pressed)
            {
                EndPlotPan();
                return;
            }

            double w = Math.Max(20.0, _plotHost.ActualWidth);
            double h = Math.Max(20.0, _plotHost.ActualHeight);
            Point pos = e.GetPosition(_plotHost);
            double dxWorld = (pos.X - _panStartPoint.X) / w * (_panStartXMax - _panStartXMin);
            double dyWorld = (pos.Y - _panStartPoint.Y) / h * (_panStartYMax - _panStartYMin);

            double spanX = Math.Max(0.02, Math.Min(1800000.0, _panStartXMax - _panStartXMin));
            double spanY = Math.Max(0.02, Math.Min(1800000.0, _panStartYMax - _panStartYMin));
            double nextXMin = Math.Max(-900000.0, Math.Min(900000.0 - spanX, Math.Round(_panStartXMin - dxWorld, 4)));
            double nextXMax = Math.Round(nextXMin + spanX, 4);
            double nextYMin = Math.Max(-900000.0, Math.Min(900000.0 - spanY, Math.Round(_panStartYMin + dyWorld, 4)));
            double nextYMax = Math.Round(nextYMin + spanY, 4);

            _graph.XMinimum = nextXMin;
            _graph.XMaximum = nextXMax;
            _graph.YMinimum = nextYMin;
            _graph.YMaximum = nextYMax;
            _plot.SetGraph(_graph);
            ParametersPreviewChanged?.Invoke(this, new FunctionGraphParameterChangedEventArgs(_panStartGraph, _graph, "平移视图"));
            e.Handled = true;
        }

        private void OnPlotHostMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isPanningPlot) return;
            EndPlotPan();
            e.Handled = true;
        }

        private void EndPlotPan()
        {
            if (!_isPanningPlot) return;
            _isPanningPlot = false;
            if (_plotHost.IsMouseCaptured) _plotHost.ReleaseMouseCapture();
            _plotHost.Cursor = _panModeEnabled ? Cursors.SizeAll : Cursors.Arrow;
            BoardFunctionGraph previous = _panStartGraph;
            _panStartGraph = null;
            if (previous != null && !SameCoefficients(previous, _graph))
                ParametersCommitted?.Invoke(this, new FunctionGraphParameterChangedEventArgs(previous, _graph, "平移视图"));
        }

        private void CommitDirectChange(BoardFunctionGraph previous, string actionLabel)
        {
            if (SameCoefficients(previous, _graph)) return;
            var args = new FunctionGraphParameterChangedEventArgs(previous, _graph, actionLabel);
            ParametersPreviewChanged?.Invoke(this, args);
            ParametersCommitted?.Invoke(this, args);
        }

        private void UpdateOverlayToggleStyles()
        {
            Brush activeBg = new SolidColorBrush(Color.FromRgb(230, 242, 255));
            Brush activeStroke = new SolidColorBrush(Color.FromRgb(37, 99, 235));
            Brush inactiveBg = Brushes.White;
            Brush inactiveStroke = new SolidColorBrush(Color.FromRgb(100, 116, 139));

            _ticksToggleButton.Background = _graph.ShowAxisTicks ? activeBg : inactiveBg;
            _ticksIcon.Stroke = _graph.ShowAxisTicks ? activeStroke : inactiveStroke;

            _gridToggleButton.Background = _graph.ShowGrid ? activeBg : inactiveBg;
            _gridIcon.Stroke = _graph.ShowGrid ? activeStroke : inactiveStroke;

            if (_panToggleButton != null && _panIcon != null)
            {
                _panToggleButton.Background = _panModeEnabled ? activeBg : inactiveBg;
                _panIcon.Stroke = _panModeEnabled ? activeStroke : inactiveStroke;
            }
        }

        private static Path CreateVectorIcon(string pathData)
        {
            return new Path
            {
                Data = Geometry.Parse(pathData),
                Stroke = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                StrokeThickness = 1.45,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 15,
                Height = 15,
                Stretch = Stretch.Uniform
            };
        }

        private static Button CreateOverlayIconButton(UIElement icon, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Content = icon,
                ToolTip = tooltip,
                Width = 28,
                Height = 26,
                Padding = new Thickness(0),
                Background = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                Focusable = false
            };
            btn.Click += (s, e) =>
            {
                e.Handled = true;
                onClick();
            };
            return btn;
        }

        private static Border CreateVerticalDivider()
        {
            return new Border
            {
                Width = 1,
                Background = new SolidColorBrush(Color.FromRgb(219, 227, 238)),
                Margin = new Thickness(0, 4, 0, 4)
            };
        }

        private FrameworkElement CreateParameterRow(
            string name, string displaySymbol, double min, double max, double step, double currentValue, bool enabled)
        {
            double safeStep = step > 0 ? step : 0.1;
            double safeMin = min < max ? min : -FunctionParameterSpec.DefaultBound;
            double safeMax = min < max ? max : FunctionParameterSpec.DefaultBound;
            if (currentValue < safeMin) safeMin = Math.Floor(currentValue - Math.Max(5.0, Math.Abs(currentValue) * 0.25));
            if (currentValue > safeMax) safeMax = Math.Ceiling(currentValue + Math.Max(5.0, Math.Abs(currentValue) * 0.25));

            var row = new Grid { Margin = new Thickness(0, 3, 0, 3), Height = 26 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(50) });

            var label = new TextBlock
            {
                Text = displaySymbol,
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.Normal,
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59))
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var slider = new Slider
            {
                Tag = name,
                Minimum = safeMin,
                Maximum = safeMax,
                SmallChange = safeStep,
                LargeChange = Math.Max(safeStep * 5, (safeMax - safeMin) / 20.0),
                TickFrequency = safeStep,
                IsSnapToTickEnabled = false,
                IsMoveToPointEnabled = true,
                IsEnabled = enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 4, 0),
                ToolTip = $"拖动调节（范围：{Format(safeMin)} ~ {Format(safeMax)}）"
            };
            slider.Value = Math.Max(safeMin, Math.Min(safeMax, currentValue));
            slider.ValueChanged += Slider_ValueChanged;
            slider.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent,
                new MouseButtonEventHandler((sender, args) => BeginParameterAdjustment(name)), true);
            slider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,
                new MouseButtonEventHandler((sender, args) => EndParameterAdjustment()), true);
            slider.AddHandler(Thumb.DragStartedEvent,
                new DragStartedEventHandler((sender, args) => BeginParameterAdjustment(name)), true);
            slider.AddHandler(Thumb.DragCompletedEvent,
                new DragCompletedEventHandler((sender, args) => EndParameterAdjustment()), true);
            slider.PreviewKeyDown += (sender, args) => BeginParameterAdjustment(name);
            slider.PreviewKeyUp += (sender, args) => EndParameterAdjustment();
            slider.LostMouseCapture += (sender, args) => EndParameterAdjustment();
            slider.LostKeyboardFocus += (sender, args) => EndParameterAdjustment();
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);

            var valueBox = new TextBox
            {
                Tag = "value:" + name,
                Text = Format(currentValue),
                FontFamily = new FontFamily("Consolas, Segoe UI, Microsoft YaHei UI"),
                FontSize = 11.5,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Height = 22,
                Padding = new Thickness(3, 0, 3, 0),
                Background = enabled ? new SolidColorBrush(Color.FromRgb(248, 250, 252)) : Brushes.Transparent,
                BorderBrush = enabled ? new SolidColorBrush(Color.FromRgb(203, 213, 225)) : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                IsReadOnly = !enabled,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                ToolTip = "点击输入任意数值，超范围自动扩界"
            };

            valueBox.TextChanged += (sender, args) =>
            {
                if (!_programmaticValueBoxUpdates.Contains(valueBox))
                    _editedValueBoxes.Add(valueBox);
            };

            Action commitBox = () =>
            {
                if (!enabled || !_editedValueBoxes.Remove(valueBox)) return;
                if (FunctionFamilyAnalyzer.TryParseParameterValue(valueBox.Text, out double parsed))
                {
                    double current = ReadCoefficient(name);
                    if (parsed == current)
                    {
                        SetValueBoxText(valueBox, Format(current));
                        return;
                    }
                    double clamped = Math.Max(-BoardFunctionGraph.MaximumCoefficientMagnitude,
                        Math.Min(BoardFunctionGraph.MaximumCoefficientMagnitude, parsed));
                    ApplyDirectParameterValue(name, clamped, slider, valueBox);
                }
                else
                {
                    SetValueBoxText(valueBox, Format(ReadCoefficient(name)));
                }
            };

            valueBox.PreviewMouseLeftButtonDown += (sender, args) =>
            {
                if (!enabled) return;
                if (!valueBox.IsKeyboardFocusWithin)
                {
                    args.Handled = true;
                    valueBox.Focus();
                    valueBox.SelectAll();
                }
            };
            valueBox.GotKeyboardFocus += (sender, args) => { if (enabled) valueBox.SelectAll(); };
            valueBox.LostFocus += (sender, args) => commitBox();
            valueBox.KeyDown += (sender, args) =>
            {
                if (!enabled) return;
                if (args.Key == Key.Enter)
                {
                    commitBox();
                    Keyboard.ClearFocus();
                    args.Handled = true;
                }
                else if (args.Key == Key.Escape)
                {
                    SetValueBoxText(valueBox, Format(ReadCoefficient(name)));
                    Keyboard.ClearFocus();
                    args.Handled = true;
                }
            };

            Grid.SetColumn(valueBox, 2);
            row.Children.Add(valueBox);
            return row;
        }

        private void SetValueBoxText(TextBox valueBox, string text)
        {
            _editedValueBoxes.Remove(valueBox);
            _programmaticValueBoxUpdates.Add(valueBox);
            try
            {
                valueBox.Text = text;
            }
            finally
            {
                _programmaticValueBoxUpdates.Remove(valueBox);
            }
        }

        private void ApplyDirectParameterValue(string name, double value, Slider slider, TextBox valueBox)
        {
            double current = ReadCoefficient(name);
            if (current == value)
            {
                SetValueBoxText(valueBox, Format(current));
                return;
            }
            BeginParameterAdjustment(name);
            WriteCoefficient(name, value);
            double actual = ReadCoefficient(name);
            _suppressSliderEvents = true;
            try
            {
                FunctionParameterSpec spec = _curveState?.Parameters?.FirstOrDefault(
                    p => string.Equals(p.Name, name, StringComparison.Ordinal));
                if (spec != null)
                {
                    if (spec.Minimum < slider.Minimum) slider.Minimum = spec.Minimum;
                    if (spec.Maximum > slider.Maximum) slider.Maximum = spec.Maximum;
                }
                else
                {
                    double margin = Math.Max(5.0, Math.Abs(actual) * 0.25);
                    if (actual < slider.Minimum) slider.Minimum = Math.Floor(actual - margin);
                    if (actual > slider.Maximum) slider.Maximum = Math.Ceiling(actual + margin);
                }
                slider.LargeChange = Math.Max(slider.SmallChange * 5, (slider.Maximum - slider.Minimum) / 20.0);
                slider.ToolTip = $"拖动调节（范围：{Format(slider.Minimum)} ~ {Format(slider.Maximum)}）";
                slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, actual));
            }
            finally
            {
                _suppressSliderEvents = false;
            }
            SetValueBoxText(valueBox, Format(actual));
            if (_formulaText != null) _formulaText.Text = FormatCurrentFormula();
            _plot.SetGraph(_graph);
            ParametersPreviewChanged?.Invoke(this, new FunctionGraphParameterChangedEventArgs(
                _gestureStart, _graph, name));
            EndParameterAdjustment();
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_suppressSliderEvents || !(sender is Slider slider)) return;
            string name = slider.Tag as string;
            if (string.IsNullOrEmpty(name)) return;
            // Keep fine precision for small coefficients (e.g. -0.04) while stripping
            // continuous-slider IEEE-754 ULP drift (such as .9999999999999).
            double snapped = FunctionFamilyAnalyzer.NormalizeSliderValue(
                e.NewValue, slider.Minimum, slider.Maximum, slider.TickFrequency > 0 ? slider.TickFrequency : 0.1);
            BeginParameterAdjustment(name);
            WriteCoefficient(name, snapped);
            var row = slider.Parent as Grid;
            var valueBox = row?.Children.OfType<TextBox>().FirstOrDefault(item => (item.Tag as string) == "value:" + name);
            if (valueBox != null) SetValueBoxText(valueBox, Format(snapped));
            if (_formulaText != null) _formulaText.Text = FormatCurrentFormula();
            _plot.SetGraph(_graph);
            ParametersPreviewChanged?.Invoke(this, new FunctionGraphParameterChangedEventArgs(
                _gestureStart, _graph, name));
        }

        internal void BeginParameterAdjustment(string name)
        {
            if (_gestureStart != null)
            {
                if (string.Equals(_activeParameter, name, StringComparison.Ordinal))
                    return;
                EndParameterAdjustment();
            }
            _gestureStart = _graph.Clone();
            _activeParameter = name;
        }

        internal void EndParameterAdjustment()
        {
            BoardFunctionGraph previous = _gestureStart;
            string name = _activeParameter;
            _gestureStart = null;
            _activeParameter = null;
            if (previous == null || SameCoefficients(previous, _graph)) return;
            ParametersCommitted?.Invoke(this, new FunctionGraphParameterChangedEventArgs(previous, _graph, name));
        }

        private string FormatCurrentFormula()
        {
            if (_curveStateLoadFailed)
                return "函数状态损坏，请重新编辑";
            if (_curveState != null)
                return FunctionFamilyAnalyzer.FormatPrintedFormula(_curveState);
            return "y = " + _graph.Expression;
        }

        private Brush ResolveCurveBrush()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(_curveState?.ColorHex) &&
                    ColorConverter.ConvertFromString(_curveState.ColorHex) is Color c)
                    return new SolidColorBrush(c);
            }
            catch
            {
            }
            return new SolidColorBrush(Color.FromRgb(38, 114, 206));
        }

        private double ReadCoefficient(string name)
        {
            if (_curveState != null)
                return _curveState.GetParam(name);
            return name == "a" ? _graph.CoefficientA : name == "b" ? _graph.CoefficientB : _graph.CoefficientC;
        }

        private void WriteCoefficient(string name, double value)
        {
            if (_curveState != null)
            {
                _curveState.SetParamExpanding(name, value);
                _graph.CurveStateJson = _curveState.ToJson();
                if (_curveState.Family == FunctionFamily.Quadratic)
                {
                    _graph.CoefficientA = ClampLegacyCoeff(_curveState.GetParam("a", 1));
                    _graph.CoefficientB = ClampLegacyCoeff(_curveState.GetParam("b", 0));
                    _graph.CoefficientC = ClampLegacyCoeff(_curveState.GetParam("c", 0));
                }
                return;
            }

            double clamped = ClampLegacyCoeff(value);
            if (name == "a") _graph.CoefficientA = clamped;
            else if (name == "b") _graph.CoefficientB = clamped;
            else _graph.CoefficientC = clamped;
        }

        private static double ChooseSafeTick(double span, int targetTicks)
        {
            double raw = Math.Max(1e-6, span) / Math.Max(4, targetTicks);
            double exp = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double frac = raw / exp;
            if (frac <= 1.5) return 1 * exp;
            if (frac <= 3.5) return 2 * exp;
            if (frac <= 7.5) return 5 * exp;
            return 10 * exp;
        }

        private static double ClampLegacyCoeff(double v) => Math.Max(-BoardFunctionGraph.MaximumCoefficientMagnitude, Math.Min(BoardFunctionGraph.MaximumCoefficientMagnitude, v));

        private static bool SameCoefficients(BoardFunctionGraph left, BoardFunctionGraph right) =>
            left.CoefficientA == right.CoefficientA &&
            left.CoefficientB == right.CoefficientB &&
            left.CoefficientC == right.CoefficientC &&
            Math.Abs(left.XMinimum - right.XMinimum) < .000001 &&
            Math.Abs(left.XMaximum - right.XMaximum) < .000001 &&
            Math.Abs(left.YMinimum - right.YMinimum) < .000001 &&
            Math.Abs(left.YMaximum - right.YMaximum) < .000001 &&
            left.ShowGrid == right.ShowGrid &&
            left.ShowAxisTicks == right.ShowAxisTicks &&
            left.UsePiTicks == right.UsePiTicks &&
            string.Equals(left.CurveStateJson ?? string.Empty, right.CurveStateJson ?? string.Empty, StringComparison.Ordinal);

        private static string Format(double value) => value.ToString(value != 0 && Math.Abs(value) < 0.01 ? "G15" : "0.0#", CultureInfo.InvariantCulture);
    }

    internal sealed class FunctionGraphParameterChangedEventArgs : EventArgs
    {
        public FunctionGraphParameterChangedEventArgs(BoardFunctionGraph previous, BoardFunctionGraph current, string name)
        { Previous = previous?.Clone(); Current = current?.Clone(); Name = name; }
        public BoardFunctionGraph Previous { get; }
        public BoardFunctionGraph Current { get; }
        public string Name { get; }
    }
}
