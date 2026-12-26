using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using FunctionGraph.Core.MathEngine;
using FunctionGraph.Core.Models;
using FunctionGraph.Wpf;

namespace TeachingBoard.Host
{
    /// <summary>
    /// Interactive function graph card with FunctionPlotCanvas, coordinate controls
    /// (刻度 / 网格 / 复位 / − / +), and live right-side parameter sliders matching Whiteboard.App.
    /// </summary>
    internal sealed class MiniBoardFunctionCard : Border
    {
        private readonly FunctionPlotCanvas _plot;
        private readonly TextBlock _formulaText;
        private readonly StackPanel _slidersPanel;
        private readonly Border _sideBorder;
        private TextBlock _emptyParametersText;
        private readonly Button _curveDragToggleButton;
        private readonly Dictionary<string, Slider> _sliders = new Dictionary<string, Slider>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBox> _valueBoxes = new Dictionary<string, TextBox>(StringComparer.Ordinal);
        private readonly Dictionary<string, TextBlock> _parameterLabels = new Dictionary<string, TextBlock>(StringComparer.Ordinal);
        private readonly HashSet<TextBox> _editedValueBoxes = new HashSet<TextBox>();
        private readonly HashSet<TextBox> _programmaticValueBoxUpdates = new HashSet<TextBox>();
        private FunctionCurveState _curve;
        private bool _isDark;
        private bool _suppressSliderEvents;

        public MiniBoardFunctionCard(FunctionCurveState curve, FunctionViewportState viewport = null, bool isDark = false)
        {
            _curve = (curve ?? new FunctionCurveState()).Clone();
            _isDark = isDark;

            CornerRadius = new CornerRadius(12);
            BorderThickness = new Thickness(1);
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
            Background = Brushes.White;
            ClipToBounds = true;

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(188) });

            // Left: Interactive coordinate plot + bottom-right quick buttons
            var plotHost = new Grid { ClipToBounds = true };
            _plot = new FunctionPlotCanvas
            {
                IsDarkBoard = isDark,
                ShowKeyPoints = true,
                ShowFormulaBadge = false
            };
            _plot.SetCurves(new[] { _curve }, _curve.Id);
            if (viewport != null)
                _plot.Viewport = viewport.Clone();
            else
                _plot.ResetViewportForActiveCurve();
            _plot.CurveDragged += OnPlotCurveDragged;
            _plot.CurveEditModeChanged += _ => UpdateCurveDragToggleVisual();
            plotHost.Children.Add(_plot);

            var coordBar = new Border
            {
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(4, 3, 4, 3),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(232, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderThickness = new Thickness(1)
            };
            var coordStack = new StackPanel { Orientation = Orientation.Horizontal };
            _curveDragToggleButton = MakeCoordBtn("拖线", "切换「平移坐标系 / 拖动曲线改参」（也可双击图像切换）", () =>
            {
                _plot.IsCurveEditMode = !_plot.IsCurveEditMode;
                UpdateCurveDragToggleVisual();
            });
            coordStack.Children.Add(_curveDragToggleButton);
            coordStack.Children.Add(MakeCoordBtn("网格", "显示/隐藏坐标网格", () =>
            {
                var vp = _plot.Viewport.Clone();
                vp.ShowGrid = !vp.ShowGrid;
                _plot.Viewport = vp;
            }));
            coordStack.Children.Add(MakeCoordBtn("刻度", "显示/隐藏坐标刻度", () =>
            {
                var vp = _plot.Viewport.Clone();
                vp.ShowAxisTicks = !vp.ShowAxisTicks;
                _plot.Viewport = vp;
            }));
            coordStack.Children.Add(MakeCoordBtn("复位", "重置视野", () => _plot.ResetViewportForActiveCurve()));
            coordStack.Children.Add(MakeCoordBtn("−", "缩小视野", () => _plot.ZoomBy(1.25)));
            coordStack.Children.Add(MakeCoordBtn("+", "放大视野", () => _plot.ZoomBy(0.8)));
            coordBar.Child = coordStack;
            plotHost.Children.Add(coordBar);

            Grid.SetColumn(plotHost, 0);
            grid.Children.Add(plotHost);

            // Right: Formula header + live parameter sliders
            _sideBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(12, 10, 12, 10)
            };
            var sideDock = new DockPanel { LastChildFill = true };

            var headerStack = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            headerStack.Children.Add(new TextBlock
            {
                Text = "函数表达式",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(100, 116, 139))
            });
            _formulaText = new TextBlock
            {
                FontSize = 15,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(29, 78, 216)),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 3, 0, 0)
            };
            headerStack.Children.Add(_formulaText);
            DockPanel.SetDock(headerStack, Dock.Top);
            sideDock.Children.Add(headerStack);

            _slidersPanel = new StackPanel();
            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = _slidersPanel
            };
            sideDock.Children.Add(scroll);
            _sideBorder.Child = sideDock;

            Grid.SetColumn(_sideBorder, 1);
            grid.Children.Add(_sideBorder);
            Child = grid;

            RebuildSliders();
            UpdateFormulaLabel();
            ApplyTheme(isDark);
        }

        public FunctionCurveState Curve => _curve.Clone();
        public FunctionViewportState Viewport => _plot.Viewport.Clone();
        public FunctionPlotCanvas PlotCanvas => _plot;

        public void UpdateCurve(FunctionCurveState curve, FunctionViewportState viewport = null)
        {
            if (curve == null) return;
            _curve = curve.Clone();
            _plot.SetCurves(new[] { _curve }, _curve.Id);
            if (viewport != null)
                _plot.Viewport = viewport.Clone();
            RebuildSliders();
            UpdateFormulaLabel();
            ApplyTheme(_isDark);
        }

        public void ApplyTheme(bool isDark)
        {
            _isDark = isDark;
            _plot.IsDarkBoard = isDark;
            Background = isDark ? new SolidColorBrush(Color.FromRgb(18, 42, 32)) : Brushes.White;
            BorderBrush = isDark
                ? new SolidColorBrush(Color.FromArgb(64, 255, 255, 255))
                : new SolidColorBrush(Color.FromRgb(203, 213, 225));
            _sideBorder.Background = isDark
                ? new SolidColorBrush(Color.FromRgb(22, 48, 37))
                : new SolidColorBrush(Color.FromRgb(248, 250, 252));
            _sideBorder.BorderBrush = isDark
                ? new SolidColorBrush(Color.FromArgb(48, 255, 255, 255))
                : new SolidColorBrush(Color.FromRgb(226, 232, 240));
            _formulaText.Foreground = isDark
                ? new SolidColorBrush(Color.FromRgb(125, 211, 252))
                : new SolidColorBrush(Color.FromRgb(29, 78, 216));
            foreach (TextBox valueBox in _valueBoxes.Values)
            {
                valueBox.Foreground = isDark ? new SolidColorBrush(Color.FromRgb(186, 230, 253)) : new SolidColorBrush(Color.FromRgb(37, 99, 235));
                valueBox.Background = isDark ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : new SolidColorBrush(Color.FromRgb(248, 250, 252));
                valueBox.BorderBrush = isDark ? new SolidColorBrush(Color.FromRgb(71, 85, 105)) : new SolidColorBrush(Color.FromRgb(203, 213, 225));
            }
            foreach (Slider slider in _sliders.Values)
                slider.Foreground = isDark
                    ? new SolidColorBrush(Color.FromRgb(203, 213, 225))
                    : new SolidColorBrush(Color.FromRgb(51, 65, 85));
            foreach (TextBlock label in _parameterLabels.Values)
                label.Foreground = isDark ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85));
            if (_emptyParametersText != null)
                _emptyParametersText.Foreground = isDark
                    ? new SolidColorBrush(Color.FromRgb(203, 213, 225))
                    : new SolidColorBrush(Color.FromRgb(100, 116, 139));
        }

        private void RebuildSliders()
        {
            _slidersPanel.Children.Clear();
            _sliders.Clear();
            _valueBoxes.Clear();
            _parameterLabels.Clear();
            _emptyParametersText = null;
            _editedValueBoxes.Clear();
            _programmaticValueBoxUpdates.Clear();
            List<FunctionParameterSpec> parameters = _curve.Parameters;
            if (parameters == null || parameters.Count == 0)
            {
                _emptyParametersText = new TextBlock
                {
                    Text = "点击下方「调参」可在函数工作台中编辑表达式",
                    FontSize = 11.5,
                    Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                    TextWrapping = TextWrapping.Wrap
                };
                _slidersPanel.Children.Add(_emptyParametersText);
                return;
            }

            foreach (FunctionParameterSpec param in parameters)
            {
                string key = param.Name;
                double step = param.Step > 0 ? param.Step : 0.1;
                var row = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

                var labelDock = new DockPanel();
                var valueBox = new TextBox
                {
                    Text = FormatParameterNumber(param.Value),
                    FontFamily = new FontFamily("Consolas, Segoe UI"),
                    FontSize = 12,
                    FontWeight = FontWeights.Bold,
                    Width = 58,
                    Height = 22,
                    Padding = new Thickness(4, 0, 4, 0),
                    TextAlignment = TextAlignment.Right,
                    VerticalContentAlignment = VerticalAlignment.Center,
                    Foreground = _isDark ? new SolidColorBrush(Color.FromRgb(186, 230, 253)) : new SolidColorBrush(Color.FromRgb(37, 99, 235)),
                    Background = _isDark ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                    BorderBrush = _isDark ? new SolidColorBrush(Color.FromRgb(71, 85, 105)) : new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                    BorderThickness = new Thickness(1),
                    ToolTip = "点击输入任意数值，超范围自动扩界"
                };
                DockPanel.SetDock(valueBox, Dock.Right);
                labelDock.Children.Add(valueBox);
                var parameterLabel = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(param.DisplaySymbol) ? key : param.DisplaySymbol,
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = _isDark ? Brushes.White : new SolidColorBrush(Color.FromRgb(51, 65, 85))
                };
                _parameterLabels[key] = parameterLabel;
                labelDock.Children.Add(parameterLabel);
                row.Children.Add(labelDock);

                double min = param.Minimum < param.Maximum ? param.Minimum : -FunctionParameterSpec.DefaultBound;
                double max = param.Minimum < param.Maximum ? param.Maximum : FunctionParameterSpec.DefaultBound;
                if (param.Value < min) min = Math.Floor(param.Value - Math.Max(5.0, Math.Abs(param.Value) * 0.25));
                if (param.Value > max) max = Math.Ceiling(param.Value + Math.Max(5.0, Math.Abs(param.Value) * 0.25));
                param.Minimum = min;
                param.Maximum = max;
                var slider = new Slider
                {
                    Minimum = min,
                    Maximum = max,
                    Value = Math.Max(min, Math.Min(max, param.Value)),
                    SmallChange = step,
                    LargeChange = Math.Max(step * 5, (max - min) / 20.0),
                    TickFrequency = step,
                    IsSnapToTickEnabled = false,
                    IsMoveToPointEnabled = true,
                    Margin = new Thickness(0, 3, 0, 0),
                    ToolTip = $"拖动调节（范围：{min:0.##} ~ {max:0.##}）"
                };
                _sliders[key] = slider;
                _valueBoxes[key] = valueBox;
                valueBox.TextChanged += (s, e) =>
                {
                    if (!_programmaticValueBoxUpdates.Contains(valueBox)) _editedValueBoxes.Add(valueBox);
                };
                slider.ValueChanged += (s, e) =>
                {
                    if (_suppressSliderEvents) return;
                    double v = FunctionFamilyAnalyzer.NormalizeSliderValue(e.NewValue, slider.Minimum, slider.Maximum, step);
                    _curve.SetParamExpanding(key, v);
                    SetValueBoxText(valueBox, FormatParameterNumber(v));
                    _plot.RefreshPlot();
                    UpdateFormulaLabel();
                };

                Action commitBox = () =>
                {
                    if (!_editedValueBoxes.Remove(valueBox)) return;
                    if (FunctionFamilyAnalyzer.TryParseParameterValue(valueBox.Text, out double parsed))
                    {
                        double current = _curve.GetParam(key);
                        if (parsed == current)
                        {
                            SetValueBoxText(valueBox, FormatParameterNumber(current));
                            return;
                        }
                        _curve.SetParamExpanding(key, parsed);
                        double actual = _curve.GetParam(key, parsed);
                        _suppressSliderEvents = true;
                        try
                        {
                            if (param.Minimum < slider.Minimum) slider.Minimum = param.Minimum;
                            if (param.Maximum > slider.Maximum) slider.Maximum = param.Maximum;
                            slider.LargeChange = Math.Max(step * 5, (slider.Maximum - slider.Minimum) / 20.0);
                            slider.ToolTip = $"拖动调节（范围：{slider.Minimum:0.##} ~ {slider.Maximum:0.##}）";
                            slider.Value = Math.Max(slider.Minimum, Math.Min(slider.Maximum, actual));
                        }
                        finally
                        {
                            _suppressSliderEvents = false;
                        }
                        SetValueBoxText(valueBox, FormatParameterNumber(actual));
                        _plot.RefreshPlot();
                        UpdateFormulaLabel();
                    }
                    else
                    {
                        SetValueBoxText(valueBox, FormatParameterNumber(_curve.GetParam(key)));
                    }
                };

                valueBox.PreviewMouseLeftButtonDown += (s, e) =>
                {
                    if (!valueBox.IsKeyboardFocusWithin)
                    {
                        e.Handled = true;
                        valueBox.Focus();
                        valueBox.SelectAll();
                    }
                };
                valueBox.GotKeyboardFocus += (s, e) => valueBox.SelectAll();
                valueBox.LostFocus += (s, e) => commitBox();
                valueBox.KeyDown += (s, e) =>
                {
                    if (e.Key == Key.Enter)
                    {
                        commitBox();
                        Keyboard.ClearFocus();
                        e.Handled = true;
                    }
                    else if (e.Key == Key.Escape)
                    {
                        SetValueBoxText(valueBox, FormatParameterNumber(_curve.GetParam(key)));
                        Keyboard.ClearFocus();
                        e.Handled = true;
                    }
                };

                row.Children.Add(slider);
                _slidersPanel.Children.Add(row);
            }
        }

        private void OnPlotCurveDragged(FunctionCurveState dragged)
        {
            if (dragged == null) return;
            _suppressSliderEvents = true;
            try
            {
                if (dragged.Parameters != null)
                {
                    foreach (FunctionParameterSpec spec in dragged.Parameters)
                    {
                        if (_sliders.TryGetValue(spec.Name, out Slider slider))
                        {
                            double step = spec.Step > 0 ? spec.Step : 0.1;
                            if (spec.Minimum < slider.Minimum) slider.Minimum = spec.Minimum;
                            if (spec.Maximum > slider.Maximum) slider.Maximum = spec.Maximum;
                            if (spec.Value < slider.Minimum)
                                slider.Minimum = Math.Floor(spec.Value - Math.Max(5.0, step * 10));
                            if (spec.Value > slider.Maximum)
                                slider.Maximum = Math.Ceiling(spec.Value + Math.Max(5.0, step * 10));
                            slider.ToolTip = $"拖动调节（范围：{slider.Minimum:0.##} ~ {slider.Maximum:0.##}）";
                            slider.Value = spec.Value;
                        }
                        if (_valueBoxes.TryGetValue(spec.Name, out TextBox box))
                        {
                            SetValueBoxText(box, FormatParameterNumber(spec.Value));
                        }
                    }
                }
            }
            finally
            {
                _suppressSliderEvents = false;
            }
            UpdateFormulaLabel();
        }

        private void SetValueBoxText(TextBox valueBox, string text)
        {
            _programmaticValueBoxUpdates.Add(valueBox);
            try { valueBox.Text = text; }
            finally
            {
                _programmaticValueBoxUpdates.Remove(valueBox);
                _editedValueBoxes.Remove(valueBox);
            }
        }

        private void UpdateCurveDragToggleVisual()
        {
            if (_curveDragToggleButton == null) return;
            bool edit = _plot.IsCurveEditMode;
            _curveDragToggleButton.Background = edit
                ? new SolidColorBrush(Color.FromRgb(219, 234, 254))
                : Brushes.Transparent;
            _curveDragToggleButton.Foreground = edit
                ? new SolidColorBrush(Color.FromRgb(29, 78, 216))
                : new SolidColorBrush(Color.FromRgb(30, 41, 59));
        }

        private static string FormatParameterNumber(double value) =>
            value.ToString(value != 0 && Math.Abs(value) < 0.01 ? "G15" : "0.##", CultureInfo.InvariantCulture);

        private void UpdateFormulaLabel()
        {
            try
            {
                string formatted = FunctionFamilyAnalyzer.FormatPrintedFormula(_curve);
                _formulaText.Text = string.IsNullOrWhiteSpace(formatted) ? _curve.TemplateExpression : formatted;
            }
            catch
            {
                _formulaText.Text = string.IsNullOrWhiteSpace(_curve.TemplateExpression) ? "y = f(x)" : _curve.TemplateExpression;
            }
        }

        private static Button MakeCoordBtn(string text, string tip, Action onClick)
        {
            var btn = new Button
            {
                Content = text,
                ToolTip = tip,
                Height = 24,
                MinWidth = 26,
                Padding = new Thickness(6, 0, 6, 0),
                Margin = new Thickness(1, 0, 1, 0),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            btn.Click += (s, e) =>
            {
                e.Handled = true;
                onClick?.Invoke();
            };
            return btn;
        }
    }
}
