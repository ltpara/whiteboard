using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using FunctionGraph.Core.Models;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    /// <summary>Plot and touch-friendly coefficient sliders for live linear, quadratic, and trigonometric exploration.</summary>
    internal sealed class FunctionGraphControl : Grid
    {
        private readonly BoardFunctionGraph _graph;
        private readonly FunctionGraphView _plot;
        private readonly FunctionCurveState _curveState;
        private BoardFunctionGraph _gestureStart;
        private string _activeParameter;

        public FunctionGraphControl(BoardFunctionGraph graph, double width, double height, bool slidersEnabled = true)
        {
            _graph = graph?.Clone() ?? throw new ArgumentNullException(nameof(graph));
            _graph.Validate();
            _curveState = !string.IsNullOrWhiteSpace(_graph.CurveStateJson)
                ? FunctionCurveState.FromJson(_graph.CurveStateJson)
                : null;

            Width = width;
            Height = height;
            ClipToBounds = true;
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _plot = new FunctionGraphView(_graph, width, Math.Max(80, height - 104));
            Children.Add(_plot);

            var panel = new StackPanel
            {
                Background = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                Margin = new Thickness(0, 2, 0, 0),
                IsEnabled = slidersEnabled
            };
            Grid.SetRow(panel, 1);
            Children.Add(panel);
            SizeChanged += (sender, args) =>
            {
                _plot.Width = Math.Max(1, ActualWidth);
                _plot.Height = Math.Max(80, ActualHeight - panel.ActualHeight);
            };

            if (_curveState != null && _curveState.Parameters != null && _curveState.Parameters.Count > 0)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = "拖动参数滑块实时调参（双击可打开函数工具）",
                    FontSize = 10,
                    Foreground = new SolidColorBrush(Color.FromRgb(98, 111, 130)),
                    Margin = new Thickness(5, 2, 5, 0)
                });
                foreach (FunctionParameterSpec spec in _curveState.Parameters)
                {
                    panel.Children.Add(CreateParameterRow(
                        spec.Name,
                        string.IsNullOrEmpty(spec.DisplaySymbol) ? spec.Name : spec.DisplaySymbol,
                        spec.Minimum,
                        spec.Maximum,
                        spec.Step > 0 ? spec.Step : 0.1,
                        spec.Value,
                        slidersEnabled));
                }
                panel.Visibility = Visibility.Visible;
            }
            else
            {
                string[] parameters = { "a", "b", "c" };
                if (_plot.ParametersUsed.Count > 0)
                    panel.Children.Add(new TextBlock
                    {
                        Text = "调整参数（范围 −5 到 5）",
                        FontSize = 10,
                        Foreground = new SolidColorBrush(Color.FromRgb(98, 111, 130)),
                        Margin = new Thickness(5, 2, 5, 0)
                    });

                foreach (string name in parameters.Where(value => _plot.ParametersUsed.Contains(value)))
                    panel.Children.Add(CreateParameterRow(name, name, -5, 5, 0.1, ReadCoefficient(name), slidersEnabled));
                panel.Visibility = _plot.ParametersUsed.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }

        public event EventHandler<FunctionGraphParameterChangedEventArgs> ParametersPreviewChanged;
        public event EventHandler<FunctionGraphParameterChangedEventArgs> ParametersCommitted;
        public BoardFunctionGraph CurrentGraph => _graph.Clone();

        private FrameworkElement CreateParameterRow(
            string name, string displaySymbol, double min, double max, double step, double currentValue, bool enabled)
        {
            var row = new Grid { Margin = new Thickness(5, 0, 6, 0), Height = 26 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
            var label = new TextBlock
            {
                Text = displaySymbol,
                FontFamily = new FontFamily("Cambria Math, Georgia"),
                FontStyle = FontStyles.Italic,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(40, 56, 77))
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var slider = new Slider
            {
                Tag = name,
                Minimum = min,
                Maximum = max,
                SmallChange = step,
                LargeChange = Math.Max(step * 5, 1),
                TickFrequency = step,
                IsSnapToTickEnabled = true,
                IsMoveToPointEnabled = true,
                IsEnabled = enabled,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 2, 0)
            };
            slider.Value = Math.Max(min, Math.Min(max, currentValue));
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
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);

            var value = new TextBlock
            {
                Tag = "value:" + name,
                Text = Format(slider.Value),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 10,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(68, 82, 102))
            };
            Grid.SetColumn(value, 2);
            row.Children.Add(value);
            return row;
        }

        private void Slider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!(sender is Slider slider)) return;
            string name = slider.Tag as string;
            if (string.IsNullOrEmpty(name)) return;
            BeginParameterAdjustment(name);
            WriteCoefficient(name, e.NewValue);
            var row = slider.Parent as Grid;
            var valueText = row?.Children.OfType<TextBlock>().FirstOrDefault(item => (item.Tag as string) == "value:" + name);
            if (valueText != null) valueText.Text = Format(e.NewValue);
            _plot.SetGraph(_graph);
            ParametersPreviewChanged?.Invoke(this, new FunctionGraphParameterChangedEventArgs(
                _gestureStart, _graph, name));
        }

        internal void BeginParameterAdjustment(string name)
        {
            if (_gestureStart != null) return;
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
                _curveState.SetParam(name, value);
                _graph.CurveStateJson = _curveState.ToJson();
                if (_curveState.Family == FunctionFamily.Quadratic)
                {
                    _graph.CoefficientA = ClampLegacyCoeff(_curveState.GetParam("a", 1));
                    _graph.CoefficientB = ClampLegacyCoeff(_curveState.GetParam("b", 0));
                    _graph.CoefficientC = ClampLegacyCoeff(_curveState.GetParam("c", 0));
                }
                return;
            }

            if (name == "a") _graph.CoefficientA = value;
            else if (name == "b") _graph.CoefficientB = value;
            else _graph.CoefficientC = value;
        }

        private static double ClampLegacyCoeff(double v) => Math.Max(-5, Math.Min(5, v));

        private static bool SameCoefficients(BoardFunctionGraph left, BoardFunctionGraph right) =>
            Math.Abs(left.CoefficientA - right.CoefficientA) < .000001 &&
            Math.Abs(left.CoefficientB - right.CoefficientB) < .000001 &&
            Math.Abs(left.CoefficientC - right.CoefficientC) < .000001 &&
            string.Equals(left.CurveStateJson ?? string.Empty, right.CurveStateJson ?? string.Empty, StringComparison.Ordinal);

        private static string Format(double value) => value.ToString("0.0#", CultureInfo.InvariantCulture);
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
