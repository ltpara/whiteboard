using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    public partial class FunctionGraphEditorWindow : Window
    {
        private BoardFunctionGraph _draft;
        private bool _loading;
        private bool _accepted;

        public FunctionGraphEditorWindow(BoardFunctionGraph graph = null)
        {
            _draft = graph?.Clone() ?? new BoardFunctionGraph();
            InitializeComponent();
            _loading = true;
            FunctionExpressionTextBox.Text = _draft.Expression;
            XMinimumTextBox.Text = Format(_draft.XMinimum);
            XMaximumTextBox.Text = Format(_draft.XMaximum);
            XTickTextBox.Text = Format(_draft.XTick);
            YMinimumTextBox.Text = Format(_draft.YMinimum);
            YMaximumTextBox.Text = Format(_draft.YMaximum);
            YTickTextBox.Text = Format(_draft.YTick);
            _loading = false;
            UpdatePreview();
        }

        public BoardFunctionGraph ResultGraph => _accepted ? _draft.Clone() : null;

        private void GraphSettings_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!_loading) UpdatePreview();
        }

        private void Example_Click(object sender, RoutedEventArgs e)
        {
            string expression = (sender as Button)?.Tag as string;
            if (expression != null) FunctionExpressionTextBox.Text = expression;
            FunctionExpressionTextBox.Focus();
            FunctionExpressionTextBox.SelectAll();
        }

        private void UpdatePreview()
        {
            FunctionPreviewHost.Children.Clear();
            try
            {
                _draft = ReadDraft();
                var preview = new FunctionGraphControl(_draft, 590, 340)
                {
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8)
                };
                preview.ParametersPreviewChanged += (sender, args) => _draft = args.Current.Clone();
                FunctionPreviewHost.Children.Add(preview);
                GraphErrorText.Text = string.Empty;
                SaveGraphButton.IsEnabled = true;
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidOperationException)
            {
                FunctionPreviewHost.Children.Add(GraphPreviewPlaceholder);
                GraphErrorText.Text = exception.Message;
                SaveGraphButton.IsEnabled = false;
            }
        }

        private BoardFunctionGraph ReadDraft()
        {
            var graph = new BoardFunctionGraph
            {
                Expression = FunctionExpressionTextBox.Text.Trim(),
                CoefficientA = _draft?.CoefficientA ?? 1,
                CoefficientB = _draft?.CoefficientB ?? 0,
                CoefficientC = _draft?.CoefficientC ?? 0,
                XMinimum = ReadNumber(XMinimumTextBox.Text, "x 最小值"),
                XMaximum = ReadNumber(XMaximumTextBox.Text, "x 最大值"),
                XTick = ReadNumber(XTickTextBox.Text, "x 刻度"),
                YMinimum = ReadNumber(YMinimumTextBox.Text, "y 最小值"),
                YMaximum = ReadNumber(YMaximumTextBox.Text, "y 最大值"),
                YTick = ReadNumber(YTickTextBox.Text, "y 刻度"),
                ShowGrid = _draft?.ShowGrid ?? true,
                ShowAxisTicks = _draft?.ShowAxisTicks ?? true,
                UsePiTicks = _draft?.UsePiTicks
            };
            graph.Validate();
            return graph;
        }

        private static double ReadNumber(string source, string label)
        {
            double value;
            if (!double.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                throw new FormatException(label + "请输入有效数字（使用小数点）。");
            return value;
        }

        private static string Format(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);

        private void SaveGraph_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _draft = ReadDraft();
                _accepted = true;
                DialogResult = true;
            }
            catch (Exception exception) when (exception is FormatException || exception is InvalidOperationException)
            {
                GraphErrorText.Text = exception.Message;
                SaveGraphButton.IsEnabled = false;
            }
        }
    }
}
